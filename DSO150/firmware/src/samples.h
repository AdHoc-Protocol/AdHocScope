/* What is done to the sample memory between the converters and whoever reads it: a window of the ring made into one
   array, codes turned into sixteenths or packed into bytes. All in place, a word at a time: no second buffer, and no
   register is touched here, so tests/samples_test.c runs it on a PC.

   Words are read and written through __builtin_memcpy: the compiler makes one LDR / STR of it, which the Cortex-M3 does
   at any half word. */
#pragma once
#include <stdint.h>

static inline uint32_t samples_get(const void *p) { uint32_t w; __builtin_memcpy(&w, p, 4); return w; }
static inline void samples_set(void *p, uint32_t w) { __builtin_memcpy(p, &w, 4); }
/* GCC makes one ROR of this; by 0 it is the word itself. */
static inline uint32_t samples_ror(uint32_t w, uint32_t by) { return w >> (by & 31u) | w << ((32u - by) & 31u); }

/* n values copied from the first one on: right also into memory below, where the two overlap. */
static __attribute__((noinline)) void samples_copy_up(uint16_t *to, const uint16_t *from, uint32_t n) {
    for (; n >= 2; n -= 2, to += 2, from += 2) samples_set(to, samples_get(from));
    if (n) *to = *from;
}
/* The same from the last one on: right also into memory above. */
static inline void samples_copy_down(uint16_t *to, const uint16_t *from, uint32_t n) {
    while (n >= 2) { n -= 2; samples_set(to + n, samples_get(from + n)); }
    if (n) *to = *from;
}

/* n values turned end for end; where two words meet it is done value by value. */
static __attribute__((noinline)) void samples_reverse(uint16_t *p, uint32_t n) {
    uint16_t *e = p + n;
    while (e - p >= 4) {
        e -= 2;
        const uint32_t a = samples_get(p), b = samples_get(e);
        samples_set(p, samples_ror(b, 16));
        samples_set(e, samples_ror(a, 16));
        p += 2;
    }
    if (e - p >= 2) { const uint16_t t = *p; *p = e[-1]; e[-1] = t; }
}

/* The window of `len` values that begins at value `from` of a ring of n, as one array; where it lies is returned.
   Nothing is moved unless it crosses the end of the ring. Then the two pieces are brought together by one move of each,
   into the room the window leaves free ( n - len values ); where that room holds neither piece, the whole ring is
   turned. With `from`, n and len even the array begins at an even value of the ring, that is at a word. */
static inline uint16_t *samples_window(uint16_t *ring, uint32_t n, uint32_t from, uint32_t len) {
    if (from + len <= n) return ring + from;
    const uint32_t head = n - from, tail = len - head;       /* up to the end of the ring, and on from its start */
    if (tail <= n - len) {                                   /* the head moves down by the tail, the tail goes after it */
        uint16_t *to = ring + from - tail;
        samples_copy_up(to, ring + from, head);
        samples_copy_up(to + head, ring, tail);
        return to;
    }
    if (head <= n - len) {                                   /* the tail moves up by the head, the head goes before it */
        samples_copy_down(ring + head, ring, tail);
        samples_copy_up(ring, ring + from, head);
        return ring;
    }
    samples_reverse(ring, from);
    samples_reverse(ring + from, head);
    samples_reverse(ring, n);
    return ring;
}

/* n codes of 12 bits into sixteenths of a code. swapped: the converters took the input in turn and each pair lies
   backwards; n is then even, and the pair is turned by the same rotation that shifts it. */
static inline void samples_sixteenths(uint16_t *p, uint32_t n, int swapped) {
    if (swapped) {
        for (; n >= 2; n -= 2, p += 2) samples_set(p, samples_ror(samples_get(p), 12));
        return;
    }
    for (; n >= 2; n -= 2, p += 2) samples_set(p, samples_get(p) << 4);
    if (n) *p = (uint16_t)(*p << 4);
}

/* The byte at bit `by` of each of the two values of a word, next to each other in the low half; the high half is left
   over. */
static inline uint32_t samples_two_bytes(uint32_t w, uint32_t by) {
    const uint32_t x = w >> by & 0x00FF00FFu;
    return x | x >> 8;
}

