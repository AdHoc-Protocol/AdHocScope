/* STM32G431CBT6 behind the boot loader. Flash: the loader takes 4 KB, the last 2 KB page is kept for settings and
   calibration. Memory, 32 KB: the first 14 KB of SRAM1 are the capture buffer of the converters; its last 2 KB, SRAM2
   and the core-coupled memory keep everything else. The code that has to keep up with the converters runs from the
   core-coupled memory ( fetched at 0x10002000, which is 0x20007800 to the DMA ), and the last 16 bytes keep the word
   for the boot loader ( boot/boot.h ). Much of "everything else" is the protocol: 4 KB of it are the place a custom
   waveform of the generator is received into ( the 2048 points the description allows ). */
MEMORY
{
  FLASH (rx)    : ORIGIN = 0x08001000, LENGTH = 122K
  CAPTURE (rw)  : ORIGIN = 0x20000000, LENGTH = 14K
  RAM (rw)      : ORIGIN = 0x20003800, LENGTH = 16K
  CCMCODE (rwx) : ORIGIN = 0x10002000, LENGTH = 2K - 16
}

capture_memory = ORIGIN(CAPTURE);
capture_bytes = LENGTH(CAPTURE);
_estack = ORIGIN(RAM) + LENGTH(RAM);
_stack_reserve = 2K;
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
  .stack (NOLOAD) : { . = . + _stack_reserve; } > RAM
  /DISCARD/ : { *(.ARM.exidx*) }
}
