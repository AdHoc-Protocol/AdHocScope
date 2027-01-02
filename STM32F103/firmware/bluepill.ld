/* STM32F103C8: 64 KB of flash, 20 KB of RAM. The first 4 KB of the flash are the boot loader ( boot/ ), the last 1 KB
   page keeps the calibration. */
MEMORY
{
  FLASH (rx)  : ORIGIN = 0x08001000, LENGTH = 59K
  CAL   (r)   : ORIGIN = 0x0800FC00, LENGTH = 1K
  RAM   (rwx) : ORIGIN = 0x20000000, LENGTH = 20K
}

_estack = ORIGIN(RAM) + LENGTH(RAM);
_cal_page = ORIGIN(CAL);
_stack_reserve = 1536;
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
