#pragma once
#include <stdint.h>

typedef enum { EDGE_RISING = 0, EDGE_FALLING = 1 } edge_t;

/* Hysteresis used for triggering, in ADC codes: peak-to-peak / 8, and at least peak-to-peak / 4 kept within 1..4. */
int trigger_hysteresis(const uint8_t *buf, int n);
/* First index in [from, to) where the signal reaches `level` in the edge direction, after having
 * been at least `hyst` codes on the other side. Unarmed at `from`. Returns -1 if none. */
int trigger_find(const uint8_t *buf, int from, int to, int level, int hyst, edge_t edge);
/* The last such index in [from, to), or -1. */
int trigger_find_last(const uint8_t *buf, int from, int to, int level, int hyst, edge_t edge);
