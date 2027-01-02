#include "capfiles.h"
#include "capname.h"
#include "fsobj.h"

#define fs g_fs
#define fil g_fil

static uint8_t open_;

static void path_of(char path[CAP_PATH_MAX], int num) {
    const char *d = CAP_DIR "/";
    int i = 0;
    for (; d[i]; i++) path[i] = d[i];
    capname_make(path + i, num);
}

static int mount(void) {
    if (f_mount(&fs, "", 1) == FR_OK) return 0;
    f_mount(0, "", 0);
    return -1;
}

int capfiles_list(void (*add)(int num, uint32_t size, void *ctx), void *ctx, uint32_t *free_bytes) {
    static DIR dir;
    static FILINFO fno;
    *free_bytes = 0;
    if (open_ || mount()) return -1;
    DWORD clusters = 0;
    FATFS *pfs = 0;
    if (f_getfree("", &clusters, &pfs) == FR_OK) *free_bytes = (uint32_t)(clusters * pfs->csize * 4096u);
    if (f_opendir(&dir, CAP_DIR) == FR_OK) {            /* no folder yet: no captures */
        while (f_readdir(&dir, &fno) == FR_OK && fno.fname[0]) {
            int num = capname_number(fno.fname);
            if (num >= 0) add(num, (uint32_t)fno.fsize, ctx);
        }
        f_closedir(&dir);
    }
    f_mount(0, "", 0);
    return 0;
}

int capfiles_delete(int num) {
    char path[CAP_PATH_MAX];
    if (open_ || num < 0 || num > CAP_MAX || mount()) return -1;
    path_of(path, num);
    FRESULT r = f_unlink(path);
    f_mount(0, "", 0);
    return r == FR_OK ? 0 : r == FR_NO_FILE || r == FR_NO_PATH ? 1 : -1;
}

int capfiles_open(int num, uint32_t *size) {
    char path[CAP_PATH_MAX];
    if (open_ || num < 0 || num > CAP_MAX) return 1;
    if (mount()) return -1;
    path_of(path, num);
    FRESULT r = f_open(&fil, path, FA_READ);
    if (r != FR_OK) {
        f_mount(0, "", 0);
        return r == FR_NO_FILE || r == FR_NO_PATH ? 1 : -1;
    }
    *size = (uint32_t)f_size(&fil);
    open_ = 1;
    return 0;
}

int capfiles_read(uint8_t *p, uint32_t max) {
    UINT br = 0;
    if (!open_ || f_read(&fil, p, max, &br) != FR_OK) return 0;
    return (int)br;
}

void capfiles_close(void) {
    if (!open_) return;
    open_ = 0;
    f_close(&fil);
    f_mount(0, "", 0);
}

int capfiles_is_open(void) { return open_; }
