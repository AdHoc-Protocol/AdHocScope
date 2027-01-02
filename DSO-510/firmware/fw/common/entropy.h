#pragma once
#include <stdint.h>
/* The chip has no hardware random generator: the keys of the network come from a pool fed by what differs from
   unit to unit and moment to moment - the unique number, a seed kept in flash, the noise of the battery
   converter, the clock at keys and packets ( platform/entropy.c; the virtual instrument uses the OS ). */
void entropy_add(const void *data, uint32_t n);
