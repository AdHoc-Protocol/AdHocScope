#include "usb.h"
#include "chip.h"
#include <string.h>

#define USB_EPR(n) REG32(0x40005C00u + 4u * (n))
#define USB_CNTR   REG32(0x40005C40u)
#define USB_ISTR   REG32(0x40005C44u)
#define USB_DADDR  REG32(0x40005C4Cu)
#define USB_BTABLE REG32(0x40005C50u)
#define PMA(off)   (*(volatile uint32_t *)(0x40006000u + 2u * (off)))   /* 16 bits in every 32 */

#define ISTR_CTR   0x8000u
#define ISTR_RESET 0x0400u
#define EP_CTR_RX  0x8000u
#define EP_DTOG_RX 0x4000u
#define EP_SETUP   0x0800u
#define EP_KIND    0x0100u
#define EP_CTR_TX  0x0080u
#define EP_DTOG_TX 0x0040u
#define EP_MASK    0x8F8Fu                  /* the bits that are written as they are */
#define EP_KEEP    (EP_CTR_RX | EP_CTR_TX)  /* writing 1 to these changes nothing */
#define EP_BULK      0x0000u
#define EP_CONTROL   0x0200u
#define STALL 1u
#define NAK   2u
#define VALID 3u

/* Packet memory: the table at 0, then the buffers. */
#define EP0_RX  0x40u
#define EP0_TX  0x80u
#define EP1_TX0 0xC0u
#define EP1_TX1 0x100u
#define EP2_RX  0x140u
#define RX64    0x8400u

#define MS_CODE 0x20u                       /* the request by which Windows asks for its own descriptor */

/* The id is the one https://pid.codes keeps for tests: a published instrument asks for one of its own there. */
static const uint8_t device_desc[18] = {
    18, 1, 0x01, 0x02, 0, 0, 0, 64, USB_VID & 0xFF, USB_VID >> 8, USB_PID & 0xFF, USB_PID >> 8, 0x00, 0x03, 1, 2, 3, 1,
};
static const uint8_t config_desc[32] = {
    9, 2, 32, 0, 1, 1, 0, 0x80, 50,
    9, 4, 0, 0, 2, 0xFF, 0, 0, 0,               /* one interface of the vendor's own class */
    7, 5, 0x02, 2, 64, 0, 0,
    7, 5, 0x81, 2, 64, 0, 0,
};

/* Windows binds its WinUSB driver by itself, with nothing to install, to a device that says so: the BOS names the
   Microsoft OS 2.0 descriptor, that one the driver and the class the programs find the instrument by. */
typedef __CHAR16_TYPE__ wide_t;
static const struct __attribute__((packed)) {
    uint16_t length, type;
    uint32_t windows;
    uint16_t total;
    uint16_t id_length, id_type;
    char compatible[8], sub_compatible[8];
    uint16_t reg_length, reg_type, data_type, name_length;
    wide_t name[21];
    uint16_t data_length;
    wide_t data[40];
} ms_desc = {
    10, 0, 0x06030000u, sizeof ms_desc,
    20, 3, "WINUSB", "",
    132, 4, 7, sizeof ms_desc.name,             /* REG_MULTI_SZ */
    u"DeviceInterfaceGUIDs", sizeof ms_desc.data, u"{8E57B9D3-6BCB-42EC-8FB3-399421239050}",
};
_Static_assert(sizeof ms_desc == 162, "the length of the Microsoft descriptor");
static const uint8_t bos_desc[33] = {
    5, 15, 33, 0, 1,
    28, 16, 5, 0,                               /* a capability of a platform: Microsoft OS 2.0 */
    0xDF, 0x60, 0xDD, 0xD8, 0x89, 0x45, 0xC7, 0x4C, 0x9C, 0xD2, 0x65, 0x9D, 0x9E, 0x64, 0x8A, 0x9F,
    0, 0, 3, 6,                                 /* Windows 8.1 and later */
    sizeof ms_desc, 0, MS_CODE, 0,
};
static const uint8_t lang_desc[4] = {4, 3, 0x09, 0x04};
static const char maker[] = "AdHoc", product[] = "AdHoc Blue Pill scope";

