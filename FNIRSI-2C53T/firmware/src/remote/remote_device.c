/*
 * The instrument behind the protocol, see remote_device.h.
 */
#include "remote_device.h"

#include <string.h>

#include "FreeRTOS.h"
#include "task.h"

#include "auto_off.h"
#include "battery.h"
#include "button_scan.h"
#include "config.h"
#include "continuity_buzzer.h"
#include "fpga.h"
#include "fw_loader.h"
#include "input_handler.h"
#include "lcd.h"
#include "meter_autoselect.h"
#include "meter_data.h"
#include "scope_cal.h"
#include "scope_layout.h"
#include "scope_state.h"
#include "scope_timebase.h"
#include "scope_trigger.h"
#include "scope_zero.h"
#include "settings_store.h"
#include "signal_gen.h"
#include "theme.h"
#include "ui.h"

_Static_assert(RD_RECORD == FPGA_ADC_BUF_SIZE, "a Frame holds the whole record");
_Static_assert(RD_TIMEBASES == TIMEBASE_COUNT, "Info lists every time base");
_Static_assert(RD_RANGES == VDIV_COUNT, "Info lists every range");
_Static_assert(RD_RANGES == SCOPE_ZERO_RANGES, "a zero for every range");

static uint32_t now_ms(void) { return (uint32_t)xTaskGetTickCount() * portTICK_PERIOD_MS; }

void rd_hurry(bool on) { fpga_acq_hurry_set(on); }

const char *rd_build(void) { return "OpenScope " __DATE__ " " __TIME__; }

/* The offset references in force: a zero holds with those it was measured with ( scope_zero.h ). */
static uint16_t reference(int k) { return k ? scope_trigger_ch2_last() : scope_trigger_dac_last(); }

void rd_info(rd_info_t *out)
{
#if defined(FPGA_WARM_HANDOFF_TEST) && FPGA_WARM_HANDOFF_TEST
    out->captures = true;
#else
    out->captures = false;
#endif
    out->own_fpga = fpga_acq_pos_supported();
#ifdef FEATURE_FFT
    out->spectrum = true;
#else
    out->spectrum = false;
#endif
    for (uint8_t i = 0; i < RD_TIMEBASES; i++) out->sample_rate_hz[i] = scope_timebase_sample_rate(i);
    for (uint8_t r = 0; r < RD_RANGES; r++) {
        out->volts_per_code[0][r] = scope_cal_mv_per_count(1, r) / 1000.0f;
        out->volts_per_code[1][r] = scope_cal_mv_per_count(2, r) / 1000.0f;
        out->calibration[r] = (uint8_t)scope_cal_get_tier(1, r);
        for (uint8_t k = 0; k < 2; k++) out->zero_q4[k][r] = scope_zero_q4(k, r, reference(k));
    }
}

void rd_health(rd_health_t *out)
{
    out->battery_mv = battery_read_mv();
    out->battery_percent = battery_percent();
    out->charging = battery_is_charging() != 0;
    out->critical = battery_is_critical() != 0;
    out->uptime_s = now_ms() / 1000u;
}

void rd_horizontal(rd_horizontal_t *out)
{
    const scope_state_t *ss = scope_state_get();
    out->has = RD_H_TIME_BASE | RD_H_COLUMN | RD_H_ACQUIRE;
    out->time_base = ss->timebase_idx;
    out->trigger_column = scope_trig_x();
    out->acquire = (uint8_t)fpga_acq_mode_requested();
}

/* What the client asked each channel to be. The device's own keys may switch such a channel to AC afterwards: it is
 * then read as an analog one until it is DC again. */
static uint8_t input_kind[2];

static uint8_t input_now(uint8_t k)
{
    const scope_state_t *ss = scope_state_get();
    return input_kind[k] && (k ? &ss->ch2 : &ss->ch1)->coupling == COUPLING_DC;
}

