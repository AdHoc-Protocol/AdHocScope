#ifndef _HEAP_H_
#define _HEAP_H_

#include <stddef.h>

#ifndef HEAP_BYTES
// The queue and the handler lists of the connection, taken once and never let go, and the slots of the serializer,
// taken and given back by each session; up to 1.4 KB ( measured 32-bit on a computer, larger block headers ).
#define HEAP_BYTES (3 * 1024)
#endif

void *heap_alloc(size_t size); // 8-byte aligned, 0 - no room
void *heap_zeroed(size_t count, size_t size);
void *heap_resize(void *p, size_t size);
void heap_free(void *p);
size_t heap_peak(void);        // the most ever taken, headers included

#endif // _HEAP_H_
