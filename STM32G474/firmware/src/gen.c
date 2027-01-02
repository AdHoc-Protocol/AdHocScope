/* Square: TIM2 channel 1. Wave: a table of one or more periods, written to DAC4 by DMA at the pace of TIM7; OPAMP4
   follows the converter to the pin. The sine comes from the CORDIC of the chip. */
#include "chip.h"
#include "clock.h"
#include "gen.h"

#define DAC_RATE_MOST 15000000u             /* updates a second DAC4 makes */

static uint32_t pace_least(void) { return (core_hz + DAC_RATE_MOST - 1u) / DAC_RATE_MOST; } /* core clocks an update */

static uint16_t play[GEN_TABLE];            /* what the DMA reads */
static uint16_t user[GEN_TABLE];
static uint32_t user_length;
static uint64_t square_mhz, wave_mhz;

uint64_t gen_square_mhz(void) { return square_mhz; }
uint64_t gen_wave_mhz(void) { return wave_mhz; }

void gen_init(void) {
    RCC_AHB1ENR |= 1u << 0 | 1u << 2 | 1u << 3;             /* DMA1, DMAMUX, CORDIC */
    RCC_AHB2ENR |= 1u << 0 | 1u << 1 | 1u << 19;            /* GPIOA, GPIOB, DAC4 */
    RCC_APB1ENR1 |= 1u << 0 | 1u << 5;                      /* TIM2, TIM7 */
    RCC_APB2ENR |= 1u;                                      /* SYSCFG: the amplifiers */
    (void)RCC_APB2ENR;
    pin_mode(GPIOB, 12, PIN_ANALOG);
    pin_mode(GPIOA, 15, PIN_OUTPUT);
    GPIO_BSRR(GPIOA) = 1u << (15 + 16);
}

/* ---------------------------------------------------------------- the square wave */

void gen_square(const gen_square_t *s) {
    TIM_CR1(TIM2) = 0;
    if (!s->on || !s->hz) {
        pin_mode(GPIOA, 15, PIN_OUTPUT);
        GPIO_BSRR(GPIOA) = 1u << (15 + 16);
        square_mhz = 0;
        return;
    }
    uint32_t period = (uint32_t)(((uint64_t)core_hz + s->hz / 2u) / s->hz);
    if (period < 2u) period = 2u;
    TIM_PSC(TIM2) = 0;
    TIM_ARR(TIM2) = period - 1u;                            /* TIM2 counts 32 bits: no prescaler down to 0.04 Hz */
    TIM_CCR1(TIM2) = (uint32_t)(((uint64_t)period * s->duty + 500u) / 1000u);
    TIM_CCMR1(TIM2) = 6u << 4 | 1u << 3;                    /* PWM mode 1, preload */
    TIM_CCER(TIM2) = 1u;
    TIM_EGR(TIM2) = 1u;
    pin_alternate(GPIOA, 15, 1);
    TIM_CR1(TIM2) = 1u | 1u << 7;
    square_mhz = (uint64_t)core_hz * 1000u / period;
}

/* ---------------------------------------------------------------- the wave */

/* sin( 2 pi phase / 2^32 ), -1 .. 1 */
static float sine(uint32_t phase) {
    CORDIC_WDATA = phase;                   /* q1.31 of pi: the phase read as a signed number */
    return (float)(int32_t)CORDIC_RDATA * (1.f / 2147483648.f);
}

static uint32_t noise_state = 0x9E3779B9u;
static float noise(void) {
    uint32_t x = noise_state;
    x ^= x << 13;
    x ^= x >> 17;
    x ^= x << 5;
    noise_state = x;
    return (float)(int32_t)x * (1.f / 2147483648.f);
}

static float shape_at(const gen_wave_t *w, uint32_t phase) {
    const float x = (float)(phase >> 8) * (1.f / 16777216.f);      /* 0 .. 1 of the period */
    const float d = (float)w->duty * 0.001f;
    switch (w->shape) {
    case WAVE_SINE: return sine(phase);
    case WAVE_TRIANGLE:
        if (x < d) return -1.f + 2.f * x / d;
        return d >= 1.f ? 1.f : 1.f - 2.f * (x - d) / (1.f - d);
    case WAVE_SAW: return -1.f + 2.f * x;
    case WAVE_SQUARE: return x < d ? 1.f : -1.f;
    case WAVE_NOISE: return noise();
    case WAVE_TABLE:
        if (!user_length) return 0;
        return (float)user[(uint32_t)((uint64_t)phase * user_length >> 32)] * (2.f / 4095.f) - 1.f;
    default: return 0;
    }
}

