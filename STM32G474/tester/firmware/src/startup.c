/* Vectors and the start of the C program. The start takes the chip as it finds it: the ROM bootloader may hand over
   with its own clocks, interrupts and memory map, so all of that is put back as after a reset.
   A request for the bootloader ( bootloader_restart ) goes through a reset: a word in the memory survives it. */
#include <stddef.h>
#include "chip.h"

extern uint32_t _estack, _sidata, _sdata, _edata, _sbss, _ebss, _siram, _sramfunc, _eramfunc;
int main(void);

__attribute__((section(".noinit"))) volatile uint32_t boot_request;

__attribute__((noreturn)) void restart(void) {
    barrier();
    SCB_AIRCR = 0x05FA0004u;
    for (;;) { }
}

__attribute__((noreturn)) void bootloader_restart(void) {
    boot_request = BOOTLOADER_WORD;
    restart();
}

static __attribute__((noreturn, naked)) void jump(uint32_t stack, uint32_t entry) {
    __asm volatile("msr msp, r0\n bx r1");
    (void)stack; (void)entry;
}

void Reset_Handler(void) {
    /* Errata 2.2.6: the first write to a block of the memory after a reset may be lost; a read before it helps. */
    (void)REG32(0x20000000u); (void)REG32(0x20008000u); (void)REG32(0x20010000u); (void)REG32(0x20014000u);
    (void)REG32(0x10000000u);
    if (boot_request == BOOTLOADER_WORD) {
        boot_request = 0;
        RCC_APB2ENR |= 1u;                                  /* SYSCFG: the system memory at address 0 */
        (void)RCC_APB2ENR;
        SYSCFG_MEMRMP = (SYSCFG_MEMRMP & ~7u) | 1u;
        const uint32_t *vectors = (const uint32_t *)BOOTLOADER_BASE;
        jump(vectors[0], vectors[1]);
    }
    irq_off();
    SYST_CSR = 0;
    for (int i = 0; i < 4; i++) { NVIC_ICER(i) = 0xFFFFFFFFu; NVIC_ICPR(i) = 0xFFFFFFFFu; }
    /* the system clock back to the RC, the peripherals reset */
    RCC_CR |= 1u << 8;                                      /* HSION */
    while (!(RCC_CR & (1u << 10))) { }
    RCC_CFGR = (RCC_CFGR & ~3u) | 1u;
    while ((RCC_CFGR & 0xCu) != 0x4u) { }
    RCC_CFGR = 1u;
    RCC_AHB1RSTR = 0x131Fu; RCC_AHB1RSTR = 0;
    RCC_AHB2RSTR = 0x050F607Fu; RCC_AHB2RSTR = 0;
    RCC_APB1RSTR1 = 0xD2FECD3Fu; RCC_APB1RSTR1 = 0;
    RCC_APB2RSTR = 0x0437F801u; RCC_APB2RSTR = 0;
    RCC_APB2ENR |= 1u;
    (void)RCC_APB2ENR;
    SYSCFG_MEMRMP &= ~7u;                                   /* the flash at address 0 again */
    SCB_VTOR = 0x08000000u;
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

/* A fault restarts the instrument: the console sees the port come back. */
void Default_Handler(void) { restart(); }

#define WEAK __attribute__((weak, alias("Default_Handler")))
void NMI_Handler(void) WEAK;
void HardFault_Handler(void) WEAK;
void SysTick_Handler(void) WEAK;
void USB_LP_IRQHandler(void) WEAK;

__attribute__((section(".isr_vector"), used))
const void *const vectors[16 + 102] = {
    [0] = &_estack,
    [1] = Reset_Handler,
    [2] = NMI_Handler,
    [3] = HardFault_Handler,
    [4 ... 14] = Default_Handler,
    [15] = SysTick_Handler,
    [16 ... 16 + 19] = Default_Handler,
    [16 + 20] = USB_LP_IRQHandler,
    [16 + 21 ... 16 + 101] = Default_Handler,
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
    if ((((uintptr_t)p ^ (uintptr_t)q) & 3u) == 0) {
        while (n && ((uintptr_t)p & 3u)) { *p++ = *q++; n--; }
        for (; n >= 4; n -= 4, p += 4, q += 4) *(word_t *)p = *(const word_t *)q;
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
