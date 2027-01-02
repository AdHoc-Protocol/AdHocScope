#include "ui.h"
#include "panel.h"
#include "lcd.h"
#include "font.h"
#include "front.h"
#include <string.h>

#define BLACK   RGB565(0, 0, 0)
#define WHITE   RGB565(255, 255, 255)
#define YELLOW  RGB565(255, 230, 0)
#define RED     RGB565(255, 50, 40)
#define GREEN   RGB565(40, 200, 80)
#define GREY    RGB565(150, 150, 150)
#define DARK    RGB565(40, 40, 48)
#define GRID    RGB565(70, 70, 70)
#define AXIS    RGB565(120, 120, 120)
#define ORANGE  RGB565(255, 140, 0)
#define CYAN    RGB565(0, 220, 255)

#define TILE_X 242
#define TILE_W (PLOT_W - TILE_X)
#define NONE   255
#define LOGIC_HIGH 60                                    /* rows of the logic analyzer's line */
#define LOGIC_LOW  140
#define STRIP_HIGH (PLOT_H - 18)                         /* and of the line under the trace of a mixed screen */
#define STRIP_LOW  (PLOT_H - 4)

static uint8_t span_lo[PLOT_W], span_hi[PLOT_W];     /* rows of the trace in each column; lo NONE: none */
static uint32_t span_red[(PLOT_W + 31) / 32];
static uint32_t strip_low[(PLOT_W + 31) / 32], strip_high[(PLOT_W + 31) / 32];   /* the line of a mixed screen */
static uint8_t strip_new;                                /* it changed in the column about to be drawn */
static int16_t level_row = -1;
static uint8_t tile_open, shown_page = 0xFF;

/* ---------------------------------------------------------------- text */

/* `s` in a field of `chars` characters: what was there longer is wiped, what does not fit the screen is left out.
   One window, filled row by row with runs of one colour: nothing is drawn in memory first. */
static void field(uint32_t x, uint32_t y, const char *s, uint32_t chars, uint32_t scale, uint16_t fg, uint16_t bg) {
    const uint32_t wide = 6 * scale;
    if (chars > (LCD_W - x) / wide) chars = (LCD_W - x) / wide;
    if (!chars) return;
    uint32_t len = 0;
    while (len < chars && s[len]) len++;
    lcd_window(x, y, chars * wide, 8 * scale);
    uint16_t color = bg;
    uint32_t run = 0;
    for (uint32_t row = 0; row < 8; row++)
        for (uint32_t again = 0; again < scale; again++)
            for (uint32_t i = 0; i < chars; i++) {
                const char c = i < len ? s[i] : ' ';
                const uint8_t *glyph = FONT[(uint8_t)(c < 32 || c > 126 ? '?' : c) - 32];
                for (uint32_t col = 0; col < 6; col++) {
                    const uint16_t now = col < 5 && (glyph[col] >> row & 1) ? fg : bg;
                    if (now != color) { lcd_color(color, run); color = now; run = 0; }
                    run += scale;
                }
            }
    lcd_color(color, run);
}

static void text(uint32_t x, uint32_t y, const char *s, uint32_t scale, uint16_t fg, uint16_t bg) {
    field(x, y, s, (uint32_t)strlen(s), scale, fg, bg);
}

static void fill(uint32_t x, uint32_t y, uint32_t w, uint32_t h, uint16_t color) {
    lcd_window(x, y, w, h);
    lcd_color(color, w * h);
}

/* ---------------------------------------------------------------- numbers */

char *ui_number(char *out, uint32_t value) {
    char t[10];
    int n = 0;
    do { t[n++] = (char)('0' + value % 10u); value /= 10u; } while (value);
    while (n) *out++ = t[--n];
    *out = 0;
    return out;
}

static char *put(char *out, const char *s) {
    while (*s) *out++ = *s++;
    *out = 0;
    return out;
}

char *ui_value(char *out, int32_t value, int prefix, const char *unit) {
    static const char *const PREFIX[] = {"u", "m", "", "k", "M"};
    if (value < 0) { *out++ = '-'; value = -value; }
    uint32_t p = 0, whole = (uint32_t)value, milli = 0;
    while (prefix + p < 4 && whole >= 1000u) { milli = whole % 1000u; whole /= 1000u; p++; }
    out = ui_number(out, whole);
    if (p && whole < 100) {                      /* three figures */
        *out++ = '.';
        *out++ = (char)('0' + milli / 100u);
        if (whole < 10) *out++ = (char)('0' + milli / 10u % 10u);
    }
    out = put(out, PREFIX[prefix + (int)p]);
    return put(out, unit);
}

