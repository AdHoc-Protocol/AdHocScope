/*
 * The AdHoc session of the extension. The stock USB handler gives us every packet of the serial port; until a client
 * opens a session they all belong to the stock console. A session is opened ( and ended ) by one packet of 8 bytes,
 * OPEN: the extension hears neither DTR nor the closing of the port, so a client sends it each time it starts.
 *
 * A session speaks the link DSOTC3Link of common/protocol/AdHocScope.cs: the instrument sends one byte, the id of the
 * link, then the packs follow one another as a plain stream, both ways: no frames, nothing says where a pack begins.
 * So all that was queued or half sent before an OPEN is thrown away, the id goes once, LEAD after the OPEN, and a
 * stream that cannot be read ends the session: nothing more is sent until the next OPEN.
 *
 * Everything but the receipt of the packets runs in the main loop, where the stock routines may be called.
 */
#include <string.h>
#include "gen/DSOTC3.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"
#include "ext.h"

#define VERSION_MAJOR 1
#define VERSION_MINOR 0
#define VERSION_PATCH 0

// ---------------------------------------------------------------- packets in ( interrupt context )

// The 8th byte: 1 - open a session, 0 - give the port back to the stock console.
static const uint8_t s_open[7] = { 0xAD, 0x0C, 'A', 'd', 'H', 'o', 'c' };

#define RX_BYTES 512u // a power of two; a client sends a few small packs at a time
#define QUEUE    3u   // [SendQueue(8)]
// Between an OPEN and the id, 50 ms at the 144 MHz the processor can run at most ( longer on a slower clock ): the
// client has opened its port and dropped what waited there.
#define LEAD_CYCLES 7200000u

static struct
{
  volatile uint32_t head;    // free running
  volatile uint32_t tail;    // of the main loop
  volatile uint32_t start;   // head when the session was opened
  volatile uint32_t session; // counts the OPEN packets
  volatile bool     open, lost;
  uint8_t data[RX_BYTES];
} s_rx;

bool remote_packet(const uint8_t *data, uint32_t len)
{
  if (len == 8 && data[7] <= 1 && memcmp(data, s_open, sizeof s_open) == 0)
  {
    s_rx.open = data[7] != 0;
    s_rx.lost = false;
    s_rx.start = s_rx.tail = s_rx.head;
    s_rx.session++;
    return true;
  }

  if (!s_rx.open)
    return false;

  const uint32_t head = s_rx.head;

  if (head - s_rx.tail + len > RX_BYTES)
  {
    s_rx.lost = true;
    return true;
  }

  for (uint32_t i = 0; i < len; i++)
    s_rx.data[(head + i) % RX_BYTES] = data[i]; // a mask: RX_BYTES is a power of two

  mem_barrier();
  s_rx.head = head + len;
  return true;
}

// ---------------------------------------------------------------- the session

// The connection, its parser and its serializer lie in static storage. The queue and the handler lists are made once,
// at the first OPEN; the few slots of the serializer come from the heap at each OPEN and go back to it when the session
// ends.
static gen·DSOTC3Link·Connection s_connection;
static gen·DSOTC3Link·Receiver s_receiver_host;
static adhoc·connection·receiver·Receiver s_receiver;
static adhoc·connection·transmitter·Transmitter s_transmitter;

static gen·DSOTC3Link·Connection *conn; // &s_connection while a session is open
static adhoc·BytesDst sink;
static adhoc·BytesSrc source;
static bool broken;
static bool lead; // the first byte of the session, the id of the link, is still owed
static uint32_t lead_from; // cycles at the OPEN
static uint32_t session_seen;

// Owed to the client.
enum
{
  W_INFO         = 1u << 0,
  W_STATUS       = 1u << 1,
  W_VERTICAL     = 1u << 2,
  W_HORIZONTAL   = 1u << 3,
  W_TRIGGER      = 1u << 4,
  W_GENERATOR    = 1u << 5,
  W_TESTER       = 1u << 6,
  W_SUBSCRIPTION = 1u << 7,
  W_PROBLEM      = 1u << 8,
  W_STATE        = W_INFO | W_STATUS | W_VERTICAL | W_HORIZONTAL | W_TRIGGER | W_GENERATOR | W_TESTER | W_SUBSCRIPTION,
};
static uint32_t want;

