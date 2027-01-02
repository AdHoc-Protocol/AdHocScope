/* The part of the acquisition that is arithmetic: no register is touched here. */
#include <string.h>
#include "clock.h"
#include "acq_core.h"

acq_run_t acq_run;

const clock_profile_t clock_profiles[CLOCK_PROFILES] = {
    [CLOCK_RATED]      = {170000000u, 4, 4},
    [CLOCK_CORE208]    = {208000000u, 4, 5},
    [CLOCK_CORE240]    = {240000000u, 4, 7},
    [CLOCK_CONVERTERS] = {170000000u, 2, 4},
};

const uint16_t acq_smp_half_cycles[8] = {5, 13, 25, 49, 95, 185, 495, 1281};

static inline uint32_t adc_div(void) { return clock_profiles[acq_profile()].adc_div; }

/* ---------------------------------------------------------------- how long a conversion takes */

/* 2.5 cycles of converters in turn an even number of times are made 3.5 ( SMPPLUS ): the period is then whole. */
static uint32_t half_cycles(const acq_plan_t *p, uint32_t b, uint32_t s) {
    const uint32_t smp = p->layout.smp[b][s], ways = p->layout.ways[p->layout.seq[b][s]];
    uint32_t half = acq_smp_half_cycles[smp];
    if (!smp && ways > 1 && !(ways & 1u)) half += 2u;
    return half;
}

uint32_t acq_conversion(const acq_plan_t *p, uint32_t b, uint32_t s) {
    return ((half_cycles(p, b, s) + 25u) * adc_div() / 2u) << p->oversample;
}

uint32_t acq_sampled_at(const acq_plan_t *p, uint32_t b, uint32_t s) {
    return p->oversample ? acq_conversion(p, b, s) / 2u : half_cycles(p, b, s) * adc_div() / 2u;
}

static uint32_t sequence_clocks(const acq_plan_t *p, uint32_t b) {
    uint32_t c = 0;
    for (uint32_t s = 0; s < p->layout.len[b]; s++) c += acq_conversion(p, b, s);
    return c;
}

static uint32_t longest_sequence(const acq_plan_t *p) {
    uint32_t most = 0;
    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        const uint32_t c = sequence_clocks(p, b);
        if (c > most) most = c;
    }
    return most;
}

/* ---------------------------------------------------------------- what is asked and what can be done */

/* The shortest period of the timer that asks each instant. */
static uint32_t shortest_instant(const acq_plan_t *p) {
    const uint32_t div = adc_div(), need = longest_sequence(p) + 2u * div;
    return need > 16u * div ? need : 16u * div;
}

/* The period of a timer of 16 bits and its prescaler, core clocks. */
static uint32_t timer_period(uint32_t rate, uint32_t unit_of) {
    uint32_t period = (uint32_t)(((uint64_t)core_hz + rate / 2u) / rate);
    const uint32_t psc = (period - 1u) / 65536u, unit = (psc + 1u) * unit_of;
    return (period + unit / 2u) / unit * unit;
}

/* A timer asks each instant; every converter converts its sequence once. */
static void triggered_plan(const acq_setup_t *s, acq_plan_t *p, uint32_t rate) {
    const uint32_t div = adc_div(), tmax = longest_sequence(p);
    uint32_t period = (uint32_t)(((uint64_t)core_hz + rate / 2u) / rate);
    if (period < shortest_instant(p)) period = shortest_instant(p);
    const uint32_t psc = (period - 1u) / 65536u;
    const uint32_t unit = (psc + 1u) * div;                 /* errata 2.7.11: every trigger on the same phase */
    uint32_t round = (period + unit / 2u) / unit * unit;
    if (round < tmax + 2u * div) round += unit;
    period = round;

    uint32_t osr = 0;
    if (s->acquire == ACQ_AVERAGE)
        while (osr < 8u && ((uint64_t)tmax << (osr + 1u)) + 2u * div <= period) osr++;
    /* errata 2.7.9: a conversion more than 1 ms after the last one may be wrong. Slower than that, an instant is
       16 readings one after another, and one bad among them hardly shows. */
    if (period > core_hz / 1000u && osr < 4u && ((uint64_t)tmax << 4) + 2u * div <= period) osr = 4u;
    p->oversample = (uint8_t)osr;
    p->scale = (uint16_t)(osr == 0 ? 1u : osr < 4u ? 1u << osr : 16u);

    /* the longest sampling time that still fits: less noise, any source */
    for (uint32_t smp = 7; smp > 1; smp--) {
        int fits = 1;
        for (uint32_t b = 0; b < p->layout.blocks && fits; b++) {
            const uint64_t c = (uint64_t)p->layout.len[b] * ((acq_smp_half_cycles[smp] + 25u) * div / 2u) << osr;
            fits = c + 2u * div <= period;
        }
        if (!fits) continue;
        memset(p->layout.smp, (int)smp, sizeof p->layout.smp);
        break;
    }
    for (uint32_t b = 0; b < p->layout.blocks; b++) p->period[b] = period;
    p->step = period;
}

/* The fastest input of a free run: its period, core clocks. */
static uint32_t free_step(const acq_plan_t *p) {
    uint32_t least = UINT32_MAX;
    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        const uint32_t c = sequence_clocks(p, b);
        for (uint32_t k = 0; k < p->layout.len[b]; k++) {
            const uint32_t per = c / p->layout.ways[p->layout.seq[b][k]];
            if (per < least) least = per;
        }
    }
    return least;
}

