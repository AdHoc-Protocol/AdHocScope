/* The probes, the converters, the timed record and the frequency counter on the STM32G474CEU6.

             r100    r680    r470k ( voltage )   read     direct        through the follower
   TP1       PC4     PB9     PA4 ( DAC1 ch1 )    PA3      ADC1 IN4      OPAMP1 -> ADC1 IN13
   TP2       PC10    PB10    PA5 ( DAC1 ch2 )    PA7      ADC2 IN4      OPAMP2 -> ADC2 IN16
   TP3       PC11    PB15    PA6 ( DAC2 ch1 )    PB14     ADC4 IN4      OPAMP5 -> ADC5 IN3
   Counter on PA0, LED PC6, button PC13 ( pressed = high ).

   A record: TIM8 triggers the three converters together every period, DMA takes their results. The same timer, a
   chosen number of ticks into each period, has DMA write a word to the pins of each port: the words are zero ( no
   change ) but the one of the switch and the one of the switch back. So the switch is placed against the samples to a
   tick, with no code running. */
#include "chip.h"
#include "clock.h"
#include "hw.h"


static const struct { uint32_t port; uint8_t pin; } drive_pin[PROBES][SERIES] = {
    {{GPIOC, 4},  {GPIOB, 9},  {GPIOA, 4}},
    {{GPIOC, 10}, {GPIOB, 10}, {GPIOA, 5}},
    {{GPIOC, 11}, {GPIOB, 15}, {GPIOA, 6}},
};
static const struct { uint32_t port; uint8_t pin; } read_pin[PROBES] = {{GPIOA, 3}, {GPIOA, 7}, {GPIOB, 14}};

/* [buffered][probe] */
static const struct { uint32_t adc; uint8_t channel, request; } source[2][PROBES] = {
    {{ADC1, 4, DMAREQ_ADC1}, {ADC2, 4, DMAREQ_ADC2}, {ADC4, 4, DMAREQ_ADC4}},
    {{ADC1, 13, DMAREQ_ADC1}, {ADC2, 16, DMAREQ_ADC2}, {ADC5, 3, DMAREQ_ADC5}},
};
static const uint32_t ports[3] = {GPIOA, GPIOB, GPIOC};

static const uint16_t conversion[8] = {60, 76, 100, 148, 240, 420, 1040, 2612};

#define DAC2 0x50000C00u                    /* chip.h names the others */
#define TIM_SMCR(t) REG32((t) + 0x08)
#define POINTS 1024u
/* BSRR words of ports A, B, C at each period: all zero ( no change ) but those of the switch and the switch back of the
   record that runs - they are written at its start and cleared at its end, never the whole array. */
static uint32_t words[3][POINTS];
static uint16_t switch_at, back_at;
static uint32_t vdda_mv = 3300;

uint32_t hw_ticks(void) { return DWT_CYCCNT; }
uint32_t hw_vdda_mv(void) { return vdda_mv; }
void hw_led(int on) { GPIO_BSRR(GPIOC) = on ? 1u << 6 : 1u << (6 + 16); }

int hw_button(void) {
    static uint8_t held, reported;
    static uint32_t since;
    const uint8_t now = (GPIO_IDR(GPIOC) >> 13) & 1u;
    if (now != held) { held = now; since = DWT_CYCCNT; }
    if (DWT_CYCCNT - since < TIMER_HZ / 50u) return 0;
    if (held && !reported) { reported = 1; return 1; }
    if (!held) reported = 0;
    return 0;
}

/* ------------------------------------------------------------------ the pins */

static void dac_channel(uint32_t probe, int on, uint32_t value) {
    const uint32_t dac = probe < 2 ? DAC1 : DAC2, enable = probe == 1 ? 1u << 16 : 1u;
    if (!on) { DAC_CR(dac) &= ~enable; return; }
    if (probe == 1) DAC_DHR2(dac) = value; else DAC_DHR1(dac) = value;
    DAC_CR(dac) |= enable;
}

void hw_pins(const hw_pins_t *p) {
    for (uint32_t t = 0; t < PROBES; t++) {
        for (uint32_t s = 0; s < SERIES; s++) {
            const uint32_t port = drive_pin[t][s].port, pin = drive_pin[t][s].pin, d = p->drive[t][s];
            if (s == R470K && d != DRIVE_ANALOG) dac_channel(t, 0, 0);
            if (d == DRIVE_LOW || d == DRIVE_HIGH) {
                GPIO_BSRR(port) = d == DRIVE_HIGH ? 1u << pin : 1u << (pin + 16);
                pin_mode(port, (int)pin, PIN_OUTPUT);
            } else {
                pin_mode(port, (int)pin, PIN_ANALOG);
                if (s == R470K && d == DRIVE_ANALOG) dac_channel(t, 1, p->dac[t]);
            }
        }
    }
}

