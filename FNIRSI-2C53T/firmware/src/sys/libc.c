/*
 * What the firmware and the protocol runtime take from the C library: memory, strings, numbers, the allocator over
 * the kernel's heap. Declarations stay the compiler's ( <string.h>, <stdlib.h> ); the code is here.
 * Built with -fno-tree-loop-distribute-patterns: a copy loop must not turn into a call of itself.
 * tests/test_libc_mem.c takes the memory functions alone ( LIBC_MEM_ONLY ).
 */
#include <stddef.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include "heap.h"

/* Word-wise: frames, USB packets and flash pages go through here. */
typedef uint32_t __attribute__((may_alias)) word_t;
/* A word at any address: the core loads it unaligned, in one instruction. */
typedef struct __attribute__((packed, may_alias)) { uint32_t w; } loose_t;

void *memset(void *d, int c, size_t n)
{
    unsigned char *p = d;
    uint32_t w = (unsigned char)c * 0x01010101u;
    while (n && ((uintptr_t)p & 3u)) { *p++ = (unsigned char)c; n--; }
    for (; n >= 16; n -= 16, p += 16) {
        word_t *q = (word_t *)p;
        q[0] = w; q[1] = w; q[2] = w; q[3] = w;
    }
    for (; n >= 4; n -= 4, p += 4) *(word_t *)p = w;
    while (n--) *p++ = (unsigned char)c;
    return d;
}

void *memcpy(void *d, const void *s, size_t n)
{
    unsigned char *p = d;
    const unsigned char *q = s;
    if (n >= 8) {                               /* the destination aligned, the source where it falls */
        while ((uintptr_t)p & 3u) { *p++ = *q++; n--; }
        if (((uintptr_t)q & 3u) == 0) {
            for (; n >= 16; n -= 16, p += 16, q += 16) {
                word_t *t = (word_t *)p;
                const word_t *f = (const word_t *)q;
                uint32_t w0 = f[0], w1 = f[1], w2 = f[2], w3 = f[3];
                t[0] = w0; t[1] = w1; t[2] = w2; t[3] = w3;
            }
        } else {
            for (; n >= 16; n -= 16, p += 16, q += 16) {
                word_t *t = (word_t *)p;
                const loose_t *f = (const loose_t *)q;
                uint32_t w0 = f[0].w, w1 = f[1].w, w2 = f[2].w, w3 = f[3].w;
                t[0] = w0; t[1] = w1; t[2] = w2; t[3] = w3;
            }
        }
    }
    for (; n >= 4; n -= 4, p += 4, q += 4) ((loose_t *)p)->w = ((const loose_t *)q)->w;
    while (n--) *p++ = *q++;
    return d;
}

void *memmove(void *d, const void *s, size_t n)
{
    unsigned char *p = d;
    const unsigned char *q = s;
    if (p <= q || p >= q + n) return memcpy(d, s, n);    /* memcpy copies upwards */
    while (n--) p[n] = q[n];
    return d;
}

int memcmp(const void *a, const void *b, size_t n)
{
    const unsigned char *p = a, *q = b;
    for (; n; n--, p++, q++) if (*p != *q) return *p - *q;
    return 0;
}

#ifndef LIBC_MEM_ONLY

size_t strlen(const char *s) { const char *p = s; while (*p) p++; return (size_t)(p - s); }

int strcmp(const char *a, const char *b)
{
    while (*a && *a == *b) a++, b++;
    return (unsigned char)*a - (unsigned char)*b;
}

int strncmp(const char *a, const char *b, size_t n)
{
    for (; n; n--, a++, b++) {
        if (*a != *b) return (unsigned char)*a - (unsigned char)*b;
        if (!*a) break;
    }
    return 0;
}

char *strcpy(char *d, const char *s) { char *p = d; while ((*p++ = *s++)) { } return d; }

char *strncpy(char *d, const char *s, size_t n)
{
    size_t i = 0;
    for (; i < n && s[i]; i++) d[i] = s[i];
    for (; i < n; i++) d[i] = 0;
    return d;
}

