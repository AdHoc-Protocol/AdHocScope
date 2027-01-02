/* The core clock comes from the PLL fed by the crystal ( by the 16 MHz RC when there is none ). The USB takes its
   48 MHz from its own RC, trimmed by the frames of the bus, so the core clock can be changed at any moment without
   the port noticing. The crystal of the board is not assumed: it is measured against the 16 MHz RC. */
#include "chip.h"
#include "clock.h"

uint32_t core_hz = 16000000u;
uint32_t hse_hz;
volatile uint32_t ticks_ms;

void SysTick_Handler(void) { ticks_ms++; }

void delay_us(uint32_t us) {
    const uint32_t from = DWT_CYCCNT, n = us * (core_hz / 1000000u);
    while (DWT_CYCCNT - from < n) { }
}

/* The system clock to one of: 1 - HSI16, 2 - HSE, 3 - PLL. */
static void system_clock(uint32_t source) {
    RCC_CFGR = (RCC_CFGR & ~3u) | source;
    while (((RCC_CFGR >> 2) & 3u) != source) { }
}

/* The crystal against the RC: TIM17 counts the RC and captures every eighth edge of the crystal / 32, so 64 captures
   are 16384 cycles of the crystal, about 2 ms on an 8 MHz one. The core stays on the RC meanwhile. */
#define TIM17_CR1    REG32(0x40014800)
#define TIM17_SR     REG32(0x40014810)
#define TIM17_CCMR1  REG32(0x40014818)
#define TIM17_CCER   REG32(0x40014820)
#define TIM17_CCR1   REG32(0x40014834)
#define TIM17_TISEL  REG32(0x4001485C)
#define TIM17_OR1    REG32(0x40014868)
#define WAIT_MOST    1000000u                /* core clocks: a part that does not answer must not hold the start */

static uint32_t measure_hse(void) {
    RCC_CR |= 1u << 16;                                     /* HSEON */
    for (uint32_t i = 0; !(RCC_CR & (1u << 17)); i++) if (i > WAIT_MOST) { RCC_CR &= ~(1u << 16); return 0; }
    RCC_APB2ENR |= 1u << 18;                                /* TIM17 */
    (void)RCC_APB2ENR;
    TIM17_OR1 = 1u;                                         /* the crystal / 32 ... */
    TIM17_TISEL = 3u;                                       /* ... is what channel 1 captures */
    TIM17_CCMR1 = 1u | 3u << 2;
    TIM17_CCER = 1u;
    TIM17_CR1 = 1u;
    uint32_t total = 0, last = 0, khz = 0;
    for (uint32_t i = 0; i <= 64u; i++) {                   /* the first capture only starts the count */
        const uint32_t from = DWT_CYCCNT;
        while (!(TIM17_SR & 2u) && DWT_CYCCNT - from < WAIT_MOST) { }
        if (!(TIM17_SR & 2u)) { total = 0; break; }
        const uint32_t at = TIM17_CCR1;
        if (i) total += (at - last) & 0xFFFFu;
        last = at;
    }
    TIM17_CR1 = 0;
    TIM17_CCER = 0;
    RCC_APB2ENR &= ~(1u << 18);
    if (total) khz = 16000u * 256u * 64u / total;
    static const uint16_t crystals[] = {8000, 12000, 16000, 24000, 25000, 26000, 32000, 48000};
    for (uint32_t i = 0; i < sizeof crystals / sizeof *crystals; i++) {
        const uint32_t c = crystals[i];
        if (khz > c - c / 40u && khz < c + c / 40u) return c * 1000u;
    }
    return 0;
}

/* The PLL: its input 4 MHz ( or as near as the crystal allows ), the output VCO / 2. */
static void pll_set(uint32_t mhz) {
    const uint32_t source = hse_hz ? 3u : 2u;               /* HSE or HSI16 */
    const uint32_t input = hse_hz ? hse_hz : 16000000u;
    uint32_t m = input / 4000000u, n;
    if (m == 0) m = 1;
    n = (uint32_t)(((uint64_t)mhz * 2000000u * m + input / 2u) / input);
    RCC_CR &= ~(1u << 24);
    while (RCC_CR & (1u << 25)) { }
    /* source, M, N, R = 2; P and Q off */
    RCC_PLLCFGR = source | (m - 1u) << 4 | n << 8 | 1u << 24;
    RCC_CR |= 1u << 24;
    for (uint32_t i = 0; !(RCC_CR & (1u << 25)); i++)
        if (mhz > 170u && i > WAIT_MOST) { pll_set(170u); return; }   /* an overclock the chip does not take */
    core_hz = input / m * n / 2u;
}

void clock_set(uint32_t profile) {
    const clock_profile_t *p = &clock_profiles[profile < CLOCK_PROFILES ? profile : CLOCK_RATED];
    irq_off();
    const uint32_t wait = p->latency > (FLASH_ACR & 15u) ? p->latency : FLASH_ACR & 15u;
    FLASH_ACR = (FLASH_ACR & ~15u) | wait;                  /* the slower of both while the clock moves */
    system_clock(1);
    core_hz = 16000000u;
    pll_set(p->core_hz / 1000000u);
    RCC_CFGR = (RCC_CFGR & ~(0xFu << 4)) | 8u << 4;         /* AHB / 2 on the way up, as above 150 MHz it must be */
    system_clock(3);
    for (volatile int i = 0; i < 200; i++) { }
    RCC_CFGR &= ~(0xFu << 4);
    FLASH_ACR = (FLASH_ACR & ~15u) | p->latency;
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
    FLASH_ACR = 4u | 1u << 8 | 1u << 9 | 1u << 10 | 1u << 18; /* prefetch, both caches; bit 18: SWD stays on */
    hse_hz = measure_hse();
    RCC_CRRCR |= 1u;                                        /* HSI48 for the USB */
    while (!(RCC_CRRCR & 2u)) { }
    RCC_CCIPR &= ~(3u << 26);                               /* CLK48 = HSI48 */
    RCC_APB1ENR1 |= 1u << 8;                                /* CRS: HSI48 is trimmed by the frames of the bus */
    (void)RCC_APB1ENR1;
    CRS_CR |= 1u << 5 | 1u << 6;                            /* autotrim, on */
    clock_set(CLOCK_RATED);
    SCB_SHPR3_SYSTICK = 0x40;
    SYST_CSR = 7u;
}
