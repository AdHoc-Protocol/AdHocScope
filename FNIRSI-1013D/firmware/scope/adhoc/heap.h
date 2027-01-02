#ifndef ADHOC_HEAP_H
#define ADHOC_HEAP_H

#include <stdint.h>

//Arena of the AdHoc runtime: the connection, its receiver, transmitter and send queue
#define HEAP_BYTES  (16u * 1024u)      //the virtual instrument, which runs on this heap, peaked under 5 KB

uint32_t heap_peak(void);     //the most bytes of the arena in use since boot ( diagnostics, tests )

#endif
