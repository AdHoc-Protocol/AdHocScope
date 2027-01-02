/* USB full speed, one interface of the vendor's own class ( WinUSB, libusb, WebUSB ). EP1 bulk IN is double buffered
   ( the host is fed without a pause ), EP2 bulk OUT. */
#pragma once
#include <stdint.h>

#define USB_VID 0x1209u                     /* kept equal in tools/dfu.c and the viewer's driver ( drivers/f103.ts ) */
#define USB_PID 0x0001u
/* The requests of the interface ( vendor, recipient interface; wValue is the argument ). */
#define USB_REQ_OPEN 1u                     /* 1 - a program listens: a session begins; 0 - it has left */
#define USB_REQ_REST 2u                     /* the program reads nothing for a while; the milliseconds it gives */
#define USB_REQ_BOOT 3u                     /* to the boot loader ( boot/ ): a new firmware needs no programmer */

void usb_init(void);                        /* shows the instrument to the host, again if it saw it before */
int  usb_open(void);                        /* configured and a program listens */
int  usb_wants_boot(void);                  /* USB_REQ_BOOT came */
uint32_t usb_session(void);                 /* changes with every opening and closing */

/* Bytes from the host for the session `of` ( usb_session() as the program opened it ). 0 - none. The next packet is
   admitted once these are taken. A packet of a session that has ended is dropped here: the stream is plain, one stale
   byte would put the parser of the next session out of step for good. */
uint32_t usb_read(uint32_t of, const uint8_t **bytes);
void usb_read_done(void);
/* The program ends the session `of` on its side: what still waits for the host is dropped, nothing more goes. */
void usb_tx_drop(uint32_t of);

/* To the host: a ring the program writes stretches into, sent on by the interrupt of the USB. usb_tx_space() gives
   one stretch of at least USB_TX_LEAST bytes and says how long it is, 0 - the ring has none; usb_tx_commit() says how
   many bytes were written into it. usb_tx_kick() starts the pipe again after a rest, and with `nothing_more` ends a
   transfer whose last packet was full. */
#define USB_TX_RING  1024u
#define USB_TX_LEAST 96u
uint8_t *usb_tx_space(uint32_t *room);
uint32_t usb_tx_free(void);                 /* what can be written now, without waiting for the host */
void usb_tx_commit(uint32_t n);
void usb_tx_kick(int nothing_more);

uint32_t usb_rest(void);                    /* 0; once the host that asked for a rest reads no more: its milliseconds */
int usb_pending(void);                      /* 1: a packet waits for the host */
uint32_t usb_taken(void);                   /* packets the host has taken */
