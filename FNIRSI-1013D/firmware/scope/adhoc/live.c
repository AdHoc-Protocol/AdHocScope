//----------------------------------------------------------------------------------------------------------------------------------
// live.c - see live.h
//----------------------------------------------------------------------------------------------------------------------------------

#include "live.h"

//Where the bytes of sample i begin
static inline uint32_t place(const live_line *l, uint32_t i)
{
  return l->wide ? l->at + i * l->bpw + l->lane : l->at + (i >> 1) * l->bpw + l->lane + (i & 1);
}

//The code of sample i x 256
static inline int32_t code_q8(const live_line *l, uint32_t i)
{
  uint32_t at = place(l, i), raw = l->ring[at & l->mask];

  if(l->wide)
    raw = l->peak ? (raw + l->ring[(at + 1) & l->mask]) >> 1 : raw | (uint32_t)l->ring[(at + 1) & l->mask] << 8;

  return (int32_t)(((uint64_t)raw * l->gain_q24[i & 1]) >> 16) + (l->off_q16[i & 1] >> 8);
}

int32_t live_find(const live_line *l, uint32_t count, uint32_t from, uint8_t level, int falling)
{
  int32_t mn = INT32_MAX, mx = INT32_MIN, v, swing, h, least, sign = falling ? -1 : 1, at, last = -1;
  uint32_t i;
  int armed = 0;

  for(i=0;i<count;i++)
  {
    v = code_q8(l, i);

    if(v < mn) mn = v;
    if(v > mx) mx = v;
  }

  if(!count)
    return -1;

  swing = (mx - mn) >> 8;
  least = swing / 4;
  least = least < 1 ? 1 : least > 4 ? 4 : least;
  h     = swing / 8 > least ? swing / 8 : least;
  at    = sign * ((int32_t)level << 8);

  //A falling edge is a rising one of the line turned over
  for(i=0;i<count;i++)
  {
    v = sign * code_q8(l, i);

    if(v < at - (h << 8))
      armed = 1;
    else if(armed && v >= at)
    {
      armed = 0;

      if(i >= from)
        last = (int32_t)i;
    }
  }

  return last;
}

void live_copy(const live_line *l, uint32_t first, uint32_t count, uint8_t *dst)
{
  uint32_t i;

  for(i=0;i<count;i++)
  {
    uint32_t at = place(l, first + i);

    if(l->wide)
    {
      dst[2 * i]     = l->ring[at & l->mask];
      dst[2 * i + 1] = l->ring[(at + 1) & l->mask];
    }
    else
      dst[i] = l->ring[at & l->mask];
  }
}

int live_clipped(const live_line *l, uint32_t first, uint32_t count)
{
  uint32_t i;

  for(i=0;i<count;i++)
  {
    int32_t v = code_q8(l, first + i);

    if(v < 128 || v > 254 * 256 + 128)
      return 1;
  }

  return 0;
}