static uint8_t config, address, opened;
static volatile uint8_t boot_asked;
static volatile uint8_t rest_ms;                /* the host asked to be left alone, and for how long */
static volatile uint32_t session;
static uint32_t room_session;                   /* the session the room was given in */
static const uint8_t *ctl_ptr;
static uint16_t ctl_left;
static uint8_t ctl_zlp;
static uint8_t reply[2 + 2 * 24] __attribute__((aligned(4)));

static uint8_t rx[64] __attribute__((aligned(4)));
static volatile uint32_t rx_len;
static uint32_t rx_of;                          /* the session the packet in rx came in */
static volatile uint8_t tx_flying, tx_ready;    /* EP1: the host has one buffer to take; the other one is filled */
static uint8_t tx_fill;                         /* the one it fills next */
static volatile uint32_t taken_at;              /* millis: the host took a packet, began or ended a session, or asked for a rest */
static volatile uint32_t taken;                 /* packets the host took */

/* What goes to the host waits in a ring. The program writes it in stretches, packets are cut from it here: at each
   packet the host takes, in the interrupt, so the pipe goes on while the program makes the next stretch. A stretch is
   not cut by the end of the ring: it goes to the bottom, and ring_top says where the one at the top ended. */
static uint8_t ring[USB_TX_RING + 4] __attribute__((aligned(4)));  /* + what pma_write may read past a packet */
static volatile uint16_t ring_in, ring_out, ring_top;             /* where the program writes, what goes next */
static uint8_t owe_empty;                       /* empty packets a new session still sends ahead of its bytes */
static uint8_t drained;                         /* the program had nothing more to write */
static uint8_t last_full;                       /* the last packet was full: an empty one ends the transfer */
static uint32_t short_at;                       /* millis: the last packet short of 64 bytes went */
/* A short packet ends the computer's read. Were one sent each time the ring runs low, the reads waiting there would
   hold a packet or two each, and a pause of its program of a few milliseconds would stop the line. So one in this many
   milliseconds, and the bytes wait for it. */
#define SHORT_EVERY_MS 4u

static void stat_tx(int n, uint32_t s) { uint32_t v = USB_EPR(n) & (EP_MASK | 0x0030u); v ^= s << 4;  USB_EPR(n) = v | EP_KEEP; }
static void stat_rx(int n, uint32_t s) { uint32_t v = USB_EPR(n) & (EP_MASK | 0x3000u); v ^= s << 12; USB_EPR(n) = v | EP_KEEP; }
static void clear_ctr_rx(int n) { USB_EPR(n) = (USB_EPR(n) & EP_MASK & ~EP_CTR_RX) | EP_CTR_TX; }
static void clear_ctr_tx(int n) { USB_EPR(n) = (USB_EPR(n) & EP_MASK & ~EP_CTR_TX) | EP_CTR_RX; }
static void clear_toggles(int n) { uint32_t v = USB_EPR(n); USB_EPR(n) = (v & EP_MASK) | (v & (EP_DTOG_RX | EP_DTOG_TX)) | EP_KEEP; }

/* Two halves of the packet memory at a time, from a word at any address. It may write up to 3 bytes past n, within the
   64 of the buffer. */
typedef uint32_t __attribute__((may_alias, aligned(1))) uword_t;
static void pma_write(uint32_t off, const uint8_t *b, uint32_t n) {
    const uword_t *w = (const uword_t *)(const void *)b;
    volatile uint32_t *p = &PMA(off);
    for (uint32_t i = (n + 3u) / 4u; i; i--, p += 2) {
        const uint32_t two = *w++;
        p[0] = two;                                     /* the upper half of a word goes nowhere */
        p[1] = two >> 16;
    }
}
static void pma_read(uint32_t off, uint8_t *b, uint32_t n) {
    for (uint32_t i = 0; i < n; i += 2) { uint16_t w = (uint16_t)PMA(off + i); __builtin_memcpy(b + i, &w, 2); }
}

/* Double buffering: the program fills the buffer SW_BUF names ( the DTOG_RX bit of a transmitting endpoint ); turning
   SW_BUF gives it to the hardware. It may be turned once for each packet the host takes. */
