#include "front.h"
#include "chip.h"
#include <string.h>

/* The selector of the gain for each range: the value of PA1 .. PA4. */
static const uint8_t SELECT[FRONT_RANGES] = {1, 12, 14, 15, 8, 13, 11, 4, 6, 7, 0, 5};

/* ---------------------------------------------------------------- the flash page */

/* The last 2 KB: a page of the GD32F303 is that long, those of the STM32F103C8 are 1 KB. */
#define PAGE   0x0800F800u
#define MAGIC  0x31534F44u                               /* "DOS1" */

typedef struct {
    uint32_t   magic;
    settings_t s;
    uint32_t   sum;
} page_t;

_Static_assert(sizeof(page_t) % 2 == 0, "the flash is written by half words");

static uint32_t checksum(const page_t *p) {
    const uint16_t *h = (const uint16_t *)p;
    uint32_t sum = 0x1234;
    for (uint32_t i = 0; i < (sizeof *p - sizeof p->sum) / 2; i++) sum = (sum << 1 | sum >> 31) + h[i];
    return sum;
}

static void flash_wait(void) { while (FLASH_SR & 1u) { } }

int settings_store(void) {
    page_t page = {MAGIC, settings, 0};
    page.sum = checksum(&page);
    FLASH_KEYR = 0x45670123u;
    FLASH_KEYR = 0xCDEF89ABu;
    flash_wait();
    FLASH_CR = 2u;                                       /* page erase */
    FLASH_AR = PAGE;
    FLASH_CR = 2u | (1u << 6);
    flash_wait();
    FLASH_CR = 1u;                                       /* programming */
    const uint16_t *h = (const uint16_t *)&page;
    volatile uint16_t *to = (volatile uint16_t *)PAGE;
    for (uint32_t i = 0; i < sizeof page / 2; i++) {
        to[i] = h[i];
        flash_wait();
    }
    FLASH_CR = 1u << 7;                                  /* lock */
    return memcmp((const void *)PAGE, &page, sizeof page) == 0;
}

static void settings_load(void) {
    const page_t *p = (const page_t *)PAGE;
    if (p->magic == MAGIC && p->sum == checksum(p)) settings = p->s;
    else settings_defaults();
}

/* ---------------------------------------------------------------- converters, one value at a time */

static uint32_t convert(uint32_t adc) {
    const uint32_t on = ADC_CR2_ADON | (ADC_CR2(adc) & ADC_CR2_TSVREFE);
    ADC_CR2(adc) = on;
    delay_us(2);
    ADC_CR2(adc) = on | ADC_CR2_EXTTRIG | ADC_CR2_EXT_SW;
    ADC_CR2(adc) |= ADC_CR2_SWSTART;
    while (!(ADC_SR(adc) & ADC_SR_EOC)) { }
    return ADC_DR(adc);
}

int front_coupling(void) {
#ifdef BOARD_FNIRSI
    const int v = pin_read(GPIOA, 5) + 2 * pin_read(GPIOB, 12);
    return v == 2 ? COUPLING_DC : v == 1 ? COUPLING_AC : COUPLING_GND;
#else
    ADC_CR1(ADC2) = 0;
    ADC_SMPR2(ADC2) = 7u << 15;                          /* channel 5: PA5, the longest sampling */
    ADC_SQR3(ADC2) = 5;
    const uint32_t raw = convert(ADC2);
    ADC_CR2(ADC2) = 0;
    return raw > 3200u ? COUPLING_AC : raw < 1000u ? COUPLING_GND : COUPLING_DC;
#endif
}

static void adc1_alone(void) {
    RCC_CFGR = (RCC_CFGR & ~(3u << 14)) | (2u << 14);    /* 12 MHz */
    ADC_CR1(ADC1) = 0;
}

uint32_t front_average(uint32_t samples) {
    adc1_alone();
    ADC_SMPR2(ADC1) = 5u;                                /* channel 0: 55.5 cycles */
    ADC_SQR3(ADC1) = 0;
    uint32_t sum = 0;
    for (uint32_t i = 0; i < samples; i++) sum += convert(ADC1);
    ADC_CR2(ADC1) = 0;
    return sum * 16u / samples;
}

uint32_t front_vcc_mv(void) {
    adc1_alone();
    ADC_SMPR1(ADC1) = 7u << 21;                          /* channel 17: the internal 1.2 V */
    ADC_SQR3(ADC1) = 17;
    ADC_CR2(ADC1) = ADC_CR2_ADON | ADC_CR2_TSVREFE;
    delay_us(12);
    uint32_t sum = 0;
    for (int i = 0; i < 16; i++) sum += convert(ADC1);
    ADC_CR2(ADC1) = 0;
    return sum ? 1200u * 4095u * 16u / sum : 0;
}

/* ---------------------------------------------------------------- */

void front_range(uint32_t range) {
    const uint32_t v = (uint32_t)SELECT[range < FRONT_RANGES ? range : 0] << 1;
    GPIO_BSRR(GPIOA) = v | (~v & 0x1Eu) << 16;
}

void front_init(void) {
    RCC_APB2ENR |= (1u << 2) | (1u << 3) | (1u << 10);   /* GPIOA, GPIOB, ADC2 */
    for (int i = 1; i <= 4; i++) pin_mode(GPIOA, i, PIN_OUT);
#ifdef BOARD_FNIRSI
    pin_mode(GPIOA, 5, PIN_PULLED); pin_set(GPIOA, 5, 1);
    pin_mode(GPIOB, 12, PIN_PULLED); pin_set(GPIOB, 12, 1);
#else
    pin_mode(GPIOA, 5, PIN_ANALOG);
    pin_mode(GPIOB, 12, PIN_FLOATING);
#endif
    settings_load();
    front_range(0);
}

/* ---------------------------------------------------------------- the test signal: TIM3 channel 2 on PA7 */

static uint64_t made_mhz;

void testsig_set(int on, uint32_t hz, uint32_t duty_permille, int low) {
    RCC_APB1ENR |= 1u << 1;                              /* TIM3 */
#ifndef BOARD_FNIRSI
    if (low) { pin_set(GPIOB, 12, 0); pin_mode(GPIOB, 12, PIN_OPEN_DRAIN); }
    else pin_mode(GPIOB, 12, PIN_FLOATING);
#else
    (void)low;
#endif
    if (!hz) hz = 1;
    const uint32_t n = CPU_HZ / hz;                      /* TIM3 counts at 72 MHz */
    const uint32_t psc = (n + 65535u) / 65536u, arr = n / psc;
    const uint32_t d = psc * arr;                        /* without a 64 bit division */
    made_mhz = (uint64_t)(CPU_HZ / d) * 1000u + (uint32_t)((float)(CPU_HZ % d) * 1000.f / (float)d);
    TIM_CR1(TIM3) = 0;
    if (!on) {
        pin_set(GPIOA, 7, 0);
        pin_mode(GPIOA, 7, PIN_OUT);
        return;
    }
    TIM_PSC(TIM3) = psc - 1;
    TIM_ARR(TIM3) = arr - 1;
    TIM_CCR2(TIM3) = arr * (duty_permille > 1000u ? 1000u : duty_permille) / 1000u;
    TIM_CCMR1(TIM3) = (6u << 12) | (1u << 11);           /* PWM mode 1, preload */
    TIM_CCER(TIM3) = 1u << 4;
    TIM_EGR(TIM3) = 1;
    pin_mode(GPIOA, 7, PIN_AF);
    TIM_CR1(TIM3) = (1u << 7) | 1u;
}

uint64_t testsig_millihertz(void) { return made_mhz; }