// Packs the queue reads in place: each is not touched while its bit of `flying` is set.
enum { F_TESTER = 1u << 0, F_FRAME = 1u << 1, F_ROLL = 1u << 2 };
static uint32_t flying;
static gen·__·DSOTC3_Tester tester_pack;
static gen·__·DSOTC3_Frame frame_pack;
static gen·__·DSOTC3_Roll roll_pack;
#define ROLL_PACK 128u // ROLL_SAMPLES of the protocol
static uint16_t roll_out[ROLL_PACK]; // of the pack: the ring goes on while the computer does not read

static struct { bool frames, roll, settings; } sub;
static uint32_t roll_next;
static uint8_t problem;

// Taken and not sent: what the instrument has counted, and what the client has been told of it.
static uint32_t roll_skipped, roll_skipped_told, frames_skipped_told;

// The words of the stock firmware the setting groups are made of, as the client has them. Comparing them costs a few
// loads a pass; a pack is built only when one has changed.
enum
{
  R_VDIV, R_PROBE, R_COUPLING, R_POSITION,         // Vertical
  R_TDIV,                                          // Horizontal
  R_TRIGMODE, R_EDGE, R_LEVEL, R_STOP,             // Trigger
  R_WAVE, R_FREQUENCY, R_DUTY, R_AMPLITUDE,        // Generator
  R_SCREEN,                                        // Status
  R_COUNT
};
static uint32_t have[R_COUNT];

// The serializer's output, sent a packet at a time: whole packets, so a long pack goes in full ones.
#define PACKET  62 // short of 64, and even: the next one starts on a halfword
static uint16_t tx[4 * PACKET / 2];
static int tx_at, tx_size;

// ---------------------------------------------------------------- the present values

static float float_of(uint32_t bits)
{
  float f;
  memcpy(&f, &bits, 4);
  return f;
}

static uint32_t bits_of(float f)
{
  uint32_t bits;
  memcpy(&bits, &f, 4);
  return bits;
}

static uint32_t at_most(uint32_t v, uint32_t max) { return v > max ? max : v; }

static int8_t position_of(int32_t v) { return (int8_t)(v < -99 ? -99 : v > 99 ? 99 : v); }

// The input read as a logic line: a setting of the session alone, the stock firmware knows nothing of it.
static struct { bool logic, relined; int32_t threshold; } line_in; // relined: it is read another way than before
static uint8_t logic_bits[FRAME_SAMPLES / 8]; // of the Frame of a logic line
static bool slot_freed; // the Frame in flight does not read its burst: the slot was freed when it was queued

static void line_reset(void)
{
  line_in.logic = line_in.relined = false;
  line_in.threshold = 2048;
}

static gen·__·DSOTC3_Vertical vertical_now(void)
{
  gen·__·DSOTC3_Vertical p = gen·__·DSOTC3_Vertical·from_u64(gen·__·DSOTC3_Vertical·DEFAULT);
  gen·__·DSOTC3_Vertical·set_volts_div(&p, (gen·__·VoltsDiv)at_most(scope_get_vdiv(), 9));
  gen·__·DSOTC3_Vertical·set_probe(&p, (gen·__·Probe)at_most(scope_get_probe(), 1));
  gen·__·DSOTC3_Vertical·set_coupling(&p, (gen·__·CouplingAcDc)at_most(scope_get_coupling(), 1));
  gen·__·DSOTC3_Vertical·set_position(&p, position_of(SS_I32(SS_POSITION)));
  gen·__·DSOTC3_Vertical·set_logic(&p, line_in.logic);
  gen·__·DSOTC3_Vertical·set_threshold(&p, (uint16_t)line_in.threshold);
  return p;
}

static gen·__·DSOTC3_Horizontal horizontal_now(void)
{
  gen·__·DSOTC3_Horizontal p = gen·__·DSOTC3_Horizontal·from_u64(gen·__·DSOTC3_Horizontal·DEFAULT);
  gen·__·DSOTC3_Horizontal·set_time_div(&p, (gen·__·DSOTC3_TimeDiv)at_most(scope_get_tdiv(), 21));
  return p;
}

static gen·__·DSOTC3_Trigger trigger_now(void)
{
  gen·__·DSOTC3_Trigger p = gen·__·DSOTC3_Trigger·from_u64(gen·__·DSOTC3_Trigger·DEFAULT);
  gen·__·DSOTC3_Trigger·set_mode(&p, (gen·__·BasicTriggerMode)at_most(SS_U32(SS_TRIGMODE), 2));
  gen·__·DSOTC3_Trigger·set_edge(&p, (gen·__·Edge)at_most(SS_U32(SS_EDGE), 1));
  gen·__·DSOTC3_Trigger·set_level(&p, position_of(SS_I32(SS_TRIGGER)));
  gen·__·DSOTC3_Trigger·set_running(&p, !scope_get_run_stop());
  return p;
}

