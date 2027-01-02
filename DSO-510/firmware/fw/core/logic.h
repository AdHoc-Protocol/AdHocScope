#pragma once
#include <stdint.h>
#include "render.h"

/* A logic line made of the codes of the input, which is analog: high above the threshold, low below it, with an eighth
   of the swing between them, not less than 3 codes. The web page makes it the same way ( client-web/web/logic.ts ). */
typedef struct { int up, down; } logic_level_t;      /* it goes high above `up`, low below `down` */

/* threshold: an ADC code; 0 - the middle between the lowest and the highest sample, and for a level that stands still
   ( a swing under 8 codes ) half a division above 0 V. */
logic_level_t logic_level(const uint8_t *buf, int n, int threshold, int zero_code);

/* The line of buf[start ...] on ncols columns as render_spans maps them, drawn at the codes `low` and `high`. */
void logic_spans(const uint8_t *buf, int n, int start, uint32_t spc_q8, logic_level_t level, int low, int high,
                 span_t *out, int ncols);
