#include "webpage.h"
#include <string.h>

/* The image ( PAGES.md of AdHoc ): 32-bit little-endian words - MAGIC, VERSION, files, slots of the table, what the answers
   take, the length of the bytes; 16 words of each file; a word of each slot; the bytes. Offsets count from the bytes. */
#define MAGIC      0x67506441u                /* "AdPg" */
#define VERSION    1u
#define HEAD       6u
#define WORDS      16u                        /* hash, name from, name to, tag, then at, head end, end of 4 answers */
#define MAX_FILES  64u
#define NAME_MAX_  64u
#define TAG_N      18u                        /* "16 hex digits", quotes and all */

enum { PLAIN = 4, BR = 7, GZIP = 10, UNCHANGED = 13 };

static uint32_t le32(const uint8_t *p) {
    return (uint32_t)p[0] | (uint32_t)p[1] << 8 | (uint32_t)p[2] << 16 | (uint32_t)p[3] << 24;
}

static uint8_t lower(uint8_t c) { return c >= 'A' && c <= 'Z' ? (uint8_t)(c + 32) : c; }

/* needle is in hay[0..n), letters of either case. */
static int holds(const uint8_t *hay, uint32_t n, const char *needle, uint32_t len) {
    for (uint32_t i = 0; len && i + len <= n; i++) {
        uint32_t k = 0;
        while (k < len && lower(hay[i + k]) == lower((uint8_t)needle[k])) k++;
        if (k == len) return 1;
    }
    return 0;
}

typedef struct {
    const uint8_t *accept, *match;            /* the values of Accept-Encoding and If-None-Match */
    uint32_t accept_n, match_n;
} asked_t;

static void header(const uint8_t *line, uint32_t n, const char *name, const uint8_t **value, uint32_t *value_n) {
    uint32_t k = 0;
    while (name[k] && k < n && lower(line[k]) == (uint8_t)name[k]) k++;
    if (name[k]) return;
    *value = line + k;
    *value_n = n - k;
}

/* The name the request asks for, into name ( NAME_MAX_ ): 200, or the error. */
static int target(const uint8_t *request, uint32_t n, uint8_t *name, uint32_t *name_n, asked_t *asked) {
    if (n < 5 || memcmp(request, "GET ", 4)) return 405;
    uint32_t at = 4, len = 0;
    if (request[at] != '/') return 400;
    while (at < n && request[at] != ' ' && request[at] != '?' && request[at] != '#' && request[at] != '\r') {
        if (len >= NAME_MAX_) return 404;
        name[len++] = request[at++];
    }
    while (at < n && request[at] != ' ' && request[at] != '\r') at++;       /* the query */
    if (at >= n || request[at] != ' ') return 400;                          /* no version: not HTTP/1.x */
    if (name[len - 1] == '/') {
        static const char index[] = "index.html";
        if (len + sizeof index - 1 > NAME_MAX_) return 404;
        memcpy(name + len, index, sizeof index - 1);
        len += sizeof index - 1;
    }
    *name_n = len;
    memset(asked, 0, sizeof *asked);
    while (at < n && request[at] != '\n') at++;                             /* the rest of the request line */
    while (++at < n) {
        uint32_t end = at;
        while (end < n && request[end] != '\r' && request[end] != '\n') end++;
        header(request + at, end - at, "accept-encoding:", &asked->accept, &asked->accept_n);
        header(request + at, end - at, "if-none-match:", &asked->match, &asked->match_n);
        at = end;
        while (at < n && request[at] != '\n') at++;
    }
    return 200;
}

