# Build:  make   -> build/g431.bin ( the firmware, over USB behind the boot loader ),
#                   build/bench.bin ( measures what the chip does, docs/CHIP.md ),
#                   build/boot.bin ( the boot loader, once, with a programmer at 0x08000000 ),
#                   build/blink.bin ( tries the boot loader ), build/dfu.exe, build/pipe.exe ( tools of the computer )
# GCC: arm-none-eabi on PATH, or GCC_BIN=<its bin folder>/
# Flash: build/dfu.exe build/g431.bin   ( see ../README.md )
CC      = $(GCC_BIN)arm-none-eabi-gcc
OBJCOPY = $(GCC_BIN)arm-none-eabi-objcopy
SIZE    = $(GCC_BIN)arm-none-eabi-size
HOSTCC ?= clang

ARCH    = -mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard
CFLAGS  = $(ARCH) -std=gnu17 -g -ffreestanding -ffunction-sections -fdata-sections -fno-tree-loop-distribute-patterns \
          -fno-math-errno -Isrc -Iplatform
LDFLAGS = -nostdlib -Wl,--gc-sections -Wl,--print-memory-usage

# The protocol: the generated code of the instrument and the parts of its library that need no sockets and no OS
# ( run AdHocAgent AdHocScope.cs in common/protocol ). What a part does not use is dropped by --gc-sections.
GEN_DIR ?= ../../common/protocol/AdHocScope/InC/STM32G431
ADHOC_INC = -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections
ADHOC_SRC = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
            $(filter-out $(GEN_DIR)/lib/adhoc/os_%.c $(GEN_DIR)/lib/adhoc/dns.c %_file.c %_framing.c %_avx2.c %_sse2.c %_sse42.c, \
              $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
                         $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/adhoc/connection/*/*/*.c \
                         $(GEN_DIR)/lib/collections/*.c)) \
            $(wildcard $(GEN_DIR)/lib/network/failure.c)
ADHOC_OBJ = $(patsubst $(GEN_DIR)/%.c,build/adhoc/%.o,$(ADHOC_SRC))

APP_OBJ   = $(patsubst %.c,build/%.o,$(wildcard src/*.c platform/*.c))
# the bench uses the chip layer and the USB of the firmware, not the protocol
BENCH_OBJ = build/bench/bench.o build/src/clock.o build/src/startup.o build/src/usb.o

all: build/g431.bin build/bench.bin build/boot.bin build/blink.bin build/dfu.exe build/pipe.exe

build/adhoc/%.o: $(GEN_DIR)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -Os -w -DNDEBUG -MMD -MP -c $< -o $@

build/%.o: %.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -O2 -Wall -Wextra -DNDEBUG -MMD -MP -c $< -o $@

build/g431.elf: $(APP_OBJ) $(ADHOC_OBJ) g431.ld
	$(CC) $(ARCH) -T g431.ld $(LDFLAGS) -Wl,-Map=build/g431.map $(APP_OBJ) $(ADHOC_OBJ) -lgcc -o $@
	$(SIZE) $@

build/bench.elf: $(BENCH_OBJ) g431.ld
	$(CC) $(ARCH) -T g431.ld $(LDFLAGS) $(BENCH_OBJ) -lgcc -o $@

build/boot.elf: boot/boot.c boot/boot.h boot/boot.ld
	@mkdir -p build
	$(CC) $(CFLAGS) -Os -Wall -Wextra -T boot/boot.ld $(LDFLAGS) boot/boot.c -o $@

build/blink.elf: boot/test/blink.c boot/test/app.ld boot/boot.h
	@mkdir -p build
	$(CC) $(CFLAGS) -Os -Wall -Wextra -T boot/test/app.ld $(LDFLAGS) boot/test/blink.c -o $@

build/%.bin: build/%.elf
	$(OBJCOPY) -O binary $< $@

build/dfu.exe: ../tools/dfu.c
	@mkdir -p build
	$(HOSTCC) -O2 -o $@ $< -lwinusb -lsetupapi -ladvapi32 -luser32

build/pipe.exe: ../tools/pipe.c
	@mkdir -p build
	$(HOSTCC) -O2 -o $@ $< -lwinusb -lsetupapi

-include $(APP_OBJ:.o=.d) $(ADHOC_OBJ:.o=.d) build/bench/bench.d

clean:
	rm -rf build
.PHONY: all clean
