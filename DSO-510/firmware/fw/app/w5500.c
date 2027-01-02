#include "w5500.h"
#include "w5500_bus.h"
#include <string.h>

/* Block select: common registers, then registers, TX and RX buffer of each socket. */
#define BLK_COMMON     0u
#define BLK_REG(s)     ((uint32_t)(s) * 4u + 1u)
#define BLK_TX(s)      ((uint32_t)(s) * 4u + 2u)
#define BLK_RX(s)      ((uint32_t)(s) * 4u + 3u)

#define MR             0x0000u
#define GAR            0x0001u
#define SUBR           0x0005u
#define SHAR           0x0009u
#define SIPR           0x000Fu
#define RTR            0x0019u
#define PHYCFGR        0x002Eu
#define VERSIONR       0x0039u

#define Sn_MR          0x00u
#define Sn_CR          0x01u
#define Sn_IR          0x02u
#define Sn_SR          0x03u
#define Sn_PORT        0x04u
#define Sn_DIPR        0x0Cu
#define Sn_DPORT       0x10u
#define Sn_RXBUF_SIZE  0x1Eu
#define Sn_TXBUF_SIZE  0x1Fu
#define Sn_TX_FSR      0x20u
#define Sn_TX_WR       0x24u
#define Sn_RX_RSR      0x26u
#define Sn_RX_RD       0x28u
#define Sn_KPALVTR     0x2Fu

#define MODE_TCP       1u
#define MODE_UDP       2u
#define CMD_OPEN       0x01u
#define CMD_LISTEN     0x02u
#define CMD_DISCON     0x08u
#define CMD_CLOSE      0x10u
#define CMD_SEND       0x20u
#define CMD_RECV       0x40u
#define IR_SEND_OK     0x10u
#define IR_TIMEOUT     0x08u

/* A send: the data goes into the buffer by DMA, then the command, then we wait until it is on the wire. */
enum { TX_IDLE, TX_COPY, TX_WIRE };
static uint8_t tx_state[W5_SOCKETS];
static uint16_t tx_end[W5_SOCKETS];            /* the write pointer after the copy */

static void head(uint8_t h[3], uint32_t addr, uint32_t block, int write) {
    h[0] = (uint8_t)(addr >> 8);
    h[1] = (uint8_t)addr;
    h[2] = (uint8_t)((block << 3) | (write ? 4u : 0u));
}
static void wr(uint32_t block, uint32_t addr, const uint8_t *data, uint32_t n) {
    uint8_t h[3];
    head(h, addr, block, 1);
    w5_bus_write(h, data, n);
}
static void rd(uint32_t block, uint32_t addr, uint8_t *data, uint32_t n) {
    uint8_t h[3];
    head(h, addr, block, 0);
    w5_bus_read(h, data, n);
}
static void wr8(uint32_t block, uint32_t addr, uint32_t v) { uint8_t b = (uint8_t)v; wr(block, addr, &b, 1); }
static uint32_t rd8(uint32_t block, uint32_t addr) { uint8_t b = 0; rd(block, addr, &b, 1); return b; }
static void wr16(uint32_t block, uint32_t addr, uint32_t v) { uint8_t b[2] = {(uint8_t)(v >> 8), (uint8_t)v}; wr(block, addr, b, 2); }
static uint32_t rd16(uint32_t block, uint32_t addr) { uint8_t b[2] = {0, 0}; rd(block, addr, b, 2); return (uint32_t)b[0] << 8 | b[1]; }
static void wr32(uint32_t block, uint32_t addr, uint32_t v) {
    uint8_t b[4] = {(uint8_t)(v >> 24), (uint8_t)(v >> 16), (uint8_t)(v >> 8), (uint8_t)v};
    wr(block, addr, b, 4);
}

/* The free size and the received size change under the reading: read until two readings agree. */
static uint32_t rd16_stable(uint32_t block, uint32_t addr) {
    uint32_t v = rd16(block, addr);
    for (int i = 0; i < 8; i++) {
        uint32_t again = rd16(block, addr);
        if (again == v) break;
        v = again;
    }
    return v;
}

/* A command is taken when the register reads 0 again. */
static void command(int s, uint32_t cmd) {
    wr8(BLK_REG(s), Sn_CR, cmd);
    for (int i = 0; i < 1000 && rd8(BLK_REG(s), Sn_CR); i++) { }
}

int w5_probe(void) { return rd8(BLK_COMMON, VERSIONR) == 0x04u; }

void w5_init(const uint8_t mac[6], const uint8_t tx_kb[4], const uint8_t rx_kb[4]) {
    wr8(BLK_COMMON, MR, 0x80u);
    for (int i = 0; i < 1000 && (rd8(BLK_COMMON, MR) & 0x80u); i++) { }
    wr(BLK_COMMON, SHAR, mac, 6);
    wr16(BLK_COMMON, RTR, 2000);                       /* retransmit after 200 ms, 8 times */
    for (int s = 0; s < W5_SOCKETS; s++) {
        wr8(BLK_REG(s), Sn_TXBUF_SIZE, s < 4 ? tx_kb[s] : 0u);
        wr8(BLK_REG(s), Sn_RXBUF_SIZE, s < 4 ? rx_kb[s] : 0u);
    }
    memset(tx_state, TX_IDLE, sizeof tx_state);
}

