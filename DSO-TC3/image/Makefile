# The update file of the instrument: the extension, the packer, the image. Needs the stock firmware V0.3
# ( README.md here ), ARM GCC and clang.
#   make ARM=/path/to/arm-none-eabi/bin/        ( ARM= may be left out when the compiler is on the PATH )
ARM   ?=
CC    := clang
OUT   ?= out
STOCK ?= stock/DSO-TC3_V0.3.s19

image: extension $(OUT)/tc3pack.exe
	$(OUT)/tc3pack.exe $(STOCK) $(OUT)/extension/dso-tc3-adhoc.elf $(OUT)/DSO-TC3_adhoc.s19

extension:
	$(MAKE) -C ../firmware/make ARM=$(ARM) BUILD=$(abspath $(OUT))/extension

$(OUT)/tc3pack.exe: tc3pack.c | extension
	$(CC) -O2 -Wall -Wextra -D_CRT_SECURE_NO_WARNINGS -o $@ tc3pack.c

.PHONY: image extension
