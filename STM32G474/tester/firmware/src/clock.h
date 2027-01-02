/* The clocks of the chip and the milliseconds. */
#pragma once
#include <stdint.h>

extern uint32_t core_hz;
extern uint32_t hse_hz;             /* the crystal as measured, 0 - none */
extern volatile uint32_t ticks_ms;

void clock_init(void);              /* crystal measured, 170 MHz, USB clock, milliseconds */
void delay_us(uint32_t us);
static inline uint32_t millis(void) { return ticks_ms; }
