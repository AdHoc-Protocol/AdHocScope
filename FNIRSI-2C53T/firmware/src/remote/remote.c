/*
 * The protocol session on the Scope side ( common/protocol/AdHocScope.cs, connection FNIRSI2C53TLink ), see remote.h.
 *
 * The port carries a plain stream. A session starts when the transport opens it: LEAD_MS later the instrument sends
 * one byte, the id of the link, and from then on packs follow back to back, both ways, with nothing around them. The
 * host cannot resynchronize, so input the parser rejects ends the session: nothing more is sent or taken until the
 * transport closes it and opens the next.
 *
 * Two contexts meet here. The transport ( the USB shell task ) receives, watches and sends; the input task applies
 * what a client asked for, as it applies keys. Between them: `pending`, the reply queue and `want`, each touched
 * in a critical section. The instrument itself is remote_device.h.
 */
#include "remote.h"

#include <string.h>

#include "FreeRTOS.h"
#include "task.h"

#include "gen/FNIRSI2C53TLink/Actor0.h"
#include "gen/FNIRSI2C53TLink/Connection.h"
#include "lib/adhoc/connection/receiver/receiver.h"
#include "lib/adhoc/connection/transmitter/transmitter.h"
#include "fw_loader.h"
#include "remote_device.h"
#include "remote_hooks.h"

/* ---------------------------------------------------------------- memory */

/* The connection, its send queue and the handler lists come from the firmware's one heap: the lists when a
 * computer opens the port for the first time ( they stay ), the rest with each session. The receiver and the
 * transmitter are static. A session is opened only
 * if what the rest of the firmware may still ask the heap for is left to it: a sector buffer of the settings store
 * is the largest.
 * Measured at the fullest in the 32-bit virtual instrument: the first session 3568 bytes, a later one 2384 ( the
 * lists and what else stays are already taken ). The finer parts of an averaged record ( 2 KB, `fine` ) stay too:
 * one limit for every session refused all of them after an averaged one. */
#define SESSION_FIRST 4096u
#define SESSION_NEXT  2816u
#define HEAP_SPARE    (4096u + 512u)
static uint8_t listening;               /* the handler lists are made */

/* ---------------------------------------------------------------- the connection */

static gen·FNIRSI2C53TLink·Connection *conn;
static gen·FNIRSI2C53TLink·Receiver rx_host;
static adhoc·connection·receiver·Receiver rx_stream;
static adhoc·connection·transmitter·Transmitter tx_stream;
#define LEAD_MS      50u                /* from the start of a session to its first byte: the host empties its buffers */
static bool lead;                       /* the session still owes its first byte, the id of the link */
static uint32_t opened_ms;              /* when the session started */
static adhoc·BytesDst sink;             /* received bytes go here */
static adhoc·BytesSrc source;           /* bytes to send come from here */
static uint8_t broken;
static uint32_t session;
static uint32_t pulse_ms, sent_ms;      /* a line silent for pulse_ms carries Pulse_ */

/* What the instrument changes by itself is looked for this often: the transport's passes come far more often than
   that while frames are going. */
#define LOOK_MS      10u
static uint32_t looked_ms;

static uint32_t now_ms(void) { return (uint32_t)xTaskGetTickCount() * portTICK_PERIOD_MS; }

/* The connection sees the port as its External. It is static: no reference counts, and nothing to wake - the
   transport polls. */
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
static adhoc·Connection·External·Weak ext_downgrade(void *ctx) { return (adhoc·Connection·External·Weak){ &ext_vtbl, ctx }; }
static adhoc·Connection·External ext_upgrade(void *ctx) { return (adhoc·Connection·External){ &ext_vtbl, ctx }; }

/* ---------------------------------------------------------------- what is to be sent */

enum {
    R_INFO = 1, R_HEALTH = 2, R_HORIZONTAL = 4, R_CH1 = 8, R_CH2 = 16, R_TRIGGER = 32, R_GENERATOR = 64,
    R_METER = 128, R_PANEL = 256, R_SUB = 512, R_SLOTS = 1024, R_WAVE = 2048, R_BACKLIGHT = 4096,
    R_SETTINGS = R_INFO | R_HORIZONTAL | R_CH1 | R_CH2 | R_TRIGGER | R_GENERATOR | R_METER | R_PANEL | R_WAVE |
                 R_BACKLIGHT,
    R_STATE = R_SETTINGS | R_HEALTH | R_SUB | R_SLOTS,
};
static volatile uint32_t want;

static void ask(uint32_t bits)
{
    taskENTER_CRITICAL();
    want |= bits;
    taskEXIT_CRITICAL();
}

static void told(uint32_t bits)
{
    taskENTER_CRITICAL();
    want &= ~bits;
    taskEXIT_CRITICAL();
}

/* What the client has subscribed to. */
static struct { uint8_t frames, meter, settings, health; } sub;

/* While a client is subscribed to what the screen would show, the screen is not drawn; a key brings it back for
   the rest of the session. */
static volatile uint8_t screen_kept;

bool remote_dark(void) { return conn != NULL && !screen_kept && (sub.frames || sub.meter || sub.settings); }

bool remote_takes_frames(void) { return conn != NULL && (sub.frames || rd_zeroing()); }

bool remote_keep_screen(void)
{
    if (!remote_dark()) return false;
    screen_kept = 1;
    return true;
}

/* Replies: Done ( problem 0 ) or Problem, in the order they happened. */
#define REPLY_N 8
static struct { uint8_t problem, code; } replies[REPLY_N];
static uint8_t reply_head, reply_n;

static void reply(uint8_t problem, uint8_t code)
{
    taskENTER_CRITICAL();
    if (conn != NULL && reply_n < REPLY_N) {
        uint8_t i = (uint8_t)((reply_head + reply_n++) % REPLY_N);
        replies[i].problem = problem;
        replies[i].code = code;
    }
    taskEXIT_CRITICAL();
}

#define DONE_METER_AUTO 0
#define DONE_SAVE       1
#define DONE_UPDATE     2
#define DONE_INSTALL    3
#define DONE_RESET      4
#define DONE_ZERO       5
static void done(uint8_t action) { reply(0, action); }
static void problem(int code) { reply(1, (uint8_t)code); }

/* ---------------------------------------------------------------- what the input task is to apply */

enum { DO_METER_AUTO = 1, DO_SAVE = 2, DO_POWER_OFF = 4, DO_RESET = 8, DO_WAVE = 16, DO_BACKLIGHT = 32, DO_ZERO = 64 };

typedef struct {
    rd_horizontal_t horizontal;
    rd_vertical_t vertical[2];
    rd_trigger_t trigger;
    rd_generator_t generator;
    rd_meter_t meter;
    rd_panel_t panel;
    uint8_t backlight;
    uint8_t actions;
} pending_t;
static pending_t pending;
static uint8_t wave_in[RD_WAVE_POINTS];     /* DO_WAVE: kept aside of pending_t, which is copied onto a task's stack */
static gen·__·FNIRSI2C53T_GeneratorWave wave_pack;
static uint8_t wave_flying;
static volatile uint8_t meter_auto_running;
static uint8_t install_due;              /* an InstallFirmware is accepted: it is done, whatever the link does */
static uint32_t install_at;              /* when, while the link stands: 0 - its Done is not queued yet */
static uint8_t install_slot;
static uint32_t zero_session;            /* whom the running AutoZero answers */

