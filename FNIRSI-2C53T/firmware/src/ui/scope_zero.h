/*
 * The code of 0 V, per channel and per vertical range.
 *
 * The protocol and the file formats once took it to be 128. It is not: with the offset references at their boot
 * values a shorted input sits at 44..49 on CH1 and 101..106 on CH2 of one unit ( scope_cal.c ). It differs from
 * unit to unit, so the instrument measures it with the probes shorted ( the AutoZero command ) and keeps it in the
 * user-calibration region of the external flash.
 *
 * A zero holds only with the offset references it was measured with: DAC1 for CH1, TMR13 for CH2
 * ( drivers/scope_trigger.h ). The X-Y view and `fpga scope center` move them; with other codes in force the zero is
 * reported as not measured.
 *
 * Codes here are in 1/16 of an ADC code, as the trigger level. 0 - not measured.
 *
 * No hardware and no RTOS: the host tests ( tests/test_scope_zero.c ) and the virtual instrument use the same.
 */
#ifndef SCOPE_ZERO_H
#define SCOPE_ZERO_H

#include <stdbool.h>
#include <stdint.h>

#define SCOPE_ZERO_RANGES 10

typedef struct {
    uint16_t ref[2];                            /* the offset reference of each channel the zeros belong to */
    uint16_t q4[2][SCOPE_ZERO_RANGES];
} scope_zero_t;

/* Reads the stored zeros; none stored - all unmeasured. Needs the flash region layer. */
void scope_zero_load(void);

/* Keeps `z` from now on and writes it to the flash. false - it could not be written: what was known stays. */
bool scope_zero_store(const scope_zero_t *z);

/* The zero of channel `ch` ( 0, 1 ) on `range`, with `ref_now` in force on that channel. 0 - not known. */
uint16_t scope_zero_q4(uint8_t ch, uint8_t range, uint16_t ref_now);

/* The zero a record of a shorted input shows: its mean. 0 - it is not one: a signal is on the input, or the record
 * is on a rail. */
uint16_t scope_zero_of_record(const volatile uint8_t *rec, uint32_t n);

/* The zeros of all ranges of each channel are near each other, as those of a shorted input are. A voltage on the
 * probe moves the sensitive ranges far more than the coarse ones. */
bool scope_zero_consistent(const scope_zero_t *z);

#endif /* SCOPE_ZERO_H */
