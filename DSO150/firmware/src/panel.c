/* The keys of the instrument and the auto setup: what they do to the panel. */
#include "panel.h"
#include "keys.h"
#include "front.h"
#include "ui.h"

uint32_t millis(void);

panel_t panel;

const char    *const VDIV_NAME[VDIVS]  = {"GND", "5mV", "10mV", "20mV", "50mV", "0.1V", "0.2V", "0.5V", "1V", "2V", "5V"};
const uint32_t VDIV_UV[VDIVS]          = {5000, 5000, 10000, 20000, 50000, 100000, 200000, 500000, 1000000, 2000000, 5000000};
const uint8_t  VDIV_RANGE[VDIVS]       = {0, 1, 1, 2, 3, 4, 5, 7, 7, 8, 9};
const char    *const TDIV_NAME[TDIVS]  = {"10us", "20us", "50us", "100us", "200us", "500us", "1ms", "2ms", "5ms", "10ms", "20ms", "50ms"};
const uint32_t TDIV_US[TDIVS]          = {10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000, 50000};

static const uint32_t SIGNAL_HZ[4] = {100, 1000, 10000, 50000};

float panel_uv(uint32_t range) { return front_uv_nominal(range) * settings.gain; }

uint32_t panel_zero(uint32_t range) {
    return panel.coupling == COUPLING_AC ? settings.zero_ac[range] : settings.zero_dc[range];
}

/* The nearest code, not the one toward zero: a level or threshold is kept in microvolts, a fraction of one short of the
   code a console set it as, and has to read back as that code. */
uint32_t panel_code(int32_t uv) {
    const float codes = (float)uv / panel_uv(panel.range);
    const int32_t c = (int32_t)panel_zero(panel.range) + (int32_t)(codes < 0.f ? codes - 0.5f : codes + 0.5f);
    return (uint32_t)(c < 0 ? 0 : c > 4095 ? 4095 : c);
}
uint32_t panel_threshold(void) { return panel_code(panel.threshold_uv); }

void panel_set_vdiv(int vdiv) {
    panel.vdiv = (uint8_t)(vdiv < 0 ? 0 : vdiv >= VDIVS ? VDIVS - 1 : vdiv);
    panel.range = VDIV_RANGE[panel.vdiv];
}

/* 20 pixels a division, an instant a pixel. */
static uint32_t rate_of(int tdiv) { return 20000000u / TDIV_US[tdiv]; }

void panel_set_tdiv(int tdiv) {
    panel.tdiv = (uint8_t)(tdiv < 0 ? 0 : tdiv >= TDIVS ? TDIVS - 1 : tdiv);
    panel.h.rate_hz = rate_of(panel.tdiv);
}

void panel_fit_rate(void) {
    int best = TDIVS - 1;
    for (int i = 0; i < TDIVS; i++)
        if (rate_of(i) <= panel.h.rate_hz * 3u / 2u) { best = i; break; }     /* the tables go 1, 2, 5 */
    panel.tdiv = (uint8_t)best;
}

void panel_fit_range(void) {
    static const uint8_t VDIV_OF[FRONT_RANGES] = {0, 2, 3, 4, 5, 6, 7, 7, 9, 10, 10, 10};
    if (VDIV_RANGE[panel.vdiv] != panel.range) panel.vdiv = VDIV_OF[panel.range];
}

void panel_init(void) {
    panel.h.acquire = ACQ_SAMPLE;
    panel.h.length = 320;
    panel.h.pretrigger = 500;
    panel_set_vdiv(8);                                   /* 1 V */
    panel_set_tdiv(6);                                   /* 1 ms */
    panel.mode = TRIG_AUTO;
    panel.edge = EDGE_RISING;
    panel.level_uv = 1000000;
    panel.hysteresis = 8;
    panel.inputs = INPUTS_ANALOG;
    panel.threshold_uv = 1500000;                        /* between the levels of 3.3 V logic */
    panel.running = 1;
    panel.gen_on = 1;
    panel.gen_hz = 1000;
    panel.gen_duty = 500;
    panel.focus = FOCUS_VDIV;
    panel.cur_t[0] = 100; panel.cur_t[1] = 220;
    panel.cur_v[0] = 60;  panel.cur_v[1] = 140;
    panel.page = PAGE_SCOPE;
}

