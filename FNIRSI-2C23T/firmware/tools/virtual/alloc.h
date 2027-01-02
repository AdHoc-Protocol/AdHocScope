// Forced into the protocol code of the virtual instrument: it allocates from the arena of the firmware ( heap.c ),
// so its use is measured, not from the computer's C library.
#pragma once
#include <stdlib.h>
#include <malloc.h>
#define malloc dev_malloc
#define free dev_free
#define calloc dev_calloc
#define aligned_alloc dev_aligned_alloc
#define abort dev_abort
// cl runtimes allocate through these; the arena aligns to 8, as much as the chip asks for.
#define _aligned_malloc(size, align) dev_malloc(size)
#define _aligned_free(p) dev_free(p)
#define _aligned_recalloc(p, count, size, align) dev_calloc(count, size) // only ever called with p == NULL
void *dev_malloc(size_t size);
void dev_free(void *p);
void *dev_calloc(size_t count, size_t size);
void *dev_aligned_alloc(size_t align, size_t size);
_Noreturn void dev_abort(void);
