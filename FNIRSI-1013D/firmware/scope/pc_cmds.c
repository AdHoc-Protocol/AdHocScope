//----------------------------------------------------------------------------------------------------------------------------------
// pc_cmds.c - the session of the scope with its client: captures of the screen and of the client, the hand over between
// them, and the bodies the on-screen diagnostics and the report show. The wire is AdHoc ( adhoc/remote.c ); the binary
// protocol the upstream firmware had here is removed.
//
// All hardware access goes through pc_hal.h. All state lives in the caller's pc_session.
//----------------------------------------------------------------------------------------------------------------------------------

#include <string.h>

#include "pc_cmds.h"
#include "pc_hal.h"
#include "pc_report.h"
#include "pc_ident.h"
#include "cap_stage.h"
#include "fpga_log.h"         //D4 logger: the states, formats and flags (no bus access from here)
#include "gen_pat.h"          //D5: the generator's P16 / H16 maths
#include "adhoc/remote.h"

//----------------------------------------------------------------------------------------------------------------------------------
// Pure helpers

uint32_t pc_ring_mod(int64_t addr, uint32_t ring_words)
{
  int64_t r = addr % (int64_t)ring_words;

  if(r < 0)
    r += ring_words;

  return (uint32_t)r;
}


//----------------------------------------------------------------------------------------------------------------------------------
// The bitstream this firmware is built for (P-5.1, PC_FW_FPGA_VERSION). One geometry (constants: PC_FPGA_RING_WORDS,
// PC_FPGA_MAX_TOTAL, PC_FPGA_VARIANT), one capability word, derived from
// the constant: AL3A10 0x153F has the programmable geometry and the generator (0x1532), the EXT trigger (0x1533), the
// decimation filter with 16-bit samples (0x1534, cmds 0x53-0x55, read 0x29), the CIC compensation FIR (0x1535, 0x56),
// the sequencer (0x1536, cmds 0x57-0x5D, reads 0x2A-0x32), the encode self-check with the guaranteed core order (0x1538,
// read 0x33), the per-core capture stages (0x153A, 0x63 / 0x36), the trigger types with the hold-off (0x153C, cmds
// 0x5E-0x60, 0x66, 0x1B, reads 0x34 / 0x37), peak detect and the counter (0x153C, 0x56 bit 1, 0x61 / 0x62, read 0x35),
// the streaming logger and the generator as a fractional square (0x153D, 0x69 / 0x6A, read 0x38; 0x6C / 0x6D, read
// 0x39), the ADC encodes from PLL outputs through the pin registers (0x153E, no register change), both cores of a
// chip captured at one instant (0x153F, 0x63 one stage per chip). No feature is tested against the version word: the
// word read at boot decides only the mismatch flag; a mismatched scope answers the F_BASIC commands and refuses the
// rest (pc_dispatch).

void pc_variant_init(uint16_t version, pc_variant *v)
{
  v->version    = version;
  v->mismatch   = (uint8_t)(version != PC_FW_FPGA_VERSION);
  v->caps       = PC_CAP_READ_LAG_UNVERIFIED | PC_CAP_INTERLEAVE_UNVERIFIED |          //BENCH: T3, T4
                  PC_CAP_PROG_TRIGGER_POS | PC_CAP_GENERATOR | PC_CAP_EXT_TRIGGER | PC_CAP_DECIM | PC_CAP_FIR |
                  PC_CAP_SEQ | PC_CAP_ENC_CHECK | PC_CAP_CAPTURE_STAGES |
                  PC_CAP_HOLDOFF | PC_CAP_TRIG_TYPES |                                                 //1.26: 0x153C
                  PC_CAP_PEAK_DETECT |                                                                 //C6 peak detect
                  PC_CAP_COUNTER |                                                                     //C7 counter
                  PC_CAP_LOGGER |                                                                      //D4 logger
                  PC_CAP_ENTER_FEL | PC_CAP_SHARED_MODE | PC_CAP_SD_SECTORS | PC_CAP_SCREENSHOT;

#if PC_DEBUG
  //FORCE relies on the Atlan4 stop condition; enabled in bench builds so test T7 can run
  v->caps |= PC_CAP_DEBUG_RAW | PC_CAP_FORCE_TRIGGER;                                  //BENCH: T7
#endif
}

//Core order within a word (P-7.3, rows 58 and 62): the firmware's fixed convention (PC_INTERLEAVE_ORDER 0, core B the
//earlier sample: READ_RAW / READ_TRACE interleave, acal_track's A - B model) is verified by the
//FPGA's own report: read 0x33 at boot with bits 3:2 = 01 (enc_heal_hw.c, before the session starts). A bitstream that
//reports another convention keeps caps bit 12 INTERLEAVE_UNVERIFIED set, is flagged (GET_HEALTH 90 bit 1) and has its
//full-rate captures judged by their data.
void pc_variant_core_order(pc_variant *v)
{
  pc_hw_enc e;

  pc_hal_enc_state(&e);

  if((e.mode == EH_MODE_FLAG) && eh_conv_ok(e.boot33) && !(e.flags & PC_ENCF_CONV_BAD))
    v->caps &= ~PC_CAP_INTERLEAVE_UNVERIFIED;
}


static const uint8_t pc_mode_ui_to_proto[3] = { 0, 2, 1 };    //UI 0 auto, 1 single, 2 normal -> P 0 auto, 1 normal, 2 single

//settings_seq: +1 whenever the capture-relevant settings change, from the UI or the host (protocol section 14). A
//fingerprint compare at every poll, UI arm and UI DONE, so no UI code needs a hook per setting.
void pc_settings_track(pc_session *s)
{
  uint32_t fp;

  //A raw divider (SET_TIMEBASE mode 1) holds until the UI selects a time base again, which writes the UI table's divider
  //to the FPGA. A time/div snap (acq_view_fit, after a SET_TRIGGER total the time/div does not fit) moves the UI's index
  //and writes no 0x0D: the raw divider still runs (battery finding 3, 2026-11-06)
  if(s->tb_raw)
  {
    pc_hw_timebase tb;
    uint32_t       held = pc_hal_divider_now();

    pc_hal_timebase_read(&tb);

    if((held == tb.divider) && ((held != s->tb_divider) || (tb.timeperdiv != s->tb_raw_tpd) || (tb.samplerate != s->tb_raw_sr)))
      s->tb_raw = 0;
  }

  fp = pc_hal_settings_fingerprint();

  if(s->tb_raw)
    fp ^= (s->tb_divider * 2654435761u) | 1u;

  if(fp != s->settings_fp)
  {
    s->settings_fp = fp;

    if(++s->settings_seq == PC_SEQ_INVALID)
      s->settings_seq = 0;
  }
}

