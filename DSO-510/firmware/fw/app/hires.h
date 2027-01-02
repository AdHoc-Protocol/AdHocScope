#pragma once
#include <stdint.h>

/* The converter read faster than the time base needs: a circular DMA into raw[0..raw_n) and, in its interrupt, the
   averages of `boxcar` readings into codes and their finer part ( smooth.h ). */
void hires_capture_start(uint8_t *raw, uint32_t raw_n, uint8_t *codes, uint8_t *fine, uint32_t n, uint16_t boxcar);
int  hires_capture_done(void);              /* 1: codes[0..n) are in and the converter is stopped */
void hires_stream_start(uint8_t *raw, uint32_t raw_n, uint8_t *codes, uint8_t *fine, uint32_t n, uint16_t boxcar);
uint32_t hires_stream_completed(void);      /* halves of codes[0..n) filled since the start, as adc_ring_completed() */
/* The newest of the ring hires_stream_start() fills, oldest first, into codes and fine: up to n - 2 samples, an even
   number of them. *total: samples since the start. */
uint32_t hires_live_read(uint8_t *codes, uint8_t *fine, uint32_t *total);
