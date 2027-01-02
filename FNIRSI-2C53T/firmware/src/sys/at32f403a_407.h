/*
 * The AT32F403A of this instrument: the core, the registers and the few peripheral functions the firmware uses.
 * Stands in for the vendor's device support, peripheral library and CMSIS core headers; the names are theirs, so the
 * code of the instrument reads as before. Only what is used is here.
 */
#ifndef AT32F403A_407_H
#define AT32F403A_407_H

#include <stdint.h>

#define __I  volatile const
#define __IO volatile
#define __O  volatile

typedef enum { FALSE = 0, TRUE = 1 } confirm_state;
typedef enum { RESET = 0, SET = 1 } flag_status;
typedef enum { ERROR = 0, SUCCESS = 1 } error_status;

/* ─── Core ──────────────────────────────────────────────────────── */

static inline void __NOP(void) { __asm volatile ("nop"); }
static inline void __DSB(void) { __asm volatile ("dsb" ::: "memory"); }
static inline void __ISB(void) { __asm volatile ("isb" ::: "memory"); }
static inline void __DMB(void) { __asm volatile ("dmb" ::: "memory"); }
static inline void __WFI(void) { __asm volatile ("wfi"); }
static inline void __disable_irq(void) { __asm volatile ("cpsid i" ::: "memory"); }
static inline void __enable_irq(void) { __asm volatile ("cpsie i" ::: "memory"); }
static inline void __set_CONTROL(uint32_t v) { __asm volatile ("msr control, %0" :: "r" (v) : "memory"); }
static inline void __set_MSP(uint32_t v) { __asm volatile ("msr msp, %0" :: "r" (v) : "memory"); }

static inline uint32_t __get_PRIMASK(void) { uint32_t v; __asm volatile ("mrs %0, primask" : "=r" (v)); return v; }
static inline void __set_PRIMASK(uint32_t v) { __asm volatile ("msr primask, %0" :: "r" (v) : "memory"); }
static inline void __set_BASEPRI(uint32_t v) { __asm volatile ("msr basepri, %0" :: "r" (v) : "memory"); }

typedef struct {
    __IO uint32_t ISER[8]; uint32_t r0[24];
    __IO uint32_t ICER[8]; uint32_t r1[24];
    __IO uint32_t ISPR[8]; uint32_t r2[24];
    __IO uint32_t ICPR[8]; uint32_t r3[24];
    __IO uint32_t IABR[8]; uint32_t r4[56];
    __IO uint8_t  IP[240];
} NVIC_Type;

typedef struct {
    __I  uint32_t CPUID;
    __IO uint32_t ICSR, VTOR, AIRCR, SCR, CCR;
    __IO uint8_t  SHP[12];
    __IO uint32_t SHCSR, CFSR, HFSR, DFSR, MMFAR, BFAR, AFSR;
} SCB_Type;

typedef struct { __IO uint32_t CTRL, LOAD, VAL; __I uint32_t CALIB; } SysTick_Type;
typedef struct { __IO uint32_t DHCSR, DCRSR, DCRDR, DEMCR; } CoreDebug_Type;
typedef struct { __IO uint32_t CTRL, CYCCNT; } DWT_Type;

#define NVIC      ((NVIC_Type *)0xE000E100u)
#define SCB       ((SCB_Type *)0xE000ED00u)
#define SysTick   ((SysTick_Type *)0xE000E010u)
#define CoreDebug ((CoreDebug_Type *)0xE000EDF0u)
#define DWT       ((DWT_Type *)0xE0001000u)

#define __NVIC_PRIO_BITS 4u

#define SCB_ICSR_PENDSVCLR_Msk        (1u << 27)
#define SCB_ICSR_PENDSVSET_Msk        (1u << 28)
#define SCB_ICSR_PENDSTCLR_Msk        (1u << 25)
#define SCB_SHCSR_MEMFAULTENA_Msk     (1u << 16)
#define SCB_SHCSR_BUSFAULTENA_Msk     (1u << 17)
#define SCB_SHCSR_USGFAULTENA_Msk     (1u << 18)
#define SysTick_CTRL_ENABLE_Msk       (1u << 0)
#define SysTick_CTRL_TICKINT_Msk      (1u << 1)
#define SysTick_CTRL_CLKSOURCE_Msk    (1u << 2)
#define SysTick_CTRL_COUNTFLAG_Msk    (1u << 16)
#define CoreDebug_DEMCR_TRCENA_Msk    (1u << 24)
#define DWT_CTRL_CYCCNTENA_Msk        (1u << 0)

