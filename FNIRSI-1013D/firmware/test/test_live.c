//----------------------------------------------------------------------------------------------------------------------------------
// test_live.c - adhoc/live.c: the edge found in the stream's ring as the logger lays it, with its hysteresis, over the
// ring's end, and the record copied out as a capture lays it.
//----------------------------------------------------------------------------------------------------------------------------------

#include <string.h>

#include "test_util.h"
#include "live.h"

#define SIZE 1024u

static uint8_t ring[SIZE];

//Both channels in the 8-bit layout from byte `at` of the ring: sample i of channel ch is v(ch, i)
static live_line lay(uint32_t at, uint32_t count, int ch, uint8_t (*v)(int, uint32_t))
{
  live_line l = { ring, SIZE - 1, at, 4, (uint8_t)(2 * ch), 0, 0, { 1u << 24, 1u << 24 }, { 0, 0 } };
  uint32_t i;
  int k;

  memset(ring, 0xEE, sizeof(ring));

  for(i=0;i<count;i++)
    for(k=0;k<2;k++)
      ring[(at + (i >> 1) * 4 + 2 * k + (i & 1)) & (SIZE - 1)] = v(k, i);

  return l;
}

//A ramp of 40 samples up from 60 to 138, then again; the other channel a level
static uint8_t saw(int ch, uint32_t i)       { return ch ? 77 : (uint8_t)(60 + 2 * (i % 40)); }
static uint8_t noise(int ch, uint32_t i)     { (void)ch; return (uint8_t)(100 + (i * 7 + i / 3) % 3); }
//6 codes of signal, a period of 40
static uint8_t small(int ch, uint32_t i)     { (void)ch; return (uint8_t)(100 + ((i % 40) < 20 ? 0 : 6)); }
//a large square with a code of noise on its levels
static uint8_t noisy(int ch, uint32_t i)     { (void)ch; return (uint8_t)(((i % 100) < 50 ? 50 : 200) + (i & 1)); }

int main(void)
{
  live_line l;
  uint8_t out[128], wide[8] = { 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80 };
  uint32_t i;

  //The ramp crosses 100 upwards at sample 20 of each period: the last one below the end asked
  l = lay(0, 200, 0, saw);
  T_EQ(live_find(&l, 200, 0, 100, 0), 180);
  T_EQ(live_find(&l, 180, 0, 100, 0), 140);
  T_EQ(live_find(&l, 200, 181, 100, 0), -1);
  //the fall back to 60 at the start of a period
  T_EQ(live_find(&l, 200, 0, 100, 1), 160);

  //the same over the end of the ring, and the second channel of the words
  l = lay(SIZE - 40, 200, 0, saw);
  T_EQ(live_find(&l, 200, 0, 100, 0), 180);
  live_copy(&l, 40, 8, out);

  for(i=0;i<8;i++)
    T_EQ(out[i], saw(0, 40 + i));

  l = lay(SIZE - 40, 200, 1, saw);
  live_copy(&l, 0, 8, out);

  for(i=0;i<8;i++)
    T_EQ(out[i], 77);

  T_EQ(live_find(&l, 200, 0, 77, 0), -1);

  //A couple of codes of noise about the level is no edge; 6 codes of signal are
  l = lay(0, 200, 0, noise);
  T_EQ(live_find(&l, 200, 0, 101, 0), -1);
  l = lay(0, 200, 0, small);
  T_EQ(live_find(&l, 200, 0, 103, 0), 180);

  //Noise on the levels of a large signal: the edge itself, not the noise after it
  l = lay(0, 200, 0, noisy);
  T_EQ(live_find(&l, 200, 0, 200, 0), 150);

  //A sample at an end of the range is told
  l = lay(0, 200, 0, saw);
  T_FALSE(live_clipped(&l, 0, 200));
  ring[0] = 255;
  T_TRUE(live_clipped(&l, 0, 200));
  T_FALSE(live_clipped(&l, 2, 100));

  //One channel of 16 bits a sample: low then high, the codes by the gain
  {
    live_line w = { wide, 7, 0, 2, 0, 1, 0, { 1u << 16, 1u << 16 }, { 0, 0 } };

    live_copy(&w, 1, 3, out);
    T_MEM(out, wide + 2, 6);
    T_EQ(live_find(&w, 4, 0, 0x50, 0), 2);        //0x2010 0x4030 0x6050 0x8070 / 256 = 32 64 96 128
    T_EQ(live_find(&w, 4, 0, 50, 0), 1);
  }

  return t_report("test_live");
}
