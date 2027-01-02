// The instrument as a CDC ACM serial port on the USB full speed controller ( USBFS, a Synopsys OTG core ) of the
// GD32F407. No vendor library, no interrupts: usb_task polls the core from the main loop.
//
// Clock: the 250 MHz PLL gives no 48 MHz, so the controller runs from IRC48M, trimmed by the CTC unit to the
// start-of-frame packets of the host.
//
// Wiring ( doc/Programming.md of the original firmware ): the micro USB connector of the instrument carries the
// SWD lines. For USB they are tied in parallel to the controller's pins: D+ ( the SWCLK trace ) to PA12, D- ( the
// SWDIO trace ) to PA11. PA13 and PA14 are left floating while USB runs. Holding F2 at power-on still stops the
// firmware before it touches any pin, so SWD programming keeps working.
#include <stdint.h>
#include <stdbool.h>
#include <string.h>
#include "gd32f4xx.h"
#include "hal_gpio.h"
#include "utils.h"
#include "usb.h"

HAL_GPIO_PIN(DM,    A, 11)
HAL_GPIO_PIN(DP,    A, 12)
HAL_GPIO_PIN(SWDIO, A, 13)
HAL_GPIO_PIN(SWCLK, A, 14)

#define AF_USBFS     10
#define EP0_SIZE     64
#define BULK_SIZE    64

#define REG(offset)  (*(volatile uint32_t *)(0x50000000UL + (offset)))
#define FIFO(ep)     REG(0x1000 + (ep) * 0x1000)

#define GAHBCFG      REG(0x008)
#define GUSBCFG      REG(0x00c)
#define GRSTCTL      REG(0x010)
#define GINTSTS      REG(0x014)
#define GINTMSK      REG(0x018)
#define GRXSTSP      REG(0x020)
#define GRXFSIZ      REG(0x024)
#define DIEPTXF0     REG(0x028)
#define GCCFG        REG(0x038)
#define DIEPTXF(n)   REG(0x104 + ((n) - 1) * 4)
#define DCFG         REG(0x800)
#define DCTL         REG(0x804)
#define DIEPCTL(n)   REG(0x900 + (n) * 0x20)
#define DIEPINT(n)   REG(0x908 + (n) * 0x20)
#define DIEPTSIZ(n)  REG(0x910 + (n) * 0x20)
#define DOEPCTL(n)   REG(0xb00 + (n) * 0x20)
#define DOEPINT(n)   REG(0xb08 + (n) * 0x20)
#define DOEPTSIZ(n)  REG(0xb10 + (n) * 0x20)
#define PCGCCTL      REG(0xe00)

#define EPCTL_USBAEP  (1u << 15)
#define EPCTL_STALL   (1u << 21)
#define EPCTL_CNAK    (1u << 26)
#define EPCTL_SNAK    (1u << 27)
#define EPCTL_SD0PID  (1u << 28)
#define EPCTL_EPDIS   (1u << 30)
#define EPCTL_EPENA   (1u << 31)
#define EPCTL_BULK    (2u << 18)
#define EPCTL_INTR    (3u << 18)
#define EPCTL_FIFO(n) ((uint32_t)(n) << 22)

#define GINT_RXFLVL   (1u << 4)
#define GINT_SUSP     (1u << 11)
#define GINT_RESET    (1u << 12)
#define GINT_ENUMDNE  (1u << 13)
#define GINT_WKUP     (1u << 31)

#define EPINT_XFRC    (1u << 0)
#define EPINT_EPDISD  (1u << 1)
#define EPINT_STUP    (1u << 3)
#define EPINT_INEPNE  (1u << 6) // IN endpoint NAK is effective

// FIFO memory, in words: of 320.
#define RX_WORDS      80
#define TX0_WORDS     16
#define TX1_WORDS     (USB_TX_BYTES / 4)
#define TX2_WORDS     16

static const uint8_t device_descriptor[18] =
{
  18, 1, 0x00, 0x02, 2, 0, 0, EP0_SIZE,
  0x09, 0x12, 0x01, 0x00, // 1209:0001, a pid.codes test identifier
  0x00, 0x01, 1, 2, 3, 1,
};

