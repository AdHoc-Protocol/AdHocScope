// The AdHoc session of the instrument. The generated code of link DSO5012HLink ( common/protocol/AdHocScope.cs ) sits
// between the serial port and the instrument. The stream is plain both ways: a session begins when the computer opens
// the port ( DTR rises ) with one raw byte, the id of the link, LEAD_CYCLES later; after it the packs follow back to
// back. Nothing marks where a pack starts, so nothing is ever cut out of the stream: input that the parser rejects
// ends the session, and the next one starts only when the port is opened again. Nothing is allocated per pack: the
// connection is static, the parser and the serializer are made anew for each session, the packs sent by pointer are
// static; the samples leave straight from the capture memory, which the capture keeps untouched while they leave
// ( capture_hold / capture_release ).
#include <stdint.h>
#include <stdbool.h>
#include <string.h>
#include "gd32f4xx.h"
#include "usb.h"
#include "capture.h"
#include "scope.h"
#include "config.h"
#include "battery.h"
#include "buttons.h"
#include "timer.h"
#include "remote.h"
#include "logic.h"
#include "gen/DSO5012H.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"

enum
{
  VERSION_MAJOR = 1, VERSION_MINOR = 0, VERSION_PATCH = 0,
  SLOTS       = 2,    // one Samples pack leaves while the next is ready
  PEAK_BYTES  = 1024, // of one Samples pack of peak pairs or bits: they are computed, not read in place
  SETTINGS_MS = 50,   // how often the settings are compared with what the client has
  HEALTH_MS   = 1000,
  STREAM_MS   = 500,  // a frame not taken for so long is given up: the acquisition must not wait for the host
};

// The id byte of a session waits this long after the port is opened: the computer drops what the former session left
// in its buffers meanwhile. In cycles of the DWT counter ( capture_init starts it ): the millisecond timers may count
// time that passed before they were set.
#define LEAD_CYCLES (F_CPU / 1000u * 50u)

// One connection for the whole run, a session of it for each opening of the port.
static gen·DSO5012HLink·Connection connection;
// The parser and the serializer of the stream, and the generated receiver the parser fills.
static adhoc·connection·receiver·Receiver rx;
static adhoc·connection·transmitter·Transmitter tx;
static gen·DSO5012HLink·Receiver rx_host;

static adhoc·BytesDst sink;   // received bytes go here
static adhoc·BytesSrc source; // bytes to send come from here
static bool opened;           // a session is on
static bool broken;
static bool lead;             // the first byte of the session, the id of the link, is still owed
static uint32_t lead_from;    // DWT->CYCCNT at the start of the session
static uint32_t port_session; // of usb_session()
static int pulse_ms, t_pulse, t_settings, t_health, t_stream;

// ---------------------------------------------------------------- what is owed to the client

enum
{
  W_PROBLEM = 1u << 0, W_SUBSCRIPTION = 1u << 1, W_INFO = 1u << 2, W_HEALTH = 1u << 3,
  W_HORIZONTAL = 1u << 4, W_VERTICAL = 1u << 5, W_TRIGGER = 1u << 6, W_PANEL = 1u << 7, W_CALIBRATION = 1u << 8,
  W_SETTINGS = W_HORIZONTAL | W_VERTICAL | W_TRIGGER | W_PANEL | W_CALIBRATION,
};
static uint32_t want;
static uint8_t problem;

// Packs the queue reads in place: each is not touched while its bit of `flying` is set.
enum { F_CALIBRATION = 1u << 0, F_FRAME = 1u << 1 };
static uint32_t flying;

static struct
{
  bool     frames, settings, health;
  bool     has_first, has_count;
  int32_t  first;
  uint32_t count;
  uint16_t peak;
} sub;

// The one input as a logic line ( Vertical.logic, Vertical.threshold ): of the client, gone with its session.
typedef struct
{
  bool    on;
  uint8_t threshold; // ADC code
} Line;
static Line line;

static void line_reset(void)
{
  line.on = false;
  line.threshold = 128; // ADC_ZERO of the description
}

// The screen is dark while a client is subscribed: it says REMOTE CONTROL at half backlight, nothing else is drawn or
// computed for it, the whole instrument serves the client. A key brings it back until the port is closed.
static bool dark;
static bool recalled;  // a key has brought the screen back
static bool swallow;   // until the keys of that press are released

static void screen_follow(void)
{
  const bool wanted = opened && !broken && !recalled && (sub.frames || sub.settings || sub.health);

  if (wanted != dark)
  {
    dark = wanted;
    scope_remote(dark);
  }
}

