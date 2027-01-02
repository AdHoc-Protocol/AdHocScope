// The one input as a logic line: the samples of the capture memory against a threshold, packed into bits as they
// leave, the first in bit 0. A hysteresis keeps noise on a slow edge from being a row of edges: the line goes high at
// threshold + hysteresis or above, low below threshold - hysteresis.
#ifndef _LOGIC_H_
#define _LOGIC_H_

#include <stdint.h>

#define LOGIC_HYSTERESIS 4 // ADC codes, as the description says

typedef struct
{
  int low, high; // below low the line is 0, from high on it is 1, between them it stays
  int level;     // 0 or 1, carried from pack to pack of a frame
} Logic;

// The line of a frame whose first sample is `first`.
void logic_start(Logic *line, int threshold, int hysteresis, int first);

// `count` samples of the capture memory from `index`, a bit each. A multiple of 8 but at the end of a frame.
// Returns the bytes written.
int logic_bits(Logic *line, uint8_t *dst, int index, int count);

// The lowest and the highest level of each `block` samples, two bits to a block. A multiple of 4 blocks but at the
// end of a frame. Returns the bytes written.
int logic_peaks(Logic *line, uint8_t *dst, int index, int count, int block);

#endif // _LOGIC_H_
