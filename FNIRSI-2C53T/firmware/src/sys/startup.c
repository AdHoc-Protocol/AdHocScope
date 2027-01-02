/* Vector table, reset and clocks. Stands in for the vendor's startup assembly, SystemInit and clock configuration. */
#include <stdint.h>
#include <stddef.h>
#include "at32f403a_407.h"

extern uint32_t _estack[], _sidata[], _sdata[], _edata[], _sbss[], _ebss[];
int main(void);
void Reset_Handler(void);

__attribute__((weak)) unsigned int system_core_clock = 8000000u;     /* the internal oscillator, until system_clock_config */

/* The boot loader leaves the chip as it likes: take the clocks back to their reset state and open the FPU.
   Weak: the emulator build has one of its own ( main.c ). */
__attribute__((weak)) void SystemInit(void)
{
    SCB_Type *scb = SCB;
    *(volatile uint32_t *)0xE000ED88u |= 0xFu << 20;    /* CPACR: CP10, CP11 */
    __DSB();
    __ISB();
    CRM->ctrl |= 1u;                                     /* HICK on */
    while (!(CRM->ctrl & 2u)) { }
    CRM->cfg &= ~3u;                                     /* run from it */
    while (CRM->cfg & 0xCu) { }
    CRM->ctrl &= 0xFEF2FFFFu;                            /* HEXT, clock check, PLL off */
    CRM->cfg = 0;
    CRM->misc1 = 0;
    CRM->clkint = 0x009F0000u;                           /* clock interrupts off and cleared */
    (void)scb;
}

/* 240 MHz = 8 MHz crystal / 2 * 60; both peripheral buses at 120 MHz. */
__attribute__((weak)) void system_clock_config(void)
{
    CRM->ctrl |= 1u << 16;                               /* HEXT */
    while (!(CRM->ctrl & (1u << 17))) { }
    uint32_t cfg = CRM->cfg;
    cfg |= 1u << 16;                                     /* PLL from HEXT */
    cfg |= 1u << 17;                                     /* ... divided by two */
    cfg = (cfg & ~(0xFu << 18)) | (0xBu << 18);          /* multiplier, low bits */
    cfg |= 3u << 29;                                     /* multiplier, high bits: x60 */
    cfg |= 1u << 31;                                     /* PLL output above 72 MHz */
    CRM->cfg = cfg;
    CRM->misc3 &= ~0x3000u;
    CRM->ctrl |= 1u << 24;                               /* PLL on */
    while (!(CRM->ctrl & (1u << 25))) { }
    CRM->cfg &= ~0xF0u;                                  /* AHB / 1 */
    CRM->cfg = (CRM->cfg & ~(7u << 11)) | (4u << 11);    /* APB2 / 2 */
    CRM->cfg = (CRM->cfg & ~(7u << 8)) | (4u << 8);      /* APB1 / 2 */
    CRM->misc3 |= 0x30u;                                 /* auto step while the clock jumps */
    CRM->cfg = (CRM->cfg & ~3u) | 2u;                    /* run from the PLL */
    while ((CRM->cfg & 0xCu) != 8u) { }
    CRM->misc3 &= ~0x30u;
    system_core_clock = 240000000u;
}

void Reset_Handler(void)
{
    SystemInit();
    uint32_t *src = _sidata, *dst = _sdata;
    while (dst < _edata) *dst++ = *src++;
    for (dst = _sbss; dst < _ebss; ) *dst++ = 0;
    main();
    for (;;) { }
}

void Default_Handler(void) { for (;;) { } }

#define WEAK __attribute__((weak, alias("Default_Handler")))
void NMI_Handler(void) WEAK;
void HardFault_Handler(void) WEAK;
void MemManage_Handler(void) WEAK;
void BusFault_Handler(void) WEAK;
void UsageFault_Handler(void) WEAK;
void SVC_Handler(void) WEAK;
void DebugMon_Handler(void) WEAK;
void PendSV_Handler(void) WEAK;
void SysTick_Handler(void) WEAK;
void EXINT0_IRQHandler(void) WEAK;
void EXINT3_IRQHandler(void) WEAK;
void USBFS_L_CAN1_RX0_IRQHandler(void) WEAK;
void TMR3_GLOBAL_IRQHandler(void) WEAK;
void USART2_IRQHandler(void) WEAK;
void SPI3_I2S3EXT_IRQHandler(void) WEAK;
void TMR7_GLOBAL_IRQHandler(void) WEAK;

typedef void (*vector_t)(void);
#define IRQ(n) [16 + (n)]

#pragma GCC diagnostic ignored "-Woverride-init"   /* every slot gets the default, then its own */
__attribute__((section(".isr_vector"), used))
const vector_t g_vectors[16 + 76] = {
    [0 ... 16 + 75] = Default_Handler,
    [0] = (vector_t)(uintptr_t)_estack,
    [1] = Reset_Handler,
    [2] = NMI_Handler,
    [3] = HardFault_Handler,
    [4] = MemManage_Handler,
    [5] = BusFault_Handler,
    [6] = UsageFault_Handler,
    [7] = NULL, [8] = NULL, [9] = NULL, [10] = NULL,
    [11] = SVC_Handler,
    [12] = DebugMon_Handler,
    [13] = NULL,
    [14] = PendSV_Handler,
    [15] = SysTick_Handler,
    IRQ(EXINT0_IRQn) = EXINT0_IRQHandler,
    IRQ(EXINT3_IRQn) = EXINT3_IRQHandler,
    IRQ(USBFS_L_CAN1_RX0_IRQn) = USBFS_L_CAN1_RX0_IRQHandler,
    IRQ(TMR3_GLOBAL_IRQn) = TMR3_GLOBAL_IRQHandler,
    IRQ(USART2_IRQn) = USART2_IRQHandler,
    IRQ(SPI3_I2S3EXT_IRQn) = SPI3_I2S3EXT_IRQHandler,
    IRQ(TMR7_GLOBAL_IRQn) = TMR7_GLOBAL_IRQHandler,
};
