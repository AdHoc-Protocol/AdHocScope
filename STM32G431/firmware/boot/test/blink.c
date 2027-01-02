/* The smallest firmware behind the boot loader, to try it: D2 ( PC13 ) flashes twice and waits, K1 ( PA0 ) goes back
   to the boot loader. */
#include <stdint.h>
#include "../boot/boot.h"

#define REG32(a) (*(volatile uint32_t *)(a))
#define RCC_AHB2ENR  REG32(0x4002104Cu)
#define GPIOA_MODER  REG32(0x48000000u)
#define GPIOA_PUPDR  REG32(0x4800000Cu)
#define GPIOA_IDR    REG32(0x48000010u)
#define GPIOC_MODER  REG32(0x48000800u)
#define GPIOC_BSRR   REG32(0x48000818u)
#define SCB_AIRCR    REG32(0xE000ED0Cu)
#define SYST_CSR     REG32(0xE000E010u)
#define SYST_RVR     REG32(0xE000E014u)
#define SYST_CVR     REG32(0xE000E018u)

extern uint32_t _estack;

void Reset_Handler(void) {
    RCC_AHB2ENR |= 1u << 0 | 1u << 2;
    (void)RCC_AHB2ENR;
    GPIOA_PUPDR |= 1u << 0;
    GPIOA_MODER &= ~3u;
    GPIOC_BSRR = 1u << 13;                               /* dark */
    GPIOC_MODER = (GPIOC_MODER & ~(3u << 26)) | 1u << 26;
    SYST_RVR = 1600000u - 1u;                            /* a tenth of a second on the 16 MHz RC */
    SYST_CVR = 0;
    SYST_CSR = 5u;
    for (uint32_t tick = 0; ; ) {
        if (!(SYST_CSR & (1u << 16))) continue;
        GPIOC_BSRR = tick == 0 || tick == 2 ? 1u << (13 + 16) : 1u << 13;
        tick = (tick + 1) % 10;
        if (!(GPIOA_IDR & 1u)) {
            BOOT_WORD = BOOT_STAY;
            __asm volatile("dsb");
            SCB_AIRCR = 0x05FA0004u;
        }
    }
}

static void fault(void) { for (;;) { } }

__attribute__((section(".isr_vector"), used))
static const void *const vectors[4] = {&_estack, Reset_Handler, fault, fault};
