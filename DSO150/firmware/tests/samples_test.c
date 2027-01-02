/* samples.h against the plain way of doing the same: a copy turned value by value, converted value by value.
   From the project folder:
   clang -O2 -Wall -Wextra -D_CRT_SECURE_NO_WARNINGS -Ifirmware/src firmware/tests/samples_test.c -o samples_test.exe; ./samples_test.exe */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "samples.h"

#define GUARD 8u
#define MOST  4608u

static uint32_t real_mem[(MOST + 2 * GUARD) / 2], ref_mem[(MOST + 2 * GUARD) / 2];
static unsigned long cases, moved_not, moved_once, turned;

static void fail(const char *what, uint32_t n, uint32_t from, uint32_t len) {
    printf("FAILED: %s, ring %u, from %u, length %u\n", what, n, from, len);
    exit(1);
}

/* Codes of 12 bits, or any 16 bits for a ring that already holds sixteenths. */
static void fill(uint32_t n, uint32_t mask) {
    uint16_t *a = (uint16_t *)real_mem;
    for (uint32_t i = 0; i < n + 2 * GUARD; i++) a[i] = (uint16_t)(rand() & (i < GUARD || i >= GUARD + n ? 0xFFFF : mask));
    memcpy(ref_mem, real_mem, sizeof real_mem);
}

static void guards(uint32_t n, uint32_t from, uint32_t len) {
    const uint16_t *a = (const uint16_t *)real_mem, *b = (const uint16_t *)ref_mem;
    if (memcmp(a, b, GUARD * 2) || memcmp(a + GUARD + n, b + GUARD + n, GUARD * 2)) fail("written outside the ring", n, from, len);
}

/* A capture handed over: the window of the ring ( raw: codes, maybe backwards in pairs ). */
static void window(uint32_t n, uint32_t from, uint32_t len, int raw, int swapped) {
    static uint16_t expect[MOST];
    fill(n, raw ? 0x0FFF : 0xFFFF);
    const uint16_t *was = (const uint16_t *)ref_mem + GUARD;
    for (uint32_t i = 0; i < len; i++) expect[i] = was[(from + i) % n];
    if (swapped) for (uint32_t i = 0; i + 1 < len; i += 2) { const uint16_t t = expect[i]; expect[i] = expect[i + 1]; expect[i + 1] = t; }
    if (raw) for (uint32_t i = 0; i < len; i++) expect[i] = (uint16_t)(expect[i] << 4);

    uint16_t *ring = (uint16_t *)real_mem + GUARD;           /* GUARD is even: the ring begins at a word, as `mem` does */
    uint16_t *codes = samples_window(ring, n, from, len);
    if (codes < ring || codes + len > ring + n) fail("window outside the ring", n, from, len);
    if (swapped && (codes - ring) & 1) fail("window not at a word", n, from, len);
    if (raw) samples_sixteenths(codes, len, swapped);
    if (memcmp(codes, expect, len * 2)) fail(raw ? swapped ? "raw interleaved window" : "raw window" : "reduced window", n, from, len);
    guards(n, from, len);
    cases++;
    if (from + len <= n) moved_not++;
    else if (len - (n - from) <= n - len || n - from <= n - len) moved_once++;
    else turned++;
}

/* A piece of the stream: converted where it lies, the rest of the ring untouched. */
static void piece(uint32_t n, uint32_t from, uint32_t len, int raw, int swapped, int eight) {
    static uint16_t expect[MOST];
    static uint8_t expect8[MOST];
    fill(n, raw ? 0x0FFF : 0xFFFF);
    const uint16_t *was = (const uint16_t *)ref_mem + GUARD;
    for (uint32_t i = 0; i < len; i++) expect[i] = was[from + i];
    if (swapped) for (uint32_t i = 0; i < len; i += 2) { const uint16_t t = expect[i]; expect[i] = expect[i + 1]; expect[i + 1] = t; }
    for (uint32_t i = 0; i < len; i++) {
        expect8[i] = (uint8_t)(expect[i] >> (raw ? 4 : 8));
        if (raw) expect[i] = (uint16_t)(expect[i] << 4);
    }

    uint16_t *ring = (uint16_t *)real_mem + GUARD, *p = ring + from;
    if (eight) {
        samples_bytes((uint8_t *)p, p, len, raw ? 4 : 8, swapped ? 16 : 0);
        if (memcmp(p, expect8, len)) fail("stream, 8 bit", n, from, len);
    } else {
        if (raw) samples_sixteenths(p, len, swapped);
        if (memcmp(p, expect, len * 2)) fail("stream, 16 bit", n, from, len);
    }
    /* nothing before the piece and nothing behind it */
    if (memcmp(ring, was, from * 2) || memcmp(p + len, was + from + len, (n - from - len) * 2))
        fail("stream: written outside the piece", n, from, len);
    guards(n, from, len);
    cases++;
}

/* The packing of a stream into a buffer of its own: codes from a ring, two in three bytes. */
static void packed(uint32_t n, uint32_t from, uint32_t len, int swapped) {
    static uint8_t out[MOST * 2 + 8], expect[MOST * 2];
    fill(n, 0x0FFF);
    const uint16_t *was = (const uint16_t *)ref_mem + GUARD;
    const uint32_t bytes = len / 2 * 3;
    for (uint32_t i = 0; i < len; i += 2) {
        const uint32_t a = was[from + i + (swapped ? 1 : 0)], b = was[from + i + (swapped ? 0 : 1)];
        expect[i / 2 * 3] = (uint8_t)a;
        expect[i / 2 * 3 + 1] = (uint8_t)(a >> 8 | (b & 0x0F) << 4);
        expect[i / 2 * 3 + 2] = (uint8_t)(b >> 4);
    }
    memset(out, 0xA5, sizeof out);
    samples_pack12(out, (const uint16_t *)real_mem + GUARD + from, len, swapped ? 16 : 0);
    if (memcmp(out, expect, bytes)) fail("stream, packed", n, from, len);
    if (out[bytes] != 0xA5 || out[bytes + 1] != 0xA5) fail("stream, packed: written past the end", n, from, len);
    guards(n, from, len);
    cases++;
}

