/* The square wave generator: TIM1 channel 1 on PA8. */
#pragma once
#include <stdint.h>

void sqgen_set(int on, uint32_t hz, uint32_t duty_permille);
uint64_t sqgen_actual_mhz(void);     /* millihertz; 0 when off */