void hw_idle(void) {
    static const hw_pins_t idle = {
        .drive = {{DRIVE_FLOAT, DRIVE_LOW, DRIVE_FLOAT}, {DRIVE_FLOAT, DRIVE_LOW, DRIVE_FLOAT}, {DRIVE_FLOAT, DRIVE_LOW, DRIVE_FLOAT}},
    };
    hw_pins(&idle);
}

/* ------------------------------------------------------------------ the converters */

static void adc_stop(uint32_t a) {
    if (ADC_CR(a) & ADC_CR_ADSTART) {
        ADC_CR(a) |= ADC_CR_ADSTP;
        while (ADC_CR(a) & ADC_CR_ADSTP) { }
    }
}

static void adc_enable(uint32_t a) {
    ADC_CR(a) = 0;                                          /* out of deep power down */
    ADC_CR(a) = ADC_CR_ADVREGEN;
    delay_us(30);
    ADC_CR(a) = ADC_CR_ADVREGEN | ADC_CR_ADCAL;
    while (ADC_CR(a) & ADC_CR_ADCAL) { }
    delay_us(1);
    ADC_ISR(a) = 1u;
    ADC_CR(a) = ADC_CR_ADVREGEN | ADC_CR_ADEN;
    while (!(ADC_ISR(a) & 1u)) { }
}

static void adc_select(uint32_t a, uint32_t channel, uint32_t smp, uint32_t cfgr) {
    ADC_SMPR1(a) = channel < 10 ? smp << (3 * channel) : 0;
    ADC_SMPR2(a) = channel >= 10 ? smp << (3 * (channel - 10)) : 0;
    ADC_SQR1(a) = channel << 6;
    ADC_CFGR2(a) = 0;
    ADC_CFGR(a) = cfgr;
    ADC_ISR(a) = 0x1Fu;
}

static uint32_t adc_one(uint32_t a) {
    ADC_CR(a) |= ADC_CR_ADSTART;
    while (!(ADC_ISR(a) & 4u)) { }
    return ADC_DR(a);
}

/* VDDA from the internal reference, read by ADC1. */
static void measure_supply(void) {
    ADC12_CCR |= ADC_CCR_VREFEN;
    delay_us(20);
    adc_select(ADC1, 18, 7, ADC_CFGR_OVRMOD);
    adc_one(ADC1);                                          /* errata 2.7.9: the first is not counted */
    uint32_t sum = 0;
    for (int i = 0; i < 16; i++) sum += adc_one(ADC1);
    ADC12_CCR &= ~ADC_CCR_VREFEN;
    if (sum) vdda_mv = (uint32_t)(3000u * 16u * (uint32_t)VREFINT_CAL / sum);
}

void hw_read(uint32_t averages, uint32_t sample, int buffered, uint16_t out[PROBES]) {
    const uint32_t b = buffered ? 1 : 0;
    uint32_t sum[PROBES] = {0};
    for (uint32_t t = 0; t < PROBES; t++) adc_select(source[b][t].adc, source[b][t].channel, sample & 7u, ADC_CFGR_OVRMOD);
    for (uint32_t t = 0; t < PROBES; t++) adc_one(source[b][t].adc);   /* errata 2.7.9 */
    if (!averages) averages = 1;
    for (uint32_t i = 0; i < averages; i++) {
        for (uint32_t t = 0; t < PROBES; t++) ADC_CR(source[b][t].adc) |= ADC_CR_ADSTART;
        for (uint32_t t = 0; t < PROBES; t++) {
            while (!(ADC_ISR(source[b][t].adc) & 4u)) { }
            sum[t] += ADC_DR(source[b][t].adc);
        }
    }
    for (uint32_t t = 0; t < PROBES; t++) out[t] = (uint16_t)((sum[t] * 16u + averages / 2u) / averages);
}

/* ------------------------------------------------------------------ the record */