//A pending host single capture is abandoned (the UI arms, RUN/STOP from either side)
void pc_host_abort(pc_session *s)
{
  if((s->acq_state == PC_ACQ_ARMED) || (s->acq_state == PC_ACQ_TRIGGERED))
  {
    s->acq_state = PC_ACQ_ABORTED;
    remote_host_aborted();
  }
}

//Ring words for a sample count of a capture: two samples per word, one in the 16-bit layout (decimation filter on)
static uint32_t pc_cap_words(const pc_capture *c, uint32_t samples)
{
  return (c->decim & PC_DECIM_WIDE) ? samples : samples / 2;
}

//Decimation filter configuration an arm with the current settings and total samples writes (k = 0 without the cap).
//fw 0.2.87: at the divider the FPGA holds, not the session's raw divider or the UI table: a UI time/div snap writes no
//0x0D, and an N (shift) for the UI's rate on a raw 4095 saturated every word (fpga/al3/AGENTS.md "First-record
//saturation"). tb_raw only decides what GET_TIMEBASE reports.
void pc_decim_next(pc_session *s, uint32_t total, pc_decim_cfg *c)
{
  uint8_t set = pc_hal_decim_setting();

  (void)s;
  pc_decim_config(set & 3, set & (PC_DECIM_SET_FIR | PC_DECIM_SET_PEAK), pc_hal_divider_now(), total,
                  pc_decim_has(), c);
}

//What pc_decim_config gets on the built-for bitstream: the CIC filter with the compensation FIR and the capture stages
//(the EXT shifts of 0x153A+ and 0x53 bits 3 / 4)
int pc_decim_has(void)
{
  return PC_DECIM_HAS_FIR | PC_DECIM_HAS_CAPSTAGES;
}

//EXT trigger: samples by which the stored data lag the edge (pc_decim_ext_shift_at: the filter's latency with K >= 1, the
//ADC pipeline's 4 words in the legacy layout since fw 0.2.72), at most the pretrigger (whole words in the legacy layout)
uint16_t pc_ext_shift(uint8_t source, const pc_decim_cfg *d, uint32_t divider, uint32_t pretrigger)
{
  uint32_t v;

  if(source != 2)
    return 0;

  v = pc_decim_ext_shift_at(d, divider);

  if(v > pretrigger)
    v = d->k ? pretrigger : (pretrigger & ~1u);

  return (uint16_t)v;
}

//Settings a capture is armed with
void pc_capture_latch(pc_session *s, pc_capture *c, uint8_t origin, uint32_t pretrigger, uint32_t total)
{
  pc_hw_timebase tb;
  pc_hw_trigger  t;

  pc_settings_track(s);
  pc_hal_timebase_read(&tb);
  pc_hal_trigger_read(&t);

  memset(c, 0, sizeof(*c));
  c->origin     = origin;
  c->seq        = s->settings_seq;
  c->timeperdiv = s->tb_raw ? 0xFF : tb.timeperdiv;
  c->divider    = pc_hal_divider_now();       //fw 0.2.87: the one the capture ran at
  c->source     = t.source;
  c->edge       = t.edge;
  c->level      = t.level;
  c->mode       = (t.ui_mode < 3) ? pc_mode_ui_to_proto[t.ui_mode] : 0;
  c->pretrigger = pretrigger;
  c->total      = total;
  pc_hal_channel_read(0, &c->ch[0]);
  pc_hal_channel_read(1, &c->ch[1]);

  //1.26: the trigger extension this capture was armed with
  {
    pc_hw_trig_ext x;

    pc_hal_trig_ext_read(&x);
    c->trig_type    = x.type;
    c->trig_flags   = x.flags;
    c->trig_n       = x.n;
    c->trig_h       = x.h;
    c->trig_holdoff = x.holdoff;
  }

  //1.9: the decimation filter as written for this capture (the arm wrote it just before)
  {
    pc_decim_cfg d;
    int written;

    memset(&d, 0, sizeof(d));
    pc_hal_decim_current(&d, &written);
    c->decim       = pc_decim_status(&d);
    c->decim_shift = pc_decim_shift_byte(&d);          //C6: 0xC0 | S for a peak record
    c->decim_n     = d.n;
    c->decim_scale = d.scale_q24;
    c->ext_shift   = pc_ext_shift(c->source, &d, c->divider, pretrigger);
  }
}

//Capture DONE: it becomes the latest capture; the FPGA ring holds it until the next arm
static void pc_capture_finish(pc_session *s, pc_capture *c, uint16_t trigger_addr, int triggered)
{
  pc_hw_channel ch;
  int i;

  pc_settings_track(s);

  if(s->settings_seq != c->seq)
  {
    c->seq    = PC_SEQ_INVALID;
    c->flags |= 0x10;
  }

  c->flags |= triggered ? 0x01 : 0x02;

  //1.4: an EXT edge was seen during this capture (0x28 bit 2 is cleared by every sampling reset)
  s->ext_flags = pc_hal_ext_status() & 0x07;

  if(s->ext_flags & 0x04)
    c->flags |= 0x20;

  //Overload flags of this readout
  for(i=0;i<2;i++)
  {
    pc_hal_channel_read(i, &ch);
    c->ch[i].overload = ch.overload;

    if(ch.overload)
      c->flags |= (uint8_t)(0x04 << i);
  }

  c->trigger_addr  = trigger_addr;
  c->capture_start = (uint16_t)pc_ring_mod((int64_t)trigger_addr - ((int64_t)pc_cap_words(c, c->pretrigger) - pc_cap_words(c, c->ext_shift)), PC_FPGA_RING_WORDS);
  c->capture_id    = ++s->capture_id;

  s->trigger_addr  = c->trigger_addr;
  s->capture_start = c->capture_start;
  s->cap           = *c;
  s->ring_valid    = 1;
}

//The sampling reset of any arm (fpga_arm_reset's hook). Every capture goes to the client as soon as it is done, so
//nothing of the ring has to be saved here.
void pc_ring_pre_reset(pc_session *s)
{
  (void)s;
}

