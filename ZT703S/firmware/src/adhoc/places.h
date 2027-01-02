// The generated allocator keeps a static place for each pack a connection receives, in plain .bss - DTCM, where the
// stack needs the room. The places of the settings and calibration packs ( 2.9 KB ) go to AXI SRAM instead: this
// header, included ahead of gen/__/_Allocator.c alone, declares them there first. Each place is initialised by its
// pack's init() before the first use, so nothing needs to zero them.
// GD32H737: its AXI SRAM has no room for them ( 1.9 KB short ), they stay in DTCM.
#include "gen/__/_Allocator.h"
#include "heap.h"

#ifndef OPENOSC_GD32H737
#define ZT_PLACE(P) static gen·__·##P arena·places·##P[1] ZT_RAM;
ZT_PLACE(ZT703S_SavedSettings)
ZT_PLACE(ZT703S_SavedTheme)
ZT_PLACE(ZT703S_SavedSettingsMore)
ZT_PLACE(ZT703S_SavedThemeMore)
ZT_PLACE(ZT703S_SavedZero)
ZT_PLACE(ZT703S_SavedQc)
ZT_PLACE(ZT703S_SavedPwm)
ZT_PLACE(ZT703S_SavedMatch)
ZT_PLACE(ZT703S_SavedGain)
ZT_PLACE(ZT703S_SavedInterleave)
#undef ZT_PLACE
#endif
