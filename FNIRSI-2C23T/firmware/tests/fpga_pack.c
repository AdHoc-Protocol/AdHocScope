// The packed image the firmware carries unpacks to the source image. Built once per image:
// -DIMAGE='"../src/fpga_bitstream.c"' -DPACKED='"../src/fpga_packed_old.c"'
#include <stdio.h>

#include IMAGE
#define fpga_packed packed
#define fpga_packed_size packed_size
#define fpga_image_size image_size
#include "../src/fpga_bitstream.h"
#include PACKED

static unsigned sent, differs;
static void emit(uint8_t value) {
    differs += sent >= sizeof fpga_bitstream || value != fpga_bitstream[sent];
    ++sent;
}

int main(void) {
    if (!fpga_stream_image(packed, packed_size, image_size, emit) || differs || sent != sizeof fpga_bitstream) {
        printf("FPGA image: packed data differs\n");
        return 1;
    }
    printf("FPGA image: %u -> %u bytes, unpacks to the source\n", sent, packed_size);
    return 0;
}
