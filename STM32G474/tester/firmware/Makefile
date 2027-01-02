# Build:  make   -> build/tester.elf, build/tester.bin
# GCC: arm-none-eabi on PATH, or GCC_BIN=<its bin folder>/
# Flash: tools/dfu.exe firmware/build/tester.bin   ( see ../README.md )
CC      = $(GCC_BIN)arm-none-eabi-gcc
OBJCOPY = $(GCC_BIN)arm-none-eabi-objcopy
SIZE    = $(GCC_BIN)arm-none-eabi-size

ARCH    = -mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard
CFLAGS  = $(ARCH) -std=gnu17 -g -ffreestanding -ffunction-sections -fdata-sections -fno-tree-loop-distribute-patterns \
          -fno-math-errno -Isrc -Iplatform
LDFLAGS = -nostdlib -T g474.ld -Wl,--gc-sections -Wl,-Map=build/tester.map -Wl,--print-memory-usage

# The protocol: the generated code of the instrument and the parts of its library that need no sockets and no OS.
# What a part does not use is dropped by --gc-sections.
GEN_DIR ?= ../protocol/G474Tester/InC/Device
ADHOC_INC = -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections
ADHOC_SRC = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
            $(filter-out $(GEN_DIR)/lib/adhoc/os_%.c $(GEN_DIR)/lib/adhoc/dns.c %_file.c %_avx2.c %_sse2.c %_sse42.c, \
              $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
                         $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/adhoc/connection/*/*/*.c \
                         $(GEN_DIR)/lib/collections/*.c)) \
            $(wildcard $(GEN_DIR)/lib/network/failure.c)
ADHOC_OBJ = $(patsubst $(GEN_DIR)/%.c,build/adhoc/%.o,$(ADHOC_SRC))

SRCS = $(wildcard src/*.c platform/*.c)
OBJS = $(patsubst %.c,build/%.o,$(SRCS))

all: build/tester.bin

build/adhoc/%.o: $(GEN_DIR)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -Os -w -DNDEBUG -MMD -MP -c $< -o $@

build/%.o: %.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -O2 -Wall -Wextra -DNDEBUG -MMD -MP -c $< -o $@

build/tester.elf: $(OBJS) $(ADHOC_OBJ) g474.ld
	$(CC) $(ARCH) $(LDFLAGS) $(OBJS) $(ADHOC_OBJ) -lgcc -o $@
	$(SIZE) $@

build/tester.bin: build/tester.elf
	$(OBJCOPY) -O binary $< $@

-include $(OBJS:.o=.d) $(ADHOC_OBJ:.o=.d)

clean:
	rm -rf build
.PHONY: all clean
