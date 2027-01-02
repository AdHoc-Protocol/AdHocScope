/* See usb_cdc.h. EP0 control, EP1 bulk in and out ( the data ), EP2 interrupt in ( CDC notifications, unused ). */
#include "usb_cdc.h"
#include "at32f403a_407.h"

#define ISTR_CTR   0x8000u
#define ISTR_WKUP  0x1000u
#define ISTR_SUSP  0x0800u
#define ISTR_RESET 0x0400u

#define USB_RXTC         0x8000u
#define USB_TXTC         0x0080u
#define USB_EPT_BIT_MASK 0x8F8Fu                /* the bits that are not toggled by writing one */
#include "usb_ept_flags.h"
#define EP_SETUP   0x0800u
#define EP_CONTROL 0x0200u
#define EP_INTERRUPT 0x0600u
#define ST_STALL 1u
#define ST_NAK   2u
#define ST_VALID 3u
#define RX64     0x8400u                        /* COUNT_RX: room for 64 bytes */
#define CNTR_IRQS 0x9C00u                       /* transfer, wake-up, suspend, reset */

/* Packet memory: 16-bit words at a 32-bit stride. The buffer table, then the buffers. */
#ifndef PMA_BASE
#define PMA_BASE  0x40006000u                   /* tests/test_usb_cdc.c points it at its own array */
#endif
#define PMA(at)   (*(volatile uint32_t *)(PMA_BASE + 2u * (at)))
#define EP0_TX 0x40u
#define EP0_RX 0x80u
#define EP1_TX 0xC0u
#define EP1_RX 0x100u
#define EP2_TX 0x140u

static const uint8_t device_descriptor[18] = {
    18, 1, 0x00, 0x02, 0x02, 0x00, 0x00, 64,    /* USB 2.0, class CDC */
    0x3C, 0x2E, 0x40, 0x57, 0x00, 0x02,         /* 2E3C:5740 */
    1, 2, 3, 1,
};
static const uint8_t configuration_descriptor[67] = {
    9, 2, 67, 0, 2, 1, 0, 0x80, 50,             /* 2 interfaces, bus powered, 100 mA */
    9, 4, 0, 0, 1, 0x02, 0x02, 0x00, 0,         /* interface 0: CDC communication, ACM */
    5, 0x24, 0x00, 0x10, 0x01,                  /* header */
    5, 0x24, 0x01, 0x00, 1,                     /* call management: data interface 1 */
    4, 0x24, 0x02, 0x02,                        /* ACM: line coding and control line state */
    5, 0x24, 0x06, 0, 1,                        /* union */
    7, 5, 0x82, 3, 8, 0, 255,                   /* EP 0x82 interrupt in */
    9, 4, 1, 0, 2, 0x0A, 0, 0, 0,               /* interface 1: CDC data */
    7, 5, 0x01, 2, 64, 0, 0,                    /* EP 0x01 bulk out */
    7, 5, 0x81, 2, 64, 0, 0,                    /* EP 0x81 bulk in */
};

static uint8_t line_coding[7] = { 0x00, 0xC2, 0x01, 0x00, 0, 0, 8 };    /* 115200 8N1 */
static volatile uint8_t configured, suspended, tx_busy, rx_full;
static uint8_t new_address, control_out;        /* bytes of the data stage still expected */
static const uint8_t *control_from;
static uint16_t control_left;
static uint8_t control_zlp;
static uint8_t control_reply[2u + 2u * 24u];    /* string descriptors and short answers */

static void ep_set_tx(int n, uint32_t s) { uint32_t v = USB->ept[n] & (USB_EPT_BIT_MASK | 0x0030u); v ^= s << 4; USB->ept[n] = v | 0x8080u; }
static void ep_set_rx(int n, uint32_t s) { uint32_t v = USB->ept[n] & (USB_EPT_BIT_MASK | 0x3000u); v ^= s << 12; USB->ept[n] = v | 0x8080u; }
static void ep_clear_data_toggle(int n, uint32_t bits) { uint32_t v = USB->ept[n]; USB->ept[n] = (v & USB_EPT_BIT_MASK) | (v & bits) | 0x8080u; }

/* The caller's bytes four at a time, at any alignment ( the core loads and stores unaligned words ): two words of
   the packet memory each. `at` is even. */
typedef struct __attribute__((packed, may_alias)) { uint32_t w; } loose_t;