/* ---------------------------------------------------------------- the settings groups as packs */

static int32_t clamp(int32_t v, int32_t lo, int32_t hi) { return v < lo ? lo : v > hi ? hi : v; }

/* x in decimal units of 1 / scale, rounded, held within [lo, hi]. */
static int32_t units(float x, float scale, int32_t lo, int32_t hi)
{
    float u = x * scale;
    if (u >= (float)hi) return hi;
    if (u <= (float)lo) return lo;
    return (int32_t)(u < 0 ? u - 0.5f : u + 0.5f);
}

static gen·__·FNIRSI2C53T_Horizontal horizontal_now(void)
{
    rd_horizontal_t v;
    rd_horizontal(&v);
    gen·__·FNIRSI2C53T_Horizontal p = gen·__·FNIRSI2C53T_Horizontal·from_u64(gen·__·FNIRSI2C53T_Horizontal·DEFAULT);
    gen·__·FNIRSI2C53T_Horizontal·set_time_base(&p, v.time_base);
    gen·__·FNIRSI2C53T_Horizontal·set_trigger_column(&p, clamp(v.trigger_column, gen·__·FNIRSI2C53T_Horizontal·trigger_column·MIN,
                                                   gen·__·FNIRSI2C53T_Horizontal·trigger_column·MAX));
    gen·__·FNIRSI2C53T_Horizontal·set_acquire(&p, (gen·__·FNIRSI2C53T_AcquireMode)v.acquire);
    return p;
}

static gen·__·FNIRSI2C53T_Vertical vertical_now(uint8_t channel)
{
    rd_vertical_t v;
    rd_vertical(channel, &v);
    gen·__·FNIRSI2C53T_Vertical p = gen·__·FNIRSI2C53T_Vertical·from_u64(gen·__·FNIRSI2C53T_Vertical·DEFAULT);
    gen·__·FNIRSI2C53T_Vertical·set_channel(&p, (gen·__·TwoChannels)channel);
    gen·__·FNIRSI2C53T_Vertical·set_enabled(&p, v.enabled);
    gen·__·FNIRSI2C53T_Vertical·set_Range(&p, v.range);
    gen·__·FNIRSI2C53T_Vertical·set_coupling(&p, (gen·__·CouplingDcAc)v.coupling);
    gen·__·FNIRSI2C53T_Vertical·set_probe(&p, (gen·__·Probe)v.probe);
    gen·__·FNIRSI2C53T_Vertical·set_input(&p, (gen·__·FNIRSI2C53T_InputKind)v.input);
    return p;
}

static gen·__·FNIRSI2C53T_Trigger trigger_now(void)
{
    rd_trigger_t v;
    rd_trigger(&v);
    gen·__·FNIRSI2C53T_Trigger p = gen·__·FNIRSI2C53T_Trigger·from_u64(gen·__·FNIRSI2C53T_Trigger·DEFAULT);
    gen·__·FNIRSI2C53T_Trigger·set_mode(&p, (gen·__·BasicTriggerMode)v.mode);
    gen·__·FNIRSI2C53T_Trigger·set_edge(&p, (gen·__·Edge)v.edge);
    gen·__·FNIRSI2C53T_Trigger·set_source(&p, (gen·__·TwoChannels)v.source);
    gen·__·FNIRSI2C53T_Trigger·set_level(&p, v.level);
    gen·__·FNIRSI2C53T_Trigger·set_running(&p, v.running);
    return p;
}

static gen·__·FNIRSI2C53T_Generator generator_now(uint32_t *actual_mhz)
{
    rd_generator_t v;
    float actual;
    rd_generator(&v, &actual);
    *actual_mhz = (uint32_t)units(actual, 1000.0f, 0, 2000000000);
    gen·__·FNIRSI2C53T_Generator p = gen·__·FNIRSI2C53T_Generator·from_u64(gen·__·FNIRSI2C53T_Generator·DEFAULT);
    gen·__·FNIRSI2C53T_Generator·set_on(&p, v.on);
    gen·__·FNIRSI2C53T_Generator·set_waveform(&p, (gen·__·FNIRSI2C53T_Waveform)v.waveform);
    gen·__·FNIRSI2C53T_Generator·set_frequency_hz(&p, (gen·__·FNIRSI2C53T_Hertz)units(v.frequency, 10.0f, 0, gen·__·FNIRSI2C53T_Generator·frequency_hz·MAX));
    gen·__·FNIRSI2C53T_Generator·set_amplitude_v(&p, (gen·__·FNIRSI2C53T_GeneratorVolts)units(v.amplitude, 100.0f, 0, gen·__·FNIRSI2C53T_Generator·amplitude_v·MAX));
    gen·__·FNIRSI2C53T_Generator·set_offset_v(&p, (gen·__·FNIRSI2C53T_GeneratorVolts)units(v.offset, 100.0f, gen·__·FNIRSI2C53T_Generator·offset_v·MIN,
                                                                   gen·__·FNIRSI2C53T_Generator·offset_v·MAX));
    gen·__·FNIRSI2C53T_Generator·set_duty_percent(&p, (uint8_t)clamp(v.duty, 10, 90));
    return p;
}

static gen·__·FNIRSI2C53T_Meter meter_now(void)
{
    rd_meter_t v;
    rd_meter(&v);
    gen·__·FNIRSI2C53T_Meter p = gen·__·FNIRSI2C53T_Meter·from_u64(gen·__·FNIRSI2C53T_Meter·DEFAULT);
    gen·__·FNIRSI2C53T_Meter·set_mode(&p, (gen·__·FNIRSI2C53T_MeterMode)v.mode);
    gen·__·FNIRSI2C53T_Meter·set_view(&p, (gen·__·FNIRSI2C53T_MeterView)v.view);
    gen·__·FNIRSI2C53T_Meter·set_hold(&p, v.hold);
    gen·__·FNIRSI2C53T_Meter·set_relative(&p, v.relative);
    return p;
}

static gen·__·FNIRSI2C53T_Panel panel_now(void)
{
    rd_panel_t v;
    rd_panel(&v);
    gen·__·FNIRSI2C53T_Panel p = gen·__·FNIRSI2C53T_Panel·from_u64(gen·__·FNIRSI2C53T_Panel·DEFAULT);
    gen·__·FNIRSI2C53T_Panel·set_mode(&p, (gen·__·FNIRSI2C53T_DeviceMode)v.mode);
    gen·__·FNIRSI2C53T_Panel·set_view(&p, (gen·__·FNIRSI2C53T_ScopeView)v.view);
    gen·__·FNIRSI2C53T_Panel·set_active(&p, (gen·__·TwoChannels)v.active);
    gen·__·FNIRSI2C53T_Panel·set_math(&p, v.math);
    gen·__·FNIRSI2C53T_Panel·set_math_op(&p, (gen·__·FNIRSI2C53T_MathOp)v.math_op);
    gen·__·FNIRSI2C53T_Panel·set_persistence(&p, v.persistence);
    gen·__·FNIRSI2C53T_Panel·set_bars(&p, (gen·__·FNIRSI2C53T_Bars)v.bars);
    gen·__·FNIRSI2C53T_Panel·set_theme(&p, (gen·__·FNIRSI2C53T_Theme)v.theme);
    gen·__·FNIRSI2C53T_Panel·set_auto_off(&p, (gen·__·FNIRSI2C53T_AutoOff)v.auto_off);
    gen·__·FNIRSI2C53T_Panel·set_startup(&p, (gen·__·FNIRSI2C53T_StartupMode)v.startup);
    return p;
}

