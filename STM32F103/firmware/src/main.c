/* The instrument: the connection over the USB cable, the settings, and the loop that moves captures and the
   stream from the converters to the console. */
/* The pins of the board ( Blue Pill ):
     PA1, PA3        CH1 and CH2 into the converter; without a front end 0 .. 3.3 V only
     PB8 .. PB15     the logic inputs D0 .. D7
     PA8             the square wave generator ( TIM1 channel 1 )
     PA4, PA5, PA6   the range of CH1 in the front end
     PA7, PB0, PB1   the range of CH2
     PB6, PB7        the zero voltage of CH1 and CH2 ( PWM )
     PA11, PA12      USB
     PC13            the LED, on while a program is connected */
#include "chip.h"
#include "usb.h"
#include "../boot/boot.h"
#include "acq.h"
#include "front.h"
#include "sqgen.h"
#include "heap.h"
#include <string.h>
#include "gen/STM32F103Link/Connection.h"
#include "adhoc/connection/receiver/receiver.h"
#include "adhoc/connection/transmitter/transmitter.h"

#define VERSION_MAJOR 1
#define VERSION_MINOR 0
#define VERSION_PATCH 0

static volatile uint32_t ticks;
void SysTick_Handler(void) { ticks++; }
uint32_t millis(void) { return ticks; }

#define HEAP_BYTES 3072
static uint8_t heap_mem[HEAP_BYTES] __attribute__((aligned(8)));
uint32_t heap_low = HEAP_BYTES;                         /* the least the heap has had free: read by a debugger */
static void note_heap(void) { heap_low = (uint32_t)heap_low_water(); }

/* ---------------------------------------------------------------- the settings */

static acq_horizontal_t horizontal = {ACQ_ONE, ACQ_SAMPLE, 0, 1000000u, 2000, 500};
static struct { uint8_t range; uint16_t offset; } vertical[2] = {{0, 2048}, {0, 2048}};
static acq_trigger_t trigger = {TRIG_AUTO, SRC_CH1, 0, 0, 1, 2048, 24};
static struct { uint8_t on; uint32_t hz; uint16_t duty; } square = {1, 1000, 500};
static struct { uint8_t frames, settings, eight; uint32_t stream_hz; } sub;

/* What is running. */
static uint8_t capturing, streaming, stream_scale_due, frame_flying, samples_flying;
static uint8_t info_flying, cal_flying, done_flying;
static uint32_t sequence, capture_number, restart_at;   /* the next frame; the one of the frame that is built */
static uint8_t turbo_armed, turbo_ready;                /* the next rest of the host takes a capture; it is taken */
static uint8_t turbo_unproven;                          /* no packet was taken since the last overclock */
static uint32_t turbo_taken, turbo_held, turbo_tick;    /* ms a packet has waited since the last overclock */
static acq_frame_t turbo_frame;
static uint8_t turbo_force;

enum { W_INFO = 1, W_CAL = 2, W_HORIZONTAL = 4, W_VERTICAL1 = 8, W_VERTICAL2 = 16, W_TRIGGER = 32, W_GENERATOR = 64,
       W_SUB = 128, W_STATE = 255 };
static uint32_t want;
static uint8_t done_due, problem_due;                   /* problem_due: code + 1 */

/* The packs the queue reads in place: each one is not touched while its flag is set. */
static gen·__·STM32F103_Frame frame_pack;
static gen·__·STM32F103_Samples samples_pack;
static gen·__·STM32F103_Logic logic_pack;
static gen·__·STM32F103_Info info_pack;
static gen·__·STM32F103_Calibration cal_pack;
static gen·__·Done done_pack;
static uint32_t range_mv[FRONT_RANGES];

/* Stops what runs: a new setting, or a new console, begins anew. A frame on its way keeps the memory. */
static void quiet(void) {
    acq_stop();
    capturing = 0;
    streaming = 0;
}

/* A setting has changed: what turbo took is of the old one. */
static void turbo_forget(void) { turbo_armed = turbo_ready = 0; }

static void apply_vertical(void) {
    front_set(0, vertical[0].range, vertical[0].offset);
    front_set(1, vertical[1].range, vertical[1].offset);
}

/* ---------------------------------------------------------------- the connection */

static gen·STM32F103Link·Connection *conn;
static adhoc·BytesDst sink;
static adhoc·BytesSrc source;
/* The stream is plain, packs back to back behind the byte that names the link: USB delivers it whole and in order. Where
   one pack ends only the parser knows, so a session starts clean ( usb.h ) and input it refuses ends it. */
static gen·STM32F103Link·Receiver rx_host;
static adhoc·connection·receiver·Receiver receiver;
static adhoc·connection·transmitter·Transmitter transmitter;
static uint8_t broken;
static uint8_t lead;                                    /* a new session still owes its first byte */
static uint32_t session, pulse_ms, sent_ms;

static void ext_retain(void *ctx) { (void)ctx; }
static void ext_release(void *ctx) { (void)ctx; }
static adhoc·Connection·External·Weak ext_downgrade(void *ctx);
static adhoc·Connection·External ext_upgrade(void *ctx);
static bool ext_is_open(void *ctx) { (void)ctx; return conn != NULL && !broken; }
static void ext_wake(void *ctx) { (void)ctx; }
static int32_t ext_timeout(void *ctx) { (void)ctx; return 0; }
static void ext_set_timeout(void *ctx, int32_t ms) { (void)ctx; if (ms < 0) broken = 1; }
static void ext_abort(void *ctx) { (void)ctx; broken = 1; }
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

