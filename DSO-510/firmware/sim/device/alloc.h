/* Forced into the protocol sources of the virtual instrument: their memory comes from the firmware's own heap,
   so the PC build ( 32 bit, the structure sizes of the chip ) shows whether it is large enough. */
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
