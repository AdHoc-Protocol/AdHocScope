#include "test.h"
#include "netkeys.h"

void test_netkeys(void) {
    netkeys_t k, r;
    uint8_t page[NETKEYS_BYTES], key[NET_KEY];
    memset(&k, 0, sizeof k);
    k.have_pair = 1;
    memset(k.secret, 0x11, NET_KEY);
    memset(k.pub, 0x22, NET_KEY);
    memset(k.seed, 0x33, NET_KEY);
    for (unsigned i = 0; i < NET_CLIENTS; i++) {
        memset(key, (int)(0x40 + i), NET_KEY);
        CHECK_EQ(netkeys_admit(&k, key), 0);
    }
    CHECK_EQ(netkeys_admit(&k, key), -1);                 /* full */
    CHECK(netkeys_admitted(&k, key));
    memset(key, 0x55, NET_KEY);
    CHECK(!netkeys_admitted(&k, key));

    netkeys_pack(&k, page);
    CHECK_EQ(netkeys_unpack(page, &r), 1);
    CHECK_EQ(memcmp(&k, &r, sizeof k), 0);

    page[50] ^= 1;                                        /* a torn write: nothing is taken from it */
    CHECK_EQ(netkeys_unpack(page, &r), 0);
    CHECK_EQ(r.n, 0);
    CHECK_EQ(r.have_pair, 0);

    memset(page, 0xFF, sizeof page);                      /* an erased page */
    CHECK_EQ(netkeys_unpack(page, &r), 0);
}