//UI hooks. They run in main-loop code outside pc_poll; in_poll keeps the timer-tick poll out meanwhile.
void pc_ui_pass_mark(pc_session *s, int n)
{
  if((s->main_polls == 1) && (n >= 0) && (n < 4) && !s->first_mark[n])
    s->first_mark[n] = (pc_hal_ms() - s->first_poll_at) + 1;
}

//fw 0.2.68: the screen's STOP during a host single (the button reads STOP while one runs): abort it
void pc_ui_host_stop(pc_session *s)
{
  pc_host_abort(s);
}

int pc_ui_arm_allowed(pc_session *s)
{
  return !s->ui_hold;
}

void pc_ui_capture_start(pc_session *s)
{
  uint8_t ip = s->in_poll;
  pc_hw_trigger t;

  s->in_poll = 1;

  //The UI resets the sample system: a host single in flight is lost, the ring no longer holds the last capture
  pc_host_abort(s);
  s->ring_valid = 0;
  s->ui_started = 1;

  if(!s->first_arm_ms && s->main_polls)
    s->first_arm_ms = (pc_hal_ms() - s->first_poll_at) + 1;      //+ 1: 0 means "not yet"

  pc_hal_trigger_read(&t);
  pc_capture_latch(s, &s->cap_next, (t.ui_mode == 1) ? PC_ORIGIN_UI_SINGLE : PC_ORIGIN_UI_RUN, t.pretrigger, t.total);
  s->in_poll = ip;
}

void pc_ui_capture_addr(pc_session *s, uint16_t addr)
{
  int done, trig;

  //0x18 (triggered) read as for a host capture                                        BENCH: T6
  pc_hal_acq_poll(&done, &trig);
  s->ui_addr = addr;
  s->ui_trig = (uint8_t)trig;
}

void pc_ui_capture_done(pc_session *s)
{
  uint8_t ip = s->in_poll;

  //Count each conversion once: while the arm gate holds, 1.00o5 processes the same finished conversion again every
  //pass (conversion_done stays set until the next fpga_do_conversion)
  if(!s->ui_started)
    return;

  s->in_poll    = 1;
  s->ui_started = 0;
  pc_capture_finish(s, &s->cap_next, s->ui_addr, s->ui_trig);
  remote_screen_capture();

  if(!s->first_done_ms && s->main_polls)
    s->first_done_ms = (pc_hal_ms() - s->first_poll_at) + 1;
  s->in_poll    = ip;
}


//Correction for the channel's current settings (adc_cal.h): calibration data v3 when loaded and bound, with the v4
//tracking folded in exactly as the readout does it (acal_v4_apply; protocol row 54)
void pc_channel_corr(const pc_hw_channel *c, acal_corr *k)
{
  acal_correction_xz(c->cal2_loaded ? &c->cal2 : 0, c->cal_offset, c->range, c->divider, c->dcoffset,
                     c->dc_shift_value, c->adc_a_comp, c->adc_b_comp, c->xrange, k);
  acal_v4_apply(&c->trk, &c->cm, k);
}

//uV per code x 256 at the BNC with a 1x probe, and the processed code of 0 V x 256 (P-8.5, protocol 1.10+: the v2 / v3
//correction puts it at exactly 128 - dcoffset x 100 / dc_shift_value) [U]   BENCH: T8
void pc_channel_scaling(const pc_hw_channel *c, uint32_t *uv_q8, int32_t *zero_q8)
{
  acal_corr k;
  uint8_t  r   = (c->range < 7) ? c->range : 6;
  uint64_t mul = pc_hal_mul_factor_1x(r);
  int64_t  ic  = c->input_cal[r];

  if(ic < 0)
    ic = 0;

  //256 * ic / 2^21 * mul * 10 = ic * mul * 10 / 2^13, rounded
  *uv_q8 = (uint32_t)(((uint64_t)ic * mul * 10 + 4096) >> 13);

  pc_channel_corr(c, &k);
  *zero_q8 = k.zero_q8;
}


//Firmware auto mode (fw 0.2.41, pc_hal_scope.c "Firmware auto mode"): the FPGA's auto time-out counts samples and
//expires in microseconds at fast rates, and 0x18 then keeps watching, so a timed-out record could read "triggered".
//Auto captures on Atlan bitstreams arm in normal mode and the firmware gives up after this many ms.
uint32_t pc_auto_deadline_ms(uint32_t samples, uint32_t divider)
{
  uint64_t rec = ((uint64_t)samples * ((uint64_t)divider + 1) + 199999) / 200000;   //record length in ms

  return (2 * rec > PC_AUTO_MIN_MS) ? (uint32_t)(2 * rec) : PC_AUTO_MIN_MS;
}


//1.27 (fw-d5, FPGA 0x153D): the generator is a fractional two-step square. What is in effect: SET_GEN's state until the
//UI's generator settings change, else the UI's (whole Hz / %, through the same P16 / H16 formulas as fpga_control.c). The
//0x39 status is read when the request runs in the main loop (refresh), else the last one read is reported (GET_GEN
//inside a menu).
void pc_gen_now(pc_session *s, uint8_t *en, uint64_t *p16, uint64_t *h16)
{
  uint32_t hz;
  uint8_t  pct, level;

  pc_hal_gen_read_ui(en, &hz, &pct);

  if(s->gen_valid && ((*en != s->gen_ui_en) || (hz != s->gen_ui_hz) || (pct != s->gen_ui_pct)))
    s->gen_valid = 0;

  if(s->gen_valid)
  {
    *en  = s->gen_enable;
    *p16 = s->gen_p16;
    *h16 = s->gen_h16;
  }
  else if(gp_ui_square(hz, pct, p16, h16, &level))
    *p16 = *h16 = 0;                                       //a static level (frequency 0, duty 0 or 100 %)
}


