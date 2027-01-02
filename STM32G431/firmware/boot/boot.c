/* The boot loader of the STM32G431 board: a new firmware over USB, with no programmer. It is a USB DFU device that
   speaks DfuSe, as the loader in the ROM of the chip does, so dfu-util and tools/dfu.c can drive it. Windows takes its
   WinUSB driver by itself. 1209:0005.

   It starts the firmware at once, unless: the firmware asked for it ( BOOT_WORD ), the K1 button ( PA0 ) is held at
   the reset, or no whole firmware is there. The host writes the vectors of a firmware last, so an interrupted update
   leaves none and the board comes back here. It never erases or writes itself.
   The LED D2 on PC13 blinks while the board is here.

   The core runs on the 16 MHz RC it starts with, the USB on HSI48 trimmed by the frames of the bus: no crystal.
   No interrupts: one loop looks after the USB. */
#include <stdint.h>
#include "boot.h"

extern uint32_t _estack, _sbss, _ebss;

#define REG32(a) (*(volatile uint32_t *)(a))
#define REG16(a) (*(volatile uint16_t *)(a))

#define RCC_AHB2ENR  REG32(0x4002104Cu)
#define RCC_APB1ENR1 REG32(0x40021058u)
#define RCC_CCIPR    REG32(0x40021088u)
#define RCC_CRRCR    REG32(0x40021098u)
#define CRS_CR       REG32(0x40002000u)
#define FLASH_ACR    REG32(0x40022000u)
#define FLASH_KEYR   REG32(0x40022008u)
#define FLASH_SR     REG32(0x40022010u)
#define FLASH_CR     REG32(0x40022014u)
#define SCB_VTOR     REG32(0xE000ED08u)
#define SCB_AIRCR    REG32(0xE000ED0Cu)
#define SYST_CSR     REG32(0xE000E010u)
#define SYST_RVR     REG32(0xE000E014u)
#define SYST_CVR     REG32(0xE000E018u)
#define CHIP_UID     ((const uint32_t *)0x1FFF7590u)

#define GPIOA_MODER  REG32(0x48000000u)
#define GPIOA_PUPDR  REG32(0x4800000Cu)
#define GPIOA_IDR    REG32(0x48000010u)
#define GPIOC_MODER  REG32(0x48000800u)
#define GPIOC_ODR    REG32(0x48000814u)
#define GPIOC_BSRR   REG32(0x48000818u)
#define LED          13                     /* PC13 */

#define USB_EPR0   REG32(0x40005C00u)
#define USB_CNTR   REG32(0x40005C40u)
#define USB_ISTR   REG32(0x40005C44u)
#define USB_DADDR  REG32(0x40005C4Cu)
#define USB_BTABLE REG32(0x40005C50u)
#define USB_BCDR   REG32(0x40005C58u)
#define PMA(off)   REG16(0x40006000u + (off))             /* 16-bit words, byte offsets */

#define ISTR_CTR   0x8000u
#define ISTR_RESET 0x0400u
#define EP_CTR_RX  0x8000u
#define EP_SETUP   0x0800u
#define EP_CTR_TX  0x0080u
#define EP_MASK    0x8F8Fu                  /* the bits that are written as they are */
#define EP_KEEP    (EP_CTR_RX | EP_CTR_TX)  /* writing 1 to these changes nothing */
#define EP_CONTROL 0x0200u
#define STALL 1u
#define NAK   2u
#define VALID 3u

#define EP0_TX  0x40u                       /* in the packet memory, after the table */
#define EP0_RX  0x80u
#define RX64    0x8400u

#define MS_CODE 0x20u                       /* the request by which Windows asks for its own descriptor */
#define BLOCK   2048u                       /* wTransferSize: one page */
#define PAGE    2048u
#define FLASH_AT 0x08000000u

#define SR_BSY    (1u << 16)
#define SR_ERRORS 0xC3FAu
#define CR_PG     (1u << 0)
#define CR_PER    (1u << 1)
#define CR_STRT   (1u << 16)
#define CR_LOCK   (1u << 31)

/* DFU */
enum { DNLOAD = 1, UPLOAD = 2, GETSTATUS = 3, CLRSTATUS = 4, ABORT = 6 };
enum { IDLE = 2, BUSY = 4, DNLOAD_IDLE = 5, MANIFEST = 7, FAILED = 10 };
enum { OK = 0, ERR_WRITE = 3, ERR_ADDRESS = 8 };

/* ---------------------------------------------------------------- descriptors */

