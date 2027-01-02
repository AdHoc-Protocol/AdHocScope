#include "dhcp.h"
#include <string.h>

enum { MSG_DISCOVER = 1, MSG_OFFER = 2, MSG_REQUEST = 3, MSG_ACK = 5, MSG_NAK = 6 };
enum { OPT_MASK = 1, OPT_ROUTER = 3, OPT_HOSTNAME = 12, OPT_REQUESTED = 50, OPT_LEASE = 51, OPT_TYPE = 53, OPT_SERVER = 54,
       OPT_PARAMS = 55, OPT_CLIENT_ID = 61, OPT_END = 255 };

#define FIXED 236u                /* up to the magic cookie */

static void put32(uint8_t *p, uint32_t v) { p[0] = (uint8_t)(v >> 24); p[1] = (uint8_t)(v >> 16); p[2] = (uint8_t)(v >> 8); p[3] = (uint8_t)v; }
static uint32_t get32(const uint8_t *p) { return (uint32_t)p[0] << 24 | (uint32_t)p[1] << 16 | (uint32_t)p[2] << 8 | p[3]; }

static void restart(dhcp_t *d, uint32_t now_ms) {
    d->state = DHCP_DISCOVER_STATE;
    d->ip = d->mask = d->router = d->server = 0;
    d->tries = 0;
    d->next_ms = now_ms;
}

void dhcp_start(dhcp_t *d, const uint8_t mac[6], uint32_t xid, uint32_t now_ms) {
    memset(d, 0, sizeof *d);
    memcpy(d->mac, mac, 6);
    d->xid = xid;
    restart(d, now_ms);
}

static uint8_t *option(uint8_t *p, int code, const void *value, uint32_t n) {
    *p++ = (uint8_t)code;
    *p++ = (uint8_t)n;
    memcpy(p, value, n);
    return p + n;
}

static uint32_t build(dhcp_t *d, uint8_t out[DHCP_ROOM], int type) {
    memset(out, 0, DHCP_ROOM);
    out[0] = 1; out[1] = 1; out[2] = 6;                   /* request, Ethernet, 6 bytes of hardware address */
    put32(out + 4, d->xid);
    if (d->state == DHCP_RENEW_STATE) put32(out + 12, d->ip);
    else out[10] = 0x80;                                  /* answer by broadcast: we have no address yet */
    memcpy(out + 28, d->mac, 6);
    put32(out + FIXED, 0x63825363u);
    uint8_t *p = out + FIXED + 4;
    uint8_t t = (uint8_t)type, id[7], v[4];
    p = option(p, OPT_TYPE, &t, 1);
    id[0] = 1; memcpy(id + 1, d->mac, 6);
    p = option(p, OPT_CLIENT_ID, id, 7);
    p = option(p, OPT_HOSTNAME, "dso510", 6);
    if (type == MSG_REQUEST && d->state == DHCP_REQUEST_STATE) {
        put32(v, d->ip);     p = option(p, OPT_REQUESTED, v, 4);
        put32(v, d->server); p = option(p, OPT_SERVER, v, 4);
    }
    static const uint8_t params[] = {OPT_MASK, OPT_ROUTER, OPT_LEASE};
    p = option(p, OPT_PARAMS, params, sizeof params);
    *p++ = OPT_END;
    return (uint32_t)(p - out) < 300u ? 300u : (uint32_t)(p - out);   /* BOOTP asks at least 300 */
}

static int due(uint32_t now, uint32_t at) { return (int32_t)(now - at) >= 0; }

uint32_t dhcp_poll(dhcp_t *d, uint32_t now_ms, uint8_t out[DHCP_ROOM], uint32_t *to) {
    if (d->state == DHCP_BOUND_STATE) {
        if (!due(now_ms, d->next_ms)) return 0;
        d->state = DHCP_RENEW_STATE;
        d->tries = 0;
    }
    if (d->state == DHCP_RENEW_STATE && d->lease_s && due(now_ms, d->expire_ms)) restart(d, now_ms);
    if (!due(now_ms, d->next_ms)) return 0;
    if (d->state == DHCP_REQUEST_STATE && d->tries >= 4) restart(d, now_ms);
    uint32_t wait = 1000u << (d->tries < 5 ? d->tries : 5);
    d->next_ms = now_ms + wait;
    if (d->tries < 255) d->tries++;
    *to = d->state == DHCP_RENEW_STATE && d->tries <= 3 ? d->server : 0xFFFFFFFFu;
    return build(d, out, d->state == DHCP_DISCOVER_STATE ? MSG_DISCOVER : MSG_REQUEST);
}

int dhcp_input(dhcp_t *d, const uint8_t *m, uint32_t n, uint32_t now_ms) {
    if (n < FIXED + 4 || m[0] != 2 || get32(m + 4) != d->xid || memcmp(m + 28, d->mac, 6) || get32(m + FIXED) != 0x63825363u) return 0;
    uint32_t type = 0, mask = 0, router = 0, server = 0, lease = 0;
    for (uint32_t i = FIXED + 4; i < n && m[i] != OPT_END; ) {
        if (m[i] == 0) { i++; continue; }
        if (i + 2 > n || i + 2 + m[i + 1] > n) break;
        const uint8_t *v = m + i + 2;
        uint32_t len = m[i + 1];
        switch (m[i]) {
        case OPT_TYPE: if (len >= 1) type = v[0]; break;
        case OPT_MASK: if (len >= 4) mask = get32(v); break;
        case OPT_ROUTER: if (len >= 4) router = get32(v); break;
        case OPT_SERVER: if (len >= 4) server = get32(v); break;
        case OPT_LEASE: if (len >= 4) lease = get32(v); break;
        }
        i += 2 + len;
    }
    uint32_t yours = get32(m + 16);
    if (type == MSG_OFFER && d->state == DHCP_DISCOVER_STATE && yours) {
        d->ip = yours;
        d->server = server;
        d->state = DHCP_REQUEST_STATE;
        d->tries = 0;
        d->next_ms = now_ms;
        return 0;
    }
    if (type == MSG_NAK && (d->state == DHCP_REQUEST_STATE || d->state == DHCP_RENEW_STATE)) {
        int had = d->state == DHCP_RENEW_STATE;
        restart(d, now_ms);
        return had;
    }
    if (type == MSG_ACK && (d->state == DHCP_REQUEST_STATE || d->state == DHCP_RENEW_STATE) && yours) {
        int changed = d->state == DHCP_REQUEST_STATE || d->ip != yours;
        d->ip = yours;
        d->mask = mask ? mask : d->mask;
        d->router = router ? router : d->router;
        d->server = server ? server : d->server;
        if (lease > 2000000u) lease = 2000000u;            /* the clock counts milliseconds in 32 bits */
        d->lease_s = lease;
        d->state = DHCP_BOUND_STATE;
        d->next_ms = now_ms + (lease ? lease : 3600u) * 500u;   /* renew at half of the lease */
        d->expire_ms = now_ms + lease * 1000u;
        return changed;
    }
    return 0;
}

int dhcp_bound(const dhcp_t *d) { return d->state == DHCP_BOUND_STATE || d->state == DHCP_RENEW_STATE; }
