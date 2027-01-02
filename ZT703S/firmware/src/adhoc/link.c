// The AdHoc session of the instrument: the generated code of its link to the viewer ( ZT703SLink of
// common/protocol/AdHocScope.cs ) between a byte stream (link.h) and the instrument (port.h). A session starts with one
// byte, the id of the link, LEAD_MS after it was opened; packs ( id, headers, body ) then go back to back both ways,
// with no framing. So input the parser rejects ends the session: nothing more is sent and what comes is dropped until
// the stream is closed and opened again - nobody can find the next pack in a stream that was lost once. One console at
// a time, everything in the main loop, nothing is allocated per pack sent.
#include "link.h"
#include "heap.h"
#include "port.h"
#include "gen/ZT703S.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"
#include <string.h>

enum {
    TX_SPAN = 64,          // the serializer gives nothing into a shorter span than its largest group of fields
    CHUNK = gen·__·ZT703S_Samples·codes·ARRAY_LEN_MAX, // of a Samples or a ScreenImage pack
    FILE_CHUNK = gen·__·ZT703S_CaptureData·bytes·ARRAY_LEN_MAX,
    FILES = gen·__·ZT703S_Captures·files·ARRAY_LEN_MAX, // in one Captures pack
    RESULTS = 8,
    SETTINGS_MS = 50,      // how often the settings are compared with what the console has
    HEALTH_MS = 1000,
    COUNTER_MS = 250,
    LEAD_MS = 50,          // from the opening of a session ( "ADHOC 1" ) to its first byte: a host drops what is old first
};

static void *be;                          // the instrument ( scpi::Backend )
static gen·ZT703SLink·Connection *conn;
static adhoc·BytesDst sink;               // received bytes go here
static adhoc·BytesSrc source;             // bytes to send come from here
static gen·ZT703SLink·Receiver rx_host;
static adhoc·connection·receiver·Receiver rx_stream;
static adhoc·connection·transmitter·Transmitter tx_stream;
static bool lead;                         // the session still owes its first byte, the id of the link
static bool lead_timed;                   // lead_ms holds when the session was first polled
static uint32_t lead_ms;
static bool broken, ready, pending;
static uint32_t clock_ms, sent_ms, pulse_ms;
static uint8_t held[TX_SPAN];             // for a reader whose span is shorter than TX_SPAN
static uint32_t held_at, held_size;

// ---------------------------------------------------------------- what is owed to the console

enum {
    W_SUBSCRIPTION = 1u << 0, W_INFO = 1u << 1, W_CRASH = 1u << 2, W_CHANNEL1 = 1u << 3, W_CHANNEL2 = 1u << 4,
    W_HORIZONTAL = 1u << 5, W_TRIGGER = 1u << 6, W_MODE = 1u << 7, W_METER_SETTINGS = 1u << 8, W_GENERATOR = 1u << 9,
    W_STATE = 1u << 10, W_OUTPUT = 1u << 11, W_HEALTH = 1u << 12, W_LOGIC = 1u << 13, W_PANEL = 1u << 14, W_ZEROING = 1u << 15,
    W_SETTINGS = W_CHANNEL1 | W_CHANNEL2 | W_HORIZONTAL | W_TRIGGER | W_MODE | W_METER_SETTINGS | W_GENERATOR | W_STATE | W_OUTPUT | W_LOGIC |
                 W_PANEL | W_ZEROING,
};
static uint32_t want;

static struct {
    bool frames, meter, counter, settings, health;
    uint32_t first_sample, max_samples;
} sub;

// Channels taken as logic lines, each with its threshold in codes. The instrument's inputs stay analog: the line
// is made of the codes here, as they leave.
static struct { bool on[2]; int8_t threshold[2]; } logic;
#define LOGIC_HYSTERESIS 2 // codes above and below the threshold that leave the level as it was

static struct { uint8_t command, outcome; } results[RESULTS];
static uint32_t results_head, results_size;

static void result(gen·__·ZT703S_Command command, zt_outcome_t outcome) {
    if (results_size == RESULTS) return; // A console that floods commands without reading loses the answers.
    const uint32_t at = (results_head + results_size++) % RESULTS;
    results[at].command = (uint8_t)command;
    results[at].outcome = (uint8_t)outcome;
}

// The packs the queue reads in place: each one is not touched while its bit of `flying` is set.
enum { F_SUBSCRIPTION = 1u << 0, F_INFO = 1u << 1, F_TRIGGER = 1u << 2, F_GENERATOR = 1u << 3, F_CAPTURE = 1u << 4,
       F_METER = 1u << 5, F_COUNTER = 1u << 6, F_SCREEN = 1u << 7, F_CRASH = 1u << 8, F_SAMPLES = 1u << 9,
       F_FILES = 1u << 10, F_DATA = 1u << 11 };
static uint32_t flying;

static gen·__·ZT703S_Subscription subscription_pack;
static gen·__·ZT703S_Info info_pack;
static gen·__·ZT703S_Crash crash_pack;
static gen·__·ZT703S_Trigger trigger_pack, trigger_now;       // _pack - as the console has it
static gen·__·ZT703S_Generator generator_pack, generator_now;
static gen·__·ZT703S_Capture capture_pack;
static gen·__·ZT703S_MeterReading meter_pack;
static gen·__·ZT703S_CounterReading counter_pack;
static gen·__·ZT703S_ScreenImage screen_pack;

// The other groups are words: what the console has of them.
static struct { uint64_t channel[2], meter_settings, output; uint32_t health, panel; uint16_t horizontal, zeroing; uint8_t mode, state; } have;
static uint32_t settings_ms, health_ms, counter_ms;

// ---------------------------------------------------------------- the streams: a capture, the screen

static zt_capture_t capture;
static uint32_t capture_seen;
static struct {
    bool active, on[2], level, known; // on: the channel is a logic line in this capture; level: of that line so far
    int8_t threshold[2];
    uint8_t channel;
    uint32_t first, next, end;
} stream;
ZT_RAM static struct { uint32_t ticket, offset, total, asked_ms; bool turn, asked; } screen; // turn: the next chunk is the screen's
#define SCREEN_DRAW_MS 200u // a screen that was dark is drawn again before its picture is taken

// One Samples or ScreenImage pack is on its way at a time ( F_SAMPLES, F_SCREEN ): its bytes wait here, and the
// next chunk is made as soon as the serializer has read them - inside the same transmit.
_Static_assert(CHUNK == gen·__·ZT703S_ScreenImage·bytes·ARRAY_LEN_MAX, "one chunk serves both");
ZT_RAM static uint8_t chunk[CHUNK];
ZT_RAM static gen·__·ZT703S_Samples samples_pack; // every field is set before it is sent

ZT_RAM static zt_reading_t reading; // the meter pack's strings are these, in place
static uint32_t meter_seen;
static uint8_t counters_due; // bit per channel

// ---------------------------------------------------------------- the captures of the drive

// What the console asked for. A part of a file waits in its own buffer: the capture streams are not held up by it.
static struct { bool list, open, saving; uint16_t skip; uint32_t offset, total; } files;
ZT_RAM static uint8_t file_chunk[FILE_CHUNK];
ZT_RAM static zt_file_t found[FILES]; // the names of the Captures pack are these, in place
ZT_RAM static gen·__·ZT703S_CaptureEntry entries[FILES];
ZT_RAM static gen·__·ZT703S_Captures captures_pack;
ZT_RAM static gen·__·ZT703S_CaptureData data_pack;

// ---------------------------------------------------------------- groups as packs

static gen·__·ZT703S_Channel channel_now(unsigned c) {
    zt_channel_t v;
    zt_channel(be, c, &v);
    gen·__·ZT703S_Channel p = gen·__·ZT703S_Channel·from_u64(gen·__·ZT703S_Channel·DEFAULT);
    gen·__·ZT703S_Channel·set_channel(&p, (gen·__·ZT703S_ChannelId)c);
    gen·__·ZT703S_Channel·set_enabled(&p, v.enabled);
    gen·__·ZT703S_Channel·set_volts_div(&p, (gen·__·ZT703S_VoltsDiv)v.volts_div);
    gen·__·ZT703S_Channel·set_position(&p, v.position);
    gen·__·ZT703S_Channel·set_coupling(&p, (gen·__·CouplingDcAc)v.coupling);
    gen·__·ZT703S_Channel·set_probe_numerator(&p, v.probe_numerator);
    gen·__·ZT703S_Channel·set_probe_denominator(&p, v.probe_denominator);
    return p;
}

