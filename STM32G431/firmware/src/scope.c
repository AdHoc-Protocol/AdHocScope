#include <string.h>
#include "chip.h"
#include "clock.h"
#include "acq.h"
#include "gen.h"
#include "store.h"
#include "scope.h"

#define VERSION_MAJOR 1
#define VERSION_MINOR 0
#define VERSION_PATCH 0

/* ---------------------------------------------------------------- the settings */

static acq_setup_t setup = {.acquire = ACQ_SAMPLE, .pretrigger = 500, .mask = 1u << IN_A1, .rate_hz = 1000000u, .length = 2000};
static acq_trigger_t trigger = {.mode = TRIG_AUTO, .source = IN_A1, .running = 1,
                                .level = 2048, .hysteresis = 60};   /* 50 mV: the spikes of the converters */
static gen_square_t square = {1, 500, 1000};
static gen_wave_t wave = {0, WAVE_SINE, 3000, 2048, 500, 1000};
static struct { uint8_t frames, settings, bits; uint32_t stream_hz; } sub = {0, 0, 12, 0};

/* ---------------------------------------------------------------- what is running and what is owed */

static uint8_t capturing, streaming, scale_due, done_due, problem_due;  /* problem_due: code + 1 */
static uint32_t sequence, capture_number;      /* the next one; the one of the frame that is built */

enum { W_INFO = 1, W_CAL = 2, W_HORIZONTAL = 4, W_TRIGGER = 8, W_SQUARE = 16, W_WAVE = 32, W_SUB = 64, W_WIRING = 128,
       W_STATE = 255 };
static uint32_t want;
static uint32_t want_vertical;          /* a bit for each input whose Vertical is owed */

/* The inputs an amplifier of the chip reaches: only they have a gain. */
#define GAIN_INPUTS (1u << IN_A1 | 1u << IN_A3 | 1u << IN_A7 | 1u << IN_B0 | 1u << IN_B14)
#define ALL_INPUTS  INPUT_MASK

/* The packs the queue reads in place: each one is not touched while its flag is set. */
static gen·__·STM32G474_Frame frame_pack;
static gen·__·STM32G474_Samples samples_pack[2];
static gen·__·STM32G474_Logic logic_pack[2];       /* of the digital stream; the same two places as samples_pack */
static gen·__·STM32G474_Info info_pack;
static gen·__·STM32G474_Calibration cal_pack;
static gen·__·Done done_pack;
static gen·__·STM32G474_Horizontal horizontal_pack;
static gen·__·STM32G474_Wiring wiring_pack;
static gen·__·STM32G474_StreamScale scale_pack;
static uint8_t frame_flying, samples_flying[2], info_flying, cal_flying, done_flying;
static uint8_t horizontal_flying, wiring_flying, scale_flying;
/* The lists of the packs read these in place. */
static acq_frame_t shot;
static uint8_t scale_gain[INPUTS];
static uint32_t scale_offset[INPUTS];
static uint8_t scale_converter[INPUTS];
/* What the queue had no room for: it goes out later, nothing taken from the rings is dropped. */
static uint8_t frame_held;
static struct { const uint8_t *bytes; uint32_t n, first, slot; } held;      /* a pack of the stream */
static struct { uint32_t count, first; } owed;                              /* a Lost */
static const logic_head_t *record;                                          /* of the digital stream, to be sent */

static void quiet(void) {
    acq_stop();
    capturing = 0;
    streaming = 0;
    record = 0;
    frame_held = 0;
    held.n = owed.count = 0;
}

static void apply_overclock(uint32_t profile) {
    if (profile >= CLOCK_PROFILES || profile == acq_profile()) return;
    quiet();
    gen_stop();
    acq_clock(profile);
    gen_square(&square);
    gen_wave(&wave);
    want |= W_INFO | W_SQUARE | W_WAVE;
}

/* ---------------------------------------------------------------- what the console says */

