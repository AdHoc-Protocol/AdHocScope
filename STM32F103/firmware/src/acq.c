#include "acq.h"
#include "chip.h"
#include "layout.h"
#include <string.h>

/* The sample memory: 12 KB. A reducing acquisition gives its last RAW_WORDS to the converters. */
#define MEM_WORDS 3072u
#define RAW_WORDS 512u
#define SLACK     144u               /* instants the converters may run on past a capture before it is spoiled */
/* A slow time base: the record is shown while it fills, the converters run on. */
#define LIVE_PART     10u            /* a record longer than 1 / LIVE_PART of a second */
#define LIVE_EVERY_MS 50u
#define LIVE_LEAST    1000u          /* a screen of the page: what a record shortened for it still holds */
#define LIVE_SPARE    64u            /* what a record is under the rings by: the time there is to take it */

static uint32_t mem[MEM_WORDS];
static uint32_t inv;                 /* 0xFFF: the front end inverts, codes are turned back */
#define MEM16 ((uint16_t *)mem)
#define MEM8  ((uint8_t *)mem)
/* The stream of the logic inputs alone: the ring of the DMA, then two records at the end of the memory, one filled
   while the other is on the cable. */
#define LOGIC_RING   (MEM_WORDS * 4u - 2u * (uint32_t)sizeof(logic_record_t))
_Static_assert(WEAVE <= SLACK && ACQ_MAX_BOTH <= WEAVE_MOST, "the memory beside a capture of two inputs holds the scratch");

/* How the converters run. */
typedef struct {
    uint32_t period;                 /* CPU cycles between triggers; 0: the converters run on their own */
    float    raw_hz;                 /* instants per second out of them */
    uint8_t  presc;                  /* ADC clock: 0 - 36 MHz, 1 - 18 MHz ( beyond the data sheet's 14 ), 2 - 12 MHz */
    uint8_t  interleaved;            /* both converters take one input in turn */
    uint8_t  smp;                    /* sampling time code */
    uint32_t k;                      /* raw instants in one instant given out */
} plan_t;

static struct {
    uint8_t  mode, acquire, raw, peak, eight, mixed;
    uint8_t  *bits;                  /* the ring of the logic inputs */
    plan_t   plan;
    uint32_t cap;                    /* instants the big ring holds */
    uint32_t per;                    /* values of one array of the ring in an instant */
    /* raw */
    uint32_t units, last_unit;       /* DMA transfers in the ring, where the last look found it */
    uint32_t ipu;                    /* instants in a transfer */
    /* reducing */
    uint32_t raw_instants, raw_half; /* of the small ring */
    uint32_t acc1, acc2, count, lo1, hi1, lo2, hi2;
    volatile uint32_t done;          /* instants the reducer has put into the big ring */
    uint32_t pos;                    /* its place in it, values of the first input */
    uint8_t  woven;                  /* a reduced stream of two inputs: CH1 and CH2 in turn, as the pack carries them */
    /* both */
    uint32_t written;                /* instants so far */
} a;

/* The search for a trigger. */
static struct {
    acq_trigger_t t;
    uint32_t length, pre, scan, at, deadline, started;
    uint8_t state, armed, forced, triggered;
    /* live: the instants behind the converters that are safe to read; the trigger shown last; how long Auto looks for
       one before it shows without it; when the last picture went */
    uint32_t keep, shown, quiet, tick;
    uint8_t live, found, rolls, partial, ready;       /* ready: `held` waits for its turn */
} s;
static acq_frame_t held;

enum { S_IDLE, S_SEARCH, S_TAIL };

/* the trigger watches a line of the logic inputs */
#define ON_BITS (a.mode == ACQ_LOGIC || (a.mixed && s.t.source == SRC_LOGIC))

#define HW_HZ     500000.f
#define BACK      96u                /* instants looked back from where the watchdog was served */

enum { H_OFF, H_ARM, H_FIRE, H_AFTER, H_DONE };

static struct {
    volatile uint8_t state;
    uint8_t  use, to_high;           /* to_high: the raw codes cross upwards */
    uint16_t arm, fire;              /* raw codes */
    uint32_t at, after;              /* the instant of the ring; CPU cycles from it to the stop */
    uint32_t started, before, full;  /* DWT_CYCCNT at the start; cycles until the part before the trigger, all of it */
} hw;


/* ---------------------------------------------------------------- the plan */

static const uint16_t SMP_HALF_CYCLES[8] = {3, 15, 27, 57, 83, 111, 143, 479};

/* The longest sampling that fits: a conversion takes the sampling and 12.5 cycles of the ADC clock, and starts up to
   3 cycles after its trigger. A trigger that comes before the end is lost, and every second instant with it. */
#define TIMED_MIN 102u                               /* CPU cycles between triggers, at the shortest sampling */
static uint8_t smp_for(uint32_t period) {
    uint32_t half = period / 3;                      /* half cycles of a 12 MHz ADC in `period` CPU cycles */
    uint8_t c = 0;
    while (c < 7 && SMP_HALF_CYCLES[c + 1] + 25u + 6u <= half) c++;
    return c;
}

/* One trigger per instant: period cycles; TIM3 counts 16 bits with a prescaler. */
static void timed(plan_t *p, float hz) {
    uint32_t n = (uint32_t)((float)CPU_HZ / hz + 0.5f);
    if (n < TIMED_MIN) n = TIMED_MIN;
    if (n > 65536u) {
        uint32_t psc = (n + 65535u) / 65536u;
        n = (n / psc) * psc;
    }
    p->period = n;
    p->raw_hz = (float)CPU_HZ / (float)n;
    p->smp = smp_for(n);
}

/* The fixed rates the converters make on their own, and the timer below them. */
static void free_or_timed(plan_t *p, uint8_t mode, float hz) {
    p->period = 0; p->interleaved = 0; p->presc = 2; p->smp = 0;
    if (ACQ_SINGLE(mode)) {
        if (hz > 3000000.f)      { p->raw_hz = 5142857.1f; p->interleaved = 1; p->presc = 0; }
        else if (hz > 2140000.f) { p->raw_hz = 2571428.6f; p->interleaved = 1; p->presc = 1; }
        else if (hz > 1500000.f) { p->raw_hz = 1714285.7f; p->interleaved = 1; }
        else if (hz > 1070000.f) { p->raw_hz = 1285714.3f; p->presc = 1; }
        else if (hz > 720000.f)  { p->raw_hz = 857142.9f; }
        else timed(p, hz);
    } else {                                         /* both inputs at once */
        if (hz > 1700000.f)      { p->raw_hz = 2571428.6f; p->presc = 0; }
        else if (hz > 1070000.f) { p->raw_hz = 1285714.3f; p->presc = 1; }
        else if (hz > 720000.f)  { p->raw_hz = 857142.9f; }
        else timed(p, hz);
    }
}

/* The logic inputs are read by a DMA at every trigger of the converters: one converter an input, and always the timer. */
static void timed_mixed(plan_t *p, float hz) {
    timed(p, hz);                                    /* never under TIMED_MIN */
    uint32_t n = (uint32_t)((float)CPU_HZ / hz + 0.5f);
    if (n >= TIMED_MIN) return;
    if (n < CPU_HZ / ACQ_MAX_RATE_MIXED) n = CPU_HZ / ACQ_MAX_RATE_MIXED;
    p->period = n;
    p->raw_hz = (float)CPU_HZ / (float)n;
    p->presc = n >= 62u ? 1 : 0;                     /* a conversion takes 56 cycles at 18 MHz, 28 at 36 MHz */
    p->smp = 0;
}

