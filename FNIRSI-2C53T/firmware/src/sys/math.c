/*
 * The functions of <math.h> the instrument uses, in single precision on the FPU ( errors near one unit of the last
 * place for the ranges it has: screen geometry, signal generation, decibels ). The double names it calls in a few
 * places come to the same code.
 */
#include <math.h>
#include <stdint.h>

typedef union { float f; uint32_t u; } bits_t;

/* The nearest whole number; `x` is within the range of int here. */
static inline int nearest(float x) { return (int)(x + (x < 0 ? -0.5f : 0.5f)); }

#ifndef MATH_HOST_TEST
float sqrtf(float x)
{
    float r;
    __asm volatile ("vsqrt.f32 %0, %1" : "=t" (r) : "t" (x));
    return r;
}
float fabsf(float x) { return __builtin_fabsf(x); }
#endif


float truncf(float x) { return fabsf(x) < 8388608.0f ? (float)(int)x : x; }    /* above that every float is whole */
float floorf(float x) { float t = truncf(x); return t > x ? t - 1.0f : t; }
float ceilf(float x) { float t = truncf(x); return t < x ? t + 1.0f : t; }
float roundf(float x) { float t = truncf(x), d = x - t; return d >= 0.5f ? t + 1.0f : d <= -0.5f ? t - 1.0f : t; }
float fmodf(float x, float y) { return x - truncf(x / y) * y; }

/* sin and cos over |r| <= pi/4, then the quadrant. */
static float circle(float x, int shift)
{
    if (!(fabsf(x) < 1.0e8f)) return x - x;
    int k = nearest(x * 0.63661977236758134f);              /* 2 / pi */
    float r = ((x - (float)k * 1.5703125f) - (float)k * 4.837512969970703125e-4f) - (float)k * 7.549789954891882e-8f;    /* pi / 2 in three parts */
    float z = r * r;
    int q = (k + shift) & 3;
    float v = q & 1
        ? 1.0f + z * (-0.5f + z * (4.16666418e-2f + z * (-1.38877679e-3f + z * 2.44384517e-5f)))
        : r + r * z * (-1.66666597e-1f + z * (8.33321608e-3f + z * (-1.95081822e-4f)));
    return q & 2 ? -v : v;
}

float sinf(float x) { return circle(x, 0); }
float cosf(float x) { return circle(x, 1); }

float logf(float x)
{
    bits_t b = { x };
    if (!(x > 0.0f)) return x == 0.0f ? -INFINITY : NAN;
    if (b.u >= 0x7F800000u) return x;
    int e = 0;
    if (b.u < 0x00800000u) { b.f = x * 8388608.0f; e = -23; }
    e += (int)(b.u >> 23) - 127;
    b.u = (b.u & 0x007FFFFFu) | 0x3F800000u;                 /* mantissa in [1, 2) */
    if (b.f > 1.41421356f) { b.f *= 0.5f; e++; }
    float s = (b.f - 1.0f) / (b.f + 1.0f), z = s * s;
    float series = s * (2.0f + z * (0.66666667f + z * (0.4f + z * (0.28571429f + z * 0.22222222f))));
    return (float)e * 0.69314718f + series;
}

float log10f(float x) { return logf(x) * 0.43429448f; }

float expf(float x)
{
    if (x > 88.72f) return INFINITY;
    if (x < -87.3f) return 0.0f;
    int k = nearest(x * 1.44269504f);                       /* 1 / ln 2 */
    float r = (x - (float)k * 0.693145752f) - (float)k * 1.42860677e-6f;
    float p = 1.0f + r * (1.0f + r * (0.5f + r * (1.6666667e-1f + r * (4.1666668e-2f + r * (8.3333338e-3f + r * 1.3888889e-3f)))));
    bits_t scale = { .u = (uint32_t)(k + 127 - (k > 127)) << 23 };
    return k > 127 ? p * scale.f * 2.0f : p * scale.f;
}

float powf(float a, float b)
{
    if (b == 0.0f || a == 1.0f) return 1.0f;
    if (a == 0.0f) return b > 0.0f ? 0.0f : INFINITY;
    if (a < 0.0f) {
        if (b != truncf(b)) return NAN;
        float r = expf(b * logf(-a));
        return ((int)b & 1) ? -r : r;
    }
    return expf(b * logf(a));
}

/* atan over |t| <= tan(pi/8). */
static float atan_small(float t)
{
    float z = t * t;
    return t + t * z * (-3.33329491e-1f + z * (1.99777106e-1f + z * (-1.38776856e-1f + z * 8.05374449e-2f)));
}

float atan2f(float y, float x)
{
    float ax = fabsf(x), ay = fabsf(y);
    if (ax == 0.0f && ay == 0.0f) return __builtin_copysignf(__builtin_signbitf(x) ? 3.14159265f : 0.0f, y);
    float t = ay > ax ? ax / ay : ay / ax;
    float a = t > 0.41421356f ? 0.78539816f + atan_small((t - 1.0f) / (t + 1.0f)) : atan_small(t);
    if (ay > ax) a = 1.57079633f - a;
    if (__builtin_signbitf(x)) a = 3.14159265f - a;
    return __builtin_copysignf(a, y);
}

float copysignf(float x, float y) { return __builtin_copysignf(x, y); }

double sin(double x) { return (double)sinf((float)x); }
double cos(double x) { return (double)cosf((float)x); }
double exp(double x) { return (double)expf((float)x); }
double log(double x) { return (double)logf((float)x); }
double log10(double x) { return (double)log10f((float)x); }
double pow(double a, double b) { return (double)powf((float)a, (float)b); }
double floor(double x) { return (double)floorf((float)x); }
double round(double x) { return (double)roundf((float)x); }
double atan2(double y, double x) { return (double)atan2f((float)y, (float)x); }
