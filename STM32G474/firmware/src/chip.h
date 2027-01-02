/* The registers of the STM32G474 this firmware uses, and only those. */
#pragma once
#include <stdint.h>

#define REG32(a) (*(volatile uint32_t *)(a))
#define REG16(a) (*(volatile uint16_t *)(a))
#define REG8(a)  (*(volatile uint8_t *)(a))

/* ------------------------------------------------------------------ reset and clocks */
#define RCC_CR        REG32(0x40021000)
#define RCC_CFGR      REG32(0x40021008)
#define RCC_PLLCFGR   REG32(0x4002100C)
#define RCC_AHB1RSTR  REG32(0x40021028)
#define RCC_AHB2RSTR  REG32(0x4002102C)
#define RCC_APB1RSTR1 REG32(0x40021038)
#define RCC_APB2RSTR  REG32(0x40021040)
#define RCC_AHB1ENR   REG32(0x40021048)
#define RCC_AHB2ENR   REG32(0x4002104C)
#define RCC_APB1ENR1  REG32(0x40021058)
#define RCC_APB2ENR   REG32(0x40021060)
#define RCC_CCIPR     REG32(0x40021088)
#define RCC_CRRCR     REG32(0x40021098)

#define PWR_CR1       REG32(0x40007000)
#define PWR_CR3       REG32(0x40007008)
#define PWR_CR5       REG32(0x40007080)

#define FLASH_ACR     REG32(0x40022000)
#define FLASH_KEYR    REG32(0x40022008)
#define FLASH_SR      REG32(0x40022010)
#define FLASH_CR      REG32(0x40022014)

#define CRS_CR        REG32(0x40002000)

#define SYSCFG_MEMRMP   REG32(0x40010000)
#define SYSCFG_EXTICR(n) REG32(0x40010008 + 4u * (n))   /* lines 4n .. 4n+3 */
#define EXTI_IMR1     REG32(0x40010400)
#define EXTI_RTSR1    REG32(0x40010408)
#define EXTI_FTSR1    REG32(0x4001040C)
#define EXTI_PR1      REG32(0x40010414)

/* ------------------------------------------------------------------ the core */
#define SCB_VTOR      REG32(0xE000ED08)
#define SCB_AIRCR     REG32(0xE000ED0C)
#define SCB_CPACR     REG32(0xE000ED88)
#define SCB_SHPR3_SYSTICK REG8(0xE000ED23)
#define NVIC_ISER(n)  REG32(0xE000E100u + 4u * (n))
#define NVIC_ICER(n)  REG32(0xE000E180u + 4u * (n))
#define NVIC_ICPR(n)  REG32(0xE000E280u + 4u * (n))
#define NVIC_IPR(i)   REG8(0xE000E400u + (i))
#define SYST_CSR      REG32(0xE000E010)
#define SYST_RVR      REG32(0xE000E014)
#define SYST_CVR      REG32(0xE000E018)
#define DEMCR         REG32(0xE000EDFC)
#define DWT_CTRL      REG32(0xE0001000)
#define DWT_CYCCNT    REG32(0xE0001004)

#define IRQ_EXTI0     6      /* .. EXTI4 = 10 */
#define IRQ_DMA1_CH1  11     /* .. CH7 = 17 */
#define IRQ_USB_LP    20
#define IRQ_EXTI9_5   23
#define IRQ_ADC1_2    18
#define IRQ_EXTI15_10 40
#define IRQ_ADC3      47
#define IRQ_TIM5      50
#define IRQ_ADC4      61
#define IRQ_ADC5      62

static inline void nvic_enable(int n)  { NVIC_ISER(n >> 5) = 1u << (n & 31); }
static inline void nvic_disable(int n) { NVIC_ICER(n >> 5) = 1u << (n & 31); __asm volatile("dsb; isb"); }
static inline void nvic_priority(int n, uint32_t p) { NVIC_IPR(n) = (uint8_t)p; }
static inline void irq_off(void) { __asm volatile("cpsid i" ::: "memory"); }
static inline void irq_on(void)  { __asm volatile("cpsie i" ::: "memory"); }
static inline void barrier(void) { __asm volatile("dsb" ::: "memory"); }

/* ------------------------------------------------------------------ pins */
#define GPIOA 0x48000000u
#define GPIOB 0x48000400u
#define GPIOC 0x48000800u
#define GPIO_MODER(p)   REG32((p) + 0x00)
#define GPIO_OSPEEDR(p) REG32((p) + 0x08)
#define GPIO_PUPDR(p)   REG32((p) + 0x0C)
#define GPIO_IDR(p)     REG32((p) + 0x10)
#define GPIO_BSRR(p)    REG32((p) + 0x18)
#define GPIO_AFR(p, n)  REG32((p) + 0x20 + 4u * (n))

