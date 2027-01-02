// DSO-510 custom firmware: core scope (sub-project 1).
#include "board.h"
#include "lcd.h"
#include "adc.h"
#include "frontend.h"
#include "testsig.h"
#include "units.h"
#include "trigger.h"
#include "render.h"
#include "logic.h"
#include "measure.h"
#include "cal.h"
#include "control.h"
#include "autoset.h"
#include "keys.h"
#include "ui.h"
#include "spiflash.h"
#include "flashmap.h"
#include "vol.h"
#include "msc.h"
#include "usbd.h"
#include "save.h"
#include <string.h>
#include "remote.h"
#include "net.h"
#include "webfile.h"
#include "entropy.h"
#include "w5500_bus.h"
#include "capfiles.h"
#include "store.h"
#include "heap.h"
#include "spectrum.h"
#include "panel.h"
#include "logger.h"
#include "gen.h"
#include "gendac.h"
#include "update.h"
#include "ilv.h"
#include "smooth.h"
#include "hires.h"
#include "settings.h"
#include "cfgfile.h"
#include "samples.h"
#include "crc32.h"

#define REC_MAX (4 * 1200)
#define HEAP_BYTES (12 * 1024)

/* One buffer is captured into, one is on screen, and one may still be read by the transmitter. */
static uint8_t recbuf[3][REC_MAX] __attribute__((aligned(8)));
/* The sample stream's ring and the stable copy of the half being sent. Between streams they serve the captures:
   the ring takes the readings of the converter to be averaged, the stage the finer part of the three records. */
static uint8_t ring[16384] __attribute__((aligned(8)));
static uint8_t stage[sizeof ring / 2] __attribute__((aligned(8)));
#define FINE_BYTES (REC_MAX / 2)            /* sixteenths of a code, 4 bits a sample */
_Static_assert(3 * FINE_BYTES <= sizeof ring / 2 && FINE_BYTES % 8 == 0, "the finer parts fit in the stage, in words");
/* With smoothing a stream keeps in the records' memory: the ring of readings and the ring of their finer part. */
#define STREAM_RAW_BYTES 6144u
_Static_assert(STREAM_RAW_BYTES + sizeof ring / 2 <= sizeof recbuf, "the rings of a smoothed stream fit in the records");
static uint8_t heap_mem[HEAP_BYTES] __attribute__((aligned(8)));   /* the protocol connection lives here */
static uint8_t ext_heap[64 * 1024] EXTRAM;                          /* here instead where the chip has 224 KB */
static uint8_t ilv_raw[4 * (REC_MAX / 4 + ADC_ILV_PAD)] __attribute__((aligned(8)));   /* per-stream buffers of an
                                               interleaved capture; in a smoothed stream the finer part of the stage */
_Static_assert(REC_MAX % 4 == 0, "an interleaved record splits evenly over 4 streams");
/* A capture that takes longer than this is not waited for: the converter runs round and the picture is made of what it
   has, this often. The ring of the averaging takes the readings in its first half and the record in its second. */
#define LIVE_FROM_MS 100u
#define LIVE_EVERY_MS 50u
#define LIVE_RAW (sizeof ring / 2)
_Static_assert(REC_MAX + FINE_BYTES <= sizeof ring - LIVE_RAW, "the record of a live capture fits beside its readings");
static uint8_t *rec = recbuf[0];        /* buffer being captured into */
static uint8_t *shown;                  /* last processed capture (on screen) */
static int shown_n;
static capmeta_t shown_meta;            /* settings the shown capture was taken with */
static msc_t msc;
static const msc_disk_t vol_disk = {vol_read, vol_write, USER_VOL_SECTORS};
/* Every wait of the firmware, long ones included ( auto zero takes a minute ), keeps the port and the link alive. */
void board_idle(void) { usbd_poll(); remote_idle(); }
static span_t spans[PLOT_W], logic_line[PLOT_W];
static cal_t cal;
static scope_state_t st;
static keys_state_t ks;
static rate_cfg_t rc;
static uint32_t sps;          /* samples per screen */
static int rec_n, armed;      /* armed: 1 one capture is being taken, 2 the converter runs round */
static uint32_t live_at, live_seen;   /* when the ring was last looked at; the event Normal showed, in samples */
static uint32_t toast_until, armed_at, next_batt, settle_until;
#define FE_SETTLE_MS 40       /* range relays / PA7 offset PWM filter */
static int have_trace;        /* spans[] / last_meas hold a drawn trace */
static meas_t last_meas;
static int shown_start;       /* first sample of the capture on screen that the trace shows */
static uint32_t shown_spc;    /* samples per column of it, * 256 */
static uint8_t drawn_view;    /* st.view the plot was drawn for */
static uint8_t drawn_inputs, drawn_threshold;   /* and st.inputs, st.threshold */
static float peak_hz, peak_v, peak_div_hz;   /* of the spectrum on screen */
static int8_t trace_vdiv; static uint8_t trace_x10; static int16_t trace_off;   /* scale and zero last_meas was taken at */
static uint32_t idle_since;   /* last key activity (auto shutdown) */
static meas_avg_t meas_avg;
#define MEAS_SHOWN_MS 500     /* captures come many times a second: their numbers are written so often */
static uint32_t meas_at;      /* when the line under the plot was written */
static uint8_t meas_stale;    /* a capture came since */
static uint8_t zeroed, zero_failed;
static uint8_t raw_only;      /* auto zero reads the converter as it is */
static smooth_t smooth;       /* what the present time base does with its readings */
/* One buffer for the settings file: what is read at the start, and what the state would write now. Of the file that is
   on the flash its length and CRC stay. */
static uint8_t cfg[SETTINGS_ROOM];
static uint32_t cfg_len, cfg_saved_len, cfg_saved_crc;
static uint8_t cfg_have;                  /* cfg_saved_* are of the file */
static uint8_t fs_busy;                   /* a FatFs operation of the app is in progress */
static uint16_t batt_mv;
static uint8_t batt_pct;
#define UNCAL() (!cal.valid && !zeroed)

static uint8_t usb_marker;      /* "USB" shown in the top bar (a client is connected) */
/* While a client is served ( it has subscribed to captures, settings or the stream ) the screen says REMOTE and
   nothing else is drawn or computed for it: all of the instrument is the client's. A key brings the screen back, and
   it stays until the client is served no more. */
static uint8_t screen_off, screen_kept;
static const char *toast_msg;
static void toast(const char *msg, uint32_t ms) {
    toast_msg = msg;
    toast_until = millis() + ms;
    if (!screen_off) ui_toast(msg);      /* dark: it shows with the screen, if it is still its time */
}
/* Status bars; re-show an active toast, since the mode label shares its columns. */
static void draw_bars(void) {
    if (screen_off) return;
    ui_draw_bars(&st, UNCAL()); if (toast_until) ui_toast(toast_msg);
    if (!toast_until) ui_draw_gen_marker(st.gen.on);   /* a toast covers cols 19..32 */
    if (usb_marker) ui_draw_usb(usb_marker);
}

/* The gains of this unit against a meter, 65536 = 1 ( the Makefile: UNITCAL ): what the input reads is scaled to the
   truth, about the code of 0 V, and what the generator is told so that it gives what is set. */
#ifndef CAL_INPUT_GAIN_Q16
#define CAL_INPUT_GAIN_Q16 65536
#endif
#ifndef CAL_GEN_GAIN_Q16
#define CAL_GEN_GAIN_Q16 65536
#endif

static uint16_t gen_tab[GEN_N_MAX];      /* played by DMA: must stay static */
static gen_plan_t gen_pl;

