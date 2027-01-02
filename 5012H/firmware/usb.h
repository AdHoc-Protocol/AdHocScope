// The instrument as a CDC ACM serial port on the USB full speed controller of the GD32F407, polled from the
// main loop: no interrupts, so the capture's trigger interrupt is never delayed.
#ifndef _USB_H_
#define _USB_H_

#include <stdint.h>
#include <stdbool.h>

#define USB_TX_BYTES 768 // one IN transfer: the whole of it fits the transmit FIFO

void usb_init(void);
void usb_task(void);    // control requests, received packets, the state of the port
void usb_stop(void);    // disconnect and give the debug pins back
// 0 - the port is closed; while a program has it open ( configured, not suspended, DTR ) a number that is new with
// every opening, so a close and an open between two calls are not missed.
uint32_t usb_session(void);
bool usb_tx_ready(void);                 // the former transfer has left the FIFO
uint8_t *usb_tx_buffer(void);            // USB_TX_BYTES for the next transfer
void usb_tx_send(int size);              // send the buffer; 0 - nothing to send this time

// Called by usb_task for each received packet of the port.
void usb_received(const uint8_t *data, int size);

#endif // _USB_H_