static uint16_t code_of(const gen_wave_t *w, float v) {
    const float code = (float)w->offset + v * (float)w->amplitude * 0.5f;
    if (code <= 0) return 0;
    return code >= 4095.f ? 4095u : (uint16_t)(code + 0.5f);
}

/* The table of n values holding k periods, played with a new value each pace core clocks: the frequency is
   core * k / ( pace * n ). Sought: pace, n and k closest to the wish. */
static void fit(uint32_t hz, uint32_t *n_out, uint32_t *k_out, uint32_t *pace_out) {
    const float wish = (float)core_hz / (float)hz;          /* core clocks of a period */
    uint32_t low = (uint32_t)(wish / (float)GEN_TABLE);
    if (low < pace_least()) low = pace_least();
    float best = 1e30f;
    uint32_t bn = 2, bk = 1, bp = low;
    for (uint32_t pace = low; pace < low + 48u && best > 0; pace++) {
        const float per_value = wish / (float)pace;         /* values of a period at this pace */
        for (uint32_t k = 1;; k++) {
            const float exact = per_value * (float)k;
            uint32_t n = (uint32_t)(exact + 0.5f);
            if (n > GEN_TABLE) break;
            if (n < 2u) continue;
            float error = (float)n - exact;
            if (error < 0) error = -error;
            error /= exact;
            if (error < best) { best = error; bn = n; bk = k; bp = pace; if (error == 0) break; }
            if (per_value >= (float)GEN_TABLE / 2.f) break;
        }
    }
    *n_out = bn;
    *k_out = bk;
    *pace_out = bp;
}

static void wave_off(void) {
    TIM_CR1(TIM7) = 0;
    TIM_DIER(TIM7) = 0;
    DMA_CCR(DMA1, 6) = 0;
}

void gen_wave(const gen_wave_t *w) {
    wave_off();
    wave_mhz = 0;
    if (!w->on) {
        OPAMP_CSR(4) = 0;
        DAC_CR(DAC4) = 0;
        return;
    }
    DAC_MCR(DAC4) = 3u | (core_hz > 160000000u ? 2u : core_hz > 80000000u ? 1u : 0u) << 14;
    DAC_CR(DAC4) = 1u;
    OPAMP_CSR(4) = OPAMP_EN | OPAMP_VP_DAC | OPAMP_VM_FOLLOW | OPAMP_FAST;

    if (w->shape == WAVE_DC || !w->hz) {
        DAC_DHR1(DAC4) = w->offset;
        return;
    }
    uint32_t n, k, pace;
    if (w->shape == WAVE_NOISE) { n = GEN_TABLE; k = 1; pace = pace_least(); }
    else fit(w->hz, &n, &k, &pace);
    const uint32_t prescaler = (pace - 1u) / 65536u;
    pace = pace / (prescaler + 1u) * (prescaler + 1u);

    CORDIC_CSR = 1u | 6u << 4;                              /* sine, 24 iterations, one argument, one result */
    for (uint32_t i = 0; i < n; i++) {
        const uint32_t turn = (i * k) % n;
        play[i] = code_of(w, shape_at(w, (uint32_t)(((uint64_t)turn << 32) / n)));
    }

    DMAMUX_CCR(5) = DMAREQ_TIM7_UP;
    DMA_CPAR(DMA1, 6) = DAC4 + 0x08u;
    DMA_CMAR(DMA1, 6) = (uint32_t)play;
    DMA_CNDTR(DMA1, 6) = n;
    DMA_CCR(DMA1, 6) = DMA_DIR_FROM_MEMORY | DMA_CIRC | DMA_MINC | DMA_PSIZE_32 | DMA_MSIZE_16 | DMA_PL_HIGH | DMA_EN;
    TIM_PSC(TIM7) = prescaler;
    TIM_ARR(TIM7) = pace / (prescaler + 1u) - 1u;
    TIM_EGR(TIM7) = 1u;
    TIM_SR(TIM7) = 0;
    TIM_DIER(TIM7) = 1u << 8;                               /* a DMA request each update */
    TIM_CR1(TIM7) = 1u;
    wave_mhz = (uint64_t)core_hz * 1000u * k / ((uint64_t)pace * n);
}

void gen_table(const uint16_t *values, uint32_t n) {
    if (n > GEN_TABLE) n = GEN_TABLE;
    for (uint32_t i = 0; i < n; i++) user[i] = values[i] > 4095u ? 4095u : values[i];
    user_length = n;
}

void gen_stop(void) {
    TIM_CR1(TIM2) = 0;
    wave_off();
}
