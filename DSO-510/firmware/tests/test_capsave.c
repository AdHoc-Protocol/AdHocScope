#include "test.h"
#include "fake_spiflash.h"
#include "flashmap.h"
#include "capsave.h"
#include "ff.h"
#include <stdlib.h>

static BYTE work[FF_MAX_SS];
static uint8_t rec[200000];

/* A file as a source: the bytes of rec, in pieces of at most step. */
typedef struct { uint32_t n, at, step; } src_t;

static uint32_t source(void *ctx, uint8_t *dst, uint32_t cap) {
    src_t *s = ctx;
    CHECK(cap >= CAP_ROOM_MIN);
    uint32_t n = s->n - s->at;
    if (n > cap) n = cap;
    if (s->step && n > s->step) n = s->step;
    memcpy(dst, rec + s->at, n);
    s->at += n;
    return n;
}

static cap_res_t save(uint32_t n, uint32_t step, int *num) {
    src_t s = {n, 0, step};
    static uint8_t room[CAPSAVE_ROOM];
    return capsave_write(source, &s, room, num);
}

static void format(void) {
    fake_flash_reset(0xFF);
    memset(fake_flash_mem() + SYS_VOL_BASE, 0xA5, 0x300000);   /* system volume sentinel */
    MKFS_PARM opt = {FM_FAT, 2, 0, 512, 4096};
    FATFS fs;
    CHECK_EQ(f_mkfs("", &opt, work, sizeof work), FR_OK);
    CHECK_EQ(f_mount(&fs, "", 1), FR_OK);
    UINT bw; FIL f;
    CHECK_EQ(f_mkdir("/LOGO"), FR_OK);                          /* like the stock drive */
    CHECK_EQ(f_open(&f, "/KEEP.TXT", FA_WRITE | FA_CREATE_NEW), FR_OK);
    CHECK_EQ(f_write(&f, "stock", 5, &bw), FR_OK);
    f_close(&f);
    f_mount(0, "", 0);
}

static uint8_t *read_file(const char *path, UINT *len) {
    static uint8_t buf[300000];
    FATFS fs; FIL f;
    *len = 0;
    if (f_mount(&fs, "", 1) != FR_OK) return 0;
    if (f_open(&f, path, FA_READ) != FR_OK) { f_mount(0, "", 0); return 0; }
    f_read(&f, buf, sizeof buf, len);
    f_close(&f);
    f_mount(0, "", 0);
    return buf;
}

/* The file holds exactly the first n bytes of rec. */
static void check_file(const char *path, uint32_t n) {
    UINT len;
    uint8_t *got = read_file(path, &len);
    CHECK(got != 0);
    if (got) { CHECK_EQ(len, n); CHECK(len == n && memcmp(got, rec, n) == 0); }
}

void test_capsave(void) {
    for (int i = 0; i < (int)sizeof rec; i++) rec[i] = (uint8_t)(i * 13 + (i >> 8));

    format();
    int num = 0;
    CHECK_EQ(save(4820, 0, &num), CAP_OK);                      /* a full capture: one chunk and a tail */
    CHECK_EQ(num, 1);
    CHECK_EQ(save(5, 0, &num), CAP_OK);
    CHECK_EQ(num, 2);
    check_file("/CAPTURE/CAP0001.ADH", 4820);
    check_file("/CAPTURE/CAP0002.ADH", 5);
    CHECK_EQ(save(4096, 0, &num), CAP_OK);                      /* exactly one chunk */
    check_file("/CAPTURE/CAP0003.ADH", 4096);
    CHECK_EQ(save(10000, 37, &num), CAP_OK);                    /* small pieces: the carry over a chunk border */
    check_file("/CAPTURE/CAP0004.ADH", 10000);
    UINT len;
    uint8_t *got = read_file("/KEEP.TXT", &len);
    CHECK(got != 0 && len == 5);                                /* other files untouched */

    /* numbering continues after the highest existing number */
    FATFS fs; FIL f;
    f_mount(&fs, "", 1);
    f_open(&f, "/CAPTURE/CAP0041.ADH", FA_WRITE | FA_CREATE_NEW); f_close(&f);
    f_mount(0, "", 0);
    CHECK_EQ(save(5, 0, &num), CAP_OK);
    CHECK_EQ(num, 42);

    /* drive full: partial file is removed, CAP_FULL returned */
    int full = 0;
    for (int t = 0; t < 40 && !full; t++) full = save(sizeof rec, 0, &num) == CAP_FULL;
    CHECK(full);
    f_mount(&fs, "", 1);
    char path[sizeof CAP_DIR + 13] = CAP_DIR "/";
    capname_make(path + sizeof CAP_DIR, num);
    FILINFO fi;
    CHECK(f_stat(path, &fi) == FR_NO_FILE);                     /* partial file deleted */
    f_mount(0, "", 0);

    CHECK_EQ(fake_flash_refused(), 0);                          /* no write ever hit the guard */

    /* flash wear of one full capture save: each FAT sector <= 3 erases, <= 45 erases in total */
    format();
    fake_flash_erase_reset();
    CHECK_EQ(save(4820, 0, &num), CAP_OK);
    f_mount(&fs, "", 1);
    uint32_t fat_max = 0, all_max = 0;
    for (uint32_t s = 0; s < (uint32_t)fs.fsize * fs.n_fats; s++) {
        uint32_t e = fake_flash_erases(USER_VOL_BASE + (uint32_t)(fs.fatbase + s) * FLASH_SECTOR);
        if (e > fat_max) fat_max = e;
    }
    for (uint32_t a = USER_VOL_BASE; a < USER_VOL_BASE + USER_VOL_BYTES; a += FLASH_SECTOR)
        if (fake_flash_erases(a) > all_max) all_max = fake_flash_erases(a);
    f_mount(0, "", 0);
    printf("capsave wear: %u erases total, FAT sector max %u, any sector max %u\n",
           (unsigned)fake_flash_erase_total(), (unsigned)fat_max, (unsigned)all_max);
    CHECK(fat_max >= 1 && fat_max <= 3);
    CHECK(all_max <= 4);                                        /* the new folder sector: mkdir, create, close */
    CHECK(fake_flash_erase_total() <= 45);

    /* I/O error */
    format();
    fake_flash_fail_writes(1);
    CHECK_EQ(save(5, 0, &num), CAP_ERR);
    fake_flash_fail_writes(0);

    /* the system volume was never written */
    const uint8_t *sys = fake_flash_mem() + SYS_VOL_BASE;
    int intact = 1;
    for (uint32_t i = 0; i < 0x300000; i++) if (sys[i] != 0xA5) { intact = 0; break; }
    CHECK(intact);
    CHECK_EQ(fake_flash_refused(), 0);
}