/* ---------------------------------------------------------------- the plot */

static uint16_t background(int32_t x, int32_t y) {
    if (panel.cursors) {
        if (panel.cursor_time) {
            for (int i = 0; i < 2; i++)
                if (x == panel.cur_t[i] && (y & 3) < (i == panel.cursor_sel ? 3 : 1)) return CYAN;
        } else {
            for (int i = 0; i < 2; i++)
                if (y == panel.cur_v[i] && (x & 3) < (i == panel.cursor_sel ? 3 : 1)) return CYAN;
        }
    }
    if (y == level_row && (x & 3) == 0) return ORANGE;
    if (x == PLOT_W / 2) return (y & 1) ? BLACK : AXIS;
    if (y == PLOT_H / 2) return (x & 1) ? BLACK : AXIS;
    if (!(x % 20)) return (y % 4) ? BLACK : GRID;
    if (!(y % 20) || y == PLOT_H - 1) return (x % 4) ? BLACK : GRID;
    return BLACK;
}

static int hidden(int32_t x) { return tile_open && x >= TILE_X; }

/* Whether the line under a mixed screen passes through row y of column x. */
static int in_strip(int32_t x, int32_t y) {
    if (panel.inputs != INPUTS_MIXED || y < STRIP_HIGH || y > STRIP_LOW) return 0;
    const uint32_t low = strip_low[x >> 5] >> (x & 31) & 1u, high = strip_high[x >> 5] >> (x & 31) & 1u;
    return low && high ? 1 : (high && y == STRIP_HIGH) || (low && y == STRIP_LOW);
}

static void strip_set(int32_t x, uint32_t seen) {
    const uint32_t bit = 1u << (x & 31), low = seen & 1u ? bit : 0, high = seen & 2u ? bit : 0;
    strip_new = (strip_low[x >> 5] & bit) != low || (strip_high[x >> 5] & bit) != high;
    strip_low[x >> 5] = (strip_low[x >> 5] & ~bit) | low;
    strip_high[x >> 5] = (strip_high[x >> 5] & ~bit) | high;
}

/* The column with the trace at rows lo .. hi: only the rows that had or have trace are written. */
static void column(int32_t x, uint32_t lo, uint32_t hi, int red, int whole) {
    const uint32_t was_lo = span_lo[x], was_hi = span_hi[x], strip = strip_new;
    strip_new = 0;
    span_lo[x] = (uint8_t)lo;
    span_hi[x] = (uint8_t)hi;
    if (red) span_red[x >> 5] |= 1u << (x & 31); else span_red[x >> 5] &= ~(1u << (x & 31));
    if (hidden(x)) return;
    uint32_t from = 0, to = PLOT_H - 1;
    if (!whole) {
        if (was_lo == NONE && lo == NONE) {
            if (!strip) return;
            from = STRIP_HIGH; to = STRIP_LOW;
        } else {
            from = was_lo == NONE ? lo : lo == NONE || was_lo < lo ? was_lo : lo;
            to = was_lo == NONE ? hi : lo == NONE || was_hi > hi ? was_hi : hi;
            if (strip) {
                if (from > STRIP_HIGH) from = STRIP_HIGH;
                if (to < STRIP_LOW) to = STRIP_LOW;
            }
        }
    }
    const uint16_t ink = red ? RED : YELLOW;
    lcd_window((uint32_t)x, PLOT_Y + from, 1, to - from + 1);
    uint16_t color = BLACK;                              /* runs of one colour, straight to the display */
    uint32_t run = 0;
    for (uint32_t y = from; y <= to; y++) {
        const uint16_t now = lo != NONE && y >= lo && y <= hi ? ink :
                             in_strip(x, (int32_t)y) ? GREEN : background(x, (int32_t)y);
        if (now != color) { lcd_color(color, run); color = now; run = 0; }
        run++;
    }
    lcd_color(color, run);
}

int32_t ui_px(int32_t uv) { return uv * 20 / (int32_t)VDIV_UV[panel.vdiv] + panel.voff; }

static int16_t row_of_level(void) {
    const int32_t y = PLOT_H / 2 - ui_px(panel.level_uv);
    return (int16_t)(panel.mode == TRIG_FREE || panel.inputs == INPUTS_LOGIC || y < 0 || y >= PLOT_H ? -1 : y);
}

