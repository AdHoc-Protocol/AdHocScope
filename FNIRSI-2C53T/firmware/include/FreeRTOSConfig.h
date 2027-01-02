/*
 * Configuration of the instrument's task kernel ( src/sys/kernel.c ). The file and the names are the ones the code of
 * the instrument already uses; only what the kernel reads is here.
 */
#ifndef FREERTOS_CONFIG_H
#define FREERTOS_CONFIG_H

#include <stdint.h>

#define configTICK_RATE_HZ              1000u
#define configMAX_PRIORITIES            5           /* 0 is the idle task's */
#define configMINIMAL_STACK_SIZE        128         /* words */
#define configMAX_TASK_NAME_LEN         16

/* One heap for the kernel, the firmware and the protocol runtime. 31 KB: 224 KB of RAM are nearly all taken by the
 * statics; over ten of the 31 stay free in use ( upstream measured 12 128 B free with the RTOS it ran then ). */
#define configTOTAL_HEAP_SIZE           31744u

#define configTIMER_TASK_PRIORITY       (configMAX_PRIORITIES - 1)
#define configTIMER_TASK_STACK_DEPTH    (configMINIMAL_STACK_SIZE * 2)

#define configUSE_MALLOC_FAILED_HOOK    1

/* Interrupts of this level and below ( numerically 5..15 ) may call the FromISR functions; those above it are never
 * masked by the kernel. */
#define configMAX_SYSCALL_INTERRUPT_PRIORITY (5 << 4)

/* drawstat (src/ui/drawstat.h, EXP-97): how long the task being timed spends switched out, so `ui drawstat` can
 * split a slow draw into its own cost and preemption. pxCurrentTCB is the task leaving / arriving. */
void drawstat_task_out(void *tcb);
void drawstat_task_in(void *tcb);
#define traceTASK_SWITCHED_OUT()        drawstat_task_out((void *)pxCurrentTCB)
#define traceTASK_SWITCHED_IN()         drawstat_task_in((void *)pxCurrentTCB)

extern void fault_assert(const char *file, int line);
#define configASSERT(x) if ((x) == 0) { taskDISABLE_INTERRUPTS(); fault_assert(__FILE__, __LINE__); }

#endif /* FREERTOS_CONFIG_H */