int webpage_find(const uint8_t *request, uint32_t n, webpage_read_t read, void *ctx, uint32_t size, webpage_answer_t *out) {
    uint8_t name[NAME_MAX_], seen[NAME_MAX_], words[WORDS * 4u];
    uint32_t name_n = 0;
    asked_t asked;
    int status = target(request, n, name, &name_n, &asked);
    if (status != 200) return status;

    uint8_t head[HEAD * 4u];
    if (size < sizeof head || read(ctx, 0, head, sizeof head)) return WEBPAGE_NO_IMAGE;
    uint32_t files = le32(head + 8), slots = le32(head + 12), length = le32(head + 20);
    if (le32(head) != MAGIC || le32(head + 4) != VERSION || files > MAX_FILES || slots > 4096u) return WEBPAGE_NO_IMAGE;
    uint32_t base = (HEAD + files * WORDS + slots) * 4u;
    if (base > size || length > size - base) return WEBPAGE_NO_IMAGE;

    for (uint32_t i = 0; i < files; i++) {                                  /* a page of a few files: no table needed */
        if (read(ctx, (HEAD + i * WORDS) * 4u, words, sizeof words)) return WEBPAGE_NO_IMAGE;
        uint32_t from = le32(words + 4), to = le32(words + 8), tag = le32(words + 12);
        if (from > to || to > length || tag > length || length - tag < TAG_N) return WEBPAGE_NO_IMAGE;
        if (to - from != name_n) continue;
        if (read(ctx, base + from, seen, name_n)) return WEBPAGE_NO_IMAGE;
        if (memcmp(name, seen, name_n)) continue;

        uint32_t at[4], end[4];                                             /* plain, br, gzip, 304 */
        for (uint32_t k = 0; k < 4; k++) {
            at[k] = le32(words + (PLAIN + k * 3u) * 4u);
            end[k] = le32(words + (PLAIN + k * 3u + 2u) * 4u);
            if (at[k] > end[k] || end[k] > length) return WEBPAGE_NO_IMAGE;
        }
        uint8_t etag[TAG_N];
        if (read(ctx, base + tag, etag, TAG_N)) return WEBPAGE_NO_IMAGE;
        int copy = -1;
        if (holds(asked.match, asked.match_n, (const char *)etag, TAG_N)) copy = (UNCHANGED - PLAIN) / 3;
        else {
            /* the encoded copy the browser takes, else the plain one, else what there is: every browser reads gzip */
            const int plain = 0, br = (BR - PLAIN) / 3, gzip = (GZIP - PLAIN) / 3;
            if (at[br] < end[br] && holds(asked.accept, asked.accept_n, "br", 2)) copy = br;
            else if (at[gzip] < end[gzip] && holds(asked.accept, asked.accept_n, "gzip", 4)) copy = gzip;
            else if (at[plain] < end[plain]) copy = plain;
            else copy = at[gzip] < end[gzip] ? gzip : br;
        }
        if (at[copy] == end[copy]) return WEBPAGE_NO_IMAGE;
        out->at = base + at[copy];
        out->end = base + end[copy];
        return copy == (UNCHANGED - PLAIN) / 3 ? 304 : 200;
    }
    return 404;
}

int webpage_check(const uint8_t *head, uint32_t n) {
    if (n < HEAD * 4u || le32(head) != MAGIC || le32(head + 4) != VERSION) return 0;
    uint32_t files = le32(head + 8), slots = le32(head + 12);
    if (files > MAX_FILES || slots > 4096u) return 0;
    uint32_t base = (HEAD + files * WORDS + slots) * 4u;
    return base <= n && le32(head + 20) == n - base;
}

const char *webpage_error(int status) {
#define EMPTY "Content-Length: 0\r\nConnection: close\r\n\r\n"
    switch (status) {
    case 400: return "HTTP/1.1 400 Bad Request\r\n" EMPTY;
    case 404: return "HTTP/1.1 404 Not Found\r\n" EMPTY;
    case 405: return "HTTP/1.1 405 Method Not Allowed\r\nAllow: GET\r\n" EMPTY;
    case 503: return "HTTP/1.1 503 Service Unavailable\r\nRetry-After: 2\r\n" EMPTY;
    default:
        return "HTTP/1.1 404 Not Found\r\nContent-Type: text/plain; charset=utf-8\r\n"
               "Content-Length: 69\r\nConnection: close\r\n\r\n"
               "No page on this instrument: send DSO510.WEB or copy it to its drive.\n";
    }
}
