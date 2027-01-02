/* The random numbers of the chip: a SHA-256 pool ( entropy.h ). adhoc-crypto asks adhoc_crypto_random(). */
#include <stddef.h>
#include <stdint.h>
#include <string.h>
#include "board.h"
#include "entropy.h"
#include "sha256.h"

#define SYSTICK_VAL (*(volatile uint32_t *)0xE000E018u)   /* counts down at the core clock */

static uint8_t pool[32];
static uint32_t counter;

static void mix(const void *data, uint32_t n, const char *tag, uint8_t out[32]) {
    uint32_t clock[2] = {millis(), SYSTICK_VAL};
    adhoc·Sha256 h;
    adhoc·sha256_init(&h);
    adhoc·sha256_update(&h, pool, sizeof pool);
    adhoc·sha256_update(&h, tag, strlen(tag));
    adhoc·sha256_update(&h, clock, sizeof clock);
    adhoc·sha256_update(&h, &counter, sizeof counter);
    if (n) adhoc·sha256_update(&h, data, n);
    adhoc·sha256_final(&h, out);
}

void entropy_add(const void *data, uint32_t n) { mix(data, n, "add", pool); }

int adhoc_crypto_random(uint8_t *buf, size_t len) {
    while (len) {
        uint8_t block[32];
        counter++;
        mix(0, 0, "out", block);
        size_t n = len < sizeof block ? len : sizeof block;
        memcpy(buf, block, n);
        mix(0, 0, "next", pool);                       /* what was given out cannot be traced back */
        buf += n;
        len -= n;
    }
    return 1;
}