static gen·__·MeterSubscription sub_now(void)
{
    gen·__·MeterSubscription p = gen·__·MeterSubscription·from_u64(gen·__·MeterSubscription·DEFAULT);
    gen·__·MeterSubscription·set_frames(&p, sub.frames);
    gen·__·MeterSubscription·set_meter(&p, sub.meter);
    gen·__·MeterSubscription·set_settings(&p, sub.settings);
    gen·__·MeterSubscription·set_health(&p, sub.health);
    return p;
}

/* ---------------------------------------------------------------- the packs sent in place */

/* The queue reads these where they are: each is not touched while its flag is set. */
static gen·__·FNIRSI2C53T_Info info_pack;
static gen·__·FNIRSI2C53T_Health health_pack;
static gen·__·FNIRSI2C53T_Frame frame_pack;
static gen·__·FNIRSI2C53T_MeterReading reading_pack;
static gen·__·FNIRSI2C53T_FirmwareSlots slots_pack;
static uint8_t info_flying, health_flying, frame_flying, reading_flying, slots_flying;

static rd_info_t info;                  /* the lists of info_pack point into it */
static uint8_t *samples;                /* and those of frame_pack into these: CH1, CH2 ( the transport's scratch ) */
static int8_t *fine;                    /* their finer parts: from the RTOS heap once the FPGA averages */

static uint32_t frame_generation, reading_update;

static void sent_info(const gen·__·FNIRSI2C53T_Info *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a) { (void)p; (void)c; (void)a; info_flying = 0; }
static void sent_health(const gen·__·FNIRSI2C53T_Health *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a) { (void)p; (void)c; (void)a; health_flying = 0; }
static void sent_frame(const gen·__·FNIRSI2C53T_Frame *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a) { (void)p; (void)c; (void)a; frame_flying = 0; }
static void sent_reading(const gen·__·FNIRSI2C53T_MeterReading *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a) { (void)p; (void)c; (void)a; reading_flying = 0; }
static void sent_wave(const gen·__·FNIRSI2C53T_GeneratorWave *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a) { (void)p; (void)c; (void)a; wave_flying = 0; }
static void sent_slots(const gen·__·FNIRSI2C53T_FirmwareSlots *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a) { (void)p; (void)c; (void)a; slots_flying = 0; }

/* ---------------------------------------------------------------- change detection */

/* What the client has: a group goes again when it differs, whoever changed it ( keys or commands ). */
static struct {
    gen·__·FNIRSI2C53T_Horizontal horizontal;
    gen·__·FNIRSI2C53T_Vertical vertical[2];
    gen·__·FNIRSI2C53T_Trigger trigger;
    gen·__·FNIRSI2C53T_Generator generator;
    uint32_t actual_mhz;
    gen·__·FNIRSI2C53T_Meter meter;
    gen·__·FNIRSI2C53T_Panel panel;
    gen·__·FNIRSI2C53T_Backlight backlight;
    uint32_t wave_version;
    gen·__·MeterSubscription sub;
    rd_health_t health;                         /* Info: the last one sent is `info` itself */
} have;
static uint16_t usb_stalls, usb_heals, have_stalls, have_heals;
static uint32_t info_checked_ms;

static bool health_differs(const rd_health_t *h)
{
    /* The uptime alone is no change, and the battery reading wanders by a few millivolts. */
    int32_t d = (int32_t)h->battery_mv - (int32_t)have.health.battery_mv;
    return d > 20 || d < -20 || h->battery_percent != have.health.battery_percent ||
           h->charging != have.health.charging || h->critical != have.health.critical ||
           usb_stalls != have_stalls || usb_heals != have_heals;
}

static void find_changes(uint32_t now)
{
    if (sub_now().Value != have.sub.Value) ask(R_SUB);
    if (sub.health) {
        rd_health_t h;
        rd_health(&h);
        if (health_differs(&h)) ask(R_HEALTH);
    }
    if (!sub.settings || rd_zeroing()) return;
    uint32_t mhz;
    uint32_t bits = 0;
    if (horizontal_now().Value != have.horizontal.Value) bits |= R_HORIZONTAL;
    if (vertical_now(0).Value != have.vertical[0].Value) bits |= R_CH1;
    if (vertical_now(1).Value != have.vertical[1].Value) bits |= R_CH2;
    if (trigger_now().Value != have.trigger.Value) bits |= R_TRIGGER;
    if (generator_now(&mhz).Value != have.generator.Value || mhz != have.actual_mhz) bits |= R_GENERATOR;
    if (meter_now().Value != have.meter.Value) bits |= R_METER;
    if (panel_now().Value != have.panel.Value) bits |= R_PANEL;
    if (rd_backlight() != have.backlight.percent) bits |= R_BACKLIGHT;
    if (rd_wave(NULL) != have.wave_version) bits |= R_WAVE;
    if (now - info_checked_ms >= 500u) {                     /* calibration tables: rare changes, some arithmetic */
        rd_info_t i;
        memset(&i, 0, sizeof i);
        rd_info(&i);
        info_checked_ms = now;
        if (memcmp(&i, &info, sizeof i) != 0) bits |= R_INFO;
    }
    if (bits) ask(bits);
}

/* ---------------------------------------------------------------- sending */

/* A group the queue has no room for stays marked and goes later, with the values of that moment. */
#define SEND_GROUP(bit, send, value, keep)                        \
    if (want & (bit)) {                                           \
        const __typeof__(value) p = value;                        \
        told(bit);                                                \
        if (send(p, conn)) keep = p;                              \
        else ask(bit);                                            \
    }

static void send_info(void)
{
    if (!(want & R_INFO) || info_flying) return;
    told(R_INFO);
    memset(&info, 0, sizeof info);
    rd_info(&info);
    gen·__·FNIRSI2C53T_Info·set_captures(&info_pack, info.captures);
    gen·__·FNIRSI2C53T_Info·set_own_fpga(&info_pack, info.own_fpga);
    gen·__·FNIRSI2C53T_Info·set_spectrum(&info_pack, info.spectrum);
    for (int k = 0; k < 2; k++) {
        adhoc·collections·FloatList *list = k ? &info_pack.ch2_volts_per_code : &info_pack.ch1_volts_per_code;
        list->values = info.volts_per_code[k];
        list->length = list->size = RD_RANGES;
    }
    info_pack.ch1_volts_per_code_some = info_pack.ch2_volts_per_code_some = true;
    info_pack.sample_rate_hz.values = info.sample_rate_hz;
    info_pack.sample_rate_hz.length = info_pack.sample_rate_hz.size = RD_TIMEBASES;
    info_pack.sample_rate_hz_some = true;
    gen·__·FNIRSI2C53T_Info·set_calibration_values(&info_pack, info.calibration, RD_RANGES);
    for (int k = 0; k < 2; k++) {
        adhoc·collections·UShortList *list = k ? &info_pack.ch2_zero : &info_pack.ch1_zero;
        list->values = info.zero_q4[k];
        list->length = list->size = RD_RANGES;
    }
    info_pack.ch1_zero_some = info_pack.ch2_zero_some = true;
    if (!gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Info(&info_pack, conn)) { ask(R_INFO); return; }
    info_flying = 1;
}

