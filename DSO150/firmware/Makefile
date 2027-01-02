# Build:  make                  -> build/dso150.elf, .bin ( USB and UART )
#         make BOARD=fnirsi     -> the FNIRSI variant of the buttons and the switch ( no USB )
#         make LINK=uart        -> one link only ( uart or usb )
#         make FULL_STEP=1      -> a knob that makes four quadrature steps a click
# GCC: arm-none-eabi on PATH, or GCC_BIN=<its bin folder>/
CC      = $(GCC_BIN)arm-none-eabi-gcc
OBJCOPY = $(GCC_BIN)arm-none-eabi-objcopy
SIZE    = $(GCC_BIN)arm-none-eabi-size

ARCH    = -mcpu=cortex-m3 -mthumb
CFLAGS  = $(ARCH) -std=gnu17 -g -ffreestanding -ffunction-sections -fdata-sections -fno-tree-loop-distribute-patterns \
          -fno-math-errno -flto -Isrc -Iplatform
LDFLAGS = -flto -Os -nostdlib -T dso150.ld -Wl,--gc-sections -Wl,-Map=$(BUILD)/dso150.map -Wl,--print-memory-usage

DEFS  =
BUILD = build
ifeq ($(BOARD),fnirsi)
DEFS  += -DBOARD_FNIRSI
BUILD := $(BUILD)-fnirsi
endif
ifeq ($(LINK),uart)
DEFS  += -DLINK_NO_USB
BUILD := $(BUILD)-uart
endif
ifeq ($(LINK),usb)
DEFS  += -DLINK_NO_UART
BUILD := $(BUILD)-usb
endif
ifdef FULL_STEP
DEFS  += -DENCODER_FULL_STEP
endif

# The protocol: the generated code of the instrument and the parts of its library that need no sockets and no OS.
# ( run AdHocAgent AdHocScope.cs in common/protocol ). What a part does not use is dropped by --gc-sections.
GEN_DIR ?= ../../common/protocol/AdHocScope/InC/DSO150
ADHOC_INC = -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections
# The links carry the plain stream of the connection: the framing of the library is not built.
ADHOC_SRC = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
            $(filter-out $(GEN_DIR)/lib/adhoc/os_%.c $(GEN_DIR)/lib/adhoc/dns.c %_file.c %_avx2.c %_sse2.c %_sse42.c %_framing.c, \
              $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
                         $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/adhoc/connection/*/*/*.c \
                         $(GEN_DIR)/lib/collections/*.c)) \
            $(wildcard $(GEN_DIR)/lib/network/failure.c)
ADHOC_OBJ = $(patsubst $(GEN_DIR)/%.c,$(BUILD)/adhoc/%.o,$(ADHOC_SRC))

SRCS = $(wildcard src/*.c platform/*.c)
OBJS = $(patsubst %.c,$(BUILD)/%.o,$(SRCS))

all: $(BUILD)/dso150.bin

# Small everywhere, fast where the time is: the converters and the display.
OPT = -Os
$(BUILD)/src/acq.o $(BUILD)/src/lcd.o: OPT = -O2

$(BUILD)/adhoc/lib/network/failure.o: CFLAGS += -include platform/quiet.h

$(BUILD)/adhoc/%.o: $(GEN_DIR)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(DEFS) $(ADHOC_INC) -Os -w -DNDEBUG -MMD -MP -c $< -o $@

$(BUILD)/%.o: %.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(DEFS) $(ADHOC_INC) $(OPT) -DNDEBUG -Wall -Wextra -MMD -MP -c $< -o $@

$(BUILD)/dso150.elf: $(OBJS) $(ADHOC_OBJ) dso150.ld
	$(CC) $(ARCH) $(LDFLAGS) $(OBJS) $(ADHOC_OBJ) -lgcc -o $@
	$(SIZE) $@

$(BUILD)/dso150.bin: $(BUILD)/dso150.elf
	$(OBJCOPY) -O binary $< $@

-include $(OBJS:.o=.d) $(ADHOC_OBJ:.o=.d)

clean:
	rm -rf build build-*
.PHONY: all clean