static const uint8_t config_descriptor[67] =
{
  9, 2, 67, 0, 2, 1, 0, 0x80, 50,
  9, 4, 0, 0, 1, 2, 2, 1, 0,        // interface 0: CDC control, ACM
  5, 0x24, 0x00, 0x10, 0x01,        // header
  5, 0x24, 0x01, 0x00, 0x01,        // call management
  4, 0x24, 0x02, 0x02,              // abstract control: line coding and state
  5, 0x24, 0x06, 0x00, 0x01,        // union
  7, 5, 0x82, 3, 8, 0, 16,          // notifications, never sent
  9, 4, 1, 0, 2, 0x0a, 0, 0, 0,     // interface 1: data
  7, 5, 0x01, 2, BULK_SIZE, 0, 0,
  7, 5, 0x81, 2, BULK_SIZE, 0, 0,
};

static struct
{
  uint8_t  request_type, request;
  uint16_t value, index, length;
} g_setup;

static bool g_configured, g_suspended, g_dtr;
static uint32_t g_opened; // openings of the port
static const uint8_t *g_ep0_data;
static int g_ep0_left;
static bool g_ep0_more, g_ep0_zlp;
static uint8_t g_line_coding[7] = { 0x00, 0xc2, 0x01, 0x00, 0, 0, 8 }; // 115200 8N1, of no effect
static uint8_t g_short[64];
static uint32_t g_tx[USB_TX_BYTES / 4];
static uint32_t g_rx[BULK_SIZE / 4];
static bool g_in_busy, g_zlp_due;

// The FIFOs move by words, a load and a store each: of the last word up to 3 bytes past `size` are read, the core
// sends only `size` of them. __builtin_memcpy of 4 is one load: unaligned words are allowed on Cortex-M4.
__attribute__((noinline)) static void fifo_write(int ep, const uint8_t *data, int size)
{
  volatile uint32_t *fifo = &FIFO(ep);

  for (; size > 0; size -= 4, data += 4)
  {
    uint32_t word;
    __builtin_memcpy(&word, data, 4);
    *fifo = word;
  }
}

__attribute__((noinline)) static void fifo_read(uint32_t *data, int size) // `size` bytes; data NULL - dropped
{
  volatile uint32_t *fifo = &FIFO(0); // the receive FIFO is read through endpoint 0's window

  for (; size > 0; size -= 4)
  {
    const uint32_t word = *fifo;
    if (data)
      *data++ = word;
  }
}

//-----------------------------------------------------------------------------
static void ep0_arm(void) // takes the next SETUP, a status stage, or the line coding
{
  DOEPTSIZ(0) = (3u << 29) | (1u << 19) | EP0_SIZE;
  DOEPCTL(0) |= EPCTL_EPENA | EPCTL_CNAK;
}

static void ep0_next(void)
{
  const int size = g_ep0_left > EP0_SIZE ? EP0_SIZE : g_ep0_left;

  DIEPTSIZ(0) = (1u << 19) | size;
  DIEPCTL(0) |= EPCTL_EPENA | EPCTL_CNAK;
  fifo_write(0, g_ep0_data, size);
  g_ep0_data += size;
  g_ep0_left -= size;

  if (g_ep0_left > 0)
    return;

  if (size == EP0_SIZE && g_ep0_zlp) // the host waits for a short packet
    g_ep0_zlp = false;
  else
    g_ep0_more = false;
}

static void ep0_reply(const void *data, int size)
{
  g_ep0_data = data;
  g_ep0_left = size > g_setup.length ? g_setup.length : size;
  g_ep0_zlp = g_ep0_left < g_setup.length && (g_ep0_left % EP0_SIZE) == 0;
  g_ep0_more = true;
  ep0_next();
}

static void ep0_status(void)
{
  g_setup.length = 0;
  g_ep0_data = 0;
  g_ep0_left = 0;
  g_ep0_zlp = false;
  g_ep0_more = true;
  ep0_next();
}

static void ep0_stall(void)
{
  DIEPCTL(0) |= EPCTL_STALL;
  DOEPCTL(0) |= EPCTL_STALL;
}

//-----------------------------------------------------------------------------
// A transfer still armed on the data IN endpoint is taken back: its bytes belong to the former opening of the port.
// The waits are bounded: a core that does not answer must not stop the oscilloscope.
static void tx_abort(void)
{
  if (DIEPCTL(1) & EPCTL_EPENA)
  {
    DIEPCTL(1) |= EPCTL_SNAK;
    for (int i = 0; i < 100000 && !(DIEPINT(1) & EPINT_INEPNE); i++);
    DIEPCTL(1) |= EPCTL_EPDIS | EPCTL_SNAK;
    for (int i = 0; i < 100000 && !(DIEPINT(1) & EPINT_EPDISD); i++);
  }

  GRSTCTL = (1u << 6) | (1u << 5); // flush transmit FIFO 1
  for (int i = 0; i < 100000 && (GRSTCTL & (1u << 5)); i++);

  DIEPINT(1) = EPINT_XFRC | EPINT_EPDISD;
  g_in_busy = false;
  g_zlp_due = false;
}