static void on_horizontal(gen·__·STM32G474_Horizontal *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)c; (void)a;
    const uint32_t acquire = setup.acquire, mask = setup.mask, logic = setup.logic;
    if (gen·__·STM32G474_Horizontal·overclock_hasValue(p)) apply_overclock(gen·__·STM32G474_Horizontal·overclock(p));
    if (gen·__·STM32G474_Horizontal·acquire_hasValue(p)) setup.acquire = (uint8_t)gen·__·STM32G474_Horizontal·acquire(p);
    if (setup.acquire > ACQ_PEAK) setup.acquire = ACQ_SAMPLE;
    if (gen·__·STM32G474_Horizontal·inputs_hasValue(p)) setup.mask = p->inputs & ALL_INPUTS;
    if (gen·__·STM32G474_Horizontal·logic_hasValue(p)) setup.logic = gen·__·STM32G474_Horizontal·logic(p);
    if (!setup.mask && !setup.logic) setup.mask = 1u << IN_A1;      /* something is taken */
    if (gen·__·STM32G474_Horizontal·rate_hz_hasValue(p)) setup.rate_hz = p->rate_hz;
    if (gen·__·STM32G474_Horizontal·length_hasValue(p)) setup.length = p->length;
    if (setup.length < 16u) setup.length = 16u;
    if (setup.length > CAPTURE_SAMPLES) setup.length = CAPTURE_SAMPLES;
    if (gen·__·STM32G474_Horizontal·pretrigger_permille_hasValue(p)) {
        const uint32_t v = p->pretrigger_permille;
        setup.pretrigger = (uint16_t)(v > 1000 ? 1000 : v);
    }
    /* a length or a place of the trigger is nothing to the running stream */
    if (!streaming || setup.acquire != acquire || setup.mask != mask || setup.logic != logic) quiet();
    want |= W_HORIZONTAL;
}

static void on_vertical(gen·__·STM32G474_Vertical p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)c; (void)a;
    const uint32_t i = (uint32_t)gen·__·STM32G474_Vertical·input(&p);
    if (i >= INPUTS || !(ALL_INPUTS & 1u << i)) return;
    const uint8_t gain = setup.gain[i];
    if (gen·__·STM32G474_Vertical·gain_hasValue(&p) && GAIN_INPUTS & 1u << i) {
        const uint32_t g = gen·__·STM32G474_Vertical·gain(&p);
        setup.gain[i] = (uint8_t)(g > 6 ? 6 : g);
    }
    if (!streaming || (setup.gain[i] != gain && setup.mask & 1u << i)) quiet();
    want_vertical |= 1u << i;
    want |= W_HORIZONTAL;                               /* a gain takes the converters in turn away */
}

static void on_trigger(gen·__·STM32G474_Trigger p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)c; (void)a;
    if (gen·__·STM32G474_Trigger·mode_hasValue(&p)) trigger.mode = (uint8_t)gen·__·STM32G474_Trigger·mode(&p);
    if (gen·__·STM32G474_Trigger·source_hasValue(&p)) {
        const uint32_t v = (uint32_t)gen·__·STM32G474_Trigger·source(&p);
        if (v < INPUTS && ALL_INPUTS & 1u << v) trigger.source = (uint8_t)v;
    }
    if (gen·__·STM32G474_Trigger·digital_hasValue(&p)) trigger.digital = gen·__·STM32G474_Trigger·digital(&p) != 0;
    if (gen·__·STM32G474_Trigger·edge_hasValue(&p)) trigger.falling = gen·__·STM32G474_Trigger·edge(&p) != 0;
    if (gen·__·STM32G474_Trigger·level_hasValue(&p)) trigger.level = gen·__·STM32G474_Trigger·level(&p);
    if (gen·__·STM32G474_Trigger·hysteresis_hasValue(&p)) trigger.hysteresis = gen·__·STM32G474_Trigger·hysteresis(&p);
    if (gen·__·STM32G474_Trigger·logic_bit_hasValue(&p)) trigger.logic_bit = gen·__·STM32G474_Trigger·logic_bit(&p) & 15;
    if (gen·__·STM32G474_Trigger·running_hasValue(&p)) trigger.running = gen·__·STM32G474_Trigger·running(&p) != 0;
    else if (gen·__·STM32G474_Trigger·mode_hasValue(&p)) trigger.running = 1;      /* a new mode arms again */
    /* a slow capture shown while it goes on takes a level or an edge as it is */
    if (!streaming && !(trigger.running && acq_retrigger(&trigger))) quiet();
    want |= W_TRIGGER;
}

static void on_square(gen·__·STM32G474_Square p, const gen·STM32G431Link·ActualFrequency *h, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    if (gen·__·STM32G474_Square·on_hasValue(&p)) square.on = gen·__·STM32G474_Square·on(&p) != 0;
    if (gen·__·STM32G474_Square·frequency_hz_hasValue(&p)) square.hz = gen·__·STM32G474_Square·frequency_hz(&p);
    if (gen·__·STM32G474_Square·duty_permille_hasValue(&p)) square.duty = gen·__·STM32G474_Square·duty_permille(&p);
    gen_square(&square);
    if (capturing && acq_live()) quiet();               /* its pictures would mix what was with what is */
    want |= W_SQUARE;
}