static gen·__·DSOTC3_Generator generator_now(void)
{
  GenSetting g;
  gen_get(&g);
  gen·__·DSOTC3_Generator p = gen·__·DSOTC3_Generator·from_u64(gen·__·DSOTC3_Generator·DEFAULT);
  gen·__·DSOTC3_Generator·set_wave(&p, (gen·__·DSOTC3_Wave)at_most(g.wave, 5));
  gen·__·DSOTC3_Generator·set_frequency_hz(&p, g.freq < 1 ? 1 : at_most(g.freq, 100000));
  gen·__·DSOTC3_Generator·set_duty(&p, (uint8_t)at_most(g.duty, 100));
  const uint32_t mv = (uint32_t)(float_of(g.amp) * 1000.0f + 0.5f);
  gen·__·DSOTC3_Generator·set_amplitude_mv(&p, (uint16_t)(mv < 10 ? 10 : at_most(mv, 3300)));
  return p;
}

static gen·__·DSOTC3_Status status_now(void)
{
  gen·__·DSOTC3_Status p = gen·__·DSOTC3_Status·from_u64(0);
  const uint32_t mode = scope_get_mode();
  gen·__·DSOTC3_Status·set_screen(&p, (gen·__·DSOTC3_Screen)(mode <= 6 ? mode : 0));
  return p;
}

static void read_settings(uint32_t now[R_COUNT])
{
  GenSetting g;
  gen_get(&g);
  now[R_VDIV] = scope_get_vdiv();
  now[R_PROBE] = scope_get_probe();
  now[R_COUPLING] = scope_get_coupling();
  now[R_POSITION] = SS_U32(SS_POSITION);
  now[R_TDIV] = scope_get_tdiv();
  now[R_TRIGMODE] = SS_U32(SS_TRIGMODE);
  now[R_EDGE] = SS_U32(SS_EDGE);
  now[R_LEVEL] = SS_U32(SS_TRIGGER);
  now[R_STOP] = scope_get_run_stop();
  now[R_WAVE] = g.wave;
  now[R_FREQUENCY] = g.freq;
  now[R_DUTY] = g.duty;
  now[R_AMPLITUDE] = g.amp;
  now[R_SCREEN] = scope_get_mode();
}

// The words from..to - 1 of `now` against what the client has; `tell` - the client is told now.
static bool differ(const uint32_t now[R_COUNT], int from, int to, bool tell)
{
  bool changed = false;

  for (int i = from; i < to; i++)
  {
    changed |= have[i] != now[i];
    if (tell)
      have[i] = now[i];
  }

  return changed;
}

static void find_changes(void)
{
  uint32_t now[R_COUNT];
  read_settings(now);

  if (differ(now, R_VDIV, R_TDIV, false))
    want |= W_VERTICAL;
  if (differ(now, R_TDIV, R_TRIGMODE, false))
    want |= W_HORIZONTAL;
  if (differ(now, R_TRIGMODE, R_WAVE, false))
    want |= W_TRIGGER;
  if (differ(now, R_WAVE, R_SCREEN, false))
    want |= W_GENERATOR;
  if (differ(now, R_SCREEN, R_COUNT, false))
    want |= W_STATUS;
}

// The group has been queued: the client has these words.
static void told(int from, int to)
{
  uint32_t now[R_COUNT];
  read_settings(now);
  (void)differ(now, from, to, true);
}

// ---------------------------------------------------------------- replies

