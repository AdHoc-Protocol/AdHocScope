/* Five converters over the inputs that are on, and sixteen digital inputs beside them.

   Which converter converts which pin is the plan's business ( inputs.c ): each runs one sequence. At the top rates
   they run free from the same clock, started a part of a period apart by the compare channels of TIM1, so their phases
   never move. Below that TIM6 asks each instant. Each converter fills its own ring by DMA; TIM8 reads PB0 .. PB15 into
   a ring of its own. The trigger is a comparator where the input has one, else the converter's watchdog ( the crossing
   is then looked for in the samples ), or an edge of a digital input. TIM5 times it with one core clock and stops the
   capture. */
#include <string.h>
#include "chip.h"
#include "clock.h"
#include "acq_core.h"

#define run  acq_run
#define plan acq_run.plan
#define CMP_NS    20u                   /* the comparator and the capture input after the signal */

static const uint32_t adc_base[CONVERTERS] = {ADC1, ADC2, ADC3, ADC4, ADC5};
static const uint8_t adc_request[CONVERTERS] = {DMAREQ_ADC1, DMAREQ_ADC2, DMAREQ_ADC3, DMAREQ_ADC4, DMAREQ_ADC5};
static const uint8_t adc_irq[CONVERTERS] = {IRQ_ADC1_2, IRQ_ADC1_2, IRQ_ADC3, IRQ_ADC4, IRQ_ADC5};
/* the comparator's reference: the DAC and its channel, and the choice of the inverting input */
static const struct { uint32_t dac; uint8_t channel, inm; } reference[8] = {
    [1] = {DAC3, 1, 4}, [2] = {DAC3, 2, 4}, [3] = {DAC3, 1, 4}, [4] = {DAC3, 2, 4},
    [5] = {DAC1, 2, 5}, [6] = {DAC2, 1, 5}, [7] = {DAC2, 1, 5},
};
static uint32_t profile = CLOCK_RATED;
static uint32_t vdda_mv = 3300;

enum { IDLE, RUNNING, DONE };
static volatile uint8_t state;
/* A slow capture does not stop for its trigger: the rings turn on, and every 50 ms a picture is built of the newest
   samples. */
static uint8_t live;
static acq_live_t shown;
static uint64_t look_at;                /* core clocks: the next picture, not before */
static volatile uint8_t forced;
static volatile uint32_t epoch;         /* turns of TIM5: a trigger may be waited for longer than one */

static acq_trigger_t trig;
static uint32_t auto_ticks;
/* the watchdog of the converter that triggers: 0 - a comparator or a digital input does */
static uint32_t watch_adc, watch_stage, watch_first, watch_second;
/* the event of TIM1 that starts each block of a free run */
static uint8_t event_of[CONVERTERS];

/* The stream. */
static uint32_t s_bits, s_about, s_rest;
static uint64_t s_last, s_sent;
static logic_enc_t records;              /* of the digital stream */

static inline uint32_t adc_div(void) { return clock_profiles[profile].adc_div; }
static inline uint32_t now(void) { return TIM_CNT(TIM5); }

/* ---------------------------------------------------------------- the converters */

static void adc_stop(uint32_t a) {
    if (ADC_CR(a) & ADC_CR_ADSTART) {
        ADC_CR(a) |= ADC_CR_ADSTP;
        while (ADC_CR(a) & ADC_CR_ADSTP) { }
    }
}

static void adc_disable(uint32_t a) {
    adc_stop(a);
    if (ADC_CR(a) & ADC_CR_ADEN) {
        ADC_CR(a) |= ADC_CR_ADDIS;
        while (ADC_CR(a) & ADC_CR_ADEN) { }
    }
}

static void adc_enable(uint32_t a) {
    ADC_CR(a) = ADC_CR_ADVREGEN | ADC_CR_ADCAL;
    while (ADC_CR(a) & ADC_CR_ADCAL) { }
    delay_us(1);
    ADC_ISR(a) = 1u;
    ADC_CR(a) = ADC_CR_ADVREGEN | ADC_CR_ADEN;
    while (!(ADC_ISR(a) & 1u)) { }
}

/* A regular sequence of n channels, each with its sampling time. */
static void adc_configure(uint32_t a, const uint8_t *channel, const uint8_t *smp, uint32_t n, uint32_t cfgr, uint32_t cfgr2) {
    uint32_t smpr[2] = {0, 0}, sqr[4] = {n - 1u, 0, 0, 0};
    for (uint32_t i = 0; i < n; i++) {
        const uint32_t c = channel[i], place = i + 1u;          /* SQ1 lies above L in SQR1 */
        smpr[c / 10u] |= (uint32_t)smp[i] << (3u * (c % 10u));
        sqr[place / 5u] |= c << (6u * (place % 5u));
    }
    ADC_SMPR1(a) = smpr[0];
    ADC_SMPR2(a) = smpr[1];
    ADC_SQR1(a) = sqr[0];
    ADC_SQR2(a) = sqr[1];
    ADC_SQR3(a) = sqr[2];
    ADC_SQR4(a) = sqr[3];
    ADC_TR1(a) = 0x0FFF0000u;                                   /* the watchdog sees nothing outside */
    ADC_CFGR2(a) = cfgr2;
    ADC_CFGR(a) = cfgr;
    ADC_ISR(a) = 0x3FFu;
}