static void on_wave(gen·__·STM32G474_Wave p, const gen·STM32G431Link·ActualFrequency *h, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    if (gen·__·STM32G474_Wave·on_hasValue(&p)) wave.on = gen·__·STM32G474_Wave·on(&p) != 0;
    if (gen·__·STM32G474_Wave·shape_hasValue(&p)) wave.shape = (uint8_t)gen·__·STM32G474_Wave·shape(&p);
    if (gen·__·STM32G474_Wave·frequency_hz_hasValue(&p)) wave.hz = gen·__·STM32G474_Wave·frequency_hz(&p);
    if (gen·__·STM32G474_Wave·amplitude_hasValue(&p)) wave.amplitude = gen·__·STM32G474_Wave·amplitude(&p);
    if (gen·__·STM32G474_Wave·offset_hasValue(&p)) wave.offset = gen·__·STM32G474_Wave·offset(&p);
    if (gen·__·STM32G474_Wave·duty_permille_hasValue(&p)) wave.duty = gen·__·STM32G474_Wave·duty_permille(&p);
    gen_wave(&wave);
    if (capturing && acq_live()) quiet();
    want |= W_WAVE;
}

static void on_wave_table(gen·__·STM32G474_WaveTable *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)c; (void)a;
    if (!p->values_some || p->values.size < 2) { problem_due = gen·__·STM32G474_Problem_Code·BadWaveTable + 1; return; }
    gen_table(p->values.values, (uint32_t)p->values.size);
    if (wave.shape == WAVE_TABLE) { gen_wave(&wave); want |= W_WAVE; }
    done_due = 1;
}

static void on_subscription(gen·__·STM32G474_Subscription p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)c; (void)a;
    if (gen·__·STM32G474_Subscription·frames_hasValue(&p)) {
        sub.frames = gen·__·STM32G474_Subscription·frames(&p) != 0;
        if (sub.frames) trigger.running = 1;
    }
    if (gen·__·STM32G474_Subscription·settings_hasValue(&p)) {
        const uint8_t on = gen·__·STM32G474_Subscription·settings(&p) != 0;
        if (on && !sub.settings) { want |= W_STATE & ~W_SUB; want_vertical = GAIN_INPUTS; }
        sub.settings = on;
    }
    const uint32_t bits = sub.bits, hz = sub.stream_hz;
    if (gen·__·STM32G474_Subscription·stream_bits_hasValue(&p)) sub.bits = gen·__·STM32G474_Subscription·stream_bits(&p) == 0 ? 8 : 12;
    if (gen·__·STM32G474_Subscription·stream_hz_hasValue(&p)) sub.stream_hz = gen·__·STM32G474_Subscription·stream_hz(&p);
    /* only another rate or width breaks the running stream; asked for the same again, it tells its scale anew */
    if (!streaming || sub.bits != bits || sub.stream_hz != hz) quiet();
    else if (gen·__·STM32G474_Subscription·stream_hz_hasValue(&p)) scale_due = 1;
    want |= W_SUB;
}

static void on_calibration(gen·__·STM32G474_Calibration *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)c; (void)a;
    if (cal_flying) { problem_due = gen·__·STM32G474_Problem_Code·Busy + 1; return; }
    quiet();
    if (p->uv_per_code_some) memcpy(store.uv_per_code, p->uv_per_code, sizeof store.uv_per_code);
    if (p->zero_code_some) memcpy(store.zero_code, p->zero_code, sizeof store.zero_code);
    if (p->converter_offset_some) memcpy(store.converter_offset, p->converter_offset, sizeof store.converter_offset);
    if (p->converter_gain_some) memcpy(store.converter_gain, p->converter_gain, sizeof store.converter_gain);
    if (store_save()) done_due = 1; else problem_due = gen·__·STM32G474_Problem_Code·FlashFailed + 1;
    want |= W_CAL;
}

static void on_wiring(gen·__·STM32G474_Wiring *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)c; (void)a;
    if (p->joined_some) {
        uint32_t joined[CONVERTERS] = {0};
        for (uint32_t i = 0; i < CONVERTERS && i < (uint32_t)p->joined.size; i++) joined[i] = p->joined.values[i] & ALL_INPUTS;
        if (memcmp(joined, store.joined, sizeof joined)) {
            quiet();
            memcpy(store.joined, joined, sizeof joined);
            memcpy(setup.joined, joined, sizeof joined);
            if (!store_save()) problem_due = gen·__·STM32G474_Problem_Code·FlashFailed + 1;
            want |= W_HORIZONTAL;
        }
    }
    want |= W_WIRING;
}

