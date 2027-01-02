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
#define EP_INTERRUPT 0x0600u
#define STALL 1u
#define NAK   2u
#define VALID 3u

/* Packet memory: the table at 0, then the buffers. */
#define EP0_RX  0x40u
#define EP0_TX  0x80u
#define EP1_TX0 0xC0u
#define EP1_TX1 0x100u
#define EP2_RX  0x140u
#define EP3_TX  0x180u
#define RX64    0x8400u

static const uint8_t device_desc[18] = {
    18, 1, 0x00, 0x02, 2, 0, 0, 64, 0x83, 0x04, 0x41, 0x57, 0x00, 0x02, 1, 2, 3, 1,
};
static const uint8_t config_desc[67] = {
    9, 2, 67, 0, 2, 1, 0, 0x80, 50,
    9, 4, 0, 0, 1, 2, 2, 1, 0,                  /* communication interface */
    5, 0x24, 0x00, 0x10, 0x01,
    5, 0x24, 0x01, 0x00, 1,
    4, 0x24, 0x02, 0x02,
    5, 0x24, 0x06, 0, 1,
    7, 5, 0x83, 3, 8, 0, 16,
    9, 4, 1, 0, 2, 0x0A, 0, 0, 0,               /* data interface */
    7, 5, 0x02, 2, 64, 0, 0,
    7, 5, 0x81, 2, 64, 0, 0,
};
static const uint8_t lang_desc[4] = {4, 3, 0x09, 0x04};
static const char maker[] = "AdHoc", product[] = "AdHoc DSO150";

static uint8_t config, address, dtr;
static volatile uint32_t session;
static const uint8_t *ctl_ptr;
static uint16_t ctl_left;
static uint8_t ctl_zlp, ctl_out;
static uint8_t line_coding[7] = {0x00, 0xC2, 0x01, 0x00, 0, 0, 8};
static uint8_t reply[2 + 2 * 24] __attribute__((aligned(4)));

static uint8_t rx[64] __attribute__((aligned(4)));
static volatile uint32_t rx_len;
static volatile uint8_t tx_flying, tx_ready;     /* EP1: the host has one buffer to take; the other one is filled */
static volatile uint8_t lost;                   /* queued packets of an open port were discarded */
static uint8_t tx_fill;                         /* the one it fills next */
static volatile uint32_t taken_at;              /* millis: the host took a packet, or opened or closed the port */
static volatile uint32_t taken;                 /* packets the host took */

static void stat_tx(int n, uint32_t s) { uint32_t v = USB_EPR(n) & (EP_MASK | 0x0030u); v ^= s << 4;  USB_EPR(n) = v | EP_KEEP; }
static void stat_rx(int n, uint32_t s) { uint32_t v = USB_EPR(n) & (EP_MASK | 0x3000u); v ^= s << 12; USB_EPR(n) = v | EP_KEEP; }
static void clear_ctr_rx(int n) { USB_EPR(n) = (USB_EPR(n) & EP_MASK & ~EP_CTR_RX) | EP_CTR_TX; }
static void clear_ctr_tx(int n) { USB_EPR(n) = (USB_EPR(n) & EP_MASK & ~EP_CTR_TX) | EP_CTR_RX; }
static void clear_toggles(int n) { uint32_t v = USB_EPR(n); USB_EPR(n) = (v & EP_MASK) | (v & (EP_DTOG_RX | EP_DTOG_TX)) | EP_KEEP; }

