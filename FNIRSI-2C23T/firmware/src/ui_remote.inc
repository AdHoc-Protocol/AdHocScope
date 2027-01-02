// Included at the end of ui.c: the AdHoc session ( remote.c ) reads and changes the instrument here, through the
// same functions as the keys. See remote_ui.h.
#include "remote_ui.h"

// Logic lines: a channel read by a threshold ( Vertical.logic ). The choice is the client's, the screen draws analog
// traces.
static uint8_t remote_logic_on[2];
static int16_t remote_logic_mv[2] = {1650, 1650};
enum { REMOTE_LOGIC_HYSTERESIS = 3 }; // LOGIC_HYSTERESIS of the description: the generated C carries no constants
static uint8_t ui_remote_logic_bits[gen·__·FNIRSI2C23T_Frame·logic·ARRAY_LEN_MAX];
_Static_assert(sizeof ui_remote_logic_bits * 8u == SCOPE_SAMPLE_BYTES, "a bit for every byte of the record");

// Millivolts at the input of one code of a range, without the probe: what Info says.
static float ui_remote_mv_per_code(unsigned ch, unsigned range) {
#if HW_TARGET_HW40
    if (scope_cal_mv_per_code[ch][range]) return scope_cal_mv_per_code[ch][range];
#else
    (void)ch;
#endif
    return (float)SCOPE_ADC_MV_NUMERATOR / (float)scope_vdiv_range_code[range];
}

// ---------------------------------------------------------------- settings

gen·__·FNIRSI2C23T_Horizontal ui_remote_horizontal(void) {
    gen·__·FNIRSI2C23T_Horizontal p = gen·__·FNIRSI2C23T_Horizontal·from_u64(gen·__·FNIRSI2C23T_Horizontal·DEFAULT);
    gen·__·FNIRSI2C23T_Horizontal·set_time_div(&p, (gen·__·FNIRSI2C23T_TimeDiv)scope_safe_timebase());
    gen·__·FNIRSI2C23T_Horizontal·set_trigger_position(&p, scope_h_pos);
    gen·__·FNIRSI2C23T_Horizontal·set_display(&p, (gen·__·FNIRSI2C23T_Display)scope_safe_display());
    return p;
}

gen·__·FNIRSI2C23T_Vertical ui_remote_vertical(uint8_t channel) {
    gen·__·FNIRSI2C23T_Vertical p = gen·__·FNIRSI2C23T_Vertical·from_u64(gen·__·FNIRSI2C23T_Vertical·DEFAULT);
    gen·__·FNIRSI2C23T_Vertical·set_channel(&p, (gen·__·TwoChannels)channel);
    gen·__·FNIRSI2C23T_Vertical·set_enabled(&p, scope_ch_enabled[channel]);
    gen·__·FNIRSI2C23T_Vertical·set_volts_div(&p, (gen·__·FNIRSI2C23T_VoltsDiv)scope_channel_range_index(channel));
    gen·__·FNIRSI2C23T_Vertical·set_probe(&p, (gen·__·Probe)scope_probe_x10[channel]);
    gen·__·FNIRSI2C23T_Vertical·set_coupling(&p, (gen·__·CouplingAcDc)scope_coupling_dc[channel]);
    gen·__·FNIRSI2C23T_Vertical·set_zero_offset(&p, (int8_t)scope_zero_offset[channel]);
    gen·__·FNIRSI2C23T_Vertical·set_logic(&p, remote_logic_on[channel]);
    gen·__·FNIRSI2C23T_Vertical·set_threshold_mv(&p, remote_logic_mv[channel]);
    return p;
}

gen·__·FNIRSI2C23T_Trigger ui_remote_trigger(void) {
    gen·__·FNIRSI2C23T_Trigger p = gen·__·FNIRSI2C23T_Trigger·from_u64(gen·__·FNIRSI2C23T_Trigger·DEFAULT);
    gen·__·FNIRSI2C23T_Trigger·set_mode(&p, (gen·__·FNIRSI2C23T_TriggerMode)ui.scope_trigger_mode);
    gen·__·FNIRSI2C23T_Trigger·set_edge(&p, (gen·__·Edge)(ui.scope_trigger_edge != 0));
    gen·__·FNIRSI2C23T_Trigger·set_source(&p, (gen·__·TwoChannels)scope_trigger_source_index());
    gen·__·FNIRSI2C23T_Trigger·set_level(&p, ui.scope_trigger_level);
    gen·__·FNIRSI2C23T_Trigger·set_running(&p, ui.mode == UI_MODE_SCOPE && ui.running);
    return p;
}

void ui_remote_generator(gen·__·FNIRSI2C23T_Generator *p) {
    gen·__·FNIRSI2C23T_Generator·set_on(p, gen_running);
    gen·__·FNIRSI2C23T_Generator·set_waveform(p, (gen·__·FNIRSI2C23T_Waveform)ui.gen_wave);
    p->frequency_hz = ui.gen_freq_hz;
    gen·__·FNIRSI2C23T_Generator·set_duty_percent(p, ui.gen_duty_percent);
    gen·__·FNIRSI2C23T_Generator·set_amplitude_dv(p, ui.gen_amp_tenths_v);
    gen·__·FNIRSI2C23T_Generator·set_sweep(p, (gen·__·FNIRSI2C23T_SweepMode)gen_sweep_mode);
    p->sweep_start_hz = siggen_sweep_start_hz;
    p->sweep_stop_hz = siggen_sweep_stop_hz;
    p->sweep_ms = gen_sweep_ms;
    gen·__·FNIRSI2C23T_Generator·set_fm(p, gen_fm_mode != 0);
    gen·__·FNIRSI2C23T_Generator·set_fm_source(p, (gen·__·FNIRSI2C23T_FmSource)gen_fm_source);
    gen·__·FNIRSI2C23T_Generator·set_fm_hz(p, (uint8_t)gen_fm_freq_hz);
    if (gen_drawn && ui.gen_wave == SIGGEN_WAVE_ARBITRARY) gen·__·FNIRSI2C23T_Generator·set_table(p, arb_samples);
}

