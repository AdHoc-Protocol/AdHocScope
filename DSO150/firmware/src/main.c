/* AdHocDSO150: the start of the board and the main loop. */
#include "chip.h"
#include "acq.h"
#include "front.h"
#include "lcd.h"
#include "keys.h"
#include "link.h"
#include "app.h"
#include "heap.h"

static volatile uint32_t ticks;
void SysTick_Handler(void) {
    ticks++;
    keys_scan();
}
uint32_t millis(void) { return ticks; }

#define HEAP_BYTES 4096
static uint8_t heap_mem[HEAP_BYTES] __attribute__((aligned(8)));

int main(void) {
    RCC_APB2ENR |= (1u << 0) | (1u << 2) | (1u << 3) | (1u << 4);   /* AFIO, GPIOA, GPIOB, GPIOC */
    AFIO_MAPR = 2u << 24;                               /* SWD stays, JTAG's pins PB3, PB4, PA15 are free */
    keys_init();
    SYST_RVR = CPU_HZ / 1000u - 1u;
    SYST_CVR = 0;
    SCB_SHPR3_SYSTICK = 0xF0;                           /* the key scan waits for every other interrupt */
    SYST_CSR = 7u;
    irq_on();
    heap_init(heap_mem, sizeof heap_mem);
    front_init();
    acq_init();
    const int panel_id = lcd_init();
    link_init();
    app_init(panel_id, CHIP_UID);
    for (;;) app_poll();
}