static void open_session(void) {
    conn = gen·STM32F103Link·Connection·new(3U);        /* [SendQueue(8)] */
    adhoc·Connection·External before = gen·STM32F103Link·Connection·set_ext_connection(conn, (adhoc·Connection·External){&ext_vtbl, &session});
    adhoc·Connection·External·release(&before);
    adhoc·connection·receiver·Receiver·init(&receiver, gen·STM32F103Link·Receiver·init_host(&rx_host, conn),     /* holds conn */
                                            gen·STM32F103Link·Receiver·ID_BYTES, NULL);
    adhoc·connection·transmitter·Transmitter·init(&transmitter, gen·STM32F103Link·Connection·as_txhost(conn));
    sink = gen·STM32F103Link·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&receiver));
    source = gen·STM32F103Link·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&transmitter));
    broken = 0;
    lead = 1;
    sent_ms = millis();
    want = 0;
    done_due = problem_due = 0;
    gen·STM32F103Link·Connection·on_open(conn);
}

static void close_session(void) {
    quiet();
    turbo_forget();
    memset(&sub, 0, sizeof sub);                        /* the next console subscribes anew */
    gen·STM32F103Link·Connection *c = conn;
    conn = NULL;
    gen·STM32F103Link·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink);                         /* with rx_host and its hold of c */
    adhoc·BytesSrc·drop(&source);
    adhoc·Connection·External before = gen·STM32F103Link·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·STM32F103Link·Connection·release(c);
    frame_flying = samples_flying = info_flying = cal_flying = done_flying = 0;
    want = 0;
    done_due = problem_due = 0;
}

/* The transmitter's bytes into the ring the USB sends from: ahead of the host, which the interrupt serves while the
   next stretch is written here. */
static void pump_tx(void) {
    int nothing_more = 0;
    for (int i = 0; i < 8; i++) {                       /* the loop has other work */
        uint32_t room;
        uint8_t *to = usb_tx_space(&room);
        /* None: the ring is full. Asked after the room, not before: what is committed goes to the reader the room
           was given for, so these bytes are to be of that reader's connection. */
        if (!to || broken || usb_session() != session) break;
        /* The first byte of a session names the link: the viewer takes its connection by it ( ViewerPort ). */
        if (lead) { *to = gen·STM32F103Link·Connection·MUX_ID; usb_tx_commit(1); lead = 0; continue; }
        const ptrdiff_t got = adhoc·BytesSrc·read(source, to, room < 256 ? room : 256);
        if (got <= 0) { nothing_more = 1; break; }
        usb_tx_commit((uint32_t)got);
        sent_ms = millis();
    }
    usb_tx_kick(nothing_more);
}

/* ---------------------------------------------------------------- what the console says */

static void on_horizontal(gen·__·STM32F103_Horizontal p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)c; (void)a;
    const uint8_t mode = horizontal.mode, mixed = horizontal.mixed, acquire = horizontal.acquire;
    if (gen·__·STM32F103_Horizontal·mode_hasValue(&p)) horizontal.mode = (uint8_t)gen·__·STM32F103_Horizontal·mode(&p);
    if (gen·__·STM32F103_Horizontal·with_logic_hasValue(&p)) horizontal.mixed = gen·__·STM32F103_Horizontal·with_logic(&p) != 0;
    if (gen·__·STM32F103_Horizontal·acquire_hasValue(&p)) horizontal.acquire = (uint8_t)gen·__·STM32F103_Horizontal·acquire(&p);
    if (gen·__·STM32F103_Horizontal·rate_hz_hasValue(&p)) horizontal.rate_hz = gen·__·STM32F103_Horizontal·rate_hz(&p);
    if (gen·__·STM32F103_Horizontal·length_hasValue(&p)) horizontal.length = gen·__·STM32F103_Horizontal·length(&p);
    if (gen·__·STM32F103_Horizontal·pretrigger_permille_hasValue(&p)) horizontal.pretrigger = gen·__·STM32F103_Horizontal·pretrigger_permille(&p);
    if (horizontal.mode > ACQ_CH2) horizontal.mode = ACQ_ONE;
    if (horizontal.acquire > ACQ_PEAK) horizontal.acquire = ACQ_SAMPLE;
    const uint32_t most = ACQ_MIXED(&horizontal) ? (horizontal.mode == ACQ_BOTH ? ACQ_MAX_MIXED_BOTH : ACQ_MAX_MIXED_ONE)
                        : ACQ_SINGLE(horizontal.mode) ? ACQ_MAX_ONE : horizontal.mode == ACQ_BOTH ? ACQ_MAX_BOTH : ACQ_MAX_LOGIC;
    if (horizontal.length > most) horizontal.length = (uint16_t)most;
    /* a running stream is not made of the time base and the length of captures */
    if (!streaming || horizontal.mode != mode || horizontal.mixed != mixed || horizontal.acquire != acquire) quiet();
    turbo_forget();
    want |= W_HORIZONTAL;
}

