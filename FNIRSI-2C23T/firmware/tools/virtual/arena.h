// Forced into heap.c in a build of virtual.mk: the arena's functions get their own names, so that stats.c can stand
// between them and the protocol ( alloc.h ) and count.
#pragma once
#include <stdlib.h>
#include <malloc.h>
#define malloc arena_malloc
#define free arena_free
#define calloc arena_calloc
#define aligned_alloc arena_aligned_alloc
#define abort dev_abort
