/*
 * The instrument as the protocol sees it: plain values, read and applied with the firmware's own functions.
 * The enumerations of the protocol ( common/protocol/AdHocScope.cs, host FNIRSI2C53T ) have the values of the firmware's enumerations,
 * so a value passes through unchanged.
 *
 * Reading may be done by any task. Applying ( rd_set_*, rd_do_* ) is for the input task alone: it owns the
 * settings, and a key press must not come in the middle of a change.
 */
#ifndef REMOTE_DEVICE_H
#define REMOTE_DEVICE_H

#include <stdbool.h>
#include <stdint.h>

#define RD_RECORD     1024
#define RD_TIMEBASES  21
#define RD_RANGES     10

/* The values of FNIRSI2C53T.Problem.Code. */
enum { RD_OK = -1, RD_BUSY = 0, RD_UNSUPPORTED, RD_REJECTED, RD_BAD_IMAGE, RD_FLASH_ERROR, RD_NO_IMAGE, RD_SAVE_FAILED, RD_ZERO_FAILED = 9 };
/* rd_zero_poll(): the measurement goes on. */
enum { RD_RUNNING = -2 };

/* `has`: the fields a client has sent. A group read from the instrument has all of them. */
enum { RD_H_TIME_BASE = 1, RD_H_COLUMN = 2, RD_H_ACQUIRE = 4 };
typedef struct { uint8_t has, time_base, acquire; int32_t trigger_column; } rd_horizontal_t;

/* input: 0 an analog channel, 1 a logic line - the same ADC, DC coupled; the client cuts the codes into bits. */
enum { RD_V_ENABLED = 1, RD_V_RANGE = 2, RD_V_COUPLING = 4, RD_V_PROBE = 8, RD_V_INPUT = 16 };
typedef struct { uint8_t has, channel, enabled, range, coupling, probe, input; } rd_vertical_t;

enum { RD_T_MODE = 1, RD_T_EDGE = 2, RD_T_SOURCE = 4, RD_T_LEVEL = 8, RD_T_RUNNING = 16 };
typedef struct { uint8_t has, mode, edge, source, running; uint16_t level; } rd_trigger_t;

enum { RD_G_ON = 1, RD_G_WAVEFORM = 2, RD_G_FREQUENCY = 4, RD_G_AMPLITUDE = 8, RD_G_OFFSET = 16, RD_G_DUTY = 32 };
typedef struct { uint8_t has, on, waveform, duty; float frequency, amplitude, offset; } rd_generator_t;

enum { RD_M_MODE = 1, RD_M_VIEW = 2, RD_M_HOLD = 4, RD_M_RELATIVE = 8 };
typedef struct { uint8_t has, mode, view, hold, relative; } rd_meter_t;

enum { RD_P_MODE = 1, RD_P_VIEW = 2, RD_P_ACTIVE = 4, RD_P_MATH = 8, RD_P_MATH_OP = 16, RD_P_PERSISTENCE = 32,
       RD_P_BARS = 64, RD_P_THEME = 128, RD_P_AUTO_OFF = 256, RD_P_STARTUP = 512 };
typedef struct { uint16_t has; uint8_t mode, view, active, math, math_op, persistence, bars, theme, auto_off, startup; } rd_panel_t;

typedef struct {
    bool    captures, own_fpga;
    bool    spectrum;                          /* this build has the views Spectrum, Split and Waterfall */
    float   sample_rate_hz[RD_TIMEBASES];
    float   volts_per_code[2][RD_RANGES];      /* at the connector; 0 - not calibrated */
    uint8_t calibration[RD_RANGES];
    uint16_t zero_q4[2][RD_RANGES];           /* code of 0 V, 1/16; 0 - not measured */
} rd_info_t;

typedef struct {
    uint16_t battery_mv;
    uint8_t  battery_percent;
    bool     charging, critical;
    uint32_t uptime_s;
} rd_health_t;