static void on_vertical(gen·__·STM32F103_Vertical p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)c; (void)a;
    const int ch = (int)gen·__·STM32F103_Vertical·channel(&p) & 1;
    if (gen·__·STM32F103_Vertical·input_range_hasValue(&p)) {
        uint32_t r = gen·__·STM32F103_Vertical·input_range(&p);
        vertical[ch].range = (uint8_t)(r < front_ranges() ? r : front_ranges() - 1);
    }
    if (gen·__·STM32F103_Vertical·offset_hasValue(&p)) vertical[ch].offset = gen·__·STM32F103_Vertical·offset(&p);
    front_set(ch, vertical[ch].range, vertical[ch].offset);
    quiet();
    turbo_forget();
    want |= ch ? W_VERTICAL2 : W_VERTICAL1;
}

static void on_trigger(gen·__·STM32F103_Trigger p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)c; (void)a;
    if (gen·__·STM32F103_Trigger·mode_hasValue(&p)) trigger.mode = (uint8_t)gen·__·STM32F103_Trigger·mode(&p);
    if (gen·__·STM32F103_Trigger·source_hasValue(&p)) trigger.source = (uint8_t)gen·__·STM32F103_Trigger·source(&p);
    if (gen·__·STM32F103_Trigger·edge_hasValue(&p)) trigger.falling = gen·__·STM32F103_Trigger·edge(&p) != 0;
    if (gen·__·STM32F103_Trigger·level_hasValue(&p)) trigger.level = gen·__·STM32F103_Trigger·level(&p);
    if (gen·__·STM32F103_Trigger·hysteresis_hasValue(&p)) trigger.hysteresis = gen·__·STM32F103_Trigger·hysteresis(&p);
    if (gen·__·STM32F103_Trigger·logic_bit_hasValue(&p)) trigger.logic_bit = gen·__·STM32F103_Trigger·logic_bit(&p) & 7;
    if (gen·__·STM32F103_Trigger·running_hasValue(&p)) trigger.running = gen·__·STM32F103_Trigger·running(&p) != 0;
    else if (gen·__·STM32F103_Trigger·mode_hasValue(&p)) trigger.running = 1;      /* a new mode arms again */
    /* a stream has no trigger; a live capture takes the new one as it runs */
    if (!streaming && !(capturing && acq_retune(&trigger))) quiet();
    turbo_forget();
    want |= W_TRIGGER;
}

static void on_generator(gen·__·STM32F103_Generator p, const gen·STM32F103Link·ActualFrequency *h, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    if (gen·__·STM32F103_Generator·on_hasValue(&p)) square.on = gen·__·STM32F103_Generator·on(&p) != 0;
    if (gen·__·STM32F103_Generator·frequency_hz_hasValue(&p)) square.hz = gen·__·STM32F103_Generator·frequency_hz(&p);
    if (gen·__·STM32F103_Generator·duty_permille_hasValue(&p)) square.duty = gen·__·STM32F103_Generator·duty_permille(&p);
    sqgen_set(square.on, square.hz, square.duty);
    want |= W_GENERATOR;
}

static void on_subscription(gen·__·STM32F103_Subscription p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)c; (void)a;
    if (gen·__·STM32F103_Subscription·frames_hasValue(&p)) {
        sub.frames = gen·__·STM32F103_Subscription·frames(&p) != 0;
        if (sub.frames) trigger.running = 1;
    }
    if (gen·__·STM32F103_Subscription·settings_hasValue(&p)) {
        uint8_t on = gen·__·STM32F103_Subscription·settings(&p) != 0;
        if (on && !sub.settings) want |= W_STATE & ~W_SUB;
        sub.settings = on;
    }
    const uint32_t hz = sub.stream_hz;
    const uint8_t eight = sub.eight;
    if (gen·__·STM32F103_Subscription·stream_8_bit_hasValue(&p)) sub.eight = gen·__·STM32F103_Subscription·stream_8_bit(&p) != 0;
    if (gen·__·STM32F103_Subscription·stream_hz_hasValue(&p)) sub.stream_hz = gen·__·STM32F103_Subscription·stream_hz(&p);
    /* a running stream goes on unless this changes what it is made of: its positions count from its start. Who asks
       for it again is told its scale again */
    if (!streaming || sub.stream_hz != hz || sub.eight != eight) quiet();
    else if (gen·__·STM32F103_Subscription·stream_hz_hasValue(&p)) stream_scale_due = 1;
    want |= W_SUB;
}

static void on_calibration(gen·__·STM32F103_Calibration *p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)c; (void)a;
    if (frame_flying || cal_flying) { problem_due = gen·__·STM32F103_Problem_Code·Busy + 1; return; }
    quiet();                                            /* erasing the flash stalls the processor */
    turbo_forget();
    front_default_cal(gen·__·STM32F103_Calibration·front_end(p));
    if (p->uv_per_code_some) memcpy(cal.uv_per_code, p->uv_per_code, sizeof cal.uv_per_code);
    if (p->zero_delta_some) memcpy(cal.zero_delta, p->zero_delta, sizeof cal.zero_delta);
    front_apply();
    for (int i = 0; i < 2; i++) if (vertical[i].range >= front_ranges()) vertical[i].range = 0;
    apply_vertical();
    if (front_store()) done_due = 1; else problem_due = gen·__·STM32F103_Problem_Code·FlashFailed + 1;
    want |= W_INFO | W_CAL | W_VERTICAL1 | W_VERTICAL2;
}

