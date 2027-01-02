/*
 * OpenScope 2C53T - Bode Plot screen
 *
 * This firmware has no frequency sweep: nothing drives the generator through
 * frequencies and measures gain and phase. The screen says so. (It used to
 * plot a computed RC low-pass filter.) The sweep arithmetic and the plot
 * renderers are in dsp/bode.c.
 */

#include "ui.h"
#include "lcd.h"
#include "font.h"
#include "theme.h"

#define BODE_TOP        18
#define BODE_BOTTOM     (LCD_HEIGHT - 18)

void draw_bode_screen(void)
{
    const theme_t *th = theme_get();

    lcd_fill_rect(0, BODE_TOP, LCD_WIDTH, BODE_BOTTOM - BODE_TOP, th->background);

    font_draw_string_center(LCD_WIDTH / 2, 20, "Bode Plot",
                            th->highlight, th->background, &font_large);
    font_draw_string_center(LCD_WIDTH / 2, 84, "Not available",
                            th->warning, th->background, &font_large);
    font_draw_string_center(LCD_WIDTH / 2, 120,
                            "This firmware has no frequency sweep.",
                            th->text_primary, th->background, &font_small);
    font_draw_string_center(LCD_WIDTH / 2, 138,
                            "The web viewer can measure a response.",
                            th->text_secondary, th->background, &font_small);

    font_draw_string_center(LCD_WIDTH / 2, BODE_BOTTOM - 20, "OK:Back",
                            th->text_secondary, th->background, &font_small);
}