static gen·__·ZT703S_Horizontal horizontal_now(void) {
    zt_horizontal_t v;
    zt_horizontal(be, &v);
    gen·__·ZT703S_Horizontal p = gen·__·ZT703S_Horizontal·from_u64(gen·__·ZT703S_Horizontal·DEFAULT);
    gen·__·ZT703S_Horizontal·set_time_div(&p, (gen·__·ZT703S_TimeDiv)v.time_div);
    gen·__·ZT703S_Horizontal·set_record_length(&p, (gen·__·ZT703S_RecordLength)v.record_length);
    gen·__·ZT703S_Horizontal·set_roll_auto(&p, v.roll_auto);
    gen·__·ZT703S_Horizontal·set_longer_record(&p, v.longer_record);
    gen·__·ZT703S_Horizontal·set_interleave(&p, v.interleave);
    return p;
}

static void trigger_fill(gen·__·ZT703S_Trigger *p) {
    zt_trigger_t v;
    zt_trigger(be, &v);
    gen·__·ZT703S_Trigger·set_channel(p, (gen·__·ZT703S_ChannelId)v.channel);
    gen·__·ZT703S_Trigger·set_edge(p, (gen·__·Edge)v.edge);
    gen·__·ZT703S_Trigger·set_mode(p, (gen·__·BasicTriggerMode)v.mode);
    gen·__·ZT703S_Trigger·set_level(p, (int8_t)v.level);
    p->position = v.position;
    gen·__·ZT703S_Trigger·set_reject(p, v.reject);
    gen·__·ZT703S_Trigger·set_tYpe(p, (gen·__·ZT703S_TriggerType)v.type);
    gen·__·ZT703S_Trigger·set_condition(p, (gen·__·ZT703S_TriggerCondition)v.condition);
    gen·__·ZT703S_Trigger·set_level2(p, (int8_t)v.level2);
    gen·__·ZT703S_Trigger·set_min_ns(p, v.min_ns);
    gen·__·ZT703S_Trigger·set_max_ns(p, v.max_ns);
    gen·__·ZT703S_Trigger·set_video_standard(p, (gen·__·ZT703S_VideoStandard)v.video_standard);
    gen·__·ZT703S_Trigger·set_video_event(p, (gen·__·ZT703S_VideoEvent)v.video_event);
    p->video_line = v.video_line;
}

static gen·__·ZT703S_Mode mode_now(void) {
    zt_mode_t v;
    zt_mode(be, &v);
    gen·__·ZT703S_Mode p = gen·__·ZT703S_Mode·from_u64(gen·__·ZT703S_Mode·DEFAULT);
    gen·__·ZT703S_Mode·set_screen(&p, (gen·__·ZT703S_InstrumentMode)v.screen);
    gen·__·ZT703S_Mode·set_parallel(&p, v.parallel);
    return p;
}

static bool meter_settings_now(gen·__·ZT703S_MeterSettings *p) {
    zt_meter_settings_t v;
    if (!zt_meter_settings(be, &v)) return false;
    *p = gen·__·ZT703S_MeterSettings·from_u64(gen·__·ZT703S_MeterSettings·DEFAULT);
    gen·__·ZT703S_MeterSettings·set_meter_function(p, (gen·__·ZT703S_MeterFunction)v.function);
    gen·__·ZT703S_MeterSettings·set_auto_range(p, v.auto_range);
    gen·__·ZT703S_MeterSettings·set_hold(p, v.hold);
    gen·__·ZT703S_MeterSettings·set_relative(p, v.relative);
    gen·__·ZT703S_MeterSettings·set_thermocouple(p, (gen·__·ZT703S_Thermocouple)v.thermocouple);
    gen·__·ZT703S_MeterSettings·set_junction_source(p, (gen·__·ZT703S_JunctionSource)v.junction_source);
    gen·__·ZT703S_MeterSettings·set_junction_deci_c(p, v.junction_deci_c);
    gen·__·ZT703S_MeterSettings·set_fahrenheit(p, v.fahrenheit);
    return true;
}

static bool generator_fill(gen·__·ZT703S_Generator *p) {
    zt_generator_t v;
    if (!zt_generator(be, &v)) return false;
    gen·__·ZT703S_Generator·set_enabled(p, v.enabled);
    gen·__·ZT703S_Generator·set_restore_at_start(p, v.restore_at_start);
    gen·__·ZT703S_Generator·set_shape(p, (gen·__·ZT703S_Shape)v.shape);
    gen·__·ZT703S_Generator·set_level(p, (gen·__·ZT703S_OutputLevel)v.level);
    gen·__·ZT703S_Generator·set_square_drive(p, (gen·__·ZT703S_SquareDrive)v.square_drive);
    p->frequency_millihertz = v.frequency_millihertz;
    p->minimum_code = v.minimum_code;
    p->maximum_code = v.maximum_code;
    p->duty_permille = v.duty_permille;
    p->amplitude_mv = v.amplitude_mv;
    gen·__·ZT703S_Generator·set_arbitrary_rate_hz(p, v.arbitrary_rate_hz);
    gen·__·ZT703S_Generator·set_sweep_mode(p, (gen·__·ZT703S_SweepMode)v.sweep_mode);
    gen·__·ZT703S_Generator·set_sweep_direction(p, (gen·__·ZT703S_SweepDirection)v.sweep_direction);
    gen·__·ZT703S_Generator·set_low_step(p, v.low_step);
    gen·__·ZT703S_Generator·set_high_step(p, v.high_step);
    p->time_tenths = v.time_tenths;
    gen·__·ZT703S_Generator·set_cycles(p, v.cycles);
    gen·__·ZT703S_Generator·set_idle(p, v.idle);
    p->dac_scale_mv = v.dac_scale_mv;
    return true;
}

static gen·__·ZT703S_State state_now(void) {
    zt_state_t v;
    zt_state(be, &v);
    gen·__·ZT703S_State p = gen·__·ZT703S_State·from_u64(gen·__·ZT703S_State·DEFAULT);
    gen·__·ZT703S_State·set_running(&p, v.running);
    gen·__·ZT703S_State·set_held(&p, v.held);
    gen·__·ZT703S_State·set_waiting(&p, v.waiting);
    gen·__·ZT703S_State·set_triggered(&p, v.triggered);
    return p;
}

static gen·__·ZT703S_Output output_now(uint64_t *actual_millihertz) {
    zt_output_t v;
    zt_output(be, &v);
    *actual_millihertz = v.actual_millihertz;
    gen·__·ZT703S_Output p = gen·__·ZT703S_Output·from_u64(gen·__·ZT703S_Output·DEFAULT);
    gen·__·ZT703S_Output·set_running(&p, v.running);
    gen·__·ZT703S_Output·set_status(&p, (gen·__·ZT703S_Status)v.status);
    gen·__·ZT703S_Output·set_fault(&p, (gen·__·ZT703S_OutputFault)v.fault);
    gen·__·ZT703S_Output·set_faults(&p, v.faults);
    gen·__·ZT703S_Output·set_arbitrary_points(&p, v.arbitrary_points);
    return p;
}

static bool panel_now(gen·__·ZT703S_Panel *p) {
    zt_panel_t v;
    const uint32_t fields = zt_panel(be, &v);
    if (!fields) return false;
    *p = gen·__·ZT703S_Panel·from_u64(gen·__·ZT703S_Panel·DEFAULT);
    if (fields & ZT_F(ZT_P_BRIGHTNESS)) gen·__·ZT703S_Panel·set_brightness(p, v.brightness);
    if (fields & ZT_F(ZT_P_BACKLIGHT_OFF)) gen·__·ZT703S_Panel·set_backlight_off(p, (gen·__·ZT703S_BacklightOff)v.backlight_off);
    if (fields & ZT_F(ZT_P_IDLE_LEVEL)) gen·__·ZT703S_Panel·set_idle_level(p, (gen·__·ZT703S_IdleLevel)v.idle_level);
    if (fields & ZT_F(ZT_P_POWER_OFF)) gen·__·ZT703S_Panel·set_power_off(p, (gen·__·ZT703S_PowerOff)v.power_off);
    if (fields & ZT_F(ZT_P_WAKE)) gen·__·ZT703S_Panel·set_wake(p, (gen·__·ZT703S_Wake)v.wake);
    return true;
}

static bool zeroing_now(gen·__·ZT703S_Zeroing *p) {
    zt_zeroing_t v;
    if (!zt_zeroing(be, &v)) return false;
    *p = gen·__·ZT703S_Zeroing·from_u64(gen·__·ZT703S_Zeroing·DEFAULT);
    gen·__·ZT703S_Zeroing·set_in_force(p, (gen·__·ZT703S_Zero)v.in_force);
    gen·__·ZT703S_Zeroing·set_result(p, (gen·__·ZT703S_ZeroResult)v.result);
    gen·__·ZT703S_Zeroing·set_percent(p, v.percent);
    return true;
}

