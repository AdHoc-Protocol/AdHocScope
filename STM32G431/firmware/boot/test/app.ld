/* A firmware behind the boot loader: from 0x08001000. The last bytes of the RAM keep BOOT_WORD ( boot/boot.h ). */
MEMORY
{
  FLASH (rx)  : ORIGIN = 0x08001000, LENGTH = 124K
  RAM   (rwx) : ORIGIN = 0x20000000, LENGTH = 32K - 16
}

_estack = ORIGIN(RAM) + LENGTH(RAM);
ENTRY(Reset_Handler)

SECTIONS
{
  .isr_vector : { KEEP(*(.isr_vector)) } > FLASH
  .text : { *(.text*) *(.rodata*) . = ALIGN(4); } > FLASH
  /DISCARD/ : { *(.ARM.exidx*) }
}
