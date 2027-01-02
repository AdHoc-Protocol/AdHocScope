/* The little of the C library that the protocol runtime asks for, on the app's own heap. */
#include <stddef.h>
#include <stdint.h>
#include <string.h>
#include "heap.h"

void *malloc(size_t n) { return heap_alloc(n); }
void  free(void *p) { heap_free(p); }

void *calloc(size_t count, size_t size) {
    if (size && count > SIZE_MAX / size) return 0;
    void *p = heap_alloc(count * size);
    if (p) memset(p, 0, count * size);
    return p;
}

void *aligned_alloc(size_t align, size_t n) { return align <= 8 ? heap_alloc(n) : 0; }

void *realloc(void *p, size_t n) {
    if (!p) return heap_alloc(n);
    size_t have = heap_size_of(p);
    if (n <= have) return p;
    void *q = heap_alloc(n);
    if (q) { memcpy(q, p, have); heap_free(p); }
    return q;
}

void *memmove(void *dst, const void *src, size_t n) {
    uint8_t *d = dst;
    const uint8_t *s = src;
    if (d <= s || d >= s + n) return memcpy(dst, src, n);   /* memcpy copies upwards */
    while (n--) d[n] = s[n];
    return dst;
}

/* The firmware has no printf. The WebSocket codec words a protocol error with it and nothing shows the words: the
   format goes as it is, its numbers are not written. */
int snprintf(char *dst, size_t n, const char *format, ...) {
    size_t len = strlen(format);
    if (n) {
        size_t k = len < n - 1 ? len : n - 1;
        memcpy(dst, format, k);
        dst[k] = 0;
    }
    return (int)len;
}

/* A broken invariant or no memory left: restart. SCB->AIRCR, system reset request. */
__attribute__((noreturn)) void abort(void) {
    __asm volatile("dsb");
    *(volatile uint32_t *)0xE000ED0Cu = 0x05FA0004u;
    for (;;) { }
}