static void on_get_state(gen·__·GetState *p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    want |= W_STATE;
}
static void on_force(gen·__·ForceTrigger *p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (!trigger.running) { trigger.running = 1; want |= W_TRIGGER; }
    if (capturing) acq_force();
    turbo_force = 1;                                    /* for turbo: its capture is yet to be taken */
}
static void on_restart(gen·__·Restart *p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    done_due = 1;
    restart_at = millis() + 50;
}

static void sent_frame(const gen·__·STM32F103_Frame *p, const gen·STM32F103Link·CaptureNumber *h, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    frame_flying = 0;
}
static void sent_samples(const gen·__·STM32F103_Samples *p, const gen·STM32F103Link·SampleIndex *h, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    samples_flying = 0;
    if (streaming) acq_stream_taken();
}
static void sent_logic(const gen·__·STM32F103_Logic *p, const gen·STM32F103Link·SampleIndex *h, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    samples_flying = 0;
    acq_logic_sent();
}
static void sent_info(const gen·__·STM32F103_Info *p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) { (void)p; (void)c; (void)a; info_flying = 0; }
static void sent_cal(const gen·__·STM32F103_Calibration *p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) { (void)p; (void)c; (void)a; cal_flying = 0; }
static void sent_done(const gen·__·Done *p, gen·STM32F103Link·Connection *c, gen·STM32F103Link·Actor0 *a) { (void)p; (void)c; (void)a; done_flying = 0; }

static void handlers(void) {
#define ON(name, f) gen·STM32F103Link·Actor0·Start·on_receive_d·##name##·add(f)
    ON(STM32F103_Horizontal, on_horizontal);
    ON(STM32F103_Vertical, on_vertical);
    ON(STM32F103_Trigger, on_trigger);
    ON(STM32F103_Generator, on_generator);
    ON(STM32F103_Subscription, on_subscription);
    ON(STM32F103_Calibration, on_calibration);
    ON(GetState, on_get_state);
    ON(ForceTrigger, on_force);
    ON(Restart, on_restart);
#undef ON
#define SENT(name, f) gen·STM32F103Link·Actor0·Start·on_serialize_d·##name##·add(f)
    SENT(STM32F103_Frame, sent_frame);
    SENT(STM32F103_Samples, sent_samples);
    SENT(STM32F103_Logic, sent_logic);
    SENT(STM32F103_Info, sent_info);
    SENT(STM32F103_Calibration, sent_cal);
    SENT(Done, sent_done);
#undef SENT
}

/* ---------------------------------------------------------------- what is sent */

static int send_info(void) {
    if (info_flying) return 0;
    info_pack.major = VERSION_MAJOR;
    info_pack.minor = VERSION_MINOR;
    info_pack.patch = VERSION_PATCH;
    for (int i = 0; i < 3; i++) info_pack.uid[i] = CHIP_UID[i];
    info_pack.uid_some = true;
    for (uint32_t i = 0; i < front_ranges(); i++) range_mv[i] = front_range_mv(i);
    info_pack.range_mv.values = range_mv;
    info_pack.range_mv.size = info_pack.range_mv.length = (int32_t)front_ranges();
    info_pack.range_mv_some = true;
    info_pack.max_rate_one_hz = ACQ_MAX_RATE_ONE;
    info_pack.max_rate_both_hz = ACQ_MAX_RATE_BOTH;
    info_pack.max_rate_logic_hz = ACQ_MAX_RATE_LOGIC;
    info_pack.max_length = ACQ_MAX_ONE;
    info_pack.turbo_rate_one_hz = ACQ_TURBO(ACQ_MAX_RATE_ONE);
    info_pack.turbo_rate_both_hz = ACQ_TURBO(ACQ_MAX_RATE_BOTH);
    info_pack.turbo_rate_logic_hz = ACQ_TURBO(ACQ_MAX_RATE_LOGIC);
    gen·__·STM32F103_Info·set_max_rate_mixed_hz(&info_pack, ACQ_MAX_RATE_MIXED);
    gen·__·STM32F103_Info·set_turbo_rate_mixed_hz(&info_pack, ACQ_TURBO(ACQ_MAX_RATE_MIXED));
    if (!gen·STM32F103Link·Actor0·Start·send_STM32F103_Info(&info_pack, conn)) return 0;
    info_flying = 1;
    return 1;
}

static int send_cal(void) {
    if (cal_flying) return 0;
    gen·__·STM32F103_Calibration·set_front_end(&cal_pack, cal.front_end != 0);
    memcpy(cal_pack.uv_per_code, cal.uv_per_code, sizeof cal.uv_per_code);
    memcpy(cal_pack.zero_delta, cal.zero_delta, sizeof cal.zero_delta);
    cal_pack.uv_per_code_some = cal_pack.zero_delta_some = true;
    if (!gen·STM32F103Link·Actor0·Start·send_STM32F103_Calibration(&cal_pack, conn)) return 0;
    cal_flying = 1;
    return 1;
}