typedef enum {
    EXINT0_IRQn = 6, EXINT3_IRQn = 9, USBFS_L_CAN1_RX0_IRQn = 20, TMR3_GLOBAL_IRQn = 29, USART2_IRQn = 38,
    SPI3_I2S3EXT_IRQn = 51, TMR7_GLOBAL_IRQn = 55,
} IRQn_Type;

static inline void NVIC_EnableIRQ(IRQn_Type n) { NVIC->ISER[(uint32_t)n >> 5] = 1u << ((uint32_t)n & 31u); }
static inline void NVIC_DisableIRQ(IRQn_Type n)
{
    NVIC->ICER[(uint32_t)n >> 5] = 1u << ((uint32_t)n & 31u);
    __DSB();
    __ISB();
}
static inline void NVIC_SetPriority(IRQn_Type n, uint32_t priority) { NVIC->IP[(uint32_t)n] = (uint8_t)(priority << (8u - __NVIC_PRIO_BITS)); }
__attribute__((noreturn)) static inline void NVIC_SystemReset(void)
{
    __DSB();
    SCB->AIRCR = 0x05FA0000u | (SCB->AIRCR & 0x700u) | 4u;
    for (;;) { }
}

static inline void nvic_irq_enable(IRQn_Type n, uint32_t preempt, uint32_t sub)
{
    (void)sub;                                  /* all four bits are the preemption priority */
    NVIC_SetPriority(n, preempt);
    NVIC_EnableIRQ(n);
}
static inline void nvic_irq_disable(IRQn_Type n) { NVIC_DisableIRQ(n); }

/* ─── Memory map ────────────────────────────────────────────────── */

#define FLASH_BASE 0x08000000u
#define SRAM_BASE  0x20000000u

/* ─── Clock and reset ───────────────────────────────────────────── */

typedef struct {
    __IO uint32_t ctrl;                                                     /* 0x00 */
    union {
        __IO uint32_t cfg;                                                  /* 0x04 */
        struct { __IO uint32_t sclksel:2, sclksts:2, ahbdiv:4, apb1div:3, apb2div:3, adcdiv_l:2, rest:16; } cfg_bit;
    };
    __IO uint32_t clkint, apb2rst, apb1rst, ahben, apb2en, apb1en, bpdc;    /* 0x08 .. 0x20 */
    union {
        __IO uint32_t ctrlsts;                                              /* 0x24 */
        struct { __IO uint32_t licken:1, lickstbl:1, r0:22, rstfc:1, r1:1, nrstf:1, porrstf:1, swrstf:1, wdtrstf:1, wwdtrstf:1, lprstf:1; } ctrlsts_bit;
    };
    __IO uint32_t ahbrst, pll, misc1;                                       /* 0x28 .. 0x30 */
    uint32_t r0[8];
    __IO uint32_t misc3;                                                    /* 0x54 */
    __IO uint32_t intmap;
} crm_type;
#define CRM ((crm_type *)0x40021000u)

/* A peripheral's clock or reset: which of the three registers, and its bit. */
#define CRM_BUS_AHB  0u
#define CRM_BUS_APB2 1u
#define CRM_BUS_APB1 2u
#define CRM_P(bus, bit) (((bus) << 8) | (bit))

