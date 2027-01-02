#pragma once
#include <stdint.h>
/* What the network keeps in its page of the internal flash: the instrument's key pair, the public keys of the
   admitted clients and a seed for the random numbers. */
#define NET_CLIENTS 4u                               /* MAX_CLIENTS of the description */
#define NET_KEY     32u
#define NETKEYS_BYTES (4u + 4u + NET_KEY * (3u + NET_CLIENTS) + 4u)

typedef struct {
    uint8_t n;                                       /* admitted clients */
    uint8_t have_pair;                               /* secret and pub are made */
    uint8_t secret[NET_KEY], pub[NET_KEY];
    uint8_t seed[NET_KEY];
    uint8_t client[NET_CLIENTS][NET_KEY];
} netkeys_t;

void netkeys_pack(const netkeys_t *k, uint8_t out[NETKEYS_BYTES]);
/* 0 and an empty record when the bytes are not one ( an erased page, a torn write ). */
int  netkeys_unpack(const uint8_t in[NETKEYS_BYTES], netkeys_t *k);
int  netkeys_admitted(const netkeys_t *k, const uint8_t key[NET_KEY]);
int  netkeys_admit(netkeys_t *k, const uint8_t key[NET_KEY]);   /* 0, or -1: full */
