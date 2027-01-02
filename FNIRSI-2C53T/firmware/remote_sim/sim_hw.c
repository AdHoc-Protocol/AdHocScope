/*
 * The virtual instrument: what the hardware and the screen are under the firmware's protocol code.
 *
 * The scope state, the calibration and time base tables, the generator, the theme and the softkey bars are the
 * firmware's own files. Here are the FPGA ( a signal is made up: the generator's output on CH1 while it is on,
 * else a 1 kHz sine, and a 500 Hz square on CH2 ), the multimeter, the keys and the external flash.
 *
 * Two environment variables for the zero calibration: SIM_ZERO="46,103" - the codes 0 V sits at on CH1 and CH2, as
 * on a real unit ( 128,128 without it ); SIM_SHORT=1 - both probes are shorted, no signal comes in. The external
 * flash of the zero is memory: nothing is kept past the end of the program.
 */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "FreeRTOS.h"
#include "task.h"

#include "battery.h"
#include "button_scan.h"
#include "continuity_buzzer.h"
#include "dac_output.h"
#include "flash_regions.h"
#include "fpga.h"
#include "fw_loader.h"
#include "input_handler.h"
#include "meter_autoselect.h"
#include "meter_data.h"
#include "remote_device.h"
#include "scope_cal.h"
#include "scope_state.h"
#include "scope_timebase.h"
#include "scope_trigger.h"
#include "scope_zero.h"
#include "settings_store.h"
#include "signal_gen.h"
#include "trig_pos.h"
#include "ui.h"

#include "sim.h"

/* ---------------------------------------------------------------- the globals of main.c */

volatile device_mode_t current_mode = MODE_OSCILLOSCOPE;
volatile startup_mode_t startup_mode = STARTUP_SCOPE;
volatile uint8_t active_channel;
volatile uint8_t meter_submode;
volatile uint8_t meter_layout;
volatile bool meter_hold_enabled;
volatile bool meter_rel_enabled;
volatile float meter_rel_reference;
volatile bool math_enabled;
volatile uint8_t math_op;
volatile bool persist_enabled;
volatile scope_view_t scope_view = SCOPE_VIEW_TIME;

TickType_t xTaskGetTickCount(void) { return sim_millis(); }

bool ui_request_redraw_all(void) { return true; }

/* ---------------------------------------------------------------- the FPGA */

static uint8_t ch_buf[2][FPGA_ADC_BUF_SIZE];
static uint32_t generation;
static int32_t trig_q4 = 128 * 16;
static uint8_t rate_code, acquire;

static double input_volts(int ch, double t)
{
    if (ch == 1) return fmod(t * 500.0, 1.0) < 0.5 ? 0.5 : -0.5;
    const siggen_config_t *g = siggen_get_config();
    if (!g->output_enabled) return sin(t * 6283.185307179586);
    double phase = fmod(t * g->frequency_hz, 1.0), v;
    switch (g->waveform) {
    case SIGGEN_SQUARE: v = phase * 100.0 < g->duty_cycle_pct ? 1.0 : -1.0; break;
    case SIGGEN_TRIANGLE: v = phase < 0.5 ? 4.0 * phase - 1.0 : 3.0 - 4.0 * phase; break;
    case SIGGEN_SAWTOOTH: v = 2.0 * phase - 1.0; break;
    case SIGGEN_CUSTOM: v = siggen_custom()[(int)(phase * 256.0) & 255] / 127.5 - 1.0; break;
    default: v = sin(phase * 6.283185307179586); break;
    }
    return v * g->amplitude_vpp / 2.0 + g->offset_v;
}

/* The logic signals, 0 / 3.3 V: with one channel used as a logic line, a UART at 9600 Bd 8N1 on it; with both, an I2C
 * write at 100 kHz on CH1 ( SCL ) and CH2 ( SDA ). */
#define UART_PERIOD 0.02   /* seconds between two lines of text */
#define I2C_PERIOD  0.001  /* seconds between two transfers */

/* The place of t within its period, also for the samples before time 0. */
static double within(double t, double period) { return t - floor(t / period) * period; }