static bool health_now(gen·__·ZT703S_Health *p) {
    zt_health_t v;
    if (!zt_health(be, &v)) return false;
    *p = gen·__·ZT703S_Health·from_u64(gen·__·ZT703S_Health·DEFAULT);
    gen·__·ZT703S_Health·set_battery_mv(p, v.millivolts);
    gen·__·ZT703S_Health·set_battery_percent(p, v.percent);
    gen·__·ZT703S_Health·set_external_power(p, v.external);
    gen·__·ZT703S_Health·set_full(p, v.full);
    gen·__·ZT703S_Health·set_low(p, v.low);
    return true;
}

// A string of a static pack read where it lies: the pack is never dropped, and nothing appends to it.
static void view(adhoc·Vec_u8 *to, bool *some, const char *from) {
    const size_t n = strlen(from);
    *to = (adhoc·Vec_u8){(uint8_t *)from, n, n};
    *some = true;
}

static void info_fill(void) {
    zt_info_t v;
    zt_info(be, &v);
    gen·__·ZT703S_Info·set_model(&info_pack, (gen·__·ZT703S_Model)v.model);
    gen·__·ZT703S_Info·set_mcu(&info_pack, (gen·__·ZT703S_Mcu)v.mcu);
    view(&info_pack.version, &info_pack.version_some, v.version);
    view(&info_pack.serial, &info_pack.serial_some, v.serial);
    info_pack.max_record_points = v.max_record_points;
    gen·__·ZT703S_Info·set_generator_levels(&info_pack, v.generator_levels);
    gen·__·ZT703S_Info·set_square_only(&info_pack, v.square_only);
    info_pack.arbitrary_min_points = v.arbitrary_min_points;
    info_pack.arbitrary_max_points = v.arbitrary_max_points;
    gen·__·ZT703S_Info·set_interleave(&info_pack, v.interleave);
}

// ---------------------------------------------------------------- sending

#define SEND(pack, ...) (gen·ZT703SLink·Actor0·Start·send_##pack(__VA_ARGS__, conn) && (pending = true))

// One group of `want`; false - it waits (the queue is full or the pack is still leaving).
static gen·__·ZT703S_Logic logic_now(void) {
    gen·__·ZT703S_Logic p = gen·__·ZT703S_Logic·from_u64(gen·__·ZT703S_Logic·DEFAULT);
    gen·__·ZT703S_Logic·set_ch1(&p, logic.on[0]);
    gen·__·ZT703S_Logic·set_ch2(&p, logic.on[1]);
    gen·__·ZT703S_Logic·set_threshold1(&p, logic.threshold[0]);
    gen·__·ZT703S_Logic·set_threshold2(&p, logic.threshold[1]);
    return p;
}

static bool send_group(uint32_t bit) {
    switch (bit) {
    case W_SUBSCRIPTION:
        if (flying & F_SUBSCRIPTION) return false;
        gen·__·ZT703S_Subscription·set_frames(&subscription_pack, sub.frames);
        gen·__·ZT703S_Subscription·set_meter(&subscription_pack, sub.meter);
        gen·__·ZT703S_Subscription·set_counter(&subscription_pack, sub.counter);
        gen·__·ZT703S_Subscription·set_settings(&subscription_pack, sub.settings);
        gen·__·ZT703S_Subscription·set_health(&subscription_pack, sub.health);
        gen·__·ZT703S_Subscription·set_first_sample(&subscription_pack, sub.first_sample);
        gen·__·ZT703S_Subscription·set_max_samples(&subscription_pack, sub.max_samples);
        if (!SEND(ZT703S_Subscription, &subscription_pack)) return false;
        flying |= F_SUBSCRIPTION;
        return true;
    case W_INFO:
        if (flying & F_INFO) return false;
        info_fill();
        if (!SEND(ZT703S_Info, &info_pack)) return false;
        flying |= F_INFO;
        return true;
    case W_CRASH: {
        if (flying & F_CRASH) return false;
        zt_crash_t v;
        if (!zt_crash(&v)) return true; // This run started without a record: nothing to tell.
        gen·__·ZT703S_Crash·set_cause(&crash_pack, (gen·__·ZT703S_Crash_Cause)v.cause);
        gen·__·ZT703S_Crash·set_image(&crash_pack, (gen·__·ZT703S_Crash_Image)v.image);
        crash_pack.pc = v.pc;
        crash_pack.lr = v.lr;
        crash_pack.cfsr = v.cfsr;
        crash_pack.hfsr = v.hfsr;
        crash_pack.detail = v.detail;
        if (!SEND(ZT703S_Crash, &crash_pack)) return false;
        flying |= F_CRASH;
        return true;
    }
    case W_CHANNEL1:
    case W_CHANNEL2: {
        const unsigned c = bit == W_CHANNEL2;
        const gen·__·ZT703S_Channel p = channel_now(c);
        if (!SEND(ZT703S_Channel, p)) return false;
        have.channel[c] = gen·__·ZT703S_Channel·to_u64(p);
        return true;
    }
    case W_HORIZONTAL: {
        const gen·__·ZT703S_Horizontal p = horizontal_now();
        if (!SEND(ZT703S_Horizontal, p)) return false;
        have.horizontal = (uint16_t)gen·__·ZT703S_Horizontal·to_u64(p);
        return true;
    }
    case W_TRIGGER:
        if (flying & F_TRIGGER) return false;
        trigger_fill(&trigger_pack);
        if (!SEND(ZT703S_Trigger, &trigger_pack)) return false;
        flying |= F_TRIGGER;
        return true;
    case W_MODE: {
        const gen·__·ZT703S_Mode p = mode_now();
        if (!SEND(ZT703S_Mode, p)) return false;
        have.mode = (uint8_t)gen·__·ZT703S_Mode·to_u64(p);
        return true;
    }
    case W_PANEL: {
        gen·__·ZT703S_Panel p;
        if (!panel_now(&p)) return true;
        if (!SEND(ZT703S_Panel, p)) return false;
        have.panel = (uint32_t)gen·__·ZT703S_Panel·to_u64(p);
        return true;
    }
    case W_ZEROING: {
        gen·__·ZT703S_Zeroing p;
        if (!zeroing_now(&p)) return true;
        if (!SEND(ZT703S_Zeroing, p)) return false;
        have.zeroing = (uint16_t)gen·__·ZT703S_Zeroing·to_u64(p);
        return true;
    }
    case W_LOGIC: { // Only the console changes it, so there is nothing to watch for.
        const gen·__·ZT703S_Logic p = logic_now();
        return SEND(ZT703S_Logic, p);
    }
    case W_METER_SETTINGS: {
        gen·__·ZT703S_MeterSettings p;
        if (!meter_settings_now(&p)) return true;
        if (!SEND(ZT703S_MeterSettings, p)) return false;
        have.meter_settings = gen·__·ZT703S_MeterSettings·to_u64(p);
        return true;
    }
    case W_GENERATOR: {
        if (flying & F_GENERATOR) return false;
        if (!generator_fill(&generator_pack)) return true;
        uint64_t actual;
        output_now(&actual);
        if (!SEND(ZT703S_Generator, &generator_pack, actual)) return false;
        flying |= F_GENERATOR;
        return true;
    }
    case W_STATE: {
        const gen·__·ZT703S_State p = state_now();
        if (!SEND(ZT703S_State, p)) return false;
        have.state = (uint8_t)gen·__·ZT703S_State·to_u64(p);
        return true;
    }
    case W_OUTPUT: {
        uint64_t actual;
        const gen·__·ZT703S_Output p = output_now(&actual);
        if (!SEND(ZT703S_Output, p)) return false;
        have.output = gen·__·ZT703S_Output·to_u64(p);
        return true;
    }
    default: { // W_HEALTH
        gen·__·ZT703S_Health p;
        if (!health_now(&p)) return true;
        if (!SEND(ZT703S_Health, p)) return false;
        have.health = (uint32_t)gen·__·ZT703S_Health·to_u64(p);
        return true;
    }
    }
}

static bool send_owed(void) {
    while (results_size) {
        gen·__·ZT703S_Result p = gen·__·ZT703S_Result·from_u64(gen·__·ZT703S_Result·DEFAULT);
        gen·__·ZT703S_Result·set_command(&p, (gen·__·ZT703S_Command)results[results_head].command);
        gen·__·ZT703S_Result·set_outcome(&p, (gen·__·ZT703S_Outcome)results[results_head].outcome);
        if (!SEND(ZT703S_Result, p)) return false;
        results_head = (results_head + 1) % RESULTS;
        --results_size;
    }
    while (want) {
        const uint32_t bit = want & (0u - want);
        if (!send_group(bit)) return false;
        want &= ~bit;
    }
    return true;
}