static void pma_write(uint32_t at, const uint8_t *from, uint32_t n)
{
    volatile uint32_t *to = &PMA(at);
    for (; n >= 4u; n -= 4u, from += 4, to += 2) {
        uint32_t w = ((const loose_t *)from)->w;
        to[0] = w & 0xFFFFu;
        to[1] = w >> 16;
    }
    if (n >= 2u) { *to++ = (uint32_t)from[0] | (uint32_t)from[1] << 8; from += 2; n -= 2u; }
    if (n) *to = from[0];
}

static void pma_read(uint32_t at, uint8_t *to, uint32_t n)
{
    const volatile uint32_t *from = &PMA(at);
    for (; n >= 4u; n -= 4u, to += 4, from += 2)
        ((loose_t *)to)->w = (from[0] & 0xFFFFu) | from[1] << 16;
    if (n >= 2u) { uint32_t w = *from++; to[0] = (uint8_t)w; to[1] = (uint8_t)(w >> 8); to += 2; n -= 2u; }
    if (n) to[0] = (uint8_t)*from;
}

static uint32_t pma_received(int ep, uint32_t most)
{
    uint32_t n = PMA((uint32_t)ep * 8u + 6u) & 0x3FFu;
    return n > most ? most : n;
}

static void bus_reset(void)
{
    if (configured) usb_cdc_dtr(false);         /* bytes on the way are gone: the port is not open until DTR says so */
    USB->buftbl = 0;
    PMA(0) = EP0_TX;  PMA(2) = 0;  PMA(4) = EP0_RX;  PMA(6) = RX64;
    PMA(8) = EP1_TX;  PMA(10) = 0; PMA(12) = EP1_RX; PMA(14) = RX64;
    PMA(16) = EP2_TX; PMA(18) = 0; PMA(20) = 0;      PMA(22) = 0;
    USB->ept[0] = EP_CONTROL;
    ep_clear_data_toggle(0, 0); ep_set_rx(0, ST_VALID); ep_set_tx(0, ST_NAK);
    USB->ept[1] = 1u;                           /* bulk, address 1 */
    ep_clear_data_toggle(1, 0); ep_set_rx(1, ST_VALID); ep_set_tx(1, ST_NAK);
    USB->ept[2] = EP_INTERRUPT | 2u;
    ep_clear_data_toggle(2, 0); ep_set_tx(2, ST_NAK);
    USB->devaddr = 0x80u;                       /* enabled, address 0 */
    configured = tx_busy = rx_full = new_address = control_out = control_zlp = 0;
    control_left = 0;
    suspended = 0;
}

static void control_send(void)
{
    uint16_t n = control_left > 64 ? 64 : control_left;
    pma_write(EP0_TX, control_from, n);
    PMA(2) = n;
    control_from += n;
    control_left = (uint16_t)(control_left - n);
    if (n < 64) control_zlp = 0;                /* a short packet ends the transfer */
    ep_set_tx(0, ST_VALID);
}

static uint16_t text_descriptor(const char *s)
{
    uint32_t n = 0;
    for (; s[n] && n < 24u; n++) { control_reply[2 + 2 * n] = (uint8_t)s[n]; control_reply[3 + 2 * n] = 0; }
    control_reply[0] = (uint8_t)(2 + 2 * n);
    control_reply[1] = 3;
    return control_reply[0];
}

/* The chip's own number, so the host keeps the same port name. */
static uint16_t serial_descriptor(void)
{
    const volatile uint32_t *id = (const volatile uint32_t *)0x1FFFF7E8u;
    uint32_t a = id[0] + id[2], b = id[1];
    char s[13];
    for (int i = 0; i < 8; i++) s[i] = "0123456789ABCDEF"[a >> (28 - 4 * i) & 15u];
    for (int i = 0; i < 4; i++) s[8 + i] = "0123456789ABCDEF"[b >> (28 - 4 * i) & 15u];
    s[12] = 0;
    return text_descriptor(s);
}