/* VDDA from the internal reference, read by ADC1. */
static void measure_supply(void) {
    static const uint8_t channel = 18, smp = 7;
    ADC12_CCR |= ADC_CCR_VREFEN;
    delay_us(20);
    adc_configure(ADC1, &channel, &smp, 1, ADC_CFGR_OVRMOD, 0);
    uint32_t sum = 0;
    for (int i = -1; i < 16; i++) {                         /* errata 2.7.9: the first after a calibration is not counted */
        ADC_CR(ADC1) |= ADC_CR_ADSTART;
        while (!(ADC_ISR(ADC1) & 4u)) { }
        const uint32_t v = ADC_DR(ADC1);
        if (i >= 0) sum += v;
    }
    ADC12_CCR &= ~ADC_CCR_VREFEN;
    if (sum) vdda_mv = (uint32_t)(3000u * 16u * (uint32_t)VREFINT_CAL / sum);
}

uint32_t acq_vdda_mv(void) { return vdda_mv; }
uint32_t acq_profile(void) { return profile; }

/* ---------------------------------------------------------------- voltages for the comparators */

static void dac_set_mode(void) {
    const uint32_t hfsel = core_hz > 160000000u ? 2u << 14 : core_hz > 80000000u ? 1u << 14 : 0;
    DAC_CR(DAC1) &= ~(1u << 16);
    DAC_CR(DAC2) &= ~1u;
    DAC_CR(DAC3) &= ~(1u | 1u << 16);
    DAC_MCR(DAC1) = hfsel | 3u << 16;                       /* inside the chip only */
    DAC_MCR(DAC2) = hfsel | 3u;
    DAC_MCR(DAC3) = hfsel | 3u | 3u << 16;
    DAC_CR(DAC1) |= 1u << 16;
    DAC_CR(DAC2) |= 1u;
    DAC_CR(DAC3) |= 1u | 1u << 16;
    delay_us(10);
}

void acq_clock(uint32_t new_profile) {
    for (uint32_t i = 0; i < CONVERTERS; i++) adc_disable(adc_base[i]);
    profile = new_profile < CLOCK_PROFILES ? new_profile : CLOCK_RATED;
    clock_set(profile);
    const uint32_t mode = adc_div() == 4 ? 3u : 2u;         /* the converters from the core clock: no jitter of a trigger */
    ADC12_CCR = ADC_CCR_CKMODE(mode);
    ADC345_CCR = ADC_CCR_CKMODE(mode);
    for (uint32_t i = 0; i < CONVERTERS; i++) adc_enable(adc_base[i]);
    measure_supply();
    dac_set_mode();
}

void acq_init(void) {
    RCC_AHB1ENR |= 1u << 0 | 1u << 1 | 1u << 2;             /* DMA1, DMA2, DMAMUX */
    RCC_AHB2ENR |= 1u << 0 | 1u << 1 | 1u << 2 | 1u << 13 | 1u << 14 | 1u << 16 | 1u << 17 | 1u << 18;
    RCC_APB1ENR1 |= 1u << 3 | 1u << 4;                      /* TIM5, TIM6 */
    RCC_APB2ENR |= 1u << 0 | 1u << 11 | 1u << 13;           /* SYSCFG ( comparators, amplifiers ), TIM1, TIM8 */
    (void)RCC_APB2ENR;
    PWR_CR3 |= 1u << 14;                                    /* no pull-downs of USB-C on PB4, PB6 */
    for (uint32_t i = 0; i < CONVERTERS; i++) {
        ADC_CR(adc_base[i]) = 0;                            /* out of deep power down */
        ADC_CR(adc_base[i]) = ADC_CR_ADVREGEN;
    }
    delay_us(30);
    nvic_priority(IRQ_TIM5, 0x10);
    for (uint32_t i = 0; i < CONVERTERS; i++) {
        nvic_priority(IRQ_DMA1_CH1 + i, 0x20);
        nvic_priority(adc_irq[i], 0x10);
        nvic_enable(adc_irq[i]);
    }
    for (int n = IRQ_EXTI0; n < IRQ_EXTI0 + 5; n++) { nvic_priority(n, 0x10); nvic_enable(n); }
    nvic_priority(IRQ_EXTI9_5, 0x10);
    nvic_enable(IRQ_EXTI9_5);
    nvic_priority(IRQ_EXTI15_10, 0x10);
    nvic_enable(IRQ_EXTI15_10);
    nvic_enable(IRQ_TIM5);
    acq_clock(CLOCK_RATED);
}

/* ---------------------------------------------------------------- the analog side of a setup */

/* The amplifiers of the inputs with a gain, their outputs inside the chip: no pin is driven. Amplifier 4 is the
   generator's. */
static void amplifiers(void) {
    for (uint32_t n = 1; n <= 6; n++) {
        if (n == 4) continue;
        uint32_t csr = 0;
        for (uint32_t i = 0; i < INPUTS; i++)
            if (plan.layout.amp[i] == n)
                csr = OPAMP_EN | (uint32_t)amp_sel(n, i) << 2 | OPAMP_VM_PGA | OPAMP_INTERNAL | OPAMP_FAST |
                      OPAMP_GAIN(run.gain[i] - 1u);
        OPAMP_CSR(n) = csr;
    }
}

/* PB0 .. PB15: read as digital where asked, else analog. An enabled analog input stays analog. The mode does not
   touch what OPAMP4 drives on PB12: the generator is read back as B12 or as D12. */
static void pins(uint32_t digital) {
    static const uint8_t pb_input[16] = {IN_B0, IN_B1, IN_B2, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
                                         IN_B11, IN_B12, IN_B13, IN_B14, IN_B15};
    GPIO_PUPDR(GPIOB) = 0;                              /* PB4 comes out of reset with the pull-up of JTAG */
    for (uint32_t pin = 0; pin < 16; pin++) {

        const int analog_on = pb_input[pin] != 0xFF && plan.layout.ways[pb_input[pin]];
        pin_mode(GPIOB, (int)pin, digital & 1u << pin && !analog_on ? PIN_INPUT : PIN_ANALOG);
    }
}

