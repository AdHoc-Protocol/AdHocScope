/* The last 2 KB page: of the second bank where the flash is in two banks ( the factory setting ), else of the one. */
#include <string.h>
#include "chip.h"
#include "store.h"

#define STORE_AT    0x0807F800u
#define STORE_MAGIC 0x33434741u             /* "AGC3" */
#define FLASH_OPTR  REG32(0x40022020)

typedef struct {
    uint32_t magic, check;
    store_t store;
} record_t;

_Static_assert(sizeof(record_t) % 8 == 0, "the flash is written eight bytes at a time");

store_t store;

static uint32_t check_of(const store_t *c) {
    const uint32_t *w = (const uint32_t *)(const void *)c;
    uint32_t sum = 0x811C9DC5u;
    for (uint32_t i = 0; i < sizeof *c / 4u; i++) sum = (sum ^ w[i]) * 0x01000193u;
    return sum;
}

void store_load(void) {
    const record_t *r = (const record_t *)STORE_AT;
    if (r->magic == STORE_MAGIC && r->check == check_of(&r->store)) store = r->store;
    else memset(&store, 0, sizeof store);
}

static void wait(void) { while (FLASH_SR & (1u << 16)) { } }

int store_save(void) {
    static record_t r;
    r.magic = STORE_MAGIC;
    r.store = store;
    r.check = check_of(&store);

    wait();
    if (FLASH_CR & (1u << 31)) {
        FLASH_KEYR = 0x45670123u;
        FLASH_KEYR = 0xCDEF89ABu;
    }
    FLASH_SR = 0xC3FBu;                                     /* every old flag */
    FLASH_ACR &= ~(1u << 10);                               /* errata 2.2.2: no data cache while the flash is written */
    const uint32_t second_bank = FLASH_OPTR & (1u << 22) ? 1u << 11 : 0;
    FLASH_CR = 1u << 1 | second_bank | 127u << 3;           /* erase the page */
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
