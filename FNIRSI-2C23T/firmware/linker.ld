ENTRY(Reset_Handler)

/* APP_BASE, APP_SIZE and STAGE_BASE come from the Makefile ( --defsym ). The image not fitting APP_SIZE fails the
   link by itself; these guards keep the layout out of the calibration and settings pages and the updater sound. */
RESERVED_BASE = 0x080FE800;   /* stock calibration, settings: 6 KiB to the end of the flash */
FLASH_BASE_A = 0x08000000;
FLASH_END = 0x08100000;
BANK2_BASE = 0x08080000;

MEMORY
{
  FLASH (rx)  : ORIGIN = APP_BASE, LENGTH = APP_SIZE
  RAM   (rwx) : ORIGIN = 0x20000000, LENGTH = 0x36078
}

ASSERT(APP_BASE >= FLASH_END || APP_BASE + APP_SIZE <= RESERVED_BASE, "layout: BLOCKED: application slot overlaps the reserved calibration/settings flash (0x080FE800..0x080FFFFF): back it up first, docs/memory-map.md")
ASSERT(STAGE_BASE >= FLASH_END || STAGE_BASE + APP_SIZE <= RESERVED_BASE, "layout: BLOCKED: staging slot overlaps the reserved calibration/settings flash (0x080FE800..0x080FFFFF): back it up first, docs/memory-map.md")
ASSERT(APP_BASE >= FLASH_BASE_A && APP_BASE + APP_SIZE <= FLASH_END, "layout: application slot is outside flash")
ASSERT(STAGE_BASE >= FLASH_BASE_A && STAGE_BASE + APP_SIZE <= FLASH_END, "layout: staging area is outside flash")
ASSERT(APP_BASE >= STAGE_BASE + APP_SIZE || STAGE_BASE >= APP_BASE + APP_SIZE, "layout: application overlaps the staging area")
/* the two flash banks are written through separate registers: an image staged across the boundary is cut silently */
ASSERT(STAGE_BASE >= BANK2_BASE || STAGE_BASE + APP_SIZE <= BANK2_BASE, "layout: staging area straddles the bank boundary 0x08080000")

SECTIONS
{
  .isr_vector ORIGIN(FLASH) :
  {
    KEEP(*(.isr_vector))
  } > FLASH

  .text :
  {
    *(.text.Reset_Handler)
    *(.text*)
    *(.rodata*)
  } > FLASH

  /DISCARD/ :
  {
    *(.ARM.exidx*)
    *(.ARM.extab*)
  }

  .data :
  {
    __data_load = LOADADDR(.data);
    __data_start = .;
    *(.ramfunc*)
    *(.data*)
    __data_end = .;
  } > RAM AT > FLASH

  .bss (NOLOAD) :
  {
    __bss_start = .;
    *(.bss*)
    *(COMMON)
    __bss_end = .;
  } > RAM

  .noinit (NOLOAD) :
  {
    . = ALIGN(4);
    *(.noinit*)
    . = ALIGN(4);
  } > RAM

  . = ALIGN(8);
  __stack_top = ORIGIN(RAM) + LENGTH(RAM);
}