static const uint8_t device_desc[18] = {18, 1, 0x01, 0x02, 0, 0, 0, 64, 0x09, 0x12, 0x05, 0x00, 0x00, 0x01, 1, 2, 3, 1};
static const uint8_t config_desc[27] = {
    9, 2, 27, 0, 1, 1, 0, 0x80, 50,
    9, 4, 0, 0, 0, 0xFE, 1, 2, 4,                       /* DFU mode */
    9, 0x21, 0x0B, 0xFF, 0x00, BLOCK & 0xFF, BLOCK >> 8, 0x1A, 0x01,
};
typedef __CHAR16_TYPE__ wide_t;
static const struct __attribute__((packed)) {
    uint16_t length, type;
    uint32_t windows;
    uint16_t total;
    uint16_t id_length, id_type;
    char compatible[8], sub_compatible[8];
    uint16_t reg_length, reg_type, data_type, name_length;
    wide_t name[21];
    uint16_t data_length;
    wide_t data[40];
} ms_desc = {
    10, 0, 0x06030000u, sizeof ms_desc,
    20, 3, "WINUSB", "",
    132, 4, 7, sizeof ms_desc.name,
    u"DeviceInterfaceGUIDs", sizeof ms_desc.data, u"{6E0A3D27-8C51-4B9F-A2E4-73D9C1B5F806}",
};
_Static_assert(sizeof ms_desc == 162, "the length of the Microsoft descriptor");
static const uint8_t bos_desc[33] = {
    5, 15, 33, 0, 1,
    28, 16, 5, 0,
    0xDF, 0x60, 0xDD, 0xD8, 0x89, 0x45, 0xC7, 0x4C, 0x9C, 0xD2, 0x65, 0x9D, 0x9E, 0x64, 0x8A, 0x9F,
    0, 0, 3, 6,
    sizeof ms_desc, 0, MS_CODE, 0,
};
static const uint8_t lang_desc[4] = {4, 3, 0x09, 0x04};
/* the map of the flash, as DfuSe tells it: the loader is read only */
static const char *const names[] = {"AdHoc", "AdHoc G431 boot loader", "",
                                    "@Internal Flash /0x08000000/02*002Ka,62*002Kg"};

/* ---------------------------------------------------------------- state */

static uint8_t block[BLOCK] __attribute__((aligned(4)));   /* one DNLOAD; also the string being sent */
static const uint8_t *in_ptr;                  /* what is left of the data to the host */
static uint32_t in_left, out_left, out_at;     /* what is left of the data of a DNLOAD, what has come */
static uint32_t address;                       /* the address pointer of DfuSe */
static uint16_t block_number;
static uint8_t in_zlp, state, status, new_address, leaving;

static __attribute__((noreturn)) void system_reset(void) {
    __asm volatile("dsb");
    SCB_AIRCR = 0x05FA0004u;
    for (;;) { }
}

static void pause(uint32_t turns) { for (volatile uint32_t i = 0; i < turns; i++) { } }

/* ---------------------------------------------------------------- flash */

static void flash_wait(void) {
    while (FLASH_SR & SR_BSY) { }
    if (FLASH_SR & SR_ERRORS) { state = FAILED; status = ERR_WRITE; }
    FLASH_SR = SR_ERRORS | 1u;
}

/* A block of the host: a command of DfuSe, or bytes of the firmware. */
static void download(uint32_t n) {
    state = BUSY;
    if (FLASH_CR & CR_LOCK) { FLASH_KEYR = 0x45670123u; FLASH_KEYR = 0xCDEF89ABu; }
    FLASH_SR = SR_ERRORS | 1u;
    if (block_number == 0) {
        const uint32_t at = *(const __attribute__((may_alias, aligned(1))) uint32_t *)(block + 1);
        if (n == 5 && block[0] == 0x21) address = at;
        else if (n == 5 && block[0] == 0x41 && at >= APP_BASE && at < APP_END) {
            FLASH_CR = CR_PER | ((at - FLASH_AT) / PAGE) << 3;
            FLASH_CR |= CR_STRT;
            flash_wait();
        } else { state = FAILED; status = ERR_ADDRESS; }
    } else {
        const uint32_t at = address + (block_number - 2u) * BLOCK;
        if (at >= APP_BASE && at < APP_END && n <= APP_END - at && !(at & 7u)) {
            while (n & 7u) block[n++] = 0xFF;       /* the flash is written eight bytes at a time */
            const __attribute__((may_alias)) uint32_t *from = (const void *)block;
            FLASH_CR = CR_PG;
            for (uint32_t i = 0; i < n / 4u; i += 2) {
                if ((from[i] & from[i + 1]) == 0xFFFFFFFFu) continue;      /* erased already */
                REG32(at + 4u * i) = from[i];
                REG32(at + 4u * i + 4u) = from[i + 1];
                flash_wait();
            }
        } else { state = FAILED; status = ERR_ADDRESS; }
    }
    FLASH_CR = CR_LOCK;
}

/* ---------------------------------------------------------------- USB */

