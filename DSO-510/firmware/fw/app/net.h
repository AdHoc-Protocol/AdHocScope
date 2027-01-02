#pragma once
#include <stdint.h>
#include "adhoc/bytes.h"
/* The network of the instrument: a W5500 module on the SPI, DHCP, and one console at a time on NETWORK_PORT, which
   speaks as the port of the gateway - the byte of Net, Noise IK with an admitted key, then the packs of DSO510Link. */

/* DSO510.Network.Link of the description. */
enum { NET_NO_MODULE, NET_NO_MEMORY, NET_NO_CABLE, NET_CONFIGURING, NET_READY };

void net_init(void);                     /* after spiflash_init() */
void net_poll(void);

uint8_t  net_link(void);
uint32_t net_address(void);              /* 0 - none */
uint8_t  net_clients(void);              /* admitted keys */

int      net_ready(void);                /* a console passed the handshake */
uint32_t net_session(void);              /* another number for every console */
/* Bytes of the console into sink; *broken set when the stream is no more good. */
void     net_receive(adhoc·BytesDst sink, uint8_t *broken);
int      net_transmit(adhoc·BytesSrc source);
void     net_drop(void);                 /* serve it no more: its stream is broken */
/* Another client, or the USB cable, takes the instrument. farewell is called while the console being served is still
   there: what it sends reaches that console; its connection closes once that is out. */
void     net_on_yield(void (*farewell)(void));
void     net_yield(void);
/* The page on the drive is about to be replaced: the browsers taking it are cut off. */
void     net_page_drop(void);

/* A new client: its secret key and the instrument's public key. 0, or -1: NET_CLIENTS are admitted already. */
int      net_pair(uint8_t instrument[32], uint8_t secret[32]);
void     net_unpair(void);               /* forget every client */