/* ---------------------------------------------------------------- turbo */

/* A rate above what the converters do at 72 MHz: the capture is taken overclocked, while the host rests. */
static int turbo(void) {
    const uint32_t most = ACQ_MIXED(&horizontal) ? ACQ_MAX_RATE_MIXED
                        : ACQ_SINGLE(horizontal.mode) ? ACQ_MAX_RATE_ONE : horizontal.mode == ACQ_BOTH ? ACQ_MAX_RATE_BOTH : ACQ_MAX_RATE_LOGIC;
    return horizontal.rate_hz > most;
}

/* What is asked of the converters in cycles of the core: the same as at 72 MHz, the core only runs faster. */
static acq_horizontal_t turbo_horizontal(void) {
    acq_horizontal_t h = horizontal;
    h.rate_hz = (uint32_t)((uint64_t)horizontal.rate_hz * 9u / ACQ_TURBO_MUL);
    return h;
}

static float rate_made(void) {
    if (!turbo()) return acq_rate(&horizontal);
    const acq_horizontal_t h = turbo_horizontal();
    return acq_rate(&h) * (ACQ_TURBO_MUL / 9.f);
}

static int send_horizontal(void) {
    gen·__·STM32F103_Horizontal p = gen·__·STM32F103_Horizontal·from_u64(gen·__·STM32F103_Horizontal·DEFAULT);
    gen·__·STM32F103_Horizontal·set_mode(&p, (gen·__·STM32F103_Mode)horizontal.mode);
    gen·__·STM32F103_Horizontal·set_with_logic(&p, horizontal.mixed);
    gen·__·STM32F103_Horizontal·set_acquire(&p, (gen·__·BasicAcquire)(ACQ_MIXED(&horizontal) ? ACQ_SAMPLE : horizontal.acquire));
    uint32_t hz = (uint32_t)(rate_made() + 0.5f);
    gen·__·STM32F103_Horizontal·set_rate_hz(&p, hz ? hz : 1);
    const acq_horizontal_t h = turbo() ? turbo_horizontal() : horizontal;
    gen·__·STM32F103_Horizontal·set_length(&p, (uint16_t)acq_length(&h));       /* what a capture will have */
    gen·__·STM32F103_Horizontal·set_pretrigger_permille(&p, horizontal.pretrigger);
    return gen·STM32F103Link·Actor0·Start·send_STM32F103_Horizontal(p, conn);
}

static int send_vertical(int ch) {
    gen·__·STM32F103_Vertical p = gen·__·STM32F103_Vertical·from_u64(gen·__·STM32F103_Vertical·DEFAULT);
    gen·__·STM32F103_Vertical·set_channel(&p, (gen·__·TwoChannels)ch);
    gen·__·STM32F103_Vertical·set_input_range(&p, vertical[ch].range);
    gen·__·STM32F103_Vertical·set_offset(&p, vertical[ch].offset);
    return gen·STM32F103Link·Actor0·Start·send_STM32F103_Vertical(p, conn);
}

static int send_trigger(void) {
    gen·__·STM32F103_Trigger p = gen·__·STM32F103_Trigger·from_u64(gen·__·STM32F103_Trigger·DEFAULT);
    gen·__·STM32F103_Trigger·set_mode(&p, (gen·__·BasicTriggerMode)trigger.mode);
    gen·__·STM32F103_Trigger·set_source(&p, (gen·__·STM32F103_TriggerSource)trigger.source);
    gen·__·STM32F103_Trigger·set_edge(&p, (gen·__·Edge)trigger.falling);
    gen·__·STM32F103_Trigger·set_level(&p, trigger.level);
    gen·__·STM32F103_Trigger·set_hysteresis(&p, trigger.hysteresis);
    gen·__·STM32F103_Trigger·set_logic_bit(&p, trigger.logic_bit);
    gen·__·STM32F103_Trigger·set_running(&p, trigger.running);
    return gen·STM32F103Link·Actor0·Start·send_STM32F103_Trigger(p, conn);
}

static int send_square(void) {
    gen·__·STM32F103_Generator p = gen·__·STM32F103_Generator·from_u64(gen·__·STM32F103_Generator·DEFAULT);
    gen·__·STM32F103_Generator·set_on(&p, square.on);
    gen·__·STM32F103_Generator·set_frequency_hz(&p, square.hz ? square.hz : 1);
    gen·__·STM32F103_Generator·set_duty_permille(&p, square.duty);
    return gen·STM32F103Link·Actor0·Start·send_STM32F103_Generator(p, sqgen_actual_mhz(), conn);
}

static int send_sub(void) {
    gen·__·STM32F103_Subscription p = gen·__·STM32F103_Subscription·from_u64(gen·__·STM32F103_Subscription·DEFAULT);
    gen·__·STM32F103_Subscription·set_frames(&p, sub.frames);
    gen·__·STM32F103_Subscription·set_stream_hz(&p, sub.stream_hz);
    gen·__·STM32F103_Subscription·set_stream_8_bit(&p, sub.eight);
    gen·__·STM32F103_Subscription·set_settings(&p, sub.settings);
    return gen·STM32F103Link·Actor0·Start·send_STM32F103_Subscription(p, conn);
}

