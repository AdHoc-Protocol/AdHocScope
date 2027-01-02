/* The W5500 module of the virtual instrument: the chip behind common/w5500_bus.h, on the sockets of the PC.
   The firmware's own driver ( app/w5500.c ) reads and writes its registers and buffers, as on the board.

   DSO_NET=port   the module is there and its TCP port is served on 127.0.0.1:port ( the instrument's 8510 ).
   Without it there is no module, as on an unmodified instrument. A DHCP server answers with 127.0.0.1. */
#include "pc.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "w5500_bus.h"
#include "update.h"

#define SOCKETS 4
#define RING    16384u

typedef struct {
    uint8_t reg[0x30];
    uint8_t tx[RING], rx[RING];
    uint16_t tx_rd, tx_wr, rx_rd, rx_wr, sent_to;   /* sent_to: how far a SEND goes */
    SOCKET s;
    int sending;
} sock_t;

static sock_t socks[SOCKETS];
static uint8_t common[0x40];
static SOCKET listener = INVALID_SOCKET;
static int net_port;
static uint32_t moved;                               /* ms: when bytes last went in or out */

static uint32_t ticks(void) { return (uint32_t)(pc_microseconds() / 1000u); }
int sim_net_busy(void) { return net_port != 0 && ticks() - moved < 50; }

static int present(void) {
    static int asked;
    if (!asked) {
        asked = 1;
        const char *p = getenv("DSO_NET");
        net_port = p ? atoi(p) : 0;
    }
    return net_port != 0;
}

static uint32_t size_of(const sock_t *k, int at) { return (uint32_t)k->reg[at] * 1024u; }
#define RXSIZE(k) size_of(k, 0x1E)
#define TXSIZE(k) size_of(k, 0x1F)

/* As the chip: with no socket in LISTEN a connection to the port is refused. */
static void close_unwanted_listener(void) {
    if (listener == INVALID_SOCKET) return;
    for (int s = 0; s < SOCKETS; s++)
        if (socks[s].reg[3] == 0x14) return;
    closesocket(listener);
    listener = INVALID_SOCKET;
}

static void drop(sock_t *k) {
    if (k->s != INVALID_SOCKET) closesocket(k->s);
    k->s = INVALID_SOCKET;
    k->reg[3] = 0;                                   /* SOCK_CLOSED */
    k->sending = 0;
    k->tx_rd = k->tx_wr = k->rx_rd = k->rx_wr = 0;
    close_unwanted_listener();
}

static void rx_put(sock_t *k, const uint8_t *p, uint32_t n) {
    for (uint32_t i = 0; i < n; i++) k->rx[(uint16_t)(k->rx_wr + i) % RXSIZE(k)] = p[i];
    k->rx_wr = (uint16_t)(k->rx_wr + n);
}

static uint32_t rx_free(const sock_t *k) { return RXSIZE(k) - (uint16_t)(k->rx_wr - k->rx_rd); }

/* The DHCP server: an OFFER for a DISCOVER, an ACK for a REQUEST. */
static void dhcp_answer(sock_t *k, const uint8_t *q, uint32_t n) {
    if (n < 244 || q[0] != 1) return;
    int type = 0;
    for (uint32_t i = 240; i + 2 < n && q[i] != 255; i += 2u + q[i + 1])
        if (q[i] == 53) type = q[i + 2];
    if (type != 1 && type != 3) return;
    static const uint8_t options[] = {53, 1, 0, 1, 4, 255, 0, 0, 0, 3, 4, 127, 0, 0, 1, 54, 4, 127, 0, 0, 1,
                                      51, 4, 0, 1, 81, 128, 255};
    uint8_t a[240 + sizeof options];
    memcpy(a, q, 240);
    a[0] = 2;
    a[16] = 127; a[17] = 0; a[18] = 0; a[19] = 1;    /* the address of this PC: where the port is served */
    memcpy(a + 240, options, sizeof options);
    a[242] = (uint8_t)(type == 1 ? 2 : 5);
    const uint8_t head[8] = {127, 0, 0, 1, 0, 67, (uint8_t)(sizeof a >> 8), (uint8_t)sizeof a};
    if (rx_free(k) < sizeof head + sizeof a) return;
    rx_put(k, head, sizeof head);
    rx_put(k, a, sizeof a);
}

