#include "remote.h"
#include "usbd.h"
#include "bytefifo.h"
#include "gen.h"
#include "update.h"
#include "webfile.h"
#include "capfiles.h"
#include "board.h"
#include "packs.h"
#include "net.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/receiver/rx_file.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"
#include "lib/adhoc/connection/transmitter/tx_file.h"
#include <string.h>

static const remote_hooks_t *hk;
static scope_state_t *st;
static uint32_t chg;                    /* CHG_/ACT_ bits of the commands, taken by remote_poll() */
static uint32_t gen_mhz;                /* what the generator hardware makes now */
static uint8_t updating;                /* a firmware image or a page is coming in */
#define PAGE_OK       (-1)
#define PAGE_STALL_MS 10000u            /* a page that stops coming holds the drive no longer */
static int page_fail = PROB_BAD_PAGE;   /* the answer to UpdatePage: PAGE_OK or a PROB_ code */
static uint32_t page_ms;                /* when the last bytes of a page came */

/* ------------------------------------------- the connection: on the CDC serial port, or on the network */

/* One console at a time. The USB cable wins over the network. The stream is plain on both: packs back to back, no
   framing. On the serial port a session begins when a program opens the port ( DTR rises ): the instrument sends one
   byte, the id of its link ( ViewerPort of common/protocol/AdHocScope.cs ). On the network the console opens with that
   byte and the packs are sealed by Noise. Nothing marks where a pack starts: input that the parser rejects ends the
   session, and the next one starts only with a new opening of the port or a new connection. */
enum { LINK_NONE, LINK_USB, LINK_NET };
static uint8_t link_on;

static gen·DSO510Link·Connection *conn;
static adhoc·BytesDst sink;             /* received bytes go here */
static adhoc·BytesSrc source;           /* bytes to send come from here */
/* The serial port's parser and serializer, and the generated receiver the parser fills: in place. */
static gen·DSO510Link·Receiver rx_host;
static adhoc·connection·receiver·Receiver rx_stream;
static adhoc·connection·transmitter·Transmitter tx_stream;
/* The first byte of a session. It waits: a program raises DTR, the session begins, and only then does it discard
   what its port holds - a byte sent at once would go with it. */
#define LEAD_MS 50u
static uint8_t lead;                     /* the byte is still to be sent */
static uint32_t lead_ms;                 /* when the session began */
static uint8_t broken;
static uint32_t session;
static uint32_t usb_served;              /* the opening of the serial port that has had its session */
static uint32_t pulse_ms, sent_ms;       /* a line silent for pulse_ms carries Pulse_ */

/* The connection sees the port as its External. It is static: no reference counts, and nothing to wake - the main
   loop polls. */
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
static void release_host(void *ctx) { gen·DSO510Link·Connection·release((gen·DSO510Link·Connection *)ctx); }

/* ---------------------------------------------------------------- what is to be sent */

enum { R_INFO = 1, R_HEALTH = 2, R_HORIZONTAL = 4, R_VERTICAL = 8, R_TRIGGER = 16, R_GENERATOR = 32,
       R_PANEL = 64, R_SUB = 128, R_CAPTURES = 256, R_NETWORK = 512, R_LOGIC = 1024, R_STATE = 255 | R_NETWORK | R_LOGIC,
       R_SETTINGS = R_INFO | R_HORIZONTAL | R_VERTICAL | R_TRIGGER | R_GENERATOR | R_PANEL | R_NETWORK | R_LOGIC };
static uint32_t want;

/* What the client has: a group goes again when it differs, whoever changed it ( keys or commands ). */
static struct {
    uint16_t horizontal, vertical, trigger;
    uint32_t panel, info, health, logic;
    uint16_t sub;
    uint64_t network;
    gen_cfg_t gen;
    uint32_t gen_mhz;
} have;

#define REPLY_N 8
static struct { uint8_t problem, code; uint16_t file_number; } replies[REPLY_N];
static uint8_t reply_head, reply_n;

static kev_t keys[8];
static uint8_t key_head, key_n;

/* What the client has subscribed to; rate is the StreamRate of the samples, 0 - none. */
static struct { uint8_t frames, measurements, settings, health, rate; } sub;
static uint16_t delete_num;
static uint32_t data_left;               /* bytes of the capture file still owed to the transmitter */

static int limit(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

/* The packs the queue reads in place: each one is not touched while its flag is set. */
static gen·__·DSO510_Frame frame_pack;
static gen·__·DSO510_Measurements meas_pack;
static gen·__·DSO510_Samples samples_pack;
static gen·__·Captures captures_pack;
static gen·__·CaptureData data_pack;
static gen·__·DSO510_Paired paired_pack;
static gen·__·DSO510_Generator gen_pack;
static uint8_t frame_flying, meas_flying, samples_flying, captures_flying, data_flying, paired_flying, gen_flying;

/* A frame is also queued on the connection that writes a capture file ( store.c ): not ours then. */
static void sent_frame(const gen·__·DSO510_Frame *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) { (void)p; (void)a; if (c == conn) frame_flying = 0; }
static void sent_generator(const gen·__·DSO510_Generator *p, const gen·DSO510Link·ActualFrequency32 *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)h; (void)a;
    if (c == conn) gen_flying = 0;
}
static void sent_meas(const gen·__·DSO510_Measurements *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) { (void)p; (void)c; (void)a; meas_flying = 0; }
static void sent_samples(const gen·__·DSO510_Samples *p, const gen·DSO510Link·SampleIndex *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    samples_flying = 0;
}
static void sent_captures(const gen·__·Captures *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) { (void)p; (void)c; (void)a; captures_flying = 0; }
static void sent_paired(const gen·__·DSO510_Paired *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) { (void)p; (void)c; (void)a; paired_flying = 0; }
static uint8_t farewell_sent;
static void say_taken(void);
static void sent_problem(gen·__·DSO510_Problem p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    if ((int)gen·__·DSO510_Problem·code(&p) == PROB_TAKEN) farewell_sent = 1;
}
static void sent_data(const gen·__·CaptureData *p, const gen·DSO510Link·FileNumber *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)h; (void)c; (void)a;
    capfiles_close();
    data_flying = 0;
}

