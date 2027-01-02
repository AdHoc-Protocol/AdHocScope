//----------------------------------------------------------------------------------------------------------------------------------
// live.h - the live picture of the slow time bases: one channel in the ring of the stream, read where it lies. The edge
// trigger is found here, as the FPGA's circuit is not running while the stream is; the record is copied out as a capture
// lays it in a Frame. No floating point.
//----------------------------------------------------------------------------------------------------------------------------------

#ifndef LIVE_H
#define LIVE_H

#include <stdint.h>

typedef struct
{
  const uint8_t *ring;      //bytes of the stream, its words as the logger lays them
  uint32_t mask;            //the ring's size - 1, the size a power of two
  uint32_t at;              //where the first word of the window lies
  uint8_t  bpw;             //bytes of a word: two a channel
  uint8_t  lane;            //where the channel's pair lies in a word
  uint8_t  wide;            //a sample of 16 bits a word ( a filter, peak detect ), else two of 8 bits
  uint8_t  peak;            //the two bytes are the lowest and the highest reading
  uint32_t gain_q24[2];     //code = raw x gain_q24 / 2^24 + off_q16 / 2^16, the even samples and the odd
  int32_t  off_q16[2];
} live_line;

//The last sample from `from` and below `count` at which the line crosses `level`; -1: none. It crosses after it was
//beyond the level by the hysteresis: an eighth of the swing of the samples, at least a quarter of it, but never more
//than 4 codes asked for that way - a signal of a few codes still triggers
int32_t live_find(const live_line *l, uint32_t count, uint32_t from, uint8_t level, int falling);

//The samples first .. first + count - 1 as they stand in a Frame: a byte a sample, two of a wide line. first is even:
//the cores take turns
void live_copy(const live_line *l, uint32_t first, uint32_t count, uint8_t *dst);

//Whether any of these samples is at an end of the converter's range
int live_clipped(const live_line *l, uint32_t first, uint32_t count);

#endif