static void send_health(void)
{
    if (!(want & R_HEALTH) || health_flying) return;
    told(R_HEALTH);
    rd_health_t h;
    rd_health(&h);
    health_pack.uptime_s = h.uptime_s;
    health_pack.usb_stalls = usb_stalls;
    health_pack.usb_heals = usb_heals;
    health_pack.battery = (gen·__·BatteryVolts)clamp(h.battery_mv, 0, gen·__·FNIRSI2C53T_Health·battery·MAX);   /* 1 mV units */
    gen·__·FNIRSI2C53T_Health·set_battery_percent(&health_pack, (uint8_t)clamp(h.battery_percent, 0, 100));
    gen·__·FNIRSI2C53T_Health·set_charging(&health_pack, h.charging);
    gen·__·FNIRSI2C53T_Health·set_critical(&health_pack, h.critical);
    if (!gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Health(&health_pack, conn)) { ask(R_HEALTH); return; }
    health_flying = 1;
    have.health = h;
    have_stalls = usb_stalls;
    have_heals = usb_heals;
}

static void send_generator(void)
{
    if (!(want & R_GENERATOR)) return;
    uint32_t mhz;
    gen·__·FNIRSI2C53T_Generator p = generator_now(&mhz);
    told(R_GENERATOR);
    if (!gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Generator(p, mhz, conn)) { ask(R_GENERATOR); return; }  /* header GeneratorActual */
    have.generator = p;
    have.actual_mhz = mhz;
}

static void send_wave(void)
{
    if (!(want & R_WAVE) || wave_flying) return;
    told(R_WAVE);
    have.wave_version = rd_wave(wave_pack.table);
    wave_pack.table_some = true;
    if (!gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_GeneratorWave(&wave_pack, conn)) { ask(R_WAVE); return; }
    wave_flying = 1;
}

static void send_slots(void)
{
    if (!(want & R_SLOTS) || slots_flying) return;
    told(R_SLOTS);
    rd_slots_t s;
    rd_slots(&s);
    slots_pack.size_a = s.size_a;
    slots_pack.crc_a = s.crc_a;
    slots_pack.size_b = s.size_b;
    slots_pack.crc_b = s.crc_b;
    if (!gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_FirmwareSlots(&slots_pack, conn)) { ask(R_SLOTS); return; }
    slots_flying = 1;
}

static void send_frame(void)
{
    if (!sub.frames || frame_flying || rd_zeroing()) return;
    if (fine == NULL && rd_fine_expected() && xPortGetFreeHeapSize() >= 2u * RD_RECORD + HEAP_SPARE)
        fine = pvPortMalloc(2u * RD_RECORD);
    rd_capture_t c;
    uint8_t *s[2] = { samples, samples + RD_RECORD };
    int8_t *f[2] = { fine, fine ? fine + RD_RECORD : NULL };
    if (!rd_capture(&c, s, f, &frame_generation)) return;

    gen·__·FNIRSI2C53T_Acquisition *a = &frame_pack.acquisition;
    a->sample_rate_hz = c.sample_rate_hz;
    gen·__·FNIRSI2C53T_Acquisition·set_acquire(a, (gen·__·FNIRSI2C53T_AcquireMode)c.acquire);
    gen·__·FNIRSI2C53T_Acquisition·set_trigger_mode(a, (gen·__·BasicTriggerMode)c.trigger_mode);
    gen·__·FNIRSI2C53T_Acquisition·set_edge(a, (gen·__·Edge)c.edge);
    gen·__·FNIRSI2C53T_Acquisition·set_source(a, (gen·__·TwoChannels)c.source);
    a->level = c.level;
    gen·__·FNIRSI2C53T_Frame·set__skipped(&frame_pack, c.skipped);
    if (c.triggered) gen·__·FNIRSI2C53T_Acquisition·set_trigger_index(a, c.trigger_index);
    else gen·__·FNIRSI2C53T_Acquisition·trigger_index_to_null(a);
    frame_pack.acquisition_some = true;

    for (int k = 0; k < 2; k++) {
        gen·__·FNIRSI2C53T_Scale scale = gen·__·FNIRSI2C53T_Scale·new(0);
        gen·__·FNIRSI2C53T_Scale·set_Range(&scale, c.ch[k].range);
        gen·__·FNIRSI2C53T_Scale·set_probe(&scale, (gen·__·Probe)c.ch[k].probe);
        gen·__·FNIRSI2C53T_Scale·set_coupling(&scale, (gen·__·CouplingDcAc)c.ch[k].coupling);
        gen·__·FNIRSI2C53T_Scale·set_volts_per_code(&scale, c.ch[k].volts_per_code);
        gen·__·FNIRSI2C53T_Scale·set_input(&scale, (gen·__·FNIRSI2C53T_InputKind)c.ch[k].input);
        if (c.ch[k].zero_q4) gen·__·FNIRSI2C53T_Scale·set_zero(&scale, (uint16_t)clamp(c.ch[k].zero_q4, 16, 4064));
        else gen·__·FNIRSI2C53T_Scale·zero_to_null(&scale);
        adhoc·collections·UByteList *bytes = k ? &frame_pack.ch2_samples : &frame_pack.ch1_samples;
        adhoc·collections·ByteList *frac = k ? &frame_pack.ch2_fine : &frame_pack.ch1_fine;
        bytes->values = s[k];
        bytes->length = bytes->size = RD_RECORD;
        frac->values = f[k];
        frac->length = frac->size = RD_RECORD;
        if (k) {
            frame_pack._ch2 = scale;
            frame_pack._ch2_some = frame_pack.ch2_samples_some = c.ch[1].on;
            frame_pack.ch2_fine_some = c.ch[1].on && c.ch[1].fine;
        } else {
            frame_pack._ch1 = scale;
            frame_pack._ch1_some = frame_pack.ch1_samples_some = c.ch[0].on;
            frame_pack.ch1_fine_some = c.ch[0].on && c.ch[0].fine;
        }
    }
    if (gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Frame(&frame_pack, conn)) frame_flying = 1;
}

static void send_reading(void)
{
    if (!sub.meter || reading_flying) return;
    rd_reading_t r;
    if (!rd_reading(&r, &reading_update)) return;
    gen·__·FNIRSI2C53T_MeterReading *p = &reading_pack;
    gen·__·FNIRSI2C53T_MeterReading·set_mode(p, (gen·__·FNIRSI2C53T_MeterMode)r.mode);
    gen·__·FNIRSI2C53T_MeterReading·set_result(p, (gen·__·FNIRSI2C53T_MeterReading_Result)r.result);
    gen·__·FNIRSI2C53T_MeterReading·set_unit(p, (gen·__·FNIRSI2C53T_Unit)r.unit);
    gen·__·FNIRSI2C53T_MeterReading·set_decimals(p, r.decimals);
    if (r.has_value) gen·__·FNIRSI2C53T_MeterReading·set_value(p, r.value);
    else gen·__·FNIRSI2C53T_MeterReading·value_to_null(p);
    if (r.has_reference) gen·__·FNIRSI2C53T_MeterReading·set_reference(p, r.reference);
    else gen·__·FNIRSI2C53T_MeterReading·reference_to_null(p);
    gen·__·FNIRSI2C53T_MeterReading·set_ac(p, r.ac);
    gen·__·FNIRSI2C53T_MeterReading·set_auto_range(p, r.auto_range);
    gen·__·FNIRSI2C53T_MeterReading·set_hold(p, r.hold);
    if (gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_MeterReading(p, conn)) reading_flying = 1;
    else reading_update = 0;                                    /* this one again */
}

