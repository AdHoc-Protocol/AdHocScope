// The settings of the virtual instrument: the firmware's defaults, kept in memory only.
#define settings_load flash_settings_load
#define settings_note flash_settings_note
#define settings_flush flash_settings_flush
#define settings_factory_reset flash_settings_factory_reset
#define __asm__
#define volatile(...)
#include "../../src/settings.c"
#undef volatile
#undef __asm__
#undef settings_load
#undef settings_note
#undef settings_flush
#undef settings_factory_reset

uint8_t settings_load(settings_state_t *settings) {
    settings_defaults(settings, SETTINGS_BIAS_DEFAULT);
    return 1;
}
void settings_note(const settings_state_t *settings) { (void)settings; }
void settings_flush(void) {}
void settings_factory_reset(void) {}