void ui_grid(void) {
    level_row = row_of_level();
    for (int32_t x = 0; x < PLOT_W; x++)
        column(x, span_lo[x], span_hi[x], span_red[x >> 5] >> (x & 31) & 1, 1);
}

void ui_no_trace(void) {
    for (int32_t x = 0; x < PLOT_W; x++) column(x, NONE, 0, 0, 0);
}

/* The logic line of a capture, walked once from column to column: by the threshold, with the trigger's hysteresis. */
static struct { uint32_t up, down, state; int32_t next; } line_at;

static void line_begin(const acq_frame_t *f) {
    const uint32_t code = panel_threshold();
    line_at.up = code * 16u;
    line_at.down = (code > panel.hysteresis ? code - panel.hysteresis : 0) * 16u;
    line_at.state = f->codes[0] >= line_at.up;
    line_at.next = 0;
}

/* Over the instants from .. to: bit 0 - the line was low there, bit 1 - high. */
static uint32_t line_over(const acq_frame_t *f, int32_t from, int32_t to) {
    const int32_t per = f->peak ? 2 : 1;
    uint32_t seen = 0;
    for (; line_at.next <= to; line_at.next++) {
        line_at.state = f->codes[line_at.next * per] >= (line_at.state ? line_at.down : line_at.up);
        if (line_at.next >= from) seen |= 1u << line_at.state;
    }
    return seen ? seen : 1u << line_at.state;
}