static void send_replies(void)
{
    while (reply_n && !(want & R_STATE)) {                       /* after the state they speak of */
        uint8_t i = reply_head;
        if (replies[i].problem) {
            gen·__·FNIRSI2C53T_Problem p = gen·__·FNIRSI2C53T_Problem·new((gen·__·FNIRSI2C53T_Problem_Code)replies[i].code);
            if (!gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Problem(p, conn)) break;
        } else {
            gen·__·FNIRSI2C53T_Done p = gen·__·FNIRSI2C53T_Done·new(0);
            gen·__·FNIRSI2C53T_Done·set_action(&p, (gen·__·FNIRSI2C53T_Done_Action)replies[i].code);
            if (!gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Done(p, conn)) break;
            if (replies[i].code == DONE_INSTALL) {
                install_at = now_ms() + 200u;                    /* time for the reply to leave */
                if (!install_at) install_at = 1;
            }
        }
        taskENTER_CRITICAL();
        reply_head = (uint8_t)((reply_head + 1) % REPLY_N);
        reply_n--;
        taskEXIT_CRITICAL();
    }
}

static void send_reports(bool look)
{
    if (rd_zeroing()) {         /* the settings are the measurement's own until it ends: nothing of them is told */
        send_health();
        send_replies();
        return;
    }
    send_info();
    send_health();
    SEND_GROUP(R_HORIZONTAL, gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Horizontal, horizontal_now(), have.horizontal)
    SEND_GROUP(R_CH1, gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Vertical, vertical_now(0), have.vertical[0])
    SEND_GROUP(R_CH2, gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Vertical, vertical_now(1), have.vertical[1])
    SEND_GROUP(R_TRIGGER, gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Trigger, trigger_now(), have.trigger)
    send_generator();
    send_wave();
    SEND_GROUP(R_METER, gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Meter, meter_now(), have.meter)
    SEND_GROUP(R_PANEL, gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Panel, panel_now(), have.panel)
    SEND_GROUP(R_BACKLIGHT, gen·FNIRSI2C53TLink·Actor0·Start·send_FNIRSI2C53T_Backlight, gen·__·FNIRSI2C53T_Backlight·new(rd_backlight()), have.backlight)
    send_slots();
    SEND_GROUP(R_SUB, gen·FNIRSI2C53TLink·Actor0·Start·send_MeterSubscription, sub_now(), have.sub)    /* the last: the answer is whole */
    send_replies();
    send_frame();
    if (look) send_reading();                   /* a snapshot of the meter's reading is taken to see whether it is new */
}

/* ---------------------------------------------------------------- commands ( the transport's context ) */

static void on_get_state(gen·__·GetState *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)p; (void)c; (void)a;
    ask(R_STATE);
}

/* Only the fields present change; subscribing sends the present values. */
static void on_subscription(gen·__·MeterSubscription p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    uint32_t bits = R_SUB;
    if (gen·__·MeterSubscription·frames_hasValue(&p)) {
        sub.frames = gen·__·MeterSubscription·frames(&p);
        if (sub.frames) frame_generation = 0;                    /* the capture on screen, too */
        rd_hurry(sub.frames);
    }
    if (gen·__·MeterSubscription·meter_hasValue(&p)) {
        sub.meter = gen·__·MeterSubscription·meter(&p);
        if (sub.meter) reading_update = 0;
    }
    if (gen·__·MeterSubscription·settings_hasValue(&p)) {
        sub.settings = gen·__·MeterSubscription·settings(&p);
        if (sub.settings) bits |= R_SETTINGS;
    }
    if (gen·__·MeterSubscription·health_hasValue(&p)) {
        sub.health = gen·__·MeterSubscription·health(&p);
        if (sub.health) bits |= R_HEALTH;
    }
    ask(bits);
}

/* A field present in a newer command replaces the older one, the others stay. */
#define TAKE(to, from, flag, field) \
    if ((from).has & (flag)) { (to).field = (from).field; (to).has |= (flag); }

