/* Vectors and the start of the C program. The firmware lies behind the boot loader ( boot/boot.c ), which has left the
   chip on the 16 MHz RC with nothing but the flash touched. A restart into the boot loader goes through a reset: a
   word at the end of the memory survives it. */
#include <stddef.h>
#include "chip.h"
#include "../boot/boot.h"

extern uint32_t _estack, _sidata, _sdata, _edata, _sbss, _ebss, _siram, _sramfunc, _eramfunc;
int main(void);

__attribute__((noreturn)) void restart(void) {
    barrier();
    SCB_AIRCR = 0x05FA0004u;
    for (;;) { }
}

__attribute__((noreturn)) void bootloader_restart(void) {
    BOOT_WORD = BOOT_STAY;
    restart();
}

void Reset_Handler(void) {
    /* Errata of the G4: the first write to a block of the memory after a reset may be lost; a read before it helps. */
    (void)REG32(0x20000000u); (void)REG32(0x20004000u); (void)REG32(0x10000000u);
    SCB_VTOR = APP_BASE;
    SCB_CPACR |= 0xFu << 20;                                /* the floating point unit */
    barrier();

    uint32_t *src = &_sidata, *dst = &_sdata;
    while (dst < &_edata) *dst++ = *src++;
    for (dst = &_sbss; dst < &_ebss; ) *dst++ = 0;
    for (src = &_siram, dst = &_sramfunc; dst < &_eramfunc; ) *dst++ = *src++;
    barrier();
    irq_on();
    main();
    restart();
}

/* A fault restarts the instrument: the viewer sees the port come back. */
void Default_Handler(void) { restart(); }

#define WEAK __attribute__((weak, alias("Default_Handler")))
void NMI_Handler(void) WEAK;
void HardFault_Handler(void) WEAK;
void SysTick_Handler(void) WEAK;
void EXTI0_IRQHandler(void) WEAK;
void EXTI1_IRQHandler(void) WEAK;
void EXTI2_IRQHandler(void) WEAK;
void EXTI3_IRQHandler(void) WEAK;
void EXTI4_IRQHandler(void) WEAK;
void DMA1_CH1_IRQHandler(void) WEAK;
void DMA1_CH2_IRQHandler(void) WEAK;
void DMA1_CH3_IRQHandler(void) WEAK;
void DMA1_CH4_IRQHandler(void) WEAK;
void DMA1_CH5_IRQHandler(void) WEAK;
void DMA1_CH6_IRQHandler(void) WEAK;
void ADC1_2_IRQHandler(void) WEAK;
void USB_LP_IRQHandler(void) WEAK;
void EXTI9_5_IRQHandler(void) WEAK;
void TIM2_IRQHandler(void) WEAK;
void TIM4_IRQHandler(void) WEAK;
void EXTI15_10_IRQHandler(void) WEAK;
void DMA2_CH1_IRQHandler(void) WEAK;
void DMA2_CH2_IRQHandler(void) WEAK;
void DMA2_CH3_IRQHandler(void) WEAK;
void DMA2_CH4_IRQHandler(void) WEAK;
void DMA2_CH5_IRQHandler(void) WEAK;
void DMA2_CH6_IRQHandler(void) WEAK;
void COMP1_2_3_IRQHandler(void) WEAK;
void COMP4_IRQHandler(void) WEAK;

__attribute__((section(".isr_vector"), used))
const void *const vectors[16 + 102] = {
    [0] = &_estack,
    [1] = Reset_Handler,
    [2] = NMI_Handler,
    [3] = HardFault_Handler,
    [4 ... 14] = Default_Handler,
    [15] = SysTick_Handler,
    [16 ... 16 + 5] = Default_Handler,
    [16 + 6] = EXTI0_IRQHandler,
    [16 + 7] = EXTI1_IRQHandler,
    [16 + 8] = EXTI2_IRQHandler,
    [16 + 9] = EXTI3_IRQHandler,
    [16 + 10] = EXTI4_IRQHandler,
    [16 + 11] = DMA1_CH1_IRQHandler,
    [16 + 12] = DMA1_CH2_IRQHandler,
    [16 + 13] = DMA1_CH3_IRQHandler,
    [16 + 14] = DMA1_CH4_IRQHandler,
    [16 + 15] = DMA1_CH5_IRQHandler,
    [16 + 16] = DMA1_CH6_IRQHandler,
    [16 + 17] = Default_Handler,
    [16 + 18] = ADC1_2_IRQHandler,
    [16 + 19] = Default_Handler,
    [16 + 20] = USB_LP_IRQHandler,
    [16 + 21 ... 16 + 22] = Default_Handler,
    [16 + 23] = EXTI9_5_IRQHandler,
    [16 + 24 ... 16 + 27] = Default_Handler,
    [16 + 28] = TIM2_IRQHandler,
    [16 + 29] = Default_Handler,
    [16 + 30] = TIM4_IRQHandler,
    [16 + 31 ... 16 + 39] = Default_Handler,
    [16 + 40] = EXTI15_10_IRQHandler,
    [16 + 41 ... 16 + 55] = Default_Handler,
    [16 + 56] = DMA2_CH1_IRQHandler,
    [16 + 57] = DMA2_CH2_IRQHandler,
    [16 + 58] = DMA2_CH3_IRQHandler,
    [16 + 59] = DMA2_CH4_IRQHandler,
    [16 + 60] = DMA2_CH5_IRQHandler,
    [16 + 61 ... 16 + 63] = Default_Handler,
    [16 + 64] = COMP1_2_3_IRQHandler,
    [16 + 65] = COMP4_IRQHandler,
    [16 + 66 ... 16 + 96] = Default_Handler,
    [16 + 97] = DMA2_CH6_IRQHandler,
    [16 + 98 ... 16 + 101] = Default_Handler,
};

/* The pieces of the C library GCC emits calls to ( -nostdlib ). Word-wise where the pointers allow it. */
typedef uint32_t __attribute__((may_alias)) word_t;

void *memset(void *d, int c, size_t n) {
    unsigned char *p = d;
    const uint32_t w = (unsigned char)c * 0x01010101u;
    while (n && ((uintptr_t)p & 3u)) { *p++ = (unsigned char)c; n--; }
    for (; n >= 4; n -= 4, p += 4) *(word_t *)p = w;
    while (n--) *p++ = (unsigned char)c;
    return d;
}

void *memcpy(void *d, const void *s, size_t n) {
    unsigned char *p = d;
    const unsigned char *q = s;
    if (n >= 8) {
        while ((uintptr_t)p & 3u) { *p++ = *q++; n--; }
        /* the core loads a word from any address of the memory and of the flash: only the writing is aligned */
        for (; n >= 4; n -= 4, p += 4, q += 4) {
            uint32_t w;
            __builtin_memcpy(&w, q, 4);
            *(word_t *)p = w;
        }
    }
    while (n--) *p++ = *q++;
    return d;
}

int memcmp(const void *a, const void *b, size_t n) {
    const unsigned char *p = a, *q = b;
    for (; n--; p++, q++) if (*p != *q) return *p - *q;
    return 0;
}

size_t strlen(const char *s) {
    const char *p = s;
    while (*p) p++;
    return (size_t)(p - s);
}
