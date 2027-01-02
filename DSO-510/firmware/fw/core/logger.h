#pragma once
#include <stdint.h>

/* DMA ring of n samples (n even) as two halves. `completed` = total half-buffer completions since the
   ring started (from the DMA interrupt: completion k, counting from 0, fills half k % 2). `*consumed` =
   completions already handled (start at 0). Returns the newest completed half to take (first = 0 or 1,
   -1 if nothing new) and how many samples were overwritten before they could be taken; advances
   *consumed to completed. Only the newest half is safe: with two or more pending, the DMA is already
   overwriting the older one. */
typedef struct { int first; uint32_t lost; } ring_pick_t;
ring_pick_t logger_pick(uint32_t completed, uint32_t *consumed, uint32_t n);
