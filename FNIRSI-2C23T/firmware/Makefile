PROJECT := f2c23t_hello
VERSION ?= v2026.12.10
BUILD_ROOT ?= build
BUILD ?= $(BUILD_ROOT)
DIST ?= dist
# Before enlarging either slot, check the per-device calibration backup notes
# in docs/memory-map.md. Both targets reserve the final 4 KiB.
APP_BASE ?= 0x08008000
APP_FLASH_SIZE ?= 0x00038000
FW_STAGE_BASE ?= 0x08040000
HW_TARGET_HW40 ?= 0
DMM_UART_BAUD ?= 9600
FPGA_SPI_BR ?= 2
SCOPE_HW_CAPTURE ?= 1
SCOPE_UI_SAFE_STUB ?= 0
SCOPE_ANALOG_CONFIG ?= 1
SCOPE_ATTENUATOR_CONFIG ?= 1

# The firmware needs ARM GCC ( arm-none-eabi-gcc ) and make with a POSIX shell, nothing else. GCC_BIN ( or ARM_GCC_DIR )
# is the bin folder of the toolchain with a trailing slash; leave it empty when the toolchain is on PATH.
GCC_BIN ?=
ARM_GCC_DIR ?= $(GCC_BIN)
CROSS_CC := $(ARM_GCC_DIR)arm-none-eabi-gcc
OBJCOPY := $(ARM_GCC_DIR)arm-none-eabi-objcopy
SIZE := $(ARM_GCC_DIR)arm-none-eabi-size
# Host tests and the screen preview only.
CLANG ?= clang

ARCH := -mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard
# -fbuiltin: memcpy of a few known bytes stays an instruction, the protocol code reads unaligned fields that way.
OPT := -Os -flto=auto -ffreestanding -fbuiltin -fdata-sections -ffunction-sections -fno-unwind-tables \
	-fno-asynchronous-unwind-tables -fno-tree-loop-distribute-patterns -fno-math-errno

# The protocol: the generated code of the instrument ( run AdHocAgent AdHocScope.cs in common/protocol ). The headers
# in src/alloc take the place of the generated ones of the same name: what a file of a pack is read from and written to.
GEN_DIR ?= ../../common/protocol/AdHocScope/InC/FNIRSI2C23T
ADHOC_INC := -I src/alloc -I $(GEN_DIR) -I $(GEN_DIR)/lib -I $(GEN_DIR)/lib/collections

CFLAGS := $(ARCH) $(OPT) -std=gnu17 -Wall -Wextra -I src $(ADHOC_INC) -DNDEBUG -DUI_REMOTE=1 \
	-DAPP_BASE_ADDR=$(APP_BASE)u \
	-DAPP_FLASH_SIZE_BYTES=$(APP_FLASH_SIZE)u \
	-DFW_STAGE_BASE_ADDR=$(FW_STAGE_BASE)u \
	-DHW_TARGET_HW40=$(HW_TARGET_HW40) \
	-DDMM_UART_BAUD=$(DMM_UART_BAUD) \
	-DFPGA_SPI_BR=$(FPGA_SPI_BR) \
	-DSCOPE_HW_CAPTURE=$(SCOPE_HW_CAPTURE) \
	-DSCOPE_UI_SAFE_STUB=$(SCOPE_UI_SAFE_STUB) \
	-DSCOPE_ANALOG_CONFIG=$(SCOPE_ANALOG_CONFIG) \
	-DSCOPE_ATTENUATOR_CONFIG=$(SCOPE_ATTENUATOR_CONFIG) \
	-DFIRMWARE_VERSION_TEXT='"$(VERSION)"'

ifeq ($(HW_TARGET_HW40),0)
CFLAGS += -DLEGACY_RING_TRIGGER=1
FPGA_IMAGE := src/fpga_packed_old.c
else ifeq ($(HW_TARGET_HW40),1)
FPGA_IMAGE := src/fpga_packed_hw4.c
else
$(error HW_TARGET_HW40 must be 0 or 1)
endif

