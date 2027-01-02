/* The connection with a console, the settings both sides change, and the loop that moves captures and the stream from
   the converters to the screen and to the console. */
#include <string.h>
#include "app.h"
#include "acq.h"
#include "front.h"
#include "keys.h"
#include "link.h"
#include "panel.h"
#include "samples.h"
#include "ui.h"
#include "gen/DSO150Link/Connection.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"

#define VERSION_MAJOR 0
#define VERSION_MINOR 2
#define VERSION_PATCH 0

#define STAT_MS  500u                /* the live figures change twice a second at most */

/* The first byte of a session is the id of the link ( ViewerPort of common/protocol/AdHocScope.cs ), said once: the
   bytes are a plain stream, whatever follows it is packs. It waits: the host asks for the session ( the port opened,
   a break ended ), and only then does it discard what its port holds - a byte sent at once would go with it. */
#define LEAD_USB_MS   50u
#define LEAD_UART_MS 100u

static struct { uint8_t frames, settings, eight; uint32_t stream_hz; } sub;

enum { W_INFO = 1, W_CAL = 2, W_HORIZONTAL = 4, W_VERTICAL = 8, W_TRIGGER = 16, W_GENERATOR = 32, W_SUB = 64,
       W_ALL = 127 };
static uint32_t want;
static uint8_t done_due, problem_due;                   /* problem_due: code + 1 */
static uint32_t uid_words[3], restart_at, sequence;

/* What runs. */
static uint8_t capturing, streaming, scale_due, force_due, ui_due, held;
static uint8_t frame_flying, samples_flying, info_flying, cal_flying, done_flying;    /* samples: a bit a stage */
static uint8_t stage;                                   /* the stage of the stream to be filled next */
static uint8_t screen_off, screen_kept;                 /* a console is at work; a key brought the screen back */
static uint8_t speed_told;                              /* the Done that answers LineSpeed: 1 queued, 2 serialized */
static uint32_t speed_due;                              /* the UART speed to change to after it */
static uint32_t started_ms, frame_ms, coupling_ms, page_ms;
static uint32_t lost_due, lost_at;                      /* a gap of the stream the console is not told of yet */
static acq_horizontal_t run_h;                          /* what the running capture was started with */
static float run_rate;
static uint8_t run_logic;                               /* what runs is the logic line */
static acq_frame_t shown;                               /* the capture on the screen, while held */

/* The packs the queue reads in place: each one is not touched while its flag is set. */
static gen·__·DSO150_Frame frame_pack;
static gen·__·DSO150_Samples samples_pack[2];
static gen·__·DSO150_Info info_pack;
static gen·__·DSO150_Calibration cal_pack;
static gen·__·Done done_pack;
static float uv_table[FRONT_RANGES];

/* ---------------------------------------------------------------- the connection */

static gen·DSO150Link·Connection *conn;
static int conn_link;
static uint32_t conn_session, pulse_ms, sent_ms;
static uint8_t broken;                                  /* the stream cannot go on: the session ends */
static uint8_t lead;                                    /* the id of the link is due */
static uint32_t lead_at;                                /* nothing goes before this: then the id does */
static adhoc·BytesDst sink;
static adhoc·BytesSrc source;
/* The parser and the serializer of the plain stream of both links. Both are made anew for every session. */
static gen·DSO150Link·Receiver rx_host;
static adhoc·connection·receiver·Receiver rx_stream;
static adhoc·connection·transmitter·Transmitter tx_stream;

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

static void open_session(int link) {
    conn = gen·DSO150Link·Connection·new(3U);                  /* [SendQueue(8)] */
    conn_link = link;
    adhoc·Connection·External before = gen·DSO150Link·Connection·set_ext_connection(conn, (adhoc·Connection·External){&ext_vtbl, &conn_session});
    adhoc·Connection·External·release(&before);
    adhoc·connection·receiver·Receiver·init(&rx_stream, gen·DSO150Link·Receiver·init_host(&rx_host, conn),
                                            gen·DSO150Link·Receiver·ID_BYTES, NULL);
    adhoc·connection·transmitter·Transmitter·init(&tx_stream, gen·DSO150Link·Connection·as_txhost(conn));
    sink = gen·DSO150Link·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&rx_stream));
    source = gen·DSO150Link·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx_stream));
    link_drop();                                        /* nothing of the session before follows the id */
    broken = 0;
    lead = 1;
    lead_at = millis() + (link == LINK_UART ? LEAD_UART_MS : LEAD_USB_MS);
    sent_ms = millis();
    want = 0;
    done_due = problem_due = 0;
    gen·DSO150Link·Connection·on_open(conn);
}

static void stop_running(void) {
    acq_stop();
    capturing = 0;
    streaming = 0;
}

/* Where the logic line turns: up at the threshold, down a trigger hysteresis below it. */
static uint32_t line_down(uint32_t up) { return up > panel.hysteresis ? up - panel.hysteresis : 0; }
static void stream_levels(void) {
    const uint32_t up = panel_threshold();
    acq_stream_levels(up, line_down(up));
}

/* The inputs or the threshold changed: what runs goes on where it can. */
static void input_changed(void) {
    const uint8_t logic = panel.inputs == INPUTS_LOGIC;
    if (streaming) {
        if (logic != run_logic) stop_running();
        else if (logic) stream_levels();
    } else if (capturing && (logic || run_logic)) stop_running();
}