gen·__·FNIRSI2C23T_Meter ui_remote_meter(void) {
    gen·__·FNIRSI2C23T_Meter p = gen·__·FNIRSI2C23T_Meter·from_u64(gen·__·FNIRSI2C23T_Meter·DEFAULT);
    gen·__·FNIRSI2C23T_Meter·set_mode(&p, (gen·__·FNIRSI2C23T_MeterMode)ui.dmm_mode);
    gen·__·FNIRSI2C23T_Meter·set_hold(&p, dmm_hold_active);
    gen·__·FNIRSI2C23T_Meter·set_relative(&p, dmm_rel_active);
    return p;
}

gen·__·FNIRSI2C23T_Panel ui_remote_panel(void) {
    gen·__·FNIRSI2C23T_Panel p = gen·__·FNIRSI2C23T_Panel·from_u64(gen·__·FNIRSI2C23T_Panel·DEFAULT);
    gen·__·FNIRSI2C23T_Panel·set_mode(&p, (gen·__·FNIRSI2C23T_DeviceMode)ui.mode);
    gen·__·FNIRSI2C23T_Panel·set_brightness(&p, ui_settings.brightness_level);
    gen·__·FNIRSI2C23T_Panel·set_beep_volume(&p, ui_settings.beep_level);
    gen·__·FNIRSI2C23T_Panel·set_sleep(&p, (gen·__·FNIRSI2C23T_SleepAfter)ui_settings.sleep_enabled);
    gen·__·FNIRSI2C23T_Panel·set_startup(&p, (gen·__·FNIRSI2C23T_StartScreen)ui_settings.startup_screen);
    return p;
}

// ---------------------------------------------------------------- reports

static float ui_remote_mv[2][SCOPE_VDIV_COUNT];

// "vYYYY.MM.PP" as numbers.
static const char *ui_remote_number(const char *s, uint32_t *out) {
    uint32_t n = 0;
    while (*s && (*s < '0' || *s > '9')) ++s;
    while (*s >= '0' && *s <= '9') n = n * 10u + (uint32_t)(*s++ - '0');
    *out = n;
    return s;
}

void ui_remote_info(gen·__·FNIRSI2C23T_Info *p) {
    uint32_t year, month, patch;
    ui_remote_number(ui_remote_number(ui_remote_number(FIRMWARE_VERSION_TEXT, &year), &month), &patch);
    gen·__·FNIRSI2C23T_Info·set_version_year(p, (uint16_t)year);
    gen·__·FNIRSI2C23T_Info·set_version_month(p, (uint8_t)month);
    p->version_patch = (uint8_t)patch;
    gen·__·FNIRSI2C23T_Info·set_hw40(p, HW_TARGET_HW40);
    p->adc_tick_ns = FPGA_ADC_TICK_NS; // before HW4.0 the clock of the unit decides it
    for (unsigned ch = 0; ch < 2u; ++ch) {
        for (unsigned r = 0; r < SCOPE_VDIV_COUNT; ++r) {
            ui_remote_mv[ch][r] = ui_remote_mv_per_code(ch, r);
        }
    }
    p->ch1_mv_per_code.values = ui_remote_mv[0];
    p->ch2_mv_per_code.values = ui_remote_mv[1];
    p->ch1_mv_per_code.length = p->ch1_mv_per_code.size = SCOPE_VDIV_COUNT;
    p->ch2_mv_per_code.length = p->ch2_mv_per_code.size = SCOPE_VDIV_COUNT;
    p->ch1_mv_per_code_some = p->ch2_mv_per_code_some = true;
}

gen·__·FNIRSI2C23T_Health ui_remote_health(void) {
    gen·__·FNIRSI2C23T_Health p = gen·__·FNIRSI2C23T_Health·from_u64(gen·__·FNIRSI2C23T_Health·DEFAULT);
    gen·__·FNIRSI2C23T_Health·set_battery(&p, (gen·__·BatteryVolts)battery_millivolts());
    gen·__·FNIRSI2C23T_Health·set_battery_percent(&p, battery_percent());
    gen·__·FNIRSI2C23T_Health·set_charging(&p, battery_is_charging() != 0);
    return p;
}

gen·__·FNIRSI2C23T_UpdateStatus ui_remote_update(void) {
    fw_update_status_t status;
    fw_update_status(&status);
    gen·__·FNIRSI2C23T_UpdateStatus p = gen·__·FNIRSI2C23T_UpdateStatus·from_u64(gen·__·FNIRSI2C23T_UpdateStatus·DEFAULT);
    gen·__·FNIRSI2C23T_UpdateStatus·set_state(&p, (gen·__·FNIRSI2C23T_UpdateStatus_State)status.state);
    gen·__·FNIRSI2C23T_UpdateStatus·set_error(&p, (gen·__·FNIRSI2C23T_UpdateStatus_Error)status.error);
    gen·__·FNIRSI2C23T_UpdateStatus·set_staged_bytes(&p, status.bytes);
    gen·__·FNIRSI2C23T_UpdateStatus·set_expected_bytes(&p, status.expected_size);
    return p;
}

