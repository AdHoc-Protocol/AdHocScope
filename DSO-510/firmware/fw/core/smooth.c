#include "smooth.h"
#include "units.h"

/* Half kernels, the centre first; the whole kernel sums to 1 << shift. Kernel 1 is [1 2 1], 2 the binomial of 5 taps
   ( sigma 1 ), 3 and 4 a Gaussian of sigma 2.26 and 4.51 - 11 and 25 taps, 1.5 and 2 bits. */
static const uint16_t k1[] = {2, 1};
static const uint16_t k2[] = {6, 4, 1};
static const uint16_t k3[] = {46, 42, 31, 19, 9, 4};
static const uint16_t k4[] = {90, 89, 83, 73, 61, 49, 38, 27, 19, 12, 8, 5, 3};

/* A kernel that would move a sample more than a fifth of a division ( here in sixteenths of a code ) is over an edge or
   a short pulse, not over noise: the samples stay as measured, there and the reach of the kernel to either side. */
#define SMOOTH_REACH (CODES_PER_DIV * 16 / 5)

smooth_t smooth_plan(int level, uint32_t ticks) {
    smooth_t plan = {1, 0};
    if (level <= SMOOTH_OFF || level >= SMOOTH_NUM) return plan;
    uint32_t want = 1u << (2 * level);                               /* 4, 16, 64 readings: 1, 2, 3 bits */
    for (uint32_t n = want; n > 1; n--) {
        if (ticks % n) continue;
        uint32_t raw = ticks / n;                                    /* the timer must be able to make it */
        if (raw >= SMOOTH_MIN_TICKS && (raw <= 65536u || raw % 1000u == 0u)) { plan.boxcar = (uint16_t)n; break; }
    }
    int got = 0;                                                     /* half bits from the averaging: log2 */
    while ((2u << got) <= plan.boxcar) got++;
    int half_bits = 2 * level - got;                                 /* what the filter has to add */
    /* with no averaging every half bit is paid in bandwidth: the lighter levels stop earlier */
    if (plan.boxcar == 1 && level < SMOOTH_HIGH) half_bits = level;
    if (half_bits >= 4) plan.fir = 4;
    else if (half_bits > 0) plan.fir = (uint8_t)half_bits;
    return plan;
}

void boxcar_begin(boxcar_t *b, uint16_t boxcar) {
    b->sum = 0;
    b->have = 0;
    b->boxcar = boxcar ? boxcar : 1;
    b->recip = (uint32_t)(0x80000000u / b->boxcar) + 1u;
}

/* Sum of n bytes, four at a time where the core has the instruction for it. */
static inline uint32_t sum_bytes(const uint8_t *p, uint32_t n) {
    uint32_t s = 0;
#if defined(__ARM_FEATURE_DSP)
    for (; n >= 4; n -= 4, p += 4) {
        uint32_t w;
        __builtin_memcpy(&w, p, 4);
        __asm__("usada8 %0, %1, %2, %0" : "+r"(s) : "r"(w), "r"(0));
    }
#endif
    while (n--) s += *p++;
    return s;
}

/* The mean of a whole sample in sixteenths, ( sum * 16 + len / 2 ) / len, by the reciprocal taken once: exact while
   ( sum * 16 + len / 2 ) * len < 2^31, that is for every len up to 700. */
static inline int mean16(const boxcar_t *b, uint32_t sum) {
    return (int)(((uint64_t)(sum * 16u + b->boxcar / 2u) * b->recip) >> 31);
}

uint32_t boxcar_run(boxcar_t *b, const uint8_t *in, uint32_t n, uint8_t *codes, uint8_t *fine, uint32_t at, uint32_t max) {
    uint32_t len = b->boxcar;
    while (n && at < max) {
        /* whole samples from here on: two at a time, the byte of their finer parts written once */
        if (!b->have && !(at & 1u) && n >= 2u * len && max - at >= 2u) {
            do {
                int v0 = mean16(b, sum_bytes(in, len)), v1 = mean16(b, sum_bytes(in + len, len));
                int c0 = (v0 + 8) >> 4, c1 = (v1 + 8) >> 4;
                codes[at] = (uint8_t)c0;
                codes[at + 1] = (uint8_t)c1;
                fine[at >> 1] = (uint8_t)((unsigned)(v0 - c0 * 16 + 8) | (unsigned)(v1 - c1 * 16 + 8) << 4);
                at += 2u;
                in += 2u * len;
                n -= 2u * len;
            } while (n >= 2u * len && max - at >= 2u);
            continue;
        }
        uint32_t take = len - b->have;
        if (take > n) take = n;
        b->sum += sum_bytes(in, take);
        in += take;
        n -= take;
        b->have = (uint16_t)(b->have + take);
        if (b->have < len) break;
        smooth_put(codes, fine, at++, mean16(b, b->sum));
        b->sum = 0;
        b->have = 0;
    }
    return at;
}

/* One kernel over the record. r, w and shift are constants at each call: the sum over the taps is unrolled. The window
   of originals around the sample being written - what is behind has been overwritten already - is kept twice over, so
   that it is read in one piece and no index is wrapped. The ends of the record repeat their last value. */
static inline __attribute__((always_inline)) void fir(uint8_t *codes, uint8_t *fine, int n, const uint16_t *w, int r,
                                                      int shift, int fine_in) {
    uint16_t h[64];
    int last = n - 1, done = 0, keep = 0;           /* done: restored below it; keep: still to stay as measured */
#define ORIGINAL(j) ((uint16_t)(fine_in ? smooth_value(codes, fine, (uint32_t)(j)) : codes[j] * 16))
#define KEEP(j, x) (h[(j) & 31] = h[((j) & 31) + 32] = (x))
    uint16_t v = ORIGINAL(0);
    for (int j = -r; j < 0; j++) KEEP(j, v);
    for (int j = 0; j < r; j++) {
        if (j <= last) v = ORIGINAL(j);
        KEEP(j, v);
    }
    for (int i = 0; i <= last; i++) {
        int ahead = i + r;
        if (ahead <= last) v = ORIGINAL(ahead);
        KEEP(ahead, v);
        const uint16_t *c = h + ((i - r) & 31) + r;         /* the centre: r before it and r after */
        uint32_t acc = (uint32_t)w[0] * c[0];
#pragma GCC unroll 12
        for (int k = 1; k <= r; k++) acc += (uint32_t)w[k] * ((uint32_t)c[-k] + c[k]);
        int x = (int)((acc + (1u << (shift - 1))) >> shift), measured = c[0];
        if (x - measured > SMOOTH_REACH || measured - x > SMOOTH_REACH) {
            for (int j = i - r > done ? i - r : done; j < i; j++) smooth_put(codes, fine, (uint32_t)j, c[j - i]); /* still in the window */
            keep = r + 1;
        }
        if (keep) { x = measured; keep--; done = i + 1; }
        smooth_put(codes, fine, (uint32_t)i, x);
    }
#undef ORIGINAL
#undef KEEP
}

void smooth_fir(uint8_t *codes, uint8_t *fine, uint32_t n, int kernel, int fine_in) {
    if (n == 0) return;
    switch (kernel) {
    case 1: fir(codes, fine, (int)n, k1, 1, 2, fine_in); break;
    case 2: fir(codes, fine, (int)n, k2, 2, 4, fine_in); break;
    case 3: fir(codes, fine, (int)n, k3, 5, 8, fine_in); break;
    case 4: fir(codes, fine, (int)n, k4, 12, 10, fine_in); break;
    default: break;
    }
}
