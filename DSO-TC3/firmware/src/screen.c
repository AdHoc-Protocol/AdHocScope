/*
 * While a client has a subscription the instrument's screen is put aside: the panel says REMOTE CONTROL and how to get
 * the screen back, at half light, and nothing more is drawn - the display of the stock LVGL takes no invalidation and
 * its refresh timer is paused, so nothing is rendered or sent to the panel, and the stock renderer of the trace is not
 * run - only its wait for the burst. A button of the instrument brings the screen back until the session ends; that
 * press does nothing else.
 *
 * All of it goes through the stock firmware's own routines and the two counters of its display. Addresses and offsets
 * are those of V0.3: lv_disp_get_default 0x08020D34, _lv_inv_area 0x08016D78 ( inv_areas +48, inv_p +336,
 * inv_en_cnt +340, refr_timer +4 ), lv_timer_resume 0x08029D3C ( paused +20 ), lv_disp_get_scr_act 0x08020DB0
 * ( act_scr +16 ), the backlight 0x08008670 ( TIM2 channel 4, percent ), the renderer 0x08006A94.
 *
 * The words are written straight into the memory of the panel, by the two routines of the stock flush callback
 * ( 0x0801984C ): the window of the next pixels 0x080083B0 and one pixel 0x08008434. The display is registered as
 * 320x240 without rotation ( 0x08029248 ), the panel is told landscape and RGB565 ( 0x08008460: MADCTL 0xA0,
 * COLMOD 5 ); the flush is the processor's own writes, no DMA reads a buffer after it, and nothing else writes the
 * panel: what is written stays until LVGL draws again.
 */
#include "ext.h"
#include "notice_font.h"

#define DISPLAY      (*(volatile uint32_t *)0x20000578u) // lv_disp_t * of the only display
#define WORD_AT(a)   (*(volatile uint32_t *)(a))
#define HALF_AT(a)   (*(volatile uint16_t *)(a))
#define REFR_TIMER   4u
#define ACT_SCR      16u
#define INV_P        336u
#define INV_EN_CNT   340u
#define TIMER_PAUSED 20u

#define KEY_PRESS    1u    // a short press, told when the button is let go
#define KEY_HOLD     0xFEu // told over and over while a button stays down
#define KEY_RELEASE  0xFFu // after a hold
#define KEY_BACK     1u

#define LCD_W        320u
#define LCD_H        240u
#define LIGHT        50u     // percent: the words read well
#define TITLE_COLOR  0x2EE5u // green: the same with red and blue swapped
#define TEXT_COLOR   0xFFFFu
#define NOTICE(y, words, color) notice_line(y, words, sizeof words - 1, color)

static struct
{
  bool     remote;  // the panel says REMOTE CONTROL
  bool     woken;   // a person asked for the screen: it stays until the session ends
  bool     swallow; // the press that brought the screen back is not over yet
  uint32_t inv_en;  // of the display, while the words stand
} s_screen;

static void notice_line(uint32_t y, const char *words, uint32_t length, uint32_t color)
{
  uint32_t x = (LCD_W - 8 * length) / 2;

  for (; *words; words++, x += 8)
  {
    if (*words == ' ')
      continue; // the panel is black there already

    uint32_t g = 0;
    while (NOTICE_CHARS[g] != *words)
      g++;

    stock_lcd_window(x, y, x + 7, y + 15);
    for (uint32_t row = 0; row < 16; row++)
      for (uint32_t bit = 0x80; bit; bit >>= 1)
        stock_lcd_data(NOTICE_FONT[g][row] & bit ? color : 0);
  }
}

static void notice(void)
{
  stock_lcd_window(0, 0, LCD_W - 1, LCD_H - 1);
  for (uint32_t n = LCD_W * LCD_H; n; n--)
    stock_lcd_data(0);

  NOTICE(96, "REMOTE CONTROL", TITLE_COLOR);
  NOTICE(128, "Press any button to show the screen", TEXT_COLOR);
}

static void put_aside(void)
{
  const uint32_t disp = DISPLAY;

  if (!disp)
    return;

  s_screen.inv_en = WORD_AT(disp + INV_EN_CNT);
  WORD_AT(disp + INV_EN_CNT) = 0;
  HALF_AT(disp + INV_P) = 0; // what waited to be drawn: the whole screen is drawn when it returns

  const uint32_t timer = WORD_AT(disp + REFR_TIMER);
  if (timer)
    WORD_AT(timer + TIMER_PAUSED) = 1;

  notice();
  stock_backlight(LIGHT);
  s_screen.remote = true;
}

static void bring_back(void)
{
  const uint32_t disp = DISPLAY, timer = WORD_AT(disp + REFR_TIMER), percent = SS_U32(SS_BRIGHTNESS);

  WORD_AT(disp + INV_EN_CNT) = s_screen.inv_en;
  if (timer)
    WORD_AT(timer + TIMER_PAUSED) = 0;
  stock_obj_invalidate(WORD_AT(disp + ACT_SCR));
  stock_backlight(percent >= 1 && percent <= 100 ? percent : 100);
  s_screen.remote = false;
}

void screen_session(void)
{
  s_screen.woken = false;
}

void screen_follow(bool listening)
{
  // The stock firmware counts down to a power off at a low battery and says so on the screen: it is shown.
  const bool remote = listening && !s_screen.woken && SS_U32(SS_POWER_COUNTDOWN) == 0;

  if (remote == s_screen.remote)
    return;

  if (remote)
    put_aside();
  else
    bring_back();
}

void screen_key(void)
{
  const uint32_t type = SS_U8(SS_KEY_TYPE);

  if (!type)
    return;

  if (s_screen.remote)
  {
    s_screen.woken = true;
    s_screen.swallow = true;
    bring_back();
  }

  if (!s_screen.swallow)
    return;

  if (type == KEY_HOLD && SS_U8(SS_KEY_CODE) == KEY_BACK) // Back held switches the instrument off: that stays
  {
    s_screen.swallow = false;
    return;
  }

  SS_U8(SS_KEY_TYPE) = 0;

  if (type == KEY_PRESS || type == KEY_RELEASE)
    s_screen.swallow = false;
}

// Replaces the main loop's call of the renderer. While the words stand only what the acquisition needs of it is done:
// the wait for the burst, which also starts the next one. The renderer itself runs when it has to act: the auto setup,
// and the single shot, which it stops.
void extension_render_hook(void)
{
  ext_init();

  if (s_screen.remote && scope_get_mode() == SCOPE_MODE && !SS_U8(SS_AUTO_WANTED) && !SS_U8(SS_AUTO_DONE) &&
      !(SS_U32(SS_TRIGMODE) == 2 && !scope_get_run_stop()))
  {
    extension_wait_hook();
    return;
  }

  stock_render();
}