// ---------------------------------------------------------------- data

static gen·__·FNIRSI2C23T_Scale ui_remote_scale(uint8_t ch) {
    gen·__·FNIRSI2C23T_Scale s = gen·__·FNIRSI2C23T_Scale·new(0);
    gen·__·FNIRSI2C23T_Scale·set_volts_div(&s, (gen·__·FNIRSI2C23T_VoltsDiv)scope_channel_range_index(ch));
    gen·__·FNIRSI2C23T_Scale·set_probe(&s, (gen·__·Probe)scope_probe_x10[ch]);
    gen·__·FNIRSI2C23T_Scale·set_coupling(&s, (gen·__·CouplingAcDc)scope_coupling_dc[ch]);
    if (remote_logic_on[ch]) gen·__·FNIRSI2C23T_Scale·set_threshold_mv(&s, remote_logic_mv[ch]);
    else gen·__·FNIRSI2C23T_Scale·threshold_mv_to_null(&s);
    return s;
}

// The codes of a logic line: a sample above `rise` makes it 1, below `fall` 0, between them it stays.
typedef struct {
    int32_t rise, fall;
    uint32_t level;
} remote_line_t;

static remote_line_t ui_remote_line(uint8_t ch, uint8_t first) {
    float mv = ui_remote_mv_per_code(ch, scope_channel_range_index(ch)) * (scope_probe_x10[ch] ? 10.0f : 1.0f);
    float codes = (float)remote_logic_mv[ch] / mv;
    int32_t at = 128 + (int32_t)(codes < 0 ? codes - 0.5f : codes + 0.5f);
    remote_line_t line = {at + REMOTE_LOGIC_HYSTERESIS, at - REMOTE_LOGIC_HYSTERESIS, first > at};
    return line;
}

static inline uint32_t ui_remote_level(remote_line_t *line, int32_t code) {
    if (code > line->rise) line->level = 1u;
    else if (code < line->fall) line->level = 0u;
    return line->level;
}

// The record as bits, the first sample lowest: of one channel a bit a sample, of both CH1 and CH2 side by side.
static void ui_remote_pack_logic(void) {
    const uint8_t *s = scope_samples;
    uint8_t *out = ui_remote_logic_bits;
    if (scope_record_channel) {
        remote_line_t line = ui_remote_line((uint8_t)(scope_record_channel - 1u), s[0]);
        for (uint32_t i = 0; i < SCOPE_SAMPLE_BYTES; i += 8u) {
            uint32_t bits = 0;
            for (uint32_t k = 0; k < 8u; ++k) bits |= ui_remote_level(&line, s[i + k]) << k;
            out[i >> 3] = (uint8_t)bits;
        }
        return;
    }
    remote_line_t a = ui_remote_line(0, s[0]), b = ui_remote_line(1, s[1]);
    for (uint32_t i = 0; i < SCOPE_SAMPLE_BYTES; i += 8u) {
        uint32_t bits = 0;
        for (uint32_t k = 0; k < 8u; k += 2u)
            bits |= (ui_remote_level(&a, s[i + k]) | ui_remote_level(&b, s[i + k + 1u]) << 1) << k;
        out[i >> 3] = (uint8_t)bits;
    }
}

static void ui_remote_bytes(adhoc·collections·UByteList *list, const uint8_t *values, uint32_t count) {
    list->values = (uint8_t *)values;
    list->length = list->size = (int32_t)count;
}

// The record goes as it is, straight from the capture buffer: remote_holds keeps it until it has left. When every
// channel taken is a logic line its bits go instead, and the capture buffer is free at once.
bool ui_remote_frame(gen·__·FNIRSI2C23T_Frame *p, uint32_t *seen) {
    if (ui.mode != UI_MODE_SCOPE || !scope_frame_valid || scope_slow_roll_active() || (uint32_t)scope_frame_id == *seen)
        return false;
    *seen = scope_frame_id; // the number of the capture goes in the header of the pack
    gen·__·FNIRSI2C23T_Frame·set_time_div(p, (gen·__·FNIRSI2C23T_TimeDiv)scope_safe_timebase());
    p->sample_interval_ns = scope_sample_interval_ns();
    gen·__·FNIRSI2C23T_Frame·set_trigger_mode(p, (gen·__·FNIRSI2C23T_TriggerMode)ui.scope_trigger_mode);
    gen·__·FNIRSI2C23T_Frame·set_edge(p, (gen·__·Edge)(ui.scope_trigger_edge != 0));
    gen·__·FNIRSI2C23T_Frame·set_source(p, (gen·__·TwoChannels)scope_trigger_source_index());
    p->level = ui.scope_trigger_level;
    if (scope_trigger_locked) p->trigger_index = scope_trigger_anchor();
    else gen·__·FNIRSI2C23T_Frame·trigger_index_to_null(p);
    if (scope_record_channel) gen·__·FNIRSI2C23T_Frame·set_mono(p, (gen·__·TwoChannels)(scope_record_channel - 1u));
    else gen·__·FNIRSI2C23T_Frame·mono_to_null(p);
    gen·__·FNIRSI2C23T_Frame·set_peak(p, scope_frame_peak != 0);
    gen·__·FNIRSI2C23T_Frame·set_running(p, ui.running != 0);
    if (scope_ch_enabled[0] && scope_record_channel != 2u) p->ch1 = ui_remote_scale(0);
    else gen·__·FNIRSI2C23T_Frame·ch1_to_null(p);
    if (scope_ch_enabled[1] && scope_record_channel != 1u) p->ch2 = ui_remote_scale(1);
    else gen·__·FNIRSI2C23T_Frame·ch2_to_null(p);
    uint8_t taken1 = scope_ch_enabled[0] && scope_record_channel != 2u;
    uint8_t taken2 = scope_ch_enabled[1] && scope_record_channel != 1u;
    uint8_t logic = !scope_frame_peak && (taken1 || taken2) && (!taken1 || remote_logic_on[0]) &&
                    (!taken2 || remote_logic_on[1]);
    if (logic) {
        ui_remote_pack_logic();
        ui_remote_bytes(&p->logic, ui_remote_logic_bits, sizeof ui_remote_logic_bits);
        ui_remote_bytes(&p->samples, 0, 0); // nothing holds the capture buffer
    } else {
        ui_remote_bytes(&p->samples, scope_samples, SCOPE_SAMPLE_BYTES);
    }
    p->logic_some = logic;
    p->samples_some = !logic;
    return true;
}