/* The converters run without a stop, converters in turn a part of a period apart. */
static void free_plan(const acq_setup_t *s, acq_plan_t *p, uint32_t rate) {
    p->continuous = 1;
    for (uint32_t want = 2; want <= CONVERTERS && core_hz / free_step(p) < rate - rate / 10u; want++)
        layout_make(s->mask, s->gain, s->joined, want, &p->layout);
    uint8_t turn[INPUTS] = {0};
    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        const uint32_t i = p->layout.seq[b][0], ways = p->layout.ways[i];
        p->period[b] = sequence_clocks(p, b);
        if (ways > 1) p->phase[b] = turn[i]++ * (p->period[b] / ways);
    }
    p->step = free_step(p);
}

/* A ring of whole sequences, an even number of values. */
static uint32_t ring_of(uint32_t values, uint32_t len) {
    const uint32_t unit = 2u * len;
    return (values + unit - 1u) / unit * unit;
}

/* The digital inputs are read at the pace of the analog ones, not faster than one reading in eight clocks. */
/* Core clocks of a digital sample at the least. At 8 the DMA that reads the port misses a few of the timer's requests
   in a hundred while the core works on the same memory ( measured on the board ); at 9 it misses none. */
#define LOGIC_CLOCKS 9u
static uint32_t logic_step_of(uint32_t step) {
    if (step < LOGIC_CLOCKS) step = LOGIC_CLOCKS;
    const uint32_t psc = (step - 1u) / 65536u;
    return (step / (psc + 1u)) * (psc + 1u);
}

/* The longest capture that the memory takes, and the rings for it. */
static void rings(const acq_setup_t *s, acq_plan_t *p) {
    const uint32_t blocks = p->layout.blocks;
    float density = 0;                                      /* values a core clock */
    uint32_t over = 0;
    for (uint32_t b = 0; b < blocks; b++) {
        density += (float)p->layout.len[b] / (float)p->period[b];
        over += 5u * p->layout.len[b] + 2u * GUARD;
    }
    if (p->logic) {
        density += 1.0f / (float)p->logic_step;
        over += 5u + 2u * GUARD;
    }
    uint32_t length = s->length;
    const uint32_t most = (uint32_t)((float)(CAPTURE_SAMPLES - over) / (density * (float)p->step)) - 1u;
    if (length > most) length = most;
    if (length < 16u) length = 16u;
    const uint64_t span = (uint64_t)length * p->step;
    uint32_t base = 0;
    for (uint32_t b = 0; b < blocks; b++) {
        const uint32_t len = p->layout.len[b];
        p->ring[b] = ring_of((uint32_t)(span / p->period[b] + 3u) * len + 2u * GUARD, len);
        p->base[b] = base;
        base += p->ring[b];
    }
    if (p->logic) {                                         /* above the analog rings: their codes are packed below */
        p->logic_ring = ring_of((uint32_t)(span / p->logic_step) + 3u + 2u * GUARD, 1);
        if (p->logic_ring > 65534u) p->logic_ring = 65534u;
        p->logic_base = base;
    }
    p->length = length;
}

void acq_plan(const acq_setup_t *s, acq_plan_t *p) {
    memset(p, 0, sizeof *p);
    p->reduce = 1;
    p->scale = 1;
    /* a pin taken as an analog input reads nothing as a digital one: PB0..PB2, PB11..PB15 */
    p->logic = s->logic & ~((s->mask >> IN_B0 & 7u) | (s->mask >> IN_B11 & 0x1Fu) << 11);
    const uint32_t rate = s->rate_hz ? s->rate_hz : 1;
    layout_make(s->mask, s->gain, s->joined, 1, &p->layout);
    const uint32_t blocks = p->layout.blocks;

    if (!blocks) {                                          /* digital inputs alone */
        p->step = p->logic_step = logic_step_of(timer_period(rate, 1));
        rings(s, p);
        p->rate_hz = (float)core_hz / (float)p->step;
        return;
    }

    const uint32_t div = adc_div(), one = core_hz / (15u * div), top = core_hz / shortest_instant(p);
    uint32_t n = 0;
    for (uint32_t i = 0; i < INPUTS; i++) n += p->layout.ways[i] != 0;

    /* Peak: up to two inputs, each a converter. The reducer takes some 60 clocks an instant and 14 a reading: with
       the converters overclocked ( a reading in 30 clocks ) it keeps up from five readings an instant. */
    if (s->acquire == ACQ_PEAK && n <= 2u && blocks == n && rate < one / (15u * div < 40u ? 5u : 2u)) {
        p->peak = 1;
        p->continuous = 1;
        if (blocks == 2 && p->layout.smp[0][0] != p->layout.smp[1][0])
            p->layout.smp[0][0] = p->layout.smp[1][0] = 1;  /* both at one pace */
        const uint32_t conversion = acq_conversion(p, 0, 0);
        p->reduce = (core_hz / conversion + rate / 2u) / rate;
        p->step = conversion * p->reduce;
        for (uint32_t b = 0; b < blocks; b++) p->period[b] = conversion;
    } else if (rate > top - top / 32u) free_plan(s, p, rate);
    else triggered_plan(s, p, rate);

    if (p->logic) p->logic_step = logic_step_of(p->step);
    if (p->peak) {
        const uint32_t spare = p->logic ? CAPTURE_SAMPLES / 3u : 0;   /* a third of the memory for the digital */
        const uint32_t lane = ((CAPTURE_SAMPLES - spare - RAW_RING * blocks) / blocks) & ~1u, most = lane / 2u - GUARD;
        uint32_t length = s->length > most ? most : s->length;
        if (length < 16u) length = 16u;
        const uint32_t need = (2u * length + 4u * GUARD + 1u) & ~1u;
        for (uint32_t b = 0; b < blocks; b++) {
            p->ring[b] = need < lane ? need : lane;
            p->base[b] = b * p->ring[b];
        }
        if (p->logic) {
            const uint32_t want = (length + 4u * GUARD + 1u) & ~1u;
            p->logic_ring = want < spare ? want : spare;
            p->logic_base = blocks * p->ring[0];
        }
        p->length = length;
    } else rings(s, p);
    p->rate_hz = (float)core_hz / (float)p->step;
}

