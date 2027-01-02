/* The processor under the kernel: masking, the switch and the tick of the Cortex-M4F. The host test of the kernel
   ( tests/kernel_host ) has its own header of this name. */
#ifndef KERNEL_PORT_H
#define KERNEL_PORT_H
#include <stdint.h>
#include "at32f403a_407.h"

#define PORT_LOCKED (5u << (8u - __NVIC_PRIO_BITS))     /* BASEPRI: priorities 5..15 wait */

static inline uint32_t port_lock(void)
{
    uint32_t was;
    __asm volatile ("mrs %0, basepri\n msr basepri, %1\n dsb\n isb" : "=&r" (was) : "r" (PORT_LOCKED) : "memory");
    return was;
}
static inline void port_unlock(uint32_t was) { __asm volatile ("msr basepri, %0" :: "r" (was) : "memory"); }
/* A switch of tasks as soon as nothing masks it. */
static inline void port_switch(void) { SCB->ICSR = SCB_ICSR_PENDSVSET_Msk; __DSB(); __ISB(); }
static inline void port_idle(void) { __WFI(); }

/* The stack of a new task as the switch expects to find it; returns its stack pointer. */
uint32_t *port_frame(uint32_t *top, void (*code)(void *), void *param, void (*gone)(void));
void port_start(uint32_t tick_hz) __attribute__((noreturn));    /* the tick, then the current task */
void port_spin_ms(uint32_t ms);                                 /* before the scheduler */

/* The kernel's side, called by the port. */
void vTaskSwitchContext(void);                  /* masked: choose the current task anew */
void kernel_tick(void);

#endif