static uint8_t ui_remote_roll_bytes[3][gen·__·FNIRSI2C23T_Roll·ranges·ARRAY_LEN_MAX];

// The points the client does not have yet, the oldest first, copied out of the record the screen is drawn from.
bool ui_remote_roll(gen·__·FNIRSI2C23T_Roll *p, uint32_t *seen) {
    if (ui.mode != UI_MODE_SCOPE || !scope_slow_roll_active()) return false;
    if (*seen > scope_roll_total) *seen = 0; // a new roll started
    uint32_t fresh = scope_roll_total - *seen;
    if (fresh > roll_front.count) fresh = roll_front.count;
    if (!fresh) return false;
    uint32_t n = fresh < gen·__·FNIRSI2C23T_Roll·ranges·ARRAY_LEN_MAX ? fresh : gen·__·FNIRSI2C23T_Roll·ranges·ARRAY_LEN_MAX;
    uint16_t first = (uint16_t)(roll_front.count - fresh);
    for (uint32_t i = 0; i < n; ++i) {
        uint16_t at = roll_index(&roll_front, (uint16_t)(first + i));
        ui_remote_roll_bytes[0][i] = roll_front.raw[0][at];
        ui_remote_roll_bytes[1][i] = roll_front.raw[1][at];
        ui_remote_roll_bytes[2][i] = roll_front.ranges[at];
    }
    p->first = scope_roll_total - fresh;
    *seen = p->first + n;
    gen·__·FNIRSI2C23T_Roll·set_time_div(p, (gen·__·FNIRSI2C23T_TimeDiv)scope_safe_timebase());
    p->interval_ms = scope_roll_sample_ms(scope_safe_timebase());
    if (scope_ch_enabled[0]) p->ch1 = ui_remote_scale(0);
    else gen·__·FNIRSI2C23T_Roll·ch1_to_null(p);
    if (scope_ch_enabled[1]) p->ch2 = ui_remote_scale(1);
    else gen·__·FNIRSI2C23T_Roll·ch2_to_null(p);
    ui_remote_bytes(&p->ch1_samples, ui_remote_roll_bytes[0], n);
    ui_remote_bytes(&p->ch2_samples, ui_remote_roll_bytes[1], n);
    ui_remote_bytes(&p->ranges, ui_remote_roll_bytes[2], n);
    p->ch1_samples_some = p->ch2_samples_some = p->ranges_some = true;
    return true;
}

uint32_t ui_remote_reading_count(void) {
    return ui.mode == UI_MODE_DMM ? dmm_reading_count : 0;
}

// The units of the meter driver, in the order of the protocol's Unit after None.
static gen·__·FNIRSI2C23T_Unit ui_remote_unit(const char *unit) {
    static const char names[][5] = {"V", "MV", "A", "MA", "UA", "OHM", "KOHM", "MOHM", "F", "NF", "UF", "MF"};
    for (unsigned i = 0; i < sizeof(names) / sizeof(names[0]); ++i) {
        if (__builtin_strcmp(unit, names[i]) == 0) return (gen·__·FNIRSI2C23T_Unit)(gen·__·FNIRSI2C23T_Unit·V + i);
    }
    if (__builtin_strcmp(unit, "DEG") == 0)
        return ui.dmm_mode == DMM_MODE_TEMP_F ? gen·__·FNIRSI2C23T_Unit·degF : gen·__·FNIRSI2C23T_Unit·degC;
    return gen·__·FNIRSI2C23T_Unit·None;
}