// The subscriber of the settings hears of a change whoever made it: the keys, SCPI or the console itself.
static void find_changes(void) {
    for (unsigned c = 0; c < 2; ++c)
        if (gen·__·ZT703S_Channel·to_u64(channel_now(c)) != have.channel[c]) want |= W_CHANNEL1 << c;
    if ((uint16_t)gen·__·ZT703S_Horizontal·to_u64(horizontal_now()) != have.horizontal) want |= W_HORIZONTAL;
    trigger_fill(&trigger_now);
    if (!gen·__·ZT703S_Trigger·eq(&trigger_now, &trigger_pack)) want |= W_TRIGGER;
    if ((uint8_t)gen·__·ZT703S_Mode·to_u64(mode_now()) != have.mode) want |= W_MODE;
    gen·__·ZT703S_MeterSettings m;
    if (meter_settings_now(&m) && gen·__·ZT703S_MeterSettings·to_u64(m) != have.meter_settings) want |= W_METER_SETTINGS;
    if (generator_fill(&generator_now) && !gen·__·ZT703S_Generator·eq(&generator_now, &generator_pack)) want |= W_GENERATOR;
    if ((uint8_t)gen·__·ZT703S_State·to_u64(state_now()) != have.state) want |= W_STATE;
    uint64_t actual;
    if (gen·__·ZT703S_Output·to_u64(output_now(&actual)) != have.output) want |= W_OUTPUT;
    gen·__·ZT703S_Panel panel;
    if (panel_now(&panel) && (uint32_t)gen·__·ZT703S_Panel·to_u64(panel) != have.panel) want |= W_PANEL;
    gen·__·ZT703S_Zeroing zeroing;
    if (zeroing_now(&zeroing) && (uint16_t)gen·__·ZT703S_Zeroing·to_u64(zeroing) != have.zeroing) want |= W_ZEROING;
}

static void send_meter(void) {
    if ((flying & F_METER) || !zt_meter_reading(be, meter_seen, &reading)) return;
    const zt_reading_t *const v = &reading;
    meter_pack.sequence = v->sequence;
    gen·__·ZT703S_MeterReading·set_meter_function(&meter_pack, (gen·__·ZT703S_MeterFunction)v->function);
    gen·__·ZT703S_MeterReading·set_quantity(&meter_pack, (gen·__·ZT703S_Quantity)v->quantity);
    gen·__·ZT703S_MeterReading·set_status(&meter_pack, (gen·__·ZT703S_Status)v->status);
    gen·__·ZT703S_MeterReading·set_range_mode(&meter_pack, (gen·__·ZT703S_RangeMode)v->range_mode);
    if (v->has_value) gen·__·ZT703S_MeterReading·set_value(&meter_pack, (float)v->value);
    else gen·__·ZT703S_MeterReading·value_to_null(&meter_pack);
    if (v->has_secondary) {
        gen·__·ZT703S_MeterReading·set_secondary_quantity(&meter_pack, (gen·__·ZT703S_Quantity)v->secondary_quantity);
        gen·__·ZT703S_MeterReading·set_secondary_value(&meter_pack, (float)v->secondary_value);
    } else {
        gen·__·ZT703S_MeterReading·secondary_quantity_to_null(&meter_pack);
        gen·__·ZT703S_MeterReading·secondary_value_to_null(&meter_pack);
    }
    gen·__·ZT703S_MeterReading·set_hold(&meter_pack, v->hold);
    gen·__·ZT703S_MeterReading·set_relative(&meter_pack, v->relative);
    gen·__·ZT703S_MeterReading·set_true_rms(&meter_pack, v->true_rms);
    meter_pack.decimals = v->decimals;
    view(&meter_pack.text, &meter_pack.text_some, v->text);
    view(&meter_pack.unit, &meter_pack.unit_some, v->unit);
    view(&meter_pack.secondary_text, &meter_pack.secondary_text_some, v->secondary_text);
    if (!SEND(ZT703S_MeterReading, &meter_pack)) return;
    flying |= F_METER;
    meter_seen = v->sequence;
}

static void send_counters(void) {
    if ((flying & F_COUNTER) || !counters_due) return;
    const unsigned c = counters_due & 1 ? 0 : 1;
    zt_counter_t v;
    if (!zt_counter(be, c, &v)) {
        counters_due &= (uint8_t)~(1u << c);
        return;
    }
    gen·__·ZT703S_CounterReading·set_channel(&counter_pack, (gen·__·ZT703S_ChannelId)c);
    if (v.present) // a decimal of 3 places
        counter_pack.hertz = gen·__·Frequency·of_units((int64_t)(v.hertz * 1000 + 0.5));
    else gen·__·ZT703S_CounterReading·hertz_to_null(&counter_pack);
    counter_pack.edges = v.edges;
    counter_pack.gate_us = v.gate_us;
    gen·__·ZT703S_CounterReading·set_quality(&counter_pack, (gen·__·ZT703S_CounterQuality)v.quality);
    if (!SEND(ZT703S_CounterReading, &counter_pack)) return;
    flying |= F_COUNTER;
    counters_due &= (uint8_t)~(1u << c);
}

static void scale(gen·__·ZT703S_ChannelScale *p, const zt_scale_t *v) {
    p->volts_per_code = (float)v->volts_per_code;
    p->zero_code = (float)v->zero_code;
    p->millivolts_per_div = v->millivolts_per_div;
    p->probe_numerator = v->probe_numerator;
    p->probe_denominator = v->probe_denominator;
    p->position = v->position;
    gen·__·ZT703S_ChannelScale·set_coupling(p, (gen·__·CouplingDcAc)v->coupling);
    gen·__·ZT703S_ChannelScale·set_calibrated(p, v->calibrated);
}

static void line_of(gen·__·ZT703S_ChannelScale *p, unsigned c) {
    stream.on[c] = logic.on[c];
    stream.threshold[c] = logic.threshold[c];
    if (logic.on[c]) gen·__·ZT703S_ChannelScale·set_threshold(p, logic.threshold[c]);
    else gen·__·ZT703S_ChannelScale·threshold_to_null(p);
}

static void stream_end(void) {
    stream.active = false;
    zt_capture_release(be);
}

// The first channel from `c` on that the capture has; past the last one the capture is done.
static void stream_channel(unsigned c) {
    while (c < 2 && !capture.enabled[c]) ++c;
    if (c == 2 || stream.first == stream.end) {
        stream_end();
        return;
    }
    stream.channel = (uint8_t)c;
    stream.next = stream.first;
    stream.known = false;
}

// The newest capture, when the former one has left: a slow link drops captures, never parts of one.
static void start_capture(void) {
    if (stream.active || (flying & F_CAPTURE) || !zt_capture_take(be, capture_seen, &capture)) return;
    const uint32_t first = sub.first_sample < capture.samples ? sub.first_sample : capture.samples;
    uint32_t count = capture.samples - first;
    if (sub.max_samples && count > sub.max_samples) count = sub.max_samples;
    capture_pack.sample_rate_numerator = capture.rate_numerator;
    capture_pack.sample_rate_denominator = capture.rate_denominator;
    capture_pack.time_div_ns = capture.time_div_ns;
    capture_pack.samples = capture.samples;
    capture_pack.first_sample = first;
    capture_pack.sample_count = count;
    capture_pack.trigger_index = capture.trigger_index;
    capture_pack.trigger_shift = capture.trigger_shift;
    capture_pack.event_offset = capture.event_offset;
    gen·__·ZT703S_Capture·set_triggered(&capture_pack, capture.triggered);
    gen·__·ZT703S_Capture·set_rolling(&capture_pack, capture.rolling);
    gen·__·ZT703S_Capture·set_forced(&capture_pack, capture.forced);
    capture_pack.ch1_some = capture.enabled[0];
    capture_pack.ch2_some = capture.enabled[1];
    if (capture.enabled[0]) scale(&capture_pack.ch1, &capture.channel[0]), line_of(&capture_pack.ch1, 0);
    if (capture.enabled[1]) scale(&capture_pack.ch2, &capture.channel[1]), line_of(&capture_pack.ch2, 1);
    if (!SEND(ZT703S_Capture, &capture_pack, capture.sequence)) {
        zt_capture_release(be);
        return;
    }
    flying |= F_CAPTURE;
    capture_seen = capture.sequence;
    stream.active = true;
    stream.first = first;
    stream.end = first + count;
    stream_channel(0);
}

