// The instrument of the virtual 2C23T: the firmware's own ui.c, meter decoder and drawing, the hardware replaced.
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define __asm__
#define volatile(...)
// There are no port registers: what is written to a pin is dropped ( HW4.0 gates the meter by one on every change of screen ).
#include "../../src/hw.h"
#define gpio_set(base, mask) ((void)(base), (void)(mask))
#define gpio_clear(base, mask) ((void)(base), (void)(mask))
#define dmm_current_mode dmm_wire_mode
#include "../../src/dmm.c"
#undef dmm_current_mode
#undef volatile
#undef __asm__
#include "../../src/ui.c"
#include "../../src/font.c"
// There is no panel: what is drawn stays in the frame buffer, the transfers to the LCD are left out.
#define lcd_flush_pending lcd_flush_pending_hardware_unused
#define lcd_region lcd_region_hardware_unused
#define lcd_service_pending_rows lcd_service_pending_rows_hardware_unused
#define lcd_defer_panel lcd_defer_panel_hardware_unused
#include "../host_display.h"
#undef lcd_flush_pending
#undef lcd_region
#undef lcd_service_pending_rows
#undef lcd_defer_panel
void lcd_flush_pending(void) {}
void lcd_service_pending_rows(void) {}
void lcd_defer_panel(uint8_t defer) { (void)defer; }
void lcd_region(uint16_t x0, uint16_t y0, uint16_t x1, uint16_t y1, lcd_render_fn_t draw, void *ctx) {
    (void)x0; (void)y0; (void)x1; (void)y1;
    lcd_render(draw, ctx);
}
#include "../../src/gfx.c"
#include "../../src/ui_fonts.c"
#include "../../src/fft.c"

// ---------------------------------------------------------------- the hardware, replaced

#include "vdev.h"

static uint8_t vdev_batt = 87;
uint8_t battery_percent(void) { return vdev_batt; }
uint16_t battery_millivolts(void) { return 3950; }
uint16_t battery_reference_millivolts(void) { return 3930; }
uint8_t battery_is_charging(void) { return 1; }
void battery_update(void) {}
void battery_update_charging_status(void) {}
uint8_t usb_cdc_is_configured(void) { return 1; }

void delay_ms(uint32_t ms) { (void)ms; }
void gpio_config_mask(uint32_t base, uint16_t mask, uint8_t cfg) { (void)base; (void)mask; (void)cfg; }
uint32_t input_read_keys(void) { return 0; }
uint32_t load_counter_read(void) { return board_millis() * 1000u; }
uint32_t load_counter_elapsed(uint32_t start, uint32_t end) { return end - start; }
uint32_t board_wall_cycles(void) { return board_millis() * 240000u; }
#if HW_TARGET_HW40
uint32_t scope_hw4_wait_ms(uint8_t ms) { return ms * 240000u; } // the pause between captures, as cycles: not waited for
#endif
void board_backlight_set_level(uint8_t percent) { printf("device: backlight %u %%\n", percent); }
void board_buzzer_set_volume(uint8_t percent) { (void)percent; }
void board_reboot(void) { printf("device: reboot\n"); exit(3); }

void siggen_configure(uint8_t enabled, uint8_t wave, uint32_t freq_hz, uint8_t duty_percent, uint8_t amplitude_tenths_v) {
    printf("device: generator %s wave %u, %u Hz, duty %u %%, %u.%u V\n", enabled ? "on" : "off", wave,
           (unsigned)freq_hz, duty_percent, amplitude_tenths_v / 10u, amplitude_tenths_v % 10u);
}
void siggen_set_frequency(uint32_t freq_hz) { (void)freq_hz; }
void siggen_set_arb_waveform(const uint8_t *samples, uint16_t count) {
    if (samples) printf("device: arbitrary waveform of %u points, %u .. %u\n", count, samples[0], samples[count - 1]);
}
void siggen_shutdown(void) {}

uint8_t arb_scan_files(void) { return 0; }
uint8_t arb_file_count(void) { return 0; }
const char *arb_file_name(uint8_t index) { (void)index; return ""; }
uint16_t arb_file_sample_count(uint8_t index) { (void)index; return 0; }
uint8_t arb_load_file(uint8_t index, uint8_t *buffer, uint16_t max) { (void)index; (void)buffer; (void)max; return 0; }

