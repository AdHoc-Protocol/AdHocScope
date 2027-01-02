/* The bytes to and from a console: the USB serial port where the board has the USB connector and a program holds the
   port open, else the UART.
   The bytes are a plain stream, no frames: nothing in them says where a pack begins. So a session begins only when the
   host asks for one - the port opened ( USB, DTR goes up ) or a serial break ended ( UART ) - and what either side
   had before that moment is thrown away. */
#pragma once
#include <stdint.h>

enum { LINK_NONE, LINK_USB, LINK_UART };

/* The speed of the UART, bit/s ( 8N1 ). */
#ifndef UART_BAUD
#define UART_BAUD 921600u
#endif

void link_init(void);
/* The link on which a host has asked for a session, LINK_NONE: no host has; *session is the number of the request, a
   new one for every request. */
int link_now(uint32_t *session);
/* Throws away all that is queued or half sent, on either link, and all that came and was not read. */
void link_drop(void);
/* 1, once: bytes of the session were lost - the ring of the UART overflowed, or queued USB packets were discarded by
   the host resetting the pipe. The stream cannot go on. */
int link_lost(void);
uint32_t link_read(const uint8_t **bytes);      /* what came: stays until link_read_done() */
void link_read_done(void);
/* Room for the next bytes to send, *size of them; 0: none now. */
uint8_t *link_room(uint32_t *size);
/* Sends the first n bytes of the room. n = 0: ends a transfer that needs an end. */
void link_send(uint32_t n);
/* The UART takes this speed once what was given to it has gone out; no room is offered until then. A break brings
   UART_BAUD back. Over USB it does nothing. */
void link_speed(uint32_t baud);