static plan_t make_plan(uint8_t mode, uint8_t acquire, uint32_t wished, int mixed) {
    plan_t p = {0};
    float hz = wished ? (float)wished : 1.f;
    p.k = 1;
    p.presc = 2;
    if (mixed) { timed_mixed(&p, hz); return p; }
    if (mode == ACQ_LOGIC) {
        uint32_t n = (uint32_t)((float)CPU_HZ / hz + 0.5f);
        if (n < CPU_HZ / ACQ_MAX_RATE_LOGIC) n = CPU_HZ / ACQ_MAX_RATE_LOGIC;
        if (n > 65536u) n = (n / ((n + 65535u) / 65536u)) * ((n + 65535u) / 65536u);
        p.period = n;
        p.raw_hz = (float)CPU_HZ / (float)n;
        return p;
    }
    if (acquire != ACQ_SAMPLE) {
        /* as fast as the reducer keeps up with, and a whole number of raw instants in each one given out */
        float top = ACQ_SINGLE(mode) ? 1714285.7f : 857142.9f;
        float k = top / hz;
        if (k >= 2.f) {
            p.k = k > 4096.f ? 4096u : (uint32_t)k;
            for (;; p.k--) {                         /* interleaved: a block is a whole number of pairs */
                free_or_timed(&p, mode, hz * (float)p.k > top * 0.99f ? top : hz * (float)p.k);
                if (!p.interleaved || !(p.k & 1u)) return p;
            }
        }
    }
    free_or_timed(&p, mode, hz);
    return p;
}

float acq_rate(const acq_horizontal_t *h) {
    plan_t p = make_plan(h->mode, h->acquire, h->rate_hz, ACQ_MIXED(h));
    return p.raw_hz / (float)p.k;
}

/* ---------------------------------------------------------------- converters, DMA, timers */

static void wait_us(uint32_t us) { for (volatile uint32_t i = us * 12u; i; i--) { } }

static void hw_off(void);

static void adc_off(void) {
    hw_off();
    TIM_CR1(TIM3) = 0;
    TIM_CR1(TIM2) = 0;
    TIM_DIER(TIM2) = 0;
    DMA_CCR(1) = 0;
    DMA_CCR(2) = 0;
    DMA_CCR(3) = 0;
    DMA1_IFCR = 0xFFFu;
    NVIC_ICER(0) = 1u << 11;                         /* DMA1 channel 1 */
    ADC_CR2(ADC1) = 0;                               /* off: the running conversion is dropped */
    ADC_CR2(ADC2) = 0;
}

static void timer_set(uint32_t tim, uint32_t period) {
    uint32_t psc = (period + 65535u) / 65536u;
    TIM_PSC(tim) = psc - 1;
    TIM_ARR(tim) = period / psc - 1;
    TIM_CNT(tim) = 0;
    TIM_EGR(tim) = 1;                                /* take them now */
}

/* Starts the converters into `to`: `transfers` DMA transfers, around for ever. irq: at every half. */
static void run(const plan_t *p, void *to, uint32_t transfers, int irq) {
    adc_off();
    if (a.mode == ACQ_LOGIC) {
        DMA_CPAR(2) = GPIOB + 0x09u;                 /* the upper byte of the inputs: PB8 .. PB15 */
        DMA_CMAR(2) = (uint32_t)to;
        DMA_CNDTR(2) = transfers;
        DMA_CCR(2) = DMA_PL_HIGH | DMA_MINC | DMA_CIRC | DMA_EN;
        TIM_PSC(TIM2) = 0;
        timer_set(TIM2, p->period);
        TIM_DIER(TIM2) = 1u << 8;                    /* a DMA request at every update */
        TIM_CR1(TIM2) = 1;
        return;
    }
    const int pair = a.mode == ACQ_BOTH || p->interleaved;
    RCC_CFGR = (RCC_CFGR & ~(3u << 14)) | ((uint32_t)p->presc << 14);
    const uint32_t smp = (uint32_t)p->smp * ((1u << 3) | (1u << 9));    /* channels 1 and 3 */
    ADC_SMPR2(ADC1) = smp;
    ADC_SMPR2(ADC2) = smp;
    ADC_SQR3(ADC1) = a.mode == ACQ_CH2 ? 3 : 1;          /* CH1 is channel 1 ( PA1 ), CH2 channel 3 ( PA3 ) */
    ADC_SQR3(ADC2) = a.mode == ACQ_BOTH || a.mode == ACQ_CH2 ? 3 : 1;
    ADC_CR1(ADC1) = a.mode == ACQ_BOTH ? ADC_DUAL_SIMULTANEOUS : p->interleaved ? ADC_DUAL_INTERLEAVED : 0;
    const uint32_t go = p->period ? ADC_CR2_ADON : ADC_CR2_ADON | ADC_CR2_CONT;
    ADC_CR2(ADC1) = go;
    ADC_CR2(ADC2) = pair ? go : 0;
    wait_us(2);
    DMA_CPAR(1) = ADC1 + 0x4Cu;
    DMA_CMAR(1) = (uint32_t)to;
    DMA_CNDTR(1) = transfers;
    DMA_CCR(1) = DMA_PL_HIGH | DMA_MINC | DMA_CIRC | (pair ? DMA_PSIZE_32 | DMA_MSIZE_32 : DMA_PSIZE_16 | DMA_MSIZE_16)
               | (irq ? 6u : 0u) | DMA_EN;
    if (irq) { NVIC_IPR(11) = 0x40; NVIC_ISER(0) = 1u << 11; }
    if (pair) ADC_CR2(ADC2) = go | ADC_CR2_EXTTRIG | ADC_CR2_EXT_SW;       /* it follows the first one */
    if (p->period) {
        TIM_CR2(TIM3) = 2u << 4;                     /* TRGO at update */
        timer_set(TIM3, p->period);
        if (a.mixed) {                               /* the same update reads the logic inputs */
            DMA_CPAR(3) = GPIOB + 0x09u;
            DMA_CMAR(3) = (uint32_t)a.bits;
            DMA_CNDTR(3) = a.cap;
            DMA_CCR(3) = DMA_PL_HIGH | DMA_MINC | DMA_CIRC | DMA_EN;
            TIM_DIER(TIM3) = 1u << 8;
        }
        ADC_CR2(ADC1) = go | ADC_CR2_DMA | ADC_CR2_EXTTRIG | ADC_CR2_EXT_TIM3;
        TIM_CR1(TIM3) = 1;
    } else {
        ADC_CR2(ADC1) = go | ADC_CR2_DMA | ADC_CR2_EXTTRIG | ADC_CR2_EXT_SW;
        ADC_CR2(ADC1) |= ADC_CR2_SWSTART;
    }
}

void acq_invert(int on) { inv = on ? 0xFFFu : 0; }

