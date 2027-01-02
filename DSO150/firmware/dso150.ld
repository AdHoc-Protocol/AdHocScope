/* STM32F103C8: 64 KB of flash, 20 KB of RAM. The last 2 KB of the flash keep the settings. */
MEMORY
{
  FLASH (rx)  : ORIGIN = 0x08000000, LENGTH = 62K
  CAL   (r)   : ORIGIN = 0x0800F800, LENGTH = 2K
  RAM   (rwx) : ORIGIN = 0x20000000, LENGTH = 20K
}

_estack = ORIGIN(RAM) + LENGTH(RAM);
_stack_reserve = 1792;
ENTRY(Reset_Handler)

SECTIONS
{
  .isr_vector : { KEEP(*(.isr_vector)) } > FLASH
  .text : { *(.text*) *(.rodata*) . = ALIGN(4); } > FLASH
  _sidata = LOADADDR(.data);
  .data : { _sdata = .; *(.ramfunc*) *(.data*) . = ALIGN(4); _edata = .; } > RAM AT > FLASH
  .bss  : { _sbss = .; *(.bss*) *(COMMON) . = ALIGN(4); _ebss = .; } > RAM
  .stack (NOLOAD) : { . = . + _stack_reserve; } > RAM
  /DISCARD/ : { *(.ARM.exidx*) }
}