/* ---------------------------------------------------------------- replies */

static void reply(int problem, int code, int file_number) {
    if (conn == NULL || reply_n == REPLY_N) return;
    int i = (reply_head + reply_n++) % REPLY_N;
    replies[i].problem = (uint8_t)problem;
    replies[i].code = (uint8_t)code;
    replies[i].file_number = (uint16_t)file_number;
}
void remote_done(int action, int file_number) { reply(0, action, file_number); }
void remote_problem(int code) { reply(1, code, 0); }
uint16_t remote_delete_number(void) { return delete_num; }

/* ---------------------------------------------------------------- the settings groups as packs */

static gen·__·DSO510_Horizontal horizontal_now(void) { return pack_horizontal(st); }
static gen·__·DSO510_Vertical vertical_now(void) { return pack_vertical(st); }
static gen·__·DSO510_Trigger trigger_now(void) { return pack_trigger(st); }
static gen·__·DSO510_Panel panel_now(void) { return pack_panel(st); }
static gen·__·DSO510_Logic logic_now(void) { return pack_logic(st); }
static gen·__·DSO510_Subscription sub_now(void) {
    gen·__·DSO510_Subscription p = gen·__·DSO510_Subscription·from_u64(gen·__·DSO510_Subscription·DEFAULT);
    gen·__·DSO510_Subscription·set_frames(&p, sub.frames);
    gen·__·DSO510_Subscription·set_measurements(&p, sub.measurements);
    gen·__·DSO510_Subscription·set_samples(&p, (gen·__·DSO510_StreamRate)sub.rate);
    gen·__·DSO510_Subscription·set_settings(&p, sub.settings);
    gen·__·DSO510_Subscription·set_health(&p, sub.health);
    return p;
}
static gen·__·DSO510_Info info_now(void) {
    uint8_t factory = 0, zeroed = 0;
    hk->info(&factory, &zeroed);
    return pack_info(factory, zeroed);
}
static gen·__·DSO510_Health health_now(void) {
    uint16_t mv = 0;
    uint8_t pct = 0;
    hk->health(&mv, &pct);
    gen·__·DSO510_Health p = gen·__·DSO510_Health·from_u64(gen·__·DSO510_Health·DEFAULT);
    gen·__·DSO510_Health·set_battery(&p, (gen·__·BatteryVolts)limit(mv, 0, gen·__·BatteryVolts·MAX));   /* units of 1 mV */
    gen·__·DSO510_Health·set_battery_percent(&p, pct);
    return p;
}

static gen·__·DSO510_Network network_now(void) {
    gen·__·DSO510_Network p = gen·__·DSO510_Network·from_u64(gen·__·DSO510_Network·DEFAULT);
    gen·__·DSO510_Network·set_link(&p, (gen·__·DSO510_Network_Link)net_link());
    gen·__·DSO510_Network·set_address(&p, net_address());
    gen·__·DSO510_Network·set_clients(&p, net_clients());
    return p;
}

static int gen_differs(void) {
    const gen_cfg_t *a = &st->gen, *b = &have.gen;
    return a->on != b->on || a->wave != b->wave || a->duty_pct != b->duty_pct || a->amp_dv != b->amp_dv ||
           a->offset_dv != b->offset_dv || a->dc_dv != b->dc_dv || a->freq_hz != b->freq_hz ||
           a->shape_rev != b->shape_rev || gen_mhz != have.gen_mhz;
}

/* Marks what the client has subscribed to and has changed since it got it. The subscription itself is told
   when the instrument changes it ( the Run key ends the stream ). */
static void find_changes(void) {
    if ((uint16_t)sub_now().Value != have.sub) want |= R_SUB;
    if (sub.health && (uint32_t)health_now().Value != have.health) want |= R_HEALTH;
    if (!sub.settings) return;
    if (horizontal_now().Value != have.horizontal) want |= R_HORIZONTAL;
    if (vertical_now().Value != have.vertical) want |= R_VERTICAL;
    if (trigger_now().Value != have.trigger) want |= R_TRIGGER;
    if (panel_now().Value != have.panel) want |= R_PANEL;
    if ((uint32_t)logic_now().Value != have.logic) want |= R_LOGIC;
    if (network_now().Value != have.network) want |= R_NETWORK;
    if ((uint32_t)info_now().Value != have.info) want |= R_INFO;
    if (gen_differs()) want |= R_GENERATOR;
}

/* The client has the state as it is now: nothing to report until it asks or something changes. */
static void take_state(void) {
    have.horizontal = horizontal_now().Value;
    have.vertical = vertical_now().Value;
    have.trigger = trigger_now().Value;
    have.panel = panel_now().Value;
    have.logic = (uint32_t)logic_now().Value;
    have.sub = (uint16_t)sub_now().Value;
    have.network = network_now().Value;
    have.info = (uint32_t)info_now().Value;
    have.health = (uint32_t)health_now().Value;
    have.gen = st->gen;
    have.gen_mhz = gen_mhz;
}

/* A group the queue has no room for stays marked and goes later, with the values of that moment. */
#define SEND_GROUP(bit, type, send, name, field)                                         \
    if (want & (bit)) {                                                                  \
        type p = name##_now();                                                           \
        if (send(p, conn)) { want &= ~(uint32_t)(bit); have.name = field; }              \
    }

static void send_generator(void) {
    /* a change the main loop has not applied yet: the report waits, so that actual_mhz is of the new setting */
    if (!(want & R_GENERATOR) || (chg & CHG_GEN) || gen_flying) return;
    pack_generator(&st->gen, &gen_pack);
    if (!gen·DSO510Link·Actor0·Start·send_DSO510_Generator(&gen_pack, gen_mhz, conn)) return;   /* header ActualFrequency32 */
    gen_flying = 1;
    want &= ~(uint32_t)R_GENERATOR;
    have.gen = st->gen;
    have.gen_mhz = gen_mhz;
}

static uint16_t list_below;        /* list the files numbered below it; 0 - from the newest */

