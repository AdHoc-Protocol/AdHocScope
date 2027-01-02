/* The oscilloscope and its generators as the protocol shows them: the settings, the replies, captures and the stream,
   all in the packs of the common protocol ( common/protocol/AdHocScope.cs, the link STM32G474Link ). Another instrument
   joins the device as this one does: its own handlers and its own turn in the loop. */
#pragma once
#include "gen/STM32G474Link/Connection.h"

void scope_init(void);                                  /* the engine, the generators, the handlers of the packs */
void scope_reset(void);                                 /* a viewer came or left: nothing runs or is subscribed */
void scope_run(gen·STM32G474Link·Connection *conn);     /* one pass of the main loop while a viewer is there */
