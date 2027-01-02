//----------------------------------------------------------------------------------------------------------------------------------
// test_logic.c - adhoc/logic.c: thresholds told in volts taken into raw numbers, hysteresis, the halfway threshold, the
// packing of a record and of a stream where they lie.
//----------------------------------------------------------------------------------------------------------------------------------

#include <string.h>

#include "test_util.h"
#include "logic.h"

//40 mV a code with a 1x probe, 0 V at code 100, raw = code
static const logic_scale plain = { 40000u * 256, 100 * 256, 1u << 24, 0, 1, 1, 0 };

static uint32_t bit(const uint8_t *data, uint32_t i) { return (data[i >> 3] >> (i & 7)) & 1; }

static void expect_size(uint32_t got, uint32_t want, const char *what)
{
  t_checks++;
  if(got != want) { t_failures++; printf("%s: %u bytes, not %u\n", what, got, want); }
}

//Volts at the input as a code of `plain`
#define CODE(mv) ((uint8_t)(100 + (mv) / 40))

static void expect_bits(const uint8_t *data, const char *bits, const char *what)
{
  uint32_t i;

  for(i=0;bits[i];i++)
  {
    t_checks++;
    if(bit(data, i) != (uint32_t)(bits[i] - '0')) { t_failures++; printf("%s: bit %u\n", what, i); }
  }
}

//The code a line was cut at, told for the trigger
static void test_level(void)
{
  logic_cut c;

  //3.3 V logic: half of 3.3 V
  logic_cut_start(&c, 3, &plain);
  t_checks++;
  if(logic_cut_code(&c, &plain) != 141) { t_failures++; printf("3.3 V level %u\n", logic_cut_code(&c, &plain)); }

  //halfway between the levels of the record
  {
    uint8_t w[] = { 100, 180, 100 };

    logic_cut_start(&c, 1, &plain);
    logic_pack_record(&c, w, 3, 1, 0);
    t_checks++;
    if(logic_cut_code(&c, &plain) != 140) { t_failures++; printf("halfway level %u\n", logic_cut_code(&c, &plain)); }
  }

  //an inverted input: the code is the ADC's, below 0 V
  {
    logic_scale s = plain;

    s.invert = 1;
    logic_cut_start(&c, 3, &s);
    t_checks++;
    if(logic_cut_code(&c, &s) != 59) { t_failures++; printf("inverted level %u\n", logic_cut_code(&c, &s)); }
  }
}

static void test_record(void)
{
  //3.3 V logic: above 1.98 V high, below 1.32 V low, between as before
  uint8_t v[] = { CODE(0), CODE(2100), CODE(1600), CODE(1000), CODE(1600), CODE(2000), CODE(3300), CODE(0), CODE(3300), CODE(0) };
  logic_cut c;

  logic_cut_start(&c, 3, &plain);
  expect_size(logic_pack_record(&c, v, 10, 1, 0), 2, "10 samples");
  expect_bits(v, "0110011010", "3.3 V logic");

  //halfway between the levels seen, whatever they are
  {
    uint8_t w[] = { 100, 101, 140, 141, 121, 119, 100 };

    logic_cut_start(&c, 1, &plain);
    logic_pack_record(&c, w, 7, 1, 0);
    expect_bits(w, "0011110", "halfway");
  }

  //a quiet line: high when a logic one could be there
  {
    uint8_t w[] = { CODE(3300), CODE(3300), CODE(3300) };

    logic_cut_start(&c, 1, &plain);
    logic_pack_record(&c, w, 3, 1, 0);
    expect_bits(w, "111", "quiet and high");
  }

  //an inverted input is cut as it is shown: -3.3 V there is 3.3 V on the screen
  {
    logic_scale s = plain;
    uint8_t w[] = { CODE(0), 100 - 165, CODE(0) };

    s.invert = 1;
    logic_cut_start(&c, 3, &s);
    w[1] = 0;                                              //-4 V
    logic_pack_record(&c, w, 3, 1, 0);
    expect_bits(w, "010", "inverted");
  }

  //a 10x probe: a tenth of the volts at the input
  {
    logic_scale s = plain;
    uint8_t w[] = { CODE(0), CODE(330), CODE(0) };

    s.probe = 2;
    logic_cut_start(&c, 3, &s);
    logic_pack_record(&c, w, 3, 1, 0);
    expect_bits(w, "010", "10x probe");
  }

  //two bytes a sample, the sum of 4 readings
  {
    logic_scale s = plain;
    union { uint16_t half[3]; uint8_t byte[6]; } w = { { 4 * CODE(0), 4 * CODE(3300), 4 * CODE(0) } };

    s.records = 4;
    logic_cut_start(&c, 3, &s);
    expect_size(logic_pack_record(&c, w.byte, 3, 2, 0), 1, "sums");
    expect_bits(w.byte, "010", "sums");
  }
}

static void test_stream(void)
{
  //a word of two channels in Raw8: two samples of CH1, then two of CH2
  static const uint8_t lane[4] = { 0, 0, 1, 1 };
  logic_line line[2];
  uint8_t data[16], again[16];
  uint32_t i;

  for(i=0;i<16;i++)
    data[i] = lane[i % 4] ? CODE(i < 8 ? 3300 : 0) : CODE(i & 1 ? 3300 : 0);

  memcpy(again, data, sizeof data);
  logic_line_start(&line[0], 3, &plain, 0);
  logic_line_start(&line[1], 3, &plain, 0);
  expect_size(logic_pack_stream(line, lane, 4, data, 16), 2, "16 bytes of a stream");
  expect_bits(data, "0111011101000100", "stream");

  //between the levels the next call goes on with the state of the last
  logic_line_start(&line[0], 3, &plain, 0);
  logic_line_start(&line[1], 3, &plain, 0);
  logic_pack_stream(line, lane, 4, again, 8);
  again[8] = CODE(1600);                                   //CH1 after a high stays high
  again[9] = CODE(1600);
  again[10] = again[11] = CODE(0);
  logic_pack_stream(line, lane, 4, again + 8, 4);
  expect_bits(again + 8, "1100", "state across calls");

  //High8: a byte is the upper half of a 16-bit sample
  {
    logic_scale s = plain;
    static const uint8_t one[1] = { 0 };
    uint8_t w[3] = { CODE(0), CODE(3300), CODE(0) };

    s.gain_q24 = 1u << 16;                                 //code = raw / 256
    logic_line_start(&line[0], 3, &s, 1);
    logic_line_start(&line[1], 3, &s, 1);
    logic_pack_stream(line, one, 1, w, 3);
    expect_bits(w, "010", "High8");
  }

  //halfway: the levels of the samples seen so far
  {
    static const uint8_t one[1] = { 0 };
    uint8_t w[4] = { 100, 140, 100, 140 };

    logic_line_start(&line[0], 1, &plain, 0);
    logic_line_start(&line[1], 1, &plain, 0);
    logic_pack_stream(line, one, 1, w, 4);
    expect_bits(w, "0101", "halfway stream");
  }
}

int main(void)
{
  test_level();
  test_record();
  test_stream();
  return t_report("test_logic");
}
