#include "test.h"
#include "webpage.h"
#include "webpage_fixture.h"
#include <stdlib.h>

static int image_read(void *ctx, uint32_t at, uint8_t *dst, uint32_t n) {
    const uint32_t size = *(const uint32_t *)ctx;
    if (at > size || n > size - at) return -1;
    memcpy(dst, webpage_fixture + at, n);
    return 0;
}

static uint32_t size = sizeof webpage_fixture;
static webpage_answer_t answer;

static int ask(const char *request) {
    memset(&answer, 0, sizeof answer);
    return webpage_find((const uint8_t *)request, (uint32_t)strlen(request), image_read, &size, size, &answer);
}

/* The answer holds the bytes of text ( the head lines are text ). */
static int says(const char *text) {
    uint32_t n = (uint32_t)strlen(text);
    for (uint32_t i = answer.at; i + n <= answer.end; i++)
        if (!memcmp(webpage_fixture + i, text, n)) return 1;
    return 0;
}

static void check_images(void) {
    uint32_t n = sizeof webpage_fixture;
    CHECK(webpage_check(webpage_fixture, n));
    CHECK(!webpage_check(webpage_fixture, n - 1));         /* cut short */
    CHECK(!webpage_check(webpage_fixture, 23));            /* no header */
    static uint8_t broken[sizeof webpage_fixture + 1];
    memcpy(broken, webpage_fixture, n);
    CHECK(!webpage_check(broken, n + 1));                  /* a byte too many */
    broken[0] ^= 1;                                        /* not the image of pages */
    CHECK(!webpage_check(broken, n));
}

void test_webpage(void) {
    check_images();
    CHECK_EQ(ask("GET / HTTP/1.1\r\nHost: x\r\nAccept-Encoding: gzip, deflate\r\n\r\n"), 200);
    CHECK(says("HTTP/1.1 200 OK\r\nContent-Type: text/html"));
    CHECK(says("Content-Encoding: gzip\r\n"));
    CHECK(says("Connection: close\r\n"));
    CHECK_EQ(webpage_fixture[answer.at], 'H');

    char tag[19] = {0};                                    /* the ETag the answer gave */
    for (uint32_t i = answer.at; i + 24 < answer.end; i++)
        if (!memcmp(webpage_fixture + i, "ETag: ", 6)) { memcpy(tag, webpage_fixture + i + 6, 18); break; }
    CHECK_EQ(tag[0], '"');
    CHECK_EQ(tag[17], '"');

    char again[160];
    snprintf(again, sizeof again, "GET /index.html?x=1 HTTP/1.1\r\nif-none-match: %s\r\n\r\n", tag);
    CHECK_EQ(ask(again), 304);
    CHECK(says("304 Not Modified"));

    CHECK_EQ(ask("GET / HTTP/1.1\r\n\r\n"), 200);          /* a page kept only encoded goes to anyone */
    CHECK(says("Content-Encoding: gzip\r\n"));
    CHECK_EQ(ask("GET /a.txt HTTP/1.1\r\nAccept-Encoding: gzip\r\n\r\n"), 200);
    CHECK(says("plain only"));
    CHECK(!says("Content-Encoding"));

    CHECK_EQ(ask("GET /nothing HTTP/1.1\r\n\r\n"), 404);
    CHECK_EQ(ask("GET /../index.html HTTP/1.1\r\n\r\n"), 404);
    CHECK_EQ(ask("POST / HTTP/1.1\r\n\r\n"), 405);
    CHECK_EQ(ask("GET x HTTP/1.1\r\n\r\n"), 400);
    CHECK_EQ(ask("GET /\r\n\r\n"), 400);

    size = 100;                                            /* a file cut short */
    CHECK_EQ(ask("GET / HTTP/1.1\r\n\r\n"), WEBPAGE_NO_IMAGE);
    size = 10;
    CHECK_EQ(ask("GET / HTTP/1.1\r\n\r\n"), WEBPAGE_NO_IMAGE);
    size = sizeof webpage_fixture;

    const char *none = webpage_error(WEBPAGE_NO_IMAGE);    /* its Content-Length is its body */
    const char *body = strstr(none, "\r\n\r\n") + 4;
    CHECK_EQ((int)strlen(body), atoi(strstr(none, "Content-Length: ") + 16));
}
