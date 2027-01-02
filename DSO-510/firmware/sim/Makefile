# Screen emulator: builds the firmware's UI code for the PC and renders the README screenshots.
#   make -C sim            -> docs/screens/*.png (needs Node 23.6 or newer for the PNG step)
CC     ?= cc
INC     = -I../fw/core -I../fw/common -I../fw/app
CFLAGS  = -std=c99 -D_DEFAULT_SOURCE -Wall -Wextra -Werror -O1 $(INC)
CORE    = $(filter-out ../fw/core/msc.c ../fw/core/usb_std.c,$(wildcard ../fw/core/*.c))
SRCS    = screens.c lcd_sim.c ../fw/app/ui.c $(CORE)
OUT     = ../docs/screens

all: png

build/screens: $(SRCS) $(wildcard ../fw/core/*.h ../fw/app/*.h ../fw/common/*.h) | build
	$(CC) $(CFLAGS) $(SRCS) -lm -o $@

build:
	mkdir -p build

ppm: build/screens
	mkdir -p build/ppm
	./build/screens build/ppm

png: ppm
	node png.ts build/ppm $(OUT)

clean:
	rm -rf build

.PHONY: all ppm png clean