static uint32_t bsrr_of(const hw_pins_t *p, uint32_t port) {
    uint32_t w = 0;
    for (uint32_t t = 0; t < PROBES; t++)
        for (uint32_t s = 0; s < SERIES; s++) {
            if (drive_pin[t][s].port != port) continue;
            if (p->drive[t][s] == DRIVE_HIGH) w |= 1u << drive_pin[t][s].pin;
            if (p->drive[t][s] == DRIVE_LOW) w |= 1u << (drive_pin[t][s].pin + 16);
        }
    return w;
}

/* The prescaler and the reload of TIM8 for a period: the period stays a multiple of 4, errata 2.7.11. */
static void timer_of(uint32_t period, uint32_t *scale, uint32_t *reload) {
    uint32_t k = 1;
    if (period > 65536u) k = ((period - 1u) / 65536u + 4u) & ~3u;
    *scale = k;
    *reload = (period + k - 1u) / k;
}

int hw_record_check(const hw_record_t *r, uint32_t *period) {
    if (r->points < 2 || r->points > POINTS || r->pre >= r->points) return 0;
    if (r->has_back && (r->back_at <= r->pre || r->back_at >= r->points)) return 0;
    uint32_t p = (r->period_ticks + 3u) & ~3u;
    if (p < conversion[r->sample & 7u] + PERIOD_MARGIN || (uint64_t)p * r->points > (uint64_t)TIMER_HZ * RECORD_MOST_S) return 0;
    uint32_t k, reload;
    timer_of(p, &k, &reload);
    *period = k * reload;
    return r->delay_ticks >= 1 && r->delay_ticks < *period;
}

void hw_record_start(const hw_record_t *r, uint16_t *const to[PROBES]) {
    uint32_t period, k, reload;
    hw_record_check(r, &period);
    timer_of(period, &k, &reload);
    uint32_t at = r->delay_ticks / k;
    if (at == 0) at = 1;
    if (at >= reload) at = reload - 1u;

    switch_at = r->pre;
    back_at = r->has_back ? r->back_at : r->pre;
    for (uint32_t i = 0; i < 3; i++) {
        words[i][switch_at] = bsrr_of(&r->after, ports[i]);
        if (r->has_back) words[i][back_at] = bsrr_of(&r->back, ports[i]);
    }

    TIM_CR1(TIM8) = 0;
    TIM_DIER(TIM8) = 0;
    const uint32_t b = r->buffered ? 1 : 0;
    /* errata 2.7.9: a conversion more than 1 ms after the one before may be wrong, and the pins have just settled for
       as long as was asked - one conversion of each converter goes for nothing before the first point */
    for (uint32_t t = 0; t < PROBES; t++) adc_select(source[b][t].adc, source[b][t].channel, r->sample & 7u, ADC_CFGR_OVRMOD);
    for (uint32_t t = 0; t < PROBES; t++) ADC_CR(source[b][t].adc) |= ADC_CR_ADSTART;
    for (uint32_t t = 0; t < PROBES; t++) {
        while (!(ADC_ISR(source[b][t].adc) & 4u)) { }
        (void)ADC_DR(source[b][t].adc);
    }
    DMA_IFCR(DMA1) = 0x00FFFFFFu;
    for (uint32_t t = 0; t < PROBES; t++) {
        const uint32_t a = source[b][t].adc, ch = t + 1u;
        adc_select(a, source[b][t].channel, r->sample & 7u, ADC_CFGR_DMAEN | ADC_CFGR_RISING | ADC_CFGR_EXTSEL(7) | ADC_CFGR_OVRMOD);
        DMA_CCR(DMA1, ch) = 0;
        DMAMUX_CCR(ch - 1u) = source[b][t].request;
        DMA_CPAR(DMA1, ch) = a + 0x40u;
        DMA_CMAR(DMA1, ch) = (uint32_t)(uintptr_t)to[t];
        DMA_CNDTR(DMA1, ch) = r->points;
        DMA_CCR(DMA1, ch) = DMA_MINC | DMA_PSIZE_16 | DMA_MSIZE_16 | DMA_PL_TOP | DMA_EN;
        ADC_CR(a) |= ADC_CR_ADSTART;
    }
    for (uint32_t i = 0; i < 3; i++) {
        const uint32_t ch = 4u + i;
        DMA_CCR(DMA1, ch) = 0;
        DMAMUX_CCR(ch - 1u) = 49u + i;                      /* TIM8_CH1 .. CH3 */
        DMA_CPAR(DMA1, ch) = ports[i] + 0x18u;
        DMA_CMAR(DMA1, ch) = (uint32_t)(uintptr_t)words[i];
        DMA_CNDTR(DMA1, ch) = r->points;
        DMA_CCR(DMA1, ch) = DMA_MINC | DMA_DIR_FROM_MEMORY | DMA_PSIZE_32 | (2u << 10) | DMA_PL_HIGH | DMA_EN;
    }

    TIM_PSC(TIM8) = k - 1u;
    TIM_ARR(TIM8) = reload - 1u;
    TIM_CCR1(TIM8) = at;
    TIM_CCR2(TIM8) = at;
    TIM_CCR3(TIM8) = at;
    TIM_CR2(TIM8) = 1u << 4;                                /* TRGO = enable: the load below triggers nothing */
    TIM_EGR(TIM8) = 1u;
    TIM_SR(TIM8) = 0;
    TIM_CR2(TIM8) = 2u << 4;                                /* TRGO = update */
    TIM_CNT(TIM8) = 0;
    TIM_DIER(TIM8) = 1u << 9 | 1u << 10 | 1u << 11;         /* a DMA request of each compare */
    TIM_CR1(TIM8) = 1u;
}