void rd_vertical(uint8_t channel, rd_vertical_t *out)
{
    const scope_state_t *ss = scope_state_get();
    const channel_state_t *c = channel ? &ss->ch2 : &ss->ch1;
    out->has = RD_V_ENABLED | RD_V_RANGE | RD_V_COUPLING | RD_V_PROBE | RD_V_INPUT;
    out->channel = channel;
    out->enabled = c->enabled;
    out->range = c->vdiv_idx;
    out->coupling = c->coupling == COUPLING_AC;
    out->probe = c->probe == PROBE_10X;
    out->input = input_now(channel ? 1 : 0);
}

void rd_trigger(rd_trigger_t *out)
{
    const scope_state_t *ss = scope_state_get();
    int32_t q4 = fpga_acq_trig_q4_get();
    out->has = RD_T_MODE | RD_T_EDGE | RD_T_SOURCE | RD_T_LEVEL | RD_T_RUNNING;
    out->mode = (uint8_t)ss->trigger.mode;
    out->edge = (uint8_t)ss->trigger.edge;
    out->source = (uint8_t)ss->trigger.source;
    out->level = (uint16_t)(q4 < 16 ? 16 : q4 > 4064 ? 4064 : q4);
    out->running = ss->running;
}

void rd_generator(rd_generator_t *out, float *actual_hz)
{
    const siggen_config_t *c = siggen_get_config();
    siggen_timing_t t;
    out->has = RD_G_ON | RD_G_WAVEFORM | RD_G_FREQUENCY | RD_G_AMPLITUDE | RD_G_OFFSET | RD_G_DUTY;
    out->on = c->output_enabled;
    out->waveform = (uint8_t)c->waveform;
    out->frequency = c->frequency_hz;
    out->amplitude = c->amplitude_vpp;
    out->offset = c->offset_v;
    out->duty = c->duty_cycle_pct;
    *actual_hz = siggen_timing(c->frequency_hz, &t);
}

void rd_meter(rd_meter_t *out)
{
    out->has = RD_M_MODE | RD_M_VIEW | RD_M_HOLD | RD_M_RELATIVE;
    out->mode = meter_submode;
    out->view = meter_layout;
    out->hold = meter_hold_enabled;
    out->relative = meter_rel_enabled;
}

void rd_panel(rd_panel_t *out)
{
    out->has = RD_P_MODE | RD_P_VIEW | RD_P_ACTIVE | RD_P_MATH | RD_P_MATH_OP | RD_P_PERSISTENCE | RD_P_BARS |
               RD_P_THEME | RD_P_AUTO_OFF | RD_P_STARTUP;
    out->mode = (uint8_t)current_mode;
#ifdef FEATURE_FFT
    out->view = (uint8_t)scope_view;
#else
    out->view = 0;
#endif
    out->active = active_channel;
    out->math = math_enabled;
    out->math_op = math_op;
    out->persistence = persist_enabled;
    out->bars = (uint8_t)scope_bars_mode_get();
    out->theme = (uint8_t)theme_get_id();
    out->auto_off = 0;
    for (uint8_t i = 0; i < auto_off_option_count(); i++)
        if (auto_off_option(i) == auto_off_mins()) out->auto_off = i;
    out->startup = (uint8_t)startup_mode;
}

void rd_slots(rd_slots_t *out)
{
    out->size_a = fw_loader_slot_size(0);
    out->crc_a = fw_loader_slot_crc(0);
    out->size_b = fw_loader_slot_size(1);
    out->crc_b = fw_loader_slot_crc(1);
}

/* ---------------------------------------------------------------- the capture and the reading */

bool rd_fine_expected(void)
{
    return fpga_acq_mode_requested() == FPGA_ACQ_AVERAGE;
}