/* One group after another as the queue takes them; Done and Problem after the state they speak of. */
static void send_reports(void) {
#define GROUP(bit, call) if ((want & (bit)) && (call)) want &= ~(uint32_t)(bit);
    GROUP(W_INFO, send_info())
    GROUP(W_CAL, send_cal())
    GROUP(W_HORIZONTAL, send_horizontal())
    GROUP(W_VERTICAL1, send_vertical(0))
    GROUP(W_VERTICAL2, send_vertical(1))
    GROUP(W_TRIGGER, send_trigger())
    GROUP(W_GENERATOR, send_square())
    GROUP(W_SUB, send_sub())
#undef GROUP
    if (want) return;
    if (done_due && !done_flying && gen·STM32F103Link·Actor0·Start·send_Done(&done_pack, conn)) { done_due = 0; done_flying = 1; }
    if (problem_due) {
        gen·__·STM32F103_Problem p = gen·__·STM32F103_Problem·new((gen·__·STM32F103_Problem_Code)(problem_due - 1));
        if (gen·STM32F103Link·Actor0·Start·send_STM32F103_Problem(p, conn)) problem_due = 0;
    }
}

static void list16(adhoc·collections·UShortList *l, bool *some, const uint16_t *values, uint32_t n) {
    l->values = (uint16_t *)(uintptr_t)values;          /* read in place: no copy */
    l->size = l->length = (int32_t)n;
    *some = values != 0;
}
static void list8(adhoc·collections·UByteList *l, bool *some, const uint8_t *values, uint32_t n) {
    l->values = (uint8_t *)(uintptr_t)values;
    l->size = l->length = (int32_t)n;
    *some = values != 0;
}

static void send_frame(const acq_frame_t *, float);

static void run_frames(void) {
    if (!sub.frames || !trigger.running) return;
    if (capturing && acq_live()) {                      /* a slow time base: looked at while the one before is sent */
        acq_frame_t f;
        const int got = acq_live_poll(&f, !frame_flying);
        if (got < 0) capturing = 0;
        else if (got) send_frame(&f, acq_rate(&horizontal));
        return;
    }
    if (frame_flying || samples_flying) return;         /* a stream's pack lies in the memory */
    if (turbo()) {
        if (turbo_ready) { turbo_ready = 0; send_frame(&turbo_frame, rate_made()); }
        else turbo_armed = 1;                           /* taken once the host rests */
        return;
    }
    if (!capturing) {
        acq_start(&horizontal, &trigger);
        capturing = 1;
        return;
    }
    acq_frame_t f;
    if (!acq_poll(&f)) return;
    capturing = 0;
    send_frame(&f, acq_rate(&horizontal));
}

static void send_frame(const acq_frame_t *f, float rate) {
    capture_number = sequence++;
    gen·__·STM32F103_Frame·set__mode(&frame_pack, (gen·__·STM32F103_Mode)horizontal.mode);
    gen·__·STM32F103_Frame·set__rate_hz(&frame_pack, rate);
    gen·__·STM32F103_Frame·set__trigger_index(&frame_pack, (uint16_t)f->trigger_index);
    gen·__·STM32F103_Frame·set__triggered(&frame_pack, f->triggered);
    gen·__·STM32F103_Frame·set__acquire(&frame_pack, (gen·__·BasicAcquire)(f->peak ? ACQ_PEAK : ACQ_MIXED(&horizontal) || horizontal.acquire == ACQ_PEAK ? ACQ_SAMPLE : horizontal.acquire));
    gen·__·STM32F103_Frame·set__range1(&frame_pack, vertical[0].range);
    gen·__·STM32F103_Frame·set__range2(&frame_pack, vertical[1].range);
    gen·__·STM32F103_Frame·set__offset1(&frame_pack, vertical[0].offset);
    gen·__·STM32F103_Frame·set__offset2(&frame_pack, vertical[1].offset);
    list16(&frame_pack.ch1, &frame_pack.ch1_some, f->ch1, f->values);
    list16(&frame_pack.ch2, &frame_pack.ch2_some, f->ch2, f->values);
    list8(&frame_pack.logic, &frame_pack.logic_some, f->logic, f->values);
    if (!gen·STM32F103Link·Actor0·Start·send_STM32F103_Frame(&frame_pack, capture_number, conn)) return;     /* dropped: the next one is taken */
    frame_flying = 1;
    if (trigger.mode == TRIG_SINGLE) { trigger.running = 0; want |= W_TRIGGER; }
}

static void send_lost(uint32_t count, uint32_t first) {
    gen·__·LostSamples p = gen·__·LostSamples·from_u64(gen·__·LostSamples·DEFAULT);
    gen·__·LostSamples·set_count(&p, count);
    gen·STM32F103Link·Actor0·Start·send_LostSamples(p, first, conn);
}

