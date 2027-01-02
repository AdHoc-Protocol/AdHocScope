/* What the console asks of the tester, carried out a piece at a time from the main loop, and the replies. Nothing here
   touches a register: the hardware is behind hw.h, so the same file runs on a computer against a simulated part. */
#include <string.h>
#include "hw.h"
#include "store.h"
#include "tester.h"

#define VERSION_MAJOR 1
#define VERSION_MINOR 1
#define VERSION_PATCH 0

#define TICKS_PER_US (TIMER_HZ / 1000000u)
#define SETTLE_MOST 10000000u                           /* us */
#define DISCHARGE_MOST (12u * TIMER_HZ)
#define AVERAGES_MOST 4096
#define REPEATS_MOST 10000
#define GATE_LEAST_MS 10
#define GATE_MOST_MS 10000
#define MAX_STEPS gen·__·Console_ProbeRun·steps·ARRAY_LEN_MAX
#define MAX_POINTS gen·__·Device_TransientData·tp1·ARRAY_LEN_MAX

/* ---------------------------------------------------------------- what runs */

static enum { IDLE, PROBE, RECORD, DISCHARGE } doing;
static uint8_t phase;
static uint32_t since;                                  /* ticks at the start of what is waited for */
static uint16_t command_id;

/* The steps of a ProbeRun are run out of the list they were received into: the pack is given ours in its place, so
   nothing is copied and, after the first run of each, nothing is allocated. */
static adhoc·collections·StepList steps;

static union {
    struct {
        uint32_t at;
    } probe;
    struct {
        hw_record_t r;
        uint32_t settle_us, period;
        uint32_t repeats, done;
    } record;
} job;

/* The record: the sums of its repeats and, in the same memory, the points that go to the console - out[t][i] lies at or
   before sum[t][i], so the sums are turned into points in place, going upwards. One repeat needs no sums: DMA writes
   out itself. A record pack that waits to be sent holds off the next record ( Busy ). */
static union {
    uint32_t sum[PROBES][MAX_POINTS];
    uint16_t out[PROBES][MAX_POINTS];
} acc;
static uint16_t taken[PROBES][MAX_POINTS];             /* a repeat of several, by DMA */

/* ---------------------------------------------------------------- the replies: a pack is not touched while queued */

static gen·__·Device_Info info_pack;
static gen·__·Calibration cal_pack;
static gen·__·Device_ProbeReadings readings_pack;
static gen·__·Device_TransientData record_pack;
static gen·__·Device_Discharged discharged_pack;
static gen·__·Device_CounterReading counter_pack;
static gen·__·Device_Button button_pack;
static gen·__·Device_Done done_pack;
static uint16_t readings[PROBES][MAX_STEPS];

enum { W_INFO = 1, W_CAL = 2, W_READINGS = 4, W_RECORD = 8, W_DISCHARGED = 16, W_COUNTER = 32, W_BUTTON = 64, W_DONE = 128 };
static uint32_t due, flying;
static uint8_t problem_due;                             /* code + 1 */
static uint16_t problem_id;

static void problem(uint16_t id, gen·__·Device_Problem_Code code) {
    problem_id = id;
    problem_due = (uint8_t)(code + 1);
}

/* ---------------------------------------------------------------- the frequency counter */

static struct {
    uint8_t on, by8, have_first, duty, reports;
    uint32_t every, gate, first, since;                 /* gate and times in ticks */
    uint32_t cycle, high;
} counter;

static void counter_restart(void) {
    counter.have_first = counter.duty = counter.reports = 0;
    counter.since = hw_ticks();
    hw_counter_start(counter.every, counter.by8);
}

static void counter_report(uint32_t periods, uint32_t span) {
    if (flying & W_COUNTER) return;
    counter_pack.periods = periods;
    counter_pack.span_ticks = span;
    counter_pack.cycle_ticks = periods ? counter.cycle : 0;
    counter_pack.high_ticks = periods ? counter.high : 0;
    counter_pack.timer_hz = TIMER_HZ;
    due |= W_COUNTER;
}

