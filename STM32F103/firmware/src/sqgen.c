#include "sqgen.h"
#include "chip.h"

static uint64_t actual;

void sqgen_set(int on, uint32_t hz, uint32_t duty) {
    RCC_APB2ENR |= (1u << 2) | (1u << 11);           /* GPIOA, TIM1 */
    TIM_CR1(TIM1) = 0;
    if (!on || !hz) {
        pin_mode(GPIOA, 8, PIN_FLOATING);
        actual = 0;
        return;
    }
    if (hz > CPU_HZ / 2) hz = CPU_HZ / 2;
    const uint32_t n = (CPU_HZ + hz / 2) / hz;       /* CPU cycles of one period */
    const uint32_t psc = (n + 65535u) / 65536u;
    const uint32_t arr = (n + psc / 2) / psc;
    const uint32_t high = (uint32_t)(((uint64_t)arr * duty + 500u) / 1000u);
    TIM_PSC(TIM1) = psc - 1;
    TIM_ARR(TIM1) = arr - 1;
    TIM_RCR(TIM1) = 0;
    TIM_CCR1(TIM1) = high;
    TIM_CCMR1(TIM1) = (6u << 4) | (1u << 3);         /* PWM mode 1, preload */
    TIM_CCER(TIM1) = 1u;
    TIM_BDTR(TIM1) = 1u << 15;                       /* main output on */
    TIM_CNT(TIM1) = 0;
    TIM_EGR(TIM1) = 1;
    pin_mode(GPIOA, 8, PIN_AF);
    TIM_CR1(TIM1) = 1;
    actual = (uint64_t)CPU_HZ * 1000u / ((uint64_t)psc * arr);
}

uint64_t sqgen_actual_mhz(void) { return actual; }
