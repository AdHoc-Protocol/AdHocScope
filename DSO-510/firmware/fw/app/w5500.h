#pragma once
#include <stdint.h>
/* The WIZnet W5500: TCP/IP in the module, we move the bytes of its sockets over SPI ( w5500_bus.h ). */

#define W5_SOCKETS 8
/* Socket states ( Sn_SR ). */
#define W5_CLOSED      0x00u
#define W5_INIT        0x13u
#define W5_LISTEN      0x14u
#define W5_ESTABLISHED 0x17u
#define W5_CLOSE_WAIT  0x1Cu
#define W5_UDP         0x22u

int  w5_probe(void);                                   /* 1: a W5500 answers */
/* Software reset, the MAC address, the buffer sizes in KB of the sockets ( each 0,1,2,4,8,16; sums up to 16 ). */
void w5_init(const uint8_t mac[6], const uint8_t tx_kb[4], const uint8_t rx_kb[4]);
int  w5_link(void);                                    /* 1: the cable is in and the link is up */
void w5_address(uint32_t ip, uint32_t mask, uint32_t router);

void w5_listen(int s, uint16_t port);                  /* TCP, waiting for a client; keep-alive 10 s */
void w5_udp(int s, uint16_t port);
uint8_t w5_state(int s);
void w5_close(int s);
void w5_peer_gone(int s);                              /* answer the peer's FIN */

uint32_t w5_rx_size(int s);                            /* bytes waiting */
uint32_t w5_recv(int s, uint8_t *dst, uint32_t room);
/* Room for a send of socket s now; 0 while the previous one is not out. */
uint32_t w5_send_room(int s);
/* Starts sending data[0..n), n <= w5_send_room(s): data stays untouched until w5_sending(s) is 0. */
void w5_send(int s, const uint8_t *data, uint32_t n);
int  w5_sending(int s);
void w5_task(void);                                    /* drives the sends to their end */

void w5_udp_send(int s, uint32_t ip, uint16_t port, const uint8_t *data, uint32_t n);
/* One datagram: its bytes ( the rest of a longer one is dropped ) and sender; 0 - none. */
uint32_t w5_udp_recv(int s, uint32_t *ip, uint16_t *port, uint8_t *dst, uint32_t room);