static void flush_send(sock_t *k) {
    while (k->sending) {
        uint16_t left = (uint16_t)(k->sent_to - k->tx_rd);
        if (!left) { k->sending = 0; k->reg[2] |= 0x10; return; }        /* SEND_OK */
        uint32_t at = k->tx_rd % TXSIZE(k);
        uint32_t n = TXSIZE(k) - at;
        if (n > left) n = left;
        int r = send(k->s, (const char *)k->tx + at, (int)n, PC_NOSIGNAL);
        if (r > 0) { k->tx_rd = (uint16_t)(k->tx_rd + r); moved = ticks(); continue; }
        if (r < 0 && pc_would_block()) return;
        drop(k);
        return;
    }
}

/* What the chip does on its own between the accesses of the firmware. */
static void progress(sock_t *k) {
    if (k->reg[3] == 0x14) {                                             /* LISTEN */
        SOCKET c = accept(listener, NULL, NULL);
        if (c == INVALID_SOCKET) return;
        pc_nonblocking(c);
        k->s = c;
        k->reg[3] = 0x17;
        close_unwanted_listener();
        return;
    }
    if (k->reg[3] != 0x17) return;
    flush_send(k);
    while (k->reg[3] == 0x17 && rx_free(k)) {
        uint8_t b[2048];
        uint32_t room = rx_free(k);
        int r = recv(k->s, (char *)b, (int)(room < sizeof b ? room : sizeof b), 0);
        if (r > 0) { rx_put(k, b, (uint32_t)r); moved = ticks(); continue; }
        if (r < 0 && pc_would_block()) return;
        k->reg[3] = 0x1C;                                                /* CLOSE_WAIT */
    }
}

static void command(sock_t *k, uint8_t cmd) {
    uint32_t mode = k->reg[0] & 0x0Fu;
    switch (cmd) {
    case 0x01:                                                           /* OPEN */
        drop(k);
        k->reg[3] = mode == 1 ? 0x13 : mode == 2 ? 0x22 : 0;
        break;
    case 0x02: {                                                         /* LISTEN */
        if (k->reg[3] != 0x13) break;
        if (listener == INVALID_SOCKET) {
            listener = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
            pc_reusable(listener);
            struct sockaddr_in a = {0};
            a.sin_family = AF_INET;
            a.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
            a.sin_port = htons((uint16_t)net_port);
            if (bind(listener, (struct sockaddr *)&a, sizeof a) || listen(listener, 2)) {
                printf("network port %d is busy\n", net_port);
                exit(1);
            }
            pc_nonblocking(listener);
            static int told;
            if (!told) { told = 1; printf("virtual W5500 on 127.0.0.1:%d\n", net_port); fflush(stdout); }
        }
        k->reg[3] = 0x14;
        break;
    }
    case 0x08: case 0x10: drop(k); break;                                /* DISCON, CLOSE */
    case 0x20:                                                           /* SEND */
        if (k->reg[3] == 0x22) {
            uint8_t b[1500];
            uint32_t n = 0;
            while (k->tx_rd != k->tx_wr && n < sizeof b) b[n++] = k->tx[k->tx_rd++ % TXSIZE(k)];
            if ((k->reg[0x10] << 8 | k->reg[0x11]) == 67) dhcp_answer(k, b, n);
            k->reg[2] |= 0x10;
        } else if (k->reg[3] == 0x17) {
            k->sent_to = k->tx_wr;
            k->sending = 1;
            flush_send(k);
        }
        break;
    case 0x40: break;                                                    /* RECV: RX_RD is already written */
    }
}

static uint8_t read_reg(sock_t *k, uint32_t a) {
    uint16_t v;
    switch (a & ~1u) {
    case 0x20: v = (uint16_t)(TXSIZE(k) - (uint16_t)(k->tx_wr - k->tx_rd)); break;    /* TX_FSR */
    case 0x22: v = k->tx_rd; break;
    case 0x24: v = k->tx_wr; break;
    case 0x26: v = (uint16_t)(k->rx_wr - k->rx_rd); break;                            /* RX_RSR */
    case 0x28: v = k->rx_rd; break;
    default: return a < sizeof k->reg ? k->reg[a] : 0;
    }
    return (uint8_t)(a & 1u ? v : v >> 8);
}

static void write_reg(sock_t *k, uint32_t a, uint8_t b) {
    if (a == 1) { command(k, b); return; }
    if (a == 2) { k->reg[2] &= (uint8_t)~b; return; }                    /* IR: writing 1 clears */
    if (a == 0x24) { k->tx_wr = (uint16_t)((k->tx_wr & 0x00FFu) | b << 8); return; }
    if (a == 0x25) { k->tx_wr = (uint16_t)((k->tx_wr & 0xFF00u) | b); return; }
    if (a == 0x28) { k->rx_rd = (uint16_t)((k->rx_rd & 0x00FFu) | b << 8); return; }
    if (a == 0x29) { k->rx_rd = (uint16_t)((k->rx_rd & 0xFF00u) | b); return; }
    if (a < sizeof k->reg && a != 3) k->reg[a] = b;
}