// One owed pack; false - the queue has no room, try later.
static bool send_one(uint32_t bit)
{
  switch (bit)
  {
    case W_INFO:
    {
      gen·__·DSOTC3_Info p = gen·__·DSOTC3_Info·from_u64(0);
      gen·__·DSOTC3_Info·set_major(&p, VERSION_MAJOR);
      gen·__·DSOTC3_Info·set_minor(&p, VERSION_MINOR);
      gen·__·DSOTC3_Info·set_patch(&p, VERSION_PATCH);
      return gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Info(p, conn);
    }
    case W_STATUS:
    {
      if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Status(status_now(), conn))
        return false;
      told(R_SCREEN, R_COUNT);
      return true;
    }
    case W_VERTICAL:
    {
      if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Vertical(vertical_now(), conn))
        return false;
      told(R_VDIV, R_TDIV);
      return true;
    }
    case W_HORIZONTAL:
    {
      if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Horizontal(horizontal_now(), conn))
        return false;
      told(R_TDIV, R_TRIGMODE);
      return true;
    }
    case W_TRIGGER:
    {
      if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Trigger(trigger_now(), conn))
        return false;
      told(R_TRIGMODE, R_WAVE);
      return true;
    }
    case W_GENERATOR:
    {
      if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Generator(generator_now(), conn))
        return false;
      told(R_WAVE, R_SCREEN);
      return true;
    }
    case W_TESTER:
    {
      if (flying & F_TESTER)
        return false;
      uint32_t stray[TESTER_PAIRS], scale;
      tester_read(stray, &scale);
      memcpy(tester_pack.stray_pf, stray, sizeof tester_pack.stray_pf);
      tester_pack.stray_pf_some = true;
      tester_pack.scale_5v = float_of(scale);
      if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Tester(&tester_pack, conn))
        return false;
      flying |= F_TESTER;
      return true;
    }
    case W_SUBSCRIPTION:
    {
      gen·__·DSOTC3_Subscription p = gen·__·DSOTC3_Subscription·from_u64(gen·__·DSOTC3_Subscription·DEFAULT);
      gen·__·DSOTC3_Subscription·set_frames(&p, sub.frames);
      gen·__·DSOTC3_Subscription·set_roll(&p, sub.roll);
      gen·__·DSOTC3_Subscription·set_settings(&p, sub.settings);
      return gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Subscription(p, conn);
    }
    default: // W_PROBLEM
    {
      gen·__·DSOTC3_Problem p = gen·__·DSOTC3_Problem·from_u64(0);
      gen·__·DSOTC3_Problem·set_code(&p, (gen·__·DSOTC3_Problem_Code)problem);
      return gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Problem(p, conn);
    }
  }
}

static void send_owed(void)
{
  while (want)
  {
    const uint32_t bit = want & (0u - want);
    if (!send_one(bit))
      return;
    want &= ~bit;
  }
}

// ---------------------------------------------------------------- streams

static void list_of(adhoc·collections·UShortList *list, const uint16_t *values, int size)
{
  list->values = (uint16_t *)values; // read in place, never changed or freed
  list->length = list->size = size;
}

static void stream_lost(void)
{
  if (!(sub.frames || sub.roll) || (flying & (F_FRAME | F_ROLL))) // between two packs of the stream
    return;

  const int32_t bursts = (int32_t)(frames_skipped() - frames_skipped_told);
  const uint32_t samples = roll_skipped - roll_skipped_told;

  if (bursts <= 0 && !samples)
    return;

  gen·__·DSOTC3_Lost p = gen·__·DSOTC3_Lost·from_u64(0);
  gen·__·DSOTC3_Lost·set_bursts(&p, bursts > 0 ? (uint32_t)bursts : 0);
  gen·__·DSOTC3_Lost·set_samples(&p, samples);

  if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Lost(p, conn))
    return;

  if (bursts > 0)
    frames_skipped_told += (uint32_t)bursts;
  roll_skipped_told += samples;
}

// One bit a sample, by the rule of LOGIC_HYSTERESIS: bit i % 8 of byte i / 8 is sample i.
static void line_of(uint8_t *bits, const uint16_t *samples)
{
  const int32_t high = line_in.threshold + LOGIC_HYSTERESIS, low = line_in.threshold - LOGIC_HYSTERESIS;
  uint32_t v = samples[0] >= line_in.threshold;

  for (int i = 0; i < FRAME_SAMPLES / 8; i++)
  {
    uint32_t byte = 0;

    for (int k = 0; k < 8; k++)
    {
      const int32_t s = *samples++;

      if (s >= high)
        v = 1;
      else if (s < low)
        v = 0;
      byte |= v << k;
    }

    bits[i] = (uint8_t)byte;
  }
}

static void stream_frame(void)
{
  if (!sub.frames || (flying & F_FRAME))
    return;

  const Frame *f = frame_ready();

  if (!f)
    return;

  gen·__·DSOTC3_Frame·set_volts_div(&frame_pack, (gen·__·VoltsDiv)at_most(f->vdiv, 9));
  gen·__·DSOTC3_Frame·set_time_div(&frame_pack, (gen·__·DSOTC3_TimeDiv)at_most(f->tdiv, 21));
  gen·__·DSOTC3_Frame·set_probe(&frame_pack, (gen·__·Probe)at_most(f->probe, 1));
  frame_pack.gain = f->gain;
  frame_pack.sample_rate_ksps = float_of(f->sample_rate);
  const bool logic = line_in.logic;

  if (logic)
  {
    line_of(logic_bits, f->samples);
    frame_pack.logic_samples.values = logic_bits; // read in place, never changed or freed
    frame_pack.logic_samples.length = frame_pack.logic_samples.size = sizeof logic_bits;
  }
  else
    list_of(&frame_pack.samples, f->samples, FRAME_SAMPLES);

  frame_pack.samples_some = !logic;
  frame_pack.logic_samples_some = logic;

  if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Frame(&frame_pack, f->sequence, conn))
    return; // the burst stays in its slot

  flying |= F_FRAME;
  slot_freed = logic;

  if (logic)
    frame_done(); // the bits are made: the captures go on while the line is busy
}