void acq_core_stream_plan(const acq_setup_t *s, uint32_t stream_hz, acq_plan_t *p) {
    acq_setup_t setup = *s;
    memset(p, 0, sizeof *p);
    p->reduce = 1;
    p->scale = 1;
    layout_make(setup.mask, setup.gain, setup.joined, 1, &p->layout);
    const uint32_t rate = stream_hz ? stream_hz : 1;
    if (!p->layout.blocks) {                                /* digital inputs alone */
        p->logic = setup.logic;
        p->step = p->logic_step = logic_step_of(timer_period(rate, 1));
        p->logic_ring = LOGIC_RING;
        p->rate_hz = (float)core_hz / (float)p->step;
        return;
    }
    if (setup.acquire == ACQ_PEAK) setup.acquire = ACQ_SAMPLE;
    triggered_plan(&setup, p, rate);                        /* analog inputs stream alone */
    uint32_t values = 0;
    for (uint32_t b = 0; b < p->layout.blocks; b++) values += p->layout.len[b];
    const uint32_t instants = ((CAPTURE_SAMPLES - SCRATCH) / values) & ~1u;
    uint32_t base = 0;
    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        p->ring[b] = instants * p->layout.len[b];
        p->base[b] = base;
        base += p->ring[b];
    }
    p->rate_hz = (float)core_hz / (float)p->step;
}

/* ---------------------------------------------------------------- Peak: raw readings into lows and highs */

#ifdef __ARM_FEATURE_DSP
#define IN_CCM __attribute__((section(".ramfunc"), noinline))
/* the lower and the higher of each of two 16-bit lanes */
static inline uint32_t low2(uint32_t a, uint32_t b) {
    uint32_t r, t;
    __asm("usub16 %1, %2, %3\n\tsel %0, %3, %2" : "=r"(r), "=&r"(t) : "r"(a), "r"(b));
    return r;
}
static inline uint32_t high2(uint32_t a, uint32_t b) {
    uint32_t r, t;
    __asm("usub16 %1, %2, %3\n\tsel %0, %2, %3" : "=r"(r), "=&r"(t) : "r"(a), "r"(b));
    return r;
}
#else
#define IN_CCM
static inline uint32_t low2(uint32_t a, uint32_t b) {
    return ((a & 0xFFFFu) < (b & 0xFFFFu) ? a & 0xFFFFu : b & 0xFFFFu) | ((a >> 16) < (b >> 16) ? a & 0xFFFF0000u : b & 0xFFFF0000u);
}
static inline uint32_t high2(uint32_t a, uint32_t b) {
    return ((a & 0xFFFFu) > (b & 0xFFFFu) ? a & 0xFFFFu : b & 0xFFFFu) | ((a >> 16) > (b >> 16) ? a & 0xFFFF0000u : b & 0xFFFF0000u);
}
#endif

void acq_core_peak_start(void) {
    acq_run_t *r = &acq_run;
    const uint32_t blocks = r->plan.layout.blocks;
    r->peak_low = 0xFFFFFFFFu;
    r->peak_high = 0;
    r->raw_done = r->peak_at = r->peak_count = 0;
    r->peak_instants = 0;
    for (uint32_t b = 0; b < blocks; b++) r->raw[b] = MEMORY + CAPTURE_SAMPLES - RAW_RING * (blocks - b);
}

/* A converter gives a reading in 30 core clocks at the fastest, and the reducer must stay ahead of two of them: two
   inputs go through the two lanes of the registers together, one input goes two readings with one load. */
IN_CCM void acq_core_reduce(uint32_t end) {
    acq_run_t *r = &acq_run;
    const uint32_t n = r->plan.reduce, size = r->plan.ring[0], two = r->plan.layout.blocks == 2u;
    const uint16_t *a = r->raw[0], *b = r->raw[1];
    uint16_t *d = MEMORY;
    uint32_t at = r->raw_done, count = r->peak_count, out = r->peak_at, made = 0;
    uint32_t low = r->peak_low, high = r->peak_high;
    while (at != end) {
        uint32_t some = (end > at ? end : RAW_RING) - at;   /* in one piece */
        if (some > n - count) some = n - count;
        const uint16_t *v = a + at;
        uint32_t i = 0;
        if (two) {
            const uint16_t *u = b + at;
            for (; i < some; i++) {
                const uint32_t w = v[i] | (uint32_t)u[i] << 16;
                low = low2(low, w);
                high = high2(high, w);
            }
        } else {
            for (; i + 2u <= some; i += 2) {
                uint32_t w;
                __builtin_memcpy(&w, v + i, 4);
                low = low2(low, w);
                high = high2(high, w);
            }
            if (i < some) {
                const uint32_t w = v[i] * 0x10001u;
                low = low2(low, w);
                high = high2(high, w);
            }
        }
        at = (at + some) & (RAW_RING - 1u);
        count += some;
        if (count < n) continue;
        count = 0;
        if (two) {                                          /* the low and the high of one input, then of the other */
            const uint32_t first = (low & 0xFFFFu) | high << 16, second = low >> 16 | (high & 0xFFFF0000u);
            __builtin_memcpy(d + out, &first, 4);
            __builtin_memcpy(d + size + out, &second, 4);
        } else {
            const uint32_t both = (low2(low, low >> 16) & 0xFFFFu) | (high2(high, high << 16) & 0xFFFF0000u);
            __builtin_memcpy(d + out, &both, 4);
        }
        low = 0xFFFFFFFFu;
        high = 0;
        out += 2;
        if (out >= size) out = 0;
        made++;
    }
    r->raw_done = at;
    r->peak_count = count;
    r->peak_at = out;
    r->peak_low = low;
    r->peak_high = high;
    r->peak_instants += made;
}

