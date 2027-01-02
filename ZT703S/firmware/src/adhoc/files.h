#pragma once
// The files of the instrument as packs of connection ZT703SStoredFile of the protocol ( common/protocol/AdHocScope.cs ): files.c.
// Plain C: the generated code does not compile as C++. A file is the pack as it goes on a wire, then a CRC-32 of
// those bytes. The structures mirror the packs; the lists below are their groups ( the value packs ).
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define ZT_FIELD(M, type, name) type name;

#define ZT_DISPLAY(X, M) \
    X(M, uint8_t, brightness) X(M, uint8_t, theme) X(M, int8_t, utc_quarters) X(M, uint8_t, show_fps) X(M, uint8_t, tooltips_hidden) \
    X(M, uint8_t, battery_display) X(M, uint8_t, battery_color) X(M, bool, pan_reverse) X(M, bool, clock_indicator) \
    X(M, uint8_t, hold_time) X(M, bool, menu_left_step) X(M, uint8_t, menu_contrast) X(M, uint8_t, language) X(M, bool, swap_channels) \
    X(M, uint8_t, instrument_mode) X(M, bool, legacy_identity) X(M, bool, meter_remember_function) X(M, bool, scope_popups) \
    X(M, bool, meter_popups)
#define ZT_POWER(X, M) \
    X(M, int8_t, battery_gain_permille) X(M, int16_t, battery_offset_mv) X(M, uint8_t, usb_controller) X(M, uint8_t, companion) \
    X(M, uint16_t, backlight_s) X(M, uint8_t, dim_percent) X(M, uint8_t, wake) X(M, uint8_t, power_off_minutes)
#define ZT_PROBE(X, M) \
    X(M, bool, enabled) X(M, bool, coupling) X(M, uint8_t, position) X(M, uint16_t, millivolts) X(M, uint16_t, numerator) \
    X(M, uint16_t, denominator)
#define ZT_TIMES(X, M) X(M, uint32_t, minimum_ns) X(M, uint32_t, maximum_ns)
#define ZT_TRIGGER(X, M) \
    X(M, uint16_t, position) X(M, int8_t, level) X(M, int8_t, level2) X(M, bool, source) X(M, bool, edge) X(M, uint8_t, mode) X(M, bool, reject) \
    X(M, uint8_t, kind) X(M, uint8_t, condition) X(M, uint16_t, video_line) X(M, uint8_t, video)
#define ZT_CAPTURE(X, M) \
    X(M, uint32_t, record_points) X(M, uint8_t, run_mode) X(M, uint8_t, roll_auto) X(M, uint8_t, longer_record) X(M, uint8_t, interleave) \
    X(M, uint8_t, factory_record_format) X(M, bool, short_window_counter) X(M, bool, record_basis) X(M, uint8_t, arrangement)
#define ZT_KEYS(X, M) \
    X(M, bool, classic_auto) X(M, uint8_t, f1_hold) X(M, uint8_t, f2_hold) X(M, uint8_t, f3_hold) X(M, uint8_t, f4_hold) X(M, bool, keep_zoom) \
    X(M, bool, invert_scale) X(M, bool, keep_offset) X(M, bool, channel_menu_cycle) X(M, bool, all_scale_steps)
#define ZT_BODE(X, M) \
    X(M, uint8_t, start) X(M, uint8_t, stop) X(M, uint8_t, density) X(M, uint8_t, settle) X(M, uint8_t, averages) X(M, uint8_t, drive) \
    X(M, uint16_t, low) X(M, uint16_t, high)
#define ZT_OUTPUT(X, M) \
    X(M, uint8_t, shape) X(M, uint8_t, level) X(M, bool, square_drive) X(M, bool, startup) X(M, bool, last_output) X(M, bool, reference) \
    X(M, uint16_t, duty_permille) X(M, uint16_t, amplitude_mv) X(M, uint16_t, full_scale_mv) X(M, uint8_t, arrangement)
#define ZT_CODES(X, M) X(M, uint16_t, minimum) X(M, uint16_t, maximum) X(M, uint32_t, arbitrary_rate)
#define ZT_PROGRAM(X, M) \
    X(M, uint8_t, mode) X(M, uint8_t, direction) X(M, uint8_t, low) X(M, uint8_t, high) X(M, uint16_t, tenths) X(M, uint8_t, cycles) \
    X(M, uint8_t, idle)