// The updater: an image a client sends is judged as the staging judges it, installing it ends the program as a restart
// ends the session.
#include "../../src/crc32.h"
static uint32_t vdev_le32(const uint8_t *p) { return p[0] | (uint32_t)p[1] << 8 | (uint32_t)p[2] << 16 | (uint32_t)p[3] << 24; }
static fw_update_status_t vdev_update;
static uint8_t vdev_image[0x79000], vdev_checked;
static uint32_t vdev_image_bytes;
void fw_update_status(fw_update_status_t *status) { *status = vdev_update; }
static void vdev_update_error(uint8_t error) {
    vdev_update.state = FW_UPDATE_STATE_ERROR;
    vdev_update.error = error;
    ++vdev_update.sequence;
}
drive_result_t usb_msc_update_begin(uint32_t size) {
    memset(&vdev_update, 0, sizeof(vdev_update));
    vdev_checked = 0;
    vdev_image_bytes = 0;
    if (size < 8192u || size > (HW_TARGET_HW40 ? 0x79000u : 0x38000u)) {
        vdev_update_error(FW_UPDATE_ERR_RANGE);
        return DRIVE_ERROR;
    }
    vdev_update.state = FW_UPDATE_STATE_STAGING;
    vdev_update.expected_size = size;
    ++vdev_update.sequence;
    return DRIVE_OK;
}
void usb_msc_update_write(const uint8_t *data, uint32_t len) {
    if (vdev_update.state != FW_UPDATE_STATE_STAGING || len > vdev_update.expected_size - vdev_image_bytes) return;
    memcpy(vdev_image + vdev_image_bytes, data, len);
    vdev_image_bytes += len;
    vdev_update.bytes = vdev_image_bytes;
    if (vdev_image_bytes < 8u) return;
    uint32_t base = HW_TARGET_HW40 ? 0x08007000u : 0x08008000u;
    uint32_t stack = vdev_le32(vdev_image), reset = vdev_le32(vdev_image + 4);
    if (stack < 0x20000000u || stack > 0x20038000u || !(reset & 1u) || reset < base || reset >= base + 0x1000u)
        vdev_update_error(FW_UPDATE_ERR_VECTOR);
    else if (vdev_image_bytes == vdev_update.expected_size)
        vdev_update.state = FW_UPDATE_STATE_READY;
}
uint8_t usb_msc_update_end(uint32_t crc32) {
    vdev_checked = vdev_update.state == FW_UPDATE_STATE_READY && crc32_ieee(vdev_image, vdev_image_bytes) == crc32;
    if (!vdev_checked && vdev_update.state != FW_UPDATE_STATE_ERROR) vdev_update_error(FW_UPDATE_ERR_ORDER);
    return vdev_checked;
}
void usb_msc_update_abort(void) {
    if (vdev_update.state == FW_UPDATE_STATE_STAGING) memset(&vdev_update, 0, sizeof(vdev_update));
}
void usb_msc_update_apply(void) {
    if (!vdev_checked) return;
    printf("device: firmware of %u bytes installed, reboot\n", (unsigned)vdev_image_bytes);
    fflush(stdout);
    exit(3);
}

// The capture files of the drive, kept in memory.
enum { VDEV_CAPTURES = 160 };
static struct {
    uint16_t number;
    uint32_t size;
    uint8_t data[CAPTURE_MAX_BYTES];
} vdev_captures[VDEV_CAPTURES];
static unsigned vdev_capture_open;
static uint32_t vdev_captures_bytes(void) {
    uint32_t n = 0;
    for (unsigned i = 0; i < VDEV_CAPTURES; ++i)
        if (vdev_captures[i].number) n += (vdev_captures[i].size + 4095u) / 4096u * 4096u;
    return n;
}
static int vdev_find(uint16_t number) {
    for (unsigned i = 0; i < VDEV_CAPTURES; ++i)
        if (number && vdev_captures[i].number == number) return (int)i;
    return -1;
}
drive_result_t usb_msc_list_captures(capture_add_fn add, void *ctx) {
    for (unsigned i = 0; i < VDEV_CAPTURES; ++i)
        if (vdev_captures[i].number) add(vdev_captures[i].number, vdev_captures[i].size, ctx);
    return DRIVE_OK;
}
drive_result_t usb_msc_save_capture(capture_source_fn source, void *ctx, uint16_t *number) {
    uint16_t last = 0;
    int slot = -1;
    for (unsigned i = 0; i < VDEV_CAPTURES; ++i) {
        if (vdev_captures[i].number > last) last = vdev_captures[i].number;
        if (!vdev_captures[i].number && slot < 0) slot = (int)i;
    }
    if (slot < 0) return DRIVE_NO_SLOT;
    uint32_t size = 0, n;
    while (size < CAPTURE_MAX_BYTES && (n = source(ctx, vdev_captures[slot].data + size, CAPTURE_MAX_BYTES - size)) != 0)
        size += n;
    if (!size) return DRIVE_ERROR;
    vdev_captures[slot].size = size;
    vdev_captures[slot].number = *number = (uint16_t)(last + 1u);
    printf("device: capture %u saved, %u bytes\n", *number, (unsigned)size);
    return DRIVE_OK;
}
drive_result_t usb_msc_open_capture(uint16_t number, uint32_t *size) {
    int i = vdev_find(number);
    if (i < 0) return DRIVE_NO_FILE;
    vdev_capture_open = (unsigned)i;
    *size = vdev_captures[i].size;
    return DRIVE_OK;
}
drive_result_t usb_msc_read_capture(uint32_t offset, uint8_t *dst, uint32_t len) {
    if (offset + len > vdev_captures[vdev_capture_open].size) return DRIVE_ERROR;
    memcpy(dst, vdev_captures[vdev_capture_open].data + offset, len);
    return DRIVE_OK;
}
drive_result_t usb_msc_delete_capture(uint16_t number) {
    int i = vdev_find(number);
    if (i < 0) return DRIVE_NO_FILE;
    vdev_captures[i].number = 0;
    printf("device: capture %u deleted\n", number);
    return DRIVE_OK;
}
boot_export_result_t usb_msc_export_bootloader(const char *version, boot_export_progress_fn_t progress) {
    (void)version; (void)progress;
    return BOOT_EXPORT_STORAGE_ERROR;
}
uint8_t usb_msc_storage_free_kb(uint32_t *free_kb, uint32_t *total_kb) {
    *free_kb = 7373u - vdev_captures_bytes() / 1024u;
    *total_kb = 8192;
    return 1;
}
static uint8_t drive_shown;
uint8_t usb_msc_drive_shown(void) { return drive_shown; }
uint8_t usb_msc_drive_show(uint8_t on) {
    drive_shown = on;
    printf("device: drive %s\n", on ? "shown" : "hidden");
    return 1;
}
static unsigned vdev_shot_of_screen;
screenshot_save_t usb_msc_save_screenshot(void) {
    vdev_shot_of_screen = !remote_blank;
    printf("device: screenshot\n");
    return SCREENSHOT_SAVE_OK;
}

