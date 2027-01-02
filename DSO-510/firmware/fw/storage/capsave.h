#pragma once
#include <stdint.h>
#include "capname.h"

typedef enum { CAP_OK = 0, CAP_FULL = 1, CAP_ERR = 2 } cap_res_t;

/* Gives the next bytes of the file: up to cap of them into dst; returns their number, 0 at the end. cap is
   never below CAP_ROOM_MIN. */
typedef uint32_t (*cap_source_t)(void *ctx, uint8_t *dst, uint32_t cap);
#define CAP_ROOM_MIN 32      /* above the largest indivisible block of a serialized pack */
#define CAPSAVE_ROOM (4096 + CAP_ROOM_MIN)   /* a sector and the overflow the source may give past it */

/* Mount volume 0, write what source gives as CAP_DIR/CAPnnnn.ADH (next free number, folder created if
   missing), unmount. *num_out = number used (also on CAP_FULL, for the deleted partial file).
   CAP_FULL: drive or numbers exhausted (partial file deleted). CAP_ERR: any other failure.
   room: CAPSAVE_ROOM bytes the file is put together in, the caller's: no buffer is held for it between saves. */
cap_res_t capsave_write(cap_source_t source, void *ctx, uint8_t *room, int *num_out);
