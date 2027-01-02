#pragma once
#include "ff.h"

/* The one FATFS / FIL pair of the app (the volume carries the 4 KiB sector buffer, FF_FS_TINY). capsave and cfgfile use them
   one after the other, never at the same time. */
extern FATFS g_fs;
extern FIL g_fil;