static void close_session(void) {
    stop_running();
    memset(&sub, 0, sizeof sub);                        /* the next console subscribes anew */
    gen·DSO150Link·Connection *c = conn;
    conn = NULL;
    gen·DSO150Link·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink);                         /* lets rx_host and its reference of the connection go */
    adhoc·BytesSrc·drop(&source);
    link_drop();                                        /* nothing more of this session is sent */
    adhoc·Connection·External before = gen·DSO150Link·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·DSO150Link·Connection·release(c);
    frame_flying = samples_flying = info_flying = cal_flying = done_flying = 0;
    speed_due = 0;
    speed_told = 0;
    want = 0;
    done_due = problem_due = 0;
    ui_due = 1;
}

/* Bytes of the transmitter to the line. */
static void pump_tx(void) {
    if (lead && (int32_t)(millis() - lead_at) <= 0) return;         /* nothing goes before the id of the link */
    for (int i = 0; i < 64; i++) {                      /* a bounded part of the pass: the loop has other work */
        uint32_t size, n = 0;
        ptrdiff_t got = 0;
        uint8_t *p = link_room(&size);
        if (!p) return;
        if (lead) {
            p[n++] = gen·DSO150Link·Connection·MUX_ID;
            lead = 0;
        }
        while (n < size) {
            got = adhoc·BytesSrc·read(source, p + n, size - n);
            if (got <= 0) break;                        /* 0: the room left is too small; -1: nothing to send */
            n += (uint32_t)got;
        }
        link_send(n);
        if (got < 0 && speed_told == 2) {               /* the answer is in the line, to its last byte */
            link_speed(speed_due);
            speed_due = 0;
            speed_told = 0;
        }
        if (!n) return;
        sent_ms = millis();
    }
}

/* ---------------------------------------------------------------- settings */

static void changed(uint32_t group) { if (sub.settings) want |= group; }

static uint16_t level_code(void) { return (uint16_t)panel_code(panel.level_uv); }

static void apply_signal(void) { testsig_set(panel.gen_on, panel.gen_hz, panel.gen_duty, panel.gen_low); }

/* Instants a pixel of the screen, 16.16. */
static uint32_t spp_of(float rate) {
    const float spp = rate * (float)TDIV_US[panel.tdiv] / 20e6f * 65536.f;
    return spp < 1.f ? 1u : spp > 4e9f ? 4000000000u : (uint32_t)spp;
}

static void draw(const acq_frame_t *f, float rate) {
    ui_trace(f, spp_of(rate), (int32_t)(PLOT_W * panel.h.pretrigger / 1000u), panel_zero(panel.range), panel_uv(panel.range));
}

static uint32_t apply(uint32_t what) {
    if (what & CH_STOP_STREAM) {
        sub.stream_hz = 0;
        stop_running();
        changed(W_SUB);
        ui_due = 1;
    }
    if (what & CH_RANGE) {
        front_range(panel.range);
        held = 0;
        stop_running();
        changed(W_VERTICAL | W_TRIGGER);
    }
    if (what & CH_ACQ) stop_running();
    if (what & CH_INPUT) { input_changed(); changed(W_VERTICAL); }
    if (what & CH_TRIG) changed(W_TRIGGER);
    /* volts of a code and the code of 0 V are others: so are the codes the threshold and the level are told in */
    if (what & CH_CAL) changed(W_INFO | W_CAL | W_VERTICAL | W_TRIGGER);
    if (what & CH_HORIZ) changed(W_HORIZONTAL);
    if (what & CH_GEN) { apply_signal(); changed(W_GENERATOR); }
    if (what & CH_SCREEN) ui_due = 2;
    return what;
}

/* A key of the panel, pressed by hand or by a console. */
static void press(uint8_t key) {
    const uint8_t page = panel.page;
    apply(panel_key(key));
    if (page != PAGE_SCOPE && panel.page == PAGE_SCOPE) { front_range(panel.range); held = 0; }
}

/* ---------------------------------------------------------------- what the console says */

static void on_horizontal(gen·__·DSO150_Horizontal p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)c; (void)a;
    const uint8_t acquire = panel.h.acquire;
    if (gen·__·DSO150_Horizontal·acquire_hasValue(&p)) panel.h.acquire = (uint8_t)gen·__·DSO150_Horizontal·acquire(&p);
    if (gen·__·DSO150_Horizontal·pretrigger_permille_hasValue(&p)) panel.h.pretrigger = gen·__·DSO150_Horizontal·pretrigger_permille(&p);
    if (gen·__·DSO150_Horizontal·length_hasValue(&p)) panel.h.length = gen·__·DSO150_Horizontal·length(&p);
    if (gen·__·DSO150_Horizontal·rate_hz_hasValue(&p)) {
        panel.h.rate_hz = gen·__·DSO150_Horizontal·rate_hz(&p);
        panel_fit_rate();
    }
    if (panel.h.acquire > ACQ_PEAK) panel.h.acquire = ACQ_SAMPLE;
    if (panel.h.pretrigger > 1000) panel.h.pretrigger = 1000;
    if (panel.h.length < ACQ_MIN_LENGTH) panel.h.length = ACQ_MIN_LENGTH;
    if (panel.h.length > ACQ_MAX_LENGTH) panel.h.length = ACQ_MAX_LENGTH;
    held = 0;
    if (!streaming || panel.h.acquire != acquire) stop_running();     /* of all this a stream takes the acquisition */
    want |= W_HORIZONTAL;
    ui_due = 2;
}