void acq_init(void) {
    RCC_AHBENR |= 1u;                                /* DMA1 */
    DEMCR |= 1u << 24;
    DWT_CTRL |= 1u;                                  /* the cycle counter */
    RCC_APB2ENR |= (1u << 2) | (1u << 3) | (1u << 9) | (1u << 10);         /* GPIOA, GPIOB, ADC1, ADC2 */
    RCC_APB1ENR |= (1u << 0) | (1u << 1);            /* TIM2, TIM3 */
    pin_mode(GPIOA, 1, PIN_ANALOG);                  /* CH1: PA1, not PA0 ( an erratum of the chip ); CH2: PA3 */
    pin_mode(GPIOA, 3, PIN_ANALOG);
    for (int i = 8; i < 16; i++) { pin_mode(GPIOB, i, PIN_PULLED); GPIO_BSRR(GPIOB) = 1u << (i + 16); }
    /* The calibration wants the converter's clock within its 14 MHz: 72 / 6. A capture sets its own. */
    RCC_CFGR = (RCC_CFGR & ~(3u << 14)) | (2u << 14);
    static const uint32_t adc[2] = {ADC1, ADC2};
    for (int i = 0; i < 2; i++) {
        ADC_CR2(adc[i]) = ADC_CR2_ADON;
        wait_us(2);
        ADC_CR2(adc[i]) = ADC_CR2_ADON | ADC_CR2_RSTCAL;
        while (ADC_CR2(adc[i]) & ADC_CR2_RSTCAL) { }
        ADC_CR2(adc[i]) = ADC_CR2_ADON | ADC_CR2_CAL;
        while (ADC_CR2(adc[i]) & ADC_CR2_CAL) { }
    }
    adc_off();
}

/* ---------------------------------------------------------------- the reducer */

/* `n` raw instants from the small ring into the big one. The codes are taken as the converters give them: an inverting
   front end is turned back on each result. An interleaved pair is never split ( k and `n` are even then ), so the order
   inside it, which is backwards in memory, does not matter.

   At the highest raw rate there are under 60 cycles for an instant, so two instants into one ( k = 2 ) - the case with
   the most results - has loops of its own, and the others add in 32 bits. */
#define TURN(v)  (uint16_t)(((v) ^ xm) + xa)         /* 65520 - v when the front end inverts */

static __attribute__((noinline, optimize("O3"))) void reduce_two(const uint16_t *p, uint32_t blocks) {
    const int both = a.mode == ACQ_BOTH;
    const uint32_t wide = a.woven, step = 1u << wide;   /* woven never holds peaks: there a place is an instant */
    const uint32_t xm = inv ? 0xFFFFu : 0, xa = inv ? 65521u : 0, cap = a.cap << wide;
    uint16_t *out1 = MEM16, *out2 = MEM16 + (wide ? 1 : a.cap * a.per);
    uint32_t pos = a.pos;
    a.done += blocks;
    while (blocks) {
        uint32_t run = (cap - pos) >> wide < blocks ? (cap - pos) >> wide : blocks;
        blocks -= run;
        if (a.peak) {
            if (both) do {
                uint32_t x = p[0], y = p[2], lo = x < y ? x : y, hi = x < y ? y : x;
                out1[2 * pos] = TURN((inv ? hi : lo) << 4); out1[2 * pos + 1] = TURN((inv ? lo : hi) << 4);
                x = p[1]; y = p[3]; lo = x < y ? x : y; hi = x < y ? y : x;
                out2[2 * pos] = TURN((inv ? hi : lo) << 4); out2[2 * pos + 1] = TURN((inv ? lo : hi) << 4);
                p += 4; pos++;
            } while (--run);
            else do {
                const uint32_t x = p[0], y = p[1], lo = x < y ? x : y, hi = x < y ? y : x;
                out1[2 * pos] = TURN((inv ? hi : lo) << 4); out1[2 * pos + 1] = TURN((inv ? lo : hi) << 4);
                p += 2; pos++;
            } while (--run);
        } else {
            const uint32_t *w = (const uint32_t *)p;
            if (both) do {
                const uint32_t sum = w[0] + w[1];    /* each half: CH1 low, CH2 high */
                w += 2;
                out1[pos] = TURN((sum & 0xFFFFu) << 3);
                out2[pos] = TURN((sum >> 16) << 3);
                pos += step;
            } while (--run);
            else do {
                const uint32_t two = *w++;
                out1[pos++] = TURN(((two & 0xFFFFu) + (two >> 16)) << 3);
            } while (--run);
            p = (const uint16_t *)w;
        }
        if (pos == cap) pos = 0;
    }
    a.pos = pos;
}

static __attribute__((noinline, optimize("O3"))) void reduce(const uint32_t *raw, uint32_t n) {
    const uint32_t k = a.plan.k;
    const int both = a.mode == ACQ_BOTH, peak = a.peak;
    const uint16_t *p = (const uint16_t *)raw;
    if (k == 2) { reduce_two(p, n / 2); return; }    /* `n` is half of the small ring: even */
    /* sum * scale >> shift = 16 * sum / k; up to k = 64 the product stays in 32 bits */
    const uint32_t shift = k <= 64 ? 16 : 20, scale = (16u << shift) / k;
    const uint32_t wide = a.woven, step = 1u << wide;
    const uint32_t xm = inv ? 0xFFFFu : 0, xa = inv ? 65521u : 0, cap = a.cap << wide;
    uint16_t *out1 = MEM16, *out2 = MEM16 + (wide ? 1 : a.cap * a.per);
    uint32_t count = a.count, pos = a.pos, done = a.done;
    uint32_t acc1 = a.acc1, acc2 = a.acc2, lo1 = a.lo1, hi1 = a.hi1, lo2 = a.lo2, hi2 = a.hi2;
    while (n) {
        uint32_t take = k - count;
        if (take > n) take = n;
        count += take;
        n -= take;
        if (peak) {
            if (both) do {
                const uint32_t v1 = *p++, v2 = *p++;
                if (v1 < lo1) lo1 = v1;
                if (v1 > hi1) hi1 = v1;
                if (v2 < lo2) lo2 = v2;
                if (v2 > hi2) hi2 = v2;
            } while (--take);
            else do {
                const uint32_t v = *p++;
                if (v < lo1) lo1 = v;
                if (v > hi1) hi1 = v;
            } while (--take);
        } else if (both) {
            const uint32_t *w = (const uint32_t *)p;
            do {                                        /* 16 sums of 12 bits fit in each half of a word */
                uint32_t m = take > 16 ? 16 : take, sum = 0;
                take -= m;
                do sum += *w++; while (--m);
                acc1 += sum & 0xFFFFu;
                acc2 += sum >> 16;
            } while (take);
            p = (const uint16_t *)w;
        } else do acc1 += *p++; while (--take);
        if (count < k) break;
        count = 0;
        if (peak) {
            out1[2 * pos] = TURN((inv ? hi1 : lo1) << 4);
            out1[2 * pos + 1] = TURN((inv ? lo1 : hi1) << 4);
            if (both) {
                out2[2 * pos] = TURN((inv ? hi2 : lo2) << 4);
                out2[2 * pos + 1] = TURN((inv ? lo2 : hi2) << 4);
            }
            lo1 = lo2 = 0xFFFF; hi1 = hi2 = 0;
        } else {
            const uint32_t v1 = shift == 16 ? (acc1 * scale) >> 16 : (uint32_t)(((uint64_t)acc1 * scale) >> 20);
            out1[pos] = TURN(v1);
            if (both) {
                const uint32_t v2 = shift == 16 ? (acc2 * scale) >> 16 : (uint32_t)(((uint64_t)acc2 * scale) >> 20);
                out2[pos] = TURN(v2);
            }
            acc1 = acc2 = 0;
        }
        if ((pos += step) == cap) pos = 0;
        done++;
    }
    a.count = count; a.pos = pos; a.done = done;
    a.acc1 = acc1; a.acc2 = acc2; a.lo1 = lo1; a.hi1 = hi1; a.lo2 = lo2; a.hi2 = hi2;
}