static void counter_run(void) {
    if (!counter.on) return;
    const uint32_t now = hw_ticks();
    if (counter.duty) {
        uint32_t cycle, high;
        if (hw_duty_done(&cycle, &high)) { counter.cycle = cycle; counter.high = high; }
        else if (now - counter.since < counter.gate + TIMER_HZ / 2u) return;
        else counter.cycle = counter.high = 0;
        counter_restart();
        return;
    }
    uint32_t t;
    const int got = hw_counter_capture(&t);
    if (got == 2) {                                     /* the edges come faster than the loop reads */
        counter.every = counter.every < 0x10000u ? counter.every * 64u : 0x400000u;
        counter_restart();
        return;
    }
    if (got == 0) {
        const uint32_t most = counter.gate < TIMER_HZ / 2u ? 2u * TIMER_HZ : 4u * counter.gate;
        if (now - counter.since < most) return;
        counter.cycle = counter.high = 0;
        counter_report(0, 0);
        counter.every = 1;
        counter.by8 ^= 1;                               /* a slow input, then a fast one, in turn */
        counter_restart();
        return;
    }
    if (!counter.have_first) {
        counter.have_first = 1;
        counter.first = t;
        counter.since = now;
        return;
    }
    const uint32_t span = t - counter.first;
    if (!span) return;
    const uint32_t periods = counter.every * (counter.by8 ? 8u : 1u);
    /* the frequency is only compared: hz < limit is periods * TIMER_HZ < limit * span, no 64-bit division */
    const uint64_t scaled = (uint64_t)periods * TIMER_HZ;
    counter.first = t;
    counter.since = now;

    /* the input divider and the edges between captures, for the next measurements */
    uint32_t every = counter.every;
    uint8_t by8 = counter.by8;
    if (by8 && scaled < (uint64_t)span * 5000000u) { by8 = 0; every = every < 0x200000u ? every * 8u : every; }
    else if (!by8 && scaled >= (uint64_t)span * 20000001u) { by8 = 1; every = every / 8u ? every / 8u : 1u; }
    if (span < counter.gate / 2u || (span > counter.gate * 2u && every > 1)) {
        const float want = (float)every * (float)counter.gate / (float)span;    /* a divider: a float is enough */
        every = want >= (float)0x400000u ? 0x400000u : want >= 1.0f ? (uint32_t)want : 1u;
    }
    if (every != counter.every || by8 != counter.by8) {
        counter.every = every;
        counter.by8 = by8;
        counter_restart();
        return;
    }
    counter_report(periods, span);
    if (!by8 && ++counter.reports >= 20u) { counter.by8 = 1; counter.every = 1; counter_restart(); return; }
    if (scaled < (uint64_t)span * 1000000u) {           /* slow enough for the high part of a period */
        counter.duty = 1;
        counter.since = now;
        hw_duty_start();
    }
}

/* ---------------------------------------------------------------- what the console says */

static void pins_of(const gen·__·Pins *p, hw_pins_t *to) {
    const gen·__·ProbeDrive d[PROBES] = {gen·__·Pins·tp1(p), gen·__·Pins·tp2(p), gen·__·Pins·tp3(p)};
    for (int t = 0; t < PROBES; t++) {
        to->drive[t][R100] = gen·__·ProbeDrive·r100(&d[t]);
        to->drive[t][R680] = gen·__·ProbeDrive·r680(&d[t]);
        to->drive[t][R470K] = gen·__·ProbeDrive·r470k(&d[t]);
        to->dac[t] = gen·__·ProbeDrive·dac_hasValue(&d[t]) ? gen·__·ProbeDrive·dac(&d[t]) : 0;
    }
}

/* Analog is a thing of the 470 kohm pin only. */
static int pins_valid(const hw_pins_t *p) {
    for (int t = 0; t < PROBES; t++)
        if (p->drive[t][R100] == DRIVE_ANALOG || p->drive[t][R680] == DRIVE_ANALOG) return 0;
    return 1;
}

/* What floats or is analog stays so through a record: only levels switch. */
static int pins_switch(const hw_pins_t *a, const hw_pins_t *b) {
    for (int t = 0; t < PROBES; t++)
        for (int s = 0; s < SERIES; s++) {
            const int level_a = a->drive[t][s] == DRIVE_LOW || a->drive[t][s] == DRIVE_HIGH;
            const int level_b = b->drive[t][s] == DRIVE_LOW || b->drive[t][s] == DRIVE_HIGH;
            if (level_a != level_b || (!level_a && a->drive[t][s] != b->drive[t][s])) return 0;
        }
    return 1;
}