typedef enum {
    CRM_DMA1_PERIPH_CLOCK  = CRM_P(CRM_BUS_AHB, 0),   CRM_DMA2_PERIPH_CLOCK  = CRM_P(CRM_BUS_AHB, 1),
    CRM_XMC_PERIPH_CLOCK   = CRM_P(CRM_BUS_AHB, 8),
    CRM_IOMUX_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 0),  CRM_GPIOA_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 2),
    CRM_GPIOB_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 3),  CRM_GPIOC_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 4),
    CRM_GPIOD_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 5),  CRM_GPIOE_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 6),
    CRM_ADC1_PERIPH_CLOCK  = CRM_P(CRM_BUS_APB2, 9),  CRM_TMR11_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 21),
    CRM_TMR10_PERIPH_CLOCK = CRM_P(CRM_BUS_APB2, 20),
    CRM_ACC_PERIPH_CLOCK   = CRM_P(CRM_BUS_APB2, 22),
    CRM_TMR3_PERIPH_CLOCK  = CRM_P(CRM_BUS_APB1, 1),  CRM_TMR7_PERIPH_CLOCK  = CRM_P(CRM_BUS_APB1, 5),
    CRM_TMR13_PERIPH_CLOCK = CRM_P(CRM_BUS_APB1, 7),  CRM_SPI2_PERIPH_CLOCK  = CRM_P(CRM_BUS_APB1, 14),
    CRM_SPI3_PERIPH_CLOCK  = CRM_P(CRM_BUS_APB1, 15), CRM_SPI4_PERIPH_CLOCK  = CRM_P(CRM_BUS_APB1, 16),
    CRM_USART2_PERIPH_CLOCK = CRM_P(CRM_BUS_APB1, 17), CRM_USB_PERIPH_CLOCK  = CRM_P(CRM_BUS_APB1, 23),
    CRM_DAC_PERIPH_CLOCK   = CRM_P(CRM_BUS_APB1, 29),
} crm_periph_clock_type;

typedef enum { CRM_USB_PERIPH_RESET = CRM_P(CRM_BUS_APB1, 23) } crm_periph_reset_type;

static inline void crm_periph_clock_enable(crm_periph_clock_type p, confirm_state on)
{
    __IO uint32_t *r = (p >> 8) == CRM_BUS_AHB ? &CRM->ahben : (p >> 8) == CRM_BUS_APB2 ? &CRM->apb2en : &CRM->apb1en;
    uint32_t bit = 1u << (p & 31u);
    if (on) *r |= bit; else *r &= ~bit;
    (void)*r;                                   /* the write has landed before the peripheral is touched */
}
static inline void crm_periph_reset(crm_periph_reset_type p, confirm_state on)
{
    __IO uint32_t *r = (p >> 8) == CRM_BUS_APB2 ? &CRM->apb2rst : &CRM->apb1rst;
    uint32_t bit = 1u << (p & 31u);
    if (on) *r |= bit; else *r &= ~bit;
}

typedef struct { uint32_t sclk_freq, ahb_freq, apb2_freq, apb1_freq; } crm_clocks_freq_type;
extern unsigned int system_core_clock;
/* The clock tree is one and fixed ( system_clock_config ): 240 MHz core, both peripheral buses at half of it. */
static inline void crm_clocks_freq_get(crm_clocks_freq_type *c)
{
    c->sclk_freq = c->ahb_freq = system_core_clock;
    c->apb1_freq = c->apb2_freq = system_core_clock / 2u;
}

typedef enum { CRM_ADC_DIV_6 = 2 } crm_adc_div_type;
static inline void crm_adc_clock_div_set(crm_adc_div_type d) { CRM->cfg = (CRM->cfg & ~((3u << 14) | (1u << 28))) | ((uint32_t)d << 14); }

void system_clock_config(void);                 /* 240 MHz from the 8 MHz crystal */

/* ─── GPIO ──────────────────────────────────────────────────────── */

typedef struct {
    __IO uint32_t cfglr, cfghr, idt, odt, scr, clr, wpr, hdrv;
} gpio_type;
#define GPIOA ((gpio_type *)0x40010800u)
#define GPIOB ((gpio_type *)0x40010C00u)
#define GPIOC ((gpio_type *)0x40011000u)
#define GPIOD ((gpio_type *)0x40011400u)
#define GPIOE ((gpio_type *)0x40011800u)

#define GPIO_PINS_0  (1u << 0)
#define GPIO_PINS_1  (1u << 1)
#define GPIO_PINS_2  (1u << 2)
#define GPIO_PINS_3  (1u << 3)
#define GPIO_PINS_4  (1u << 4)
#define GPIO_PINS_5  (1u << 5)
#define GPIO_PINS_6  (1u << 6)
#define GPIO_PINS_7  (1u << 7)
#define GPIO_PINS_8  (1u << 8)
#define GPIO_PINS_9  (1u << 9)
#define GPIO_PINS_10 (1u << 10)
#define GPIO_PINS_11 (1u << 11)
#define GPIO_PINS_12 (1u << 12)
#define GPIO_PINS_13 (1u << 13)
#define GPIO_PINS_14 (1u << 14)
#define GPIO_PINS_15 (1u << 15)

