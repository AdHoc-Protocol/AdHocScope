//----------------------------------------------------------------------------------------------------------------------------------
// dark_notice.c - what a screen shows while a client has the instrument ( pc_hal_screen, pc_hal_scope.c ). It has a buffer
// of its own, so the scope's screen stays as it was and whatever is still drawn to it is there when it comes back.
//----------------------------------------------------------------------------------------------------------------------------------

#include "types.h"
#include "variables.h"
#include "display_lib.h"
#include "ui_fmt.h"
#include "dark_notice.h"

extern DISPLAYDATA displaydata;

static void dark_line(uint32 y, uint32 color, const char *text)
{
  display_set_fg_color(color);
  display_text((SCREEN_WIDTH - ui_text_width(&font_5, text)) / 2, y, (int8 *)text);
}

void dark_notice_draw(uint16 *screen)
{
  DISPLAYDATA save = displaydata;

  display_set_screen_buffer(screen);
  display_set_fg_color(BLACK_COLOR);
  display_fill_rect(0, 0, SCREEN_WIDTH, SCREEN_HEIGHT);
  display_set_font(&font_5);
  dark_line(204, GREEN_COLOR, "REMOTE CONTROL");
  dark_line(252, WHITE_COLOR, "Touch the screen to show the oscilloscope");
  displaydata = save;
}
