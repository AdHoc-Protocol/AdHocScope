// What a client of the USB port does to the screens, one setting at a time, for the tests of the screens. Include
// after ui.c. The firmware itself does it in ui_remote.inc, from the packs of the AdHoc protocol.
#pragma once

static void ui_gen_refresh(void) {
    if (ui.mode == UI_MODE_GEN) {
        ui.running = gen_running;
        ui_render_mode_content();
    }
}
static void ui_gen_apply(void) { gen_apply(); ui_gen_refresh(); }

static inline void ui_gen_set_wave(uint8_t wave) {
    if (wave < SIGGEN_WAVE_COUNT) { ui.gen_wave = wave; ui_gen_apply(); }
}
static inline void ui_gen_set_frequency(uint32_t hz) { ui.gen_freq_hz = hz; ui_gen_apply(); }
static inline void ui_gen_set_amplitude(uint8_t tenths_v) { ui.gen_amp_tenths_v = tenths_v; ui_gen_apply(); }
static inline void ui_gen_set_duty(uint8_t duty_percent) { ui.gen_duty_percent = duty_percent; ui_gen_apply(); }
static inline void ui_gen_set_output(uint8_t run) {
    gen_user_enabled = run ? 1u : 0u;
    gen_running = gen_user_enabled && ui.mode != UI_MODE_DMM;
    ui_gen_apply();
}
static inline uint8_t ui_gen_is_running(void) { return gen_running; }
static inline uint32_t ui_gen_frequency(void) { return ui.gen_freq_hz; }
static inline uint8_t ui_gen_wave(void) { return ui.gen_wave; }
static inline uint8_t ui_gen_amplitude(void) { return ui.gen_amp_tenths_v; }
static inline uint8_t ui_gen_duty(void) { return ui.gen_duty_percent; }

static inline void ui_scope_step_timebase(int8_t dir) {
    if (ui.mode == UI_MODE_SCOPE && !scope_auto_zero_active) {
        scope_step_timebase(dir);
        ui_render_mode_content();
    }
}
static inline void ui_scope_step_vdiv(uint8_t ch, int8_t dir) {
    if (ui.mode == UI_MODE_SCOPE && !scope_auto_zero_active && ch < 2u) {
        uint8_t range = scope_vdiv_ch[ch];
        cycle_u8(&range, SCOPE_VDIV_COUNT, dir);
        scope_set_channel_vdiv(ch, range);
        ui_render_mode_content();
    }
}
