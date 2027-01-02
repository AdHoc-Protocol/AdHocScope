/* hw.h against a circuit instead of a chip: the three probes with their resistors and the parts named on the command
   line, solved in time. What the firmware and the console do with them runs as on the board; what this file assumes
   about the parts is only as good as its models - it checks the programs, not the electronics. */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "hw.h"
#include "sim.h"

#define VDDA 3.3
#define PIN_LOW 20.0                        /* ohms of a pin that drives, not quite what the console assumes */
#define PIN_HIGH 35.0
#define OHM_100 100.4
#define OHM_680 680.3
#define OHM_470K 470200.0
#define DAC_OHM 12000.0
#define STRAY 15e-12                        /* of a probe to ground */
#define NOISE 1.0                           /* codes, rms */
#define VT 0.02585

enum { RES, CAP, IND, DIODE, BJT, MOS, JFET, SCR, TRIAC };

typedef struct {
    int kind, p[3], inner;                  /* nodes; `inner` - a node of its own ( the series resistance ) */
    double value, series, is, n;            /* per kind */
    int type;                               /* +1 NPN and N channel, -1 PNP and P */
    double state, was;                      /* the voltage of a capacitor, the current of a coil, the latch */
} part_t;

#define MAX_PARTS 12
#define GROUND 0                            /* node numbers: 0 ground, 1..3 the probes, 4.. inner */
#define MAX_NODES (4 + MAX_PARTS)

static part_t parts[MAX_PARTS];
static int part_count, node_count = 4;
static hw_pins_t pins;
static double v[MAX_NODES];                 /* voltages now */
static double stray_was[4];
static double now;                          /* seconds */
static double signal_hz, signal_duty = 0.5;

static void die(const char *why) { fprintf(stderr, "tester-sim: %s\n", why); exit(2); }

static int node_of(const char *s) {
    const int p = atoi(s);
    if (p < 1 || p > 3) die("a probe is 1, 2 or 3");
    return p;
}

/* "R:1:2:4700", see sim.h */
void sim_part(const char *text) {
    char copy[128], *f[8];
    int n = 0;
    snprintf(copy, sizeof copy, "%s", text);
    for (char *t = strtok(copy, ":"); t && n < 8; t = strtok(NULL, ":")) f[n++] = t;
    if (n < 2) die("a part is KIND:probe:probe[:value]");
    if (!strcmp(f[0], "F")) {
        signal_hz = atof(f[1]);
        if (n > 2) signal_duty = atof(f[2]);
        return;
    }
    if (part_count >= MAX_PARTS) die("too many parts");
    part_t *q = &parts[part_count++];
    memset(q, 0, sizeof *q);
    q->type = 1;
    const char *k = f[0];
    if (!strcmp(k, "R") || !strcmp(k, "C") || !strcmp(k, "L") || !strcmp(k, "D") || !strcmp(k, "LED") || !strcmp(k, "SCHOTTKY")) {
        if (n < 3) die("two probes are wanted");
        q->p[0] = node_of(f[1]);
        q->p[1] = node_of(f[2]);
        if (!strcmp(k, "R")) { q->kind = RES; q->value = n > 3 ? atof(f[3]) : 1000; }
        else if (!strcmp(k, "C")) {
            q->kind = CAP;
            q->value = n > 3 ? atof(f[3]) : 1e-6;
            q->series = n > 4 ? atof(f[4]) : 0.01;
            q->inner = node_count++;
        } else if (!strcmp(k, "L")) { q->kind = IND; q->value = n > 3 ? atof(f[3]) : 1e-3; q->series = n > 4 ? atof(f[4]) : 5; }
        else {
            q->kind = DIODE;
            q->value = 10e-12;                                          /* of the junction */
            if (!strcmp(k, "D")) { q->is = 2e-9; q->n = 1.75; }
            else if (!strcmp(k, "LED")) { q->is = 1e-18; q->n = 2; q->value = 30e-12; }
            else { q->is = 1e-7; q->n = 1.05; q->value = 60e-12; }
        }
        return;
    }
    if (n < 4) die("three probes are wanted");
    for (int i = 0; i < 3; i++) q->p[i] = node_of(f[1 + i]);
    if (!strcmp(k, "NPN") || !strcmp(k, "PNP")) {                       /* base, collector, emitter */
        q->kind = BJT;
        q->type = k[0] == 'N' ? 1 : -1;
        q->value = n > 4 ? atof(f[4]) : 200;                            /* the gain */
    } else if (!strcmp(k, "NMOS") || !strcmp(k, "PMOS")) {              /* gate, drain, source */
        q->kind = MOS;
        q->type = k[0] == 'N' ? 1 : -1;
        q->value = n > 4 ? atof(f[4]) : 1.8;                            /* the threshold */
    } else if (!strcmp(k, "NJFET") || !strcmp(k, "PJFET")) {            /* gate, drain, source */
        q->kind = JFET;
        q->type = k[0] == 'N' ? 1 : -1;
        q->value = n > 4 ? atof(f[4]) : 1.5;                            /* the pinch off */
        q->series = n > 5 ? atof(f[5]) : 8e-3;                          /* IDSS */
    } else if (!strcmp(k, "SCR") || !strcmp(k, "TRIAC")) {              /* gate, anode or T2, cathode or T1 */
        q->kind = k[0] == 'S' ? SCR : TRIAC;
    } else die("unknown part");
}

