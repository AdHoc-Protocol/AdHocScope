#include "heap.h"
#include <stdint.h>

/* Blocks lie one after the other; each starts with its size ( payload included, multiple of 8 ) and the
   "used" flag in bit 0. Free neighbours are joined while searching. */
typedef struct { uint32_t size; uint32_t pad; } block_t;

static uint8_t *lo, *hi;
static size_t unused, least;

#define SIZE(b) ((b)->size & ~1u)
#define USED(b) ((b)->size & 1u)
#define NEXT(b) ((block_t *)((uint8_t *)(b) + SIZE(b)))

void heap_init(void *arena, size_t size) {
    lo = arena;
    hi = lo + (size & ~(size_t)7);
    ((block_t *)lo)->size = (uint32_t)(hi - lo);
    unused = least = (size_t)(hi - lo);
}

static void join(block_t *b) {
    for (block_t *q = NEXT(b); (uint8_t *)q < hi && !USED(q); q = NEXT(b)) b->size += q->size;
}

void *heap_alloc(size_t n) {
    if (n > (size_t)(hi - lo)) return 0;
    uint32_t need = (uint32_t)((n + 7u) & ~(size_t)7) + sizeof(block_t);
    for (block_t *b = (block_t *)lo; (uint8_t *)b < hi; b = NEXT(b)) {
        if (USED(b)) continue;
        join(b);
        if (b->size < need) continue;
        if (b->size - need >= sizeof(block_t) + 8u) {
            block_t *rest = (block_t *)((uint8_t *)b + need);
            rest->size = b->size - need;
            b->size = need;
        }
        unused -= b->size;
        if (unused < least) least = unused;
        b->size |= 1u;
        return b + 1;
    }
    return 0;
}

void heap_free(void *p) {
    if (!p) return;
    block_t *b = (block_t *)p - 1;
    if (!USED(b)) return;
    b->size &= ~1u;
    unused += b->size;
}

size_t heap_size_of(const void *p) {
    return SIZE((const block_t *)p - 1) - sizeof(block_t);
}

size_t heap_free_bytes(void) {
    size_t n = 0;
    for (block_t *b = (block_t *)lo; (uint8_t *)b < hi; b = NEXT(b))
        if (!USED(b)) {
            join(b);
            n += SIZE(b) - sizeof(block_t);
        }
    return n;
}

size_t heap_unused(void) { return unused; }
size_t heap_least(void) { return least; }
