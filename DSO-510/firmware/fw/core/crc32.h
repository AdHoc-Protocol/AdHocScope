#pragma once
#include <stdint.h>

/* CRC-32 ( IEEE 802.3, as zlib ): start with 0, feed the bytes in any portions. */
uint32_t crc32_add(uint32_t crc, const uint8_t *p, uint32_t n);