static void hand_over(void) {
    tx_flying = 1;
    USB_EPR(1) = (USB_EPR(1) & EP_MASK) | EP_KEEP | EP_DTOG_RX;
}

static void ring_anew(void) { ring_in = ring_out = ring_top = 0; drained = 0; last_full = 0; }

/* One packet into the buffer that is free. */
static void put(const uint8_t *from, uint32_t n) {
    pma_write(tx_fill ? EP1_TX1 : EP1_TX0, from, n);
    PMA(tx_fill ? 14u : 10u) = n;
    tx_fill ^= 1;
    last_full = n == 64;
    if (n < 64) short_at = millis();
    if (tx_flying) tx_ready = 1; else hand_over();
}

/* The free buffers are filled from the ring. Called in the interrupt of the USB, or with it held off. */
static void feed(void) {
    while (config && opened && !tx_ready && !rest_ms) {
        /* Once the computer has found the board anew, the second packet of the first session reaches a program empty:
           both first ones are empty, so no byte is lost with it. */
        if (owe_empty) { owe_empty--; put(ring, 0); continue; }
        const uint32_t in = ring_in;
        uint32_t out = ring_out;
        if (in < out && out == ring_top) ring_out = (uint16_t)(out = 0);
        uint32_t n = (in >= out ? in : ring_top) - out;        /* what lies in one stretch */
        const uint32_t under = in < out ? in : 0;               /* what waits at the bottom behind it */
        if (n >= 64) { put(ring + out, 64); ring_out = (uint16_t)(out + 64); continue; }
        /* less than a packet: not while one is on its way, and not right after a short one */
        if (n + under < 64 && (tx_flying || millis() - short_at < SHORT_EVERY_MS)) return;
        if (!(n + under)) {
            if (last_full && drained) put(ring, 0);
            return;
        }
        if (!under) {
            put(ring + out, n);
            ring_out = (uint16_t)(out + n);
        } else {                                                /* a packet over the top of the ring */
            uint8_t joined[64] __attribute__((aligned(4)));
            const uint32_t m = under < 64 - n ? under : 64 - n;
            memcpy(joined, ring + out, n);
            memcpy(joined + n, ring, m);
            put(joined, n + m);
            ring_out = (uint16_t)m;
        }
    }
}

/* Nothing of what was said goes any more: the ring is emptied and the packets already in the packet memory go out
   empty. In the interrupt of the USB, or with it held off. */
static void tx_flush(void) {
    PMA(10) = PMA(14) = 0;
    ring_anew();
}

/* One data endpoint as new: its toggles and what waited in it. */
static void endpoint_anew(uint32_t address_of) {
    if (address_of == 0x81u) {
        /* A program that resets the pipe while a session runs loses the packets armed in it. A plain stream with a hole
           in it cannot be followed: the session is over. */
        const uint32_t armed = tx_ready ? PMA(10) | PMA(14) : tx_flying ? PMA(tx_fill ? 10u : 14u) : 0;
        if (opened && (armed & 0x3FFu)) { opened = 0; session++; tx_flush(); }
        /* A double buffered endpoint NAKs by itself while its two buffer bits are equal, and its status then reads as
           NAK though VALID is what is set. A status is written by toggling what is read, so here it is written with
           the double buffering off: otherwise every other CLEAR_FEATURE leaves the endpoint mute. */
        USB_EPR(1) = (USB_EPR(1) & EP_MASK & ~EP_KIND) | EP_KEEP;
        clear_toggles(1);
        stat_tx(1, config ? VALID : NAK);
        USB_EPR(1) = (USB_EPR(1) & EP_MASK) | EP_KIND | EP_KEEP;
        tx_flying = tx_ready = 0; tx_fill = 0;
    } else if (address_of == 0x02u) {
        clear_toggles(2);
        /* a packet the program still holds stays: usb_read_done() admits the next one */
        if (!rx_len) stat_rx(2, config ? VALID : NAK);
    }
}

static void data_endpoints(void) {
    endpoint_anew(0x81u);
    endpoint_anew(0x02u);
}

