/* The device: the connection over its USB interface and the loop. */
#include <string.h>
#include "clock.h"
#include "usb.h"
#include "heap.h"
#include "hw.h"
#include "tester.h"
#include "gen/__/Console_Restart.h"

extern __attribute__((noreturn)) void restart(void);
extern __attribute__((noreturn)) void bootloader_restart(void);

#define HEAP_BYTES 16384u                   /* the connection, its queue and a received program of steps */
static uint8_t heap_mem[HEAP_BYTES] __attribute__((aligned(8)));
uint32_t heap_low = HEAP_BYTES;             /* the least the heap has had free: read by a debugger */

/* ---------------------------------------------------------------- the connection */

static gen·Usb·Connection *conn;
static adhoc·BytesDst sink;
static adhoc·BytesSrc source;
static uint8_t broken;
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
static void release_host(void *ctx) { gen·Usb·Connection·release((gen·Usb·Connection *)ctx); }

/* The least free of the heap. It changes with a connection and with a pack received, and counting it walks every
   block: not a thing for every turn of the loop. */
static void note_heap(void) {
    const uint32_t free_now = (uint32_t)heap_free_bytes();
    if (free_now < heap_low) heap_low = free_now;
}

static void open_session(void) {
    conn = gen·Usb·Connection·new(2U);                  /* [SendQueue(4)] */
    adhoc·Connection·External before = gen·Usb·Connection·set_ext_connection(conn, (adhoc·Connection·External){&ext_vtbl, &session});
    adhoc·Connection·External·release(&before);
    void *room;
    adhoc·connection·receiver·Receiver *receiver = adhoc·connection·receiver·Receiver·boxed_room(sizeof(gen·Usb·Receiver), &room);
    adhoc·connection·receiver·Receiver·init(receiver, gen·Usb·Receiver·init_host((gen·Usb·Receiver *)room, conn), gen·Usb·Receiver·ID_BYTES, NULL);
    adhoc·connection·receiver·Receiver·set_keys(receiver, NULL);
    adhoc·connection·transmitter·Transmitter *transmitter = adhoc·connection·transmitter·Transmitter·boxed(gen·Usb·Connection·as_txhost(gen·Usb·Connection·retain(conn)));
    adhoc·connection·transmitter·Transmitter·set_keys(transmitter, NULL);
    sink = gen·Usb·Connection·chain_sink(adhoc·connection·receiver·Receiver·into_box(receiver));
    source = gen·Usb·Connection·chain_source(adhoc·connection·transmitter·Transmitter·into_box(transmitter, release_host));
    broken = 0;
    last_full = 0;
    sent_ms = millis();
    tester_reset();
    gen·Usb·Connection·on_open(conn);
    note_heap();
}

static void close_session(void) {
    tester_reset();
    gen·Usb·Connection *c = conn;
    conn = NULL;
    gen·Usb·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink);
    adhoc·BytesSrc·drop(&source);
    adhoc·Connection·External before = gen·Usb·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·Usb·Connection·release(c);
}

/* Bytes of the transmitter into the packets of the USB buffer. */
static void pump_tx(void) {
    for (int i = 0; i < 64; i++) {                      /* 4 KB a pass: the loop has other work */
        uint8_t *p = usb_tx_room();
        if (!p) return;
        uint32_t n = 0;
        while (n < 64) {
            const ptrdiff_t got = adhoc·BytesSrc·read(source, p + n, 64 - n);
            if (got <= 0) break;
            n += (uint32_t)got;
        }
        if (!n && !last_full) return;
        usb_send(n);
        last_full = n == 64;
        if (!n) return;
        sent_ms = millis();
    }
}

/* ---------------------------------------------------------------- what concerns the device as a whole */

static void leave(uint8_t how) {
    leaving = how;
    leave_at = millis() + 50;                           /* time for the last packets */
}

static void on_restart(gen·__·Console_Restart *p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)p; (void)c; (void)a;
    leave(1);
}

static void on_bootloader(gen·__·Console_Bootloader *p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)p; (void)c; (void)a;
    leave(2);
}

int main(void) {
    clock_init();
    heap_init(heap_mem, sizeof heap_mem);
    tester_init();
    gen·Usb·Actor0·Start·on_receive_d·Console_Restart·add(on_restart);
    gen·Usb·Actor0·Start·on_receive_d·Console_Bootloader·add(on_bootloader);
    usb_init();

    for (;;) {
        const int open = usb_open();
        if (conn && (!open || usb_session() != session || broken)) close_session();
        if (open && !conn) {
            session = usb_session();
            open_session();
        }
        hw_led(conn != NULL);
        if (usb_wants_bootloader() && !leaving) leave(2);
        if (leaving && (int32_t)(millis() - leave_at) >= 0) {
            if (leaving == 2) bootloader_restart();
            restart();
        }
        const uint8_t *rx;
        const uint32_t got = usb_read(&rx);
        if (got) {
            if (conn && !broken && !adhoc·BytesDst·on_bytes(sink, (uint8_t *)(uintptr_t)rx, got)) broken = 1;
            usb_read_done();
            note_heap();
        }
        if (!conn) continue;
        tester_run(conn);
        if (pulse_ms && millis() - sent_ms >= pulse_ms) { sent_ms = millis(); conn->transmitter.pulse = true; }
        pump_tx();
    }
}