/* ---------------------------------------------------------------- codes into bytes */

/* 12-bit codes, two into three bytes. The output may lie over the input as long as it does not run ahead of it. */
typedef struct { uint8_t *out; uint32_t odd, has; } packer_t;

static void pack_add(packer_t *p, const uint16_t *v, uint32_t n) {
    uint8_t *o = p->out;
    if (p->has && n) {
        const uint32_t a = p->odd, b = *v++;
        n--;
        *o++ = (uint8_t)a;
        *o++ = (uint8_t)(a >> 8 | b << 4);
        *o++ = (uint8_t)(b >> 4);
        p->has = 0;
    }
    for (; n >= 4; n -= 4, v += 4, o += 6) {                /* four codes: a word and a half */
        uint32_t ab, cd;
        __builtin_memcpy(&ab, v, 4);
        __builtin_memcpy(&cd, v + 2, 4);
        const uint32_t c = cd & 0xFFFFu;
        const uint32_t low = (ab & 0xFFFu) | (ab >> 16) << 12 | c << 24;
        const uint16_t high = (uint16_t)(c >> 8 | (cd >> 16) << 4);
        __builtin_memcpy(o, &low, 4);
        __builtin_memcpy(o + 4, &high, 2);
    }
    for (; n >= 2; n -= 2, v += 2) {
        const uint32_t a = v[0], b = v[1];
        *o++ = (uint8_t)a;
        *o++ = (uint8_t)(a >> 8 | b << 4);
        *o++ = (uint8_t)(b >> 4);
    }
    if (n) { p->odd = v[0]; p->has = 1; }
    p->out = o;
}

static uint8_t *pack_end(packer_t *p) {
    if (p->has) {
        *p->out++ = (uint8_t)p->odd;
        *p->out++ = (uint8_t)(p->odd >> 8);
        p->has = 0;
    }
    return p->out;
}

/* ---------------------------------------------------------------- the window of a capture */

static void reverse16(uint16_t *a, uint16_t *b) {
    while (a < b) { uint16_t t = *a; *a++ = *--b; *b = t; }
}

/* The values a ring has been given in all, from where it stopped and about how many they should be. */
static int64_t written(int64_t about, uint32_t pos, uint32_t size) {
    if (about < 0) about = 0;
    int32_t d = (int32_t)pos - (int32_t)(about % size);
    if (d > (int32_t)(size / 2)) d -= (int32_t)size;
    if (d < -(int32_t)(size / 2)) d += (int32_t)size;
    const int64_t m = about + d;
    return m < 0 ? m + size : m;
}

/* The smallest n with n * step >= d, never below zero. */
static int64_t up_to(int64_t d, uint32_t step) {
    return d <= 0 ? 0 : (d + step - 1) / step;
}

static int64_t clamp(int64_t v, int64_t low, int64_t high) {
    return v < low ? low : v > high ? high : v;
}

/* What a block holds, in whole sequences [lo, hi), and what of it is taken, [from, to). */
typedef struct { int64_t t0, lo, hi, from, to; } span_t;

/* Where an input lies: its conversion `place` in the sequences of its blocks, in the order of their turns. */
typedef struct {
    uint32_t ways, place, step;         /* step - core clocks from a sample of the input to its next */
    uint8_t  block[CONVERTERS];
    int64_t  t0;                        /* core clocks of its sample 0 */
} track_t;

static void track_of(track_t *t, uint32_t input, const span_t *span) {
    const acq_plan_t *p = &acq_run.plan;
    t->ways = 0;
    for (uint32_t b = 0; b < p->layout.blocks; b++)
        for (uint32_t s = 0; s < p->layout.len[b]; s++) {
            if (p->layout.seq[b][s] != input) continue;
            if (!t->ways) {
                t->place = s;
                t->t0 = span[b].t0 + acq_sampled_at(p, b, s);
                for (uint32_t k = 0; k < s; k++) t->t0 += acq_conversion(p, b, k);
            }
            t->block[t->ways++] = (uint8_t)b;       /* the blocks come in the order of their phases */
        }
    t->step = p->period[t->block[0]] / t->ways;
}

/* Sample j of an input, out of its rings. */
static uint32_t sample_of(const track_t *t, int64_t j) {
    const acq_plan_t *p = &acq_run.plan;
    const uint32_t b = t->block[j % t->ways];
    return MEMORY[p->base[b] + (uint32_t)((j / t->ways * p->layout.len[b] + t->place) % p->ring[b])];
}

/* The trigger of the converter's watchdog comes some samples late: the crossing is looked for behind it, and placed
   between the two samples around it. */
static int64_t crossing(const span_t *span, int64_t at) {
    const acq_run_t *r = &acq_run;
    track_t t;
    track_of(&t, r->source, span);
    int64_t lo = 0, hi = INT64_MAX;
    for (uint32_t k = 0; k < t.ways; k++) {
        const int64_t first = span[t.block[k]].lo * t.ways + k, end = span[t.block[k]].hi * t.ways + k;
        if (first > lo) lo = first;
        if (end < hi) hi = end;
    }
    int64_t j = clamp((at - t.t0) / t.step + 1, lo + 1, hi - 1);
    const int32_t level = (int32_t)(r->level * r->plan.scale);
    for (uint32_t look = 0; look < 128u && j > lo; look++, j--) {
        const int32_t a = (int32_t)sample_of(&t, j - 1), b = (int32_t)sample_of(&t, j);
        if (r->falling ? a > level && b <= level : a < level && b >= level)
            return t.t0 + (j - 1) * t.step + (int64_t)(level - a) * t.step / (b - a);
    }
    return at;
}