void ui_trace(const acq_frame_t *f, uint32_t spp, int32_t trigger_column, uint32_t zero_code, float uv_per_code) {
    /* pixels for a sixteenth of a code, 12.20 */
    const int32_t k = (int32_t)(uv_per_code / 16.f * 20.f / (float)VDIV_UV[panel.vdiv] * 1048576.f);
    const int32_t z = (int32_t)zero_code * 16, mid = PLOT_H / 2 - panel.voff;
    const int32_t n = (int32_t)f->instants, per = f->peak ? 2 : 1;
    int64_t t = ((int64_t)f->trigger_index << 16) - (int64_t)trigger_column * spp;
    int32_t prev_lo = -1, prev_hi = -1;
    if (panel.inputs != INPUTS_ANALOG) line_begin(f);
    for (int32_t x = 0; x < PLOT_W; x++, t += spp) {
        uint32_t lo = 0xFFFF, hi = 0, seen = 0;
        if (panel.inputs != INPUTS_ANALOG) {
            int32_t i = (int32_t)(t >> 16), end = spp >= 65536u ? (int32_t)((t + spp - 1) >> 16) : i;
            if (end >= 0 && i < n) seen = line_over(f, i < 0 ? 0 : i, end < n ? end : n - 1);
        }
        if (panel.inputs == INPUTS_LOGIC) {              /* the line alone: its two levels and the edges between */
            if (!seen) {
                column(x, NONE, 0, 0, 0);
                prev_lo = -1;
                continue;
            }
            int32_t top = seen & 2u ? LOGIC_HIGH : LOGIC_LOW, bottom = seen & 1u ? LOGIC_LOW : LOGIC_HIGH;
            const int32_t now_lo = top, now_hi = bottom;
            if (prev_lo >= 0) {
                if (top > prev_hi + 1) top = prev_hi + 1;
                if (bottom < prev_lo - 1) bottom = prev_lo - 1;
            }
            prev_lo = now_lo;
            prev_hi = now_hi;
            column(x, (uint32_t)top, (uint32_t)bottom, 0, 0);
            continue;
        }
        if (panel.inputs == INPUTS_MIXED) strip_set(x, seen);
        if (spp >= 65536u) {                             /* more instants than pixels: their envelope */
            int32_t i = (int32_t)(t >> 16), end = (int32_t)((t + spp - 1) >> 16);
            if (i < 0) i = 0;
            if (end >= n) end = n - 1;
            for (i *= per, end = (end + 1) * per; i < end; i++) {
                const uint32_t v = f->codes[i];
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
        } else if (t >= 0 && (t >> 16) < n) {            /* fewer: a line between the two around the column */
            const int32_t i = (int32_t)(t >> 16), j = i + 1 < n ? i + 1 : i;
            const int32_t part = (int32_t)(t >> 2) & 0x3FFF;
            const int32_t a0 = f->codes[i * per], b0 = f->codes[j * per];
            const int32_t a1 = f->codes[i * per + per - 1], b1 = f->codes[j * per + per - 1];
            lo = (uint32_t)(a0 + (((b0 - a0) * part) >> 14));
            hi = (uint32_t)(a1 + (((b1 - a1) * part) >> 14));
        }
        if (lo > hi) {
            column(x, NONE, 0, 0, 0);
            prev_lo = -1;
            continue;
        }
        int red = lo <= 16u || hi >= 65504u;             /* at the end of the converter's range */
        int32_t top = mid - (int32_t)(((int64_t)((int32_t)hi - z) * k) >> 20);
        int32_t bottom = mid - (int32_t)(((int64_t)((int32_t)lo - z) * k) >> 20);
        if (top < 0 || bottom >= PLOT_H) red = 1;
        top = top < 0 ? 0 : top >= PLOT_H ? PLOT_H - 1 : top;
        bottom = bottom < 0 ? 0 : bottom >= PLOT_H ? PLOT_H - 1 : bottom;
        const int32_t now_lo = top, now_hi = bottom;
        if (prev_lo >= 0) {                              /* joined to the column before */
            if (top > prev_hi + 1) top = prev_hi + 1;
            if (bottom < prev_lo - 1) bottom = prev_lo - 1;
        }
        prev_lo = now_lo;
        prev_hi = now_hi;
        column(x, (uint32_t)top, (uint32_t)bottom, red, 0);
    }
}

/* ---------------------------------------------------------------- the bars */

static void badge(void) {
    const char *s = panel.streaming ? "STREAM" : !panel.running ? " HOLD " : panel.autoset ? " AUTO " :
                    panel.waiting && !panel.triggered ? "WAIT S" : panel.triggered ? "TRIG M" : "AUTO M";
    const uint16_t bg = !panel.running ? RED : panel.streaming ? CYAN : panel.triggered ? GREEN : ORANGE;
    text(0, 0, s, 2, BLACK, bg);
}

static void readout(void) {
    char s[54], *p = s;
    s[0] = 0;
    if (panel.inputs == INPUTS_MIXED && !panel.cursors) p = put(p, "CH1+D0  ");
    if (panel.cursors) {
        if (panel.cursor_time) {
            const int32_t px = panel.cur_t[1] > panel.cur_t[0] ? panel.cur_t[1] - panel.cur_t[0] : panel.cur_t[0] - panel.cur_t[1];
            const uint32_t us = (uint32_t)px * TDIV_US[panel.tdiv] / 20u;
            p = put(p, "dT ");
            p = ui_value(p, (int32_t)us, MICRO, "s");
            if (us) { p = put(p, "  "); ui_value(p, (int32_t)(1000000000u / us), MILLI, "Hz"); }
        } else if (panel.inputs == INPUTS_LOGIC) {
            put(p, "dV --");                             /* a drawn line has no volts */
        } else {
            const int32_t px = panel.cur_v[0] - panel.cur_v[1];
            p = put(p, "dV ");
            ui_value(p, (px < 0 ? -px : px) * (int32_t)(VDIV_UV[panel.vdiv] / 20u), MICRO, "V");
        }
    } else if (!panel.streaming) {
        if (panel.inputs == INPUTS_LOGIC) {
            p = put(p, "D0 ");
            p = ui_value(p, panel.threshold_uv, MICRO, "V");
        } else {
            p = put(p, "Vpp ");
            p = ui_value(p, panel.max_uv - panel.min_uv, MICRO, "V");
        }
        p = put(p, "  f ");
        if (panel.freq_mhz) ui_value(p, (int32_t)panel.freq_mhz, MILLI, "Hz");
        else put(p, "--");
    }
    field(80, 4, s, 34, 1, WHITE, BLACK);
    field(292, 4, panel.link == 1 ? "USB" : panel.link == 2 ? "UART" : "", 4, 1, GREEN, BLACK);
}

static void pills(void) {
    static const char *const MODE[] = {"FREE", "AUTO", "NORM", "SING"};
    static const char *const COUPLING[] = {"GND", "DC", "AC"};
    const char *s[5] = {VDIV_NAME[panel.vdiv], TDIV_NAME[panel.tdiv], MODE[panel.mode], panel.cursors ? "CUR" : "STAT",
                        COUPLING[panel.coupling]};
    int lit = panel.focus == FOCUS_VDIV ? 0 : panel.focus == FOCUS_TDIV ? 1 : panel.focus >= FOCUS_EDGE ? 2 : -1;
    if (panel.cursors || panel.stats) lit = panel.cursors ? 3 : lit;
    for (int i = 0; i < 5; i++) {
        const uint16_t bg = i == lit ? YELLOW : DARK, fg = i == lit ? BLACK : WHITE;
        const uint32_t w = (uint32_t)strlen(s[i]) * 12u, x = (uint32_t)i * 64u + 1u;
        const uint32_t left = (62u - w) / 2u;
        fill(x, 222, left, 18, bg);
        fill(x + left, 222, w, 1, bg);
        text(x + left, 223, s[i], 2, fg, bg);
        fill(x + left, 239, w, 1, bg);
        fill(x + left + w, 222, 62u - w - left, 18, bg);
    }
}

/* ---------------------------------------------------------------- the tile */

static int tile_wanted(void) { return panel.focus == FOCUS_VOFF || panel.focus >= FOCUS_EDGE || panel.stats; }

static void row(int i, const char *label, const char *value, int lit) {
    const uint32_t y = PLOT_Y + 4 + (uint32_t)i * 24u;
    field(TILE_X + 3, y, label, 12, 1, GREY, DARK);
    fill(TILE_X + 3, y + 9, 72, 1, lit ? YELLOW : DARK);
    field(TILE_X + 3, y + 10, value, 12, 1, lit ? BLACK : WHITE, lit ? YELLOW : DARK);
}

static void tile(void) {
    char a[24], b[24];
    if (panel.focus == FOCUS_VOFF) {
        ui_value(a, panel.voff * (int32_t)(VDIV_UV[panel.vdiv] / 20u), MICRO, "V");
        row(0, "V OFFSET", a, 1);
        for (int i = 1; i < 5; i++) row(i, "", "", 0);
    } else if (panel.focus >= FOCUS_EDGE) {
        static const char *const EDGE[] = {"Rising", "Falling", "Both"};
        static const char *const MODE[] = {"Free", "Auto", "Normal", "Single"};
        const int logic = panel.inputs == INPUTS_LOGIC;
        ui_value(a, logic ? panel.threshold_uv : panel.level_uv, MICRO, "V");
        row(0, "TRIGGER", "", 0);
        row(1, "Edge", EDGE[panel.edge], panel.focus == FOCUS_EDGE);
        row(2, logic ? "Threshold" : "Level", a, panel.focus == FOCUS_LEVEL);
        row(3, "Mode", MODE[panel.mode], panel.focus == FOCUS_MODE);
        row(4, "", "", 0);
    } else {
        ui_value(a, panel.min_uv, MICRO, "V");
        ui_value(b, panel.max_uv, MICRO, "V");
        row(0, "Min", a, 0);
        row(1, "Max", b, 0);
        if (panel.freq_mhz) ui_value(a, (int32_t)panel.freq_mhz, MILLI, "Hz"); else put(a, "--");
        row(2, "Freq", a, 0);
        ui_value(a, panel.level_uv, MICRO, "V");
        row(3, "Trigger", a, 0);
        ui_value(a, panel.voff * (int32_t)(VDIV_UV[panel.vdiv] / 20u), MICRO, "V");
        row(4, "Offset", a, 0);
    }
}

/* ---------------------------------------------------------------- the menu */

static const char *const MAIN_ITEMS[]    = {"Test signal", "Calibration", "Control", "Misc"};
static const char *const INPUT_ITEMS[]   = {"Inputs: CH1", "Inputs: CH1 + D0", "Inputs: D0"};
static const char *const CAL_ITEMS[]     = {"Basic calibrate", "5V calibrate", "Wipe calibration"};
static const char *const CONTROL_ITEMS[] = {"Knob normal", "Knob reversed"};
static const char *const MISC_ITEMS[]    = {"Info", "VCC ADC", "Format data"};

static void line(int i, const char *s, int selected) {
    const uint32_t y = 40 + (uint32_t)i * 24u;
    fill(14, y - 3, 24 * 12 + 2, 3, selected ? YELLOW : BLACK);    /* a margin: the top of a letter must not touch the edge */
    fill(14, y, 2, 16, selected ? YELLOW : BLACK);
    field(16, y, s, 24, 2, selected ? BLACK : WHITE, selected ? YELLOW : BLACK);
}

static void items(const char *title, const char *const *list, int n) {
    text(16, 8, title, 2, ORANGE, BLACK);
    for (int i = 0; i < n; i++) line(i, list[i], i == panel.sel);
}

static void menu(void) {
    char s[40], *p;
    switch (panel.page) {
    case PAGE_MENU_MAIN:
        items("MENU", MAIN_ITEMS, 4);
        line(4, INPUT_ITEMS[panel.inputs], panel.sel == 4);
        break;
    case PAGE_MENU_CAL:     items("CALIBRATION", CAL_ITEMS, 3); break;
    case PAGE_MENU_MISC:    items("MISC", MISC_ITEMS, 3); break;
    case PAGE_MENU_CONTROL:
        items("CONTROL", CONTROL_ITEMS, 2);
        text(290, 40 + settings.encoder_reversed * 24u, "<", 2, GREEN, BLACK);
        break;
    case PAGE_MENU_SIGNAL:
        text(16, 8, "TEST SIGNAL", 2, ORANGE, BLACK);
        line(0, panel.gen_on ? "Output    on" : "Output    off", panel.sel == 0);
        line(1, panel.gen_low ? "Amplitude 100mV" : "Amplitude 3.3V", panel.sel == 1);
        p = put(s, "Frequency ");
        ui_value(p, (int32_t)panel.gen_hz, UNIT, "Hz");
        line(2, s, panel.sel == 2);
        p = ui_number(put(s, "Duty      "), (panel.gen_duty + 5u) / 10u);
        put(p, "%");
        line(3, s, panel.sel == 3);
        break;
    case PAGE_INFO:
        text(16, 8, "INFO", 2, ORANGE, BLACK);
        line(0, "STM32F103  72MHz", 0);
        line(1, "Flash 64K  RAM 20K", 0);
        p = ui_number(put(s, "Firmware "), panel.major);
        p = ui_number(put(p, "."), panel.minor);
        ui_number(put(p, "."), panel.patch);
        line(2, s, 0);
        line(3, panel.panel_id == PANEL_ILI9341 ? "Display ILI9341" : panel.panel_id == PANEL_ST7789 ? "Display ST7789" : "Display unknown", 0);
        line(4, "AdHoc protocol", 0);
        break;
    case PAGE_VCC:
        text(16, 8, "VCC ADC", 2, ORANGE, BLACK);
        ui_value(s, (int32_t)panel.vcc_mv, MILLI, "V");
        line(1, s, 0);
        break;
    case PAGE_CAL_DC:
    case PAGE_CAL_AC:
        text(16, 8, "BASIC CALIBRATE", 2, ORANGE, BLACK);
        line(0, "Probe to ground", 0);
        line(1, panel.page == PAGE_CAL_DC ? "Switch to DC" : "Switch to AC", 0);
        line(2, "then press OK", 0);
        break;
    case PAGE_CAL_5V:
        text(16, 8, "5V CALIBRATE", 2, ORANGE, BLACK);
        line(0, "Connect to 5V, DC", 0);
        ui_value(s, panel.cal_uv, MICRO, "V");
        line(1, s, panel.cal_uv >= 3500000 && panel.cal_uv <= 6500000);
        line(3, "OK set   V/DIV reset", 0);
        break;
    }
}

/* ---------------------------------------------------------------- */

void ui_update(void) {
    if (panel.page != shown_page) { ui_init(); return; }
    if (panel.page != PAGE_SCOPE) { menu(); return; }
    const uint8_t open = (uint8_t)tile_wanted();
    if (open != tile_open) {
        tile_open = open;
        if (open) fill(TILE_X, PLOT_Y, TILE_W, PLOT_H, DARK);
        else ui_grid();
    }
    if (tile_open) tile();
    if (row_of_level() != level_row) ui_grid();
    badge();
    readout();
    pills();
}

void ui_remote(void) {
    fill(0, 0, LCD_W, LCD_H, BLACK);
    text((LCD_W - 14 * 6 * 3) / 2, 78, "REMOTE CONTROL", 3, GREEN, BLACK);
    text((LCD_W - 16 * 6 * 2) / 2, 128, "Press any button", 2, WHITE, BLACK);
    text((LCD_W - 18 * 6 * 2) / 2, 150, "to show the screen", 2, WHITE, BLACK);
}

void ui_init(void) {
    shown_page = panel.page;
    fill(0, 0, LCD_W, LCD_H, BLACK);
    if (panel.page != PAGE_SCOPE) { menu(); return; }
    tile_open = (uint8_t)tile_wanted();
    if (tile_open) fill(TILE_X, PLOT_Y, TILE_W, PLOT_H, DARK);
    ui_grid();
    if (tile_open) tile();
    badge();
    readout();
    pills();
}
