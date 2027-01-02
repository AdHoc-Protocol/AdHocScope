//----------------------------------------------------------------------------------------------------------------------------------
// logic.c - see logic.h. The rules are the console's for an analog trace it reads as bits ( client-web/web/logic.ts ):
// halfway between the levels seen, or half the voltage of the logic named; a tenth of the span either way is hysteresis.
//----------------------------------------------------------------------------------------------------------------------------------

#include "logic.h"

#define QUIET_SPAN_MV     300       //levels closer than this are one level, and a quiet line is high when a logic one
#define QUIET_MV          1200      //could be there

//By InputMode: half the voltage of the logic and the hysteresis, mV at the probe tip; 0 - halfway between the levels
static const uint16_t threshold_mv[5]  = { 0, 0, 900, 1650, 2500 };
static const uint16_t hysteresis_mv[5] = { 0, 0, 180, 330, 500 };
static const uint16_t probe_tenths[7]  = { 5, 10, 100, 200, 500, 1000, 10000 };

//The raw number of a voltage at the probe tip
static int32_t raw_of(const logic_scale *s, int32_t mv)
{
  //codes x 256 of the voltage: mV x 1000 x 256 x 256 x 10 / ( uv_q8 x tenths )
  int64_t codes = (int64_t)mv * 655360000 / ((int64_t)s->uv_q8 * probe_tenths[s->probe < 7 ? s->probe : 1]);
  int64_t code  = s->zero_q8 + (s->invert ? -codes : codes);
  int64_t raw   = ((code * 256) - s->off_q16) * 256 / (s->gain_q24 ? s->gain_q24 : 1);

  raw *= s->records ? s->records : 1;

  return raw > INT32_MAX ? INT32_MAX : raw < INT32_MIN ? INT32_MIN : (int32_t)raw;
}

static void cut_between(logic_cut *c, int32_t a, int32_t b)
{
  c->up   = a > b ? a : b;
  c->down = a > b ? b : a;
}

void logic_cut_start(logic_cut *c, uint8_t mode, const logic_scale *s)
{
  int32_t a, b;

  c->invert  = s->invert;
  c->halfway = (mode >= 5) || !threshold_mv[mode];
  c->low     = INT32_MAX;
  c->top     = INT32_MIN;
  a          = raw_of(s, QUIET_SPAN_MV) - raw_of(s, 0);
  c->quiet_span = a < 0 ? -a : a;
  c->quiet      = raw_of(s, QUIET_MV);

  if(c->halfway)
  {
    cut_between(c, c->quiet, c->quiet);
    return;
  }

  a = raw_of(s, threshold_mv[mode] + hysteresis_mv[mode]);
  b = raw_of(s, threshold_mv[mode] - hysteresis_mv[mode]);
  cut_between(c, a, b);
}

//raw_of backwards, to the nearest code
uint8_t logic_cut_code(const logic_cut *c, const logic_scale *s)
{
  int64_t two  = (int64_t)c->down + c->up;                  //twice the middle: its half is not to be lost
  int64_t code = two * s->gain_q24 / (512 * (int64_t)(s->records ? s->records : 1)) + s->off_q16;  //x 2^16

  code = (code + 32768) / 65536;
  return code < 0 ? 0 : code > 255 ? 255 : (uint8_t)code;
}

//Halfway mode: all the levels there have been count
static void cut_seen(logic_cut *c, int32_t low, int32_t top)
{
  int32_t span, mid;

  if(low < c->low) c->low = low;
  if(top > c->top) c->top = top;

  span = c->top - c->low;

  if(span < c->quiet_span)
  {
    cut_between(c, c->quiet, c->quiet);
    return;
  }

  mid = c->low + span / 2;
  cut_between(c, mid + span / 10, mid - span / 10);
}

static int32_t sample_at(const uint8_t *data, uint32_t i, uint32_t width, int peak)
{
  if(peak)
    return (data[2 * i] + data[2 * i + 1]) >> 1;

  if(width == 1)
    return data[i];

  if(width == 2)
    return ((const uint16_t *)data)[i];

  return (int32_t)((const uint32_t *)data)[i];
}

