/* The device: the connection over its USB interface and the loop of the instruments. */
/* The pins of the board, signals of 0 .. 3.3 V:
     PA0 .. PA9, PB0 .. PB2, PB11 .. PB15, PC4
                     the analog inputs; an amplifier in the chip serves PA1, PA3, PA7, PB0, PB12, PB13 and PB14
     PB0 .. PB15     the logic inputs D0 .. D15; a pin taken as an analog input is no logic line
     PA15            the square wave generator
     PB12            the waveform generator ( DAC4 through OPAMP4 ), a load of 5 kOhm or more, no protection; it is B12 and D12 too
     PA11, PA12      USB
     PC6             the "Connected" LED
   PB12 is an input as well: switch the waveform off before a signal is connected there. */
#include <string.h>
#include "chip.h"
#include "clock.h"
#include "usb.h"
#include "heap.h"
#include "scope.h"
#include "adhoc/connection/receiver/receiver.h"
#include "adhoc/connection/transmitter/transmitter.h"

extern __attribute__((noreturn)) void restart(void);
extern __attribute__((noreturn)) void bootloader_restart(void);

#define HEAP_BYTES 12288u                   /* the connection and its queue; a received waveform is 4 KB of it while it comes */
static uint8_t heap_mem[HEAP_BYTES] __attribute__((aligned(8)));
volatile uint32_t heap_low = HEAP_BYTES;    /* the least that was free: for the programmer to read */

/* ---------------------------------------------------------------- the connection */

static gen·STM32G474Link·Connection *conn;
static adhoc·BytesDst sink;
static adhoc·BytesSrc source;
/* The stream is plain, packs back to back behind the byte that names the link: USB delivers it whole and in order. Where
   one pack ends only the parser knows, so a session starts clean ( usb.h ) and input it refuses ends it. */
static gen·STM32G474Link·Receiver rx_host;
static adhoc·connection·receiver·Receiver receiver;
static adhoc·connection·transmitter·Transmitter transmitter;
static uint8_t broken;
static uint8_t lead;                        /* what a new session still owes: 2 - an empty packet, 1 - its first byte */
static uint32_t session, pulse_ms, sent_ms;
static uint8_t last_full;                   /* the last packet was full: an empty one ends the transfer */
static uint8_t leaving;                     /* 1 - restart, 2 - to the bootloader */
static uint32_t leave_at;

static void ext_retain(void *ctx) { (void)ctx; }
static void ext_release(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return conn != NULL && !broken; }
static void ext_wake(void *ctx) { (void)ctx; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; if (ms < 0) broken = 1; }
static void ext_abort(void *ctx) { (void)ctx; broken = 1; }
static void ext_pulse(void *ctx, int64_t ms) { (void)ctx; pulse_ms = (uint32_t)ms; }

static const adhoc·Connection·External·Vtbl ext_vtbl = {
    .retain = ext_retain, .release = ext_release, .downgrade = ext_downgrade, .upgrade = ext_upgrade,
    .weak_release = ext_release, .is_open = ext_is_open, .wake_transmit = ext_wake,
    .receive_timeout = ext_timeout, .set_receive_timeout = ext_set_timeout,
    .transmit_timeout = ext_timeout, .set_transmit_timeout = ext_set_timeout, .abort = ext_abort,
    .pulse = ext_pulse,
};
static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){&ext_vtbl, ctx}; }
static adhoc·Connection·External ext_upgrade(void *ctx) { return (adhoc·Connection·External){&ext_vtbl, ctx}; }

static void open_session(void) {
    conn = gen·STM32G474Link·Connection·new(3U);        /* [SendQueue(8)] */
    adhoc·Connection·External before = gen·STM32G474Link·Connection·set_ext_connection(conn, (adhoc·Connection·External){&ext_vtbl, &session});
    adhoc·Connection·External·release(&before);
    adhoc·connection·receiver·Receiver·init(&receiver, gen·STM32G474Link·Receiver·init_host(&rx_host, conn),     /* holds conn */
                                            gen·STM32G474Link·Receiver·ID_BYTES, NULL);
    adhoc·connection·transmitter·Transmitter·init(&transmitter, gen·STM32G474Link·Connection·as_txhost(conn));
    sink = gen·STM32G474Link·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&receiver));
    source = gen·STM32G474Link·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&transmitter));
    broken = 0;
    last_full = 0;
    lead = 2;
    sent_ms = millis();
    scope_reset();
    gen·STM32G474Link·Connection·on_open(conn);
}