enum { PIN_INPUT = 0, PIN_OUTPUT = 1, PIN_ALTERNATE = 2, PIN_ANALOG = 3 };

static inline void pin_mode(uint32_t port, int pin, uint32_t mode) {
    GPIO_MODER(port) = (GPIO_MODER(port) & ~(3u << (2 * pin))) | mode << (2 * pin);
}
static inline void pin_alternate(uint32_t port, int pin, uint32_t af) {
    GPIO_AFR(port, pin >> 3) = (GPIO_AFR(port, pin >> 3) & ~(15u << (4 * (pin & 7)))) | af << (4 * (pin & 7));
    GPIO_OSPEEDR(port) |= 3u << (2 * pin);
    pin_mode(port, pin, PIN_ALTERNATE);
}

/* ------------------------------------------------------------------ DMA */
#define DMA1 0x40020000u
#define DMA2 0x40020400u
#define DMA_ISR(d)     REG32((d) + 0x00)
#define DMA_IFCR(d)    REG32((d) + 0x04)
#define DMA_CCR(d, n)   REG32((d) + 0x08 + 20u * ((n) - 1))
#define DMA_CNDTR(d, n) REG32((d) + 0x0C + 20u * ((n) - 1))
#define DMA_CPAR(d, n)  REG32((d) + 0x10 + 20u * ((n) - 1))
#define DMA_CMAR(d, n)  REG32((d) + 0x14 + 20u * ((n) - 1))
#define DMAMUX_CCR(ch)  REG32(0x40020800u + 4u * (ch))   /* 0..7 - DMA1, 8..15 - DMA2 */

#define DMA_EN       (1u << 0)
#define DMA_TCIE     (1u << 1)
#define DMA_HTIE     (1u << 2)
#define DMA_DIR_FROM_MEMORY (1u << 4)
#define DMA_CIRC     (1u << 5)
#define DMA_MINC     (1u << 7)
#define DMA_PSIZE_16 (1u << 8)
#define DMA_PSIZE_32 (2u << 8)
#define DMA_MSIZE_16 (1u << 10)
#define DMA_PL_HIGH  (2u << 12)
#define DMA_PL_TOP   (3u << 12)

#define DMAREQ_ADC1   5
#define DMAREQ_TIM7_UP 9
#define DMAREQ_ADC2   36
#define DMAREQ_ADC3   37
#define DMAREQ_ADC4   38
#define DMAREQ_ADC5   39
#define DMAREQ_TIM8_UP 53

/* ------------------------------------------------------------------ converters */
#define ADC1 0x50000000u
#define ADC2 0x50000100u
#define ADC3 0x50000400u
#define ADC4 0x50000500u
#define ADC5 0x50000600u
#define ADC12_CCR  REG32(0x50000308u)
#define ADC345_CCR REG32(0x50000708u)
#define ADC_ISR(a)   REG32((a) + 0x00)
#define ADC_IER(a)   REG32((a) + 0x04)
#define ADC_CR(a)    REG32((a) + 0x08)
#define ADC_CFGR(a)  REG32((a) + 0x0C)
#define ADC_CFGR2(a) REG32((a) + 0x10)
#define ADC_SMPR1(a) REG32((a) + 0x14)
#define ADC_SMPR2(a) REG32((a) + 0x18)
#define ADC_TR1(a)   REG32((a) + 0x20)
#define ADC_SQR1(a)  REG32((a) + 0x30)
#define ADC_SQR2(a)  REG32((a) + 0x34)
#define ADC_SQR3(a)  REG32((a) + 0x38)
#define ADC_SQR4(a)  REG32((a) + 0x3C)
#define ADC_DR(a)    REG32((a) + 0x40)