typedef enum { GPIO_MODE_INPUT = 0, GPIO_MODE_OUTPUT = 1, GPIO_MODE_MUX = 2, GPIO_MODE_ANALOG = 3 } gpio_mode_type;
typedef enum { GPIO_OUTPUT_PUSH_PULL = 0, GPIO_OUTPUT_OPEN_DRAIN = 1 } gpio_output_type;
typedef enum { GPIO_PULL_NONE = 0, GPIO_PULL_UP = 1, GPIO_PULL_DOWN = 2 } gpio_pull_type;
typedef enum { GPIO_DRIVE_STRENGTH_STRONGER = 1, GPIO_DRIVE_STRENGTH_MODERATE = 2 } gpio_drive_type;

typedef struct {
    uint32_t         gpio_pins;
    gpio_output_type gpio_out_type;
    gpio_pull_type   gpio_pull;
    gpio_mode_type   gpio_mode;
    gpio_drive_type  gpio_drive_strength;
} gpio_init_type;

void gpio_default_para_init(gpio_init_type *s);
void gpio_init(gpio_type *port, const gpio_init_type *s);

/* ─── Pin multiplexer ───────────────────────────────────────────── */

typedef struct {
    __IO uint32_t evtout, remap;                                            /* 0x00 0x04 */
    union { __IO uint32_t exintc1; struct { __IO uint32_t exint0:4, exint1:4, exint2:4, exint3:4, r:16; } exintc1_bit; };
    __IO uint32_t exintc2, exintc3, exintc4;                                /* 0x0C .. 0x14 */
    uint32_t r0;
    __IO uint32_t remap2, remap3, remap4, remap5, remap6, remap7, remap8;   /* 0x1C .. 0x34 */
} iomux_type;
#define IOMUX ((iomux_type *)0x40010000u)

/* The extended remaps the firmware asks for. SPI3: field [27:24] of remap5 ( read back on the instrument as
   0x02000000 ). JTAG: the firmware turns it off itself in `remap` ( SWJ_CFG ); the extended field of remap7 is left
   alone - its place could not be checked here, and the plain register is what every F1-compatible firmware uses. */
typedef enum { SPI3_GMUX_0010, SWJTAG_GMUX_010 } gpio_remap_type;
static inline void gpio_pin_remap_config(gpio_remap_type r, confirm_state on)
{
    if (r == SPI3_GMUX_0010) IOMUX->remap5 = (IOMUX->remap5 & ~(0xFu << 24)) | (on ? 2u << 24 : 0u);
}

/* ─── External interrupt ────────────────────────────────────────── */

typedef struct { __IO uint32_t inten, evten, polcfg1, polcfg2, swtrg, intsts; } exint_type;
#define EXINT ((exint_type *)0x40010400u)

#define EXINT_LINE_0 (1u << 0)
#define EXINT_LINE_3 (1u << 3)
typedef enum { EXINT_LINE_INTERRUPT, EXINT_LINE_EVENT } exint_line_mode_type;
typedef enum { EXINT_TRIGGER_RISING_EDGE, EXINT_TRIGGER_FALLING_EDGE, EXINT_TRIGGER_BOTH_EDGE } exint_polarity_config_type;
typedef struct {
    exint_line_mode_type       line_mode;
    uint32_t                   line_select;
    exint_polarity_config_type line_polarity;
    confirm_state              line_enable;
} exint_init_type;

void exint_default_para_init(exint_init_type *s);
void exint_init(const exint_init_type *s);
static inline void exint_flag_clear(uint32_t lines) { EXINT->intsts = lines; }

/* ─── USART ─────────────────────────────────────────────────────── */

typedef struct { __IO uint32_t sts, dt, baudr, ctrl1, ctrl2, ctrl3, gdiv; } usart_type;
#define USART2 ((usart_type *)0x40004400u)

#define USART_RDBF_FLAG     (1u << 5)
#define USART_TDC_FLAG      (1u << 6)
#define USART_TDBE_FLAG     (1u << 7)

/* ─── SPI ───────────────────────────────────────────────────────── */

typedef struct { __IO uint32_t ctrl1, ctrl2, sts, dt; } spi_type;
#define SPI2_BASE 0x40003800u
#define SPI3_BASE 0x40003C00u
#define SPI4_BASE 0x40004000u
#define SPI2 ((spi_type *)SPI2_BASE)
#define SPI3 ((spi_type *)SPI3_BASE)
#define SPI4 ((spi_type *)SPI4_BASE)

