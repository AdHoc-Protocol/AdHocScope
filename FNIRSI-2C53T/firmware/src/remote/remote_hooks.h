/*
 * What the generated code calls, by way of the headers in src/alloc that stand for its allocator: the place where the
 * bytes of a firmware image go.
 */
#ifndef REMOTE_HOOKS_H
#define REMOTE_HOOKS_H

#include <stdint.h>

#include "lib/adhoc/connection/receiver/rx_chunked.h"

/* The File field of UpdateFirmware. */
adhoc·connection·receiver·chunked·Sink remote_image_dst(uint64_t len);

#endif /* REMOTE_HOOKS_H */
