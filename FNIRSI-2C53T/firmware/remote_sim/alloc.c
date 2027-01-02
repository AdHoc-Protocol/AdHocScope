/* The firmware's one heap under the protocol and its caller: as much of it as the instrument has free when a
   computer opens the port, and a note of how full it got. */
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "FreeRTOS.h"
#include "heap.h"

/* 11 KB, as on the chip, in a 32 bit build. With 64 bit pointers the handler lists and the connection are larger:
   11 KB take one session and refuse the next, so that build gets 16 KB and its figures are not the chip's. */
#define SIM_HEAP ((sizeof(void *) > 4 ? 16u : 11u) * 1024u)

static uint64_t memory[SIM_HEAP / 8u];
static int ready;
static size_t least = (size_t)-1;

static void open_heap(void)
{
    if (ready) return;
    heap_init(memory, sizeof memory);
    ready = 1;
    printf("heap: an arena of %u bytes\n", (unsigned)sizeof memory);
}

size_t xPortGetFreeHeapSize(void)
{
    open_heap();
    return heap_unused();
}

void *sim_malloc(size_t n)
{
    open_heap();
    void *p = heap_alloc(n);
    size_t f = heap_least();
    if (!p) printf("heap: no room for %u bytes\n", (unsigned)n);
    if (f < least) { least = f; printf("heap: %u bytes free at the least\n", (unsigned)f); }
    return p;
}

void *pvPortMalloc(size_t n) { return sim_malloc(n); }

void *sim_aligned(size_t align, size_t n)
{
    if (align <= 8u) return sim_malloc(n);
    printf("heap: an alignment of %u bytes, the firmware's heap gives 8\n", (unsigned)align);
    return NULL;
}

void sim_free(void *p) { heap_free(p); }

void *sim_calloc(size_t count, size_t size)
{
    void *p = sim_malloc(count * size);
    if (p) memset(p, 0, count * size);
    return p;
}

void *sim_recalloc(void *p, size_t count, size_t size)
{
    if (!p) return sim_calloc(count, size);
    size_t have = heap_size_of(p), want = count * size;
    void *q = sim_calloc(1, want);
    if (q) {
        memcpy(q, p, have < want ? have : want);
        heap_free(p);
    }
    return q;
}