static void configure(bool on)
{
  tx_abort();
  g_configured = on;
  g_in_busy = false;
  g_zlp_due = false;
  g_dtr = false;

  if (!on)
  {
    DIEPCTL(1) = EPCTL_SNAK;
    DOEPCTL(1) = EPCTL_SNAK;
    DIEPCTL(2) = EPCTL_SNAK;
    return;
  }

  DIEPCTL(1) = EPCTL_USBAEP | EPCTL_BULK | EPCTL_FIFO(1) | EPCTL_SD0PID | EPCTL_SNAK | BULK_SIZE;
  DIEPCTL(2) = EPCTL_USBAEP | EPCTL_INTR | EPCTL_FIFO(2) | EPCTL_SD0PID | EPCTL_SNAK | 8;
  DOEPCTL(1) = EPCTL_USBAEP | EPCTL_BULK | EPCTL_SD0PID | BULK_SIZE;
  DOEPTSIZ(1) = (1u << 19) | BULK_SIZE;
  DOEPCTL(1) |= EPCTL_EPENA | EPCTL_CNAK;
}

static int string_descriptor(int index)
{
  int n = 2;

  if (index == 0)
  {
    g_short[2] = 0x09; // English
    g_short[3] = 0x04;
    n = 4;
  }
  else if (index == 3) // serial number: the device's unique id
  {
    static const char hex[] = "0123456789ABCDEF";
    const volatile uint8_t *id = (const volatile uint8_t *)0x1fff7a10;

    for (int i = 0; i < 12; i++)
    {
      g_short[n++] = hex[id[i] >> 4];  g_short[n++] = 0;
      g_short[n++] = hex[id[i] & 15];  g_short[n++] = 0;
    }
  }
  else
  {
    const char *s = index == 1 ? "AdHoc" : "5012H oscilloscope";

    while (*s)
    {
      g_short[n++] = *s++;
      g_short[n++] = 0;
    }
  }

  g_short[0] = n;
  g_short[1] = 3;
  return n;
}

static void standard_request(void)
{
  const int endpoint = g_setup.index & 0x7f;
  const bool in = (g_setup.index & 0x80) != 0;

  switch (g_setup.request)
  {
    case 0: // GET_STATUS
      g_short[0] = 0;
      g_short[1] = 0;
      if ((g_setup.request_type & 0x1f) == 2 && endpoint)
        g_short[0] = ((in ? DIEPCTL(endpoint) : DOEPCTL(endpoint)) & EPCTL_STALL) != 0;
      ep0_reply(g_short, 2);
      return;

    case 1: // CLEAR_FEATURE
    case 3: // SET_FEATURE
      if ((g_setup.request_type & 0x1f) == 2 && g_setup.value == 0 && endpoint && endpoint <= 2)
      {
        volatile uint32_t *ctl = in ? &DIEPCTL(endpoint) : &DOEPCTL(endpoint);
        if (g_setup.request == 3)
          *ctl |= EPCTL_STALL;
        else
          *ctl = (*ctl & ~EPCTL_STALL) | EPCTL_SD0PID;
      }
      ep0_status();
      return;

    case 5: // SET_ADDRESS
      DCFG = (DCFG & ~(0x7fu << 4)) | ((uint32_t)(g_setup.value & 0x7f) << 4);
      ep0_status();
      return;

    case 6: // GET_DESCRIPTOR
      switch (g_setup.value >> 8)
      {
        case 1: ep0_reply(device_descriptor, sizeof device_descriptor); return;
        case 2: ep0_reply(config_descriptor, sizeof config_descriptor); return;
        case 3:
          if ((g_setup.value & 0xff) <= 3)
          {
            const int n = string_descriptor(g_setup.value & 0xff);
            ep0_reply(g_short, n);
            return;
          }
          break;
        default: break;
      }
      break;

    case 8: // GET_CONFIGURATION
      g_short[0] = g_configured;
      ep0_reply(g_short, 1);
      return;

    case 9: // SET_CONFIGURATION
      configure(g_setup.value == 1);
      ep0_status();
      return;

    case 10: // GET_INTERFACE
      g_short[0] = 0;
      ep0_reply(g_short, 1);
      return;

    case 11: // SET_INTERFACE
      ep0_status();
      return;

    default: break;
  }

  ep0_stall();
}

