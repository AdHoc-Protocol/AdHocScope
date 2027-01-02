#pragma once
/* Capture files: CAP_DIR/CAP0001.ADH .. CAP9999.ADH (8.3 names, FatFs without LFN). */
#define CAP_DIR "/CAPTURE"
#define CAP_MAX 9999
#define CAP_PATH_MAX (sizeof CAP_DIR + 13)   /* folder, "/", name, NUL */

/* "CAP0042.ADH" (any case) -> 42; anything else -> -1. */
int capname_number(const char *name);
/* 42 -> "CAP0042.ADH" (out holds 12 chars + NUL). n must be 0..9999. */
void capname_make(char out[13], int n);
/* Number to use after the highest existing one (0 if none); -1 when 9999 is taken. */
int capname_next(int highest);