/* Where the picture of a capture that goes on is built, 0 - the capture has stopped and its rings are its own. */
static uint16_t *aside;

/* The values [from, from + count) of a ring as they lie: in two parts where the ring turns over inside them. */
typedef struct { const uint16_t *a, *b; uint32_t na, nb; } part_t;

/* Of a stopped capture the ring is turned until they are one part; a running one is read as it is. */
static part_t straight(uint32_t base, uint32_t size, int64_t from, uint32_t count) {
    uint16_t *ring = MEMORY + base;
    const uint32_t pos = (uint32_t)(from % size);
    if (pos + count <= size) return (part_t){ring + pos, ring, count, 0};
    if (aside) return (part_t){ring + pos, ring, size - pos, count - (size - pos)};
    reverse16(ring, ring + pos);
    reverse16(ring + pos, ring + size);
    reverse16(ring, ring + size);
    return (part_t){ring, ring, count, 0};
}

/* The values of a block after those already written: 12-bit codes packed, or 16-bit values where averaging makes a
   code finer than one. What is written never runs ahead of what is read: it lies below the ring it comes from. */
static void emit(acq_frame_t *f, uint32_t b, part_t v) {
    uint16_t *const out = aside ? aside : MEMORY;
    f->converter[b] = acq_run.plan.layout.adc[b];
    f->values[b] = v.na + v.nb;
    if (acq_run.plan.scale > 1) {
        uint16_t *o = out + f->fine_count;
        for (uint32_t i = 0; i < v.na; i++) o[i] = v.a[i];
        for (uint32_t i = 0; i < v.nb; i++) o[v.na + i] = v.b[i];
        f->fine = out;
        f->fine_count += v.na + v.nb;
        return;
    }
    packer_t packer = {(uint8_t *)out + f->packed_bytes, 0, 0};
    pack_add(&packer, v.a, v.na);
    pack_add(&packer, v.b, v.nb);
    f->packed = (uint8_t *)out;
    f->packed_bytes = (uint32_t)(pack_end(&packer) - (uint8_t *)out);
}

/* The digital inputs of the window that begins at `from` ( core clocks ) and lasts `span`; returns nothing when they
   are off. `trigger` - core clocks of the trigger. */
static void logic_window(acq_frame_t *f, int64_t from, int64_t span, int64_t trigger) {
    const acq_run_t *r = &acq_run;
    const acq_plan_t *p = &r->plan;
    if (!p->logic) return;
    const uint32_t ring = p->logic_ring, step = p->logic_step;
    const int64_t t0 = (int64_t)r->t_logic, passed = (int64_t)(r->t_stop * r->tick) - t0;
    const int64_t count = written(passed > 0 ? passed / step + 1 : 0, ring - r->logic_left, ring);
    const int64_t lo = clamp(count - (int64_t)ring + GUARD, 0, count);
    const int64_t a = clamp(up_to(from - t0, step), lo, count), b = clamp(up_to(from + span - t0, step), a, count);
    f->logic_pins = p->logic;
    f->logic_period = step;
    f->logic_count = (uint32_t)(b - a);
    f->logic_first = t0 + a * step - trigger;
    const part_t v = straight(p->logic_base, ring, a, f->logic_count);
    f->logic = v.a;
    if (!aside) return;
    uint16_t *o = aside + (p->scale > 1 ? f->fine_count : (f->packed_bytes + 1u) / 2u);     /* after the inputs */
    for (uint32_t i = 0; i < v.na; i++) o[i] = v.a[i];
    for (uint32_t i = 0; i < v.nb; i++) o[v.na + i] = v.b[i];
    f->logic = o;
}

/* What the rings hold. Returns the time up to which every one of them has data, `begin` - from which; core clocks. */
static int64_t spans(span_t *span, int64_t *begin) {
    const acq_run_t *r = &acq_run;
    const acq_plan_t *p = &r->plan;
    const uint64_t stop_time = r->t_stop * r->tick;
    int64_t end = INT64_MAX, first = 0;

    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        span_t *s = &span[b];
        const uint32_t len = p->layout.len[b], size = p->ring[b];
        s->t0 = (int64_t)(r->t_start + p->phase[b] + r->lag);
        const int64_t passed = (int64_t)stop_time - s->t0;
        const int64_t about = passed > 0 ? passed / p->period[b] * len : 0;
        const int64_t count = written(about, size - r->stop_left[b], size);
        s->hi = count / len;
        s->lo = up_to(count - (int64_t)size + (int64_t)GUARD, len);
        const int64_t last = s->t0 + s->hi * p->period[b], oldest = s->t0 + s->lo * p->period[b];
        if (last < end) end = last;
        if (oldest > first) first = oldest;
    }
    if (p->logic) {
        const int64_t t0 = (int64_t)r->t_logic, passed = (int64_t)stop_time - t0;
        const int64_t count = written(passed > 0 ? passed / p->logic_step + 1 : 0, p->logic_ring - r->logic_left,
                                      p->logic_ring);
        const int64_t last = t0 + count * p->logic_step;
        const int64_t oldest = t0 + clamp(count - (int64_t)p->logic_ring + GUARD, 0, count) * p->logic_step;
        if (!p->layout.blocks || (aside && last < end)) end = last;     /* digital alone, or a picture of both */
        if (oldest > first) first = oldest;
    }
    *begin = first;
    return end;
}