/* Push the generator settings to the hardware. */
static void gen_apply(void) {
    gen_clamp(&st.gen);
    gen_pl = gen_plan(st.gen.wave == GEN_DC ? 1000u : st.gen.freq_hz);
    if (!st.gen.on) { gendac_off(); return; }
    gendac_hold();                        /* DMA must not read the table while it is rewritten */
    gen_table(&st.gen, &gen_pl, gen_tab);
    for (uint32_t i = 0; i < gen_pl.n; i++) {                   /* the DAC codes of this unit */
        uint32_t c = (gen_tab[i] * (uint32_t)CAL_GEN_GAIN_Q16 + 32768u) >> 16;
        gen_tab[i] = (uint16_t)(c > 4095u ? 4095u : c);
    }
    gendac_load(gen_tab, gen_pl.n, gen_pl.psc, gen_pl.arr);
}

static uint16_t fe_pwm;          /* offset PWM last applied */
static uint32_t fe_settle_need;  /* settle time owed by the last apply_fe() */

static void apply_fe(void) {
    meas_avg_reset(&meas_avg);
    fe_set_range(st.vdiv);
    fe_set_coupling_dc(st.coupling_dc);
    int set = cal_set_for_rate(rc.rate_hz);
    uint16_t pwm = cal_offset_pwm(&cal, set, st.vdiv, st.offset);
    int span = (int)cal.hi[set][st.vdiv] - (int)cal.lo[set][st.vdiv];   /* PWM per 200 codes */
    if (span <= 0) span = 1000;
    uint32_t need = fe_settle_ms(((int)pwm - (int)fe_pwm) * 200 / span);
    if (need > fe_settle_need) fe_settle_need = need;   /* keep the longest pending wait */
    fe_pwm = pwm;
    fe_set_offset_pwm(pwm);
}

static void set_time(int tdiv) {
    rc = units_rate_for_tdiv(tdiv_ns[tdiv]);
    uint32_t ticks = rc.streams > 1 ? 0 : tdiv_ns[tdiv] / 500u;       /* of the sample timer, per sample */
    smooth = smooth_plan(raw_only ? SMOOTH_OFF : st.smoothing, ticks);
    if (rc.streams > 1) adc_ilv_enter();
    else if (smooth.boxcar > 1) { rate_cfg_t raw = units_rate_for_ticks(ticks / smooth.boxcar); adc_set_rate(raw.psc, raw.arr); }
    else adc_set_rate(rc.psc, rc.arr);
    sps = units_samples_per_screen(rc.rate_hz, tdiv_ns[tdiv]);
    rec_n = (int)(4 * sps);
    if (rec_n > REC_MAX) rec_n = REC_MAX;
}

static void apply_time(void) {
    set_time(st.tdiv);
    apply_fe();
}

/* Block until the offset PWM filter has settled after the last front-end change(s). */
static void fe_settle(void) {
    delay_ms(fe_settle_need > FE_SETTLE_MS ? fe_settle_need : FE_SETTLE_MS);
    fe_settle_need = 0;
}

/* Expected capture time plus 1 s margin. */
static uint32_t capture_timeout_ms(void) { return (uint32_t)((uint64_t)rec_n * 1000u / rc.rate_hz) + 1000u; }

static uint8_t *fine_of(const uint8_t *record) { return stage + (size_t)(record - recbuf[0]) / REC_MAX * FINE_BYTES; }
static int smoothed(void) { return smooth.boxcar > 1 || smooth.fir; }

static uint8_t gain_codes[256];
static int gain_zero = -1;        /* the zero gain_codes was made for */

/* The map of the codes for the present zero; 0 - the gain of this unit is 1. */
static const uint8_t *gain_map(void) {
    if (CAL_INPUT_GAIN_Q16 == 65536) return 0;
    int zero = ADC_CENTER + st.offset;
    if (zero != gain_zero) {
        gain_zero = zero;
        samples_gain_map(gain_codes, zero, CAL_INPUT_GAIN_Q16);
    }
    return gain_codes;
}

/* Samples as read into samples of the true scale: every reader of the record - screen, measurements, trigger, the link,
   the files - then needs no gain of its own. fine: the sixteenths of an averaged record, or 0. */
static void gain_apply(uint8_t *codes, uint8_t *fine, uint32_t n) {
    if (CAL_INPUT_GAIN_Q16 == 65536) return;
    if (fine) samples_gain_fine(codes, fine, n, ADC_CENTER + st.offset, CAL_INPUT_GAIN_Q16);
    else samples_map(codes, codes, n, gain_map());
}

/* What is done to a record once it is in: the filter of the smoothing and the gain of this unit. */
static void record_in(uint32_t n) {
    if (smooth.fir) smooth_fir(rec, fine_of(rec), n, smooth.fir, smooth.boxcar > 1);
    if (!raw_only) gain_apply(rec, smoothed() ? fine_of(rec) : 0, n);   /* auto-zero looks at the ADC */
}

/* Arm one capture of rec_n samples into rec. */
static void cap_start(void) {
    if (rc.streams > 1) {
        adc_ilv_start(ilv_raw, (uint16_t)(rec_n / rc.streams), rc.streams);
        /* An interleaved capture lasts at most ~100 us and each ADC value is on the pins for only 5 CPU
           clocks: wait for it here, so no other bus traffic from the main loop can delay a DMA read. */
        for (uint32_t spin = 0; spin < 200000u && !adc_ilv_done(); spin++) { }
    } else if (smooth.boxcar > 1) {
        uint32_t n = rc.rate_hz * smooth.boxcar / 50u;   /* halves of 10 ms at most, so a slow capture ends on time */
        n = n < 512u ? 512u : n > sizeof ring ? (uint32_t)sizeof ring : n & ~1u;
        hires_capture_start(ring, n, rec, fine_of(rec), (uint32_t)rec_n, smooth.boxcar);
    } else adc_start(rec, (uint16_t)rec_n);
}

/* 1 once the armed capture is complete and rec holds the record. */
static int cap_done(void) {
    if (rc.streams > 1) {
        if (!adc_ilv_done()) return 0;
        const uint8_t *src[4];
        for (int k = 0; k < rc.streams; k++) src[k] = adc_ilv_stream(k);
        ilv_weave(rec, src, rc.streams, (uint32_t)(rec_n / rc.streams));
        ilv_despike(rec, (uint32_t)rec_n);
    } else if (smooth.boxcar > 1) {
        if (!hires_capture_done()) return 0;
    } else if (!adc_done()) return 0;
    record_in((uint32_t)rec_n);
    return 1;
}

/* A slow time base while it runs on: a single shot waits for its event, and the spectrum is made in the ring. */
static int live_wanted(void) {
    return st.trig_mode != TRIG_SINGLE && !st.view && rc.streams == 1
           && (uint64_t)rec_n * 1000u > (uint64_t)rc.rate_hz * LIVE_FROM_MS;
}

static void live_start(void) {
    uint32_t n = rc.rate_hz * smooth.boxcar / 25u;       /* halves of 20 ms at most: the picture is not older */
    n = n < 32u ? 32u : n > LIVE_RAW ? (uint32_t)LIVE_RAW : n & ~1u;
    hires_stream_start(ring, n, ring + LIVE_RAW, ring + LIVE_RAW + REC_MAX, (uint32_t)rec_n, smooth.boxcar);
    live_seen = 0; live_at = millis();
}

static int capture_blocking(void) {
    for (uint32_t t = millis(); remote_stream_busy() && millis() - t < 200u; ) board_idle();   /* the last of a stream */
    cap_start();
    uint32_t t0 = millis(), lim = capture_timeout_ms();
    while (!cap_done()) {
        WDT_CMD = 0xAAAA;
        board_idle();
        if (millis() - t0 > lim) { adc_abort(); toast(" ADC timeout  ", 2000); return -1; }
    }
    return 0;
}

static float volts_per_code(void) { return units_volts_per_code(st.vdiv, st.probe_x10); }