bool rd_capture(rd_capture_t *out, uint8_t *samples[2], int8_t *fine[2], uint32_t *generation)
{
    if (current_mode != MODE_OSCILLOSCOPE || !fpga_data_ready()) return false;
    if (fw_loader_active()) return false;       /* the sample buffer holds a piece of an arriving image */
    const volatile uint8_t *rec[2] = { fpga_get_ch1_buf(), fpga_get_ch2_buf() };
    if (!rec[0] || !rec[1]) return false;

    /* The acquisition task commits both channels between two steps of the generation ( odd while it writes ): a
       copy inside one even generation is one capture. 0: nothing was committed yet. */
    uint32_t g = fpga_acq_frame_generation();
    if (g == 0u || (g & 1u) || g == *generation) return false;

    /* The settings of the capture, not of this moment: they may have changed since. The probe factor is the user's
       word about what is connected, so that one is of now. */
    const acq_stamp_t s = *fpga_acq_stamp();
    if (s.mixed) return false;       /* taken across a change of the input or of the time base: counted as skipped */

    const scope_state_t *ss = scope_state_get();
    for (int k = 0; k < 2; k++) {
        const channel_state_t *c = k ? &ss->ch2 : &ss->ch1;
        out->ch[k].on = s.on[k];
        out->ch[k].fine = false;
        out->ch[k].range = s.range[k];
        out->ch[k].probe = c->probe == PROBE_10X;
        out->ch[k].coupling = s.coupling[k] == COUPLING_AC;
        out->ch[k].input = input_kind[k] && s.coupling[k] == COUPLING_DC;
        out->ch[k].volts_per_code = scope_cal_mv_per_count((uint8_t)(k + 1), s.range[k]) / 1000.0f;
        out->ch[k].zero_q4 = scope_zero_q4((uint8_t)k, s.range[k], reference(k));
        if (!s.on[k]) continue;
        memcpy(samples[k], (const void *)rec[k], RD_RECORD);
        const volatile int8_t *fr = fpga_acq_frac(rec[k]);
        if (fr && fine[k]) {
            memcpy(fine[k], (const void *)fr, RD_RECORD);
            out->ch[k].fine = true;
        }
    }
    out->sample_rate_hz = scope_timebase_sample_rate(s.rate_idx);
    out->acquire = fpga_acq_record_peak() ? FPGA_ACQ_PEAK : fpga_acq_frac(rec[0]) ? FPGA_ACQ_AVERAGE : FPGA_ACQ_PLAIN;
    out->trigger_mode = s.mode;
    out->edge = s.edge;
    out->source = s.source;
    out->level = (uint16_t)(s.trigger_q4 < 16 ? 16 : s.trigger_q4 > 4064 ? 4064 : s.trigger_q4);
    out->triggered = s.triggered;
    out->trigger_index = s.triggered ? s.trigger_index : 0;

    if (fpga_acq_frame_generation() != g) return false;      /* torn: the next one */
    out->skipped = *generation ? (g - *generation) / 2u - 1u : 0u;      /* two steps a capture */
    *generation = g;
    return true;
}

/* The units of meter_data.h in the order of the protocol's Unit, None first. */
static uint8_t unit_of(const char *suffix)
{
    static const char *const names[] = { "V", "mV", "A", "mA", "Ohm", "kOhm", "MOhm", "Hz", "kHz", "MHz", "nF", "uF", "C", "F" };
    if (suffix)
        for (uint8_t i = 0; i < sizeof names / sizeof names[0]; i++)
            if (strcmp(suffix, names[i]) == 0) return (uint8_t)(i + 1u);
    return 0;
}

bool rd_reading(rd_reading_t *out, uint32_t *update)
{
    meter_reading_t r;
    if (current_mode != MODE_MULTIMETER) return false;
    if (!meter_data_snapshot(&r) || r.update_count == *update) return false;
    *update = r.update_count;

    out->mode = r.submode;
    out->result = (uint8_t)r.result_class;
    out->unit = unit_of(r.unit_suffix);
    out->decimals = 0;
    const char *s = r.display_str;
    out->has_value = s[0] >= '0' && s[0] <= '9';
    if (s[0] == '-') out->has_value = s[1] >= '0' && s[1] <= '9';
    const char *point = out->has_value ? strchr(s, '.') : NULL;
    if (point)
        while (point[1 + out->decimals] >= '0' && point[1 + out->decimals] <= '9' && out->decimals < 4) out->decimals++;
    out->value = r.value;
    out->has_reference = meter_rel_enabled;
    out->reference = meter_rel_reference;
    out->ac = r.is_ac;
    out->auto_range = r.is_auto_range;
    out->hold = meter_hold_enabled;
    return true;
}