static void bus_reset(void) {
    USB_BTABLE = 0;
    PMA(0)  = EP0_TX;  PMA(2)  = 0; PMA(4)  = EP0_RX;  PMA(6)  = RX64;
    PMA(8)  = EP1_TX0; PMA(10) = 0; PMA(12) = EP1_TX1; PMA(14) = 0;
    PMA(16) = 0;       PMA(18) = 0; PMA(20) = EP2_RX;  PMA(22) = RX64;
    USB_EPR(0) = EP_CONTROL | 0u;
    USB_EPR(1) = EP_BULK | EP_KIND | 1u;        /* double buffered */
    USB_EPR(2) = EP_BULK | 2u;
    clear_toggles(0); stat_rx(0, VALID); stat_tx(0, NAK);
    if (opened) session++;                      /* the session is over: what the program still writes is not sent */
    config = 0; address = 0; opened = 0; rest_ms = 0; ctl_left = 0; ctl_zlp = 0;
    data_endpoints();
    ring_anew();
    USB_DADDR = 0x80u;
}

static void ctl_send(void) {
    uint32_t n = ctl_left > 64 ? 64 : ctl_left;
    pma_write(EP0_TX, ctl_ptr, n);
    PMA(2) = n;
    ctl_ptr += n;
    ctl_left = (uint16_t)(ctl_left - n);
    if (n < 64) ctl_zlp = 0;
    stat_tx(0, VALID);
}

static const uint8_t *string_desc(uint32_t index, uint32_t *len) {
    if (index == 0) { *len = sizeof lang_desc; return lang_desc; }
    uint32_t n = 0;
    if (index == 3) {                           /* the serial number: the unique id of the chip */
        for (int w = 2; w >= 1; w--)
            for (int s = 28; s >= 0 && n < 16; s -= 4) {
                reply[2 + 2 * n] = "0123456789ABCDEF"[(CHIP_UID[w] >> s) & 15u];
                reply[3 + 2 * n] = 0;
                n++;
            }
    } else {
        const char *t = index == 1 ? maker : product;
        for (; t[n] && n < 24; n++) { reply[2 + 2 * n] = (uint8_t)t[n]; reply[3 + 2 * n] = 0; }
    }
    reply[0] = (uint8_t)(2 + 2 * n);
    reply[1] = 3;
    *len = reply[0];
    return reply;
}

static void setup(void) {
    uint8_t s[8] __attribute__((aligned(4)));
    pma_read(EP0_RX, s, 8);
    clear_ctr_rx(0);
    ctl_left = 0; ctl_zlp = 0;
    const uint8_t type = s[0], request = s[1];
    const uint16_t value = (uint16_t)(s[2] | s[3] << 8), length = (uint16_t)(s[6] | s[7] << 8);
    const uint8_t *data = 0;
    uint32_t len = 0;
    int status = 0;

    if ((type & 0x60) == 0) {
        switch (request) {
        case 0:  reply[0] = 0; reply[1] = 0; data = reply; len = 2; break;                  /* GET_STATUS */
        case 1:                                                                             /* CLEAR_FEATURE */
            if ((type & 0x1F) == 2) endpoint_anew(s[4]);
            status = 1; break;
        case 3:  status = 1; break;
        case 5:  address = (uint8_t)value; status = 1; break;
        case 6:
            if ((value >> 8) == 1)      { data = device_desc; len = sizeof device_desc; }
            else if ((value >> 8) == 2) { data = config_desc; len = sizeof config_desc; }
            else if ((value >> 8) == 3 && (value & 0xFF) < 4) data = string_desc(value & 0xFF, &len);
            else if ((value >> 8) == 15) { data = bos_desc; len = sizeof bos_desc; }
            break;
        case 8:  reply[0] = config; data = reply; len = 1; break;
        case 9:                                                                             /* SET_CONFIGURATION */
            if (opened) { opened = 0; session++; }                  /* the endpoints anew: the session is over */
            config = (uint8_t)value; data_endpoints(); status = 1; break;
        case 10: reply[0] = 0; data = reply; len = 1; break;
        case 11: status = 1; break;
        }
    } else if ((type & 0x60) == 0x40) {
        if ((type & 0x1F) == 0 && request == MS_CODE && s[4] == 7) { data = (const uint8_t *)&ms_desc; len = sizeof ms_desc; }
        else if ((type & 0x1F) == 1 && request == USB_REQ_OPEN) {
            const uint8_t open = (uint8_t)(value & 1);
            if (open || opened) {                   /* every opening begins a session, also one with no closing before */
                opened = open; session++;
                rest_ms = 0;
                tx_flush();                        /* nothing of the session before may follow */
                /* A packet of the host that came before this request and was not looked at yet is of the session before:
                   the endpoint 0 is served first, so it would be taken for one of the new session. */
                if (USB_EPR(2) & EP_CTR_RX) { clear_ctr_rx(2); stat_rx(2, VALID); }
                owe_empty = open ? 2 : 0;
                taken_at = millis();
            }
            status = 1;
        } else if ((type & 0x1F) == 1 && request == USB_REQ_BOOT) {
            boot_asked = 1;
            status = 1;
        } else if ((type & 0x1F) == 1 && request == USB_REQ_REST) {
            rest_ms = (uint8_t)(value > 200 ? 200 : value ? value : 1);
            taken_at = millis();
            status = 1;
        }
    }

    if (data && (type & 0x80)) {
        ctl_ptr = data;
        ctl_left = (uint16_t)(len < length ? len : length);
        ctl_zlp = (uint8_t)(len < length && (len % 64) == 0);
        ctl_send();
        stat_rx(0, VALID);
    } else if (status) {
        PMA(2) = 0; stat_tx(0, VALID); stat_rx(0, VALID);
    } else {
        stat_tx(0, STALL); stat_rx(0, VALID);
    }
}