static void on_vertical(gen·__·DSO150_Vertical p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)c; (void)a;
    if (gen·__·DSO150_Vertical·input_range_hasValue(&p)) {
        const uint32_t r = gen·__·DSO150_Vertical·input_range(&p);
        panel.range = (uint8_t)(r < FRONT_RANGES ? r : FRONT_RANGES - 1u);
        panel_fit_range();
        apply(CH_RANGE | CH_SCREEN);
    }
    if (gen·__·DSO150_Vertical·inputs_hasValue(&p)) {
        const uint32_t i = (uint32_t)gen·__·DSO150_Vertical·inputs(&p);
        panel.inputs = (uint8_t)(i <= INPUTS_LOGIC ? i : INPUTS_ANALOG);
    }
    if (gen·__·DSO150_Vertical·threshold_hasValue(&p))            /* after the range: it is a code of it */
        panel.threshold_uv = (int32_t)((float)((int32_t)gen·__·DSO150_Vertical·threshold(&p) - (int32_t)panel_zero(panel.range)) * panel_uv(panel.range));
    if (gen·__·DSO150_Vertical·inputs_hasValue(&p) || gen·__·DSO150_Vertical·threshold_hasValue(&p)) {
        input_changed();
        ui_due = 2;
    }
    want |= W_VERTICAL;
}

static void on_trigger(gen·__·DSO150_Trigger p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)c; (void)a;
    if (gen·__·DSO150_Trigger·mode_hasValue(&p)) panel.mode = (uint8_t)gen·__·DSO150_Trigger·mode(&p);
    if (gen·__·DSO150_Trigger·edge_hasValue(&p)) panel.edge = (uint8_t)gen·__·DSO150_Trigger·edge(&p);
    if (gen·__·DSO150_Trigger·level_hasValue(&p))
        panel.level_uv = (int32_t)((float)((int32_t)gen·__·DSO150_Trigger·level(&p) - (int32_t)panel_zero(panel.range)) * panel_uv(panel.range));
    if (gen·__·DSO150_Trigger·hysteresis_hasValue(&p)) panel.hysteresis = gen·__·DSO150_Trigger·hysteresis(&p);
    if (panel.mode > TRIG_SINGLE) panel.mode = TRIG_AUTO;
    if (panel.edge > EDGE_BOTH) panel.edge = EDGE_RISING;
    if (gen·__·DSO150_Trigger·running_hasValue(&p)) panel.running = gen·__·DSO150_Trigger·running(&p) != 0;
    else if (gen·__·DSO150_Trigger·mode_hasValue(&p)) panel.running = 1;      /* a new mode arms again */
    if (!streaming) stop_running();                     /* a stream has no trigger */
    else if (run_logic) stream_levels();                /* the hysteresis is the line's too */
    want |= W_TRIGGER;
    ui_due = 2;
}

static void on_generator(gen·__·DSO150_Generator p, const gen·DSO150Link·ActualFrequency *h, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    if (gen·__·DSO150_Generator·on_hasValue(&p)) panel.gen_on = gen·__·DSO150_Generator·on(&p) != 0;
    if (gen·__·DSO150_Generator·low_amplitude_hasValue(&p)) panel.gen_low = TESTSIG_LOW_MV && gen·__·DSO150_Generator·low_amplitude(&p);
    if (gen·__·DSO150_Generator·frequency_hz_hasValue(&p)) panel.gen_hz = gen·__·DSO150_Generator·frequency_hz(&p);
    if (gen·__·DSO150_Generator·duty_permille_hasValue(&p)) panel.gen_duty = gen·__·DSO150_Generator·duty_permille(&p);
    apply_signal();
    want |= W_GENERATOR;
    ui_due = 2;
}

static void on_subscription(gen·__·DSO150_Subscription p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)c; (void)a;
    const uint32_t hz = sub.stream_hz;
    const uint8_t eight = sub.eight;
    if (gen·__·DSO150_Subscription·frames_hasValue(&p)) sub.frames = gen·__·DSO150_Subscription·frames(&p) != 0;
    if (gen·__·DSO150_Subscription·settings_hasValue(&p)) {
        const uint8_t on = gen·__·DSO150_Subscription·settings(&p) != 0;
        if (on && !sub.settings) want |= W_ALL & ~(W_INFO | W_CAL | W_SUB);
        sub.settings = on;
    }
    if (gen·__·DSO150_Subscription·stream_8_bit_hasValue(&p)) sub.eight = gen·__·DSO150_Subscription·stream_8_bit(&p) != 0;
    if (gen·__·DSO150_Subscription·stream_hz_hasValue(&p)) sub.stream_hz = gen·__·DSO150_Subscription·stream_hz(&p);
    /* a stream that runs as before goes on: what else changed does not touch it */
    if (!streaming || sub.stream_hz != hz || sub.eight != eight) stop_running();
    else if (gen·__·DSO150_Subscription·stream_hz_hasValue(&p)) scale_due = 1;      /* who asks for the stream is told its scale */
    want |= W_SUB;
    ui_due = 1;
}

static void on_calibration(gen·__·DSO150_Calibration *p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)c; (void)a;
    if (frame_flying || cal_flying) { problem_due = gen·__·DSO150_Problem_Code·Busy + 1; return; }
    if (!(p->gain > 0.5f && p->gain < 2.f)) {           /* nothing of it is taken: the console sees what is kept */
        problem_due = gen·__·DSO150_Problem_Code·Rejected + 1;
        want |= W_CAL;
        return;
    }
    stop_running();                                     /* erasing the flash stalls the processor */
    if (p->zero_dc_some) memcpy(settings.zero_dc, p->zero_dc, sizeof settings.zero_dc);
    if (p->zero_ac_some) memcpy(settings.zero_ac, p->zero_ac, sizeof settings.zero_ac);
    settings.gain = p->gain;
    if (settings_store()) done_due = 1;
    else problem_due = gen·__·DSO150_Problem_Code·FlashFailed + 1;
    want |= W_INFO | W_CAL;
    held = 0;
    ui_due = 2;
}

