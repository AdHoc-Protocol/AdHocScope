// Packs an FPGA configuration image for flash: src/fpga_packed_old.c, src/fpga_packed_hw4.c. Runs on the computer,
// by get-fpga.sh / get-fpga.cmd, and by hand when an image changes:
//
//   cc -O2 -DIMAGE='"../../src/fpga_bitstream.c"' tools/fpga/pack.c -o pack && ./pack > src/fpga_packed_old.c
//
// Format, decoded by fpga_stream_image ( src/fpga_bitstream.h ): a tag byte c.
//   c <  0x80   c + 1 literal bytes follow
//   c >= 0x80   copy c - 0x80 + 2 bytes starting `d + 1` bytes back, d - the next byte
// The parse is optimal: the shortest output this format allows.
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>

#include IMAGE

#define COUNT(a) (sizeof(a) / sizeof((a)[0]))
enum { LITERALS = 128, MATCH_MIN = 2, MATCH_MAX = 129, WINDOW = 256 };

int main(void) {
    const uint8_t *in = fpga_bitstream;
    const size_t n = COUNT(fpga_bitstream);
    if (n != fpga_bitstream_len) return fprintf(stderr, "wrong fpga_bitstream_len\n"), 1;

    // cost[i]: the shortest encoding of in[i..]; take[i] / back[i]: its first tag ( back 0 - literals )
    size_t *cost = calloc(n + 1, sizeof *cost);
    uint8_t *take = calloc(n, 1);
    uint16_t *back = calloc(n, sizeof *back);
    if (!cost || !take || !back) return 1;
    for (size_t i = n; i-- > 0;) {
        size_t best = SIZE_MAX;
        for (size_t l = 1; l <= LITERALS && i + l <= n; ++l) {
            if (1 + l + cost[i + l] < best) best = 1 + l + cost[i + l], take[i] = (uint8_t)l, back[i] = 0;
        }
        size_t longest = 0, at = 0;
        for (size_t d = 1; d <= WINDOW && d <= i; ++d) {
            size_t l = 0;
            while (l < MATCH_MAX && i + l < n && in[i + l] == in[i + l - d]) ++l;
            if (l > longest) longest = l, at = d;
        }
        // every shorter length of the longest match is available at the same distance
        for (size_t l = MATCH_MIN; l <= longest; ++l) {
            if (2 + cost[i + l] < best) best = 2 + cost[i + l], take[i] = (uint8_t)l, back[i] = (uint16_t)at;
        }
        cost[i] = best;
    }

    printf("// Written by tools/fpga/pack.c: do not edit. %zu -> %zu bytes.\n", n, cost[0]);
    printf("#include \"fpga_bitstream.h\"\n\nconst uint8_t fpga_packed[] = {\n");
    size_t column = 0;
#define OUT(b) printf("0x%02x,%s", (unsigned)(uint8_t)(b), ++column % 16 ? "" : "\n")
    for (size_t i = 0; i < n;) {
        const unsigned l = take[i];
        if (back[i]) {
            OUT(0x80 + l - MATCH_MIN);
            OUT(back[i] - 1);
        } else {
            OUT(l - 1);
            for (unsigned k = 0; k < l; ++k) OUT(in[i + k]);
        }
        i += l;
    }
    printf("%s};\nconst unsigned fpga_packed_size = sizeof(fpga_packed);\nconst unsigned fpga_image_size = %zu;\n",
           column % 16 ? "\n" : "", n);
    return 0;
}