/* ---------------------------------------------------------------- the solver */

static double diode_current(double u, double is, double n) {
    const double x = u / (n * VT);
    if (x > 40) return is * (exp(40) * (1 + (x - 40)) - 1) + u * 1e-10;
    return is * (exp(x) - 1) + u * 1e-10;
}

/* Current from the drain to the source of a channel that conducts `over` volts above its threshold. */
static double channel(double over, double vds, double k) {
    if (over <= 0) return 0;
    return vds < over ? k * (over * vds - vds * vds / 2) : k * over * over / 2;
}

/* What leaves every node, at the voltages `u`, the step being `dt` seconds. */
static void currents(const double *u, double dt, double *out) {
    for (int i = 0; i < node_count; i++) out[i] = 0;
#define FLOW(a, b, amps) do { const double x = (amps); out[a] += x; out[b] -= x; } while (0)
    for (int p = 0; p < PROBES; p++) {
        const int node = p + 1;
        const double ohm[SERIES] = {OHM_100, OHM_680, OHM_470K};
        for (int s = 0; s < SERIES; s++) {
            const int d = pins.drive[p][s];
            if (d == DRIVE_HIGH) out[node] += (u[node] - VDDA) / (ohm[s] + PIN_HIGH);
            else if (d == DRIVE_LOW) out[node] += u[node] / (ohm[s] + PIN_LOW);
            else if (d == DRIVE_ANALOG) out[node] += (u[node] - pins.dac[p] / 4095.0 * VDDA) / (ohm[s] + DAC_OHM);
        }
        out[node] += STRAY / dt * (u[node] - stray_was[node]) + u[node] * 1e-11;
    }
    for (int i = 0; i < part_count; i++) {
        part_t *q = &parts[i];
        const int a = q->p[0], b = q->p[1], c = q->p[2];
        switch (q->kind) {
        case RES: FLOW(a, b, (u[a] - u[b]) / q->value); break;
        case CAP:
            FLOW(a, q->inner, (u[a] - u[q->inner]) / (q->series > 1e-3 ? q->series : 1e-3));
            FLOW(q->inner, b, q->value / dt * (u[q->inner] - u[b] - q->state));
            break;
        case IND: FLOW(a, b, (u[a] - u[b] + q->value / dt * q->state) / (q->series + q->value / dt)); break;
        case DIODE:
            FLOW(a, b, diode_current(u[a] - u[b], q->is, q->n));
            FLOW(a, b, q->value / dt * (u[a] - u[b] - q->state));
            break;
        case BJT: {                                                     /* a - base, b - collector, c - emitter */
            const double s = q->type, is = 1e-14, vbe = s * (u[a] - u[c]), vbc = s * (u[a] - u[b]);
            const double f = diode_current(vbe, is, 1), r = diode_current(vbc, is, 1);
            const double ct = f - r, ibe = f / q->value, ibc = r / 4;
            FLOW(b, c, s * ct);
            FLOW(a, c, s * ibe + 10e-12 / dt * (u[a] - u[c] - q->state));
            FLOW(a, b, s * ibc + 8e-12 / dt * (u[a] - u[b] - q->was));
            break;
        }
        case MOS: {                                                     /* a - gate, b - drain, c - source */
            const double s = q->type, vd = s * u[b], vs = s * u[c], vgate = s * u[a], k = 0.5;
            const double amps = vd >= vs ? channel(vgate - vs - q->value, vd - vs, k) : -channel(vgate - vd - q->value, vs - vd, k);
            FLOW(b, c, s * amps);
            FLOW(s > 0 ? c : b, s > 0 ? b : c, diode_current(s * (u[c] - u[b]), 2e-9, 1.75));
            FLOW(a, c, 500e-12 / dt * (u[a] - u[c] - q->state));
            FLOW(a, b, 40e-12 / dt * (u[a] - u[b] - q->was));
            break;
        }
        case JFET: {
            const double s = q->type, vd = s * u[b], vs = s * u[c], vgate = s * u[a], beta = q->series / (q->value * q->value);
            const double amps = vd >= vs ? channel(vgate - vs + q->value, vd - vs, 2 * beta) : -channel(vgate - vd + q->value, vs - vd, 2 * beta);
            FLOW(b, c, s * amps);
            FLOW(s > 0 ? a : c, s > 0 ? c : a, diode_current(s * (u[a] - u[c]), 1e-12, 1.5));
            FLOW(s > 0 ? a : b, s > 0 ? b : a, diode_current(s * (u[a] - u[b]), 1e-12, 1.5));
            FLOW(a, c, 5e-12 / dt * (u[a] - u[c] - q->state));
            break;
        }
        case SCR:                                                       /* a - gate, b - anode, c - cathode */
            FLOW(a, c, diode_current(u[a] - u[c], 2e-10, 1.6));
            if (q->was > 0) FLOW(b, c, diode_current(u[b] - u[c], 1e-10, 1.6));
            else FLOW(b, c, (u[b] - u[c]) * 1e-9);
            break;
        case TRIAC:                                                     /* a - gate, b - T2, c - T1 */
            FLOW(a, c, (u[a] - u[c]) / 90);
            if (q->was > 0) FLOW(b, c, diode_current(u[b] - u[c], 1e-10, 1.6));
            else if (q->was < 0) FLOW(c, b, diode_current(u[c] - u[b], 1e-10, 1.6));
            else FLOW(b, c, (u[b] - u[c]) * 1e-9);
            break;
        }
    }
#undef FLOW
}