static void on_get_state(gen·__·GetState *p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    want |= W_ALL;
}
static void on_force(gen·__·ForceTrigger *p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (!panel.running) { panel.running = 1; changed(W_TRIGGER); ui_due = 1; }
    if (capturing) acq_force();
    else force_due = 1;
}
static void on_line_speed(gen·__·DSO150_LineSpeed p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)c; (void)a;
    speed_due = gen·__·DSO150_LineSpeed·baud(&p);
    done_due = 1;
}
static void on_press_key(gen·__·DSO150_PressKey p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)c; (void)a;
    const uint32_t k = (uint32_t)gen·__·DSO150_PressKey·key(&p);
    screen_kept = 1;                                    /* what the key does is to be seen */
    if (k <= (uint32_t)gen·__·DSO150_Key·Knob)
        press((uint8_t)(KEY_VDIV + k + (gen·__·DSO150_PressKey·press(&p) == gen·__·Press·Long ? KEY_VDIV_LONG - KEY_VDIV : 0)));
    else                                                /* panel_key() turns a reversed encoder back: not one of these */
        press((k == (uint32_t)gen·__·DSO150_Key·TurnRight) != (settings.encoder_reversed != 0) ? KEY_TURN_UP : KEY_TURN_DOWN);
}
static void on_restart(gen·__·Restart *p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    done_due = 1;
    restart_at = millis() + 50u;
}

static void sent_frame(const gen·__·DSO150_Frame *p, const gen·DSO150Link·CaptureNumber *h, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    frame_flying = 0;
}
static void sent_samples(const gen·__·DSO150_Samples *p, const gen·DSO150Link·SampleIndex *h, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    samples_flying &= (uint8_t)(p == &samples_pack[0] ? ~1u : ~2u);
}
static void sent_info(const gen·__·DSO150_Info *p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) { (void)p; (void)c; (void)a; info_flying = 0; }
static void sent_cal(const gen·__·DSO150_Calibration *p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) { (void)p; (void)c; (void)a; cal_flying = 0; }
static void sent_done(const gen·__·Done *p, gen·DSO150Link·Connection *c, gen·DSO150Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    done_flying = 0;
    if (speed_told) speed_told = 2;                     /* the line changes when nothing more is left of it */
}

static void handlers(void) {
#define ON(name, f) gen·DSO150Link·Actor0·Start·on_receive_d·##name##·add(f)
    ON(DSO150_Horizontal, on_horizontal);
    ON(DSO150_Vertical, on_vertical);
    ON(DSO150_Trigger, on_trigger);
    ON(DSO150_Generator, on_generator);
    ON(DSO150_Subscription, on_subscription);
    ON(DSO150_Calibration, on_calibration);
    ON(GetState, on_get_state);
    ON(ForceTrigger, on_force);
    ON(Restart, on_restart);
    ON(DSO150_PressKey, on_press_key);
    ON(DSO150_LineSpeed, on_line_speed);
#undef ON
#define SENT(name, f) gen·DSO150Link·Actor0·Start·on_serialize_d·##name##·add(f)
    SENT(DSO150_Frame, sent_frame);
    SENT(DSO150_Samples, sent_samples);
    SENT(DSO150_Info, sent_info);
    SENT(DSO150_Calibration, sent_cal);
    SENT(Done, sent_done);
#undef SENT
}

/* ---------------------------------------------------------------- what is sent */

static int send_info(void) {
    if (info_flying) return 0;
    info_pack.major = VERSION_MAJOR;
    info_pack.minor = VERSION_MINOR;
    info_pack.patch = VERSION_PATCH;
    memcpy(info_pack.uid, uid_words, sizeof uid_words);
    info_pack.uid_some = true;
    for (uint32_t i = 0; i < FRONT_RANGES; i++) uv_table[i] = panel_uv(i);
    info_pack.uv_per_code.values = uv_table;
    info_pack.uv_per_code.size = info_pack.uv_per_code.length = (int32_t)FRONT_RANGES;
    info_pack.uv_per_code_some = true;
#ifdef BOARD_FNIRSI
    gen·__·DSO150_Info·set_board(&info_pack, gen·__·DSO150_Info_Board·Fnirsi);
#else
    gen·__·DSO150_Info·set_board(&info_pack, gen·__·DSO150_Info_Board·DSO150);
#endif
    gen·__·DSO150_Info·set_panel(&info_pack, (gen·__·DSO150_Info_Panel)panel.panel_id);
    if (!gen·DSO150Link·Actor0·Start·send_DSO150_Info(&info_pack, conn)) return 0;
    info_flying = 1;
    return 1;
}

static int send_cal(void) {
    if (cal_flying) return 0;
    memcpy(cal_pack.zero_dc, settings.zero_dc, sizeof settings.zero_dc);
    memcpy(cal_pack.zero_ac, settings.zero_ac, sizeof settings.zero_ac);
    cal_pack.zero_dc_some = cal_pack.zero_ac_some = true;
    cal_pack.gain = settings.gain;
    if (!gen·DSO150Link·Actor0·Start·send_DSO150_Calibration(&cal_pack, conn)) return 0;
    cal_flying = 1;
    return 1;
}

static int send_horizontal(void) {
    gen·__·DSO150_Horizontal p = gen·__·DSO150_Horizontal·from_u64(gen·__·DSO150_Horizontal·DEFAULT);
    const uint32_t hz = (uint32_t)(acq_rate(&panel.h) + 0.5f);
    gen·__·DSO150_Horizontal·set_rate_hz(&p, hz ? hz : 1);
    gen·__·DSO150_Horizontal·set_length(&p, panel.h.length);
    gen·__·DSO150_Horizontal·set_pretrigger_permille(&p, panel.h.pretrigger);
    gen·__·DSO150_Horizontal·set_acquire(&p, (gen·__·BasicAcquire)panel.h.acquire);
    return gen·DSO150Link·Actor0·Start·send_DSO150_Horizontal(p, conn);
}

