#include "front.h"
#include "chip.h"
#include "acq.h"
#include <stddef.h>
#include <string.h>

#define MAGIC 0x31464C43u            /* "CLF1" */
#define PWM_PERIOD 3600u             /* 20 kHz */

calibration_t cal;
extern const uint32_t _cal_page[];

/* The selector of channel 1 is on PA4 PA5 PA6, of channel 2 on PA7 PB0 PB1; the zero voltages are TIM4 channels 1
   and 2 on PB6 and PB7. */
static const struct { uint32_t port; uint8_t pin; } SELECT[2][3] = {
    {{GPIOA, 4}, {GPIOA, 5}, {GPIOA, 6}},
    {{GPIOA, 7}, {GPIOB, 0}, {GPIOB, 1}},
};

static const uint8_t GAIN[FRONT_RANGES] = {1, 2, 5, 10, 20, 50};

uint32_t front_ranges(void) { return cal.front_end ? FRONT_RANGES : 1; }

uint32_t front_range_mv(uint32_t range) {
    if (!cal.front_end) return 3300;
    return 66330u / GAIN[range < FRONT_RANGES ? range : 0];        /* 3300 mV * 20.1 / gain */
}

void front_set(int channel, uint32_t range, uint32_t offset) {
    if (!cal.front_end || channel < 0 || channel > 1 || range >= FRONT_RANGES) return;
    for (int i = 0; i < 3; i++)
        GPIO_BSRR(SELECT[channel][i].port) = (range >> i) & 1u ? 1u << SELECT[channel][i].pin : 1u << (SELECT[channel][i].pin + 16);
    int32_t z = (int32_t)offset + cal.zero_delta[channel * 8 + (int)range];
    z = z < 0 ? 0 : z > 4095 ? 4095 : z;
    /* at the ADC: 2 Vp - gain * N, and the codes are turned back: a code of 0 V of z means 2 Vp = 3.3 V * (4095 - z) / 4095 */
    uint32_t duty = (uint32_t)(4095 - z) * PWM_PERIOD / 8190u;
    if (channel) TIM_CCR1(TIM4 + 4u) = duty; else TIM_CCR1(TIM4) = duty;
}

void front_apply(void) {
    acq_invert(cal.front_end != 0);
    if (!cal.front_end) {
        TIM_CR1(TIM4) = 0;
        for (int c = 0; c < 2; c++) for (int i = 0; i < 3; i++) pin_mode(SELECT[c][i].port, SELECT[c][i].pin, PIN_FLOATING);
        pin_mode(GPIOB, 6, PIN_FLOATING);
        pin_mode(GPIOB, 7, PIN_FLOATING);
        return;
    }
    for (int c = 0; c < 2; c++) for (int i = 0; i < 3; i++) pin_mode(SELECT[c][i].port, SELECT[c][i].pin, PIN_OUT);
    TIM_PSC(TIM4) = 0;
    TIM_ARR(TIM4) = PWM_PERIOD - 1;
    TIM_CCMR1(TIM4) = (6u << 4) | (1u << 3) | (6u << 12) | (1u << 11);    /* channels 1 and 2: PWM, preload */
    TIM_CCER(TIM4) = 1u | (1u << 4);
    TIM_EGR(TIM4) = 1;
    pin_mode(GPIOB, 6, PIN_AF);
    pin_mode(GPIOB, 7, PIN_AF);
    TIM_CR1(TIM4) = 1;
}

/* Volts from codes as the schematic gives them; a calibration replaces them. */
void front_default_cal(uint32_t front_end) {
    memset(&cal, 0, sizeof cal);
    cal.magic = MAGIC;
    cal.front_end = front_end != 0;
    for (uint32_t c = 0; c < 2; c++)
        for (uint32_t r = 0; r < front_ranges(); r++)
            cal.uv_per_code[c * 8 + r] = (float)front_range_mv(r) * 1000.f / 4095.f;
}

static uint32_t sum(const calibration_t *c) {
    const uint32_t *w = (const uint32_t *)c;
    uint32_t s = 0x5A5A5A5Au;
    for (uint32_t i = 0; i < offsetof(calibration_t, check) / 4; i++) s = (s << 5 | s >> 27) ^ w[i];
    return s;
}

void front_init(void) {
    RCC_APB2ENR |= (1u << 2) | (1u << 3);            /* GPIOA, GPIOB */
    RCC_APB1ENR |= 1u << 2;                          /* TIM4 */
    memcpy(&cal, _cal_page, sizeof cal);
    if (cal.magic != MAGIC || cal.check != sum(&cal)) front_default_cal(0);
    front_apply();
}

static int flash_wait(void) {
    while (FLASH_SR & 1u) { }
    const int ok = !(FLASH_SR & ((1u << 2) | (1u << 4)));
    FLASH_SR = (1u << 2) | (1u << 4) | (1u << 5);
    return ok;
}

int front_store(void) {
    cal.magic = MAGIC;
    cal.check = sum(&cal);
    FLASH_KEYR = 0x45670123u;
    FLASH_KEYR = 0xCDEF89ABu;
    FLASH_CR = 2u;                                   /* erase the page */
    FLASH_AR = (uint32_t)_cal_page;
    FLASH_CR = 2u | (1u << 6);
    int ok = flash_wait();
    FLASH_CR = 1u;                                   /* program */
    const uint16_t *from = (const uint16_t *)&cal;
    volatile uint16_t *to = (volatile uint16_t *)(uintptr_t)_cal_page;
    for (uint32_t i = 0; ok && i < sizeof cal / 2; i++) { to[i] = from[i]; ok = flash_wait(); }
    FLASH_CR = 1u << 7;                              /* lock */
    return ok && !memcmp(_cal_page, &cal, sizeof cal);
}
