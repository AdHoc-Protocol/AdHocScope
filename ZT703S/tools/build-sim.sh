#!/usr/bin/env bash
# The virtual instrument (sim/): the firmware's serial gate, the AdHoc link and the generated protocol code on the
# computer, over TCP in place of the USB serial port. Built with clang (Windows) or the system's clang or gcc (Linux);
# CC, CXX and AR choose others.
#   tools/build-sim.sh <output folder> [generated-folder]
# generated-folder: the i18n catalogue header the engine includes; tools/build-fw.sh leaves one in <output>/generated.
set -e
root=$(cd "$(dirname "$0")/.." && { pwd -W 2>/dev/null || pwd; })
mkdir -p "$1"
out=$(cd "$1" && { pwd -W 2>/dev/null || pwd; })
fw=$root/firmware
gen=${2:-$out/generated}
if [ ! -f "$gen/i18n/openosc/i18n/text_id.hpp" ]; then
    PYTHONPATH="$fw/scripts" ${PYTHON:-$(command -v python >/dev/null && echo python || echo python3)} -c"import os,sys,pathlib,i18n; p=pathlib.Path(sys.argv[1])/'i18n/openosc/i18n'; p.mkdir(parents=True,exist_ok=True); (p/'text_id.hpp').write_text(i18n.render(i18n.build_locales(os.environ))[0],encoding='utf-8')" "$gen"
fi
mkdir -p "$out/shim" "$out/obj/fw" "$out/obj/rt" "$out/obj/own"
case $(uname -s) in MINGW*|MSYS*) windows=1 ;; *) windows= ;; esac
# <strings.h> is missing on Windows only; elsewhere a stand-in would hide the system's from <string.h>.
rm -f "$out/shim/strings.h"
if [ -n "$windows" ]; then
    printf '#pragma once\n#include <string.h>\n#define strcasecmp _stricmp\n#define strncasecmp _strnicmp\n' > "$out/shim/strings.h"
fi
first() { local t; for t; do command -v "$t" >/dev/null 2>&1 && { echo "$t"; return; }; done; echo "$1"; }
CC=${CC:-$(first clang gcc)}
LINK=${CXX:-$(first clang++ g++)}
AR=${AR:-$(first llvm-ar ar)}
C="$CC -std=gnu17 -O2 -g -D_CRT_SECURE_NO_WARNINGS"
CXX="$LINK -std=gnu++17 -fno-exceptions -fno-rtti -O2 -g -DOPENOSC_BOARD=703 -DOPENOSC_VERSION=\"$(tr -d '\r\n ' < "$fw/VERSION")\" -DNOMINMAX
     -D_CRT_SECURE_NO_WARNINGS -D_USE_MATH_DEFINES -I$out/shim -I$gen/i18n -I$gen -I$fw/include
     -I$fw/vendor/cmsis_dsp/Include -I$fw/vendor/cmsis"
name() { local n=${1#$fw/src/}; echo "${n//[\/.]/_}"; }

# The generated code of the protocol, from common/protocol ( run AdHocAgent AdHocScope.cs there ) or the folder GEN_DIR.
p=${GEN_DIR:-$root/../common/protocol/AdHocScope/InC/ZT703S}
[ -f "$p/gen/ZT703S.h" ] || { echo "no generated code in $p: run AdHocAgent AdHocScope.cs in common/protocol"; exit 1; }
p=$(cd "$p" && { pwd -W 2>/dev/null || pwd; })
a=$fw/src/adhoc

# The runtime library of the generated code: a static library, so only what is used is linked.
for f in $(cd $p && find lib -name '*.c'); do
    flags=""
    case $f in *_avx2.c) flags=-mavx2 ;; *sse42.c) flags=-msse4.2 ;; esac
    (cd $p && $C $flags -I. -Ilib -Ilib/collections -c $f -o "$out/obj/rt/$(name $f).o" 2>/dev/null) || true
done
# The rest of the firmware the serial gate and the adapter refer to (what needs the hardware does not compile here and is not used).
for f in $fw/src/{data,acquisition,generator,measurement,measurement/dmm,dsp,decode,instrument,calibration,settings,screenshot}/*.cpp \
         $fw/src/platform/timer_plan.cpp $fw/src/ui/scope/screen_readouts.cpp $fw/src/update/crc32.cpp; do
    [ -f "$f" ] && $CXX -c $f -o "$out/obj/fw/$(name $f).o" 2>/dev/null || true
done
# What runs: the generated protocol code, the link, the adapter, the tunnel, the serial gate and the simulator itself.
rm -f "$out"/obj/own/*.o
for f in $(cd $p && find gen -name '*.c' ! -name ConnectionTCP.c) $a/link.c; do
    (cd $p && $C -I. -Ilib -Ilib/collections -I$a -c $f -o "$out/obj/own/$(n=${f#$a/}; echo "${n//[\/.]/_}").o")
done
for f in $fw/src/scpi/*.cpp $fw/src/adhoc/instrument.cpp $fw/src/adhoc/tunnel.cpp $root/sim/*.cpp; do
    $CXX -c $f -o "$out/obj/own/$(name $f | tr ':' '_').o"
done
rm -f "$out/fw.lib" "$out/rt.lib"
$AR rcs "$out/fw.lib" "$out"/obj/fw/*.o
$AR rcs "$out/rt.lib" "$out"/obj/rt/*.o
if [ -n "$windows" ]; then
    $LINK -g "$out"/obj/own/*.o "$out/fw.lib" "$out/rt.lib" -o "$out/zt703s-sim.exe" -lws2_32 -lbcrypt -ladvapi32
else
    $LINK -g "$out"/obj/own/*.o -Wl,--start-group "$out/fw.lib" "$out/rt.lib" -Wl,--end-group -o "$out/zt703s-sim.exe" -lpthread -lm
fi
echo "$out/zt703s-sim.exe"
