/* The acquisition engine: the two converters over the inputs that are on, the hardware trigger timed by a 32-bit
   timer, captures and the stream in the capture memory. */
#pragma once
#include <stdint.h>
#include "inputs.h"
#include "logic_enc.h"

#define CAPTURE_SAMPLES 7168u           /* 16 bits each: 14 KB of SRAM1 ( g431.ld ) */

enum { ACQ_SAMPLE, ACQ_AVERAGE, ACQ_PEAK };
enum { TRIG_AUTO, TRIG_NORMAL, TRIG_SINGLE };

typedef struct {
    uint8_t  acquire;
    uint8_t  gain[INPUTS];              /* 0 .. 6: 1, 2, 4 .. 64 */
    uint16_t pretrigger;                /* permille */
    uint32_t mask;                      /* analog inputs that are on */
    uint32_t logic;                     /* digital inputs that are on: bit n - PBn */
    uint32_t joined[CONVERTERS];        /* groups of pins wired together */
    uint32_t rate_hz, length;           /* samples per second of an input, samples of the fastest input */
} acq_setup_t;

typedef struct {
    uint8_t  mode, source, falling, logic_bit, running;     /* source: an input */
    uint8_t  digital;                   /* the trigger watches PB logic_bit instead of the source */
    uint16_t level, hysteresis;         /* codes as the samples show them, after the gain */
} acq_trigger_t;

/* What a setup comes to. */
typedef struct {
    layout_t layout;
    float    rate_hz;                   /* samples per second of the fastest input, as made */
    uint32_t length;                    /* samples of the fastest input in a capture */
    uint32_t step;                      /* core clocks from a sample of the fastest input to the next */
    uint32_t period[CONVERTERS];        /* core clocks of a sequence of block b */
    uint32_t phase[CONVERTERS];         /* core clocks block b starts after the first */
    uint32_t ring[CONVERTERS];          /* values the DMA of block b turns over: whole sequences */
    uint32_t base[CONVERTERS];          /* where its ring begins in the capture memory */
    uint32_t logic;                     /* digital inputs, 0 - none */
    uint32_t logic_step, logic_ring, logic_base;            /* their sampling, core clocks; their ring */
    uint32_t reduce;                   /* Peak: raw readings in an instant, else 1 */
    uint16_t scale;                     /* codes = value / scale */
    uint8_t  continuous;                /* the converters run free; else a timer asks each instant */
    uint8_t  oversample;                /* log2 of readings averaged by the converter into a value */
    uint8_t  peak;                      /* two values an instant */
} acq_plan_t;

/* A capture, as the Frame of the description carries it: an entry for each input, a block for each converter. */
typedef struct {
    uint32_t inputs;                    /* the mask of what is in it */
    uint32_t n;                         /* entries */
    uint32_t period[INPUTS], lanes[INPUTS];
    uint16_t count[INPUTS];             /* the types of these arrays are those of the lists of the pack */
    int64_t  first[INPUTS];             /* core clocks from the trigger to sample 0 */
    uint8_t  start[INPUTS], gain[INPUTS];
    uint8_t  blocks, converter[CONVERTERS], width[CONVERTERS];
    uint16_t values[CONVERTERS];
    const uint8_t *packed;              /* 12-bit codes, the blocks one after another */
    uint32_t packed_bytes;
    const uint16_t *fine;               /* or finer values ( scale > 1 ) */
    uint32_t fine_count;
    const uint16_t *logic;              /* PB0 .. PB15, a value a sample */
    uint32_t logic_pins, logic_period, logic_count;
    int64_t  logic_first;
    uint8_t  triggered;
} acq_frame_t;

void acq_init(void);
void acq_clock(uint32_t profile);       /* the chip driven as this: converters recalibrated, the supply measured */
uint32_t acq_profile(void);
uint32_t acq_vdda_mv(void);

void acq_plan(const acq_setup_t *s, acq_plan_t *p);

void acq_start(const acq_setup_t *s, const acq_trigger_t *t);
/* 1: a capture is ready in f. 2: a picture of a slow capture, which goes on - no other look until f has gone out. */
int  acq_poll(acq_frame_t *f);
int  acq_live(void);                    /* the capture under way is a slow one, shown while it goes on */
int  acq_retrigger(const acq_trigger_t *t);     /* 1: such a capture takes this trigger without starting anew */
void acq_force(void);
void acq_stop(void);

/* The stream: instants into packs of bytes, without gaps unless lost. An instant is a value of each input, in their
   order; offset[] - core clocks from the instant to the sample of each. The bytes are in the capture memory; a pack is
   put together in the scratch chunk 0 or 1. */
void acq_stream_start(const acq_setup_t *s, uint32_t stream_hz, uint32_t bits, acq_plan_t *p);
void acq_stream_offsets(uint32_t *offset);  /* one for each input, in their order */
uint32_t acq_stream_next(uint32_t scratch, const uint8_t **bytes, uint32_t *first_index, uint32_t *lost);

/* With digital lines alone the stream is records ( logic_enc.h ) instead: run puts what came into them, next gives the
   one to send ( 0 - none ), which stays in place until sent. */
void acq_logic_run(void);
const logic_head_t *acq_logic_next(void);
void acq_logic_sent(void);
