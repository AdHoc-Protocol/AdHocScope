#!/usr/bin/env bash
# The firmware application built with a plain ARM GCC, without PlatformIO: what scripts/build.py does for the
# [env:firmware] family (same sources, flags and generated parts; the toolchain differs from the pinned 12.3).
#   tools/build-fw.sh <firmware folder> <output folder> [zt703s|zt706s|zt703s_gd32h737]
# Needs: make, python3 (the repository's own generators), arm-none-eabi-gcc on the PATH or in the folder ARM. PlatformIO is
# not needed. The plugins' WebAssembly engine is downloaded once, by the repository's scripts/plugin_runtime.py ( 6 MB,
# checked by its SHA-256 ), into the output folder or the folder WAMR_CACHE. The generated code of the protocol is taken from common/protocol ( run AdHocAgent AdHocScope.cs there ), or
# from the folder GEN_DIR. The result: firmware.elf, firmware.bin and the update file the instrument installs.
set -e
repo=$(cd "$1" && { pwd -W 2>/dev/null || pwd; })
out=$2
target=${3:-zt703s}
mkdir -p "$out"
out=$(cd "$out" && (pwd -W 2>/dev/null || pwd))
ARM=${ARM:-$(dirname "$(command -v arm-none-eabi-gcc || echo ./arm-none-eabi-gcc)")}
ARM=$(cd "$ARM" && (pwd -W 2>/dev/null || pwd))   # make runs the compiler itself: a path of the system, not of the shell
PYTHON=${PYTHON:-python}

board=$target gd32=0
case $target in *_gd32h737) board=${target%_gd32h737} gd32=1 ;; esac

# Generated parts: boot splash, the message catalogue, the localized fonts; CMSIS-DSP's sources and defines.
cache=${WAMR_CACHE:-$out}
mkdir -p "$cache"
cache=$(cd "$cache" && (pwd -W 2>/dev/null || pwd))
"$PYTHON" - "$repo" "$out" "$board" $gd32 "$cache" <<'EOF' > "$out/config.mk"
import os, sys
from pathlib import Path
root, out, board_id, gd32 = Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3], sys.argv[4] == "1"
sys.path.insert(0, str(root / "scripts"))
import arabic_script, board_config, boot_splash, cmsis_dsp, font_pack, i18n, plugin_runtime
board = board_config.load(board_id)
if gd32:
    board = board_config.gd32h737(board)
generated = out / "generated"
boot_splash.generate(root, generated / "boot_splash_images.hpp", True)
locales = i18n.build_locales(os.environ)
header, source, _ = i18n.render(locales)
header_path = generated / "i18n/openosc/i18n/text_id.hpp"
header_path.parent.mkdir(parents=True, exist_ok=True)
header_path.write_text(header, encoding="utf-8")
(generated / "i18n/catalog.cpp").write_text(source, encoding="utf-8")
font_pack.generate(generated / "fonts", locales=locales)
dsp = root / "vendor/cmsis_dsp/Source"
defines = [f"-D{d}" if isinstance(d, str) else f"-D{d[0]}={d[1]}" for d in cmsis_dsp.DEFINES]
if any(arabic_script.uses_script(l.name) for l in locales):
    defines.append("-DLV_USE_BIDI=1")
print("BOARD :=", board.model)
print(f"FLASH_END := 0x{board.flash_end:08X}")
print("DSP_SOURCES :=", " ".join("vendor/cmsis_dsp/Source/" + p.relative_to(dsp).as_posix() for p in cmsis_dsp.SOURCES))
print("DSP_DEFINES :=", " ".join(defines))
with __import__("contextlib").redirect_stdout(sys.stderr):
    core = plugin_runtime.fetch(Path(sys.argv[5]))
print("WAMR :=", core.as_posix())
print("WAMR_SOURCES :=", " ".join(plugin_runtime.SOURCES))
print("WAMR_INC :=", " ".join("-I" + p.as_posix() for p in plugin_runtime.include_dirs(core)))
EOF

version=$(tr -d '\r\n ' < "$repo/VERSION")
proto=${GEN_DIR:-$repo/../../common/protocol/AdHocScope/InC/ZT703S}
[ -f "$proto/gen/ZT703S.h" ] || { echo "no generated code in $proto: run AdHocAgent AdHocScope.cs in common/protocol"; exit 1; }
proto=$(cd "$proto" && (pwd -W 2>/dev/null || pwd))
cat > "$out/Makefile" <<EOF
include $out/config.mk
REPO := $repo
PROTO := $proto
OUT := $out
ARM := $ARM
GD32 := $gd32
CPU := -mcpu=cortex-m7 -mthumb -mfloat-abi=hard -mfpu=fpv5-d16
COMMON := \$(CPU) -Os -fno-math-errno -flto -ffunction-sections -fdata-sections -MMD -MP
DEFS := -DSTM32H7B0xx -DUSE_HAL_DRIVER -DHSE_VALUE=25000000U -DOPENOSC_APPLICATION=1 -DLV_CONF_INCLUDE_SIMPLE=1 \\
        -DOPENOSC_BOARD=\$(BOARD) -DOPENOSC_VERSION='"$version"' -DOPENOSC_PLUGINS=1 \$(DSP_DEFINES)
