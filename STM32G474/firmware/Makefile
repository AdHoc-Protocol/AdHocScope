# Build:  make   -> build/g474.elf, build/g474.bin
# GCC: arm-none-eabi on PATH, or GCC_BIN=<its bin folder>/
# Flash: tools/dfu.exe firmware/build/g474.bin   ( see README.md )
CC      = $(GCC_BIN)arm-none-eabi-gcc
OBJCOPY = $(GCC_BIN)arm-none-eabi-objcopy
SIZE    = $(GCC_BIN)arm-none-eabi-size

ARCH    = -mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard
CFLAGS  = $(ARCH) -std=gnu17 -g -ffreestanding -ffunction-sections -fdata-sections -fno-tree-loop-distribute-patterns \
          -fno-math-errno -Isrc -Iplatform
LDFLAGS = -nostdlib -T g474.ld -Wl,--gc-sections -Wl,-Map=build/g474.map -Wl,--print-memory-usage

# The protocol: the generated code of the instrument and the parts of its library that need no sockets and no OS.
# What a part does not use is dropped by --gc-sections ( run AdHocAgent AdHocScope.cs in common/protocol ).
GEN_DIR ?= ../../common/protocol/AdHocScope/InC/STM32G474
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

all: build/g474.bin

build/adhoc/%.o: $(GEN_DIR)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -Os -w -DNDEBUG -MMD -MP -c $< -o $@

build/%.o: %.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -O2 -Wall -Wextra -DNDEBUG -MMD -MP -c $< -o $@

build/g474.elf: $(OBJS) $(ADHOC_OBJ) g474.ld
	$(CC) $(ARCH) $(LDFLAGS) $(OBJS) $(ADHOC_OBJ) -lgcc -o $@
	$(SIZE) $@

build/g474.bin: build/g474.elf
	$(OBJCOPY) -O binary $< $@

-include $(OBJS:.o=.d) $(ADHOC_OBJ:.o=.d)

clean:
	rm -rf build
.PHONY: all clean
