/*
 * Math Channel - Combine oscilloscope channels via arithmetic operations
 *
 * Works on the AC part of the captured records, in volts (math_channel.h).
 */

#include "math_channel.h"

bool math_channel_uses_a(math_op_t op)
{
    return op != MATH_INV_B;
}

bool math_channel_uses_b(math_op_t op)
{
    return op != MATH_INV_A;
}

float math_channel_value(const math_ac_t *m, int32_t a, int32_t b)
{
    const float va = (float)(a - m->mean_a) * m->ka;
    const float vb = (float)(b - m->mean_b) * m->kb;

    switch (m->op) {
    case MATH_ADD:   return va + vb;
    case MATH_SUB:   return va - vb;
    case MATH_MUL:   return va * vb;
    case MATH_INV_A: return -va;
    case MATH_INV_B: return -vb;
    default:         return 0.0f;
    }
}

const char *math_channel_name(math_op_t op)
{
    static const char *names[] = {
        "A+B",
        "A-B",
        "A*B",
        "-A",
        "-B"
    };

    if (op < MATH_COUNT) {
        return names[op];
    }
    return "???";
}