INC := -I\$(OUT)/generated/i18n -I\$(REPO)/include -I\$(OUT)/generated -I\$(OUT)/generated/fonts -I\$(REPO)/vendor/cmsis \\
       -I\$(REPO)/vendor/hal/Inc -I\$(REPO)/vendor/fatfs -I\$(REPO)/vendor/lvgl -I\$(REPO)/vendor/cmsis_dsp/Include \$(WAMR_INC)
ifeq (\$(GD32),1)
DEFS += -DOPENOSC_GD32H737
COMMON += -mslow-flash-data
LDEXTRA := -mslow-flash-data -Wl,--defsym=__openosc_gd32h737=1
else
INC += -I\$(REPO)/vendor/usb/Core/Inc -I\$(REPO)/vendor/usb/Class/MSC/Inc
endif
CFLAGS := \$(COMMON) -std=gnu11 -Wall -Wextra -Wno-unused-parameter \$(DEFS) \$(INC)
CXXFLAGS := \$(COMMON) -std=gnu++17 -fno-exceptions -fno-rtti -fno-threadsafe-statics -Wall -Wextra -Wno-unused-parameter \$(DEFS) \$(INC)
EOF
cat >> "$out/Makefile" <<'EOF'

rel = $(patsubst $(REPO)/%,%,$(1))
# The application's source filter of platformio.ini.
APP := $(call rel,$(foreach d,application platform startup display storage input ui i18n screenshot settings \
                 calibration acquisition dsp measurement generator data instrument decode scpi usb/instrument plugin, \
                 $(wildcard $(REPO)/src/$(d)/*.cpp $(REPO)/src/$(d)/*.c $(REPO)/src/$(d)/*/*.cpp $(REPO)/src/$(d)/*/*.c \
                            $(REPO)/src/$(d)/*.S $(REPO)/src/$(d)/*/*.S)))
# AdHoc, as scripts/build.py takes it: the link, the generated protocol code, the listed files of the runtime.
APP += $(call rel,$(wildcard $(REPO)/src/adhoc/*.c $(REPO)/src/adhoc/*.cpp))
PROTO_SRC := $(filter-out %/ConnectionTCP.c,$(patsubst $(PROTO)/%,%,$(wildcard $(PROTO)/gen/*.c $(PROTO)/gen/*/*.c))) \
             $(addprefix lib/,$(shell tr -d '\r' < $(REPO)/src/adhoc/runtime.txt))
APP += src/usb/low_level.cpp src/usb/pcd_init.cpp src/usb/pcd_callbacks.cpp
APP += $(addprefix src/update/,crc32.cpp image.cpp image_file.cpp image_check.cpp package.cpp)
APP := $(filter-out src/storage/fat/formatter% src/i18n/catalog.cpp,$(APP))
FONTS_OUT := cjk_12 cjk_14 cjk_24 hangul_12 hangul_14 hangul_24 arabic_12 arabic_14 arabic_24 ui_11c ui_12 ui_14 ui_24 mono_12 mono_14 mono_24
APP := $(filter-out $(addprefix src/ui/fonts/,$(addsuffix .c,$(FONTS_OUT))),$(APP))
VENDOR := $(call rel,$(wildcard $(REPO)/vendor/fatfs/ff.c $(REPO)/vendor/fatfs/ffunicode.c)) $(DSP_SOURCES)
ifeq ($(GD32),1)
APP += $(call rel,$(wildcard $(REPO)/src/gd32h737/*.cpp $(REPO)/src/gd32h737/*.c $(REPO)/src/gd32h737/*/*.cpp))
APP := $(filter-out src/platform/clocks.cpp src/platform/usb_core.cpp src/platform/battery_monitor.cpp \
                    src/platform/mcu_temperature.cpp src/usb/% src/update/internal_flash.cpp,$(APP))