static double uart_volts(double t)
{
    static const char text[] = "AdHoc 2C53T\r\n";
    const double bit = within(t, UART_PERIOD) * 9600.0;
    const int n = (int)bit / 10, k = (int)bit % 10;
    if (n >= (int)sizeof(text) - 1) return 3.3;
    return k == 0 ? 0.0 : k == 9 ? 3.3 : (text[n] >> (k - 1)) & 1 ? 3.3 : 0.0;
}

static double i2c_volts(int sda, double t)
{
    static const uint8_t bytes[] = { 0x48 << 1, 0x01, 0xA5 };     /* address 0x48 write, register 1, value 0xA5 */
    const double us = within(t, I2C_PERIOD) * 1e6;
    if (us < 5.0) return sda ? 0.0 : 3.3;                         /* start: SDA falls while SCL is high */
    const int clock = (int)((us - 5.0) / 10.0);
    const double in = us - 5.0 - 10.0 * clock;                    /* low for half a clock, then high */
    if (clock < 27) {
        if (!sda) return in < 5.0 ? 0.0 : 3.3;
        const int bit = clock % 9;                                /* the ninth is the acknowledge */
        return bit == 8 || !((bytes[clock / 9] >> (7 - bit)) & 1) ? 0.0 : 3.3;
    }
    if (clock == 27) return sda ? (in < 7.0 ? 0.0 : 3.3) : (in < 5.0 ? 0.0 : 3.3);   /* stop */
    return 3.3;
}

uint32_t sim_capture_ms = 30u;

static double zero_code[2] = { 128.0, 128.0 };   /* SIM_ZERO */
static bool shorted;                             /* SIM_SHORT */

/* ---------------------------------------------------------------- the external flash: NOR in memory */

static uint8_t nor[FLASH_REGION_SECTOR_SIZE * 16];      /* the user-calibration region */

static uint8_t *nor_at(uint32_t addr, uint32_t len)
{
    const flash_region_t *r = flash_region_get(FLASH_REGION_USER_CAL);
    return addr >= r->start && addr - r->start + len <= sizeof nor ? nor + (addr - r->start) : NULL;
}

static int nor_read(void *ctx, uint32_t addr, void *buf, uint32_t len)
{
    const uint8_t *p = nor_at(addr, len);
    (void)ctx;
    if (!p) return -1;
    memcpy(buf, p, len);
    return 0;
}

static int nor_erase_sector(void *ctx, uint32_t addr)
{
    uint8_t *p = nor_at(addr, FLASH_REGION_SECTOR_SIZE);
    (void)ctx;
    if (!p) return -1;
    memset(p, 0xFF, FLASH_REGION_SECTOR_SIZE);
    return 0;
}

static int nor_program(void *ctx, uint32_t addr, const void *data, uint32_t len)
{
    uint8_t *p = nor_at(addr, len);
    (void)ctx;
    if (!p) return -1;
    for (uint32_t i = 0; i < len; i++) p[i] &= ((const uint8_t *)data)[i];
    return 0;
}

void sim_init(void)
{
    static const flash_region_backend_t backend = { nor_read, nor_erase_sector, nor_program, NULL };
    const char *z = getenv("SIM_ZERO"), *s = getenv("SIM_SHORT");
    if (z) (void)sscanf(z, "%lf,%lf", &zero_code[0], &zero_code[1]);
    shorted = s && *s && *s != '0';
    memset(nor, 0xFF, sizeof nor);
    (void)flash_regions_init(&backend);
    scope_zero_load();
}

/* The offset references at their boot values ( drivers/fpga.c ). */
uint16_t scope_trigger_dac_last(void) { return 2048; }
uint16_t scope_trigger_ch2_last(void) { return 2544; }
void scope_xy_note_view(bool xy) { (void)xy; }

static acq_stamp_t stamp;             /* of the capture in the buffers, as the FPGA driver keeps it */
const acq_stamp_t *fpga_acq_stamp(void) { return &stamp; }

void fpga_acq_hurry_set(bool on) { (void)on; }