/* The comparator of the source: its reference, hysteresis. */
static void comparator_setup(uint32_t comp, uint32_t sel, uint32_t gain) {
    const uint32_t hyst_mv = trig.hysteresis / gain * vdda_mv / 4095u;
    uint32_t hyst = (hyst_mv + 5u) / 10u;
    if (hyst > 7u) hyst = 7u;
    /* A rising edge is taken at the level; a falling one about a third of the hysteresis under it ( measured: 0, 20,
       40 and 70 mV of hysteresis ), so the reference is that much higher: 4 codes a step of 10 mV. */
    uint32_t level = trig.level / gain + (trig.falling ? 4u * hyst : 0);
    if (level > 4095u) level = 4095u;
    const uint32_t dac = reference[comp].dac;
    if (reference[comp].channel == 1) DAC_DHR1(dac) = level;
    else DAC_DHR2(dac) = level;
    COMP_CSR(comp) = 1u | (uint32_t)reference[comp].inm << 4 | sel << 8 | hyst << 16;
}

/* The thresholds of the watchdog: first the signal must be on the far side of the level, then it must cross it. With
   averaging the watchdog looks at the upper bits of the value. */
static void watch_levels(void) {
    const uint32_t scale = plan.scale;
    const uint32_t level = trig.level, hyst = trig.hysteresis ? trig.hysteresis : 1u;
    const uint32_t far = trig.falling ? (level + hyst > 4094u ? 4094u : level + hyst)
                                      : (level > hyst ? level - hyst : 1u);
    const uint32_t a = scale > 1 ? far * scale >> 4 : far, b = scale > 1 ? level * scale >> 4 : level;
    watch_first = trig.falling ? a << 16 : 0x0FFF0000u | a;
    watch_second = trig.falling ? 0x0FFF0000u | b : b << 16;
}

/* ---------------------------------------------------------------- TIM5: the time, the trigger, the stop */

/* The time with its turns: the count and the turns are read so that they belong together. */
static uint64_t now64(void) {
    for (;;) {
        const uint32_t turns = epoch, count = TIM_CNT(TIM5), pending = TIM_SR(TIM5) & 1u;
        if (turns != epoch) continue;
        if (!pending) return (uint64_t)turns << 32 | count;
        return (uint64_t)(turns + 1u) << 32 | TIM_CNT(TIM5);
    }
}

/* A count taken in the last turn, with its turns. */
static uint64_t past(uint32_t at) {
    const uint64_t n = now64();
    const uint64_t t = (n & ~(uint64_t)0xFFFFFFFFu) | at;
    return at > (uint32_t)n ? t - (1ull << 32) : t;
}

static void compare_at(uint32_t channel, uint32_t at) {
    volatile uint32_t *ccr = &TIM_CCR1(TIM5) + (channel - 1u);
    *ccr = at;
    TIM_SR(TIM5) = ~(1u << channel);
    TIM_DIER(TIM5) |= 1u << channel;
    if ((int32_t)(now() - at) >= 0) TIM_EGR(TIM5) = 1u << channel;  /* the moment is gone already */
}

static uint32_t ticks_of(uint64_t core_clocks) { return (uint32_t)(core_clocks / run.tick); }

/* The longest way from a sample to the next of any ring. */
static uint32_t longest_period(void) {
    uint32_t most = plan.logic ? plan.logic_step : 0;
    for (uint32_t b = 0; b < plan.layout.blocks; b++) if (plan.period[b] > most) most = plan.period[b];
    return most;
}

/* Nothing more triggers. */
static void triggers_off(void) {
    TIM_DIER(TIM5) &= ~(1u << 1 | 1u << 4);
    EXTI_IMR1 &= ~0xFFFFu;
    if (watch_adc) ADC_IER(watch_adc) = 0;
}

/* The end of the capture: the rings stop, the converters stop. */
static void finish(void) {
    for (uint32_t b = 0; b < plan.layout.blocks; b++) {
        const uint32_t n = plan.layout.adc[b] + 1u;
        DMA_CCR(DMA1, n) &= ~DMA_EN;
        run.stop_left[b] = DMA_CNDTR(DMA1, n);
    }
    if (plan.logic) { DMA_CCR(DMA2, 1) &= ~DMA_EN; run.logic_left = DMA_CNDTR(DMA2, 1); }
    run.t_stop = now64();
    TIM_CR1(TIM6) = 0;
    TIM_CR1(TIM8) = 0;
    for (uint32_t b = 0; b < plan.layout.blocks; b++) {
        const uint32_t a = adc_base[plan.layout.adc[b]];
        if (ADC_CR(a) & ADC_CR_ADSTART) ADC_CR(a) |= ADC_CR_ADSTP;
    }
    TIM_DIER(TIM5) = 0;
    state = DONE;
}

/* No trigger is wanted any more: the stop comes when the rings hold what follows a trigger at `at`, and a few
   samples more so that every ring has passed them. */
static void stop_after(uint32_t at) {
    triggers_off();
    const uint64_t post = (uint64_t)(plan.length - run.pre) * plan.step + 3u * longest_period() +
                          (plan.peak ? 4u * plan.step : 0);
    compare_at(3, at + ticks_of(post) + 2u);
}

static void on_trigger(uint32_t at) {
    run.t_trigger = past(at);
    run.triggered = 1;
    stop_after(at);
}