static int entry_number(uint32_t value) {
    gen·__·CaptureEntry e = gen·__·CaptureEntry·new(value);
    return gen·__·CaptureEntry·file_number(&e);
}

/* One file of the drive, in any order: the pack keeps the newest ones, the highest number first, and counts
   the older ones that did not fit. */
static void add_capture(int num, uint32_t size, void *ctx) {
    gen·__·Captures *pack = ctx;
    adhoc·collections·UIntList *files = &pack->files;
    if (list_below && num >= list_below) return;
    int n = files->size, i = n;
    while (i && num > entry_number(adhoc·collections·UIntList·get(files, i - 1))) i--;
    if (n == gen·__·Captures·files·ARRAY_LEN_MAX) {
        pack->older++;
        if (i == n) return;
        n--;                                                     /* the oldest one gives its place */
    }
    for (int j = n; j > i; j--) adhoc·collections·UIntList·set1At(files, j, adhoc·collections·UIntList·get(files, j - 1));
    gen·__·CaptureEntry e = gen·__·CaptureEntry·new(0);
    gen·__·CaptureEntry·set_file_number(&e, (uint16_t)num);
    gen·__·CaptureEntry·set_bytes(&e, (uint16_t)limit((int)size, 0, 8192 /* MAX_CAPTURE_BYTES */));
    adhoc·collections·UIntList·set1At(files, i, (uint32_t)gen·__·CaptureEntry·to_u64(e));
}

static void send_captures(void) {
    if (!(want & R_CAPTURES) || captures_flying) return;
    uint32_t free_bytes = 0;
    adhoc·collections·UIntList·clear(&captures_pack.files);
    captures_pack.older = 0;
    if (capfiles_list(add_capture, &captures_pack, &free_bytes) < 0) {
        want &= ~(uint32_t)R_CAPTURES;
        remote_problem(capfiles_is_open() ? PROB_DRIVE_BUSY : PROB_DRIVE_ERROR);
        return;
    }
    captures_pack.free_bytes = free_bytes;
    captures_pack.files_some = true;
    if (!gen·DSO510Link·Actor0·Start·send_Captures(&captures_pack, conn)) return;
    captures_flying = 1;
    want &= ~(uint32_t)R_CAPTURES;
}

static void send_reports(void) {
    SEND_GROUP(R_INFO, gen·__·DSO510_Info, gen·DSO510Link·Actor0·Start·send_DSO510_Info, info, (uint32_t)p.Value)
    SEND_GROUP(R_HEALTH, gen·__·DSO510_Health, gen·DSO510Link·Actor0·Start·send_DSO510_Health, health, (uint32_t)p.Value)
    SEND_GROUP(R_HORIZONTAL, gen·__·DSO510_Horizontal, gen·DSO510Link·Actor0·Start·send_DSO510_Horizontal, horizontal, p.Value)
    SEND_GROUP(R_VERTICAL, gen·__·DSO510_Vertical, gen·DSO510Link·Actor0·Start·send_DSO510_Vertical, vertical, p.Value)
    SEND_GROUP(R_TRIGGER, gen·__·DSO510_Trigger, gen·DSO510Link·Actor0·Start·send_DSO510_Trigger, trigger, p.Value)
    send_generator();
    SEND_GROUP(R_PANEL, gen·__·DSO510_Panel, gen·DSO510Link·Actor0·Start·send_DSO510_Panel, panel, p.Value)
    SEND_GROUP(R_LOGIC, gen·__·DSO510_Logic, gen·DSO510Link·Actor0·Start·send_DSO510_Logic, logic, p.Value)
    SEND_GROUP(R_NETWORK, gen·__·DSO510_Network, gen·DSO510Link·Actor0·Start·send_DSO510_Network, network, p.Value)
    SEND_GROUP(R_SUB, gen·__·DSO510_Subscription, gen·DSO510Link·Actor0·Start·send_DSO510_Subscription, sub, (uint16_t)p.Value)     /* the last: the answer is whole */
    send_captures();
    while (reply_n && !(want & R_STATE)) {           /* after the state they speak of */
        int i = reply_head;
        if (replies[i].problem) {
            gen·__·DSO510_Problem p = gen·__·DSO510_Problem·new((gen·__·DSO510_Problem_Code)replies[i].code);
            if (!gen·DSO510Link·Actor0·Start·send_DSO510_Problem(p, conn)) break;
        } else {
            gen·__·DSO510_Done p = gen·__·DSO510_Done·new(0);
            gen·__·DSO510_Done·set_action(&p, (gen·__·DSO510_Done_Action)replies[i].code);
            if (!gen·DSO510Link·Actor0·Start·send_DSO510_Done(p, replies[i].file_number, conn)) break;          /* header FileNumber */
        }
        reply_head = (uint8_t)((reply_head + 1) % REPLY_N);
        reply_n--;
    }
}

/* ---------------------------------------------------------------- the sample stream */

static uint32_t stream_index, stream_gap, stream_sent, stream_dropped;
static gen·__·DSO510_StreamScale stream_scale;
static uint8_t stream_scale_pending;

static void stream_reset(void) { stream_index = stream_gap = stream_sent = stream_dropped = 0; stream_scale_pending = 0; }

int remote_streaming(void) { return sub.rate != 0; }

void remote_stream_scale(uint32_t rate_hz, int vdiv, int probe_x10, int coupling_dc, int zero_code) {
    (void)rate_hz;
    gen·__·DSO510_Scale s = gen·__·DSO510_Scale·new(0);
    gen·__·DSO510_Scale·set_volts_div(&s, (gen·__·VoltsDiv)vdiv);
    gen·__·DSO510_Scale·set_probe(&s, (gen·__·Probe)probe_x10);
    gen·__·DSO510_Scale·set_coupling(&s, (gen·__·CouplingAcDc)coupling_dc);
    gen·__·DSO510_Scale·set_zero_code(&s, (uint8_t)zero_code);
    stream_scale = gen·__·DSO510_StreamScale·from_u64(gen·__·DSO510_StreamScale·DEFAULT);
    gen·__·DSO510_StreamScale·set_rate(&stream_scale, (gen·__·DSO510_StreamRate)sub.rate);
    gen·__·DSO510_StreamScale·set_scale(&stream_scale, s);
    stream_scale_pending = 1;
}

