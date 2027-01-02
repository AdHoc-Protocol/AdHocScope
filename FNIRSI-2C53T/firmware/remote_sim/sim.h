/* The virtual instrument: between sim_hw.c and main.c. */
#ifndef SIM_H
#define SIM_H

#include <stdint.h>

uint32_t sim_millis(void);
void sim_init(void);       /* the flash and what the environment asks for */
void sim_acquire(void);     /* a new capture, when one is due */
extern uint32_t sim_capture_ms;   /* the least time between two captures */

#endif
