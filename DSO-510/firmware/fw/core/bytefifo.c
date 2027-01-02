#include "bytefifo.h"
#include <string.h>

#define BF_BARRIER() __asm__ __volatile__("" ::: "memory")   /* data before the index update */

void bf_init(bytefifo_t *f, uint8_t *buf, uint32_t size) {
    f->buf = buf; f->mask = size - 1u; f->head = 0; f->tail = 0;
}

uint32_t bf_used(const bytefifo_t *f) { return f->head - f->tail; }
uint32_t bf_space(const bytefifo_t *f) { return f->mask + 1u - (f->head - f->tail); }

/* Both directions copy the two contiguous spans with memcpy ( word-wise ), not byte by byte with an index mask. */
uint32_t bf_write(bytefifo_t *f, const uint8_t *p, uint32_t n) {
    uint32_t s = bf_space(f), h = f->head, at = h & f->mask;
    if (n > s) n = s;
    uint32_t first = f->mask + 1u - at;
    if (first > n) first = n;
    memcpy(f->buf + at, p, first);
    memcpy(f->buf, p + first, n - first);
    BF_BARRIER();
    f->head = h + n;
    return n;
}

uint8_t *bf_reserve(bytefifo_t *f, uint32_t *n) {
    uint32_t at = f->head & f->mask, s = bf_space(f), end = f->mask + 1u - at;
    *n = s < end ? s : end;
    return f->buf + at;
}

void bf_commit(bytefifo_t *f, uint32_t n) {
    BF_BARRIER();
    f->head += n;
}

uint32_t bf_read(bytefifo_t *f, uint8_t *p, uint32_t max) {
    uint32_t u = bf_used(f), t = f->tail, at = t & f->mask;
    if (max > u) max = u;
    uint32_t first = f->mask + 1u - at;
    if (first > max) first = max;
    memcpy(p, f->buf + at, first);
    memcpy(p + first, f->buf, max - first);
    BF_BARRIER();
    f->tail = t + max;
    return max;
}

const uint8_t *bf_peek(const bytefifo_t *f, uint32_t *n) {
    uint32_t at = f->tail & f->mask, u = bf_used(f), end = f->mask + 1u - at;
    *n = u < end ? u : end;
    return f->buf + at;
}

void bf_consume(bytefifo_t *f, uint32_t n) {
    uint32_t u = bf_used(f);                     /* the FIFO may have been cleared under the reader */
    BF_BARRIER();
    f->tail += n < u ? n : u;
}

void bf_clear(bytefifo_t *f) { f->tail = f->head; }
