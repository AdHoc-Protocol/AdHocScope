# Build:  make APP=<name>     name = app (the firmware) or a test app in apps/<name>
# Output: build/APP_DSO-510_<APP>.bin  -> copy onto the scope's IAP drive (tools/flash.sh)
APP     ?= app
# GCC: arm-none-eabi on PATH, or GCC_BIN=<its bin folder>/
CC      = $(GCC_BIN)arm-none-eabi-gcc
OBJCOPY = $(GCC_BIN)arm-none-eabi-objcopy
SIZE    = $(GCC_BIN)arm-none-eabi-size
ARCH    = -mcpu=cortex-m4 -mthumb -mfpu=fpv4-sp-d16 -mfloat-abi=hard
CFLAGS  = $(ARCH) -O2 -g -Wall -Wextra -ffreestanding -ffunction-sections -fdata-sections \
          -fno-tree-loop-distribute-patterns -fno-math-errno -Icommon -Icore -Iapp -Istorage -Ithird_party/fatfs
CFLAGS += $(EXTRA)
# The gains of one unit against a multimeter, 65536 = 1 ( app/main.c ); none by default. For a unit whose input reads
# 1.0200 of the voltage and whose generator gives 0.9800 of what is set:
#     make UNITCAL="-DCAL_INPUT_GAIN_Q16=64251 -DCAL_GEN_GAIN_Q16=66873"
UNITCAL ?=
CFLAGS += $(UNITCAL)
LDFLAGS = -nostdlib -T common/link.ld -Wl,--gc-sections -Wl,-Map=build/$(APP).map

COMMON  = $(wildcard common/*.c)
CORE    = $(wildcard core/*.c)
STORAGE = $(wildcard storage/*.c)
FF_OBJ  = build/ff.o
# The protocol: the generated code of the instrument and the parts of its library that need no sockets and no OS
# ( run AdHocAgent AdHocScope.cs in common/protocol ). What a part does not use is dropped by --gc-sections; platform/
# gives the few things the rest asks for, app/remote.c the files of the packs.
GEN_DIR ?= ../../../common/protocol/AdHocScope/InC/DSO510
ADHOC_INC = -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections -Iplatform
ADHOC_SRC = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
            $(filter-out $(GEN_DIR)/lib/adhoc/os_%.c $(GEN_DIR)/lib/adhoc/dns.c %_file.c %_avx2.c %_sse2.c %_sse42.c, \
              $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
                         $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/adhoc/connection/*/*/*.c \
                         $(GEN_DIR)/lib/collections/*.c)) \
            $(GEN_DIR)/lib/network/failure.c $(GEN_DIR)/lib/network/TCP/web_socket.c
ADHOC_OBJ = $(patsubst $(GEN_DIR)/%.c,build/adhoc/%.o,$(ADHOC_SRC)) \
            $(patsubst %.c,build/obj/%.o,$(wildcard platform/*.c))
# Noise on the network: adhoc-crypto with Monocypher, linked into the firmware ( the chip loads no libraries ).
CRYPTO_DIR = third_party/adhoc-crypto
CRYPTO_DEF = -DADHOC_CRYPTO_STATIC -DADHOC_CRYPTO_MONOCYPHER -I$(CRYPTO_DIR)/monocypher
CRYPTO_OBJ = $(patsubst %.c,build/obj/%.o,$(CRYPTO_DIR)/adhoc_crypto.c $(wildcard $(CRYPTO_DIR)/monocypher/*.c))
ifeq ($(APP),hello)
SRCS = apps/hello/main.c common/startup.c
OBJS =
else ifeq ($(APP),app)
SRCS = $(wildcard app/*.c) $(COMMON) $(CORE) $(STORAGE)
OBJS = $(FF_OBJ) $(ADHOC_OBJ) $(CRYPTO_OBJ)
CFLAGS += $(ADHOC_INC)
else
SRCS = apps/$(APP)/main.c $(COMMON) $(CORE) $(STORAGE)
OBJS = $(FF_OBJ)
endif

ELF = build/$(APP).elf
BIN = build/APP_DSO-510_$(APP).bin
APPS = $(notdir $(wildcard apps/*)) $(if $(wildcard app/main.c),app)
HDRS = $(wildcard common/*.h core/*.h app/*.h storage/*.h third_party/fatfs/*.h)

all: $(BIN)

$(FF_OBJ): third_party/fatfs/ff.c third_party/fatfs/ffconf.h third_party/fatfs/ff.h | build
	$(CC) $(CFLAGS) -w -c $< -o $@

build/obj/%.o: %.c | build
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -std=gnu17 -Os -w -DNDEBUG $(CRYPTO_DEF) -MMD -MP -c $< -o $@

build/adhoc/%.o: $(GEN_DIR)/%.c | build
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) $(ADHOC_INC) -std=gnu17 -Os -w -DNDEBUG -MMD -MP -c $< -o $@

-include $(ADHOC_OBJ:.o=.d) $(CRYPTO_OBJ:.o=.d)

$(ELF): $(SRCS) $(OBJS) $(HDRS) common/link.ld | build
	$(CC) $(CFLAGS) $(LDFLAGS) $(SRCS) $(OBJS) -lgcc -o $@

$(BIN): $(ELF)
	$(OBJCOPY) -O binary $< $@
	$(SIZE) $<

build:
	mkdir -p build

everything:
	for a in $(APPS); do $(MAKE) --no-print-directory APP=$$a || exit 1; done

clean:
	rm -rf build

.PHONY: all clean everything
