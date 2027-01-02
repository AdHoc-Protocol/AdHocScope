/* Acquisition: the ADC of the input ( PA0 ), the sample memory, the trigger.

   A capture: the converter runs into a ring, the program looks for the trigger behind it and stops it when the part
   after it has come. A stream: the same ring, taken away piece by piece.

   Values handed out are in sixteenths of an ADC code ( 0 .. 65520 ).
   Where the rate asked is the rate the converter runs at, it writes straight into the ring ( raw ). Otherwise
   ( average, peak ) it runs faster into a small ring of its own and an interrupt reduces it into the big one. */
#pragma once
#include <stdint.h>

enum { ACQ_SAMPLE, ACQ_AVERAGE, ACQ_PEAK };                 /* Acquire */
enum { TRIG_FREE, TRIG_AUTO, TRIG_NORMAL, TRIG_SINGLE };    /* TriggerMode */
enum { EDGE_RISING, EDGE_FALLING, EDGE_BOTH };              /* Edge */

typedef struct {
    uint8_t  acquire;
    uint32_t rate_hz;                /* wished */
    uint16_t length;                 /* instants of a capture */
    uint16_t pretrigger;             /* permille of the length */
    uint8_t  live;                   /* a long capture may be given out while the converters go on, see live.h */
} acq_horizontal_t;

typedef struct {
    uint8_t  mode, edge;
    uint16_t level, hysteresis;      /* ADC codes */
} acq_trigger_t;

typedef struct {
    const uint16_t *codes;
    uint32_t values;                 /* in the array */
    uint32_t instants;
    uint32_t trigger_index;          /* the instant of the trigger point */
    uint8_t  triggered;
    uint8_t  peak;                   /* two values an instant: lowest, highest */
    uint8_t  raw;                    /* every value is a code of the converter: sixteenths with nothing below */
    uint8_t  live;                   /* the converters go on: the next one comes by itself, without acq_start() */
    uint16_t record;                 /* of a live one: the instants it has once it is full; instants may be fewer */
} acq_frame_t;

#define ACQ_MAX_RATE 5142857u        /* both converters in turn, their clock at 36 MHz */
#define ACQ_MIN_LENGTH 64u
#ifndef ACQ_MAX_LENGTH
#define ACQ_MAX_LENGTH 4400u         /* instants */
#endif

void acq_init(void);

/* The rate that would be made of a wished one, instants per second. */
float acq_rate(const acq_horizontal_t *h);

/* Captures. acq_start() begins to look for one; acq_poll() is 1 once it is taken and *f filled - the converters
   are then stopped and the memory is the caller's until the next acq_start(). One that takes long ( h->live ) keeps
   them running: f->live, what f->codes shows stays until the next acq_poll() that is 1. */
void acq_start(const acq_horizontal_t *h, const acq_trigger_t *t);
int  acq_poll(acq_frame_t *f);
void acq_force(void);                /* take one now */
void acq_stop(void);

/* A stream at rate_hz; eight: bytes ( the upper 8 bits ) in place of values; logic: the logic line in place of values,
   8 instants a byte. */
void acq_stream_start(uint8_t acquire, uint32_t rate_hz, int eight, int logic);
/* The codes of the logic line: high from `up` on, low again below `down`. Any time, a running stream takes them. */
void acq_stream_levels(uint32_t up, uint32_t down);
/* The next stretch: *values or *bytes is set, the count is returned ( at most max ). It stays where it is until
   acq_stream_taken(). *lost: instants that went by untaken since the last call. */
/* A stream is made ready piece by piece in two stages, ACQ_STAGE_BYTES each, at the end of the sample memory: one
   can be on its way while the other is filled, and the converters may run as fast as they like. */
#define ACQ_STAGE_BYTES 768u
/* Sixteenths, 2 bytes each; 12 bits, 2 in 3 bytes; the upper 8 bits; the logic line, 8 instants a byte. */
enum { ACQ_CODES, ACQ_PACKED, ACQ_BYTES, ACQ_BITS };
const uint8_t *acq_stream_stage(int stage);
/* The next piece, at most max instants ( of the logic line: at most 2048 ), into a stage: how many ( even; of the
   line: a multiple of 32 ), *kind says how they lie, *lost how many instants went by before them. acq_stream_index() is
   then the instant behind the piece. */
uint32_t acq_stream_next(int stage, uint32_t max, uint32_t *lost, uint8_t *kind);
uint32_t acq_stream_index(void);     /* the instant the next stretch begins with */
float acq_stream_rate(void);
void acq_watch(void);                /* while a stream runs: call on every pass of the loop */

/* 1: the second converter may read the switch of the coupling now - it is not at work, or a live capture has stopped
   both for this moment. acq_adc2_return() then, in either case. */
int  acq_adc2_take(void);
void acq_adc2_return(void);