/* ---------------------------------------------------------------- applying ( the input task ) */

int rd_set_horizontal(const rd_horizontal_t *set)
{
    scope_state_t *ss = scope_state_get();
    int result = RD_OK;

    if ((set->has & RD_H_TIME_BASE) && set->time_base < RD_TIMEBASES) {
        uint8_t old = ss->timebase_idx;
        ss->timebase_idx = set->time_base;
        if (!fpga_apply_timebase(set->time_base)) {
            ss->timebase_idx = old;                        /* the rate did not change */
            result = RD_REJECTED;
        }
    }
    if (set->has & RD_H_COLUMN) scope_trig_x_set(set->trigger_column);
    if ((set->has & RD_H_ACQUIRE) && !fpga_acq_mode_set((fpga_acquire_t)set->acquire)) result = RD_UNSUPPORTED;
    return result;
}

int rd_set_vertical(const rd_vertical_t *set)
{
    scope_state_t *ss = scope_state_get();
    const uint8_t k = set->channel ? 1u : 0u;
    channel_state_t *c = k ? &ss->ch2 : &ss->ch1;
    int result = RD_OK;
    rd_vertical_t want = *set;

    if (set->has & RD_V_INPUT) {
        input_kind[k] = set->input != 0;
        /* A logic line is taken switched on and DC coupled, unless the same message says otherwise. */
        if (set->input && !(set->has & RD_V_ENABLED) && !c->enabled) { want.has |= RD_V_ENABLED; want.enabled = 1; }
        if (set->input && !(set->has & RD_V_COUPLING) && c->coupling != COUPLING_DC) { want.has |= RD_V_COUPLING; want.coupling = 0; }
        set = &want;
    }
    if (set->has & RD_V_ENABLED) {
        c->enabled = set->enabled != 0;
        fpga_apply_channel_routing();
        input_trigger_source_follow();
    }
    if ((set->has & RD_V_RANGE) && set->range < RD_RANGES) {
        uint8_t old = c->vdiv_idx;
        c->vdiv_idx = set->range;
        if (!fpga_apply_vdiv((uint8_t)(k + 1u), set->range)) {
            c->vdiv_idx = old;
            result = RD_REJECTED;
        }
    }
    if (set->has & RD_V_COUPLING) {
        coupling_t to = set->coupling ? COUPLING_AC : COUPLING_DC;
        if (fpga_apply_coupling(k, (uint8_t)to)) c->coupling = to;
        else result = RD_REJECTED;
    }
    if (set->has & RD_V_PROBE) c->probe = set->probe ? PROBE_10X : PROBE_1X;
    return result;
}

int rd_set_trigger(const rd_trigger_t *set)
{
    scope_state_t *ss = scope_state_get();
    int result = RD_OK;
    bool arm = false;

    if ((set->has & RD_T_MODE) && set->mode < TRIG_COUNT) {
        ss->trigger.mode = (trigger_mode_t)set->mode;
        arm = true;
    }
    if (set->has & RD_T_EDGE) ss->trigger.edge = set->edge ? TRIG_FALLING : TRIG_RISING;
    if ((set->has & RD_T_SOURCE) && !input_trigger_source_set(set->source ? 1u : 0u)) result = RD_REJECTED;
    if ((set->has & RD_T_LEVEL) && !fpga_apply_trigger_q4(set->level)) result = RD_REJECTED;
    if (set->has & RD_T_RUNNING) {
        ss->running = set->running != 0;
        arm = arm || ss->running;
    }
    if (arm && ss->running && ss->trigger.mode == TRIG_SINGLE) fpga_acq_single_rearm();
    return result;
}

