/* The core clock comes from the PLL fed by the 8 MHz crystal ( by the 16 MHz RC when the crystal does not start ).
   The USB takes its 48 MHz from its own RC, trimmed by the frames of the bus, so the core clock can be changed at any
   moment without the port noticing. */
#include "chip.h"
#include "board.h"
#include "clock.h"

uint32_t core_hz = 16000000u;
uint32_t hse_hz;
volatile uint32_t ticks_ms;

void SysTick_Handler(void) { ticks_ms++; }

void delay_us(uint32_t us) {
    const uint32_t from = DWT_CYCCNT, n = us * (core_hz / 1000000u);
    while (DWT_CYCCNT - from < n) { }
}

/* The system clock to one of: 1 - HSI16, 3 - PLL. */
static void system_clock(uint32_t source) {
    RCC_CFGR = (RCC_CFGR & ~3u) | source;
    while (((RCC_CFGR >> 2) & 3u) != source) { }
}

#define WAIT_MOST 1000000u                   /* core clocks: a part that does not answer must not hold the start */

/* The crystal against the RC: TIM17 counts the RC and captures every eighth edge of the crystal / 32, so 64 captures
   are 16384 cycles of the crystal, about 2 ms. The core stays on the RC meanwhile. */
static uint32_t measure_hse(void) {
    RCC_CR |= 1u << 16;                                     /* HSEON */
    for (uint32_t i = 0; !(RCC_CR & (1u << 17)); i++) if (i > WAIT_MOST) { RCC_CR &= ~(1u << 16); return 0; }
    RCC_APB2ENR |= 1u << 18;                                /* TIM17 */
    (void)RCC_APB2ENR;
    TIM_OR1(TIM17) = 1u;                                    /* the crystal / 32 ... */
    TIM_TISEL(TIM17) = 3u;                                  /* ... is what channel 1 captures */
    TIM_CCMR1(TIM17) = 1u | 3u << 2;
    TIM_CCER(TIM17) = 1u;
    TIM_CR1(TIM17) = 1u;
    uint32_t total = 0, last = 0, hz = 0;
    for (uint32_t i = 0; i <= 64u; i++) {                   /* the first capture only starts the count */
        const uint32_t from = DWT_CYCCNT;
        while (!(TIM_SR(TIM17) & 2u) && DWT_CYCCNT - from < WAIT_MOST) { }
        if (!(TIM_SR(TIM17) & 2u)) { total = 0; break; }
        const uint32_t at = TIM_CCR1(TIM17);
        if (i) total += (at - last) & 0xFFFFu;
        last = at;
    }
    TIM_CR1(TIM17) = 0;
    TIM_CCER(TIM17) = 0;
    RCC_APB2ENR &= ~(1u << 18);
    if (total) hz = (uint32_t)(16000000ull * 16384u / total);
    return hz > HSE_HZ - HSE_HZ / 40u && hz < HSE_HZ + HSE_HZ / 40u ? HSE_HZ : 0;
}

/* The PLL: its input 4 MHz, VCO = 2 * core, "R" = VCO / 2 is the core clock. */
static void pll_set(uint32_t mhz) {
    const uint32_t source = hse_hz ? 3u : 2u;               /* HSE or HSI16 */
    const uint32_t m = hse_hz ? 2u : 4u;                    /* 8 / 2, 16 / 4 */
    const uint32_t n = mhz / 2u;                            /* 4 MHz * n / 2 */
    RCC_CR &= ~(1u << 24);
    while (RCC_CR & (1u << 25)) { }
    /* source, M, N; R = 2; "P" = VCO / 7 for the converters when they are clocked apart from the core */
    RCC_PLLCFGR = source | (m - 1u) << 4 | n << 8 | 1u << 16 | 7u << 27 | 1u << 24;
    RCC_CR |= 1u << 24;
    for (uint32_t i = 0; !(RCC_CR & (1u << 25)); i++)
        if (mhz > 170u && i > WAIT_MOST) { pll_set(170u); return; }   /* an overclock the chip does not take */
    core_hz = n * 2000000u;
}

void clock_set(uint32_t mhz) {
    const uint32_t latency = mhz > 170u ? 8u : (mhz > 136u ? 4u : (mhz - 1u) / 34u);
    irq_off();
    const uint32_t wait = latency > (FLASH_ACR & 15u) ? latency : FLASH_ACR & 15u;
    FLASH_ACR = (FLASH_ACR & ~15u) | wait;                  /* the slower of both while the clock moves */
    system_clock(1);
    core_hz = 16000000u;
    pll_set(mhz);
    RCC_CFGR = (RCC_CFGR & ~(0xFu << 4)) | 8u << 4;         /* AHB / 2 on the way up, as above 150 MHz it must be */
    system_clock(3);
    for (volatile int i = 0; i < 200; i++) { }
    RCC_CFGR &= ~(0xFu << 4);
    FLASH_ACR = (FLASH_ACR & ~15u) | latency;
    SYST_RVR = core_hz / 1000u - 1u;
    SYST_CVR = 0;
    irq_on();
}

void clock_init(void) {
    DEMCR |= 1u << 24;                                      /* the cycle counter */
    DWT_CTRL |= 1u;
    RCC_APB1ENR1 |= 1u << 28;                               /* PWR */
    (void)RCC_APB1ENR1;
    PWR_CR1 = (PWR_CR1 & ~(3u << 9)) | 1u << 9;             /* voltage range 1 */
    PWR_CR5 &= ~(1u << 8);                                  /* boost: above 150 MHz */
    PWR_CR3 |= 1u << 14;                                    /* no USB-C "dead battery" pull-downs on PB4 and PB6 */
    FLASH_ACR = 4u | 1u << 8 | 1u << 9 | 1u << 10 | 1u << 18; /* prefetch, both caches; bit 18: SWD stays on */
    hse_hz = measure_hse();
    RCC_CRRCR |= 1u;                                        /* HSI48 for the USB */
    while (!(RCC_CRRCR & 2u)) { }
    RCC_CCIPR &= ~(3u << 26);                               /* CLK48 = HSI48 */
    RCC_APB1ENR1 |= 1u << 8;                                /* CRS: HSI48 is trimmed by the frames of the bus */
    (void)RCC_APB1ENR1;
    CRS_CR |= 1u << 5 | 1u << 6;                            /* autotrim, on */
    clock_set(170u);
    SCB_SHPR3_SYSTICK = 0x40;
    SYST_CSR = 7u;
}