static void stream_roll(void)
{
  if (!sub.roll || (flying & F_ROLL))
    return;

  const uint32_t count = g_roll.count, base = g_roll.base;

  if ((int32_t)(roll_next - base) < 0) // the time base has changed
    roll_next = base;

  uint32_t n = count - roll_next;

  if (n == 0 || (int32_t)n < 0)
    return;

  if (n > ROLL_RING - 2 * ROLL_PACK) // too far behind: the writer is about to take these
  {
    roll_skipped += n - ROLL_RING / 2;
    roll_next = count - ROLL_RING / 2;
    n = ROLL_RING / 2;
  }

  const uint32_t at = roll_next % ROLL_RING;

  if (n > ROLL_PACK)
    n = ROLL_PACK;

  for (uint32_t i = 0; i < n; i++)
    roll_out[i] = g_roll.ring[(at + i) % ROLL_RING];

  roll_pack.first_index = roll_next;
  roll_pack.epoch = (uint8_t)g_roll.epoch;
  gen·__·DSOTC3_Roll·set_time_div(&roll_pack, (gen·__·DSOTC3_TimeDiv)at_most(scope_get_tdiv(), 21));
  gen·__·DSOTC3_Roll·set_probe(&roll_pack, (gen·__·Probe)at_most(scope_get_probe(), 1));
  roll_pack.gain = (uint16_t)STOCK_GAIN;
  roll_pack.sample_rate_ksps = float_of(SS_U32(SS_SAMPLE_RATE));
  list_of(&roll_pack.samples, roll_out, (int)n);
  roll_pack.samples_some = true;

  if (!gen·DSOTC3Link·Actor0·Start·send_DSOTC3_Roll(&roll_pack, conn))
    return;

  roll_next += n;
  flying |= F_ROLL;
}

static void left_tester(const gen·__·DSOTC3_Tester *p, gen·DSOTC3Link·Connection *c, gen·DSOTC3Link·Actor0 *a)
{
  (void)p; (void)c; (void)a;
  flying &= ~(uint32_t)F_TESTER;
}

static void left_frame(const gen·__·DSOTC3_Frame *p, const gen·DSOTC3Link·CaptureNumber *h, gen·DSOTC3Link·Connection *c,
    gen·DSOTC3Link·Actor0 *a)
{
  (void)p; (void)h; (void)c; (void)a;
  flying &= ~(uint32_t)F_FRAME;

  if (!slot_freed)
    frame_done();
}

static void left_roll(const gen·__·DSOTC3_Roll *p, gen·DSOTC3Link·Connection *c, gen·DSOTC3Link·Actor0 *a)
{
  (void)p; (void)c; (void)a;
  flying &= ~(uint32_t)F_ROLL;
}

// ---------------------------------------------------------------- what the client asks

#define FROM gen·DSOTC3Link·Connection *c, gen·DSOTC3Link·Actor0 *a
#define UNUSED_FROM (void)c; (void)a

static void failed(int result)
{
  if (result == UI_OK)
    return;

  problem = result == UI_NOT_SCOPE ? gen·__·DSOTC3_Problem_Code·NotScope :
            result == UI_BUSY ? gen·__·DSOTC3_Problem_Code·Busy : gen·__·DSOTC3_Problem_Code·Range;
  want |= W_PROBLEM;
}

static void on_get_state(gen·__·GetState *p, FROM)
{
  UNUSED_FROM; (void)p;
  want |= W_STATE;
}

static void on_subscription(gen·__·DSOTC3_Subscription p, FROM)
{
  UNUSED_FROM;

  if (gen·__·DSOTC3_Subscription·frames_hasValue(&p))
  {
    sub.frames = gen·__·DSOTC3_Subscription·frames(&p);
    if (!(flying & F_FRAME))
      frames_reset(); // no stale frame, and a stopped scope sends its picture
    else if (!sub.frames)
      frames_stop();
    frames_skipped_told = frames_skipped(); // from now on
  }

  if (gen·__·DSOTC3_Subscription·roll_hasValue(&p))
  {
    if (!sub.roll)
    {
      roll_next = g_roll.count;
      roll_skipped_told = roll_skipped;
    }
    sub.roll = gen·__·DSOTC3_Subscription·roll(&p);
  }

  if (gen·__·DSOTC3_Subscription·settings_hasValue(&p))
    sub.settings = gen·__·DSOTC3_Subscription·settings(&p);

  want |= W_SUBSCRIPTION;
}