/* The capture on screen, to the client: after a capture, and when a client asks while the scope is stopped. */
static void send_frame(void) {
    if (shown && have_trace) remote_frame(shown, shown_n, &shown_meta, &last_meas, volts_per_code());
}

/* The spectrum of the capture shown into spans[]: a bar per column, 60 dB from the top down, the top 100 codes
   of amplitude. Between captures the ring of the averaging is free and holds the transform. */
static void spectrum_spans(void) {
    float *x = (float *)(void *)ring;
    int n = spectrum_size(shown_n), bins = n / 2;
    const uint8_t *fine = shown_meta.fine;
    for (int i = 0; i < n; i++)
        x[i] = fine ? (float)smooth_value(shown, fine, (uint32_t)i) * 0.0625f : (float)shown[i];
    spectrum_run(x, n);
    float amp, at = spectrum_peak(x, bins, 0.25f, &amp);
    peak_hz = at * (float)shown_meta.rate_hz / (float)n;
    peak_v = amp * units_volts_per_code(shown_meta.vdiv, shown_meta.probe_x10);
    peak_div_hz = (float)shown_meta.rate_hz / 2.0f / 10.0f;
    const int bottom = 227 - (PLOT_H - 1);      /* the ADC code drawn in the lowest row */
    for (int c = 0; c < PLOT_W; c++) {
        int a = c * bins / PLOT_W, b = (c + 1) * bins / PLOT_W;
        float top = 0;
        for (int k = a; k == a || k < b; k++) if (x[k] > top) top = x[k];
        int h = top > 0 ? (int)((spectrum_db(top) + 20.0f) * ((float)(PLOT_H - 1) / 60.0f)) : 0;   /* 40 dB: 100 codes */
        if (h < 0) h = 0;
        if (h > PLOT_H - 1) h = PLOT_H - 1;
        spans[c].lo = (int16_t)bottom;
        spans[c].hi = (int16_t)(bottom + h);
    }
}

/* What the plot of the capture shown consists of, as st.view and st.inputs say. */
static void trace_spans(void) {
    drawn_view = st.view; drawn_inputs = st.inputs; drawn_threshold = st.threshold;
    if (st.view && spectrum_size(shown_n)) { spectrum_spans(); return; }
    render_spans(shown, shown_n, shown_start, shown_spc, spans, PLOT_W);
    if (st.inputs == IN_ANALOG) return;
    logic_level_t level = logic_level(shown, shown_n, st.threshold, shown_meta.zero_code);
    int alone = st.inputs == IN_LOGIC;           /* in the middle of the plot, or along its bottom under the trace */
    logic_spans(shown, shown_n, shown_start, shown_spc, level, alone ? 98 : 36, alone ? 158 : 64, logic_line, PLOT_W);
}

/* The spans of the capture shown onto the screen. */
static void paint_plot(void) {
    int spectrum = st.view && spectrum_size(shown_n);
    ui_draw_trace(spectrum || st.inputs != IN_LOGIC ? spans : 0, spectrum || st.inputs == IN_ANALOG ? 0 : logic_line);
}

/* The plot of the capture shown. Nothing is being captured. */
static void draw_trace(void) {
    drawn_view = st.view; drawn_inputs = st.inputs; drawn_threshold = st.threshold;
    if (screen_off) return;
    trace_spans();
    paint_plot();
}

/* The line under the plot. */
static void draw_meas(void) {
    meas_stale = 0; meas_at = millis();
    if (screen_off) return;
    if (st.view) ui_draw_peak(peak_hz, peak_v, peak_div_hz);
    else ui_draw_meas(&st, &last_meas);
}

static void redraw_all(void) {
    if (screen_off) return;
    ui_draw_static();
    draw_bars();
    ui_draw_markers(&st);
    if (have_trace) { trace_spans(); paint_plot(); draw_meas(); }
    next_batt = millis();
    if (st.menu_open) ui_draw_menu(&st);
    if (st.gen_open) ui_draw_gen(&st, gen_pl.actual_mhz);
}

/* The n samples of rec to the screen and the client, if the trigger says so. live: they are the newest end of a running
   converter, which made `base` samples before them - then the newest event counts, not the first, and a stretch of the
   record goes out with that event always at the same place, up to a screen older: a client's picture stands still. */
static void process_capture(int n, uint32_t base, int live) {
    int pre = (int)((uint32_t)st.trig_pos * sps / PLOT_W);
    int post = (int)sps - pre;
    int len = !live ? n : n > 2 * (int)sps ? n - (int)sps : (int)sps;   /* what goes out */
    int from = live ? len - post : pre;
    int t = (live ? trigger_find_last : trigger_find)(rec, from, n - post, st.trig_level, trigger_hysteresis(rec, n), (edge_t)st.edge);
    int start;
    if (live && st.trig_mode == TRIG_NORMAL) {      /* each event once; found again a little aside it is the same */
        if (t < 0 || (int32_t)(base + (uint32_t)t - live_seen) <= (int32_t)(sps / 50u)) return;
        live_seen = base + (uint32_t)t;
    }
    if (t < 0 && st.trig_mode != TRIG_AUTO) return;                 /* Normal/Single: keep previous trace */
    if (live) {
        int off = (t >= 0 ? t - from : n - len) & ~1;              /* even: the finer parts lie two to a byte */
        if (off) {
            memmove(rec, rec + off, (size_t)len);
            memmove(fine_of(rec), fine_of(rec) + off / 2, (size_t)(len + 1) / 2u);
        }
        if (t >= 0) t -= off;
        n = len;
    }
    start = t >= 0 ? t - pre : live ? from - pre : 0;
    if (start > n - (int)sps) start = n - (int)sps;
    shown = rec; shown_n = n;
    shown_meta.rate_hz = rc.rate_hz;
    shown_meta.vdiv = (uint8_t)st.vdiv;
    shown_meta.coupling_dc = st.coupling_dc;
    shown_meta.probe_x10 = st.probe_x10;
    shown_meta.trig_mode = st.trig_mode;
    shown_meta.edge = st.edge;
    shown_meta.zero_code = (uint8_t)(ADC_CENTER + st.offset);
    shown_meta.trig_level_code = (uint8_t)st.trig_level;
    shown_meta.trig_index = (uint16_t)(t >= 0 ? t : start + pre);   /* untriggered Auto: the screen trigger position */
    shown_meta.triggered = t >= 0;
    shown_meta.offset_pwm = fe_pwm;
    shown_meta.fine = smoothed() ? fine_of(rec) : 0;
    for (int i = 0; i < 3; i++)
        if (recbuf[i] != shown && !remote_holds(recbuf[i])) { rec = recbuf[i]; break; }
    if (st.trig_mode == TRIG_SINGLE) { st.run = 0; draw_bars(); }
    shown_start = start; shown_spc = ((sps << 8) + PLOT_W / 2) / PLOT_W;
    draw_trace();
    if (!screen_off || (remote_subscribed() & REMOTE_MEASUREMENTS)) {   /* else nobody reads the numbers */
        meas_t raw;
        measure_fine(shown, shown_meta.fine, shown_n, rc.rate_hz, &raw);   /* whole record (4 screens): more periods, steadier */
        meas_avg_update(&meas_avg, &raw, &last_meas);
    }
    have_trace = 1; trace_vdiv = st.vdiv; trace_x10 = st.probe_x10; trace_off = st.offset;
    meas_stale = 1;                 /* written by the main loop, not faster than it can be read */
    send_frame();
}

/* The picture of a running converter. */
static void live_step(void) {
    uint32_t total, now = millis();
    if (now - live_at < LIVE_EVERY_MS) return;
    live_at = now;
    uint32_t n = hires_live_read(rec, fine_of(rec), &total);
    if (n < sps) {                              /* not a screen of it yet */
        if (!total && now - armed_at > capture_timeout_ms()) { adc_abort(); armed = 0; toast(" ADC timeout  ", 2000); }
        return;
    }
    record_in(n);
    process_capture((int)n, total - n, 1);
}

