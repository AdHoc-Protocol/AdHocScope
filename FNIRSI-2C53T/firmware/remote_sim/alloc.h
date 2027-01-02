/* Forced into the protocol sources of the virtual instrument: their memory comes from the firmware's own heap,
   of the size it has on the chip ( a 32 bit build has the chip's structure sizes too; a 64 bit one does not ). */
#pragma once
#include <stdlib.h>
#include <malloc.h>

void *sim_malloc(size_t n);
void *sim_recalloc(void *p, size_t count, size_t size);
void *sim_calloc(size_t count, size_t size);
void sim_free(void *p);

#undef _aligned_malloc
#undef _aligned_recalloc
#undef _aligned_free
#define _aligned_malloc(size, align)              sim_malloc(size)
#define _aligned_recalloc(p, count, size, align)  sim_recalloc(p, count, size)
#define _aligned_free(p)                          sim_free(p)
#define malloc(n)      sim_malloc(n)
#define calloc(c, s)   sim_calloc(c, s)
#define free(p)        sim_free(p)

/* Off Windows the runtime asks the C library for alignment: the firmware's heap gives 8, as sys/libc.c on the chip. */
void *sim_aligned(size_t align, size_t n);
#undef aligned_alloc
#define aligned_alloc(a, n) sim_aligned(a, n)
