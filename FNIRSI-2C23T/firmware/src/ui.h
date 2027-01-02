#pragma once

#include <stdint.h>

#include "dmm.h"

void ui_init(void);
void ui_handle_keys(uint32_t events);
#if UI_REMOTE
uint8_t ui_remote_busy(void); // a client takes captures with the screen off: the main loop does not rest
uint16_t ui_take_remote_beep(void);      // milliseconds of a beep a client asked for, 0: none
uint8_t ui_take_remote_power_off(void);  // a client switches the instrument off
#endif
void ui_tick(uint32_t elapsed_ms);
#if LEGACY_RING_TRIGGER && SCOPE_HW_CAPTURE
uint8_t ui_scope_idle(void);
#endif
void ui_set_load_sample(uint32_t active_ticks, uint32_t idle_ticks);
void ui_dmm_measurement_updated(uint8_t changed);
void ui_note_runtime_settings(void);
uint8_t ui_consume_beep_preview(void);
uint8_t ui_auto_sleep_due(void);
uint8_t ui_diode_beep_enabled(void);
uint8_t ui_live_beep_enabled(void);
void ui_set_live_wire_detected(uint8_t detected);
void ui_set_dmm_mode(uint8_t mode);
void ui_set_main_mode(uint8_t mode);
void ui_scope_set_running(uint8_t run);
void ui_scope_trigger_auto(void);