// `n` codes at `at` become the bits of the logic line in the same place: bit i of a byte is the point i of eight.
static void to_bits(uint8_t *at, size_t n) {
    const int high = stream.threshold[stream.channel] + LOGIC_HYSTERESIS, low = stream.threshold[stream.channel] - LOGIC_HYSTERESIS;
    const int8_t *codes = (const int8_t *)at;
    bool level = stream.known ? stream.level : codes[0] > stream.threshold[stream.channel];
    for (size_t i = 0; i < n; i += 8) {
        unsigned bits = 0;
        for (size_t k = 0; k < 8 && i + k < n; ++k) {
            level = level ? codes[i + k] >= low : codes[i + k] > high;
            bits |= (unsigned)level << k;
        }
        at[i / 8] = (uint8_t)bits;
    }
    stream.level = level;
    stream.known = true;
}

// A chunk of a logic line: codes are taken behind the bits made so far and packed where they land, until less than a
// byte of bits is left to fill. Returns the points packed; `size` - the bytes of the chunk. 0: the capture is gone.
static uint32_t logic_chunk(uint32_t points, size_t *size) {
    uint32_t done = 0;
    size_t out = 0;
    while (done < points) {
        size_t n = CHUNK - out;
        if (n >= points - done) n = points - done;
        else if (!(n &= ~(size_t)7)) break;
        const size_t got = zt_capture_copy(be, stream.channel, stream.next + done, chunk + out, n);
        if (!got) return 0;
        to_bits(chunk + out, got);
        done += (uint32_t)got;
        out += (got + 7) / 8;
        if (got < n) break; // the next pack starts its bytes at its own first point
    }
    *size = out;
    return done;
}

static void stream_samples(void) {
    uint32_t n = stream.end - stream.next;
    size_t got;
    if (stream.on[stream.channel]) n = logic_chunk(n, &got);
    else {
        if (n > CHUNK) n = CHUNK;
        n = (uint32_t)(got = zt_capture_copy(be, stream.channel, stream.next, chunk, n));
    }
    if (!n) { // The capture was taken from under the stream: settings changed.
        stream_end();
        return;
    }
    samples_pack.codes.values = chunk;
    samples_pack.codes.length = samples_pack.codes.size = (int32_t)got;
    samples_pack.codes_some = true;
    if (!SEND(ZT703S_Samples, &samples_pack, capture.sequence, stream.next, stream.channel)) return;
    flying |= F_SAMPLES;
    stream.next += n;
    if (stream.next == stream.end) stream_channel(stream.channel + 1u);
}

static void screen_end(void) {
    zt_screen_end(be, screen.ticket);
    screen.ticket = 0;
}

static void stream_screen(void) {
    uint32_t n = screen.total - screen.offset;
    if (n > CHUNK) n = CHUNK;
    const size_t got = zt_screen_read(be, screen.ticket, screen.offset, chunk, n);
    if (!got) {
        result(gen·__·ZT703S_Command·ReadScreen, ZT_REFUSED);
        screen_end();
        return;
    }
    screen_pack.bytes.values = chunk;
    screen_pack.bytes.length = screen_pack.bytes.size = (int32_t)got;
    screen_pack.bytes_some = true;
    if (!SEND(ZT703S_ScreenImage, &screen_pack, screen.offset, screen.total)) return;
    flying |= F_SCREEN;
    screen.offset += (uint32_t)got;
    if (screen.offset >= screen.total) screen_end();
}

// The next chunk of a stream, when the last one has left: a screenshot and a capture take turns.
static void stream_chunk(void) {
    if (flying & (F_SAMPLES | F_SCREEN)) return;
    if (screen.ticket && (screen.turn || !stream.active)) {
        screen.turn = false;
        stream_screen();
    } else if (stream.active) {
        screen.turn = true;
        stream_samples();
    }
}

static void file_end(void) {
    if (files.open) zt_file_close(be);
    files.open = false;
}

static void send_files(void) {
    uint32_t count, total, free_bytes;
    if (!zt_files(be, files.skip, found, FILES, &count, &total, &free_bytes)) {
        result(gen·__·ZT703S_Command·ListCaptures, ZT_REFUSED);
        files.list = false;
        return;
    }
    for (uint32_t i = 0; i < count; ++i) {
        view(&entries[i].name, &entries[i].name_some, found[i].name);
        entries[i].bytes = found[i].bytes;
        entries[i].written = found[i].written;
    }
    captures_pack.free_bytes = free_bytes;
    captures_pack.skip = files.skip;
    captures_pack.total = (uint16_t)(total < 0xFFFF ? total : 0xFFFF);
    captures_pack.files.values = entries;
    captures_pack.files.length = captures_pack.files.size = (int32_t)count;
    captures_pack.files_some = count != 0;
    if (!SEND(ZT703S_Captures, &captures_pack)) return; // asked again at the next pass
    flying |= F_FILES;
    files.list = false;
}

static void stream_file(void) {
    uint32_t n = files.total - files.offset;
    if (n > FILE_CHUNK) n = FILE_CHUNK;
    const size_t got = n ? zt_file_read(be, files.offset, file_chunk, n) : 0;
    if (n && !got) {
        result(gen·__·ZT703S_Command·ReadCapture, ZT_REFUSED);
        file_end();
        return;
    }
    data_pack.bytes.values = file_chunk;
    data_pack.bytes.length = data_pack.bytes.size = (int32_t)got;
    data_pack.bytes_some = got != 0; // an empty file is one pack with no bytes
    if (!SEND(ZT703S_CaptureData, &data_pack, files.offset, files.total)) return;
    flying |= F_DATA;
    files.offset += (uint32_t)got;
    if (files.offset >= files.total) file_end();
}

// The list, the next part of a file, and the end of a saving: the drive is read here, in the main loop.
static void serve_files(void) {
    if (files.list && !(flying & F_FILES)) send_files();
    if (files.open && !(flying & F_DATA)) stream_file();
    if (!files.saving) return;
    const int saved = zt_capture_saved(be);
    if (saved > 0) return;
    files.saving = false;
    result(gen·__·ZT703S_Command·SaveCapture, saved ? ZT_REFUSED : ZT_DONE);
}

// ---------------------------------------------------------------- the packs have left

#define SENT(name, type, bit) \
    static void sent_##name(const gen·__·##type *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) { (void)p; (void)c; (void)a; flying &= ~(uint32_t)(bit); }
SENT(subscription, ZT703S_Subscription, F_SUBSCRIPTION)
SENT(info, ZT703S_Info, F_INFO)
SENT(crash, ZT703S_Crash, F_CRASH)
SENT(trigger, ZT703S_Trigger, F_TRIGGER)
SENT(meter, ZT703S_MeterReading, F_METER)
SENT(counter, ZT703S_CounterReading, F_COUNTER)
SENT(files, ZT703S_Captures, F_FILES)

static void sent_capture(const gen·__·ZT703S_Capture *p, const gen·ZT703SLink·CaptureNumber *h, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    flying &= ~(uint32_t)F_CAPTURE;
}
static void sent_data(const gen·__·ZT703S_CaptureData *p, const gen·ZT703SLink·CapturePosition *h, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    flying &= ~(uint32_t)F_DATA;
}

static void sent_generator(const gen·__·ZT703S_Generator *p, const gen·ZT703SLink·ActualFrequency *h, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    flying &= ~(uint32_t)F_GENERATOR;
}
static void sent_samples(const gen·__·ZT703S_Samples *p, const gen·ZT703SLink·CaptureNumber *n, const gen·ZT703SLink·SamplesPosition *h,
                         gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; (void)n; (void)h; (void)c; (void)a;
    flying &= ~(uint32_t)F_SAMPLES;
}
static void sent_screen(const gen·__·ZT703S_ScreenImage *p, const gen·ZT703SLink·ImagePosition *h, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    flying &= ~(uint32_t)F_SCREEN;
}

// ---------------------------------------------------------------- what the console asks

#define FROM const gen·ZT703SLink·Connection *c, const gen·ZT703SLink·Actor0 *a
#define UNUSED_FROM ((void)c, (void)a)

static void on_subscription(gen·__·ZT703S_Subscription *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    want |= W_SUBSCRIPTION;
    if (gen·__·ZT703S_Subscription·first_sample_hasValue(p)) sub.first_sample = gen·__·ZT703S_Subscription·first_sample(p);
    if (gen·__·ZT703S_Subscription·max_samples_hasValue(p)) sub.max_samples = gen·__·ZT703S_Subscription·max_samples(p);
    // Subscribing sends the present values at once.
    if (gen·__·ZT703S_Subscription·frames_hasValue(p) && (sub.frames = gen·__·ZT703S_Subscription·frames(p))) capture_seen = 0;
    if (gen·__·ZT703S_Subscription·meter_hasValue(p) && (sub.meter = gen·__·ZT703S_Subscription·meter(p))) meter_seen = 0;
    if (gen·__·ZT703S_Subscription·counter_hasValue(p) && (sub.counter = gen·__·ZT703S_Subscription·counter(p))) counter_ms = clock_ms - COUNTER_MS;
    if (gen·__·ZT703S_Subscription·settings_hasValue(p) && (sub.settings = gen·__·ZT703S_Subscription·settings(p))) want |= W_SETTINGS;
    if (gen·__·ZT703S_Subscription·health_hasValue(p) && (sub.health = gen·__·ZT703S_Subscription·health(p))) want |= W_HEALTH;
}

