/* Vectors, start of the C program, the clocks: 72 MHz from the 8 MHz crystal, USB 48 MHz, ADC 12 MHz. */
#include <stddef.h>
#include "chip.h"

extern uint32_t _estack, _sidata, _sdata, _edata, _sbss, _ebss;
int main(void);

/* The core at 8 MHz * mul: 9 - 72 MHz, the only one the USB works with. The system clock stays on the crystal while
   the PLL is rebuilt; the two wait states of the flash do for 128 MHz as well. */
void clock_pll(uint32_t mul) {
    RCC_CFGR = (RCC_CFGR & ~3u) | 1u;
    while ((RCC_CFGR & 0xCu) != 0x4u) { }
    RCC_CR &= ~(1u << 24);
    while (RCC_CR & (1u << 25)) { }
    RCC_CFGR = (RCC_CFGR & ~(0xFu << 18)) | (mul - 2u) << 18;
    RCC_CR |= 1u << 24;
    while (!(RCC_CR & (1u << 25))) { }
    RCC_CFGR = (RCC_CFGR & ~3u) | 2u;
    while ((RCC_CFGR & 0xCu) != 0x8u) { }
}

static void clocks(void) {
    RCC_CR |= 1u << 16;                                  /* HSE on */
    while (!(RCC_CR & (1u << 17))) { }
    FLASH_ACR = 0x12u;                                   /* 2 wait states, prefetch */
    RCC_CFGR = (4u << 8)                                 /* APB1 / 2 */
             | (2u << 14)                                /* ADC = APB2 / 6 = 12 MHz */
             | (1u << 16) | (7u << 18);                  /* PLL = HSE * 9; USB = PLL / 1.5 */
    RCC_CR |= 1u << 24;
    while (!(RCC_CR & (1u << 25))) { }
    RCC_CFGR |= 2u;                                      /* the PLL is the system clock */
    while ((RCC_CFGR & 0xCu) != 0x8u) { }
}

void Reset_Handler(void) {
    uint32_t *src = &_sidata, *dst = &_sdata;
    while (dst < &_edata) *dst++ = *src++;
    for (dst = &_sbss; dst < &_ebss; ) *dst++ = 0;
    clocks();
    main();
    for (;;) { }
}

/* A fault restarts the instrument: the console sees the device come back, a probed board is not touched. */
void Default_Handler(void) {
    __asm volatile("dsb");
    SCB_AIRCR = 0x05FA0004u;
    for (;;) { }
}

#define WEAK __attribute__((weak, alias("Default_Handler")))
void NMI_Handler(void) WEAK;
void HardFault_Handler(void) WEAK;
void SysTick_Handler(void) WEAK;
void DMA1_Channel1_IRQHandler(void) WEAK;
void ADC1_2_IRQHandler(void) WEAK;
void EXTI9_5_IRQHandler(void) WEAK;
void TIM2_IRQHandler(void) WEAK;
void TIM3_IRQHandler(void) WEAK;
void EXTI15_10_IRQHandler(void) WEAK;
void USB_LP_IRQHandler(void) WEAK;

__attribute__((section(".isr_vector"), used))
const void *const vectors[16 + 43] = {
    [0] = &_estack,
    [1] = Reset_Handler,
    [2] = NMI_Handler,
    [3] = HardFault_Handler,
    [4 ... 14] = Default_Handler,
    [15] = SysTick_Handler,
    [16 ... 16 + 10] = Default_Handler,
    [16 + 11] = DMA1_Channel1_IRQHandler,
    [16 + 12 ... 16 + 17] = Default_Handler,
    [16 + 18] = ADC1_2_IRQHandler,
    [16 + 19] = Default_Handler,
    [16 + 20] = USB_LP_IRQHandler,
    [16 + 21 ... 16 + 22] = Default_Handler,
    [16 + 23] = EXTI9_5_IRQHandler,
    [16 + 24 ... 16 + 27] = Default_Handler,
    [16 + 28] = TIM2_IRQHandler,
    [16 + 29] = TIM3_IRQHandler,
    [16 + 30 ... 16 + 39] = Default_Handler,
    [16 + 40] = EXTI15_10_IRQHandler,
    [16 + 41 ... 16 + 42] = Default_Handler,
};

/* The pieces of the C library GCC emits calls to ( -nostdlib ). Word-wise: the destination is aligned first, the
   source is read at any address - the Cortex-M3 does that by itself, and the serializer copies samples this way. */
typedef uint32_t __attribute__((may_alias)) word_t;
typedef uint32_t __attribute__((may_alias, aligned(1))) uword_t;

void *memset(void *d, int c, size_t n) {
    unsigned char *p = d;
    uint32_t w = (unsigned char)c * 0x01010101u;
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
        for (; n >= 4; n -= 4, p += 4, q += 4) *(word_t *)p = *(const uword_t *)q;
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