/* n values into bytes: the eight bits from bit `by` on ( 4: of a code, 8: of sixteenths ). turn: 16 when each pair
   lies backwards ( n is then even ), else 0. q may be p itself: a byte is written behind the values still to be read. */
static inline void samples_bytes(uint8_t *q, const uint16_t *p, uint32_t n, uint32_t by, uint32_t turn) {
    for (; n >= 4; n -= 4, p += 4, q += 4) {
        const uint32_t a = samples_ror(samples_get(p), turn), b = samples_ror(samples_get(p + 2), turn);
        samples_set(q, (samples_two_bytes(a, by) & 0xFFFFu) | samples_two_bytes(b, by) << 16);
    }
    if (n >= 2) {
        const uint32_t two = samples_two_bytes(samples_ror(samples_get(p), turn), by);
        q[0] = (uint8_t)two;
        q[1] = (uint8_t)(two >> 8);
        n -= 2; p += 2; q += 2;
    }
    if (n) *q = (uint8_t)(*p >> by);
}

/* The logic line of n values ( n a multiple of 32 ), 8 a byte, the first one in bit 0: a value from `up` makes it high,
   one below `down` ( <= up ) makes it low, between them it stays; *state ( 0, 1 ) goes from call to call. `by`: 0 for
   codes, 4 for sixteenths; `turn` as above. q may be p itself.

   Two values are compared at once, and the line of 32 of them is solved by one addition: line[i] = up[i] | line[i-1] &
   down[i] is the carry of down + up, where up[i] sets a carry and down[i] passes it on. */
#ifdef __clang__ /* the virtual instrument: it knows no optimize() */
static __attribute__((noinline, unused))
#else
static __attribute__((noinline, optimize("O3"), unused))
#endif
void samples_bits(uint8_t *q, const uint16_t *p, uint32_t n, uint32_t by, uint32_t turn, uint32_t up, uint32_t down,
                  uint32_t *state) {
    const uint32_t ups = up * 0x10001u, downs = down * 0x10001u;
    uint32_t carry = *state;
    for (; n >= 32; n -= 32, q += 4) {
        uint32_t u = 0, d = 0;
        for (int i = 0; i < 16; i++, p += 2) {
            const uint32_t x = (samples_ror(samples_get(p), turn) >> by & 0x0FFF0FFFu) | 0x80008000u;
            const uint32_t a = x - ups, b = x - downs;            /* bits 15, 31: not below */
            u = u >> 2 | (a & 0x80000000u) | (a << 15 & 0x40000000u);
            d = d >> 2 | (b & 0x80000000u) | (b << 15 & 0x40000000u);
        }
        const uint64_t sum = (uint64_t)d + u + carry;
        carry = (uint32_t)(sum >> 32);
        samples_set(q, (((uint32_t)sum ^ d ^ u) >> 1) | carry << 31);
    }
    *state = carry;
}

/* The two 12-bit codes of a word as 24 bits, the first one low. */
static inline uint32_t samples_two_codes(uint32_t w) { return (w & 0x0FFFu) | (w >> 4 & 0x00FFF000u); }

/* n codes ( n even ) packed, two in three bytes: a & 0xFF, a >> 8 | (b & 0xF) << 4, b >> 4. turn as above. */
static inline void samples_pack12(uint8_t *q, const uint16_t *p, uint32_t n, uint32_t turn) {
    for (; n >= 4; n -= 4, p += 4, q += 6) {
        const uint32_t x = samples_two_codes(samples_ror(samples_get(p), turn));
        const uint32_t y = samples_two_codes(samples_ror(samples_get(p + 2), turn));
        samples_set(q, x | y << 24);
        const uint16_t rest = (uint16_t)(y >> 8);
        __builtin_memcpy(q + 4, &rest, 2);
    }
    if (n >= 2) {
        const uint32_t x = samples_two_codes(samples_ror(samples_get(p), turn));
        q[0] = (uint8_t)x;
        q[1] = (uint8_t)(x >> 8);
        q[2] = (uint8_t)(x >> 16);
    }
}