//GET_LINK_STATS (protocol 1.2): u16 count, u16 reserved, then count u32 counters since boot:
//transport PC_TS_* (11), parser stats (8: frames, hdr_crc_errors, payload_crc_errors, oversize, version_errors,
//responses_dropped, timeouts, junk_bytes), session (8: responses, duplicates, tx_aborts, disp_main, disp_busy,
//disp_isr, held, isr_skipped), startup (fw 0.2.0: ms from session init to the first MAIN poll, duration of the first
//main-loop pass; fw 0.2.2: first MAIN poll -> first UI conversion started, -> first UI capture processed; fw 0.2.4:
//-> first pass after battery check, acquisition, touch handler, RTC. The last six are ms + 1, 0 = not reached),
//USB events (fw 0.2.5: bus resets, suspends, resumes, disconnects, EP0 setups, malformed EP0 setups), RX back-pressure
//(fw 0.2.7: stalls from the ISR, releases, re-stalls inside a release, releases with no packet waiting, largest
//RXCOUNT, RXCOUNT > 512), fw 0.2.12: USB interrupts served by the timer poll (lost IRQs), fw 0.2.17: boot splash ms + 1, fw 0.2.19: restart record (8), fw 0.2.20: USB IRQ races, fw 0.2.48: fault status + address, fw 0.2.49: USB inferred resumes, soft reconnects, fw 0.2.61: full-rate checks bad, recovered,
//fw 0.2.72: FPGA rate writes, filter writes, sampling resets, full-rate captures on 0x1538+ judged by their data;
//fw 0.2.78: requests that asked the modal UI to yield, E_BUSY answers instead (hold reason or time-out)
typedef char pc_link_counters_check[(PC_TSTAT_COUNT + 26 + PC_USBEV_COUNT + PC_RXDBG_COUNT + PC_RESTART_COUNT + 1 +
                                     PC_FAULT_COUNT + PC_USBW_COUNT + PC_ENCH_COUNT + PC_FPGAW_COUNT + 1 + 2 ==
                                     PC_LINK_COUNTERS) ? 1 : -1];

uint32_t pc_link_counters(pc_session *s, uint32_t *v)
{
  uint32_t n = PC_TSTAT_COUNT;

  pc_hal_link_stats(v);
  for(uint32_t end = n + 8; n < end; n++) v[n] = 0;     //retired with the old protocol's parser; the report keeps the layout
  v[n++] = s->responses;   v[n++] = s->duplicates;     v[n++] = s->tx_aborts;  v[n++] = s->disp_main;
  v[n++] = s->disp_busy;   v[n++] = s->disp_isr;       v[n++] = s->held;       v[n++] = s->isr_skipped;
  v[n++] = s->first_poll_ms; v[n++] = s->first_pass_ms; v[n++] = s->first_arm_ms; v[n++] = s->first_done_ms;
  v[n++] = s->first_mark[0]; v[n++] = s->first_mark[1]; v[n++] = s->first_mark[2]; v[n++] = s->first_mark[3];
  pc_hal_usb_events(v + n);
  n += PC_USBEV_COUNT;
  pc_hal_rx_debug(v + n);
  n += PC_RXDBG_COUNT;
  v[n++] = 0;              //47 retired (usb_irq_polled, fw 0.2.12-0.2.20 tick fallback)
  v[n++] = pc_hal_boot_splash_ms();
  pc_hal_restart_info(v + n);
  n += PC_RESTART_COUNT;
  v[n++] = 0;              //57 retired (usb_irq_races, fw 0.2.20)
  pc_hal_fault_info(v + n);
  n += PC_FAULT_COUNT;     //58-59 (fw 0.2.48): fault status, fault address of the restart's abort
  pc_hal_usb_watch(v + n);
  n += PC_USBW_COUNT;      //60-61 (fw 0.2.49): USB resumes inferred, soft reconnects
  {
    pc_hw_enc e;

    pc_hal_enc_state(&e);
    v[n++] = e.bad;        //62-63 (fw 0.2.61; every full-rate capture since 0.2.62): captures bad, recovered (enc_heal.h)
    v[n++] = e.recovered;
    pc_hal_fpga_writes(v + n);
    n += PC_FPGAW_COUNT;   //64-66 (fw 0.2.72): 0x0D, 0x53 / 0x56 (0.2.87: + 0x54 / 0x55), 0x01 = 1 writes (fpga_bus.h)
    v[n++] = e.replaced;   //67: full-rate captures on 0x1538+ judged by their data after such a write (eh_capture_mode)
  }
  v[n++] = s->yields;      //68-69 (fw 0.2.78, 1.23): requests that asked the modal UI to yield, E_BUSY answers instead
  v[n++] = s->yield_refused;
  return n;
}


//GET_HEALTH (protocol 1.16, section 14 row 55): USB state now, CP15 control word, unit life, settings save state and
//the stored restart record; 1.19 (row 58): the full-rate capture check. Memory reads only: any poll context.
void pc_health_body(uint8_t *p)
{
  pc_hw_usb  u;
  pc_hw_life l;
  pc_hw_enc  e;
  const pc_life_restart *r = &l.rst;

  pc_hal_usb_state(&u);
  pc_hal_life(&l);
  pc_hal_enc_state(&e);

  memset(p, 0, PC_HEALTH_LEN);
  p[0] = 3;                                //layout 3 since 1.25 (128 bytes); 2 in 1.24 (124)
  pc_put_u16(p + 2, PC_HEALTH_LEN);
  p[4] = u.state;
  p[5] = u.flags;
  p[6] = u.power;
  p[7] = u.faddr;
  pc_put_u32(p + 8,  u.suspended_ms);
  pc_put_u32(p + 12, u.since_config_ms);
  pc_put_u32(p + 16, pc_hal_cp15_control());
  pc_put_u32(p + 20, l.power_on);
  pc_put_u32(p + 24, l.minutes);
  pc_put_u32(p + 28, pc_hal_ms());
  p[32] = l.life_flags;
  p[33] = l.last_end;
  p[34] = l.settings_flags;
  p[35] = l.saves;
  pc_put_u32(p + 36, (uint32_t)l.last_save);
  pc_put_u32(p + 40, l.dirty_age_ms);

  if(r->valid)
  {
    p[44] = (uint8_t)(1 | ((l.power_on && (r->power_on == l.power_on)) ? 2 : 0));
    p[45] = r->type;
    pc_put_u16(p + 46, r->restarts);
    pc_put_u32(p + 48, r->power_on);
    pc_put_u32(p + 52, r->exc_lr);
    pc_put_u32(p + 56, r->spsr);
    pc_put_u32(p + 60, r->exc_sp);
    pc_put_u32(p + 64, r->reset_lr);
    pc_put_u32(p + 68, r->reset_sp);
    pc_put_u32(p + 72, r->reset_cpsr);
    pc_put_u32(p + 76, r->fsr);
    pc_put_u32(p + 80, r->fault_address);
    pc_put_u32(p + 84, r->minutes);
  }

  //1.19: full-rate capture check (enc_heal.h)
  p[88] = e.mode;
  p[89] = e.last33;
  p[90] = e.flags;
  p[91] = e.boot33;
  pc_put_u32(p + 92,  e.bad);
  pc_put_u32(p + 96,  e.recovered);
  pc_put_u32(p + 100, e.checked);

  //1.24: FPGA 0x153A capture stages and the outlier counters after the last full-rate capture (cap_stage.h)
  {
    pc_hw_cap c;
    uint32_t  k;

    pc_hal_cap_state(&c);
    pc_put_u16(p + 104, c.value);
    p[106] = c.flags;
    p[107] = c.flagged;

    for(k=0;k<4;k++)
      pc_put_u16(p + 108 + 2 * k, c.cnt[k]);

    pc_put_u32(p + 116, c.reads);
    pc_put_u32(p + 120, c.flagged_n);
  }

  //1.25 (fw-one): the built-for bitstream and the mismatch flag, as GET_INFO 76..79
  pc_put_u16(p + 124, PC_FW_FPGA_VERSION);
  p[126] = (pc_hal_fpga_version() != PC_FW_FPGA_VERSION) ? PC_FPGA_F_MISMATCH : 0;
}