/* The `length` samples around the trigger. */
static void window_of(acq_frame_t *f, span_t *span, int64_t trigger, uint32_t length) {
    const acq_run_t *r = &acq_run;
    const acq_plan_t *p = &r->plan;
    const int64_t w0 = trigger - (int64_t)r->pre * p->step, w1 = w0 + (int64_t)length * p->step;

    uint32_t e = 0;
    for (uint32_t i = 0; i < INPUTS; i++) {
        if (!p->layout.ways[i]) continue;
        track_t t;
        track_of(&t, i, span);
        f->inputs |= 1u << i;
        f->gain[e] = p->layout.amp[i] ? r->gain[i] : 0;
        f->period[e] = t.step;
        if (t.ways == 1) {
            const uint32_t b = t.block[0];
            span_t *s = &span[b];
            s->from = clamp(up_to(w0 - s->t0, p->period[b]), s->lo, s->hi);
            s->to = clamp(up_to(w1 - s->t0, p->period[b]), s->from, s->hi);
            f->count[e] = (uint32_t)(s->to - s->from);
            f->first[e] = t.t0 + s->from * p->period[b] - trigger;
            f->start[e] = (uint8_t)t.place;
            f->lanes[e] = 1u | b << 3;
        } else {                                            /* converters in turn: sample j is of way j % ways */
            int64_t lo = 0, hi = INT64_MAX;
            for (uint32_t k = 0; k < t.ways; k++) {
                const int64_t first = span[t.block[k]].lo * t.ways + k, stop = span[t.block[k]].hi * t.ways + k;
                if (first > lo) lo = first;
                if (stop < hi) hi = stop;
            }
            const int64_t j0 = clamp(up_to(w0 - t.t0, t.step), lo, hi);
            const int64_t j1 = clamp(up_to(w1 - t.t0, t.step), j0, hi);
            uint32_t lanes = t.ways;
            for (uint32_t k = 0; k < t.ways; k++) {
                span_t *s = &span[t.block[k]];
                s->from = up_to(j0 - k, t.ways);
                s->to = up_to(j1 - k, t.ways);
                lanes |= (uint32_t)t.block[(j0 + k) % t.ways] << (3 + 3 * k);
            }
            f->count[e] = (uint32_t)(j1 - j0);
            f->first[e] = t.t0 + j0 * t.step - trigger;
            f->lanes[e] = lanes;
        }
        e++;
    }
    f->n = e;
    f->blocks = p->layout.blocks;
    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        const uint32_t len = p->layout.len[b], count = (uint32_t)(span[b].to - span[b].from) * len;
        f->width[b] = (uint8_t)len;
        emit(f, b, straight(p->base[b], p->ring[b], span[b].from * len, count));
    }
    logic_window(f, w0, w1 - w0, trigger);
}

static void analog_window(acq_frame_t *f) {
    const acq_run_t *r = &acq_run;
    const acq_plan_t *p = &r->plan;
    span_t span[CONVERTERS];
    int64_t begin;
    const int64_t end = spans(span, &begin);
    int64_t trigger = r->triggered ? (int64_t)(r->t_trigger * r->tick) : end - (int64_t)(p->length - r->pre) * p->step;
    if (r->triggered && r->soft) trigger = crossing(span, trigger);
    window_of(f, span, trigger, p->length);
}

/* ---------------------------------------------------------------- the pictures of a capture that goes on */

/* The last crossing of the level by the samples [from, to] of the source, the hysteresis armed from `start`: when. */
static int64_t last_crossing(const track_t *t, int64_t start, int64_t from, int64_t to, uint32_t hysteresis) {
    const acq_run_t *r = &acq_run;
    const acq_plan_t *p = &r->plan;
    const int32_t level = (int32_t)(r->level * p->scale), hyst = (int32_t)((hysteresis ? hysteresis : 1u) * p->scale);
    const int32_t far = r->falling ? level + hyst : level - hyst;
    const uint32_t b = t->block[0], len = p->layout.len[b], size = p->ring[b];
    const uint16_t *ring = MEMORY + p->base[b];
    uint32_t pos = (uint32_t)((start * len + t->place) % size);
    int64_t found = NEVER;
    int32_t before = 0;
    int armed = 0;
    for (int64_t j = start; j <= to; j++) {
        const int32_t v = t->ways == 1 ? ring[pos] : (int32_t)sample_of(t, j);
        pos += len;
        if (pos >= size) pos -= size;
        if (r->falling ? v >= far : v <= far) armed = 1;
        else if (armed && (r->falling ? v <= level : v >= level)) {
            armed = 0;
            if (j >= from) found = t->t0 + (j - 1) * t->step + (int64_t)(level - before) * t->step / (v - before);
        }
        before = v;
    }
    return found;
}

/* The last edge of a digital input among the samples [from, to] of the port: which sample. */
static int64_t last_edge(uint32_t bit, int falling, int64_t from, int64_t to) {
    const acq_plan_t *p = &acq_run.plan;
    const uint16_t *ring = MEMORY + p->logic_base;
    const uint32_t size = p->logic_ring;
    uint32_t pos = (uint32_t)(from % size);
    uint32_t before = ring[pos ? pos - 1u : size - 1u] >> bit & 1u;
    int64_t found = NEVER;
    for (int64_t k = from; k <= to; k++) {
        const uint32_t v = ring[pos] >> bit & 1u;
        if (++pos == size) pos = 0;
        if (v != before && v != (uint32_t)falling) found = k;
        before = v;
    }
    return found;
}

/* The values the rings take: a picture is built after them. */
static uint32_t rings_end(void) {
    const acq_plan_t *p = &acq_run.plan;
    if (p->logic) return p->logic_base + p->logic_ring;
    const uint32_t b = p->layout.blocks - 1u;
    return p->base[b] + p->ring[b];
}

