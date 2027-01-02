# The virtual instrument built for this computer, Linux or Windows, with the counters of stats.c. Run from the firmware
# folder:
#   make -f tools/virtual/virtual.mk host [HOST_OUT=folder] [HOST_OPT=-O2] [VIRTUAL_HW40=1] [VDEV_ASAN=1]
# The file lists and the definitions are those of the Makefile: what it adds is built here too. The Makefile's own
# `virtual` stays the plain Windows build.
HARNESS := $(patsubst %/,%,$(dir $(lastword $(MAKEFILE_LIST))))
include Makefile

HOST_OUT ?= $(BUILD_ROOT)/virtual-host
HOST_OPT ?= -O2
ifeq ($(OS),Windows_NT)
# 32 bit: structures and the protocol heap have their sizes on the chip.
HOST_ARCH ?= -m32
HOST_EXE := .exe
HOST_LIBS := -lws2_32 -ladvapi32 -lbcrypt
else
# The test machine has no 32-bit headers. With 64-bit pointers the structures of the runtime are larger than on the
# chip, so is the arena ( heap.c ): the peak measured here is not the chip's.
HOST_ARCH ?=
HOST_EXE :=
HOST_LIBS := -lm -lpthread
HOST_DEFS := -DHEAP_BYTES=16384u
endif

HOST_CC = $(filter-out -m32,$(subst -O1,$(HOST_OPT),$(VIRTUAL_CC))) $(HOST_ARCH) $(HOST_DEFS) -DVDEV_STATS
ifdef VDEV_ASAN
# AddressSanitizer and UBSan over everything, the protocol on the C library's heap so that each block is watched.
HOST_CC += -fsanitize=address,undefined -fno-omit-frame-pointer -DVDEV_ASAN
HOST_PROTOCOL = $(filter-out src/heap.c,$(VIRTUAL_PROTOCOL))
HOST_ALLOC :=
else
HOST_PROTOCOL = $(VIRTUAL_PROTOCOL)
HOST_ALLOC := -include tools/virtual/alloc.h
endif
HOST_OWN = $(filter-out tools/virtual/net.c,$(VIRTUAL_OWN)) $(HARNESS)/net.c $(HARNESS)/stats.c

.PHONY: host
host:
	@mkdir -p $(HOST_OUT) && rm -f $(HOST_OUT)/*.o
	@set -e; for f in $(HOST_PROTOCOL); do \
		if [ $$f = src/heap.c ]; then forced="-include $(HARNESS)/arena.h"; else forced="$(HOST_ALLOC)"; fi; \
		$(HOST_CC) -w $$forced -c $$f -o $(HOST_OUT)/p_$$(echo $$f | tr / _ | sed 's/\.c$$/.o/'); \
	done
	@$(HOST_CC) -w -I $(HARNESS) -c $(HARNESS)/bench_device.c -o $(HOST_OUT)/device.o
	@set -e; for f in $(HOST_OWN); do \
		$(HOST_CC) -I $(HARNESS) -c $$f -o $(HOST_OUT)/o_$$(basename $$f .c).o; \
	done
	$(HOST_CC) $(HOST_OUT)/*.o $(HOST_LIBS) -o $(HOST_OUT)/f2c23t_virtual$(HOST_EXE)
