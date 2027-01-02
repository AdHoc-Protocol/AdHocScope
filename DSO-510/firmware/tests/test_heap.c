#include "test.h"
#include "heap.h"
#include <stdint.h>
#include <string.h>

static uint8_t arena[4096];

void test_heap(void) {
    heap_init(arena, sizeof arena);
    uint32_t all = heap_free_bytes();
    CHECK(all > 4000);

    uint8_t *a = heap_alloc(100), *b = heap_alloc(1), *c = heap_alloc(0);
    CHECK(a && b && c && a != b && b != c);
    CHECK_EQ((uintptr_t)a % 8u, 0); CHECK_EQ((uintptr_t)b % 8u, 0); CHECK_EQ((uintptr_t)c % 8u, 0);
    CHECK(heap_size_of(a) >= 100);
    memset(a, 0xAA, 100);
    memset(b, 0xBB, 1);
    heap_free(a);
    CHECK(heap_alloc(64) == (void *)a);                    /* first fit reuses the hole */
    heap_free(a);
    heap_free(b);
    heap_free(c);
    CHECK_EQ(heap_free_bytes(), all);                      /* all holes merged again */

    CHECK(heap_alloc(sizeof arena) == 0);                  /* does not fit */
    CHECK(heap_alloc(0xFFFFFFF0u) == 0);
    heap_free(0);

    /* random traffic: every block keeps its bytes, and everything comes back */
    static uint8_t *p[32];
    static uint32_t n[32];
    uint32_t seed = 1;
    int bad = 0;
    for (int i = 0; i < 20000; i++) {
        seed = seed * 1103515245u + 12345u;
        int k = (int)((seed >> 8) % 32u);
        if (p[k]) {
            for (uint32_t j = 0; j < n[k]; j++) bad += p[k][j] != (uint8_t)k;
            heap_free(p[k]);
            p[k] = 0;
        } else {
            n[k] = (seed >> 16) % 300u;
            p[k] = heap_alloc(n[k]);
            if (p[k]) memset(p[k], k, n[k]);
        }
    }
    for (int k = 0; k < 32; k++) heap_free(p[k]);
    CHECK_EQ(bad, 0);
    CHECK_EQ(heap_free_bytes(), all);
}
