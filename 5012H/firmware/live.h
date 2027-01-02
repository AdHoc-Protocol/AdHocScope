// Slow time bases. A record that takes long to fill is not waited for: the DMA runs round a ring without end, and
// every LIVE_EVERY_MS a record is cut from the newest samples, so the input is seen at once. The record is four times
// coarser than a whole one and as long in time. Nothing of the hardware here: the test on a computer drives it.
#ifndef _LIVE_H_
#define _LIVE_H_

#include <stdint.h>
#include <stdbool.h>

#define LIVE_FROM_NS  100000000u   // a record longer than this is cut from a running ring
#define LIVE_EVERY_MS 50
#define LIVE_COARSER  2            // the sample period is 1 << LIVE_COARSER of that of a whole record
#define LIVE_RING     (64 * 1024)  // samples, a power of two
#define LIVE_RECORD   (32 * 1024)  // samples of a record
#define LIVE_MARGIN   2048         // the oldest samples of the ring: the DMA writes over them while they are read

typedef struct
{
  uint32_t event; // the number, from the start of the ring, of the sample of the newest event shown
  bool     seen;  // there was one
} Live;

typedef struct
{
  int      level, hysteresis, edge; // of the trigger: codes, TRIGGER_EDGE_*
  bool     normal;                  // only events are shown
  uint32_t pre;                     // samples of a record before the trigger, 1 ... LIVE_RECORD - 1
  uint32_t patience;                // samples without an event before Auto shows the input as it is
} LiveAsk;

// The hysteresis of the trigger for a signal of 'swing' codes: 3, less where the signal would not leave it.
int trigger_hysteresis(int swing);

// 'total' samples were written since the ring started. True: there is a new record, *from - its first sample in
// the ring. Each event is shown once.
bool live_cut(Live *live, const uint8_t *ring, uint32_t total, const LiveAsk *ask, uint32_t *from, bool *triggered);

#endif // _LIVE_H_