static void close_session(void) {
    scope_reset();
    gen·STM32G474Link·Connection *c = conn;
    conn = NULL;
    gen·STM32G474Link·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink);                         /* with rx_host and its hold of c */
    adhoc·BytesSrc·drop(&source);
    adhoc·Connection·External before = gen·STM32G474Link·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·STM32G474Link·Connection·release(c);
}

/* Bytes of the transmitter into the packets of the USB buffer. */
static void pump_tx(void) {
    for (int i = 0; i < 16; i++) {                      /* some KB a pass: the loop has other work */
        uint32_t room, n = 0;
        uint8_t *p = usb_tx_room(&room);
        /* The session is asked after the room, not before: what is sent goes to the reader the room was given for, so
           these bytes are to be of that reader's connection. */
        if (!p || broken || usb_session() != session) return;
        /* The first packet after the computer has found the board may reach a program twice, so it is an empty one. */
        if (lead == 2) { lead = 1; usb_send(0); continue; }
        /* The first byte of a session names the link: the viewer takes its connection by it ( ViewerPort ). */
        if (lead) { p[n++] = gen·STM32G474Link·Connection·MUX_ID; lead = 0; }
        while (n < room) {
            const ptrdiff_t got = adhoc·BytesSrc·read(source, p + n, room - n);
            if (got <= 0) break;
            n += (uint32_t)got;
        }
        if (!n && !last_full) return;
        usb_send(n);
        last_full = n && !(n & 63u);
        if (!n) return;
        sent_ms = millis();
    }
}

/* ---------------------------------------------------------------- what concerns the device as a whole */

static void leave(uint8_t how) {
    leaving = how;
    leave_at = millis() + 50;                           /* time for the last packets */
}

static void on_restart(gen·__·Restart *p, gen·STM32G474Link·Connection *c, gen·STM32G474Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    leave(1);
}

static void on_bootloader(gen·__·STM32G474_Bootloader *p, gen·STM32G474Link·Connection *c, gen·STM32G474Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    leave(2);
}

int main(void) {
    clock_init();
    heap_init(heap_mem, sizeof heap_mem);
    RCC_AHB2ENR |= 1u << 0 | 1u << 1 | 1u << 2;         /* GPIOA, GPIOB, GPIOC */
    (void)RCC_AHB2ENR;
    pin_mode(GPIOC, 6, PIN_OUTPUT);                     /* the LED: lit while a viewer is there */
    scope_init();
    gen·STM32G474Link·Actor0·Start·on_receive_d·Restart·add(on_restart);
    gen·STM32G474Link·Actor0·Start·on_receive_d·STM32G474_Bootloader·add(on_bootloader);
    usb_init();

    for (;;) {
        const uint32_t now = usb_session();             /* read before usb_open(): an opening between is seen next time */
        const int open = usb_open();
        if (conn && (!open || now != session)) close_session();
        /* Input the parser refused: the session is over, nothing more goes. Only the host begins another one - a plain
           stream cannot carry a second greeting. */
        if (conn && broken) { close_session(); usb_tx_drop(session); }
        if (open && !conn && now != session) {
            session = now;
            open_session();
        }
        GPIO_BSRR(GPIOC) = conn ? 1u << 6 : 1u << (6 + 16);
        if (usb_wants_bootloader() && !leaving) leave(2);
        if (leaving && (int32_t)(millis() - leave_at) >= 0) {
            if (leaving == 2) bootloader_restart();
            restart();
        }
        const uint8_t *rx;
        const uint32_t got = usb_read(session, &rx);
        if (got) {
            if (conn && !broken && !adhoc·BytesDst·on_bytes(sink, (uint8_t *)(uintptr_t)rx, got)) broken = 1;
            usb_read_done();
        }
        if (!conn || broken) continue;
        scope_run(conn);
        if (pulse_ms && millis() - sent_ms >= pulse_ms) { sent_ms = millis(); conn->transmitter.pulse = true; }
        pump_tx();
        const uint32_t left = (uint32_t)heap_free_bytes();
        if (left < heap_low) heap_low = left;
    }
}