void USB_LP_IRQHandler(void) {
    uint32_t is = USB_ISTR;
    if (is & ISTR_RESET) { USB_ISTR = (uint16_t)~ISTR_RESET; bus_reset(); }
    USB_ISTR = (uint16_t)~0x6700u;                              /* PMAOVR, ERR, ESOF, SOF */
    while ((is = USB_ISTR) & ISTR_CTR) {
        uint32_t ep = is & 0xFu, v = USB_EPR(ep);
        if (ep == 0) {
            if (v & EP_CTR_TX) {
                clear_ctr_tx(0);
                if (address) { USB_DADDR = 0x80u | address; address = 0; }
                if (ctl_left || ctl_zlp) ctl_send();
            }
            if (v & EP_CTR_RX) {
                if (v & EP_SETUP) setup();
                else {
                    clear_ctr_rx(0);
                    stat_rx(0, VALID);
                }
            }
        } else if (ep == 1) {
            clear_ctr_tx(1);                                    /* the host took a packet */
            tx_flying = 0;
            taken_at = millis();
            taken++;
            if (tx_ready) { tx_ready = 0; hand_over(); }
            feed();
        } else if (ep == 2) {
            clear_ctr_rx(2);
            uint32_t n = PMA(22) & 0x3FFu;
            if (n > 64) n = 64;
            pma_read(EP2_RX, rx, n);
            rx_of = session;
            rx_len = n;                                         /* stays NAKed until usb_read_done() */
            if (!n) stat_rx(2, VALID);
        } else {
            clear_ctr_tx((int)ep); clear_ctr_rx((int)ep);
        }
    }
}

void usb_init(void) {
    RCC_APB2ENR |= 1u << 2;                                     /* GPIOA */
    /* The Blue Pill has a fixed pull-up on D+: hold the line low for a while, so the host takes it for a new device.
       The pin is free only while the USB transceiver is powered down: so this is a new start for the host also when
       called again. */
    NVIC_ICER(0) = 1u << 20;
    RCC_APB1ENR |= 1u << 23;
    USB_CNTR = 3u;                                              /* held in reset, powered down */
    RCC_APB1ENR &= ~(1u << 23);
    pin_mode(GPIOA, 12, PIN_OUT);
    GPIO_BSRR(GPIOA) = 1u << (12 + 16);
    for (uint32_t t0 = millis(); millis() - t0 < 10; ) { }
    pin_mode(GPIOA, 12, PIN_FLOATING);
    RCC_APB1ENR |= 1u << 23;
    USB_CNTR = 1u;                                              /* powered, held in reset */
    for (volatile int i = 0; i < 100; i++) { }                  /* 1 us for the analog part */
    USB_CNTR = 0u;
    USB_ISTR = 0u;
    bus_reset();
    NVIC_IPR(20) = 0x80;                                        /* below the trigger and the reducer */
    NVIC_ISER(0) = 1u << 20;
    USB_CNTR = 0x8400u;                                         /* CTRM, RESETM */
}