#if PC_DEBUG
#define PC_HEALTH_FLAGS 0x81    //bench builds: bit 7 = restart from RAM after the answer (tests the stored record)
#else
#define PC_HEALTH_FLAGS 0x01
#endif


//----------------------------------------------------------------------------------------------------------------------------------
// Acquisition handlers

//Geometry the next host ARM writes: the trigger settings, the decimation filter for them, the EXT latency shift, and the
//pretrigger / total words (one sample per word in the 16-bit layout)
void pc_arm_geometry(pc_session *s, pc_hw_trigger *t, pc_decim_cfg *dc, uint16_t *pre_w, uint16_t *tot_w,
                            uint16_t *ext_shift)
{
  int wide;

  pc_hal_trigger_read(t);

  //1.9: decimation filter for this capture; the 16-bit layout has one sample per ring word
  pc_decim_next(s, t->total, dc);
  wide = dc->k != 0;

  //EXT trigger: the stored data lag the edge, so fewer pretrigger words put the edge back at sample `pretrigger`
  *ext_shift = pc_ext_shift(t->source, dc, pc_hal_divider_now(), t->pretrigger);

  *pre_w = wide ? (uint16_t)(t->pretrigger - *ext_shift) : (uint16_t)((t->pretrigger - *ext_shift) / 2);
  *tot_w = wide ? t->total : t->total / 2;
}

//ARM (1.3): host single capture. The UI acquisition stops (the screen shows STOP), the host's own ARM sequence runs
//as in 1.2, and at DONE the capture is built into the trace buffers, which the UI then shows. 1.17: with a SET_SEQ
//setting it arms a sequencer run (segments or hardware averaging) instead; DONE is the end of the whole run.
//The arm h_arm set up (also the full-rate check's re-arm, pc_enc_rearm)
int pc_arm_hw(pc_session *s, uint16_t pre_w, uint16_t tot_w)
{
  return pc_hal_arm(pre_w, tot_w, s->arm_auto, s->arm_normal, &s->arm_dc, &s->arm_seq);
}


//GET_MEASURES / SET_MEASURES (1.32, fw 0.4.1; docs/protocol.md row 75): the Scope's measurement cards. Body, 28
//bytes: 0 flags (PC_MEAS_F_*: Hide CH1, Hide CH2, expanded), 1 the items per channel (12), 2 in a request the mask
//(bit 0 take the CH1 list, bit 1 the CH2 list, bit 2 the flags; 0 in a response), 3 reserved, 4..15 the CH1 ranks,
//16..27 the CH2 ranks (0 off, else the card's place in the block; items in the MEASURES menu's order). SET answers
//the body as it stands afterwards (ranks renumbered 1..k). It changes what the screen shows, never the acquisition.
#define PC_MEASURES_LEN  (4 + 2 * PC_MEAS_ITEMS)