/* ---------------------------------------------------------------- the knob */

static int clamp(int v, int low, int high) { return v < low ? low : v > high ? high : v; }

static uint32_t turn(int by) {
    static uint32_t last_ms;
    if (panel.cursors) {
        int16_t *c = panel.cursor_time ? &panel.cur_t[panel.cursor_sel] : &panel.cur_v[panel.cursor_sel];
        const uint32_t now = millis();
        const int step = now - last_ms < 40u ? 5 : 1;    /* turned fast: larger steps */
        last_ms = now;
        *c = (int16_t)clamp(*c + (panel.cursor_time ? by : -by) * step, 0, panel.cursor_time ? PLOT_W - 1 : PLOT_H - 1);
        return CH_SCREEN;
    }
    switch (panel.focus) {
    case FOCUS_VDIV:
        panel_set_vdiv(panel.vdiv + by);
        return CH_RANGE | CH_SCREEN;
    case FOCUS_TDIV:
        panel_set_tdiv(panel.tdiv + by);
        return CH_HORIZ | CH_ACQ | CH_SCREEN;
    case FOCUS_VOFF:
        panel.voff = (int16_t)clamp(panel.voff + by * 4, -PLOT_H, PLOT_H);
        return CH_SCREEN;
    case FOCUS_EDGE:
        panel.edge = (uint8_t)((panel.edge + 3 + by) % 3);
        return CH_TRIG | CH_ACQ | CH_SCREEN;
    case FOCUS_LEVEL:                                  /* of the logic analyzer: its threshold */
        if (panel.inputs == INPUTS_LOGIC) {
            panel.threshold_uv += by * (int32_t)(VDIV_UV[panel.vdiv] / 10u);
            return CH_INPUT | CH_ACQ | CH_SCREEN;
        }
        panel.level_uv += by * (int32_t)(VDIV_UV[panel.vdiv] / 10u);
        return CH_TRIG | CH_ACQ | CH_SCREEN;
    case FOCUS_MODE:
        panel.mode = (uint8_t)((panel.mode + 4 + by) % 4);
        panel.running = 1;
        return CH_TRIG | CH_ACQ | CH_SCREEN;
    }
    return 0;
}

/* ---------------------------------------------------------------- the menu */

static void go(uint8_t page) { panel.page = page; panel.sel = 0; }

