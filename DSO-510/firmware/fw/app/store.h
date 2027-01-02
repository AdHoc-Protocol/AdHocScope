#pragma once
#include <stdint.h>
#include "cal.h"
#include "capmeta.h"
#include "capsave.h"
#include "control.h"

/* The files of the instrument's drive, in AdHoc packs ( DSO510 of common/protocol/AdHocScope.cs ). */

/* The settings file of s and cal ( connection DSO510SettingsFile: framed packs, a CRC each ). zeroed != 0: cal's
   tables are the result of auto-zero and go into the file. Returns the bytes written to out. */
#define SETTINGS_ROOM 640u
uint32_t store_settings_pack(uint8_t out[SETTINGS_ROOM], const scope_state_t *s, const cal_t *cal, int zeroed);
/* Reads a settings file into s ( persistent settings ) and, if it carries an auto-zero result, cal and
   *zeroed = 1. Returns the number of packs taken: 0 - not a settings file, nothing changed. */
int store_settings_unpack(const uint8_t *in, uint32_t len, scope_state_t *s, cal_t *cal, int *zeroed);

/* Writes CAPTURE/CAPnnnn.ADH: the Info and Frame packs of the capture, as the link carries them, and between them
   the Logic pack when s takes a logic line.
   room: CAPSAVE_ROOM bytes the file is put together in. */
cap_res_t store_capture(const uint8_t *rec, int n, const capmeta_t *m, int factory_cal, int auto_zeroed, uint8_t *room,
                        int *num_out, const scope_state_t *s);