static void on_press(gen·__·DSOTC3_Press p, FROM)
{
  UNUSED_FROM;
  failed(ui_press((int)gen·__·DSOTC3_Press·button(&p)));
}

static void on_vertical(gen·__·DSOTC3_Vertical p, FROM)
{
  UNUSED_FROM;

  if (gen·__·DSOTC3_Vertical·volts_div_hasValue(&p))
    failed(ui_set_field(UI_VDIV, (int)gen·__·DSOTC3_Vertical·volts_div(&p)));
  if (gen·__·DSOTC3_Vertical·probe_hasValue(&p))
    failed(ui_set_field(UI_PROBE, (int)gen·__·DSOTC3_Vertical·probe(&p)));
  if (gen·__·DSOTC3_Vertical·coupling_hasValue(&p))
    failed(ui_set_field(UI_COUPLING, (int)gen·__·DSOTC3_Vertical·coupling(&p)));
  if (gen·__·DSOTC3_Vertical·position_hasValue(&p))
    failed(ui_set_field(UI_POSITION, gen·__·DSOTC3_Vertical·position(&p)));

  if (gen·__·DSOTC3_Vertical·logic_hasValue(&p))
  {
    const bool logic = gen·__·DSOTC3_Vertical·logic(&p);
    line_in.relined |= logic != line_in.logic;
    line_in.logic = logic;
  }

  if (gen·__·DSOTC3_Vertical·threshold_hasValue(&p))
  {
    const int32_t threshold = gen·__·DSOTC3_Vertical·threshold(&p);
    line_in.relined |= line_in.logic && threshold != line_in.threshold;
    line_in.threshold = threshold;
  }

  want |= W_VERTICAL;
}

static void on_horizontal(gen·__·DSOTC3_Horizontal p, FROM)
{
  UNUSED_FROM;

  if (gen·__·DSOTC3_Horizontal·time_div_hasValue(&p))
    failed(ui_set_field(UI_TDIV, (int)gen·__·DSOTC3_Horizontal·time_div(&p)));

  want |= W_HORIZONTAL;
}

static void on_trigger(gen·__·DSOTC3_Trigger p, FROM)
{
  UNUSED_FROM;

  if (gen·__·DSOTC3_Trigger·mode_hasValue(&p))
    failed(ui_set_field(UI_TRIGMODE, (int)gen·__·DSOTC3_Trigger·mode(&p)));
  if (gen·__·DSOTC3_Trigger·edge_hasValue(&p))
    failed(ui_set_field(UI_EDGE, (int)gen·__·DSOTC3_Trigger·edge(&p)));
  if (gen·__·DSOTC3_Trigger·level_hasValue(&p))
    failed(ui_set_field(UI_TRIGGER, gen·__·DSOTC3_Trigger·level(&p)));
  if (gen·__·DSOTC3_Trigger·running_hasValue(&p))
    failed(ui_set_runstop(!gen·__·DSOTC3_Trigger·running(&p)));

  want |= W_TRIGGER;
}

static void on_generator(gen·__·DSOTC3_Generator p, FROM)
{
  UNUSED_FROM;
  GenSetting g;
  gen_get(&g);
  bool change = false;

  if (gen·__·DSOTC3_Generator·wave_hasValue(&p))
  {
    g.wave = (uint32_t)gen·__·DSOTC3_Generator·wave(&p);
    change = true;
  }
  if (gen·__·DSOTC3_Generator·frequency_hz_hasValue(&p))
  {
    g.freq = gen·__·DSOTC3_Generator·frequency_hz(&p);
    change = true;
  }
  if (gen·__·DSOTC3_Generator·duty_hasValue(&p))
  {
    g.duty = gen·__·DSOTC3_Generator·duty(&p);
    change = true;
  }
  if (gen·__·DSOTC3_Generator·amplitude_mv_hasValue(&p))
  {
    g.amp = bits_of((float)gen·__·DSOTC3_Generator·amplitude_mv(&p) / 1000.0f);
    change = true;
  }

  // The limits of the protocol are those of the stock screen; a value outside them does not reach the hardware.
  if (change && (g.wave > 5 || g.freq < 1 || g.freq > 100000 || g.duty > 100))
    failed(UI_RANGE);
  else if (change)
    gen_set(&g);

  want |= W_GENERATOR;
}

