#!/usr/bin/env bash
# The converter of the old JSON files (tools/convert/convert.cpp), built on the computer with clang.
#   tools/build-convert.sh <output folder> [zt703s|zt706s|zt703s_gd32h737]
# The old side is the upstream parsers as they were: OpenOSC at the commit in strip/upstream.txt, fetched from GitHub with git, or
# taken from a checkout of that commit named in UPSTREAM=<folder>. The new side is the firmware's own
# codecs. Settings and their limits depend on the board: build for the instrument whose files are converted.
set -e
root=$(cd "$(dirname "$0")/.." && { pwd -W 2>/dev/null || pwd; })
mkdir -p "$1"
out=$(cd "$1" && { pwd -W 2>/dev/null || pwd; })
target=${2:-zt703s}
upstream=$(tr -d '\r\n ' < "$root/tools/strip/upstream.txt")
fw=$root/firmware

board=703 gd32=""
case $target in zt706s*) board=706 ;; esac
case $target in *_gd32h737) gd32=-DOPENOSC_GD32H737 ;; esac

rm -rf "$out/upstream" "$out/obj"
mkdir -p "$out/upstream" "$out/shim" "$out/obj/old" "$out/obj/rt" "$out/obj/new" "$out/generated/i18n/openosc/i18n"
if [ -n "$UPSTREAM" ]; then
    cp -r "$UPSTREAM/include" "$UPSTREAM/src" "$out/upstream/"
else
    rm -rf "$out/upstream.git"
    git init -q --bare "$out/upstream.git"
    git -C "$out/upstream.git" fetch -q --depth 1 https://github.com/bve/OpenOSC $upstream
    git -C "$out/upstream.git" archive FETCH_HEAD include src | tar -x -C "$out/upstream"
fi
old=$out/upstream
PYTHONPATH="$fw/scripts" ${PYTHON:-python} - "$out/generated" <<'EOF'
import sys
from pathlib import Path
import i18n
generated = Path(sys.argv[1])
# Every language: the converter carries over whichever one the settings name.
header, source, _ = i18n.render(i18n.load())
(generated / "i18n/openosc/i18n/text_id.hpp").write_text(header, encoding="utf-8")
(generated / "i18n/catalog.cpp").write_text(source, encoding="utf-8")
EOF
printf '#pragma once\n#include <string.h>\n#ifdef _WIN32\n#define strcasecmp _stricmp\n#define strncasecmp _strnicmp\n#endif\n' > "$out/shim/strings.h"

C="clang -std=gnu17 -O1 -D_CRT_SECURE_NO_WARNINGS"
CXX="clang++ -std=gnu++17 -fno-exceptions -fno-rtti -O1 -DOPENOSC_BOARD=$board $gd32 -DOPENOSC_VERSION=\"convert\"
     -DNOMINMAX -D_CRT_SECURE_NO_WARNINGS -D_USE_MATH_DEFINES -I$out/shim -I$out/generated/i18n -I$old/include
     -I$fw/include -I$fw/vendor/cmsis_dsp/Include -I$fw/vendor/cmsis -I$fw/vendor/arduinojson/src"
name() { local n=${1##*/src/}; echo "${n//[\/.]/_}"; }

# The generated code of the protocol, from common/protocol ( run AdHocAgent AdHocScope.cs there ) or the folder GEN_DIR.
p=${GEN_DIR:-$root/../common/protocol/AdHocScope/InC/ZT703S}
[ -f "$p/gen/ZT703S.h" ] || { echo "no generated code in $p: run AdHocAgent AdHocScope.cs in common/protocol"; exit 1; }
p=$(cd "$p" && { pwd -W 2>/dev/null || pwd; })
a=$fw/src/adhoc

for f in $(cd $p && find lib -name '*.c'); do
    flags=""
    case $f in *_avx2.c) flags=-mavx2 ;; *sse42.c) flags=-msse4.2 ;; esac
    (cd $p && $C $flags -I. -Ilib -Ilib/collections -c $f -o "$out/obj/rt/$(name $f).o" 2>/dev/null) || true
done
# The upstream sources the parsers refer to (what needs the hardware does not compile here and is not used).
for f in $old/src/{data,acquisition,generator,measurement,measurement/dmm,dsp,decode,instrument,settings,i18n}/*.cpp $old/src/ui/scope/options.cpp; do
    case $f in */i18n/catalog.cpp) continue ;; esac
    [ -f "$f" ] && $CXX -c $f -o "$out/obj/old/$(name $f).o" 2>/dev/null || true
done
$CXX -c "$out/generated/i18n/catalog.cpp" -o "$out/obj/old/catalog.o"
# The generated handlers name those of the link, so link-time references to them stay: the link itself is not needed
# for files, and only the packs of the stored files are built.
for f in $(cd $p && find gen/__ gen/ZT703SStoredFile -name '*.c' ! -name ConnectionTCP.c) gen/Base_.c gen/ZT703S.c gen/ZT703SLink/Actor0.c \
         gen/ZT703SLink/Connection.c gen/ZT703SLink/ConnectionTypes.c $a/files.c; do
    (cd $p && $C -I. -Ilib -Ilib/collections -I$a -c $f -o "$out/obj/new/$(n=${f#$a/}; echo "${n//[\/.]/_}").o")
done
for f in $fw/src/storage/saved_settings.cpp $fw/src/storage/saved_theme.cpp $root/tools/convert/convert.cpp; do
    $CXX -c $f -o "$out/obj/new/$(basename $f .cpp).o"
done
llvm-ar rcs "$out/obj/old.lib" "$out"/obj/old/*.o
llvm-ar rcs "$out/obj/rt.lib" "$out"/obj/rt/*.o
libs=""
case $(uname -s) in MINGW*|MSYS*) libs="-lws2_32 -lntdll -lbcrypt -ladvapi32" ;; esac
clang++ "$out"/obj/new/*.o "$out/obj/old.lib" "$out/obj/rt.lib" -o "$out/zt703s-convert.exe" $libs
echo "$out/zt703s-convert.exe"
