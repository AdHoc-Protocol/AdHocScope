#pragma once
#include <stdint.h>

/* Firmware update by the running application.

   The image is collected in a staging area of the internal flash, checked, and then copied over the application
   by a routine that runs from RAM. The factory bootloader ( below the application ) is never erased or written:
   if power fails during the copy, the update drive of the bootloader still works.

   Application   0x08007000 .. 0x08037FFF   196 KB  ( UPDATE_MAX )
   Staging       0x08038000 .. 0x08067FFF   196 KB
   The part must have at least 512 KB of flash; update_begin() refuses otherwise. */
#define UPDATE_APP_ADDR    0x08007000u
#define UPDATE_STAGE_ADDR  0x08038000u
#define UPDATE_MAX         196608u

int  update_begin(void);                              /* 0, or -1: this part cannot update itself */
int  update_write(const uint8_t *p, uint32_t n);      /* the next bytes of the image; 0 or -1 */
int  update_finish(uint32_t crc32);                   /* 0 when the staged image is whole and bootable */
/* Only after update_finish() == 0: install, showing the progress in the bar below ( the caller draws what is around
   it ), and start the new application. Without a reset: a reset lets go of the power latch and the scope is off. */
void update_apply(void) __attribute__((noreturn));
#define UPDATE_BAR_X 20u
#define UPDATE_BAR_Y 168u
#define UPDATE_BAR_W 280u
#define UPDATE_BAR_H 16u

/* One page of the internal flash past the staging area: the keys of the network ( netkeys.h ). */
#define NETPAGE_ADDR 0x08068000u
const uint8_t *netpage_read(void);                    /* NULL: the part has no such page */
int  netpage_write(const uint8_t *data, uint32_t n);  /* n <= 2048; 0 or -1 */