/* One step of backward Euler: Newton with a Jacobian taken by differences. */
static void step(double dt) {
    for (int i = 0; i < 4; i++) stray_was[i] = v[i];
    const int n = node_count - 1;
    for (int round = 0; round < 100; round++) {
        double f[MAX_NODES], g[MAX_NODES], jac[MAX_NODES][MAX_NODES + 1], probe[MAX_NODES];
        currents(v, dt, f);
        for (int c = 0; c < n; c++) {
            memcpy(probe, v, sizeof probe);
            probe[c + 1] += 1e-6;
            currents(probe, dt, g);
            for (int r = 0; r < n; r++) jac[r][c] = (g[r + 1] - f[r + 1]) / 1e-6;
        }
        for (int r = 0; r < n; r++) jac[r][n] = -f[r + 1];
        for (int c = 0; c < n; c++) {                                   /* Gauss with the largest pivot */
            int best = c;
            for (int r = c + 1; r < n; r++) if (fabs(jac[r][c]) > fabs(jac[best][c])) best = r;
            for (int k = c; k <= n; k++) { const double t = jac[c][k]; jac[c][k] = jac[best][k]; jac[best][k] = t; }
            if (fabs(jac[c][c]) < 1e-30) continue;
            for (int r = 0; r < n; r++) {
                if (r == c) continue;
                const double m = jac[r][c] / jac[c][c];
                for (int k = c; k <= n; k++) jac[r][k] -= m * jac[c][k];
            }
        }
        double worst = 0;
        for (int c = 0; c < n; c++) {
            double d = fabs(jac[c][c]) < 1e-30 ? 0 : jac[c][n] / jac[c][c];
            if (d > 0.1) d = 0.1;                                       /* junctions are steep */
            if (d < -0.1) d = -0.1;
            v[c + 1] += d;
            if (fabs(d) > worst) worst = fabs(d);
        }
        if (worst < 1e-7) break;
    }
    /* what the step leaves behind */
    for (int i = 0; i < part_count; i++) {
        part_t *q = &parts[i];
        const int a = q->p[0], b = q->p[1], c = q->p[2];
        if (q->kind == CAP) q->state = v[q->inner] - v[b];
        else if (q->kind == IND) q->state = (v[a] - v[b] + q->value / dt * q->state) / (q->series + q->value / dt);
        else if (q->kind == DIODE) q->state = v[a] - v[b];
        else if (q->kind == BJT) { q->state = v[a] - v[c]; q->was = v[a] - v[b]; }
        else if (q->kind == MOS) { q->state = v[a] - v[c]; q->was = v[a] - v[b]; }
        else if (q->kind == JFET) q->state = v[a] - v[c];
        else if (q->kind == SCR || q->kind == TRIAC) {
            const double gate = q->kind == SCR ? diode_current(v[a] - v[c], 2e-10, 1.6) : (v[a] - v[c]) / 90;
            const double main = q->was > 0 ? diode_current(v[b] - v[c], 1e-10, 1.6)
                              : q->was < 0 ? -diode_current(v[c] - v[b], 1e-10, 1.6) : 0;
            const double u = v[b] - v[c];
            if (q->was != 0 && fabs(main) < 2e-3) q->was = 0;           /* below the holding current */
            else if (q->was == 0 && fabs(gate) > 2e-3 && fabs(u) > 0.5 && (q->kind == TRIAC || (gate > 0 && u > 0)))
                q->was = u > 0 ? 1 : -1;
        }
    }
    now += dt;
}

