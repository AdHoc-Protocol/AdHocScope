/*
 * The instrument's USB port: a CDC virtual serial port, the only class of this device ( 2E3C:5740, as the host
 * tools expect ). One packet each way at a time: received bytes wait in the driver until taken, the endpoint
 * holds the host back meanwhile; a packet to send is offered only when the previous one has left.
 */
#ifndef USB_CDC_H
#define USB_CDC_H

#include <stdbool.h>
#include <stdint.h>

#define USB_CDC_PACKET 64u

void usb_cdc_init(void);                        /* clocks, peripheral, interrupt; the host does not see it yet */
void usb_cdc_connect(void);                     /* D+ pull-up on: the host enumerates */
void usb_cdc_disconnect(void);                  /* pull-up off: the host sees an unplug */
bool usb_cdc_configured(void);                  /* enumerated and the bus is awake */
bool usb_cdc_suspended(void);

/* The bytes of a received packet ( 0 - none ), read from the packet memory into `to`, which holds USB_CDC_PACKET. */
uint16_t usb_cdc_receive(uint8_t *to);
bool usb_cdc_rx_ready(void);                    /* a packet waits to be taken */
bool usb_cdc_tx_ready(void);                    /* the previous packet has left */
/* false: not configured, or the previous packet is still waiting. n <= USB_CDC_PACKET; 0 - an empty packet. */
bool usb_cdc_send(const uint8_t *from, uint16_t n);
void usb_cdc_tx_drop(void);                     /* a packet the host has not taken is forgotten */
uint32_t usb_cdc_tx_register(void);             /* the endpoint register, for diagnosing a stall */
bool usb_cdc_tx_armed(void);                    /* a packet waits for the host to read it */
uint32_t usb_cdc_baud(void);                    /* the speed the host opened the port with */

/* The host opened or closed the port ( DTR ). Also false when bytes on the way were lost ( a bus reset, a cleared
 * endpoint ): what went over the port since it was opened is no longer whole. Called from the interrupt; defined by the
 * user of the port. */
void usb_cdc_dtr(bool open);
/* A packet came in, or the one going out has left. Called from the interrupt; defined by the user of the port. */
void usb_cdc_event(void);

#endif
