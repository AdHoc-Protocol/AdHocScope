#pragma once

#include <stdint.h>

extern const uint8_t fpga_packed[];
extern const unsigned fpga_packed_size, fpga_image_size;

// Sends the `remaining` bytes of the image packed by tools/fpga/pack.c; false: the packed data is not that image.
static inline int fpga_stream_image(const uint8_t *p, unsigned size, unsigned remaining,
                                    void (*send)(uint8_t)) {
    uint8_t window[256]; // the last bytes sent
    uint8_t at = 0;
    while (size) {
        const unsigned tag = *p++;
        const unsigned n = tag < 128u ? tag + 1u : tag - 126u;
        const unsigned used = tag < 128u ? n : 1u;
        if (used > --size || n > remaining) return 0;
        size -= used;
        remaining -= n;
        uint8_t from = tag < 128u ? 0 : (uint8_t)(at - 1u - *p++);
        for (unsigned i = 0; i < n; ++i) {
            const uint8_t value = tag < 128u ? *p++ : window[from++];
            window[at++] = value;
            send(value);
        }
    }
    return remaining == 0;
}