uint8_t vdev_busy(void) { return ui_remote_busy(); }
void vdev_press(void) { ui_handle_keys(KEY_OK); }
void vdev_screen(unsigned *off, unsigned *picture, unsigned *shot_of_screen) {
    const uint16_t *fb = lcd_framebuffer();
    uint32_t sum = 2166136261u; // FNV-1a
    for (uint32_t i = 0; i < (uint32_t)LCD_WIDTH * LCD_HEIGHT; ++i) sum = (sum ^ fb[i]) * 16777619u;
    *off = remote_blank;
    *picture = sum;
    *shot_of_screen = vdev_shot_of_screen;
}

// The scope front end: CH1 a sine, CH2 a square, both about the middle of the ADC.
static uint32_t vdev_phase;
static uint8_t vdev_mono; // 0 - both channels, else the only channel + 1
static uint8_t vdev_sine(uint32_t i) { return (uint8_t)(128.0 + 60.0 * __builtin_sin(i * 0.062831853)); }
static uint8_t vdev_square(uint32_t i) { return (uint8_t)((i / 70u) & 1u ? 150 : 106); }
#if LEGACY_RING_TRIGGER
// The FPGA ring trigger: while it is not forced, a record is complete only with the edge of the source in its middle,
// and the firmware looks for the edge there.
static struct { uint8_t source, level, falling, force; } vdev_ring = {0, 0, 0, 1};
static uint8_t vdev_ring_edge(uint8_t sine, uint32_t at) {
    uint8_t a = (sine ? vdev_sine(at - 1u) : vdev_square(at - 1u)) >= vdev_ring.level;
    uint8_t b = (sine ? vdev_sine(at) : vdev_square(at)) >= vdev_ring.level;
    return a != b && a == vdev_ring.falling;
}
#endif