static void on_get_state(gen·__·GetState *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    want |= W_STATE;
    want_vertical = GAIN_INPUTS;
}

static void on_force(gen·__·ForceTrigger *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (!trigger.running) { trigger.running = 1; want |= W_TRIGGER; }
    if (streaming) return;
    if (!capturing && sub.frames && !frame_flying && !frame_held && !samples_flying[0] && !samples_flying[1]) {
        acq_start(&setup, &trigger);
        capturing = 1;
    }
    if (capturing) acq_force();
}

static void sent_frame(const gen·__·STM32G474_Frame *p, const gen·STM32G431Link·CaptureNumber *h, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    frame_flying = 0;
}
static void sent_samples(const gen·__·STM32G474_Samples *p, const gen·STM32G431Link·SampleIndex *h, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    samples_flying[p == &samples_pack[1]] = 0;
}
static void sent_logic(const gen·__·STM32G474_Logic *p, const gen·STM32G431Link·SampleIndex *h, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    acq_logic_sent();
    samples_flying[p == &logic_pack[1]] = 0;
}
static void sent_info(const gen·__·STM32G474_Info *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) { (void)p; (void)c; (void)a; info_flying = 0; }
static void sent_cal(const gen·__·STM32G474_Calibration *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) { (void)p; (void)c; (void)a; cal_flying = 0; }
static void sent_horizontal(const gen·__·STM32G474_Horizontal *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) { (void)p; (void)c; (void)a; horizontal_flying = 0; }
static void sent_wiring(const gen·__·STM32G474_Wiring *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) { (void)p; (void)c; (void)a; wiring_flying = 0; }
static void sent_scale(const gen·__·STM32G474_StreamScale *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) { (void)p; (void)c; (void)a; scale_flying = 0; }
static void sent_done(const gen·__·Done *p, gen·STM32G431Link·Connection *c, gen·STM32G431Link·Actor0 *a) { (void)p; (void)c; (void)a; done_flying = 0; }

void scope_init(void) {
    store_load();
    memcpy(setup.joined, store.joined, sizeof setup.joined);
    acq_init();
    gen_init();
    gen_square(&square);
    gen_wave(&wave);

    gen·__·STM32G474_Frame·init(&frame_pack);
    gen·__·STM32G474_Info·init(&info_pack);
    gen·__·STM32G474_Calibration·init(&cal_pack);
    /* the pack has a place for five converters, this chip has two: the rest reads as not corrected */
    for (uint32_t i = CONVERTERS; i < sizeof cal_pack.converter_gain / sizeof cal_pack.converter_gain[0]; i++) {
        cal_pack.converter_offset[i] = 0;
        cal_pack.converter_gain[i] = 1;
    }
    gen·__·Done·init(&done_pack);
    gen·__·STM32G474_Horizontal·init(&horizontal_pack);
    gen·__·STM32G474_Wiring·init(&wiring_pack);
    gen·__·STM32G474_StreamScale·init(&scale_pack);
    for (int i = 0; i < 2; i++) gen·__·STM32G474_Samples·init(&samples_pack[i]);
    for (int i = 0; i < 2; i++) gen·__·STM32G474_Logic·init(&logic_pack[i]);

#define ON(name, f) gen·STM32G431Link·Actor0·Start·on_receive_d·##name##·add(f)
    ON(STM32G474_Horizontal, on_horizontal);
    ON(STM32G474_Vertical, on_vertical);
    ON(STM32G474_Trigger, on_trigger);
    ON(STM32G474_Square, on_square);
    ON(STM32G474_Wave, on_wave);
    ON(STM32G474_WaveTable, on_wave_table);
    ON(STM32G474_Subscription, on_subscription);
    ON(STM32G474_Calibration, on_calibration);
    ON(STM32G474_Wiring, on_wiring);
    ON(GetState, on_get_state);
    ON(ForceTrigger, on_force);
#undef ON
#define SENT(name, f) gen·STM32G431Link·Actor0·Start·on_serialize_d·##name##·add(f)
    SENT(STM32G474_Frame, sent_frame);
    SENT(STM32G474_Samples, sent_samples);
    SENT(STM32G474_Logic, sent_logic);
    SENT(STM32G474_Info, sent_info);
    SENT(STM32G474_Calibration, sent_cal);
    SENT(Done, sent_done);
    SENT(STM32G474_Horizontal, sent_horizontal);
    SENT(STM32G474_Wiring, sent_wiring);
    SENT(STM32G474_StreamScale, sent_scale);
#undef SENT
}

