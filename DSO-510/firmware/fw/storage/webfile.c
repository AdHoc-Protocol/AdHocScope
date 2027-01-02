#include "webfile.h"
#include "capfiles.h"
#include "crc32.h"
#include "flashmap.h"
#include "webpage.h"
#include "fsobj.h"
#include "spiflash.h"

static uint16_t cluster[WEBFILE_CLUSTERS];    /* the first sector of each cluster of the file, in the volume */
static uint32_t length, cluster_bytes;
static uint8_t  coming, first[WEBPAGE_HEAD];   /* a new page: its file is open; what a check of the image reads */
static uint32_t came, came_crc;

int webfile_open(uint32_t *size) {
    if (coming) { *size = 0; return -1; }
    length = 0;
    if (f_mount(&g_fs, "", 1) != FR_OK) { f_mount(0, "", 0); return -1; }
    if (f_open(&g_fil, WEBFILE_NAME, FA_READ) == FR_OK) {
        uint32_t n = (uint32_t)f_size(&g_fil), i = 0;
        cluster_bytes = g_fs.csize * FLASH_SECTOR;
        if (n && n <= WEBFILE_CLUSTERS * cluster_bytes) {
            for (; i * cluster_bytes < n; i++) {
                uint32_t upto = (i + 1u) * cluster_bytes;
                /* a position inside cluster i leaves its number in the file object */
                if (f_lseek(&g_fil, upto < n ? upto : n) != FR_OK || g_fil.clust < 2) break;
                cluster[i] = (uint16_t)(g_fs.database + (g_fil.clust - 2u) * g_fs.csize);
            }
            if (i * cluster_bytes >= n) length = n;
        }
        f_close(&g_fil);
    }
    f_mount(0, "", 0);
    *size = length;
    return length ? 0 : -1;
}

int webfile_read(void *ctx, uint32_t at, uint8_t *dst, uint32_t n) {
    (void)ctx;
    if (at > length || n > length - at) return -1;
    while (n) {
        uint32_t in = at % cluster_bytes, run = cluster_bytes - in;
        if (run > n) run = n;
        if (spiflash_read(USER_VOL_BASE + (uint32_t)cluster[at / cluster_bytes] * FLASH_SECTOR + in, dst, run)) return -1;
        at += run;
        dst += run;
        n -= run;
    }
    return 0;
}

/* ---- a new page */

int webfile_receiving(void) { return coming; }
int volume_held(void) { return coming || capfiles_is_open(); }

/* The new one is closed, and with keep 0 dropped. 0, or -1 when the close failed. */
static int finish(int keep) {
    int r = f_close(&g_fil) == FR_OK ? 0 : -1;
    if (!keep || r) f_unlink(WEBFILE_NEW);
    coming = 0;
    return r;
}

void webfile_abort(void) {
    if (!coming) return;
    finish(0);
    f_mount(0, "", 0);
}

int webfile_create(void) {
    webfile_abort();
    came = came_crc = 0;
    if (f_mount(&g_fs, "", 1) != FR_OK || f_open(&g_fil, WEBFILE_NEW, FA_WRITE | FA_CREATE_ALWAYS) != FR_OK) {
        f_mount(0, "", 0);
        return -1;
    }
    coming = 1;
    return 0;
}

int webfile_append(const uint8_t *bytes, uint32_t n) {
    UINT done = 0;
    if (!coming) return -1;
    for (uint32_t i = 0; came + i < sizeof first && i < n; i++) first[came + i] = bytes[i];
    came_crc = crc32_add(came_crc, bytes, n);
    FRESULT r = f_write(&g_fil, bytes, n, &done);
    came += done;
    if (r == FR_OK && done == n) return 0;
    webfile_abort();
    return r == FR_OK ? WEBFILE_FULL : -1;
}

int webfile_commit(uint32_t crc32) {
    if (!coming) return -1;
    int bad = came_crc != crc32 || !webpage_check(first, came);
    int res = finish(!bad);
    if (!bad && !res) {
        length = 0;                            /* a map of the old file leads nowhere now */
        FRESULT r = f_unlink(WEBFILE_NAME);
        if ((r != FR_OK && r != FR_NO_FILE) || f_rename(WEBFILE_NEW, WEBFILE_NAME) != FR_OK) res = -1;
    }
    f_mount(0, "", 0);
    return bad ? WEBFILE_BAD : res;
}
