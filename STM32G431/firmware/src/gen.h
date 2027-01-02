/* The two generators: a square wave of TIM4 on PB9 and an arbitrary wave of DAC3 through OPAMP3 on PB1. Both pins are
   also inputs of the instrument ( D9; B1 and D1 ), so it can look at what it makes without a wire. */
#pragma once
#include <stdint.h>

#define GEN_TABLE  512u                 /* values of the table played, and of a table of the user as it is kept */
#define SQUARE_PIN 9u                   /* of GPIOB */
#define GEN_AMPLIFIER 3u                /* OPAMP3 follows DAC3 to PB1: not an amplifier of an input */

enum { WAVE_SINE, WAVE_TRIANGLE, WAVE_SAW, WAVE_SQUARE, WAVE_NOISE, WAVE_DC, WAVE_TABLE };

typedef struct {
    uint8_t  on, shape;
    uint16_t amplitude, offset, duty;       /* codes of the converter, permille */
    uint32_t hz;
} gen_wave_t;

typedef struct {
    uint8_t  on;
    uint16_t duty;
    uint32_t hz;
} gen_square_t;

void gen_init(void);
void gen_square(const gen_square_t *s);
int  gen_square_on(void);                              /* its pin is the timer's */
void gen_wave(const gen_wave_t *w);
void gen_table(const uint16_t *values, uint32_t n);    /* one period for WAVE_TABLE; takes effect with gen_wave */
void gen_stop(void);                                    /* before the clock of the core changes */

uint64_t gen_square_mhz(void);                          /* what is really made, millihertz */
uint64_t gen_wave_mhz(void);