static void minmax(int *mn, int *mx) { samples_range(rec, (uint32_t)rec_n, mn, mx); }

/* On capture failure: restore a sane state and leave the timeout toast visible. */
#define CAP() do { if (capture_blocking() < 0) { apply_time(); redraw_all(); \
                    toast(" ADC timeout  ", 2000); remote_problem(PROB_ADC_TIMEOUT); return; } } while (0)

#ifdef AUTOSET_DEBUG
/* Temporary hardware diagnostics: log each auto-set step, then watch the trace settle. */
static int dbg_n; static int16_t dbg[16][5];
static void dbg_log(int mn, int mx) {
    if (dbg_n < 16) { dbg[dbg_n][0] = st.vdiv; dbg[dbg_n][1] = st.offset; dbg[dbg_n][2] = (int16_t)mn;
                      dbg[dbg_n][3] = (int16_t)mx;
                      dbg[dbg_n][4] = (int16_t)cal_offset_pwm(&cal, cal_set_for_rate(rc.rate_hz), st.vdiv, st.offset); dbg_n++; }
}
static void dbg_num(int *c, int row, int v) {
    char b[8]; char *p = b;
    if (v < 0) { *p++ = '-'; v = -v; }
    fmt_u(p, (uint32_t)v, 1);
    *c = lcd_text(*c, row, b, C_WHITE, C_BLACK);
    *c = lcd_text(*c, row, " ", C_WHITE, C_BLACK);
}
static void dbg_show(void) {
    lcd_fill(0, 16, LCD_W, 16 * 13, C_BLACK);
    lcd_text(0, 1, "it vdiv off min max pwm", C_CYAN, C_BLACK);
    for (int i = 0; i < dbg_n && i < 12; i++) {
        int c = 0;
        dbg_num(&c, 2 + i, i);
        for (int k = 0; k < 5; k++) dbg_num(&c, 2 + i, dbg[i][k]);
    }
    /* settle watch: same settings, capture at +0.1/0.3/1/2 s */
    static const uint16_t at[4] = {100, 300, 1000, 2000};
    uint32_t t0 = millis();
    int c = lcd_text(24, 1, "settle mn/mx", C_CYAN, C_BLACK);
    (void)c;
    for (int k = 0; k < 4; k++) {
        while (millis() - t0 < at[k]) WDT_CMD = 0xAAAA;
        if (capture_blocking() < 0) break;
        int mn, mx; minmax(&mn, &mx);
        c = 24; dbg_num(&c, 2 + k, at[k]); dbg_num(&c, 2 + k, mn); dbg_num(&c, 2 + k, mx);
    }
    lcd_text(24, 7, "photo, any key", C_YELLOW, C_BLACK);
    while (keys_read()) WDT_CMD = 0xAAAA;
    while (!keys_read()) WDT_CMD = 0xAAAA;
    while (keys_read()) WDT_CMD = 0xAAAA;
    keys_reset(&ks, KEY_BIT(KEY_UP) | KEY_BIT(KEY_DOWN) | KEY_BIT(KEY_WHEEL_L) | KEY_BIT(KEY_WHEEL_R));
}
#define DBG_LOG(mn, mx) dbg_log(mn, mx)
#else
#define DBG_LOG(mn, mx) ((void)0)
#endif

static void do_autoset(void) {
    toast(" AUTO...      ", 60000);
    adc_abort(); armed = 0;
    fe_settle_need = 0;          /* only the moves made by auto-set itself count from here */
    st.offset = 0; st.trig_mode = TRIG_AUTO; st.trig_pos = PLOT_W / 2; st.run = 1;
    st.tdiv = TDIV_1MS;
    apply_time();
    fe_settle();
    for (int it = 0; it < AUTOSET_MAX_ITER; it++) {
        CAP();
        int mn, mx; minmax(&mn, &mx);
        DBG_LOG(mn, mx);
        int v = st.vdiv, o = st.offset;
        int again = autoset_fit(&v, &o, mn, mx);
        st.vdiv = (int8_t)v; st.offset = (int16_t)o;
        apply_fe();
        fe_settle();
        if (!again) break;
    }
    meas_t m;
    CAP();
    measure(rec, rec_n, rc.rate_hz, &m);
    if (m.valid && m.freq_hz > 20000.0f) {
        st.tdiv = TDIV_10US; apply_time(); fe_settle(); CAP();
        measure(rec, rec_n, rc.rate_hz, &m);
    }
    if (m.valid) { int nt = autoset_tdiv(m.freq_hz); if (nt >= 0) st.tdiv = (int8_t)nt; }
    apply_time();
    fe_settle();
    CAP();
    int mn, mx; minmax(&mn, &mx);
    st.trig_level = (int16_t)((mn + mx) / 2);
    DBG_LOG(mn, mx);
    toast_until = 0;
    if (!screen_off) ui_toast_clear();
#ifdef AUTOSET_DEBUG
    dbg_show(); dbg_n = 0;
#endif
    redraw_all();
    remote_done(DONE_AUTOSET, 0);
}

static void power_down(void);

/* Start a front-end settle wait of ms, never shortening one that is already pending. */
static void settle_for(uint32_t ms) {
    uint32_t t = millis() + ms;
    if ((int32_t)(t - settle_until) > 0) settle_until = t;
}
static uint32_t pwr_since;

/* Called from long blocking operations: hold Power ~1 s to switch off. */
static void poll_power(void) {
    if (keys_read() & KEY_BIT(KEY_POWER)) {
        if (!pwr_since) pwr_since = millis() | 1u;
        else if (millis() - pwr_since >= 1000) power_down();
    } else pwr_since = 0;
}

static void wait_power_aware(uint32_t ms) {
    for (uint32_t t0 = millis(); millis() - t0 < ms; ) { WDT_CMD = 0xAAAA; board_idle(); poll_power(); }
}

/* Auto-zero needs a quiet input, the probe shorted. With a signal on it a mean never stands still and the zero is
   not found: a capture that swings over many divisions, or a range whose best look is far from the middle, ends it,
   and whatever the input does, the answer comes before a client gives up. */
#define ZERO_SWING_MAX 150              /* codes, 6 divisions: no shorted probe is that noisy */
#define ZERO_OFF_MAX   25               /* codes: the best look of a range is this close to the middle */
#define ZERO_LIMIT_MS  240000u
static uint32_t zero_since;
static int zero_off;                    /* of the best look of the range, 1/16 codes */

/* The mean of one capture, in 1/16 ADC codes; a failure marks the auto-zero and reads as centred. */
static int captured_mean_x16(void *ctx) {
    (void)ctx;
    poll_power();
    if (zero_failed || millis() - zero_since > ZERO_LIMIT_MS || capture_blocking() < 0) { zero_failed = 1; return ADC_CENTER * 16; }
    samples_t s = SAMPLES_NONE;
    samples_stats(rec, (uint32_t)rec_n, &s);
    if (s.max - s.min > ZERO_SWING_MAX) zero_failed = 1;
    return (int)(s.sum * 16u / (uint32_t)rec_n);
}

/* Trace mean with the offset PWM at pwm, once the input stands still: the PA7 filter first (wait scaled to the PWM
   move; span = PWM per 200 codes), then read again until two reads agree. */
static int mean_x16_at_pwm(uint16_t pwm, void *ctx) {
    int span = *(const int *)ctx;
    if (zero_failed) return ADC_CENTER * 16;
    int dcodes = span > 0 ? ((int)pwm - (int)fe_pwm) * 200 / span : 200;
    fe_set_offset_pwm(pwm);
    fe_pwm = pwm;
    wait_power_aware(fe_settle_ms(dcodes));
    int mean = cal_settled_mean(captured_mean_x16, wait_power_aware, 0), off = mean - ADC_CENTER * 16;
    if (off < 0) off = -off;
    if (off < zero_off) zero_off = off;
    return mean;
}

