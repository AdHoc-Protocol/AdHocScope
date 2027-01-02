#include <stdlib.h>
#include "test.h"
#include "bytefifo.h"
#include "samples.h"
#include "smooth.h"
#include "units.h"

#define N 1200

static uint8_t src[N], fine_src[N / 2];

static int gained(int v16, int zero, int q16) {
    int v = zero * 16 + (((v16 - zero * 16) * q16 + 32768) >> 16);
    return v < 0 ? 0 : v > 255 * 16 + 7 ? 255 * 16 + 7 : v;
}

static void loops(int n, int zero, int q16) {
    static uint8_t dst[N], fine[N / 2], map[256];
    int lo = 255, hi = 0, mn, mx, bad = 0;
    uint32_t sum = 0;
    for (int i = 0; i < n; i++) { if (src[i] < lo) lo = src[i]; if (src[i] > hi) hi = src[i]; sum += src[i]; }
    samples_range(src, (uint32_t)n, &mn, &mx);
    CHECK_EQ(mn, lo); CHECK_EQ(mx, hi);
    samples_t s = SAMPLES_NONE;
    samples_stats(src, (uint32_t)n, &s);
    CHECK_EQ(s.min, lo); CHECK_EQ(s.max, hi); CHECK_EQ(s.sum, sum);

    samples_gain_map(map, zero, q16);
    CHECK_EQ(map[0], 0); CHECK_EQ(map[255], 255);
    for (int c = 1; c < 255; c++) {
        int v = zero + (((c - zero) * q16 + 32768) >> 16);
        bad += map[c] != (v < 0 ? 0 : v > 255 ? 255 : v);
    }
    samples_t t = SAMPLES_NONE;
    samples_take(dst, src, (uint32_t)n, map, &t);
    lo = 255; hi = 0; sum = 0;
    for (int i = 0; i < n; i++) {
        int c = map[src[i]];
        bad += dst[i] != c;
        if (c < lo) lo = c;
        if (c > hi) hi = c;
        sum += (uint32_t)c;
    }
    CHECK_EQ(t.min, lo); CHECK_EQ(t.max, hi); CHECK_EQ(t.sum, sum);
    memcpy(dst, src, sizeof dst);
    samples_map(dst, dst, (uint32_t)n, map);
    for (int i = 0; i < n; i++) bad += dst[i] != map[src[i]];

    memcpy(dst, src, sizeof dst);
    memcpy(fine, fine_src, sizeof fine);
    samples_gain_fine(dst, fine, (uint32_t)n, zero, q16);
    for (int i = 0; i < n; i++) {
        int want = smooth_value(src, fine_src, (uint32_t)i);
        if (src[i] != 0 && src[i] != 255) want = gained(want, zero, q16);
        bad += smooth_value(dst, fine, (uint32_t)i) != want;
    }
    if (n & 1) bad += fine[n >> 1] >> 4 != fine_src[n >> 1] >> 4;       /* the neighbour stays */
    CHECK_EQ(bad, 0);
}

/* The averaging fed in pieces of any length against the plain mean. */
static void boxcar(int len) {
    static uint8_t codes[N], fine[N / 2];
    boxcar_t b;
    boxcar_begin(&b, (uint16_t)len);
    uint32_t at = 0, max = N / 64u;
    for (uint32_t pos = 0; pos < N;) {
        uint32_t piece = 1u + (uint32_t)rand() % 150u;
        if (piece > N - pos) piece = N - pos;
        at = boxcar_run(&b, src + pos, piece, codes, fine, at, max);
        pos += piece;
    }
    int bad = 0;
    CHECK_EQ(at, (uint32_t)(N / len) < max ? (uint32_t)(N / len) : max);
    for (uint32_t i = 0; i < at; i++) {
        uint32_t sum = 0;
        for (int k = 0; k < len; k++) sum += src[i * (uint32_t)len + (uint32_t)k];
        bad += smooth_value(codes, fine, i) != (int)((sum * 16u + (uint32_t)len / 2u) / (uint32_t)len);
    }
    CHECK_EQ(bad, 0);
}