/* Armed: the samples before the trigger are in. */
static void arm(void) {
    TIM_DIER(TIM5) &= ~(1u << 2);
    if (trig.digital) {
        EXTI_PR1 = 1u << trig.logic_bit;
        EXTI_IMR1 |= 1u << trig.logic_bit;
    } else if (watch_adc) {
        watch_stage = 0;
        ADC_TR1(watch_adc) = watch_first;
        ADC_ISR(watch_adc) = ADC_ISR_AWD1;
        ADC_IER(watch_adc) = ADC_ISR_AWD1;
    } else {
        TIM_SR(TIM5) = ~(1u << 1 | 1u << 9);
        TIM_DIER(TIM5) |= 1u << 1;
    }
    if (trig.mode == TRIG_AUTO) compare_at(4, now() + auto_ticks);
    if (forced) stop_after(now());
}

void TIM5_IRQHandler(void) {
    const uint32_t sr = TIM_SR(TIM5) & TIM_DIER(TIM5);
    TIM_SR(TIM5) = ~sr;
    if (sr & 1u) epoch++;
    if (sr & 1u << 3) { finish(); return; }
    if (sr & 1u << 2) arm();
    if (sr & 1u << 1 && !run.triggered) on_trigger(TIM_CCR1(TIM5));
    if (sr & 1u << 4 && !run.triggered) {                       /* Auto: shown without a trigger */
        triggers_off();
        compare_at(3, now() + 1u);
    }
}

static void converter_watchdog(void) {
    if (!watch_adc || !(ADC_ISR(watch_adc) & ADC_IER(watch_adc) & ADC_ISR_AWD1)) return;
    if (!watch_stage) {
        watch_stage = 1;
        ADC_TR1(watch_adc) = watch_second;
        ADC_ISR(watch_adc) = ADC_ISR_AWD1;
        return;
    }
    const uint32_t at = now();
    ADC_IER(watch_adc) = 0;
    if (state == RUNNING && !run.triggered) on_trigger(at);
}
void ADC1_2_IRQHandler(void) { converter_watchdog(); }
void ADC3_IRQHandler(void) { converter_watchdog(); }
void ADC4_IRQHandler(void) { converter_watchdog(); }
void ADC5_IRQHandler(void) { converter_watchdog(); }

static void logic_edge(void) {
    const uint32_t at = now();
    EXTI_IMR1 &= ~0xFFFFu;
    EXTI_PR1 = 0xFFFFu;
    if (state == RUNNING && !run.triggered) on_trigger(at);
}
void EXTI0_IRQHandler(void) { logic_edge(); }
void EXTI1_IRQHandler(void) { logic_edge(); }
void EXTI2_IRQHandler(void) { logic_edge(); }
void EXTI3_IRQHandler(void) { logic_edge(); }
void EXTI4_IRQHandler(void) { logic_edge(); }
void EXTI9_5_IRQHandler(void) { logic_edge(); }
void EXTI15_10_IRQHandler(void) { logic_edge(); }

/* ---------------------------------------------------------------- Peak: the raw rings are looked through */

static uint32_t raw_head(void) {
    uint32_t h = RAW_RING - DMA_CNDTR(DMA1, plan.layout.adc[0] + 1u);
    if (plan.layout.blocks == 2) {                          /* the slower of the two */
        const uint32_t h2 = RAW_RING - DMA_CNDTR(DMA1, plan.layout.adc[1] + 1u);
        if (((h - run.raw_done) & (RAW_RING - 1u)) > ((h2 - run.raw_done) & (RAW_RING - 1u))) h = h2;
    }
    return h & (RAW_RING - 1u);
}

static void raw_half(uint32_t channel) {
    DMA_IFCR(DMA1) = 0xFu << (4u * (channel - 1u));
    if (state == RUNNING && plan.peak) acq_core_reduce(raw_head());
}
void DMA1_CH1_IRQHandler(void) { raw_half(1); }
void DMA1_CH2_IRQHandler(void) { raw_half(2); }
void DMA1_CH3_IRQHandler(void) { raw_half(3); }
void DMA1_CH4_IRQHandler(void) { raw_half(4); }
void DMA1_CH5_IRQHandler(void) { raw_half(5); }

/* ---------------------------------------------------------------- starting */

static void dma_ring(uint32_t dma, uint32_t ch, uint32_t mux, uint32_t request, volatile void *from, void *to,
                     uint32_t count, uint32_t flags) {
    DMA_CCR(dma, ch) = 0;
    DMAMUX_CCR(mux) = request;
    DMA_CPAR(dma, ch) = (uint32_t)from;
    DMA_CMAR(dma, ch) = (uint32_t)to;
    DMA_CNDTR(dma, ch) = count;
    DMA_CCR(dma, ch) = flags | DMA_PSIZE_16 | DMA_MSIZE_16 | DMA_CIRC | DMA_MINC | DMA_PL_TOP | DMA_EN;
}

/* Free running: a TIM1 event for each start phase. ADC3 .. ADC5 take CC3, TRGO ( OC4 ) and TRGO2 ( OC5 ) only,
   ADC1 and ADC2 also CC1 and CC2. */
