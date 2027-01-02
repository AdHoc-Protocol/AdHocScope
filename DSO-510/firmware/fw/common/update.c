#include "update.h"
#include "board.h"
#include "lcd.h"
#include "crc32.h"

#define FLASH_KEYR  REG32(0x40022004)
#define FLASH_STS   REG32(0x4002200C)
#define FLASH_CTRL  REG32(0x40022010)
#define FLASH_ADDR  REG32(0x40022014)
#define FLASH_SIZE  REG16(0x1FFFF7E0)      /* KB */

#define STS_BUSY    0x01u
#define STS_ERRORS  0x14u                  /* programming error, write protection error */
#define STS_DONE    0x20u
#define CTRL_PG     0x01u
#define CTRL_PER    0x02u
#define CTRL_STRT   0x40u
#define CTRL_LOCK   0x80u

#define PAGE        2048u                  /* sector of the AT32F403A */

#define CRM_APB2RST REG32(0x4002100C)
#define CRM_APB1RST REG32(0x40021010)
#define DMA_CLR(base)     REG32((base) + 0x04u)
#define DMA_CTRL(base, c) REG32((base) + 0x08u + 0x14u * (c))

static uint32_t len, crc;
static uint8_t  odd, has_odd, failed;

/* Used by update_apply() while the application flash is being rewritten: must stay in RAM. */
#define RAMFUNC __attribute__((section(".ramfunc"), noinline, long_call))

static RAMFUNC void wait(void) {
    while (FLASH_STS & STS_BUSY) WDT_CMD = 0xAAAA;
}

static RAMFUNC void erase_page(uint32_t a) {
    wait();
    FLASH_CTRL |= CTRL_PER;
    FLASH_ADDR = a;
    FLASH_CTRL |= CTRL_STRT;
    wait();
    FLASH_CTRL &= ~CTRL_PER;
}

static RAMFUNC void program(uint32_t a, uint16_t v) {
    wait();
    FLASH_CTRL |= CTRL_PG;
    *(volatile uint16_t *)a = v;
    wait();
    FLASH_CTRL &= ~CTRL_PG;
}

static void unlock(void) {
    if (FLASH_CTRL & CTRL_LOCK) { FLASH_KEYR = 0x45670123u; FLASH_KEYR = 0xCDEF89ABu; }
    FLASH_STS = STS_ERRORS | STS_DONE;
}

int update_begin(void) {
    len = 0; crc = 0; has_odd = 0; failed = 0;
    if (FLASH_SIZE < 512u) { failed = 1; return -1; }
    unlock();
    return 0;
}

/* The next half word of the image; a page is erased when the first half word reaches it. */
static void put(uint16_t v) {
    uint32_t at = UPDATE_STAGE_ADDR + len - 2u;
    if ((at & (PAGE - 1u)) == 0) erase_page(at);
    program(at, v);
    if (*(volatile uint16_t *)at != v) failed = 1;
}

int update_write(const uint8_t *p, uint32_t n) {
    if (failed || len + has_odd + n > UPDATE_MAX) { failed = 1; return -1; }
    crc = crc32_add(crc, p, n);
    while (n--) {
        uint8_t b = *p++;
        if (!has_odd) { odd = b; has_odd = 1; continue; }
        has_odd = 0;
        len += 2;
        put((uint16_t)(odd | (b << 8)));
    }
    return failed ? -1 : 0;
}

int update_finish(uint32_t crc32) {
    if (has_odd) { has_odd = 0; len += 2; put((uint16_t)(odd | 0xFF00u)); }
    if (failed || crc != crc32 || len < 256u || (FLASH_STS & STS_ERRORS)) return -1;
    /* the vector table of an application of this instrument: stack in SRAM, reset handler inside the image */
    const uint32_t *v = (const uint32_t *)UPDATE_STAGE_ADDR;
    if ((v[0] & 0xFFF00000u) != 0x20000000u) return -1;
    if (v[1] < UPDATE_APP_ADDR || v[1] >= UPDATE_APP_ADDR + len || !(v[1] & 1u)) return -1;
    return 0;
}

const uint8_t *netpage_read(void) { return FLASH_SIZE < 512u ? 0 : (const uint8_t *)NETPAGE_ADDR; }