// The reading itself: HOLD and REL stay on the screen, a client computes its own.
gen·__·FNIRSI2C23T_MeterReading ui_remote_reading(void) {
    gen·__·FNIRSI2C23T_MeterReading p = gen·__·FNIRSI2C23T_MeterReading·from_u64(gen·__·FNIRSI2C23T_MeterReading·DEFAULT);
    gen·__·FNIRSI2C23T_MeterState state = gen·__·FNIRSI2C23T_MeterState·Waiting;
    gen·__·FNIRSI2C23T_Unit unit = gen·__·FNIRSI2C23T_Unit·None;
    gen·__·FNIRSI2C23T_MeterReading·reading_to_null(&p);
    if (dmm_reading_is_real()) {
        if (ui.dmm_mode == DMM_MODE_LIVE) {
            state = dmm_live_wire_active() ? gen·__·FNIRSI2C23T_MeterState·Live : gen·__·FNIRSI2C23T_MeterState·NoLive;
        } else if (dmm_value_is_numeric() && !dmm_live_open_display()) {
            state = gen·__·FNIRSI2C23T_MeterState·Value;
            unit = ui_remote_unit(dmm_unit_text());
            gen·__·FNIRSI2C23T_MeterReading·set_reading(&p, (gen·__·FNIRSI2C23T_MeterValue)dmm_display_fixed_value());
        } else {
            const char *text = dmm_live_display_value();
            state = __builtin_strcmp(text, "OPEN") == 0 ? gen·__·FNIRSI2C23T_MeterState·Open :
                    __builtin_strcmp(text, "AUTO") == 0 ? gen·__·FNIRSI2C23T_MeterState·Searching : gen·__·FNIRSI2C23T_MeterState·Other;
            unit = ui_remote_unit(dmm_unit_text());
        }
    }
    gen·__·FNIRSI2C23T_MeterReading·set_mode(&p, (gen·__·FNIRSI2C23T_MeterMode)ui.dmm_mode);
    gen·__·FNIRSI2C23T_MeterReading·set_state(&p, state);
    gen·__·FNIRSI2C23T_MeterReading·set_unit(&p, unit);
    gen·__·FNIRSI2C23T_MeterReading·set_ac(&p, dmm_reading_is_ac() != 0);
    gen·__·FNIRSI2C23T_MeterReading·set_continuity(&p, dmm_diode_continuity_active() != 0);
    return p;
}

// ---------------------------------------------------------------- the screen while a client is at work

// A client that takes captures, readings or settings has the instrument to itself: the screen says so once, nothing
// is drawn or computed for it, and captures follow one another. A key brings the screen back until the client leaves.
static uint8_t remote_woken, remote_waking_key;

static void ui_remote_note(void *ctx) {
    (void)ctx;
    lcd_fill(RGB565(0, 0, 0));
    lcd_text_center(0, 76, LCD_WIDTH, "REMOTE CONTROL", RGB565(0, 220, 0), RGB565(0, 0, 0), 3);
    lcd_text_center(0, 128, LCD_WIDTH, "Press any button", RGB565(255, 255, 255), RGB565(0, 0, 0), 2);
    lcd_text_center(0, 150, LCD_WIDTH, "to show the screen", RGB565(255, 255, 255), RGB565(0, 0, 0), 2);
}

static void ui_remote_hide(void) {
    remote_blank = 1;
    lcd_defer_panel(0);
    lcd_render(ui_remote_note, 0);
    ui_backlight_apply();
}

// What was not computed meanwhile is, and everything is drawn anew.
static void ui_remote_show(void) {
    remote_blank = 0;
    ui_backlight_apply();
    if (ui.mode == UI_MODE_SCOPE && scope_frame_valid && !scope_slow_roll_active()) scope_compute_stats();
    scope_trace_invalidate();
    last_full_scene_key = 0xFF;
    ui_render();
}

// A firmware that is coming is shown: the screen says not to switch the instrument off.
static void ui_remote_screen(void) {
    fw_update_status_t update;
    fw_update_status(&update);
    uint8_t updating = update.state == FW_UPDATE_STATE_STAGING || update.state == FW_UPDATE_STATE_READY ||
                       update.state == FW_UPDATE_STATE_APPLYING;
    uint8_t blank = !remote_woken && !updating && remote_watches();
    if (blank == remote_blank) return;
    if (!blank) {
        ui_remote_show();
        return;
    }
    // a menu left open would stop the captures, and nobody sees it to close it
    if (ui.overlay != UI_OVERLAY_NONE) ui_open_mode_menu_item((uint8_t)ui.mode);
    ui_remote_hide();
}

// 1: the key is taken - all it did was bring the screen back.
static uint8_t ui_remote_key(uint32_t events) {
    if (remote_blank) {
        remote_woken = remote_waking_key = 1;
        ui.sleep_ms = 0;
        ui.sleep_due = 0;
        ui_remote_show();
        return 1;
    }
    if (remote_waking_key && (events & KEY_REPEAT)) return 1; // the key that woke is still held
    remote_waking_key = 0;
    return 0;
}

void ui_remote_left(void) {
    remote_woken = 0; // the screen follows at the next tick
    remote_logic_on[0] = remote_logic_on[1] = 0;
    remote_logic_mv[0] = remote_logic_mv[1] = 1650;
}

// Nothing to capture for: the screen is off and the client takes no captures. Auto set, calibration, Bode and a single
// shot go on: they end by themselves and their result is in the settings.
static uint8_t ui_remote_no_capture(void) {
    return remote_blank && !remote_takes_frames() && ui.scope_trigger_mode != SCOPE_TRIGGER_SINGLE &&
           !scope_auto_time_active && !scope_auto_channel_mask && !scope_auto_zero_active && !bode_is_sweeping;
}

