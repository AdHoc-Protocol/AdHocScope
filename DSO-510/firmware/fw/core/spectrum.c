#include "spectrum.h"

int spectrum_size(int n) {
    if (n < SPEC_MIN) return 0;
    int m = SPEC_MIN;
    while (m < SPEC_MAX && 2 * m <= n) m *= 2;
    return m;
}

static float root(float x) { return x > 0 ? __builtin_sqrtf(x) : 0; }

/* cos and sin of half the angle: from those of pi/2 every power of two follows without a table. */
static void halve(float *c, float *s) {
    float h = root((1.0f + *c) * 0.5f);
    *s = *s / (2.0f * h);
    *c = h;
}

/* cos and sin of 2 pi / n, n a power of two >= 4. */
static void step_of(int n, float *c, float *s) {
    *c = 0; *s = 1;
    for (int l = 4; l < n; l *= 2) halve(c, s);
}

/* In place, decimation in time: m complex points, re and im interleaved. */
static void fft(float *z, int m) {
    for (int i = 1, j = 0; i < m; i++) {
        int bit = m >> 1;
        for (; j & bit; bit >>= 1) j ^= bit;
        j |= bit;
        if (i < j) {
            float r = z[2 * i], q = z[2 * i + 1];
            z[2 * i] = z[2 * j]; z[2 * i + 1] = z[2 * j + 1];
            z[2 * j] = r; z[2 * j + 1] = q;
        }
    }
    float c = -1, s = 0;                    /* of 2 pi / len, len = 2 */
    for (int len = 2; len <= m; len *= 2) {
        if (len == 4) { c = 0; s = 1; }
        else if (len > 4) halve(&c, &s);
        float wr = 1, wi = 0;
        for (int k = 0; k < len / 2; k++) {
            for (int a = k; a < m; a += len) {
                int b = a + len / 2;
                float tr = wr * z[2 * b] - wi * z[2 * b + 1], ti = wr * z[2 * b + 1] + wi * z[2 * b];
                z[2 * b] = z[2 * a] - tr; z[2 * b + 1] = z[2 * a + 1] - ti;
                z[2 * a] += tr; z[2 * a + 1] += ti;
            }
            float t = wr * c + wi * s;      /* w *= e^(-2 pi i / len) */
            wi = wi * c - wr * s;
            wr = t;
        }
    }
}

void spectrum_run(float *x, int n) {
    int m = n / 2;
    float mean = 0;
    for (int i = 0; i < n; i++) mean += x[i];
    mean /= (float)n;
    float c, s, wr = 1, wi = 0;
    step_of(n, &c, &s);
    for (int i = 0; i < n; i++) {
        x[i] = (x[i] - mean) * (0.5f - 0.5f * wr);
        float t = wr * c - wi * s;
        wi = wi * c + wr * s;
        wr = t;
    }
    fft(x, m);                              /* even samples are the real parts, odd the imaginary ones */

    /* |X| = window sum (n / 2) * amplitude / 2 */
    float scale = 4.0f / (float)n;
    x[0] = 0;                               /* the mean is taken away */
    float ur = c, ui = -s;                  /* e^(-2 pi i k / n), k = 1 */
    for (int k = 1; k <= m / 2; k++) {
        int j = m - k;
        float ar = x[2 * k], ai = x[2 * k + 1], br = x[2 * j], bi = x[2 * j + 1];
        float er = 0.5f * (ar + br), ei = 0.5f * (ai - bi);     /* spectrum of the even samples */
        float or_ = 0.5f * (ai + bi), oi = 0.5f * (br - ar);    /* and of the odd ones */
        float tr = ur * or_ - ui * oi, ti = ur * oi + ui * or_;
        float low = root((er + tr) * (er + tr) + (ei + ti) * (ei + ti));
        float high = root((er - tr) * (er - tr) + (ei - ti) * (ei - ti));
        /* bins k and m-k; kept at 2k and 2j until the amplitudes are packed below */
        x[2 * k] = low * scale;
        if (j != k) x[2 * j] = high * scale;
        float t = ur * c + ui * s;
        ui = ui * c - ur * s;
        ur = t;
    }
    for (int k = 1; k < m; k++) x[k] = x[2 * k];
}

float spectrum_peak(const float *amp, int bins, float floor, float *amplitude) {
    int at = 0;
    float top = floor;
    for (int k = 2; k < bins; k++)
        if (amp[k] > top) { top = amp[k]; at = k; }
    *amplitude = at ? top : 0;
    if (!at || at + 1 >= bins) return (float)at;
    /* Hann window: the true place between two bins follows from the larger neighbour */
    float l = amp[at - 1], r = amp[at + 1], side = r >= l ? r : l;
    float d = (2.0f * side - top) / (top + side);
    if (d < 0) d = 0;
    if (d > 0.5f) d = 0.5f;
    *amplitude = top * (1.0f + 0.71f * d * d);   /* what the bin lost by the tone being off its centre */
    return r >= l ? (float)at + d : (float)at - d;
}

float spectrum_db(float x) {
    union { float f; uint32_t u; } v = {x};
    int e = (int)((v.u >> 23) & 255u) - 127;
    v.u = (v.u & 0x007FFFFFu) | 0x3F800000u;              /* mantissa in 1..2 */
    float t = (v.f - 1.0f) / (v.f + 1.0f), t2 = t * t;   /* ln m = 2 atanh t */
    float log2 = (float)e + 2.8853901f * t * (1.0f + t2 * (0.33333333f + t2 * (0.2f + t2 * 0.14285714f)));
    return 6.0205999f * log2;
}
