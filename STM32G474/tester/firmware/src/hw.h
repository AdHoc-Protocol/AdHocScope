/* The hardware of the tester: the probes, the converters, the timed record and the frequency counter. hw.c drives the
   chip; sim/hw_sim.c stands in for it on a computer, with a simulated part on the probes. */
#pragma once
#include <stdint.h>

#define PROBES 3
#define TIMER_HZ 170000000u                 /* the unit of all times */
#define PERIOD_MARGIN 8u                    /* ticks a period has beyond the conversion */
#define RECORD_MOST_S 20u                   /* the longest record */

/* What a pin does: the values of the Drive enum of the description. */
enum { DRIVE_FLOAT, DRIVE_LOW, DRIVE_HIGH, DRIVE_ANALOG };
enum { R100, R680, R470K, SERIES };

typedef struct {
    uint8_t  drive[PROBES][SERIES];
    uint16_t dac[PROBES];                   /* while drive[p][R470K] is DRIVE_ANALOG */
} hw_pins_t;

typedef struct {
    hw_pins_t before, after, back;
    uint8_t  has_back, sample, buffered;
    uint32_t period_ticks, delay_ticks;
    uint16_t pre, back_at, points;
} hw_record_t;

void     hw_init(void);                     /* after the clocks */
uint32_t hw_ticks(void);                    /* free running, TIMER_HZ */
uint32_t hw_vdda_mv(void);
void     hw_led(int on);
int      hw_button(void);                   /* 1: the button was pressed since the last call */

void     hw_pins(const hw_pins_t *p);
void     hw_idle(void);                     /* all probes to ground through 680 ohm */
/* The average of `averages` readings of each probe, in sixteenths of a code. */
void     hw_read(uint32_t averages, uint32_t sample, int buffered, uint16_t out[PROBES]);

/* 0: the record cannot be made as asked. Fills `period` with the period really used. */
int      hw_record_check(const hw_record_t *r, uint32_t *period);
/* The pins of `before` are already set and settled. The codes of each probe go to to[probe][0 .. points - 1] as the
   converters give them, by DMA: the arrays are not to be touched until the record is done or stopped. */
void     hw_record_start(const hw_record_t *r, uint16_t *const to[PROBES]);
int      hw_record_done(void);                      /* 1: finished */
void     hw_record_stop(void);

/* Frequency on PA0: `every` - the edges between two captures, `by8` - the input divided by 8 first. */
void     hw_counter_start(uint32_t every, int by8);
void     hw_counter_stop(void);
/* 0: no new capture; 1: the time of one; 2: captures were lost since the last call, `every` is too small. */
int      hw_counter_capture(uint32_t *ticks);
void     hw_duty_start(void);                        /* one period of PA0 and its high part */
int      hw_duty_done(uint32_t *cycle, uint32_t *high);

uint32_t hw_hse_hz(void);                   /* the crystal as measured, 0 - none */
void     hw_uid(uint32_t uid[3]);