/* A capture every sim_capture_ms while the acquisition runs, the trigger point at sample 512. */
void sim_acquire(void)
{
    static uint32_t last_ms;
    scope_state_t *ss = scope_state_get();
    if (current_mode != MODE_OSCILLOSCOPE || !ss->running) { last_ms = 0; return; }
    const uint32_t now = sim_millis();
    if (now - last_ms < sim_capture_ms) return;
    /* The instrument captures at its own pace whether the link has taken the last one or not. */
    const uint32_t captures = last_ms && sim_capture_ms ? (now - last_ms) / sim_capture_ms : 1u;
    const uint32_t since = last_ms ? last_ms : now;
    last_ms = now;

    double rate = scope_timebase_sample_rate(rate_code);
    if (rate <= 0.0) rate = 1e6;
    int source = ss->trigger.source == TRIG_SRC_CH2;
    double period = source ? 1.0 / 500.0 : 1.0 / (siggen_get_config()->output_enabled ? siggen_get_config()->frequency_hz : 1000.0);
    bool logic[2];
    for (int c = 0; c < 2; c++) { rd_vertical_t v; rd_vertical((uint8_t)c, &v); logic[c] = v.input != 0; }
    const bool bus = logic[0] && logic[1];                     /* both: I2C; one: a UART on it */
    if (logic[source]) period = bus ? I2C_PERIOD : UART_PERIOD;
    double shift = period * 10.0 - 512.0 / rate;               /* a rising edge at sample 512 */

    for (int c = 0; c < 2; c++) {
        const channel_state_t *ch = c ? &ss->ch2 : &ss->ch1;
        double vpc = scope_cal_mv_per_count((uint8_t)(c + 1), ch->vdiv_idx) / 1000.0;
        if (vpc <= 0.0) vpc = 0.01;
        for (int i = 0; i < FPGA_ADC_BUF_SIZE; i++) {
            const double t = shift + i / rate;
            const double volts = shorted ? 0.0 : !logic[c] ? input_volts(c, t) : bus ? i2c_volts(c, t) : uart_volts(t);
            double code = zero_code[c] + volts / vpc + (double)(rand() % 3 - 1) * 0.4;
            ch_buf[c][i] = code < 0 ? 0 : code > 255 ? 255 : (uint8_t)(code + 0.5);
        }
    }
    acq_stamp_take(&stamp, ss, rate_code, trig_q4, since);
    stamp.triggered = fpga_acq_trig_index(ch_buf[source], ss->trigger.edge == TRIG_RISING, &stamp.trigger_index);
    generation += 2u * captures;
}

bool fpga_data_ready(void) { return generation != 0u; }
const volatile uint8_t *fpga_get_ch1_buf(void) { return ch_buf[0]; }
const volatile uint8_t *fpga_get_ch2_buf(void) { return ch_buf[1]; }
uint32_t fpga_acq_frame_generation(void) { return generation; }
const volatile int8_t *fpga_acq_frac(const volatile uint8_t *p) { (void)p; return NULL; }
bool fpga_acq_record_peak(void) { return acquire == FPGA_ACQ_PEAK; }
bool fpga_acq_pos_supported(void) { return false; }
bool fpga_acq_mode_set(fpga_acquire_t m) { return m == FPGA_ACQ_PLAIN; }      /* as with the stock FPGA design */
fpga_acquire_t fpga_acq_mode_requested(void) { return (fpga_acquire_t)acquire; }
uint8_t fpga_acq_rate_idx_get(void) { return rate_code; }
int32_t fpga_acq_trig_q4_get(void) { return trig_q4; }
bool fpga_acq_trig_index(const volatile uint8_t *rec, bool rising, int32_t *idx)
{
    int level = trig_q4 / 16;
    for (int d = 0; d < 500; d++)
        for (int i = 512 - d; i <= 512 + d; i += d ? 2 * d : 1)
            if (rising ? rec[i - 1] < level && rec[i] >= level : rec[i - 1] >= level && rec[i] < level) {
                *idx = i;
                return true;
            }
    return false;
}
bool fpga_apply_timebase(uint8_t code) { rate_code = code; acq_stamp_changed(sim_millis()); return code < TIMEBASE_COUNT; }
bool fpga_apply_vdiv(uint8_t ch, uint8_t idx)
{
    if (ch < 1 || ch > 2 || idx >= VDIV_COUNT) return false;
    acq_stamp_changed(sim_millis());
    return true;
}
bool fpga_apply_coupling(uint8_t ch, uint8_t coupling)
{
    if (ch >= 2 || coupling >= COUPLING_GND) return false;
    acq_stamp_changed(sim_millis());
    return true;
}
bool fpga_apply_trigger_q4(int32_t q4) { trig_q4 = q4; return true; }
void fpga_apply_channel_routing(void) { acq_stamp_changed(sim_millis()); }
void fpga_acq_single_rearm(void) { puts("single: armed"); }

