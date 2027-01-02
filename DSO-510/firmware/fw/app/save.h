#pragma once
#include <stdint.h>
#include "msc.h"

/* Writing the user volume while the instrument runs: a USB host that has the drive mounted is told the medium
   is gone, then that it changed, so it reads the volume anew. */

/* Waits ( <= 5 s ) for the host to stop using the drive, takes the medium away, runs op, gives it back.
   poll ( may be NULL ) is called in every wait, e.g. for a long Power press. With no client on the serial port
   the device is also unplugged ( D+ off ) for >= 0.5 s: the surest way to make every host drop its cache.
   A client on the serial port is not cut off. Returns op's result, or -1000 if the host did not let go. */
#define DRIVE_BUSY (-1000)
/* The same in two halves, for a write that goes on between the passes of the main loop: 0 - the medium is taken
   from the host, or DRIVE_BUSY; drive_give() hands it back and does nothing when it was not taken. */
int  drive_take(msc_t *msc, void (*poll)(void));
void drive_give(msc_t *msc);
int drive_write(msc_t *msc, void (*poll)(void), int (*op)(void *ctx), void *ctx);

/* The drive is not shown to a computer until the user asks for it: it sees a drive with nothing in it, and opens no
   window. To be called in every pass of the main loop; a host that is writing is let finish before the drive goes. */
void drive_show(msc_t *msc, int on);
