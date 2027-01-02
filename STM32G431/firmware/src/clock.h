/* The clocks of the chip and the milliseconds. */
#pragma once
#include <stdint.h>

/* How far the chip is driven ( Overclock of the description ): the core clock and the converters taken from it. */
enum { CLOCK_RATED, CLOCK_CORE208, CLOCK_CORE240, CLOCK_CONVERTERS, CLOCK_PROFILES };

typedef struct {
    uint32_t core_hz;
    uint8_t  adc_div;       /* core clocks in one clock of the converters: 4 or 2 */
} clock_profile_t;

extern const clock_profile_t clock_profiles[CLOCK_PROFILES];

extern uint32_t core_hz;            /* what the core runs at */
extern uint32_t hse_hz;             /* the crystal as measured against the 16 MHz RC, 0 - none */
extern volatile uint32_t ticks_ms;

void clock_init(void);              /* crystal, 170 MHz, USB clock, milliseconds */
void clock_set(uint32_t mhz);       /* another core clock; everything that runs on it must be stopped. 170 is the most
                                       the datasheet allows, more is an overclock */
void delay_us(uint32_t us);
static inline uint32_t millis(void) { return ticks_ms; }