#define ZT_DECODE(X, M) \
    X(M, bool, enabled) X(M, uint8_t, protocol) X(M, uint8_t, view) X(M, bool, live) X(M, bool, channel) X(M, bool, manual_hysteresis) \
    X(M, bool, sbus_normal) X(M, bool, dshot_bidirectional) X(M, bool, dcf77_inverted) X(M, uint8_t, dcf77_carrier) \
    X(M, bool, sdi12_normal) X(M, uint8_t, smbus_pec) X(M, uint8_t, swd_turnaround) X(M, uint8_t, swd_data_phase) \
    X(M, uint16_t, crsf_baud_units)
#define ZT_LEVELS(X, M) X(M, int32_t, ch1_mv) X(M, int32_t, ch2_mv)
#define ZT_NOISE(X, M) X(M, uint32_t, hysteresis_mv) X(M, uint32_t, min_pulse_ns)
#define ZT_UART(X, M) \
    X(M, uint32_t, baud) X(M, uint8_t, data_bits) X(M, uint8_t, parity) X(M, uint8_t, stop_half_bits) X(M, bool, msb_first) \
    X(M, bool, inverted) X(M, uint8_t, ascii) X(M, int16_t, rs232_threshold_mv)
#define ZT_SPI(X, M) X(M, bool, clock_channel) X(M, uint8_t, mode) X(M, uint8_t, bits) X(M, bool, msb_first) X(M, bool, manual) X(M, uint32_t, gap_ns)
#define ZT_CAN(X, M) X(M, uint32_t, bitrate) X(M, uint32_t, data_bitrate) X(M, uint16_t, sample_point) X(M, uint16_t, data_sample_point)
#define ZT_LINES(X, M) X(M, int32_t, rs485_threshold_mv) X(M, uint32_t, lin_baud)
#define ZT_WIRES(X, M) \
    X(M, uint8_t, can_source) X(M, bool, rs485_source) X(M, bool, rs485_inverted) X(M, bool, i2c_sda_channel) X(M, bool, lin_enhanced)
#define ZT_METER(X, M) \
    X(M, uint8_t, display) X(M, bool, statistics) X(M, bool, automatic) X(M, uint8_t, range_index) X(M, bool, bar) X(M, bool, diode_tones) \
    X(M, uint8_t, f2_priority) X(M, bool, f4_temperature) X(M, bool, f4_current_loop) X(M, uint8_t, face) X(M, uint8_t, palette) \
    X(M, uint8_t, range_function) X(M, bool, preset) X(M, bool, bar_unit) X(M, bool, large_reading) X(M, uint8_t, trend_span) \
    X(M, uint8_t, digital_arrangement) X(M, uint8_t, analog_arrangement) X(M, uint8_t, meter_function)
#define ZT_LOGWARN(X, M) \
    X(M, bool, log_events) X(M, uint8_t, log_interval) X(M, uint8_t, log_duration) X(M, uint8_t, log_band) X(M, bool, warning) \
    X(M, uint8_t, warning_dc_volts) X(M, uint8_t, warning_ac_volts) X(M, uint8_t, warning_color)
#define ZT_HOLD(X, M) X(M, uint8_t, mode) X(M, uint16_t, delay_ms) X(M, uint16_t, stable_ms) X(M, uint16_t, band_digits)
#define ZT_HOLDING(X, M) X(M, uint16_t, rearm_digits) X(M, uint16_t, min_readings) X(M, uint16_t, zero_digits)
#define ZT_TEMPERATURE(X, M) X(M, int32_t, junction_deci_c) X(M, bool, fahrenheit) X(M, uint8_t, source) X(M, uint8_t, thermocouple)
#define ZT_LOOP(X, M) X(M, int32_t, low_tenths) X(M, int32_t, high_tenths) X(M, uint8_t, unit) X(M, uint8_t, flags)