#define SPI_I2S_RDBF_FLAG (1u << 0)
#define SPI_I2S_TDBE_FLAG (1u << 1)

/* ─── Timers ────────────────────────────────────────────────────── */

typedef struct {
    union { __IO uint32_t ctrl1; struct { __IO uint32_t tmren:1, ovfen:1, ovfs:1, ocmen:1, cnt_dir:3, prben:1, r:24; } ctrl1_bit; };
    union { __IO uint32_t ctrl2; struct { __IO uint32_t r0:4, ptos:3, r1:25; } ctrl2_bit; };
    __IO uint32_t stctrl, iden, ists;                                       /* 0x08 .. 0x10 */
    union { __IO uint32_t swevt; struct { __IO uint32_t ovfswtr:1, r:31; } swevt_bit; };
    __IO uint32_t cm1, cm2, cctrl, cval, div, pr, rpr, c1dt, c2dt, c3dt, c4dt, brk; /* 0x18 .. 0x44 */
} tmr_type;
#define TMR3 ((tmr_type *)0x40000400u)
#define TMR7 ((tmr_type *)0x40001400u)
#define TMR10 ((tmr_type *)0x40015000u)

/* ─── DMA ───────────────────────────────────────────────────────── */

typedef struct {
    union { __IO uint32_t ctrl; struct { __IO uint32_t chen:1, r:31; } ctrl_bit; };
    __IO uint32_t dtcnt, paddr, maddr;
} dma_channel_type;
#define DMA_CHANNEL(base, n) ((dma_channel_type *)((base) + 0x08u + 20u * ((n) - 1u)))
#define DMA1_CHANNEL1 DMA_CHANNEL(0x40020000u, 1)
#define DMA1_CHANNEL2 DMA_CHANNEL(0x40020000u, 2)
#define DMA1_CHANNEL3 DMA_CHANNEL(0x40020000u, 3)
#define DMA1_CHANNEL4 DMA_CHANNEL(0x40020000u, 4)
#define DMA1_CHANNEL5 DMA_CHANNEL(0x40020000u, 5)
#define DMA1_CHANNEL6 DMA_CHANNEL(0x40020000u, 6)
#define DMA1_CHANNEL7 DMA_CHANNEL(0x40020000u, 7)
#define DMA2_CHANNEL1 DMA_CHANNEL(0x40020400u, 1)
#define DMA2_CHANNEL2 DMA_CHANNEL(0x40020400u, 2)
#define DMA2_CHANNEL3 DMA_CHANNEL(0x40020400u, 3)
#define DMA2_CHANNEL4 DMA_CHANNEL(0x40020400u, 4)
#define DMA2_CHANNEL5 DMA_CHANNEL(0x40020400u, 5)
#define DMA2_CHANNEL6 DMA_CHANNEL(0x40020400u, 6)
#define DMA2_CHANNEL7 DMA_CHANNEL(0x40020400u, 7)

/* ─── DAC ───────────────────────────────────────────────────────── */

typedef struct { __IO uint32_t ctrl, swtrg, d1dth12r, d1dth12l, d1dth8r, d2dth12r, d2dth12l, d2dth8r; } dac_type;
#define DAC ((dac_type *)0x40007400u)

/* ─── ADC ───────────────────────────────────────────────────────── */

typedef struct {
    __IO uint32_t sts, ctrl1, ctrl2, spt1, spt2;                            /* 0x00 .. 0x10 */
    uint32_t r0[6];
    __IO uint32_t osq1, osq2, osq3, psq;                                    /* 0x2C .. 0x38 */
    __IO uint32_t pdt[4];
    __IO uint32_t odt;                                                      /* 0x4C */
} adc_type;
#define ADC1 ((adc_type *)0x40012400u)

#define ADC_CHANNEL_9     9u
#define ADC_SAMPLETIME_239_5 7u
#define ADC_CCE_FLAG      (1u << 1)
#define ADC_RIGHT_ALIGNMENT 0u
typedef enum { ADC12_ORDINARY_TRIG_SOFTWARE = 7 } adc_ordinary_trig_select_type;
typedef struct {
    confirm_state sequence_mode, repeat_mode;
    uint32_t      data_align;
    uint8_t       ordinary_channel_length;
} adc_base_config_type;