static void on_get_state(gen·__·GetState *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; UNUSED_FROM;
    want |= W_SUBSCRIPTION | W_INFO | W_CRASH | W_HEALTH | W_SETTINGS;
}

static void on_channel(gen·__·ZT703S_Channel p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    const unsigned channel = gen·__·ZT703S_Channel·channel(&p);
    zt_channel_t v = {0};
    uint32_t fields = 0;
    if (gen·__·ZT703S_Channel·enabled_hasValue(&p)) v.enabled = gen·__·ZT703S_Channel·enabled(&p), fields |= ZT_F(ZT_CH_ENABLED);
    if (gen·__·ZT703S_Channel·volts_div_hasValue(&p)) v.volts_div = (uint8_t)gen·__·ZT703S_Channel·volts_div(&p), fields |= ZT_F(ZT_CH_VOLTS_DIV);
    if (gen·__·ZT703S_Channel·position_hasValue(&p)) v.position = gen·__·ZT703S_Channel·position(&p), fields |= ZT_F(ZT_CH_POSITION);
    if (gen·__·ZT703S_Channel·coupling_hasValue(&p)) v.coupling = (uint8_t)gen·__·ZT703S_Channel·coupling(&p), fields |= ZT_F(ZT_CH_COUPLING);
    if (gen·__·ZT703S_Channel·probe_numerator_hasValue(&p))
        v.probe_numerator = gen·__·ZT703S_Channel·probe_numerator(&p), fields |= ZT_F(ZT_CH_PROBE_NUMERATOR);
    if (gen·__·ZT703S_Channel·probe_denominator_hasValue(&p))
        v.probe_denominator = gen·__·ZT703S_Channel·probe_denominator(&p), fields |= ZT_F(ZT_CH_PROBE_DENOMINATOR);
    if (channel > 1) {
        result(gen·__·ZT703S_Command·Channel, ZT_OUT_OF_RANGE);
        return;
    }
    if (fields) {
        const zt_outcome_t done = zt_set_channel(be, channel, &v, fields);
        if (done != ZT_DONE) result(gen·__·ZT703S_Command·Channel, done);
    }
    want |= W_CHANNEL1 << channel;
}

static void on_horizontal(gen·__·ZT703S_Horizontal p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    zt_horizontal_t v = {0};
    uint32_t fields = 0;
    if (gen·__·ZT703S_Horizontal·time_div_hasValue(&p)) v.time_div = (uint8_t)gen·__·ZT703S_Horizontal·time_div(&p), fields |= ZT_F(ZT_H_TIME_DIV);
    if (gen·__·ZT703S_Horizontal·record_length_hasValue(&p))
        v.record_length = (uint8_t)gen·__·ZT703S_Horizontal·record_length(&p), fields |= ZT_F(ZT_H_RECORD_LENGTH);
    if (gen·__·ZT703S_Horizontal·roll_auto_hasValue(&p)) v.roll_auto = gen·__·ZT703S_Horizontal·roll_auto(&p), fields |= ZT_F(ZT_H_ROLL_AUTO);
    if (gen·__·ZT703S_Horizontal·longer_record_hasValue(&p))
        v.longer_record = gen·__·ZT703S_Horizontal·longer_record(&p), fields |= ZT_F(ZT_H_LONGER_RECORD);
    if (gen·__·ZT703S_Horizontal·interleave_hasValue(&p)) v.interleave = gen·__·ZT703S_Horizontal·interleave(&p), fields |= ZT_F(ZT_H_INTERLEAVE);
    if (fields) {
        const zt_outcome_t done = zt_set_horizontal(be, &v, fields);
        if (done != ZT_DONE) result(gen·__·ZT703S_Command·Horizontal, done);
    }
    want |= W_HORIZONTAL;
}

static void on_trigger(gen·__·ZT703S_Trigger *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    zt_trigger_t v = {0};
    uint32_t fields = 0;
#define TAKE(name, member, bit) if (gen·__·ZT703S_Trigger·##name##_hasValue(p)) v.member = gen·__·ZT703S_Trigger·##name(p), fields |= ZT_F(bit)
    TAKE(channel, channel, ZT_T_CHANNEL);
    TAKE(edge, edge, ZT_T_EDGE);
    TAKE(mode, mode, ZT_T_MODE);
    TAKE(level, level, ZT_T_LEVEL);
    TAKE(reject, reject, ZT_T_REJECT);
    TAKE(tYpe, type, ZT_T_TYPE);
    TAKE(condition, condition, ZT_T_CONDITION);
    TAKE(level2, level2, ZT_T_LEVEL2);
    TAKE(min_ns, min_ns, ZT_T_MIN_NS);
    TAKE(max_ns, max_ns, ZT_T_MAX_NS);
    TAKE(video_standard, video_standard, ZT_T_VIDEO_STANDARD);
    TAKE(video_event, video_event, ZT_T_VIDEO_EVENT);
#undef TAKE
    if (gen·__·ZT703S_Trigger·position_hasValue(p)) v.position = p->position, fields |= ZT_F(ZT_T_POSITION);
    if (gen·__·ZT703S_Trigger·video_line_hasValue(p)) v.video_line = p->video_line, fields |= ZT_F(ZT_T_VIDEO_LINE);
    if (fields) {
        const zt_outcome_t done = zt_set_trigger(be, &v, fields);
        if (done != ZT_DONE) result(gen·__·ZT703S_Command·Trigger, done);
    }
    want |= W_TRIGGER;
}

static void on_mode(gen·__·ZT703S_Mode p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    zt_mode_t v = {0};
    uint32_t fields = 0;
    if (gen·__·ZT703S_Mode·screen_hasValue(&p)) v.screen = (uint8_t)gen·__·ZT703S_Mode·screen(&p), fields |= ZT_F(ZT_M_SCREEN);
    if (gen·__·ZT703S_Mode·parallel_hasValue(&p)) v.parallel = gen·__·ZT703S_Mode·parallel(&p), fields |= ZT_F(ZT_M_PARALLEL);
    want |= W_MODE; // Before the change: it may end this session by reconnecting the port.
    if (fields) {
        const zt_outcome_t done = zt_set_mode(be, &v, fields);
        if (done != ZT_DONE) result(gen·__·ZT703S_Command·Mode, done);
    }
}

static void on_logic(gen·__·ZT703S_Logic p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    if (gen·__·ZT703S_Logic·ch1_hasValue(&p)) logic.on[0] = gen·__·ZT703S_Logic·ch1(&p);
    if (gen·__·ZT703S_Logic·ch2_hasValue(&p)) logic.on[1] = gen·__·ZT703S_Logic·ch2(&p);
    if (gen·__·ZT703S_Logic·threshold1_hasValue(&p)) logic.threshold[0] = gen·__·ZT703S_Logic·threshold1(&p);
    if (gen·__·ZT703S_Logic·threshold2_hasValue(&p)) logic.threshold[1] = gen·__·ZT703S_Logic·threshold2(&p);
    want |= W_LOGIC;
    capture_seen = 0; // the present capture anew, in its new form
}

