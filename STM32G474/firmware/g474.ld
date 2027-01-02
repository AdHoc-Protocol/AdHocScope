/* STM32G474CEU6: 512 KB of flash, the last 2 KB page keeps the calibration. SRAM1 and SRAM2 ( 96 KB ) are the
   capture memory of the converters, all of it. The core-coupled memory ( 32 KB ) holds the code that has to keep up
   with them ( fetched over the instruction bus at 0x10000000 ) and everything else; its data is addressed at
   0x20018000 and up, where the DMA sees it too. */
MEMORY
{
  FLASH (rx)    : ORIGIN = 0x08000000, LENGTH = 510K
  CAPTURE (rw)  : ORIGIN = 0x20000000, LENGTH = 96K
  CCMCODE (rwx) : ORIGIN = 0x10000000, LENGTH = 2K
  RAM (rw)      : ORIGIN = 0x20018800, LENGTH = 30K
}

capture_memory = ORIGIN(CAPTURE);
_estack = ORIGIN(RAM) + LENGTH(RAM);
_stack_reserve = 4K;
ENTRY(Reset_Handler)

SECTIONS
{
  .isr_vector : { KEEP(*(.isr_vector)) } > FLASH
  .text : { *(.text*) *(.rodata*) . = ALIGN(4); } > FLASH

  _siram = LOADADDR(.ramfunc);
  .ramfunc : { _sramfunc = .; *(.ramfunc*) . = ALIGN(4); _eramfunc = .; } > CCMCODE AT > FLASH

  _sidata = LOADADDR(.data);
  .data : { _sdata = .; *(.data*) . = ALIGN(4); _edata = .; } > RAM AT > FLASH
  .bss (NOLOAD) : { _sbss = .; *(.bss*) *(COMMON) . = ALIGN(4); _ebss = .; } > RAM
  .noinit (NOLOAD) : { *(.noinit*) . = ALIGN(4); } > RAM
  .stack (NOLOAD) : { . = . + _stack_reserve; } > RAM
  /DISCARD/ : { *(.ARM.exidx*) }
}