int rd_set_generator(const rd_generator_t *set)
{
    if ((set->has & RD_G_WAVEFORM) && set->waveform < SIGGEN_WAVEFORM_COUNT)
        siggen_set_waveform((siggen_waveform_t)set->waveform);
    if (set->has & RD_G_FREQUENCY) siggen_set_frequency(set->frequency);
    if (set->has & RD_G_AMPLITUDE) siggen_set_amplitude(set->amplitude);
    if (set->has & RD_G_OFFSET) siggen_set_offset(set->offset);
    if (set->has & RD_G_DUTY) siggen_set_duty_cycle(set->duty);
    if (set->has & RD_G_ON) siggen_enable(set->on != 0);
    return RD_OK;
}

int rd_set_meter(const rd_meter_t *set)
{
    if ((set->has & RD_M_MODE) && set->mode < METER_SUBMODE_COUNT && set->mode != meter_submode) {
        meter_autoselect_cancel();
        meter_function_set(set->mode);
    }
    if ((set->has & RD_M_VIEW) && set->view < METER_LAYOUT_COUNT) meter_layout = set->view;
    if ((set->has & RD_M_HOLD) && (set->hold != 0) != meter_hold_enabled) meter_hold_toggle_now();
    if ((set->has & RD_M_RELATIVE) && (set->relative != 0) != meter_rel_enabled) meter_toggle_relative();
    return RD_OK;
}

int rd_set_panel(const rd_panel_t *set)
{
    int result = RD_OK;
    if ((set->has & RD_P_MODE) && set->mode < MODE_COUNT && set->mode != current_mode)
        input_set_mode((device_mode_t)set->mode);
    if (set->has & RD_P_VIEW) {
#ifdef FEATURE_FFT
        if (set->view < SCOPE_VIEW_COUNT) input_set_scope_view((scope_view_t)set->view);
#else
        if (set->view) result = RD_UNSUPPORTED;
#endif
    }
    if (set->has & RD_P_ACTIVE) active_channel = set->active ? 1u : 0u;
    if (set->has & RD_P_MATH) math_enabled = set->math != 0;
    if (set->has & RD_P_MATH_OP) math_op = set->math_op;
    if (set->has & RD_P_PERSISTENCE) input_set_persistence(set->persistence != 0);
    if (set->has & RD_P_BARS) scope_bars_mode_set((scope_bars_mode_t)set->bars);
    if (set->has & RD_P_THEME) theme_set((theme_id_t)set->theme);
    if ((set->has & RD_P_AUTO_OFF) && set->auto_off < auto_off_option_count())
        auto_off_set_mins(auto_off_option(set->auto_off));
    if (set->has & RD_P_STARTUP) startup_mode = set->startup ? STARTUP_METER : STARTUP_SCOPE;
    return result;
}

int rd_do_meter_auto(void)
{
    if (current_mode != MODE_MULTIMETER) return RD_UNSUPPORTED;
    return meter_autoselect_start(700U) ? RD_OK : RD_BUSY;
}

bool rd_meter_auto_running(void)
{
    meter_autoselect_status_t st;
    meter_autoselect_get_status(&st);
    return st.state == METER_AUTOSELECT_RUNNING;
}

int rd_do_save_settings(void)
{
    uint32_t failures = settings_store_get_status()->write_failures;
    (void)settings_store_flush(now_ms());              /* false also when nothing had changed */
    return settings_store_get_status()->write_failures == failures ? RD_OK : RD_SAVE_FAILED;
}

/* ---------------------------------------------------------------- the zero calibration
 *
 * Range by range, both channels at once, DC coupled, free running: the mean of a record of each shorted input. The
 * acquisition runs on as ever; each pass of the input task looks whether a record of the range has come.
 */
#define ZERO_TIMEBASE   0x0Eu       /* 50 kS/s: a record is 20 ms, a period of the mains, which its mean cancels */
#define ZERO_SETTLE_MS  200u        /* the relays and the front end after a change of range */
#define ZERO_WAIT_MS    3000u       /* no capture of the range by then: something is wrong */

static struct {
    volatile bool running;
    uint8_t range, good;
    uint32_t since_ms, generation;
    scope_zero_t found;
    /* the settings it changes, to put back */
    rd_vertical_t vertical[2];
    rd_trigger_t trigger;
    rd_horizontal_t horizontal;
    uint8_t mode, view;
} zero;

