/* App region after FNIRSI's 28 KiB IAP bootloader. RAM kept to the 96 KiB every AT32F403A config has. */
MEMORY
{
  FLASH (rx)  : ORIGIN = 0x08007000, LENGTH = 256K
  RAM   (rwx) : ORIGIN = 0x20000000, LENGTH = 96K
  /* The rest of the 224 KB a chip set up so ( option byte EOPB0 = 0xFE ) has: only the network uses it, and only
     after it has seen that it is there ( w5_bus_extended_ram ). */
  EXTRAM (rw) : ORIGIN = 0x20018000, LENGTH = 128K
}

_estack = ORIGIN(RAM) + LENGTH(RAM);
ENTRY(Reset_Handler)

SECTIONS
{
  .isr_vector : { KEEP(*(.isr_vector)) } > FLASH
  .text : { *(.text*) *(.rodata*) . = ALIGN(4); } > FLASH
  _sidata = LOADADDR(.data);
  .data : { _sdata = .; *(.ramfunc*) *(.data*) . = ALIGN(4); _edata = .; } > RAM AT > FLASH
  .bss  : { _sbss = .; *(.bss*) *(COMMON) . = ALIGN(4); _ebss = .; } > RAM
  .extbss (NOLOAD) : { *(.extbss*) } > EXTRAM
  /DISCARD/ : { *(.ARM.exidx*) }
}
