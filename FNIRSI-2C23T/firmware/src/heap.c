// The heap of the AdHoc runtime, the only user of malloc here: a first-fit arena of its own. Main loop only.
#include <stddef.h>
#include <stdint.h>

#include "board.h"

#ifndef HEAP_BYTES
#define HEAP_BYTES 5120u // the protocol reaches 3592 bytes of it: a capture saved to the drive takes a second transmitter
                         // ( make virtual prints the high-water mark ). What the heap has not, the stack has
#endif

typedef union block {
    struct { uint32_t size, used; } at; // size - of the whole block, header included
    uint64_t align;
} block_t;

static uint64_t arena[HEAP_BYTES / 8];
static uint32_t peak; // the highest byte of the arena ever in use: fragmentation included, to size it

uint32_t heap_peak(void) { return peak; }

#define FIRST ((block_t *)arena)
#define END ((block_t *)(arena + sizeof arena / sizeof arena[0]))
#define NEXT(b) ((block_t *)((uint8_t *)(b) + (b)->at.size))

void *malloc(size_t size) {
    if (!FIRST->at.size) FIRST->at.size = sizeof arena;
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
        const uint32_t top = (uint32_t)((uint8_t *)NEXT(b) - (uint8_t *)arena);
        if (top > peak) peak = top;
        return b + 1;
    }
    return 0;
}

void free(void *p) {
    if (!p) return;
    block_t *b = (block_t *)p - 1;
    b->at.used = 0;
}

void *calloc(size_t count, size_t size) {
    if (size && count > SIZE_MAX / size) return 0;
    uint8_t *p = malloc(count * size);
    if (p) for (size_t i = 0; i < count * size; ++i) p[i] = 0;
    return p;
}

void *aligned_alloc(size_t align, size_t size) { return align <= 8 ? malloc(size) : 0; }

// Where the runtime ends on a failed allocation or a panic: the instrument restarts.
_Noreturn void abort(void) {
    for (;;) board_reboot();
}