bool remote_key(int buttons)
{
  const bool pressed = (buttons & ~BTN_REPEAT) != 0;

  if (!swallow)
  {
    if (!dark || !pressed)
      return false;
    recalled = true;
    screen_follow();
  }

  swallow = pressed; // this press changes no setting
  return true;
}

// What the client has of each group.
static struct
{
  uint64_t horizontal;
  uint32_t vertical; // 26 bits: the line and its threshold
  uint16_t trigger, panel;
  uint16_t battery;
  bool     charging;
} have;

static gen·__·DSO5012H_Calibration calibration_pack, calibration_now; // _pack - as the client has it
static gen·__·DSO5012H_Frame frame_pack;

// ---------------------------------------------------------------- the stream of one frame

static struct
{
  bool     running;  // started, not every pack has left
  bool     active;   // packs are still to be queued
  bool     stopped;  // from a stopped capture: nothing to release, but abandoned if the acquisition starts
  uint32_t sequence; // of the last capture sent
  uint32_t index;    // of the next sample in the capture memory
  uint32_t remaining;
  uint32_t sent;     // bytes of data queued
  uint32_t peak;
  bool     logic;    // the data is bits of `levels`
  Logic    levels;
} stream;

static struct
{
  gen·__·DSO5012H_Samples pack;
  uint8_t peaks[PEAK_BYTES];
  bool flying;
} slots[SLOTS];

// ---------------------------------------------------------------- groups as packs

static gen·__·DSO5012H_Horizontal horizontal_now(void)
{
  gen·__·DSO5012H_Horizontal p = gen·__·DSO5012H_Horizontal·from_u64(gen·__·DSO5012H_Horizontal·DEFAULT);
  gen·__·DSO5012H_Horizontal·set_time_div(&p, (gen·__·DSO5012H_TimeDiv)config.horizontal_scale);
  gen·__·DSO5012H_Horizontal·set_position_ns(&p, (int32_t)config.horizontal_position);
  gen·__·DSO5012H_Horizontal·set_rate_limit(&p, config.sample_rate_limit);
  return p;
}

static gen·__·DSO5012H_Vertical vertical_now(void)
{
  gen·__·DSO5012H_Vertical p = gen·__·DSO5012H_Vertical·from_u64(gen·__·DSO5012H_Vertical·DEFAULT);
  gen·__·DSO5012H_Vertical·set_volts_div(&p, (gen·__·DSO5012H_VoltsDiv)config.vertical_scale);
  gen·__·DSO5012H_Vertical·set_offset_px(&p, config.vertical_position);
  gen·__·DSO5012H_Vertical·set_coupling(&p, config.ac_coupling ? gen·__·CouplingDcAc·AC : gen·__·CouplingDcAc·DC);
  gen·__·DSO5012H_Vertical·set_logic(&p, line.on);
  gen·__·DSO5012H_Vertical·set_threshold(&p, line.threshold);
  return p;
}

static gen·__·DSO5012H_Trigger trigger_now(void)
{
  gen·__·DSO5012H_Trigger p = gen·__·DSO5012H_Trigger·from_u64(gen·__·DSO5012H_Trigger·DEFAULT);
  gen·__·DSO5012H_Trigger·set_mode(&p, (gen·__·BasicTriggerMode)config.trigger_mode);
  gen·__·DSO5012H_Trigger·set_edge(&p, (gen·__·EdgeBoth)config.trigger_edge);
  gen·__·DSO5012H_Trigger·set_level_px(&p, config.trigger_level);
  gen·__·DSO5012H_Trigger·set_running(&p, !capture_stopping());
  return p;
}

static gen·__·DSO5012H_Panel panel_now(void)
{
  gen·__·DSO5012H_Panel p = gen·__·DSO5012H_Panel·from_u64(gen·__·DSO5012H_Panel·DEFAULT);
  int brightness = config.lcd_bl_level;
  gen·__·DSO5012H_Panel·set_brightness(&p, brightness < 0 ? 0 : brightness > 100 ? 100 : brightness);
  gen·__·DSO5012H_Panel·set_measurements(&p, config.measure_display);
  return p;
}