void pc_cal_body(int ch, uint8_t *resp)
{
  pc_hw_channel c;
  acal_corr k;
  uint32_t i;
  int bound;

  pc_hal_channel_read(ch, &c);

  memset(resp, 0, 72);
  resp[0] = (uint8_t)ch;

  for(i=0;i<7;i++)
  {
    pc_put_u16(resp + 4 + 2 * i,  c.cal_offset[i]);
    pc_put_u32(resp + 20 + 4 * i, (uint32_t)c.input_cal[i]);
  }

  pc_put_u16(resp + 48, (uint16_t)c.adc_a_comp);
  pc_put_u16(resp + 50, (uint16_t)c.adc_b_comp);
  pc_put_u32(resp + 52, c.dc_shift_center);
  pc_put_u32(resp + 56, (uint32_t)c.dc_shift_size);
  pc_put_u32(resp + 60, (uint32_t)c.dc_shift_value);
  pc_put_u32(resp + 64, c.adc_a_rawavg);
  pc_put_u32(resp + 68, c.adc_b_rawavg);

  //1.12: calibration data v3 (protocol section 14 row 51)
  pc_channel_corr(&c, &k);
  bound = c.cal2_loaded && acal_bound(&c.cal2, c.cal_offset);
  memset(resp + 72, 0, PC_CAL_RESP_LEN - 72);
  resp[72] = k.version;
  resp[73] = (uint8_t)((c.cal2_loaded ? 1 : 0) | (bound ? 2 : 0) | ((k.cls == ACAL_GATED) ? 4 : 0) |
                       ((c.cal2_loaded && (c.cal2.gain_range != ACAL_GAIN_NONE)) ? 8 : 0) |
                       ((c.cal2_loaded && (c.cal2.gain_flags & ACAL_GAIN_KEPT)) ? 16 : 0) |
                       ((c.cal2_loaded && (c.cal2.gain_flags & ACAL_GAIN_FULL_ONLY)) ? 32 : 0));
  pc_put_u16(resp + 74, (uint16_t)k.comp_a);
  pc_put_u16(resp + 76, (uint16_t)k.comp_b);
  resp[78] = k.frac_a;
  resp[79] = k.frac_b;
  pc_put_u32(resp + 80, (uint32_t)k.zero_q8);
  pc_put_u32(resp + 84, (uint32_t)k.corr16);
  pc_put_u32(resp + 88, (uint32_t)k.shift);
  pc_put_u32(resp + 92, k.gain_a);
  pc_put_u32(resp + 96, k.gain_b);
  pc_put_u32(resp + 100, (uint32_t)k.off_a);
  pc_put_u32(resp + 104, (uint32_t)k.off_b);
  pc_put_u32(resp + 108, k.gain16);

  if(c.cal2_loaded)
    acal_pack_channel(&c.cal2, resp + 112);

  //1.15: calibration v4 tracking (row 54). Bytes 84 and 92..107 above already include it
  {
    pc_decim_cfg dc;
    int          written;
    uint32_t     now = pc_hal_ms();
    uint8_t      f   = (uint8_t)(c.trk.flags & (ACAL_TRK_DATA | ACAL_TRK_GAIN | ACAL_TRK_BOW | ACAL_TRK_LAST));

    pc_hal_decim_current(&dc, &written);

    if((k.version == 3) && (k.cls == ACAL_FULL) && (!written || !dc.k))
      f |= 0x10;
    if(c.cm.flags & ACAL_CM_DATA)
      f |= 0x20;
    if(c.cm.flags & ACAL_CM_LAST)
      f |= 0x40;

    resp[256] = f;
    pc_put_u16(resp + 258, (uint16_t)c.trk.d_q8);
    pc_put_u32(resp + 260, (uint32_t)c.trk.e_q24);
    pc_put_u32(resp + 264, (uint32_t)c.trk.q_q24);
    pc_put_u32(resp + 268, (c.trk.flags & ACAL_TRK_DATA) ? now - c.trk.last_ms : 0xFFFFFFFFu);
    pc_put_u32(resp + 272, c.trk.records);
    pc_put_u16(resp + 276, c.trk.last_pairs);
    pc_put_u16(resp + 278, c.trk.spread16);
    pc_put_u16(resp + 280, (uint16_t)c.cm.cm_q8);
    pc_put_u16(resp + 282, c.cm.probes);
    pc_put_u32(resp + 284, (c.cm.flags & ACAL_CM_DATA) ? now - c.cm.last_ms : 0xFFFFFFFFu);
  }

  //1.16: provenance (sector 708 bytes 432..487) and the age in power-ons and operating minutes (row 55)
  {
    acal_prov  pv;
    pc_hw_life l;
    int        st = pc_hal_cal_prov(resp + 292);
    uint32_t   ons = 0xFFFFFFFFu, mins = 0xFFFFFFFFu;

    resp[288] = (uint8_t)st;

    if((st == ACAL_PROV_VALID) && (acal_prov_unpack(resp + 292, &pv) == ACAL_PROV_VALID))
    {
      pc_hal_life(&l);

      if(pv.power_on && l.power_on && (l.power_on >= pv.power_on))
        ons = l.power_on - pv.power_on;
      if(pv.power_on && l.power_on && (l.minutes >= pv.minutes))
        mins = l.minutes - pv.minutes;
    }

    pc_put_u32(resp + 348, ons);
    pc_put_u32(resp + 352, mins);
  }

  //1.24: the trained FPGA 0x153A capture stages stored with the calibration (sector 708 bytes 488..503)
  {
    pc_hw_cap cp;

    pc_hal_cap_state(&cp);
    resp[356] = cp.trailer;
    resp[357] = (uint8_t)(cp.flags & (PC_CAPF_HAS | PC_CAPF_TRAINED | PC_CAPF_OTHER));
    pc_put_u16(resp + 358, cp.stored);
    pc_put_u16(resp + 360, cp.stored_fpga);
    pc_put_u16(resp + 362, cp.value);
  }

  //1.28 (fw-capmetric): the channel's last capture stage training since boot (cap_stage.h "Quiet stages"): 364 flags
  //(PC_CAPT_*), 365 / 366 the sets of core A / B after the tie pass (fw-153f: both the chip's, quiet on both cores),
  //367 0, then per core A, B and stage 2..5 the u32 residual metric q (368, 384) and the u32 0x36 sums (400, 416)
  {
    pc_hw_cap_train ct;
    uint32_t        k, s;

    pc_hal_cap_train((uint8_t)ch, &ct);
    resp[364] = ct.flags;
    resp[365] = ct.set[0];
    resp[366] = ct.set[1];

    for(k=0;k<2;k++)
      for(s=0;s<4;s++)
      {
        pc_put_u32(resp + 368 + 16 * k + 4 * s, ct.q[k][s]);
        pc_put_u32(resp + 400 + 16 * k + 4 * s, ct.sum[k][s]);
      }
  }

  //1.29 (fw-xzero, row 71): the other channel's relays (adc_cal.h): 432 flags (bit 0 the channel has a table, bit 1 it
  //is applied now: bound block, table, a non-zero shift or not; bit 2 the full class was measured, else its table is the
  //gated one's copy), 433 the other channel's range now, 434 its class (coils on 0..2), 435 0, 436 i16 the shift applied
  //now in the 8-bit readout's class (1/16 code, both cores, also in 74..111), 438 i16 the full class's (the 16-bit path,
  //in 84), 440 i8[range 6][class 3] the gated table (1/16 code; [ACAL_XZ_REF] 0), 458 u16 0, 460 i8[6][3] the full
  //table, 478 u16 0
  {
    uint32_t r, j;
    uint8_t  has = (uint8_t)(c.cal2_loaded && c.cal2.xz_valid);

    resp[432] = (uint8_t)((has ? 1 : 0) | ((has && bound) ? 2 : 0) |
                          ((has && (c.cal2.xz_valid & ACAL_XZ_V_FULL)) ? 4 : 0));
    resp[433] = c.xrange;
    resp[434] = acal_xz_class(c.xrange);
    pc_put_u16(resp + 436, (uint16_t)k.xz16);
    pc_put_u16(resp + 438, (uint16_t)k.xzf16);

    if(has)
      for(r=0;r<ACAL_RANGES;r++)
        for(j=0;j<ACAL_XZ_CLASSES;j++)
        {
          resp[440 + ACAL_XZ_CLASSES * r + j] = (uint8_t)c.cal2.xz[ACAL_GATED][r][j];
          resp[460 + ACAL_XZ_CLASSES * r + j] = (uint8_t)c.cal2.xz[ACAL_FULL][r][j];
        }
  }
}


//----------------------------------------------------------------------------------------------------------------------------------
// SD card sectors (protocol 1.3, section 14 row 40): persist a FEL-loaded image to sector 750 without removing the card