static void stat_tx(uint32_t s) { uint32_t v = USB_EPR0 & (EP_MASK | 0x0030u); v ^= s << 4;  USB_EPR0 = v | EP_KEEP; }
static void stat_rx(uint32_t s) { uint32_t v = USB_EPR0 & (EP_MASK | 0x3000u); v ^= s << 12; USB_EPR0 = v | EP_KEEP; }

static void bus_reset(void) {
    USB_BTABLE = 0;
    PMA(0) = EP0_TX; PMA(2) = 0; PMA(4) = EP0_RX; PMA(6) = RX64;
    USB_EPR0 = EP_CONTROL;
    stat_rx(VALID);
    stat_tx(NAK);
    new_address = 0; in_left = 0; in_zlp = 0; out_left = 0;
    USB_DADDR = 0x80u;
}

static void send_next(void) {
    const uint32_t n = in_left > 64 ? 64 : in_left;
    const __attribute__((may_alias, aligned(1))) uint16_t *from = (const void *)in_ptr;
    for (uint32_t i = 0; i < n; i += 2) PMA(EP0_TX + i) = *from++;
    PMA(2) = (uint16_t)n;
    in_ptr += n;
    in_left -= n;
    if (n < 64) in_zlp = 0;
    stat_tx(VALID);
}

/* A string of the device, built in `block`. */
static uint32_t string(uint32_t index) {
    uint32_t n = 0;
    if (index == 3) {                           /* the serial number: the unique id of the chip */
        for (int w = 2; w >= 1; w--)
            for (int s = 28; s >= 0; s -= 4) block[2 + 2 * n] = "0123456789ABCDEF"[(CHIP_UID[w] >> s) & 15u], n++;
    } else for (const char *t = names[index - 1]; t[n]; n++) block[2 + 2 * n] = (uint8_t)t[n];
    for (uint32_t i = 0; i < n; i++) block[3 + 2 * i] = 0;
    block[0] = (uint8_t)(2 + 2 * n);
    block[1] = 3;
    return block[0];
}

static void setup(void) {
    const uint32_t w0 = PMA(EP0_RX), value = PMA(EP0_RX + 2), index = PMA(EP0_RX + 4), length = PMA(EP0_RX + 6);
    const uint32_t type = w0 & 0xFFu, request = (w0 >> 8) & 0xFFu;
    const uint8_t *data = 0;
    uint32_t len = 0;
    int done = 0;                               /* 1: no data, the status stage is all that is left */
    static uint8_t reply[8] __attribute__((aligned(4)));

    in_left = 0; in_zlp = 0; out_left = 0;
    reply[0] = reply[1] = 0;
    if ((type & 0x60) == 0) {
        switch (request) {
        case 0:  data = reply; len = 2; break;                          /* GET_STATUS */
        case 1: case 3: case 9: case 11: done = 1; break;               /* features, configuration, interface */
        case 5:  new_address = (uint8_t)value; done = 1; break;
        case 6:
            if ((value >> 8) == 1)      { data = device_desc; len = sizeof device_desc; }
            else if ((value >> 8) == 2) { data = config_desc; len = sizeof config_desc; }
            else if ((value >> 8) == 3) {
                if (!(value & 0xFF)) { data = lang_desc; len = sizeof lang_desc; }
                else if ((value & 0xFF) <= 4) { len = string(value & 0xFF); data = block; }
            } else if ((value >> 8) == 15) { data = bos_desc; len = sizeof bos_desc; }
            break;
        case 8: case 10: data = reply; len = 1; reply[0] = request == 8; break;
        }
    } else if ((type & 0x60) == 0x40) {
        if (request == MS_CODE && index == 7) { data = (const uint8_t *)&ms_desc; len = sizeof ms_desc; }
    } else if ((type & 0x60) == 0x20) {
        if (request == DNLOAD && !(type & 0x80)) {
            if (!length) { state = MANIFEST; done = 1; }
            else if (length <= BLOCK) {
                block_number = (uint16_t)value;
                out_left = length; out_at = 0;
                stat_rx(VALID);
                return;
            }
        } else if (request == UPLOAD && value >= 2) {
            const uint32_t at = address + (value - 2u) * BLOCK;
            if (at >= FLASH_AT && at < APP_END) {
                data = (const uint8_t *)at;
                len = APP_END - at;             /* no further than the flash goes */
            }
        } else if (request == GETSTATUS) {
            reply[0] = status; reply[4] = state;
            if (state == BUSY) state = DNLOAD_IDLE;
            else if (state == MANIFEST) leaving = 1;
            data = reply; len = 6;
        } else if (request == CLRSTATUS || request == ABORT) {
            state = IDLE; status = OK; done = 1;
        }
    }

    if (data && (type & 0x80)) {
        in_ptr = data;
        in_left = len < length ? len : length;
        in_zlp = len < length && !(len & 63u);
        send_next();
        stat_rx(VALID);
    } else if (done) {
        PMA(2) = 0; stat_tx(VALID); stat_rx(VALID);
    } else {
        stat_tx(STALL); stat_rx(VALID);
    }
}

