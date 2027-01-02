/* The 320 x 240 colour display: ILI9341 or ST7789 on an 8 bit bus ( D0..D7 = PB0..PB7, RD PA6, WR PC15, RS PC14,
   CS PC13, RESET PB9 ). Colours are RGB565. */
#pragma once
#include <stdint.h>

#define LCD_W 320
#define LCD_H 240

enum { PANEL_UNKNOWN, PANEL_ILI9341, PANEL_ST7789 };

#define RGB565(r, g, b) ((uint16_t)((((r) & 0xF8) << 8) | (((g) & 0xFC) << 3) | ((b) >> 3)))

int  lcd_init(void);                                    /* returns the panel found */
/* The next pixels go into this window, row by row: run after run of one colour ( n may be 0 ). */
void lcd_window(uint32_t x, uint32_t y, uint32_t w, uint32_t h);
void lcd_color(uint16_t color, uint32_t n);