static void events(void) {
    static const uint8_t wide[3] = {EXT_TIM1_CC3, EXT_TIM1_TRGO, EXT_TIM1_TRGO2};
    uint32_t phase[CONVERTERS], used = 0, wide_taken = 0, narrow_taken = 0;
    uint8_t event[CONVERTERS];
    for (int high = 1; high >= 0; high--)                   /* ADC3 .. ADC5 first: they have the fewest */
        for (uint32_t b = 0; b < plan.layout.blocks; b++) {
            if ((plan.layout.adc[b] >= 2) != high) continue;
            uint32_t k = 0;
            while (k < used && phase[k] != plan.phase[b]) k++;
            if (k == used) {
                if (!high && narrow_taken < 2u) event[k] = narrow_taken++ ? EXT_TIM1_CC2 : EXT_TIM1_CC1;
                else event[k] = wide[wide_taken++ % 3u];
                phase[used++] = plan.phase[b];
            }
            event_of[b] = event[k];
        }
}

/* Rings, converters and their timers as the plan says, not started yet. */
static void prepare(void) {
    state = IDLE;
    amplifiers();
    pins(plan.logic | (trig.digital ? 1u << trig.logic_bit : 0));
    if (plan.logic) {
        /* first: a request left from the last run would be served as soon as the channel is on - one sample too many */
        TIM_DIER(TIM8) = 0;
        dma_ring(DMA2, 1, 8, DMAREQ_TIM8_UP, &GPIO_IDR(GPIOB), MEMORY + plan.logic_base, plan.logic_ring, 0);
        const uint32_t psc = (plan.logic_step - 1u) / 65536u;
        TIM_CR1(TIM8) = 0;
        TIM_PSC(TIM8) = psc;
        TIM_ARR(TIM8) = plan.logic_step / (psc + 1u) - 1u;
        TIM_EGR(TIM8) = 1u;
        TIM_SR(TIM8) = 0;
        TIM_DIER(TIM8) = 1u << 8;                           /* a DMA request at each period */
    }
    watch_adc = 0;
    if (!plan.layout.blocks) return;
    if (plan.peak) acq_core_peak_start();
    else if (plan.continuous) events();
    /* The sampling timer is loaded before a converter listens to it: loading is an update, and an update sent after
       ADSTART - also one seen through the change of TRGO - starts a conversion one step early, which puts every sample
       of the capture one place late. go() only lets it count. */
    if (!plan.continuous) {
        const uint32_t psc = (plan.step - 1u) / 65536u;
        TIM_CR1(TIM6) = 0;
        TIM_PSC(TIM6) = psc;
        TIM_ARR(TIM6) = plan.step / (psc + 1u) - 1u;
        TIM_CR2(TIM6) = 2u << 4;                            /* TRGO at the end of each period */
        TIM_EGR(TIM6) = 1u;
    }
    const uint32_t cfgr2 = plan.oversample ? 1u | (uint32_t)(plan.oversample - 1u) << 2 |
                           (uint32_t)(plan.oversample > 4 ? plan.oversample - 4u : 0) << 5 : 0;
    for (uint32_t b = 0; b < plan.layout.blocks; b++) {
        const uint32_t adc = plan.layout.adc[b], a = adc_base[adc], len = plan.layout.len[b];
        const uint32_t ext = plan.peak ? EXT_TIM1_CC3 : plan.continuous ? event_of[b] : EXT_TIM6_TRGO;
        uint32_t cfgr = ADC_CFGR_DMAEN | ADC_CFGR_DMACFG | ADC_CFGR_OVRMOD | ADC_CFGR_RISING | ADC_CFGR_EXTSEL(ext);
        if (plan.continuous) cfgr |= ADC_CFGR_CONT;
        if (run.soft && !watch_adc)                         /* the first converter of the source watches it */
            for (uint32_t s = 0; s < len; s++)
                if (plan.layout.seq[b][s] == run.source) {
                    cfgr |= ADC_CFGR_AWD1EN | ADC_CFGR_AWD1SGL | ADC_CFGR_AWD1CH(plan.layout.ch[b][s]);
                    watch_adc = a;
                }
        adc_configure(a, plan.layout.ch[b], plan.layout.smp[b], len, cfgr, cfgr2);
        const uint32_t ways = plan.layout.ways[plan.layout.seq[b][0]];
        if (plan.continuous && ways > 1 && !(ways & 1u) && !plan.layout.smp[b][0]) ADC_SMPR1(a) |= ADC_SMPPLUS;
        if (plan.peak) dma_ring(DMA1, adc + 1u, adc, adc_request[adc], &ADC_DR(a), run.raw[b], RAW_RING,
                                b == 0 ? DMA_HTIE | DMA_TCIE : 0);
        else dma_ring(DMA1, adc + 1u, adc, adc_request[adc], &ADC_DR(a), MEMORY + plan.base[b], plan.ring[b], 0);
        ADC_CR(a) |= ADC_CR_ADSTART;                        /* waits for its event */
    }
    if (plan.peak) { DMA_IFCR(DMA1) = 0x0FFFFFFFu; nvic_enable(IRQ_DMA1_CH1 + plan.layout.adc[0]); }
}

/* The filter of TIM5's capture input: core clocks an edge must hold with IC1F = 0, 1 ... 15. */
static const uint16_t filter_clocks[16] = { 0, 2, 4, 8, 12, 16, 24, 32, 48, 64, 80, 96, 128, 160, 192, 256 };

/* The comparator flips on spikes no hysteresis stops - tens of nanoseconds on the signal, up to two hundred from the
   converters sampling the same pin - and a slow fall gives a rising edge too. An edge counts once it has held for one
   step between samples ( a shorter pulse is not in them either ), 1.5 us at most. */
static uint32_t filter_of(uint32_t clocks) {
    uint32_t f = 15;
    while (filter_clocks[f] > clocks) f--;
    return f;
}