static void class_request(void)
{
  switch (g_setup.request)
  {
    case 0x20: // SET_LINE_CODING: the data stage comes through the receive FIFO, the endpoint is armed
      return;

    case 0x21: // GET_LINE_CODING
      ep0_reply(g_line_coding, sizeof g_line_coding);
      return;

    case 0x22: // SET_CONTROL_LINE_STATE
      if (((g_setup.value & 1) != 0) != g_dtr)
        tx_abort();
      if ((g_setup.value & 1) != 0 && !g_dtr)
        g_opened++;
      g_dtr = (g_setup.value & 1) != 0;
      ep0_status();
      return;

    case 0x23: // SEND_BREAK
      ep0_status();
      return;

    default:
      ep0_stall();
      return;
  }
}

//-----------------------------------------------------------------------------
static void bus_reset(void)
{
  configure(false);
  g_suspended = false;
  g_ep0_more = false;

  for (int i = 0; i < 4; i++)
    DOEPCTL(i) |= EPCTL_SNAK;

  GRSTCTL = (0x10u << 6) | (1u << 5); // flush every transmit FIFO
  while (GRSTCTL & (1u << 5));

  DCFG &= ~(0x7fu << 4);
  ep0_arm();
}

static void receive(void)
{
  const uint32_t status = GRXSTSP;
  const int ep = status & 15;
  const int size = (status >> 4) & 0x7ff;
  const int kind = (status >> 17) & 15;

  if (kind == 6) // SETUP packet
  {
    uint32_t raw[2];
    fifo_read(raw, 8);
    memcpy(&g_setup, raw, 8);
  }
  else if (kind == 2) // OUT data
  {
    if (ep == 0)
    {
      uint32_t raw[2] = { 0, 0 };
      fifo_read(raw, size > 8 ? 8 : size);
      if (size > 8)
        fifo_read(0, size - 8);
      if (size == sizeof g_line_coding && g_setup.request == 0x20)
      {
        memcpy(g_line_coding, raw, sizeof g_line_coding);
        ep0_status();
      }
    }
    else
    {
      const int n = size > BULK_SIZE ? BULK_SIZE : size;
      fifo_read(g_rx, n);
      if (ep == 1 && n)
        usb_received((const uint8_t *)g_rx, n);
    }
  }
  else if (kind == 3) // OUT transfer done: take the next one
  {
    if (ep == 1 && g_configured)
    {
      DOEPTSIZ(1) = (1u << 19) | BULK_SIZE;
      DOEPCTL(1) |= EPCTL_EPENA | EPCTL_CNAK;
    }
    else if (ep == 0)
      ep0_arm();
  }
}

//-----------------------------------------------------------------------------
void usb_task(void)
{
  const uint32_t status = GINTSTS;

  if (status & GINT_RESET)
  {
    GINTSTS = GINT_RESET;
    bus_reset();
  }

  if (status & GINT_ENUMDNE)
  {
    GINTSTS = GINT_ENUMDNE;
    DIEPCTL(0) &= ~3u; // 64 byte packets
    DCTL |= (1u << 8); // clear global IN NAK
  }

  if (status & GINT_SUSP)
  {
    GINTSTS = GINT_SUSP;
    g_suspended = true;
    g_dtr = false; // the opening is over: after a resume the computer opens the port again, on a clean stream
  }

  if (status & GINT_WKUP)
  {
    GINTSTS = GINT_WKUP;
    g_suspended = false;
  }

  for (int i = 0; i < 4 && (GINTSTS & GINT_RXFLVL); i++)
    receive();

  if (DOEPINT(0) & EPINT_STUP)
  {
    DOEPINT(0) = EPINT_STUP | EPINT_XFRC;
    g_suspended = false;

    // A slow pass of the main loop may still hold the end of the former transfer: it is not the new one's.
    DIEPINT(0) = EPINT_XFRC;
    g_ep0_more = false;
    ep0_arm(); // the status stage of a control read, the data of a control write

    if ((g_setup.request_type & 0x60) == 0x00)
      standard_request();
    else if ((g_setup.request_type & 0x60) == 0x20)
      class_request();
    else
      ep0_stall();
  }

  if (DIEPINT(0) & EPINT_XFRC)
  {
    DIEPINT(0) = EPINT_XFRC;

    if (g_ep0_more)
      ep0_next();
  }

  if (g_in_busy && (DIEPINT(1) & EPINT_XFRC))
  {
    DIEPINT(1) = EPINT_XFRC;
    g_in_busy = false;
  }
}

