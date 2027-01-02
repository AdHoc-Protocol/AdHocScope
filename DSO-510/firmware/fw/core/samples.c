#include "samples.h"
#if defined(__ARM_FEATURE_SIMD32)
#include <arm_acle.h>
#endif

/* The extremes of four readings held in one word against those so far, lane by lane: USUB8 sets the GE flags and SEL
   takes each byte by them. */
#if defined(__ARM_FEATURE_SIMD32)
#define LANES_MAX(mx, w) ((void)__usub8((mx), (w)), (mx) = __sel((mx), (w)))
#define LANES_MIN(mn, w) ((void)__usub8((w), (mn)), (mn) = __sel((mn), (w)))

static inline void fold(uint32_t mn4, uint32_t mx4, int *mn, int *mx) {
    for (int k = 0; k < 32; k += 8) {
        int a = (int)((mn4 >> k) & 0xFFu), b = (int)((mx4 >> k) & 0xFFu);
        if (a < *mn) *mn = a;
        if (b > *mx) *mx = b;
    }
}
#endif

void samples_range(const uint8_t *p, uint32_t n, int *mn, int *mx) {
    int lo = 255, hi = 0;
#if defined(__ARM_FEATURE_SIMD32)
    uint32_t mn4 = 0xFFFFFFFFu, mx4 = 0;
    for (; n >= 4; n -= 4, p += 4) {
        uint32_t w;
        __builtin_memcpy(&w, p, 4);
        LANES_MIN(mn4, w);
        LANES_MAX(mx4, w);
    }
    fold(mn4, mx4, &lo, &hi);
#endif
    for (; n; n--, p++) {
        if (*p < lo) lo = *p;
        if (*p > hi) hi = *p;
    }
    *mn = lo;
    *mx = hi;
}

/* One loop for a plain copy and for a mapped one: map is a constant at each of the two calls. */
static inline __attribute__((always_inline)) void take(uint8_t *dst, const uint8_t *src, uint32_t n,
                                                       const uint8_t *map, samples_t *s) {
    int lo = s->min, hi = s->max;
    uint32_t sum = s->sum;
#if defined(__ARM_FEATURE_SIMD32)
    uint32_t mn4 = 0xFFFFFFFFu, mx4 = 0;
    for (; n >= 4; n -= 4, src += 4) {
        uint32_t w;
        __builtin_memcpy(&w, src, 4);
        if (map) w = (uint32_t)map[w & 0xFFu] | (uint32_t)map[(w >> 8) & 0xFFu] << 8
                   | (uint32_t)map[(w >> 16) & 0xFFu] << 16 | (uint32_t)map[w >> 24] << 24;
        LANES_MIN(mn4, w);
        LANES_MAX(mx4, w);
        sum = __usada8(w, 0, sum);
        if (dst) { __builtin_memcpy(dst, &w, 4); dst += 4; }
    }
    fold(mn4, mx4, &lo, &hi);
#endif
    for (; n; n--) {
        uint8_t c = *src++;
        if (map) c = map[c];
        if (c < lo) lo = c;
        if (c > hi) hi = c;
        sum += c;
        if (dst) *dst++ = c;
    }
    s->min = (uint8_t)lo;
    s->max = (uint8_t)hi;
    s->sum = sum;
}

void samples_stats(const uint8_t *p, uint32_t n, samples_t *s) { take(0, p, n, 0, s); }

void samples_take(uint8_t *dst, const uint8_t *src, uint32_t n, const uint8_t *map, samples_t *s) {
    if (map) take(dst, src, n, map, s);
    else take(dst, src, n, 0, s);
}

void samples_map(uint8_t *dst, const uint8_t *src, uint32_t n, const uint8_t map[256]) {
    for (; n >= 4; n -= 4, src += 4, dst += 4) {
        uint32_t w;
        __builtin_memcpy(&w, src, 4);
        w = (uint32_t)map[w & 0xFFu] | (uint32_t)map[(w >> 8) & 0xFFu] << 8
          | (uint32_t)map[(w >> 16) & 0xFFu] << 16 | (uint32_t)map[w >> 24] << 24;
        __builtin_memcpy(dst, &w, 4);
    }
    while (n--) *dst++ = map[*src++];
}

/* v: sixteenths of a code; zero16: of the code of 0 V. A gain above 1 may leave the range of the codes. */
static inline int gained(int v, int zero16, int32_t gain_q16) {
    v = zero16 + (((v - zero16) * gain_q16 + 32768) >> 16);
    return v < 0 ? 0 : v > 255 * 16 + 7 ? 255 * 16 + 7 : v;
}

void samples_gain_map(uint8_t map[256], int zero, int32_t gain_q16) {
    map[0] = 0;
    map[255] = 255;
    for (int c = 1; c < 255; c++) {          /* whole codes round as whole codes, not through the sixteenths */
        int v = zero + (((c - zero) * gain_q16 + 32768) >> 16);
        map[c] = (uint8_t)(v < 0 ? 0 : v > 255 ? 255 : v);
    }
}

/* Two samples share a byte of the finer part: they are done together, one load and one store of it for both. */
void samples_gain_fine(uint8_t *codes, uint8_t *fine, uint32_t n, int zero, int32_t gain_q16) {
    int zero16 = zero * 16;
    uint32_t i = 0;
    for (; i + 1 < n; i += 2) {
        unsigned f = fine[i >> 1];
        unsigned c0 = codes[i], c1 = codes[i + 1];
        if (c0 != 0 && c0 != 255) {
            int v = gained((int)(c0 * 16u + (f & 15u)) - 8, zero16, gain_q16), c = (v + 8) >> 4;
            codes[i] = (uint8_t)c;
            f = (f & 0xF0u) | (unsigned)(v - c * 16 + 8);
        }
        if (c1 != 0 && c1 != 255) {
            int v = gained((int)(c1 * 16u + (f >> 4)) - 8, zero16, gain_q16), c = (v + 8) >> 4;
            codes[i + 1] = (uint8_t)c;
            f = (f & 0x0Fu) | (unsigned)(v - c * 16 + 8) << 4;
        }
        fine[i >> 1] = (uint8_t)f;
    }
    if (i < n && codes[i] != 0 && codes[i] != 255) {
        unsigned f = fine[i >> 1];
        int v = gained((int)(codes[i] * 16u + (f & 15u)) - 8, zero16, gain_q16), c = (v + 8) >> 4;
        codes[i] = (uint8_t)c;
        fine[i >> 1] = (uint8_t)((f & 0xF0u) | (unsigned)(v - c * 16 + 8));
    }
}
