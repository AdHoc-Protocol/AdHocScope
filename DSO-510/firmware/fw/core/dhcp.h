#pragma once
#include <stdint.h>
/* DHCP client ( RFC 2131 ): the messages and the states, no sockets. The caller sends what dhcp_poll() makes to UDP
   port 67 and gives it what arrives on port 68. Addresses are uint32 with the first octet in the high byte. */

enum { DHCP_DISCOVER_STATE, DHCP_REQUEST_STATE, DHCP_BOUND_STATE, DHCP_RENEW_STATE };

typedef struct {
    uint8_t  state, mac[6], tries;
    uint32_t xid;
    uint32_t ip, mask, router, server;
    uint32_t next_ms;             /* when to send again, or to renew */
    uint32_t expire_ms;           /* when the lease ends */
    uint32_t lease_s;
} dhcp_t;

#define DHCP_ROOM 320u            /* the longest message dhcp_poll() makes */

void dhcp_start(dhcp_t *d, const uint8_t mac[6], uint32_t xid, uint32_t now_ms);
/* The message due now: its length, and where to send it ( 0xFFFFFFFF - broadcast ); 0 - nothing now. */
uint32_t dhcp_poll(dhcp_t *d, uint32_t now_ms, uint8_t out[DHCP_ROOM], uint32_t *to);
/* 1 when the address changed. */
int  dhcp_input(dhcp_t *d, const uint8_t *msg, uint32_t n, uint32_t now_ms);
int  dhcp_bound(const dhcp_t *d);