uint32_t acq_core_live_needs(uint32_t show) {
    const acq_plan_t *p = &acq_run.plan;
    if (p->peak || p->continuous || (uint64_t)show * p->step <= core_hz / 10u) return 0;
    uint32_t need = 0;                                      /* no less than a picture holds */
    if (p->logic) need += (uint32_t)((uint64_t)p->logic_ring * show / p->length) + 8u;
    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        const uint32_t values = (uint32_t)((uint64_t)p->ring[b] * show / p->length) + 8u;
        need += p->scale > 1 ? values : values / 4u * 3u + 4u;
    }
    return rings_end() + need;
}

/* Every edge is looked at once at least, whatever the time between two looks. Auto shows a signal that triggers as
   Normal does, and the newest samples when none has come for twice the length of a picture. */
int acq_core_live(acq_frame_t *f, acq_live_t *l) {
    const acq_run_t *r = &acq_run;
    const acq_plan_t *p = &r->plan;
    span_t span[CONVERTERS];
    int64_t begin;
    aside = MEMORY + rings_end();
    const int64_t end = spans(span, &begin);
    const uint32_t length = r->show - r->show / 5u;
    const int64_t pre = (int64_t)r->pre * p->step;
    const int64_t newest = end - ((int64_t)length * p->step - pre);     /* the latest trigger with all after it */
    /* a margin from the oldest sample: the DMA overwrites it while the picture is built */
    const int64_t oldest = begin + pre + (int64_t)(r->show / 20u) * p->step;
    int64_t from = newest - (int64_t)(r->show / 20u * 3u) * p->step, event = NEVER;
    int show = 0;
    if (newest >= oldest) {
        if (l->looked < from) from = l->looked;
        if (from < oldest) from = oldest;
        if (l->digital) {
            const int64_t t0 = (int64_t)r->t_logic;
            const int64_t k = last_edge(l->bit, r->falling, up_to(from - t0, p->logic_step), (newest - t0) / p->logic_step);
            if (k != NEVER) event = t0 + k * p->logic_step;
        } else {
            track_t t;
            track_of(&t, r->source, span);
            const int64_t j = up_to(from - t.t0, t.step), low = up_to(begin - t.t0, t.step);
            event = last_crossing(&t, j - r->show / 5u > low ? j - r->show / 5u : low, j, (newest - t.t0) / t.step,
                                  l->hysteresis);
        }
        l->looked = newest;
        int64_t trigger = newest;
        if (event != NEVER && event > l->shown) {
            trigger = l->shown = event;
            show = 1;
        } else if (l->forced || (l->automatic &&     /* at the start there must have been something to look through */
                   (l->shown == NEVER ? newest - oldest >= (int64_t)(r->show / 10u) * p->step
                                      : newest - l->shown >= 2 * (int64_t)length * p->step)))
            show = 2;
        if (show) {
            l->forced = 0;
            memset(f, 0, sizeof *f);
            f->triggered = show == 1;
            window_of(f, span, trigger, length);
        }
    }
    /* a record of over a second has no whole picture for long after its start: in Auto what there is shows, growing
       from the left as a sweep does */
    if (!show && l->shown == NEVER && (l->automatic || l->forced) && (uint64_t)r->show * p->step > core_hz &&
        newest - oldest < (int64_t)(r->show / 10u) * p->step) {
        const int64_t count = (end - begin) / p->step;
        if (count >= 16) {
            show = 2;
            l->forced = 0;
            memset(f, 0, sizeof *f);
            window_of(f, span, begin + pre, count < (int64_t)length ? (uint32_t)count : length);
        }
    }
    aside = 0;
    return show != 0;
}

/* Peak: the rings hold a low and a high for each instant, one input a ring. */
static void peak_window(acq_frame_t *f) {
    const acq_run_t *r = &acq_run;
    const acq_plan_t *p = &r->plan;
    const int64_t t0 = (int64_t)(r->t_start + r->lag + acq_sampled_at(p, 0, 0)) + p->step / 2u;
    const int64_t hi = r->peak_instants, lo = clamp(hi - (int64_t)(p->ring[0] / 2u) + GUARD, 0, hi);
    const int64_t trigger = r->triggered ? (int64_t)(r->t_trigger * r->tick)
                                         : t0 + (hi - (int64_t)(p->length - r->pre)) * p->step;
    const int64_t w0 = trigger - (int64_t)r->pre * p->step;
    const int64_t from = clamp(up_to(w0 - t0, p->step), lo, hi), to = clamp(from + p->length, from, hi);

    uint32_t e = 0;
    for (uint32_t i = 0; i < INPUTS; i++) {
        if (!p->layout.ways[i]) continue;
        for (uint32_t b = 0; b < p->layout.blocks; b++) {
            if (p->layout.seq[b][0] != i) continue;
            f->gain[e] = p->layout.amp[i] ? r->gain[i] : 0;
            f->lanes[e] = 1u | b << 3;
        }
        f->inputs |= 1u << i;
        f->period[e] = p->step;
        f->count[e] = (uint32_t)(to - from);
        f->first[e] = t0 + from * p->step - trigger;
        e++;
    }
    f->n = e;
    f->blocks = p->layout.blocks;
    for (uint32_t b = 0; b < p->layout.blocks; b++) {
        const uint32_t count = 2u * (uint32_t)(to - from);
        f->width[b] = 1;
        emit(f, b, straight(p->base[b], p->ring[b], 2 * from, count));
    }
    logic_window(f, w0, (int64_t)p->length * p->step, trigger);
}