static int send_vertical(void) {
    gen·__·DSO150_Vertical p = gen·__·DSO150_Vertical·from_u64(gen·__·DSO150_Vertical·DEFAULT);
    gen·__·DSO150_Vertical·set_input_range(&p, panel.range);
    gen·__·DSO150_Vertical·set_coupling(&p, (gen·__·DSO150_Coupling)panel.coupling);
    gen·__·DSO150_Vertical·set_inputs(&p, (gen·__·Inputs)panel.inputs);
    gen·__·DSO150_Vertical·set_threshold(&p, (uint16_t)panel_threshold());
    return gen·DSO150Link·Actor0·Start·send_DSO150_Vertical(p, conn);
}

static int send_trigger(void) {
    gen·__·DSO150_Trigger p = gen·__·DSO150_Trigger·from_u64(gen·__·DSO150_Trigger·DEFAULT);
    gen·__·DSO150_Trigger·set_mode(&p, (gen·__·DSO150_TriggerMode)panel.mode);
    gen·__·DSO150_Trigger·set_edge(&p, (gen·__·EdgeBoth)panel.edge);
    gen·__·DSO150_Trigger·set_level(&p, level_code());
    gen·__·DSO150_Trigger·set_hysteresis(&p, panel.hysteresis);
    gen·__·DSO150_Trigger·set_running(&p, panel.running);
    return gen·DSO150Link·Actor0·Start·send_DSO150_Trigger(p, conn);
}

static int send_generator(void) {
    gen·__·DSO150_Generator p = gen·__·DSO150_Generator·from_u64(gen·__·DSO150_Generator·DEFAULT);
    gen·__·DSO150_Generator·set_on(&p, panel.gen_on);
    gen·__·DSO150_Generator·set_frequency_hz(&p, panel.gen_hz);
    gen·__·DSO150_Generator·set_duty_permille(&p, panel.gen_duty);
    gen·__·DSO150_Generator·set_low_amplitude(&p, panel.gen_low);
    return gen·DSO150Link·Actor0·Start·send_DSO150_Generator(p, testsig_millihertz(), conn);
}

static int send_subscription(void) {
    gen·__·DSO150_Subscription p = gen·__·DSO150_Subscription·from_u64(gen·__·DSO150_Subscription·DEFAULT);
    gen·__·DSO150_Subscription·set_frames(&p, sub.frames);
    gen·__·DSO150_Subscription·set_stream_hz(&p, sub.stream_hz);
    gen·__·DSO150_Subscription·set_stream_8_bit(&p, sub.eight);
    gen·__·DSO150_Subscription·set_settings(&p, sub.settings);
    return gen·DSO150Link·Actor0·Start·send_DSO150_Subscription(p, conn);
}

/* One group after another as the queue takes them; Done and Problem after the state they speak of. */
static void send_reports(void) {
#define GROUP(bit, call) if ((want & (bit)) && (call)) want &= ~(uint32_t)(bit);
    GROUP(W_INFO, send_info())
    GROUP(W_CAL, send_cal())
    GROUP(W_HORIZONTAL, send_horizontal())
    GROUP(W_VERTICAL, send_vertical())
    GROUP(W_TRIGGER, send_trigger())
    GROUP(W_GENERATOR, send_generator())
    GROUP(W_SUB, send_subscription())
#undef GROUP
    if (want) return;
    if (done_due && !done_flying && gen·DSO150Link·Actor0·Start·send_Done(&done_pack, conn)) {
        done_due = 0;
        done_flying = 1;
        speed_told = speed_due != 0;
    }
    if (problem_due) {
        const gen·__·DSO150_Problem p = gen·__·DSO150_Problem·new((gen·__·DSO150_Problem_Code)(problem_due - 1));
        if (gen·DSO150Link·Actor0·Start·send_DSO150_Problem(p, conn)) problem_due = 0;
    }
}

static void list16(adhoc·collections·UShortList *l, const uint16_t *values, uint32_t n) {
    l->values = (uint16_t *)(uintptr_t)values;          /* read in place: no copy */
    l->size = l->length = (int32_t)n;
}
static void list8(adhoc·collections·UByteList *l, const uint8_t *values, uint32_t n) {
    l->values = (uint8_t *)(uintptr_t)values;
    l->size = l->length = (int32_t)n;
}

