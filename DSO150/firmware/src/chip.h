/* The registers of the STM32F103 ( GD32F303, CH32F103 ) this firmware uses, and only those. */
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
#define PIN_PULLED     0x8u      /* up or down: the bit of ODR says which */
#define PIN_OUT        0x3u      /* push-pull, 50 MHz */
#define PIN_OPEN_DRAIN 0x7u
#define PIN_AF         0xBu      /* alternate function push-pull, 50 MHz */

static inline void pin_mode(uint32_t port, int pin, uint32_t mode) {
    volatile uint32_t *cr = pin < 8 ? &GPIO_CRL(port) : &GPIO_CRH(port);
    int shift = (pin & 7) * 4;
    *cr = (*cr & ~(0xFu << shift)) | (mode << shift);
}
static inline void pin_set(uint32_t port, int pin, int on) { GPIO_BSRR(port) = on ? 1u << pin : 1u << (pin + 16); }
static inline int  pin_read(uint32_t port, int pin) { return (GPIO_IDR(port) >> pin) & 1u; }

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

#define DMA1_ISR     REG32(0x40020000)
#define DMA1_IFCR    REG32(0x40020004)
#define DMA_CCR(n)   REG32(0x40020008 + 20u * ((n) - 1))
#define DMA_CNDTR(n) REG32(0x4002000C + 20u * ((n) - 1))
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

#define USART1       0x40013800u
#define USART_SR     REG32(USART1 + 0x00)
#define USART_DR     REG32(USART1 + 0x04)
#define USART_BRR    REG32(USART1 + 0x08)
#define USART_CR1    REG32(USART1 + 0x0C)
#define USART_CR2    REG32(USART1 + 0x10)
#define USART_CR3    REG32(USART1 + 0x14)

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

static inline void wait_for_interrupt(void) { __asm volatile("wfi" ::: "memory"); }
static inline void irq_off(void) { __asm volatile("cpsid i" ::: "memory"); }
static inline void irq_on(void)  { __asm volatile("cpsie i" ::: "memory"); }
static inline void delay_us(uint32_t us) {
    const uint32_t from = DWT_CYCCNT;
    while (DWT_CYCCNT - from < us * (CPU_HZ / 1000000u)) { }
}
void restart(void) __attribute__((noreturn));      /* startup.c */

uint32_t millis(void);
