#pragma once
#include <stddef.h>

/* A small first-fit heap with coalescing on one static arena: the protocol runtime allocates the connection
   and its queue when a client opens the port and frees them when it closes. Main context only. */
void  heap_init(void *arena, size_t size);      /* arena aligned to 8 */
void *heap_alloc(size_t n);                     /* aligned to 8; NULL when it does not fit */
void  heap_free(void *p);                       /* NULL allowed */
size_t heap_size_of(const void *p);             /* usable bytes of an allocated block */
size_t heap_low_water(void);                   /* the least the arena has had free */