static void on_horizontal(gen·__·FNIRSI2C53T_Horizontal p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_horizontal_t v = { 0 };
    if (gen·__·FNIRSI2C53T_Horizontal·time_base_hasValue(&p)) { v.has |= RD_H_TIME_BASE; v.time_base = gen·__·FNIRSI2C53T_Horizontal·time_base(&p); }
    if (gen·__·FNIRSI2C53T_Horizontal·trigger_column_hasValue(&p)) { v.has |= RD_H_COLUMN; v.trigger_column = gen·__·FNIRSI2C53T_Horizontal·trigger_column(&p); }
    if (gen·__·FNIRSI2C53T_Horizontal·acquire_hasValue(&p)) { v.has |= RD_H_ACQUIRE; v.acquire = (uint8_t)gen·__·FNIRSI2C53T_Horizontal·acquire(&p); }
    taskENTER_CRITICAL();
    TAKE(pending.horizontal, v, RD_H_TIME_BASE, time_base)
    TAKE(pending.horizontal, v, RD_H_COLUMN, trigger_column)
    TAKE(pending.horizontal, v, RD_H_ACQUIRE, acquire)
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_vertical(gen·__·FNIRSI2C53T_Vertical p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_vertical_t v = { 0 };
    uint8_t k = (uint8_t)gen·__·FNIRSI2C53T_Vertical·channel(&p) ? 1 : 0;
    v.channel = k;
    if (gen·__·FNIRSI2C53T_Vertical·enabled_hasValue(&p)) { v.has |= RD_V_ENABLED; v.enabled = gen·__·FNIRSI2C53T_Vertical·enabled(&p); }
    if (gen·__·FNIRSI2C53T_Vertical·Range_hasValue(&p)) { v.has |= RD_V_RANGE; v.range = gen·__·FNIRSI2C53T_Vertical·Range(&p); }
    if (gen·__·FNIRSI2C53T_Vertical·coupling_hasValue(&p)) { v.has |= RD_V_COUPLING; v.coupling = (uint8_t)gen·__·FNIRSI2C53T_Vertical·coupling(&p); }
    if (gen·__·FNIRSI2C53T_Vertical·probe_hasValue(&p)) { v.has |= RD_V_PROBE; v.probe = (uint8_t)gen·__·FNIRSI2C53T_Vertical·probe(&p); }
    if (gen·__·FNIRSI2C53T_Vertical·input_hasValue(&p)) { v.has |= RD_V_INPUT; v.input = (uint8_t)gen·__·FNIRSI2C53T_Vertical·input(&p); }
    taskENTER_CRITICAL();
    pending.vertical[k].channel = k;
    TAKE(pending.vertical[k], v, RD_V_ENABLED, enabled)
    TAKE(pending.vertical[k], v, RD_V_RANGE, range)
    TAKE(pending.vertical[k], v, RD_V_COUPLING, coupling)
    TAKE(pending.vertical[k], v, RD_V_PROBE, probe)
    TAKE(pending.vertical[k], v, RD_V_INPUT, input)
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_trigger(gen·__·FNIRSI2C53T_Trigger p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_trigger_t v = { 0 };
    if (gen·__·FNIRSI2C53T_Trigger·mode_hasValue(&p)) { v.has |= RD_T_MODE; v.mode = (uint8_t)gen·__·FNIRSI2C53T_Trigger·mode(&p); }
    if (gen·__·FNIRSI2C53T_Trigger·edge_hasValue(&p)) { v.has |= RD_T_EDGE; v.edge = (uint8_t)gen·__·FNIRSI2C53T_Trigger·edge(&p); }
    if (gen·__·FNIRSI2C53T_Trigger·source_hasValue(&p)) { v.has |= RD_T_SOURCE; v.source = (uint8_t)gen·__·FNIRSI2C53T_Trigger·source(&p); }
    if (gen·__·FNIRSI2C53T_Trigger·level_hasValue(&p)) { v.has |= RD_T_LEVEL; v.level = gen·__·FNIRSI2C53T_Trigger·level(&p); }
    if (gen·__·FNIRSI2C53T_Trigger·running_hasValue(&p)) { v.has |= RD_T_RUNNING; v.running = gen·__·FNIRSI2C53T_Trigger·running(&p); }
    taskENTER_CRITICAL();
    TAKE(pending.trigger, v, RD_T_MODE, mode)
    TAKE(pending.trigger, v, RD_T_EDGE, edge)
    TAKE(pending.trigger, v, RD_T_SOURCE, source)
    TAKE(pending.trigger, v, RD_T_LEVEL, level)
    TAKE(pending.trigger, v, RD_T_RUNNING, running)
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_generator(gen·__·FNIRSI2C53T_Generator p, const gen·FNIRSI2C53TLink·ActualFrequency32 *h, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)h; (void)c; (void)a;
    rd_generator_t v = { 0 };
    if (gen·__·FNIRSI2C53T_Generator·on_hasValue(&p)) { v.has |= RD_G_ON; v.on = gen·__·FNIRSI2C53T_Generator·on(&p); }
    if (gen·__·FNIRSI2C53T_Generator·waveform_hasValue(&p)) { v.has |= RD_G_WAVEFORM; v.waveform = (uint8_t)gen·__·FNIRSI2C53T_Generator·waveform(&p); }
    if (gen·__·FNIRSI2C53T_Generator·frequency_hz_hasValue(&p)) { v.has |= RD_G_FREQUENCY; v.frequency = (float)gen·__·FNIRSI2C53T_Generator·frequency_hz(&p) / 10.0f; }
    if (gen·__·FNIRSI2C53T_Generator·amplitude_v_hasValue(&p)) { v.has |= RD_G_AMPLITUDE; v.amplitude = (float)gen·__·FNIRSI2C53T_Generator·amplitude_v(&p) / 100.0f; }
    if (gen·__·FNIRSI2C53T_Generator·offset_v_hasValue(&p)) { v.has |= RD_G_OFFSET; v.offset = (float)gen·__·FNIRSI2C53T_Generator·offset_v(&p) / 100.0f; }
    if (gen·__·FNIRSI2C53T_Generator·duty_percent_hasValue(&p)) { v.has |= RD_G_DUTY; v.duty = gen·__·FNIRSI2C53T_Generator·duty_percent(&p); }
    taskENTER_CRITICAL();
    TAKE(pending.generator, v, RD_G_ON, on)
    TAKE(pending.generator, v, RD_G_WAVEFORM, waveform)
    TAKE(pending.generator, v, RD_G_FREQUENCY, frequency)
    TAKE(pending.generator, v, RD_G_AMPLITUDE, amplitude)
    TAKE(pending.generator, v, RD_G_OFFSET, offset)
    TAKE(pending.generator, v, RD_G_DUTY, duty)
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_wave(gen·__·FNIRSI2C53T_GeneratorWave *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    if (!p->table_some) return;
    taskENTER_CRITICAL();
    memcpy(wave_in, p->table, sizeof wave_in);
    pending.actions |= DO_WAVE;
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_backlight(gen·__·FNIRSI2C53T_Backlight p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    taskENTER_CRITICAL();
    pending.backlight = gen·__·FNIRSI2C53T_Backlight·percent(&p);
    pending.actions |= DO_BACKLIGHT;
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_meter(gen·__·FNIRSI2C53T_Meter p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_meter_t v = { 0 };
    if (gen·__·FNIRSI2C53T_Meter·mode_hasValue(&p)) { v.has |= RD_M_MODE; v.mode = (uint8_t)gen·__·FNIRSI2C53T_Meter·mode(&p); }
    if (gen·__·FNIRSI2C53T_Meter·view_hasValue(&p)) { v.has |= RD_M_VIEW; v.view = (uint8_t)gen·__·FNIRSI2C53T_Meter·view(&p); }
    if (gen·__·FNIRSI2C53T_Meter·hold_hasValue(&p)) { v.has |= RD_M_HOLD; v.hold = gen·__·FNIRSI2C53T_Meter·hold(&p); }
    if (gen·__·FNIRSI2C53T_Meter·relative_hasValue(&p)) { v.has |= RD_M_RELATIVE; v.relative = gen·__·FNIRSI2C53T_Meter·relative(&p); }
    taskENTER_CRITICAL();
    TAKE(pending.meter, v, RD_M_MODE, mode)
    TAKE(pending.meter, v, RD_M_VIEW, view)
    TAKE(pending.meter, v, RD_M_HOLD, hold)
    TAKE(pending.meter, v, RD_M_RELATIVE, relative)
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_panel(gen·__·FNIRSI2C53T_Panel p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_panel_t v = { 0 };
#define GET(flag, field)                                                                              \
    if (gen·__·FNIRSI2C53T_Panel·##field##_hasValue(&p)) { v.has |= (flag); v.field = (uint8_t)gen·__·FNIRSI2C53T_Panel·##field(&p); }
    GET(RD_P_MODE, mode)
    GET(RD_P_VIEW, view)
    GET(RD_P_ACTIVE, active)
    GET(RD_P_MATH, math)
    GET(RD_P_MATH_OP, math_op)
    GET(RD_P_PERSISTENCE, persistence)
    GET(RD_P_BARS, bars)
    GET(RD_P_THEME, theme)
    GET(RD_P_AUTO_OFF, auto_off)
    GET(RD_P_STARTUP, startup)
#undef GET
    taskENTER_CRITICAL();
    TAKE(pending.panel, v, RD_P_MODE, mode)
    TAKE(pending.panel, v, RD_P_VIEW, view)
    TAKE(pending.panel, v, RD_P_ACTIVE, active)
    TAKE(pending.panel, v, RD_P_MATH, math)
    TAKE(pending.panel, v, RD_P_MATH_OP, math_op)
    TAKE(pending.panel, v, RD_P_PERSISTENCE, persistence)
    TAKE(pending.panel, v, RD_P_BARS, bars)
    TAKE(pending.panel, v, RD_P_THEME, theme)
    TAKE(pending.panel, v, RD_P_AUTO_OFF, auto_off)
    TAKE(pending.panel, v, RD_P_STARTUP, startup)
    taskEXIT_CRITICAL();
    rd_wake();
}

static void action(uint8_t bit)
{
    taskENTER_CRITICAL();
    pending.actions |= bit;
    taskEXIT_CRITICAL();
    rd_wake();
}

static void on_meter_auto(gen·__·FNIRSI2C53T_MeterAutoSelect *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)p; (void)c; (void)a;
    action(DO_METER_AUTO);
}

static void on_save_settings(gen·__·SaveSettings *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)p; (void)c; (void)a;
    action(DO_SAVE);
}

static void on_auto_zero(gen·__·AutoZero *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)p; (void)c; (void)a;
    action(DO_ZERO);
}

static void on_reset_settings(gen·__·ResetSettings *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)p; (void)c; (void)a;
    action(DO_RESET);
}

static void on_power_off(gen·__·PowerOff *p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)p; (void)c; (void)a;
    action(DO_POWER_OFF);
}

static void on_press_key(gen·__·FNIRSI2C53T_PressKey p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_press_key((uint8_t)gen·__·FNIRSI2C53T_PressKey·key(&p));
}

static void on_beep(gen·__·Beep p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_beep((uint32_t)clamp(gen·__·Beep·duration_ms(&p), 10, 2000));
}

/* ---------------------------------------------------------------- a firmware image
 *
 * The header ImageCheck precedes the pack: when the File field starts ( remote_image_dst() ) the receiver holds it,
 * and the loader is started with it; the handler tells how it ended.
 */
static int image_result = RD_BAD_IMAGE;

static const char *image_write(void *ctx, const uint8_t *bytes, size_t len)
{
    (void)ctx;
    if (image_result == RD_OK) rd_image_write(bytes, (uint32_t)len);   /* a failure shows at the end */
    return NULL;
}

adhoc·connection·receiver·chunked·Sink remote_image_dst(uint64_t len)
{
    static const adhoc·connection·receiver·chunked·Sink·Vtbl vtbl = { image_write, NULL, NULL };
    if (image_result == RD_OK) rd_image_abort();            /* one before this was lost on the way */
    gen·FNIRSI2C53TLink·ImageCheck check;
    image_result = !gen·FNIRSI2C53TLink·receiver·Header·get_ImageCheck(&rx_host.receiving_data.headers, &check) ||
                   len > FW_LOADER_IMAGE_MAX
                       ? RD_BAD_IMAGE
                       : rd_image_begin((uint32_t)len, gen·FNIRSI2C53TLink·ImageCheck·slot_crc32(check),
                                        gen·FNIRSI2C53TLink·ImageCheck·slot(check));
    return (adhoc·connection·receiver·chunked·Sink){ &vtbl, NULL };
}

static void on_update_firmware(gen·__·FNIRSI2C53T_UpdateFirmware *p, const gen·FNIRSI2C53TLink·ImageCheck *h, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)p; (void)h; (void)c; (void)a;
    int r = image_result == RD_OK ? rd_image_end() : image_result;
    image_result = RD_BAD_IMAGE;
    if (r != RD_OK) {
        problem(r);
        return;
    }
    ask(R_SLOTS);
    done(DONE_UPDATE);
}

static void on_install(gen·__·FNIRSI2C53T_InstallFirmware p, gen·FNIRSI2C53TLink·Connection *c, gen·FNIRSI2C53TLink·Actor0 *a)
{
    (void)c; (void)a;
    rd_slots_t s;
    rd_slots(&s);
    install_slot = (uint8_t)gen·__·FNIRSI2C53T_InstallFirmware·slot(&p) ? 1 : 0;
    if (!(install_slot ? s.size_b : s.size_a)) problem(RD_NO_IMAGE);
    else {
        install_due = 1;
        done(DONE_INSTALL);                                      /* installed once the reply is on its way */
    }
}

/* ---------------------------------------------------------------- the input task */

bool remote_apply(void)
{
    taskENTER_CRITICAL();
    pending_t p = pending;
    memset(&pending, 0, sizeof pending);
    uint32_t mine = session;
    taskEXIT_CRITICAL();

    uint32_t bits = 0;
    int r;
    bool applied = false;
    const uint32_t trigger_was = (uint32_t)trigger_now().Value;
    /* While the zero is measured the settings are not to be touched. */
    if (rd_zeroing() && (p.panel.has || p.meter.has || p.vertical[0].has || p.vertical[1].has || p.horizontal.has ||
                         p.trigger.has || p.generator.has ||
                         (p.actions & (DO_RESET | DO_SAVE | DO_METER_AUTO | DO_ZERO)))) {
        problem(RD_BUSY);
        p.panel.has = 0;
        p.meter.has = p.vertical[0].has = p.vertical[1].has = p.horizontal.has = p.trigger.has = p.generator.has = 0;
        p.actions &= (uint8_t)~(DO_RESET | DO_SAVE | DO_METER_AUTO | DO_ZERO);
    }
#define APPLY(cond, call, group)                        \
    if (cond) {                                         \
        applied = true;                                 \
        r = call;                                       \
        if (r != RD_OK && mine == session) problem(r);  \
        bits |= (group);                                \
    }
    if (p.actions & DO_RESET) {                     /* before the sets: a change asked for after it stands */
        rd_do_reset_settings();
        applied = true;
        bits |= R_SETTINGS & ~R_INFO;
    }
    APPLY(p.panel.has, rd_set_panel(&p.panel), R_PANEL)            /* first: it may change the mode */
    APPLY(p.meter.has, rd_set_meter(&p.meter), R_METER)
    APPLY(p.vertical[0].has, rd_set_vertical(&p.vertical[0]), R_CH1)
    APPLY(p.vertical[1].has, rd_set_vertical(&p.vertical[1]), R_CH2)
    APPLY(p.horizontal.has, rd_set_horizontal(&p.horizontal), R_HORIZONTAL)
    APPLY(p.trigger.has, rd_set_trigger(&p.trigger), R_TRIGGER)
    APPLY(p.generator.has, rd_set_generator(&p.generator), R_GENERATOR)
#undef APPLY
    if (p.actions & DO_WAVE) {
        rd_set_wave(wave_in);
        applied = true;
        bits |= R_WAVE;
    }
    if (p.actions & DO_BACKLIGHT) {
        rd_set_backlight(p.backlight);
        applied = true;
        bits |= R_BACKLIGHT;
    }
    if (applied) {
        /* A channel switched off hands the trigger source to the other one: the Trigger is told too, also to a
           client that has not subscribed to the settings. */
        if ((uint32_t)trigger_now().Value != trigger_was) bits |= R_TRIGGER;
        rd_do_changed();
        ask(bits);                                  /* the group as it is now, also when it did not change */
    }
    if (p.actions & DO_RESET) done(DONE_RESET);
    if (p.actions & DO_METER_AUTO) {
        r = rd_do_meter_auto();
        if (r == RD_OK) meter_auto_running = 1;
        else problem(r);
        applied = true;
    }
    if (meter_auto_running && !rd_meter_auto_running()) {
        meter_auto_running = 0;
        ask(R_METER);
        done(DONE_METER_AUTO);
        rd_do_changed();
    }
    if (p.actions & DO_SAVE) {
        r = rd_do_save_settings();
        if (r == RD_OK) done(DONE_SAVE);
        else problem(r);
        applied = true;
    }
    if (p.actions & DO_ZERO) {
        r = rd_zero_start();
        if (r == RD_OK) zero_session = mine;
        else if (mine == session) problem(r);
        applied = true;
    }
    if (rd_zeroing()) {                             /* goes on whether the client stays or not */
        applied = true;
        r = rd_zero_poll();
        if (r != RD_RUNNING) {
            rd_do_changed();
            if (zero_session == session) {
                ask(R_SETTINGS);                    /* the zeros, and the settings put back, before the reply */
                if (r == RD_OK) done(DONE_ZERO);
                else problem(r);
            }
        }
    }
    if (p.actions & DO_POWER_OFF) rd_do_power_off();
    return applied;
}

/* ---------------------------------------------------------------- session and loop */

static void set_up(void)                /* once */
{
    gen·__·FNIRSI2C53T_Info·init(&info_pack);
    const char *build = rd_build();             /* the pack is never dropped: it borrows the text */
    info_pack.build.ptr = (uint8_t *)(uintptr_t)build;
    info_pack.build.len = info_pack.build.cap = strlen(build);
    info_pack.build_some = true;
    gen·__·FNIRSI2C53T_Frame·init(&frame_pack);
    gen·__·FNIRSI2C53T_MeterReading·init(&reading_pack);
    gen·__·FNIRSI2C53T_GeneratorWave·init(&wave_pack);

#define ON(name, f) gen·FNIRSI2C53TLink·Actor0·Start·on_receive_d·##name##·add(f)
    ON(GetState, on_get_state);
    ON(MeterSubscription, on_subscription);
    ON(FNIRSI2C53T_Horizontal, on_horizontal);
    ON(FNIRSI2C53T_Vertical, on_vertical);
    ON(FNIRSI2C53T_Trigger, on_trigger);
    ON(FNIRSI2C53T_Generator, on_generator);
    ON(FNIRSI2C53T_Meter, on_meter);
    ON(FNIRSI2C53T_Panel, on_panel);
    ON(FNIRSI2C53T_GeneratorWave, on_wave);
    ON(FNIRSI2C53T_Backlight, on_backlight);
    ON(ResetSettings, on_reset_settings);
    ON(AutoZero, on_auto_zero);
    ON(FNIRSI2C53T_MeterAutoSelect, on_meter_auto);
    ON(SaveSettings, on_save_settings);
    ON(PowerOff, on_power_off);
    ON(FNIRSI2C53T_PressKey, on_press_key);
    ON(Beep, on_beep);
    ON(FNIRSI2C53T_UpdateFirmware, on_update_firmware);
    ON(FNIRSI2C53T_InstallFirmware, on_install);
#undef ON
#define SENT(name, f) gen·FNIRSI2C53TLink·Actor0·Start·on_serialize_d·##name##·add(f)
    SENT(FNIRSI2C53T_Info, sent_info);
    SENT(FNIRSI2C53T_Health, sent_health);
    SENT(FNIRSI2C53T_Frame, sent_frame);
    SENT(FNIRSI2C53T_MeterReading, sent_reading);
    SENT(FNIRSI2C53T_FirmwareSlots, sent_slots);
    SENT(FNIRSI2C53T_GeneratorWave, sent_wave);
#undef SENT
}

static void forget(void)
{
    memset(&sub, 0, sizeof sub);                                 /* the next client subscribes anew */
    screen_kept = 0;
    rd_hurry(false);
    memset(&pending, 0, sizeof pending);
    want = 0;
    reply_n = 0;
    info_flying = health_flying = frame_flying = reading_flying = slots_flying = wave_flying = 0;
    meter_auto_running = 0;
    install_due = 0;
    install_at = 0;
    image_result = RD_BAD_IMAGE;
    pulse_ms = 0;
}

bool remote_open(uint8_t *scratch)
{
    if (conn != NULL) remote_close();
    if (xPortGetFreeHeapSize() < (listening ? SESSION_NEXT : SESSION_FIRST) + HEAP_SPARE) return false;
    if (!listening) {
        set_up();
        listening = 1;
    }
    samples = scratch;
    forget();
    have.sub = sub_now();                        /* nothing to report until it asks or something changes */
    conn = gen·FNIRSI2C53TLink·Connection·new(4U);    /* [SendQueue(16)] */
    adhoc·Connection·External before = gen·FNIRSI2C53TLink·Connection·set_ext_connection(conn, (adhoc·Connection·External){ &ext_vtbl, &session });
    adhoc·Connection·External·release(&before);
    adhoc·connection·receiver·Receiver·init(&rx_stream,
        gen·FNIRSI2C53TLink·Receiver·init_host(&rx_host, conn), gen·FNIRSI2C53TLink·Receiver·ID_BYTES, 0);
    adhoc·connection·transmitter·Transmitter·init(&tx_stream, gen·FNIRSI2C53TLink·Connection·as_txhost(conn));
    sink = gen·FNIRSI2C53TLink·Connection·chain_sink(adhoc·connection·receiver·Receiver·as_bytes_dst(&rx_stream));
    source = gen·FNIRSI2C53TLink·Connection·chain_source(adhoc·connection·transmitter·Transmitter·as_bytes_src(&tx_stream));
    lead = true;
    broken = 0;
    session++;
    sent_ms = opened_ms = now_ms();
    looked_ms = sent_ms - LOOK_MS;
    gen·FNIRSI2C53TLink·Connection·on_open(conn);
    return true;
}

void remote_close(void)
{
    if (conn == NULL) return;
    gen·FNIRSI2C53TLink·Connection *c = conn;
    conn = NULL;
    session++;
    gen·FNIRSI2C53TLink·Connection·on_close(c);
    adhoc·BytesDst·drop(&sink);                                  /* rx_host goes with it, and its hold on c */
    adhoc·BytesSrc·drop(&source);
    adhoc·Connection·External before = gen·FNIRSI2C53TLink·Connection·set_ext_connection(c, adhoc·Connection·External·none());
    adhoc·Connection·External·release(&before);
    gen·FNIRSI2C53TLink·Connection·release(c);
    rd_image_abort();
    const uint8_t install = install_due;
    taskENTER_CRITICAL();
    forget();
    taskEXIT_CRITICAL();
    /* The client may have left as soon as it read Done: what it has asked for is still done. */
    if (install) (void)rd_image_install(install_slot);           /* success restarts the instrument */
}

bool remote_active(void) { return conn != NULL; }

bool remote_receive(const uint8_t *data, uint32_t len)
{
    if (conn == NULL) return true;
    if (!broken && !adhoc·BytesDst·on_bytes(sink, data, len)) broken = 1;
    return !broken;
}

void remote_poll(uint16_t stalls, uint16_t heals)
{
    if (conn == NULL || broken) return;
    uint32_t now = now_ms();
    usb_stalls = stalls;
    usb_heals = heals;
    if (install_at && (int32_t)(now - install_at) >= 0) {
        install_at = 0;
        install_due = 0;
        int r = rd_image_install(install_slot);                  /* success restarts the instrument */
        if (r != RD_OK) problem(r);
    }
    const bool look = now - looked_ms >= LOOK_MS;
    if (look) {
        looked_ms = now;
        find_changes(now);
    }
    send_reports(look);
    if (pulse_ms && now - sent_ms >= pulse_ms) {
        sent_ms = now;
        conn->transmitter.pulse = true;
    }
}

uint32_t remote_transmit(uint8_t *buf, uint32_t room)
{
    if (conn == NULL || broken || !room) return 0;
    if (lead) {                             /* the first byte of a session names the link: the viewer takes it by that */
        if (now_ms() - opened_ms < LEAD_MS) return 0;   /* the transport comes back */
        lead = false;
        buf[0] = gen·FNIRSI2C53TLink·Connection·MUX_ID;
        sent_ms = now_ms();
        return 1;
    }
    ptrdiff_t n = adhoc·BytesSrc·read(source, buf, room);
    if (n <= 0) return 0;
    sent_ms = now_ms();
    return (uint32_t)n;
}