static void calibration_fill(gen·__·DSO5012H_Calibration *p)
{
  p->dac_zero = config.calib_dac_zero;
  p->channel_delta = config.calib_channel_delta;

  for (int i = 0; i < VS_COUNT; i++)
  {
    p->vs_mult[i] = config.calib_vs_mult[i];
    p->dac_mult[i] = config.calib_dac_mult[i];
  }

  p->vs_mult_some = true;
  p->dac_mult_some = true;
}

// ---------------------------------------------------------------- sending

#define SEND(pack, ...) gen·DSO5012HLink·Actor0·Start·send_DSO5012H_##pack(__VA_ARGS__, &connection)

static bool send_group(uint32_t bit)
{
  switch (bit)
  {
    case W_PROBLEM:
    {
      gen·__·DSO5012H_Problem p = gen·__·DSO5012H_Problem·from_u64(gen·__·DSO5012H_Problem·DEFAULT);
      gen·__·DSO5012H_Problem·set_code(&p, problem);
      return SEND(Problem, p);
    }

    case W_SUBSCRIPTION:
    {
      gen·__·DSO5012H_Subscription p = gen·__·DSO5012H_Subscription·from_u64(gen·__·DSO5012H_Subscription·DEFAULT);
      gen·__·DSO5012H_Subscription·set_frames(&p, sub.frames);
      gen·__·DSO5012H_Subscription·set_settings(&p, sub.settings);
      gen·__·DSO5012H_Subscription·set_health(&p, sub.health);
      if (sub.has_first)
        gen·__·DSO5012H_Subscription·set_first(&p, sub.first);
      if (sub.has_count)
        gen·__·DSO5012H_Subscription·set_count(&p, sub.count);
      gen·__·DSO5012H_Subscription·set_peak(&p, sub.peak);
      return SEND(Subscription, p);
    }

    case W_INFO:
    {
      gen·__·DSO5012H_Info p = gen·__·DSO5012H_Info·from_u64(gen·__·DSO5012H_Info·DEFAULT);
      gen·__·DSO5012H_Info·set_major(&p, VERSION_MAJOR);
      gen·__·DSO5012H_Info·set_minor(&p, VERSION_MINOR);
      gen·__·DSO5012H_Info·set_patch(&p, VERSION_PATCH);
      gen·__·DSO5012H_Info·set_calibration_mode(&p, scope_calibration_mode());
      return SEND(Info, p);
    }

    case W_HEALTH:
    {
      gen·__·DSO5012H_Health p = gen·__·DSO5012H_Health·from_u64(gen·__·DSO5012H_Health·DEFAULT);
      have.battery = battery_voltage();
      have.charging = battery_charging();
      gen·__·DSO5012H_Health·set_battery_mv(&p, have.battery);
      gen·__·DSO5012H_Health·set_charging(&p, have.charging);
      return SEND(Health, p);
    }

    case W_HORIZONTAL:
    {
      const gen·__·DSO5012H_Horizontal p = horizontal_now();
      if (!SEND(Horizontal, p))
        return false;
      have.horizontal = gen·__·DSO5012H_Horizontal·to_u64(p);
      return true;
    }

    case W_VERTICAL:
    {
      const gen·__·DSO5012H_Vertical p = vertical_now();
      if (!SEND(Vertical, p))
        return false;
      have.vertical = gen·__·DSO5012H_Vertical·to_u64(p);
      return true;
    }

    case W_TRIGGER:
    {
      const gen·__·DSO5012H_Trigger p = trigger_now();
      if (!SEND(Trigger, p))
        return false;
      have.trigger = gen·__·DSO5012H_Trigger·to_u64(p);
      return true;
    }

    case W_PANEL:
    {
      const gen·__·DSO5012H_Panel p = panel_now();
      if (!SEND(Panel, p))
        return false;
      have.panel = gen·__·DSO5012H_Panel·to_u64(p);
      return true;
    }

    default: // W_CALIBRATION
      if (flying & F_CALIBRATION)
        return false;
      calibration_fill(&calibration_pack);
      if (!SEND(Calibration, &calibration_pack))
        return false;
      flying |= F_CALIBRATION;
      return true;
  }
}

static void send_owed(void)
{
  while (want)
  {
    const uint32_t bit = want & (0u - want);
    if (!send_group(bit))
      return;
    want &= ~bit;
  }
}