void scope_reset(void) {
    quiet();
    sub.frames = sub.settings = 0;
    sub.stream_hz = 0;
    sub.bits = 12;
    want = want_vertical = 0;
    done_due = problem_due = 0;
    horizontal_flying = wiring_flying = scale_flying = 0;
    frame_flying = samples_flying[0] = samples_flying[1] = info_flying = cal_flying = done_flying = 0;
    frame_held = 0;
    held.n = owed.count = 0;
}

/* ---------------------------------------------------------------- the replies */

static int send_info(gen·STM32G431Link·Connection *conn) {
    if (info_flying) return 0;
    info_pack.major = VERSION_MAJOR;
    info_pack.minor = VERSION_MINOR;
    info_pack.patch = VERSION_PATCH;
    for (int i = 0; i < 3; i++) info_pack.uid[i] = CHIP_UID[i];
    info_pack.uid_some = true;
    info_pack.hse_hz = hse_hz;
    info_pack.vdda_mv = (uint16_t)acq_vdda_mv();
    if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_Info(&info_pack, conn)) return 0;
    info_flying = 1;
    return 1;
}

static int send_cal(gen·STM32G431Link·Connection *conn) {
    if (cal_flying) return 0;
    memcpy(cal_pack.uv_per_code, store.uv_per_code, sizeof store.uv_per_code);
    memcpy(cal_pack.zero_code, store.zero_code, sizeof store.zero_code);
    memcpy(cal_pack.converter_offset, store.converter_offset, sizeof store.converter_offset);
    memcpy(cal_pack.converter_gain, store.converter_gain, sizeof store.converter_gain);
    cal_pack.uv_per_code_some = cal_pack.zero_code_some = true;
    cal_pack.converter_offset_some = cal_pack.converter_gain_some = true;
    if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_Calibration(&cal_pack, conn)) return 0;
    cal_flying = 1;
    return 1;
}

/* A list of a pack reads an array in place: no copy. An array of another element type than the list does not build. */
#define LIST(list, some, array, count) do { _Static_assert(sizeof *(list).values == sizeof (array)[0], "the list reads the array in place"); \
    (list).values = (__typeof__((list).values))(uintptr_t)(array); \
    (list).size = (list).length = (int32_t)(count); (some) = (count) != 0; } while (0)

static int send_horizontal(gen·STM32G431Link·Connection *conn) {
    if (horizontal_flying) return 0;
    acq_plan_t plan;
    acq_plan(&setup, &plan);
    const uint32_t hz = (uint32_t)(plan.rate_hz + 0.5f);
    horizontal_pack.inputs = setup.mask;
    gen·__·STM32G474_Horizontal·set_logic(&horizontal_pack, (uint16_t)setup.logic);
    horizontal_pack.rate_hz = hz ? hz : 1;
    horizontal_pack.length = plan.length;
    horizontal_pack.pretrigger_permille = setup.pretrigger;
    gen·__·STM32G474_Horizontal·set_acquire(&horizontal_pack, (gen·__·BasicAcquire)setup.acquire);
    gen·__·STM32G474_Horizontal·set_overclock(&horizontal_pack, (gen·__·STM32G474_Overclock)acq_profile());
    if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_Horizontal(&horizontal_pack, conn)) return 0;
    horizontal_flying = 1;
    return 1;
}

static int send_wiring(gen·STM32G431Link·Connection *conn) {
    if (wiring_flying) return 0;
    uint32_t n = CONVERTERS;
    while (n && !store.joined[n - 1u]) n--;
    LIST(wiring_pack.joined, wiring_pack.joined_some, store.joined, n);
    wiring_pack.joined_some = true;                     /* empty: no wires */
    if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_Wiring(&wiring_pack, conn)) return 0;
    wiring_flying = 1;
    return 1;
}

static int send_vertical(gen·STM32G431Link·Connection *conn, uint32_t i) {
    gen·__·STM32G474_Vertical p = gen·__·STM32G474_Vertical·from_u64(gen·__·STM32G474_Vertical·DEFAULT);
    gen·__·STM32G474_Vertical·set_input(&p, (gen·__·STM32G474_Input)i);
    gen·__·STM32G474_Vertical·set_gain(&p, (gen·__·STM32G474_Gain)setup.gain[i]);
    return gen·STM32G431Link·Actor0·Start·send_STM32G474_Vertical(p, conn);
}

