/* What a capture or a stream is, apart from the hardware that fills the memory: the plan of a setup, the window of a
   capture in the rings and its bytes, the packs of the stream. No register is touched here: acq.c drives the chip. */
#pragma once
#include "acq.h"
#include "logic_enc.h"

#define GUARD       64u                 /* values of a ring never counted on: the stop takes a moment */
#define RAW_RING    2048u               /* Peak: the raw readings of an input before they are reduced */
#define CHUNK_BYTES 1536u               /* Samples.data: MAX_CHUNK of the description */
/* The end of the capture memory takes two packs of the stream while they go out. */
#define SCRATCH     CHUNK_BYTES         /* values of 16 bits: two chunks */
/* The digital stream: the ring the port is read into, the rest of the memory holds its records until the link takes
   them, so a burst above what the link carries is not lost. */
#define LOGIC_RING  16384u
_Static_assert(LOGIC_DATA == CHUNK_BYTES, "a record is a chunk of the stream");

/* The capture memory, 16 bits each ( g474.ld: SRAM1 and SRAM2 ). */
extern uint16_t capture_memory[CAPTURE_SAMPLES];
#define MEMORY   capture_memory
#define MEMORY8  ((uint8_t *)capture_memory)

/* The capture or stream under way. The hardware side fills it; what it writes at the stop is volatile. */
typedef struct {
    acq_plan_t plan;
    uint8_t  gain[INPUTS];
    uint32_t tick;                      /* core clocks of one count of the time */
    uint64_t t_start;                   /* core clocks from the zero of the time to the event that starts block 0 */
    uint64_t t_logic;                   /* and to logic sample 0 */
    uint32_t lag;                       /* core clocks from a conversion's event to its sampling, the trigger's delay
                                           counted in: as the signal sees it */
    uint32_t pre;                       /* samples of the fastest input before the trigger */
    uint32_t show;                      /* a slow capture that goes on: the samples of the record its pictures are of */
    volatile uint8_t  triggered;
    uint8_t  soft;                      /* the trigger is the converter's watchdog: the crossing is looked for */
    uint8_t  source, falling;           /* of the trigger */
    uint16_t level;                     /* codes */
    volatile uint64_t t_trigger, t_stop;/* counts of the time */
    volatile uint32_t stop_left[CONVERTERS], logic_left;
    volatile uint32_t peak_instants;
    /* Peak: the raw rings and the reducer's place in them. Lows and highs of the instant under way, in the two lanes
       of a word: two inputs, or two halves of the one. */
    uint16_t *raw[2];
    uint32_t raw_done, peak_at, peak_count, peak_low, peak_high;
    /* the stream: instants taken from the rings, and where the next one lies in them; the digital one - instants
       skipped and not told yet */
    uint32_t s_index, s_pos, s_lost;
} acq_run_t;

extern acq_run_t acq_run;

extern const uint16_t acq_smp_half_cycles[8];

/* Core clocks of conversion s of block b, and from its start to the middle of what it reads. */
uint32_t acq_conversion(const acq_plan_t *p, uint32_t b, uint32_t s);
uint32_t acq_sampled_at(const acq_plan_t *p, uint32_t b, uint32_t s);

void acq_core_stream_plan(const acq_setup_t *s, uint32_t stream_hz, acq_plan_t *p);

void acq_core_peak_start(void);                             /* the raw rings at the end of the memory */
void acq_core_reduce(uint32_t end);                         /* raw readings up to `end` into lows and highs */

/* The window of a capture that has stopped, its blocks made contiguous. */
void acq_core_window(acq_frame_t *f);

/* A slow capture shown while it goes on: the rings turn on, and pictures of the newest samples are built beside them,
   each a fifth shorter than the capture, so that the trigger has somewhere to be. */
#define NEVER INT64_MIN
typedef struct {
    uint8_t  automatic, forced, digital, bit;
    uint16_t hysteresis;
    /* kept from picture to picture, core clocks: how far the trigger has been looked for, the event shown last */
    int64_t  looked, shown;
} acq_live_t;
/* 0 - a record of `show` samples of this plan is not one to show while it goes on; else the values the rings and a
   picture beside them take. */
uint32_t acq_core_live_needs(uint32_t show);
int acq_core_live(acq_frame_t *f, acq_live_t *l);   /* 1: a picture is in f; the counters of the rings are noted */

/* The digital stream: the instants that came, into records. */
void acq_core_stream_logic(logic_enc_t *e, uint32_t available);

/* The next pack of the analog stream, put into the scratch chunk 0 or 1: available - instants in the rings not taken yet,
   waited - core clocks since the last pack. */
uint32_t acq_core_stream(uint32_t available, uint32_t waited, uint32_t bits, uint32_t scratch,
                         const uint8_t **bytes, uint32_t *first_index, uint32_t *lost);