static void do_autozero(void) {
    static const struct { uint8_t set, tdiv; } plan[3] = {
        { CAL_SET_SLOW, TDIV_1MS }, { CAL_SET_MID, TDIV_10US }, { CAL_SET_FAST, TDIV_2US },
    };
    toast(" ZERO: short! ", 60000);
    adc_abort(); armed = 0;
    wait_power_aware(2000);
    zero_failed = 0;
    zero_since = millis();
    raw_only = 1;
    cal_t tmp = cal;                            /* shifts are committed only if every range succeeds */
    for (int p = 0; p < 3; p++) {
        set_time(plan[p].tdiv);
        for (int r = 0; r < NUM_VDIV; r++) {
            if (!screen_off) {
                char b[4];
                ui_toast(" ZERO range   ");
                lcd_text(31, 0, fmt_u(b, (uint32_t)r, 1), C_BLACK, C_YELLOW);
            }
            fe_set_range(r);
            int set = plan[p].set;
            int span = (int)tmp.hi[set][r] - (int)tmp.lo[set][r];
            uint16_t pw = cal_offset_pwm(&tmp, set, r, 0);
            zero_off = 0x7FFFFFFF;
            pw = cal_zero_find(mean_x16_at_pwm, &span, pw, span);
            if (zero_failed || zero_off > ZERO_OFF_MAX * 16) {
                raw_only = 0;
                apply_time();
                redraw_all();
                toast(" ZERO failed  ", 3000);
                remote_problem(PROB_ZERO_FAILED);
                return;
            }
            cal_shift_zero(&tmp, plan[p].set, r, pw);
        }
    }
    cal = tmp;
    zeroed = 1;
    raw_only = 0;
    apply_time();
    redraw_all();
    toast(" ZERO done    ", 2000);
    remote_done(DONE_AUTOZERO, 0);
}

/* The settings file differs from the state: cfg is what to write. */
static int settings_changed(void) {
    cfg_len = store_settings_pack(cfg, &st, &cal, zeroed);
    return !cfg_have || cfg_len != cfg_saved_len || crc32_add(0, cfg, cfg_len) != cfg_saved_crc;
}

/* The file on the flash is what cfg holds. */
static void settings_saved(void) {
    cfg_saved_len = cfg_len;
    cfg_saved_crc = crc32_add(0, cfg, cfg_len);
    cfg_have = 1;
}

static int op_settings(void *ctx) {
    (void)ctx;
    if (cfgfile_save(cfg, cfg_len)) return -1;
    settings_saved();
    return 0;
}

/* Store the settings if they changed. Only from power_down() and before a firmware update, after the USB detach. */
static void settings_store(void) {
    if (fs_busy || webfile_receiving()) return;  /* power-off in the middle of a capture save */
    if (settings_changed()) op_settings(0);      /* best effort: power-off continues either way */
}

/* A drive operation while running: 0, DRIVE_BUSY, or what op returned. */
static int with_drive(int (*op)(void *), void *ctx) {
    if (webfile_receiving()) return DRIVE_BUSY;  /* a new page holds the drive */
    fs_busy = 1;
    int r = drive_write(&msc, poll_power, op, ctx);
    fs_busy = 0;
    return r;
}

/* The file is put together in the ring: with the ADC stopped nothing else is in it. */
_Static_assert(sizeof ring >= CAPSAVE_ROOM, "a capture file is written through the ring");
static int op_capture(void *ctx) { return (int)store_capture(shown, shown_n, &shown_meta, cal.valid != 0, zeroed, ring, ctx, &st); }
static int op_delete(void *ctx) { return capfiles_delete(*(int *)ctx); }

static void save_capture(void) {
    static char msg[15] = " Saved CAP0000";
    /* dark and no captures subscribed: none is being taken, so the one to save is taken now */
    if (screen_off && st.run && !(remote_subscribed() & (REMOTE_FRAMES | REMOTE_MEASUREMENTS))) {
        adc_abort(); armed = 0;
        have_trace = 0;
        while ((int32_t)(millis() - settle_until) < 0) { WDT_CMD = 0xAAAA; board_idle(); }
        if (!capture_blocking()) process_capture(rec_n, 0, 0);
    }
    if (!have_trace || !shown) { toast(" No capture   ", 1500); remote_problem(PROB_NO_CAPTURE); return; }
    if (capfiles_is_open()) { toast(" Busy, retry  ", 1500); remote_problem(PROB_DRIVE_BUSY); return; }
    adc_abort(); armed = 0;
    toast(" Saving...    ", 60000);
    int num = 0;
    int r = with_drive(op_capture, &num);
    if (r == DRIVE_BUSY) { toast(" Busy, retry  ", 2500); remote_problem(PROB_DRIVE_BUSY); }
    else if (r == CAP_FULL) { toast(" Drive full   ", 2500); remote_problem(PROB_DRIVE_FULL); }
    else if (r != CAP_OK) { toast(" Save failed  ", 2500); remote_problem(PROB_DRIVE_ERROR); }
    else {
        remote_done(DONE_SAVE_CAPTURE, num);
        for (int i = 13, n = num; i >= 10; i--) { msg[i] = (char)('0' + n % 10); n /= 10; }
        toast(msg, 2500);
    }
}

static void power_down(void) {
    gendac_off();                /* no signal on the BNC while the scope is off */
    adc_abort();                 /* stop the logger ring DMA before power-off */
    capfiles_close();            /* a capture being sent: the volume is needed for the settings */
    remote_drop_upload();        /* so is one a new page is coming to */
    /* A host that is using the drive (same test as drive_write) must not be cut off: skip the settings. */
    int host_busy = usbd_host() && usbd_configured() && msc_busy(&msc, millis());
    usbd_detach();               /* a host sees an unplug, not a dead drive */
    if (!host_busy) settings_store();   /* screen still on while the flash is written */
    lcd_fill(0, 0, LCD_W, LCD_H, C_BLACK);
    backlight(0);
    power_off();
    for (;;) WDT_CMD = 0xAAAA;   /* on USB power the scope stays alive; keep the watchdog quiet */
}

/* The new image is staged and checked: tell the client, then install it. Does not return. */
static void install_update(void) {
    for (uint32_t t0 = millis(); millis() - t0 < 300; ) { usbd_poll(); remote_poll(gen_pl.actual_mhz); WDT_CMD = 0xAAAA; }
    gendac_off();
    adc_abort();
    capfiles_close();
    lcd_fill(0, 0, LCD_W, LCD_H, C_BLACK);
    lcd_text(11, 6, "Updating firmware", C_WHITE, C_BLACK);
    lcd_text(12, 8, "do not power off", C_YELLOW, C_BLACK);
    lcd_fill(UPDATE_BAR_X - 2u, UPDATE_BAR_Y - 2u, UPDATE_BAR_W + 4u, UPDATE_BAR_H + 4u, C_GRAY);   /* its frame */
    lcd_fill(UPDATE_BAR_X, UPDATE_BAR_Y, UPDATE_BAR_W, UPDATE_BAR_H, C_BLACK);
    backlight_level(100);
    settings_store();
    usbd_detach();
    update_apply();
}

static uint32_t stage_len, stage_off;    /* stage[stage_off..stage_len) is still to be sent */
static uint32_t ring_n;                 /* even, <= sizeof ring: halves of ~100 ms */
static uint32_t ring_consumed;
static uint32_t log_rate, log_next_ui;
static uint16_t log_box;                 /* readings averaged into a sample of the stream, 1 - none */