/* The part of the capture the console asked for, around the trigger point. */
static void send_frame(const acq_frame_t *f) {
    const uint32_t per = f->peak ? 2u : 1u;
    uint32_t n = panel.h.length < f->instants ? panel.h.length : f->instants;
    n &= run_logic ? ~31u : ~1u;                        /* the line: 4 bytes for 32 instants */
    const uint32_t before = n * panel.h.pretrigger / 1000u;
    uint32_t from = f->trigger_index > before ? f->trigger_index - before : 0;
    if (from + n > f->instants) from = f->instants - n;

    gen·__·DSO150_Frame·set__rate_hz(&frame_pack, run_rate);
    gen·__·DSO150_Frame·set__trigger_index(&frame_pack, (uint16_t)(f->trigger_index - from));
    gen·__·DSO150_Frame·set__triggered(&frame_pack, f->triggered);
    gen·__·DSO150_Frame·set__acquire(&frame_pack, (gen·__·BasicAcquire)(f->peak ? ACQ_PEAK : run_h.acquire == ACQ_PEAK ? ACQ_SAMPLE : run_h.acquire));
    gen·__·DSO150_Frame·set__input_range(&frame_pack, panel.range);
    gen·__·DSO150_Frame·set__coupling(&frame_pack, (gen·__·DSO150_Coupling)panel.coupling);
    const uint16_t *codes = f->codes + from * per;
    /* With the screen off nothing else reads the capture: codes of the converter go packed, in place. */
    const uint8_t pack = screen_off && f->raw && !run_logic;
    uint8_t *bytes = (uint8_t *)(uintptr_t)codes;
    if (pack) samples_pack12(bytes, codes, n, 4);       /* 4: sixteenths back to codes */
    if (run_logic) {                                    /* the line, in place too */
        const uint32_t up = panel_threshold();
        uint32_t line = codes[0] >= up * 16u;
        samples_bits(bytes, codes, n, 4, 0, up, line_down(up), &line);
    }
    list16(&frame_pack.codes, codes, pack || run_logic ? 0 : n * per);
    frame_pack.codes_some = !pack && !run_logic;
    list8(&frame_pack.bits, bytes, run_logic ? n / 8u : 0);
    frame_pack.bits_some = run_logic;
    list8(&frame_pack.packed, bytes, pack ? n / 2u * 3u : 0);
    frame_pack.packed_some = pack;
    if (gen·DSO150Link·Actor0·Start·send_DSO150_Frame(&frame_pack, sequence++, conn)) frame_flying = 1;    /* else dropped: the next one */
}

/* ---------------------------------------------------------------- the live figures and the auto setup */

static struct { uint32_t min, max, freq_sum, freq_n, ms; } live = {0xFFFF, 0, 0, 0, 0};

static void measure(const acq_frame_t *f, float rate) {
    const uint32_t per = f->peak ? 2u : 1u;
    uint32_t min = 0xFFFF, max = 0;
    for (uint32_t i = 0; i < f->values; i++) {
        const uint32_t v = f->codes[i];
        if (v < min) min = v;
        if (v > max) max = v;
    }
    /* rising crossings of the middle, each placed between its two instants, 24.8 */
    const uint32_t mid = (min + max) / 2u, part = (max - min) / 8u, hyst = part > 64u ? part : 64u;
    uint32_t count = 0, first = 0, last = 0, armed = 0, prev = 0;
    for (uint32_t i = 0; i < f->instants; i++) {
        const uint32_t v = f->codes[i * per];
        if (v + hyst <= mid) armed = 1;
        else if (armed && v >= mid && v > prev) {
            const uint32_t at = ((i - 1u) << 8) + ((mid - prev) << 8) / (v - prev);
            if (!count++) first = at;
            last = at;
            armed = 0;
        }
        prev = v;
    }
    uint32_t freq_mhz = 0;
    if (count > 1 && last > first) {
        const float f_mhz = (float)(count - 1u) * rate * 256000.f / (float)(last - first);
        freq_mhz = f_mhz < 2e9f ? (uint32_t)f_mhz : 2000000000u;    /* 2 MHz: what the screen can write */
    }

    const float uv = panel_uv(panel.range) / 16.f;
    const int32_t zero = (int32_t)panel_zero(panel.range) * 16;
    const int32_t min_uv = (int32_t)((float)((int32_t)min - zero) * uv), max_uv = (int32_t)((float)((int32_t)max - zero) * uv);

    if (min < live.min) live.min = min;
    if (max > live.max) live.max = max;
    if (freq_mhz) { live.freq_sum += freq_mhz / 16u; live.freq_n++; }
    if (millis() - live.ms >= STAT_MS && live.freq_n <= 256u) {
        panel.min_uv = (int32_t)((float)((int32_t)live.min - zero) * uv);
        panel.max_uv = (int32_t)((float)((int32_t)live.max - zero) * uv);
        panel.freq_mhz = live.freq_n ? live.freq_sum / live.freq_n * 16u : 0;
        live.min = 0xFFFF; live.max = 0; live.freq_sum = live.freq_n = 0;
        live.ms = millis();
        ui_due = ui_due ? ui_due : 1;
    } else if (live.freq_n > 256u) { live.freq_sum /= 2u; live.freq_n /= 2u; }

    if (panel.autoset) {
        const float periods = (float)freq_mhz / 1000.f * (float)TDIV_US[panel.tdiv] * 16e-6f;
        panel.min_uv = min_uv;
        panel.max_uv = max_uv;
        apply(panel_auto(ui_px(min_uv), ui_px(max_uv), (uint32_t)(periods * 10.f), min_uv, max_uv));
    }
}

/* ---------------------------------------------------------------- captures */

static void start_capture(void) {
    run_h = panel.h;
    run_logic = panel.inputs == INPUTS_LOGIC;
    if (run_logic && run_h.acquire == ACQ_PEAK) run_h.acquire = ACQ_SAMPLE;     /* a line has one value an instant */
    run_rate = acq_rate(&run_h);
    run_h.live = !panel.autoset;                        /* the auto setup measures whole captures */
    /* enough for the screen and for the console */
    const uint32_t screen = (uint32_t)(((uint64_t)spp_of(run_rate) * PLOT_W) >> 16) + 4u;
    uint32_t len = !(sub.frames && conn) ? screen : screen_off || panel.h.length > screen ? panel.h.length : screen;
    run_h.length = (uint16_t)(len > ACQ_MAX_LENGTH ? ACQ_MAX_LENGTH : len);
    /* the logic analyzer triggers on its line */
    const acq_trigger_t t = {panel.mode, panel.edge, run_logic ? (uint16_t)panel_threshold() : level_code(), panel.hysteresis};
    held = 0;
    acq_start(&run_h, &t);
    if (force_due) { force_due = 0; acq_force(); }
    capturing = 1;
    started_ms = millis();
}

