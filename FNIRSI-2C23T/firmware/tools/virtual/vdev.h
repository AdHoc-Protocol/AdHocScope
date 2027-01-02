// The instrument of the virtual 2C23T ( device.c ) for its transport ( net.c ).
#pragma once
#include <stdint.h>

void vdev_init(void);
void vdev_tick(uint32_t elapsed_ms);
uint8_t vdev_busy(void);      // the main loop does not rest ( ui_remote_busy )
void vdev_press(void);        // the key Ok of the front panel
// Whether the screen is off, a sum of its picture, and whether the last screenshot was taken of a screen that was on.
void vdev_screen(unsigned *off, unsigned *picture, unsigned *shot_of_screen);
uint32_t dev_heap_peak(void);