// The subscriber of the settings hears of a change made by the keys of the instrument.
static void find_changes(void)
{
  if (gen·__·DSO5012H_Horizontal·to_u64(horizontal_now()) != have.horizontal)
    want |= W_HORIZONTAL;
  if (gen·__·DSO5012H_Vertical·to_u64(vertical_now()) != have.vertical)
    want |= W_VERTICAL;
  if (gen·__·DSO5012H_Trigger·to_u64(trigger_now()) != have.trigger)
    want |= W_TRIGGER;
  if (gen·__·DSO5012H_Panel·to_u64(panel_now()) != have.panel)
    want |= W_PANEL;

  calibration_fill(&calibration_now);
  if (!gen·__·DSO5012H_Calibration·eq(&calibration_now, &calibration_pack))
    want |= W_CALIBRATION;
}

// ---------------------------------------------------------------- frames

static bool slots_flying(void)
{
  for (int i = 0; i < SLOTS; i++)
    if (slots[i].flying)
      return true;
  return false;
}

static bool stream_free(void)
{
  return !stream.running && !(flying & F_FRAME) && !slots_flying();
}

// No more packs of the frame: the next one replaces it.
static void stream_abort(void)
{
  stream.active = false;
}

// A change of the settings stops a frame of the running acquisition, which waits for it to leave.
static void settings_changed(void)
{
  if (!stream.stopped)
    stream_abort();
}

static void stream_finish(void);

static void stream_samples(void)
{
  for (int s = 0; s < SLOTS && stream.active; s++)
  {
    if (slots[s].flying)
      continue;

    uint32_t n = stream.remaining, bytes;
    const uint8_t *data;
    const Logic levels = stream.levels;

    if (stream.logic) // a bit a sample, two to a block of a peak: the packs end on whole bytes
    {
      const uint32_t room = stream.peak == 1 ? PEAK_BYTES * 8 : PEAK_BYTES * 4 * stream.peak;
      if (n > room)
        n = room;
      bytes = stream.peak == 1 ? logic_bits(&stream.levels, slots[s].peaks, stream.index, n) :
          logic_peaks(&stream.levels, slots[s].peaks, stream.index, n, stream.peak);
      data = slots[s].peaks;
    }
    else if (stream.peak == 1)
    {
      if (n > gen·__·DSO5012H_Samples·data·ARRAY_LEN_MAX)
        n = gen·__·DSO5012H_Samples·data·ARRAY_LEN_MAX;
      if (n > CAPTURE_BUFFER_SIZE - stream.index)
        n = CAPTURE_BUFFER_SIZE - stream.index;
      data = capture_memory() + stream.index;
      bytes = n;
    }
    else
    {
      const uint32_t room = PEAK_BYTES / 2 * stream.peak;
      if (n > room)
        n = room;
      bytes = capture_peaks(slots[s].peaks, stream.index, n, stream.peak);
      data = slots[s].peaks;
    }

    slots[s].pack.data.values = (uint8_t *)data;
    slots[s].pack.data.length = slots[s].pack.data.size = (int32_t)bytes;
    slots[s].pack.data_some = true;

    if (!SEND(Samples, &slots[s].pack, stream.sent))
    {
      stream.levels = levels; // the same samples are packed again
      return;
    }

    slots[s].flying = true;
    stream.sent += bytes;
    stream.index = (stream.index + n) & (CAPTURE_BUFFER_SIZE - 1);
    stream.remaining -= n;

    if (!stream.remaining)
      stream.active = false;
  }
}