/* Both halves waiting means the reducer does not keep up: it is let go, or nothing else would ever run. */
void DMA1_Channel1_IRQHandler(void) {
    const uint32_t f = DMA1_ISR;
    DMA1_IFCR = f & 0xFu;
    if ((f & 6u) == 6u) { DMA_CCR(1) &= ~6u; return; }
    const uint32_t words = a.mode == ACQ_BOTH ? a.raw_half : a.raw_half / 2;
    const uint32_t *raw = mem + (MEM_WORDS - RAW_WORDS);
    if (f & (1u << 2)) reduce(raw, a.raw_half);
    if (f & (1u << 1)) reduce(raw + words, a.raw_half);
}

/* ---------------------------------------------------------------- starting */

/* How a plan lays the memory out: the instants of the big ring, the transfers of the converters' own ring. */
typedef struct { uint32_t cap, transfers, raw_instants, per; uint8_t raw; } layout_t;

/* With the logic inputs along the memory holds the ring of the analog inputs, then the ring of the bytes: an instant of
   one input takes 3 bytes, of two 5. */
#define MIXED_CAP_ONE  4096u
#define MIXED_CAP_BOTH 2456u
_Static_assert(MIXED_CAP_ONE * 3u <= MEM_WORDS * 4u && MIXED_CAP_BOTH * 5u <= MEM_WORDS * 4u, "the two rings fit");
_Static_assert(ACQ_MAX_MIXED_ONE + SLACK <= MIXED_CAP_ONE && ACQ_MAX_MIXED_BOTH + SLACK <= MIXED_CAP_BOTH, "captures fit");

/* live: the rings take half of the memory, the record being sent lies in the other. */
static layout_t layout_of(uint8_t mode, uint8_t acquire, const plan_t *p, int mixed, int live) {
    layout_t l = {0};
    if (mixed) {
        l.raw = 1;
        l.per = 1;
        l.cap = l.transfers = (mode == ACQ_BOTH ? MIXED_CAP_BOTH : MIXED_CAP_ONE) >> live;
        return l;
    }
    l.raw = p->k == 1;
    l.per = !l.raw && acquire == ACQ_PEAK ? 2 : 1;
    const int pair = mode == ACQ_BOTH || p->interleaved;
    if (l.raw) {
        l.transfers = (mode == ACQ_LOGIC ? MEM_WORDS * 4 : pair ? MEM_WORDS : MEM_WORDS * 2) >> live;
        l.cap = l.transfers * (p->interleaved ? 2 : 1);
    } else {
        const uint32_t room = ((MEM_WORDS - RAW_WORDS) * 2) >> live;      /* values */
        l.cap = room / (l.per * (mode == ACQ_BOTH ? 2u : 1u));
        l.transfers = pair ? RAW_WORDS : RAW_WORDS * 2;
        l.raw_instants = l.transfers * (p->interleaved ? 2 : 1);
    }
    return l;
}

/* The instants a capture of these settings has: what is asked, within what the memory and the reducer leave. */
static uint32_t fit(uint8_t mode, const layout_t *l, const plan_t *p, uint32_t asked, int mixed) {
    const uint32_t most = mixed ? (mode == ACQ_BOTH ? ACQ_MAX_MIXED_BOTH : ACQ_MAX_MIXED_ONE)
                        : ACQ_SINGLE(mode) ? ACQ_MAX_ONE : mode == ACQ_BOTH ? ACQ_MAX_BOTH : ACQ_MAX_LOGIC;
    uint32_t len = asked < 64 ? 64 : asked > most ? most : asked;
    /* the reducer adds half of the small ring at a time: that much may land behind a capture before it is stopped */
    const uint32_t slack = l->raw ? SLACK : SLACK + l->raw_instants / 2 / p->k;
    if (len + slack > l->cap) len = l->cap - slack;
    return len & ~1u;                                    /* interleaved: a whole number of transfers */
}

uint32_t acq_length(const acq_horizontal_t *h) {
    const int mixed = ACQ_MIXED(h);
    const uint8_t acquire = mixed || h->mode == ACQ_LOGIC ? ACQ_SAMPLE : h->acquire;
    const plan_t p = make_plan(h->mode, acquire, h->rate_hz, mixed);
    const layout_t l = layout_of(h->mode, acquire, &p, mixed, 0);
    return fit(h->mode, &l, &p, h->length, mixed);
}

/* The instants behind the converters that are safe to read in a layout of a plan. */
static uint32_t kept(const layout_t *l, const plan_t *p) { return l->cap - (l->raw ? SLACK : SLACK + l->raw_instants / 2 / p->k); }

/* The instants of a live record: what is asked, within the half of the memory that the rings leave. */
static uint32_t fit_live(uint8_t mode, const layout_t *half, const plan_t *p, uint32_t asked, int mixed) {
    const uint32_t len = fit(mode, half, p, asked, mixed), most = kept(half, p) - LIVE_SPARE;
    return (len > most ? most : len) & ~1u;
}

/* Whether a record of these settings is shown while it fills: a long one, where half of the memory still holds a
   screen of it. Single takes the whole of it instead. */
static int goes_live(const acq_horizontal_t *h, const acq_trigger_t *t) {
    if (t->mode == TRIG_SINGLE) return 0;
    const int mixed = ACQ_MIXED(h);
    const uint8_t acquire = mixed || h->mode == ACQ_LOGIC ? ACQ_SAMPLE : h->acquire;
    const plan_t p = make_plan(h->mode, acquire, h->rate_hz, mixed);
    const layout_t whole = layout_of(h->mode, acquire, &p, mixed, 0), half = layout_of(h->mode, acquire, &p, mixed, 1);
    const uint32_t len = fit(h->mode, &whole, &p, h->length, mixed), shorter = fit_live(h->mode, &half, &p, h->length, mixed);
    return (float)len * LIVE_PART > p.raw_hz / (float)p.k && shorter >= (len < LIVE_LEAST ? len : LIVE_LEAST);
}

/* Sets the converters going for the mode. woven: a reduced stream of two inputs, CH1 and CH2 in turn. */
static void begin(uint8_t mode, uint8_t acquire, uint32_t rate_hz, int stream, int mixed, int live) {
    adc_off();
    a.mode = mode;
    a.mixed = mixed && mode != ACQ_LOGIC;
    a.acquire = a.mixed || mode == ACQ_LOGIC ? ACQ_SAMPLE : acquire;
    a.plan = make_plan(mode, a.acquire, rate_hz, a.mixed);
    layout_t l = layout_of(mode, a.acquire, &a.plan, a.mixed, live);
    if (stream && mode == ACQ_LOGIC) l.transfers = l.cap = LOGIC_RING;
    a.bits = a.mixed ? MEM8 + l.cap * (mode == ACQ_BOTH ? 4u : 2u) : MEM8;
    a.raw = l.raw;
    a.peak = !a.raw && a.acquire == ACQ_PEAK;
    a.woven = stream && !a.raw && mode == ACQ_BOTH;
    a.written = a.last_unit = a.done = a.pos = a.count = a.acc1 = a.acc2 = a.hi1 = a.hi2 = 0;
    a.lo1 = a.lo2 = 0xFFFF;
    a.per = l.per;
    a.cap = l.cap;
    if (a.raw) {
        a.ipu = a.plan.interleaved ? 2 : 1;
        a.units = l.transfers;
        run(&a.plan, mem, a.units, 0);
    } else {
        a.raw_instants = l.raw_instants;
        a.raw_half = l.raw_instants / 2;
        run(&a.plan, mem + (MEM_WORDS - RAW_WORDS), l.transfers, 1);
    }
}

