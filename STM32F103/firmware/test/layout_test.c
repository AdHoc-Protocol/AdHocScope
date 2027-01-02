/* src/layout.c against the straightforward way, for every window and length that matters.
       cc -O2 -Wall -Wextra -I../src layout_test.c ../src/layout.c -o layout_test && ./layout_test */
#include "layout.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define GUARD 8u
static uint32_t checks;

static void fail(const char *what, unsigned a, unsigned b, unsigned c) {
    printf("FAILED: %s ( %u, %u, %u )\n", what, a, b, c);
    exit(1);
}
static uint32_t seed = 1;
static uint32_t rnd(void) { seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5; return seed; }

static void rows(uint32_t n, uint32_t from, uint32_t len) {
    static uint16_t ring16[6144 + 2 * GUARD], was16[6144];
    static uint8_t ring8[12288 + 2 * GUARD], was8[12288];
    if (n <= 6144) {
        for (uint32_t i = 0; i < n + 2 * GUARD; i++) ring16[i] = (uint16_t)rnd();
        uint16_t *ring = ring16 + GUARD;
        memcpy(was16, ring, n * 2);
        uint16_t head[GUARD], tail[GUARD];
        memcpy(head, ring16, sizeof head);
        memcpy(tail, ring + n, sizeof tail);
        const uint16_t *row = row16(ring, n, from, len);
        if (row < ring || row + len > ring + n) fail("row16 outside the ring", n, from, len);
        for (uint32_t i = 0; i < len; i++) if (row[i] != was16[(from + i) % n]) fail("row16", n, from, len);
        if (memcmp(head, ring16, sizeof head) || memcmp(tail, ring + n, sizeof tail)) fail("row16 guard", n, from, len);
    }
    for (uint32_t i = 0; i < n + 2 * GUARD; i++) ring8[i] = (uint8_t)rnd();
    uint8_t *ring = ring8 + GUARD, head[GUARD], tail[GUARD];
    memcpy(was8, ring, n);
    memcpy(head, ring8, GUARD);
    memcpy(tail, ring + n, GUARD);
    const uint8_t *row = row8(ring, n, from, len);
    if (row < ring || row + len > ring + n) fail("row8 outside the ring", n, from, len);
    for (uint32_t i = 0; i < len; i++) if (row[i] != was8[(from + i) % n]) fail("row8", n, from, len);
    if (memcmp(head, ring8, GUARD) || memcmp(tail, ring + n, GUARD)) fail("row8 guard", n, from, len);
    checks++;
}

static void parted(uint32_t n) {
    static uint16_t block[2 * WEAVE_MOST + 2 * GUARD], was[2 * WEAVE_MOST], scratch[WEAVE + 2 * GUARD];
    for (uint32_t i = 0; i < 2 * n + 2 * GUARD; i++) block[i] = (uint16_t)rnd();
    for (uint32_t i = 0; i < WEAVE + 2 * GUARD; i++) scratch[i] = 0xA5A5;
    uint16_t *p = block + GUARD, head[GUARD], tail[GUARD];
    memcpy(was, p, n * 4);
    memcpy(head, block, sizeof head);
    memcpy(tail, p + 2 * n, sizeof tail);
    unshuffle(p, n, scratch + GUARD);
    for (uint32_t i = 0; i < n; i++) if (p[i] != was[2 * i] || p[n + i] != was[2 * i + 1]) fail("unshuffle", n, i, 0);
    if (memcmp(head, block, sizeof head) || memcmp(tail, p + 2 * n, sizeof tail)) fail("unshuffle guard", n, 0, 0);
    for (uint32_t i = 0; i < GUARD; i++) if (scratch[i] != 0xA5A5 || scratch[GUARD + WEAVE + i] != 0xA5A5) fail("unshuffle scratch", n, i, 0);
    checks++;
}

static void values(uint32_t n, uint32_t at, uint32_t x, int swap) {
    static uint16_t block[1100], was[1100];
    for (uint32_t i = 0; i < 1100; i++) block[i] = (uint16_t)(rnd() & 0xFFF);
    memcpy(was, block, sizeof block);
    uint16_t *p = block + at;
    widen16(p, n, x, swap);
    for (uint32_t i = 0; i < 1100; i++) {
        uint16_t want = was[i];
        if (i >= at && i < at + n) want = (uint16_t)((was[at + (swap ? (i - at) ^ 1u : i - at)] ^ x) << 4);
        if (block[i] != want) fail("widen16", n, i, x);
    }
    for (uint32_t down = 4; down <= 8; down += 4) {
        /* narrow8 takes raw codes with down 4, values with down 8 */
        for (uint32_t i = 0; i < 1100; i++) block[i] = down == 4 ? was[i] : (uint16_t)rnd();
        static uint16_t before[1100];
        memcpy(before, block, sizeof block);
        const uint32_t xx = down == 4 ? x : 0;
        narrow8(p, n, xx, down, swap);
        const uint8_t *q = (const uint8_t *)p;
        for (uint32_t i = 0; i < n; i++)
            if (q[i] != (uint8_t)((before[at + (swap ? i ^ 1u : i)] ^ xx) >> down)) fail("narrow8", n, i, down);
        for (uint32_t i = 0; i < at; i++) if (block[i] != before[i]) fail("narrow8 below", n, i, down);
        for (uint32_t i = at + n; i < 1100; i++) if (block[i] != before[i]) fail("narrow8 above", n, i, down);
    }
    checks++;
}

int main(void) {
    for (uint32_t n = 1; n <= 96; n++)                       /* every ring, start and length */
        for (uint32_t from = 0; from < n; from++)
            for (uint32_t len = 0; len <= n; len++) rows(n, from, len);
    static const uint32_t big[] = {2560, 3072, 5120, 6144, 12288};
    for (uint32_t i = 0; i < 20000; i++) {                   /* the rings of the instrument */
        const uint32_t n = big[rnd() % 5];
        rows(n, rnd() % n, i & 1 ? n - 144 - rnd() % 64 : rnd() % (n + 1));
    }
    for (uint32_t n = 0; n <= 4 * WEAVE + 5; n++) parted(n);
    for (uint32_t i = 0; i < 2000; i++) parted(rnd() % 2929);
    parted(WEAVE_MOST);
    for (uint32_t n = 0; n <= 70; n++)
        for (uint32_t at = 0; at < 4; at++)
            for (int swap = 0; swap < 2; swap++) {
                if (swap && (n & 1u)) continue;
                values(n, at, 0, swap);
                values(n, at, 0xFFF, swap);
            }
    values(1024, 1, 0xFFF, 1);
    values(1001, 3, 0, 0);
    printf("layout: %u cases passed\n", checks);
    return 0;
}
