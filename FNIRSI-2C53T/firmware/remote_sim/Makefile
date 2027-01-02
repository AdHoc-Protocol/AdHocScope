# The virtual 2C53T: the firmware's protocol code, scope state and tables on the PC.
#   make -C remote_sim            -> build/remote_sim.exe on Windows, build/remote_sim elsewhere
#                                    ( TCP 127.0.0.1:5520 in place of the USB serial port )
# Windows: 32 bit, so that structures and the heap have the sizes they have on the chip. Elsewhere: the native build
# of the compiler ( `make CC="gcc -m32"` where 32 bit libraries are installed ).
ifeq ($(OS),Windows_NT)
CC     = clang -m32
EXE    = build/remote_sim.exe
OSDEFS = -D_CRT_SECURE_NO_WARNINGS
OSLIBS = -lws2_32 -ladvapi32 -lbcrypt -lcrypt32
else
EXE    = build/remote_sim
OSDEFS = -D_GNU_SOURCE -pthread
OSLIBS = -lm -pthread
endif
SRC   = ../src
# The generated code of this instrument ( common/protocol/AdHocScope.cs ); src/alloc stands in for some of its headers.
ADHOC ?= ../../../common/protocol/AdHocScope/InC/FNIRSI2C53T
INC   = -Ishim -I. -I$(SRC)/sys -I$(SRC)/remote -I$(SRC)/ui -I$(SRC)/drivers -I$(SRC)/util -I$(SRC)/dsp -I$(SRC)/tasks \
        -I$(SRC)/alloc -I$(ADHOC) -I$(ADHOC)/lib -I$(ADHOC)/lib/collections
DEFS  = $(OSDEFS) -D_USE_MATH_DEFINES -Wno-macro-redefined \
        -DEMULATOR_BUILD -DFEATURE_FFT -DFPGA_WARM_HANDOFF_TEST=1
CFLAGS = -std=gnu17 -O1 -g $(INC) $(DEFS)

# the firmware's own files
APP  = $(SRC)/remote/remote.c $(SRC)/remote/remote_device.c $(SRC)/sys/heap.c \
       $(SRC)/ui/scope_state.c $(SRC)/ui/scope_cal.c $(SRC)/ui/scope_timebase.c $(SRC)/ui/scope_layout.c \
       $(SRC)/ui/theme.c $(SRC)/dsp/signal_gen.c $(SRC)/dsp/trig_pos.c $(SRC)/util/auto_off.c \
       $(SRC)/drivers/acq_stamp.c $(SRC)/ui/scope_zero.c $(SRC)/drivers/flash_regions.c
HOST = main.c sim_hw.c alloc.c
# The parts of the library the firmware links ( ../Makefile ), and nothing else.
LIB  = $(filter-out %ConnectionTCP.c,$(wildcard $(ADHOC)/gen/*.c $(ADHOC)/gen/*/*.c)) \
       $(addprefix $(ADHOC)/lib/,adhoc_runtime.c adhoc/ascii.c adhoc/buf.c adhoc/bytes.c adhoc/field_chain.c \
         adhoc/handlers.c adhoc/os_sync.c adhoc/pack_bits.c adhoc/spin_lock.c adhoc/vec.c adhoc/connection/external.c \
         adhoc/connection/receiver/bytes_copy.c adhoc/connection/receiver/receiver.c adhoc/connection/receiver/rx_bits.c \
         adhoc/connection/receiver/rx_chunked.c adhoc/connection/receiver/rx_on_error.c \
         adhoc/connection/receiver/rx_stream.c adhoc/connection/transmitter/transmitter.c adhoc/connection/transmitter/tx_chunked.c \
         adhoc/connection/transmitter/tx_on_error.c adhoc/connection/transmitter/tx_stream.c \
         adhoc/connection/transmitter/tx_string.c collections/BitsList.c collections/ByteList.c collections/FloatList.c \
         collections/Pool.c collections/RingBuffer.c collections/UByteList.c collections/UShortList.c network/failure.c)

LIB_OBJ = $(patsubst $(ADHOC)/%.c,build/lib/%.o,$(LIB))
OBJ     = $(patsubst %.c,build/app/%.o,$(notdir $(APP) $(HOST)))
VPATH   = $(SRC)/remote $(SRC)/sys $(SRC)/ui $(SRC)/dsp $(SRC)/util $(SRC)/drivers .

all: $(EXE)

build/lib/%.o: $(ADHOC)/%.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) -w -include alloc.h -MMD -MP -c $< -o $@

build/app/%.o: %.c
	@mkdir -p $(dir $@)
	$(CC) $(CFLAGS) -Wall -Wno-unused-function -MMD -MP -c $< -o $@

$(EXE): $(OBJ) $(LIB_OBJ)
	$(CC) $(OBJ) $(LIB_OBJ) $(OSLIBS) -o $@

-include $(OBJ:.o=.d) $(LIB_OBJ:.o=.d)

clean:
	rm -rf build

.PHONY: all clean
