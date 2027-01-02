// The instrument as the AdHoc session sees it: implemented by ui_remote.inc, inside ui.c.
#pragma once
#include <stdbool.h>
#include <stdint.h>
#include "gen/FNIRSI2C23TLink/Actor0.h"

// The settings groups as they are now.
gen·__·FNIRSI2C23T_Horizontal ui_remote_horizontal(void);
gen·__·FNIRSI2C23T_Vertical ui_remote_vertical(uint8_t channel);
gen·__·FNIRSI2C23T_Trigger ui_remote_trigger(void);
void ui_remote_generator(gen·__·FNIRSI2C23T_Generator *out);
gen·__·FNIRSI2C23T_Meter ui_remote_meter(void);
gen·__·FNIRSI2C23T_Panel ui_remote_panel(void);

// Reports.
void ui_remote_info(gen·__·FNIRSI2C23T_Info *out);
gen·__·FNIRSI2C23T_Health ui_remote_health(void);
gen·__·FNIRSI2C23T_UpdateStatus ui_remote_update(void);

// Data. `seen` is what the client already has; false: nothing new.
bool ui_remote_frame(gen·__·FNIRSI2C23T_Frame *out, uint32_t *seen);
bool ui_remote_roll(gen·__·FNIRSI2C23T_Roll *out, uint32_t *seen);
uint32_t ui_remote_reading_count(void);
gen·__·FNIRSI2C23T_MeterReading ui_remote_reading(void);

// The session is over: the key that brought the screen back is forgotten.
void ui_remote_left(void);

// Commands. A result of 0 is done, else FNIRSI2C23T.Problem.Code + 1.
enum { REMOTE_WRONG_SCREEN = gen·__·FNIRSI2C23T_Problem_Code·WrongScreen + 1 };
void ui_remote_set_horizontal(gen·__·FNIRSI2C23T_Horizontal p);
void ui_remote_set_vertical(gen·__·FNIRSI2C23T_Vertical p);
uint8_t ui_remote_set_trigger(gen·__·FNIRSI2C23T_Trigger p);
void ui_remote_set_generator(const gen·__·FNIRSI2C23T_Generator *p);
uint8_t ui_remote_set_meter(gen·__·FNIRSI2C23T_Meter p);
void ui_remote_set_panel(gen·__·FNIRSI2C23T_Panel p);
void ui_remote_press_key(uint8_t key, bool held);
uint8_t ui_remote_auto_set(void);
void ui_remote_screenshot(void);
void ui_remote_beep(uint16_t ms);
void ui_remote_power_off(void);
void ui_remote_save_settings(void);
uint8_t ui_remote_auto_zero(void); // the end of it is told by remote_note_zero