static void on_meter_settings(gen·__·ZT703S_MeterSettings p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    zt_meter_settings_t v = {0};
    uint32_t fields = 0;
#define TAKE(name, member, bit) \
    if (gen·__·ZT703S_MeterSettings·##name##_hasValue(&p)) v.member = gen·__·ZT703S_MeterSettings·##name(&p), fields |= ZT_F(bit)
    TAKE(meter_function, function, ZT_MS_FUNCTION);
    TAKE(auto_range, auto_range, ZT_MS_AUTO_RANGE);
    TAKE(range_index, range_index, ZT_MS_RANGE_INDEX);
    TAKE(hold, hold, ZT_MS_HOLD);
    TAKE(relative, relative, ZT_MS_RELATIVE);
    TAKE(thermocouple, thermocouple, ZT_MS_THERMOCOUPLE);
    TAKE(junction_source, junction_source, ZT_MS_JUNCTION_SOURCE);
    TAKE(junction_deci_c, junction_deci_c, ZT_MS_JUNCTION_DECI_C);
    TAKE(fahrenheit, fahrenheit, ZT_MS_FAHRENHEIT);
#undef TAKE
    if (fields) {
        const zt_outcome_t done = zt_set_meter(be, &v, fields);
        if (done != ZT_DONE) result(gen·__·ZT703S_Command·MeterSettings, done);
    }
    want |= W_METER_SETTINGS;
}

static void on_generator(gen·__·ZT703S_Generator *p, const gen·ZT703SLink·ActualFrequency *h, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)h; UNUSED_FROM;
    zt_generator_t v = {0};
    uint32_t fields = 0;
#define TAKE(name, member, bit) if (gen·__·ZT703S_Generator·##name##_hasValue(p)) v.member = gen·__·ZT703S_Generator·##name(p), fields |= ZT_F(bit)
#define FIELD(name, bit) if (gen·__·ZT703S_Generator·##name##_hasValue(p)) v.name = p->name, fields |= ZT_F(bit)
    TAKE(enabled, enabled, ZT_G_ENABLED);
    TAKE(restore_at_start, restore_at_start, ZT_G_RESTORE_AT_START);
    TAKE(shape, shape, ZT_G_SHAPE);
    TAKE(level, level, ZT_G_LEVEL);
    TAKE(square_drive, square_drive, ZT_G_SQUARE_DRIVE);
    FIELD(frequency_millihertz, ZT_G_FREQUENCY);
    FIELD(minimum_code, ZT_G_MINIMUM_CODE);
    FIELD(maximum_code, ZT_G_MAXIMUM_CODE);
    FIELD(duty_permille, ZT_G_DUTY);
    FIELD(amplitude_mv, ZT_G_AMPLITUDE);
    TAKE(arbitrary_rate_hz, arbitrary_rate_hz, ZT_G_ARBITRARY_RATE);
    TAKE(sweep_mode, sweep_mode, ZT_G_SWEEP_MODE);
    TAKE(sweep_direction, sweep_direction, ZT_G_SWEEP_DIRECTION);
    TAKE(low_step, low_step, ZT_G_LOW_STEP);
    TAKE(high_step, high_step, ZT_G_HIGH_STEP);
    FIELD(time_tenths, ZT_G_TIME_TENTHS);
    TAKE(cycles, cycles, ZT_G_CYCLES);
    TAKE(idle, idle, ZT_G_IDLE);
    FIELD(dac_scale_mv, ZT_G_DAC_SCALE);
#undef TAKE
#undef FIELD
    if (fields) {
        const zt_outcome_t done = zt_set_generator(be, &v, fields);
        if (done != ZT_DONE) result(gen·__·ZT703S_Command·Generator, done);
    }
    want |= W_GENERATOR | W_OUTPUT;
}

#define COMMAND(name, pack, call) \
    static void on_##name(gen·__·##pack *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) { \
        (void)p; UNUSED_FROM; result(gen·__·ZT703S_Command·##name, call); }
COMMAND(Run, ZT703S_Run, zt_run(be, false))
COMMAND(Single, ZT703S_Single, zt_run(be, true))
COMMAND(Stop, Stop, zt_stop(be))
COMMAND(Force, Force, zt_force(be))
COMMAND(AutoSetup, ZT703S_AutoSetup, zt_auto_setup(be))
COMMAND(ResetStatistics, ResetStatistics, zt_reset_statistics(be))

static void on_press_key(gen·__·ZT703S_PressKey p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    result(gen·__·ZT703S_Command·PressKey, zt_press_key(be, gen·__·ZT703S_PressKey·key(&p), gen·__·ZT703S_PressKey·hold_ms(&p)));
}

static void take_screen(void) {
    screen.asked = false;
    screen.offset = 0;
    if (!(screen.ticket = zt_screen_capture(be, &screen.total))) result(gen·__·ZT703S_Command·ReadScreen, ZT_REFUSED);
}

// Subscriptions to settings and health do not count: the Gateway holds them with no console at all.
bool adhoc_link_watched(void) {
    return conn && !broken && (sub.frames || sub.meter || sub.counter) && !screen.asked && !screen.ticket;
}

static void on_read_screen(gen·__·ReadScreen *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; UNUSED_FROM;
    if (screen.ticket || screen.asked || (flying & F_SCREEN)) {
        result(gen·__·ZT703S_Command·ReadScreen, ZT_REFUSED);
    } else if (adhoc_link_watched()) { // dark: drawn first, adhoc_link_poll() takes it
        screen.asked = true;
        screen.asked_ms = clock_ms;
    } else take_screen();
}

static void on_arbitrary(gen·__·ZT703S_ArbitraryTable *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)a;
    result(gen·__·ZT703S_Command·ArbitraryTable,
           p->points_some ? zt_arbitrary(be, c, p->points.values, (size_t)p->points.size) : ZT_OUT_OF_RANGE);
    want |= W_OUTPUT;
    // The receiver keeps a pack's place, its list with it: the table's 2 KB of the 10 KB heap go back now.
    adhoc·collections·UShortList·drop(&p->points);
    p->points_some = false;
}

static void on_panel(gen·__·ZT703S_Panel p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    zt_panel_t v = {0};
    uint32_t fields = 0;
#define TAKE(name, bit) if (gen·__·ZT703S_Panel·##name##_hasValue(&p)) v.name = (uint8_t)gen·__·ZT703S_Panel·##name(&p), fields |= ZT_F(bit)
    TAKE(brightness, ZT_P_BRIGHTNESS);
    TAKE(backlight_off, ZT_P_BACKLIGHT_OFF);
    TAKE(idle_level, ZT_P_IDLE_LEVEL);
    TAKE(power_off, ZT_P_POWER_OFF);
    TAKE(wake, ZT_P_WAKE);
#undef TAKE
    if (fields) {
        const zt_outcome_t done = zt_set_panel(be, &v, fields);
        if (done != ZT_DONE) result(gen·__·ZT703S_Command·Panel, done);
    }
    want |= W_PANEL;
}

static void on_zero(gen·__·ZT703S_ZeroScope p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    result(gen·__·ZT703S_Command·ZeroScope, zt_zero(be, gen·__·ZT703S_ZeroScope·zero(&p)));
    want |= W_ZEROING;
}

static void on_cancel_zero(gen·__·ZT703S_CancelZero *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; UNUSED_FROM;
    zt_zero_cancel(be);
    want |= W_ZEROING;
}

static void on_save_capture(gen·__·SaveCapture *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    (void)p; UNUSED_FROM;
    const zt_outcome_t started = files.saving ? ZT_REFUSED : zt_save_capture(be);
    if (started == ZT_DONE) files.saving = true; // answered when the file is written
    else result(gen·__·ZT703S_Command·SaveCapture, started);
}

static void on_list_captures(gen·__·ZT703S_ListCaptures p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    files.list = true;
    files.skip = gen·__·ZT703S_ListCaptures·skip(&p);
}

static void on_read_capture(gen·__·ZT703S_ReadCapture *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    if (files.open || (flying & F_DATA) || !p->name_some ||
        !zt_file_open(be, (const char *)p->name.ptr, p->name.len, &files.total)) {
        result(gen·__·ZT703S_Command·ReadCapture, ZT_REFUSED);
        return;
    }
    files.open = true;
    files.offset = 0;
}

static void on_delete_capture(gen·__·ZT703S_DeleteCapture *p, gen·ZT703SLink·Connection *c, gen·ZT703SLink·Actor0 *a) {
    UNUSED_FROM;
    result(gen·__·ZT703S_Command·DeleteCapture,
           p->name_some ? zt_file_delete(be, (const char *)p->name.ptr, p->name.len) : ZT_OUT_OF_RANGE);
}

