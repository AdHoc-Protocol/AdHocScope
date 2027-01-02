// See logic.h. Built into the firmware and into the virtual instrument.
#include <stdbool.h>
#include "logic.h"
#include "capture.h"

// The level after the sample `s`: set from high on, kept from low on, else cleared. No branch: the samples of an
// edge are as fast as the rest.
#define STEP(s) (level = ((s) >= high) | (level & ((s) >= low)))

void logic_start(Logic *line, int threshold, int hysteresis, int first)
{
  line->low = threshold - hysteresis;
  line->high = threshold + hysteresis;
  line->level = first >= threshold;
}

int logic_bits(Logic *line, uint8_t *dst, int index, int count)
{
  const uint8_t *memory = capture_memory();
  const int low = line->low, high = line->high;
  int level = line->level, n = 0, k = 0;
  uint32_t bits = 0;

  while (count > 0)
  {
    const uint8_t *p = memory + index;
    int size = CAPTURE_BUFFER_SIZE - index;

    if (size > count)
      size = count;
    count -= size;
    index = (index + size) & (CAPTURE_BUFFER_SIZE - 1);

    while (size > 0)
    {
      if (k == 0 && size >= 8)
      {
        uint32_t b;
        b = STEP(p[0]);
        b |= STEP(p[1]) << 1;
        b |= STEP(p[2]) << 2;
        b |= STEP(p[3]) << 3;
        b |= STEP(p[4]) << 4;
        b |= STEP(p[5]) << 5;
        b |= STEP(p[6]) << 6;
        b |= STEP(p[7]) << 7;
        dst[n++] = (uint8_t)b;
        p += 8;
        size -= 8;
      }
      else // a byte that is cut by the end of the memory, or the last one
      {
        bits |= (uint32_t)STEP(*p) << k;
        p++;
        size--;
        if (++k == 8)
        {
          dst[n++] = (uint8_t)bits;
          bits = 0;
          k = 0;
        }
      }
    }
  }

  if (k)
    dst[n++] = (uint8_t)bits;

  line->level = level;
  return n;
}

int logic_peaks(Logic *line, uint8_t *dst, int index, int count, int block)
{
  const uint8_t *memory = capture_memory();
  const int low = line->low, high = line->high;
  int level = line->level, n = 0, k = 0;
  uint32_t bits = 0;

  while (count > 0)
  {
    const int size = count < block ? count : block;
    const int first = memory[index];
    uint8_t range[2];

    capture_peaks(range, index, size, size); // the lowest and the highest code, as fast as for an analog trace

    // Was the line 0 anywhere in the block, was it 1 anywhere?
    const int zero = range[0] < low || (!level && first < high);
    const int one = range[1] >= high || (level && first >= low);

    bits |= (uint32_t)((zero ^ 1) | (one << 1)) << k;

    if (range[1] >= high && range[0] < low) // both: the last sample outside the hysteresis tells the level
    {
      for (int i = index + size - 1; ; i--)
      {
        const int s = memory[i & (CAPTURE_BUFFER_SIZE - 1)];

        if (s >= high || s < low)
        {
          level = s >= high;
          break;
        }
      }
    }
    else if (range[1] >= high)
      level = 1;
    else if (range[0] < low)
      level = 0;

    if ((k += 2) == 8)
    {
      dst[n++] = (uint8_t)bits;
      bits = 0;
      k = 0;
    }

    index = (index + size) & (CAPTURE_BUFFER_SIZE - 1);
    count -= size;
  }

  if (k)
    dst[n++] = (uint8_t)bits;

  line->level = level;
  return n;
}
