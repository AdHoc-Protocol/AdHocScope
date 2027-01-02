/* Fake registers: what acq.c needs of chip.h, for tests/acq_test.c on a PC. */
#pragma once
#include <stdint.h>
static struct { uint32_t a, v; } regs[96];
static inline volatile uint32_t *reg(uint32_t a) {
    int i = 0;
    while (regs[i].a && regs[i].a != a) i++;
    regs[i].a = a;
    return &regs[i].v;
}
static uint32_t fake_cndtr, fake_isr, fake_ccr;
#define REG32(a) (*reg((uint32_t)(a)))
#define CPU_HZ 72000000u
#define PIN_ANALOG 0
#define GPIOA 0x40010800u
static inline void pin_mode(uint32_t p, int n, uint32_t m) { (void)p; (void)n; (void)m; }
static inline void delay_us(uint32_t us) { (void)us; }
uint32_t millis(void);
#define RCC_CFGR     REG32(0x40021004)
#define RCC_AHBENR   REG32(0x40021014)
#define RCC_APB2ENR  REG32(0x40021018)
#define RCC_APB1ENR  REG32(0x4002101C)
#define ADC1         0x40012400u
#define ADC2         0x40012800u
#define ADC_SR(a)    REG32((a) + 0x00)
#define ADC_CR1(a)   REG32((a) + 0x04)
#define ADC_CR2(a)   REG32((a) + 0x08)
#define ADC_SMPR1(a) REG32((a) + 0x0C)
#define ADC_SMPR2(a) REG32((a) + 0x10)
#define ADC_HTR(a)   REG32((a) + 0x24)
#define ADC_LTR(a)   REG32((a) + 0x28)
#define ADC_SQR1(a)  REG32((a) + 0x2C)
#define ADC_SQR3(a)  REG32((a) + 0x34)
#define ADC_DR(a)    REG32((a) + 0x4C)

#define ADC_SR_AWD       (1u << 0)
#define ADC_SR_EOC       (1u << 1)
#define ADC_CR1_AWDIE    (1u << 6)
#define ADC_CR1_AWDSGL   (1u << 9)
#define ADC_CR1_AWDEN    (1u << 23)

#define ADC_CR2_ADON     (1u << 0)
#define ADC_CR2_CONT     (1u << 1)
#define ADC_CR2_CAL      (1u << 2)
#define ADC_CR2_RSTCAL   (1u << 3)
#define ADC_CR2_DMA      (1u << 8)
#define ADC_CR2_EXT_TIM4 (5u << 17)      /* TIM4 channel 4 */
#define ADC_CR2_EXT_SW   (7u << 17)
#define ADC_CR2_EXTTRIG  (1u << 20)
#define ADC_CR2_SWSTART  (1u << 22)
#define ADC_CR2_TSVREFE  (1u << 23)
#define ADC_DUAL_INTERLEAVED  (7u << 16)
#define DMA1_ISR fake_isr
#define DMA1_IFCR    REG32(0x40020004)
#define DMA_CCR(n) fake_ccr
#define DMA_CNDTR(n) fake_cndtr
#define DMA_CPAR(n)  REG32(0x40020010 + 20u * ((n) - 1))
#define DMA_CMAR(n)  REG32(0x40020014 + 20u * ((n) - 1))

#define DMA_EN       (1u << 0)
#define DMA_DIR_OUT  (1u << 4)           /* memory to peripheral */
#define DMA_CIRC     (1u << 5)
#define DMA_MINC     (1u << 7)
#define DMA_PSIZE_16 (1u << 8)
#define DMA_PSIZE_32 (2u << 8)
#define DMA_MSIZE_16 (1u << 10)
#define DMA_MSIZE_32 (2u << 10)
#define DMA_PL_HIGH  (3u << 12)
#define TIM2         0x40000000u
#define TIM3         0x40000400u
#define TIM4         0x40000800u
#define TIM_CR1(t)   REG32((t) + 0x00)
#define TIM_DIER(t)  REG32((t) + 0x0C)
#define TIM_SR(t)    REG32((t) + 0x10)
#define TIM_EGR(t)   REG32((t) + 0x14)
#define TIM_CCMR1(t) REG32((t) + 0x18)
#define TIM_CCMR2(t) REG32((t) + 0x1C)
#define TIM_CCER(t)  REG32((t) + 0x20)
#define TIM_CNT(t)   REG32((t) + 0x24)
#define TIM_PSC(t)   REG32((t) + 0x28)
#define TIM_ARR(t)   REG32((t) + 0x2C)
#define TIM_CCR2(t)  REG32((t) + 0x38)
#define TIM_CCR4(t)  REG32((t) + 0x40)
#define NVIC_ISER(n) REG32(0xE000E100u + 4u * (n))
#define NVIC_ICER(n) REG32(0xE000E180u + 4u * (n))
#define NVIC_ICPR(n) REG32(0xE000E280u + 4u * (n))
#define NVIC_IPR(i) (*(volatile uint8_t *)reg(0xE000E400u + (i)))
#define DWT_CYCCNT   REG32(0xE0001004)         /* CPU cycles */
