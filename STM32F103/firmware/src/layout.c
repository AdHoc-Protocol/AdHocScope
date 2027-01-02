/* The converters leave a capture somewhere in a ring. It is moved only where it wraps, and only as much as it takes;
   values are taken two, or four, at a time: the Cortex-M3 reads and writes a word at any address. */
#include "layout.h"
#include <string.h>

typedef uint32_t __attribute__((may_alias, aligned(1))) uword_t;

static inline uint32_t swapped(uint32_t w) { return w >> 16 | w << 16; }

static void reverse16(uint16_t *p, uint32_t n) {
    uint32_t i = 0, j = n;
    for (; j - i >= 4; i += 2) {
        j -= 2;
        const uint32_t x = *(uword_t *)(p + i), y = *(uword_t *)(p + j);
        *(uword_t *)(p + i) = swapped(y);
        *(uword_t *)(p + j) = swapped(x);
    }
    while (j - i > 1) { const uint16_t t = p[i]; p[i++] = p[--j]; p[j] = t; }
}
static void reverse8(uint8_t *p, uint32_t n) {
    uint32_t i = 0, j = n;
    for (; j - i >= 8; i += 4) {
        j -= 4;
        const uint32_t x = *(uword_t *)(p + i), y = *(uword_t *)(p + j);
        *(uword_t *)(p + i) = __builtin_bswap32(y);
        *(uword_t *)(p + j) = __builtin_bswap32(x);
    }
    while (j - i > 1) { const uint8_t t = p[i]; p[i++] = p[--j]; p[j] = t; }
}
/* n values from `from` to `to`, which lies above it: from the top down. */
static void copy_up(uint16_t *to, const uint16_t *from, uint32_t n) {
    for (; n >= 2; n -= 2) *(uword_t *)(to + n - 2) = *(const uword_t *)(from + n - 2);
    if (n) *to = *from;
}

/* The window of `len` values from `from` of a ring of `n` as one row. */
uint16_t *row16(uint16_t *ring, uint32_t n, uint32_t from, uint32_t len) {
    if (from + len <= n) return ring + from;
    if (len <= from) {                      /* it fits below its own head: the tail moves up, the head goes before it */
        const uint32_t head = n - from;
        copy_up(ring + head, ring, len - head);
        memcpy(ring, ring + from, head * 2);
    } else {
        reverse16(ring, from); reverse16(ring + from, n - from); reverse16(ring, n);
    }
    return ring;
}
uint8_t *row8(uint8_t *ring, uint32_t n, uint32_t from, uint32_t len) {
    if (from + len <= n) return ring + from;
    if (len <= from) {
        const uint32_t head = n - from;
        uint32_t tail = len - head;
        for (; tail >= 4; tail -= 4) *(uword_t *)(ring + head + tail - 4) = *(const uword_t *)(ring + tail - 4);
        while (tail) { tail--; ring[head + tail] = ring[tail]; }
        memcpy(ring, ring + from, head);
    } else {
        reverse8(ring, from); reverse8(ring + from, n - from); reverse8(ring, n);
    }
    return ring;
}

/* a0 b0 a1 b1 ... -> a0 a1 ... b0 b1 ..., in place, `n` instants. Each block of WEAVE instants is parted through a
   scratch of WEAVE values, then whole blocks are moved along the cycles of their permutation. */
void unshuffle(uint16_t *p, uint32_t n, uint16_t *scratch) {
    const uint32_t q = n / WEAVE, r = n - q * WEAVE;
    for (uint32_t b = 0; b <= q; b++) {
        uint16_t *block = p + 2 * WEAVE * b;
        const uint32_t m = b < q ? WEAVE : r;
        for (uint32_t i = 0; i < m; i++) { scratch[i] = block[2 * i + 1]; block[i] = block[2 * i]; }
        memcpy(block + m, scratch, m * 2);
    }
    uint32_t moved[(WEAVE_MOST / WEAVE * 2 + 31) / 32] = {0};
    for (uint32_t start = 1; start + 1 < 2 * q; start++) {
        if (moved[start / 32] >> (start % 32) & 1u) continue;
        memcpy(scratch, p + start * WEAVE, WEAVE * 2);
        uint32_t at = start;
        for (;;) {
            const uint32_t from = at < q ? 2 * at : 2 * (at - q) + 1;   /* the block that belongs here */
            moved[at / 32] |= 1u << (at % 32);
            if (from == start) break;
            memcpy(p + at * WEAVE, p + from * WEAVE, WEAVE * 2);
            at = from;
        }
        memcpy(p + at * WEAVE, scratch, WEAVE * 2);
    }
    if (r && q) {                        /* the rest of the first input goes before the second one */
        memcpy(scratch, p + 2 * q * WEAVE, r * 2);
        copy_up(p + q * WEAVE + r, p + q * WEAVE, q * WEAVE);
        memcpy(p + q * WEAVE, scratch, r * 2);
    }
}

/* Raw codes into values: turned back for an inverting front end, in sixteenths. swap: the pairs of the two converters
   that take one input in turn lie backwards. */
void widen16(uint16_t *p, uint32_t n, uint32_t x, int swap) {
    const uint32_t both = x | x << 16;
    uword_t *w = (uword_t *)p;
    if (swap) for (uint32_t i = n / 2; i; i--, w++) *w = (swapped(*w) ^ both) << 4;    /* a code of 12 bits stays in its half */
    else      for (uint32_t i = n / 2; i; i--, w++) *w = (*w ^ both) << 4;
    if (n & 1u) p[n - 1] = (uint16_t)((p[n - 1] ^ x) << 4);
}
/* The upper 8 bits of n values, in place: `down` is 4 for raw codes, 8 for values. */
void narrow8(uint16_t *p, uint32_t n, uint32_t x, uint32_t down, int swap) {
    uint8_t *q = (uint8_t *)p;
    const uint32_t both = x | x << 16;
    uint32_t i = 0;
    for (; i + 4 <= n; i += 4) {
        uint32_t a0 = *(const uword_t *)(p + i), a1 = *(const uword_t *)(p + i + 2);
        if (swap) { a0 = swapped(a0); a1 = swapped(a1); }
        a0 = (a0 ^ both) >> down;
        a1 = (a1 ^ both) >> down;
        *(uword_t *)(q + i) = (a0 & 0xFFu) | (a0 >> 8 & 0xFF00u) | (a1 << 16 & 0xFF0000u) | (a1 << 8 & 0xFF000000u);
    }
    if (swap) for (; i < n; i += 2) {                    /* both read before either is written */
        const uint32_t first = p[i + 1], next = p[i];
        q[i] = (uint8_t)((first ^ x) >> down);
        q[i + 1] = (uint8_t)((next ^ x) >> down);
    } else for (; i < n; i++) q[i] = (uint8_t)((p[i] ^ x) >> down);
}