// X(member, group of the description, its list)
#define ZT_SETTINGS_GROUPS(X) \
    X(display, Display, ZT_DISPLAY) X(power, Power, ZT_POWER) X(ch1, Probe, ZT_PROBE) X(ch2, Probe, ZT_PROBE) \
    X(trigger_times, Times, ZT_TIMES) X(trigger, Trigger, ZT_TRIGGER) X(capture, Capture, ZT_CAPTURE) X(keys, Keys, ZT_KEYS) \
    X(bode, Bode, ZT_BODE) X(generator, Output, ZT_OUTPUT) X(generator_codes, Codes, ZT_CODES) \
    X(generator_program, Program, ZT_PROGRAM) X(decode, Decode, ZT_DECODE) X(decode_levels, Levels, ZT_LEVELS) \
    X(decode_noise, Noise, ZT_NOISE) X(uart, Uart, ZT_UART) X(spi, Spi, ZT_SPI) X(can, Can, ZT_CAN) X(lines, Lines, ZT_LINES) \
    X(meter, Meter, ZT_METER) X(log_warn, LogWarn, ZT_LOGWARN) X(hold, Hold, ZT_HOLD) \
    X(holding, Holding, ZT_HOLDING) X(temperature, Temperature, ZT_TEMPERATURE) X(current_loop, Loop, ZT_LOOP)

#define ZT_GROUP_MEMBER(member, group, list) struct { list(ZT_FIELD, ~) } member;

enum { ZT_READOUTS = 8, ZT_SCOPE_COLORS = 14, ZT_LIN_LENGTHS = 32, ZT_METER_ROLES = 21, ZT_AWG_FILE = 72 };

// What came after the first files ( OpenOSC 0.24.8 ): a second pack in the same file. A file without it has no such
// values, and `more` is false after its load.
typedef struct {
    uint32_t trigger_holdoff_us;
    uint16_t dbm_custom;
    uint8_t probe_kinds, beeper_pitch, beeper_duty, meter_tube, clamp, dbm_preset, temperature_sensor, lead_centi_ohm;
    int8_t offset_deci_c;
} zt_settings_more_t;

typedef struct {
    ZT_SETTINGS_GROUPS(ZT_GROUP_MEMBER)
    ZT_GROUP_MEMBER(wires, Wires, ZT_WIRES) // apart: its six bits are a field of the pack, not a struct of it
    uint64_t timebase_ns, generator_millihertz;
    uint32_t readouts[ZT_READOUTS];
    uint8_t scheme;
    uint32_t scope_colors[ZT_SCOPE_COLORS];
    uint32_t spi_manual_start;
    int32_t can_difference_mv;
    uint8_t lin_lengths[ZT_LIN_LENGTHS];
    uint64_t meter_roles[ZT_METER_ROLES];
    char awg_file[ZT_AWG_FILE]; // empty: none
    bool more;
    zt_settings_more_t extra;
} zt_settings_t;

#define ZT_CHECK(X, M) \
    X(M, bool, beep) X(M, bool, directional) X(M, bool, limits) X(M, bool, cpk_on_screen) X(M, uint8_t, window) \
    X(M, uint16_t, tolerance_permille) X(M, bool, nominal_set) X(M, bool, low_set) X(M, bool, high_set)
enum { ZT_CHECKS = 14 };
typedef struct {
    struct { ZT_CHECK(ZT_FIELD, ~) } checks[ZT_CHECKS];
    double values[ZT_CHECKS * 3];
} zt_qc_t;

#define ZT_ELEMENT(X, M) \
    X(M, uint16_t, x) X(M, uint16_t, y) X(M, uint16_t, width) X(M, uint16_t, height) X(M, uint8_t, font) X(M, bool, visible) X(M, uint8_t, z)
#define ZT_VIEW(X, M) \
    X(M, uint8_t, mode) X(M, uint8_t, style) X(M, uint8_t, grid) X(M, uint8_t, math) X(M, uint8_t, reduction) X(M, uint8_t, interpolation) \
    X(M, uint8_t, delay_label) X(M, uint8_t, math_input) X(M, uint8_t, math_filter) X(M, uint8_t, eye0) X(M, uint8_t, eye1) X(M, uint8_t, eye2)
#define ZT_ZOOM(X, M) \
    X(M, uint16_t, zoom) X(M, uint16_t, persistence_ms) X(M, uint8_t, averaging) X(M, uint8_t, zoom_out) X(M, uint8_t, grid_brightness) \
    X(M, bool, lock_trigger) X(M, bool, show_trigger) X(M, bool, show_zero) X(M, bool, glow) X(M, bool, peak_hold) X(M, bool, show_scale) \
    X(M, bool, generator_details) X(M, bool, trigger_lines_on_focus)
#define ZT_EXTRA(X, M) \
    X(M, int32_t, pan_ppb) X(M, bool, square_grid) X(M, uint8_t, window) X(M, uint8_t, scale) X(M, bool, channel) X(M, bool, remove_dc) \
    X(M, bool, full_rate) X(M, bool, thd) X(M, uint8_t, distortion) X(M, uint8_t, averages)