// The window of the capture `f` from `first`, `count` samples, `peak` to a pair: the Frame and then the stream.
static void start_frame(const CaptureFrame *f, int64_t first, uint32_t count, uint32_t peak)
{
  int64_t end = first + count;

  if (first < f->first)
    first = f->first;
  if (end > (int64_t)f->last + 1)
    end = (int64_t)f->last + 1;

  const uint32_t n = end > first ? (uint32_t)(end - first) : 0;
  if (!n)
    first = f->first;

  gen·__·DSO5012H_Scale *v = &frame_pack.vertical;
  gen·__·DSO5012H_Scale·set_volts_div(v, (gen·__·DSO5012H_VoltsDiv)f->vertical_scale);
  gen·__·DSO5012H_Scale·set_coupling(v, f->ac_coupling ? gen·__·CouplingDcAc·AC : gen·__·CouplingDcAc·DC);
  v->uv_scale = f->vs_mult;
  v->offset_mv = f->vpos;
  frame_pack.vertical_some = true;
  frame_pack.sample_period_ns = f->period;
  frame_pack.first = (int32_t)first;
  frame_pack.count = n;
  frame_pack.peak = peak;
  const uint32_t blocks = peak == 1 ? 0 : (n + peak - 1) / peak;
  const uint32_t bits = !line.on ? 0 : peak == 1 ? n : 2 * blocks; // 0: an analog frame has no logic_samples
  frame_pack.logic_samples = bits;
  frame_pack.bytes = line.on ? (bits + 7) / 8 : peak == 1 ? n : 2 * blocks;
  gen·__·DSO5012H_Frame·set_trigger_mode(&frame_pack, (gen·__·BasicTriggerMode)f->trigger_mode);
  gen·__·DSO5012H_Frame·set_edge(&frame_pack, (gen·__·EdgeBoth)f->trigger_edge);
  frame_pack.trigger_code = f->trigger_code;
  gen·__·DSO5012H_Frame·set_triggered(&frame_pack, f->triggered);
  frame_pack.memory_first = f->first;
  frame_pack.memory_last = f->last;
  frame_pack.blind_us = f->blind_us;

  if (!SEND(Frame, &frame_pack))
    return;

  flying |= F_FRAME;
  stream.running = true;
  stream.active = n != 0;
  stream.stopped = capture_get_state() == CAPTURE_STATE_STOP;
  stream.index = (uint32_t)(f->trigger + (int32_t)first) & (CAPTURE_BUFFER_SIZE - 1);
  stream.remaining = n;
  stream.sent = 0;
  stream.peak = peak;
  stream.logic = line.on;
  if (stream.logic)
    logic_start(&stream.levels, line.threshold, LOGIC_HYSTERESIS, capture_memory()[stream.index]);
  t_stream = STREAM_MS;
}

// Every pack of the frame has left: the memory is free.
static void stream_finish(void)
{
  if (stream.running && !stream.active && !slots_flying() && !(flying & F_FRAME))
  {
    stream.running = false;
    capture_release();
  }
}

static void stream_task(void)
{
  if (stream.running)
  {
    if (stream.stopped && capture_get_state() != CAPTURE_STATE_STOP)
      stream_abort();

    stream_samples();
    stream_finish();

    if (stream.running && t_stream == 0)
    {
      stream_abort();
      stream.running = false;
      capture_release();
    }
  }

  if (sub.frames && stream_free() && !(want & W_PROBLEM))
  {
    CaptureFrame f;

    if (!capture_frame(&f) || f.sequence == stream.sequence)
      capture_hold(); // nothing new: keep the next one that completes
    else
    {
      start_frame(&f, sub.has_first ? sub.first : f.first, sub.has_count ? sub.count : CAPTURE_BUFFER_SIZE, sub.peak);
      if (stream.running)
      {
        stream.sequence = f.sequence;
        stream_samples();
      }
    }
  }
}

// ---------------------------------------------------------------- the packs have left

static void sent_calibration(const gen·__·DSO5012H_Calibration *p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  (void)p; (void)c; (void)a;
  flying &= ~(uint32_t)F_CALIBRATION;
}

static void sent_frame(const gen·__·DSO5012H_Frame *p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  (void)p; (void)c; (void)a;
  flying &= ~(uint32_t)F_FRAME;
}

static void sent_samples(const gen·__·DSO5012H_Samples *p, const gen·DSO5012HLink·SampleIndex *h, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  (void)h; (void)c; (void)a;
  for (int s = 0; s < SLOTS; s++)
    if (p == &slots[s].pack)
    {
      slots[s].flying = false;
      t_stream = STREAM_MS;
    }
}

// ---------------------------------------------------------------- what the client asks

#define UNUSED_FROM ((void)c, (void)a)

static void on_get_state(gen·__·GetState *p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  (void)p; UNUSED_FROM;
  want |= W_SUBSCRIPTION | W_INFO | W_HEALTH | W_SETTINGS;
}

static void on_reset_settings(gen·__·ResetSettings *p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  (void)p; UNUSED_FROM;
  settings_changed();
  line_reset();
  scope_reset();
  want |= W_SETTINGS;
}

static void on_horizontal(gen·__·DSO5012H_Horizontal p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  UNUSED_FROM;
  want |= W_HORIZONTAL;

  const bool scale = gen·__·DSO5012H_Horizontal·time_div_hasValue(&p);
  const bool position = gen·__·DSO5012H_Horizontal·position_ns_hasValue(&p);
  const bool limit = gen·__·DSO5012H_Horizontal·rate_limit_hasValue(&p);
  if (!scale && !position && !limit)
    return;

  settings_changed();
  scope_set_horizontal(scale ? (int)gen·__·DSO5012H_Horizontal·time_div(&p) : config.horizontal_scale,
      position ? gen·__·DSO5012H_Horizontal·position_ns(&p) : config.horizontal_position,
      limit ? gen·__·DSO5012H_Horizontal·rate_limit(&p) : config.sample_rate_limit);
}

