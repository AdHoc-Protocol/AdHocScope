#pragma once
#include <stdint.h>

/* The loops over the readings themselves: extremes, sum, the gain of the input - four readings at a time where the
   core has the instructions for it ( Cortex-M4 ), and one pass where the readings are moved anyway. */

typedef struct { uint32_t sum; uint8_t min, max; } samples_t;
#define SAMPLES_NONE {0, 255, 0}

/* Accumulates into s the extremes and the sum of p[0..n). */
void samples_stats(const uint8_t *p, uint32_t n, samples_t *s);
/* The extremes alone; n == 0 leaves *mn = 255, *mx = 0. */
void samples_range(const uint8_t *p, uint32_t n, int *mn, int *mx);
/* dst[i] = map[src[i]] ( map == 0: src[i] ), with the extremes and the sum of what was written. dst may be src. */
void samples_take(uint8_t *dst, const uint8_t *src, uint32_t n, const uint8_t *map, samples_t *s);
/* dst[i] = map[src[i]] and nothing more. dst may be src. */
void samples_map(uint8_t *dst, const uint8_t *src, uint32_t n, const uint8_t map[256]);

/* The gain of the input, 65536 = 1, about the code zero: the map of the codes... A code at either end of the converter
   stays there: it is what says the input is clipped. */
void samples_gain_map(uint8_t map[256], int zero, int32_t gain_q16);
/* ...and the same over a record with its finer part ( smooth.h ), in place. */
void samples_gain_fine(uint8_t *codes, uint8_t *fine, uint32_t n, int zero, int32_t gain_q16);
