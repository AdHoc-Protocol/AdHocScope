/* The state of the instrument as its panel holds it: the settings both the keys and a console change, and what only
   the screen needs. panel.c turns keys into changes of it, ui.c draws it, app.c runs the converters by it. */
#pragma once
#include <stdint.h>
#include "acq.h"

#define VDIVS 11
#define TDIVS 12

extern const char    *const VDIV_NAME[VDIVS];
extern const uint32_t VDIV_UV[VDIVS];        /* microvolts a division */
extern const uint8_t  VDIV_RANGE[VDIVS];     /* the input range it uses */
extern const char    *const TDIV_NAME[TDIVS];
extern const uint32_t TDIV_US[TDIVS];        /* microseconds a division: 20 pixels */

/* What the input is used as: Inputs of the protocol. */
enum { INPUTS_ANALOG, INPUTS_MIXED, INPUTS_LOGIC };

/* What the knob turns. */
enum { FOCUS_VDIV, FOCUS_TDIV, FOCUS_VOFF, FOCUS_EDGE, FOCUS_LEVEL, FOCUS_MODE };

/* Screens. */
enum { PAGE_SCOPE, PAGE_MENU_MAIN, PAGE_MENU_SIGNAL, PAGE_MENU_CAL, PAGE_MENU_CONTROL, PAGE_MENU_MISC,
       PAGE_INFO, PAGE_VCC, PAGE_CAL_DC, PAGE_CAL_AC, PAGE_CAL_5V };

/* Steps of the auto setup. */
enum { AUTO_OFF, AUTO_VOLTS, AUTO_TIME, AUTO_VOLTS_AGAIN };

typedef struct {
    /* settings a console sees */
    acq_horizontal_t h;              /* rate_hz, length ( as the console wants it ), pretrigger, acquire */
    uint8_t  range;                  /* input range 0 .. 11 */
    uint8_t  coupling;
    uint8_t  mode, edge, running;    /* trigger */
    int32_t  level_uv;
    uint16_t hysteresis;             /* codes */
    uint8_t  inputs;                 /* INPUTS_* */
    int32_t  threshold_uv;           /* of the logic line */
    uint8_t  gen_on, gen_low;
    uint32_t gen_hz;
    uint16_t gen_duty;
    /* the screen */
    uint8_t  tdiv, vdiv;
    int16_t  voff;                   /* pixels, up is positive */
    uint8_t  focus, stats, cursors, cursor_time, cursor_sel;
    int16_t  cur_t[2], cur_v[2];     /* pixels of the plot */
    uint8_t  page, sel;              /* menu */
    uint8_t  autoset, auto_tries;
    /* what is going on */
    uint8_t  triggered, waiting, streaming, link;   /* link: 0 none, 1 USB, 2 UART */
    /* live figures of the signal */
    int32_t  min_uv, max_uv;
    uint32_t freq_mhz;               /* millihertz, 0 - none found */
    uint8_t  major, minor, patch, panel_id;
    /* calibration screens */
    uint32_t vcc_mv;
    int32_t  cal_uv;
} panel_t;

extern panel_t panel;

/* What a key changed. */
enum { CH_ACQ = 1, CH_RANGE = 2, CH_TRIG = 4, CH_GEN = 8, CH_SCREEN = 16, CH_HORIZ = 32, CH_STOP_STREAM = 64,
       CH_INPUT = 128, CH_CAL = 256 };             /* CH_CAL: the zeros or the gain were stored anew */

void panel_init(void);
uint32_t panel_key(uint8_t key);                 /* returns CH_* */
void panel_set_vdiv(int vdiv);
void panel_set_tdiv(int tdiv);
/* The screen's scales that fit a setting a console made. */
void panel_fit_rate(void);
void panel_fit_range(void);

/* A frame came: the next step of the auto setup. Returns CH_*. */
uint32_t panel_auto(int32_t min_px, int32_t max_px, uint32_t periods_x10, int32_t min_uv, int32_t max_uv);

uint32_t panel_zero(uint32_t range);             /* ADC code of 0 V, by the coupling */
uint32_t panel_code(int32_t uv);                 /* ADC code of a voltage at the input, on the range in use */
uint32_t panel_threshold(void);                  /* ADC code of the logic line's threshold */
float    panel_uv(uint32_t range);               /* microvolts a code, gain applied */

/* In app.c: what the menu asks of the hardware. */
void app_calibrate_zero(int ac);
void app_calibrate_5v(void);