static int send_trigger(gen·STM32G431Link·Connection *conn) {
    gen·__·STM32G474_Trigger p = gen·__·STM32G474_Trigger·from_u64(gen·__·STM32G474_Trigger·DEFAULT);
    gen·__·STM32G474_Trigger·set_mode(&p, (gen·__·BasicTriggerMode)trigger.mode);
    gen·__·STM32G474_Trigger·set_source(&p, (gen·__·STM32G474_Input)trigger.source);
    gen·__·STM32G474_Trigger·set_edge(&p, (gen·__·Edge)trigger.falling);
    gen·__·STM32G474_Trigger·set_level(&p, trigger.level);
    gen·__·STM32G474_Trigger·set_hysteresis(&p, trigger.hysteresis);
    gen·__·STM32G474_Trigger·set_logic_bit(&p, trigger.logic_bit);
    gen·__·STM32G474_Trigger·set_digital(&p, trigger.digital);
    gen·__·STM32G474_Trigger·set_running(&p, trigger.running);
    return gen·STM32G431Link·Actor0·Start·send_STM32G474_Trigger(p, conn);
}

static int send_square(gen·STM32G431Link·Connection *conn) {
    gen·__·STM32G474_Square p = gen·__·STM32G474_Square·from_u64(gen·__·STM32G474_Square·DEFAULT);
    gen·__·STM32G474_Square·set_on(&p, square.on);
    gen·__·STM32G474_Square·set_frequency_hz(&p, square.hz ? square.hz : 1);
    gen·__·STM32G474_Square·set_duty_permille(&p, square.duty);
    return gen·STM32G431Link·Actor0·Start·send_STM32G474_Square(p, gen_square_mhz(), conn);
}

static int send_wave(gen·STM32G431Link·Connection *conn) {
    gen·__·STM32G474_Wave p = gen·__·STM32G474_Wave·from_u64(gen·__·STM32G474_Wave·DEFAULT);
    gen·__·STM32G474_Wave·set_on(&p, wave.on);
    gen·__·STM32G474_Wave·set_shape(&p, (gen·__·STM32G474_Shape)wave.shape);
    gen·__·STM32G474_Wave·set_frequency_hz(&p, wave.hz ? wave.hz : 1);
    gen·__·STM32G474_Wave·set_amplitude(&p, wave.amplitude);
    gen·__·STM32G474_Wave·set_offset(&p, wave.offset);
    gen·__·STM32G474_Wave·set_duty_permille(&p, wave.duty);
    return gen·STM32G431Link·Actor0·Start·send_STM32G474_Wave(p, gen_wave_mhz(), conn);
}

static int send_sub(gen·STM32G431Link·Connection *conn) {
    gen·__·STM32G474_Subscription p = gen·__·STM32G474_Subscription·from_u64(gen·__·STM32G474_Subscription·DEFAULT);
    gen·__·STM32G474_Subscription·set_frames(&p, sub.frames);
    gen·__·STM32G474_Subscription·set_stream_hz(&p, sub.stream_hz);
    gen·__·STM32G474_Subscription·set_stream_bits(&p, (gen·__·STM32G474_StreamBits)(sub.bits == 8 ? 0 : 1));
    gen·__·STM32G474_Subscription·set_settings(&p, sub.settings);
    return gen·STM32G431Link·Actor0·Start·send_STM32G474_Subscription(p, conn);
}

/* One group after another as the queue takes them; Done and Problem after the state they speak of. */
static void send_reports(gen·STM32G431Link·Connection *conn) {
#define GROUP(bit, call) if ((want & (bit)) && (call)) want &= ~(uint32_t)(bit);
    GROUP(W_INFO, send_info(conn))
    GROUP(W_CAL, send_cal(conn))
    GROUP(W_WIRING, send_wiring(conn))
    GROUP(W_HORIZONTAL, send_horizontal(conn))
    GROUP(W_TRIGGER, send_trigger(conn))
    GROUP(W_SQUARE, send_square(conn))
    GROUP(W_WAVE, send_wave(conn))
    GROUP(W_SUB, send_sub(conn))
#undef GROUP
    while (want_vertical) {
        const uint32_t i = (uint32_t)__builtin_ctz(want_vertical);
        if (!send_vertical(conn, i)) break;
        want_vertical &= want_vertical - 1u;
    }
    if (want || want_vertical) return;
    if (done_due && !done_flying && gen·STM32G431Link·Actor0·Start·send_Done(&done_pack, conn)) { done_due = 0; done_flying = 1; }
    if (problem_due) {
        const gen·__·STM32G474_Problem p = gen·__·STM32G474_Problem·new((gen·__·STM32G474_Problem_Code)(problem_due - 1));
        if (gen·STM32G431Link·Actor0·Start·send_STM32G474_Problem(p, conn)) problem_due = 0;
    }
}

