/* The sample memory laid out in place: a window taken out of a ring, two inputs parted, codes widened to values or
   narrowed to bytes. No registers: tested on the computer ( firmware/test/layout_test.c ). */
#pragma once
#include <stdint.h>

#define WEAVE 64u            /* unshuffle() parts blocks of this many instants: its scratch holds as many values */
#define WEAVE_MOST 4096u     /* the most instants it parts */

/* The window of `len` values from `from` of a ring of `n` as one row: moved only where it wraps. */
uint16_t *row16(uint16_t *ring, uint32_t n, uint32_t from, uint32_t len);
uint8_t *row8(uint8_t *ring, uint32_t n, uint32_t from, uint32_t len);
/* a0 b0 a1 b1 ... -> a0 a1 ... b0 b1 ..., in place, `n` instants ( at most WEAVE_MOST ). scratch: WEAVE values that
   lie outside p[0 .. 2n). */
void unshuffle(uint16_t *p, uint32_t n, uint16_t *scratch);
/* Raw 12-bit codes into values in sixteenths, `x` 0xFFF turns them back for an inverting front end. swap: the pairs
   of the two converters that take one input in turn lie backwards ( n is even then ). */
void widen16(uint16_t *p, uint32_t n, uint32_t x, int swap);
/* The upper 8 bits of n values, in place: down is 4 for raw codes, 8 for values. */
void narrow8(uint16_t *p, uint32_t n, uint32_t x, uint32_t down, int swap);