static void on_probe_run(gen·__·Console_ProbeRun *p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)c; (void)a;
    if (doing != IDLE || (flying | due) & W_READINGS) { problem(p->id, gen·__·Device_Problem_Code·Busy); return; }
    const int32_t n = p->steps_some ? p->steps.size : 0;
    if (n < 1 || n > MAX_STEPS) { problem(p->id, gen·__·Device_Problem_Code·BadRequest); return; }
    for (int32_t i = 0; i < n; i++) {
        hw_pins_t pins;
        pins_of(&gen·__·Console_ProbeRun·steps_at(p, i)->pins, &pins);
        if (!pins_valid(&pins)) { problem(p->id, gen·__·Device_Problem_Code·BadRequest); return; }
    }
    const adhoc·collections·StepList spare = steps;     /* the lists change places */
    steps = p->steps;
    p->steps = spare;
    job.probe.at = 0;
    command_id = p->id;
    phase = 0;
    doing = PROBE;
}

static void on_transient_run(gen·__·Console_TransientRun *p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)c; (void)a;
    if (doing != IDLE || (flying | due) & W_RECORD) { problem(p->id, gen·__·Device_Problem_Code·Busy); return; }
    hw_record_t *r = &job.record.r;
    memset(r, 0, sizeof *r);
    pins_of(&p->before, &r->before);
    pins_of(&p->after, &r->after);
    r->has_back = gen·__·Console_TransientRun·back_hasValue(p);
    if (r->has_back) pins_of(&p->back, &r->back);
    r->sample = gen·__·Console_TransientRun·sample(p);
    r->buffered = gen·__·Console_TransientRun·buffered(p);
    r->period_ticks = p->period_ticks;
    r->delay_ticks = p->delay_ticks;
    r->pre = p->pre;
    r->back_at = p->back_at;
    r->points = p->points;                               /* uint16 both */
    const uint32_t repeats = p->repeats < 1 ? 1 : p->repeats > REPEATS_MOST ? REPEATS_MOST : p->repeats;
    if (!pins_valid(&r->before) || !pins_switch(&r->before, &r->after) || (r->has_back && !pins_switch(&r->before, &r->back))
        || p->points > MAX_POINTS || !hw_record_check(r, &job.record.period)) {
        problem(p->id, gen·__·Device_Problem_Code·BadRequest);
        return;
    }
    job.record.settle_us = p->settle_us < SETTLE_MOST ? p->settle_us : SETTLE_MOST;
    job.record.repeats = repeats;
    job.record.done = 0;
    command_id = p->id;
    phase = 0;
    doing = RECORD;
}

static void on_discharge(gen·__·Console_Discharge p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)c; (void)a;
    if (doing == RECORD) hw_record_stop();
    /* the run it cuts short is not done and says so: Busy - the instrument is wanted for something else */
    if (doing != IDLE) problem(command_id, gen·__·Device_Problem_Code·Busy);
    command_id = gen·__·Console_Discharge·id(&p);
    phase = 0;
    doing = DISCHARGE;
}

static void on_counter(gen·__·Console_CounterSetup p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)c; (void)a;
    const uint32_t gate = gen·__·Console_CounterSetup·gate_ms(&p);
    counter.on = gen·__·Console_CounterSetup·on(&p);
    counter.gate = (gate < GATE_LEAST_MS ? GATE_LEAST_MS : gate > GATE_MOST_MS ? GATE_MOST_MS : gate) * (TIMER_HZ / 1000u);
    counter.every = 1;
    counter.by8 = 1;
    counter.cycle = counter.high = 0;
    if (counter.on) counter_restart();
    else hw_counter_stop();
    due |= W_DONE;
}

static void on_get_state(gen·__·Console_GetState *p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)p; (void)c; (void)a;
    due |= W_INFO | W_CAL;
}

