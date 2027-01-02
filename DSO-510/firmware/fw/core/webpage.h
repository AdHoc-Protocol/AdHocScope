#pragma once
#include <stdint.h>

/* The page of the network port: what a browser asks for and where the answer lies in the image of the page ( "AdPg", what
   Pages.image of the AdHoc runtime writes: every answer - its head and its body - is made by the build ). The image is read
   where it lies, piece by piece: nothing of it is kept. */

typedef int (*webpage_read_t)(void *ctx, uint32_t at, uint8_t *dst, uint32_t n);   /* 0 ok */

typedef struct { uint32_t at, end; } webpage_answer_t;                              /* the bytes of the image to send */

#define WEBPAGE_NO_IMAGE (-1)   /* no image, or not one, or it cannot be read */

/* request: the head of an HTTP request with its empty line; size: the bytes of the image.
   200 or 304 - out is set; 400, 404, 405 or WEBPAGE_NO_IMAGE - there is nothing of the image to send. */
int webpage_find(const uint8_t *request, uint32_t n, webpage_read_t read, void *ctx, uint32_t size, webpage_answer_t *out);

/* head holds the first WEBPAGE_HEAD bytes of what is n bytes long ( fewer, when n is less ): 1 - one whole image. */
#define WEBPAGE_HEAD 24u
int webpage_check(const uint8_t *head, uint32_t n);

/* A whole answer of its own for what webpage_find gave but 200 and 304, and for 503: the drive is busy. */
const char *webpage_error(int status);