int w5_link(void) { return (int)(rd8(BLK_COMMON, PHYCFGR) & 1u); }

void w5_address(uint32_t ip, uint32_t mask, uint32_t router) {
    wr32(BLK_COMMON, GAR, router);
    wr32(BLK_COMMON, SUBR, mask);
    wr32(BLK_COMMON, SIPR, ip);
}

static void open_socket(int s, uint32_t mode, uint16_t port) {
    w5_close(s);
    wr8(BLK_REG(s), Sn_MR, mode);
    wr16(BLK_REG(s), Sn_PORT, port);
    command(s, CMD_OPEN);
}

void w5_listen(int s, uint16_t port) {
    open_socket(s, MODE_TCP, port);
    wr8(BLK_REG(s), Sn_KPALVTR, 2);                    /* in units of 5 s: a vanished client is noticed */
    command(s, CMD_LISTEN);
}

void w5_udp(int s, uint16_t port) { open_socket(s, MODE_UDP, port); }

uint8_t w5_state(int s) { return (uint8_t)rd8(BLK_REG(s), Sn_SR); }

void w5_close(int s) {
    while (w5_bus_busy()) { }
    command(s, CMD_CLOSE);
    wr8(BLK_REG(s), Sn_IR, 0xFFu);
    tx_state[s] = TX_IDLE;
}

void w5_peer_gone(int s) { command(s, CMD_DISCON); }

uint32_t w5_rx_size(int s) { return rd16_stable(BLK_REG(s), Sn_RX_RSR); }

uint32_t w5_recv(int s, uint8_t *dst, uint32_t room) {
    uint32_t n = w5_rx_size(s);
    if (n > room) n = room;
    if (!n) return 0;
    uint32_t at = rd16(BLK_REG(s), Sn_RX_RD);
    rd(BLK_RX(s), at, dst, n);                         /* the module wraps the address in its ring */
    wr16(BLK_REG(s), Sn_RX_RD, at + n);
    command(s, CMD_RECV);
    return n;
}

int w5_sending(int s) { return tx_state[s] != TX_IDLE; }

uint32_t w5_send_room(int s) { return tx_state[s] == TX_IDLE ? rd16_stable(BLK_REG(s), Sn_TX_FSR) : 0; }

void w5_send(int s, const uint8_t *data, uint32_t n) {
    uint8_t h[3];
    uint32_t at = rd16(BLK_REG(s), Sn_TX_WR);
    tx_end[s] = (uint16_t)(at + n);
    tx_state[s] = TX_COPY;
    head(h, at, BLK_TX(s), 1);
    w5_bus_write_async(h, data, n);
}

void w5_task(void) {
    for (int s = 0; s < W5_SOCKETS; s++) {
        if (tx_state[s] == TX_COPY) {
            if (w5_bus_busy()) continue;
            wr16(BLK_REG(s), Sn_TX_WR, tx_end[s]);
            wr8(BLK_REG(s), Sn_IR, IR_SEND_OK | IR_TIMEOUT);
            command(s, CMD_SEND);
            tx_state[s] = TX_WIRE;
        }
        if (tx_state[s] == TX_WIRE) {
            uint32_t ir = rd8(BLK_REG(s), Sn_IR);
            if (ir & (IR_SEND_OK | IR_TIMEOUT)) {
                wr8(BLK_REG(s), Sn_IR, IR_SEND_OK | IR_TIMEOUT);
                tx_state[s] = TX_IDLE;
            } else if (rd8(BLK_REG(s), Sn_SR) == W5_CLOSED) tx_state[s] = TX_IDLE;
        }
    }
}

void w5_udp_send(int s, uint32_t ip, uint16_t port, const uint8_t *data, uint32_t n) {
    wr32(BLK_REG(s), Sn_DIPR, ip);
    wr16(BLK_REG(s), Sn_DPORT, port);
    for (int i = 0; i < 10000 && tx_state[s] != TX_IDLE; i++) w5_task();
    if (w5_send_room(s) < n) return;
    w5_send(s, data, n);
    while (w5_bus_busy()) { }                          /* the caller's buffer may be reused at once */
    w5_task();
}

uint32_t w5_udp_recv(int s, uint32_t *ip, uint16_t *port, uint8_t *dst, uint32_t room) {
    if (w5_rx_size(s) < 8) return 0;
    uint8_t h[8];
    uint32_t at = rd16(BLK_REG(s), Sn_RX_RD);
    rd(BLK_RX(s), at, h, 8);                           /* sender address, port and length of the datagram */
    *ip = (uint32_t)h[0] << 24 | (uint32_t)h[1] << 16 | (uint32_t)h[2] << 8 | h[3];
    *port = (uint16_t)(h[4] << 8 | h[5]);
    uint32_t len = (uint32_t)h[6] << 8 | h[7];
    uint32_t n = len < room ? len : room;
    if (n) rd(BLK_RX(s), (at + 8u) & 0xFFFFu, dst, n);
    wr16(BLK_REG(s), Sn_RX_RD, at + 8u + len);
    command(s, CMD_RECV);
    return n;
}
