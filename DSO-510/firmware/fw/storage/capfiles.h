#pragma once
#include <stdint.h>

/* The capture files on the user volume, for the remote client. All on the FATFS/FIL pair of the app, so
   while a file is open ( capfiles_open ) nothing else of the app may use the volume. */

/* Calls add() for each CAPnnnn.ADH. Returns 0 and the free bytes of the volume, or -1. */
int capfiles_list(void (*add)(int num, uint32_t size, void *ctx), void *ctx, uint32_t *free_bytes);
/* 0 deleted, 1 no such file, -1 drive error. The volume is written. */
int capfiles_delete(int num);
/* 0 and the size, 1 no such file, -1 drive error. Stays open until capfiles_close(). */
int capfiles_open(int num, uint32_t *size);
int capfiles_read(uint8_t *p, uint32_t max);   /* bytes read, 0 at the end or on an error */
void capfiles_close(void);
int capfiles_is_open(void);