void acq_core_window(acq_frame_t *f) {
    memset(f, 0, sizeof *f);
    f->triggered = acq_run.triggered;
    if (acq_run.plan.peak) peak_window(f);
    else analog_window(f);                                  /* also of digital inputs alone: no blocks */
}

/* ---------------------------------------------------------------- the stream */

/* Where the values of each input lie: every converter converts its sequence once an instant. Returns the inputs. */
static uint32_t lines_of(const uint16_t **line, uint32_t *stride) {
    const acq_plan_t *p = &acq_run.plan;
    uint32_t e = 0;
    for (uint32_t i = 0; i < INPUTS; i++) {
        if (!p->layout.ways[i]) continue;
        for (uint32_t b = 0; b < p->layout.blocks; b++)
            for (uint32_t s = 0; s < p->layout.len[b]; s++)
                if (p->layout.seq[b][s] == i) {
                    line[e] = MEMORY + p->base[b] + s;
                    stride[e] = p->layout.len[b];
                }
        e++;
    }
    return e;
}

/* Instants of a ring of the stream. */
static uint32_t stream_size(void) {
    const acq_plan_t *p = &acq_run.plan;
    return p->layout.blocks ? p->ring[0] / p->layout.len[0] : p->logic_ring;
}

/* n instants of the rings from `pos` into the chunk. Returns the bytes written. */
static uint32_t stream_bytes(uint8_t *out, uint32_t pos, uint32_t n, uint32_t bits) {
    const acq_run_t *r = &acq_run;
    const uint32_t size = stream_size();
    const uint32_t first = n < size - pos ? n : size - pos;
    const uint16_t *line[INPUTS];
    uint32_t stride[INPUTS];
    const uint32_t inputs_on = lines_of(line, stride);
    const uint32_t shift = (uint32_t)__builtin_ctz(r->plan.scale) + (bits == 8 ? 4u : 0);
    packer_t packer = {out, 0, 0};
    uint8_t *o = out;
    for (uint32_t piece = 0; piece < 2; piece++) {
        const uint32_t from = piece ? 0 : pos, count = piece ? n - first : first;
        if (inputs_on == 1 && stride[0] == 1 && !shift) {   /* one input, whole codes: four at a time */
            pack_add(&packer, line[0] + from, count);
            continue;
        }
        for (uint32_t i = from; i < from + count; i++)
            for (uint32_t e = 0; e < inputs_on; e++) {
                const uint32_t v = (uint32_t)line[e][i * stride[e]] >> shift;
                if (bits == 8) *o++ = (uint8_t)v;
                else if (!packer.has) { packer.odd = v; packer.has = 1; }
                else {
                    packer.out[0] = (uint8_t)packer.odd;
                    packer.out[1] = (uint8_t)(packer.odd >> 8 | v << 4);
                    packer.out[2] = (uint8_t)(v >> 4);
                    packer.out += 3;
                    packer.has = 0;
                }
            }
    }
    if (bits != 8) o = pack_end(&packer);
    return (uint32_t)(o - out);
}

uint32_t acq_core_stream(uint32_t available, uint32_t waited, uint32_t bits, uint32_t scratch,
                         const uint8_t **bytes, uint32_t *first_index, uint32_t *lost) {
    acq_run_t *r = &acq_run;
    const uint32_t size = stream_size(), blocks = r->plan.layout.blocks;
    uint32_t values = 0;                                    /* of an instant */
    for (uint32_t b = 0; b < blocks; b++) values += r->plan.layout.len[b];
    *lost = 0;
    if (available > size - GUARD) {                         /* the DMA is about to overtake the reader */
        const uint32_t skip = available - size / 2u;
        r->s_index += skip;
        r->s_pos = (r->s_pos + skip) % size;
        available -= skip;
        *lost = skip;
    }
    *first_index = r->s_index;
    uint32_t most = (bits == 8 ? CHUNK_BYTES : CHUNK_BYTES * 2u / 3u) / values;
    most &= ~1u;                                            /* an even number of values */
    /* a full pack, unless the stream is so slow that it would take long */
    if (available < most && waited < core_hz / 25u) return 0;
    uint32_t n = (available < most ? available : most) & ~1u;
    if (!n) return 0;
    uint8_t *out = MEMORY8 + 2u * (CAPTURE_SAMPLES - SCRATCH) + scratch * CHUNK_BYTES;
    *bytes = out;
    const uint32_t made = stream_bytes(out, r->s_pos, n, bits);
    r->s_index += n;
    r->s_pos = (r->s_pos + n) % size;
    return made;
}

/* The port states that came, from the ring into records. A reader overtaken by the DMA skips half the ring. */
void acq_core_stream_logic(logic_enc_t *e, uint32_t available) {
    acq_run_t *r = &acq_run;
    const uint32_t size = r->plan.logic_ring;
    const uint16_t *ring = MEMORY + r->plan.logic_base;
    /* The DMA goes on writing while the coder reads, and a signal may take it longer than it takes to come in: a call
       takes a quarter of the ring at the most, and what is more than 5/8 of the ring behind is given up, so the DMA
       stays far from what is read. */
    if (available > size / 8u * 5u) {
        logic_close(e);                                     /* a record holds instants one after another */
        const uint32_t skip = available - size / 4u;
        r->s_index += skip;
        r->s_pos = (r->s_pos + skip) % size;
        r->s_lost += skip;
        available -= skip;
    }
    if (available > size / 4u) available = size / 4u;
    while (available) {
        uint32_t some = size - r->s_pos;
        if (some > available) some = available;
        const uint32_t took = logic_feed(e, ring + r->s_pos, some, r->s_index, &r->s_lost);
        if (!took) break;                                   /* no room for a record: the link is behind */
        r->s_index += took;
        r->s_pos = (r->s_pos + took) % size;
        available -= took;
    }
}
