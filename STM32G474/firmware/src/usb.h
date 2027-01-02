/* USB full speed, one interface of the vendor's own class: Windows binds WinUSB by itself, a browser takes it over
   WebUSB, on a computer and on a phone. EP1 bulk IN is double buffered ( the host is fed without a pause ), EP2 bulk
   OUT. */
#pragma once
#include <stdint.h>

#define USB_VID 0x1209u                     /* kept equal in client-web/usb_pipe.c, client-web/core/usb.web.ts and tools/dfu.c */
#define USB_PID 0x0002u
/* The requests of the interface ( vendor, recipient interface; wValue is the argument ). */
#define USB_REQ_OPEN 1u                     /* 1 - a program listens: a session begins; 0 - it has left */
#define USB_REQ_BOOT 3u                     /* to the bootloader of the ROM: a new firmware needs no button */

void usb_init(void);                        /* shows the instrument to the host, again if it saw it before */
int  usb_open(void);                        /* configured and a program listens */
uint32_t usb_session(void);                 /* changes with every opening and closing */
int  usb_wants_bootloader(void);            /* USB_REQ_BOOT came */

/* Bytes from the host for the session `of` ( usb_session() as the program opened it ). 0 - none. The next packet is
   admitted once these are taken. A packet of a session that has ended is dropped here: the stream is plain, one stale
   byte would put the parser of the next session out of step for good. */
uint32_t usb_read(uint32_t of, const uint8_t **bytes);
void usb_read_done(void);
/* The program ends the session `of` on its side: what still waits for the host is dropped, nothing more goes. */
void usb_tx_drop(uint32_t of);

/* Room for one packet to the host, 0 - both buffers are full. usb_send() hands over n bytes of it ( 0 .. 64 ). */
uint8_t *usb_tx_room(uint32_t *size);       /* room for that many bytes of packets, 0 - none */
void usb_send(uint32_t n);
