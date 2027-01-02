#pragma once
#include <stdint.h>
/* Single-producer / single-consumer byte FIFO; one side may run in an interrupt. The producer only
   writes `head`, the consumer only writes `tail` (free-running counters, size a power of two). */
typedef struct {
    uint8_t *buf;
    uint32_t mask;              /* size - 1 */
    volatile uint32_t head;     /* total bytes ever written */
    volatile uint32_t tail;     /* total bytes ever read */
} bytefifo_t;

void bf_init(bytefifo_t *f, uint8_t *buf, uint32_t size);    /* size must be a power of two */
uint32_t bf_used(const bytefifo_t *f);
uint32_t bf_space(const bytefifo_t *f);
/* Producer: append up to n bytes (only what fits). Returns bytes written. */
uint32_t bf_write(bytefifo_t *f, const uint8_t *p, uint32_t n);
/* Producer: the free contiguous span at the head ( *n bytes of it, maybe 0 ); bf_commit appends what was
   written there. */
uint8_t *bf_reserve(bytefifo_t *f, uint32_t *n);
void bf_commit(bytefifo_t *f, uint32_t n);
/* Consumer: remove up to max bytes. Returns bytes read. */
uint32_t bf_read(bytefifo_t *f, uint8_t *p, uint32_t max);
/* Consumer: the queued contiguous span at the tail ( *n bytes of it, maybe 0 ), read where it lies; bf_consume
   removes what was taken. */
const uint8_t *bf_peek(const bytefifo_t *f, uint32_t *n);
void bf_consume(bytefifo_t *f, uint32_t n);
/* Consumer: discard everything currently queued. */
void bf_clear(bytefifo_t *f);
