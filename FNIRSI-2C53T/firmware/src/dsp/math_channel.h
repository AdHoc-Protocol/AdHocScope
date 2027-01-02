#ifndef MATH_CHANNEL_H
#define MATH_CHANNEL_H
#include <stdbool.h>
#include <stdint.h>

typedef enum {
    MATH_ADD = 0,      /* A + B */
    MATH_SUB,          /* A - B */
    MATH_MUL,          /* A * B */
    MATH_INV_A,        /* -A (invert channel A) */
    MATH_INV_B,        /* -B (invert channel B) */
    MATH_COUNT
} math_op_t;

/* One math trace worked out from the two captured records (A = CH1, B = CH2).
 *
 * Samples are in 1/256 ADC counts (dsp/avg_sample.h). Which code stands for
 * 0 V is not known per unit (ui/scope_cal.c), so the math is done on the AC
 * part of each channel: the record's mean is taken off first. */
typedef struct {
    math_op_t op;
    int32_t   mean_a, mean_b;   /* record means, 1/256 counts */
    float     ka, kb;           /* volts per 1/256 count, probe included */
} math_ac_t;

/* Which channels the operation reads. */
bool math_channel_uses_a(math_op_t op);
bool math_channel_uses_b(math_op_t op);

/* The result for one pair of samples: volts, or V*V for MATH_MUL. A channel
 * the operation does not read is ignored. */
float math_channel_value(const math_ac_t *m, int32_t a, int32_t b);

/* Get operation name string */
const char *math_channel_name(math_op_t op);

#endif
