#include "packs.h"
#include "smooth.h"
#include "gen.h"
#include <string.h>
#include "measure.h"
#include "units.h"
#include "version.h"

static int limit(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

/* ---------------------------------------------------------------- the state as packs */

gen·__·DSO510_Horizontal pack_horizontal(const scope_state_t *s) {
    gen·__·DSO510_Horizontal p = gen·__·DSO510_Horizontal·from_u64(gen·__·DSO510_Horizontal·DEFAULT);
    gen·__·DSO510_Horizontal·set_time_div(&p, (gen·__·DSO510_TimeDiv)s->tdiv);
    gen·__·DSO510_Horizontal·set_trigger_position(&p, (uint16_t)s->trig_pos);
    return p;
}

gen·__·DSO510_Vertical pack_vertical(const scope_state_t *s) {
    gen·__·DSO510_Vertical p = gen·__·DSO510_Vertical·from_u64(gen·__·DSO510_Vertical·DEFAULT);
    gen·__·DSO510_Vertical·set_volts_div(&p, (gen·__·VoltsDiv)s->vdiv);
    gen·__·DSO510_Vertical·set_offset(&p, (int8_t)s->offset);
    gen·__·DSO510_Vertical·set_coupling(&p, (gen·__·CouplingAcDc)s->coupling_dc);
    gen·__·DSO510_Vertical·set_probe(&p, (gen·__·Probe)s->probe_x10);
    gen·__·DSO510_Vertical·set_smoothing(&p, (gen·__·DSO510_Smoothing)s->smoothing);
    return p;
}

gen·__·DSO510_Trigger pack_trigger(const scope_state_t *s) {
    gen·__·DSO510_Trigger p = gen·__·DSO510_Trigger·from_u64(gen·__·DSO510_Trigger·DEFAULT);
    gen·__·DSO510_Trigger·set_mode(&p, (gen·__·BasicTriggerMode)s->trig_mode);
    gen·__·DSO510_Trigger·set_edge(&p, (gen·__·Edge)s->edge);
    gen·__·DSO510_Trigger·set_level(&p, (uint8_t)s->trig_level);
    gen·__·DSO510_Trigger·set_running(&p, s->run != 0);
    return p;
}

void pack_generator(const gen_cfg_t *g, gen·__·DSO510_Generator *p) {
    gen·__·DSO510_Generator·init(p);
    gen·__·DSO510_Generator·set_on(p, g->on != 0);
    gen·__·DSO510_Generator·set_waveform(p, (gen·__·DSO510_Waveform)g->wave);
    p->frequency_hz = (uint16_t)g->freq_hz;
    gen·__·DSO510_Generator·set_amplitude_dv(p, g->amp_dv);
    gen·__·DSO510_Generator·set_offset_dv(p, g->offset_dv);
    gen·__·DSO510_Generator·set_dc_level_dv(p, g->dc_dv);
    gen·__·DSO510_Generator·set_duty_percent(p, g->duty_pct);
    gen·__·DSO510_Generator·set_table(p, gen_shape);
}

gen·__·DSO510_Panel pack_panel(const scope_state_t *s) {
    gen·__·DSO510_Panel p = gen·__·DSO510_Panel·from_u64(gen·__·DSO510_Panel·DEFAULT);
    gen·__·DSO510_Panel·set_slot1(&p, (gen·__·DSO510_Measurement)s->meas_sel[0]);
    gen·__·DSO510_Panel·set_slot2(&p, (gen·__·DSO510_Measurement)s->meas_sel[1]);
    gen·__·DSO510_Panel·set_slot3(&p, (gen·__·DSO510_Measurement)s->meas_sel[2]);
    gen·__·DSO510_Panel·set_auto_off(&p, (gen·__·DSO510_AutoOff)s->auto_off);
    gen·__·DSO510_Panel·set_brightness(&p, s->brightness);
    gen·__·DSO510_Panel·set_view(&p, (gen·__·DSO510_ScreenView)s->view);
    return p;
}

gen·__·DSO510_Info pack_info(int factory_cal, int auto_zeroed) {
    gen·__·DSO510_Info p = gen·__·DSO510_Info·from_u64(gen·__·DSO510_Info·DEFAULT);
    gen·__·DSO510_Info·set_major(&p, FW_MAJOR);
    gen·__·DSO510_Info·set_minor(&p, FW_MINOR);
    gen·__·DSO510_Info·set_patch(&p, FW_PATCH);
    gen·__·DSO510_Info·set_factory_cal(&p, factory_cal != 0);
    gen·__·DSO510_Info·set_auto_zeroed(&p, auto_zeroed != 0);
    return p;
}

void pack_fine(adhoc·collections·BitsList *list, const uint8_t *fine, int n) {
    list->values = (uint64_t *)(uintptr_t)fine;             /* 16 samples a word, read in place */
    list->values_length = fine ? (n + 15) / 16 : 0;
    list->size = fine ? n : 0;
}

void pack_frame(gen·__·DSO510_Frame *p, const uint8_t *rec, int n, const capmeta_t *m) {
    gen·__·DSO510_Scale s = gen·__·DSO510_Scale·new(0);
    gen·__·DSO510_Scale·set_volts_div(&s, (gen·__·VoltsDiv)m->vdiv);
    gen·__·DSO510_Scale·set_probe(&s, (gen·__·Probe)m->probe_x10);
    gen·__·DSO510_Scale·set_coupling(&s, (gen·__·CouplingAcDc)m->coupling_dc);
    gen·__·DSO510_Scale·set_zero_code(&s, m->zero_code);
    gen·__·DSO510_Acquisition a = gen·__·DSO510_Acquisition·from_u64(gen·__·DSO510_Acquisition·DEFAULT);
    gen·__·DSO510_Acquisition·set_scale(&a, s);
    gen·__·DSO510_Acquisition·set_trigger_mode(&a, (gen·__·BasicTriggerMode)m->trig_mode);
    gen·__·DSO510_Acquisition·set_edge(&a, (gen·__·Edge)m->edge);
    gen·__·DSO510_Acquisition·set_trigger_level(&a, m->trig_level_code);
    gen·__·DSO510_Acquisition·set_triggered(&a, m->triggered != 0);
    gen·__·DSO510_Acquisition·set_trigger_index(&a, (uint16_t)limit(m->trig_index, 0, n));
    gen·__·DSO510_Acquisition·set_offset_pwm(&a, m->offset_pwm);
    p->_acquisition = a;
    p->_sample_rate_hz = m->rate_hz;
    p->samples.values = (uint8_t *)(uintptr_t)rec;          /* read in place: the record is not copied */
    p->samples.length = p->samples.size = n;
    p->samples_some = true;
    pack_fine(&p->fine, m->fine, n);
    p->fine_some = m->fine != 0;
}

/* ---------------------------------------------------------------- packs into the state */

uint32_t apply_horizontal(scope_state_t *s, gen·__·DSO510_Horizontal p) {
    uint32_t chg = 0;
    if (gen·__·DSO510_Horizontal·time_div_hasValue(&p)) {
        int n = limit((int)gen·__·DSO510_Horizontal·time_div(&p), 0, NUM_TDIV - 1);
        if (n != s->tdiv) { s->tdiv = (int8_t)n; chg |= CHG_TIME | CHG_BARS; }
    }
    if (gen·__·DSO510_Horizontal·trigger_position_hasValue(&p)) {
        s->trig_pos = (int16_t)limit(gen·__·DSO510_Horizontal·trigger_position(&p), 0, PLOT_COLS - 1);
        chg |= CHG_TRIG;
    }
    return chg;
}

uint32_t apply_vertical(scope_state_t *s, gen·__·DSO510_Vertical p) {
    uint32_t chg = 0;
    if (gen·__·DSO510_Vertical·volts_div_hasValue(&p))
        chg |= control_set_vdiv(s, (int)gen·__·DSO510_Vertical·volts_div(&p));
    if (gen·__·DSO510_Vertical·offset_hasValue(&p))
        chg |= control_set_offset(s, gen·__·DSO510_Vertical·offset(&p));
    if (gen·__·DSO510_Vertical·coupling_hasValue(&p)) {
        uint8_t dc = gen·__·DSO510_Vertical·coupling(&p) != 0;
        if (dc != s->coupling_dc) { s->coupling_dc = dc; chg |= CHG_FE | CHG_BARS | CHG_MENU; }
    }
    if (gen·__·DSO510_Vertical·probe_hasValue(&p)) {
        s->probe_x10 = gen·__·DSO510_Vertical·probe(&p) != 0;
        chg |= CHG_BARS | CHG_MEAS | CHG_MENU;
    }
    if (gen·__·DSO510_Vertical·smoothing_hasValue(&p)) {
        uint8_t level = (uint8_t)limit((int)gen·__·DSO510_Vertical·smoothing(&p), SMOOTH_OFF, SMOOTH_HIGH);
        if (level != s->smoothing) { s->smoothing = level; chg |= CHG_SMOOTH | CHG_MENU; }
    }
    return chg;
}

uint32_t apply_trigger(scope_state_t *s, gen·__·DSO510_Trigger p) {
    uint32_t chg = 0;
    if (gen·__·DSO510_Trigger·mode_hasValue(&p)) {
        s->trig_mode = (uint8_t)limit((int)gen·__·DSO510_Trigger·mode(&p), TRIG_AUTO, TRIG_SINGLE);
        chg |= CHG_TRIG | CHG_BARS | CHG_MENU;
    }
    if (gen·__·DSO510_Trigger·edge_hasValue(&p)) {
        s->edge = gen·__·DSO510_Trigger·edge(&p) != 0;
        chg |= CHG_TRIG | CHG_BARS | CHG_MENU;
    }
    if (gen·__·DSO510_Trigger·level_hasValue(&p)) {
        s->trig_level = gen·__·DSO510_Trigger·level(&p);
        chg |= CHG_TRIG;
    }
    if (gen·__·DSO510_Trigger·running_hasValue(&p)) {
        uint8_t run = gen·__·DSO510_Trigger·running(&p) != 0;
        if (run != s->run) { s->run = run; chg |= CHG_RUN | CHG_BARS; }
    }
    return chg;
}

void apply_generator(gen_cfg_t *g, const gen·__·DSO510_Generator *p) {
    if (gen·__·DSO510_Generator·on_hasValue(p)) g->on = gen·__·DSO510_Generator·on(p) != 0;
    if (gen·__·DSO510_Generator·waveform_hasValue(p)) g->wave = (uint8_t)limit((int)gen·__·DSO510_Generator·waveform(p), 0, GEN_NUM_WAVES - 1);
    if (gen·__·DSO510_Generator·frequency_hz_hasValue(p)) g->freq_hz = p->frequency_hz;
    if (gen·__·DSO510_Generator·amplitude_dv_hasValue(p)) g->amp_dv = gen·__·DSO510_Generator·amplitude_dv(p);
    if (gen·__·DSO510_Generator·offset_dv_hasValue(p)) g->offset_dv = gen·__·DSO510_Generator·offset_dv(p);
    if (gen·__·DSO510_Generator·dc_level_dv_hasValue(p)) g->dc_dv = gen·__·DSO510_Generator·dc_level_dv(p);
    if (gen·__·DSO510_Generator·duty_percent_hasValue(p)) g->duty_pct = gen·__·DSO510_Generator·duty_percent(p);
    if (p->table_some && memcmp(gen_shape, p->table, GEN_SHAPE_N) != 0) {
        memcpy(gen_shape, p->table, GEN_SHAPE_N);
        g->shape_rev++;
    }
    gen_clamp(g);
}

gen·__·DSO510_Logic pack_logic(const scope_state_t *s) {
    gen·__·DSO510_Logic p = gen·__·DSO510_Logic·from_u64(gen·__·DSO510_Logic·DEFAULT);
    gen·__·DSO510_Logic·set_inputs(&p, (gen·__·Inputs)s->inputs);
    gen·__·DSO510_Logic·set_threshold(&p, s->threshold);
    return p;
}

void apply_logic(scope_state_t *s, gen·__·DSO510_Logic p) {
    if (gen·__·DSO510_Logic·inputs_hasValue(&p)) s->inputs = (uint8_t)limit((int)gen·__·DSO510_Logic·inputs(&p), 0, IN_NUM - 1);
    if (gen·__·DSO510_Logic·threshold_hasValue(&p)) s->threshold = (uint8_t)limit((int)gen·__·DSO510_Logic·threshold(&p), 0, 228);
}

void apply_panel(scope_state_t *s, gen·__·DSO510_Panel p) {
    if (gen·__·DSO510_Panel·slot1_hasValue(&p)) s->meas_sel[0] = (uint8_t)limit((int)gen·__·DSO510_Panel·slot1(&p), 0, MEAS_NUM - 1);
    if (gen·__·DSO510_Panel·slot2_hasValue(&p)) s->meas_sel[1] = (uint8_t)limit((int)gen·__·DSO510_Panel·slot2(&p), 0, MEAS_NUM - 1);
    if (gen·__·DSO510_Panel·slot3_hasValue(&p)) s->meas_sel[2] = (uint8_t)limit((int)gen·__·DSO510_Panel·slot3(&p), 0, MEAS_NUM - 1);
    if (gen·__·DSO510_Panel·auto_off_hasValue(&p)) s->auto_off = (uint8_t)limit((int)gen·__·DSO510_Panel·auto_off(&p), 0, AUTO_OFF_NUM - 1);
    if (gen·__·DSO510_Panel·brightness_hasValue(&p)) s->brightness = (uint8_t)limit(gen·__·DSO510_Panel·brightness(&p), 0, 100);
    if (gen·__·DSO510_Panel·view_hasValue(&p)) s->view = gen·__·DSO510_Panel·view(&p) != 0;
}
