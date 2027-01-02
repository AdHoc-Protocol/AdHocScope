// The heap of the AdHoc runtime: a first-fit arena of its own, in SRAM4. The application allocates nothing with
// malloc ( its workspaces are lv_malloc's ) and newlib's printf keeps to _malloc_r, so these names are free.
// The main loop only: no locks.
#include "heap.h"
#include <stdint.h>
#include <string.h>

typedef union block {
    struct { uint32_t size, used; } at; // size - of the whole block, header included
    uint64_t align;
} block_t;

#ifdef __arm__
__attribute__((section(".adhoc_heap")))
#endif
static uint64_t arena[ZT_HEAP_BYTES / 8]; // the first allocation formats it
static uint32_t taken, peak;
static uint8_t formatted;

#define FIRST ((block_t *)arena)
#define END ((block_t *)(arena + sizeof arena / sizeof arena[0]))
#define NEXT(b) ((block_t *)((uint8_t *)(b) + (b)->at.size))

void *zt_heap_alloc(size_t size) {
    if (!formatted) {
        FIRST->at.size = sizeof arena;
        FIRST->at.used = 0;
        formatted = 1;
    }
    if (size > sizeof arena) return 0;
    const uint32_t need = (uint32_t)((size + 7u) & ~(size_t)7) + sizeof(block_t);
    for (block_t *b = FIRST; b < END; b = NEXT(b)) {
        if (b->at.used) continue;
        while (NEXT(b) < END && !NEXT(b)->at.used) b->at.size += NEXT(b)->at.size; // free neighbours join here
        if (b->at.size < need) continue;
        if (b->at.size - need >= 2 * sizeof(block_t)) {
            block_t *rest = (block_t *)((uint8_t *)b + need);
            rest->at.size = b->at.size - need;
            rest->at.used = 0;
            b->at.size = need;
        }
        b->at.used = 1;
        taken += b->at.size;
        if (taken > peak) peak = taken;
        return b + 1;
    }
    return 0;
}

void zt_heap_free(void *p) {
    if (!p) return;
    block_t *b = (block_t *)p - 1;
    b->at.used = 0;
    taken -= b->at.size;
}

size_t zt_heap_peak(void) { return peak; }

#ifdef __arm__
void *malloc(size_t size) { return zt_heap_alloc(size); }
void free(void *p) { zt_heap_free(p); }

void *calloc(size_t count, size_t size) {
    if (size && count > SIZE_MAX / size) return 0;
    void *p = zt_heap_alloc(count * size);
    if (p) memset(p, 0, count * size);
    return p;
}

void *aligned_alloc(size_t align, size_t size) { return align <= 8 ? zt_heap_alloc(size) : 0; }

// The runtime ends here when the arena is exhausted or a panic has nowhere to go: a fault, which the firmware's
// handler reports, instead of newlib's abort and the signal machinery it links.
void abort(void) {
    for (;;) __builtin_trap();
}
#endif
