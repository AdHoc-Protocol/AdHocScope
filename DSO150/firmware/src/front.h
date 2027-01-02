/* The analog front end of the DSO150: the input range ( PA1 .. PA4 ), the position of the coupling switch ( PA5 ), the
   test signal ( PA7, amplitude PB12 ), the supply of the converters and the flash page the settings are kept in. */
#pragma once
#include <stdint.h>

#define FRONT_RANGES 12u             /* 0: the input grounded inside */

enum { COUPLING_GND, COUPLING_DC, COUPLING_AC };      /* Coupling */

typedef struct {
    uint16_t zero_dc[FRONT_RANGES];  /* ADC code of 0 V */
    uint16_t zero_ac[FRONT_RANGES];
    float    gain;                   /* 5 V calibration */
    uint8_t  encoder_reversed;
} settings_t;

extern settings_t settings;          /* front_init() reads it from the flash, or the defaults */

void front_init(void);
void front_range(uint32_t range);
/* Position of the switch. Only while acq_adc2_free(). */
int  front_coupling(void);
/* Mean of `samples` conversions of the input, sixteenths of a code; vcc: the supply, millivolts. Acquisition stopped. */
uint32_t front_average(uint32_t samples);
uint32_t front_vcc_mv(void);

void settings_defaults(void);
int  settings_store(void);           /* 0: the flash did not take it */

/* Microvolts at the input for one ADC code, nominal ( before the gain ). */
float front_uv_nominal(uint32_t range);

/* The low amplitude of the test signal, millivolts; 0: the board has none. */
#ifdef BOARD_FNIRSI
#define TESTSIG_LOW_MV 0u
#else
#define TESTSIG_LOW_MV 100u
#endif
/* The test signal. hz 1 .. 1 000 000; low: 100 mV instead of 3.3 V. */
void testsig_set(int on, uint32_t hz, uint32_t duty_permille, int low);
uint64_t testsig_millihertz(void);
