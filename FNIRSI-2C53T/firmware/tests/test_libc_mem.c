/*
 * Host test of the firmware's memory functions ( src/sys/libc.c ) against the plain definitions: every alignment of
 * both sides, every length around the steps of the loops, overlaps in both directions.
 *
 *   make test-libc-mem
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define memset  fw_memset
#define memcpy  fw_memcpy
#define memmove fw_memmove
#define memcmp  fw_memcmp
#define LIBC_MEM_ONLY
#include "../src/sys/libc.c"

#define N 2200u
static _Alignas(16) unsigned char a[N], b[N], want[N];
static int failed;
static unsigned long checks;

static void fill(unsigned char *p, unsigned seed) { for (unsigned i = 0; i < N; i++) p[i] = (unsigned char)(i * 31u + seed); }

static void same(const char *what, unsigned x, unsigned y, unsigned n)
{
    checks++;
    for (unsigned i = 0; i < N; i++)
        if (a[i] != want[i]) {
            if (failed++ < 10) printf("%s %u %u %u: byte %u\n", what, x, y, n, i);
            return;
        }
}

int main(void)
{
    static const unsigned lengths[] = { 63, 64, 65, 127, 128, 129, 1023, 1024, 1025, 2047, 2048 };
    for (unsigned d = 0; d < 8; d++)
        for (unsigned s = 0; s < 8; s++)
            for (unsigned k = 0; k < 80 + sizeof lengths / sizeof *lengths; k++) {
                const unsigned n = k < 80 ? k : lengths[k - 80];
                fill(a, 1); fill(want, 1); fill(b, 2);
                for (unsigned i = 0; i < n; i++) want[d + i] = b[s + i];
                if (fw_memcpy(a + d, b + s, n) != a + d) failed++;
                same("memcpy", d, s, n);

                fill(a, 3); fill(want, 3);
                for (unsigned i = 0; i < n; i++) want[d + i] = 0xA7;
                fw_memset(a + d, 0x1A7, n);
                same("memset", d, s, n);

                /* overlapping, the destination below and above the source */
                for (unsigned gap = 0; gap < 2; gap++) {
                    const unsigned from = gap ? d : d + s + 1, to = gap ? d + s + 1 : d;
                    fill(a, 4); fill(want, 4); fill(b, 4);
                    for (unsigned i = 0; i < n; i++) want[to + i] = b[from + i];
                    fw_memmove(a + to, a + from, n);
                    same("memmove", to, from, n);
                }
            }
    printf("libc memory: %lu checks, %d failed\n", checks, failed);
    return failed != 0;
}
