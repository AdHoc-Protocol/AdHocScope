/* The DevEBox board "STM32G431C Ver20": what is wired where ( docs/CHIP.md ). */
#pragma once
#include "chip.h"

#define LED_PORT  GPIOC          /* D2, lit at the low level */
#define LED_PIN   13
#define KEY_PORT  GPIOA          /* K1, to the ground; no resistor on the board */
#define KEY_PIN   0

#define HSE_HZ    8000000u       /* the crystal of the board; 32768 Hz one beside it */

static inline void led(int on) { GPIO_BSRR(LED_PORT) = on ? 1u << (LED_PIN + 16) : 1u << LED_PIN; }