bool rd_zeroing(void) { return zero.running; }

static int zero_end(int result)
{
    zero.running = false;
    for (uint8_t k = 0; k < 2; k++) {
        rd_vertical_t v = zero.vertical[k];
        v.has = RD_V_ENABLED | RD_V_RANGE | RD_V_COUPLING;
        (void)rd_set_vertical(&v);
    }
    rd_horizontal_t h = zero.horizontal;
    h.has = (uint8_t)(RD_H_TIME_BASE | (h.acquire ? RD_H_ACQUIRE : 0));
    (void)rd_set_horizontal(&h);
    rd_trigger_t t = zero.trigger;
    t.has = RD_T_MODE | RD_T_SOURCE | RD_T_RUNNING;
    (void)rd_set_trigger(&t);
#ifdef FEATURE_FFT
    if (zero.view == SCOPE_VIEW_XY && scope_view == SCOPE_VIEW_TIME) input_set_scope_view(SCOPE_VIEW_XY);
#endif
    if (zero.mode != MODE_OSCILLOSCOPE && current_mode == MODE_OSCILLOSCOPE)     /* unless a key has left it */
        input_set_mode((device_mode_t)zero.mode);
    return result;
}

static int zero_range(void)
{
    for (uint8_t k = 0; k < 2; k++) {
        const rd_vertical_t v = { .has = RD_V_RANGE, .channel = k, .range = zero.range };
        if (rd_set_vertical(&v) != RD_OK) return RD_REJECTED;
    }
    zero.good = 0;
    zero.since_ms = now_ms();
    zero.generation = fpga_acq_frame_generation();
    return RD_OK;
}

/* A key pressed or an image arriving: what is being measured is no longer what was set. */
static bool zero_disturbed(void)
{
    const scope_state_t *ss = scope_state_get();
    if (current_mode != MODE_OSCILLOSCOPE || fw_loader_active()) return true;
#ifdef FEATURE_FFT
    if (scope_view == SCOPE_VIEW_XY) return true;
#endif
    for (int k = 0; k < 2; k++) {
        const channel_state_t *c = k ? &ss->ch2 : &ss->ch1;
        if (!c->enabled || c->coupling != COUPLING_DC || c->vdiv_idx != zero.range ||
            reference(k) != zero.found.ref[k])
            return true;
    }
    return !ss->running || ss->timebase_idx != ZERO_TIMEBASE;
}

int rd_zero_start(void)
{
#if !(defined(FPGA_WARM_HANDOFF_TEST) && FPGA_WARM_HANDOFF_TEST)
    return RD_UNSUPPORTED;                  /* this build takes no live captures */
#endif
    if (zero.running || fw_loader_active()) return RD_BUSY;
    zero.mode = (uint8_t)current_mode;
    zero.view = 0;
    if (current_mode != MODE_OSCILLOSCOPE) input_set_mode(MODE_OSCILLOSCOPE);
#ifdef FEATURE_FFT
    zero.view = (uint8_t)scope_view;
    if (scope_view == SCOPE_VIEW_XY) input_set_scope_view(SCOPE_VIEW_TIME);
    scope_xy_note_view(false);              /* X-Y moves the offset references: they are put back now */
#endif
    for (uint8_t k = 0; k < 2; k++) rd_vertical(k, &zero.vertical[k]);
    rd_trigger(&zero.trigger);
    rd_horizontal(&zero.horizontal);
    for (int k = 0; k < 2; k++) zero.found.ref[k] = reference(k);
    zero.range = 0;
    zero.running = true;

    int r = RD_OK;
    for (uint8_t k = 0; k < 2 && r == RD_OK; k++) {
        const rd_vertical_t v = { .has = RD_V_ENABLED | RD_V_COUPLING, .channel = k, .enabled = 1, .coupling = 0 };
        r = rd_set_vertical(&v);
    }
    if (r == RD_OK) {
        const rd_trigger_t t = { .has = RD_T_MODE | RD_T_RUNNING, .mode = TRIG_AUTO, .running = 1 };
        r = rd_set_trigger(&t);
    }
    if (r == RD_OK) {
        const rd_horizontal_t h = { .has = (uint8_t)(RD_H_TIME_BASE | (zero.horizontal.acquire ? RD_H_ACQUIRE : 0)),
                                    .time_base = ZERO_TIMEBASE, .acquire = FPGA_ACQ_PLAIN };
        r = rd_set_horizontal(&h);
    }
    if (r == RD_OK) r = zero_range();
    return r == RD_OK ? RD_OK : zero_end(r);
}