static void record_off(void) {
    TIM_CR1(TIM8) = 0;
    TIM_DIER(TIM8) = 0;
    static const uint32_t adcs[] = {ADC1, ADC2, ADC4, ADC5};
    for (uint32_t i = 0; i < 4; i++) {
        adc_stop(adcs[i]);
        ADC_CFGR(adcs[i]) = ADC_CFGR_OVRMOD;
    }
    for (uint32_t ch = 1; ch <= 6; ch++) DMA_CCR(DMA1, ch) = 0;
    for (uint32_t i = 0; i < 3; i++) words[i][switch_at] = words[i][back_at] = 0;
}

int hw_record_done(void) {
    const uint32_t all = 1u << 1 | 1u << 5 | 1u << 9;       /* TCIF of channels 1 .. 3 */
    if ((DMA_ISR(DMA1) & all) != all) return 0;
    record_off();
    return 1;
}

void hw_record_stop(void) { record_off(); }

/* ------------------------------------------------------------------ the frequency counter */

#define TIM_AF1(t)  REG32((t) + 0x60)

void hw_counter_stop(void) {
    TIM_CR1(TIM2) = 0;
    TIM_CR1(TIM5) = 0;
    TIM_CCER(TIM5) = 0;
    TIM_SMCR(TIM2) = 0;
    TIM_SMCR(TIM5) = 0;
    pin_mode(GPIOA, 0, PIN_ANALOG);
}

/* TIM2 counts the edges of PA0 and gives a pulse every `every` of them; TIM5 takes the time of the pulse. With one edge
   between captures TIM2 cannot do it - a counter with a reload of 0 is blocked ( RM0440 ) - and TIM5 takes the time of
   the edges itself. */
void hw_counter_start(uint32_t every, int by8) {
    hw_counter_stop();
    if (every == 1u) {
        pin_alternate(GPIOA, 0, 2);                         /* TIM5_CH1 */
        TIM_PSC(TIM5) = 0;
        TIM_ARR(TIM5) = 0xFFFFFFFFu;
        TIM_CCMR1(TIM5) = 1u | (by8 ? 3u << 2 : 0);         /* channel 1 takes TI1, every 8th edge of it */
        TIM_CCER(TIM5) = 1u;
        TIM_EGR(TIM5) = 1u;
        TIM_SR(TIM5) = 0;
        TIM_CR1(TIM5) = 1u;
        return;
    }
    pin_alternate(GPIOA, 0, 14);                            /* TIM2_ETR */
    TIM_SMCR(TIM2) = 1u << 14 | (by8 ? 3u << 12 : 0);       /* external clock from ETR */
    TIM_PSC(TIM2) = 0;
    TIM_ARR(TIM2) = every - 1u;
    TIM_CR2(TIM2) = 1u << 4;
    TIM_EGR(TIM2) = 1u;
    TIM_SR(TIM2) = 0;
    TIM_CR2(TIM2) = 2u << 4;                                /* TRGO = update */
    TIM_CNT(TIM2) = 0;

    TIM_SMCR(TIM5) = 1u << 4;                               /* TS = ITR1: TIM2 */
    TIM_PSC(TIM5) = 0;
    TIM_ARR(TIM5) = 0xFFFFFFFFu;
    TIM_CCMR1(TIM5) = 3u;                                   /* channel 1 takes TRC */
    TIM_CCER(TIM5) = 1u;
    TIM_EGR(TIM5) = 1u;
    TIM_SR(TIM5) = 0;
    TIM_CR1(TIM5) = 1u;
    TIM_CR1(TIM2) = 1u;
}