static void prepare(void) { // once: the handler lists of the generated code and the static packs
#define ON(name, f) gen·ZT703SLink·Actor0·Start·on_receive_d·##name##·add(f)
    ON(ZT703S_Subscription, on_subscription);
    ON(GetState, on_get_state);
    ON(ZT703S_Channel, on_channel);
    ON(ZT703S_Horizontal, on_horizontal);
    ON(ZT703S_Trigger, on_trigger);
    ON(ZT703S_Mode, on_mode);
    ON(ZT703S_Logic, on_logic);
    ON(ZT703S_MeterSettings, on_meter_settings);
    ON(ZT703S_Generator, on_generator);
    ON(ZT703S_Run, on_Run);
    ON(ZT703S_Single, on_Single);
    ON(Stop, on_Stop);
    ON(Force, on_Force);
    ON(ZT703S_AutoSetup, on_AutoSetup);
    ON(ResetStatistics, on_ResetStatistics);
    ON(ZT703S_PressKey, on_press_key);
    ON(ReadScreen, on_read_screen);
    ON(ZT703S_ArbitraryTable, on_arbitrary);
    ON(ZT703S_Panel, on_panel);
    ON(ZT703S_ZeroScope, on_zero);
    ON(ZT703S_CancelZero, on_cancel_zero);
    ON(SaveCapture, on_save_capture);
    ON(ZT703S_ListCaptures, on_list_captures);
    ON(ZT703S_ReadCapture, on_read_capture);
    ON(ZT703S_DeleteCapture, on_delete_capture);
#undef ON
#define ON(name, f) gen·ZT703SLink·Actor0·Start·on_serialize_d·##name##·add(f)
    ON(ZT703S_Subscription, sent_subscription);
    ON(ZT703S_Info, sent_info);
    ON(ZT703S_Crash, sent_crash);
    ON(ZT703S_Trigger, sent_trigger);
    ON(ZT703S_Generator, sent_generator);
    ON(ZT703S_Capture, sent_capture);
    ON(ZT703S_Samples, sent_samples);
    ON(ZT703S_MeterReading, sent_meter);
    ON(ZT703S_CounterReading, sent_counter);
    ON(ZT703S_ScreenImage, sent_screen);
    ON(ZT703S_Captures, sent_files);
    ON(ZT703S_CaptureData, sent_data);
#undef ON
    gen·__·ZT703S_Subscription·init(&subscription_pack);
    gen·__·ZT703S_Info·init(&info_pack);
    gen·__·ZT703S_Crash·init(&crash_pack);
    gen·__·ZT703S_Trigger·init(&trigger_pack);
    gen·__·ZT703S_Trigger·init(&trigger_now);
    gen·__·ZT703S_Generator·init(&generator_pack);
    gen·__·ZT703S_Generator·init(&generator_now);
    gen·__·ZT703S_Capture·init(&capture_pack);
    gen·__·ZT703S_MeterReading·init(&meter_pack);
    gen·__·ZT703S_CounterReading·init(&counter_pack);
    gen·__·ZT703S_ScreenImage·init(&screen_pack);
    gen·__·ZT703S_Samples·init(&samples_pack);
    gen·__·ZT703S_Captures·init(&captures_pack);
    gen·__·ZT703S_CaptureData·init(&data_pack);
}

// ---------------------------------------------------------------- the transport

// The connection sees the stream as its External. It is static: no reference counts, and nothing to wake - the main
// loop polls.
static void ext_retain(void *ctx) { (void)ctx; }
static void ext_release(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return conn != NULL && !broken; }
static void ext_wake(void *ctx) { (void)ctx; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; if (ms < 0) broken = true; }
static void ext_abort(void *ctx) { (void)ctx; broken = true; }
static void ext_pulse(void *ctx, int64_t ms) { (void)ctx; pulse_ms = (uint32_t)ms; }

static const adhoc·Connection·External·Vtbl ext_vtbl = {
    .retain = ext_retain, .release = ext_release, .downgrade = ext_downgrade, .upgrade = ext_upgrade,
    .weak_release = ext_release, .is_open = ext_is_open, .wake_transmit = ext_wake,
    .receive_timeout = ext_timeout, .set_receive_timeout = ext_set_timeout,
    .transmit_timeout = ext_timeout, .set_transmit_timeout = ext_set_timeout, .abort = ext_abort,
    .pulse = ext_pulse,
};
static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){&ext_vtbl, ctx}; }
static adhoc·Connection·External ext_upgrade(void *ctx) { return (adhoc·Connection·External){&ext_vtbl, ctx}; }
bool adhoc_link_open(void *backend) {
    if (conn) return false;
    if (!ready) {
        prepare();
        ready = true;
    }
    be = backend;
    broken = pending = false;
    held_at = held_size = 0;
    pulse_ms = 0;
    want = flying = 0;
    results_head = results_size = 0;
    memset(&sub, 0, sizeof sub);
    memset(&have, 0, sizeof have);
    memset(&stream, 0, sizeof stream);
    memset(&files, 0, sizeof files);
    capture_seen = meter_seen = 0;
    counters_due = 0;
    screen.ticket = 0;
    screen.turn = screen.asked = false;

    conn = gen·ZT703SLink·Connection·new(4U); // [SendQueue(16)]
    static int session;
    adhoc·Connection·External before = gen·ZT703SLink·Connection·set_ext_connection(conn, (adhoc·Connection·External){&ext_vtbl, &session});
    adhoc·Connection·External·release(&before);
    adhoc·connection·receiver·Receiver·init(&rx_stream,
        gen·ZT703SLink·Receiver·init_host(&rx_host, conn), gen·ZT703SLink·Receiver·ID_BYTES, 0);
    adhoc·connection·transmitter·Transmitter·init(&tx_stream, gen·ZT703SLink·Connection·as_txhost(conn));
    sink = gen·ZT703SLink·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&rx_stream));
    source = gen·ZT703SLink·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx_stream));
    lead = true;
    lead_timed = false;
    gen·ZT703SLink·Connection·on_open(conn);
    return true;
}

void adhoc_link_close(void) {
    if (!conn) return;
    if (stream.active) stream_end();
    if (screen.ticket) screen_end();
    file_end();
    gen·ZT703SLink·Connection *c = conn;
    conn = NULL;
    gen·ZT703SLink·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink); // rx_host goes with it, and its hold on the connection
    adhoc·BytesSrc·drop(&source);
    adhoc·Connection·External before = gen·ZT703SLink·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·ZT703SLink·Connection·release(c);
    pending = false;
    held_at = held_size = 0;
}

void adhoc_link_receive(const uint8_t *data, size_t size) {
    // A session whose input was rejected takes nothing more until the stream is closed and opened again.
    if (conn && !broken && size && !adhoc·BytesDst·on_bytes(sink, data, size)) broken = true;
}

void adhoc_link_poll(uint32_t now) {
    clock_ms = now;
    if (!conn || broken) return;
    if (lead && !lead_timed) {
        lead_timed = true;
        lead_ms = sent_ms = now; // the silence Pulse_ fills is counted from here
    }
    if (sub.settings && now - settings_ms >= SETTINGS_MS) {
        settings_ms = now;
        find_changes();
    }
    if (sub.health && now - health_ms >= HEALTH_MS) {
        health_ms = now;
        gen·__·ZT703S_Health p;
        if (health_now(&p) && (uint32_t)gen·__·ZT703S_Health·to_u64(p) != have.health) want |= W_HEALTH;
    }
    if (sub.counter && now - counter_ms >= COUNTER_MS) {
        counter_ms = now;
        counters_due = 3;
    }
    if (screen.asked && now - screen.asked_ms >= SCREEN_DRAW_MS) take_screen();
    serve_files();
    if (send_owed()) { // Replies first, then the streams.
        if (sub.meter) send_meter();
        send_counters();
        if (sub.frames) start_capture();
    }
    stream_chunk();
    if (pulse_ms && now - sent_ms >= pulse_ms) {
        sent_ms = now;
        conn->transmitter.pulse = true;
        pending = true;
    }
}

static bool lead_due(void) { return lead_timed && clock_ms - lead_ms >= LEAD_MS; }

static size_t produce(uint8_t *out, size_t capacity) {
    const ptrdiff_t n = adhoc·BytesSrc·read(source, out, capacity);
    return n > 0 ? (size_t)n : 0;
}

size_t adhoc_link_transmit(uint8_t *out, size_t capacity) {
    if (!conn || broken) return 0;
    size_t total = 0;
    if (lead) { // the id goes first: what was queued meanwhile waits behind it
        if (!lead_due() || !capacity) return 0;
        out[total++] = gen·ZT703SLink·Connection·MUX_ID;
        lead = false;
    }
    while (total < capacity) {
        if (held_at != held_size) {
            size_t n = held_size - held_at;
            if (n > capacity - total) n = capacity - total;
            memcpy(out + total, held + held_at, n);
            held_at += (uint32_t)n;
            total += n;
            continue;
        }
        size_t n;
        if (capacity - total >= TX_SPAN) {
            n = produce(out + total, capacity - total);
            total += n;
        } else {
            n = produce(held, sizeof held);
            held_at = 0;
            held_size = (uint32_t)n;
        }
        if (!n) pending = false;
        stream_chunk(); // A chunk that has left is refilled at once: the reader is not slowed to one pack a pass.
        if (!n && !pending) break;
    }
    if (total) sent_ms = clock_ms;
    return total;
}

bool adhoc_link_pending(void) { return conn && !broken && (lead ? lead_due() : pending || held_at != held_size); }

void adhoc_link_yield(void) {
    if (conn) zt_capture_release(be); // The stream notices and drops the rest of the capture.
}
