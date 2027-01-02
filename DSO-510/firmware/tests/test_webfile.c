#include "test.h"
#include "fake_spiflash.h"
#include "ff.h"
#include "webfile.h"
#include "crc32.h"

static BYTE work[FF_MAX_SS];
static uint8_t data[20000], got[20000];

static void format(void) {
    fake_flash_reset(0xFF);
    MKFS_PARM opt = {FM_FAT, 2, 0, 512, 4096};
    CHECK_EQ(f_mkfs("", &opt, work, sizeof work), FR_OK);
}

/* The file in pieces that alternate with those of another one: its clusters are not in a row. */
static void write_fragmented(void) {
    static FATFS fs;
    static FIL page, other;
    UINT done;
    CHECK_EQ(f_mount(&fs, "", 1), FR_OK);
    CHECK_EQ(f_open(&page, WEBFILE_NAME, FA_WRITE | FA_CREATE_ALWAYS), FR_OK);
    CHECK_EQ(f_open(&other, "OTHER.BIN", FA_WRITE | FA_CREATE_ALWAYS), FR_OK);
    for (uint32_t at = 0; at < sizeof data; at += 5000) {
        CHECK_EQ(f_write(&page, data + at, 5000, &done), FR_OK);
        CHECK_EQ(f_sync(&page), FR_OK);
        CHECK_EQ(f_write(&other, work, 4096, &done), FR_OK);
        CHECK_EQ(f_sync(&other), FR_OK);
    }
    f_close(&page);
    f_close(&other);
    f_mount(0, "", 0);
}

/* The page arrives in pieces of any size. */
static int arrive(const uint8_t *p, uint32_t n) {
    for (uint32_t at = 0, k = 1; at < n; at += k, k = k * 3u + 7u) {
        if (k > n - at) k = n - at;
        int r = webfile_append(p + at, k);
        if (r) return r;
    }
    return 0;
}

/* An image of no files: a header and n - 24 bytes. */
static void image(uint8_t *p, uint32_t n, uint8_t fill) {
    const uint32_t head[6] = {0x67506441u, 1, 0, 0, 0, n - 24u};
    for (uint32_t i = 0; i < 24; i++) p[i] = (uint8_t)(head[i / 4] >> 8 * (i % 4));
    for (uint32_t i = 24; i < n; i++) p[i] = (uint8_t)(i * fill + (i >> 9));
}

static void is_file(const uint8_t *p, uint32_t n) {
    uint32_t size = 0;
    CHECK_EQ(webfile_open(&size), 0);
    CHECK_EQ(size, n);
    CHECK_EQ(webfile_read(0, 0, got, n), 0);
    CHECK(memcmp(got, p, n) == 0);
}

static void check_receiving(void) {
    static uint8_t old[9000];
    uint32_t size = 7, crc;
    format();
    image(old, sizeof old, 3);
    CHECK_EQ(webfile_create(), 0);
    CHECK(webfile_receiving() && volume_held());
    CHECK_EQ(webfile_open(&size), -1);                     /* nothing else takes the volume meanwhile */
    CHECK_EQ(arrive(old, sizeof old), 0);
    CHECK_EQ(webfile_commit(crc32_add(0, old, sizeof old)), 0);
    CHECK(!webfile_receiving() && !volume_held());
    is_file(old, sizeof old);

    image(data, sizeof data, 7);                           /* a longer one in its place */
    crc = crc32_add(0, data, sizeof data);
    CHECK_EQ(webfile_create(), 0);
    CHECK_EQ(arrive(data, sizeof data), 0);
    CHECK_EQ(webfile_commit(crc ^ 1), WEBFILE_BAD);        /* damaged on the way: the old one stays */
    is_file(old, sizeof old);
    CHECK_EQ(webfile_create(), 0);
    CHECK_EQ(arrive(data, sizeof data - 1), 0);            /* cut short: no image */
    CHECK_EQ(webfile_commit(crc32_add(0, data, sizeof data - 1)), WEBFILE_BAD);
    is_file(old, sizeof old);
    CHECK_EQ(webfile_create(), 0);
    CHECK_EQ(arrive(data, 5000), 0);
    webfile_abort();                                       /* the client has left */
    CHECK(!webfile_receiving());
    CHECK_EQ(webfile_commit(crc), -1);                     /* nothing to put in place */
    is_file(old, sizeof old);
    CHECK_EQ(webfile_create(), 0);
    CHECK_EQ(arrive(data, sizeof data), 0);
    CHECK_EQ(webfile_commit(crc), 0);
    is_file(data, sizeof data);

    static FATFS fs;
    static FIL filler;
    static FILINFO info;
    DWORD free_clusters;
    FATFS *mounted;
    UINT done;
    CHECK_EQ(f_mount(&fs, "", 1), FR_OK);
    CHECK_EQ(f_stat(WEBFILE_NEW, &info), FR_NO_FILE);      /* none of the tries above has left one */
    CHECK_EQ(f_getfree("", &free_clusters, &mounted), FR_OK);
    CHECK_EQ(f_open(&filler, "OTHER.BIN", FA_WRITE | FA_CREATE_ALWAYS), FR_OK);
    for (DWORD i = 0; i + 2 < free_clusters; i++) CHECK_EQ(f_write(&filler, work, 4096, &done), FR_OK);
    f_close(&filler);
    f_mount(0, "", 0);
    CHECK_EQ(webfile_create(), 0);
    CHECK_EQ(arrive(old, sizeof old), WEBFILE_FULL);
    CHECK(!webfile_receiving());
    is_file(data, sizeof data);                            /* the page that was there stays */

    format();
    fake_flash_fail_writes(1);
    int r = webfile_create();
    if (!r) r = arrive(data, sizeof data);
    CHECK_EQ(r, -1);
    CHECK(!webfile_receiving());
    fake_flash_fail_writes(0);
}

void test_webfile(void) {
    check_receiving();
    uint32_t size = 7;
    format();
    CHECK_EQ(webfile_open(&size), -1);                     /* no file */
    CHECK_EQ(size, 0);
    CHECK_EQ(webfile_read(0, 0, got, 1), -1);

    for (uint32_t i = 0; i < sizeof data; i++) data[i] = (uint8_t)(i * 31 + (i >> 8));
    write_fragmented();
    CHECK_EQ(webfile_open(&size), 0);
    CHECK_EQ(size, sizeof data);
    CHECK_EQ(webfile_read(0, 0, got, sizeof got), 0);
    CHECK(memcmp(got, data, sizeof data) == 0);
    CHECK_EQ(webfile_read(0, 4000, got, 9000), 0);         /* across clusters, from the middle of one */
    CHECK(memcmp(got, data + 4000, 9000) == 0);
    CHECK_EQ(webfile_read(0, sizeof data - 3, got, 3), 0);
    CHECK_EQ(webfile_read(0, sizeof data - 3, got, 4), -1); /* past the end */
}
