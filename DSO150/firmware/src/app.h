/* The instrument above its hardware: the connection with a console, and the loop that moves captures and the stream
   to the screen and to the console. The same on the board and in the virtual instrument of the PC. */
#pragma once
#include <stdint.h>

void app_init(int panel_id, const uint32_t uid[3]);     /* after the display, the front end and the link */
void app_poll(void);                                    /* one pass of the main loop */

/* What the board ( or the PC ) gives to it. */
uint32_t millis(void);
void restart(void);
