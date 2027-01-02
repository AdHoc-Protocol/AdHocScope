/* Acquisition: the two ADCs, the logic inputs, the sample memory, the trigger.

   A capture: the converters run into a ring, the program looks for the trigger behind them and stops them when the
   part after it has come. A stream: the same ring, taken away piece by piece.

   Values handed out are in sixteenths of an ADC code ( 0 .. 65520 ); logic samples are bytes, bit 0 is PB8.
   Where the rate asked is the rate the converters run at, they write straight into the ring ( raw ). Otherwise
   ( average, peak ) they run faster into a small ring of their own and an interrupt reduces it into the big one. */
#pragma once
#include "logic_enc.h"
#include <stdint.h>

enum { ACQ_ONE, ACQ_BOTH, ACQ_LOGIC, ACQ_CH2 };     /* Mode; ACQ_ONE is CH1 alone, ACQ_CH2 is CH2 alone */
/* one analog input: the two converters may take it in turns */
#define ACQ_SINGLE(mode) ((mode) == ACQ_ONE || (mode) == ACQ_CH2)
/* a mode of analog inputs that takes the eight logic inputs along, instant by instant */
#define ACQ_MIXED(h) ((h)->mixed && (h)->mode != ACQ_LOGIC)
enum { ACQ_SAMPLE, ACQ_AVERAGE, ACQ_PEAK };         /* Acquire */
enum { TRIG_AUTO, TRIG_NORMAL, TRIG_SINGLE };
enum { SRC_CH1, SRC_CH2, SRC_LOGIC };

typedef struct {
    uint8_t  mode, acquire;
    uint8_t  mixed;                  /* the logic inputs beside the analog ones: ACQ_SAMPLE only */
    uint32_t rate_hz;                /* wished */
    uint16_t length;                 /* instants of a capture */
    uint16_t pretrigger;             /* permille of the length */
} acq_horizontal_t;

typedef struct {
    uint8_t  mode, source, falling, logic_bit, running;
    uint16_t level, hysteresis;      /* ADC codes */
} acq_trigger_t;

typedef struct {
    const uint16_t *ch1, *ch2;       /* 0: not taken */
    const uint8_t  *logic;
    uint32_t values;                 /* in each array */
    uint32_t trigger_index;          /* the instant of the trigger point */
    uint8_t  triggered;
    uint8_t  peak;                   /* two values an instant: lowest, highest */
} acq_frame_t;

#define ACQ_MAX_ONE   6000u          /* instants */
#define ACQ_MAX_BOTH  2900u
#define ACQ_MAX_LOGIC 12000u
#define ACQ_MAX_MIXED_ONE  3900u     /* one input and the logic inputs */
#define ACQ_MAX_MIXED_BOTH 2300u

#define ACQ_MAX_RATE_ONE   5142857u      /* both converters in turn, their clock at 36 MHz */
#define ACQ_MAX_RATE_BOTH  2571428u
#define ACQ_MAX_RATE_LOGIC 6000000u     /* the DMA takes about 10 cycles a transfer */
#define ACQ_MAX_RATE_MIXED 1714285u     /* 42 cycles: a conversion at 36 MHz takes 28, two DMA transfers about 20 */

/* Turbo: the core at 8 MHz * ACQ_TURBO_MUL ( 128 MHz ) for one capture, everything runs that much faster. */
#define ACQ_TURBO_MUL  16u
#define ACQ_TURBO(hz)  ((uint32_t)((uint64_t)(hz) * ACQ_TURBO_MUL / 9u))

void acq_init(void);
/* The front end inverts the input: codes are turned back, so they grow with the voltage. */
void acq_invert(int on);

/* The rate that would be made of a wished one, instants per second. */
float acq_rate(const acq_horizontal_t *h);
/* The instants a capture of these settings has: a reducing one is shorter than what may be asked. */
uint32_t acq_length(const acq_horizontal_t *h);

/* Captures. acq_start() begins to look for one; acq_poll() is 1 once it is taken and *f filled - the converters
   are then stopped and the memory is the caller's until the next acq_start(). */
void acq_start(const acq_horizontal_t *h, const acq_trigger_t *t);
int  acq_poll(acq_frame_t *f);
/* A slow time base ( a record over 100 ms, not Single ): the converters run on and the picture is taken while the
   one before is still being sent. */
int  acq_live(void);                 /* this capture is such a one: it is polled by acq_live_poll() */
/* 1: *f filled, into memory the converters do not write; only when room - the memory given last is free again.
   -1: to be started anew. */
int  acq_live_poll(acq_frame_t *f, int room);
/* Another trigger for a live capture that runs: what the rings hold is kept. 0: it has to be started anew. */
int  acq_retune(const acq_trigger_t *t);
void acq_force(void);                /* take one now */
void acq_stop(void);

/* A stream at rate_hz; eight: bytes ( the upper 8 bits ) in place of values, not with the logic inputs along. */
void acq_stream_start(uint8_t mode, uint8_t acquire, uint32_t rate_hz, int eight, int mixed);
/* The next stretch: *values or *bytes is set - both with the logic inputs along, and *logic is then their count,
   the instants of the stretch - the count is returned ( at most ACQ_PIECE, and no more than room bytes in all ).
   It stays where it is until
   acq_stream_taken(). *lost: instants that went by untaken since the last call. */
#define ACQ_PIECE 512u                  /* values of one stretch */
uint32_t acq_stream_next(const uint16_t **values, const uint8_t **bytes, uint32_t room, uint32_t *logic, uint32_t *lost);
void acq_stream_taken(void);
uint32_t acq_stream_index(void);     /* the instant the next stretch begins with */
float acq_stream_rate(void);
void     acq_watch(void);                               /* while a stream runs: call on every pass of the loop */

/* The stream of the logic inputs alone ( ACQ_LOGIC ) is not taken by acq_stream_next but coded into records. */
void acq_logic_run(void);                                /* on every pass of the loop: code what came */
const logic_record_t *acq_logic_record(void);            /* the oldest finished one, 0 - none; stays until ... */
void acq_logic_sent(void);
