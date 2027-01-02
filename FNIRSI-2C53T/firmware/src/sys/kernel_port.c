/* See kernel_port.h. */
#include "kernel_port.h"

#define EXC_RETURN_PSP 0xFFFFFFFDu              /* thread mode, process stack, no FPU frame */

uint32_t *port_frame(uint32_t *top, void (*code)(void *), void *param, void (*gone)(void))
{
    /* What the switch pops: r4-r11 and EXC_RETURN, then the frame the core pops by itself. */
    uint32_t *sp = (uint32_t *)((uintptr_t)top & ~(uintptr_t)7);
    *--sp = 0x01000000u;                        /* xPSR: Thumb */
    *--sp = (uint32_t)(uintptr_t)code & ~1u;    /* pc */
    *--sp = (uint32_t)(uintptr_t)gone;          /* lr */
    for (int i = 0; i < 4; i++) *--sp = 0;      /* r12, r3, r2, r1 */
    *--sp = (uint32_t)(uintptr_t)param;         /* r0 */
    *--sp = EXC_RETURN_PSP;
    for (int i = 0; i < 8; i++) *--sp = 0;      /* r11 .. r4 */
    return sp;
}

__attribute__((naked)) void PendSV_Handler(void)
{
    __asm volatile (
        "   mrs     r0, psp                 \n"
        "   isb                             \n"
        "   tst     lr, #0x10               \n"     /* the task used the FPU: its upper registers too */
        "   it      eq                      \n"
        "   vstmdbeq r0!, {s16-s31}         \n"
        "   stmdb   r0!, {r4-r11, lr}       \n"
        "   ldr     r3, =pxCurrentTCB       \n"
        "   ldr     r2, [r3]                \n"
        "   str     r0, [r2]                \n"
        "   stmdb   sp!, {r3, lr}           \n"
        "   mov     r0, %0                  \n"
        "   msr     basepri, r0             \n"
        "   dsb                             \n"
        "   isb                             \n"
        "   bl      vTaskSwitchContext      \n"
        "   mov     r0, #0                  \n"
        "   msr     basepri, r0             \n"
        "   ldmia   sp!, {r3, lr}           \n"
        "   ldr     r1, [r3]                \n"
        "   ldr     r0, [r1]                \n"
        "   ldmia   r0!, {r4-r11, lr}       \n"
        "   tst     lr, #0x10               \n"
        "   it      eq                      \n"
        "   vldmiaeq r0!, {s16-s31}         \n"
        "   msr     psp, r0                 \n"
        "   isb                             \n"
        "   bx      lr                      \n"
        "   .ltorg                          \n"
        :: "i" (PORT_LOCKED));
}

__attribute__((naked)) void SVC_Handler(void)          /* the first task */
{
    __asm volatile (
        "   ldr     r3, =pxCurrentTCB       \n"
        "   ldr     r1, [r3]                \n"
        "   ldr     r0, [r1]                \n"
        "   ldmia   r0!, {r4-r11, lr}       \n"
        "   msr     psp, r0                 \n"
        "   isb                             \n"
        "   mov     r0, #0                  \n"
        "   msr     basepri, r0             \n"
        "   bx      lr                      \n"
        "   .ltorg                          \n");
}

__attribute__((naked, noreturn)) static void start_first_task(void)
{
    __asm volatile (
        "   ldr     r0, =0xE000ED08         \n"     /* VTOR: the initial main stack */
        "   ldr     r0, [r0]                \n"
        "   ldr     r0, [r0]                \n"
        "   msr     msp, r0                 \n"
        "   mov     r0, #0                  \n"
        "   msr     control, r0             \n"     /* no FPU context yet */
        "   msr     basepri, r0             \n"
        "   cpsie   i                       \n"
        "   cpsie   f                       \n"
        "   dsb                             \n"
        "   isb                             \n"
        "   svc     0                       \n"
        "   nop                             \n"
        "   .ltorg                          \n");
}

void SysTick_Handler(void) { kernel_tick(); }

void port_start(uint32_t tick_hz)
{
    SCB->SHP[7] = 0;                            /* SVC */
    SCB->SHP[10] = 0xF0;                        /* PendSV and SysTick: below every interrupt */
    SCB->SHP[11] = 0xF0;
    SysTick->CTRL = 0;
    SysTick->LOAD = system_core_clock / tick_hz - 1u;
    SysTick->VAL = 0;
    SysTick->CTRL = SysTick_CTRL_CLKSOURCE_Msk | SysTick_CTRL_TICKINT_Msk | SysTick_CTRL_ENABLE_Msk;
    start_first_task();
}

void port_spin_ms(uint32_t ms)
{
    for (volatile uint32_t i = 0; i < ms * (system_core_clock / 4000u); i++) { }
}
