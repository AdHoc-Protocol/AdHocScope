/*
 * Self-contained send on the CDC IN endpoint, on MMIO registers only ( upstream found that calling the stock
 * stock_cdc_send from the extension crashed the device ). The stock USB handler keeps running the port; we only
 * fill the packet memory of EP1 and set it valid, and only when the former packet has been taken.
 */
#include "ext.h"

#define USB_EP1R       (*(volatile uint32_t *)0x40005c04)
#define USB_BTABLE_REG (*(volatile uint32_t *)0x40005c50)
#define USB_PMA_BASE   0x40006000u
#define EP1_TX_PMA_OFF 0xc0 // EP1 IN buffer inside the packet memory ( stock layout )

// EP1R: toggle bits are written as 1 to flip. EP1R_KEEP drops them and CTR_RX/CTR_TX; CTR_* written as 1 means "no
// change".
#define EP1R_KEEP    0x8fbfu
#define EP1R_STAT_TX 0x30u
#define EP1R_TX_NAK  0x20u
#define EP1R_CTR_NOP 0x8080u

static bool sent; // a packet of ours may still wait in the buffer

bool usb_tx_idle(void)
{
  if ((USB_EP1R & EP1R_STAT_TX) != EP1R_TX_NAK)
    return false;

  sent = false;
  return true;
}

void usb_send(const uint8_t *buf, int len)
{
  if (len <= 0 || len >= USB_PACKET)
    return;

  // The packet memory is halfwords at every word address; buf is halfword aligned.
  volatile uint16_t *dst = (volatile uint16_t *)(USB_PMA_BASE + EP1_TX_PMA_OFF * 2);
  const uint16_t *src = (const uint16_t *)buf;

  for (int i = 0; i < (len + 1) / 2; i++)
    dst[i * 2] = src[i];

  *(volatile uint32_t *)(((USB_BTABLE_REG & 0xffffu) + 8) * 2 + 0x40006004u) = (uint32_t)len;
  sent = true;

  uint32_t pm = irq_save(); // the USB handler writes the register too
  USB_EP1R = ((USB_EP1R & EP1R_KEEP) ^ EP1R_STAT_TX) | EP1R_CTR_NOP;
  irq_restore(pm);
}

#define EP1R_TOGGLES_OFF 0x8f8fu // the bits that are not flipped by writing 1
#define EP1R_TX_FLIP_0   0x10u   // the low bit of STAT_TX: VALID <-> NAK

// A session is over: its last packet must not reach the next one. Only a packet of ours is taken back, the stock
// console counts its own. The loop is for the computer taking the packet while the register is being written.
void usb_cancel(void)
{
  uint32_t pm = irq_save();

  while (sent && (USB_EP1R & EP1R_STAT_TX) == EP1R_STAT_TX) // VALID
    USB_EP1R = (USB_EP1R & EP1R_TOGGLES_OFF) | EP1R_TX_FLIP_0 | EP1R_CTR_NOP;

  sent = false;
  irq_restore(pm);
}