static void access_frame(const uint8_t hdr[3], uint8_t *read, const uint8_t *write, uint32_t n) {
    if (!present()) {
        if (read) memset(read, 0, n);
        return;
    }
    uint32_t addr = (uint32_t)hdr[0] << 8 | hdr[1], block = hdr[2] >> 3;
    if (block == 0) {
        for (uint32_t i = 0; i < n; i++) {
            uint32_t a = addr + i;
            if (write) {
                if (a == 0 && (write[i] & 0x80u)) {                      /* software reset */
                    for (int s = 0; s < SOCKETS; s++) { drop(&socks[s]); memset(socks[s].reg, 0, sizeof socks[s].reg); }
                    memset(common, 0, sizeof common);
                } else if (a < sizeof common) common[a] = write[i];
            } else read[i] = a == 0x39 ? 0x04 : a == 0x2E ? 0x01 : a < sizeof common ? common[a] : 0;
        }
        return;
    }
    int s = (int)(block - 1) / 4, what = (int)(block - 1) % 4;
    if (s >= SOCKETS) {
        if (read) memset(read, 0, n);
        return;
    }
    sock_t *k = &socks[s];
    if (what == 0) {
        progress(k);
        for (uint32_t i = 0; i < n; i++)
            if (write) write_reg(k, addr + i, write[i]); else read[i] = read_reg(k, addr + i);
    } else if (what == 1 && TXSIZE(k)) {
        for (uint32_t i = 0; i < n; i++)
            if (write) k->tx[(addr + i) % TXSIZE(k)] = write[i]; else read[i] = k->tx[(addr + i) % TXSIZE(k)];
    } else if (what == 2 && RXSIZE(k)) {
        for (uint32_t i = 0; i < n; i++)
            if (write) k->rx[(addr + i) % RXSIZE(k)] = write[i]; else read[i] = k->rx[(addr + i) % RXSIZE(k)];
    }
}

void w5_bus_init(void) {
    pc_net_start();
    for (int s = 0; s < SOCKETS; s++) socks[s].s = INVALID_SOCKET;
}
void w5_bus_write(const uint8_t hdr[3], const uint8_t *data, uint32_t n) { access_frame(hdr, 0, data, n); }
void w5_bus_read(const uint8_t hdr[3], uint8_t *data, uint32_t n) { access_frame(hdr, data, 0, n); }
void w5_bus_write_async(const uint8_t hdr[3], const uint8_t *data, uint32_t n) { access_frame(hdr, 0, data, n); }
int  w5_bus_busy(void) { return 0; }
int  w5_bus_extended_ram(void) { return present(); }
void w5_bus_uid(uint8_t uid[12]) { memcpy(uid, "virtual-dso1", 12); }

void entropy_add(const void *data, uint32_t n) { (void)data; (void)n; }   /* the OS gives the random bytes */

/* The page of the keys: kept beside the flash file ( DSO_FLASH.net ). */
static uint8_t netpage[2048];
static int netpage_loaded;

static const char *netpage_path(void) {
    static char path[1024];
    const char *flash = getenv("DSO_FLASH");
    if (!flash) return 0;
    snprintf(path, sizeof path, "%s.net", flash);
    return path;
}

const uint8_t *netpage_read(void) {
    if (!netpage_loaded) {
        netpage_loaded = 1;
        memset(netpage, 0xFF, sizeof netpage);
        const char *path = netpage_path();
        FILE *f = path ? fopen(path, "rb") : 0;
        if (f) { size_t got = fread(netpage, 1, sizeof netpage, f); (void)got; fclose(f); }
    }
    return netpage;
}

int netpage_write(const uint8_t *data, uint32_t n) {
    if (n > sizeof netpage) return -1;
    netpage_loaded = 1;
    memset(netpage, 0xFF, sizeof netpage);
    memcpy(netpage, data, n);
    const char *path = netpage_path();
    if (path) {
        FILE *f = fopen(path, "wb");
        if (!f || fwrite(netpage, 1, sizeof netpage, f) != sizeof netpage) { if (f) fclose(f); return -1; }
        fclose(f);
    }
    return 0;
}