LDFLAGS := $(ARCH) $(OPT) -nostdlib -Wl,--gc-sections -Wl,--print-memory-usage \
	-Wl,--defsym=APP_BASE=$(APP_BASE) -Wl,--defsym=APP_SIZE=$(APP_FLASH_SIZE) \
	-Wl,--defsym=STAGE_BASE=$(FW_STAGE_BASE) -T linker.ld -Wl,-Map,$(BUILD)/$(PROJECT).map

SRCS := src/startup.c src/board.c src/display.c src/font.c src/dmm.c src/dmm_text.c src/dmm_stats.c src/battery_calc.c src/hold_confirm.c src/ui_text.c src/ui_status.c src/scope_overlay.c src/settings.c src/fpga.c src/scope.c src/siggen.c src/fw_update.c src/screenshot.c src/w25q.c src/usb_msc.c src/bootloader.c src/ui.c src/main.c src/fft.c src/arb_csv.c src/gfx.c src/ui_fonts.c
SRCS += src/fpga_clock.c src/scope_timebase.c $(FPGA_IMAGE)

# The AdHoc protocol: the session, its allocator and the C functions it needs; then the code the generator wrote and
# the part of its runtime this protocol uses.
SRCS += src/remote.c src/heap.c src/libc.c
ADHOC_SRC := $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
	$(addprefix $(GEN_DIR)/lib/,adhoc_runtime.c adhoc/buf.c adhoc/bytes.c adhoc/field_chain.c \
		adhoc/handlers.c adhoc/os_sync.c adhoc/pack_bits.c adhoc/spin_lock.c adhoc/vec.c adhoc/connection/external.c \
		adhoc/connection/receiver/bytes_copy.c adhoc/connection/receiver/receiver.c \
		adhoc/connection/receiver/rx_chunked.c \
		adhoc/connection/receiver/rx_on_error.c adhoc/connection/receiver/rx_stream.c \
		adhoc/connection/transmitter/transmitter.c adhoc/connection/transmitter/tx_chunked.c \
		adhoc/connection/transmitter/tx_on_error.c \
		adhoc/connection/transmitter/tx_stream.c collections/FloatList.c collections/Pool.c collections/RingBuffer.c \
		collections/UByteList.c collections/UIntList.c network/failure.c)
ADHOC_OBJS := $(patsubst $(GEN_DIR)/%.c,$(BUILD)/adhoc/%.o,$(ADHOC_SRC))
OBJS := $(patsubst src/%.c,$(BUILD)/%.o,$(SRCS)) $(ADHOC_OBJS)

UI_TEST_DEPS := src/ui.c src/scope.h src/scope_metrics.h src/fpga.h src/fft.h src/settings.h
HOST_TEST_FLAGS := -std=c11 -O2 -Wall -Wextra -Werror -ffunction-sections -fdata-sections -fsanitize=address,undefined
ifeq ($(shell uname -s),Darwin)
HOST_TEST_LINK := -Wl,-dead_strip
else
HOST_TEST_LINK := -Wl,--gc-sections -lm
endif
HOST_TEST_LINK += src/fpga_clock.c src/scope_timebase.c src/dmm_text.c src/dmm_stats.c src/battery_calc.c src/hold_confirm.c src/ui_text.c src/ui_status.c src/scope_overlay.c
HOST_TEST_BINS := $(BUILD_ROOT)/tests/bootloader-old $(BUILD_ROOT)/tests/bootloader-hw4 \
                  $(BUILD_ROOT)/tests/bootloader_export-old $(BUILD_ROOT)/tests/bootloader_export-hw4 \
                  $(BUILD_ROOT)/tests/usb_client-old $(BUILD_ROOT)/tests/usb_client-hw4 \
                  $(BUILD_ROOT)/tests/dmm-old $(BUILD_ROOT)/tests/dmm-hw4 \
                  $(BUILD_ROOT)/tests/scope_window-old $(BUILD_ROOT)/tests/scope_window-hw4 \
                  $(BUILD_ROOT)/tests/scope_measurements-old $(BUILD_ROOT)/tests/scope_measurements-hw4 \
                  $(BUILD_ROOT)/tests/fft $(BUILD_ROOT)/tests/fft-hw4 \
                  $(BUILD_ROOT)/tests/settings $(BUILD_ROOT)/tests/settings-hw4 \
                  $(BUILD_ROOT)/tests/generator-old $(BUILD_ROOT)/tests/generator-hw4 \
                  $(BUILD_ROOT)/tests/fpga_timing-old $(BUILD_ROOT)/tests/fpga_timing-hw4 \
                  $(BUILD_ROOT)/tests/ui_render-old $(BUILD_ROOT)/tests/ui_render-hw4 \
                  $(BUILD_ROOT)/tests/gfx $(BUILD_ROOT)/tests/lcd-roll $(BUILD_ROOT)/tests/lcd-quiet $(BUILD_ROOT)/tests/runtime-timing $(BUILD_ROOT)/tests/runtime-timing-hw4 \
                  $(BUILD_ROOT)/tests/keys-old $(BUILD_ROOT)/tests/keys-hw4 \
                  $(BUILD_ROOT)/tests/fw_update-old $(BUILD_ROOT)/tests/fw_update-hw4 \
                  $(BUILD_ROOT)/tests/w25q-old $(BUILD_ROOT)/tests/w25q-hw4 \
                  $(BUILD_ROOT)/tests/dmm_beep-hw4 $(BUILD_ROOT)/tests/dmm_beep_main-hw4 \
                  $(BUILD_ROOT)/tests/arb_csv \
                  $(BUILD_ROOT)/tests/dmm_stats \
                  $(BUILD_ROOT)/tests/battery_calc $(BUILD_ROOT)/tests/hold_confirm \
                  $(BUILD_ROOT)/tests/scope_overlay

