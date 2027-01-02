#pragma once
#include <stdint.h>

/* Amplitude spectrum of a capture. Pure: no hardware, no libm. */

#define SPEC_MIN 64
#define SPEC_MAX 2048            /* samples taken at most; a power of two */

/* The largest power of two of SPEC_MIN..SPEC_MAX that is <= n; 0: n is shorter than SPEC_MIN. */
int spectrum_size(int n);

/* x[0..n): n a power of two from spectrum_size(). Takes the mean away, applies a Hann window and leaves in
   x[0..n/2) the amplitude of each bin, in the units of the input: a sine of amplitude a gives a in its bin.
   Bin k is at k * rate / n. */
void spectrum_run(float *x, int n);

/* The strongest bin above the leak of the mean, its place refined between the bins: 0 when all are below floor.
   *amplitude gets its value. amp holds bins 0..bins-1. */
float spectrum_peak(const float *amp, int bins, float floor, float *amplitude);

/* 20 * log10(x), x > 0; error below 0.1 dB. */
float spectrum_db(float x);
