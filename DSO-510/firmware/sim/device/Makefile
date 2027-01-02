# The virtual instrument: the firmware's own app, core, storage and protocol code, on emulated hardware.
#   make -C sim/device            -> build/dso-device[.exe]   ( TCP 127.0.0.1:5510 in place of the USB serial port )
# Windows: 32 bit, so that structures and the protocol heap have the sizes they have on the chip. Elsewhere: for the
# PC's own word size and on its own heap, a 32 bit C library being rare there - the chip's heap is checked on Windows.
ifeq ($(OS),Windows_NT)
CC     = clang -m32
ALLOC  = -include alloc.h
LDLIBS = -lws2_32 -lwinmm -ladvapi32 -lbcrypt -lcrypt32
EXE    = build/dso-device.exe
DEFS_PC = -Wno-macro-redefined
# the 32 bit x86 build takes none of the SIMD variants of the library
SKIP   = %_avx2.c %_sse2.c %_sse42.c
else
CC     = cc
ALLOC  =
LDLIBS = -lm -lpthread
EXE    = build/dso-device
DEFS_PC =
SKIP   =
endif
FW    = ../../fw
CRYPTO_DIR = $(FW)/third_party/adhoc-crypto
# The protocol's generated code, as fw/Makefile takes it.
GEN_DIR ?= ../../../../common/protocol/AdHocScope/InC/DSO510
INC   = -I. -I$(FW)/common -I$(FW)/core -I$(FW)/app -I$(FW)/storage -I$(FW)/third_party/fatfs -I../../tests \
        -I$(GEN_DIR) -I$(GEN_DIR)/lib -I$(GEN_DIR)/lib/collections -I$(CRYPTO_DIR)/monocypher
DEFS  = -D_CRT_SECURE_NO_WARNINGS -D_USE_MATH_DEFINES $(DEFS_PC) -DFF_USE_MKFS=1 \
        -DADHOC_CRYPTO_STATIC -DADHOC_CRYPTO_MONOCYPHER
CFLAGS = -std=gnu17 -O1 -g $(INC) $(DEFS)

APP  = $(wildcard $(FW)/app/*.c $(FW)/core/*.c $(FW)/storage/*.c)
HOST = hw.c w5500_sim.c unused_net.c ../lcd_sim.c ../../tests/fake_spiflash.c
CRYPTO = $(CRYPTO_DIR)/adhoc_crypto.c $(wildcard $(CRYPTO_DIR)/monocypher/*.c) $(CRYPTO_DIR)/adhoc_crypto_random_host.c
# The library's sources of the file fields are not built: fw/app/remote.c gives them ( os_file_lib.h: the third ).
LIB  = $(filter-out %ConnectionTCP.c,$(wildcard $(GEN_DIR)/gen/*.c $(GEN_DIR)/gen/*/*.c)) \
       $(filter-out %/dns.c %/rx_file.c %/tx_file.c $(SKIP), \
         $(wildcard $(GEN_DIR)/lib/*.c $(GEN_DIR)/lib/adhoc/*.c $(GEN_DIR)/lib/adhoc/connection/*.c \
                    $(GEN_DIR)/lib/adhoc/connection/*/*.c $(GEN_DIR)/lib/adhoc/connection/*/*/*.c \
                    $(GEN_DIR)/lib/collections/*.c)) \
       $(GEN_DIR)/lib/network/failure.c $(GEN_DIR)/lib/network/TCP/web_socket.c

LIB_OBJ = $(patsubst $(GEN_DIR)/%.c,build/lib/%.o,$(LIB)) $(patsubst $(FW)/%.c,build/lib/%.o,$(CRYPTO))
OBJ     = $(patsubst %.c,build/app/%.o,$(notdir $(APP) $(HOST))) build/app/ff.o
VPATH   = $(FW)/app $(FW)/core $(FW)/storage ..  ../../tests .

all: $(EXE)

build/lib/%.o: $(FW)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) -w $(ALLOC) -MMD -MP -c $< -o $@

build/lib/%.o: $(GEN_DIR)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) -w $(ALLOC) -MMD -MP -c $< -o $@

build/lib/lib/adhoc/os_file.o: ALLOC += -include os_file_lib.h

build/app/%.o: %.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) -Wall -MMD -MP -c $< -o $@

build/app/ff.o: $(FW)/third_party/fatfs/ff.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) -w -c $< -o $@

$(EXE): $(OBJ) $(LIB_OBJ)
	$(CC) $(OBJ) $(LIB_OBJ) $(LDLIBS) -o $@

-include $(OBJ:.o=.d) $(LIB_OBJ:.o=.d)

clean:
	rm -rf build

.PHONY: all clean
