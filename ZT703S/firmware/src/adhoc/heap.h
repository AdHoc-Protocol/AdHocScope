#pragma once
#include <stddef.h>

#define ZT_HEAP_BYTES (10 * 1024)

// Where AdHoc's large buffers live: AXI SRAM, NOLOAD - nothing zeroes them, the owner writes before it reads.
// The heap alone is in SRAM4 ( .adhoc_heap ): AXI SRAM has no room for it beside the plugin arena.
// GD32H737: the cached CPU workspace has no room, so they follow the record in the shared RAM, which is not cached.
#ifdef __arm__
#define ZT_RAM __attribute__((section(".adhoc")))
#else
#define ZT_RAM
#endif

void *zt_heap_alloc(size_t size); // 8-byte aligned, 0 - no room
void zt_heap_free(void *p);
size_t zt_heap_peak(void);        // the most ever taken, headers included
