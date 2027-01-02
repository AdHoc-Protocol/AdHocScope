#include "hires.h"
#include "adc.h"
#include "smooth.h"
#include <string.h>

static boxcar_t box;
static uint8_t *out, *out_fine;
static uint32_t size;
static volatile uint32_t at, halves;

static void fill_once(const uint8_t *p, uint32_t n) { at = boxcar_run(&box, p, n, out, out_fine, at, size); }

/* The output is a ring of two halves as well: each full one counts, as the halves of the DMA do without averaging. */
static void fill_ring(const uint8_t *p, uint32_t n) {
    uint32_t half = size / 2u, pos = at;
    while (n) {
        uint32_t stop = pos < half ? half : size;
        uint32_t need = (stop - pos) * box.boxcar - box.have, take = n < need ? n : need;
        pos = boxcar_run(&box, p, take, out, out_fine, pos, stop);
        p += take;
        n -= take;
        if (pos == stop) { halves++; if (pos == size) pos = 0; }
    }
    at = pos;
}

static void start(uint8_t *raw, uint32_t raw_n, uint8_t *codes, uint8_t *fine, uint32_t n, uint16_t boxcar,
                  void (*fill)(const uint8_t *, uint32_t)) {
    adc_abort();
    boxcar_begin(&box, boxcar);
    out = codes; out_fine = fine; size = n;
    at = 0; halves = 0;
    adc_ring_hook(fill);
    adc_ring_start(raw, (uint16_t)raw_n);
}

void hires_capture_start(uint8_t *raw, uint32_t raw_n, uint8_t *codes, uint8_t *fine, uint32_t n, uint16_t boxcar) {
    start(raw, raw_n, codes, fine, n, boxcar, fill_once);
}

int hires_capture_done(void) {
    (void)adc_ring_completed();             /* the virtual instrument makes its readings when asked */
    if (at < size) return 0;
    adc_abort();
    return 1;
}

void hires_stream_start(uint8_t *raw, uint32_t raw_n, uint8_t *codes, uint8_t *fine, uint32_t n, uint16_t boxcar) {
    start(raw, raw_n, codes, fine, n, boxcar, fill_ring);
}

uint32_t hires_stream_completed(void) {
    (void)adc_ring_completed();
    return halves;
}

uint32_t hires_live_read(uint8_t *codes, uint8_t *fine, uint32_t *total) {
    (void)adc_ring_completed();             /* the virtual instrument makes its readings when asked */
    adc_ring_hold(1);                       /* its interrupt writes where the copy reads */
    uint32_t half = size / 2u, n = (halves * half + at % half) & ~1u;
    /* the place in the ring is told by `at`, not by n: n runs over after some days, and not by a whole number of rings */
    uint32_t have = halves >= 2u ? size - 2u : n, first = ((at & ~1u) + size - have) % size, head = size - first < have ? size - first : have;
    memcpy(codes, out + first, head);
    memcpy(codes + head, out, have - head);
    if (box.boxcar > 1) {                   /* the finer parts lie two to a byte, hence the pairs */
        memcpy(fine, out_fine + first / 2u, head / 2u);
        memcpy(fine + head / 2u, out_fine, (have - head) / 2u);
    }
    adc_ring_hold(0);
    *total = n;
    return have;
}