#define ADC_CR_ADEN     (1u << 0)
#define ADC_CR_ADDIS    (1u << 1)
#define ADC_CR_ADSTART  (1u << 2)
#define ADC_CR_ADSTP    (1u << 4)
#define ADC_CR_ADVREGEN (1u << 28)
#define ADC_CR_ADCAL    (1u << 31)
#define ADC_CFGR_DMAEN  (1u << 0)
#define ADC_CFGR_DMACFG (1u << 1)
#define ADC_CFGR_OVRMOD (1u << 12)
#define ADC_CFGR_CONT   (1u << 13)
#define ADC_CFGR_RISING (1u << 10)
#define ADC_CFGR_EXTSEL(n) ((uint32_t)(n) << 5)
#define ADC_CCR_CKMODE(n)  ((uint32_t)(n) << 16)     /* 2: HCLK / 2, 3: HCLK / 4 */
#define ADC_CCR_VREFEN  (1u << 22)
#define ADC_SMPPLUS     (1u << 31)
#define ADC_CFGR_AWD1SGL (1u << 22)
#define ADC_CFGR_AWD1EN  (1u << 23)
#define ADC_CFGR_AWD1CH(n) ((uint32_t)(n) << 26)
#define ADC_ISR_AWD1    (1u << 7)                    /* also the enable bit in ADC_IER */

/* EXTSEL of the triggers used here */
#define EXT_TIM1_CC1   0     /* ADC1, ADC2 only */
#define EXT_TIM1_CC2   1     /* ADC1, ADC2 only */
#define EXT_TIM1_CC3   2
#define EXT_TIM1_TRGO  9
#define EXT_TIM1_TRGO2 10
#define EXT_TIM6_TRGO  13

/* ------------------------------------------------------------------ comparators, amplifiers, converters to voltage */
#define COMP_CSR(n)  REG32(0x40010200u + 4u * ((n) - 1))
#define OPAMP_CSR(n) REG32(0x40010300u + 4u * ((n) - 1))
#define OPAMP_EN        (1u << 0)
#define OPAMP_VP_DAC    (3u << 2)
#define OPAMP_VM_PGA    (2u << 5)
#define OPAMP_VM_FOLLOW (3u << 5)
#define OPAMP_FAST      (1u << 7)
#define OPAMP_INTERNAL  (1u << 8)                    /* the output goes to a converter inside, not to the pin */
#define OPAMP_GAIN(g)   ((uint32_t)(g) << 14)         /* 0 .. 5: 2, 4, 8, 16, 32, 64 */

#define DAC1 0x50000800u
#define DAC2 0x50000C00u
#define DAC3 0x50001000u
#define DAC4 0x50001400u
#define DAC_CR(d)    REG32((d) + 0x00)
#define DAC_DHR1(d)  REG32((d) + 0x08)
#define DAC_DHR2(d)  REG32((d) + 0x14)
#define DAC_MCR(d)   REG32((d) + 0x3C)

/* ------------------------------------------------------------------ timers */
#define TIM1 0x40012C00u
#define TIM2 0x40000000u
#define TIM5 0x40000C00u
#define TIM6 0x40001000u
#define TIM7 0x40001400u
#define TIM8 0x40013400u
#define TIM_CR1(t)   REG32((t) + 0x00)
#define TIM_CR2(t)   REG32((t) + 0x04)
#define TIM_DIER(t)  REG32((t) + 0x0C)
#define TIM_SR(t)    REG32((t) + 0x10)
#define TIM_EGR(t)   REG32((t) + 0x14)
#define TIM_CCMR1(t) REG32((t) + 0x18)
#define TIM_CCMR2(t) REG32((t) + 0x1C)
#define TIM_CCER(t)  REG32((t) + 0x20)
#define TIM_CNT(t)   REG32((t) + 0x24)
#define TIM_PSC(t)   REG32((t) + 0x28)
#define TIM_ARR(t)   REG32((t) + 0x2C)
#define TIM_CCR1(t)  REG32((t) + 0x34)
#define TIM_CCR2(t)  REG32((t) + 0x38)
#define TIM_CCR3(t)  REG32((t) + 0x3C)
#define TIM_CCR4(t)  REG32((t) + 0x40)
#define TIM_BDTR(t)  REG32((t) + 0x44)
#define TIM_CCR5(t)  REG32((t) + 0x48)
#define TIM_CCMR3(t) REG32((t) + 0x50)
#define TIM_TISEL(t) REG32((t) + 0x5C)

/* ------------------------------------------------------------------ calculators */
#define CORDIC_CSR   REG32(0x40020C00)
#define CORDIC_WDATA REG32(0x40020C04)
#define CORDIC_RDATA REG32(0x40020C08)

#define CHIP_UID      ((const uint32_t *)0x1FFF7590u)
#define VREFINT_CAL   REG16(0x1FFF75AAu)            /* the reading of the reference at VDDA = 3.0 V */

#define BOOTLOADER_BASE 0x1FFF0000u
#define BOOTLOADER_WORD 0xB00710ADu

/* The code that has to keep up with the converters runs from the core-coupled memory. */
#define RAMFUNC __attribute__((section(".ramfunc"), noinline))