static void endpoint(void) {
    const uint32_t v = USB_EPR0;
    if (v & EP_CTR_TX) {
        USB_EPR0 = (USB_EPR0 & EP_MASK & ~EP_CTR_TX) | EP_CTR_RX;
        if (new_address) { USB_DADDR = 0x80u | new_address; new_address = 0; }
        if (in_left || in_zlp) send_next();
    }
    if (v & EP_CTR_RX) {
        USB_EPR0 = (USB_EPR0 & EP_MASK & ~EP_CTR_RX) | EP_CTR_TX;
        if (v & EP_SETUP) { setup(); return; }
        if (leaving) { BOOT_WORD = BOOT_RUN; system_reset(); }   /* the host has its last answer */
        if (out_left) {
            uint32_t n = PMA(6) & 0x3FFu;
            if (n > out_left) n = out_left;
            for (uint32_t i = 0; i < n; i += 2) *(__attribute__((may_alias)) uint16_t *)(block + out_at + i) = PMA(EP0_RX + i);
            out_at += n;
            out_left -= n;
            if (!out_left) {                    /* the flash stalls the core: the host waits for the status stage */
                download(out_at);
                PMA(2) = 0;
                stat_tx(VALID);
            }
        }
        stat_rx(VALID);
    }
}

/* ---------------------------------------------------------------- the start */

static __attribute__((noreturn)) void loader(void) {
    for (uint32_t *p = &_sbss; p < &_ebss; ) *p++ = 0;
    state = IDLE;

    RCC_AHB2ENR |= 1u << 2;                              /* GPIOC */
    (void)RCC_AHB2ENR;
    GPIOC_MODER = (GPIOC_MODER & ~(3u << (2 * LED))) | 1u << (2 * LED);
    SYST_RVR = 2000000u - 1u;                            /* an eighth of a second */
    SYST_CVR = 0;
    SYST_CSR = 5u;

    FLASH_ACR &= ~(1u << 9 | 1u << 10);                  /* no caches: what is read back is what the flash holds */
    RCC_CRRCR |= 1u;                                     /* HSI48 for the USB */
    while (!(RCC_CRRCR & 2u)) { }
    RCC_CCIPR &= ~(3u << 26);                            /* CLK48 = HSI48 */
    RCC_APB1ENR1 |= 1u << 8 | 1u << 23;                  /* CRS, USB */
    (void)RCC_APB1ENR1;
    CRS_CR |= 1u << 5 | 1u << 6;                         /* autotrim, on */

    while (!(SYST_CSR & (1u << 16))) { }                 /* no pull-up for a while: the host sees a new device */
    USB_CNTR = 1u;                                       /* powered, held in reset */
    pause(20);                                           /* the analog part starts */
    USB_CNTR = 0;
    USB_ISTR = 0;
    bus_reset();
    USB_BCDR |= 1u << 15;                                /* the pull-up of D+ inside the chip */

    for (;;) {
        const uint32_t is = USB_ISTR;
        if (is & ISTR_RESET) { USB_ISTR = (uint16_t)~ISTR_RESET; bus_reset(); }
        else if (is & ISTR_CTR) endpoint();
        if (SYST_CSR & (1u << 16)) GPIOC_BSRR = GPIOC_ODR & 1u << LED ? 1u << (LED + 16) : 1u << LED;
    }
}

void Reset_Handler(void) {
    const uint32_t *app = (const uint32_t *)APP_BASE;
    const uint32_t word = BOOT_WORD;
    BOOT_WORD = 0;
    RCC_AHB2ENR |= 1u << 0;                              /* GPIOA: K1 pulls PA0 to the ground */
    (void)RCC_AHB2ENR;
    GPIOA_PUPDR |= 1u << 0;
    GPIOA_MODER &= ~3u;
    pause(50000);                                        /* some 20 ms: the pull-up charges what hangs on the pin */
    const int held = !(GPIOA_IDR & 1u);
    if (word != BOOT_STAY && (word == BOOT_RUN || !held)
        && app[0] - 0x20000001u < 0x8000u && app[1] - APP_BASE < APP_END - APP_BASE) {
        GPIOA_MODER |= 3u;                               /* the pin and the port as after a reset */
        GPIOA_PUPDR &= ~3u;
        RCC_AHB2ENR &= ~(1u << 0);
        SCB_VTOR = APP_BASE;
        __asm volatile("msr msp, %0\n bx %1" :: "r"(app[0]), "r"(app[1]));
    }
    loader();
}

static void fault(void) { system_reset(); }

__attribute__((section(".isr_vector"), used))
static const void *const vectors[4] = {&_estack, Reset_Handler, fault, fault};