static void run_captures(void) {
    if (!panel.running || frame_flying || samples_flying) return;       /* the memory is still being read */
    if (!capturing) {
        start_capture();
        return;
    }
    acq_frame_t f;
    if (!acq_poll(&f)) {
        const uint8_t waiting = millis() - frame_ms > 300u && (panel.mode == TRIG_NORMAL || panel.mode == TRIG_SINGLE);
        if (waiting && !panel.waiting) { panel.waiting = 1; panel.triggered = 0; ui_due = ui_due ? ui_due : 1; }
        return;
    }
    capturing = f.live;                                 /* a live capture goes on by itself */
    /* A slow capture without a trigger has no point to keep in place: its newest instant goes to the right edge of
       what is looked at, and the first filling starts at the left one. A console looks at half of what it asked. */
    if (f.live && !f.triggered) {
        const uint32_t half = panel.h.length / 2u;
        const uint32_t wide = conn && sub.frames && half < f.record ? half : f.record;
        const uint32_t before = wide * panel.h.pretrigger / 1000u;
        f.trigger_index = f.instants > wide ? f.instants - (wide - before) : before;
    }
    frame_ms = millis();
    panel.waiting = 0;
    if (panel.triggered != f.triggered) { panel.triggered = f.triggered; ui_due = ui_due ? ui_due : 1; }
    shown = f;
    held = 1;
    /* first: the console is not kept waiting. The logic line is packed where the capture lies, so a screen that is
       on reads the capture before that. */
    const uint8_t late = run_logic && !screen_off;
    if (conn && sub.frames && !late) send_frame(&f);
    if (!screen_off) {
        draw(&f, run_rate);
        measure(&f, run_rate);
        if (late && conn && sub.frames && !panel.autoset) {
            send_frame(&f);
            held = 0;
        }
    }
    if (panel.mode == TRIG_SINGLE && f.triggered) {
        panel.running = 0;
        changed(W_TRIGGER);
        ui_due = ui_due ? ui_due : 1;
    }
}

/* ---------------------------------------------------------------- the stream */

/* The stream does not stop: what the line cannot carry is counted in Lost. Two stages: one is on its way while the
   other is filled. */
static void run_stream(void) {
    if (streaming) acq_watch();
    if (!streaming) {
        if (frame_flying || samples_flying) return;
        stage = 0;
        capturing = 0;
        held = 0;
        run_logic = panel.inputs == INPUTS_LOGIC;
        stream_levels();
        acq_stream_start(panel.h.acquire, sub.stream_hz, sub.eight, run_logic);
        streaming = 1;
        scale_due = 1;
        lost_due = 0;
    }
    if (scale_due) {
        gen·__·DSO150_StreamScale p = gen·__·DSO150_StreamScale·from_u64(gen·__·DSO150_StreamScale·DEFAULT);
        gen·__·DSO150_StreamScale·set_rate_hz(&p, acq_stream_rate());
        gen·__·DSO150_StreamScale·set_input_range(&p, panel.range);
        gen·__·DSO150_StreamScale·set_coupling(&p, (gen·__·DSO150_Coupling)panel.coupling);
        if (!gen·DSO150Link·Actor0·Start·send_DSO150_StreamScale(p, conn)) return;
        scale_due = 0;
    }
    if (samples_flying & (1u << stage)) return;
    uint32_t lost;
    uint8_t kind;
    const uint32_t n = acq_stream_next(stage, 512, &lost, &kind);
    const uint32_t first = acq_stream_index() - n;
    /* Every instant goes out in a Samples or is counted by a Lost, also when the queue takes neither. */
    if (lost) {
        if (!lost_due) lost_at = first - lost;
        lost_due += lost;
    }
    if (lost_due) {                                     /* told before the samples that follow the gap */
        gen·__·LostSamples p = gen·__·LostSamples·from_u64(gen·__·LostSamples·DEFAULT);
        gen·__·LostSamples·set_count(&p, lost_due);
        if (gen·DSO150Link·Actor0·Start·send_LostSamples(p, lost_at, conn)) lost_due = 0;
    }
    if (n) {
        gen·__·DSO150_Samples *p = &samples_pack[stage];
        const uint8_t *data = acq_stream_stage(stage);
        list16(&p->codes, (const uint16_t *)data, kind == ACQ_CODES ? n : 0);
        p->codes_some = kind == ACQ_CODES;
        list8(&p->high, data, kind == ACQ_BYTES ? n : 0);
        p->high_some = kind == ACQ_BYTES;
        list8(&p->packed, data, kind == ACQ_PACKED ? n / 2u * 3u : 0);
        p->packed_some = kind == ACQ_PACKED;
        list8(&p->bits, data, kind == ACQ_BITS ? n / 8u : 0);
        p->bits_some = kind == ACQ_BITS;
        if (!lost_due && gen·DSO150Link·Actor0·Start·send_DSO150_Samples(p, first, conn)) {
            samples_flying |= (uint8_t)(1u << stage);
            stage ^= 1;
        } else {                                        /* the queue is full: these are lost */
            if (!lost_due) lost_at = first;
            lost_due += n;
        }
    }
}

/* ---------------------------------------------------------------- the menu's hardware */

static void pause_ms(uint32_t ms) { for (const uint32_t t = millis(); millis() - t < ms; ) { } }

void app_calibrate_zero(int ac) {
    stop_running();
    uint16_t *zero = ac ? settings.zero_ac : settings.zero_dc;
    for (uint32_t r = 0; r < FRONT_RANGES; r++) {
        front_range(r);
        pause_ms(20);
        zero[r] = (uint16_t)((front_average(256) + 8u) / 16u);
    }
    settings_store();
}