/* Time passes: fine steps after a change of the pins, coarser as things settle. */
static double fine = 1e-7;
static void pass(double seconds) {
    while (seconds > 1e-12) {
        double dt = fine < seconds ? fine : seconds;
        step(dt);
        seconds -= dt;
        fine *= 1.15;
        if (fine > 0.02) fine = 0.02;
    }
}

static void set_pins(const hw_pins_t *p) {
    if (memcmp(&pins, p, sizeof pins)) fine = 2e-8;
    pins = *p;
}

/* ---------------------------------------------------------------- the hardware of the firmware */

static double gauss(void) {
    static unsigned seed = 12345;
    double s = 0;
    for (int i = 0; i < 12; i++) {
        seed = seed * 1103515245u + 12345u;
        s += (seed >> 16 & 0x7FFF) / 32768.0;
    }
    return s - 6;
}

static int code_of(double volts, int buffered, int p) {
    static const double follower[PROBES] = {3, -2, 4};  /* the offsets of the amplifiers, codes */
    double c = volts / VDDA * 4095 + gauss() * NOISE + (buffered ? follower[p] : 0);
    return c < 0 ? 0 : c > 4095 ? 4095 : (int)(c + 0.5);
}

static uint32_t ticks_of(double seconds) { return (uint32_t)(uint64_t)(seconds * TIMER_HZ); }

int sim_busy;
int sim_pressed;

void hw_init(void) { memset(&pins, 0, sizeof pins); hw_idle(); }

uint32_t hw_ticks(void) {
    pass(50e-6);                            /* a turn of the loop of the firmware */
    sim_busy = 1;
    return ticks_of(now);
}