int hw_counter_capture(uint32_t *ticks) {
    const uint32_t sr = TIM_SR(TIM5);
    if (sr & 1u << 9) {                                     /* a capture was written over */
        TIM_SR(TIM5) = ~(1u << 9 | 1u << 1);
        return 2;
    }
    if (!(sr & 1u << 1)) return 0;
    *ticks = TIM_CCR1(TIM5);
    return 1;
}

static uint8_t duty_edges;

void hw_duty_start(void) {
    hw_counter_stop();
    pin_alternate(GPIOA, 0, 2);                             /* TIM5_CH1 */
    TIM_PSC(TIM5) = 0;
    TIM_ARR(TIM5) = 0xFFFFFFFFu;
    TIM_CCMR1(TIM5) = 1u | 2u << 8;                         /* both channels from TI1 */
    TIM_CCER(TIM5) = 1u | 1u << 4 | 1u << 5;                /* channel 2 on the falling edge */
    TIM_SMCR(TIM5) = 5u << 4 | 4u;                          /* a rising edge restarts the count */
    TIM_EGR(TIM5) = 1u;
    TIM_SR(TIM5) = 0;
    duty_edges = 0;
    TIM_CR1(TIM5) = 1u;
}

int hw_duty_done(uint32_t *cycle, uint32_t *high) {
    if (!(TIM_SR(TIM5) & 1u << 1)) return 0;
    const uint32_t c = TIM_CCR1(TIM5), h = TIM_CCR2(TIM5);
    if (++duty_edges < 3) return 0;                         /* the first periods are not whole */
    *cycle = c;
    *high = h;
    hw_counter_stop();
    return 1;
}

/* ------------------------------------------------------------------ the start */

void hw_init(void) {
    RCC_AHB1ENR |= 1u << 0 | 1u << 2;                       /* DMA1, DMAMUX */
    RCC_AHB2ENR |= 1u << 0 | 1u << 1 | 1u << 2 | 1u << 13 | 1u << 14 | 1u << 16 | 1u << 17;
    RCC_APB1ENR1 |= 1u << 0 | 1u << 3;                      /* TIM2, TIM5 */
    RCC_APB2ENR |= 1u << 0 | 1u << 13;                      /* SYSCFG ( amplifiers ), TIM8 */
    (void)RCC_APB2ENR;

    hw_idle();
    for (uint32_t t = 0; t < PROBES; t++) pin_mode(read_pin[t].port, read_pin[t].pin, PIN_ANALOG);
    pin_mode(GPIOC, 6, PIN_OUTPUT);
    GPIO_PUPDR(GPIOC) = (GPIO_PUPDR(GPIOC) & ~(3u << 26)) | 2u << 26;
    pin_mode(GPIOC, 13, PIN_INPUT);
    pin_mode(GPIOA, 0, PIN_ANALOG);

    ADC12_CCR = ADC_CCR_CKMODE(3);                          /* HCLK / 4 */
    ADC345_CCR = ADC_CCR_CKMODE(3);
    adc_enable(ADC1);
    adc_enable(ADC2);
    adc_enable(ADC4);
    adc_enable(ADC5);
    measure_supply();

    /* followers, their outputs to the converters only: PA3 is VINP1 of OPAMP1, PA7 and PB14 are VINP0 */
    const uint32_t follow = OPAMP_EN | OPAMP_VM_FOLLOW | OPAMP_FAST | 1u << 8;
    OPAMP_CSR(1) = follow | 1u << 2;
    OPAMP_CSR(2) = follow;
    OPAMP_CSR(5) = follow;

    /* the converters to voltage: pins only, no buffer - 470 kohm follow */
    DAC_MCR(DAC1) = 2u << 14 | 2u | 2u << 16;               /* HFSEL for 170 MHz */
    DAC_MCR(DAC2) = 2u << 14 | 2u;
}

uint32_t hw_hse_hz(void) { return hse_hz; }

void hw_uid(uint32_t uid[3]) {
    for (int i = 0; i < 3; i++) uid[i] = CHIP_UID[i];
}