$(HOST_TEST_BINS): src/fpga_clock.c src/fpga_clock.h src/scope.h src/scope_timebase.h src/scope_timebase.c
$(BUILD_ROOT)/tests/dmm-old $(BUILD_ROOT)/tests/dmm-hw4 $(BUILD_ROOT)/tests/fpga_timing-old $(BUILD_ROOT)/tests/fpga_timing-hw4 $(BUILD_ROOT)/tests/ui_render-old $(BUILD_ROOT)/tests/ui_render-hw4: src/clock_tree.h
.DEFAULT_GOAL := all
.PHONY: all clean clean-dist release release-lt-hw4 release-hw4 print-version test test-python test-layout virtual preview screenshots

all: $(BUILD)/$(PROJECT).bin

test: $(HOST_TEST_BINS) $(BUILD_ROOT)/tests/ring-trigger $(BUILD_ROOT)/tests/fpga-pack-old $(BUILD_ROOT)/tests/fpga-pack-hw4
	$(BUILD_ROOT)/tests/fpga-pack-old
	$(BUILD_ROOT)/tests/fpga-pack-hw4
	$(BUILD_ROOT)/tests/ring-trigger
	@for test_bin in $(HOST_TEST_BINS); do \
		"$$test_bin" || exit $$?; \
	done

# Upstream checks written in Python: optional, the build does not need them.
test-python:
	python3 tests/iap_flash_mac.py
	python3 tests/ring_fabric.py

# The layouts linker.ld must refuse: calibration pages, bank boundary, overlap.
test-layout:
	@mkdir -p $(BUILD_ROOT)/tests
	@for bad in "0x08007000 0x07E801 0x08080000" "0x08080000 0x07E801 0x08000000" "0x08008000 0x002000 0x080FE800" \
	            "0x08008000 0x038000 0x08060000" "0x08008000 0x038000 0x08030000"; do \
		set -- $$bad; \
		if echo 'int x;' | $(CROSS_CC) $(ARCH) -nostdlib -Wl,-e,0 -Wl,--defsym=APP_BASE=$$1 -Wl,--defsym=APP_SIZE=$$2 \
			-Wl,--defsym=STAGE_BASE=$$3 -T linker.ld -xc - -o $(BUILD_ROOT)/tests/layout.elf 2>/dev/null; \
		then echo "layout $$bad was accepted"; exit 1; fi; \
	done; echo "layout guards: ok"

$(BUILD_ROOT)/tests/fpga-pack-old: tests/fpga_pack.c src/fpga_bitstream.h src/fpga_bitstream.c src/fpga_packed_old.c
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DIMAGE='"../src/fpga_bitstream.c"' -DPACKED='"../src/fpga_packed_old.c"' $< -o $@

