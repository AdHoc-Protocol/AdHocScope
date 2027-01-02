/* The boot loader: the first 4 KB of the flash. The last bytes of the RAM keep BOOT_WORD ( boot.h ), so the stack
   starts below them. */
MEMORY
{
  FLASH (rx)  : ORIGIN = 0x08000000, LENGTH = 4K
  RAM   (rwx) : ORIGIN = 0x20000000, LENGTH = 32K - 16
}

_estack = ORIGIN(RAM) + LENGTH(RAM);
ENTRY(Reset_Handler)

SECTIONS
{
  .isr_vector : { KEEP(*(.isr_vector)) } > FLASH
  .text : { *(.text*) *(.rodata*) . = ALIGN(4); } > FLASH
  .data : { *(.data*) } > RAM AT > FLASH
  .bss (NOLOAD) : { _sbss = .; *(.bss*) *(COMMON) . = ALIGN(4); _ebss = .; } > RAM
  /DISCARD/ : { *(.ARM.exidx*) }
  ASSERT(SIZEOF(.data) == 0, "the start copies no initial values")
}