static void on_write_tester(gen·__·DSOTC3_WriteTester *p, FROM)
{
  UNUSED_FROM;

  if (p->stray_pf_some)
  {
    uint32_t stray[TESTER_PAIRS];
    memcpy(stray, p->stray_pf, sizeof stray);
    tester_write(stray, bits_of(p->scale_5v), gen·__·DSOTC3_WriteTester·save(p));
  }

  want |= W_TESTER;
}

// ---------------------------------------------------------------- the link

// The connection lives in the session: nothing of it is shared with another thread.
static void ext_retain(void *ctx) { (void)ctx; }
static void ext_release(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return conn != NULL && !broken; }
static void ext_wake(void *ctx) { (void)ctx; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; if (ms < 0) broken = true; }
static void ext_abort(void *ctx) { (void)ctx; broken = true; }
static void ext_pulse(void *ctx, int64_t ms) { (void)ctx; (void)ms; } // USB needs no heartbeat

static const adhoc·Connection·External·Vtbl ext_vtbl =
{
  .retain = ext_retain, .release = ext_release, .downgrade = ext_downgrade, .upgrade = ext_upgrade,
  .weak_release = ext_release, .is_open = ext_is_open, .wake_transmit = ext_wake,
  .receive_timeout = ext_timeout, .set_receive_timeout = ext_set_timeout,
  .transmit_timeout = ext_timeout, .set_transmit_timeout = ext_set_timeout, .abort = ext_abort,
  .pulse = ext_pulse,
};

static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){&ext_vtbl, ctx}; }
static adhoc·Connection·External ext_upgrade(void *ctx) { return (adhoc·Connection·External){&ext_vtbl, ctx}; }

static void register_handlers(void)
{
  static bool done;

  if (done)
    return;
  done = true;

  gen·DSOTC3Link·Actor0·Start·on_receive_d·GetState·add(on_get_state);
  gen·DSOTC3Link·Actor0·Start·on_receive_d·DSOTC3_Subscription·add(on_subscription);
  gen·DSOTC3Link·Actor0·Start·on_receive_d·DSOTC3_Press·add(on_press);
  gen·DSOTC3Link·Actor0·Start·on_receive_d·DSOTC3_WriteTester·add(on_write_tester);
  gen·DSOTC3Link·Actor0·Start·on_receive_d·DSOTC3_Vertical·add(on_vertical);
  gen·DSOTC3Link·Actor0·Start·on_receive_d·DSOTC3_Horizontal·add(on_horizontal);
  gen·DSOTC3Link·Actor0·Start·on_receive_d·DSOTC3_Trigger·add(on_trigger);
  gen·DSOTC3Link·Actor0·Start·on_receive_d·DSOTC3_Generator·add(on_generator);
  gen·DSOTC3Link·Actor0·Start·on_serialize_d·DSOTC3_Tester·add(left_tester);
  gen·DSOTC3Link·Actor0·Start·on_serialize_d·DSOTC3_Frame·add(left_frame);
  gen·DSOTC3Link·Actor0·Start·on_serialize_d·DSOTC3_Roll·add(left_roll);
}

// Once: the handler lists, the queue, the port the connection sees. None of it is ever let go.
static void init_once(void)
{
  static bool done;
  static int port;

  if (done)
    return;
  done = true;

  register_handlers();
  gen·DSOTC3Link·Connection·init(&s_connection, QUEUE);
  const adhoc·Connection·External none =
      gen·DSOTC3Link·Connection·set_ext_connection(&s_connection, (adhoc·Connection·External){&ext_vtbl, &port});
  (void)none; // there was no one before
}

static void open_session(void)
{
  init_once();
  broken = false;
  want = flying = 0;
  tx_at = tx_size = 0;
  usb_cancel();
  s_rx.tail = s_rx.start; // what came before the OPEN is gone, whatever the loop did with the tail since
  memset(&sub, 0, sizeof sub);
  memset(have, 0xFF, sizeof have); // nothing is known to the client
  line_reset();
  frames_reset();
  frames_skipped_told = frames_skipped();
  roll_skipped_told = roll_skipped;
  screen_session();

  conn = &s_connection;
  adhoc·connection·receiver·Receiver·init(&s_receiver, gen·DSOTC3Link·Receiver·init_host(&s_receiver_host, conn),
      gen·DSOTC3Link·Receiver·ID_BYTES, NULL);
  adhoc·connection·transmitter·Transmitter·init(&s_transmitter, gen·DSOTC3Link·Connection·as_txhost(conn));
  sink = adhoc·connection·receiver·Receiver·as_bytes_dst(&s_receiver);
  source = adhoc·connection·transmitter·Transmitter·as_bytes_src(&s_transmitter);
  lead = true;
  lead_from = cycles_now();
  gen·DSOTC3Link·Connection·on_open(conn);
}