/* The timers go. t_start - the event of block 0 on TIM5's time, t_logic - logic sample 0, core clocks. */
static void go(uint32_t comp) {
    /* from the event to the start of the sampling: the latency of the trigger, 2.125 or 2.25 cycles with it */
    const uint32_t latency = adc_div() == 4 ? 9u : 5u;
    /* with peaks every conversion is looked at, so the step of the converters is the measure */
    const uint32_t filter = comp ? filter_of(plan.peak ? acq_conversion(&plan, 0, 0) : plan.step) : 0;
    /* a comparator tells TIM5 of the signal this much later */
    run.lag = latency + (comp ? CMP_NS * (core_hz / 1000000u) / 1000u + filter_clocks[filter] : 0);

    TIM_CR1(TIM5) = 0;
    TIM_DIER(TIM5) = 0;
    TIM_PSC(TIM5) = run.tick - 1u;
    TIM_ARR(TIM5) = 0xFFFFFFFFu;
    TIM_CR1(TIM5) = 1u << 2;                                /* URS: loading the prescaler is not a turn of the count */
    TIM_EGR(TIM5) = 1u;
    TIM_SR(TIM5) = 0;
    epoch = 0;
    TIM_DIER(TIM5) = 1u;                                    /* every turn of the count is noted */
    TIM_CCER(TIM5) = 0;
    if (comp) {
        TIM_TISEL(TIM5) = comp + 3u;                        /* TI1: COMP1 .. COMP7 */
        TIM_CCMR1(TIM5) = 1u | filter << 4;                 /* channel 1 captures TI1 */
        TIM_CCER(TIM5) = 1u | (trig.falling ? 2u : 0);
    }
    TIM_CR1(TIM5) = 1u << 2 | 1u;

    irq_off();
    if (plan.logic) {
        TIM_CR1(TIM8) = 1u;
        const uint64_t at = now64();
        const uint32_t start = TIM_CNT(TIM8), psc = (plan.logic_step - 1u) / 65536u;
        run.t_logic = at * run.tick - (uint64_t)start * (psc + 1u) + plan.logic_step;
        run.t_start = run.t_logic;
    }
    if (plan.layout.blocks && plan.continuous) {
        const uint32_t base = 32u;
        TIM_CR1(TIM1) = 0;
        TIM_PSC(TIM1) = 0;
        TIM_ARR(TIM1) = 0xFFFFu;
        TIM_CNT(TIM1) = 0;
        TIM_CCMR1(TIM1) = 7u << 4 | 7u << 12;               /* PWM mode 2: the output rises at its compare */
        TIM_CCMR2(TIM1) = 7u << 4 | 7u << 12;
        TIM_CCMR3(TIM1) = 7u << 4;
        TIM_CCR1(TIM1) = TIM_CCR2(TIM1) = TIM_CCR3(TIM1) = TIM_CCR4(TIM1) = TIM_CCR5(TIM1) = base;
        for (uint32_t b = 0; b < plan.layout.blocks && !plan.peak; b++) {
            const uint32_t at = base + plan.phase[b];
            switch (event_of[b]) {
                case EXT_TIM1_CC1: TIM_CCR1(TIM1) = at; break;
                case EXT_TIM1_CC2: TIM_CCR2(TIM1) = at; break;
                case EXT_TIM1_CC3: TIM_CCR3(TIM1) = at; break;
                case EXT_TIM1_TRGO: TIM_CCR4(TIM1) = at; break;
                default: TIM_CCR5(TIM1) = at; break;
            }
        }
        TIM_CCER(TIM1) = 1u | 1u << 4 | 1u << 8 | 1u << 12 | 1u << 16;
        TIM_CR2(TIM1) = 7u << 4 | 8u << 20;                 /* TRGO: OC4, TRGO2: OC5 */
        TIM_BDTR(TIM1) = 1u << 15;                          /* outputs on inside; no pin is given to them */
        TIM_CR1(TIM1) = 1u | 1u << 3;                       /* one pulse */
        const uint64_t at = now64();
        const uint32_t start = TIM_CNT(TIM1);
        run.t_start = at * run.tick - start + base;
    } else if (plan.layout.blocks) {
        const uint32_t psc = (plan.step - 1u) / 65536u;
        TIM_CR1(TIM6) = 1u;                                 /* loaded in prepare() */
        const uint64_t at = now64();
        const uint32_t start = TIM_CNT(TIM6);
        run.t_start = at * run.tick - (uint64_t)start * (psc + 1u) + plan.step;
    }
    irq_on();
}

static uint32_t tick_for(uint32_t step) {
    uint32_t t = step / 4096u + 1u;
    return t > 65536u ? 65536u : t;
}

/* A slow capture is shown while it goes on: the rings hold what the pictures are made of and, behind that, what may
   pass between two looks, for the trigger to be looked through. Returns the samples of the record the pictures are of;
   0 - the capture stops for its trigger, as planned. */
static uint32_t plan_live(const acq_setup_t *s) {
    const uint32_t asked = plan.length;
    /* the record as asked, with 125 ms behind it for the trigger to be looked through; where the memory of several
       inputs does not hold that: a shorter record, down to half and not below 3000 samples ( a picture of it still
       holds a screen of 2000 and more ), and at last nothing behind it - a shorter record that shows at once beats a
       longer one waited for */
    for (uint64_t between = core_hz / 8u;; between = 0) {
        uint32_t show = asked;
        for (int i = 0; i < 4; i++) {
            const uint64_t held = (uint64_t)show * 3u / 20u * plan.step;
            acq_setup_t wide = *s;
            wide.length = show + (between > held ? (uint32_t)((between - held) / plan.step) + 1u : 0u);
            acq_plan(&wide, &plan);
            const uint32_t needs = acq_core_live_needs(show);
            if (!needs) break;
            const uint32_t fits = plan.length >= wide.length || plan.length >= show;
            if (needs <= CAPTURE_SAMPLES && fits) return show < plan.length ? show : plan.length;
            show = (uint32_t)((uint64_t)show * (CAPTURE_SAMPLES - 1024u) / needs);
            if (show < 3000u || show < asked / 2u) break;
        }
        if (!between) break;
    }
    acq_plan(s, &plan);
    return 0;
}

