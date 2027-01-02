// The heap of the AdHoc runtime: a first-fit arena in TCM. Nothing else in the firmware allocates.
// The main loop only: no locks. The arena is taken from the bss; the first allocation formats it.
#include "heap.h"
#include <stdint.h>
#include <string.h>

typedef union block {
  struct { uint32_t size, used; } at; // size - of the whole block, header included
  max_align_t align; // 8 bytes on the Cortex-M, 16 on the computer of the virtual instrument
} block_t;

static block_t arena[HEAP_BYTES / sizeof(block_t)];
static uint32_t taken, peak;
static uint8_t formatted;

#define FIRST ((block_t *)arena)
#define END (arena + sizeof arena / sizeof arena[0])
#define NEXT(b) ((block_t *)((uint8_t *)(b) + (b)->at.size))

void *heap_alloc(size_t size)
{
  if (!formatted)
  {
    FIRST->at.size = sizeof arena;
    FIRST->at.used = 0;
    formatted = 1;
  }

  if (size > sizeof arena)
    return 0;

  const uint32_t need = (uint32_t)((size + sizeof(block_t) - 1) & ~(sizeof(block_t) - 1)) + sizeof(block_t);

  for (block_t *b = FIRST; b < END; b = NEXT(b))
  {
    if (b->at.used)
      continue;

    while (NEXT(b) < END && !NEXT(b)->at.used) // free neighbours join here
      b->at.size += NEXT(b)->at.size;

    if (b->at.size < need)
      continue;

    if (b->at.size - need >= 2 * sizeof(block_t))
    {
      block_t *rest = (block_t *)((uint8_t *)b + need);
      rest->at.size = b->at.size - need;
      rest->at.used = 0;
      b->at.size = need;
    }

    b->at.used = 1;
    taken += b->at.size;

    if (taken > peak)
      peak = taken;

    return b + 1;
  }

  return 0;
}

void heap_free(void *p)
{
  if (!p)
    return;

  block_t *b = (block_t *)p - 1;
  b->at.used = 0;
  taken -= b->at.size;
}

size_t heap_peak(void)
{
  return peak;
}

void *heap_zeroed(size_t count, size_t size)
{
  if (size && count > SIZE_MAX / size)
    return 0;

  void *p = heap_alloc(count * size);

  if (p)
    memset(p, 0, count * size);

  return p;
}

void *heap_resize(void *p, size_t size)
{
  if (!p)
    return heap_alloc(size);

  if (!size)
  {
    heap_free(p);
    return 0;
  }

  const size_t had = (((block_t *)p - 1)->at.size) - sizeof(block_t);

  if (had >= size)
    return p;

  void *q = heap_alloc(size);

  if (q)
  {
    memcpy(q, p, had);
    heap_free(p);
  }

  return q;
}

#ifdef __arm__
void *malloc(size_t size) { return heap_alloc(size); }
void free(void *p) { heap_free(p); }
void *calloc(size_t count, size_t size) { return heap_zeroed(count, size); }
void *realloc(void *p, size_t size) { return heap_resize(p, size); }
void *aligned_alloc(size_t align, size_t size) { return align <= 8 ? heap_alloc(size) : 0; }
#endif