/* ---------------------------------------------------------------- captures */

/* How the instants were made, which is not always what was asked. */
static uint32_t acquired_as(const acq_plan_t *plan) {
    return plan->peak ? ACQ_PEAK : plan->oversample ? ACQ_AVERAGE : ACQ_SAMPLE;
}

static void queue_frame(gen·STM32G431Link·Connection *conn) {
    if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_Frame(&frame_pack, capture_number, conn)) return;
    frame_held = 0;
    frame_flying = 1;
    if (trigger.mode == TRIG_SINGLE) { trigger.running = 0; want |= W_TRIGGER; }
}

static void send_frame(gen·STM32G431Link·Connection *conn) {
    acq_plan_t plan;
    acq_plan(&setup, &plan);
    const acq_frame_t *f = &shot;
    capture_number = sequence++;
    gen·__·STM32G474_Frame·set__acquire(&frame_pack, (gen·__·BasicAcquire)acquired_as(&plan));
    gen·__·STM32G474_Frame·set__overclock(&frame_pack, (gen·__·STM32G474_Overclock)acq_profile());
    gen·__·STM32G474_Frame·set__tick_hz(&frame_pack, core_hz);
    gen·__·STM32G474_Frame·set__rate_hz(&frame_pack, plan.rate_hz);
    gen·__·STM32G474_Frame·set__triggered(&frame_pack, f->triggered);
    gen·__·STM32G474_Frame·set__scale(&frame_pack, plan.scale);
    gen·__·STM32G474_Frame·set__inputs(&frame_pack, f->inputs);
    gen·__·STM32G474_Frame·set__logic_pins(&frame_pack, f->logic_pins);
    gen·__·STM32G474_Frame·set__logic_period(&frame_pack, f->logic_period);
    gen·__·STM32G474_Frame·set__logic_first(&frame_pack, f->logic_first);
    LIST(frame_pack.period, frame_pack.period_some, f->period, f->n);
    LIST(frame_pack.first, frame_pack.first_some, f->first, f->n);
    LIST(frame_pack.count, frame_pack.count_some, f->count, f->n);
    LIST(frame_pack.lanes, frame_pack.lanes_some, f->lanes, f->n);
    LIST(frame_pack.start, frame_pack.start_some, f->start, f->n);
    LIST(frame_pack.gain, frame_pack.gain_some, f->gain, f->n);
    LIST(frame_pack.converter, frame_pack.converter_some, f->converter, f->blocks);
    LIST(frame_pack.width, frame_pack.width_some, f->width, f->blocks);
    LIST(frame_pack.values, frame_pack.values_some, f->values, f->blocks);
    LIST(frame_pack.packed, frame_pack.packed_some, f->packed, f->packed_bytes);
    LIST(frame_pack.fine, frame_pack.fine_some, f->fine, f->fine_count);
    LIST(frame_pack.logic, frame_pack.logic_some, f->logic, f->logic_count);
    frame_held = 1;
    queue_frame(conn);
}

static void run_frames(gen·STM32G431Link·Connection *conn) {
    if (!sub.frames || !trigger.running || frame_flying) return;
    if (samples_flying[0] || samples_flying[1]) return; /* a pack of the stream still reads the memory */
    if (frame_held) { queue_frame(conn); return; }
    if (!capturing) {
        acq_start(&setup, &trigger);
        capturing = 1;
        return;
    }
    const int got = acq_poll(&shot);
    if (!got) return;
    if (got == 1) capturing = 0;                        /* else a slow capture goes on behind its picture */
    send_frame(conn);
}

/* ---------------------------------------------------------------- the stream */