void acq_start(const acq_setup_t *s, const acq_trigger_t *t) {
    acq_stop();
    trig = *t;
    acq_plan(s, &plan);
    memcpy(run.gain, s->gain, sizeof run.gain);
    if (!plan.layout.blocks) trig.digital = 1;
    const uint32_t whole = plan.length;                  /* the record that is told, before plan_live widens the plan */
    run.show = 0;
    if (trig.mode != TRIG_SINGLE && s->pretrigger < 800u && (!trig.digital || plan.logic >> trig.logic_bit & 1u))
        run.show = plan_live(s);
    live = run.show != 0;
    const uint32_t record = live ? run.show : plan.length;
    /* the trigger is a part of the record told: a shortened one ends sooner, the trigger stays on the screen */
    run.pre = (uint32_t)((uint64_t)whole * s->pretrigger / 1000u);
    if (run.pre > record - 1u) run.pre = record - 1u;
    run.tick = tick_for(plan.step);
    run.triggered = run.soft = forced = 0;

    uint32_t comp = 0;
    for (uint32_t n = 1; n <= 7; n++) COMP_CSR(n) = 0;
    if (live) {                                             /* the trigger is looked for in the samples */
        uint32_t i = trig.source < INPUTS ? trig.source : 0;
        if (plan.layout.blocks && !plan.layout.ways[i]) { i = 0; while (!plan.layout.ways[i]) i++; }
        run.source = (uint8_t)i;
        run.falling = trig.falling;
        run.level = trig.level;
        shown = (acq_live_t){.automatic = trig.mode == TRIG_AUTO, .digital = trig.digital, .bit = trig.logic_bit,
                             .hysteresis = trig.hysteresis, .looked = INT64_MAX, .shown = NEVER};
        look_at = 0;
    } else if (!trig.digital) {
        uint32_t i = trig.source < INPUTS ? trig.source : 0;
        if (!plan.layout.ways[i]) { i = 0; while (!plan.layout.ways[i]) i++; }
        run.source = (uint8_t)i;
        run.falling = trig.falling;
        run.level = trig.level;
        comp = inputs[i].comp;
        if (comp) comparator_setup(comp, inputs[i].comp_sel, 1u << (plan.layout.amp[i] ? s->gain[i] : 0));
        else { run.soft = 1; watch_levels(); }
    } else {
        const uint32_t bit = trig.logic_bit;
        SYSCFG_EXTICR(bit / 4u) = (SYSCFG_EXTICR(bit / 4u) & ~(15u << (4 * (bit % 4u)))) | 1u << (4 * (bit % 4u));
        EXTI_IMR1 &= ~0xFFFFu;
        EXTI_RTSR1 = (EXTI_RTSR1 & ~0xFFFFu) | (trig.falling ? 0 : 1u << bit);
        EXTI_FTSR1 = (EXTI_FTSR1 & ~0xFFFFu) | (trig.falling ? 1u << bit : 0);
    }
    prepare();
    state = RUNNING;
    go(comp);
    if (live) return;
    const uint64_t armed = run.t_start + (uint64_t)run.pre * plan.step + 2u * longest_period();
    uint64_t wait = (uint64_t)plan.length * plan.step * 2u;
    if (wait < core_hz / 10u) wait = core_hz / 10u;         /* Auto: a tenth of a second at least */
    auto_ticks = ticks_of(wait);
    compare_at(2, ticks_of(armed) + 1u);
}

void acq_force(void) {
    if (state != RUNNING) return;
    forced = 1;
    if (live) return;
    irq_off();
    if (!(TIM_DIER(TIM5) & 1u << 2) && !run.triggered) {        /* armed already */
        stop_after(now());
    }
    irq_on();
}

void acq_stop(void) {
    for (uint32_t i = 0; i < CONVERTERS; i++) nvic_disable(IRQ_DMA1_CH1 + i);
    TIM_DIER(TIM5) = 0;
    TIM_CR1(TIM5) = 0;
    TIM_CR1(TIM6) = 0;
    TIM_CR1(TIM8) = 0;
    TIM_CR1(TIM1) = 0;
    EXTI_IMR1 &= ~0xFFFFu;
    for (uint32_t i = 0; i < CONVERTERS; i++) {
        ADC_IER(adc_base[i]) = 0;
        adc_stop(adc_base[i]);
        DMA_CCR(DMA1, i + 1) = 0;
    }
    DMA_CCR(DMA2, 1) = 0;
    state = IDLE;
    live = 0;
}

int acq_live(void) { return live && state == RUNNING; }

int acq_retrigger(const acq_trigger_t *t) {
    if (!acq_live() || t->mode == TRIG_SINGLE || t->digital != trig.digital ||
        (t->digital ? t->logic_bit != trig.logic_bit : t->source != trig.source)) return 0;
    trig = *t;
    run.falling = t->falling;
    run.level = t->level;
    shown.automatic = t->mode == TRIG_AUTO;
    shown.hysteresis = t->hysteresis;
    shown.shown = NEVER;                                    /* another level: the last event says nothing */
    shown.looked = INT64_MAX;
    return 1;
}