/* The voltage on the range of the 5 V calibration, without the gain. */
static int32_t five_volt_reading(void) {
    const int32_t code16 = (int32_t)front_average(256);
    return (int32_t)((float)(code16 - (int32_t)settings.zero_dc[9] * 16) / 16.f * front_uv_nominal(9));
}

void app_calibrate_5v(void) {
    front_range(9);
    pause_ms(20);
    const int32_t uv = five_volt_reading();
    if (uv >= 3500000 && uv <= 6500000) {
        settings.gain = 5e6f / (float)uv;
        settings_store();
        panel.page = PAGE_MENU_CAL;
    }
}

static void run_page(void) {
    if (millis() - page_ms < 300u) return;
    page_ms = millis();
    if (panel.page == PAGE_VCC) {
        panel.vcc_mv = front_vcc_mv();
        ui_due = 1;
    } else if (panel.page == PAGE_CAL_5V) {
        front_range(9);
        pause_ms(5);
        panel.cal_uv = five_volt_reading();
        ui_due = 1;
    }
}

/* ---------------------------------------------------------------- */

static void poll_coupling(void) {
    const uint32_t now = millis();
    if (now - coupling_ms < 200u) return;
    if (!acq_adc2_take()) {
        /* both converters are taking the signal and no capture ends: a moment is taken from them */
        if (capturing && now - started_ms > 500u && now - coupling_ms > 500u) stop_running();
        return;
    }
    coupling_ms = now;
    const int c = front_coupling();
    acq_adc2_return();
    if (c == panel.coupling) return;
    panel.coupling = (uint8_t)c;
    held = 0;
    stop_running();
    changed(W_VERTICAL);
    ui_due = 1;
}

void app_init(int panel_id, const uint32_t uid[3]) {
    memcpy(uid_words, uid, sizeof uid_words);
    handlers();
    gen·__·DSO150_Frame·init(&frame_pack);
    gen·__·DSO150_Samples·init(&samples_pack[0]);
    gen·__·DSO150_Samples·init(&samples_pack[1]);
    panel_init();
    panel.panel_id = (uint8_t)panel_id;
    panel.major = VERSION_MAJOR;
    panel.minor = VERSION_MINOR;
    panel.patch = VERSION_PATCH;
    panel.coupling = (uint8_t)front_coupling();
    front_range(panel.range);
    apply_signal();
    ui_init();
}

void app_poll(void) {
    uint32_t session;
    const int link = link_now(&session);
    if (conn && (link != conn_link || session != conn_session)) close_session();
    /* One session for each request of a host: one that ended on bad input stays ended. */
    if (link != LINK_NONE && !conn && (link != conn_link || session != conn_session)) {
        conn_session = session;
        open_session(link);
    }
    const uint8_t mark = !conn || (link == LINK_UART && !sub.frames && !sub.settings && !sub.stream_hz) ? 0 : (uint8_t)link;
    if (mark != panel.link) { panel.link = mark; ui_due = ui_due ? ui_due : 1; }

    if (conn && link_lost()) broken = 1;
    const uint8_t *rx;
    const uint32_t got = link_read(&rx);
    if (got) {
        if (conn && !broken && !adhoc·BytesDst·on_bytes(sink, (uint8_t *)(uintptr_t)rx, got)) broken = 1;
        link_read_done();
    }
    if (conn && broken) close_session();                /* input the parser rejects: nothing more is sent */

    /* While a console takes captures, settings or the stream, nothing is drawn or measured for the screen; a key
       brings the screen back until the console is gone. */
    const uint8_t served = conn && (sub.frames || sub.settings || sub.stream_hz);
    if (!served) screen_kept = 0;
    const uint8_t off = served && !screen_kept;
    if (off != screen_off) {
        screen_off = off;
        held = 0;                                       /* the capture may have been packed where it lies */
        if (off) {
            if (panel.page != PAGE_SCOPE) { panel.page = PAGE_SCOPE; front_range(panel.range); }
            ui_remote();
        } else ui_due = 2;
    }

    for (uint8_t key; (key = keys_get()) != KEY_NONE; ) {
        if (screen_off) {                               /* this press only brings the screen back */
            screen_off = 0;
            screen_kept = 1;
            held = 0;
            ui_due = 2;
            continue;
        }
        press(key);
    }

    poll_coupling();
    if (conn) send_reports();

    if (panel.page != PAGE_SCOPE) {
        if (capturing || streaming) stop_running();
        run_page();
    } else if (speed_due) {                             /* no new data: the line has to run empty to change */
        if (streaming) acq_watch();
    } else if (conn && sub.stream_hz) {
        if (!panel.streaming) { panel.streaming = 1; ui_due = 1; }
        run_stream();
    } else if (!screen_off || sub.frames) {             /* a capture nobody would see is not taken */
        run_captures();
    } else if (capturing) stop_running();
    if (panel.streaming && (!conn || !sub.stream_hz)) { panel.streaming = 0; ui_due = 1; }

    if (screen_off) ui_due = 0;
    if (ui_due) {
        const uint8_t all = ui_due;
        ui_due = 0;
        ui_update();
        if (all > 1 && panel.page == PAGE_SCOPE) {
            ui_grid();
            if (held) draw(&shown, run_rate);           /* a held capture at the new scales */
        }
    }

    if (conn) {
        if (pulse_ms && millis() - sent_ms >= pulse_ms) { sent_ms = millis(); conn->transmitter.pulse = true; }
        pump_tx();
    }
    if (restart_at && (int32_t)(millis() - restart_at) >= 0) restart();
}