/* The digital one: records of what toggled, kept in the capture memory until the link takes them. */
static void run_logic(gen·STM32G431Link·Connection *conn) {
    acq_logic_run();
    const uint32_t slot = !samples_flying[0] ? 0 : !samples_flying[1] ? 1 : 2;
    if (slot == 2) return;
    if (!record) {
        record = acq_logic_next();
        if (!record) return;
        owed.count = record->lost;                      /* the gap before it */
        owed.first = record->first_index - record->lost;
    }
    if (owed.count) {
        gen·__·LostSamples p = gen·__·LostSamples·from_u64(gen·__·LostSamples·DEFAULT);
        gen·__·LostSamples·set_count(&p, owed.count);
        if (!gen·STM32G431Link·Actor0·Start·send_LostSamples(p, owed.first, conn)) return;
        owed.count = 0;
    }
    gen·__·STM32G474_Logic *p = &logic_pack[slot];
    gen·__·STM32G474_Logic·set_code(p, (gen·__·LogicCode)record->code);
    gen·__·STM32G474_Logic·set_order(p, record->order);
    p->instants = record->instants;
    p->lines = record->first;
    p->edges = record->edges;
    LIST(p->data, p->data_some, (const uint8_t *)(record + 1), record->bytes);
    if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_Logic(p, record->first_index, conn)) return;
    samples_flying[slot] = 1;
    record = 0;
}

/* At the rate asked, whatever the link carries: what it does not take in time is told by Lost, and the stream goes
   on until the client ends it. */
static void run_stream(gen·STM32G431Link·Connection *conn) {
    static acq_plan_t plan;
    if (frame_flying) return;                           /* it still reads the memory the stream would take */
    if (!streaming && (samples_flying[0] || samples_flying[1])) return;
    if (!streaming) {
        acq_stream_start(&setup, sub.stream_hz, sub.bits, &plan);
        streaming = 1;
        scale_due = 1;
    }
    if (scale_due) {
        if (scale_flying) return;
        uint32_t n = 0, inputs_on = 0;
        for (uint32_t i = 0; i < INPUTS; i++) {
            if (!plan.layout.ways[i]) continue;
            inputs_on |= 1u << i;
            for (uint32_t b = 0; b < plan.layout.blocks; b++)
                for (uint32_t k = 0; k < plan.layout.len[b]; k++)
                    if (plan.layout.seq[b][k] == i) scale_converter[n] = plan.layout.adc[b];
            scale_gain[n++] = plan.layout.amp[i] ? setup.gain[i] : 0;
        }
        acq_stream_offsets(scale_offset);
        scale_pack.tick_hz = core_hz;
        scale_pack.rate_hz = plan.rate_hz;
        scale_pack.inputs = inputs_on;
        scale_pack.logic = plan.logic;
        LIST(scale_pack.gain, scale_pack.gain_some, scale_gain, n);
        LIST(scale_pack.offset, scale_pack.offset_some, scale_offset, n);
        LIST(scale_pack.converter, scale_pack.converter_some, scale_converter, n);
        gen·__·STM32G474_StreamScale·set_acquire(&scale_pack, (gen·__·BasicAcquire)acquired_as(&plan));
        gen·__·STM32G474_StreamScale·set_overclock(&scale_pack, (gen·__·STM32G474_Overclock)acq_profile());
        gen·__·STM32G474_StreamScale·set_bits(&scale_pack, (gen·__·STM32G474_StreamBits)(sub.bits == 8 ? 0 : 1));
        if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_StreamScale(&scale_pack, conn)) return;
        scale_flying = 1;
        scale_due = 0;
    }
    if (!plan.layout.blocks) {
        run_logic(conn);
        return;
    }
    if (!held.n && !owed.count) {
        const uint32_t slot = !samples_flying[0] ? 0 : !samples_flying[1] ? 1 : 2;
        if (slot == 2) return;
        uint32_t first, lost;
        const uint32_t n = acq_stream_next(slot, &held.bytes, &first, &lost);
        if (lost) {
            owed.count = lost;
            owed.first = first - lost;
        }
        held.n = n;
        held.first = first;
        held.slot = slot;
    }
    if (owed.count) {                                   /* the gap before what follows it */
        gen·__·LostSamples p = gen·__·LostSamples·from_u64(gen·__·LostSamples·DEFAULT);
        gen·__·LostSamples·set_count(&p, owed.count);
        if (!gen·STM32G431Link·Actor0·Start·send_LostSamples(p, owed.first, conn)) return;
        owed.count = 0;
    }
    if (!held.n) return;
    gen·__·STM32G474_Samples *s = &samples_pack[held.slot];
    LIST(s->data, s->data_some, held.bytes, held.n);
    if (!gen·STM32G431Link·Actor0·Start·send_STM32G474_Samples(s, held.first, conn)) return;
    samples_flying[held.slot] = 1;
    held.n = 0;
}

void scope_run(gen·STM32G431Link·Connection *conn) {
    send_reports(conn);
    if (sub.stream_hz) run_stream(conn); else run_frames(conn);
}
