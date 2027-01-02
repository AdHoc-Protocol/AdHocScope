/* The registers of the STM32F103C8 this firmware uses, and only those. */
#pragma once
#include <stdint.h>

#define REG32(a) (*(volatile uint32_t *)(a))

#define RCC_CR       REG32(0x40021000)
#define RCC_CFGR     REG32(0x40021004)
#define RCC_AHBENR   REG32(0x40021014)
#define RCC_APB2ENR  REG32(0x40021018)
#define RCC_APB1ENR  REG32(0x4002101C)

#define FLASH_ACR    REG32(0x40022000)
#define FLASH_KEYR   REG32(0x40022004)
#define FLASH_SR     REG32(0x4002200C)
#define FLASH_CR     REG32(0x40022010)
#define FLASH_AR     REG32(0x40022014)

#define AFIO_MAPR    REG32(0x40010004)
#define AFIO_EXTICR(n) REG32(0x40010008 + 4u * (n))   /* lines 4n .. 4n+3 */

#define EXTI_IMR     REG32(0x40010400)
#define EXTI_RTSR    REG32(0x40010408)
#define EXTI_FTSR    REG32(0x4001040C)
#define EXTI_PR      REG32(0x40010414)

#define GPIOA        0x40010800u
#define GPIOB        0x40010C00u
#define GPIOC        0x40011000u
#define GPIO_CRL(p)  REG32((p) + 0x00)
#define GPIO_CRH(p)  REG32((p) + 0x04)
#define GPIO_IDR(p)  REG32((p) + 0x08)
#define GPIO_ODR(p)  REG32((p) + 0x0C)
#define GPIO_BSRR(p) REG32((p) + 0x10)

/* Pin modes: the four bits of CRL / CRH. */
#define PIN_ANALOG     0x0u
#define PIN_FLOATING   0x4u
#define PIN_PULLED     0x8u
#define PIN_OUT        0x3u      /* push-pull, 50 MHz */
#define PIN_AF         0xBu      /* alternate function push-pull, 50 MHz */

static inline void pin_mode(uint32_t port, int pin, uint32_t mode) {
    volatile uint32_t *cr = pin < 8 ? &GPIO_CRL(port) : &GPIO_CRH(port);
    int shift = (pin & 7) * 4;
    *cr = (*cr & ~(0xFu << shift)) | (mode << shift);
}

#define ADC1         0x40012400u
#define ADC2         0x40012800u
#define ADC_SR(a)    REG32((a) + 0x00)
#define ADC_CR1(a)   REG32((a) + 0x04)
#define ADC_CR2(a)   REG32((a) + 0x08)
#define ADC_SMPR1(a) REG32((a) + 0x0C)
#define ADC_SMPR2(a) REG32((a) + 0x10)
#define ADC_SQR1(a)  REG32((a) + 0x2C)
#define ADC_SQR3(a)  REG32((a) + 0x34)
#define ADC_HTR(a)   REG32((a) + 0x24)
#define ADC_LTR(a)   REG32((a) + 0x28)
#define ADC_DR(a)    REG32((a) + 0x4C)

#define ADC_CR1_AWDIE    (1u << 6)
#define ADC_CR1_AWDSGL   (1u << 9)
#define ADC_CR1_AWDEN    (1u << 23)

#define ADC_CR2_ADON     (1u << 0)
#define ADC_CR2_CONT     (1u << 1)
#define ADC_CR2_CAL      (1u << 2)
#define ADC_CR2_RSTCAL   (1u << 3)
#define ADC_CR2_DMA      (1u << 8)
#define ADC_CR2_EXT_TIM3 (4u << 17)
#define ADC_CR2_EXT_SW   (7u << 17)
#define ADC_CR2_EXTTRIG  (1u << 20)
#define ADC_CR2_SWSTART  (1u << 22)
#define ADC_DUAL_SIMULTANEOUS (6u << 16)
#define ADC_DUAL_INTERLEAVED  (7u << 16)

#define DMA1_ISR     REG32(0x40020000)
#define DMA1_IFCR    REG32(0x40020004)
#define DMA_CCR(n)   REG32(0x40020008 + 20u * ((n) - 1))
#define DMA_CNDTR(n) REG32(0x4002000C + 20u * ((n) - 1))
#define DMA_CPAR(n)  REG32(0x40020010 + 20u * ((n) - 1))
#define DMA_CMAR(n)  REG32(0x40020014 + 20u * ((n) - 1))

#define DMA_EN       (1u << 0)
#define DMA_CIRC     (1u << 5)
#define DMA_MINC     (1u << 7)
#define DMA_PSIZE_16 (1u << 8)
#define DMA_PSIZE_32 (2u << 8)
#define DMA_MSIZE_16 (1u << 10)
#define DMA_MSIZE_32 (2u << 10)
#define DMA_PL_HIGH  (3u << 12)

#define TIM1         0x40012C00u
#define TIM2         0x40000000u
#define TIM3         0x40000400u
#define TIM4         0x40000800u
#define TIM_CR1(t)   REG32((t) + 0x00)
#define TIM_CR2(t)   REG32((t) + 0x04)
#define TIM_DIER(t)  REG32((t) + 0x0C)
#define TIM_SR(t)    REG32((t) + 0x10)
#define TIM_EGR(t)   REG32((t) + 0x14)
#define TIM_CCMR1(t) REG32((t) + 0x18)
#define TIM_CCER(t)  REG32((t) + 0x20)
#define TIM_CNT(t)   REG32((t) + 0x24)
#define TIM_PSC(t)   REG32((t) + 0x28)
#define TIM_ARR(t)   REG32((t) + 0x2C)
#define TIM_RCR(t)   REG32((t) + 0x30)
#define TIM_CCR1(t)  REG32((t) + 0x34)
#define TIM_BDTR(t)  REG32((t) + 0x44)

#define NVIC_ISER(n) REG32(0xE000E100u + 4u * (n))
#define NVIC_ICER(n) REG32(0xE000E180u + 4u * (n))
#define NVIC_ICPR(n) REG32(0xE000E280u + 4u * (n))
#define NVIC_IPR(i)  (*(volatile uint8_t *)(0xE000E400u + (i)))
#define SYST_CSR     REG32(0xE000E010)
#define SYST_RVR     REG32(0xE000E014)
#define SYST_CVR     REG32(0xE000E018)
#define SCB_AIRCR    REG32(0xE000ED0C)
#define SCB_SHPR3_SYSTICK (*(volatile uint8_t *)0xE000ED23u)

#define DEMCR        REG32(0xE000EDFC)
#define DWT_CTRL     REG32(0xE0001000)
#define DWT_CYCCNT   REG32(0xE0001004)         /* CPU cycles */

#define CHIP_UID     ((const uint32_t *)0x1FFFF7E8u)

#define CPU_HZ       72000000u

void clock_pll(uint32_t mul);                    /* startup.c */
static inline void wait_for_interrupt(void) { __asm volatile("wfi" ::: "memory"); }
static inline void irq_off(void) { __asm volatile("cpsid i" ::: "memory"); }
static inline void irq_on(void)  { __asm volatile("cpsie i" ::: "memory"); }

uint32_t millis(void);
