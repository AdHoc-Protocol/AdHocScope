/*
 * OpenScope 2C53T - Component Tester screen
 *
 * This firmware has no component measurement: nothing feeds
 * tasks/component_test.c with samples of a part under test. The screen says
 * so and leads to the resistor colour calculator. (It used to run the tester
 * on built-in numbers and show the result with a PASS badge.)
 */

#include "ui.h"
#include "lcd.h"
#include "font.h"
#include "theme.h"

#define COMP_TOP        18
#define COMP_BOTTOM     (LCD_HEIGHT - 18)

void draw_component_test_screen(void)
{
    const theme_t *th = theme_get();

    lcd_fill_rect(0, COMP_TOP, LCD_WIDTH, COMP_BOTTOM - COMP_TOP, th->background);

    font_draw_string_center(LCD_WIDTH / 2, 20, "Component Tester",
                            th->highlight, th->background, &font_large);
    font_draw_string_center(LCD_WIDTH / 2, 84, "Not available",
                            th->warning, th->background, &font_large);
    font_draw_string_center(LCD_WIDTH / 2, 120,
                            "This firmware cannot measure components.",
                            th->text_primary, th->background, &font_small);
    font_draw_string_center(LCD_WIDTH / 2, 138,
                            "Use the meter for resistance and capacitance.",
                            th->text_secondary, th->background, &font_small);

    font_draw_string_center(LCD_WIDTH / 2, COMP_BOTTOM - 20,
                            "OK:Resistor calculator  MENU:Back",
                            th->text_secondary, th->background, &font_small);
}
