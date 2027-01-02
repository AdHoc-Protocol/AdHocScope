#pragma once
#include <stdint.h>

/* The settings a capture was taken with: Scope.Frame carries them, to a client and into a capture file. */
typedef struct {
    uint32_t rate_hz;           /* sample rate of the record */
    uint16_t trig_index;        /* sample index of the trigger point ( untriggered: the screen trigger position ) */
    uint16_t offset_pwm;        /* offset PWM used for this record */
    uint8_t vdiv;               /* index into vdiv_mv ( probe factor not applied ) */
    uint8_t coupling_dc;        /* 1 DC, 0 AC */
    uint8_t probe_x10;          /* 1 = x10 probe */
    uint8_t trig_mode;          /* TRIG_* */
    uint8_t edge;               /* 0 rising, 1 falling */
    uint8_t zero_code;          /* ADC code of 0 V ( 128 + offset ) */
    uint8_t trig_level_code;    /* trigger level as ADC code */
    uint8_t triggered;          /* 1 = trigger found; 0 = untriggered Auto capture */
    const uint8_t *fine;        /* sixteenths of a code of the record, 4 bits a sample ( smooth.h ); 0 - none */
} capmeta_t;