/* Answers one setup packet: -1 stall, 0 status only, n > 0 the data to return from `control_from`. */
static int control_request(const uint8_t *s)
{
    uint8_t type = s[0], request = s[1];
    uint16_t value = (uint16_t)(s[2] | s[3] << 8), index = (uint16_t)(s[4] | s[5] << 8);
    uint16_t length = (uint16_t)(s[6] | s[7] << 8);
    control_from = control_reply;
    control_reply[0] = control_reply[1] = 0;

    if ((type & 0x60) == 0x20) {                /* CDC class */
        if (request == 0x20) { control_out = (uint8_t)(length < 7 ? length : 7); return 0; }
        if (request == 0x21) { control_from = line_coding; return 7; }
        if (request == 0x22) { usb_cdc_dtr(value & 1u); return 0; }
        return request == 0x23 ? 0 : -1;        /* send break */
    }
    if (type & 0x60) return -1;
    switch (request) {
    case 0: return 2;                           /* GET_STATUS */
    case 1:                                     /* CLEAR_FEATURE: the host restarts the data toggle */
        if ((type & 0x1F) == 2 && value == 0) {
            if ((uint8_t)index == 0x81) {
                if (tx_busy) usb_cdc_dtr(false);    /* the packet is lost: the stream of that opening is over */
                ep_clear_data_toggle(1, 0x0040u); ep_set_tx(1, ST_NAK); tx_busy = 0;
            } else if ((uint8_t)index == 0x01) {
                if (rx_full) usb_cdc_dtr(false);
                ep_clear_data_toggle(1, 0x4000u); ep_set_rx(1, ST_VALID); rx_full = 0;
            }
        }
        return 0;
    case 3: return 0;                           /* SET_FEATURE */
    case 5: new_address = (uint8_t)(value & 0x7F); return 0;
    case 6:                                     /* GET_DESCRIPTOR */
        switch (value >> 8) {
        case 1: control_from = device_descriptor; return sizeof(device_descriptor);
        case 2: control_from = configuration_descriptor; return sizeof(configuration_descriptor);
        case 3:
            switch (value & 0xFF) {
            case 0: control_reply[0] = 4; control_reply[1] = 3; control_reply[2] = 0x09; control_reply[3] = 0x04; return 4;
            case 1: return text_descriptor("OpenScope");
            case 2: return text_descriptor("OpenScope 2C53T");
            case 3: return serial_descriptor();
            default: return -1;
            }
        default: return -1;                     /* qualifier and others */
        }
    case 8: control_reply[0] = configured; return 1;
    case 9:                                     /* SET_CONFIGURATION */
        if (value > 1) return -1;
        configured = (uint8_t)value;
        ep_clear_data_toggle(1, 0); ep_set_rx(1, ST_VALID); ep_set_tx(1, ST_NAK);
        tx_busy = rx_full = 0;
        return 0;
    case 10: return 1;                          /* GET_INTERFACE */
    case 11: return value == 0 ? 0 : -1;        /* SET_INTERFACE */
    default: return -1;
    }
}

static void control_setup(void)
{
    uint8_t s[8];
    pma_read(EP0_RX, s, 8);
    USB->ept[0] = USB_EPT_VALUE_CLEARING_RXTC(USB->ept[0]);
    control_left = 0;
    control_zlp = control_out = 0;              /* a new setup ends whatever went before */
    int n = control_request(s);
    uint16_t length = (uint16_t)(s[6] | s[7] << 8);
    if (n < 0) {
        ep_set_tx(0, ST_STALL);
    } else if ((s[0] & 0x80) && length) {
        control_left = (uint16_t)n < length ? (uint16_t)n : length;
        control_zlp = (uint16_t)n < length && n % 64 == 0;
        control_send();
    } else if (!control_out) {
        PMA(2) = 0;
        ep_set_tx(0, ST_VALID);                 /* status stage */
    }
    ep_set_rx(0, ST_VALID);
}