$(BUILD_ROOT)/tests/fpga-pack-hw4: tests/fpga_pack.c src/fpga_bitstream.h src/fpga_bitstream_hw4.c src/fpga_packed_hw4.c
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DIMAGE='"../src/fpga_bitstream_hw4.c"' -DPACKED='"../src/fpga_packed_hw4.c"' $< -o $@

$(BUILD_ROOT)/tests/bootloader-old $(BUILD_ROOT)/tests/bootloader-hw4: tests/bootloader.c src/bootloader.c src/bootloader.h src/app_config.h src/crc32.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) -DAPP_BASE_ADDR=$(if $(filter %-hw4,$@),0x08007000u,0x08008000u) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/usb_client-old $(BUILD_ROOT)/tests/usb_client-hw4: tests/usb_client.c tests/bootloader_export.c src/usb_msc.c src/usb_client.inc src/usb_msc.h src/w25q.h src/fw_update.h src/crc32.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) -DAPP_BASE_ADDR=$(if $(filter %-hw4,$@),0x08007000u,0x08008000u) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/bootloader_export-old $(BUILD_ROOT)/tests/bootloader_export-hw4: tests/bootloader_export.c src/usb_msc.c src/usb_client.inc src/usb_msc.h src/bootloader.h src/w25q.h src/fw_update.h src/stock_logo.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) -DAPP_BASE_ADDR=$(if $(filter %-hw4,$@),0x08007000u,0x08008000u) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/generator-old $(BUILD_ROOT)/tests/generator-hw4: tests/generator.c $(UI_TEST_DEPS) src/siggen.c src/siggen.h src/fft.c src/gfx.c src/ui_fonts.c
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) $< src/siggen.c src/fft.c src/gfx.c src/ui_fonts.c $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/fpga_timing-old $(BUILD_ROOT)/tests/fpga_timing-hw4: tests/fpga_timing.c src/fpga.c src/fpga.h src/hw.h src/scope_timer.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/fw_update-old $(BUILD_ROOT)/tests/fw_update-hw4: tests/fw_update.c src/fw_update.c src/fw_update.h src/app_config.h src/hw.h src/stock_logo.h src/internal_flash.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) $(if $(filter %-hw4,$@),-DAPP_BASE_ADDR=0x08007000u -DAPP_FLASH_SIZE_BYTES=0x00079000u -DFW_STAGE_BASE_ADDR=0x08080000u,) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/dmm-old $(BUILD_ROOT)/tests/dmm-hw4: tests/dmm.c src/dmm.c src/dmm.h $(UI_TEST_DEPS) src/hw.h Makefile
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) -DEXPECTED_FW_VERSION='"$(VERSION)"' -DFIRMWARE_VERSION_TEXT='"$(VERSION)"' $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/%-old: tests/%.c $(UI_TEST_DEPS) src/gfx.c src/ui_fonts.c
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=0 $< src/gfx.c src/ui_fonts.c $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/%-hw4: tests/%.c $(UI_TEST_DEPS) src/gfx.c src/ui_fonts.c
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=1 $< src/gfx.c src/ui_fonts.c $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/fft $(BUILD_ROOT)/tests/fft-hw4: tests/fft.c src/fft.c src/fft.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/arb_csv: tests/arb_csv.c src/arb_csv.c src/arb_csv.h src/usb_msc.h src/w25q.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/hold_confirm: tests/hold_confirm.c src/hold_confirm.c src/hold_confirm.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/scope_overlay: tests/scope_overlay.c src/scope_overlay.c src/scope_overlay.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/battery_calc: tests/battery_calc.c src/battery_calc.c src/battery_calc.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/dmm_stats: tests/dmm_stats.c src/dmm_stats.c src/dmm_stats.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/settings $(BUILD_ROOT)/tests/settings-hw4: tests/settings.c src/settings.c src/settings.h src/hw.h src/internal_flash.h src/crc32.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/ui_render-old $(BUILD_ROOT)/tests/ui_render-hw4: tests/ui_render.c tools/host_display.h $(UI_TEST_DEPS) src/ui_status.c src/dmm.c src/display.c src/font.c src/gfx.c src/ui_fonts.c src/fft.c
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) $< src/gfx.c src/ui_fonts.c $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/keys-old $(BUILD_ROOT)/tests/keys-hw4: tests/keys.c src/board.c src/board.h src/key_timing.h
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/dmm_beep-hw4: tests/dmm_beep.c tests/sparse_regs.h src/board.c src/board.h src/key_timing.h
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=1 $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/dmm_beep_main-hw4: tests/dmm_beep_main.c tests/sparse_regs.h src/main.c src/board.c src/board.h src/key_timing.h
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=1 $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/runtime-timing $(BUILD_ROOT)/tests/runtime-timing-hw4: tests/runtime_timing.c src/scope.c src/key_timing.h src/elapsed_clock.h
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) -DSCOPE_HW_CAPTURE=1 $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/ring-trigger: tests/ring_trigger.c tests/scope_measurements.c $(UI_TEST_DEPS)
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=0 -DLEGACY_RING_TRIGGER=1 $< src/gfx.c src/ui_fonts.c $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/lcd-roll $(BUILD_ROOT)/tests/lcd-quiet: tests/lcd_capture_quiet.c src/display.c src/display.h src/irq_guard.h
	@mkdir -p $(@D)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-quiet,$@),1,0) $< $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/gfx: tests/gfx.c src/gfx.c src/gfx.h src/ui_fonts.c src/ui_fonts.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) $< src/ui_fonts.c $(HOST_TEST_LINK) -o $@

