/* The clocks of the chip: how far it is driven, and the milliseconds. */
#pragma once
#include <stdint.h>

enum { CLOCK_RATED, CLOCK_CORE208, CLOCK_CORE240, CLOCK_CONVERTERS, CLOCK_PROFILES };

typedef struct {
    uint32_t core_hz;
    uint8_t  adc_div;       /* core clocks in one clock of the converters: 4 or 2 */
    uint8_t  latency;       /* flash wait states */
} clock_profile_t;

extern const clock_profile_t clock_profiles[CLOCK_PROFILES];

extern uint32_t core_hz;            /* of the profile in use */
extern uint32_t hse_hz;             /* the crystal as measured, 0 - none */
extern volatile uint32_t ticks_ms;

void clock_init(void);              /* crystal measured, the rated profile, USB clock, milliseconds */
void clock_set(uint32_t profile);   /* everything that runs on the core clock must be stopped */
void delay_us(uint32_t us);
static inline uint32_t millis(void) { return ticks_ms; }
