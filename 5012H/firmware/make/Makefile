##############################################################################
# open-5012h with AdHoc over USB. Needs make and an ARM GCC:
#   make GCC_BIN=/path/to/arm-none-eabi/bin/ BUILD=build      ( may be left out when the compiler is on the PATH )
# No C library is linked ( -nostdlib ): ../libc.c and ../heap.c are all the firmware and the AdHoc runtime take.
BUILD ?= build
BIN = open-5012h-adhoc
GCC_BIN ?=
ARM ?= $(GCC_BIN)
# The protocol: the generated code of the instrument ( run AdHocAgent AdHocScope.cs in common/protocol ).
GEN_DIR ?= ../../../common/protocol/AdHocScope/InC/DSO5012H

CC = $(ARM)arm-none-eabi-gcc
OBJCOPY = $(ARM)arm-none-eabi-objcopy
SIZE = $(ARM)arm-none-eabi-size

CPU = -mcpu=cortex-m4 -mthumb -mfloat-abi=hard -mfpu=fpv4-sp-d16

COMMON = $(CPU) -fdata-sections -ffunction-sections -fno-diagnostics-show-caret -MMD -MP
DEFINES = -D__GD32F407VE__ -DF_CPU=250000000
INCLUDES = -I../include -I..

# The firmware of the author, with its own flags.
APP_CFLAGS = $(COMMON) -W -Wall -std=gnu11 -O3 -funsigned-char -funsigned-bitfields $(DEFINES) $(INCLUDES)
# AdHoc: the runtime, the generated code and the session. Small, not fast: the data moves by memcpy and pointers.
ADHOC_CFLAGS = $(COMMON) -std=gnu17 -Os -DNDEBUG $(DEFINES) $(INCLUDES) -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections
LDFLAGS = $(CPU) -nostdlib -Wl,--gc-sections -Wl,--script=../linker/gd32f407ve.ld -Wl,-Map,$(BUILD)/$(BIN).map

APP = main lcd flash timer config buttons battery capture live trigger buffer scope utils fonts images startup_gd32f4 usb logic
ADHOC_OWN = remote heap libc
# The generated code and the parts of its library that need no sockets and no OS. What the protocol does not use is
# dropped by --gc-sections. The link is a plain stream: the framing ( %_framing.c ) is left out.
ADHOC_SRC = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
  $(filter-out $(GEN_DIR)/lib/adhoc/os_%.c $(GEN_DIR)/lib/adhoc/dns.c %_file.c %_framing.c %_avx2.c %_sse2.c %_sse42.c, \
    $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
      $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/collections/*.c)) \
  $(wildcard $(GEN_DIR)/lib/network/failure.c)

APP_OBJS = $(addprefix $(BUILD)/app/,$(addsuffix .o,$(APP)))
ADHOC_OBJS = $(addprefix $(BUILD)/adhoc/,$(addsuffix .o,$(ADHOC_OWN))) \
  $(patsubst $(GEN_DIR)/%.c,$(BUILD)/%.o,$(ADHOC_SRC))
OBJS = $(APP_OBJS) $(ADHOC_OBJS)

.PHONY: all clean size

all: $(BUILD)/$(BIN).bin $(BUILD)/$(BIN).hex size

$(BUILD)/$(BIN).elf: $(OBJS)
	@echo LD $@
	@$(CC) $(LDFLAGS) $(OBJS) -lgcc -o $@

$(BUILD)/$(BIN).hex: $(BUILD)/$(BIN).elf
	@$(OBJCOPY) -O ihex $< $@

$(BUILD)/$(BIN).bin: $(BUILD)/$(BIN).elf
	@$(OBJCOPY) -O binary $< $@

$(BUILD)/app/%.o: ../%.c
	@mkdir -p $(@D)
	@echo CC $<
	@$(CC) $(APP_CFLAGS) -c $< -o $@

$(BUILD)/adhoc/%.o: ../%.c
	@mkdir -p $(@D)
	@echo CC $<
	@$(CC) $(ADHOC_CFLAGS) -c $< -o $@

$(BUILD)/gen/%.o: $(GEN_DIR)/gen/%.c
	@mkdir -p $(@D)
	@echo CC $<
	@$(CC) $(ADHOC_CFLAGS) -w -c $< -o $@

$(BUILD)/lib/%.o: $(GEN_DIR)/lib/%.c
	@mkdir -p $(@D)
	@echo CC $<
	@$(CC) $(ADHOC_CFLAGS) -w -c $< -o $@

# See quiet.h.
$(BUILD)/lib/network/failure.o: ADHOC_CFLAGS += -include ../quiet.h
# GCC must not turn the loops of libc.c into calls of the functions they implement.
$(BUILD)/adhoc/libc.o: ADHOC_CFLAGS += -fno-tree-loop-distribute-patterns

size: $(BUILD)/$(BIN).elf
	@$(SIZE) $<

clean:
	@-rm -rf $(BUILD)

-include $(OBJS:.o=.d)
