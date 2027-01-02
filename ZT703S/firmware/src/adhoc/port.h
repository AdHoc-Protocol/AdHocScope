#pragma once
// The instrument as the AdHoc link sees it: plain C between link.c (the generated code of the protocol) and
// instrument.cpp (scpi::Backend). Enum values are those of the protocol description, common/protocol/AdHocScope.cs ( host ZT703S ).
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef enum { ZT_DONE, ZT_REFUSED, ZT_UNSUPPORTED, ZT_OUT_OF_RANGE } zt_outcome_t;

typedef struct {
    uint8_t model, mcu;
    const char *version, *serial; // the firmware's own, for as long as it runs: the pack reads them in place
    uint32_t max_record_points;
    bool generator_levels, square_only, interleave;
    uint16_t arbitrary_min_points, arbitrary_max_points;
} zt_info_t;

typedef struct { bool running, held, waiting, triggered; } zt_state_t;

typedef struct { uint16_t millivolts; uint8_t percent; bool external, full, low; } zt_health_t;
typedef struct { uint8_t cause, image; uint32_t pc, lr, cfsr, hfsr, detail; } zt_crash_t; // cause, image as in Scope.Crash

// The settings groups. A change carries the fields named in its bit set (ZT_F of the field's bit).
#define ZT_F(bit) (1u << (bit))

enum { ZT_CH_ENABLED, ZT_CH_VOLTS_DIV, ZT_CH_POSITION, ZT_CH_COUPLING, ZT_CH_PROBE_NUMERATOR, ZT_CH_PROBE_DENOMINATOR };
typedef struct {
    bool enabled;
    uint8_t volts_div, position, coupling;
    uint16_t probe_numerator, probe_denominator;
} zt_channel_t;

enum { ZT_H_TIME_DIV, ZT_H_RECORD_LENGTH, ZT_H_ROLL_AUTO, ZT_H_LONGER_RECORD, ZT_H_INTERLEAVE };
typedef struct {
    uint8_t time_div, record_length;
    bool roll_auto, longer_record, interleave;
} zt_horizontal_t;

enum {
    ZT_T_CHANNEL, ZT_T_EDGE, ZT_T_MODE, ZT_T_LEVEL, ZT_T_POSITION, ZT_T_REJECT, ZT_T_TYPE, ZT_T_CONDITION,
    ZT_T_LEVEL2, ZT_T_MIN_NS, ZT_T_MAX_NS, ZT_T_VIDEO_STANDARD, ZT_T_VIDEO_EVENT, ZT_T_VIDEO_LINE
};
typedef struct {
    uint8_t channel, edge, mode, type, condition, video_standard, video_event;
    bool reject;
    int16_t level, level2;
    uint16_t position, video_line;
    uint32_t min_ns, max_ns;
} zt_trigger_t;

enum { ZT_M_SCREEN, ZT_M_PARALLEL };
typedef struct { uint8_t screen; bool parallel; } zt_mode_t;

enum {
    ZT_MS_FUNCTION, ZT_MS_AUTO_RANGE, ZT_MS_RANGE_INDEX, ZT_MS_HOLD, ZT_MS_RELATIVE, ZT_MS_THERMOCOUPLE,
    ZT_MS_JUNCTION_SOURCE, ZT_MS_JUNCTION_DECI_C, ZT_MS_FAHRENHEIT
};
typedef struct {
    uint8_t function, range_index, thermocouple, junction_source;
    bool auto_range, hold, relative, fahrenheit;
    int16_t junction_deci_c;
} zt_meter_settings_t;

enum {
    ZT_G_ENABLED, ZT_G_RESTORE_AT_START, ZT_G_SHAPE, ZT_G_LEVEL, ZT_G_SQUARE_DRIVE, ZT_G_FREQUENCY, ZT_G_MINIMUM_CODE,
    ZT_G_MAXIMUM_CODE, ZT_G_DUTY, ZT_G_AMPLITUDE, ZT_G_ARBITRARY_RATE, ZT_G_SWEEP_MODE, ZT_G_SWEEP_DIRECTION,
    ZT_G_LOW_STEP, ZT_G_HIGH_STEP, ZT_G_TIME_TENTHS, ZT_G_CYCLES, ZT_G_IDLE, ZT_G_DAC_SCALE
};
typedef struct {
    bool enabled, restore_at_start;
    uint8_t shape, level, square_drive, sweep_mode, sweep_direction, low_step, high_step, cycles, idle;
    uint16_t minimum_code, maximum_code, duty_permille, amplitude_mv, time_tenths, dac_scale_mv;
    uint32_t arbitrary_rate_hz;
    uint64_t frequency_millihertz;
} zt_generator_t;

typedef struct {
    uint64_t actual_millihertz;
    bool running;
    uint8_t status, fault;
    uint32_t faults;
    uint16_t arbitrary_points;
} zt_output_t;

// Panel; a field the settings hold in no offered choice is left out of the bit set zt_panel() gives.
enum { ZT_P_BRIGHTNESS, ZT_P_BACKLIGHT_OFF, ZT_P_IDLE_LEVEL, ZT_P_POWER_OFF, ZT_P_WAKE };
typedef struct { uint8_t brightness, backlight_off, idle_level, power_off, wake; } zt_panel_t;

