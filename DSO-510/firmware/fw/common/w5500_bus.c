#include "w5500_bus.h"
#include "board.h"

/* Wiring: SCK PC10, MISO PC11, MOSI PC12 - the pins of the flash memory ( its pads 6, 2 and 5 ) - and the chip select
   of the module on W5500_CS. SPI3 runs at PCLK1 / 4 = 30 MHz for the module ( the W5500 guarantees 33 ) and at
   PCLK1 / 8 = 15 MHz for the flash, as spiflash.c sets it. */
#ifndef W5500_CS_PORT
#define W5500_CS_PORT GPIOA      /* PA9: USART1 TX of the factory firmware */
#define W5500_CS_PIN  9
#endif

#define SPI3_CTRL1 REG32(0x40003C00)
#define SPI3_CTRL2 REG32(0x40003C04)
#define SPI3_STS   REG32(0x40003C08)
#define SPI3_DT    REG32(0x40003C0C)
#define SPI_RDBF   0x01u
#define SPI_TDBE   0x02u
#define SPI_BSY    0x80u
#define SPI_SPE    (1u << 6)
#define SPI_BR     (7u << 3)

/* DMA1 channel 4, flexible request SPI3_TX */
#define DMA1_STS      REG32(0x40020000)
#define DMA1_CLR      REG32(0x40020004)
#define DMA1_C4CTRL   REG32(0x40020044)
#define DMA1_C4DTCNT  REG32(0x40020048)
#define DMA1_C4PADDR  REG32(0x4002004C)
#define DMA1_C4MADDR  REG32(0x40020050)
#define DMA1_SRC_SEL0 REG32(0x400200A0)
#define DMA1_SRC_SEL1 REG32(0x400200A4)
#define CRM_AHBEN_REG REG32(0x40021014)
#define DMA_REQ_SPI3_TX 0x0Eu

static uint8_t async_running;

static void cs(int level) {
    if (level) GPIO_SCR(W5500_CS_PORT) = 1u << W5500_CS_PIN;
    else       GPIO_CLR(W5500_CS_PORT) = 1u << W5500_CS_PIN;
}

static void rate(uint32_t br) {
    SPI3_CTRL1 &= ~SPI_SPE;
    SPI3_CTRL1 = (SPI3_CTRL1 & ~SPI_BR) | (br << 3);
    SPI3_CTRL1 |= SPI_SPE;
}

static void drain(void) {
    uint32_t n = 100000;
    while (!(SPI3_STS & SPI_TDBE)) if (!--n) break;
    n = 100000;
    while (SPI3_STS & SPI_BSY) if (!--n) break;
    (void)SPI3_DT;                              /* what came while only sending: clears RDBF and the overrun */
    (void)SPI3_STS;
}

static void finish(void) {
    DMA1_C4CTRL = 0;
    SPI3_CTRL2 &= ~2u;                          /* TDMAEN off */
    drain();
    cs(1);
    async_running = 0;
}

int w5_bus_busy(void) {
    if (!async_running) return 0;
    if (!(DMA1_STS & (1u << 13)) && DMA1_C4DTCNT) return 1;      /* transfer complete of channel 4 */
    finish();
    return 0;
}

static void claim(void) {
    while (w5_bus_busy()) { }
    rate(1);                                    /* / 4 */
}

/* The flash driver asks before it selects its chip ( spiflash.c ). */
void spi3_claim_for_flash(void) {
    while (w5_bus_busy()) { }
    rate(2);                                    /* / 8 */
}

static uint8_t xfer(uint8_t b) {
    uint32_t n = 100000;
    while (!(SPI3_STS & SPI_TDBE)) if (!--n) return 0;
    SPI3_DT = b;
    n = 100000;
    while (!(SPI3_STS & SPI_RDBF)) if (!--n) return 0;
    return (uint8_t)SPI3_DT;
}

static void header(const uint8_t hdr[3]) {
    cs(0);
    xfer(hdr[0]); xfer(hdr[1]); xfer(hdr[2]);
}

void w5_bus_write(const uint8_t hdr[3], const uint8_t *data, uint32_t n) {
    claim();
    header(hdr);
    for (uint32_t i = 0; i < n; i++) xfer(data[i]);
    cs(1);
}

void w5_bus_read(const uint8_t hdr[3], uint8_t *data, uint32_t n) {
    claim();
    header(hdr);
    for (uint32_t i = 0; i < n; i++) data[i] = xfer(0);
    cs(1);
}

void w5_bus_write_async(const uint8_t hdr[3], const uint8_t *data, uint32_t n) {
    claim();
    header(hdr);
    if (n == 0) { cs(1); return; }
    DMA1_C4CTRL = 0;
    DMA1_CLR = 0xFu << 12;
    DMA1_C4PADDR = 0x40003C0Cu;                 /* SPI3 DT */
    DMA1_C4MADDR = (uint32_t)data;
    DMA1_C4DTCNT = n;
    async_running = 1;
    DMA1_C4CTRL = (1u << 7) | (1u << 4) | 1u;   /* memory increment, memory to peripheral, low priority, enable */
    SPI3_CTRL2 |= 2u;                           /* TDMAEN */
}

void w5_bus_uid(uint8_t uid[12]) {
    for (int i = 0; i < 12; i++) uid[i] = *(volatile uint8_t *)(0x1FFFF7E8u + (uint32_t)i);
}

/* The memory itself is asked: a word is read, written and read back with bus faults held back, so a chip in the
   96 KB mode answers "no" instead of stopping. */
#define SCB_CCR  REG32(0xE000ED14)
#define SCB_CFSR REG32(0xE000ED28)
#define BFSR     0xFF00u

static int word_is_there(volatile uint32_t *p) {
    uint32_t was = *p;                                  /* a load from nowhere: a precise fault, flagged in BFSR */
    __asm__ volatile("dsb");
    if (SCB_CFSR & BFSR) return 0;
    *p = was ^ 0x5AA5C33Cu;
    __asm__ volatile("dsb");
    int ok = *p == (was ^ 0x5AA5C33Cu);
    *p = was;
    __asm__ volatile("dsb");
    return ok && !(SCB_CFSR & BFSR);
}

int w5_bus_extended_ram(void) {
    static int8_t known;                                /* 0 - not asked yet, 1 - yes, -1 - no */
    if (known) return known > 0;
    uint32_t ccr = SCB_CCR;
    __asm__ volatile("cpsid f");
    SCB_CCR = ccr | (1u << 8);                          /* BFHFNMIGN */
    __asm__ volatile("dsb\n isb");
    SCB_CFSR = BFSR;
    int there = word_is_there((volatile uint32_t *)0x20018000u) && word_is_there((volatile uint32_t *)0x20037FFCu);
    SCB_CFSR = BFSR;
    SCB_CCR = ccr;
    __asm__ volatile("dsb\n isb");
    __asm__ volatile("cpsie f");
    known = there ? 1 : -1;
    return there;
}

/* After spiflash_init(): SPI3 and its pins are set up. */
void w5_bus_init(void) {
    CRM_AHBEN_REG |= 1u;                        /* DMA1 */
    DMA1_SRC_SEL1 |= 1u << 24;                  /* flexible request mapping */
    DMA1_SRC_SEL0 = (DMA1_SRC_SEL0 & 0x00FFFFFFu) | (DMA_REQ_SPI3_TX << 24);   /* channel 4 */
    cs(1);
    gpio_mode(W5500_CS_PORT, W5500_CS_PIN, CFG_OUT_PP);
}
