/* The front end and what is kept about it in flash.

   With the front end of hardware/SCHEMATIC.md: inputs ÷20.1, gains 1 2 5 10 20 50 chosen by a 74HC4051, the zero
   placed by a PWM voltage, the signal inverted. Without it ( a bare board ): PA1 and PA3 take 0 .. 3.3 V directly. */
#pragma once
#include <stdint.h>

#define FRONT_RANGES 6u
#define CAL_VALUES   16u             /* [channel][8 ranges] */

typedef struct {
    uint32_t magic;
    uint32_t front_end;              /* 1: the front end is there */
    float    uv_per_code[CAL_VALUES];
    int16_t  zero_delta[CAL_VALUES];
    uint32_t check;
} calibration_t;

extern calibration_t cal;

void front_init(void);                                   /* reads the flash */
uint32_t front_ranges(void);
uint32_t front_range_mv(uint32_t range);                 /* what the whole ADC scale spans at the input */
void front_set(int channel, uint32_t range, uint32_t offset);    /* offset: ADC code of 0 V */
void front_apply(void);                                  /* cal.front_end has changed */
int  front_store(void);                                  /* cal into the flash; 0: it did not take */
void front_default_cal(uint32_t front_end);
