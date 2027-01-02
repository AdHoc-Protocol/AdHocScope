/*
 * The AdHoc session's way out through the USB serial port ( remote.h gives the bytes, sys/usb_cdc.h takes the
 * packets ). All of it runs in the transport's task.
 */
#ifndef REMOTE_PORT_H
#define REMOTE_PORT_H

typedef enum {
    REMOTE_PORT_IDLE,           /* nothing left to send */
    REMOTE_PORT_SENT,           /* packets went to the endpoint */
    REMOTE_PORT_WAITING,        /* the endpoint still holds the previous packet */
    REMOTE_PORT_STALLED,        /* it has held it for a second ( told once a second ) */
    REMOTE_PORT_REFUSED,        /* the driver did not take a packet */
} remote_port_t;

/* A new session, or none any more: what was pending is dropped. */
void remote_port_reset(void);

/* Sends what the session has, packet by packet. While the endpoint is busy the task sleeps, woken by its
 * notification ( usb_cdc_event() is to give it ). */
remote_port_t remote_port_pump(void);

#endif