int remote_stream_busy(void) { return samples_flying; }

uint32_t remote_stream_push(const uint8_t *s, const uint8_t *fine, uint32_t n) {
    if (!sub.rate || conn == NULL) return n;                 /* no stream: nothing to keep */
    if (samples_flying) return 0;
    if (stream_gap) {                                        /* the gap is told before what follows it */
        gen·__·LostSamples p = gen·__·LostSamples·from_u64(gen·__·LostSamples·DEFAULT);
        gen·__·LostSamples·set_count(&p, stream_gap);
        if (!gen·DSO510Link·Actor0·Start·send_LostSamples(p, stream_index - stream_gap, conn)) return 0;     /* header SampleIndex */
        stream_gap = 0;
    }
    if (stream_scale_pending) {
        if (!gen·DSO510Link·Actor0·Start·send_DSO510_StreamScale(stream_scale, conn)) return 0;
        stream_scale_pending = 0;
    }
    if (n == 0) return 0;
    if (n > gen·__·DSO510_Samples·samples·ARRAY_LEN_MAX) n = gen·__·DSO510_Samples·samples·ARRAY_LEN_MAX;
    samples_pack.samples.values = (uint8_t *)(uintptr_t)s;   /* read in place: no copy */
    samples_pack.samples.length = samples_pack.samples.size = (int32_t)n;
    samples_pack.samples_some = true;
    pack_fine(&samples_pack.fine, fine, (int)n);
    samples_pack.fine_some = fine != 0;
    if (!gen·DSO510Link·Actor0·Start·send_DSO510_Samples(&samples_pack, stream_index, conn)) return 0;     /* header SampleIndex */
    samples_flying = 1;
    stream_index += n;
    stream_sent += n;
    return n;
}

void remote_stream_lost(uint32_t n) {
    if (!sub.rate) return;
    stream_index += n;
    stream_gap += n;
    stream_dropped += n;
}

void remote_stream_stats(uint32_t *sent, uint32_t *dropped) { *sent = stream_sent; *dropped = stream_dropped; }

void remote_stop_stream(void) {
    if (!sub.rate) return;
    sub.rate = 0;
    hk->stream_stop();                                       /* the client is told by find_changes() */
}

/* ---------------------------------------------------------------- frames */

int remote_holds(const uint8_t *buf) { return frame_flying && frame_pack.samples.values == buf; }
int remote_frame_busy(void) { return frame_flying; }

/* x in decimal units ( x * scale, rounded ), held within +-max. */
static int32_t decimal_units(float x, float scale, int32_t max) {
    float u = x * scale;
    if (u >= (float)max) return max;
    if (u <= (float)-max) return -max;
    return (int32_t)(u < 0 ? u - 0.5f : u + 0.5f);
}
static gen·__·DSO510_Volts volts(float v) { return (gen·__·DSO510_Volts)decimal_units(v, 1e4f, gen·__·DSO510_Volts·MAX); }

/* A capture: each subscriber part goes when its former one has left. */
void remote_frame(const uint8_t *rec, int n, const capmeta_t *m, const meas_t *meas, float vpc) {
    if (conn == NULL || sub.rate || n <= 0 || n > gen·__·DSO510_Frame·samples·ARRAY_LEN_MAX) return;
    if (sub.frames && !frame_flying) {
        pack_frame(&frame_pack, rec, n, m);
        if (gen·DSO510Link·Actor0·Start·send_DSO510_Frame(&frame_pack, conn)) frame_flying = 1;
    }

    if (!sub.measurements || meas_flying) return;
    float v[MEAS_NUM];
    uint32_t some = 0;
    for (int k = 0; k < MEAS_NUM; k++) {
        int unit = 0;
        if (meas_value(meas, k, vpc, (float)m->zero_code, &v[k], &unit)) some |= 1u << k;
    }
    /* What follows from the others goes not: the receiver derives period, negative duty, widths and peak to peak. */
#define HAS(k) (some & (1u << (k)))
    gen·__·DSO510_Timing timing = gen·__·DSO510_Timing·from_u64(gen·__·DSO510_Timing·DEFAULT);
    if (HAS(MEAS_FREQ)) gen·__·DSO510_Timing·set_frequency_hz(&timing, v[MEAS_FREQ]);
    if (HAS(MEAS_DUTY_P)) gen·__·DSO510_Timing·set_duty_percent(&timing, (gen·__·Percent)decimal_units(v[MEAS_DUTY_P], 10.0f, gen·__·Percent·MAX));
    gen·__·DSO510_Extremes extremes = gen·__·DSO510_Extremes·from_u64(gen·__·DSO510_Extremes·DEFAULT);
    if (HAS(MEAS_MAX)) gen·__·DSO510_Extremes·set_max_v(&extremes, volts(v[MEAS_MAX]));
    if (HAS(MEAS_MIN)) gen·__·DSO510_Extremes·set_min_v(&extremes, volts(v[MEAS_MIN]));
    gen·__·DSO510_Levels levels = gen·__·DSO510_Levels·from_u64(gen·__·DSO510_Levels·DEFAULT);
    if (HAS(MEAS_AMPL)) gen·__·DSO510_Levels·set_amplitude_v(&levels, (gen·__·DSO510_VoltsSpan)decimal_units(v[MEAS_AMPL], 1e4f, gen·__·DSO510_VoltsSpan·MAX));
    if (HAS(MEAS_AVG)) gen·__·DSO510_Levels·set_average_v(&levels, volts(v[MEAS_AVG]));
    gen·__·DSO510_Measurements·init(&meas_pack);
    meas_pack.timing = timing;
    meas_pack.extremes = extremes;
    meas_pack.levels = levels;
    meas_pack.rms_v = HAS(MEAS_RMS) ? volts(v[MEAS_RMS]) : gen·__·DSO510_Measurements·rms_v·NULL;
#undef HAS
    if (gen·DSO510Link·Actor0·Start·send_DSO510_Measurements(&meas_pack, conn)) meas_flying = 1;
}

