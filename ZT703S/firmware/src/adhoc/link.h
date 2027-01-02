#pragma once
// The AdHoc session on a byte stream (connection Direct of the protocol): link.c. One session at a time.
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

bool adhoc_link_open(void *backend);                          // false: another session holds it
void adhoc_link_close(void);
void adhoc_link_receive(const uint8_t *data, size_t size);    // all of it, its handlers called
void adhoc_link_poll(uint32_t now);                           // the main loop only: Backend is called here
size_t adhoc_link_transmit(uint8_t *out, size_t capacity);
bool adhoc_link_pending(void);                                // transmit() has bytes
void adhoc_link_yield(void);                                  // the capture is about to change
bool adhoc_link_watched(void); // a client takes captures or readings and asks for no picture of the screen

#ifdef __cplusplus
}
#endif
