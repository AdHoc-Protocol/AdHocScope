//----------------------------------------------------------------------------------------------------------------------------------
// logic.h - an input used as a logic line: its samples cut against a threshold with hysteresis and sent a bit a sample,
// an eighth of the bytes. The numbers compared are the raw ones the samples are in, so a threshold given in volts is
// taken there once: by the channel's Scaling, the same numbers the consoles get. No floating point.
//----------------------------------------------------------------------------------------------------------------------------------

#ifndef LOGIC_H
#define LOGIC_H

#include <stdint.h>

//What the threshold is told from: the fields of the channel's Scaling pack
typedef struct
{
  uint32_t uv_q8;           //uV a code x 256 with a 1x probe
  int32_t  zero_q8;         //the code of 0 V x 256
  uint32_t gain_q24;        //code = raw x gain_q24 / 2^24 + off_q16 / 2^16
  int32_t  off_q16;
  uint32_t records;         //raw is the sum of that many readings
  uint8_t  probe;           //gen·__·FNIRSI1013D_Probe
  uint8_t  invert;          //the input is shown, and so cut, with its sign turned
} logic_scale;

typedef struct
{
  int32_t up, down;         //raw: above up - high, below down - low, between - as before
  int32_t quiet_span;       //halfway mode: levels closer than this are one level ...
  int32_t quiet;            //... cut here
  int32_t low, top;         //halfway mode: the levels seen
  uint8_t halfway, invert;
} logic_cut;

//mode: gen·__·FNIRSI1013D_InputMode, above Analog
void logic_cut_start(logic_cut *c, uint8_t mode, const logic_scale *s);

//The ADC code the line is cut at, the middle of its hysteresis, as a trigger level takes a code. After a record the
//threshold of a halfway mode is that of the record
uint8_t logic_cut_code(const logic_cut *c, const logic_scale *s);

//A whole record of `samples` samples of `width` bytes each ( 1, 2 or 4; peak: two one-byte readings a sample ), packed
//where it lies. Returns the bytes left
uint32_t logic_pack_record(logic_cut *c, uint8_t *data, uint32_t samples, uint32_t width, int peak);

//A line of a stream: a sample is a byte
typedef struct
{
  logic_cut cut;
  uint8_t   table[512];     //[ state x 256 + sample ] - the state after the sample
  uint8_t   state;          //2 - no sample yet
  uint8_t   low, top;       //the bytes seen
  uint8_t   unit_shift;     //raw = ( sample << unit_shift ) + bias
  int16_t   bias;
} logic_line;

void logic_line_start(logic_line *l, uint8_t mode, const logic_scale *s, int high8);

//`bytes` of a stream, a whole number of words of `bpw` bytes; byte k of a word is of lines[lane[k]]. Packed where they
//lie, a bit a byte; returns the bytes left. The state of the lines goes on to the next call
uint32_t logic_pack_stream(logic_line *lines, const uint8_t *lane, uint32_t bpw, uint8_t *data, uint32_t bytes);

#endif /* LOGIC_H */