typedef struct { uint8_t in_force, result, percent; } zt_zeroing_t; // Zero, ZeroResult

#define ZT_FILE_NAME 64 // MAX_FILE_NAME
typedef struct { char name[ZT_FILE_NAME + 1]; uint32_t bytes, written; } zt_file_t;

typedef struct {
    double volts_per_code, zero_code;
    uint16_t millivolts_per_div, probe_numerator, probe_denominator;
    uint8_t coupling, position;
    bool calibrated;
} zt_scale_t;

typedef struct {
    uint32_t sequence, rate_numerator, rate_denominator, samples, trigger_index;
    uint64_t time_div_ns;
    int32_t trigger_shift, event_offset;
    bool triggered, rolling, forced;
    bool enabled[2];
    zt_scale_t channel[2];
} zt_capture_t;

typedef struct {
    uint32_t sequence;
    uint8_t function, quantity, status, range_mode, secondary_quantity, decimals;
    bool has_value, has_secondary, hold, relative, true_rms;
    double value, secondary_value;
    char text[16], unit[12], secondary_text[20];
} zt_reading_t;

typedef struct {
    bool present; // false: no signal
    double hertz;
    uint32_t edges, gate_us;
    uint8_t quality;
} zt_counter_t;

// ---------------------------------------------------------------- instrument.cpp; `be` is the scpi::Backend.
// All of them run in the foreground (the main loop), never from an interrupt.
void zt_info(void *be, zt_info_t *out);
void zt_state(void *be, zt_state_t *out);
bool zt_health(void *be, zt_health_t *out);
// The record an earlier run left before it reset ( platform/reset_record.hpp ); false - this run started without one.
bool zt_crash(zt_crash_t *out);
void zt_channel(void *be, unsigned channel, zt_channel_t *out);
void zt_horizontal(void *be, zt_horizontal_t *out);
void zt_trigger(void *be, zt_trigger_t *out);
void zt_mode(void *be, zt_mode_t *out);
bool zt_meter_settings(void *be, zt_meter_settings_t *out);
bool zt_generator(void *be, zt_generator_t *out);
void zt_output(void *be, zt_output_t *out);

zt_outcome_t zt_set_channel(void *be, unsigned channel, const zt_channel_t *value, uint32_t fields);
zt_outcome_t zt_set_horizontal(void *be, const zt_horizontal_t *value, uint32_t fields);
zt_outcome_t zt_set_trigger(void *be, const zt_trigger_t *value, uint32_t fields);
zt_outcome_t zt_set_mode(void *be, const zt_mode_t *value, uint32_t fields);
zt_outcome_t zt_set_meter(void *be, const zt_meter_settings_t *value, uint32_t fields);
zt_outcome_t zt_set_generator(void *be, const zt_generator_t *value, uint32_t fields);

zt_outcome_t zt_run(void *be, bool single);
zt_outcome_t zt_stop(void *be);
zt_outcome_t zt_force(void *be);
zt_outcome_t zt_auto_setup(void *be);
zt_outcome_t zt_reset_statistics(void *be);
zt_outcome_t zt_press_key(void *be, unsigned key, unsigned hold_ms);
zt_outcome_t zt_arbitrary(void *be, const void *owner, const uint16_t *points, size_t count);

// The newest capture, leased, when its sequence differs from `after`; copy() then reads it until release().
bool zt_capture_take(void *be, uint32_t after, zt_capture_t *out);
size_t zt_capture_copy(void *be, unsigned channel, uint32_t first, uint8_t *out, size_t count); // 0: gone
void zt_capture_release(void *be);

bool zt_meter_reading(void *be, uint32_t after, zt_reading_t *out);
bool zt_counter(void *be, unsigned channel, zt_counter_t *out);

uint32_t zt_panel(void *be, zt_panel_t *out); // the fields told, 0 - this instrument has none
zt_outcome_t zt_set_panel(void *be, const zt_panel_t *value, uint32_t fields);
bool zt_zeroing(void *be, zt_zeroing_t *out);
zt_outcome_t zt_zero(void *be, unsigned zero); // Zero: Software or Hardware
void zt_zero_cancel(void *be);

// The captures of the drive from the `skip`-th on, `room` of them at most; false: the drive is not to be read.
bool zt_files(void *be, uint32_t skip, zt_file_t *out, uint32_t room, uint32_t *count, uint32_t *total, uint32_t *free_bytes);
bool zt_file_open(void *be, const char *name, size_t length, uint32_t *bytes); // one at a time
size_t zt_file_read(void *be, uint32_t offset, uint8_t *out, size_t count);
void zt_file_close(void *be);
zt_outcome_t zt_file_delete(void *be, const char *name, size_t length);
zt_outcome_t zt_save_capture(void *be);
int zt_capture_saved(void *be); // 1 - being written, 0 - written, -1 - not written

uint32_t zt_screen_capture(void *be, uint32_t *bytes); // a ticket, 0 refused
size_t zt_screen_read(void *be, uint32_t ticket, uint32_t offset, uint8_t *out, size_t count);
void zt_screen_end(void *be, uint32_t ticket);

#ifdef __cplusplus
}
#endif