static uint32_t look(void) {
    if (!a.raw) return a.written = a.done;
    uint32_t unit = a.units - DMA_CNDTR(a.mode == ACQ_LOGIC ? 2 : 1);
    if (unit >= a.units) unit = 0;
    uint32_t step = unit >= a.last_unit ? unit - a.last_unit : unit + a.units - a.last_unit;
    a.last_unit = unit;
    return a.written += step * a.ipu;
}

/* ---------------------------------------------------------------- captures */

void acq_start(const acq_horizontal_t *h, const acq_trigger_t *t) {
    s.live = goes_live(h, t);
    begin(h->mode, h->acquire, h->rate_hz, 0, h->mixed, s.live);
    const layout_t l = layout_of(a.mode, a.acquire, &a.plan, a.mixed, s.live);
    const uint32_t len = s.live ? fit_live(a.mode, &l, &a.plan, h->length, a.mixed) : fit(a.mode, &l, &a.plan, h->length, a.mixed);
    s.t = *t;
    s.length = len;
    if (s.live) {
        /* the trigger stays where the whole record would have it on the screen, a shortened one ends sooner */
        const layout_t whole = layout_of(a.mode, a.acquire, &a.plan, a.mixed, 0);
        const uint32_t pre = fit(a.mode, &whole, &a.plan, h->length, a.mixed) * h->pretrigger / 1000u;
        const uint32_t rate = (uint32_t)(a.plan.raw_hz / (float)a.plan.k);
        s.pre = (pre > len - 16u ? len - 16u : pre) & ~1u;
        s.keep = kept(&l, &a.plan);
        s.rolls = len - s.pre > rate / 2u;                  /* the trigger would be shown half a second late */
        s.partial = len > rate;                             /* a second and more: seen as it comes */
        s.quiet = len < rate / 8u ? len : rate / 8u < 16u ? 16u : rate / 8u;
        s.shown = ~0u;
        s.found = s.ready = 0;
        s.tick = millis();
    } else s.pre = (len * h->pretrigger / 1000u) & ~1u;
    s.scan = s.pre ? s.pre : 1;
    s.state = S_SEARCH;
    s.armed = 0;
    s.forced = 0;
    s.triggered = 0;
    s.started = millis();
    hw.use = a.raw && a.plan.raw_hz > HW_HZ;
    const float cycles = (float)CPU_HZ / a.plan.raw_hz;
    /* an edge of a line comes before the conversion of its instant is done: two instants more, the last one is in */
    hw.after = (uint32_t)((float)(len - s.pre + (a.mixed ? 2u : 0u)) * cycles) + 1u;
    hw.before = (uint32_t)((float)(s.pre + 2u) * cycles) + 1u;
    hw.full = (uint32_t)((float)len * cycles) + 1u;
    hw.started = DWT_CYCCNT;
    /* Auto: two windows, at least 40 ms, without a trigger */
    s.deadline = (uint32_t)(2000.f * (float)len / (a.plan.raw_hz / (float)a.plan.k)) + 40u;
}

void acq_force(void) { s.forced = 1; }

void acq_stop(void) {
    adc_off();
    s.state = S_IDLE;
}

/* ---------------------------------------------------------------- the trigger in hardware */

/* Above HW_HZ the program cannot look at every instant: the analog watchdog of the converter ( for the logic inputs,
   the edge of the pin itself ) fires at the crossing, the DMA counter tells the place, and a timer stops the converters
   when the part after the trigger is in. */
static uint32_t look(void);

static void hw_off(void) {
    EXTI_IMR = 0;
    NVIC_ICER(0) = (1u << 18) | (1u << 23) | (1u << 28) | (1u << 29);
    NVIC_ICER(1) = 1u << (40 - 32);
    TIM_DIER(TIM2) = 0;
    TIM_DIER(TIM3) = 0;
    NVIC_ICPR(0) = (1u << 18) | (1u << 23) | (1u << 28) | (1u << 29);
    NVIC_ICPR(1) = 1u << (40 - 32);
    hw.state = H_OFF;
}

/* The converters the trigger's input goes to: both when they take it in turns. */
static void watch(uint32_t low, uint32_t high) {
    const int second = a.mode == ACQ_BOTH && s.t.source == SRC_CH2;
    const uint32_t set = ADC_CR1_AWDEN | ADC_CR1_AWDSGL | ADC_CR1_AWDIE | (second || a.mode == ACQ_CH2 ? 3u : 1u);
    for (uint32_t adc = second ? ADC2 : ADC1;; adc = ADC2) {
        ADC_LTR(adc) = low;
        ADC_HTR(adc) = high;
        ADC_SR(adc) = ~1u;
        ADC_CR1(adc) = (ADC_CR1(adc) & (0xFu << 16)) | set;
        if (adc == ADC2 || !a.plan.interleaved) break;
    }
}

/* The stop, `cycles` from now, by a timer that the converters of this mode leave free. */
static void stop_after(uint32_t cycles) {
    const uint32_t tim = a.mode == ACQ_LOGIC ? TIM3 : TIM2, irq = a.mode == ACQ_LOGIC ? 29u : 28u;
    const uint32_t psc = cycles / 65536u + 1u;
    TIM_CR1(tim) = 0;
    TIM_PSC(tim) = psc - 1;
    TIM_ARR(tim) = cycles / psc + 1u;
    TIM_CNT(tim) = 0;
    TIM_EGR(tim) = 1;
    TIM_SR(tim) = 0;
    TIM_DIER(tim) = 1;
    NVIC_IPR(irq) = 0;
    NVIC_ISER(0) = 1u << irq;
    TIM_CR1(tim) = (1u << 3) | 1u;                   /* one pulse */
}

static void halt(void) {
    if (a.mode == ACQ_LOGIC) TIM_CR1(TIM2) = 0;
    else {
        if (a.mixed) TIM_CR1(TIM3) = 0;              /* its updates read the logic inputs */
        ADC_CR2(ADC1) = 0; ADC_CR2(ADC2) = 0;
    }
    hw.state = H_DONE;
}

/* The place in the ring the next instant goes to. */
static uint32_t place(void) {
    uint32_t unit = a.units - DMA_CNDTR(a.mode == ACQ_LOGIC ? 2 : 1);
    if (unit >= a.units) unit = 0;
    return unit * a.ipu;
}

static void fired(void) {
    /* a trigger on a line is found in the ring of the lines: that of the converters is behind it by a conversion */
    hw.at = a.mixed && ON_BITS ? (a.cap - DMA_CNDTR(3)) % a.cap : place();
    s.triggered = 1;
    stop_after(hw.after);
    ADC_CR1(ADC1) &= ~ADC_CR1_AWDIE;
    ADC_CR1(ADC2) &= ~ADC_CR1_AWDIE;
    EXTI_IMR = 0;
    hw.state = H_AFTER;
}

