/* What the instrument keeps in the last page of its flash: the wiring of this assembly, which the firmware needs,
   and the calibration, which it only stores: the console applies it. */
#pragma once
#include <stdint.h>

#include "inputs.h"

typedef struct {
    float uv_per_code[INPUTS];
    float zero_code[INPUTS];
    float converter_offset[CONVERTERS];
    float converter_gain[CONVERTERS];
    uint32_t joined[CONVERTERS];        /* groups of pins wired together, bit masks of inputs */
    uint32_t spare[2];                  /* makes the record whole */
} store_t;

extern store_t store;                   /* calibration all zero: none */

void store_load(void);
int  store_save(void);                  /* 1: written and read back */
