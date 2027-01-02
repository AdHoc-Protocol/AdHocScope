/* The kernel's processor port on the PC ( tests/test_kernel.c ): tasks are fibers, masking is a flag, the switch
   happens when nothing masks it, time passes when a task says so. Force-included ahead of the Cortex header,
   whose guard it takes. */
#ifndef KERNEL_PORT_H
#define KERNEL_PORT_H
#include <stdint.h>

uint32_t port_lock(void);
void port_unlock(uint32_t was);
void port_switch(void);
void port_idle(void);
uint32_t *port_frame(uint32_t *top, void (*code)(void *), void *param, void (*gone)(void));
void port_start(uint32_t tick_hz);
void port_spin_ms(uint32_t ms);
void vTaskSwitchContext(void);
void kernel_tick(void);

#endif