/* A capture packed where it lies: codes held as sixteenths, any place of the ring. */
static void packed_in_place(uint32_t n, uint32_t from, uint32_t len) {
    static uint8_t expect[MOST * 2];
    fill(n, 0xFFF0);
    const uint16_t *was = (const uint16_t *)ref_mem + GUARD;
    for (uint32_t i = 0; i < len; i += 2) {
        const uint32_t a = was[from + i] >> 4, b = was[from + i + 1] >> 4;
        expect[i / 2 * 3] = (uint8_t)a;
        expect[i / 2 * 3 + 1] = (uint8_t)(a >> 8 | (b & 0x0F) << 4);
        expect[i / 2 * 3 + 2] = (uint8_t)(b >> 4);
    }
    uint16_t *p = (uint16_t *)real_mem + GUARD + from;
    samples_pack12((uint8_t *)p, p, len, 4);
    if (memcmp(p, expect, len / 2 * 3)) fail("packed in place", n, from, len);
    guards(n, from, len);
    cases++;
}

/* The logic line against its definition, value by value: into another place and in place, of codes and of sixteenths,
   each pair backwards too. */
static void logic_line(uint32_t n, uint32_t by, uint32_t turn, uint32_t up, uint32_t down, int in_place) {
    static uint16_t p[4608];
    static uint8_t out[4608 / 8 + 4], want[4608 / 8 + 4];
    uint32_t state = (uint32_t)rand() & 1u, line = state;
    for (uint32_t i = 0; i < n; i++) p[i] = (uint16_t)((rand() % 9 ? (uint32_t)rand() % 4096u : (i & 64 ? up : down)) << by);
    memset(want, 0, sizeof want);
    for (uint32_t i = 0; i < n; i++) {
        const uint32_t v = (uint32_t)(p[turn ? i ^ 1u : i] >> by);
        line = v >= (line ? down : up);
        want[i / 8] |= (uint8_t)(line << (i % 8));
    }
    uint8_t *to = in_place ? (uint8_t *)p : out;
    samples_bits(to, p, n, by, turn, up, down, &state);
    cases++;
    if (memcmp(to, want, n / 8) || state != line) {
        printf("FAIL logic line n=%lu by=%lu turn=%lu up=%lu down=%lu in place %d\n", (unsigned long)n, (unsigned long)by,
               (unsigned long)turn, (unsigned long)up, (unsigned long)down, in_place);
        exit(1);
    }
}

int main(void) {
    srand(1);
    for (int k = 0; k < 4000; k++) {
        const uint32_t up = (uint32_t)rand() % 4096u, down = k % 5 ? up > 50u ? up - (uint32_t)rand() % 50u : 0 : up;
        logic_line(32u * (1u + (uint32_t)rand() % 140u), k & 1 ? 4 : 0, k & 2 ? 16 : 0, up, down, k >> 2 & 1);
    }
    /* every window of small rings, the pieces of every parity among them */
    for (uint32_t n = 2; n <= 40; n++)
        for (uint32_t from = 0; from < n; from++)
            for (uint32_t len = 0; len <= n; len++) {
                window(n, from, len, 1, 0);
                window(n, from, len, 0, 0);
                if (!(from & 1) && !(len & 1) && !(n & 1)) window(n, from, len, 1, 1);
            }
    /* the rings of the firmware: raw 4608 values, average and peak 3840; every place of the ring */
    static const uint32_t lengths[] = {64, 66, 324, 1920, 2304, 2896, 3696, 3840, 4400, 4464, 4608};
    for (uint32_t i = 0; i < sizeof lengths / sizeof *lengths; i++) {
        const uint32_t len = lengths[i];
        for (uint32_t from = 0; from < 4608; from++) {
            window(4608, from, len, 1, 0);
            if (!(from & 1)) window(4608, from, len, 1, 1);
            if (len <= 3840 && from < 3840) {
                window(3840, from, len, 0, 0);                                   /* average */
                if (!(from & 1)) window(3840, from, len, 0, 0);                  /* peak: from and length even */
            }
        }
    }
    /* the pieces of a stream */
    for (uint32_t from = 0; from < 8; from++)
        for (uint32_t len = 0; len <= 600; len++)
            for (int eight = 0; eight < 2; eight++) {
                piece(4608, from, len, 1, 0, eight);
                piece(3840, from, len, 0, 0, eight);
                if (!(from & 1) && !(len & 1)) piece(4608, from, len, 1, 1, eight);
            }
    for (uint32_t from = 0; from < 16; from += 2)
        for (uint32_t len = 0; len <= 512; len += 2) {
            packed(3840, from, len, 0);
            packed(3840, from, len, 1);
        }
    for (uint32_t from = 0; from < 9; from++)
        for (uint32_t len = 0; len <= 4400; len += from < 2 ? 2 : 514) packed_in_place(4608, from, len);
    printf("ok: %lu cases ( windows handed out where they lie: %lu, by one move of each piece: %lu, by turning the ring: %lu )\n",
           cases, moved_not, moved_once, turned);
    return 0;
}