static void on_vertical(gen·__·DSO5012H_Vertical p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  UNUSED_FROM;
  want |= W_VERTICAL;

  const bool scale = gen·__·DSO5012H_Vertical·volts_div_hasValue(&p);
  const bool offset = gen·__·DSO5012H_Vertical·offset_px_hasValue(&p);
  const bool coupling = gen·__·DSO5012H_Vertical·coupling_hasValue(&p);
  const Line was = line;

  if (gen·__·DSO5012H_Vertical·logic_hasValue(&p))
    line.on = gen·__·DSO5012H_Vertical·logic(&p);
  if (gen·__·DSO5012H_Vertical·threshold_hasValue(&p))
    line.threshold = gen·__·DSO5012H_Vertical·threshold(&p);

  // The line is made of the samples as they leave: the acquisition goes on, the present capture is sent anew.
  if (line.on != was.on || (line.on && line.threshold != was.threshold))
    stream.sequence = 0;

  if (!scale && !offset && !coupling)
    return;

  settings_changed();
  scope_set_vertical(scale ? (int)gen·__·DSO5012H_Vertical·volts_div(&p) : config.vertical_scale,
      offset ? gen·__·DSO5012H_Vertical·offset_px(&p) : config.vertical_position,
      coupling ? gen·__·DSO5012H_Vertical·coupling(&p) == gen·__·CouplingDcAc·AC : config.ac_coupling);
}

static void on_trigger(gen·__·DSO5012H_Trigger p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  UNUSED_FROM;
  want |= W_TRIGGER;

  const bool mode = gen·__·DSO5012H_Trigger·mode_hasValue(&p);
  const bool edge = gen·__·DSO5012H_Trigger·edge_hasValue(&p);
  const bool level = gen·__·DSO5012H_Trigger·level_px_hasValue(&p);
  const bool running = gen·__·DSO5012H_Trigger·running_hasValue(&p);
  if (!mode && !edge && !level && !running)
    return;

  settings_changed();
  scope_set_trigger(mode ? (int)gen·__·DSO5012H_Trigger·mode(&p) : config.trigger_mode,
      edge ? (int)gen·__·DSO5012H_Trigger·edge(&p) : config.trigger_edge,
      level ? gen·__·DSO5012H_Trigger·level_px(&p) : config.trigger_level,
      running ? gen·__·DSO5012H_Trigger·running(&p) : -1);
}

static void on_panel(gen·__·DSO5012H_Panel p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  UNUSED_FROM;
  want |= W_PANEL;

  const bool brightness = gen·__·DSO5012H_Panel·brightness_hasValue(&p);
  const bool measure = gen·__·DSO5012H_Panel·measurements_hasValue(&p);
  if (brightness || measure)
    scope_set_panel(brightness ? gen·__·DSO5012H_Panel·brightness(&p) : config.lcd_bl_level,
        measure ? gen·__·DSO5012H_Panel·measurements(&p) : config.measure_display);
}

static void on_calibration(gen·__·DSO5012H_Calibration *p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  UNUSED_FROM;
  bool changed = false;

  if (gen·__·DSO5012H_Calibration·dac_zero_hasValue(p))
    config.calib_dac_zero = p->dac_zero, changed = true;
  if (gen·__·DSO5012H_Calibration·channel_delta_hasValue(p))
    config.calib_channel_delta = p->channel_delta, changed = true;

  for (int i = 0; i < VS_COUNT; i++)
  {
    if (p->vs_mult_some)
      config.calib_vs_mult[i] = p->vs_mult[i], changed = true;
    if (p->dac_mult_some)
      config.calib_dac_mult[i] = p->dac_mult[i], changed = true;
  }

  if (changed)
  {
    settings_changed();
    scope_calibrated();
  }

  want |= W_CALIBRATION;
}