/* The logic inputs alone go coded: what toggles and when, or the instants as they are. */
static void send_logic(void) {
    const logic_record_t *r = acq_logic_record();
    if (!r) return;
    if (r->lost) send_lost(r->lost, r->first_index - r->lost);
    gen·__·STM32F103_Logic·set_code(&logic_pack, (gen·__·LogicCode)r->code);
    logic_pack.instants = r->instants;
    logic_pack.lines = r->first;
    logic_pack.edges = r->edges;
    gen·__·STM32F103_Logic·set_order(&logic_pack, r->order);
    list8(&logic_pack.data, &logic_pack.data_some, r->data, r->bytes);
    if (gen·STM32F103Link·Actor0·Start·send_STM32F103_Logic(&logic_pack, r->first_index, conn)) samples_flying = 1;
    else acq_logic_sent();                              /* the queue is full: these are lost */
}

/* A stream the cable cannot carry is neither held back nor stopped: the converters work at the rate asked for, what
   the cable takes is sent, the rest is counted in Lost. */
#define STREAM_LEAST 384u                              /* bytes of samples worth a pack of their own */

static void run_stream(void) {
    const int logic_alone = horizontal.mode == ACQ_LOGIC;
    if (streaming) {
        acq_watch();
        if (logic_alone) acq_logic_run();                 /* also while the pack before is on the cable */
    }
    if (frame_flying || samples_flying) return;
    if (!streaming) {
        turbo_forget();                                 /* the stream takes the memory */
        acq_stream_start(horizontal.mode, horizontal.acquire, sub.stream_hz, sub.eight, ACQ_MIXED(&horizontal));
        streaming = 1;
        stream_scale_due = 1;
    }
    if (stream_scale_due) {
        gen·__·STM32F103_StreamScale p = gen·__·STM32F103_StreamScale·from_u64(gen·__·STM32F103_StreamScale·DEFAULT);
        gen·__·STM32F103_StreamScale·set_mode(&p, (gen·__·STM32F103_Mode)horizontal.mode);
        gen·__·STM32F103_StreamScale·set_rate_hz(&p, acq_stream_rate());
        gen·__·STM32F103_StreamScale·set_range1(&p, vertical[0].range);
        gen·__·STM32F103_StreamScale·set_range2(&p, vertical[1].range);
        gen·__·STM32F103_StreamScale·set_offset1(&p, vertical[0].offset);
        gen·__·STM32F103_StreamScale·set_offset2(&p, vertical[1].offset);
        if (!gen·STM32F103Link·Actor0·Start·send_STM32F103_StreamScale(p, conn)) return;
        stream_scale_due = 0;
    }
    if (logic_alone) { send_logic(); return; }
    const uint16_t *values;
    const uint8_t *bytes;
    uint32_t logic, lost;
    /* The stretch is sent from the ring of the converters, which come round to it: it is taken only when what it makes on
       the cable has room in the USB ring at once. Written as the host reads, the rest of it would be written after a host
       that stayed away - from samples the converters have since written over. The header of the pack and a pack before it
       take some 32 bytes. */
    const uint32_t free = usb_tx_free(), room = free > 32 ? free - 32 : 0;
    if (room < STREAM_LEAST) return;
    const uint32_t n = acq_stream_next(&values, &bytes, room, &logic, &lost);
    if (lost) send_lost(lost, acq_stream_index() - lost);
    if (n) {
        list16(&samples_pack.codes, &samples_pack.codes_some, values, n);
        list8(&samples_pack.high, &samples_pack.high_some, bytes, logic ? logic : n);
        if (gen·STM32F103Link·Actor0·Start·send_STM32F103_Samples(&samples_pack, acq_stream_index(), conn)) {
            samples_flying = 1;
        } else acq_stream_taken();                      /* the queue is full: these are lost */
    }
}

/* At 128 MHz the converters' gain is off: against the readings at 72 MHz they give v64 = ( v + 30.8 ) / 1.0159, so
   high at the bottom of the range, low at the top. Measured on a bench board on DC at 0.3, 1, 2 and 3 V, the two
   converters within 2 codes of each other, the line holds to 6 codes; the calibration's clock changes nothing.
   What they give is turned back, the trigger level is turned the other way. Codes in sixteenths. */
#define TURBO_GAIN 66575u                               /* 1.0159 * 65536 */
#define TURBO_ZERO 493u                                 /* 30.8 codes */
static void turbo_correct(const uint16_t *values, uint32_t n) {
    uint16_t *v = (uint16_t *)(uintptr_t)values;
    const uint32_t turn = cal.front_end ? 65520u : 0;  /* an inverting front end: the codes are turned back already */
    for (uint32_t i = 0; i < n; i++) {
        uint32_t raw = turn ? turn - v[i] : v[i];
        raw += raw * (TURBO_GAIN - 65536u) >> 16;                   /* the same as raw * TURBO_GAIN >> 16, in 32 bits */
        raw = raw <= TURBO_ZERO ? 0 : raw - TURBO_ZERO > 65520u ? 65520u : raw - TURBO_ZERO;
        v[i] = (uint16_t)(turn ? turn - raw : raw);
    }
}

/* The core at 128 MHz for one capture. The USB cannot work at that clock: it is done only while the host rests and
   asks nothing, for wait_ms of which the trigger is waited for. Everything is counted in cycles of the core, so the
   capture runs as it is. */