/* ---------------------------------------------------------------- commands */

/* A group of settings from the client: applied ( packs.c ), then reported as it is now. */
static void on_horizontal(gen·__·DSO510_Horizontal p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    chg |= apply_horizontal(st, p);
    want |= R_HORIZONTAL;
}

static void on_vertical(gen·__·DSO510_Vertical p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    const int level = st->trig_level;
    chg |= apply_vertical(st, p);
    want |= R_VERTICAL;
    if (st->trig_level != level) want |= R_TRIGGER;   /* the level stays at its voltage, so its code has moved */
}

static void on_trigger(gen·__·DSO510_Trigger p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    chg |= apply_trigger(st, p);
    want |= R_TRIGGER;
}

static void on_generator(gen·__·DSO510_Generator *p, const gen·DSO510Link·ActualFrequency32 *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)h; (void)c; (void)a;
    apply_generator(&st->gen, p);
    chg |= CHG_GEN | CHG_GENPAGE | CHG_BARS;
    want |= R_GENERATOR;
}

static void on_panel(gen·__·DSO510_Panel p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    apply_panel(st, p);
    chg |= CHG_MEAS | CHG_MENU;
    want |= R_PANEL;
}

static void on_logic(gen·__·DSO510_Logic p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    apply_logic(st, p);
    want |= R_LOGIC;
}

/* Only the fields present change; subscribing sends the present values. */
static void on_subscription(gen·__·DSO510_Subscription p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    static const uint32_t rates[] = {1000, 2000, 5000, 10000, 20000, 50000, 100000, 200000, 500000};
    want |= R_SUB;
    if (gen·__·DSO510_Subscription·frames_hasValue(&p)) {
        sub.frames = gen·__·DSO510_Subscription·frames(&p);
        if (sub.frames) chg |= ACT_REMOTE_REFRAME;
    }
    if (gen·__·DSO510_Subscription·measurements_hasValue(&p)) {
        sub.measurements = gen·__·DSO510_Subscription·measurements(&p);
        if (sub.measurements) chg |= ACT_REMOTE_REFRAME;
    }
    if (gen·__·DSO510_Subscription·settings_hasValue(&p)) {
        sub.settings = gen·__·DSO510_Subscription·settings(&p);
        if (sub.settings) want |= R_SETTINGS;
    }
    if (gen·__·DSO510_Subscription·health_hasValue(&p)) {
        sub.health = gen·__·DSO510_Subscription·health(&p);
        if (sub.health) want |= R_HEALTH;
    }
    if (!gen·__·DSO510_Subscription·samples_hasValue(&p)) return;
    int rate = limit((int)gen·__·DSO510_Subscription·samples(&p), 0, 9);
    remote_stop_stream();                       /* a rate starts the stream anew */
    if (!rate) {                                /* captures are back */
        if (sub.frames || sub.measurements) chg |= ACT_REMOTE_REFRAME;
        return;
    }
    stream_reset();
    sub.rate = (uint8_t)rate;
    if (hk->stream_start(rates[rate - 1])) {
        sub.rate = 0;
        remote_problem(PROB_BUSY);
    }
}

static void on_get_state(gen·__·GetState *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    want |= R_STATE;
    chg |= ACT_REMOTE_REFRAME;
}
static void on_auto_set(gen·__·AutoSet *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (sub.rate) remote_problem(PROB_BUSY); else chg |= ACT_AUTOSET;
}
static void on_auto_zero(gen·__·AutoZero *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (sub.rate) remote_problem(PROB_BUSY); else chg |= ACT_AUTOZERO;
}
static void on_save_capture(gen·__·SaveCapture *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (capfiles_is_open()) remote_problem(PROB_DRIVE_BUSY);
    else if (sub.rate) remote_problem(PROB_BUSY);
    else chg |= ACT_SAVE;
}
static void on_save_settings(gen·__·SaveSettings *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (capfiles_is_open()) remote_problem(PROB_DRIVE_BUSY); else chg |= ACT_REMOTE_SAVECFG;
}
static void on_reset_settings(gen·__·ResetSettings *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    remote_stop_stream();
    state_defaults(st);
    chg |= CHG_TIME | CHG_FE | CHG_GEN | CHG_SCREEN;
    want |= R_STATE;
    remote_done(DONE_RESET_SETTINGS, 0);
}
static void on_power_off(gen·__·PowerOff *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) { (void)p; (void)c; (void)a; chg |= ACT_POWEROFF; }

static void on_press_key(gen·__·DSO510_PressKey p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    int key = (int)gen·__·DSO510_PressKey·key(&p);
    if (key < 0 || key >= NUM_KEYS || key_n == 8) return;
    keys[(key_head + key_n++) % 8] = (kev_t){(uint8_t)(gen·__·DSO510_PressKey·press(&p) ? KEV_LONG : KEV_SHORT), (uint8_t)key};
}

static void on_beep(gen·__·Beep p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)c; (void)a;
    hk->beep((uint32_t)limit(gen·__·Beep·duration_ms(&p), 10, 2000));
}

/* The file a command means, from its header; 0 - none: there is no file 0. */
static int selected(const gen·DSO510Link·FileNumber *h) { return h ? gen·DSO510Link·FileNumber·file_number(*h) : 0; }

static void on_list(gen·__·ListCaptures *p, const gen·DSO510Link·FileNumber *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    list_below = (uint16_t)selected(h);
    want |= R_CAPTURES;
}

static void on_read_capture(gen·__·ReadCapture *p, const gen·DSO510Link·FileNumber *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    uint32_t size = 0;
    if (data_flying || capfiles_is_open()) { remote_problem(PROB_DRIVE_BUSY); return; }
    int num = selected(h);
    int r = capfiles_open(num, &size);
    if (r) { remote_problem(r > 0 ? PROB_NO_SUCH_FILE : PROB_DRIVE_ERROR); return; }
    if (size > 8192u /* MAX_CAPTURE_BYTES */) { capfiles_close(); remote_problem(PROB_DRIVE_ERROR); return; }
    data_left = size;
    if (gen·DSO510Link·Actor0·Start·send_CaptureData(&data_pack, (uint16_t)num, conn)) data_flying = 1;
    else { capfiles_close(); remote_problem(PROB_BUSY); }
}

