#ifndef _HEAP_H_
#define _HEAP_H_

#include <stddef.h>

#ifndef HEAP_BYTES
#define HEAP_BYTES (4 * 1024) // up to 1.5 KB taken ( measured 32-bit on a computer ); a session takes and gives back
                             // the slots of its parser and serializer, packs take nothing
#endif

void *heap_alloc(size_t size); // 8-byte aligned, 0 - no room
void *heap_zeroed(size_t count, size_t size);
void *heap_resize(void *p, size_t size);
void heap_free(void *p);
size_t heap_peak(void);        // the most ever taken, headers included

#endif // _HEAP_H_