//First partition start from the MBR (entry 0 at 0x1BE, LBA at +8), 0 when there is no valid table
uint32_t pc_sd_part_start(uint8_t *scratch)
{
  uint32_t lba;

  if(pc_hal_sd_read(0, 1, scratch) != 0)
    return 0;

  if((scratch[510] != 0x55) || (scratch[511] != 0xAA) || (scratch[0x1BE + 4] == 0))
    return 0;

  lba = pc_get_u32(scratch + 0x1BE + 8);
  return lba;
}

//Writes go to [PC_SD_FIRST, end): below the first partition and below PC_SD_LIMIT. 0 = no writes (no valid MBR).
uint32_t pc_sd_write_end(uint32_t part_start)
{
  if(part_start == 0)
    return 0;

  return (part_start < PC_SD_LIMIT) ? part_start : PC_SD_LIMIT;
}

//The card image identity (pc_ident.c) checks the same window
typedef char pc_sd_limit_matches_ident[(PC_ID_END == PC_SD_LIMIT) ? 1 : -1];

//eGON header at a sector: magic, stored length and checksum; with check, the checksum of `length` bytes on the card
static void pc_sd_egon(uint32_t sector, int check, uint32_t card, uint8_t *scratch, uint8_t *out)
{
  uint32_t length, stored, sum = 0, done = 0, n, i;
  uint8_t  status = 0, result = 0;

  memset(out, 0, 16);
  pc_put_u32(out, sector);

  if(pc_hal_sd_read(sector, 1, scratch) != 0)
    return;

  if(!memcmp(scratch + 4, "eGON.BT0", 8))
    status = 1;
  else if(!memcmp(scratch + 4, "eGON.EXE", 8))
    status = 2;

  stored = pc_get_u32(scratch + 12);
  length = pc_get_u32(scratch + 16);

  if(status && check)
  {
    //Sum of u32 words over length bytes with the checksum field read as the stamp (firmware/build.mjs, bootImage)
    if((length < 512) || (length % 512) || (length / 512 > PC_SD_LIMIT - sector) || (sector + length / 512 > card))
      result = 3;
    else
    {
      while(done < length / 512)
      {
        n = length / 512 - done;

        if(n > PC_SD_MAX_COUNT)
          n = PC_SD_MAX_COUNT;

        if(pc_hal_sd_read(sector + done, n, scratch) != 0)
        {
          result = 3;
          break;
        }

        if(done == 0)
          pc_put_u32(scratch + 12, 0x5F0A6C39u);

        for(i=0;i<n * 512;i+=4)
          sum += pc_get_u32(scratch + i);

        done += n;
      }

      if(result == 0)
        result = (sum == stored) ? 1 : 2;
    }
  }

  out[4] = status;
  out[5] = result;
  pc_put_u32(out + 8,  length);
  pc_put_u32(out + 12, stored);
}

//SD_INFO: u8 flags (bit 0 VERIFY: recompute the eGON checksums), 3 reserved
//SD_INFO body: 112 bytes since 1.16 (row 55: card image identity at 64..111). scratch: 4-byte aligned, a multiple of
//512 bytes, at least 64 KiB with verify (else 1 KiB). Returns 0, or 1 without a card.
int pc_sd_info_body(pc_session *s, int verify, int ident, uint8_t *resp, uint8_t *scratch, uint32_t scratch_bytes)
{
  static const uint32_t images[3] = { 16, 80, 750 };
  uint32_t card = pc_hal_sd_sectors(), part, i;
  const pc_card_id *id;

  if(card == 0)
    return 1;

  part = pc_sd_part_start(scratch);

  memset(resp, 0, PC_SD_INFO_LEN);
  pc_put_u32(resp,      card);
  pc_put_u32(resp + 4,  part);
  pc_put_u32(resp + 8,  pc_sd_write_end(part));
  pc_put_u32(resp + 12, s->sd_stage_cap);

  for(i=0;i<3;i++)
    pc_sd_egon(images[i], verify, card, scratch, resp + 16 + 16 * i);

  id = pc_ident_card(ident, scratch, scratch_bytes);
  resp[64] = id->state;
  resp[65] = id->same;
  resp[66] = id->proto_major;
  resp[67] = id->proto_minor;
  memcpy(resp + 68, id->version, 16);
  pc_put_u32(resp + 84, id->build);
  memcpy(resp + 88, id->time, 6);
  pc_put_u32(resp + 96, id->length);
  pc_put_u32(resp + 100, id->read_ms);
  return 0;
}


int pc_ui_modal_pending(const pc_session *s)
{
  //Set from the timer interrupt: read it from memory every time
  return *(volatile const uint8_t *)&s->modal_req;
}

int pc_ui_yield_pending(const pc_session *s)
{
  //Set from the timer interrupt: read it from memory every time
  return *(volatile const uint8_t *)&s->yield_req && !pc_hal_ui_hold();
}


//----------------------------------------------------------------------------------------------------------------------------------
// Host single capture polling (MAIN context)

//fw 0.2.62: every full-rate host capture is checked before READ_RAW can read it (enc_heal.h): by FPGA read 0x33, or by
//the B-against-A residual of the record's first words after an asynchronous rate write (eh_capture_mode). A bad one is discarded and re-armed with the same
//setting, at most EH_MAX_TRIES times; then it is accepted (event 21 with bit 7, GET_HEALTH 90 bit 2). Since
//fw 0.2.105 the 0x33 check covers every capture (its prediction includes the divider's enable, so the gated encodes of
//Filter Off at a divided rate are checked too), the residual divider-0 legacy records only (its core A neighbours are
//5 ns away only there).
static uint8_t pc_enc_status(void *ctx)
{
  (void)ctx;
  return pc_hal_enc_status();
}

static void pc_enc_read(void *ctx, uint8_t core, uint32_t start, uint32_t count, uint8_t *dst, uint32_t stride)
{
  (void)ctx;
  pc_hal_read_core(core, start, count, dst, stride);
}