static void on_delete_capture(gen·__·DeleteCapture *p, const gen·DSO510Link·FileNumber *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (capfiles_is_open()) { remote_problem(PROB_DRIVE_BUSY); return; }
    delete_num = (uint16_t)selected(h);
    chg |= ACT_REMOTE_DELETE;
}

static void on_update_firmware(gen·__·DSO510_UpdateFirmware *p, const gen·DSO510Link·ImageCrc *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    updating = 0;
    if (h == NULL || update_finish(gen·DSO510Link·ImageCrc·crc32(*h))) { remote_problem(PROB_BAD_IMAGE); return; }
    remote_stop_stream();
    remote_done(DONE_UPDATE, 0);
    chg |= ACT_REMOTE_UPDATE;
}

static void on_update_page(gen·__·DSO510_UpdatePage *p, const gen·DSO510Link·ImageCrc *h, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    updating = 0;
    if (webfile_receiving()) {
        int r = WEBFILE_BAD;
        if (h) r = webfile_commit(gen·DSO510Link·ImageCrc·crc32(*h));
        else webfile_abort();
        page_fail = !r ? PAGE_OK : r == WEBFILE_BAD ? PROB_BAD_PAGE : PROB_DRIVE_ERROR;
        hk->page_end(page_fail);
    }
    if (page_fail == PAGE_OK) remote_done(DONE_PAGE, 0);
    else remote_problem((uint8_t)page_fail);
    page_fail = PROB_BAD_PAGE;
}

/* The keys of the network are made and dropped only by who holds the instrument: over the cable. */
static void on_pair(gen·__·DSO510_Pair *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (link_on != LINK_USB) { remote_problem(PROB_USB_ONLY); return; }
    if (net_link() == NET_NO_MODULE || net_link() == NET_NO_MEMORY) { remote_problem(PROB_NO_NETWORK); return; }
    if (paired_flying) { remote_problem(PROB_BUSY); return; }
    if (net_pair(paired_pack.instrument, paired_pack.secret)) { remote_problem(PROB_CLIENTS_FULL); return; }
    paired_pack.instrument_some = paired_pack.secret_some = true;
    if (gen·DSO510Link·Actor0·Start·send_DSO510_Paired(&paired_pack, conn)) paired_flying = 1;
    want |= R_NETWORK;
}
static void on_unpair(gen·__·DSO510_Unpair *p, gen·DSO510Link·Connection *c, gen·DSO510Link·Actor0 *a) {
    (void)p; (void)c; (void)a;
    if (link_on != LINK_USB) { remote_problem(PROB_USB_ONLY); return; }
    net_unpair();
    want |= R_NETWORK;
}

/* ---------------------------------------------------------------- the file fields of the packs */

/* The length is promised before the bytes: a read error is made up with zeros, not broken off. */
static ptrdiff_t file_read(void *ctx, uint8_t *dst, size_t len) {
    (void)ctx;
    if (len > data_left) len = data_left;
    int n = capfiles_read(dst, (uint32_t)len);
    if (n <= 0) { memset(dst, 0, len); n = (int)len; }
    data_left -= (uint32_t)n;
    return n;
}
static void file_drop(void *ctx) { (void)ctx; capfiles_close(); }

static const char *image_write(void *ctx, const uint8_t *bytes, size_t len) {
    (void)ctx;
    update_write(bytes, (uint32_t)len);             /* a failure is remembered: update_finish() refuses */
    return NULL;
}

static adhoc·connection·receiver·chunked·Sink image_dst(void) {       /* into the staging flash */
    static const adhoc·connection·receiver·chunked·Sink·Vtbl vtbl = {image_write, NULL, NULL};
    update_begin();
    updating = 1;
    return (adhoc·connection·receiver·chunked·Sink){&vtbl, NULL};
}

/* A new page goes to the drive as it comes: what goes wrong is told when the whole of it is in. */
static const char *page_write(void *ctx, const uint8_t *bytes, size_t len) {
    (void)ctx;
    if (webfile_receiving()) {
        int r = webfile_append(bytes, (uint32_t)len);
        if (r) {
            page_fail = r == WEBFILE_FULL ? PROB_DRIVE_FULL : PROB_DRIVE_ERROR;
            hk->page_end(page_fail);
        }
        page_ms = millis();
    }
    return NULL;
}

static adhoc·connection·receiver·chunked·Sink page_dst(void) {        /* into a file on the drive */
    static const adhoc·connection·receiver·chunked·Sink·Vtbl vtbl = {page_write, NULL, NULL};
    updating = 1;
    page_fail = PROB_DRIVE_BUSY;
    if (!volume_held()) {
        remote_stop_stream();                       /* writing the drive takes time: the ring would overflow */
        if (!hk->page_begin()) {
            if (!webfile_create()) page_fail = PAGE_OK;
            else hk->page_end(page_fail = PROB_DRIVE_ERROR);
        }
    }
    page_ms = millis();
    return (adhoc·connection·receiver·chunked·Sink){&vtbl, NULL};
}

/* The generated code takes and gives the file fields by the file functions of the library, at a path of its own for
   each pack. The chip has no file system and the build leaves those functions out: these are they. */
adhoc·connection·transmitter·chunked·TxRead adhoc·connection·transmitter·chunked·TxRead·file(const char *path, uint64_t *len) {
    static const adhoc·connection·transmitter·chunked·TxRead·Vtbl vtbl = {file_read, file_drop};
    (void)path;                                     /* CaptureData: the file open on the volume */
    *len = data_left;
    return (adhoc·connection·transmitter·chunked·TxRead){.vtbl = &vtbl, .ctx = NULL};
}

