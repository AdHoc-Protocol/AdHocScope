/* The tester of the description: what the console asks, carried out step by step in the main loop, and the replies. */
#pragma once
#include "gen/Usb/Connection.h"
#include "gen/Usb/Actor0.h"

void tester_init(void);                 /* the handlers of the packs */
void tester_reset(void);                /* the console has gone */
void tester_run(gen·Usb·Connection *conn);