APP += src/usb/instrument/tmc_pipe.cpp src/usb/instrument/tmc_recovery.cpp
APP := $(filter-out src/gd32h737/internal_flash.cpp,$(APP))
VENDOR += $(addprefix vendor/hal/Src/stm32h7xx_hal_,gpio.c ltdc.c spi.c cortex.c)
else
VENDOR += $(call rel,$(wildcard $(REPO)/vendor/hal/Src/*.c $(REPO)/vendor/usb/Core/Src/*.c $(REPO)/vendor/usb/Class/MSC/Src/*.c))
endif
ifeq ($(BOARD),706)
APP := $(filter-out src/generator/output.cpp src/measurement/dmm/serial_output.cpp,$(APP))
endif

# LVGL's own sources, and the generated files.
LVGL := $(shell cd $(REPO) && find vendor/lvgl/src -name '*.c' -o -name '*.cpp' -o -name '*.S')
GEN := generated/i18n/catalog.cpp $(patsubst $(OUT)/%,%,$(wildcard $(OUT)/generated/fonts/*.c))

OBJECTS := $(addprefix $(OUT)/obj/wamr/,$(addsuffix .o,$(WAMR_SOURCES))) $(addprefix $(OUT)/obj/,$(addsuffix .o,$(APP) $(VENDOR) $(LVGL))) $(addprefix $(OUT)/obj/,$(addsuffix .o,$(GEN))) \
           $(addprefix $(OUT)/obj/protocol/,$(addsuffix .o,$(PROTO_SRC)))

all: $(OUT)/firmware.bin
	@$(ARM)/arm-none-eabi-size $(OUT)/firmware.elf

define compile
	@mkdir -p $(@D)
	@echo $(notdir $<)
	@$(1) -c $< -o $@
endef
$(OUT)/obj/wamr/%.c.o: $(WAMR)/%.c ; $(call compile,$(ARM)/arm-none-eabi-gcc $(CFLAGS))
$(OUT)/obj/protocol/%.c.o: $(PROTO)/%.c ; $(call compile,$(ARM)/arm-none-eabi-gcc $(CFLAGS))
$(OUT)/obj/generated/%.c.o: $(OUT)/generated/%.c ; $(call compile,$(ARM)/arm-none-eabi-gcc $(CFLAGS))
$(OUT)/obj/generated/%.cpp.o: $(OUT)/generated/%.cpp ; $(call compile,$(ARM)/arm-none-eabi-g++ $(CXXFLAGS))
$(OUT)/obj/%.c.o: $(REPO)/%.c ; $(call compile,$(ARM)/arm-none-eabi-gcc $(CFLAGS))
$(OUT)/obj/%.cpp.o: $(REPO)/%.cpp ; $(call compile,$(ARM)/arm-none-eabi-g++ $(CXXFLAGS))
$(OUT)/obj/src/adhoc/%.c.o $(OUT)/obj/protocol/%.c.o: CFLAGS += -std=gnu17 -DNDEBUG -I$(REPO)/src/adhoc -I$(PROTO) \
    -I$(PROTO)/lib -I$(PROTO)/lib/collections
$(OUT)/obj/protocol/lib/network/failure.c.o: CFLAGS += -include $(REPO)/src/adhoc/quiet.h
$(OUT)/obj/protocol/gen/__/_Allocator.c.o: CFLAGS += -include $(REPO)/src/adhoc/places.h
$(OUT)/obj/%.S.o: $(REPO)/%.S ; $(call compile,$(ARM)/arm-none-eabi-gcc $(CPU) -x assembler-with-cpp $(DEFS) $(INC))

$(OUT)/firmware.elf: $(OBJECTS)
	$(file >$(OUT)/objects.rsp,$(OBJECTS))
	@echo link
	@$(ARM)/arm-none-eabi-g++ $(CPU) -Os -flto=$(JOBS) -nostartfiles --specs=nano.specs --specs=nosys.specs \
	    -Wl,--gc-sections -Wl,-Map,$(OUT)/firmware.map -Wl,--defsym=__openosc_flash_end=$(FLASH_END) $(LDEXTRA) \
	    -L$(REPO)/ld -T $(REPO)/ld/application.ld -Wl,-u,memcpy,-u,memset,-l:libc.a @$(OUT)/objects.rsp -Wl,--start-group -lc -lgcc -lnosys -lm -Wl,--end-group -o $@

$(OUT)/firmware.bin: $(OUT)/firmware.elf
	@$(ARM)/arm-none-eabi-objcopy -O binary $< $@

-include $(OBJECTS:.o=.d)
EOF
# Four jobs at once, the link's among them, unless JOBS says otherwise: the computer is shared.
jobs=${JOBS:-4}
make -C "$out" -f "$out/Makefile" -j"$jobs" JOBS="$jobs" -k

# The image takes only memcpy and memset from the full newlib ( scripts/build.py checks the same ).
if [ -f "$out/firmware.map" ]; then
    members=$(grep -o 'libc\.a(libc_a-[a-z0-9_]*\.o)' "$out/firmware.map" | sort -u | tr '\n' ' ')
    [ "$members" = "libc.a(libc_a-memcpy.o) libc.a(libc_a-memset.o) " ] || { echo "unexpected libc.a members: $members"; exit 1; }
fi

# The update file, by the repository's own packer: the image with its trailer, and the font pack it was built with.
"$PYTHON" - "$repo" "$out" "$board" $gd32 <<'EOF'
import sys
from pathlib import Path
root, out, board_id, gd32 = Path(sys.argv[1]), Path(sys.argv[2]), sys.argv[3], sys.argv[4] == "1"
sys.path.insert(0, str(root / "scripts"))
import board_config, package_image, vector_table
board = board_config.load(board_id)
if gd32:
    board = board_config.gd32h737(board)
image = out / "firmware.bin"
vector_table.check(out / "firmware.elf", image)
marked = package_image.add_trailer(image.read_bytes(), board)
version = (root / "VERSION").read_text().strip()
pack = (out / "generated/fonts/font_pack.bin").read_bytes()
resources = [(package_image.RESOURCE_FONTS, pack)] if pack else []
file = out / package_image.image_name(board)
file.write_bytes(package_image.bundle(package_image.package(marked, version, board), resources, board))
print(f"{file.name}: {file.stat().st_size} bytes")
EOF