static void pma_write(uint32_t off, const uint8_t *b, uint32_t n) {
    for (uint32_t i = 0; i < n; i += 2) { uint16_t w; __builtin_memcpy(&w, b + i, 2); PMA(off + i) = w; }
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

/* The IN pipe starts over: the packets that wait in its buffers are gone, and with them a part of the stream of an open
   port. */
static void in_endpoint(void) {
    if (dtr && (tx_flying || tx_ready)) lost = 1;
    clear_toggles(1);
    stat_tx(1, config ? VALID : NAK);           /* NAKs by itself while both toggles are equal */
    tx_flying = tx_ready = 0; tx_fill = 0;
}

static void data_endpoints(void) {
    in_endpoint();
    clear_toggles(2); clear_toggles(3);
    stat_rx(2, config ? VALID : NAK);
    stat_tx(3, NAK);
    rx_len = 0;
}

static void bus_reset(void) {
    USB_BTABLE = 0;
    PMA(0)  = EP0_TX;  PMA(2)  = 0; PMA(4)  = EP0_RX;  PMA(6)  = RX64;
    PMA(8)  = EP1_TX0; PMA(10) = 0; PMA(12) = EP1_TX1; PMA(14) = 0;
    PMA(16) = 0;       PMA(18) = 0; PMA(20) = EP2_RX;  PMA(22) = RX64;
    PMA(24) = EP3_TX;  PMA(26) = 0; PMA(28) = 0;       PMA(30) = 0;
    USB_EPR(0) = EP_CONTROL | 0u;
    USB_EPR(1) = EP_BULK | EP_KIND | 1u;        /* double buffered */
    USB_EPR(2) = EP_BULK | 2u;
    USB_EPR(3) = EP_INTERRUPT | 3u;
    clear_toggles(0); stat_rx(0, VALID); stat_tx(0, NAK);
    config = 0; address = 0; dtr = 0; ctl_left = 0; ctl_zlp = 0; ctl_out = 0;
    data_endpoints();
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
    ctl_left = 0; ctl_zlp = 0; ctl_out = 0;
    const uint8_t type = s[0], request = s[1];
    const uint16_t value = (uint16_t)(s[2] | s[3] << 8), length = (uint16_t)(s[6] | s[7] << 8);
    const uint8_t *data = 0;
    uint32_t len = 0;
    int status = 0;

    if ((type & 0x60) == 0) {
        switch (request) {
        case 0:  reply[0] = 0; reply[1] = 0; data = reply; len = 2; break;                  /* GET_STATUS */
        case 1:                                                                             /* CLEAR_FEATURE */
            if ((type & 0x1F) == 2) {           /* the halt of one pipe: the others go on */
                if ((s[4] & 0x0F) == 1) in_endpoint();
                else if ((s[4] & 0x0F) == 2) { clear_toggles(2); if (!rx_len) stat_rx(2, config ? VALID : NAK); }
                else if ((s[4] & 0x0F) == 3) clear_toggles(3);
            }
            status = 1; break;
        case 3:  status = 1; break;
        case 5:  address = (uint8_t)value; status = 1; break;
        case 6:
            if ((value >> 8) == 1)      { data = device_desc; len = sizeof device_desc; }
            else if ((value >> 8) == 2) { data = config_desc; len = sizeof config_desc; }
            else if ((value >> 8) == 3 && (value & 0xFF) < 4) data = string_desc(value & 0xFF, &len);
            break;
        case 8:  reply[0] = config; data = reply; len = 1; break;
        case 9:  config = (uint8_t)value; data_endpoints(); status = 1; break;
        case 10: reply[0] = 0; data = reply; len = 1; break;
        case 11: status = 1; break;
        }
    } else if ((type & 0x60) == 0x20) {
        if (request == 0x20) {                                                              /* SET_LINE_CODING */
            ctl_out = 1; stat_rx(0, VALID); return;
        }
        if (request == 0x21) { data = line_coding; len = sizeof line_coding; }
        if (request == 0x22) {                                                              /* SET_CONTROL_LINE_STATE */
            uint8_t open = (uint8_t)(value & 1);
            if (open != dtr) {
                dtr = open; session++;
                PMA(10) = PMA(14) = 0;             /* what waits for the host is of no use now: it goes out empty */
                taken_at = millis();
            }
            status = 1;
        }
        if (request == 0x23) status = 1;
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
                    if (ctl_out) { pma_read(EP0_RX, line_coding, sizeof line_coding - 1); ctl_out = 0; PMA(2) = 0; stat_tx(0, VALID); }
                    stat_rx(0, VALID);
                }
            }
        } else if (ep == 1) {
            clear_ctr_tx(1);                                    /* the host took a packet */
            tx_flying = 0;
            taken_at = millis();
            taken++;
            if (tx_ready) { tx_ready = 0; hand_over(); }
        } else if (ep == 2) {
            clear_ctr_rx(2);
            uint32_t n = PMA(22) & 0x3FFu;
            if (n > 64) n = 64;
            pma_read(EP2_RX, rx, n);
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

int usb_open(void) { return config && dtr; }
uint32_t usb_session(void) { return session; }

void usb_flush(void) {
    NVIC_ICER(0) = 1u << 20;
    PMA(10) = PMA(14) = 0;
    lost = 0;
    NVIC_ISER(0) = 1u << 20;
}

int usb_lost(void) {
    if (!lost) return 0;
    lost = 0;
    return 1;
}

uint32_t usb_read(const uint8_t **bytes) {
    *bytes = rx;
    return rx_len;
}

void usb_read_done(void) {
    NVIC_ICER(0) = 1u << 20;
    rx_len = 0;
    if (config) stat_rx(2, VALID);
    NVIC_ISER(0) = 1u << 20;
}

/* The port is closed: does the host still read? A packet of nothing is offered; while such are taken, it does. */
int usb_deaf(void) {
    NVIC_ICER(0) = 1u << 20;
    if (!tx_flying) {
        PMA(tx_fill ? 14u : 10u) = 0;
        tx_fill ^= 1;
        taken_at = millis();
        hand_over();
    }
    NVIC_ISER(0) = 1u << 20;
    return millis() - taken_at >= 20;
}

int usb_pending(void) { return tx_flying; }
uint32_t usb_taken(void) { return taken; }

int usb_tx_free(void) { return config && !tx_ready; }

void usb_send(const uint8_t *bytes, uint32_t n) {
    uint32_t off = tx_fill ? EP1_TX1 : EP1_TX0, count = tx_fill ? 14u : 10u;
    pma_write(off, bytes, n);
    PMA(count) = n;
    NVIC_ICER(0) = 1u << 20;
    tx_fill ^= 1;
    if (tx_flying) tx_ready = 1; else hand_over();
    NVIC_ISER(0) = 1u << 20;
}
