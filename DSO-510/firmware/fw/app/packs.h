#pragma once
#include <stdint.h>
#include "capmeta.h"
#include "control.h"
#include "gen/DSO510.h"

/* The instrument's state as the packs of DSO510 ( common/protocol/AdHocScope.cs ), for the link ( remote.c ) and for the files
   ( store.c ): what a pack says, and how a pack changes the state - the limits are here. An apply function takes
   the fields the pack carries, leaves the rest and returns the CHG_ bits of what changed. */

gen·__·DSO510_Horizontal pack_horizontal(const scope_state_t *s);
gen·__·DSO510_Vertical pack_vertical(const scope_state_t *s);
gen·__·DSO510_Trigger pack_trigger(const scope_state_t *s);        /* with running: a file takes that field out */
void pack_generator(const gen_cfg_t *g, gen·__·DSO510_Generator *p);    /* p: any memory, initialized here */
gen·__·DSO510_Panel pack_panel(const scope_state_t *s);
gen·__·DSO510_Logic pack_logic(const scope_state_t *s);
gen·__·DSO510_Info pack_info(int factory_cal, int auto_zeroed);
/* The finer part of n samples ( smooth.h ), 8-byte aligned, as the list of a pack; 0 - none. Not copied. */
void pack_fine(adhoc·collections·BitsList *list, const uint8_t *fine, int n);
/* rec[0..n) is not copied: the pack reads it while it is sent. */
void pack_frame(gen·__·DSO510_Frame *p, const uint8_t *rec, int n, const capmeta_t *m);

uint32_t apply_horizontal(scope_state_t *s, gen·__·DSO510_Horizontal p);
uint32_t apply_vertical(scope_state_t *s, gen·__·DSO510_Vertical p);
uint32_t apply_trigger(scope_state_t *s, gen·__·DSO510_Trigger p);
void apply_generator(gen_cfg_t *g, const gen·__·DSO510_Generator *p);
void apply_panel(scope_state_t *s, gen·__·DSO510_Panel p);
void apply_logic(scope_state_t *s, gen·__·DSO510_Logic p);
