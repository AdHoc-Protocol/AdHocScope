#pragma once
#include <stdint.h>
/* The SPI link to a W5500 Ethernet module: the SPI3 bus of the flash memory, a chip select of its own.
   A frame is the 3 bytes of address and control, then the data. The data of a long write goes out by DMA while the
   processor does other work; every other call, the flash driver's included, waits for it first. */
void w5_bus_init(void);
void w5_bus_write(const uint8_t hdr[3], const uint8_t *data, uint32_t n);
void w5_bus_read(const uint8_t hdr[3], uint8_t *data, uint32_t n);
/* data stays untouched until w5_bus_busy() is 0. */
void w5_bus_write_async(const uint8_t hdr[3], const uint8_t *data, uint32_t n);
int  w5_bus_busy(void);
/* The chip has 224 KB of SRAM switched on ( option byte EOPB0 = 0xFE ): the network keeps its buffers above 96 KB. */
int  w5_bus_extended_ram(void);
void w5_bus_uid(uint8_t uid[12]);             /* the unique number of the chip */

/* Data above the first 96 KB: only when w5_bus_extended_ram(), and not zeroed at start. */
#if defined(__arm__)
#define EXTRAM __attribute__((section(".extbss"), aligned(8)))
#else
#define EXTRAM
#endif