/* The ADC for the stream of log_rate samples a second, as the smoothing level has it. */
static void log_set_adc(void) {
    /* at 500 kS/s the averaging of High does not fit beside the link (2 % of the samples were lost) and gains nothing */
    int level = log_rate > 200000u && st.smoothing > SMOOTH_MEDIUM ? SMOOTH_MEDIUM : st.smoothing;
    log_box = smooth_plan(level, TIMER_CLK_HZ / log_rate).boxcar;
    rate_cfg_t q = log_box > 1 ? units_rate_for_ticks(TIMER_CLK_HZ / log_rate / log_box) : units_rate_for_hz(log_rate);
    adc_set_rate(q.psc, q.arr);
}

static void log_start_ring(void) {
    if (log_box > 1) {
        uint32_t n = log_rate * log_box / 100u;
        n = n < 512u ? 512u : n > STREAM_RAW_BYTES ? STREAM_RAW_BYTES : n & ~1u;
        hires_stream_start(recbuf[0], n, ring, recbuf[0] + STREAM_RAW_BYTES, ring_n, log_box);
    } else {
        adc_ring_hook(0);
        adc_ring_start(ring, (uint16_t)ring_n);
    }
}

static uint32_t log_completed(void) { return log_box > 1 ? hires_stream_completed() : adc_ring_completed(); }
static samples_t log_stat = SAMPLES_NONE;    /* of the samples staged since the screen showed them */
static int log_cnt;

/* Front-end settle while logging (V/div or offset change, and logger start). A sample taken before the
   change, or while the range relays and the PA7 offset-PWM filter settle, must never go out under the
   new LOGMETA. The rule:
   - discard_until = now + max(fe_settle_need, FE_SETTLE_MS) (the sub-project 1 settle model);
   - on a change while running: the unsent rest of the stage is lost, and so is every ring half up to
     the first one that started filling after discard_until. At the first pass at or after
     discard_until (time read before the completion counter, count c), that is the half whose
     completion makes the count c + 2: the half completing at c + 1 was already filling at that pass.
     This also drops the half that was in progress at the change. All of it is counted lost (DROP);
   - at logger start the ring DMA is simply not started until discard_until, so no sample exists from
     before the change and the stream starts at index 0 without a gap;
   - the scale is queued just before the first clean half is staged (remote.c sends the lost count for
     the lost samples first), so the first samples after a LogScale were taken at that setting. */
static uint8_t log_ring_wait;           /* start: ring DMA not started yet */
static uint8_t log_hold, log_clean_set; /* change while running: halves discarded until log_clean_from */
static uint32_t log_discard_until, log_clean_from;

static uint32_t take_settle(void) {
    uint32_t need = fe_settle_need > FE_SETTLE_MS ? fe_settle_need : FE_SETTLE_MS;
    fe_settle_need = 0;
    return need;
}

static void log_send_meta(void) {
    remote_stream_scale(log_rate, st.vdiv, st.probe_x10, st.coupling_dc, ADC_CENTER + st.offset);
}

static void log_fe_changed(void) {      /* call right after apply_fe() */
    log_discard_until = millis() + take_settle();
    if (log_ring_wait) return;          /* not started yet: just start later */
    if (stage_off < stage_len) remote_stream_lost(stage_len - stage_off);
    stage_len = stage_off = 0;
    log_hold = 1; log_clean_set = 0;
}

static int hook_log_start(uint32_t rate) {
    rate_cfg_t q = units_rate_for_hz(rate);
    if (!q.rate_hz) return -1;
    adc_abort(); armed = 0;
    st.menu_open = 0; st.gen_open = 0;
    rc = q;                              /* apply_fe uses rc.rate_hz for the cal set */
    log_rate = rate;
    log_set_adc();
    fe_settle_need = 0;                  /* only the offset step of this start counts */
    apply_fe();
    ring_n = rate / 5;                   /* two halves of ~100 ms */
    if (ring_n > sizeof ring) ring_n = sizeof ring;
    if (ring_n < 256) ring_n = 256;
    ring_n &= ~31u;                      /* each half a whole number of 16: the finer part goes in words */
    log_stat = (samples_t)SAMPLES_NONE; log_cnt = 0;
    if (!screen_off) lcd_fill(0, 0, LCD_W, LCD_H, C_BLACK);
    log_next_ui = millis();
    stage_len = stage_off = 0;
    log_hold = 0; log_clean_set = 0;
    log_ring_wait = 1;                   /* ring + LOGMETA once the front end has settled */
    log_discard_until = millis() + take_settle();
    return 0;
}

static void hook_log_stop(void) {
    adc_abort(); armed = 0;
    log_ring_wait = 0; log_hold = 0; stage_len = stage_off = 0;
    apply_time();                         /* back to the scope's own timebase */
    settle_until = millis() + FE_SETTLE_MS;
    have_trace = 0;
    redraw_all();
}

static void hook_info(uint8_t *factory_cal, uint8_t *auto_zeroed) { *factory_cal = cal.valid != 0; *auto_zeroed = zeroed; }
static void hook_health(uint16_t *mv, uint8_t *percent) { *mv = batt_mv; *percent = batt_pct; }
/* A new page of the network port comes to the drive: the drive is the instrument's until it is in. */
static int hook_page_begin(void) {
    adc_abort(); armed = 0;
    if (drive_take(&msc, poll_power)) { toast(" Busy, retry  ", 2500); return -1; }
    toast(" Receiving page", 60000);
    return 0;
}
static void hook_page_end(int problem) {
    if (problem < 0) net_page_drop();            /* browsers taking the old page: it is gone */
    drive_give(&msc);
    toast(problem < 0 ? " Page updated " : problem == PROB_DRIVE_FULL ? " Drive full   "
        : problem == PROB_BAD_PAGE ? " Bad page     " : " Save failed  ", 2500);
}
static const remote_hooks_t hooks = {&st, hook_log_start, hook_log_stop, beep, hook_info, hook_health,
                                     hook_page_begin, hook_page_end};

/* Take the newest completed ring half (if any) into the stage. */
static void log_take_half(void) {
    uint32_t t = millis();                             /* before the counter: see the settle rule */
    uint32_t done = log_completed();                   /* one snapshot per pass */
    if (log_hold && !log_clean_set && (int32_t)(t - log_discard_until) >= 0) {
        log_clean_from = done + 2; log_clean_set = 1;
    }
    if (remote_stream_busy()) return;                      /* the stage is being sent: take the half later */
    ring_pick_t pk = logger_pick(done, &ring_consumed, ring_n);
    if (pk.first < 0) return;
    /* a newer half is here: what is left of the stage was not sent in time */
    if (stage_off < stage_len) remote_stream_lost(stage_len - stage_off);
    stage_len = stage_off = 0;
    if (pk.lost) remote_stream_lost(pk.lost);
    uint32_t hl = ring_n / 2;
    if (log_hold && !(log_clean_set && (int32_t)(done - log_clean_from) >= 0)) { remote_stream_lost(hl); return; }
    /* One pass over the half: moved to the stage, brought to the true scale and counted. With a finer part the gain
       is applied to both together, after they have been moved. */
    const uint8_t *half = ring + (uint32_t)pk.first * hl;
    samples_t s = log_stat;
    if (log_box > 1) {
        memcpy(stage, half, hl);
        memcpy(ilv_raw, recbuf[0] + STREAM_RAW_BYTES + (uint32_t)pk.first * hl / 2u, hl / 2u);
    } else if (screen_off) {                               /* nothing is counted for a dark screen */
        const uint8_t *map = gain_map();
        if (map) samples_map(stage, half, hl, map);
        else memcpy(stage, half, hl);
    } else samples_take(stage, half, hl, gain_map(), &s);
    if (log_completed() != done) { remote_stream_lost(hl); return; }   /* DMA may have wrapped into it */
    if (log_box > 1) {
        gain_apply(stage, ilv_raw, hl);
        if (!screen_off) samples_stats(stage, hl, &s);
    }
    if (log_hold) { log_hold = 0; log_send_meta(); }   /* first clean half: its settings go first */
    stage_len = hl;
    if (!screen_off) { log_stat = s; log_cnt += (int)hl; }
}