static void turbo_capture(uint32_t wait_ms) {
    turbo_armed = 0;
    const acq_horizontal_t h = turbo_horizontal();
    acq_trigger_t t = trigger;
    const uint32_t level = cal.front_end ? 4095u - t.level : t.level;
    uint32_t raw = ((level + 31u) * (uint32_t)(0x100000000ull / TURBO_GAIN) + 0x8000u) >> 16;
    if (raw > 4095u) raw = 4095u;
    t.level = (uint16_t)(cal.front_end ? 4095u - raw : raw);

    NVIC_ICER(0) = 1u << 20;                            /* USB_LP: nothing of it is to be taken for an event */
    clock_pll(ACQ_TURBO_MUL);
    sqgen_set(square.on, square.hz > 1 ? (uint32_t)((uint64_t)square.hz * 9u / ACQ_TURBO_MUL) : 1, square.duty);
    acq_start(&h, &t);
    if (turbo_force) acq_force();
    turbo_force = 0;
    const uint32_t from = DWT_CYCCNT;
    acq_frame_t f;
    int got;
    const uint32_t patience = wait_ms * 8000u * ACQ_TURBO_MUL;
    while (!(got = acq_poll(&f)) && DWT_CYCCNT - from < patience) { }
    if (!got && t.mode == TRIG_AUTO) {                 /* Auto shows a picture without the trigger: now, not later */
        acq_force();
        while (!(got = acq_poll(&f)) && DWT_CYCCNT - from < patience + 4u * 8000u * ACQ_TURBO_MUL) { }
    }
    if (!got) acq_stop();
    clock_pll(9);
    sqgen_set(square.on, square.hz, square.duty);
    NVIC_ISER(0) = 1u << 20;

    if (!got) return;
    if (f.ch1) turbo_correct(f.ch1, f.values);
    if (f.ch2) turbo_correct(f.ch2, f.values);
    turbo_frame = f;
    turbo_ready = 1;
}

/* ---------------------------------------------------------------- */

int main(void) {
    SYST_RVR = CPU_HZ / 1000u - 1u;
    SYST_CVR = 0;
    SCB_SHPR3_SYSTICK = 0x20;
    SYST_CSR = 7u;
    irq_on();
    heap_init(heap_mem, sizeof heap_mem);
    RCC_APB2ENR |= (1u << 0) | (1u << 2) | (1u << 3) | (1u << 4);       /* AFIO, GPIOA, GPIOB, GPIOC */
    AFIO_MAPR = 2u << 24;                               /* SWD stays, JTAG's pins PB3 PB4 PA15 are free */
    pin_mode(GPIOC, 13, PIN_OUT);                       /* the LED: lit while a console is there */
    GPIO_BSRR(GPIOC) = 1u << 13;
    acq_init();
    front_init();
    apply_vertical();
    sqgen_set(square.on, square.hz, square.duty);
    handlers();
    gen·__·STM32F103_Frame·init(&frame_pack);
    gen·__·STM32F103_Samples·init(&samples_pack);
    gen·__·STM32F103_Logic·init(&logic_pack);
    usb_init();

    for (;;) {
        const uint32_t now = usb_session();             /* read before usb_open(): an opening between is seen next time */
        const int open = usb_open();
        if (conn && (!open || now != session)) close_session();
        /* Input the parser refused: the session is over, nothing more goes. Only the host begins another one - a plain
           stream cannot carry a second greeting. */
        if (conn && broken) { close_session(); usb_tx_drop(session); }
        const uint32_t rest = usb_rest();
        if (rest && turbo_armed) { turbo_capture(rest); if (!turbo_unproven) turbo_held = 0; turbo_unproven = 1; turbo_taken = usb_taken(); }
        /* Should the overclock have stopped the host's reading ( errors in it halt the pipe until the device is
           new to it ): a second of packets left waiting, over any number of rests. */
        if (turbo_unproven && conn) {
            if (usb_taken() != turbo_taken) turbo_unproven = 0;
            else if (usb_pending() && millis() != turbo_tick) {
                turbo_tick = millis();
                if (++turbo_held == 1000) { turbo_unproven = 0; usb_init(); }
            }
        }
        if (open && !conn && now != session) {
            session = now;
            open_session();
        }
        GPIO_BSRR(GPIOC) = conn ? 1u << (13 + 16) : 1u << 13;
        const uint8_t *rx;
        const uint32_t got = usb_read(session, &rx);
        if (got) {
            if (conn && !broken && !adhoc·BytesDst·on_bytes(sink, (uint8_t *)(uintptr_t)rx, got)) broken = 1;
            usb_read_done();
        }
        /* a restart asked by the program, or one into the boot loader for a new firmware */
        if (usb_wants_boot() && !restart_at) restart_at = millis() + 50;   /* time for the answer to go */
        if (restart_at && (int32_t)(millis() - restart_at) >= 0) {
            irq_off();
            if (usb_wants_boot()) BOOT_WORD = BOOT_STAY;
            SCB_AIRCR = 0x05FA0004u;
            for (;;) { }
        }
        if (!conn || broken) continue;
        send_reports();
        if (sub.stream_hz) run_stream(); else run_frames();
        if (pulse_ms && millis() - sent_ms >= pulse_ms) { sent_ms = millis(); conn->transmitter.pulse = true; }
        pump_tx();
        note_heap();
    }
}