// The main loop does not rest: the next capture goes as soon as the last one has left.
uint8_t ui_remote_busy(void) {
    return remote_blank && remote_takes_frames() && ui.mode == UI_MODE_SCOPE && ui.running &&
           ui.overlay == UI_OVERLAY_NONE && !scope_slow_roll_active();
}

// ---------------------------------------------------------------- commands

static void ui_remote_redraw(void) {
    if (ui.overlay == UI_OVERLAY_NONE) ui_render_mode_content();
}

// The analog front end is driven only while the oscilloscope is on screen; entering it applies the variables.
static void ui_remote_scope_apply(void) {
    if (ui.mode == UI_MODE_SCOPE) scope_apply_settings();
    else scope_sanitize_state();
}

void ui_remote_set_horizontal(gen·__·FNIRSI2C23T_Horizontal p) {
    if (scope_auto_zero_active) return;
    if (gen·__·FNIRSI2C23T_Horizontal·time_div_hasValue(&p) && !scope_frame_held()) {
        uint8_t timebase = (uint8_t)gen·__·FNIRSI2C23T_Horizontal·time_div(&p);
        if (timebase < SCOPE_TIMEBASE_COUNT && timebase != ui.scope_timebase) {
            scope_auto_cancel();
            ui.scope_timebase = timebase;
            scope_h_pos = scope_h_pos_from_value();
            scope_cursor_time_sync_screen();
            ui_remote_scope_apply();
        }
    }
    if (gen·__·FNIRSI2C23T_Horizontal·trigger_position_hasValue(&p)) scope_set_h_pos(gen·__·FNIRSI2C23T_Horizontal·trigger_position(&p));
    if (gen·__·FNIRSI2C23T_Horizontal·display_hasValue(&p)) {
        uint8_t display = (uint8_t)gen·__·FNIRSI2C23T_Horizontal·display(&p);
        if (display < SCOPE_DISPLAY_COUNT && display != ui.scope_display) {
            scope_clear_hold_zoom();
            ui.scope_display = display;
            scope_trigger_reset();
            scope_trace_invalidate();
        }
    }
    ui_remote_redraw();
}

void ui_remote_set_vertical(gen·__·FNIRSI2C23T_Vertical p) {
    uint8_t ch = (uint8_t)gen·__·FNIRSI2C23T_Vertical·channel(&p) ? 1u : 0u;
    if (scope_auto_zero_active) return;
    if (gen·__·FNIRSI2C23T_Vertical·enabled_hasValue(&p) && !(scope_record_channel && scope_frame_held())) {
        scope_ch_enabled[ch] = gen·__·FNIRSI2C23T_Vertical·enabled(&p);
#if LEGACY_RING_TRIGGER
        if (ui.mode == UI_MODE_SCOPE && !scope_frame_held() && scope_record_channel != scope_desired_channel())
            scope_apply_settings();
#endif
        scope_trace_invalidate();
    }
    if (gen·__·FNIRSI2C23T_Vertical·logic_hasValue(&p)) remote_logic_on[ch] = gen·__·FNIRSI2C23T_Vertical·logic(&p);
    if (gen·__·FNIRSI2C23T_Vertical·threshold_mv_hasValue(&p)) remote_logic_mv[ch] = gen·__·FNIRSI2C23T_Vertical·threshold_mv(&p);
    if (gen·__·FNIRSI2C23T_Vertical·probe_hasValue(&p)) {
        scope_probe_x10[ch] = gen·__·FNIRSI2C23T_Vertical·probe(&p) == gen·__·Probe·X10;
        if (ch == scope_trigger_source_index()) scope_trigger_target_valid = 0;
        scope_cursor_level_sync_screen();
        scope_trace_invalidate();
    }
    if (gen·__·FNIRSI2C23T_Vertical·volts_div_hasValue(&p) && (uint8_t)gen·__·FNIRSI2C23T_Vertical·volts_div(&p) < SCOPE_VDIV_COUNT) {
        scope_set_channel_vdiv(ch, (uint8_t)gen·__·FNIRSI2C23T_Vertical·volts_div(&p));
        if (ui.mode == UI_MODE_SCOPE && !scope_slow_roll_active() && !scope_frame_held()) scope_hw_arm();
    }
    if (!scope_frame_held()) {
        uint8_t changed = 0;
        if (gen·__·FNIRSI2C23T_Vertical·coupling_hasValue(&p)) {
            uint8_t dc = gen·__·FNIRSI2C23T_Vertical·coupling(&p) == gen·__·CouplingAcDc·DC;
            changed = dc != scope_coupling_dc[ch];
            scope_coupling_dc[ch] = dc;
        }
        if (gen·__·FNIRSI2C23T_Vertical·zero_offset_hasValue(&p) && gen·__·FNIRSI2C23T_Vertical·zero_offset(&p) != scope_zero_offset[ch]) {
            scope_zero_offset[ch] = gen·__·FNIRSI2C23T_Vertical·zero_offset(&p);
            changed = 1;
        }
        if (changed) ui_remote_scope_apply();
    }
    ui_remote_redraw();
}

