/* The oscilloscope as the viewer knows it: what it can ( Passport ), its settings, the orders and the data, all in the
   packs of the common protocol ( common/protocol/AdHocScope.cs, the link STM32G431Link ). */
#pragma once
#include "gen/STM32G431Link/Connection.h"

void scope_init(void);                                  /* once: the packs that never change and the handlers */
void scope_reset(void);                                 /* a viewer came or left: nothing is owed to it */
void scope_run(gen·STM32G431Link·Connection *conn);     /* each turn of the main loop while a viewer is there */