uint8_t scope_hw_enabled(void) { return 1; }
uint8_t scope_hw_ready(void) { return 1; }
void scope_hw_configure_channels(scope_sampling_t plan, uint8_t ch1_vdiv, uint8_t ch2_vdiv, uint8_t ch1_dc, uint8_t ch2_dc,
                                 uint16_t ch1_dac, uint16_t ch2_dac, uint8_t timer_roll) {
    (void)ch1_vdiv; (void)ch2_vdiv; (void)ch1_dc; (void)ch2_dc; (void)ch1_dac; (void)ch2_dac; (void)timer_roll;
#if LEGACY_RING_TRIGGER
    vdev_mono = plan.mono;
#else
    (void)plan;
#endif
}
void scope_hw_set_offsets(uint16_t ch1_dac, uint16_t ch2_dac) { (void)ch1_dac; (void)ch2_dac; }
void scope_hw_arm(void) {}
uint8_t scope_hw_read_capture(uint8_t *dst, uint16_t len, uint8_t timebase) {
    (void)timebase;
    uint32_t start = vdev_phase;
#if LEGACY_RING_TRIGGER
    if (!vdev_ring.force) {
        uint32_t middle = vdev_mono ? len / 2u : len / 4u; // of the record of one channel
        uint8_t sine = vdev_mono ? vdev_mono == 1u : !vdev_ring.source;
        uint32_t wait = 0;
        while (!vdev_ring_edge(sine, start + wait + middle))
            if (++wait > 140u) return 0; // more than a period: the source never crosses the level
        start += wait;
    }
#endif
    for (uint32_t i = 0; i < len / 2u; ++i) {
        if (vdev_mono) {
            dst[i * 2u] = vdev_mono == 1u ? vdev_sine(i * 2u + start) : vdev_square(i * 2u + start);
            dst[i * 2u + 1u] = vdev_mono == 1u ? vdev_sine(i * 2u + 1u + start) : vdev_square(i * 2u + 1u + start);
        } else {
            dst[i * 2u] = vdev_sine(i + start);
            dst[i * 2u + 1u] = vdev_square(i + start);
        }
    }
    ++vdev_phase;
    return 1;
}
#if LEGACY_RING_TRIGGER
uint8_t scope_hw_prefetch(uint8_t *dst) { (void)dst; return 0; }
uint8_t scope_hw_ring_select(uint8_t ch, uint8_t level, uint8_t falling, uint8_t force, uint8_t peak, uint8_t mono) {
    (void)peak; (void)mono;
    // 1: another trigger than the capture at hand was armed with, so the firmware arms anew
    uint8_t changed = force != vdev_ring.force ||
                      (!force && (ch != vdev_ring.source || level != vdev_ring.level || falling != vdev_ring.falling));
    vdev_ring.source = ch;
    vdev_ring.level = level;
    vdev_ring.falling = falling;
    vdev_ring.force = force;
    return changed;
}
uint8_t scope_hw_ring_hold_unfinished(void) { return 0; }
#endif
void fpga_capture_discard(void) {}
static uint32_t vdev_roll_ms;
void scope_hw_slow_start(uint8_t timebase) { (void)timebase; vdev_roll_ms = board_millis(); }
void scope_hw_slow_stop(void) {}
uint8_t scope_hw_slow_take(scope_roll_point_t *point) {
    uint32_t interval = scope_roll_sample_ms(scope_safe_timebase());
    if (!interval || board_millis() - vdev_roll_ms < interval) return 0;
    vdev_roll_ms += interval;
    point->raw[0] = vdev_sine(vdev_phase * 3u);
    point->raw[1] = vdev_square(vdev_phase * 9u);
    ++vdev_phase;
    point->ranges = (uint8_t)((scope_channel_range_index(0) + 1u) | ((scope_channel_range_index(1) + 1u) << 4));
    return 1;
}
#if !HW_TARGET_HW40
uint8_t scope_hw_roll_active(void) { return 0; }
uint8_t scope_hw_roll_lcd_window(void) { return 1; }
#endif

// ---------------------------------------------------------------- the instrument's main loop

static uint32_t vdev_dmm_ms;

uint32_t heap_peak(void);
uint32_t dev_heap_peak(void) { return heap_peak(); }

void vdev_init(void) {
    host_display_begin_render();
    ui_init();
    host_display_begin_render();
}

// The meter chip sends a reading a few times a second: a voltage that moves a little.
static void vdev_meter(void) {
    static unsigned step;
    char digits[5];
    snprintf(digits, sizeof(digits), "%04u", 1230u + ++step % 10u);
    uint8_t segments[4], frame[9];
    for (unsigned i = 0; i < 4; ++i) {
        const char *p = strchr(dmm_segment_chars, digits[i]);
        segments[i] = dmm_segment_codes[p - dmm_segment_chars];
    }
    segments[2] |= 0x10; // decimal point: 12.30 .. 12.39
    frame[0] = 0x5A; frame[1] = 0xA5;
    frame[2] = segments[0] & 0xF0;
    frame[3] = (segments[1] & 0xF0) | (segments[0] & 0x0F);
    frame[4] = (segments[2] & 0xF0) | (segments[1] & 0x0F);
    frame[5] = (segments[3] & 0xF0) | (segments[2] & 0x0F);
    frame[6] = segments[3] & 0x0F;
    frame[7] = 0; frame[8] = 2; // volts
    parse_frame(frame);
    dmm_stats_update();
    ui_dmm_measurement_updated(1);
}

void vdev_tick(uint32_t elapsed_ms) {
    ui_tick(elapsed_ms);
    uint16_t beep = ui_take_remote_beep(); // what main.c does on the instrument
    if (beep) printf("device: beep %u ms\n", beep);
    if (ui_take_remote_power_off()) {
        printf("device: power off\n");
        exit(3);
    }
    vdev_dmm_ms += elapsed_ms;
    if (vdev_dmm_ms >= 250u) {
        vdev_dmm_ms = 0;
        if (ui.mode == UI_MODE_DMM && ui.overlay == UI_OVERLAY_NONE) vdev_meter();
    }
}
