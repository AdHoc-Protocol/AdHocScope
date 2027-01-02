/* What the boot loader at the start of the flash and the firmware behind it agree on. */
#pragma once
#include <stdint.h>

#define APP_BASE   0x08001000u                  /* the boot loader takes the 4 KB before it */
#define APP_END    0x0800FC00u                  /* the page of the calibration */

/* What the next start is to do: a word of the RAM keeps it through a reset. */
#define BOOT_WORD  (*(volatile uint32_t *)0x20004FFCu)
#define BOOT_STAY  0xB00710ADu                  /* stay in the boot loader, to take a new firmware */
#define BOOT_RUN   0x5241AB1Eu                  /* start the firmware, though the BOOT1 jumper says stay */