/* A picture of the newest samples: the counters of the rings are noted as the stop of a capture notes them. */
static int live_look(acq_frame_t *f) {
    const uint64_t t = now64() * run.tick;
    if (t < look_at && !forced) return 0;
    irq_off();
    for (uint32_t b = 0; b < plan.layout.blocks; b++) run.stop_left[b] = DMA_CNDTR(DMA1, plan.layout.adc[b] + 1u);
    if (plan.logic) run.logic_left = DMA_CNDTR(DMA2, 1);
    run.t_stop = now64();
    irq_on();
    look_at = t + core_hz / 20u;
    shown.forced = forced;
    if (!acq_core_live(f, &shown)) return 0;
    forced = 0;
    return 2;
}

int acq_poll(acq_frame_t *f) {
    if (acq_live()) return live_look(f);
    if (state != DONE) return 0;
    state = IDLE;
    for (uint32_t i = 0; i < CONVERTERS; i++) adc_stop(adc_base[i]);
    if (plan.peak) {
        for (uint32_t i = 0; i < CONVERTERS; i++) nvic_disable(IRQ_DMA1_CH1 + i);
        acq_core_reduce(raw_head());
    }
    acq_core_window(f);
    return 1;
}

/* ---------------------------------------------------------------- the stream */

void acq_stream_start(const acq_setup_t *s, uint32_t stream_hz, uint32_t bits, acq_plan_t *p) {
    acq_stop();
    acq_core_stream_plan(s, stream_hz, &plan);
    memcpy(run.gain, s->gain, sizeof run.gain);
    memset(&trig, 0, sizeof trig);
    run.soft = 0;
    run.tick = tick_for(plan.step);
    s_bits = bits;
    s_about = s_rest = 0;
    run.s_index = run.s_pos = run.s_lost = 0;
    if (!plan.layout.blocks)                                /* the memory behind the ring holds the records */
        logic_start(&records, (uint16_t)plan.logic, (uint8_t *)(MEMORY + plan.logic_ring), 2u * (CAPTURE_SAMPLES - plan.logic_ring));
    prepare();
    state = RUNNING;
    go(0);
    s_last = s_sent = now64();
    *p = plan;
}

/* When in an instant each input is sampled, core clocks, in the order of the inputs. */
void acq_stream_offsets(uint32_t *offset) {
    uint32_t e = 0;
    for (uint32_t i = 0; i < INPUTS; i++) {
        if (!plan.layout.ways[i]) continue;
        for (uint32_t b = 0; b < plan.layout.blocks; b++) {
            uint32_t at = 0;
            for (uint32_t k = 0; k < plan.layout.len[b]; k++) {
                if (plan.layout.seq[b][k] == i) offset[e] = at + acq_sampled_at(&plan, b, k);
                at += acq_conversion(&plan, b, k);
            }
        }
        e++;
    }
}

/* Instants in the rings not taken yet: the time says about how many, the rings' counters say exactly. */
static uint32_t stream_available(uint64_t t) {
    const uint64_t passed = s_rest + (t - s_last) * run.tick;
    s_last = t;
    if (passed >> 32) {                                     /* not read for seconds: the long division */
        s_about += (uint32_t)(passed / plan.step);
        s_rest = (uint32_t)(passed % plan.step);
    } else {
        s_about += (uint32_t)passed / plan.step;
        s_rest = (uint32_t)passed % plan.step;
    }
    const uint32_t size = plan.layout.blocks ? plan.ring[0] / plan.layout.len[0] : plan.logic_ring;
    uint32_t in_ring = size;
    for (uint32_t b = 0; b < plan.layout.blocks; b++) {     /* the slowest of the converters */
        const uint32_t at = (plan.ring[b] - DMA_CNDTR(DMA1, plan.layout.adc[b] + 1u)) / plan.layout.len[b];
        const uint32_t ahead = (at + size - run.s_pos) % size;
        if (ahead < in_ring) in_ring = ahead;
    }
    if (!plan.layout.blocks) in_ring = (plan.logic_ring - DMA_CNDTR(DMA2, 1) + size - run.s_pos) % size;
    uint32_t about = s_about - run.s_index;
    if (about > ~size) about = 0;                           /* a little behind the ring: the clock rounds down */
    int32_t d = (int32_t)in_ring - (int32_t)(about % size);
    if (d > (int32_t)(size / 2)) d -= (int32_t)size;
    if (d < -(int32_t)(size / 2)) d += (int32_t)size;
    return d < 0 && about < (uint32_t)-d ? about + size - (uint32_t)-d : about + (uint32_t)d;
}

void acq_logic_run(void) {
    if (state != RUNNING) return;
    const uint64_t t = now64();
    acq_core_stream_logic(&records, stream_available(t));
    if ((t - s_sent) * run.tick >= core_hz / 100u) {        /* what came is not kept longer than 10 ms */
        logic_close(&records);
        s_sent = t;
    }
}

const logic_head_t *acq_logic_next(void) { return logic_next(&records); }
void acq_logic_sent(void) { logic_sent(&records); }

uint32_t acq_stream_next(uint32_t scratch, const uint8_t **bytes, uint32_t *first_index, uint32_t *lost) {
    *lost = 0;
    if (state != RUNNING) return 0;
    const uint64_t t = now64();
    const uint64_t waited = (t - s_sent) * run.tick;
    const uint32_t n = acq_core_stream(stream_available(t), waited >> 32 ? 0xFFFFFFFFu : (uint32_t)waited, s_bits, scratch,
                                       bytes, first_index, lost);
    if (n) s_sent = t;
    return n;
}
