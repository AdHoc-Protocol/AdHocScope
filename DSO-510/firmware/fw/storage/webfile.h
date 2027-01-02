#pragma once
#include <stdint.h>

/* DSO510.WEB on the drive: the page of the network port ( core/webpage.h ). Its place in the flash is found once per
   request; then it is read there without the file system, so a browser taking it holds nothing of the volume. */

#define WEBFILE_NAME     "DSO510.WEB"
#define WEBFILE_CLUSTERS 1280u                /* the whole drive with clusters of one sector: 2.5 KB of RAM */

/* 0 - the file is found, its size; -1 - no file, a longer one, a drive error, or a new one is coming in. Mounts the
   volume for the time of the call: nothing else may hold it ( capfiles_is_open ). */
int webfile_open(uint32_t *size);
int webfile_read(void *ctx, uint32_t at, uint8_t *dst, uint32_t n);   /* 0 ok; a webpage_read_t */

/* A new page is written beside the one that is there ( WEBFILE_NEW ) as its bytes arrive, and takes its place once
   it is whole. From webfile_create() to webfile_commit() or webfile_abort() the volume is held. */
#define WEBFILE_NEW  "DSO510.NEW"
#define WEBFILE_FULL 1
#define WEBFILE_BAD  2
int webfile_create(void);                      /* 0, or -1 on a drive error */
/* The next bytes. 0, WEBFILE_FULL, or -1 on a drive error; after a failure nothing is held and the old page stays. */
int webfile_append(const uint8_t *bytes, uint32_t n);
/* 0 - the page is the new one; WEBFILE_BAD - what arrived has another CRC-32 or is no image ( the old one stays ),
   or -1 on a drive error. */
int webfile_commit(uint32_t crc32);
void webfile_abort(void);                      /* drops the new one; nothing when none is coming in */
int webfile_receiving(void);
/* The volume is taken: a capture is being read from it, or a page written. */
int volume_held(void);
