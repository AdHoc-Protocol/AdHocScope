#!/bin/sh
# Gets the FPGA configuration images of the instrument from OpenScope-2C23T, the firmware this one is made of,
# and packs them for flash. Run once before building the firmware. Needs curl and a C compiler of the computer
# ( CC=... to choose it ).
set -eu
cd "$(dirname "$0")/firmware"
upstream=https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/src

for file in fpga_bitstream.c fpga_bitstream_hw4.c; do
    [ -f "src/$file" ] || curl -fL -o "src/$file" "$upstream/$file"
done

mkdir -p build
for pair in old:fpga_bitstream.c hw4:fpga_bitstream_hw4.c; do
    "${CC:-cc}" -O2 -DIMAGE="\"../../src/${pair#*:}\"" tools/fpga/pack.c -o build/pack
    ./build/pack > "src/fpga_packed_${pair%:*}.c"
done
echo "Done: firmware/src/fpga_packed_old.c and fpga_packed_hw4.c."