static uint32_t menu_key(uint8_t key) {
    static const uint8_t ITEMS[] = {0, 5, 4, 3, 2, 3};
    const uint8_t page = panel.page;

    if (page >= PAGE_CAL_DC) {                           /* a calibration in progress */
        if (key == KEY_OK) {
            if (page == PAGE_CAL_5V) app_calibrate_5v();
            else {
                app_calibrate_zero(page == PAGE_CAL_AC);
                go(page == PAGE_CAL_DC ? PAGE_CAL_AC : PAGE_MENU_CAL);
            }
            return CH_SCREEN | CH_ACQ | CH_CAL;
        }
        if (page == PAGE_CAL_5V && key == KEY_VDIV) { settings.gain = 1.f; settings_store(); go(PAGE_MENU_CAL); return CH_SCREEN | CH_CAL; }
        if (key == KEY_KNOB_LONG) { go(PAGE_MENU_CAL); return CH_SCREEN | CH_ACQ; }
        return 0;
    }
    if (key == KEY_OK || key == KEY_KNOB_LONG) {         /* back */
        if (page == PAGE_MENU_MAIN) { go(PAGE_SCOPE); return CH_SCREEN | CH_ACQ | CH_RANGE; }
        go(page == PAGE_INFO || page == PAGE_VCC ? PAGE_MENU_MISC : PAGE_MENU_MAIN);
        return CH_SCREEN;
    }
    if (page >= PAGE_INFO) return 0;
    if (key == KEY_TURN_UP) panel.sel = (uint8_t)((panel.sel + 1u) % ITEMS[page]);
    else if (key == KEY_TURN_DOWN) panel.sel = (uint8_t)((panel.sel + ITEMS[page] - 1u) % ITEMS[page]);
    else if (key == KEY_KNOB) switch (page) {
        case PAGE_MENU_MAIN:
            if (panel.sel == 4) {                        /* the input: analog, mixed, logic */
                panel.inputs = (uint8_t)((panel.inputs + 1u) % 3u);
                return CH_INPUT | CH_SCREEN;
            }
            go((uint8_t)(PAGE_MENU_SIGNAL + panel.sel));
            break;
        case PAGE_MENU_CAL:
            if (panel.sel == 0) go(PAGE_CAL_DC);
            else if (panel.sel == 1) go(PAGE_CAL_5V);
            else {                                       /* wipe: the calibration only */
                const uint8_t reversed = settings.encoder_reversed;
                settings_defaults();
                settings.encoder_reversed = reversed;
                settings_store();
                go(PAGE_SCOPE);
                return CH_SCREEN | CH_ACQ | CH_RANGE | CH_CAL;
            }
            return CH_SCREEN | CH_ACQ;
        case PAGE_MENU_CONTROL:
            settings.encoder_reversed = panel.sel;
            settings_store();
            break;
        case PAGE_MENU_MISC:
            if (panel.sel == 0) go(PAGE_INFO);
            else if (panel.sel == 1) go(PAGE_VCC);
            else { settings_defaults(); settings_store(); go(PAGE_SCOPE); return CH_SCREEN | CH_ACQ | CH_RANGE | CH_CAL; }
            break;
        case PAGE_MENU_SIGNAL: {
            if (panel.sel == 0) panel.gen_on = !panel.gen_on;
            else if (panel.sel == 1) panel.gen_low = TESTSIG_LOW_MV && !panel.gen_low;
            else if (panel.sel == 2) {
                uint32_t i = 0;
                while (i < 4 && SIGNAL_HZ[i] <= panel.gen_hz) i++;
                panel.gen_hz = SIGNAL_HZ[i < 4 ? i : 0];
            } else panel.gen_duty = 500;
            return CH_GEN | CH_SCREEN;
        }
    } else return 0;
    return CH_SCREEN;
}

/* ---------------------------------------------------------------- */

