/* Square: TIM4 channel 4. Wave: a table of one or more periods, written to channel 2 of DAC3 by DMA at the pace of
   TIM7; OPAMP3 follows the converter to the pin. The sine comes from the CORDIC of the chip. */
#include "chip.h"
#include "clock.h"
#include "gen.h"
#include "inputs.h"

#define DAC_RATE_MOST 15000000u             /* updates a second DAC3 makes */

static uint32_t pace_least(void) { return (core_hz + DAC_RATE_MOST - 1u) / DAC_RATE_MOST; } /* core clocks an update */

static uint16_t play[GEN_TABLE];            /* what the DMA reads */
static uint16_t user[GEN_TABLE];
static uint32_t user_length;
static uint64_t square_mhz, wave_mhz;
static uint8_t square_on;

int gen_square_on(void) { return square_on; }

uint64_t gen_square_mhz(void) { return square_mhz; }
uint64_t gen_wave_mhz(void) { return wave_mhz; }

void gen_init(void) {
    RCC_AHB1ENR |= 1u << 0 | 1u << 2 | 1u << 3;             /* DMA1, DMAMUX, CORDIC */
    RCC_AHB2ENR |= 1u << 0 | 1u << 1 | 1u << 18;            /* GPIOA, GPIOB, DAC3 */
    RCC_APB1ENR1 |= 1u << 2 | 1u << 5;                      /* TIM4, TIM7 */
    RCC_APB2ENR |= 1u;                                      /* SYSCFG: the amplifiers */
    (void)RCC_APB2ENR;
    pin_mode(GPIOB, 1, PIN_ANALOG);
    pin_mode(GPIOB, SQUARE_PIN, PIN_ANALOG);
}

/* ---------------------------------------------------------------- the square wave */

void gen_square(const gen_square_t *s) {
    TIM_CR1(TIM4) = 0;
    if (!s->on || !s->hz) {
        pin_mode(GPIOB, SQUARE_PIN, PIN_OUTPUT);
        GPIO_BSRR(GPIOB) = 1u << (SQUARE_PIN + 16);
        square_on = 0;
        square_mhz = 0;
        return;
    }
    uint32_t period = (uint32_t)(((uint64_t)core_hz + s->hz / 2u) / s->hz);
    if (period < 2u) period = 2u;
    const uint32_t prescaler = (period - 1u) / 65536u;      /* TIM4 counts 16 bits */
    const uint32_t top = (period + prescaler / 2u) / (prescaler + 1u);
    TIM_PSC(TIM4) = prescaler;
    TIM_ARR(TIM4) = top - 1u;
    TIM_CCR4(TIM4) = (uint32_t)(((uint64_t)top * s->duty + 500u) / 1000u);
    TIM_CCMR2(TIM4) = 6u << 12 | 1u << 11;                  /* channel 4: PWM mode 1, preload */
    TIM_CCER(TIM4) = 1u << 12;
    TIM_EGR(TIM4) = 1u;
    pin_alternate(GPIOB, SQUARE_PIN, 2);
    TIM_CR1(TIM4) = 1u | 1u << 7;
    square_on = 1;
    square_mhz = (uint64_t)core_hz * 1000u / ((uint64_t)top * (prescaler + 1u));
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
    /* channel 2 of DAC3 ( its bits are the upper half of the registers it shares with the trigger level ) */
    DAC_CR(DAC3) &= ~(1u << 16);
    if (!w->on) {
        OPAMP_CSR(GEN_AMPLIFIER) = 0;
        amps_reserved = 0;
        return;
    }
    amps_reserved = 1u << GEN_AMPLIFIER;
    const uint32_t hfsel = (core_hz > 160000000u ? 2u : core_hz > 80000000u ? 1u : 0u) << 14;
    DAC_MCR(DAC3) = (DAC_MCR(DAC3) & 7u) | 3u << 16 | hfsel; /* inside the chip: the amplifier takes it */
    DAC_CR(DAC3) |= 1u << 16;
    OPAMP_CSR(GEN_AMPLIFIER) = OPAMP_EN | OPAMP_VP_DAC | OPAMP_VM_FOLLOW | OPAMP_FAST;

    if (w->shape == WAVE_DC || !w->hz) {
        DAC_DHR2(DAC3) = w->offset;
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
    DMA_CPAR(DMA1, 6) = DAC3 + 0x14u;                      /* DHR12R2 */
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

/* A table longer than what is kept is taken at even steps. */
void gen_table(const uint16_t *values, uint32_t n) {
    const uint32_t keep = n < GEN_TABLE ? n : GEN_TABLE;
    for (uint32_t i = 0; i < keep; i++) {
        const uint32_t v = values[(uint32_t)((uint64_t)i * n / keep)];
        user[i] = (uint16_t)(v > 4095u ? 4095u : v);
    }
    user_length = keep;
}

void gen_stop(void) {
    TIM_CR1(TIM4) = 0;
    wave_off();
    DAC_CR(DAC3) &= ~(1u << 16);
}
