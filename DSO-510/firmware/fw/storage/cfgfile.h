#pragma once
#include <stdint.h>

/* The settings file ( app/store.h ), and the one firmware before 2.0 wrote ( core/settings.h ): read when
   there is no CFG_PATH. */
#define CFG_PATH        "/DSO510.ADH"
#define CFG_LEGACY_PATH "/DSO510.CFG"
/* Mount, read the file path into buf (at most cap bytes), unmount. Returns the file's size in bytes
   (which may exceed cap: then only cap bytes were read), or -1 if there is no file or on any error. */
int cfgfile_load(const char *path, uint8_t *buf, uint32_t cap);
/* Mount, replace CFG_PATH with buf[0..len), unmount. Returns 0 on success, -1 on any error. */
int cfgfile_save(const uint8_t *buf, uint32_t len);