char *strcat(char *d, const char *s) { strcpy(d + strlen(d), s); return d; }

char *strncat(char *d, const char *s, size_t n)
{
    char *p = d + strlen(d);
    while (n-- && *s) *p++ = *s++;
    *p = 0;
    return d;
}

char *strchr(const char *s, int c)
{
    for (;; s++) {
        if (*s == (char)c) return (char *)s;
        if (!*s) return NULL;
    }
}

char *strrchr(const char *s, int c)
{
    const char *found = NULL;
    for (;; s++) {
        if (*s == (char)c) found = s;
        if (!*s) return (char *)found;
    }
}

char *strstr(const char *s, const char *what)
{
    size_t n = strlen(what);
    if (!n) return (char *)s;
    for (; *s; s++) if (*s == *what && !strncmp(s, what, n)) return (char *)s;
    return NULL;
}

static int digit_of(char c)
{
    if (c >= '0' && c <= '9') return c - '0';
    c |= 32;
    return c >= 'a' && c <= 'z' ? c - 'a' + 10 : 99;
}

/* The next word of `s` ( then of *save ), cut off at the first of `between`; NULL when none is left. */
char *strtok_r(char *s, const char *between, char **save)
{
    if (!s) s = *save;
    if (!s) return NULL;
    while (*s && strchr(between, *s)) s++;
    if (!*s) { *save = NULL; return NULL; }
    char *end = s;
    while (*end && !strchr(between, *end)) end++;
    if (*end) { *end = 0; *save = end + 1; }
    else *save = NULL;
    return s;
}

/* Base 0, 2..36, with the usual prefixes; an overflow stays at the largest number. */
unsigned long strtoul(const char *s, char **end, int base)
{
    const char *p = s;
    int minus = 0, seen = 0, over = 0;
    unsigned long v = 0;
    while (*p == ' ' || (*p >= '\t' && *p <= '\r')) p++;
    if (*p == '+' || *p == '-') minus = *p++ == '-';
    if ((base == 0 || base == 16) && p[0] == '0' && (p[1] | 32) == 'x' && digit_of(p[2]) < 16) { p += 2; base = 16; }
    else if (base == 0) base = *p == '0' ? 8 : 10;
    for (int d; (d = digit_of(*p)) < base; p++) {
        seen = 1;
        if (v > (~0ul - (unsigned long)d) / (unsigned long)base) over = 1;
        else v = v * (unsigned long)base + (unsigned long)d;
    }
    if (end) *end = (char *)(seen ? p : s);
    return over ? ~0ul : minus ? 0ul - v : v;
}

long strtol(const char *s, char **end, int base) { return (long)strtoul(s, end, base); }

int atoi(const char *s) { return (int)strtoul(s, NULL, 10); }

int abs(int v) { return v < 0 ? -v : v; }

/* ─── Allocator ─── */

void *malloc(size_t n) { return heap_take(n); }

void free(void *p) { heap_give(p); }

void *calloc(size_t count, size_t size)
{
    if (size && count > SIZE_MAX / size) return NULL;
    void *p = heap_take(count * size);
    if (p) memset(p, 0, count * size);
    return p;
}

void *aligned_alloc(size_t align, size_t n) { return align <= 8u ? heap_take(n) : NULL; }

void *realloc(void *p, size_t n)
{
    if (!p) return heap_take(n);
    size_t have = heap_size_of(p);
    if (n <= have) return p;
    void *q = heap_take(n);
    if (q) {
        memcpy(q, p, have);
        heap_give(p);
    }
    return q;
}

/* A broken invariant of the runtime, or no memory left: restart. SCB->AIRCR, system reset request. */
__attribute__((noreturn)) void abort(void)
{
    __asm volatile ("dsb");
    *(volatile uint32_t *)0xE000ED0Cu = 0x05FA0004u;
    for (;;) { }
}
#endif /* LIBC_MEM_ONLY */
