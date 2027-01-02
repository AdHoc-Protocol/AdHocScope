/*
 * What a person does with the buttons ( from dso-tc3-custom ui.c and cfg.c ). Runs in the main loop only: stock
 * drawing code must not be called from an interrupt. A setting is changed by the stock adjust(delta) routine, which
 * edits the field chosen by the menu cursor and redraws its label.
 */
#include "ext.h"

#define SCOPE_MODE_LIVE   3u
#define SCOPE_TESTER_FLAG (*(volatile uint32_t *)0x20000704u) // 0 while the scope view is active

/*
 * `how` says what delta makes the field reach the target:
 *   ADJ_STEP    adjust(target - current)
 *   ADJ_NEGATE  adjust(current - target): the stock routine subtracts the delta
 *   ADJ_TOGGLE  adjust(1) flips 0 <-> 1
 *   ADJ_CYCLE   adjust(1) steps to the next value, wrapping
 */
enum { ADJ_STEP, ADJ_NEGATE, ADJ_TOGGLE, ADJ_CYCLE };

static const struct
{
  uint8_t id, off, how;
  int8_t lo, hi;
} s_fields[] =
{
  { UI_POSITION, SS_POSITION, ADJ_NEGATE, -99, 99 },
  { UI_TRIGGER,  SS_TRIGGER,  ADJ_NEGATE, -99, 99 },
  { UI_VDIV,     SS_VDIV,     ADJ_STEP,   0, 9 },
  { UI_PROBE,    SS_PROBE,    ADJ_STEP,   0, 1 },
  { UI_TDIV,     SS_TDIV,     ADJ_STEP,   0, 21 },
  { UI_COUPLING, SS_COUPLING, ADJ_TOGGLE, 0, 1 },
  { UI_EDGE,     SS_EDGE,     ADJ_TOGGLE, 0, 1 },
  { UI_TRIGMODE, SS_TRIGMODE, ADJ_CYCLE,  0, 2 },
};

bool ui_in_scope(void) { return scope_get_mode() == SCOPE_MODE_LIVE && SCOPE_TESTER_FLAG == 0; }

static void adjust(uint32_t field, int32_t delta)
{
  const uint32_t saved = g_UiState[1];
  g_UiState[1] = field;
  stock_ui_adjust(delta);
  g_UiState[1] = saved;
}

int ui_set_field(int field, int value)
{
  if (!ui_in_scope())
    return UI_NOT_SCOPE;

  for (unsigned i = 0; i < sizeof s_fields / sizeof s_fields[0]; i++)
  {
    if (s_fields[i].id != field)
      continue;

    if (value < s_fields[i].lo || value > s_fields[i].hi)
      return UI_RANGE;

    const int32_t now = SS_I32(s_fields[i].off);

    if (now == value)
      return UI_OK;

    switch (s_fields[i].how)
    {
      case ADJ_STEP:   adjust(field, value - now); break;
      case ADJ_NEGATE: adjust(field, now - value); break;
      case ADJ_TOGGLE: adjust(field, 1); break;
      default:
        for (int k = 0; k < 3 && SS_I32(s_fields[i].off) != value; k++)
          adjust(field, 1);
        break;
    }

    return UI_OK;
  }

  return UI_RANGE;
}

int ui_set_runstop(bool stop)
{
  if (!ui_in_scope())
    return UI_NOT_SCOPE;

  if (scope_get_run_stop() != stop)
  {
    // The stock hold-key path at 0x08008074, without the beep and the repeat latch.
    scope_set_run_stop(stop);
    stock_refresh_runstop(0);

    if (!stop)
      stock_widget_show(g_UiState[0x2c / 4], 1);

    if (SS_I32(SS_TRIGMODE) == 2)
    {
      stock_capture_start();
      stock_single_wait();
    }
  }

  return UI_OK;
}

/*
 * A virtual key press. The stock scanner writes the mailbox only when a person presses or holds a button; the stock
 * key consumer, which our hook calls next, handles our entry exactly like a button.
 */
static bool s_injected;

bool ui_take_injected(void)
{
  const bool was = s_injected;
  s_injected = false;
  return was;
}

int ui_press(int button)
{
  // Back, Select, Up, Down, Plus, Minus, SelectHold
  static const uint8_t mask[] = { 1, 2, 4, 0x10, 0x20, 8, 2 };

  if (button < 0 || button >= (int)sizeof mask)
    return UI_RANGE;

  int result = UI_OK;
  uint32_t pm = irq_save();

  if (SS_U8(SS_KEY_TYPE) != 0)
  {
    result = UI_BUSY;
  }
  else
  {
    SS_U8(SS_KEY_CODE) = mask[button];
    SS_U8(SS_KEY_TYPE) = button == 6 ? 0xFE : 1;
    s_injected = true;
  }

  irq_restore(pm);
  return result;
}

// ---------------------------------------------------------------- the calibration of the component tester

static const uint8_t s_stray_off[TESTER_PAIRS] = { 0x54, 0x58, 0x5c, 0x60, 0x64, 0x68 };
#define SCALE_OFF 0x78

void tester_write(const uint32_t stray[TESTER_PAIRS], uint32_t scale, bool save)
{
  uint32_t pm = irq_save();

  for (int i = 0; i < TESTER_PAIRS; i++)
    SS_U32(s_stray_off[i]) = stray[i];
  SS_U32(SCALE_OFF) = scale;

  irq_restore(pm);

  if (save)
    stock_cfg_save();
}

void tester_read(uint32_t stray[TESTER_PAIRS], uint32_t *scale)
{
  for (int i = 0; i < TESTER_PAIRS; i++)
    stray[i] = SS_U32(s_stray_off[i]);
  *scale = SS_U32(SCALE_OFF);
}