void USBFS_L_CAN1_RX0_IRQHandler(void)
{
    uint32_t status = USB->intsts;
    if (status & ISTR_RESET) { USB->intsts = ~ISTR_RESET; bus_reset(); }
    if (status & ISTR_SUSP) { USB->intsts = ~ISTR_SUSP; suspended = 1; }
    if (status & ISTR_WKUP) { USB->intsts = ~ISTR_WKUP; suspended = 0; }

    while (USB->intsts & ISTR_CTR) {
        int ep = (int)(USB->intsts & 0xFu);
        uint32_t v = USB->ept[ep];
        if (ep == 0) {
            if (v & USB_TXTC) {
                USB->ept[0] = USB_EPT_VALUE_CLEARING_TXTC(USB->ept[0]);
                if (new_address) { USB->devaddr = 0x80u | new_address; new_address = 0; }
                if (control_left || control_zlp) control_send();
            }
            if (v & USB_RXTC) {
                if (v & EP_SETUP) control_setup();
                else {
                    USB->ept[0] = USB_EPT_VALUE_CLEARING_RXTC(USB->ept[0]);
                    if (control_out) {          /* SET_LINE_CODING */
                        uint32_t n = pma_received(0, control_out);
                        pma_read(EP0_RX, line_coding, n);
                        control_out = 0;
                        PMA(2) = 0;
                        ep_set_tx(0, ST_VALID);
                    }
                    ep_set_rx(0, ST_VALID);
                }
            }
        } else if (ep == 1) {
            if (v & USB_RXTC) {                 /* the endpoint NAKs now, until the packet is taken: */
                USB->ept[1] = USB_EPT_VALUE_CLEARING_RXTC(USB->ept[1]);
                rx_full = 1;                    /* it stays in the packet memory until then */
            }
            if (v & USB_TXTC) {
                USB->ept[1] = USB_EPT_VALUE_CLEARING_TXTC(USB->ept[1]);
                tx_busy = 0;
            }
            usb_cdc_event();
        } else {
            USB->ept[ep] = USB_EPT_VALUE_CLEARING_RXTC(USB->ept[ep]);
            USB->ept[ep] = USB_EPT_VALUE_CLEARING_TXTC(USB->ept[ep]);
        }
    }
    USB->intsts = ~0x6300u;                     /* overrun, error, start of frame: nothing to do */
}

uint16_t usb_cdc_receive(uint8_t *to)
{
    if (!rx_full) return 0;
    uint16_t n = (uint16_t)pma_received(1, USB_CDC_PACKET);
    pma_read(EP1_RX, to, n);                    /* straight into the caller's buffer */
    rx_full = 0;
    ep_set_rx(1, ST_VALID);
    return n;
}

bool usb_cdc_rx_ready(void) { return rx_full; }

bool usb_cdc_tx_ready(void) { return !tx_busy; }

bool usb_cdc_send(const uint8_t *from, uint16_t n)
{
    if (!configured || tx_busy || n > USB_CDC_PACKET) return false;
    pma_write(EP1_TX, from, n);
    PMA(10) = n;
    tx_busy = 1;                                /* before arming: the completion may come at once */
    ep_set_tx(1, ST_VALID);
    return true;
}

void usb_cdc_tx_drop(void)
{
    while (usb_cdc_tx_armed()) ep_set_tx(1, ST_NAK);      /* until it stays: the hardware may complete meanwhile */
    tx_busy = 0;
}

uint32_t usb_cdc_tx_register(void) { return USB->ept[1]; }
bool usb_cdc_tx_armed(void) { return (USB->ept[1] & 0x30u) == (ST_VALID << 4); }

uint32_t usb_cdc_baud(void)
{
    return (uint32_t)line_coding[0] | (uint32_t)line_coding[1] << 8 | (uint32_t)line_coding[2] << 16 | (uint32_t)line_coding[3] << 24;
}

bool usb_cdc_configured(void) { return configured && !suspended; }
bool usb_cdc_suspended(void) { return suspended; }

/* The 48 MHz of USB come from the internal oscillator, which the clock trimmer keeps to the host's frames:
   240 MHz cannot be divided down to it. */
void usb_cdc_init(void)
{
    CRM->misc1 |= 1u << 25;
    CRM->misc3 |= 0x200u;
    CRM->misc3 |= 0x100u;
    crm_periph_clock_enable(CRM_ACC_PERIPH_CLOCK, TRUE);
    ACC->c1 = 7980;
    ACC->c2 = 8000;
    ACC->c3 = 8020;
    ACC->ctrl1 |= 2u;                           /* trim the oscillator ... */
    ACC->ctrl1 |= 1u;                           /* ... from now on */
    USB->cfg |= 2u;                             /* no pull-up yet */
    crm_periph_clock_enable(CRM_USB_PERIPH_CLOCK, TRUE);
    USB->ctrl = 1u;                             /* forced reset, powered */
    for (volatile uint32_t i = 0; i < system_core_clock / 2000u; i++) { }
    USB->ctrl = 0;
    USB->intsts = 0;
}

void usb_cdc_connect(void)
{
    bus_reset();
    USB->intsts = 0;
    USB->ctrl = CNTR_IRQS;
    nvic_irq_enable(USBFS_L_CAN1_RX0_IRQn, 6, 0);
    USB->cfg &= ~2u;
}

void usb_cdc_disconnect(void)
{
    nvic_irq_disable(USBFS_L_CAN1_RX0_IRQn);
    USB->cfg |= 2u;
    USB->ctrl = 0;
    configured = suspended = tx_busy = rx_full = 0;
}