void ADC1_2_IRQHandler(void) {
    const uint32_t f = (ADC_SR(ADC1) | ADC_SR(ADC2)) & 1u;
    ADC_SR(ADC1) = ~1u;
    ADC_SR(ADC2) = ~1u;
    if (!f) return;
    if (hw.state == H_ARM) {                          /* far enough on the other side: now the level itself */
        hw.state = H_FIRE;
        if (hw.to_high) watch(0, hw.fire ? hw.fire - 1u : 0);
        else watch(hw.fire < 4095u ? hw.fire + 1u : 4095u, 4095);
    } else if (hw.state == H_FIRE) fired();
}

static void edge_irq(void) {
    EXTI_PR = 0xFF00u;
    if (hw.state == H_FIRE) fired();
}
void EXTI9_5_IRQHandler(void) { edge_irq(); }
void EXTI15_10_IRQHandler(void) { edge_irq(); }

static void stopper(uint32_t tim) {
    TIM_SR(tim) = 0;
    TIM_DIER(tim) = 0;
    if (hw.state == H_AFTER) halt();
}
void TIM2_IRQHandler(void) { stopper(TIM2); }
void TIM3_IRQHandler(void) { stopper(TIM3); }

/* Arms once the part before the trigger is in. */
static void arm(void) {
    if (ON_BITS) {
        const uint32_t line = 8u + s.t.logic_bit;
        AFIO_EXTICR(line / 4u) = (AFIO_EXTICR(line / 4u) & ~(0xFu << (line % 4u * 4u))) | (1u << (line % 4u * 4u));
        EXTI_RTSR = s.t.falling ? 0 : 1u << line;
        EXTI_FTSR = s.t.falling ? 1u << line : 0;
        EXTI_PR = 1u << line;
        hw.state = H_FIRE;
        EXTI_IMR = 1u << line;
        NVIC_IPR(23) = 0; NVIC_IPR(40) = 0;
        NVIC_ISER(0) = 1u << 23;
        NVIC_ISER(1) = 1u << (40 - 32);
        return;
    }
    const int32_t level = s.t.level, hyst = s.t.hysteresis ? s.t.hysteresis : 1;
    /* in the codes as the program gives them out: rising arms at or below level - hyst and fires at level,
       falling arms at or above level + hyst and fires below level */
    int32_t armed = s.t.falling ? level + hyst - 1 : level - hyst + 1;
    int32_t fire = s.t.falling ? level - 1 : level;
    hw.to_high = !s.t.falling;
    if (inv) { armed = 4095 - armed; fire = 4095 - fire; hw.to_high = !hw.to_high; }
    hw.arm = (uint16_t)(armed < 0 ? 0 : armed > 4095 ? 4095 : armed);
    hw.fire = (uint16_t)(fire < 0 ? 0 : fire > 4095 ? 4095 : fire);
    hw.state = H_ARM;
    NVIC_IPR(18) = 0;
    if (hw.to_high) watch(hw.arm, 4095);               /* fires below */
    else watch(0, hw.arm);                            /* fires above */
    NVIC_ISER(0) = 1u << 18;
}

/* The lowest and the highest of the trigger's input at instant i of the ring. */
static inline void level_at(uint32_t i, uint32_t *lo, uint32_t *hi) {
    if (ON_BITS) { *lo = *hi = (a.bits[i] >> s.t.logic_bit) & 1u; return; }
    const int second = a.mode == ACQ_BOTH && s.t.source == SRC_CH2;
    if (a.raw) {
        uint32_t v = a.mode == ACQ_BOTH ? MEM16[2 * i + second] : MEM16[a.plan.interleaved ? i ^ 1u : i];
        *lo = *hi = v ^ inv;
        return;
    }
    const uint16_t *m = MEM16 + (second ? a.cap * a.per : 0);
    *lo = m[i * a.per] >> 4;
    *hi = m[i * a.per + (a.per - 1)] >> 4;
}

/* Looks from s.scan up to `to`; 1: found, s.at is the instant. */
static __attribute__((optimize("O2"))) int search(uint32_t to) {
    const int logic = ON_BITS, falling = s.t.falling;
    const uint8_t *const bits = a.bits;
    const uint32_t level = logic ? 1 : s.t.level;
    const uint32_t hyst = logic ? 1 : s.t.hysteresis ? s.t.hysteresis : 1;
    const uint32_t arm = falling ? (logic ? level : level + hyst) : level > hyst ? level - hyst : 0;   /* a bit: 0 or 1 */
    uint32_t i = s.scan, at = i % a.cap, armed = s.armed;
    const uint32_t left = to > i ? to - i : 0;
    /* where an instant lies and what turns it into a code: as level_at(), worked out once */
    const int second = a.mode == ACQ_BOTH && s.t.source == SRC_CH2;
    const uint16_t *m = MEM16;
    uint32_t wide = 0, odd = 0, x = 0, down = 0, top = 0;
    if (logic) { down = s.t.logic_bit; x = 0; }
    else if (a.raw) {
        x = inv;
        if (a.mode == ACQ_BOTH) { wide = 1; m += second; }
        else odd = a.plan.interleaved;                  /* the pairs of the two converters lie backwards */
    } else {
        down = 4;
        m += second ? a.cap * a.per : 0;
        wide = a.per - 1;
        top = a.per - 1;
    }
    for (uint32_t n = left; n; n--) {
        uint32_t lo, hi;
        if (logic) lo = hi = (uint32_t)(bits[at] >> down) & 1u;
        else {
            const uint16_t *v = m + ((at << wide) ^ odd);
            lo = (uint32_t)(v[0] ^ x) >> down;
            hi = (uint32_t)(v[top] ^ x) >> down;
        }
        if (++at == a.cap) at = 0;
        if (!falling) {
            if (armed) { if (hi >= level) goto found; }
            else if (lo <= arm && (lo < level)) armed = 1;
        } else {
            if (armed) { if (lo < level) goto found; }
            else if (hi >= arm) armed = 1;
        }
        continue;
found:
        s.at = i + (left - n);
        return 1;
    }
    s.scan = i + left;
    s.armed = (uint8_t)armed;
    return 0;
}

/* The window [first, first + length) of the ring as arrays of values. */
static void hand_over(uint32_t first, acq_frame_t *f) {
    const uint32_t from = first % a.cap, len = s.length;
    f->ch1 = f->ch2 = 0;
    f->logic = 0;
    f->peak = a.peak;
    f->values = len * a.per;
    if (a.mode == ACQ_LOGIC || a.mixed) f->logic = row8(a.bits, a.cap, from, len);
    if (a.mode == ACQ_LOGIC) return;
    if (a.raw) {
        if (a.mode == ACQ_BOTH) {
            uint16_t *p = row16(MEM16, a.cap * 2, from * 2, len * 2);
            /* the capture leaves at least 2 * SLACK values free, below it or above it */
            unshuffle(p, len, (uint32_t)(p - MEM16) >= WEAVE ? MEM16 : p + 2 * len);
            widen16(p, len * 2, inv, 0);
            f->ch1 = p;
            f->ch2 = p + len;
        } else {
            uint16_t *p = row16(MEM16, a.cap, from, len);       /* from is even when interleaved: pairs stay pairs */
            widen16(p, len, inv, a.plan.interleaved);
            if (a.mode == ACQ_CH2) f->ch2 = p; else f->ch1 = p;
        }
        return;
    }
    uint16_t *one = row16(MEM16, a.cap * a.per, from * a.per, f->values);
    if (a.mode == ACQ_CH2) f->ch2 = one; else f->ch1 = one;
    if (a.mode == ACQ_BOTH) f->ch2 = row16(MEM16 + a.cap * a.per, a.cap * a.per, from * a.per, f->values);
}

