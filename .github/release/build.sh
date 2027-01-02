#!/usr/bin/env bash
# Builds the firmware of one instrument and collects what is written into it:
#   bash .github/release/build.sh <folder of the instrument> <output folder>
# The generated code of the protocol has to be in common/protocol/AdHocScope already ( generate.sh ), arm-none-eabi-gcc
# on the PATH. Used by .github/workflows/release.yml; runs the same on a Linux computer.
set -euo pipefail

name=$1
root=$(cd "$(dirname "$0")/../.." && pwd)
mkdir -p "$2"
out=$(cd "$2" && pwd)
gen="$root/common/protocol/AdHocScope/InC"
jobs=$(nproc 2>/dev/null || echo 4)
win=x86_64-w64-mingw32-gcc          # the tools of a Windows computer that some boards are flashed with

cd "$root/$name"
[ -d "$gen" ] || { echo "no generated code in $gen" >&2; exit 1; }
# a published folder holds our and changed files only: the rest comes from the original project at a fixed commit
[ -f setup.sh ] && sh setup.sh

# take <file> [name in the release]
take() { cp "$1" "$out/${2:-$(basename "$1")}"; }

case $name in
DSO-510)
    make -C firmware/fw -j"$jobs"
    take firmware/fw/build/APP_DSO-510_app.bin ;;
5012H)
    make -C firmware/make -j"$jobs" BUILD=build
    take firmware/make/build/open-5012h-adhoc.bin
    take firmware/make/build/open-5012h-adhoc.hex
    # BSD-3-Clause, given in the headers of the files: a binary has to carry the notice
    mkdir -p "$out/licenses"
    sed -n '1,/\*\//p' firmware/main.c > "$out/licenses/firmware-BSD-3-Clause.txt"
    cp firmware/include/LICENSE-APACHE-2.0.txt "$out/licenses/firmware-include-APACHE-2.0.txt" ;;
DSO150)
    make -C firmware -j"$jobs"
    take firmware/build/dso150.bin ;;
STM32F103)
    make -C firmware -j"$jobs" build/bluepill-full.bin build/bluepill.bin
    make -C firmware HOSTCC=$win build/dfu.exe
    take firmware/build/bluepill-full.bin
    take firmware/build/bluepill.bin
    take firmware/build/dfu.exe ;;
STM32G431)
    make -C firmware -j"$jobs" build/g431.bin build/boot.bin
    make -C firmware HOSTCC=$win build/dfu.exe
    take firmware/build/g431.bin
    take firmware/build/boot.bin
    take firmware/build/dfu.exe ;;
STM32G474)
    make -C firmware -j"$jobs"
    make -C tester/firmware -j"$jobs"
    $win -O2 -o tools/dfu.exe tools/dfu.c -lwinusb -lsetupapi -ladvapi32 -luser32
    take firmware/build/g474.bin
    take firmware/build/g474.elf
    take tools/dfu.exe
    take tester/firmware/build/tester.bin
    take tester/firmware/build/tester.elf
    $win -O2 -o tester/tools/dfu.exe tester/tools/dfu.c -lwinusb -lsetupapi -ladvapi32 -luser32
    take tester/tools/dfu.exe tester-dfu.exe           # the flasher that asks a running tester for the boot loader
    # the tester has a page of its own: its firmware is of no use without it
    (cd tester/client-web && npm install --no-audit --no-fund && PARTS=js node build.mjs)
    take tester/client-web/dist/index.html tester.html ;;

# The following are built to see that they build. Their binaries are not given out ( see release.yml ).
DSO-TC3)
    make -C firmware/make -j"$jobs" BUILD=build ;;              # the extension alone: the image needs the factory file
FNIRSI-1013D)
    node firmware/build.mjs ;;
FNIRSI-2C23T)
    sh get-fpga.sh
    make -C firmware -j"$jobs" release ;;
FNIRSI-2C53T)
    # the open FPGA design: the other builds need the factory file. No -j: the target cleans and builds in one run
    make -C firmware guest-ownfpga-coldtrace ;;
Hantek-2xx2)
    (cd firmware && cargo build --release) ;;
ZT703S)
    PYTHON=python3 bash tools/build-fw.sh firmware work/fw zt703s ;;
*)
    echo "unknown instrument $name" >&2
    exit 1 ;;
esac

# what is given out carries the licenses of what is in it, and says where the instructions are
if [ -n "$(ls -A "$out")" ]; then
    mkdir -p "$out/licenses"
    for f in LICENSE LICENSE.md NOTICE firmware/LICENSE firmware/LICENSE.md tester/LICENSE; do
        [ -f "$f" ] && cp "$f" "$out/licenses/$(echo "$f" | tr / -)"
    done
    host=$(case $name in DSO-510) echo DSO510 ;; 5012H) echo DSO5012H ;; *) echo "$name" ;; esac)
    find "$gen/$host" -maxdepth 2 \( -name 'LICENSE*' -o -name NOTICE \) -exec sh -c 'for f; do cp "$f" "$0/AdHoc-$(basename "$f")"; done' "$out/licenses" {} +
    cat > "$out/READ-ME.txt" <<EOF
Firmware of $name, from ${GITHUB_REPOSITORY:-AdHoc-Protocol/AdHocScope} ${VERSION:-} ( ${GITHUB_SHA:-local build} ).

How to install it, and how to go back: the README of the instrument,
https://github.com/${GITHUB_REPOSITORY:-AdHoc-Protocol/AdHocScope}/blob/${GITHUB_SHA:-main}/$name/README.md

You change your instrument at your own risk. The licenses of the parts are in the folder "licenses".
EOF
    (cd "$out" && find . -maxdepth 1 -type f ! -name SHA256SUMS -exec sha256sum {} + | sed 's# \./# #' | sort -k2 > SHA256SUMS)
fi
