#include "panel.h"
#include "board.h"

#define TMR9_BASE  0x40014C00u
#define TMR11_BASE 0x40015400u
#define TMR_CTRL1(t) REG32((t) + 0x00)
#define TMR_SWEVT(t) REG32((t) + 0x14)
#define TMR_CM1(t)   REG32((t) + 0x18)
#define TMR_CCTRL(t) REG32((t) + 0x20)
#define TMR_DIV(t)   REG32((t) + 0x28)
#define TMR_PR(t)    REG32((t) + 0x2C)
#define TMR_C1DT(t)  REG32((t) + 0x34)
#define TMR_BRK(t)   REG32((t) + 0x44)

#define BUZZER_PORT GPIOB
#define BUZZER_PIN  9

static uint32_t beep_end;
static uint8_t beeping;

void backlight_level(int percent) {
    if (percent >= 100 || percent <= 0) {
        backlight(percent > 0);
        return;
    }
    CRM_APB2EN |= 1u << 19;                            /* TMR9 */
    TMR_DIV(TMR9_BASE) = 2399;                         /* 100 kHz */
    TMR_PR(TMR9_BASE) = 99;                            /* 1 kHz */
    TMR_CM1(TMR9_BASE) = (TMR_CM1(TMR9_BASE) & ~0x7Fu) | 0x68u;   /* CH1: PWM mode A, preload */
    TMR_C1DT(TMR9_BASE) = (uint32_t)percent;
    TMR_CCTRL(TMR9_BASE) |= 0x1u;
    TMR_BRK(TMR9_BASE) |= 0x8000u;
    TMR_CTRL1(TMR9_BASE) |= 1u;
    gpio_mode(BL_PORT, BL_PIN, CFG_AF_PP);
}

void beep(uint32_t ms) {
    CRM_APB2EN |= 1u << 21;                            /* TMR11 */
    TMR_DIV(TMR11_BASE) = 239;                         /* 1 MHz */
    TMR_PR(TMR11_BASE) = 499;                          /* 2 kHz */
    TMR_CM1(TMR11_BASE) = 0x68u;
    TMR_C1DT(TMR11_BASE) = 250;
    TMR_CCTRL(TMR11_BASE) |= 0x1u;
    TMR_SWEVT(TMR11_BASE) = 1;
    TMR_CTRL1(TMR11_BASE) |= 1u;
    gpio_mode(BUZZER_PORT, BUZZER_PIN, CFG_AF_PP);
    beep_end = millis() + ms;
    beeping = 1;
}

void beep_tick(void) {
    if (!beeping || (int32_t)(millis() - beep_end) < 0) return;
    beeping = 0;
    TMR_CTRL1(TMR11_BASE) &= ~1u;
    GPIO_CLR(BUZZER_PORT) = 1u << BUZZER_PIN;
    gpio_mode(BUZZER_PORT, BUZZER_PIN, CFG_OUT_PP);
}
