#include "test.h"
#include "dhcp.h"
#include <stdint.h>

static const uint8_t mac[6] = {2, 1, 2, 3, 4, 5};

/* A server's message: OFFER 2, ACK 5, NAK 6. */
static uint32_t answer(uint8_t out[300], uint32_t xid, int type, uint32_t yours, uint32_t lease_s) {
    memset(out, 0, 300);
    out[0] = 2; out[1] = 1; out[2] = 6;
    for (int i = 0; i < 4; i++) out[4 + i] = (uint8_t)(xid >> (24 - 8 * i));
    for (int i = 0; i < 4; i++) out[16 + i] = (uint8_t)(yours >> (24 - 8 * i));
    memcpy(out + 28, mac, 6);
    const uint8_t cookie[4] = {99, 130, 83, 99};
    memcpy(out + 236, cookie, 4);
    uint8_t *p = out + 240;
    *p++ = 53; *p++ = 1; *p++ = (uint8_t)type;
    *p++ = 1; *p++ = 4; *p++ = 255; *p++ = 255; *p++ = 255; *p++ = 0;
    *p++ = 3; *p++ = 4; *p++ = 192; *p++ = 168; *p++ = 1; *p++ = 1;
    *p++ = 54; *p++ = 4; *p++ = 192; *p++ = 168; *p++ = 1; *p++ = 2;
    *p++ = 51; *p++ = 4;
    for (int i = 0; i < 4; i++) *p++ = (uint8_t)(lease_s >> (24 - 8 * i));
    *p++ = 255;
    return 300;
}

static int message_type(const uint8_t *m, uint32_t n) {
    for (uint32_t i = 240; i + 2 < n && m[i] != 255; i += 2u + m[i + 1])
        if (m[i] == 53) return m[i + 2];
    return 0;
}

void test_dhcp(void) {
    const uint32_t ip = 0xC0A80132u;          /* 192.168.1.50 */
    dhcp_t d;
    uint8_t out[DHCP_ROOM], in[300];
    uint32_t to, n;

    dhcp_start(&d, mac, 0x12345678u, 1000);
    n = dhcp_poll(&d, 1000, out, &to);
    CHECK(n >= 300 && to == 0xFFFFFFFFu);
    CHECK_EQ(message_type(out, n), 1);                    /* DISCOVER */
    CHECK_EQ(dhcp_poll(&d, 1500, out, &to), 0);           /* not yet again */
    CHECK(dhcp_poll(&d, 2000, out, &to) > 0);             /* no answer: again after 1 s */

    answer(in, 0x99999999u, 2, ip, 100);                  /* somebody else's */
    CHECK_EQ(dhcp_input(&d, in, 300, 2100), 0);
    CHECK_EQ(d.state, DHCP_DISCOVER_STATE);

    answer(in, 0x12345678u, 2, ip, 100);
    CHECK_EQ(dhcp_input(&d, in, 300, 2100), 0);
    n = dhcp_poll(&d, 2100, out, &to);
    CHECK_EQ(message_type(out, n), 3);                    /* REQUEST */
    CHECK(!dhcp_bound(&d));

    answer(in, 0x12345678u, 5, ip, 100);
    CHECK_EQ(dhcp_input(&d, in, 300, 2200), 1);
    CHECK(dhcp_bound(&d));
    CHECK_EQ(d.ip, ip);
    CHECK_EQ(d.mask, 0xFFFFFF00u);
    CHECK_EQ(d.router, 0xC0A80101u);
    CHECK_EQ(dhcp_poll(&d, 2200 + 49999, out, &to), 0);
    n = dhcp_poll(&d, 2200 + 50000, out, &to);            /* half of the lease: renew, to the server */
    CHECK_EQ(message_type(out, n), 3);
    CHECK_EQ(to, 0xC0A80102u);
    CHECK(dhcp_bound(&d));
    CHECK_EQ(out[15], 0x32);                              /* the address we have, in ciaddr */
    CHECK_EQ(dhcp_input(&d, in, 300, 52300), 0);          /* the same address again: nothing changed */

    n = dhcp_poll(&d, 52300 + 100000, out, &to);          /* the lease ran out unanswered */
    CHECK(n > 0);
    n = dhcp_poll(&d, 52300 + 160000, out, &to);
    CHECK(n > 0);

    dhcp_start(&d, mac, 7, 0);                            /* a NAK starts over */
    dhcp_poll(&d, 0, out, &to);
    answer(in, 7, 2, ip, 100);
    dhcp_input(&d, in, 300, 10);
    dhcp_poll(&d, 10, out, &to);
    answer(in, 7, 6, 0, 0);
    CHECK_EQ(dhcp_input(&d, in, 300, 20), 0);
    CHECK_EQ(d.state, DHCP_DISCOVER_STATE);
    CHECK_EQ(dhcp_input(&d, in, 100, 30), 0);             /* cut short */
}