adhoc·connection·receiver·chunked·Sink adhoc·connection·receiver·chunked·Sink·file(const char *path) {
    static const char page[] = "/user/data/DSO510_UpdatePage";   /* the other one is UpdateFirmware's, a longer path */
    return memcmp(path, page, sizeof page) == 0 ? page_dst() : image_dst();
}

bool adhoc·os·file·exists(const char *path) { (void)path; return true; }   /* CaptureData is sent with a file open */

void remote_drop_upload(void) {
    if (!webfile_receiving()) return;
    webfile_abort();
    hk->page_end(page_fail = PROB_BUSY);
}

/* ---------------------------------------------------------------- session and loop */

void remote_init(const remote_hooks_t *h) {
    hk = h;
    st = h->st;
    adhoc·collections·UIntList·init(&captures_pack.files, 0);
    gen·__·DSO510_Frame·init(&frame_pack);
    gen·__·DSO510_Samples·init(&samples_pack);
    gen·__·CaptureData·init(&data_pack);
    gen·__·DSO510_Paired·init(&paired_pack);
#define ON(name, f) gen·DSO510Link·Actor0·Start·on_receive_d·##name##·add(f)
    ON(DSO510_Horizontal, on_horizontal);
    ON(DSO510_Vertical, on_vertical);
    ON(DSO510_Trigger, on_trigger);
    ON(DSO510_Generator, on_generator);
    ON(DSO510_Panel, on_panel);
    ON(DSO510_Logic, on_logic);
    ON(DSO510_Subscription, on_subscription);
    ON(GetState, on_get_state);
    ON(AutoSet, on_auto_set);
    ON(AutoZero, on_auto_zero);
    ON(SaveCapture, on_save_capture);
    ON(SaveSettings, on_save_settings);
    ON(ResetSettings, on_reset_settings);
    ON(PowerOff, on_power_off);
    ON(DSO510_PressKey, on_press_key);
    ON(Beep, on_beep);
    ON(ListCaptures, on_list);
    ON(ReadCapture, on_read_capture);
    ON(DeleteCapture, on_delete_capture);
    ON(DSO510_UpdateFirmware, on_update_firmware);
    ON(DSO510_UpdatePage, on_update_page);
    ON(DSO510_Pair, on_pair);
    ON(DSO510_Unpair, on_unpair);
#undef ON
#define SENT(name, f) gen·DSO510Link·Actor0·Start·on_serialize_d·##name##·add(f)
    SENT(DSO510_Frame, sent_frame);
    SENT(DSO510_Generator, sent_generator);
    SENT(DSO510_Measurements, sent_meas);
    SENT(DSO510_Samples, sent_samples);
    SENT(Captures, sent_captures);
    SENT(CaptureData, sent_data);
    SENT(DSO510_Paired, sent_paired);
    SENT(DSO510_Problem, sent_problem);
    net_on_yield(say_taken);
#undef SENT
}

static void open_session(void) {
    conn = gen·DSO510Link·Connection·new(4U);                      /* [SendQueue(16)] */
    adhoc·Connection·External before = gen·DSO510Link·Connection·set_ext_connection(conn, (adhoc·Connection·External){&ext_vtbl, &session});
    adhoc·Connection·External·release(&before);
    if (link_on == LINK_USB) {
        usbd_cdc_tx_drop();                                         /* nothing of a former session follows the id */
        adhoc·connection·receiver·Receiver·init(&rx_stream, gen·DSO510Link·Receiver·init_host(&rx_host, conn), gen·DSO510Link·Receiver·ID_BYTES, NULL);
        adhoc·connection·transmitter·Transmitter·init(&tx_stream, gen·DSO510Link·Connection·as_txhost(conn));
        sink = gen·DSO510Link·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&rx_stream));
        source = gen·DSO510Link·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx_stream));
        lead = 1;
        lead_ms = millis();
    } else {
        void *room;
        adhoc·connection·receiver·Receiver *receiver = adhoc·connection·receiver·Receiver·boxed_room(sizeof(gen·DSO510Link·Receiver), &room);
        adhoc·connection·receiver·Receiver·init(receiver, gen·DSO510Link·Receiver·init_host((gen·DSO510Link·Receiver *)room, conn), gen·DSO510Link·Receiver·ID_BYTES, NULL);
        adhoc·connection·receiver·Receiver·set_keys(receiver, NULL);
        adhoc·connection·transmitter·Transmitter *transmitter = adhoc·connection·transmitter·Transmitter·boxed(gen·DSO510Link·Connection·as_txhost(gen·DSO510Link·Connection·retain(conn)));
        adhoc·connection·transmitter·Transmitter·set_keys(transmitter, NULL);
        sink = gen·DSO510Link·Connection·chain_sink(adhoc·connection·receiver·Receiver·into_box(receiver));
        source = gen·DSO510Link·Connection·chain_source(adhoc·connection·transmitter·Transmitter·into_box(transmitter, release_host));
        lead = 0;
    }
    broken = 0;
    sent_ms = millis();
    want = 0;
    reply_n = key_n = 0;
    take_state();
    gen·DSO510Link·Connection·on_open(conn);
}

static void close_session(void) {
    remote_stop_stream();
    memset(&sub, 0, sizeof sub);                             /* the next client subscribes anew */
    gen·DSO510Link·Connection *c = conn;
    conn = NULL;
    gen·DSO510Link·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink);                              /* lets rx_host and its reference of the connection go */
    adhoc·BytesSrc·drop(&source);
    if (link_on == LINK_USB) usbd_cdc_tx_drop();             /* nothing more of this session is sent */
    adhoc·Connection·External before = gen·DSO510Link·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·DSO510Link·Connection·release(c);
    capfiles_close();
    remote_drop_upload();
    page_fail = PROB_BAD_PAGE;
    updating = 0;
    frame_flying = meas_flying = samples_flying = captures_flying = data_flying = paired_flying = gen_flying = 0;
    memset(paired_pack.secret, 0, sizeof paired_pack.secret);
    link_on = LINK_NONE;
    want = 0;
    reply_n = key_n = 0;
}

/* The serializer writes a group of fixed fields in one piece and gives nothing into a shorter span: the largest one
   is 21 bytes (Measurements). */