static void on_calibration(gen·__·Calibration *p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) {
    (void)c; (void)a;
    if (doing != IDLE) { problem(0, gen·__·Device_Problem_Code·Busy); return; }
#define TAKE(name) if (p->name##_some) memcpy(cal.name, p->name, sizeof cal.name)
    TAKE(pin_low_ohm);
    TAKE(pin_high_ohm);
    TAKE(r100_ohm);
    TAKE(r680_ohm);
    TAKE(r470k_ohm);
    TAKE(follower_offset);
    TAKE(lead_ohm);
    TAKE(c0_pf);
    TAKE(esr_zero_ohm);
#undef TAKE
    if (store_save()) due |= W_DONE;
    else problem(0, gen·__·Device_Problem_Code·FlashFailed);
    due |= W_CAL;
}

/* ---------------------------------------------------------------- the runs */

static int settled(uint32_t us) { return hw_ticks() - since >= us * TICKS_PER_US; }

static void list16(adhoc·collections·UShortList *l, bool *some, uint16_t *values, uint32_t n) {
    l->values = values;
    l->size = l->length = (int32_t)n;
    *some = true;
}

static void probe_run(void) {
    const gen·__·Step *s = adhoc·collections·StepList·get(&steps, (int32_t)job.probe.at);
    if (phase == 0) {
        hw_pins_t pins;
        pins_of(&s->pins, &pins);
        hw_pins(&pins);
        since = hw_ticks();
        phase = 1;
    }
    if (!settled(s->settle_us < SETTLE_MOST ? s->settle_us : SETTLE_MOST)) return;
    uint16_t v[PROBES];
    hw_read(s->averages < 1 ? 1 : s->averages > AVERAGES_MOST ? AVERAGES_MOST : s->averages,
            gen·__·Step·sample(s), gen·__·Step·buffered(s), v);
    for (int t = 0; t < PROBES; t++) readings[t][job.probe.at] = v[t];
    phase = 0;
    const uint32_t count = (uint32_t)steps.size;
    if (++job.probe.at < count) return;
    hw_idle();
    doing = IDLE;
    readings_pack.id = command_id;
    list16(&readings_pack.tp1, &readings_pack.tp1_some, readings[0], count);
    list16(&readings_pack.tp2, &readings_pack.tp2_some, readings[1], count);
    list16(&readings_pack.tp3, &readings_pack.tp3_some, readings[2], count);
    due |= W_READINGS;
}

static void record_run(void) {
    hw_record_t *r = &job.record.r;
    if (phase == 0) {
        hw_pins(&r->before);
        since = hw_ticks();
        phase = 1;
    }
    if (phase == 1) {
        if (!settled(job.record.settle_us)) return;
        since = hw_ticks();
        uint16_t *to[PROBES];
        for (int t = 0; t < PROBES; t++) to[t] = job.record.repeats == 1 ? acc.out[t] : taken[t];
        hw_record_start(r, to);
        phase = 2;
        return;
    }
    if (!hw_record_done()) {
        if ((uint64_t)(hw_ticks() - since) < (uint64_t)job.record.period * r->points + TIMER_HZ / 5u) return;
        hw_record_stop();
        hw_idle();
        doing = IDLE;
        problem(command_id, gen·__·Device_Problem_Code·BadRequest);
        return;
    }
    phase = 0;
    const uint32_t n = r->points, repeats = job.record.repeats;
    if (repeats > 1)
        for (int t = 0; t < PROBES; t++) {
            const uint16_t *from = taken[t];
            uint32_t *sum = acc.sum[t];
            if (job.record.done == 0) for (uint32_t i = 0; i < n; i++) sum[i] = from[i];
            else for (uint32_t i = 0; i < n; i++) sum[i] += from[i];
        }
    if (++job.record.done < repeats) return;
    hw_idle();
    doing = IDLE;
    /* sixteenths of a code; 4095 * REPEATS_MOST * 16 is far inside 32 bits */
    for (int t = 0; t < PROBES; t++)
        if (repeats == 1) for (uint32_t i = 0; i < n; i++) acc.out[t][i] = (uint16_t)(acc.out[t][i] * 16u);
        else for (uint32_t i = 0; i < n; i++) acc.out[t][i] = (uint16_t)((acc.sum[t][i] * 16u + repeats / 2u) / repeats);
    record_pack.id = command_id;
    record_pack.period_ticks = job.record.period;
    record_pack.delay_ticks = r->delay_ticks;
    record_pack.pre = r->pre;
    list16(&record_pack.tp1, &record_pack.tp1_some, acc.out[0], n);
    list16(&record_pack.tp2, &record_pack.tp2_some, acc.out[1], n);
    list16(&record_pack.tp3, &record_pack.tp3_some, acc.out[2], n);
    due |= W_RECORD;
}

