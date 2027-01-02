#include "acq.h"
#include "chip.h"
#include "live.h"
#include "samples.h"

/* The sample memory. A reducing acquisition gives its last RAW_WORDS to the converters. */
#define MEM_WORDS 2304u                                  /* 9 KB: 4608 values */
#define RAW_WORDS 384u
#define STAGE_WORDS (ACQ_STAGE_BYTES / 4u)               /* two of them end the memory while a stream runs */
#define SLACK     144u               /* instants the converter may run on past a capture before it is spoiled */

_Static_assert(ACQ_MAX_LENGTH + SLACK <= MEM_WORDS * 2u, "a capture does not fit the sample memory");

static uint32_t mem[MEM_WORDS];
#define MEM16 ((uint16_t *)mem)

/* How the converters run. */
typedef struct {
    uint32_t period;                 /* CPU cycles between triggers; 0: the converters run on their own */
    float    raw_hz;                 /* instants per second out of them */
    uint8_t  presc;                  /* ADC clock: 0 - 36 MHz, 1 - 18 MHz ( beyond the data sheet's 14 ), 2 - 12 MHz */
    uint8_t  interleaved;            /* both converters take the input in turn */
    uint8_t  smp;                    /* sampling time code */
    uint32_t k;                      /* raw instants in one instant given out */
} plan_t;

static struct {
    uint8_t  acquire, raw, peak, eight, running, counted;
    plan_t   plan;
    float    out_hz;                 /* instants a second into the big ring */
    uint32_t worth, spin;            /* of the loop: 20 ms of instants, 2 ms of them */
    uint32_t cap;                    /* instants the big ring holds */
    uint32_t per;                    /* values of an instant */
    uint32_t window;                 /* instants of a live capture: its copy lies behind the big ring; 0: not one */
    /* raw */
    uint32_t units, last_unit;       /* DMA transfers in the ring, where the last look found it */
    uint32_t ipu;                    /* instants in a transfer */
    /* reducing */
    uint32_t raw_instants, raw_half; /* of the small ring */
    uint32_t acc, count, lo, hi;
    volatile uint32_t done;          /* instants the reducer has put into the big ring */
    volatile uint32_t laps;          /* of a raw stream: the DMA counts them */
    uint32_t *small;                 /* the converters' ring of a reducing acquisition */
    uint32_t pos;                    /* its place in it */
    /* both */
    uint32_t written;                /* instants so far */
} a;

/* The search for a trigger. */
static struct {
    acq_trigger_t t;
    uint32_t length, pre, scan, at, deadline, started;
    uint8_t state, armed, forced, triggered;
    acq_horizontal_t h;              /* what was asked: a live capture starts itself anew once in hours */
    live_t live;
} s;

enum { S_IDLE, S_SEARCH, S_TAIL, S_LIVE };

#define HW_HZ     500000.f
#define BACK      96u                /* instants looked back from where the watchdog was served */

enum { H_OFF, H_ARM, H_FIRE, H_AFTER, H_DONE };