void adc_base_default_para_init(adc_base_config_type *s);
void adc_base_config(adc_type *adc, const adc_base_config_type *s);
void adc_ordinary_channel_set(adc_type *adc, uint32_t channel, uint8_t sequence, uint32_t sample_time);
static inline void adc_ordinary_conversion_trigger_set(adc_type *adc, adc_ordinary_trig_select_type t, confirm_state on)
{
    adc->ctrl2 = (adc->ctrl2 & ~((7u << 17) | (1u << 25) | (1u << 20))) | ((uint32_t)t << 17) | (on ? 1u << 20 : 0u);
}
static inline void adc_enable(adc_type *adc, confirm_state on) { if (on) adc->ctrl2 |= 1u; else adc->ctrl2 &= ~1u; }
static inline void adc_calibration_init(adc_type *adc) { adc->ctrl2 |= 1u << 3; }
static inline flag_status adc_calibration_init_status_get(adc_type *adc) { return adc->ctrl2 & (1u << 3) ? SET : RESET; }
static inline void adc_calibration_start(adc_type *adc) { adc->ctrl2 |= 1u << 2; }
static inline flag_status adc_calibration_status_get(adc_type *adc) { return adc->ctrl2 & (1u << 2) ? SET : RESET; }
static inline void adc_ordinary_software_trigger_enable(adc_type *adc, confirm_state on) { if (on) adc->ctrl2 |= 1u << 22; else adc->ctrl2 &= ~(1u << 22); }
static inline flag_status adc_flag_get(adc_type *adc, uint32_t flag) { return adc->sts & flag ? SET : RESET; }
static inline void adc_flag_clear(adc_type *adc, uint32_t flag) { adc->sts = ~flag; }
static inline uint16_t adc_ordinary_conversion_data_get(adc_type *adc) { return (uint16_t)adc->odt; }

/* ─── Watchdog ──────────────────────────────────────────────────── */

typedef struct { __IO uint32_t cmd, div, rld, sts; } wdt_type;
#define WDT ((wdt_type *)0x40003000u)
typedef enum { WDT_CLK_DIV_64 = 4 } wdt_division_type;

static inline void wdt_register_write_enable(confirm_state on) { WDT->cmd = on ? 0x5555u : 0u; }
static inline void wdt_divider_set(wdt_division_type d) { WDT->div = d; }
static inline void wdt_reload_value_set(uint16_t v) { WDT->rld = v; }
static inline void wdt_counter_reload(void) { WDT->cmd = 0xAAAAu; }
static inline void wdt_enable(void) { WDT->cmd = 0xCCCCu; }

/* ─── Internal flash ────────────────────────────────────────────── */

typedef struct {
    __IO uint32_t psr, unlock, usd_unlock, sts, ctrl, addr;                 /* 0x00 .. 0x14 : bank 1 */
    uint32_t r0;
    __IO uint32_t usd, epps;                                                /* 0x1C 0x20 */
    uint32_t r1[8];
    __IO uint32_t unlock2; uint32_t r2;                                     /* 0x44 */
    __IO uint32_t sts2, ctrl2, addr2;                                       /* 0x4C .. 0x54 : bank 2 */
} flash_type;
#define FLASH ((flash_type *)0x40022000u)

typedef enum { FLASH_OPERATE_BUSY, FLASH_PROGRAM_ERROR, FLASH_EPP_ERROR, FLASH_OPERATE_DONE, FLASH_OPERATE_TIMEOUT } flash_status_type;

void flash_unlock(void);
void flash_lock(void);
flash_status_type flash_sector_erase(uint32_t sector_address);
flash_status_type flash_word_program(uint32_t address, uint32_t data);

/* ─── USB device and the clock trimmer behind it ────────────────── */

typedef struct {
    __IO uint32_t ept[8];                                                   /* 0x00 */
    uint32_t r0[8];
    __IO uint32_t ctrl, intsts, sofrnum, devaddr, buftbl;                   /* 0x40 .. 0x50 */
    uint32_t r1[3];
    __IO uint32_t cfg;                                                      /* 0x60 */
} usbd_type;
#define USB ((usbd_type *)0x40005C00u)

typedef struct { __IO uint32_t sts, ctrl1, ctrl2, c1, c2, c3; } acc_type;
#define ACC ((acc_type *)0x40015800u)

#endif /* AT32F403A_407_H */
