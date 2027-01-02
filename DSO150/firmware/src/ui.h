/* Drawing: the plot, the bars around it, the tile at the right and the menu pages. */
#pragma once
#include <stdint.h>
#include "acq.h"

#define PLOT_Y 18
#define PLOT_H 200
#define PLOT_W 320

void ui_init(void);                  /* the whole screen of the page the panel is on */
void ui_update(void);                /* bars, tile and values; redraws only what changed in them */
void ui_grid(void);                  /* the plot's background and marks, under the trace that is there */
void ui_remote(void);                /* what the screen says while a console is at work: nothing else is drawn then */

/* The trace of a capture. spp: instants a pixel, 16.16; column: where the trigger point goes. */
void ui_trace(const acq_frame_t *f, uint32_t spp, int32_t column, uint32_t zero_code, float uv_per_code);
void ui_no_trace(void);

/* The pixel row of a voltage, relative to the middle of the plot, up positive. */
int32_t ui_px(int32_t uv);

/* Writes a value with three figures: 1.25kHz, -50.0mV. It is `value` of the prefix `prefix`: 0 - millionths. */
enum { MICRO, MILLI, UNIT };
char *ui_value(char *out, int32_t value, int prefix, const char *unit);
char *ui_number(char *out, uint32_t value);
