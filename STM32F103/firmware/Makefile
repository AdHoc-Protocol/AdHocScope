# Build:  make            -> build/bluepill-full.bin, the whole flash: the boot loader and the firmware behind it,
#                            build/bluepill.bin, the firmware alone, for the page to write over USB
#         make flash      -> both onto the board over ST-Link
#         build/dfu.exe      -> the tool of the computer that writes build/bluepill.bin over USB ( ../tools/dfu.c ):
#                            build/dfu.exe build/bluepill.bin   ( see ../README.md )
# GCC: arm-none-eabi on PATH, or GCC_BIN=<its bin folder>/
HOSTCC ?= clang
CC      = $(GCC_BIN)arm-none-eabi-gcc
OBJCOPY = $(GCC_BIN)arm-none-eabi-objcopy
SIZE    = $(GCC_BIN)arm-none-eabi-size
PROBE_RS ?= probe-rs
PROBE    ?= 0483:3748
CHIP     ?= STM32F103C8

ARCH    = -mcpu=cortex-m3 -mthumb
CFLAGS  = $(ARCH) -std=gnu17 -g -ffreestanding -ffunction-sections -fdata-sections -fno-tree-loop-distribute-patterns \
          -fno-math-errno -Isrc -Iplatform
LDFLAGS = -nostdlib -T bluepill.ld -Wl,--gc-sections -Wl,-Map=build/bluepill.map -Wl,--print-memory-usage

# The protocol: the generated code of the instrument and the parts of its library that need no sockets and no OS
# ( run AdHocAgent AdHocScope.cs in common/protocol ). What a part does not use is dropped by --gc-sections.
GEN_DIR ?= ../../common/protocol/AdHocScope/InC/STM32F103
ADHOC_INC = -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections
ADHOC_SRC = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
            $(filter-out $(GEN_DIR)/lib/adhoc/os_%.c $(GEN_DIR)/lib/adhoc/dns.c %_file.c %_framing.c %_avx2.c %_sse2.c %_sse42.c, \
              $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
                         $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/adhoc/connection/*/*/*.c \
                         $(GEN_DIR)/lib/collections/*.c)) \
            $(wildcard $(GEN_DIR)/lib/network/failure.c)
ADHOC_OBJ = $(patsubst $(GEN_DIR)/%.c,build/adhoc/%.o,$(ADHOC_SRC))

SRCS = $(wildcard src/*.c platform/*.c)
OBJS = $(patsubst %.c,build/%.o,$(SRCS))

all: build/bluepill-full.bin build/dfu.exe

build/dfu.exe: ../tools/dfu.c
	@mkdir -p $(dir $@)
	$(HOSTCC) -O2 -o $@ $< -lwinusb -lsetupapi -ladvapi32 -luser32

# The boot loader ( boot/ ): the first 4 KB of the flash, on its own, with nothing of the firmware.
build/boot.elf: boot/boot.c boot/boot.h boot/boot.ld src/chip.h
	@mkdir -p $(dir $@)
	$(CC) $(ARCH) -std=gnu17 -g -Os -ffreestanding -fno-tree-loop-distribute-patterns -ffunction-sections -fdata-sections \
	      -Wall -Wextra -nostdlib -T boot/boot.ld -Wl,--gc-sections -Wl,--print-memory-usage boot/boot.c -o $@

build/bluepill.bin: build/bluepill.elf
	$(OBJCOPY) -O binary $< $@

build/bluepill-full.bin: build/boot.elf build/bluepill.bin
	$(OBJCOPY) -O binary --gap-fill 0xFF --pad-to 0x08001000 build/boot.elf build/boot.bin
	cat build/boot.bin build/bluepill.bin > $@

build/adhoc/%.o: $(GEN_DIR)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -Os -fbuiltin -w -DNDEBUG -MMD -MP -c $< -o $@   # -fbuiltin: a memcpy of a word is a load, not a call

build/%.o: %.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -O2 -Wall -Wextra -MMD -MP -c $< -o $@

build/bluepill.elf: $(OBJS) $(ADHOC_OBJ) bluepill.ld
	$(CC) $(ARCH) $(LDFLAGS) $(OBJS) $(ADHOC_OBJ) -lgcc -o $@
	$(SIZE) $@

-include $(OBJS:.o=.d) $(ADHOC_OBJ:.o=.d)

flash: build/bluepill-full.bin
	$(PROBE_RS) download --probe $(PROBE) --chip $(CHIP) --protocol swd --binary-format bin --base-address 0x08000000 $<
	$(PROBE_RS) reset --probe $(PROBE) --chip $(CHIP) --protocol swd

clean:
	rm -rf build
.PHONY: all flash clean
