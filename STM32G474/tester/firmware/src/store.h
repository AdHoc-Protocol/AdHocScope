/* The calibration kept in a page of the flash. The firmware only stores it: the console applies it. */
#pragma once
#include <stdint.h>

typedef struct {
    float pin_low_ohm[3], pin_high_ohm[3];
    float r100_ohm[3], r680_ohm[3], r470k_ohm[3];
    float follower_offset[3], lead_ohm[3];
    float c0_pf[3], esr_zero_ohm[3];
    uint32_t pad;                       /* the record is written eight bytes at a time */
} store_cal_t;

extern store_cal_t cal;                 /* all zero: none */

void store_load(void);
int  store_save(void);                  /* 1: written and read back */
