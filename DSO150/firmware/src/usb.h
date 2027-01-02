/* USB full speed, one CDC-ACM serial port. EP1 bulk IN is double buffered ( the host is fed without a pause ),
   EP2 bulk OUT, EP3 interrupt IN ( required by the class, never used ). */
#pragma once
#include <stdint.h>

void usb_init(void);                        /* shows the instrument to the host, again if it saw it before */
int  usb_open(void);                        /* configured and the port opened by a program ( DTR ) */
void usb_flush(void);                       /* what waits for the host is thrown away: it goes out as empty packets */
int  usb_lost(void);                        /* 1, once: packets of an open port were discarded by the host's request */
uint32_t usb_session(void);                 /* changes with every opening and closing of the port */

/* Bytes from the host. 0 - none. The next packet is admitted once these are taken. */
uint32_t usb_read(const uint8_t **bytes);
void usb_read_done(void);

/* 1: a packet to the host can be handed over; 0 - both buffers are full. usb_send() takes n bytes ( 0 .. 64 ). */
int usb_deaf(void);                         /* the port is closed: 1 - the host has stopped reading */
int usb_pending(void);                      /* 1: a packet waits for the host */
uint32_t usb_taken(void);                   /* packets the host has taken */
int usb_tx_free(void);
void usb_send(const uint8_t *bytes, uint32_t n);