int netpage_write(const uint8_t *data, uint32_t n) {
    if (FLASH_SIZE < 512u || n > PAGE) return -1;
    unlock();
    erase_page(NETPAGE_ADDR);
    for (uint32_t i = 0; i < n; i += 2) {
        uint16_t v = (uint16_t)(data[i] | (i + 1 < n ? data[i + 1] << 8 : 0xFF00));
        program(NETPAGE_ADDR + i, v);
    }
    for (uint32_t i = 0; i < n; i++)
        if (*(volatile uint8_t *)(NETPAGE_ADDR + i) != data[i]) return -1;
    return (FLASH_STS & STS_ERRORS) ? -1 : 0;
}

/* The filled part of the progress bar, w pixels of it. */
static RAMFUNC void bar(uint32_t w) {
    if (!w) return;
    uint32_t x1 = UPDATE_BAR_X + w - 1u, y1 = UPDATE_BAR_Y + UPDATE_BAR_H - 1u;
    LCD_CMD = 0x2A; LCD_DATA = UPDATE_BAR_X >> 8; LCD_DATA = UPDATE_BAR_X & 0xFFu; LCD_DATA = (uint16_t)(x1 >> 8); LCD_DATA = x1 & 0xFFu;
    LCD_CMD = 0x2B; LCD_DATA = UPDATE_BAR_Y >> 8; LCD_DATA = UPDATE_BAR_Y & 0xFFu; LCD_DATA = (uint16_t)(y1 >> 8); LCD_DATA = y1 & 0xFFu;
    LCD_CMD = 0x2C;
    for (uint32_t n = w * UPDATE_BAR_H; n; n--) LCD_DATA = C_GREEN;
}

/* Into the new application without a reset: a reset lets go of the power latch ( PD3 ) and switches the scope off.
   What the application expects of a reset is put in place by hand: what runs on its own is stopped and reset, the clock
   goes back to the internal oscillator. The pins are left as they are, the power latch and the backlight among them.
   Clocks, vectors, stack and RAM the application sets up itself, as after the bootloader. */
static RAMFUNC __attribute__((noreturn)) void hand_over(void) {
    SYST_CSR = 0;
    for (int i = 0; i < 8; i++) { NVIC_ICER(i) = 0xFFFFFFFFu; NVIC_ICPR(i) = 0xFFFFFFFFu; }
    for (uint32_t c = 0; c < 7u; c++) { DMA_CTRL(0x40020000u, c) = 0; DMA_CTRL(0x40020400u, c) = 0; }
    DMA_CLR(0x40020000u) = 0x0FFFFFFFu; DMA_CLR(0x40020400u) = 0x0FFFFFFFu;
    CRM_APB1RST = 0xFFFFFFFFu; CRM_APB1RST = 0;
    CRM_APB2RST = ~(0x7Du | 1u << 19); CRM_APB2RST = 0;    /* all but IOMUX, GPIOA..E and the backlight timer */
    CRM_CTRL |= 1u;
    while (!(CRM_CTRL & 2u)) { }
    CRM_MISC3 |= 0x30u;                                    /* auto step: the clock comes down from 240 MHz */
    CRM_CFG &= ~3u;
    while (CRM_CFG & 0xCu) { }
    CRM_MISC3 &= ~0x30u;
    FLASH_CTRL |= CTRL_LOCK;
    SCB_VTOR = UPDATE_APP_ADDR;
    const uint32_t *v = (const uint32_t *)UPDATE_APP_ADDR;
    __asm volatile ("movs r2, #0\n msr control, r2\n isb\n msr msp, %0\n bx %1" :: "r" (v[0]), "r" (v[1]) : "r2");
    __builtin_unreachable();
}

/* No calls into the flash from here on: it is being erased. */
static RAMFUNC __attribute__((noreturn)) void install(uint32_t bytes) {
    for (uint32_t o = 0; o < bytes; o += 2) {
        if ((o & (PAGE - 1u)) == 0) { erase_page(UPDATE_APP_ADDR + o); bar(o * UPDATE_BAR_W / bytes); }
        program(UPDATE_APP_ADDR + o, *(const volatile uint16_t *)(UPDATE_STAGE_ADDR + o));
    }
    bar(UPDATE_BAR_W);
    __asm volatile ("dsb");
    hand_over();
}

void update_apply(void) {
    __asm volatile ("cpsid i");
    unlock();
    install(len);
}
