#pragma once
#include <stdint.h>

/* Smoothing of the trace the way instruments do it.
     High resolution: an output sample is the mean of `boxcar` readings of the ADC taken one after another, so it costs
     nothing while the converter has speed to spare for the time base.
     Enhanced resolution: where it has none, a linear-phase FIR with a bell-shaped ( Gaussian ) weighting, with the
     filter lengths of the ERES of LeCroy - 0.5, 1 and 2 bits are 3, 5 and 25 taps. No overshoot, no ringing; the
     bandwidth goes down, -3 dB at about 0.13 / sigma of the sample rate.
   Levels aim at 1, 2 and 3 bits more than the 8 of the converter. Values come out finer than one ADC code:
   code + ( fine - 8 ) / 16, `fine` being 4 bits a sample, two samples a byte, the first in the low half - the way
   the protocol keeps its list of them. */

typedef enum { SMOOTH_OFF, SMOOTH_LOW, SMOOTH_MEDIUM, SMOOTH_HIGH, SMOOTH_NUM } smooth_level_t;

#define SMOOTH_MIN_TICKS 20u                 /* the fastest one stream of the ADC goes: 240 MHz / 20 */

typedef struct {
    uint16_t boxcar;                         /* readings averaged into one sample, 1 - none */
    uint8_t fir;                             /* 0 - none, else the kernel of smooth_fir */
} smooth_t;

/* ticks: of the 240 MHz sample timer per output sample. Under SMOOTH_MIN_TICKS * 2 there is no speed to spare. */
smooth_t smooth_plan(int level, uint32_t ticks);

/* Averaging, fed in pieces as the readings arrive. */
typedef struct {
    uint32_t sum;
    uint32_t recip;                          /* 2^31 / boxcar, rounded up: a mean without a division */
    uint16_t have, boxcar;
} boxcar_t;
void boxcar_begin(boxcar_t *b, uint16_t boxcar);
/* Takes n readings, writes the samples that become complete to codes[at...] and their fine part, returns the new at.
   max: samples there is room for; at is even or the nibble beside it is kept. */
uint32_t boxcar_run(boxcar_t *b, const uint8_t *in, uint32_t n, uint8_t *codes, uint8_t *fine, uint32_t at, uint32_t max);

/* The kernel over a whole record, in place. fine_in: codes carry a fine part already ( from the averaging ). */
void smooth_fir(uint8_t *codes, uint8_t *fine, uint32_t n, int kernel, int fine_in);

/* Sample i in sixteenths of a code. */
static inline int smooth_value(const uint8_t *codes, const uint8_t *fine, uint32_t i) {
    return codes[i] * 16 + ((fine[i >> 1] >> ((i & 1u) * 4u)) & 0xF) - 8;
}

static inline void smooth_put(uint8_t *codes, uint8_t *fine, uint32_t i, int v16) {
    int code = (v16 + 8) >> 4;
    unsigned shift = (i & 1u) * 4u;
    codes[i] = (uint8_t)code;
    fine[i >> 1] = (uint8_t)((fine[i >> 1] & ~(0xFu << shift)) | (unsigned)(v16 - code * 16 + 8) << shift);
}