uint32_t usb_session(void)
{
  return g_configured && !g_suspended && g_dtr ? g_opened : 0;
}

bool usb_tx_ready(void)
{
  return g_configured && !g_in_busy;
}

uint8_t *usb_tx_buffer(void)
{
  return (uint8_t *)g_tx;
}

void usb_tx_send(int size)
{
  if (size == 0 && !g_zlp_due)
    return;

  const int packets = size ? (size + BULK_SIZE - 1) / BULK_SIZE : 1;

  g_zlp_due = size && (size % BULK_SIZE) == 0; // the host's read ends on a short packet
  DIEPINT(1) = EPINT_XFRC; // a former completion that was never seen
  DIEPTSIZ(1) = ((uint32_t)packets << 19) | size;
  DIEPCTL(1) |= EPCTL_EPENA | EPCTL_CNAK;
  fifo_write(1, (const uint8_t *)g_tx, size);
  g_in_busy = true;
}

//-----------------------------------------------------------------------------
void usb_init(void)
{
  RCU->ADDCTL |= RCU_ADDCTL_IRC48MEN_Msk;
  while (0 == (RCU->ADDCTL & RCU_ADDCTL_IRC48MSTB_Msk));
  RCU->ADDCTL |= RCU_ADDCTL_CK48MSEL_Msk;

  RCU->ADDAPB1EN |= RCU_ADDAPB1EN_CTCEN_Msk;
  CTC->CTL0 &= ~(1u << 5);                              // counter off while it is set up
  CTC->CTL1 = (2u << 28) | (34u << 16) | (48000u - 1); // reference: USB SOF, 1 kHz
  CTC->CTL0 |= (1u << 6) | (1u << 5);                   // trim automatically, count

  HAL_GPIO_SWDIO_in();
  HAL_GPIO_SWDIO_pulldis();
  HAL_GPIO_SWCLK_in();
  HAL_GPIO_SWCLK_pulldis();
  HAL_GPIO_DM_speed(3);
  HAL_GPIO_DP_speed(3);
  HAL_GPIO_DM_alt(AF_USBFS);
  HAL_GPIO_DP_alt(AF_USBFS);

  RCU->AHB2EN |= RCU_AHB2EN_USBFSEN_Msk;

  while (0 == (GRSTCTL & (1u << 31))); // AHB idle
  GRSTCTL = 1u;                        // core reset
  while (GRSTCTL & 1u);
  delay_ms(1);

  GCCFG = (1u << 16) | (1u << 21);                    // PHY on, VBUS not watched: PA9 clocks an ADC
  GUSBCFG = (1u << 30) | (6u << 10) | (1u << 6);      // device, turnaround 6, the built-in PHY
  delay_ms(30);                                       // the mode takes effect
  GAHBCFG = 0;
  GINTMSK = 0;
  PCGCCTL = 0;
  DCTL |= (1u << 1);                                  // disconnected while the FIFOs are set
  DCFG = (DCFG & ~3u) | 3u;                           // full speed

  GRXFSIZ = RX_WORDS;
  DIEPTXF0 = ((uint32_t)TX0_WORDS << 16) | RX_WORDS;
  DIEPTXF(1) = ((uint32_t)TX1_WORDS << 16) | (RX_WORDS + TX0_WORDS);
  DIEPTXF(2) = ((uint32_t)TX2_WORDS << 16) | (RX_WORDS + TX0_WORDS + TX1_WORDS);
  GRSTCTL = (0x10u << 6) | (1u << 5);
  while (GRSTCTL & (1u << 5));
  GRSTCTL = (1u << 4);
  while (GRSTCTL & (1u << 4));

  GINTSTS = 0xffffffffu;
  configure(false);
  ep0_arm();
  DCTL &= ~(1u << 1);                                 // connect
}

void usb_stop(void)
{
  if (RCU->AHB2EN & RCU_AHB2EN_USBFSEN_Msk)
  {
    DCTL |= (1u << 1);
    delay_ms(5);
    RCU->AHB2EN &= ~RCU_AHB2EN_USBFSEN_Msk;
  }

  g_configured = false;
  HAL_GPIO_DM_in();
  HAL_GPIO_DP_in();
  HAL_GPIO_SWDIO_alt(0);
  HAL_GPIO_SWDIO_pullup();
  HAL_GPIO_SWCLK_alt(0);
  HAL_GPIO_SWCLK_pulldown();
}
