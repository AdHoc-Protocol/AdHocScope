/*
 * AdHoc on the USB serial port: the Scope side of common/protocol/AdHocScope.cs, connection FNIRSI2C53TLink.
 *
 * The port carries the ASCII debug shell too. A computer that opens it at REMOTE_BAUD talks AdHoc; at any other
 * speed it talks to the shell ( the speed of a USB serial port means nothing else ). The session lasts while the
 * port stays open ( DTR ) at that speed. Its stream is plain: 50 ms or more after it starts the instrument sends one
 * byte, the id of the link, then packs follow back to back, both ways. Bytes the parser rejects, or bytes lost on the
 * port, end it: the port stays silent until the host closes it and opens it again.
 */
#ifndef REMOTE_H
#define REMOTE_H

#include <stdbool.h>
#include <stdint.h>

#define REMOTE_BAUD    576000u
#define REMOTE_SCRATCH 2048u            /* remote_open(): a record of both channels */

/* The transport: the USB shell task, or the TCP server of the virtual instrument. `scratch` is REMOTE_SCRATCH bytes
 * the session may use until it is closed. false: no memory for a session. */
bool remote_open(uint8_t *scratch);
void remote_close(void);
bool remote_active(void);

/* The screen is not drawn: a client is subscribed to what it would show. */
bool remote_dark(void);
/* A key was pressed: true if the screen was dark, which this press has ended. */
bool remote_keep_screen(void);
bool remote_takes_frames(void);


/* Bytes from the computer. false: the stream is broken, close the session. */
bool remote_receive(const uint8_t *data, uint32_t len);

/* Sends what has changed. Once a pass of the transport's loop; `stalls` and `heals` are the transport's counts. */
void remote_poll(uint16_t stalls, uint16_t heals);

/* The next bytes for the computer, at most `room`; 0 - nothing to send now. */
uint32_t remote_transmit(uint8_t *buf, uint32_t room);

/* The input task: applies what a client asked for. true - something was applied. */
bool remote_apply(void);

#endif /* REMOTE_H */
