#include "usb.h"
#include "chip.h"
#include "clock.h"

#define USB_EPR(n) REG32(0x40005C00u + 4u * (n))
#define USB_CNTR   REG32(0x40005C40u)
#define USB_ISTR   REG32(0x40005C44u)
#define USB_DADDR  REG32(0x40005C4Cu)
#define USB_BTABLE REG32(0x40005C50u)
#define USB_BCDR   REG32(0x40005C58u)
#define PMA(off)   REG16(0x40006000u + (off))             /* 16-bit words, byte offsets */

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

/* The id is one https://pid.codes keeps for tests: a published instrument asks for one of its own there. */
static const uint8_t device_desc[18] = {
    18, 1, 0x01, 0x02, 0, 0, 0, 64, USB_VID & 0xFF, USB_VID >> 8, USB_PID & 0xFF, USB_PID >> 8, 0x00, 0x01, 1, 2, 3, 1,
};
static const uint8_t config_desc[32] = {
    9, 2, 32, 0, 1, 1, 0, 0x80, 250,            /* up to 500 mA: the chip driven hard with all analog parts */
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
    u"DeviceInterfaceGUIDs", sizeof ms_desc.data, u"{8B2F6C1A-4D7E-4A53-9C0B-2E1F7A9D5C34}",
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
static const char maker[] = "AdHoc", product[] = "AdHoc G431 oscilloscope";

static uint8_t config, address, opened;
static volatile uint32_t session;
static uint32_t room_session;            /* the session the room was given in */
static volatile uint8_t boot_asked;
static const uint8_t *ctl_ptr;
static uint16_t ctl_left;
static uint8_t ctl_zlp;
static uint8_t reply[2 + 2 * 24] __attribute__((aligned(4)));

static uint8_t rx[64] __attribute__((aligned(4)));
static volatile uint32_t rx_len;
static uint32_t rx_of;                          /* the session the packet in rx came in */
/* Packets on their way out: the program fills them, the interrupt carries them to the packet memory. The two buffers of
   the endpoint alone last some 100 us, less than the program may spend packing a chunk of the stream. */
#define TX_PACKETS 8u
static uint8_t tx_queue[TX_PACKETS][64] __attribute__((aligned(4)));
static uint8_t tx_length[TX_PACKETS];
static volatile uint32_t tx_put, tx_taken;      /* free running: put - taken wait */
static volatile uint8_t tx_flying, tx_ready;    /* EP1: the host has one buffer to take; the other one is filled */
static uint8_t tx_fill;                         /* the one that is filled next */

static void stat_tx(int n, uint32_t s) { uint32_t v = USB_EPR(n) & (EP_MASK | 0x0030u); v ^= s << 4;  USB_EPR(n) = v | EP_KEEP; }
static void stat_rx(int n, uint32_t s) { uint32_t v = USB_EPR(n) & (EP_MASK | 0x3000u); v ^= s << 12; USB_EPR(n) = v | EP_KEEP; }
static void clear_ctr_rx(int n) { USB_EPR(n) = (USB_EPR(n) & EP_MASK & ~EP_CTR_RX) | EP_CTR_TX; }
static void clear_ctr_tx(int n) { USB_EPR(n) = (USB_EPR(n) & EP_MASK & ~EP_CTR_TX) | EP_CTR_RX; }
static void clear_toggles(int n) { uint32_t v = USB_EPR(n); USB_EPR(n) = (v & EP_MASK) | (v & (EP_DTOG_RX | EP_DTOG_TX)) | EP_KEEP; }

/* The packet memory takes halfwords; the program loads words. b is a slot of the queue or a descriptor. */
static void pma_write(uint32_t off, const uint8_t *b, uint32_t n) {
    uint32_t i = 0;
    for (; i + 4u <= n; i += 4) {
        uint32_t w;
        __builtin_memcpy(&w, b + i, 4);
        PMA(off + i) = (uint16_t)w;
        PMA(off + i + 2u) = (uint16_t)(w >> 16);
    }
    for (; i < n; i += 2) { uint16_t w; __builtin_memcpy(&w, b + i, 2); PMA(off + i) = w; }
}
static void pma_read(uint32_t off, uint8_t *b, uint32_t n) {
    for (uint32_t i = 0; i < n; i += 2) { uint16_t w = PMA(off + i); __builtin_memcpy(b + i, &w, 2); }
}

/* Double buffering: the program fills the buffer SW_BUF names ( the DTOG_RX bit of a transmitting endpoint ); turning
   SW_BUF gives it to the hardware. It may be turned once for each packet the host takes. */
static void hand_over(void) {
    tx_flying = 1;
    USB_EPR(1) = (USB_EPR(1) & EP_MASK) | EP_KEEP | EP_DTOG_RX;
}

/* What waits goes to the free buffers of the endpoint. Under the interrupt, or with it off. */
static void feed(void) {
    while (!tx_ready && tx_put != tx_taken) {
        const uint32_t slot = tx_taken % TX_PACKETS, n = tx_length[slot];
        pma_write(tx_fill ? EP1_TX1 : EP1_TX0, tx_queue[slot], n);
        PMA(tx_fill ? 14u : 10u) = (uint16_t)n;
        tx_taken++;
        tx_fill ^= 1;
        if (tx_flying) tx_ready = 1; else hand_over();
    }
}

/* Nothing of what was said goes any more: the queue is emptied and the packets already in the packet memory go out
   empty. In the interrupt of the USB, or with it held off. */
static void tx_flush(void) {
    PMA(10) = PMA(14) = 0;
    tx_taken = tx_put;
}

/* One data endpoint as new: its toggles and what waited in it. */
static void endpoint_anew(uint32_t address_of) {
    if (address_of == 0x81u) {
        /* A program that resets the pipe while a session runs loses what was armed and queued. A plain stream with a hole
           in it cannot be followed: the session is over. */
        const uint32_t armed = tx_ready ? PMA(10) | PMA(14) : tx_flying ? PMA(tx_fill ? 10u : 14u) : 0;
        if (opened && ((armed & 0x3FFu) || tx_put != tx_taken)) { opened = 0; session++; tx_flush(); }
        /* A double buffered endpoint NAKs by itself while its two buffer bits are equal, and its status then reads as
           NAK though VALID is what is set. A status is written by toggling what is read, so here it is written with
           the double buffering off: otherwise every other CLEAR_FEATURE leaves the endpoint mute. */
        USB_EPR(1) = (USB_EPR(1) & EP_MASK & ~EP_KIND) | EP_KEEP;
        clear_toggles(1);
        stat_tx(1, config ? VALID : NAK);
        USB_EPR(1) = (USB_EPR(1) & EP_MASK) | EP_KIND | EP_KEEP;
        tx_flying = tx_ready = 0; tx_fill = 0; tx_taken = tx_put;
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
    config = 0; address = 0; opened = 0; ctl_left = 0; ctl_zlp = 0;
    data_endpoints();
    USB_DADDR = 0x80u;
}

static void ctl_send(void) {
    uint32_t n = ctl_left > 64 ? 64 : ctl_left;
    pma_write(EP0_TX, ctl_ptr, n);
    PMA(2) = (uint16_t)n;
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
                tx_flush();                        /* nothing of the session before may follow */
                /* A packet of the host that came before this request and was not looked at yet is of the session before:
                   the endpoint 0 is served first, so it would be taken for one of the new session. */
                if (USB_EPR(2) & EP_CTR_RX) { clear_ctr_rx(2); stat_rx(2, VALID); }
            }
            status = 1;
        } else if ((type & 0x1F) == 1 && request == USB_REQ_BOOT) {
            boot_asked = 1;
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
    if (is & ISTR_RESET) { USB_ISTR = ~ISTR_RESET & 0xFFFFu; bus_reset(); }
    USB_ISTR = ~0x7B00u & 0xFFFFu;                              /* PMAOVR, ERR, SUSP, ESOF, SOF, L1REQ */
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
    nvic_disable(IRQ_USB_LP);
    RCC_APB1ENR1 |= 1u << 23;
    (void)RCC_APB1ENR1;
    USB_BCDR &= ~(1u << 15);                                    /* no pull-up: the host sees the device leave */
    USB_CNTR = 3u;                                              /* held in reset, powered down */
    for (const uint32_t t0 = millis(); millis() - t0 < 20; ) { }
    USB_CNTR = 1u;                                              /* powered, held in reset */
    delay_us(2);                                                /* the analog part starts */
    USB_CNTR = 0u;
    USB_ISTR = 0u;
    bus_reset();
    nvic_priority(IRQ_USB_LP, 0x80);                            /* below the acquisition */
    nvic_enable(IRQ_USB_LP);
    USB_CNTR = 0x8400u;                                         /* CTRM, RESETM */
    USB_BCDR |= 1u << 15;                                       /* the pull-up of D+ inside the chip */
}

int usb_open(void) { return config && opened; }
uint32_t usb_session(void) { return session; }
int usb_wants_bootloader(void) { return boot_asked; }

uint32_t usb_read(uint32_t of, const uint8_t **bytes) {
    *bytes = rx;
    const uint32_t n = rx_len;
    if (!n) return 0;
    if (rx_of == of) return n;
    if (rx_of != session) usb_read_done();             /* of a session that has ended; else of one not yet opened */
    return 0;
}

void usb_read_done(void) {
    nvic_disable(IRQ_USB_LP);
    rx_len = 0;
    if (config) stat_rx(2, VALID);
    nvic_enable(IRQ_USB_LP);
}

/* The free slots of the queue that lie one after another: the transmitter fills them in one call. */
uint8_t *usb_tx_room(uint32_t *size) {
    room_session = session;
    uint32_t slots = TX_PACKETS - (tx_put - tx_taken);
    const uint32_t at = tx_put % TX_PACKETS;
    if (slots > TX_PACKETS - at) slots = TX_PACKETS - at;
    *size = slots * 64u;
    return config && opened && slots ? tx_queue[at] : 0;
}

void usb_tx_drop(uint32_t of) {
    nvic_disable(IRQ_USB_LP);
    if (session == of) tx_flush();
    nvic_enable(IRQ_USB_LP);
}

/* n bytes written there go as full packets and, when a rest is left, a short one; 0 - an empty packet. */
void usb_send(uint32_t n) {
    uint32_t at = tx_put, left = n;
    do {
        const uint32_t some = left < 64u ? left : 64u;
        tx_length[at++ % TX_PACKETS] = (uint8_t)some;
        left -= some;
    } while (left);
    nvic_disable(IRQ_USB_LP);
    if (room_session == session) tx_put = at;          /* else another reader has come: these bytes are not its */
    feed();
    nvic_enable(IRQ_USB_LP);
}