/* The screen goes dark for a client: REMOTE CONTROL once, in half light ( the owner's choice: read well, not
   glaring ), and nothing more is drawn or computed for it. The menu and the generator page close - open, they would
   hold the captures. */
static void screen_dark(void) {
    screen_off = 1;
    st.menu_open = 0; st.gen_open = 0;
    lcd_fill(0, 0, LCD_W, LCD_H, C_BLACK);
    lcd_text(13, 6, "REMOTE CONTROL", C_GREEN, C_BLACK);
    lcd_text(2, 8, "Press any button to show the screen", C_WHITE, C_BLACK);
    backlight_level(50);
}

static void screen_back(void) {
    screen_off = 0;
    backlight_level(st.brightness < 10 ? 10 : st.brightness);
    if (remote_streaming()) {                              /* the status of the stream is written anew */
        lcd_fill(0, 0, LCD_W, LCD_H, C_BLACK);
        log_stat = (samples_t)SAMPLES_NONE; log_cnt = 0;
        log_next_ui = millis();
    } else {
        adc_abort(); armed = 0;                            /* the spectrum is computed in the ring */
        if (have_trace) trace_spans();
        redraw_all();
    }
}

static void screen_follow(void) {
    int served = remote_subscribed() != 0;
    if (!served) screen_kept = 0;
    uint8_t off = served && !screen_kept;
    if (off == screen_off) return;
    if (off) screen_dark();
    else screen_back();
}

/* Keys of the panel and keys pressed from afar. */
static uint32_t key_swallow;   /* the keys of the press that brought the screen back: that press does nothing more */
static int read_keys(kev_t ev[8], uint32_t *raw) {
    *raw = keys_read();
    int n = keys_update(&ks, *raw, millis(), ev, 8);
    if (n && screen_off) {                                 /* of the panel: a client's keys do not wake the screen */
        for (int i = 0; i < n; i++) key_swallow |= KEY_BIT(ev[i].key);
        screen_kept = 1;
        screen_back();
    }
    int kept = 0;
    for (int i = 0; i < n; i++) if (!(key_swallow & KEY_BIT(ev[i].key))) ev[kept++] = ev[i];
    n = kept;
    key_swallow &= ks.state;                               /* a key let go is free again */
    if (n && st.brightness < 10) { st.brightness = 100; backlight_level(100); }   /* a dark screen lights up */
    while (n < 8 && remote_take_key(&ev[n])) n++;
    return n;
}

/* What both modes do the same way. */
static void apply_common(uint32_t chg) {
    if (chg & ACT_POWEROFF) power_down();
    if (chg & CHG_GEN) gen_apply();
    if ((chg & (CHG_MENU | CHG_SCREEN)) && !screen_off) backlight_level(st.brightness);
    if (chg & ACT_REMOTE_SAVECFG) {
        int r = settings_changed() ? with_drive(op_settings, 0) : 0;
        if (r == 0) remote_done(DONE_SAVE_SETTINGS, 0);
        else remote_problem(r == DRIVE_BUSY ? PROB_DRIVE_BUSY : PROB_DRIVE_ERROR);
    }
    if (chg & ACT_REMOTE_DELETE) {
        int num = remote_delete_number();
        int r = with_drive(op_delete, &num);
        if (r == 0) remote_done(DONE_DELETE, num);
        else remote_problem(r == 1 ? PROB_NO_SUCH_FILE : r == DRIVE_BUSY ? PROB_DRIVE_BUSY : PROB_DRIVE_ERROR);
    }
    if (chg & ACT_REMOTE_UPDATE) install_update();
}

/* Logger mode, one main-loop step: move completed ring halves to the client, keys, status screen. */
static void logger_step(uint32_t chg) {
    kev_t ev[8];
    uint32_t raw;
    int ne = read_keys(ev, &raw);
    for (int i = 0; i < ne; i++) {
        int tap = ev[i].type == KEV_SHORT || ev[i].type == KEV_REPEAT;
        if (ev[i].key == KEY_POWER && ev[i].type == KEV_LONG) power_down();
        else if (ev[i].key == KEY_RUN && ev[i].type == KEV_SHORT) { remote_stop_stream(); return; }
        else if (tap && (ev[i].key == KEY_UP || ev[i].key == KEY_DOWN))
            chg |= control_set_vdiv(&st, st.vdiv + (ev[i].key == KEY_UP ? -1 : 1));   /* Up = more sensitive */
    }
    apply_common(chg);
    if (!remote_streaming()) return;
    if ((chg & CHG_RUN) && !st.run) { remote_stop_stream(); return; }
    if (chg & CHG_FE) { apply_fe(); log_fe_changed(); }
    if (chg & CHG_SMOOTH) {              /* the ADC is read otherwise: the ring starts anew, what was under way is lost */
        if (!log_ring_wait) remote_stream_lost(stage_len - stage_off + log_rate / 1000u * FE_SETTLE_MS);
        adc_abort();
        stage_len = stage_off = 0; log_hold = 0;
        log_set_adc();
        log_ring_wait = 1; log_discard_until = millis() + FE_SETTLE_MS;
    }
    if (log_ring_wait) {
        if ((int32_t)(millis() - log_discard_until) >= 0 && !remote_frame_busy()) {   /* a last frame reads that memory */
            log_ring_wait = 0;
            log_send_meta();
            ring_consumed = 0;
            log_start_ring();
        }
    } else {
        log_take_half();
        if (stage_off < stage_len)
            stage_off += remote_stream_push(stage + stage_off, log_box > 1 ? ilv_raw + stage_off / 2u : 0, stage_len - stage_off);
    }
    uint32_t now = millis();
    if (!screen_off && (int32_t)(now - log_next_ui) >= 0) {
        log_next_ui = now + 250;
        uint32_t sent, dropped;
        remote_stream_stats(&sent, &dropped);
        float vpc = volts_per_code();
        int zero = ADC_CENTER + st.offset;
        float mean = log_cnt ? (float)log_stat.sum / (float)log_cnt : (float)zero;
        ui_draw_logger(log_rate, sent, dropped,
                       log_cnt ? (float)(log_stat.min - zero) * vpc : 0.0f,
                       log_cnt ? (float)(log_stat.max - zero) * vpc : 0.0f,
                       (mean - (float)zero) * vpc,
                       (float)vdiv_mv[st.vdiv] * 1e-3f * (st.probe_x10 ? 10.0f : 1.0f));
        log_stat = (samples_t)SAMPLES_NONE; log_cnt = 0;
    }
}

/* The address of the network, shown when it comes: DHCP gives it and the console needs it. */
static uint32_t shown_address;
static const char *ip_text(uint32_t ip) {
    static char text[16];
    char *p = text;
    for (int shift = 24; shift >= 0; shift -= 8) {
        unsigned v = (ip >> shift) & 0xFFu;
        if (v >= 100) *p++ = (char)('0' + v / 100);
        if (v >= 10) *p++ = (char)('0' + v / 10 % 10);
        *p++ = (char)('0' + v % 10);
        if (shift) *p++ = '.';
    }
    *p = 0;
    return text;
}

static void read_battery(void) {
    uint16_t raw = batt_adc_read();
    if (raw == 0xFFFF) return;                       /* ADC timeout: keep the old reading */
    entropy_add(&raw, sizeof raw);                   /* the noise of the converter */
    float v = (float)raw * 3.3f / 4095.0f * 2.0f;
    batt_mv = (uint16_t)(v * 1000.0f + 0.5f);
    batt_pct = (uint8_t)units_batt_pct(v);
}