uint8_t ui_remote_set_trigger(gen·__·FNIRSI2C23T_Trigger p) {
    uint8_t reset = 0;
    if (gen·__·FNIRSI2C23T_Trigger·mode_hasValue(&p)) {
        ui.scope_trigger_mode = (uint8_t)gen·__·FNIRSI2C23T_Trigger·mode(&p);
        reset = 1;
    }
    if (gen·__·FNIRSI2C23T_Trigger·edge_hasValue(&p)) {
        ui.scope_trigger_edge = gen·__·FNIRSI2C23T_Trigger·edge(&p) == gen·__·Edge·Falling;
        reset = 1;
    }
    if (gen·__·FNIRSI2C23T_Trigger·source_hasValue(&p) && !(scope_record_channel && scope_frame_held()) &&
        (uint8_t)gen·__·FNIRSI2C23T_Trigger·source(&p) != scope_trigger_source_index()) {
        scope_cycle_trigger_source(1);
    }
    if (gen·__·FNIRSI2C23T_Trigger·level_hasValue(&p)) {
        scope_trigger_target_valid = 0;
        ui.scope_trigger_level = gen·__·FNIRSI2C23T_Trigger·level(&p);
        reset = 1;
    }
    if (reset) {
        scope_sanitize_state();
        scope_trigger_reset();
        scope_trace_invalidate();
    }
    if (gen·__·FNIRSI2C23T_Trigger·running_hasValue(&p)) {
        if (ui.mode != UI_MODE_SCOPE) return REMOTE_WRONG_SCREEN;
        uint8_t run = gen·__·FNIRSI2C23T_Trigger·running(&p);
        if (run && ui.scope_trigger_mode == SCOPE_TRIGGER_SINGLE) ui.running = 0; // arm anew
        ui_scope_set_running(run);
    }
    ui_remote_redraw();
    return 0;
}

void ui_remote_set_generator(const gen·__·FNIRSI2C23T_Generator *p) {
    if (p->table_some) { // one period drawn by the client: the waveform is Arbitrary, no file is read
        memcpy(arb_samples, p->table, gen·__·FNIRSI2C23T_Generator·table·ARRAY_LEN);
        arb_sample_count = gen·__·FNIRSI2C23T_Generator·table·ARRAY_LEN;
        arb_loaded = gen_drawn = 1;
        siggen_set_arb_waveform(arb_samples, arb_sample_count);
        ui.gen_wave = SIGGEN_WAVE_ARBITRARY;
        gen_normalize_param();
    } else if (gen·__·FNIRSI2C23T_Generator·waveform_hasValue(p) && (uint8_t)gen·__·FNIRSI2C23T_Generator·waveform(p) < SIGGEN_WAVE_COUNT) {
        ui.gen_wave = (uint8_t)gen·__·FNIRSI2C23T_Generator·waveform(p);
        if (ui.gen_wave == SIGGEN_WAVE_ARBITRARY) {
            arb_scan_files();
            if (arb_file_index >= arb_file_count()) arb_file_index = 0;
            arb_load_waveform();
        }
    }
    if (gen·__·FNIRSI2C23T_Generator·frequency_hz_hasValue(p)) ui.gen_freq_hz = p->frequency_hz;
    if (gen·__·FNIRSI2C23T_Generator·duty_percent_hasValue(p)) ui.gen_duty_percent = gen·__·FNIRSI2C23T_Generator·duty_percent(p);
    if (gen·__·FNIRSI2C23T_Generator·amplitude_dv_hasValue(p)) ui.gen_amp_tenths_v = gen·__·FNIRSI2C23T_Generator·amplitude_dv(p);
    if (gen·__·FNIRSI2C23T_Generator·sweep_hasValue(p)) {
        gen_sweep_mode = (uint8_t)gen·__·FNIRSI2C23T_Generator·sweep(p);
        if (gen_sweep_mode) gen_fm_mode = 0;
        gen_sweep_elapsed_ms = 0;
    }
    if (gen·__·FNIRSI2C23T_Generator·sweep_start_hz_hasValue(p)) {
        siggen_sweep_start_hz = p->sweep_start_hz;
        freq_sync_display_unit(&sweep_start_unit, siggen_sweep_start_hz);
    }
    if (gen·__·FNIRSI2C23T_Generator·sweep_stop_hz_hasValue(p)) {
        siggen_sweep_stop_hz = p->sweep_stop_hz;
        freq_sync_display_unit(&sweep_stop_unit, siggen_sweep_stop_hz);
    }
    if (gen·__·FNIRSI2C23T_Generator·sweep_ms_hasValue(p)) gen_sweep_ms = p->sweep_ms;
    if (gen·__·FNIRSI2C23T_Generator·fm_hasValue(p)) {
        gen_fm_mode = gen·__·FNIRSI2C23T_Generator·fm(p);
        if (gen_fm_mode) gen_sweep_mode = 0;
        gen_fm_phase = 0;
    }
    if (gen·__·FNIRSI2C23T_Generator·fm_source_hasValue(p)) gen_fm_source = (uint8_t)gen·__·FNIRSI2C23T_Generator·fm_source(p);
    if (gen·__·FNIRSI2C23T_Generator·fm_hz_hasValue(p)) gen_fm_freq_hz = gen·__·FNIRSI2C23T_Generator·fm_hz(p);
    if (gen·__·FNIRSI2C23T_Generator·on_hasValue(p)) {
        gen_user_enabled = gen·__·FNIRSI2C23T_Generator·on(p);
        gen_running = gen_user_enabled && ui.mode != UI_MODE_DMM;
    }
    gen_apply();
    if (ui.mode == UI_MODE_GEN) {
        ui.running = gen_running;
        ui_remote_redraw();
    }
}