/* Every probe to ground through 680 ohm; below 2 V through 100 ohm too ( 16 mA at most ), until all read nothing.
   Grounded alike at both ends a capacitor shows half of itself at one and, below ground, nothing at the other. So once
   all read nothing, each probe in turn is left on its 680 ohm alone: the others hold near ground and it shows nearly
   the whole of the capacitor. */
static void discharge_run(void) {
    static hw_pins_t pins;
    static uint32_t started, waited;
    static uint8_t alone;                               /* the probe that is on 680 ohm alone, plus 1; 0 - none */
    if (phase == 0) {
        memset(&pins, 0, sizeof pins);
        for (int t = 0; t < PROBES; t++) pins.drive[t][R680] = DRIVE_LOW;
        hw_pins(&pins);
        started = since = hw_ticks();
        waited = 0;
        alone = 0;
        phase = 1;
        return;
    }
    if (!settled(1000)) return;
    since = hw_ticks();
    waited += since - started;
    started = since;
    uint16_t v[PROBES];
    hw_read(16, 4, 0, v);
    const uint32_t vdda = hw_vdda_mv();
    uint32_t mv[PROBES], all = 1;
    for (int t = 0; t < PROBES; t++) {
        mv[t] = (uint32_t)v[t] * vdda / 65520u;
        if (mv[t] < 2000u) pins.drive[t][R100] = DRIVE_LOW;
        if (mv[t] >= 10u) all = 0;
    }
    const int done = all && alone == PROBES;
    alone = all && !done ? (uint8_t)(alone + 1u) : 0;
    if (alone) pins.drive[alone - 1u][R100] = DRIVE_FLOAT;
    hw_pins(&pins);
    if (!done && waited < DISCHARGE_MOST) return;
    hw_idle();
    doing = IDLE;
    if (!done) { problem(command_id, gen·__·Device_Problem_Code·ProbeLive); return; }
    if ((flying | due) & W_DISCHARGED) return;
    discharged_pack.id = command_id;
    discharged_pack.tp1_mv = (uint16_t)mv[0];
    discharged_pack.tp2_mv = (uint16_t)mv[1];
    discharged_pack.tp3_mv = (uint16_t)mv[2];
    discharged_pack.took_ms = waited / (TIMER_HZ / 1000u);
    due |= W_DISCHARGED;
}

/* ---------------------------------------------------------------- the replies go out */

static void fill_info(void) {
    info_pack.major = VERSION_MAJOR;
    info_pack.minor = VERSION_MINOR;
    info_pack.patch = VERSION_PATCH;
    uint32_t uid[3];
    hw_uid(uid);
    for (int i = 0; i < 3; i++) info_pack.uid[i] = uid[i];
    info_pack.uid_some = true;
    info_pack.hse_hz = hw_hse_hz();
    info_pack.vdda_mv = (uint16_t)hw_vdda_mv();
}

static void fill_cal(void) {
#define GIVE(name) memcpy(cal_pack.name, cal.name, sizeof cal.name); cal_pack.name##_some = true
    GIVE(pin_low_ohm);
    GIVE(pin_high_ohm);
    GIVE(r100_ohm);
    GIVE(r680_ohm);
    GIVE(r470k_ohm);
    GIVE(follower_offset);
    GIVE(lead_ohm);
    GIVE(c0_pf);
    GIVE(esr_zero_ohm);
#undef GIVE
}

