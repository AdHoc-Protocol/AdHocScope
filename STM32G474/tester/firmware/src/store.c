/* The page before the last one: of the second bank where the flash is in two banks ( the factory setting: pages of
   2 KB ), else of the one ( pages of 4 KB, so it begins 4 KB lower ). The last page is left to the oscilloscope
   firmware of the same board. */
#include <string.h>
#include "chip.h"
#include "store.h"

#define STORE_PAGE  126u
#define STORE_MAGIC 0x31534754u             /* "TGS1" */
#define FLASH_OPTR  REG32(0x40022020)
#define DBANK       (FLASH_OPTR & (1u << 22))
#define STORE_AT    (DBANK ? 0x0807F000u : 0x0807E000u)     /* where page STORE_PAGE begins */

typedef struct {
    uint32_t magic, check;
    store_cal_t cal;
} record_t;

/* The flash is written eight bytes at a time. */
_Static_assert(sizeof(record_t) % 8 == 0, "pad store_cal_t");

store_cal_t cal;

static uint32_t check_of(const store_cal_t *c) {
    const uint32_t *w = (const uint32_t *)(const void *)c;
    uint32_t sum = 0x811C9DC5u;
    for (uint32_t i = 0; i < sizeof *c / 4u; i++) sum = (sum ^ w[i]) * 0x01000193u;
    return sum;
}

void store_load(void) {
    const record_t *r = (const record_t *)STORE_AT;
    if (r->magic == STORE_MAGIC && r->check == check_of(&r->cal)) cal = r->cal;
    else memset(&cal, 0, sizeof cal);
}

static void wait(void) { while (FLASH_SR & (1u << 16)) { } }

int store_save(void) {
    static record_t r;
    r.magic = STORE_MAGIC;
    r.cal = cal;
    r.check = check_of(&cal);

    wait();
    if (FLASH_CR & (1u << 31)) {
        FLASH_KEYR = 0x45670123u;
        FLASH_KEYR = 0xCDEF89ABu;
    }
    FLASH_SR = 0xC3FBu;                                     /* every old flag */
    FLASH_ACR &= ~(1u << 10);                               /* errata 2.2.2: no data cache while the flash is written */
    const uint32_t second_bank = DBANK ? 1u << 11 : 0;
    FLASH_CR = 1u << 1 | second_bank | STORE_PAGE << 3;     /* erase the page */
    FLASH_CR |= 1u << 16;
    wait();
    FLASH_CR = 1u;                                          /* program */
    const uint32_t *from = (const uint32_t *)(const void *)&r;
    volatile uint32_t *to = (volatile uint32_t *)STORE_AT;
    for (uint32_t i = 0; i < sizeof r / 4u; i += 2) {
        to[i] = from[i];
        barrier();
        to[i + 1] = from[i + 1];
        wait();
    }
    FLASH_CR = 1u << 31;                                    /* locked */
    /* the data cache may still hold the page as it was */
    FLASH_ACR |= 1u << 12;
    FLASH_ACR &= ~(1u << 12);
    FLASH_ACR |= 1u << 10;
    return memcmp((const void *)STORE_AT, &r, sizeof r) == 0;
}