int rd_zero_poll(void)
{
    if (!zero.running) return RD_OK;
    const uint32_t waited = now_ms() - zero.since_ms;
    if (zero_disturbed() || waited >= ZERO_WAIT_MS) return zero_end(RD_ZERO_FAILED);

    const uint32_t g = fpga_acq_frame_generation();
    if (waited < ZERO_SETTLE_MS || !fpga_data_ready() || (g & 1u) || g == zero.generation) return RD_RUNNING;
    zero.generation = g;
    const acq_stamp_t s = *fpga_acq_stamp();
    if (s.mixed || s.range[0] != zero.range || s.range[1] != zero.range || !s.on[0] || !s.on[1]) return RD_RUNNING;
    if (++zero.good < 2) return RD_RUNNING;         /* the first may have begun before the change */

    const uint16_t q4[2] = { scope_zero_of_record(fpga_get_ch1_buf(), RD_RECORD),
                             scope_zero_of_record(fpga_get_ch2_buf(), RD_RECORD) };
    if (fpga_acq_frame_generation() != g) return RD_RUNNING;       /* torn: the next one */
    if (!q4[0] || !q4[1]) return zero_end(RD_ZERO_FAILED);
    zero.found.q4[0][zero.range] = q4[0];
    zero.found.q4[1][zero.range] = q4[1];

    if (++zero.range < RD_RANGES) {
        const int r = zero_range();
        return r == RD_OK ? RD_RUNNING : zero_end(r);
    }
    if (!scope_zero_consistent(&zero.found) || !scope_zero_store(&zero.found)) return zero_end(RD_ZERO_FAILED);
    return zero_end(RD_OK);
}

/* ---------------------------------------------------------------- the custom wave and the backlight */

_Static_assert(RD_WAVE_POINTS == SIGGEN_CUSTOM_POINTS, "a GeneratorWave is the whole custom period");

static uint32_t wave_version;
static uint8_t backlight = 100, lit = 100;          /* the boot code lights the screen fully */

void rd_set_wave(const uint8_t *points)
{
    siggen_set_custom(points);
    wave_version++;
}

uint32_t rd_wave(uint8_t *points)
{
    if (points) memcpy(points, siggen_custom(), RD_WAVE_POINTS);
    return wave_version;
}

uint8_t rd_backlight(void) { return backlight; }
void rd_set_backlight(uint8_t percent) { backlight = percent > 100 ? 100 : percent; }

void rd_light(bool dimmed)
{
    const uint8_t want = dimmed && backlight > 50 ? 50 : backlight;
    if (want == lit) return;
    lit = want;
    lcd_set_brightness(want);
}

