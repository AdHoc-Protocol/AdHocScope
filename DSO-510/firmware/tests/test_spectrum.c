#include <math.h>
#include <stdio.h>
#include "spectrum.h"
#include "test.h"

static float x[SPEC_MAX];

static void tone(int n, float cycles, float a, float mean) {
    for (int i = 0; i < n; i++) x[i] = mean + a * sinf(6.2831853f * cycles * (float)i / (float)n + 0.3f);
}

void test_spectrum(void) {
    CHECK(spectrum_size(63) == 0 && spectrum_size(64) == 64 && spectrum_size(1200) == 1024 && spectrum_size(4800) == 2048);
    for (int n = 64; n <= SPEC_MAX; n *= 2)
        for (float c = 5; c < 8; c += 0.25f) {                    /* on a bin and between two */
            tone(n, c, 40, 130);
            spectrum_run(x, n);
            float a, k = spectrum_peak(x, n / 2, 1, &a);
            CHECK(fabsf(k - c) < 0.06f);
            CHECK(fabsf(a - 40) < 1.2f);
        }
    /* against the plain transform: every bin of a mix, the top ones included */
    for (int n = 64; n <= 256; n *= 2) {
        float in[256];
        for (int i = 0; i < n; i++) in[i] = x[i] = (float)((i * 73 + i * i * 11) % 251);
        float mean = 0;
        for (int i = 0; i < n; i++) mean += in[i] / (float)n;
        spectrum_run(x, n);
        for (int k = 1; k < n / 2; k++) {
            float re = 0, im = 0;
            for (int i = 0; i < n; i++) {
                float v = (in[i] - mean) * (0.5f - 0.5f * cosf(6.2831853f * (float)i / (float)n));
                re += v * cosf(6.2831853f * (float)k * (float)i / (float)n);
                im -= v * sinf(6.2831853f * (float)k * (float)i / (float)n);
            }
            CHECK(fabsf(x[k] - sqrtf(re * re + im * im) * 4 / (float)n) < 0.05f);
        }
    }
    for (int i = 0; i < 256; i++) x[i] = 128;                      /* nothing but the mean: no peak */
    spectrum_run(x, 256);
    float a;
    CHECK(spectrum_peak(x, 128, 0.1f, &a) == 0 && a == 0);
    for (float v = 0.001f; v < 3000; v *= 1.07f) CHECK(fabsf(spectrum_db(v) - 20 * log10f(v)) < 0.1f);
}