#define TX_SPAN_MIN 128u

/* Bytes from the transmitter straight into the USB FIFO: the record is copied once. On the network they are
   sealed into a record of the module's buffer. */
static void pump_tx(void) {
    if (link_on == LINK_NET) {
        if (net_transmit(source)) sent_ms = millis();       /* only bytes that went count: else no Pulse_ */
        return;
    }
    bytefifo_t *f = usbd_cdc_txfifo();
    if (lead) {                                             /* nothing goes before the id of the link */
        const uint8_t id = gen·DSO510Link·Connection·MUX_ID;
        if (millis() - lead_ms <= LEAD_MS || !bf_write(f, &id, 1)) return;       /* <= : a whole LEAD_MS */
        lead = 0;
        usbd_cdc_kick();
    }
    uint32_t total = 0;
    while (total < 8192u) {                                 /* bounded: the main loop has other work */
        uint32_t room;
        uint8_t *p = bf_reserve(f, &room);
        ptrdiff_t n;
        if (room >= TX_SPAN_MIN) {
            n = adhoc·BytesSrc·read(source, p, room);
            if (n <= 0) break;
            bf_commit(f, (uint32_t)n);
        } else {                                            /* the end of the ring: too short a span */
            uint8_t tmp[TX_SPAN_MIN];
            if (bf_space(f) < sizeof tmp) break;
            n = adhoc·BytesSrc·read(source, tmp, sizeof tmp);
            if (n <= 0) break;
            bf_write(f, tmp, (uint32_t)n);
        }
        total += (uint32_t)n;
        sent_ms = millis();
        usbd_cdc_kick();
    }
}

static int in_poll;

/* Another client, or the cable, takes the instrument: the console on the network hears why before it is let go. */
static void say_taken(void) {
    if (!conn || link_on != LINK_NET || broken) return;
    gen·__·DSO510_Problem p = gen·__·DSO510_Problem·new((gen·__·DSO510_Problem_Code)PROB_TAKEN);
    if (!gen·DSO510Link·Actor0·Start·send_DSO510_Problem(p, conn)) return;
    farewell_sent = 0;
    for (uint32_t t0 = millis(); !farewell_sent && net_ready() && millis() - t0 < 100u; ) {
        pump_tx();                                          /* what is queued before it goes first */
        WDT_CMD = 0xAAAA;
    }
}

static void send_pulse(void) {
    if (pulse_ms && millis() - sent_ms >= pulse_ms) {
        sent_ms = millis();
        conn->transmitter.pulse = true;
    }
}

static int link_alive(void) {
    if (link_on == LINK_USB) return usbd_cdc_open() && usbd_cdc_session() == session;
    return net_ready() && net_session() == session;
}

void remote_idle(void) {
    if (!conn || in_poll || broken || !link_alive()) return;
    in_poll = 1;
    send_pulse();
    pump_tx();
    in_poll = 0;
}

uint32_t remote_poll(uint32_t gen_actual_mhz) {
    in_poll = 1;
    gen_mhz = gen_actual_mhz;
    net_poll();
    if (webfile_receiving() && millis() - page_ms > PAGE_STALL_MS) broken = 1;
    /* A session begins only at the host's signal. The opening of the port whose session has ended - for input the
       parser rejected, or a suspend of the bus - gets no other one: until the program opens the port again the port is
       as if it were closed. */
    const int served = conn != NULL && link_on == LINK_USB && !broken;
    int usb = usbd_cdc_open() && usbd_configured()          /* a pulled cable only suspends */
              && (served || usbd_cdc_session() != usb_served);
    if (usb && net_ready()) net_yield();                    /* the cable wins */
    int link = usb ? LINK_USB : net_ready() ? LINK_NET : LINK_NONE;
    uint32_t now = usb ? usbd_cdc_session() : net_session();
    if (conn && (link != link_on || now != session || broken)) {
        if (broken && link_on == LINK_NET) { net_drop(); link = usb ? LINK_USB : LINK_NONE; }
        close_session();
    }
    if (link != LINK_NONE && !conn) {
        session = now;
        link_on = (uint8_t)link;
        if (usb) {
            usb_served = now;
            usbd_cdc_rx_skip();                             /* what a former client left unread */
        }
        open_session();
    }
    if (conn) {
        if (link_on == LINK_NET) net_receive(sink, &broken);
        else {
            /* parsed where they lie in the FIFO of the port. About 4 KB a pass: a firmware image comes this way */
            for (uint32_t got = 0, n = 0; got < 4096u && !broken; got += n) {
                const uint8_t *bytes = usbd_cdc_rx_peek(&n);
                if (!n || usbd_cdc_session() != session) break;  /* a new opening: these may be its bytes */
                if (n > 512u) n = 512u;
                if (!adhoc·BytesDst·on_bytes(sink, bytes, n)) broken = 1;
                usbd_cdc_rx_consume(n);
            }
        }
        find_changes();
        send_reports();
        send_pulse();
        pump_tx();
    }
    if ((conn == NULL || link_on != LINK_USB) && usbd_cdc_session() == usb_served) {
        uint32_t n;                                         /* the session of this opening is over: read and dropped */
        usbd_cdc_rx_peek(&n);
        if (n) usbd_cdc_rx_consume(n);
    }
    uint32_t r = chg;
    chg = 0;
    in_poll = 0;
    return r;
}

int remote_connected(void) { return conn != NULL ? link_on : 0; }
int remote_updating(void) { return updating; }

unsigned remote_subscribed(void) {
    if (conn == NULL) return 0;
    return (sub.frames ? REMOTE_FRAMES : 0u) | (sub.measurements ? REMOTE_MEASUREMENTS : 0u) |
           (sub.settings ? REMOTE_SETTINGS : 0u) | (sub.rate ? REMOTE_STREAM : 0u);
}

int remote_take_key(kev_t *ev) {
    if (!key_n) return 0;
    *ev = keys[key_head];
    key_head = (uint8_t)((key_head + 1) % 8);
    key_n--;
    return 1;
}