uint32_t panel_key(uint8_t key) {
    if (settings.encoder_reversed && (key == KEY_TURN_UP || key == KEY_TURN_DOWN))
        key = key == KEY_TURN_UP ? KEY_TURN_DOWN : KEY_TURN_UP;
    if (panel.page != PAGE_SCOPE) return menu_key(key);

    if (panel.streaming && key == KEY_KNOB) return CH_STOP_STREAM;
    panel.autoset = AUTO_OFF;                            /* any key takes the instrument back */

    switch (key) {
    case KEY_TURN_UP:   return turn(1);
    case KEY_TURN_DOWN: return turn(-1);
    case KEY_VDIV:
        panel.focus = panel.focus == FOCUS_VDIV ? FOCUS_VOFF : FOCUS_VDIV;
        panel.stats = 0;
        return CH_SCREEN;
    case KEY_VDIV_LONG:
        panel.autoset = AUTO_VOLTS;
        panel.auto_tries = 0;
        panel.voff = 0;
        panel.cursors = 0;
        panel.stats = 0;
        panel.focus = FOCUS_VDIV;
        panel.mode = TRIG_AUTO;
        panel.running = 1;
        panel_set_vdiv(VDIVS - 1);
        panel_set_tdiv(6);
        return CH_RANGE | CH_HORIZ | CH_TRIG | CH_ACQ | CH_SCREEN;
    case KEY_SEC:
        panel.focus = FOCUS_TDIV;
        panel.stats = 0;
        return CH_SCREEN;
    case KEY_SEC_LONG:
        panel.voff = 0;
        return CH_SCREEN;
    case KEY_TRIG:
        panel.focus = panel.focus < FOCUS_EDGE ? FOCUS_EDGE : panel.focus == FOCUS_MODE ? FOCUS_VDIV : (uint8_t)(panel.focus + 1);
        panel.stats = 0;
        return CH_SCREEN;
    case KEY_TRIG_LONG:                                  /* both to the middle of the signal */
        panel.level_uv = (panel.min_uv + panel.max_uv) / 2;
        if (panel.inputs == INPUTS_ANALOG) return CH_TRIG | CH_ACQ | CH_SCREEN;
        panel.threshold_uv = panel.level_uv;
        return CH_TRIG | CH_INPUT | CH_ACQ | CH_SCREEN;
    case KEY_OK:
        if (panel.cursors) panel.cursor_time = !panel.cursor_time;
        else {
            panel.stats = !panel.stats;
            if (panel.stats) panel.focus = FOCUS_VDIV;
        }
        return CH_SCREEN;
    case KEY_OK_LONG:
        panel.cursors = !panel.cursors;
        panel.stats = 0;
        return CH_SCREEN;
    case KEY_KNOB:
        if (panel.cursors) { panel.cursor_sel = !panel.cursor_sel; return CH_SCREEN; }
        panel.running = !panel.running;
        return CH_TRIG | CH_ACQ | CH_SCREEN;
    case KEY_KNOB_LONG:
        go(PAGE_MENU_MAIN);
        return CH_SCREEN;
    }
    return 0;
}

/* ---------------------------------------------------------------- the auto setup */

/* Heights are pixels from the middle of the plot, without the offset. Volts first: the signal is to fill between a
   quarter and most of the screen; then the time: a few periods across; then the volts once more. */
uint32_t panel_auto(int32_t min_px, int32_t max_px, uint32_t periods_x10, int32_t min_uv, int32_t max_uv) {
    int32_t reach = max_px > -min_px ? max_px : -min_px;
    if (reach < 0) reach = -reach;
    panel.auto_tries++;
    if (panel.auto_tries < 40) {
        if (panel.autoset == AUTO_VOLTS || panel.autoset == AUTO_VOLTS_AGAIN) {
            if (reach > 96 && panel.vdiv < VDIVS - 1) { panel_set_vdiv(panel.vdiv + 1); return CH_RANGE | CH_ACQ | CH_SCREEN; }
            if (reach < 40 && panel.vdiv > 1) { panel_set_vdiv(panel.vdiv - 1); return CH_RANGE | CH_ACQ | CH_SCREEN; }
            if (panel.autoset == AUTO_VOLTS) { panel.autoset = AUTO_TIME; panel_set_tdiv(0); return CH_HORIZ | CH_ACQ | CH_SCREEN; }
        } else if (periods_x10 < 25 && panel.tdiv < TDIVS - 1) {
            panel_set_tdiv(panel.tdiv + 1);
            return CH_HORIZ | CH_ACQ | CH_SCREEN;
        } else {
            panel.autoset = AUTO_VOLTS_AGAIN;
            return CH_SCREEN;
        }
    }
    panel.autoset = AUTO_OFF;
    panel.level_uv = panel.threshold_uv = (min_uv + max_uv) / 2;
    panel.edge = EDGE_RISING;
    panel.mode = max_uv - min_uv > 100000 ? TRIG_AUTO : TRIG_FREE;
    return CH_TRIG | CH_INPUT | CH_ACQ | CH_SCREEN;
}
