//----------------------------------------------------------------------------------------------------------------------------------
// The little of the C library the AdHoc runtime asks for. The firmware links without libc: a first-fit heap with
// coalescing over a static arena in DDR, and the few string functions missing in the support library.
//
// The runtime allocates a handful of blocks per connection ( receiver, transmitter, queues ) and frees them when the
// connection closes, so the free list stays short.
//----------------------------------------------------------------------------------------------------------------------------------
#include <stddef.h>
#include <stdint.h>
#include <string.h>
#include "heap.h"
#include "../pc_hal.h"

//Block header: size of the block with the header, the low bit set while it is free. 8 bytes keep payloads aligned.
typedef struct block
{
  uint32_t size;
  uint32_t prev;      //size of the block before, 0 for the first
} block;

#define FREE_BIT   1u
#define SIZE(b)    ((b)->size & ~FREE_BIT)
#define IS_FREE(b) ((b)->size & FREE_BIT)

static uint8_t arena[HEAP_BYTES] __attribute__((aligned(8)));
static uint8_t ready;
static uint32_t used_now, used_peak;

static block *next_of(block *b)
{
  uint8_t *p = (uint8_t *)b + SIZE(b);
  return (p < arena + HEAP_BYTES) ? (block *)p : NULL;
}

static void heap_prepare(void)
{
  block *b = (block *)arena;

  b->size = HEAP_BYTES | FREE_BIT;
  b->prev = 0;
  ready = 1;
}

void *malloc(size_t n)
{
  block *b;
  uint32_t need;

  if(!ready)
    heap_prepare();

  if(n > HEAP_BYTES - 2 * sizeof(block))
    return NULL;

  need = (uint32_t)((n + sizeof(block) + 7) & ~(size_t)7);

  for(b = (block *)arena; b; b = next_of(b))
  {
    if(!IS_FREE(b) || (SIZE(b) < need))
      continue;

    if(SIZE(b) - need >= 2 * sizeof(block))
    {
      block *rest = (block *)((uint8_t *)b + need);
      block *after;

      rest->size = (SIZE(b) - need) | FREE_BIT;
      rest->prev = need;
      b->size    = need;
      after      = next_of(rest);

      if(after)
        after->prev = SIZE(rest);
    }
    else
      b->size = SIZE(b);

    used_now += SIZE(b);

    if(used_now > used_peak)
      used_peak = used_now;

    return b + 1;
  }

  return NULL;
}

void free(void *p)
{
  block *b, *n;

  if(!p)
    return;

  b = (block *)p - 1;
  used_now -= SIZE(b);
  b->size |= FREE_BIT;

  n = next_of(b);

  if(n && IS_FREE(n))
    b->size = (SIZE(b) + SIZE(n)) | FREE_BIT;

  if(b->prev)
  {
    block *q = (block *)((uint8_t *)b - b->prev);

    if(IS_FREE(q))
    {
      q->size = (SIZE(q) + SIZE(b)) | FREE_BIT;
      b = q;
    }
  }

  n = next_of(b);

  if(n)
    n->prev = SIZE(b);
}

void *calloc(size_t count, size_t size)
{
  void *p;

  if(size && (count > (size_t)-1 / size))
    return NULL;

  p = malloc(count * size);

  if(p)
    memset(p, 0, count * size);

  return p;
}

void *realloc(void *p, size_t n)
{
  block *b;
  void *q;
  uint32_t have;

  if(!p)
    return malloc(n);

  b = (block *)p - 1;
  have = SIZE(b) - sizeof(block);

  if(n <= have)
    return p;

  q = malloc(n);

  if(q)
  {
    memcpy(q, p, have);
    free(p);
  }

  return q;
}

void *aligned_alloc(size_t align, size_t n)
{
  return (align <= 8) ? malloc(n) : NULL;
}

uint32_t heap_peak(void)
{
  return used_peak;
}

//The runtime has no memory left or one of its invariants broke: the instrument starts again from the card
__attribute__((noreturn)) void abort(void)
{
  pc_hal_reboot();

  for(;;);
}
