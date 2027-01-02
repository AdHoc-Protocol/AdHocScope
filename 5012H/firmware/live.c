#include "common.h"
#include "live.h"

int trigger_hysteresis(int swing)
{
  const int h = swing / 4;
  return h < 1 ? 1 : h > 3 ? 3 : h;
}

// The newest event among the samples first ... last, by the rule of the trigger: below the level by more than the
// hysteresis, then above it ( a rise ). Looks back from 'last': the event is the earliest sample beyond the level
// that a sample beyond the hysteresis on the other side precedes. The samples are numbered from the start of the ring.
static bool find_last(const uint8_t *ring, uint32_t oldest, uint32_t first, uint32_t last, const LiveAsk *ask,
    uint32_t *event)
{
  const int level = ask->level, low = level - ask->hysteresis, high = level + ask->hysteresis;
  const bool rises = ask->edge != TRIGGER_EDGE_FALL, falls = ask->edge != TRIGGER_EDGE_RISE;
  uint32_t up = 0, down = 0;
  bool has_up = false, has_down = false;

  for (uint32_t i = last; (int32_t)(i - oldest) >= 0; i--)
  {
    const int v = ring[i & (LIVE_RING - 1)];

    if (has_up && v < low)
      return *event = up, (int32_t)(up - first) >= 0;
    if (has_down && v > high)
      return *event = down, (int32_t)(down - first) >= 0;

    if (rises && v > level)
      up = i, has_up = true;
    if (falls && v < level)
      down = i, has_down = true;
  }

  return false;
}

bool live_cut(Live *live, const uint8_t *ring, uint32_t total, const LiveAsk *ask, uint32_t *from, bool *triggered)
{
  if (total < LIVE_RECORD)
    return false;

  const uint32_t have = total < LIVE_RING - LIVE_MARGIN ? total : LIVE_RING - LIVE_MARGIN;
  const uint32_t oldest = total - have;
  const uint32_t post = LIVE_RECORD - ask->pre;
  uint32_t event;

  if (find_last(ring, oldest, oldest + ask->pre, total - post, ask, &event) &&
      (!live->seen || (int32_t)(event - live->event) > 0))
  {
    live->event = event;
    live->seen = true;
    *from = (event - ask->pre) & (LIVE_RING - 1);
    *triggered = true;
    return true;
  }

  if (ask->normal || total - (live->seen ? live->event : 0) <= ask->patience)
    return false;

  *from = (total - LIVE_RECORD) & (LIVE_RING - 1);
  *triggered = false;
  return true;
}