uint32_t hw_vdda_mv(void) { return (uint32_t)(VDDA * 1000); }
void hw_led(int on) { (void)on; }
int hw_button(void) { const int was = sim_pressed; sim_pressed = 0; return was; }
uint32_t hw_hse_hz(void) { return 8000000; }
void hw_uid(uint32_t uid[3]) { uid[0] = 0x51u; uid[1] = 0x1Au; uid[2] = 0x1u; }

void hw_pins(const hw_pins_t *p) { sim_busy = 1; set_pins(p); }

void hw_idle(void) {
    hw_pins_t p;
    memset(&p, 0, sizeof p);
    for (int t = 0; t < PROBES; t++) p.drive[t][R680] = DRIVE_LOW;
    set_pins(&p);
}

static const uint32_t conversion[8] = {60, 76, 100, 148, 240, 420, 1040, 2612};

void hw_read(uint32_t averages, uint32_t sample, int buffered, uint16_t out[PROBES]) {
    sim_busy = 1;
    pass((double)averages * conversion[sample & 7] / TIMER_HZ);
    for (int p = 0; p < PROBES; p++) {
        double sum = 0;
        const uint32_t n = averages < 64 ? averages : 64;
        for (uint32_t i = 0; i < n; i++) sum += code_of(v[p + 1], buffered, p);
        out[p] = (uint16_t)(sum * 16 / n + 0.5);
    }
}

int hw_record_check(const hw_record_t *r, uint32_t *period) {
    if (r->points < 2 || r->points > 1024 || r->pre >= r->points) return 0;
    if (r->has_back && (r->back_at <= r->pre || r->back_at >= r->points)) return 0;
    const uint32_t p = (r->period_ticks + 3u) & ~3u;
    if (p < conversion[r->sample & 7] + PERIOD_MARGIN || (uint64_t)p * r->points > (uint64_t)TIMER_HZ * RECORD_MOST_S) return 0;
    *period = p;
    return r->delay_ticks >= 1 && r->delay_ticks < p;
}

void hw_record_start(const hw_record_t *r, uint16_t *const to[PROBES]) {
    uint32_t period = 0;
    sim_busy = 1;
    hw_record_check(r, &period);
    const double T = (double)period / TIMER_HZ, after_sample = (double)r->delay_ticks / TIMER_HZ;
    for (uint32_t j = 0; j < r->points; j++) {
        for (int p = 0; p < PROBES; p++) to[p][j] = (uint16_t)code_of(v[p + 1], r->buffered, p);
        /* the pins switch `delay` after the sample of the point before the one they are named for */
        const hw_pins_t *next = j + 1 == r->pre ? &r->after : r->has_back && j + 1 == r->back_at ? &r->back : NULL;
        const double rest = next ? T - after_sample : T;
        if (next) {
            for (int k = 0; k < 4; k++) step(after_sample / 4);
            set_pins(next);
        }
        for (int k = 0; k < 6; k++) step(rest / 6);
    }
}

int hw_record_done(void) {
    sim_busy = 1;
    return 1;
}

void hw_record_stop(void) { }

/* The counter: captures come by the signal the command line names. */
static uint32_t cap_every = 1;
static int cap_by8;
static double cap_next, cap_step;

void hw_counter_start(uint32_t every, int by8) {
    cap_every = every;
    cap_by8 = by8;
    cap_step = signal_hz > 0 ? (double)every * (by8 ? 8 : 1) / signal_hz : 0;
    cap_next = now + cap_step;
}
void hw_counter_stop(void) { cap_step = 0; }

int hw_counter_capture(uint32_t *ticks) {
    sim_busy = 1;
    if (cap_step <= 0 || now < cap_next) return 0;
    if (now >= cap_next + cap_step) {
        while (cap_next <= now) cap_next += cap_step;
        return 2;
    }
    *ticks = ticks_of(cap_next);
    cap_next += cap_step;
    return 1;
}

void hw_duty_start(void) { }
int hw_duty_done(uint32_t *cycle, uint32_t *high) {
    if (signal_hz <= 0) return 0;
    *cycle = (uint32_t)(TIMER_HZ / signal_hz + 0.5);
    *high = (uint32_t)(TIMER_HZ / signal_hz * signal_duty + 0.5);
    return 1;
}