static void send_replies(gen·Usb·Connection *conn) {
#define SEND(bit, fill, name, pack)                                                     \
    if (due & (bit) && !(flying & (bit))) {                                             \
        fill;                                                                           \
        if (gen·Usb·Actor0·Start·send_##name(&pack, conn)) { due &= ~(uint32_t)(bit); flying |= (bit); } \
    }
    SEND(W_INFO, fill_info(), Device_Info, info_pack)
    SEND(W_CAL, fill_cal(), Calibration, cal_pack)
    SEND(W_READINGS, (void)0, Device_ProbeReadings, readings_pack)
    SEND(W_RECORD, (void)0, Device_TransientData, record_pack)
    SEND(W_DISCHARGED, (void)0, Device_Discharged, discharged_pack)
    SEND(W_COUNTER, (void)0, Device_CounterReading, counter_pack)
    SEND(W_BUTTON, (void)0, Device_Button, button_pack)
    if (!(due & (W_INFO | W_CAL))) SEND(W_DONE, (void)0, Device_Done, done_pack)
#undef SEND
    if (problem_due) {
        gen·__·Device_Problem p = gen·__·Device_Problem·from_u64(gen·__·Device_Problem·DEFAULT);
        gen·__·Device_Problem·set_id(&p, problem_id);
        gen·__·Device_Problem·set_code(&p, (gen·__·Device_Problem_Code)(problem_due - 1));
        if (gen·Usb·Actor0·Start·send_Device_Problem(p, conn)) problem_due = 0;
    }
}

#define SENT_HANDLER(fn, type, bit) \
    static void fn(const type *p, gen·Usb·Connection *c, gen·Usb·Actor0 *a) { (void)p; (void)c; (void)a; flying &= ~(uint32_t)(bit); }
SENT_HANDLER(sent_info, gen·__·Device_Info, W_INFO)
SENT_HANDLER(sent_cal, gen·__·Calibration, W_CAL)
SENT_HANDLER(sent_readings, gen·__·Device_ProbeReadings, W_READINGS)
SENT_HANDLER(sent_record, gen·__·Device_TransientData, W_RECORD)
SENT_HANDLER(sent_discharged, gen·__·Device_Discharged, W_DISCHARGED)
SENT_HANDLER(sent_counter, gen·__·Device_CounterReading, W_COUNTER)
SENT_HANDLER(sent_button, gen·__·Device_Button, W_BUTTON)
SENT_HANDLER(sent_done, gen·__·Device_Done, W_DONE)

/* ---------------------------------------------------------------- the loop */

void tester_init(void) {
    store_load();
    hw_init();

    adhoc·collections·StepList·init(&steps, 0);
    gen·__·Device_Info·init(&info_pack);
    gen·__·Calibration·init(&cal_pack);
    gen·__·Device_ProbeReadings·init(&readings_pack);
    gen·__·Device_TransientData·init(&record_pack);
    gen·__·Device_Discharged·init(&discharged_pack);
    gen·__·Device_CounterReading·init(&counter_pack);
    gen·__·Device_Button·init(&button_pack);
    gen·__·Device_Done·init(&done_pack);

#define ON(name, f) gen·Usb·Actor0·Start·on_receive_d·##name##·add(f)
    ON(Console_GetState, on_get_state);
    ON(Console_ProbeRun, on_probe_run);
    ON(Console_TransientRun, on_transient_run);
    ON(Console_Discharge, on_discharge);
    ON(Console_CounterSetup, on_counter);
    ON(Calibration, on_calibration);
#undef ON
#define SENT(name, f) gen·Usb·Actor0·Start·on_serialize_d·##name##·add(f)
    SENT(Device_Info, sent_info);
    SENT(Calibration, sent_cal);
    SENT(Device_ProbeReadings, sent_readings);
    SENT(Device_TransientData, sent_record);
    SENT(Device_Discharged, sent_discharged);
    SENT(Device_CounterReading, sent_counter);
    SENT(Device_Button, sent_button);
    SENT(Device_Done, sent_done);
#undef SENT
}

void tester_reset(void) {
    if (doing == RECORD) hw_record_stop();
    doing = IDLE;
    hw_idle();
    counter.on = 0;
    hw_counter_stop();
    due = flying = 0;
    problem_due = 0;
}

void tester_run(gen·Usb·Connection *conn) {
    switch (doing) {
    case PROBE: probe_run(); break;
    case RECORD: record_run(); break;
    case DISCHARGE: discharge_run(); break;
    default: break;
    }
    counter_run();
    if (hw_button()) due |= W_BUTTON;
    send_replies(conn);
}
