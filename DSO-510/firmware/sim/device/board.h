/* The virtual instrument: what the app takes from common/board.h, for the PC. This folder comes first in the
   include path. */
#pragma once
#include <stdint.h>
#include <stdlib.h>
#include "keys.h"

extern volatile uint32_t host_wdt;
#define WDT_CMD host_wdt

extern const uint32_t host_cal_page[];
#define CAL_PAGE host_cal_page

#define BL_PORT 0u
#define BL_PIN  2

void board_init(void);
uint32_t millis(void);
void delay_ms(uint32_t ms);
void board_idle(void);
void keys_init(void);
uint32_t keys_read(void);
void backlight(int on);
void power_off(void);
void batt_adc_init(void);
uint16_t batt_adc_read(void);