typedef struct {
    float    sample_rate_hz;
    uint8_t  acquire, trigger_mode, edge, source;
    uint16_t level;
    bool     triggered;
    int32_t  trigger_index;
    uint32_t skipped;                   /* captures committed since *generation that nobody took */
    struct { bool on, fine; uint8_t range, probe, coupling, input; float volts_per_code; uint16_t zero_q4; } ch[2];
} rd_capture_t;

typedef struct {
    uint8_t mode, result, unit, decimals;
    bool    has_value, has_reference, ac, auto_range, hold;
    float   value, reference;
} rd_reading_t;

typedef struct { uint32_t size_a, crc_a, size_b, crc_b; } rd_slots_t;

const char *rd_build(void);
void rd_hurry(bool on);                 /* a client takes the captures: acquire as fast as the FPGA does */
void rd_info(rd_info_t *out);
void rd_health(rd_health_t *out);
void rd_horizontal(rd_horizontal_t *out);
void rd_vertical(uint8_t channel, rd_vertical_t *out);
void rd_trigger(rd_trigger_t *out);
void rd_generator(rd_generator_t *out, float *actual_hz);
void rd_meter(rd_meter_t *out);
void rd_panel(rd_panel_t *out);
void rd_slots(rd_slots_t *out);

/* The capture committed after *generation, copied whole: the samples of the channels that are on, with averaging
   their fractions, and the settings it was taken with. false - nothing new, or the newest reaches across a change of
   the input or of the time base and has no one scale. */
/* The FPGA averages: captures come with finer parts. */
bool rd_fine_expected(void);

bool rd_capture(rd_capture_t *out, uint8_t *samples[2], int8_t *fine[2], uint32_t *generation);

/* The reading that came after *update, while the meter screen is on. false - nothing new. */
bool rd_reading(rd_reading_t *out, uint32_t *update);

/* The input task. Each returns RD_OK or a Problem code; what was done stays done. */
int rd_set_horizontal(const rd_horizontal_t *set);
int rd_set_vertical(const rd_vertical_t *set);
int rd_set_trigger(const rd_trigger_t *set);
int rd_set_generator(const rd_generator_t *set);
int rd_set_meter(const rd_meter_t *set);
int rd_set_panel(const rd_panel_t *set);
int rd_do_meter_auto(void);
int rd_do_save_settings(void);
/* AutoZero, the probes shorted: starts it ( RD_OK ), then rd_zero_poll() on every pass of the input task until it
   returns something else than RD_RUNNING - RD_OK: measured and kept. The settings it changes are put back. */
int rd_zero_start(void);
int rd_zero_poll(void);
void rd_do_reset_settings(void);            /* the settings of a new instrument */

/* The custom period of the generator, RD_WAVE_POINTS bytes. rd_wave() copies it to `points` ( NULL: none ) and returns
   a number that changes whenever it does. */
#define RD_WAVE_POINTS 256
void rd_set_wave(const uint8_t *points);
uint32_t rd_wave(uint8_t *points);

/* The backlight, percent; 0 - dark until a button. rd_light() lights the screen accordingly ( the display task ):
   `dimmed` - it only shows that a client is at work. */
uint8_t rd_backlight(void);
void rd_set_backlight(uint8_t percent);
void rd_light(bool dimmed);
void rd_do_power_off(void);
void rd_do_changed(void);                   /* after the sets: repaint the screen, note the settings to store */

/* 1 - the meter's own function search runs, 0 - it has ended. */
bool rd_meter_auto_running(void);

/* Any task. */
bool rd_zeroing(void);              /* AutoZero runs: the settings are its own */
void rd_wake(void);                  /* the input task: there is something to apply */
void rd_press_key(uint8_t key);
void rd_beep(uint32_t ms);

/* The shell task ( fw_loader is its ). */
int rd_image_begin(uint32_t size, uint32_t crc32, uint8_t slot);
void rd_image_write(const uint8_t *bytes, uint32_t len);
int rd_image_end(void);
void rd_image_abort(void);
int rd_image_install(uint8_t slot);         /* does not return when it succeeds */

#endif /* REMOTE_DEVICE_H */
