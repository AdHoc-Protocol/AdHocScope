#pragma once
#include <stdint.h>

/* Backlight brightness and the buzzer.
   PA2 is TMR9 CH1 and PB9 is TMR11 CH1 ( read from the stock firmware; NOT yet checked on the instrument ).
   At 100 % the backlight pin is plain GPIO high, as before. TMR9 also drives the calibration pad on CH2 with
   a 1 kHz period: the brightness PWM uses the same one. */
void backlight_level(int percent);       /* 0..100 */
void beep(uint32_t ms);                  /* 2 kHz; returns at once */
void beep_tick(void);                    /* main loop: ends the tone */