int usb_open(void) { return config && opened; }
int usb_wants_boot(void) { return boot_asked; }
uint32_t usb_session(void) { return session; }

uint32_t usb_read(uint32_t of, const uint8_t **bytes) {
    *bytes = rx;
    const uint32_t n = rx_len;
    if (!n) return 0;
    if (rx_of == of) return n;
    if (rx_of != session) usb_read_done();             /* of a session that has ended; else of one not yet opened */
    return 0;
}

void usb_read_done(void) {
    NVIC_ICER(0) = 1u << 20;
    rx_len = 0;
    if (config) stat_rx(2, VALID);
    NVIC_ISER(0) = 1u << 20;
}

/* The host asked for a rest: it starts no new read, and each one still waiting is ended by a packet of nothing. Once
   such a packet is left untaken, the host has stopped. */
uint32_t usb_rest(void) {
    if (!rest_ms) return 0;
    uint32_t got = 0;
    NVIC_ICER(0) = 1u << 20;
    if (!tx_flying) {
        PMA(tx_fill ? 14u : 10u) = 0;
        tx_fill ^= 1;
        taken_at = millis();
        hand_over();
    }
    if (millis() - taken_at >= 3) { got = rest_ms; rest_ms = 0; }     /* a host with a read waiting takes it at once */
    NVIC_ISER(0) = 1u << 20;
    return got;
}

int usb_pending(void) { return tx_flying; }
uint32_t usb_taken(void) { return taken; }

void usb_tx_drop(uint32_t of) {
    NVIC_ICER(0) = 1u << 20;
    if (session == of) tx_flush();
    NVIC_ISER(0) = 1u << 20;
}

uint8_t *usb_tx_space(uint32_t *room) {
    uint8_t *at = 0;
    NVIC_ICER(0) = 1u << 20;
    room_session = session;
    if (config && opened) {
        if (ring_in == ring_out) ring_in = ring_out = ring_top = 0;     /* empty: the whole ring in one stretch */
        uint32_t in = ring_in;
        const uint32_t out = ring_out;
        if (in >= out && USB_TX_RING - in < USB_TX_LEAST && out > USB_TX_LEAST) {
            ring_top = (uint16_t)in;                /* too little at the top: on from the bottom */
            ring_in = (uint16_t)(in = 0);
        }
        const uint32_t free = in >= out ? USB_TX_RING - in : out - 1 - in;
        if (free >= USB_TX_LEAST) { at = ring + in; *room = free; }
    }
    NVIC_ISER(0) = 1u << 20;
    return at;
}

uint32_t usb_tx_free(void) {
    const uint32_t in = ring_in, out = ring_out;           /* the interrupt only moves `out` on: more room, not less */
    if (in == out) return USB_TX_RING - USB_TX_LEAST;      /* what is left of a stretch below USB_TX_LEAST is not used */
    if (in < out) return out - 1 - in > USB_TX_LEAST ? out - 1 - in - USB_TX_LEAST : 0;
    const uint32_t top = USB_TX_RING - in, bottom = out - 1;
    return (top > USB_TX_LEAST ? top - USB_TX_LEAST : 0) + (bottom > USB_TX_LEAST ? bottom - USB_TX_LEAST : 0);
}

void usb_tx_commit(uint32_t n) {
    NVIC_ICER(0) = 1u << 20;
    if (room_session == session) {                  /* else another reader has come: these bytes are not its */
        ring_in = (uint16_t)(ring_in + n);
        drained = 0;
        feed();
    }
    NVIC_ISER(0) = 1u << 20;
}

void usb_tx_kick(int nothing_more) {
    NVIC_ICER(0) = 1u << 20;
    drained = (uint8_t)nothing_more;
    feed();
    NVIC_ISER(0) = 1u << 20;
}
