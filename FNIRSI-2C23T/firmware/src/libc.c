// What the firmware needs of the C library, in place of newlib. Built with -fno-tree-loop-distribute-patterns, so
// these loops are not turned into calls of themselves.
#include <stddef.h>
#include <stdint.h>

// The Cortex-M4 reads and writes a word of normal memory at any address, so whole words go even when the two
// sides are not aligned alike - as the serializer copies the samples behind the header of their pack.
typedef struct __attribute__((packed, may_alias)) { uint32_t v; } word_at_t;
#define WORD(p, i) (((word_at_t *)(p))[i].v)

__attribute__((optimize("O2"))) void *memcpy(void *restrict dst, const void *restrict src, size_t n) {
    uint8_t *d = dst;
    const uint8_t *s = src;
    if (n >= 16) {
        for (; (uintptr_t)d & 3u; --n) *d++ = *s++;
        for (; n >= 16; n -= 16, d += 16, s += 16) {
            WORD(d, 0) = WORD(s, 0);
            WORD(d, 1) = WORD(s, 1);
            WORD(d, 2) = WORD(s, 2);
            WORD(d, 3) = WORD(s, 3);
        }
    }
    for (; n >= 4; n -= 4, d += 4, s += 4) WORD(d, 0) = WORD(s, 0);
    while (n--) *d++ = *s++;
    return dst;
}

void *memmove(void *dst, const void *src, size_t n) {
    uint8_t *d = dst;
    const uint8_t *s = src;
    if (d <= s) return memcpy(dst, src, n);
    while (n--) d[n] = s[n];
    return dst;
}

void *memset(void *dst, int c, size_t n) {
    uint8_t *d = dst;
    uint32_t w = (uint8_t)c * 0x01010101u;
    for (; n && ((uintptr_t)d & 3u); --n) *d++ = (uint8_t)c;
    for (; n >= 4; n -= 4, d += 4) *(uint32_t *)d = w;
    while (n--) *d++ = (uint8_t)c;
    return dst;
}

int memcmp(const void *a, const void *b, size_t n) {
    const uint8_t *x = a, *y = b;
    for (; n; --n, ++x, ++y) if (*x != *y) return *x - *y;
    return 0;
}

size_t strlen(const char *s) {
    size_t n = 0;
    while (s[n]) ++n;
    return n;
}

int strcmp(const char *a, const char *b) {
    while (*a && *a == *b) ++a, ++b;
    return (uint8_t)*a - (uint8_t)*b;
}