//1: the capture was discarded (re-armed, or ABORTED when the re-arm failed)
static int pc_enc_rearm(pc_session *s, uint32_t start)
{
  eh_io    io = { s, pc_enc_status, pc_enc_read };
  int      mode, bad, act;
  uint32_t value;
  eh_note  n;
  pc_hw_enc e;

  //The running bitstream's check (enc_heal_hw.c), by the data when a rate / filter write came after this capture's
  //sampling reset (eh_capture_mode, fw 0.2.72)
  pc_hal_enc_state(&e);
  mode = eh_capture_mode(e.mode, pc_hal_enc_written());

  if((mode == EH_MODE_NONE) || ((mode == EH_MODE_DATA) && ((s->cap_divider != 0) || s->cap_wide)))
    return 0;

  //Sequencer runs: the data check cannot read lane sums or segments (0x1536 / 0x1537), and a run STOP ended is final
  if(s->cap_next.seq_mode && ((mode == EH_MODE_DATA) || s->seq_stop))
    return 0;

  bad = eh_check(&io, mode, start, s->cap_total_words, &value);
  act = eh_cap_step(&s->enc_cap, bad, value, &n);
  pc_hal_enc_note((uint8_t)((mode == EH_MODE_FLAG) ? EH_WHY_FLAG : EH_WHY_DATA), &n);

  if(act != EH_REARM)
  {
    //fw 0.2.79: the outlier counters of the accepted capture (the self-check, cap_stage.h; read only when the ADCs
    //ran at full rate, fw-capgate: cap_hw.c)
    pc_hal_cap_check();
    return 0;
  }

  if(pc_arm_hw(s, s->cap_pre_words, s->cap_total_words))
  {
    s->acq_state = PC_ACQ_ABORTED;
    return 1;
  }

  s->acq_state      = PC_ACQ_ARMED;
  s->fpga_done      = 0;
  s->fpga_triggered = 0;
  s->host_forced    = 0;
  s->arm_ms         = pc_hal_ms();
  return 1;
}

void pc_acq_service(pc_session *s)
{
  int done, trig;

  pc_hw_ui u;

  if((s->acq_state != PC_ACQ_ARMED) && (s->acq_state != PC_ACQ_TRIGGERED))
    return;

  //RUN pressed on the screen (or anything else that let the UI arm): the host single is lost
  pc_hal_ui_read(&u);

  if(u.run)
  {
    pc_host_abort(s);
    return;
  }

  //Only 0x0A and 0x18: no touch scan, unlike fpga_done_conversion
  pc_hal_acq_poll(&done, &trig);

  //1.26: the trigger extension status (0x37, 0x34) while the capture is in flight, for GET_STATUS 48..51: 6 strobes
  if(!done)
    pc_hal_trig_status(s->trig_st);

  //Firmware auto mode: no trigger in time ends the capture now (0x1A = 0; the FPGA's sample time-out is long past).
  //0x153B latches the newest total words at a stop, so the forced record is contiguous
  if(s->fw_auto && !s->host_forced && !done && !trig && (s->acq_state == PC_ACQ_ARMED) &&
     ((pc_hal_ms() - s->arm_ms) >= s->auto_ms))
  {
    pc_hal_force();
    s->host_forced = 1;
    pc_hal_acq_poll(&done, &trig);
  }

  //A record the time-out ended is untriggered, whatever 0x18 says by now
  if(s->host_forced)
    trig = 0;

  //1.17: a sequencer run is triggered once it holds a triggered segment or record (0x18 is the current record's)
  if(s->cap_next.seq_mode && done)
  {
    uint8_t raw[8];
    pc_seq_status st;

    pc_hal_seq_status(raw);
    pc_seq_status_decode(raw, &st);
    s->cap_next.seq_done   = st.count;
    s->cap_next.seq_untrig = st.untriggered;

    if(s->seq_stop)
      s->cap_next.seq_flags |= 0x02;

    if(st.flags & PC_SEQ_ST_OVERFLOW)
      s->cap_next.seq_flags |= 0x04;

    trig = (s->cap_next.seq_mode == PC_SEQ_SEGMENTS) ? (st.count > st.untriggered) : (st.count != 0);
  }

  s->fpga_triggered = (uint8_t)trig;
  s->fpga_done      = (uint8_t)done;

  if(trig && (s->acq_state == PC_ACQ_ARMED))
    s->acq_state = PC_ACQ_TRIGGERED;

  if(done)
  {
    pc_hw_channel c1, c2;
    uint16_t addr  = pc_hal_acq_finish();                                            //BENCH: T5 (trigger_addr alignment)
    uint32_t start = pc_ring_mod((int64_t)addr - s->cap_pre_words, PC_FPGA_RING_WORDS);
    uint32_t samples = (uint32_t)s->cap_total_words * (s->cap_wide ? 1 : 2);
    uint32_t pre_samples = (s->cap_wide ? (uint32_t)s->cap_pre_words : (uint32_t)s->cap_pre_words * 2) + s->cap_ext_shift;
    uint8_t  mask;

    if(pc_enc_rearm(s, start))
      return;

    //Into the trace buffers for the enabled channels, so the UI shows the capture (it redraws every pass). An averaging
    //run leaves its last record in the ring as a normal capture; a segment run has none (the screen keeps its traces)
    pc_hal_channel_read(0, &c1);
    pc_hal_channel_read(1, &c2);
    mask = (uint8_t)((c1.enable ? 0x01 : 0) | (c2.enable ? 0x02 : 0));

    if(s->cap_next.seq_mode == PC_SEQ_SEGMENTS)
      mask = 0;

    if(mask && (samples <= pc_hal_trace_capacity()))
      s->trace_sw_index = pc_hal_trace_build(start, samples, pre_samples, mask);

    s->auto_timeout_hit = !trig;                                                     //BENCH: T6
    s->acq_state        = PC_ACQ_DONE;
    pc_capture_finish(s, &s->cap_next, addr, trig);
    remote_host_capture();
    s->trace_capture_id = s->capture_id;
    s->trace_mask       = mask;
  }
}


//----------------------------------------------------------------------------------------------------------------------------------

//Every main-loop pass after the MAIN poll: the PC indicator in the top bar. Steady while DTR is up or a frame came
//within PC_HOST_ACTIVE_MS, redrawn every PC_CHIP_REDRAW_MS (UI redraws of the top bar paint over it).
void pc_ui_service(pc_session *s)
{
  uint32_t now = pc_hal_ms();
  uint8_t  st;

  if(s->in_poll)
    return;

  s->in_poll = 1;

  st = (pc_hal_dtr() || (s->frame_seen && ((now - s->last_frame_ms) < PC_HOST_ACTIVE_MS))) ? 1 : 0;

  if((st != s->chip_state) || (st && ((now - s->chip_ms) >= PC_CHIP_REDRAW_MS)))
  {
    pc_hal_indicator(st);
    s->chip_state = st;
    s->chip_ms    = now;
  }

  s->in_poll = 0;
}

int pc_ui_chip_shown(const pc_session *s)
{
  return s->chip_state != 0;
}

//----------------------------------------------------------------------------------------------------------------------------------