$(BUILD_ROOT)/tests/w25q-old $(BUILD_ROOT)/tests/w25q-hw4: tests/w25q.c src/w25q.c src/w25q.h src/board.h src/hw.h
	@mkdir -p $(dir $@)
	$(CLANG) $(HOST_TEST_FLAGS) -DHW_TARGET_HW40=$(if $(filter %-hw4,$@),1,0) $< $(HOST_TEST_LINK) -o $@

# The virtual instrument ( tools/virtual ): the firmware's protocol session, heap and screens with the hardware
# replaced, its USB port a TCP port. 32 bit, so that structures and the protocol heap have their sizes on the chip.
VIRTUAL_HW40 ?= 0
VIRTUAL := $(BUILD_ROOT)/virtual
VIRTUAL_CC := $(CLANG) -m32 -std=gnu17 -O1 -g -I src $(ADHOC_INC) -I tools/virtual \
	-DADHOC_SINGLE_THREAD=1 -DADHOC_PANIC_ABORT=1 \
	-DHW_TARGET_HW40=$(VIRTUAL_HW40) $(if $(filter 0,$(VIRTUAL_HW40)),-DLEGACY_RING_TRIGGER=1) \
	-DSCOPE_HW_CAPTURE=1 -DSCOPE_UI_SAFE_STUB=0 -DSCOPE_ANALOG_CONFIG=1 -DSCOPE_ATTENUATOR_CONFIG=1 -DUI_REMOTE=1 \
	-DFIRMWARE_VERSION_TEXT='"$(VERSION)"' -D_CRT_SECURE_NO_WARNINGS
VIRTUAL_OWN := src/dmm_text.c src/dmm_stats.c src/battery_calc.c src/hold_confirm.c src/ui_text.c src/ui_status.c \
	src/scope_overlay.c src/fpga_clock.c src/scope_timebase.c \
	tools/virtual/settings_ram.c tools/virtual/net.c
VIRTUAL_PROTOCOL := src/remote.c src/heap.c $(ADHOC_SRC)

virtual: $(VIRTUAL)/f2c23t_virtual.exe

