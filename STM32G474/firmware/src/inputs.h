/* The analog inputs of the board - every pin of the chip that reaches a converter - and the sharing of the five
   converters among those that are on. */
#pragma once
#include <stdint.h>

#define INPUTS     19u
#define CONVERTERS 5u
#define SEQ_MOST   16u                  /* conversions of one regular sequence */

/* The order of Input of the description. */
enum { IN_A0, IN_A1, IN_A2, IN_A3, IN_A4, IN_A5, IN_A6, IN_A7, IN_A8, IN_A9,
       IN_B0, IN_B1, IN_B2, IN_B11, IN_B12, IN_B13, IN_B14, IN_B15, IN_C4 };

typedef struct {
    uint8_t port, pin;                  /* 0 - A, 1 - B, 2 - C */
    uint8_t ch[CONVERTERS];             /* its channel on ADC1 .. ADC5, 0 - the converter does not reach it */
    uint8_t comp, comp_sel;             /* the comparator with the pin on its + input ( 0 - none ) and its INPSEL */
} input_t;

extern const input_t inputs[INPUTS];

/* Which converter converts what, one sequence a converter. */
typedef struct {
    uint8_t blocks;                     /* converters in use */
    uint8_t adc[CONVERTERS];            /* of block b: 0 - ADC1 */
    uint8_t len[CONVERTERS];            /* conversions of its sequence */
    uint8_t seq[CONVERTERS][SEQ_MOST];  /* the input of each */
    uint8_t ch[CONVERTERS][SEQ_MOST];   /* its channel */
    uint8_t smp[CONVERTERS][SEQ_MOST];  /* its sampling time code: 0 - 2.5 cycles, 1 - 6.5 */
    uint8_t ways[INPUTS];               /* blocks that take the input, 0 - it is off */
    uint8_t amp[INPUTS];                /* the amplifier of an input with a gain, 0 - none */
} layout_t;

/* The amplifier's VP_SEL that takes the input, -1 - this amplifier does not reach it. */
int amp_sel(uint32_t amp, uint32_t input);

/* mask - inputs that are on; gain[input] - 0 .. 6; joined - groups of pins wired together; want - converters in turn
   wished for an input, taken only where every input has a converter of its own. */
void layout_make(uint32_t mask, const uint8_t gain[INPUTS], const uint32_t joined[CONVERTERS], uint32_t want,
                 layout_t *l);
