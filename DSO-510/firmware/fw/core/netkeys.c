#include "netkeys.h"
#include "crc32.h"
#include <string.h>

/* magic, version 1, clients, pair flag, 0; secret, public, seed, clients; CRC32 of all before it */
#define MAGIC "NETK"

void netkeys_pack(const netkeys_t *k, uint8_t out[NETKEYS_BYTES]) {
    memcpy(out, MAGIC, 4);
    out[4] = 1; out[5] = k->n; out[6] = k->have_pair; out[7] = 0;
    uint8_t *p = out + 8;
    memcpy(p, k->secret, NET_KEY); p += NET_KEY;
    memcpy(p, k->pub, NET_KEY);    p += NET_KEY;
    memcpy(p, k->seed, NET_KEY);   p += NET_KEY;
    memcpy(p, k->client, NET_KEY * NET_CLIENTS); p += NET_KEY * NET_CLIENTS;
    uint32_t crc = crc32_add(0, out, (uint32_t)(p - out));
    for (int i = 0; i < 4; i++) p[i] = (uint8_t)(crc >> (8 * i));
}

int netkeys_unpack(const uint8_t in[NETKEYS_BYTES], netkeys_t *k) {
    memset(k, 0, sizeof *k);
    const uint8_t *tail = in + NETKEYS_BYTES - 4;
    uint32_t crc = (uint32_t)tail[0] | (uint32_t)tail[1] << 8 | (uint32_t)tail[2] << 16 | (uint32_t)tail[3] << 24;
    if (memcmp(in, MAGIC, 4) || in[4] != 1 || in[5] > NET_CLIENTS || crc != crc32_add(0, in, NETKEYS_BYTES - 4u)) return 0;
    k->n = in[5];
    k->have_pair = in[6] != 0;
    const uint8_t *p = in + 8;
    memcpy(k->secret, p, NET_KEY); p += NET_KEY;
    memcpy(k->pub, p, NET_KEY);    p += NET_KEY;
    memcpy(k->seed, p, NET_KEY);   p += NET_KEY;
    memcpy(k->client, p, NET_KEY * NET_CLIENTS);
    return 1;
}

int netkeys_admitted(const netkeys_t *k, const uint8_t key[NET_KEY]) {
    for (unsigned i = 0; i < k->n; i++)
        if (!memcmp(k->client[i], key, NET_KEY)) return 1;
    return 0;
}

int netkeys_admit(netkeys_t *k, const uint8_t key[NET_KEY]) {
    if (k->n >= NET_CLIENTS) return -1;
    memcpy(k->client[k->n++], key, NET_KEY);
    return 0;
}
