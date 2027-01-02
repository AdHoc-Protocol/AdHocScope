/* The five buttons and the knob. keys_sample() is fed the raw state once a millisecond; what was done with them comes
   out of keys_get(). */
#pragma once
#include <stdint.h>

/* Bits of the raw state: 1 - pressed. */
enum { B_VDIV = 1, B_SEC = 2, B_TRIG = 4, B_OK = 8, B_KNOB = 16, B_UP = 32, B_DOWN = 64 };

enum {
    KEY_NONE,
    KEY_VDIV, KEY_SEC, KEY_TRIG, KEY_OK, KEY_KNOB,                                  /* short */
    KEY_VDIV_LONG, KEY_SEC_LONG, KEY_TRIG_LONG, KEY_OK_LONG, KEY_KNOB_LONG,
    KEY_TURN_UP, KEY_TURN_DOWN,
};

void keys_sample(uint32_t buttons, uint32_t phases);    /* phases: A in bit 0, B in bit 1, of one knob */
void keys_push(uint8_t key);
uint8_t keys_get(void);

/* keys_hw.c */
void keys_init(void);
void keys_scan(void);                                   /* from the millisecond interrupt */