int32_t scope_trig_x(void) { return scope_state_get()->trig_x; }
void scope_trig_x_set(int32_t tx) { scope_state_get()->trig_x = trig_pos_clamp(tx, false); }

/* ---------------------------------------------------------------- keys and modes ( input_handler.c ) */

bool input_inject_button(button_id_t b)
{
    if (b == BTN_NONE) return true;                            /* only wakes the input task */
    printf("key %d\n", (int)b);
    if (b == BTN_MENU) input_set_mode((device_mode_t)((current_mode + 1) % MODE_COUNT));
    return true;
}
bool button_scan_inject(uint8_t id) { return input_inject_button((button_id_t)(id & ~BTN_CLIENT)); }
void input_set_mode(device_mode_t mode) { current_mode = mode; }
bool input_trigger_source_set(uint8_t src)
{
    scope_state_get()->trigger.source = src ? TRIG_SRC_CH2 : TRIG_SRC_CH1;
    return true;
}
void input_trigger_source_follow(void)
{
    scope_state_t *ss = scope_state_get();
    if (ss->trigger.source == TRIG_SRC_CH2 && !ss->ch2.enabled && ss->ch1.enabled) ss->trigger.source = TRIG_SRC_CH1;
    else if (ss->trigger.source == TRIG_SRC_CH1 && !ss->ch1.enabled && ss->ch2.enabled) ss->trigger.source = TRIG_SRC_CH2;
}
void input_set_persistence(bool on) { persist_enabled = on; }
void input_set_scope_view(scope_view_t view) { scope_view = view; }
void input_power_off(void) { puts("power off"); exit(0); }

void continuity_buzzer_force_ms(uint32_t duration_ms) { printf("beep %u ms\n", (unsigned)duration_ms); }

/* ---------------------------------------------------------------- the multimeter ( meter_data.c, meter_ui.c ) */

static uint8_t auto_passes;

bool meter_data_snapshot(meter_reading_t *out)
{
    static const char *const units[] = { "V", "V", "mA", "A", "mA", "A", "kOhm", "Ohm", "V", "nF", "C" };
    static const float values[] = { 13.82f, 230.4f, -47.83f, 2.156f, 35.12f, 1.832f, 4.7f, 0.3f, 0.623f, 103.4f, 24.8f };
    uint8_t m = meter_submode < METER_SUBMODE_COUNT ? meter_submode : 0;
    memset(out, 0, sizeof *out);
    out->update_count = sim_millis() / 200u + 1u;
    out->value = values[m] + (float)(out->update_count % 5u) * 0.001f;
    out->negative = out->value < 0;
    snprintf(out->display_str, sizeof out->display_str, "%.3f", out->value);
    out->unit_suffix = units[m];
    out->result_class = m == 7 ? METER_RESULT_CONTINUITY : METER_RESULT_NORMAL;
    out->is_ac = m == 1 || m == 4 || m == 5;
    out->is_auto_range = true;
    out->submode = m;
    out->valid = true;
    return true;
}
void meter_function_set(uint8_t submode) { meter_submode = submode; meter_hold_enabled = meter_rel_enabled = false; }
void meter_hold_toggle_now(void) { meter_hold_enabled = !meter_hold_enabled; }
void meter_toggle_relative(void)
{
    meter_reading_t r;
    meter_rel_enabled = !meter_rel_enabled;
    meter_rel_reference = 0;
    if (meter_rel_enabled && meter_data_snapshot(&r)) meter_rel_reference = r.value;
}
bool meter_autoselect_start(uint32_t settle_ms) { (void)settle_ms; auto_passes = 20; return true; }
void meter_autoselect_cancel(void) { auto_passes = 0; }
void meter_autoselect_get_status(meter_autoselect_status_t *out)
{
    memset(out, 0, sizeof *out);
    out->state = METER_AUTOSELECT_DONE;
    if (auto_passes && --auto_passes) out->state = METER_AUTOSELECT_RUNNING;
}