// A function of the meter turns the instrument to the meter screen; HOLD and REL need it there.
uint8_t ui_remote_set_meter(gen·__·FNIRSI2C23T_Meter p) {
    if (gen·__·FNIRSI2C23T_Meter·mode_hasValue(&p)) {
        ui_set_main_mode(UI_MODE_DMM);
        ui_set_dmm_mode((uint8_t)gen·__·FNIRSI2C23T_Meter·mode(&p));
    }
    if (gen·__·FNIRSI2C23T_Meter·hold_hasValue(&p) || gen·__·FNIRSI2C23T_Meter·relative_hasValue(&p)) {
        if (ui.mode != UI_MODE_DMM) return REMOTE_WRONG_SCREEN;
        if (gen·__·FNIRSI2C23T_Meter·relative_hasValue(&p) && gen·__·FNIRSI2C23T_Meter·relative(&p) != (dmm_rel_active != 0))
            dmm_toggle_relative();
        // after REL: setting or releasing it drops the held value
        if (gen·__·FNIRSI2C23T_Meter·hold_hasValue(&p) && gen·__·FNIRSI2C23T_Meter·hold(&p) != (dmm_hold_active != 0)) dmm_toggle_hold();
        ui_remote_redraw();
    }
    return 0;
}

void ui_remote_set_panel(gen·__·FNIRSI2C23T_Panel p) {
    if (gen·__·FNIRSI2C23T_Panel·brightness_hasValue(&p)) {
        ui_settings.brightness_level = gen·__·FNIRSI2C23T_Panel·brightness(&p);
        ui_backlight_apply();
    }
    if (gen·__·FNIRSI2C23T_Panel·beep_volume_hasValue(&p)) ui_settings.beep_level = gen·__·FNIRSI2C23T_Panel·beep_volume(&p);
    if (gen·__·FNIRSI2C23T_Panel·sleep_hasValue(&p)) {
        ui_settings.sleep_enabled = (uint8_t)gen·__·FNIRSI2C23T_Panel·sleep(&p);
        ui.sleep_ms = 0;
        ui.sleep_due = 0;
    }
    if (gen·__·FNIRSI2C23T_Panel·startup_hasValue(&p)) ui_settings.startup_screen = (uint8_t)gen·__·FNIRSI2C23T_Panel·startup(&p);
    settings_note(&ui_settings);
    if (gen·__·FNIRSI2C23T_Panel·mode_hasValue(&p)) ui_set_main_mode((uint8_t)gen·__·FNIRSI2C23T_Panel·mode(&p));
    else if (ui.overlay == UI_OVERLAY_SETTINGS) ui_render();
}

void ui_remote_press_key(uint8_t key, bool held) {
    // The protocol's Key is in the order of the KEY_ bits; the long presses have bits of their own.
    static const uint32_t long_of[] = {
        [gen·__·FNIRSI2C23T_Key·Move] = KEY_MOVE_LONG, [gen·__·FNIRSI2C23T_Key·F2] = KEY_F2_LONG, [gen·__·FNIRSI2C23T_Key·F3] = KEY_F3_LONG,
        [gen·__·FNIRSI2C23T_Key·F4] = KEY_F4_LONG, [gen·__·FNIRSI2C23T_Key·Auto] = KEY_AUTO_LONG, [gen·__·FNIRSI2C23T_Key·CH1] = KEY_CH1_LONG,
        [gen·__·FNIRSI2C23T_Key·Save] = KEY_SAVE_LONG,
    };
    if (key > gen·__·FNIRSI2C23T_Key·Save) return;
    uint32_t events = held && long_of[key] ? long_of[key] : 1u << key;
    keys_injected |= events; // taken by the next ui_tick
}

uint8_t ui_remote_auto_set(void) {
    if (ui.mode != UI_MODE_SCOPE) return REMOTE_WRONG_SCREEN;
    ui_scope_trigger_auto();
    return 0;
}

void ui_remote_screenshot(void) {
    screenshot_requested = 1; // taken by the next ui_tick
}

// ---------------------------------------------------------------- the instrument itself

static uint16_t remote_beep_ms;
static uint8_t remote_power_off, remote_save, remote_zeroing;

void ui_remote_beep(uint16_t ms) { remote_beep_ms = ms; }
void ui_remote_power_off(void) { remote_power_off = 1; }
void ui_remote_save_settings(void) { remote_save = 1; }

// The main loop owns the buzzer and the power switch.
uint16_t ui_take_remote_beep(void) {
    uint16_t ms = remote_beep_ms;
    remote_beep_ms = 0;
    return ms;
}

uint8_t ui_take_remote_power_off(void) {
    uint8_t off = remote_power_off;
    remote_power_off = 0;
    return off;
}

uint8_t ui_remote_auto_zero(void) {
    if (ui.mode != UI_MODE_SCOPE) return REMOTE_WRONG_SCREEN;
    scope_auto_zero_begin(3);
    remote_zeroing = 1; // one that did not start is over at once, as failed
    if (!scope_auto_zero_active) scope_cal.result_ms = 0;
    return 0;
}

// From ui_tick: the settings are written outside the handler of a pack; an auto zero ends by itself or by a key.
static void ui_remote_tick(void) {
    if (remote_save) {
        remote_save = 0;
        ui_note_runtime_settings();
        settings_flush();
    }
    if (remote_zeroing && !scope_auto_zero_active) {
        remote_zeroing = 0;
        remote_note_zero(scope_cal.result_ms && !scope_cal.failed);
    }
}
