#pragma once
#include <stddef.h>

/* A small first-fit heap with coalescing on one static arena, shared by the kernel, the firmware and the protocol
   runtime ( sys/kernel.c ). The caller guards it against other tasks. */
void   heap_init(void *arena, size_t size);     /* arena aligned to 8 */
void  *heap_alloc(size_t n);                    /* aligned to 8; NULL when it does not fit */
void   heap_free(void *p);                      /* NULL allowed */
size_t heap_size_of(const void *p);             /* usable bytes of an allocated block */
size_t heap_free_bytes(void);                   /* payload of the free blocks */
size_t heap_unused(void);                       /* bytes not allocated, headers included: kept, not counted */
size_t heap_least(void);                        /* the lowest heap_unused() has been */

/* The guarded pair over the firmware's arena ( sys/kernel.c ). */
void  *heap_take(size_t n);
void   heap_give(void *p);