/* ---------------------------------------------------------------- battery, settings, firmware cache */

uint16_t battery_read_mv(void) { return 3900; }
uint8_t battery_percent(void) { return 72; }
uint8_t battery_is_charging(void) { return 1; }
uint8_t battery_is_critical(void) { return 0; }

void lcd_set_brightness(uint8_t percent) { printf("backlight %u %%\n", percent); fflush(stdout); }
/* of util/config.c, which is about the flash: the settings of a new instrument */
void config_init_defaults(device_config_t *cfg)
{
    memset(cfg, 0, sizeof *cfg);
    cfg->scope_ch1_vdiv = 3;
    cfg->scope_ch2_vdiv = 5;
    cfg->scope_timebase = 10;
    cfg->siggen_frequency = 1000.0f;
    cfg->siggen_amplitude = 3.3f;
    cfg->auto_shutdown_mins = 30;
}

static settings_store_status_t store;
void settings_store_note_change(uint32_t now_ms) { (void)now_ms; }
bool settings_store_service(uint32_t now_ms) { (void)now_ms; return false; }
bool settings_store_flush(uint32_t now_ms) { (void)now_ms; puts("settings stored"); store.writes++; return true; }
const settings_store_status_t *settings_store_get_status(void) { return &store; }

static struct { fw_loader_state_t state; fw_loader_error_t error; uint32_t size, got, crc, sum; uint8_t slot; } fw;
static struct { uint32_t size, crc; } slots[2];

static uint32_t crc32_more(uint32_t crc, const uint8_t *p, uint32_t n)
{
    crc = ~crc;
    while (n--) {
        crc ^= *p++;
        for (int k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320u & (0u - (crc & 1u)));
    }
    return ~crc;
}

bool fw_loader_begin(uint32_t size, uint32_t crc32, uint8_t slot)
{
    memset(&fw, 0, sizeof fw);
    if (size < 8u || size > FW_LOADER_IMAGE_MAX || slot > 1u) {
        fw.state = FW_LOADER_ERROR;
        fw.error = FW_LOADER_ERR_SIZE;
        return false;
    }
    fw.state = FW_LOADER_RECEIVING;
    fw.size = size;
    fw.crc = crc32;
    fw.slot = slot;
    return true;
}
void fw_loader_feed(const uint8_t *data, uint16_t len)
{
    if (fw.state != FW_LOADER_RECEIVING) return;
    uint32_t n = len < fw.size - fw.got ? len : fw.size - fw.got;
    fw.sum = crc32_more(fw.sum, data, n);
    fw.got += n;
    if (fw.got < fw.size) return;
    if (fw.sum != fw.crc) {
        fw.state = FW_LOADER_ERROR;
        fw.error = FW_LOADER_ERR_CRC;
        return;
    }
    fw.state = FW_LOADER_STAGED;
    slots[fw.slot].size = fw.size;
    slots[fw.slot].crc = fw.crc;
    printf("firmware image: %u bytes in slot %c\n", (unsigned)fw.size, 'A' + fw.slot);
}
bool fw_loader_active(void) { return fw.state == FW_LOADER_RECEIVING; }
void fw_loader_abort(void) { fw.state = FW_LOADER_IDLE; }
fw_loader_state_t fw_loader_state(void) { return fw.state; }
fw_loader_error_t fw_loader_error(void) { return fw.error; }
uint32_t fw_loader_slot_size(uint8_t slot) { return slot < 2 ? slots[slot].size : 0; }
uint32_t fw_loader_slot_crc(uint8_t slot) { return slot < 2 ? slots[slot].crc : 0; }
bool fw_loader_install_slot(uint8_t slot)
{
    if (slot > 1 || !slots[slot].size) {
        fw.error = FW_LOADER_ERR_NO_IMAGE;
        return false;
    }
    printf("installing slot %c, restarting\n", 'A' + slot);
    exit(0);
}
