/* STM32G474CEU6: 512 KB of flash, the page before the last keeps the calibration. SRAM1, SRAM2 and the core-coupled
   memory follow each other at 0x20000000: 128 KB, all reached by the DMA. */
MEMORY
{
  FLASH (rx)  : ORIGIN = 0x08000000, LENGTH = 508K
  RAM (rw)    : ORIGIN = 0x20000000, LENGTH = 128K
}

_estack = ORIGIN(RAM) + LENGTH(RAM);
_stack_reserve = 4K;
ENTRY(Reset_Handler)

SECTIONS
{
  .isr_vector : { KEEP(*(.isr_vector)) } > FLASH
  .text : { *(.text*) *(.rodata*) . = ALIGN(4); } > FLASH

  _siram = LOADADDR(.ramfunc);
  .ramfunc : { _sramfunc = .; *(.ramfunc*) . = ALIGN(4); _eramfunc = .; } > RAM AT > FLASH

  _sidata = LOADADDR(.data);
  .data : { _sdata = .; *(.data*) . = ALIGN(4); _edata = .; } > RAM AT > FLASH
  .bss (NOLOAD) : { _sbss = .; *(.bss*) *(COMMON) . = ALIGN(4); _ebss = .; } > RAM
  .noinit (NOLOAD) : { *(.noinit*) . = ALIGN(4); } > RAM
  .stack (NOLOAD) : { . = . + _stack_reserve; } > RAM
  /DISCARD/ : { *(.ARM.exidx*) }
}