static struct {
    volatile uint8_t state;
    uint8_t  use, falling;           /* falling: the crossing now armed is downwards */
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

/* One trigger per instant: period cycles; TIM4 counts 16 bits with a prescaler. */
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
static void free_or_timed(plan_t *p, float hz) {
    p->period = 0; p->interleaved = 0; p->presc = 2; p->smp = 0;
    if (hz > 3000000.f)      { p->raw_hz = 5142857.1f; p->interleaved = 1; p->presc = 0; }
    else if (hz > 2140000.f) { p->raw_hz = 2571428.6f; p->interleaved = 1; p->presc = 1; }
    else if (hz > 1500000.f) { p->raw_hz = 1714285.7f; p->interleaved = 1; }
    else if (hz > 1070000.f) { p->raw_hz = 1285714.3f; p->presc = 1; }
    else if (hz > 720000.f)  { p->raw_hz = 857142.9f; }
    else timed(p, hz);
}

#define TOP_REDUCED 1714285.7f                       /* the reducer keeps up with this many raw instants a second */

static plan_t make_plan(uint8_t acquire, uint32_t wished) {
    plan_t p = {0};
    float hz = wished ? (float)wished : 1.f;
    p.k = 1;
    if (acquire != ACQ_SAMPLE) {
        /* as fast as the reducer keeps up with, and a whole number of raw instants in each one given out */
        /* hz - 0.5: the rate is reported in whole Hz, and asking for the reported one has to make it again ( 100 kHz asked
           is 107143 given: 1714285.7 / 107143 is a hair under 16 ) */
        float k = TOP_REDUCED / (hz - 0.5f);
        if (k >= 2.f) {
            p.k = k > 4096.f ? 4096u : (uint32_t)k;
            for (;; p.k--) {                         /* interleaved: a block is a whole number of pairs */
                free_or_timed(&p, hz * (float)p.k > TOP_REDUCED * 0.99f ? TOP_REDUCED : hz * (float)p.k);
                if (!p.interleaved || !(p.k & 1u)) return p;
            }
        }
    }
    free_or_timed(&p, hz);
    return p;
}

float acq_rate(const acq_horizontal_t *h) {
    const plan_t p = make_plan(h->acquire, h->rate_hz);
    return p.raw_hz / (float)p.k;
}

/* ---------------------------------------------------------------- converters, DMA, timers */

static void hw_off(void);

static void adc_off(void) {
    hw_off();
    TIM_CR1(TIM4) = 0;
    TIM_CR1(TIM2) = 0;
    TIM_DIER(TIM2) = 0;
    DMA_CCR(1) = 0;
    DMA1_IFCR = 0xFu;
    NVIC_ICER(0) = 1u << 11;                         /* DMA1 channel 1 */
    ADC_CR2(ADC1) = 0;                               /* off: the running conversion is dropped */
    ADC_CR2(ADC2) = 0;
    a.running = 0;
}

static int acq_adc2_free(void) { return !a.running || !a.plan.interleaved; }

/* Starts the converters into `to`: `transfers` DMA transfers, around for ever. irq: at every half. */
static void run(const plan_t *p, void *to, uint32_t transfers, int irq) {
    adc_off();
    a.running = 1;
    RCC_CFGR = (RCC_CFGR & ~(3u << 14)) | ((uint32_t)p->presc << 14);
    ADC_SMPR2(ADC1) = p->smp;                        /* channel 0: PA0 */
    ADC_SMPR2(ADC2) = p->smp;
    ADC_SQR3(ADC1) = 0;
    ADC_SQR3(ADC2) = 0;
    ADC_CR1(ADC1) = p->interleaved ? ADC_DUAL_INTERLEAVED : 0;
    ADC_CR1(ADC2) = 0;
    const uint32_t go = p->period ? ADC_CR2_ADON : ADC_CR2_ADON | ADC_CR2_CONT;
    ADC_CR2(ADC1) = go;
    ADC_CR2(ADC2) = p->interleaved ? go : 0;
    delay_us(2);
    DMA_CPAR(1) = ADC1 + 0x4Cu;
    DMA_CMAR(1) = (uint32_t)to;
    DMA_CNDTR(1) = transfers;
    DMA_CCR(1) = DMA_PL_HIGH | DMA_MINC | DMA_CIRC
               | (p->interleaved ? DMA_PSIZE_32 | DMA_MSIZE_32 : DMA_PSIZE_16 | DMA_MSIZE_16) | irq | DMA_EN;
    if (irq) { NVIC_IPR(11) = 0x40; NVIC_ISER(0) = 1u << 11; }
    if (p->interleaved) ADC_CR2(ADC2) = go | ADC_CR2_EXTTRIG | ADC_CR2_EXT_SW;    /* it follows the first one */
    if (p->period) {
        /* TIM4 channel 4 as PWM: an edge per period starts a conversion. PB9 stays a port pin of the display. */
        const uint32_t psc = (p->period + 65535u) / 65536u, arr = p->period / psc;
        TIM_PSC(TIM4) = psc - 1;
        TIM_ARR(TIM4) = arr - 1;
        TIM_CCR4(TIM4) = arr / 2;
        TIM_CCMR2(TIM4) = 6u << 12;
        TIM_CCER(TIM4) = 1u << 12;
        TIM_CNT(TIM4) = 0;
        TIM_EGR(TIM4) = 1;
        ADC_CR2(ADC1) = go | ADC_CR2_DMA | ADC_CR2_EXTTRIG | ADC_CR2_EXT_TIM4;
        TIM_CR1(TIM4) = 1;
    } else {
        ADC_CR2(ADC1) = go | ADC_CR2_DMA | ADC_CR2_EXTTRIG | ADC_CR2_EXT_SW;
        ADC_CR2(ADC1) |= ADC_CR2_SWSTART;
    }
}

void acq_init(void) {
    RCC_AHBENR |= 1u;                                /* DMA1 */
    RCC_APB2ENR |= (1u << 2) | (1u << 9) | (1u << 10);                  /* GPIOA, ADC1, ADC2 */
    RCC_APB1ENR |= (1u << 0) | (1u << 2);            /* TIM2, TIM4 */
    pin_mode(GPIOA, 0, PIN_ANALOG);
    /* The calibration wants the converter's clock within its 14 MHz: 72 / 6. A capture sets its own. */
    RCC_CFGR = (RCC_CFGR & ~(3u << 14)) | (2u << 14);
    static const uint32_t adc[2] = {ADC1, ADC2};
    for (int i = 0; i < 2; i++) {
        ADC_CR2(adc[i]) = ADC_CR2_ADON;
        delay_us(2);
        ADC_CR2(adc[i]) = ADC_CR2_ADON | ADC_CR2_RSTCAL;
        while (ADC_CR2(adc[i]) & ADC_CR2_RSTCAL) { }
        ADC_CR2(adc[i]) = ADC_CR2_ADON | ADC_CR2_CAL;
        while (ADC_CR2(adc[i]) & ADC_CR2_CAL) { }
    }
    adc_off();
}

/* ---------------------------------------------------------------- the reducer */

/* `n` raw instants from the small ring into the big one. An interleaved pair is never split ( k and `n` are even
   then ), so the order inside it, which is backwards in memory, does not matter.

   At the highest raw rate there are about 40 cycles for an instant, so two instants into one ( k = 2 ) - the case with
   the most results - has a loop of its own, and the others add in 32 bits. */
static __attribute__((noinline, optimize("O3"))) void reduce_two(const uint16_t *p, uint32_t blocks) {
    const uint32_t cap = a.cap;
    uint16_t *out = MEM16;
    uint32_t pos = a.pos;
    a.done += blocks;
    while (blocks) {
        uint32_t run = cap - pos < blocks ? cap - pos : blocks;
        blocks -= run;
        if (a.peak) do {
            const uint32_t x = p[0], y = p[1];
            out[2 * pos] = (uint16_t)((x < y ? x : y) << 4);
            out[2 * pos + 1] = (uint16_t)((x < y ? y : x) << 4);
            p += 2; pos++;
        } while (--run);
        else {
            const uint32_t *w = (const uint32_t *)p;
            do {
                const uint32_t two = *w++;
                out[pos++] = (uint16_t)(((two & 0xFFFFu) + (two >> 16)) << 3);
            } while (--run);
            p = (const uint16_t *)w;
        }
        if (pos == cap) pos = 0;
    }
    a.pos = pos;
}

static __attribute__((noinline, optimize("O3"))) void reduce(const uint32_t *raw, uint32_t n) {
    const uint32_t k = a.plan.k;
    const int peak = a.peak;
    const uint16_t *p = (const uint16_t *)raw;
    if (k == 2) { reduce_two(p, n / 2); return; }    /* `n` is half of the small ring: even */
    /* sum * scale >> shift = 16 * sum / k; up to k = 64 the product stays in 32 bits */
    const uint32_t shift = k <= 64 ? 16 : 20, scale = (16u << shift) / k;
    const uint32_t cap = a.cap;
    uint16_t *out = MEM16;
    uint32_t count = a.count, pos = a.pos, done = a.done;
    uint32_t acc = a.acc, lo = a.lo, hi = a.hi;
    while (n) {
        uint32_t take = k - count;
        if (take > n) take = n;
        count += take;
        n -= take;
        if (peak) do {
            const uint32_t v = *p++;
            if (v < lo) lo = v;
            if (v > hi) hi = v;
        } while (--take);
        else do acc += *p++; while (--take);
        if (count < k) break;
        count = 0;
        if (peak) {
            out[2 * pos] = (uint16_t)(lo << 4);
            out[2 * pos + 1] = (uint16_t)(hi << 4);
            lo = 0xFFFF; hi = 0;
        } else {
            out[pos] = (uint16_t)(shift == 16 ? (acc * scale) >> 16 : (uint32_t)(((uint64_t)acc * scale) >> 20));
            acc = 0;
        }
        if (++pos == cap) pos = 0;
        done++;
    }
    a.count = count; a.pos = pos; a.done = done;
    a.acc = acc; a.lo = lo; a.hi = hi;
}

/* Both halves waiting means the reducer does not keep up: it is let go, or nothing else would ever run. */
void DMA1_Channel1_IRQHandler(void) {
    const uint32_t f = DMA1_ISR;
    DMA1_IFCR = f & 0xFu;
    if (a.raw) { if (f & 2u) a.laps++; return; }
    if ((f & 6u) == 6u) { DMA_CCR(1) &= ~6u; return; }
    const uint32_t words = a.raw_half / 2;
    const uint32_t *raw = a.small;
    if (f & (1u << 2)) reduce(raw, a.raw_half);
    if (f & (1u << 1)) reduce(raw + words, a.raw_half);
}

/* ---------------------------------------------------------------- starting */

static void begin(uint8_t acquire, uint32_t rate_hz, int stream, uint32_t window) {
    adc_off();
    a.acquire = acquire;
    a.plan = make_plan(acquire, rate_hz);
    a.raw = a.plan.k == 1;
    a.peak = !a.raw && acquire == ACQ_PEAK;
    a.written = a.last_unit = a.done = a.laps = a.pos = a.count = a.acc = a.hi = 0;
    a.lo = 0xFFFF;
    a.per = a.peak ? 2 : 1;
    /* soft float once here, whole numbers in the loop */
    a.out_hz = a.plan.raw_hz / (float)a.plan.k;
    a.worth = (uint32_t)(a.out_hz / 50.f);
    if ((float)a.worth * 50.f < a.out_hz) a.worth++;
    a.spin = (uint32_t)(a.out_hz / 500.f);
    a.window = 0;
    if (a.raw) {
        a.ipu = a.plan.interleaved ? 2 : 1;
        const uint32_t words = stream ? MEM_WORDS - 2 * STAGE_WORDS : MEM_WORDS;
        a.units = a.plan.interleaved ? words : words * 2;
        if (window) {                                 /* live, slow and so never interleaved: the copy takes the end */
            a.window = live_length(window, MEM_WORDS * 2u, 1);
            a.units -= a.window;
        }
        a.cap = a.units * a.ipu;
        a.counted = (uint8_t)(stream || window);      /* a live ring goes round however long nobody looks */
        run(&a.plan, mem, a.units, a.counted ? 2u : 0u);              /* transfer complete */
    } else {
        a.counted = 0;
        a.cap = (MEM_WORDS - RAW_WORDS - (stream ? 2 * STAGE_WORDS : 0)) * 2 / a.per;
        if (window) {
            a.window = live_length(window, (MEM_WORDS - RAW_WORDS) * 2u, a.per);
            a.cap -= a.window;
        }
        const uint32_t transfers = a.plan.interleaved ? RAW_WORDS : RAW_WORDS * 2;
        a.raw_instants = transfers * (a.plan.interleaved ? 2 : 1);
        a.raw_half = a.raw_instants / 2;
        a.small = mem + (MEM_WORDS - RAW_WORDS - (stream ? 2 * STAGE_WORDS : 0));       /* below the stages */
        run(&a.plan, a.small, transfers, 6u);                        /* half and whole */
    }
}

static uint32_t look(void) {
    if (!a.raw) return a.written = a.done;
    if (a.counted) {                                 /* laps and place, taken together */
        uint32_t laps, left;
        do { laps = a.laps; left = DMA_CNDTR(1); } while (laps != a.laps);
        uint32_t w = (laps * a.units + (left >= a.units || !left ? 0 : a.units - left)) * a.ipu;
        if ((int32_t)(w - a.written) < 0) w += a.units * a.ipu;       /* the lap is about to be counted */
        return a.written = w;
    }
    uint32_t unit = a.units - DMA_CNDTR(1);
    if (unit >= a.units) unit = 0;
    const uint32_t step = unit >= a.last_unit ? unit - a.last_unit : unit + a.units - a.last_unit;
    a.last_unit = unit;
    return a.written += step * a.ipu;
}

/* ---------------------------------------------------------------- captures */

void acq_start(const acq_horizontal_t *h, const acq_trigger_t *t) {
    uint32_t len = h->length < ACQ_MIN_LENGTH ? ACQ_MIN_LENGTH : h->length > ACQ_MAX_LENGTH ? ACQ_MAX_LENGTH : h->length;
    const plan_t p = make_plan(h->acquire, h->rate_hz);
    /* too long to be waited for: the converters go on and pictures are taken out of their ring. NORMAL and SINGLE show
       triggers only: there is nothing to show before one, and a capture that waits for it cannot miss it */
    const int live = h->live && (t->mode == TRIG_AUTO || t->mode == TRIG_FREE) && (float)len * (float)(1000u / LIVE_FROM_MS) > p.raw_hz / (float)p.k;
    begin(h->acquire, h->rate_hz, 0, live ? len : 0);
    if (live) len = a.window;
    else {
        /* the reducer adds half of the small ring at a time: that much may land behind a capture before it is stopped */
        const uint32_t slack = a.raw ? SLACK : SLACK + a.raw_half / a.plan.k;
        if (len + slack > a.cap) len = a.cap - slack;
    }
    len &= ~1u;                                      /* interleaved: a whole number of transfers */
    s.t = *t;
    s.h = *h;
    s.length = len;
    s.pre = (len * h->pretrigger / 1000u) & ~1u;
    s.scan = s.pre ? s.pre : 1;
    s.state = S_SEARCH;
    s.armed = 0;
    s.forced = 0;
    s.triggered = 0;
    s.started = millis();
    hw.use = a.raw && a.plan.raw_hz > HW_HZ;
    const float cycles = (float)CPU_HZ / a.plan.raw_hz;
    hw.after = (uint32_t)((float)(len - s.pre) * cycles) + 1u;
    hw.before = (uint32_t)((float)(s.pre + 2u) * cycles) + 1u;
    hw.full = (uint32_t)((float)len * cycles) + 1u;
    hw.started = DWT_CYCCNT;
    /* Auto: two windows, at least 40 ms, without a trigger */
    s.deadline = (uint32_t)(2000.f * (float)len / a.out_hz) + 40u;
    if (live) {
        s.state = S_LIVE;
        s.live = (live_t){.length = len, .pre = s.pre, .ring = a.cap, .deadline = s.deadline,
                          .shown_ms = millis() - LIVE_EVERY_MS};
    }
}

void acq_force(void) { s.forced = 1; }

void acq_stop(void) {
    adc_off();
    s.state = S_IDLE;
}

/* ---------------------------------------------------------------- the trigger in hardware */

/* Above HW_HZ the program cannot look at every instant: the analog watchdog of the converter fires at the crossing,
   the DMA counter tells the place, and a timer stops the converters when the part after the trigger is in. */

static void hw_off(void) {
    NVIC_ICER(0) = (1u << 18) | (1u << 28);
    TIM_DIER(TIM2) = 0;
    NVIC_ICPR(0) = (1u << 18) | (1u << 28);
    hw.state = H_OFF;
}

/* The converters that take the input: both when they take it in turns. */
static void watch(uint32_t low, uint32_t high) {
    const uint32_t set = ADC_CR1_AWDEN | ADC_CR1_AWDSGL | ADC_CR1_AWDIE;       /* channel 0 */
    ADC_LTR(ADC1) = low;
    ADC_HTR(ADC1) = high;
    ADC_SR(ADC1) = ~ADC_SR_AWD;
    ADC_CR1(ADC1) = (ADC_CR1(ADC1) & (0xFu << 16)) | set;
    if (a.plan.interleaved) {
        ADC_LTR(ADC2) = low;
        ADC_HTR(ADC2) = high;
        ADC_SR(ADC2) = ~ADC_SR_AWD;
        ADC_CR1(ADC2) = set;
    }
}

/* The stop, `cycles` from now. */
static void stop_after(uint32_t cycles) {
    const uint32_t psc = cycles / 65536u + 1u;
    TIM_CR1(TIM2) = 0;
    TIM_PSC(TIM2) = psc - 1;
    TIM_ARR(TIM2) = cycles / psc + 1u;
    TIM_CNT(TIM2) = 0;
    TIM_EGR(TIM2) = 1;
    TIM_SR(TIM2) = 0;
    TIM_DIER(TIM2) = 1;
    NVIC_IPR(28) = 0;
    NVIC_ISER(0) = 1u << 28;
    TIM_CR1(TIM2) = (1u << 3) | 1u;                  /* one pulse */
}

static void halt(void) {
    ADC_CR2(ADC1) = 0;
    ADC_CR2(ADC2) = 0;
    hw.state = H_DONE;
}

/* The place in the ring the next instant goes to. */
static uint32_t place(void) {
    uint32_t unit = a.units - DMA_CNDTR(1);
    if (unit >= a.units) unit = 0;
    return unit * a.ipu;
}

static void fired(void) {
    hw.at = place();
    s.triggered = 1;
    stop_after(hw.after);
    ADC_CR1(ADC1) &= ~ADC_CR1_AWDIE;
    ADC_CR1(ADC2) &= ~ADC_CR1_AWDIE;
    hw.state = H_AFTER;
}

static uint32_t level_of(int falling) {              /* the watch for the crossing itself */
    const uint32_t level = s.t.level;
    hw.falling = (uint8_t)falling;
    if (falling) watch(level, 4095);                 /* fires below the level */
    else watch(0, level ? level - 1u : 0);           /* fires at the level and above */
    return level;
}

void ADC1_2_IRQHandler(void) {
    const uint32_t f = (ADC_SR(ADC1) | ADC_SR(ADC2)) & ADC_SR_AWD;
    ADC_SR(ADC1) = ~ADC_SR_AWD;
    ADC_SR(ADC2) = ~ADC_SR_AWD;
    if (!f) return;
    if (hw.state == H_ARM) {                          /* far enough on one side: now the level itself */
        hw.state = H_FIRE;
        if (s.t.edge == EDGE_BOTH) {                  /* which side: the newest instant of the ring says */
            const uint32_t i = (place() + a.cap - 1u - a.plan.interleaved) % a.cap;
            (void)level_of(MEM16[i] >= s.t.level);
        } else (void)level_of(s.t.edge == EDGE_FALLING);
    } else if (hw.state == H_FIRE) fired();
}

void TIM2_IRQHandler(void) {
    TIM_SR(TIM2) = 0;
    TIM_DIER(TIM2) = 0;
    if (hw.state == H_AFTER) halt();
}

/* Arms once the part before the trigger is in. */
static void arm(void) {
    const uint32_t level = s.t.level, hyst = s.t.hysteresis ? s.t.hysteresis : 1;
    const uint32_t low = level > hyst ? level - hyst + 1u : 0;                 /* below it: armed for rising */
    const uint32_t high = level + hyst < 4096u ? level + hyst - 1u : 4095u;    /* above it: armed for falling */
    hw.state = H_ARM;
    NVIC_IPR(18) = 0;
    if (s.t.edge == EDGE_RISING) watch(low, 4095);
    else if (s.t.edge == EDGE_FALLING) watch(0, high);
    else watch(low, high);
    NVIC_ISER(0) = 1u << 18;
}

/* The lowest and the highest code at instant i of the ring. */
static inline void level_at(uint32_t i, uint32_t *lo, uint32_t *hi) {
    if (a.raw) {
        *lo = *hi = MEM16[a.plan.interleaved ? i ^ 1u : i];
        return;
    }
    *lo = MEM16[i * a.per] >> 4;
    *hi = MEM16[i * a.per + (a.per - 1)] >> 4;
}

/* s.armed: bit 0 - armed for a rising crossing, bit 1 - for a falling one. Looks from s.scan up to `to`; 1: found,
   s.at is the instant. O3: a loop of its own for each kind of ring, nothing of it asked at every instant. */
static __attribute__((noinline, optimize("O3"))) int search(uint32_t to) {
    const uint32_t level = s.t.level, hyst = s.t.hysteresis ? s.t.hysteresis : 1;
    const uint32_t want = s.t.edge == EDGE_RISING ? 1u : s.t.edge == EDGE_FALLING ? 2u : 3u;
    const uint32_t below = level > hyst ? level - hyst : 0, above = level + hyst;
    uint32_t i = s.scan, at = i % a.cap, armed = s.armed;
    for (; i < to; i++) {
        uint32_t lo, hi;
        level_at(at, &lo, &hi);
        if (++at == a.cap) at = 0;
        if ((armed & 1u) && hi >= level) goto found;
        if ((armed & 2u) && lo < level) goto found;
        if (lo <= below && lo < level) armed |= want & 1u;
        if (hi >= above) armed |= want & 2u;
    }
    s.scan = i;
    s.armed = (uint8_t)armed;
    return 0;
found:
    s.at = i;
    return 1;
}

/* The window [first, first + length) of the ring as an array of values. */
static void hand_over(uint32_t first, acq_frame_t *f) {
    const uint32_t len = s.length * a.per;
    uint16_t *codes = samples_window(MEM16, a.cap * a.per, first % a.cap * a.per, len);
    f->peak = a.peak;
    f->raw = a.raw;
    f->live = 0;
    f->instants = s.length;
    f->values = len;
    f->codes = codes;
    /* the reducer writes sixteenths already; interleaved: `first` and the length are even */
    if (a.raw) samples_sixteenths(codes, len, a.plan.interleaved);
}

/* The last crossing before the place the watchdog was served at: exact to the instant. */
static uint32_t refine(uint32_t end) {
    const uint32_t level = s.t.level;
    for (uint32_t back = 1; back <= BACK; back++) {
        const uint32_t i = (end + a.cap - back) % a.cap, before = (i + a.cap - 1) % a.cap;
        uint32_t v, was, unused;
        level_at(i, &v, &unused);
        level_at(before, &was, &unused);
        if (hw.falling ? v < level && was >= level : v >= level && was < level) return i;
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
   times. */
static int poll_hardware(acq_frame_t *f) {
    if (hw.state == H_OFF) {
        if (DWT_CYCCNT - hw.started < hw.before) return 0;
        s.started = millis();
        if (s.t.mode == TRIG_FREE) hw.state = H_FIRE; else arm();
        return 0;
    }
    if (hw.state == H_ARM || hw.state == H_FIRE) {
        const int give_up = s.forced || s.t.mode == TRIG_FREE || (s.t.mode == TRIG_AUTO && millis() - s.started > s.deadline);
        if (!give_up || DWT_CYCCNT - hw.started < hw.full) return 0;
        NVIC_ICER(0) = 1u << 18;
        if (hw.state == H_ARM || hw.state == H_FIRE) halt();     /* no trigger: the last window there is */
    }
    if (hw.state != H_DONE) return 0;
    return finish(s.triggered ? refine(hw.at) : place() + a.cap - (s.length - s.pre), f);
}

/* A live capture: the triggers are looked for as they come, and the window the rules of live.h give is copied out
   beside the ring. The converters are not touched. */
static int live_poll(acq_frame_t *f) {
    const uint32_t now = look(), ms = millis(), post = s.length - s.pre;
    if (now >= 0x40000000u) {                         /* the count of instants would run out: hours of one capture */
        const acq_horizontal_t h = s.h;
        const acq_trigger_t t = s.t;
        acq_start(&h, &t);
        return 0;
    }
    if (s.t.mode != TRIG_FREE && now > post) {
        const uint32_t upto = now - post + 1u;       /* a trigger before this has its window */
        if ((int32_t)(now - s.scan) > (int32_t)(a.cap - LIVE_SLACK)) { s.scan = now - a.cap / 2u; s.armed = 0; }
        while (s.scan < upto && search(upto)) {      /* all of them: the newest is shown */
            live_hit(&s.live, s.at, ms);
            s.scan = s.at + 1u;
            s.armed = 0;
        }
    }
    if (s.forced) { s.live.forced = 1; s.forced = 0; }
    uint32_t first, n;
    int triggered;
    if (!live_next(&s.live, now, ms, s.t.mode == TRIG_FREE, &first, &n, &triggered)) return 0;

    const uint32_t ring = a.cap * a.per, from = first % a.cap * a.per, values = n * a.per;
    const uint32_t head = ring - from < values ? ring - from : values;
    uint16_t *to = MEM16 + ring;
    samples_copy_up(to, MEM16 + from, head);
    samples_copy_up(to + head, MEM16, values - head);
    if (a.raw) samples_sixteenths(to, values, 0);
    f->codes = to;
    f->values = values;
    f->instants = n;
    f->trigger_index = s.pre;                         /* of a first filling it may lie behind the last value */
    f->triggered = (uint8_t)triggered;
    f->peak = a.peak;
    f->raw = a.raw;
    f->live = 1;
    f->record = (uint16_t)s.length;
    return 1;
}

int acq_poll(acq_frame_t *f) {
    if (s.state == S_IDLE) return 0;
    if (s.state == S_LIVE) return live_poll(f);
    if (hw.use) return poll_hardware(f);
    const uint32_t now = look();
    if (s.state == S_SEARCH) {
        if (now < s.pre + 2) { s.started = millis(); return 0; }
        /* fell behind: what was not looked at is gone, look on from what is still there */
        if (now - s.scan > a.cap - s.pre - SLACK) { s.scan = now - 16; s.armed = 0; }
        if (s.t.mode != TRIG_FREE && search(now)) { s.state = S_TAIL; s.triggered = 1; }
        else if (s.forced || s.t.mode == TRIG_FREE || (s.t.mode == TRIG_AUTO && millis() - s.started > s.deadline)) {
            if (now < s.length) return 0;            /* the window is not full yet */
            s.at = now - s.length + s.pre;
            s.state = S_TAIL;
            s.triggered = 0;
        } else return 0;
        s.at = a.plan.interleaved && a.raw ? s.at & ~1u : s.at;
    }
    const uint32_t end = s.at + (s.length - s.pre);
    /* the last stretch is waited for here: the converters must not run far past it */
    if (now < end && end - now > a.spin) return 0;
    while (look() < end) { }
    halt();
    adc_off();
    s.state = S_IDLE;
    f->trigger_index = s.pre;
    f->triggered = s.triggered;
    hand_over(s.at - s.pre, f);
    return 1;
}

/* A live capture that takes both converters does not end: they are stopped for the moment the other one is read, and
   go on into the same ring. What had not been reduced yet is missing, less than an instant of so slow a capture. */
static uint8_t lent;
int acq_adc2_take(void) {
    if (acq_adc2_free()) return 1;
    if (s.state != S_LIVE) return 0;
    adc_off();
    lent = 1;
    return 1;
}
void acq_adc2_return(void) {
    if (!lent) return;
    lent = 0;
    run(&a.plan, a.small, a.plan.interleaved ? RAW_WORDS : RAW_WORDS * 2, 6u);
}

/* ---------------------------------------------------------------- the stream */

/* The next instant and its place in the ring; of the logic line: its codes and where it stands. */
static struct { uint32_t taken, at, up, down, line; uint8_t eight, logic; } st;

const uint8_t *acq_stream_stage(int stage) { return (const uint8_t *)(mem + (MEM_WORDS - (2u - (uint32_t)stage) * STAGE_WORDS)); }

void acq_stream_start(uint8_t acquire, uint32_t rate_hz, int eight, int logic) {
    s.state = S_IDLE;
    begin(acquire == ACQ_PEAK ? ACQ_SAMPLE : acquire, rate_hz, 1, 0);
    st.taken = st.at = st.line = 0;
    st.eight = (uint8_t)eight;
    st.logic = (uint8_t)logic;
}

void acq_stream_levels(uint32_t up, uint32_t down) { st.up = up; st.down = down; }

/* In a raw stream the laps of the ring are counted; else the ring is looked at more often than it goes round. */
void acq_watch(void) { (void)look(); }

float acq_stream_rate(void) { return a.out_hz; }
uint32_t acq_stream_index(void) { return st.taken; }

/* The ring is read and the piece made ready in one pass; an instant that the converters reached meanwhile is told by
   a second look, and the piece is then lost. */
uint32_t acq_stream_next(int stage, uint32_t max, uint32_t *lost, uint8_t *kind) {
    *lost = 0;
    uint32_t now = look();
    const uint32_t whole = st.logic ? 31u : 1u;     /* a piece and a gap end on a multiple of 32 or of 2 */
    if (now - st.taken > a.cap - a.cap / 8) {       /* overrun: half of the ring is still there to be had */
        const uint32_t to = (now - a.cap / 2) & ~whole;
        *lost = to - st.taken;
        st.at = (st.at + *lost) % a.cap;
        st.taken = to;
    }
    uint32_t n = now - st.taken;
    const uint32_t end = a.cap - st.at;             /* up to the end of the ring */
    if (n > end) n = end;
    *kind = st.logic ? ACQ_BITS : st.eight ? ACQ_BYTES : a.raw ? ACQ_PACKED : ACQ_CODES;
    if (st.logic) max = 2048;                       /* the converters go on while a piece is made */
    else if (*kind == ACQ_CODES && max > ACQ_STAGE_BYTES / 2) max = ACQ_STAGE_BYTES / 2;
    if (n > max) n = max;
    else if (n < (st.logic ? 1024u : 256u) && n < end && n < a.worth) return 0;       /* 20 ms worth */
    n &= ~whole;
    if (!n) return 0;
    const uint16_t *p = MEM16 + st.at;
    uint8_t *q = (uint8_t *)(uintptr_t)acq_stream_stage(stage);
    const int swapped = a.raw && a.plan.interleaved;
    uint32_t line = st.line;
    if (*kind == ACQ_BITS) samples_bits(q, p, n, a.raw ? 0 : 4, swapped ? 16 : 0, st.up, st.down, &line);
    else if (*kind == ACQ_PACKED) samples_pack12(q, p, n, swapped ? 16 : 0);
    else if (*kind == ACQ_BYTES) samples_bytes(q, p, n, a.raw ? 4 : 8, swapped ? 16 : 0);
    else samples_copy_up((uint16_t *)q, p, n);
    now = look();
    if (now - st.taken > a.cap - 2) {
        *lost += n;
        st.taken += n;
        st.at = (st.at + n) % a.cap;
        return 0;
    }
    st.line = line;
    st.taken += n;
    st.at += n;
    if (st.at >= a.cap) st.at -= a.cap;
    return n;
}