$(VIRTUAL)/f2c23t_virtual.exe: $(VIRTUAL_OWN) $(VIRTUAL_PROTOCOL) tools/virtual/device.c tools/virtual/alloc.h \
		tools/virtual/vdev.h src/ui.c src/ui_remote.inc src/remote_ui.h
	@mkdir -p $(VIRTUAL)
	$(VIRTUAL_CC) -w -c tools/virtual/device.c -o $(VIRTUAL)/device.o
	@set -e; for f in $(VIRTUAL_PROTOCOL); do \
		$(VIRTUAL_CC) -w -include tools/virtual/alloc.h -c $$f -o $(VIRTUAL)/p_$$(echo $$f | tr / _ | sed 's/\.c$$/.o/'); \
	done
	$(VIRTUAL_CC) $(VIRTUAL_OWN) $(VIRTUAL)/*.o -lws2_32 -ladvapi32 -lbcrypt -o $@

# Render every screen on the host with the firmware's own drawing code:
# build/preview/*.ppm are the exact 320x240 framebuffers.
preview: tools/screen_preview.c tools/host_display.h $(UI_TEST_DEPS) src/ui_status.c src/dmm.c src/display.c src/gfx.c src/ui_fonts.c
	@mkdir -p $(BUILD_ROOT)/preview
	$(CLANG) -std=c11 -O1 -Wall -Wextra -ffunction-sections -fdata-sections -DHW_TARGET_HW40=1 -DSCOPE_UI_SAFE_STUB=0 -DSCREEN_PREVIEW_DIR='"$(BUILD_ROOT)/preview"' $< $(HOST_TEST_LINK) -o $(BUILD_ROOT)/preview/run
	$(BUILD_ROOT)/preview/run

# README screenshots: the preview frames at 2x, pixel-exact (needs Pillow).
screenshots: preview tools/ppm_to_png.py
	rm -f docs/screenshots/*.png
	python3 tools/ppm_to_png.py $(BUILD_ROOT)/preview docs/screenshots

$(BUILD)/%.o: src/%.c $(BUILD)/compile.flags
	@mkdir -p $(@D)
	$(CROSS_CC) $(CFLAGS) $(FILE_CFLAGS) -MMD -MP -c $< -o $@

$(BUILD)/adhoc/%.o: $(GEN_DIR)/%.c $(BUILD)/compile.flags
	@mkdir -p $(@D)
	$(CROSS_CC) $(CFLAGS) -w $(FILE_CFLAGS) -MMD -MP -c $< -o $@

# Upstream code stays free of warnings; the generated code and its runtime are not held to that.
$(filter-out $(BUILD)/adhoc/%,$(OBJS)): FILE_CFLAGS := -Werror
# Code the compiler calls by itself cannot be a part of the link-time optimisation.
$(BUILD)/libc.o $(BUILD)/startup.o: FILE_CFLAGS := -Werror -fno-lto
# The library's console handler prints nothing on the device ( quiet.h ).
$(BUILD)/adhoc/lib/network/failure.o: FILE_CFLAGS := -include src/quiet.h
ifeq ($(wildcard $(GEN_DIR)/gen),)
$(error no generated code in $(GEN_DIR): run AdHocAgent AdHocScope.cs in common/protocol)
endif

# Recompile on a version or profile change even when reusing a build directory.
.PHONY: FORCE
$(BUILD)/compile.flags: FORCE
	@mkdir -p $(@D)
	@printf '%s\n' "$(CROSS_CC)" $(CFLAGS) > $@.tmp
	@cmp -s $@.tmp $@ && rm $@.tmp || mv $@.tmp $@

-include $(OBJS:.o=.d)

$(BUILD)/$(PROJECT).elf: $(OBJS) linker.ld
	$(CROSS_CC) $(LDFLAGS) $(OBJS) -lgcc -o $@

$(BUILD)/$(PROJECT).bin: $(BUILD)/$(PROJECT).elf
	$(OBJCOPY) -O binary --gap-fill 0xff $< $@
	$(SIZE) -A $<

clean:
	rm -rf $(BUILD_ROOT)

clean-dist:
	rm -rf $(DIST)

print-version:
	@printf '%s\n' '$(VERSION)'

release: clean-dist
	$(MAKE) release-lt-hw4 release-hw4

release-lt-hw4:
	$(MAKE) BUILD=$(BUILD_ROOT)/lt-hw4 APP_BASE=0x08008000 HW_TARGET_HW40=0 all
	@mkdir -p $(DIST)
	cp $(BUILD_ROOT)/lt-hw4/$(PROJECT).bin $(DIST)/F2C23T-$(VERSION)-08008000.bin

release-hw4:
	$(MAKE) BUILD=$(BUILD_ROOT)/hw4.0 APP_BASE=0x08007000 APP_FLASH_SIZE=0x00079000 FW_STAGE_BASE=0x08080000 HW_TARGET_HW40=1 all
	@mkdir -p $(DIST)
	cp $(BUILD_ROOT)/hw4.0/$(PROJECT).bin $(DIST)/F2C23T-$(VERSION)-HW4.0-08007000.bin