static void on_subscription(gen·__·DSO5012H_Subscription p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  UNUSED_FROM;
  want |= W_SUBSCRIPTION;
  bool window = false;

  if (gen·__·DSO5012H_Subscription·first_hasValue(&p))
    sub.first = gen·__·DSO5012H_Subscription·first(&p), sub.has_first = true, window = true;
  if (gen·__·DSO5012H_Subscription·count_hasValue(&p))
    sub.count = gen·__·DSO5012H_Subscription·count(&p), sub.has_count = true, window = true;
  if (gen·__·DSO5012H_Subscription·peak_hasValue(&p))
    sub.peak = gen·__·DSO5012H_Subscription·peak(&p), window = true;

  if (window) // the new window of the present capture at once
  {
    stream_abort();
    stream.sequence = 0;
  }

  // Subscribing sends the present values at once.
  if (gen·__·DSO5012H_Subscription·frames_hasValue(&p))
  {
    sub.frames = gen·__·DSO5012H_Subscription·frames(&p);
    if (sub.frames)
      stream.sequence = 0;
    else
    {
      stream_abort();
      if (!stream.running)
        capture_release(); // no longer keep the next capture
    }
  }

  if (gen·__·DSO5012H_Subscription·settings_hasValue(&p) && (sub.settings = gen·__·DSO5012H_Subscription·settings(&p)))
    want |= W_INFO | W_SETTINGS;
  if (gen·__·DSO5012H_Subscription·health_hasValue(&p) && (sub.health = gen·__·DSO5012H_Subscription·health(&p)))
    want |= W_HEALTH;

  screen_follow(); // before a setting of the same transfer is drawn
}

static void on_read_memory(gen·__·DSO5012H_ReadMemory p, gen·DSO5012HLink·Connection *c, gen·DSO5012HLink·Actor0 *a)
{
  UNUSED_FROM;
  CaptureFrame f;

  stream_finish();

  if (capture_get_state() != CAPTURE_STATE_STOP)
    problem = gen·__·DSO5012H_Problem_Code·Running;
  else if (!capture_frame(&f))
    problem = gen·__·DSO5012H_Problem_Code·NoCapture;
  else if (!stream_free())
    problem = gen·__·DSO5012H_Problem_Code·Busy;
  else
  {
    start_frame(&f, gen·__·DSO5012H_ReadMemory·first(&p), gen·__·DSO5012H_ReadMemory·count(&p), gen·__·DSO5012H_ReadMemory·peak(&p));
    if (stream.running)
    {
      stream.sequence = f.sequence;
      return;
    }
    problem = gen·__·DSO5012H_Problem_Code·Busy;
  }

  want |= W_PROBLEM;
}

// ---------------------------------------------------------------- the transport

// The connection sees the port as its External. It is static: no reference counts, and nothing to wake - the main
// loop polls.
static void ext_retain(void *ctx) { (void)ctx; }
static void ext_release(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return opened && !broken; }
static void ext_wake(void *ctx) { (void)ctx; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; if (ms < 0) broken = true; }
static void ext_abort(void *ctx) { (void)ctx; broken = true; }
static void ext_pulse(void *ctx, int64_t ms) { (void)ctx; pulse_ms = (int)ms; t_pulse = pulse_ms; }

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

static void open_session(void)
{
  broken = false;
  pulse_ms = 0;
  want = flying = 0;
  recalled = false;
  memset(&sub, 0, sizeof sub);
  sub.peak = 1;
  line_reset();
  memset(&have, 0, sizeof have);
  const uint32_t sequence = stream.sequence;
  memset(&stream, 0, sizeof stream);
  stream.sequence = sequence;
  for (int s = 0; s < SLOTS; s++)
    slots[s].flying = false;

  // The parser and the serializer start anew: a broken or half read stream of the former session is forgotten. Their
  // few slots come from the heap and go back to it in close_session. usb.c has dropped what was armed for the former
  // opening of the port.
  adhoc·connection·receiver·Receiver·init(&rx, gen·DSO5012HLink·Receiver·init_host(&rx_host, &connection),
      gen·DSO5012HLink·Receiver·ID_BYTES, NULL);
  adhoc·connection·transmitter·Transmitter·init(&tx, gen·DSO5012HLink·Connection·as_txhost(&connection));
  sink = gen·DSO5012HLink·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&rx));
  source = gen·DSO5012HLink·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx));
  lead = true;
  lead_from = DWT->CYCCNT;
  opened = true;
  gen·DSO5012HLink·Connection·on_open(&connection);
}

static void close_session(void)
{
  opened = false;
  gen·DSO5012HLink·Connection·on_close(&connection);
  adhoc·BytesSrc·abandon(source);                              // the pack half sent is given up
  gen·DSO5012HLink·Transmitter·close(&connection.transmitter); // and the queued ones
  adhoc·BytesSrc·drop(&source);
  adhoc·BytesDst·drop(&sink); // lets rx_host and its reference of the connection go
  stream.running = stream.active = false;
  flying = 0;
  capture_release();
}