/* The kernels against the sum written out, the ends of the record repeating their value. */
static void fir(int n, int kernel, int fine_in) {
    static const int w[5][13] = {{0}, {2, 1}, {6, 4, 1}, {46, 42, 31, 19, 9, 4},
                                 {90, 89, 83, 73, 61, 49, 38, 27, 19, 12, 8, 5, 3}};
    static const int radius[5] = {0, 1, 2, 5, 12}, shift[5] = {0, 2, 4, 8, 10};
    static uint8_t codes[N], fine[N / 2];
    memcpy(codes, src, sizeof codes);
    memcpy(fine, fine_src, sizeof fine);
    smooth_fir(codes, fine, (uint32_t)n, kernel, fine_in);
    static int sum[N], was[N];
    static uint8_t edge[N];
    int bad = 0, r = radius[kernel];
    for (int i = 0; i < n; i++) {
        uint32_t acc = 0;
        for (int k = -r; k <= r; k++) {
            int j = i + k < 0 ? 0 : i + k >= n ? n - 1 : i + k;
            acc += (uint32_t)w[kernel][abs(k)] *
                   (uint32_t)(fine_in ? smooth_value(src, fine_src, (uint32_t)j) : src[j] * 16);
        }
        sum[i] = (int)((acc + (1u << (shift[kernel] - 1))) >> shift[kernel]);
        was[i] = fine_in ? smooth_value(src, fine_src, (uint32_t)i) : src[i] * 16;
        edge[i] = 0;
    }
    /* a sum more than a fifth of a division off its sample: that sample and r to either side stay as measured */
    for (int i = 0; i < n; i++)
        if (abs(sum[i] - was[i]) > CODES_PER_DIV * 16 / 5)
            for (int j = i - r; j <= i + r; j++)
                if (j >= 0 && j < n) edge[j] = 1;
    for (int i = 0; i < n; i++) bad += smooth_value(codes, fine, (uint32_t)i) != (edge[i] ? was[i] : sum[i]);
    CHECK_EQ(bad, 0);
}

static void peek(void) {
    static uint8_t mem[16];
    bytefifo_t f;
    bf_init(&f, mem, sizeof mem);
    f.head = f.tail = 12;
    CHECK_EQ(bf_write(&f, src, 10), 10);
    uint32_t n;
    const uint8_t *p = bf_peek(&f, &n);
    CHECK_EQ(n, 4); CHECK(!memcmp(p, src, 4));
    bf_consume(&f, n);
    p = bf_peek(&f, &n);
    CHECK_EQ(n, 6); CHECK(!memcmp(p, src + 4, 6));
    bf_clear(&f);
    bf_consume(&f, n);                              /* cleared under the reader: nothing to take back */
    CHECK_EQ(bf_used(&f), 0);
}

void test_samples(void) {
    srand(510);
    for (int i = 0; i < N; i++) src[i] = (uint8_t)(i % 97 == 0 ? (i & 1 ? 255 : 0) : rand());
    for (int i = 0; i < N / 2; i++) fine_src[i] = (uint8_t)rand();
    /* a mean never leaves the codes: the finer part of a sample at either end of the converter is nought */
    for (int i = 0; i < N; i++)
        if (src[i] == 0 || src[i] == 255) smooth_put(src, fine_src, (uint32_t)i, src[i] * 16);
    for (int n = 0; n < 12; n++) loops(n, 128, 64251);
    loops(N, 128, 64251);
    loops(N - 1, 27, 64251);
    loops(N - 3, 228, 71000);                       /* above 1: held inside the codes */
    static const int len[] = {1, 4, 16, 20, 50, 64};
    for (int i = 0; i < 6; i++) boxcar(len[i]);
    for (int k = 1; k <= 4; k++) { fir(N, k, 0); fir(N, k, 1); fir(7, k, 1); }
    peek();
}