static void close_session(void)
{
  gen·DSOTC3Link·Connection *c = conn;
  conn = NULL;
  gen·DSOTC3Link·Connection·on_close(c);
  adhoc·BytesSrc·abandon(source);                    // the pack half sent is given up
  gen·DSOTC3Link·Transmitter·close(&c->transmitter); // and the queued ones: the queue is empty again
  adhoc·BytesDst·drop(&sink); // lets s_receiver_host and its reference of the connection go
  adhoc·BytesSrc·drop(&source);
  tx_at = tx_size = 0;
  usb_cancel();
  flying = 0;
  memset(&sub, 0, sizeof sub);
  frames_reset();
  screen_session();
}

static void follow_port(void)
{
  const uint32_t session = s_rx.session;

  if (session == session_seen)
    return;

  session_seen = session;

  if (conn)
    close_session();

  if (s_rx.open)
    open_session();
}

static void receive(void)
{
  while (!broken)
  {
    const uint32_t tail = s_rx.tail, size = s_rx.head - tail;

    if (s_rx.lost)
      broken = true; // dropped bytes: the stream cannot be read any more
    else if (size == 0)
      return;
    else
    {
      const uint32_t at = tail % RX_BYTES;
      const uint32_t n = size < RX_BYTES - at ? size : RX_BYTES - at;

      if (!adhoc·BytesDst·on_bytes(sink, &s_rx.data[at], (ptrdiff_t)n))
        broken = true;

      if (s_rx.session != session_seen)
        return;

      s_rx.tail = tail + n;
    }
  }
}

// ---------------------------------------------------------------- packets out

#define PACKETS     40   // at most per pass of the main loop: 2.5 KB
#define IDLE_POLLS  4000 // a computer that reads takes a packet well within this

// wait - for the computer to take each packet; else the call ends at the first it has not yet taken.
static void transmit(bool wait)
{
  if (lead && cycles_now() - lead_from < LEAD_CYCLES)
    return; // nothing goes before the id of the link

  for (int i = 0; i < PACKETS; i++)
  {
    if (tx_at == tx_size)
    {
      send_owed(); // replies first, then the streams
      stream_lost();

      // A stopped scope sends its picture again, read the new way: no further burst comes.
      if (line_in.relined && !(flying & F_FRAME))
      {
        line_in.relined = false;

        if (scope_get_run_stop())
          frames_reset();
      }

      stream_frame();
      stream_roll();
      tx_at = tx_size = 0;

      if (lead) // the first byte of a session names the link: the other side takes its connection by it
      {
        *(uint8_t *)tx = gen·DSOTC3Link·Connection·MUX_ID;
        tx_size = 1;
        lead = false;
      }

      while ((int)sizeof tx - tx_size >= 64) // the serializer gives nothing into less than its largest group
      {
        const ptrdiff_t n = adhoc·BytesSrc·read(source, (uint8_t *)tx + tx_size, (int)sizeof tx - tx_size);
        if (n <= 0)
          break;
        tx_size += (int)n;
      }

      if (tx_size == 0)
        return;
    }

    int polls = 0; // waited for only when there is something to send

    while (!usb_tx_idle())
      if (!wait || ++polls == IDLE_POLLS)
        return;

    if (s_rx.session != session_seen)
      return; // an OPEN came: this is of the session before

    int n = tx_size - tx_at;

    if (n > PACKET)
      n = PACKET;
    // An odd piece can only be the last of the buffer: the next starts from its beginning again.
    usb_send((const uint8_t *)tx + tx_at, n);
    tx_at += n;
  }
}

void remote_task(void)
{
  follow_port();

  if (!conn)
    return;

  receive();

  if (!conn)
    return;

  if (broken) // the stream cannot be read: the session is over, the next OPEN begins another
  {
    close_session();
    return;
  }

  if (sub.settings)
    find_changes();

  transmit(true);
}

// Inside a stock wait: only what is sent goes on; nothing is received, a command would change the settings under
// the stock code.
void remote_pump(void)
{
  if (conn && !broken)
    transmit(false);
}

bool remote_listening(void)
{
  return conn && !broken && (sub.frames || sub.roll || sub.settings);
}