// One AdHoc session for each opening of the port.
static void follow_port(void)
{
  const uint32_t now = usb_session();

  if (now == port_session)
    return;

  if (opened)
    close_session();

  port_session = now;

  if (now)
    open_session();
}

void usb_received(const uint8_t *data, int size)
{
  follow_port(); // the first bytes may come in the same pass as the opening

  if (!opened)
    return; // before the port is opened, or after the input was rejected: read and dropped

  if (!adhoc·BytesDst·on_bytes(sink, data, size))
    broken = true;

  // Nothing marks where the next pack starts: a rejected stream ends the session. The next one starts only when the
  // port is opened again.
  if (broken)
    close_session();
}

static int produce(uint8_t *out, int capacity)
{
  int total = 0;

  if (lead) // the first byte of a session names the link: the other side takes its connection by it
  {
    if (DWT->CYCCNT - lead_from < LEAD_CYCLES)
      return 0; // nothing goes before it

    out[total++] = gen·DSO5012HLink·Connection·MUX_ID;
    lead = false;
  }

  while (capacity - total >= 64) // the serializer gives nothing into less than its largest group of fields
  {
    const ptrdiff_t n = adhoc·BytesSrc·read(source, out + total, capacity - total);
    if (n <= 0)
      break;
    total += (int)n;
    if (stream.running)
      stream_samples(); // a slot that has left is filled at once
  }

  return total;
}

void remote_task(void)
{
  follow_port();

  if (opened && broken) // given up by the connection itself ( ext_abort ): it holds no capture any longer
    close_session();

  screen_follow(); // back when the port is closed or the stream is broken

  if (!opened)
    return;

  if (sub.settings && t_settings == 0)
  {
    t_settings = SETTINGS_MS;
    find_changes();
  }

  if (sub.health && t_health == 0)
  {
    t_health = HEALTH_MS;
    if ((battery_voltage() / 20) != (have.battery / 20) || battery_charging() != have.charging)
      want |= W_HEALTH;
  }

  send_owed(); // replies first, then the frames
  stream_task();

  if (pulse_ms && t_pulse == 0)
  {
    t_pulse = pulse_ms;
    connection.transmitter.pulse = true;
  }

  if (usb_tx_ready())
    usb_tx_send(produce(usb_tx_buffer(), USB_TX_BYTES));
}

void remote_init(void)
{
  // The connection, the handler lists of the generated code and the static packs, once.
  gen·DSO5012HLink·Connection·init(&connection, 3U); // [SendQueue(8)]
  static int port; // the context of the External: any address of the program
  adhoc·Connection·External before = gen·DSO5012HLink·Connection·set_ext_connection(&connection, (adhoc·Connection·External){&ext_vtbl, &port});
  adhoc·Connection·External·release(&before);

#define ON(name, f) gen·DSO5012HLink·Actor0·Start·on_receive_d·##name##·add(f)
  ON(GetState, on_get_state);
  ON(ResetSettings, on_reset_settings);
  ON(DSO5012H_ReadMemory, on_read_memory);
  ON(DSO5012H_Horizontal, on_horizontal);
  ON(DSO5012H_Vertical, on_vertical);
  ON(DSO5012H_Trigger, on_trigger);
  ON(DSO5012H_Panel, on_panel);
  ON(DSO5012H_Calibration, on_calibration);
  ON(DSO5012H_Subscription, on_subscription);
#undef ON
  gen·DSO5012HLink·Actor0·Start·on_serialize_d·DSO5012H_Calibration·add(sent_calibration);
  gen·DSO5012HLink·Actor0·Start·on_serialize_d·DSO5012H_Frame·add(sent_frame);
  gen·DSO5012HLink·Actor0·Start·on_serialize_d·DSO5012H_Samples·add(sent_samples);

  gen·__·DSO5012H_Calibration·init(&calibration_pack);
  gen·__·DSO5012H_Calibration·init(&calibration_now);
  gen·__·DSO5012H_Frame·init(&frame_pack);
  for (int s = 0; s < SLOTS; s++)
    gen·__·DSO5012H_Samples·init(&slots[s].pack);

  timer_add(&t_pulse);
  timer_add(&t_settings);
  timer_add(&t_health);
  timer_add(&t_stream);
}