int main(void) {
    board_init();
    keys_init();
    lcd_init();
    batt_adc_init();
    cal_parse(CAL_PAGE, &cal);
    state_defaults(&st);
    keys_reset(&ks, KEY_BIT(KEY_UP) | KEY_BIT(KEY_DOWN) | KEY_BIT(KEY_WHEEL_L) | KEY_BIT(KEY_WHEEL_R));
    fe_init();
    adc_init();
    dac2_bias_init();
    cal_out_init();
    spiflash_init();
    net_init();                                 /* at once: its chip select must not float while the flash talks */
    if (w5_bus_extended_ram()) heap_init(ext_heap, sizeof ext_heap);   /* the settings file is read with a protocol connection */
    else heap_init(heap_mem, sizeof heap_mem);
    {   /* stored settings (before USB starts, so nobody else is using the volume) */
        int z = 0;
        int n = cfgfile_load(CFG_PATH, cfg, sizeof cfg);
        if (n > 0 && n <= (int)sizeof cfg && store_settings_unpack(cfg, (uint32_t)n, &st, &cal, &z)) {
            if (z) zeroed = 1;
            uint32_t was = crc32_add(0, cfg, (uint32_t)n);
            cfg_len = store_settings_pack(cfg, &st, &cal, zeroed);
            settings_saved();
            cfg_have = (uint32_t)n == cfg_len && was == cfg_saved_crc;   /* else: rewritten at the next save */
        } else {                                /* the file of firmware before 2.0: rewritten at the next save */
            n = cfgfile_load(CFG_LEGACY_PATH, cfg, sizeof cfg);
            if (n > 0 && n <= (int)sizeof cfg && settings_unpack(cfg, (uint32_t)n, &st, &cal, &z) && z) zeroed = 1;
        }
    }
    msc_init(&msc, &vol_disk);
    msc_set_present(&msc, 0);                  /* until the user asks for the drive: see drive_show() */
    usbd_init(&msc);
    remote_init(&hooks);
    idle_since = millis();
    gendac_init(); gen_apply();
    apply_time();
    read_battery();
    redraw_all();
    backlight_level(st.brightness < 10 ? 10 : st.brightness);   /* never start with a dark screen */
    if (!cal.valid) toast("No factory cal", 3000);

    for (;;) {
        usbd_poll();
        drive_show(&msc, st.usb_drive);
        uint32_t chg = remote_poll(gen_pl.actual_mhz);
        beep_tick();
        screen_follow();                                /* dark while a client is served */
        int usb_on = remote_connected();
        if (usb_on != usb_marker) { usb_marker = (uint8_t)usb_on; if (!remote_streaming() && !screen_off) ui_draw_usb(usb_on); }
        if (net_address() != shown_address && !remote_streaming() && !screen_off) {
            shown_address = net_address();
            if (shown_address) toast(ip_text(shown_address), 6000);
        }
        if (remote_streaming()) { idle_since = millis(); logger_step(chg); WDT_CMD = 0xAAAA; continue; }
        kev_t ev[8];
        uint32_t kraw;
        int ne = read_keys(ev, &kraw);
        if (ne || kraw) idle_since = millis();          /* a key still held down counts as activity */
        if (ne) { uint32_t when = millis(); entropy_add(&when, sizeof when); }
        {   /* auto shutdown after the idle time chosen in the menu. Never while a PC is connected (it may be
               reading or writing the drive, and on USB power the scope cannot switch itself off anyway). */
            uint8_t mins = auto_off_min[st.auto_off];
            if (mins && millis() - idle_since >= (uint32_t)mins * 60000u) {
                if (usb_on || usbd_configured()) idle_since = millis();
                else power_down();
            }
        }
        for (int i = 0; i < ne; i++) chg |= control_handle(&st, ev[i]);

        apply_common(chg);
        if (armed == 2 && !live_wanted()) { adc_abort(); armed = 0; }   /* before anything takes the ring */
        if (remote_updating()) {                        /* all of the CPU to the image coming in */
            if (armed) { adc_abort(); armed = 0; }
            if (!toast_until) toast(" Receiving... ", 3000);
            WDT_CMD = 0xAAAA;
            continue;
        }
        if (chg & (CHG_TIME | CHG_SMOOTH)) { adc_abort(); armed = 0;
                         fe_settle_need = 0;      /* only the offset step of this timebase change counts */
                         apply_time(); have_trace = 0;
                         uint32_t need = fe_settle_need > FE_SETTLE_MS ? fe_settle_need : FE_SETTLE_MS;
                         fe_settle_need = 0; settle_for(need); }
        if (chg & CHG_FE) {
            adc_abort(); armed = 0; apply_fe(); settle_for(FE_SETTLE_MS);
            fe_settle_need = 0;
            if (st.vdiv != trace_vdiv || st.probe_x10 != trace_x10 || st.offset != trace_off) have_trace = 0;   /* held volts would be mis-scaled / off-zero */
        }
        if (chg & CHG_RUN) { adc_abort(); armed = 0; }
        if (chg & CHG_SCREEN) redraw_all();
        else if (!screen_off) {
            if (chg & CHG_BARS) draw_bars();
            if (chg & (CHG_TRIG | CHG_FE)) ui_draw_markers(&st);
            if ((chg & CHG_MENU) && st.menu_open) ui_draw_menu(&st);
            if ((chg & CHG_GENPAGE) && st.gen_open) ui_draw_gen(&st, gen_pl.actual_mhz);
        }
        if ((chg & CHG_MEAS) && !(chg & CHG_SCREEN) && have_trace) draw_meas();
        if ((st.view != drawn_view || st.inputs != drawn_inputs || st.threshold != drawn_threshold) && !st.menu_open && !st.gen_open && !screen_off) {   /* by the menu or a client */
            adc_abort(); armed = 0;                 /* the ring is read below */
            /* all three here: with no trace to draw, a difference left would abort every capture there is to come */
            drawn_view = st.view; drawn_inputs = st.inputs; drawn_threshold = st.threshold;
            ui_draw_markers(&st);
            if (have_trace) { draw_trace(); draw_meas(); }
        }
        if (chg & ACT_SAVE) save_capture();
        if (chg & ACT_AUTOSET) do_autoset();
        if (chg & ACT_AUTOZERO) do_autozero();
        if ((chg & ACT_REMOTE_REFRAME) && !st.run) send_frame();

        if (st.run && !st.menu_open && !st.gen_open) {
            if (screen_off && !(remote_subscribed() & (REMOTE_FRAMES | REMOTE_MEASUREMENTS))) {
                /* a capture nobody would see is not taken */
                if (armed) { adc_abort(); armed = 0; }
                have_trace = 0;
            }
            else if (!armed) {
                /* not while the front end settles, nor while a last pack of a stream reads the memory */
                if ((int32_t)(millis() - settle_until) >= 0 && !remote_stream_busy()) {
                    if (live_wanted()) { live_start(); armed = 2; }
                    else { cap_start(); armed = 1; }
                    armed_at = millis();
                }
            }
            else if (armed == 2) live_step();
            else if (cap_done()) { armed = 0; process_capture(rec_n, 0, 0); }
            else if (millis() - armed_at > capture_timeout_ms()) {
                adc_abort(); armed = 0; toast(" ADC timeout  ", 2000);
            }
        }

        uint32_t now = millis();
        /* at once for a capture that stays: Single, or stopped right after it */
        if (meas_stale && !st.menu_open && !st.gen_open && (!st.run || now - meas_at >= MEAS_SHOWN_MS)) draw_meas();
        if ((int32_t)(now - next_batt) >= 0) {
            next_batt = now + 2000;
            read_battery();
            if (!screen_off) ui_draw_batt(batt_pct);
        }
        if (toast_until && (int32_t)(now - toast_until) >= 0) {
            toast_until = 0;
            if (!screen_off) { ui_toast_clear(); draw_bars(); }   /* restore the mode label under it */
        }
        WDT_CMD = 0xAAAA;
    }
}
