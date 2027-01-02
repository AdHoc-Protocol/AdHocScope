##############################################################################
# The extension of the stock DSO-TC3 firmware with AdHoc. Needs make and an ARM GCC:
#   make GCC_BIN=/path/to/arm-none-eabi/bin/ BUILD=build      ( may be left out when the compiler is on the PATH )
# No C library and no startup code: ../src/libc.c and ../src/heap.c are all the extension and the AdHoc runtime take.
# The result is the block that goes to 0x0805E000; it is useless without the hooks in the stock image ( ../../README.md ).
BUILD ?= build
BIN = dso-tc3-adhoc
GCC_BIN ?=
ARM ?= $(GCC_BIN)
# The protocol: the generated code of the instrument ( run AdHocAgent AdHocScope.cs in common/protocol ).
GEN_DIR ?= ../../../common/protocol/AdHocScope/InC/DSOTC3

CC = $(ARM)arm-none-eabi-gcc
OBJCOPY = $(ARM)arm-none-eabi-objcopy
SIZE = $(ARM)arm-none-eabi-size

# Soft-float, as the original extension: it is entered from hooks that do not expect the FPU to be touched.
CPU = -mcpu=cortex-m4 -mthumb -mfloat-abi=soft

COMMON = $(CPU) -fdata-sections -ffunction-sections -fno-strict-aliasing -fno-diagnostics-show-caret -MMD -MP
INCLUDES = -I../include -I../src -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections

OWN_CFLAGS = $(COMMON) -std=gnu17 -O2 -ffreestanding -fno-builtin -Wall -Wextra -DNDEBUG $(INCLUDES)
ADHOC_CFLAGS = $(COMMON) -std=gnu17 -Os -DNDEBUG $(INCLUDES)

# The symbols only the patched stock image refers to.
HOOKS = extension_ui_hook extension_dma_isr extension_adc_isr extension_wait_hook extension_gen_apply_hook \
  extension_gen_screen_enter extension_render_hook extension_wait_poll
LDFLAGS = $(CPU) -nostdlib -Wl,--gc-sections $(addprefix -Wl$(comma)-u$(comma),$(HOOKS)) -Wl,--script=extension.ld \
  -Wl,-Map,$(BUILD)/$(BIN).map
comma := ,

OWN = main remote usb frames roll screen ui gen heap libc
# The generated code and the parts of its library that need no sockets and no OS. What the protocol does not use is
# dropped by --gc-sections. The link carries the plain stream of the connection: the framing of the library is not built.
ADHOC_SRC = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
  $(filter-out $(GEN_DIR)/lib/adhoc/os_%.c $(GEN_DIR)/lib/adhoc/dns.c %_file.c %_avx2.c %_sse2.c %_sse42.c %_framing.c, \
    $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
      $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/collections/*.c)) \
  $(wildcard $(GEN_DIR)/lib/network/failure.c)

OBJS = $(addprefix $(BUILD)/own/,$(addsuffix .o,$(OWN))) $(patsubst $(GEN_DIR)/%.c,$(BUILD)/%.o,$(ADHOC_SRC))

.PHONY: all clean size

all: $(BUILD)/$(BIN).bin size

$(BUILD)/$(BIN).elf: $(OBJS) extension.ld
	@echo LD $@
	@$(CC) $(LDFLAGS) $(OBJS) -lgcc -o $@

$(BUILD)/$(BIN).bin: $(BUILD)/$(BIN).elf
	@$(OBJCOPY) -O binary $< $@

$(BUILD)/own/%.o: ../src/%.c
	@mkdir -p $(@D)
	@echo CC $<
	@$(CC) $(OWN_CFLAGS) -c $< -o $@

$(BUILD)/gen/%.o: $(GEN_DIR)/gen/%.c
	@mkdir -p $(@D)
	@echo CC $<
	@$(CC) $(ADHOC_CFLAGS) -w -c $< -o $@

$(BUILD)/lib/%.o: $(GEN_DIR)/lib/%.c
	@mkdir -p $(@D)
	@echo CC $<
	@$(CC) $(ADHOC_CFLAGS) -w -c $< -o $@

# See quiet.h.
$(BUILD)/lib/network/failure.o: ADHOC_CFLAGS += -include ../src/quiet.h
# GCC must not turn the loops of libc.c into calls of the functions they implement.
$(BUILD)/own/libc.o: OWN_CFLAGS += -fno-tree-loop-distribute-patterns

size: $(BUILD)/$(BIN).elf
	@$(SIZE) $<

clean:
	@-rm -rf $(BUILD)

-include $(OBJS:.o=.d)