uint32_t logic_pack_record(logic_cut *c, uint8_t *data, uint32_t samples, uint32_t width, int peak)
{
  uint32_t i, byte = 0;
  int32_t  v;
  int      state = -1;

  if(c->halfway && samples)
  {
    int32_t low = INT32_MAX, top = INT32_MIN;

    for(i=0;i<samples;i++)
    {
      v = sample_at(data, i, width, peak);

      if(v < low) low = v;
      if(v > top) top = v;
    }

    cut_seen(c, low, top);
  }

  //The byte of 8 samples is written after they are read, at a place none of the reads to come goes to
  for(i=0;i<samples;i++)
  {
    v = sample_at(data, i, width, peak);

    if(v > c->up)          state = 1;
    else if(v < c->down)   state = 0;
    else if(state < 0)     state = v > c->down + (c->up - c->down) / 2;

    byte |= (uint32_t)(state ^ c->invert) << (i & 7);

    if((i & 7) == 7)
    {
      data[i >> 3] = (uint8_t)byte;
      byte = 0;
    }
  }

  if(samples & 7)
    data[samples >> 3] = (uint8_t)byte;

  return (samples + 7) >> 3;
}

static void line_table(logic_line *l)
{
  uint32_t v;

  for(v=0;v<256;v++)
  {
    int32_t raw = (int32_t)(v << l->unit_shift) + l->bias;

    l->table[v]       = raw > l->cut.up;                    //after a low
    l->table[256 + v] = !(raw < l->cut.down);               //after a high
  }
}

void logic_line_start(logic_line *l, uint8_t mode, const logic_scale *s, int high8)
{
  logic_cut_start(&l->cut, mode, s);
  l->state      = 2;
  l->low        = 255;
  l->top        = 0;
  l->unit_shift = high8 ? 8 : 0;
  l->bias       = high8 ? 128 : 0;
  line_table(l);
}

uint32_t logic_pack_stream(logic_line *lines, const uint8_t *lane, uint32_t bpw, uint8_t *data, uint32_t bytes)
{
  uint32_t i, k, byte = 0;

  if(!bytes || !bpw)
    return 0;

  //Halfway mode takes these samples' levels before cutting them
  if(lines[0].cut.halfway || lines[1].cut.halfway)
  {
    uint8_t low[2] = { 255, 255 }, top[2] = { 0, 0 };

    for(i=0,k=0;i<bytes;i++)
    {
      uint8_t n = lane[k], v = data[i];

      if(v < low[n]) low[n] = v;
      if(v > top[n]) top[n] = v;

      if(++k == bpw) k = 0;
    }

    for(k=0;k<2;k++)
    {
      logic_line *l = &lines[k];

      if(!l->cut.halfway || (low[k] >= l->low && top[k] <= l->top))
        continue;

      if(low[k] < l->low) l->low = low[k];
      if(top[k] > l->top) l->top = top[k];

      cut_seen(&l->cut, (int32_t)((uint32_t)l->low << l->unit_shift) + l->bias,
                        (int32_t)((uint32_t)l->top << l->unit_shift) + l->bias);
      line_table(l);
    }
  }

  for(i=0,k=0;i<bytes;i++)
  {
    logic_line *l = &lines[lane[k]];
    uint8_t v = data[i];
    uint32_t state = l->state;

    if(state > 1)
    {
      int32_t raw = (int32_t)((uint32_t)v << l->unit_shift) + l->bias;

      state = raw > l->cut.down + (l->cut.up - l->cut.down) / 2;
    }

    state = l->table[(state << 8) | v];
    l->state = (uint8_t)state;
    byte |= (state ^ l->cut.invert) << (i & 7);

    if((i & 7) == 7)
    {
      data[i >> 3] = (uint8_t)byte;
      byte = 0;
    }

    if(++k == bpw) k = 0;
  }

  if(bytes & 7)
    data[bytes >> 3] = (uint8_t)byte;

  return (bytes + 7) >> 3;
}