/* The last crossing near the place the watchdog was served at: exact to the instant. The crossing lies just before that
   place, or in the transfer that was still on its way when the place was read, a few dozen cycles after the crossing;
   that one is in by now whenever the record goes on past the trigger. */
static uint32_t refine(uint32_t end) {
    const uint32_t level = ON_BITS ? 1u : s.t.level;
    const uint32_t ahead = s.length - s.pre >= a.ipu ? a.ipu : 0;
    for (uint32_t back = 0; back < BACK + ahead; back++) {
        const uint32_t i = (end + a.cap + ahead - 1 - back) % a.cap, before = (i + a.cap - 1) % a.cap;
        uint32_t v, was, unused;
        level_at(i, &v, &unused);
        level_at(before, &was, &unused);
        if (s.t.falling ? v < level && was >= level : v >= level && was < level) return i;
    }
    return (end + a.cap - 1) % a.cap;
}

static int finish(uint32_t at, acq_frame_t *f) {
    if (a.plan.interleaved && a.raw) at &= ~1u;
    adc_off();
    s.state = S_IDLE;
    f->trigger_index = s.pre;
    f->triggered = s.triggered;
    hand_over(at + a.cap - s.pre, f);
    return 1;
}

/* The converters and the DMA work alone. The time is counted by the cycle counter: the ring may go round any number of
   times. For the logic inputs the processor sleeps meanwhile, so that the bus is the DMA's; for the analog ones it does
   not: its supply current going up and down doubles the noise of the converters. */
static void idle(void) { if (a.mode == ACQ_LOGIC) wait_for_interrupt(); }

static int poll_hardware(acq_frame_t *f) {
    if (hw.state == H_OFF) {
        if (DWT_CYCCNT - hw.started < hw.before) return 0;
        s.started = millis();
        arm();
        return 0;
    }
    if (hw.state == H_ARM || hw.state == H_FIRE) {
        if (!(s.forced || (s.t.mode == TRIG_AUTO && millis() - s.started > s.deadline)) || DWT_CYCCNT - hw.started < hw.full) {
            idle();
            return 0;
        }
        NVIC_ICER(0) = (1u << 18) | (1u << 23);
        NVIC_ICER(1) = 1u << (40 - 32);
        if (hw.state == H_ARM || hw.state == H_FIRE) halt();     /* no trigger: the last window there is */
    }
    if (hw.state != H_DONE) { idle(); return 0; }
    return finish(s.triggered ? refine(hw.at) : place() + a.cap - (s.length - s.pre), f);
}

int acq_poll(acq_frame_t *f) {
    if (s.state == S_IDLE) return 0;
    if (hw.use) return poll_hardware(f);
    uint32_t now = look();
    if (s.state == S_SEARCH) {
        if (now < s.pre + 2) { s.started = millis(); return 0; }
        /* fell behind: what was not looked at is gone, look on from what is still there */
        if (now - s.scan > a.cap - s.pre - SLACK) { s.scan = now - 16; s.armed = 0; }
        if (search(now)) { s.state = S_TAIL; s.triggered = 1; }
        else if (s.forced || (s.t.mode == TRIG_AUTO && millis() - s.started > s.deadline)) {
            if (now < s.length) return 0;            /* the window is not full yet */
            s.at = now - s.length + s.pre;
            s.state = S_TAIL;
            s.triggered = 0;
        } else return 0;
        s.at = a.plan.interleaved && a.raw ? s.at & ~1u : s.at;
    }
    const uint32_t end = s.at + (s.length - s.pre);
    /* the last stretch is waited for here: the converters must not run far past it */
    if (now < end && (float)(end - now) * 500.f > a.plan.raw_hz / (float)a.plan.k) return 0;
    while (look() < end) { }
    halt();
    adc_off();
    s.state = S_IDLE;
    f->trigger_index = s.pre;
    f->triggered = s.triggered;
    hand_over(s.at - s.pre, f);
    return 1;
}

/* ---------------------------------------------------------------- the live record of a slow time base */

/* The instants [first, first + n) of the rings as arrays in the other half of the memory: the converters run on while
   these are sent. */
static void copy_out(uint32_t first, uint32_t n, acq_frame_t *f) {
    const uint32_t from = first % a.cap, head = a.cap - from < n ? a.cap - from : n;
    uint16_t *out = MEM16 + (a.raw ? MEM_WORDS : MEM_WORDS - RAW_WORDS);
    f->ch1 = f->ch2 = 0;
    f->logic = 0;
    f->peak = a.peak;
    f->values = n * a.per;
    if (a.mode != ACQ_LOGIC) {
        const int two = a.mode == ACQ_BOTH;
        uint16_t *const one = out, *const other = one + n * a.per;
        if (!a.raw) {
            memcpy(one, MEM16 + from * a.per, head * a.per * 2);
            memcpy(one + head * a.per, MEM16, (n - head) * a.per * 2);
            if (two) {
                const uint16_t *ring = MEM16 + a.cap * a.per;
                memcpy(other, ring + from * a.per, head * a.per * 2);
                memcpy(other + head * a.per, ring, (n - head) * a.per * 2);
            }
        } else if (two) {                                   /* the pairs of the two converters, CH1 first */
            const uint16_t *v = MEM16 + from * 2;
            for (uint32_t i = 0; i < head; i++, v += 2) { one[i] = v[0]; other[i] = v[1]; }
            v = MEM16;
            for (uint32_t i = head; i < n; i++, v += 2) { one[i] = v[0]; other[i] = v[1]; }
            widen16(one, n * 2, inv, 0);
        } else {
            memcpy(one, MEM16 + from, head * 2);
            memcpy(one + head, MEM16, (n - head) * 2);
            widen16(one, n, inv, 0);
        }
        if (a.mode == ACQ_CH2) f->ch2 = one; else f->ch1 = one;
        if (two) f->ch2 = other;
        out = one + n * a.per * (two ? 2u : 1u);
    }
    if (a.mode == ACQ_LOGIC || a.mixed) {
        uint8_t *const to = (uint8_t *)out;
        memcpy(to, a.bits + from, head);
        memcpy(to + head, a.bits, n - head);
        f->logic = to;
    }
}

int acq_live(void) { return s.live && s.state != S_IDLE; }

