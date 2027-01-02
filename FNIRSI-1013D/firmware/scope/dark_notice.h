#ifndef DARK_NOTICE_H
#define DARK_NOTICE_H

#include "types.h"

//The notice of a client that has the instrument, drawn over the whole of `screen` ( SCREEN_SIZE pixels, RGB565 )
void dark_notice_draw(uint16 *screen);

#endif /* DARK_NOTICE_H */