#define ZT_TRACE(X, M) X(M, int16_t, position_permille) X(M, uint16_t, gain_percent)
#define ZT_LOOK(X, M) \
    X(M, uint8_t, width) X(M, uint8_t, opacity) X(M, bool, visible) X(M, bool, invert) X(M, uint8_t, grade) X(M, uint8_t, grade_color) \
    X(M, uint8_t, brightness) X(M, uint8_t, density_duration)
#define ZT_CURSORS(X, M) \
    X(M, uint16_t, x_a) X(M, uint16_t, x_b) X(M, uint16_t, y_a) X(M, uint16_t, y_b) X(M, bool, channel) X(M, bool, time) X(M, bool, voltage) \
    X(M, bool, paired)
#define ZT_COUNTER(X, M) \
    X(M, uint8_t, source) X(M, uint8_t, average) X(M, int16_t, ppm) X(M, bool, estimate) X(M, bool, timed) X(M, uint8_t, decimals)
#define ZT_MATHTRACE(X, M) X(M, int16_t, position_permille) X(M, uint16_t, gain_percent) X(M, bool, remove_dc) X(M, uint8_t, scale_step)

#define ZT_THEME_GROUPS(X) \
    X(view, View, ZT_VIEW) X(zoom, Zoom, ZT_ZOOM) X(extra, Extra, ZT_EXTRA) X(ch1, Trace, ZT_TRACE) X(ch2, Trace, ZT_TRACE) \
    X(ch1_look, Look, ZT_LOOK) X(ch2_look, Look, ZT_LOOK) X(cursors, Cursors, ZT_CURSORS) X(counter, Counter, ZT_COUNTER) \
    X(math_trace, MathTrace, ZT_MATHTRACE)

enum { ZT_COLORS = 12, ZT_ELEMENTS = 27, ZT_SCREENS = 3, ZT_ICON = 64, ZT_FILTERS = 7 };
typedef struct {
    uint8_t layout;
    uint32_t colors[ZT_COLORS];
    struct { ZT_ELEMENT(ZT_FIELD, ~) } elements[ZT_ELEMENTS];
    uint32_t element_colors[ZT_ELEMENTS];
    char icons[ZT_SCREENS][ZT_ICON]; // of the icon element of each screen, empty: none
    ZT_THEME_GROUPS(ZT_GROUP_MEMBER)
    bool more; // the second pack of the file: channel filters
    uint8_t channel_filters[ZT_FILTERS];
} zt_theme_t;

enum { ZT_CODES_COUNT = 154, ZT_GAINS = 22, ZT_CLOCKS = 8, ZT_FRONTS = 4, ZT_TAPS = 9 };
typedef struct { uint16_t factory_crc; bool enabled; float codes[ZT_CODES_COUNT]; } zt_zero_t;
typedef struct { uint16_t factory_crc; bool enabled; float gain[ZT_GAINS]; } zt_gain_t;
typedef struct { uint16_t factory_crc; bool enabled; uint16_t compare[ZT_CODES_COUNT]; } zt_pwm_t;
typedef struct {
    uint16_t factory_crc;
    bool enabled;
    float offset;
    struct { uint16_t core_mhz; uint8_t adc_divider; float offset; } clocks[ZT_CLOCKS];
    uint8_t count;
} zt_interleave_t;
typedef struct {
    uint16_t factory_crc;
    uint32_t serial[3];
    uint8_t count;
    struct { uint16_t clock_mhz, range_mv; int16_t position; bool ac; } fronts[ZT_FRONTS];
    uint32_t rates[ZT_FRONTS * 2];
    int16_t taps[ZT_FRONTS * ZT_TAPS];
} zt_match_t;
typedef struct { uint8_t profile, state; } zt_guard_t;

// Bytes of the file written to `out`; 0 - no room. false from a load: not a whole file of that kind.
#define ZT_FILE(name) \
    size_t zt_save_##name(const zt_##name##_t *in, uint8_t *out, size_t capacity); \
    bool zt_load_##name(const uint8_t *in, size_t size, zt_##name##_t *out);
ZT_FILE(settings)
ZT_FILE(qc)
ZT_FILE(theme)
ZT_FILE(zero)
ZT_FILE(gain)
ZT_FILE(pwm)
ZT_FILE(interleave)
ZT_FILE(match)
ZT_FILE(guard)
#undef ZT_FILE

#ifdef __cplusplus
}
#endif