int acq_live_poll(acq_frame_t *f, int room) {
    const uint32_t now = look(), post = s.length - s.pre;
    if (now > 0xC0000000u) return -1;                   /* the count would run over */
    if (now > s.scan && now - s.scan > s.keep) { s.scan = now - s.keep; s.armed = 0; }     /* fell behind */
    /* the trigger is looked for where the record after it is whole */
    const uint32_t to = now > post ? now - post : 0;
    while (to > s.scan && search(to)) { s.found = 1; s.scan = s.at + 1; s.armed = 0; }
    if (!room) return 0;                                /* the memory of the last picture is not free yet */

    const int shows = s.forced || s.t.mode == TRIG_AUTO, rolls = s.rolls && s.t.mode == TRIG_AUTO;
    /* a trigger's record is taken as soon as it is whole - a long one is soon written over - and waits for its turn */
    if (!s.ready && !rolls && now >= s.length && s.found && s.at != s.shown && now - (s.at - s.pre) <= s.keep) {
        copy_out(s.at - s.pre, s.length, &held);
        held.trigger_index = s.pre;
        held.triggered = 1;
        s.shown = s.at;
        s.ready = 1;
    }
    if (millis() - s.tick < LIVE_EVERY_MS) return 0;
    if (s.ready) {
        *f = held;
        s.ready = 0;
    } else {
        uint32_t first, n = s.length;
        if (now < n) {                                  /* the record is still filling */
            if (!shows || !(s.partial || s.forced) || now < 16) return 0;
            first = 0;
            n = now & ~1u;
        } else if (shows && (s.forced || rolls || to - (s.found ? s.at : s.pre) > (s.found ? s.length : s.quiet))) {
            first = now - n;                            /* Auto: without a trigger, the newest there is */
        } else return 0;
        copy_out(first, n, f);
        f->trigger_index = s.pre < n ? s.pre : n;
        f->triggered = 0;
    }
    s.forced = 0;
    s.tick = millis();
    return 1;
}

int acq_retune(const acq_trigger_t *t) {
    if (!acq_live() || t->mode == TRIG_SINGLE || !t->running) return 0;
    const uint32_t now = look();
    s.t = *t;
    s.scan = (now > s.keep ? now - s.keep : 0) + s.pre; /* what the rings hold is looked through anew */
    s.armed = 0;
    s.found = s.ready = 0;
    s.shown = ~0u;
    return 1;
}

/* ---------------------------------------------------------------- the stream */

/* pos: the place of `taken` in the ring - counted beside it, a ring is not a power of 2 and `taken` goes round 32 bits */
static struct { uint32_t taken, pos, holding; uint8_t eight; } st;

static void advance(uint32_t n) {
    st.taken += n;
    st.pos = (st.pos + n % a.cap) % a.cap;
}

#define LOGIC_CHUNK  256u            /* instants coded before the place of the DMA is looked at again */
#define RECORD(i)    ((logic_record_t *)(MEM8 + LOGIC_RING) + (i))
static struct { logic_enc_t enc; uint32_t opened, lost; uint8_t head, ready; } lg;

void acq_stream_start(uint8_t mode, uint8_t acquire, uint32_t rate_hz, int eight, int mixed) {
    s.state = S_IDLE;
    begin(mode, mode == ACQ_LOGIC || acquire == ACQ_PEAK ? ACQ_SAMPLE : acquire, rate_hz, 1, mixed, 0);
    st.taken = st.pos = st.holding = 0;
    lg.lost = 0;
    lg.head = lg.ready = 0;
    logic_reset(&lg.enc);
    st.eight = eight && mode != ACQ_LOGIC && !a.mixed;
}

/* The DMA counter tells the place in the ring, not the laps: it is read more often than the ring goes round. */
void acq_watch(void) { (void)look(); }

float acq_stream_rate(void) { return a.plan.raw_hz / (float)a.plan.k; }
uint32_t acq_stream_index(void) { return st.taken; }

uint32_t acq_stream_next(const uint16_t **values, const uint8_t **bytes, uint32_t room, uint32_t *logic, uint32_t *lost) {
    *values = 0;
    *bytes = 0;
    *logic = 0;
    *lost = 0;
    if (st.holding) return 0;
    uint32_t now = look();
    /* The stretch being sent lies in the ring and must be read before the converters come round to it: a pack of 1 KB
       takes up to 2 ms on the cable. A quarter of the ring is kept free ahead of the converters for that; two inputs
       have half as long a ring, so half of it. */
    const uint32_t behind = a.mode == ACQ_BOTH ? a.cap / 2 : a.cap - a.cap / 4;
    if (now - st.taken > behind) {
        const uint32_t to = (now - a.cap / 8) & ~1u;
        *lost = to - st.taken;
        advance(*lost);
    }
    uint32_t n = now - st.taken;
    const uint32_t from = st.pos;
    if (n > a.cap - from) n = a.cap - from;          /* up to the end of the ring */
    const uint32_t both = a.mode == ACQ_BOTH ? 2u : 1u;
    const uint32_t size = a.mode == ACQ_LOGIC ? 1u : (st.eight ? both : 2u * both) + (a.mixed ? 1u : 0u);    /* bytes of an instant */
    uint32_t max = room / size;
    if (max > ACQ_PIECE / both) max = ACQ_PIECE / both;
    if (n > max) n = max;
    else if (n < 64 && n < a.cap - from && (float)n * 50.f < a.plan.raw_hz / (float)a.plan.k) return 0;  /* 20 ms worth */
    if (a.plan.interleaved && a.raw) n &= ~1u;
    if (!n) return 0;
    st.holding = n;
    if (a.mode == ACQ_LOGIC) { *bytes = a.bits + from; return n; }
    if (a.mixed) { *bytes = a.bits + from; *logic = st.holding; }
    uint16_t *p = MEM16 + from * both;               /* two inputs lie in turn: as the converters or the reducer put them */
    const uint32_t count = n * both;
    const int swap = a.raw && a.plan.interleaved;
    if (st.eight) {
        narrow8(p, count, a.raw ? inv : 0, a.raw ? 4 : 8, swap);
        *bytes = (uint8_t *)p;
    } else {
        if (a.raw) widen16(p, count, inv, swap);
        *values = p;
    }
    return count;
}

void acq_stream_taken(void) {
    advance(st.holding);
    st.holding = 0;
}

/* ---------------------------------------------------------------- the stream of the logic inputs alone */

static void logic_record_done(void) {
    if (!lg.enc.open) return;
    logic_close(&lg.enc);
    lg.ready++;
}

void acq_logic_run(void) {
    uint32_t left = a.cap / 2;                              /* a call ends: the loop has other work */
    while (left) {
        uint32_t n = look() - st.taken;
        if (n > a.cap / 8 * 5) {                            /* the DMA is about to come round: keep a quarter of the ring */
            logic_record_done();                            /* a record holds instants one after another */
            const uint32_t skip = n - a.cap / 4;
            advance(skip);
            lg.lost += skip;
            n -= skip;
        }
        if (n > a.cap - st.pos) n = a.cap - st.pos;
        if (n > left) n = left;
        if (n > LOGIC_CHUNK) n = LOGIC_CHUNK;
        if (!n) break;
        if (!lg.enc.open) {
            if (lg.ready == 2) break;                       /* the cable is behind: the ring holds what comes */
            logic_open(&lg.enc, RECORD((lg.head + lg.ready) & 1), a.bits[st.pos], st.taken, lg.lost);
            lg.lost = 0;
            lg.opened = DWT_CYCCNT;
            advance(1);
            left--;
            continue;
        }
        const uint32_t took = logic_feed(&lg.enc, a.bits + st.pos, n);
        advance(took);
        left -= took;
        if (took < n || lg.enc.open->instants == LOGIC_INSTANTS) logic_record_done();
    }
    /* quiet lines are told of as well: a record goes 20 ms after it began */
    if (lg.enc.open && DWT_CYCCNT - lg.opened > CPU_HZ / 50) logic_record_done();
}

const logic_record_t *acq_logic_record(void) { return lg.ready ? RECORD(lg.head) : 0; }

void acq_logic_sent(void) {
    if (!lg.ready) return;
    lg.head ^= 1;
    lg.ready--;
}
