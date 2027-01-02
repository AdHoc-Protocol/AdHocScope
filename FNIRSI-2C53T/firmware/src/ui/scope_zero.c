/* See scope_zero.h. */
#include "scope_zero.h"

#include <string.h>

#include "config.h"             /* SETTINGS_PERSIST_WRITES */
#include "flash_regions.h"

#define ZERO_MAGIC      0x4F52455Au             /* "ZERO" */
#define ZERO_VERSION    1u

/* A shorted input shows the noise of the front end only: a few codes. */
#define SPREAD_MAX      16                      /* codes between the 2nd and the 98th percentile of a record */
#define CLIP_LOW        3                       /* the rails of the ADC, as in the protocol description */
#define CLIP_HIGH       227
#define RANGES_APART    16                      /* codes between the zeros of two ranges of one channel */

typedef struct {
    uint32_t     magic;
    uint32_t     version;
    scope_zero_t zero;
} record_t;

static scope_zero_t zeros;                      /* all zero: nothing measured */

void scope_zero_load(void)
{
    record_t r;
    uint32_t len = 0;
    memset(&zeros, 0, sizeof zeros);
    if (!flash_regions_ready()) return;
    if (flash_region_read_latest(FLASH_REGION_USER_CAL, &r, sizeof r, &len) != FLASH_REGION_OK) return;
    if (len == sizeof r && r.magic == ZERO_MAGIC && r.version == ZERO_VERSION) zeros = r.zero;
}

bool scope_zero_store(const scope_zero_t *z)
{
#if SETTINGS_PERSIST_WRITES
    const record_t r = { ZERO_MAGIC, ZERO_VERSION, *z };
    if (!flash_regions_ready()) return false;
    flash_region_status_t st = flash_region_append(FLASH_REGION_USER_CAL, &r, sizeof r);
    /* The log is full, or ends at a record nothing can follow: start it anew. It holds only this. */
    if (st == FLASH_REGION_ERR_FULL || st == FLASH_REGION_ERR_LOG_DAMAGED) {
        if (flash_region_reset(FLASH_REGION_USER_CAL) != FLASH_REGION_OK) return false;
        st = flash_region_append(FLASH_REGION_USER_CAL, &r, sizeof r);
    }
    if (st != FLASH_REGION_OK) return false;
#endif
    zeros = *z;                                 /* a build that writes no flash keeps it until power-off */
    return true;
}

uint16_t scope_zero_q4(uint8_t ch, uint8_t range, uint16_t ref_now)
{
    if (ch > 1u || range >= SCOPE_ZERO_RANGES || zeros.ref[ch] != ref_now) return 0;
    return zeros.q4[ch][range];
}

/* The code below which `below` of the n samples lie: by halving, without a histogram. */
static int percentile(const volatile uint8_t *rec, uint32_t n, uint32_t below)
{
    int lo = 0, hi = 255;
    while (lo < hi) {
        const int mid = (lo + hi) / 2;
        uint32_t count = 0;
        for (uint32_t i = 0; i < n; i++) count += rec[i] <= mid;
        if (count > below) hi = mid;
        else lo = mid + 1;
    }
    return lo;
}

uint16_t scope_zero_of_record(const volatile uint8_t *rec, uint32_t n)
{
    if (!n) return 0;
    const int low = percentile(rec, n, n / 50u);
    const int high = percentile(rec, n, n - 1u - n / 50u);
    if (low <= CLIP_LOW || high >= CLIP_HIGH || high - low > SPREAD_MAX) return 0;
    uint32_t sum = 0;
    for (uint32_t i = 0; i < n; i++) sum += rec[i];
    return (uint16_t)((sum * 16u + n / 2u) / n);
}

bool scope_zero_consistent(const scope_zero_t *z)
{
    for (int k = 0; k < 2; k++) {
        uint16_t low = z->q4[k][0], high = z->q4[k][0];
        for (int r = 1; r < SCOPE_ZERO_RANGES; r++) {
            if (z->q4[k][r] < low) low = z->q4[k][r];
            if (z->q4[k][r] > high) high = z->q4[k][r];
        }
        if (!low || high - low > RANGES_APART * 16) return false;
    }
    return true;
}
