/*
 * Host tests for the code of 0 V per channel and range - src/ui/scope_zero.c:
 * what of a record counts as a shorted input, what is kept, and that a zero
 * holds only with the offset references it was measured with.
 *
 * Build and run (from firmware/):  make test-scope-zero
 *
 * The flash below is a NOR model as in test_flash_regions.c: erase sets 0xFF,
 * program can only clear bits, a page program cannot cross a 256 B page.
 */

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "flash_regions.h"
#include "scope_zero.h"

static int failed;

#define CHECK(cond, what) do {                                          \
    if (!(cond)) { printf("FAIL (line %d): %s\n", __LINE__, what); failed++; } \
} while (0)

/* ── NOR model ─────────────────────────────────────────────────────── */

static uint8_t *nor;

static int nor_read(void *ctx, uint32_t addr, void *buf, uint32_t len)
{
    (void)ctx;
    memcpy(buf, nor + addr, len);
    return 0;
}

static int nor_erase(void *ctx, uint32_t addr)
{
    (void)ctx;
    if (addr % FLASH_REGION_SECTOR_SIZE) return -1;
    memset(nor + addr, 0xFF, FLASH_REGION_SECTOR_SIZE);
    return 0;
}

static int nor_program(void *ctx, uint32_t addr, const void *data, uint32_t len)
{
    (void)ctx;
    if (addr / FLASH_REGION_PAGE_SIZE != (addr + len - 1u) / FLASH_REGION_PAGE_SIZE) return -1;
    for (uint32_t i = 0; i < len; i++) nor[addr + i] &= ((const uint8_t *)data)[i];
    return 0;
}

static const flash_region_backend_t backend = { nor_read, nor_erase, nor_program, NULL };

/* ── records ───────────────────────────────────────────────────────── */

#define N 1024

static uint8_t record[N];

static void flat(uint8_t code)
{
    for (int i = 0; i < N; i++) record[i] = code;
}

/* A shorted input: the code with a little noise on it. */
static void noisy(uint8_t code)
{
    for (int i = 0; i < N; i++) record[i] = (uint8_t)(code + (i % 5) - 2);
}

static void test_of_record(void)
{
    noisy(46);
    const uint16_t z = scope_zero_of_record(record, N);
    CHECK(z >= 46 * 16 - 1 && z <= 46 * 16 + 1, "the zero is the mean of a quiet record, in 1/16 of a code");
    for (int i = 0; i < N; i++) record[i] = (uint8_t)(i & 1 ? 104 : 103);
    CHECK(scope_zero_of_record(record, N) == 103 * 16 + 8, "a half code is kept");

    noisy(46);
    for (int i = 0; i < 8; i++) record[i] = 200;
    CHECK(scope_zero_of_record(record, N) != 0, "a few spikes do not spoil it");
    for (int i = 0; i < N; i++) record[i] = (uint8_t)(i / 64 & 1 ? 120 : 46);
    CHECK(scope_zero_of_record(record, N) == 0, "a signal on the input is no zero");
    flat(2);
    CHECK(scope_zero_of_record(record, N) == 0, "a record on the lower rail is no zero");
    flat(230);
    CHECK(scope_zero_of_record(record, N) == 0, "a record on the upper rail is no zero");
    CHECK(scope_zero_of_record(record, 0) == 0, "no samples, no zero");
}

static scope_zero_t measured(uint16_t ref1, uint16_t ref2)
{
    scope_zero_t z = { { ref1, ref2 }, { { 0 } } };
    for (int r = 0; r < SCOPE_ZERO_RANGES; r++) {
        z.q4[0][r] = (uint16_t)(46 * 16 + r);
        z.q4[1][r] = (uint16_t)(103 * 16 - r);
    }
    return z;
}

static void test_consistent(void)
{
    scope_zero_t z = measured(2048, 2544);
    CHECK(scope_zero_consistent(&z), "ranges near each other are a shorted input");
    z.q4[0][3] = 0;
    CHECK(!scope_zero_consistent(&z), "a range not measured");
    z = measured(2048, 2544);
    z.q4[1][9] = (uint16_t)(60 * 16);
    CHECK(!scope_zero_consistent(&z), "one range far from the others is a voltage on the probe");
}

static void test_keeping(void)
{
    scope_zero_load();
    CHECK(scope_zero_q4(0, 0, 2048) == 0, "nothing is known before a measurement");

    scope_zero_t z = measured(2048, 2544);
    CHECK(scope_zero_store(&z), "stored");
    CHECK(scope_zero_q4(0, 4, 2048) == 46 * 16 + 4, "CH1 of the range");
    CHECK(scope_zero_q4(1, 4, 2544) == 103 * 16 - 4, "CH2 of the range");
    CHECK(scope_zero_q4(0, 4, 2100) == 0, "another offset reference: not measured");
    CHECK(scope_zero_q4(1, 4, 2048) == 0, "each channel has its own reference");
    CHECK(scope_zero_q4(2, 0, 2048) == 0 && scope_zero_q4(0, SCOPE_ZERO_RANGES, 2048) == 0, "out of bounds");

    scope_zero_load();                                  /* power on again */
    CHECK(scope_zero_q4(0, 4, 2048) == 46 * 16 + 4, "read back from the flash");

    const flash_region_t *cal = flash_region_get(FLASH_REGION_USER_CAL);
    uint32_t outside = 0;
    for (uint32_t a = 0; a < FLASH_REGION_CHIP_SIZE; a++)
        outside += (a < cal->start || a >= cal->start + cal->length) && nor[a] != 0xFF;
    CHECK(outside == 0, "only the user calibration region is written");

    /* more measurements than the log holds: it starts anew and the newest counts */
    for (uint32_t i = 0; i <= cal->length / sizeof z; i++) {
        z.q4[0][0] = (uint16_t)(46 * 16 + (i & 7));
        if (!scope_zero_store(&z)) { CHECK(0, "stored into a full log"); break; }
    }
    z.q4[0][0] = 47 * 16;
    CHECK(scope_zero_store(&z), "stored after the log started anew");
    scope_zero_load();
    CHECK(scope_zero_q4(0, 0, 2048) == 47 * 16, "the newest record is read");
}

int main(void)
{
    nor = malloc(FLASH_REGION_CHIP_SIZE);
    if (!nor) return 2;
    memset(nor, 0xFF, FLASH_REGION_CHIP_SIZE);
    if (flash_regions_init(&backend) != FLASH_REGION_OK) { printf("no region table\n"); return 2; }

    test_of_record();
    test_consistent();
    test_keeping();

    free(nor);
    printf(failed ? "%d check(s) FAILED\n" : "scope_zero: all checks passed\n", failed);
    return failed != 0;
}