/* What a new instrument has, applied the way a client would change it: the FPGA follows. */
void rd_do_reset_settings(void)
{
    device_config_t d;
    config_init_defaults(&d);
    for (uint8_t k = 0; k < 2; k++) {
        const rd_vertical_t v = { .has = RD_V_INPUT | RD_V_ENABLED | RD_V_RANGE | RD_V_COUPLING | RD_V_PROBE, .channel = k,
                                  .input = 0, .enabled = 1, .range = k ? d.scope_ch2_vdiv : d.scope_ch1_vdiv,
                                  .coupling = 0, .probe = 0 };
        (void)rd_set_vertical(&v);
    }
    const rd_horizontal_t h = { .has = RD_H_TIME_BASE | RD_H_ACQUIRE, .time_base = d.scope_timebase, .acquire = 0 };
    (void)rd_set_horizontal(&h);
    const rd_trigger_t t = { .has = RD_T_MODE | RD_T_EDGE | RD_T_SOURCE | RD_T_RUNNING, .mode = d.scope_trigger_mode,
                             .edge = d.scope_trigger_edge, .source = 0, .running = 1 };
    (void)rd_set_trigger(&t);
    const rd_generator_t g = { .has = RD_G_ON | RD_G_WAVEFORM | RD_G_FREQUENCY | RD_G_AMPLITUDE | RD_G_OFFSET | RD_G_DUTY,
                               .on = 0, .waveform = d.siggen_waveform, .frequency = d.siggen_frequency,
                               .amplitude = d.siggen_amplitude, .offset = d.siggen_offset, .duty = 50 };
    (void)rd_set_generator(&g);
    uint8_t sine[RD_WAVE_POINTS];
    siggen_reset_custom();
    memcpy(sine, siggen_custom(), sizeof sine);
    rd_set_wave(sine);
    const rd_meter_t m = { .has = RD_M_MODE | RD_M_VIEW | RD_M_HOLD | RD_M_RELATIVE, .mode = d.meter_submode,
                           .view = d.meter_layout, .hold = 0, .relative = 0 };
    (void)rd_set_meter(&m);
    const rd_panel_t p = { .has = RD_P_MATH | RD_P_MATH_OP | RD_P_PERSISTENCE | RD_P_BARS | RD_P_THEME,
                           .math = 0, .math_op = d.math_op, .persistence = 0, .bars = d.scope_bars_mode, .theme = d.theme };
    (void)rd_set_panel(&p);
    auto_off_set_mins(d.auto_shutdown_mins);
    rd_set_backlight(100);
}

void rd_do_power_off(void) { input_power_off(); }

void rd_do_changed(void)
{
    uint32_t now = now_ms();
    settings_store_note_change(now);
    (void)settings_store_service(now);
    (void)ui_request_redraw_all();
}

/* ---------------------------------------------------------------- any task */

void rd_wake(void) { (void)input_inject_button(BTN_NONE); }    /* a full queue: its next pass */

void rd_press_key(uint8_t key)
{
    if (key < BTN_POWER) (void)button_scan_inject((uint8_t)((key + 1u) | BTN_CLIENT));   /* Key.CH1 is BTN_CH1 == 1 */
}

void rd_beep(uint32_t ms) { continuity_buzzer_force_ms(ms); }

/* ---------------------------------------------------------------- firmware image ( the shell task ) */

static int loader_problem(void)
{
    switch (fw_loader_error()) {
    case FW_LOADER_ERR_NONE: return RD_OK;
    case FW_LOADER_ERR_FLASH: return RD_FLASH_ERROR;
    case FW_LOADER_ERR_NO_IMAGE: return RD_NO_IMAGE;
    case FW_LOADER_ERR_NO_BUFFER: return RD_BUSY;
    default: return RD_BAD_IMAGE;
    }
}

int rd_image_begin(uint32_t size, uint32_t crc32, uint8_t slot)
{
    if (fw_loader_active()) return RD_BUSY;
    return fw_loader_begin(size, crc32, slot) ? RD_OK : loader_problem();
}

void rd_image_write(const uint8_t *bytes, uint32_t len)
{
    while (len && fw_loader_active()) {
        uint16_t n = len > 0x8000u ? 0x8000u : (uint16_t)len;
        fw_loader_feed(bytes, n);
        bytes += n;
        len -= n;
    }
}

int rd_image_end(void)
{
    if (fw_loader_state() == FW_LOADER_STAGED) return RD_OK;
    if (fw_loader_active()) {                           /* shorter than announced */
        fw_loader_abort();
        return RD_BAD_IMAGE;
    }
    int r = loader_problem();
    return r == RD_OK ? RD_BAD_IMAGE : r;
}

void rd_image_abort(void)
{
    if (fw_loader_active()) fw_loader_abort();
}

int rd_image_install(uint8_t slot)
{
    if (!fw_loader_install_slot(slot)) return loader_problem();
    return RD_OK;
}
