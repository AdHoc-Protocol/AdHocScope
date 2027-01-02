#include "net.h"
#include <string.h>
#include "board.h"
#include "capfiles.h"
#include "dhcp.h"
#include "entropy.h"
#include "netkeys.h"
#include "update.h"
#include "w5500.h"
#include "w5500_bus.h"
#include "webfile.h"
#include "webpage.h"
#include "crypto.h"
#include "noise.h"
#include "sha256.h"
#include "network/TCP/web_socket.h"
#include "gen/DSO510Link/Connection.h"

#define PORT          8510u               /* NETWORK_PORT of the description */
#define MUX_CONSOLE   gen·DSO510Link·Connection·MUX_ID    /* the first byte of a console on this port ( ViewerPort ) */
#define SOCK_DHCP     1
#define PEERS         3                   /* the one served, one shaking hands, one more for a browser's page */
#define WS_HEAD       4u                  /* the longest header of a frame of TX_ROOM from a server */
#define HANDSHAKE_MS  5000u
#define RX_ROOM       2048u
#define TX_ROOM       8192u               /* the TX buffer of socket 0: one send in flight carries this much */

#define WS(name)      adhoc·network·TCP·web_socket·##name

int adhoc_crypto_random(uint8_t *buf, size_t len);   /* platform/entropy.c or the OS */

static const int peer_sock[PEERS] = {0, 2, 3};
static const uint8_t buf_kb[4] = {8, 2, 4, 2};        /* of sockets 0..3, TX and RX alike */

/* HTTP, PAGE, CLOSING - a browser: its request, the answer going, the connection going. A browser's WebSocket is in MUX,
   NOISE and ON as a plain socket is, its bytes in frames ( ws ). */
enum { P_IDLE, P_LISTEN, P_MUX, P_HTTP, P_PAGE, P_BYE, P_CLOSING, P_NOISE, P_ON };  /* BYE: its last bytes go out */

typedef struct {
    uint8_t  phase, admitted, ws;
    uint16_t rx_at, rx_n;                  /* received and not yet taken; a WebSocket: rx_n - the window of its codec */
    uint32_t since_ms;
    uint32_t at, end;                      /* of the answer to a browser: what is left to send */
    const char *text;                      /* that answer; NULL - it lies in the page file */
    adhoc·NoiseStream ns;
    WS(Codec) codec;
    uint8_t  rx[RX_ROOM];
} peer_t;

static peer_t peers[PEERS] EXTRAM;
static uint8_t txb[TX_ROOM] EXTRAM;
static netkeys_t keys EXTRAM;
static dhcp_t dhcp EXTRAM;

static uint8_t state = NET_NO_MODULE;
static int current = -1;
static uint32_t session, address, link_ms;
static void (*farewell)(void);

uint8_t  net_link(void) { return state; }
uint32_t net_address(void) { return address; }
uint8_t  net_clients(void) { return state == NET_NO_MODULE || state == NET_NO_MEMORY ? 0 : keys.n; }
int      net_ready(void) { return current >= 0; }
uint32_t net_session(void) { return session; }

/* ---------------------------------------------------------------- keys */

static int save_keys(void) {
    uint8_t page[NETKEYS_BYTES];
    netkeys_pack(&keys, page);
    return netpage_write(page, sizeof page);
}

static void load_keys(void) {
    const uint8_t *page = netpage_read();
    int ours = page != NULL && netkeys_unpack(page, &keys);
    if (!ours) memset(&keys, 0, sizeof keys);
    uint8_t uid[12];
    w5_bus_uid(uid);
    entropy_add(uid, sizeof uid);
    entropy_add(keys.seed, sizeof keys.seed);
    adhoc_crypto_random(keys.seed, sizeof keys.seed);   /* the next start begins elsewhere */
    if (ours) save_keys();               /* a page that is not ours stays as it is until Pair */
}

static void peer_close(int i);

int net_pair(uint8_t instrument[32], uint8_t secret[32]) {
    if (state == NET_NO_MODULE || state == NET_NO_MEMORY || keys.n >= NET_CLIENTS) return -1;
    adhoc·crypto·need();
    if (!keys.have_pair) {
        adhoc_crypto_random(keys.secret, sizeof keys.secret);
        adhoc·crypto·api.x25519_public(keys.pub, keys.secret);
        keys.have_pair = 1;
    }
    uint8_t pub[32];
    adhoc_crypto_random(secret, 32);
    adhoc·crypto·api.x25519_public(pub, secret);
    netkeys_admit(&keys, pub);
    memcpy(instrument, keys.pub, 32);
    return save_keys();
}

void net_unpair(void) {
    if (state == NET_NO_MODULE || state == NET_NO_MEMORY) return;
    keys.n = 0;
    memset(keys.client, 0, sizeof keys.client);
    save_keys();
    for (int i = 0; i < PEERS; i++) peer_close(i);
}

/* ---------------------------------------------------------------- one TCP socket */

static void peer_close(int i) {
    peer_t *p = &peers[i];
    if (p->phase == P_IDLE) return;
    if (p->phase >= P_NOISE) adhoc·NoiseStream·drop(&p->ns);
    w5_close(peer_sock[i]);
    p->phase = P_IDLE;
    if (current == i) { current = -1; session++; }
}

static void close_peers(void) {
    for (int i = 0; i < PEERS; i++) peer_close(i);
}

static bool on_peer(void *ctx, const uint8_t key[32]) {
    peer_t *p = ctx;
    p->admitted = (uint8_t)netkeys_admitted(&keys, key);
    return p->admitted != 0;
}
static void wake(void *ctx) { (void)ctx; }            /* the main loop polls */

/* The plaintext of a console that is being admitted waits: nothing is served before the handshake ends. */
static ptrdiff_t wait_write(void *ctx, const uint8_t *bytes, size_t len) { (void)ctx; (void)bytes; (void)len; return 0; }
static const adhoc·noise·ByteSink·Vtbl wait_vtbl = {.write = wait_write};
static int no_pull(void *ctx, uint8_t *buf, size_t len, size_t *n) { (void)ctx; (void)buf; (void)len; *n = 0; return adhoc·noise·Pull·Pending; }
static const adhoc·noise·ByteSource·Vtbl no_vtbl = {.pull = no_pull};

static void stir(void) {
    uint32_t when = millis();
    entropy_add(&when, sizeof when);
}

/* The byte naming the connection is read: the console's handshake follows. */
static void noise_start(peer_t *p) {
    p->admitted = 0;
    p->ns = adhoc·NoiseStream·of(adhoc·NoiseNK·PATTERN_IK, false, keys.secret, keys.pub, NULL, wake, NULL, on_peer, p);
    p->phase = P_NOISE;
}

typedef struct { peer_t *p; adhoc·noise·ByteSink sink; } frames_t;

/* The payload of a WebSocket, unmasked: the stream a plain socket carries. */
static size_t frame_sink(void *ctx, int event, uint8_t *span, size_t len, const char *detail) {
    frames_t *f = ctx;
    peer_t *p = f->p;
    (void)detail;
    if (event != WS(EVENT_DATA)) return 0;
    if (p->phase == P_MUX) {
        if (span[0] != MUX_CONSOLE) return WS(REJECT);
        noise_start(p);
        return 1;
    }
    size_t taken = 0;
    if (adhoc·NoiseStream·push_slice(&p->ns, f->sink, span, len, &taken) != adhoc·noise·OK ||
        adhoc·NoiseStream·failed(&p->ns)) return WS(REJECT);
    return taken;
}

static int take_frames(peer_t *p, int s, adhoc·noise·ByteSink sink) {
    frames_t f = {p, sink};
    size_t n = p->rx_n;
    /* what was taken leaves the window, what waits is offered again */
    if (!WS(Codec·receive)(&p->codec, p->rx, &n, sizeof p->rx, frame_sink, &f)) return 0;
    uint32_t got = n < sizeof p->rx ? w5_recv(s, p->rx + n, (uint32_t)(sizeof p->rx - n)) : 0;
    if (got) {
        stir();
        n += got;
        if (!WS(Codec·receive)(&p->codec, p->rx, &n, sizeof p->rx, frame_sink, &f)) return 0;
    }
    p->rx_n = (uint16_t)n;
    return 1;
}

/* Bytes received and not yet taken. */
static int waiting(const peer_t *p) {
    return p->ws ? WS(Codec·read_pos)(&p->codec) < p->rx_n : p->rx_at < p->rx_n;
}

/* Bytes of the module into the noise stream; 0 - the stream is broken. */
static int take(peer_t *p, int s, adhoc·noise·ByteSink sink) {
    if (p->ws) return take_frames(p, s, sink);
    if (p->rx_at == p->rx_n) {
        p->rx_n = (uint16_t)w5_recv(s, p->rx, sizeof p->rx);
        p->rx_at = 0;
        if (!p->rx_n) return 1;
        stir();
    }
    size_t taken = 0;
    if (adhoc·NoiseStream·push_slice(&p->ns, sink, p->rx + p->rx_at, (size_t)(p->rx_n - p->rx_at), &taken) != adhoc·noise·OK) return 0;
    p->rx_at = (uint16_t)(p->rx_at + taken);
    return !adhoc·NoiseStream·failed(&p->ns);
}

/* One record ( or the handshake message ) of source to the module; 0 - the stream is broken. */
static int give(peer_t *p, int s, adhoc·noise·ByteSource source) {
    w5_task();
    if (w5_bus_busy()) return 1;                       /* txb is still being read */
    uint32_t room = w5_send_room(s);
    if (room < 256) return 1;
    if (room > sizeof txb) room = sizeof txb;
    if (p->ws && WS(Codec·reply_ready)(&p->codec)) {          /* a PONG goes ahead of the data */
        size_t reply = WS(Codec·encode_reply)(&p->codec, txb, room);
        if (reply) w5_send(s, txb, (uint32_t)reply);
        return 1;
    }
    const uint32_t head = p->ws ? WS_HEAD : 0;                /* the frame is made around the bytes where they are */
    adhoc·noise·Pull pull = adhoc·noise·Pull·Pending;
    size_t n = 0;
    if (adhoc·NoiseStream·pull_from(&p->ns, source, txb + head, room - head, &pull, &n) != adhoc·noise·OK) return 0;
    if (pull != adhoc·noise·Pull·Bytes || !n) return 1;
    uint8_t *at = txb + head;
    if (p->ws) {
        const uint32_t h = n < 126 ? 2 : 4;
        at -= h;
        n = WS(Codec·encode_data)(&p->codec, at, h + n, txb + head, n);
    }
    w5_send(s, at, (uint32_t)n);
    return 1;
}

/* ---------------------------------------------------------------- a browser: the page, then a WebSocket */

static int head_ends(const uint8_t *r, uint32_t n) {
    for (uint32_t i = 3; i < n; i++)
        if (r[i] == '\n' && r[i - 1] == '\r' && r[i - 2] == '\n' && r[i - 3] == '\r') return 1;
    return 0;
}

/* The answer to a request that is no upgrade: from DSO510.WEB, or a few lines that say why not. */
static void page_start(peer_t *p) {
    webpage_answer_t answer;
    uint32_t size = 0;
    int status = 503;                                         /* the drive is busy: a capture read, a page written */
    if (!volume_held()) {
        status = webfile_open(&size) ? WEBPAGE_NO_IMAGE
               : webpage_find(p->rx, p->rx_n, webfile_read, NULL, size, &answer);
    }
    if (status == 200 || status == 304) {
        p->text = NULL;
        p->at = answer.at;
        p->end = answer.end;
    } else {
        p->text = webpage_error(status);
        p->at = 0;
        p->end = (uint32_t)strlen(p->text);
    }
    p->phase = P_PAGE;
}

static void http_poll(int i) {
    peer_t *p = &peers[i];
    int s = peer_sock[i];
    p->rx_n = (uint16_t)(p->rx_n + w5_recv(s, p->rx + p->rx_n, (uint32_t)(sizeof p->rx - p->rx_n)));
    if (!head_ends(p->rx, p->rx_n)) {
        if (p->rx_n == sizeof p->rx) peer_close(i);           /* no request of a browser is that long */
        return;
    }
    w5_task();
    if (w5_bus_busy() || !w5_send_room(s)) return;            /* the 101 goes through txb */
    frames_t f = {p, {&wait_vtbl, NULL}};
    size_t n = p->rx_n;
    WS(Codec·server_init)(&p->codec);
    if (!WS(Codec·receive)(&p->codec, p->rx, &n, sizeof p->rx, frame_sink, &f)) {  /* no key: a request for the page */
        page_start(p);
        return;
    }
    size_t answer = WS(Codec·upgrade_response)(&p->codec, txb, sizeof txb);
    if (!answer) { peer_close(i); return; }
    w5_send(s, txb, (uint32_t)answer);
    p->rx_n = (uint16_t)n;
    p->ws = 1;
    p->phase = P_MUX;                                         /* its first byte names the connection */
}

static void page_poll(int i) {
    peer_t *p = &peers[i];
    int s = peer_sock[i];
    w5_task();
    if (w5_sending(s) || w5_bus_busy()) return;
    if (p->at == p->end) {
        w5_peer_gone(s);                                      /* DISCON: the FIN goes behind the data */
        p->phase = P_CLOSING;
        p->since_ms = millis();
        return;
    }
    uint32_t n = w5_send_room(s);
    if (!n) return;
    if (n > sizeof txb) n = sizeof txb;
    if (n > p->end - p->at) n = p->end - p->at;
    if (p->text) memcpy(txb, p->text + p->at, n);
    else if (webfile_read(NULL, p->at, txb, n)) { peer_close(i); return; }
    w5_send(s, txb, n);
    p->at += n;
    p->since_ms = millis();                                   /* a slow browser is not a silent one */
}

static void peer_poll(int i) {
    peer_t *p = &peers[i];
    int s = peer_sock[i];
    if (p->phase == P_IDLE) {
        if (keys.n == 0) return;                       /* nobody to admit: no open port */
        w5_listen(s, PORT);
        p->phase = P_LISTEN;
        return;
    }
    uint8_t sr = w5_state(s);
    if (sr == W5_CLOSED || sr == W5_CLOSE_WAIT) {
        if (sr == W5_CLOSE_WAIT) w5_peer_gone(s);
        peer_close(i);
        return;
    }
    if (sr != W5_ESTABLISHED && p->phase != P_CLOSING) return;
    if (p->phase == P_LISTEN) {
        p->phase = P_MUX;
        p->since_ms = millis();
        p->rx_at = p->rx_n = 0;
        p->ws = 0;
    }
    if (p->phase == P_ON) return;                      /* its bytes are moved by net_receive / net_transmit */
    if (millis() - p->since_ms > HANDSHAKE_MS) { peer_close(i); return; }
    if (p->phase == P_CLOSING) return;
    if (p->phase == P_HTTP) { http_poll(i); return; }
    if (p->phase == P_PAGE) { page_poll(i); return; }
    if (p->phase == P_BYE) {
        if (w5_sending(s)) return;
        w5_peer_gone(s);                                /* DISCON */
        p->phase = P_CLOSING;
        p->since_ms = millis();
        return;
    }
    if (p->phase == P_MUX && !p->ws) {
        if (!w5_recv(s, p->rx, 1)) return;
        if (p->rx[0] == 'G') {                         /* GET: a browser ( no connection has this byte ) */
            p->rx_n = 1;
            p->phase = P_HTTP;
            return;
        }
        if (p->rx[0] != MUX_CONSOLE) { peer_close(i); return; }
        noise_start(p);
    }
    if (!take(p, s, (adhoc·noise·ByteSink){&wait_vtbl, NULL}) ||
        (p->phase == P_NOISE && !give(p, s, (adhoc·noise·ByteSource){&no_vtbl, NULL}))) {
        peer_close(i);
        return;
    }
    if (p->phase == P_NOISE && adhoc·NoiseStream·ready(&p->ns) && p->admitted && !adhoc·NoiseStream·pending(&p->ns)) {
        net_yield();                                   /* the last console to come is served */
        current = i;
        p->phase = P_ON;
        session++;
    }
}

/* ---------------------------------------------------------------- the console being served */

typedef struct { adhoc·BytesDst sink; uint8_t *broken; } deliver_t;

static ptrdiff_t deliver_write(void *ctx, const uint8_t *bytes, size_t len) {
    deliver_t *d = ctx;
    if (*d->broken || !adhoc·BytesDst·on_bytes(d->sink, bytes, len)) { *d->broken = 1; return -1; }
    return (ptrdiff_t)len;
}
static const adhoc·noise·ByteSink·Vtbl deliver_vtbl = {.write = deliver_write};

void net_receive(adhoc·BytesDst sink, uint8_t *broken) {
    if (current < 0) return;
    deliver_t d = {sink, broken};
    peer_t *p = &peers[current];
    for (int i = 0; i < 8 && !*broken; i++) {          /* bounded: a firmware image comes this way */
        if (!waiting(p) && !w5_rx_size(peer_sock[current])) break;
        if (!take(p, peer_sock[current], (adhoc·noise·ByteSink){&deliver_vtbl, &d})) *broken = 1;
    }
}

/* The serializer gives nothing into a span shorter than a group of fixed fields: at least 32 bytes are offered. */
static uint8_t filled;                              /* the pass took bytes of the source */

static int fill_pull(void *ctx, uint8_t *buf, size_t len, size_t *n) {
    adhoc·BytesSrc *source = ctx;
    size_t got = 0;
    while (len - got >= 32u) {
        ptrdiff_t r = adhoc·BytesSrc·read(*source, buf + got, len - got);
        if (r <= 0) break;
        got += (size_t)r;
    }
    *n = got;
    if (got) filled = 1;
    return got ? adhoc·noise·Pull·Bytes : adhoc·noise·Pull·Pending;
}
static const adhoc·noise·ByteSource·Vtbl fill_vtbl = {.pull = fill_pull};

int net_transmit(adhoc·BytesSrc source) {
    if (current < 0) return 0;
    filled = 0;
    if (!give(&peers[current], peer_sock[current], (adhoc·noise·ByteSource){&fill_vtbl, &source})) peer_close(current);
    return filled;
}

void net_drop(void) {
    if (current >= 0) peer_close(current);
}

void net_on_yield(void (*hook)(void)) { farewell = hook; }

void net_page_drop(void) {
    for (int i = 0; i < PEERS; i++)
        if (peers[i].phase == P_PAGE) peer_close(i);
}

/* The console served is told, then let go gracefully: a close at once would lose what was just given to the module. */
void net_yield(void) {
    if (current < 0) return;
    if (farewell) farewell();
    if (current < 0) return;                            /* the send broke the stream */
    peer_t *p = &peers[current];
    adhoc·NoiseStream·drop(&p->ns);
    p->phase = P_BYE;
    p->since_ms = millis();
    current = -1;
    session++;
}

/* ---------------------------------------------------------------- the module, the cable, the address */

static void set_address(uint32_t ip) {
    if (ip != address) close_peers();
    address = ip;
    w5_address(ip, ip ? dhcp.mask : 0, ip ? dhcp.router : 0);
}

static void cable(int up) {
    if (up) {
        uint8_t uid[12], hash[32], mac[6];
        w5_bus_uid(uid);
        adhoc·sha256(hash, uid, sizeof uid);
        memcpy(mac, hash, 6);
        mac[0] = (uint8_t)((mac[0] & 0xFC) | 0x02);   /* a locally administered unicast address */
        uint32_t xid;
        adhoc_crypto_random((uint8_t *)&xid, sizeof xid);
        w5_udp(SOCK_DHCP, 68);
        dhcp_start(&dhcp, mac, xid, millis());
        state = NET_CONFIGURING;
    } else {
        close_peers();
        set_address(0);
        w5_close(SOCK_DHCP);
        state = NET_NO_CABLE;
    }
}

static void address_poll(void) {
    uint8_t msg[DHCP_ROOM];
    uint32_t to = 0, from;
    uint16_t port;
    uint32_t n = dhcp_poll(&dhcp, millis(), msg, &to);
    if (n) w5_udp_send(SOCK_DHCP, to, 67, msg, n);
    static uint8_t in[600] EXTRAM;
    n = w5_udp_recv(SOCK_DHCP, &from, &port, in, sizeof in);
    if (n && port == 67) dhcp_input(&dhcp, in, n, millis());
    uint32_t ip = dhcp_bound(&dhcp) ? dhcp.ip : 0;
    if (ip != address) set_address(ip);
    state = ip ? NET_READY : NET_CONFIGURING;
}

void net_init(void) {
    w5_bus_init();
    if (!w5_probe()) return;
    if (!w5_bus_extended_ram()) { state = NET_NO_MEMORY; return; }
    memset(peers, 0, sizeof peers);
    memset(&dhcp, 0, sizeof dhcp);
    uint8_t uid[12], hash[32];
    w5_bus_uid(uid);
    adhoc·sha256(hash, uid, sizeof uid);
    hash[0] = (uint8_t)((hash[0] & 0xFC) | 0x02);
    w5_init(hash, buf_kb, buf_kb);
    load_keys();
    state = NET_NO_CABLE;
}

void net_poll(void) {
    if (state == NET_NO_MODULE || state == NET_NO_MEMORY) return;
    w5_task();
    if (millis() - link_ms >= 250u) {
        link_ms = millis();
        int up = w5_link();
        if (up && state == NET_NO_CABLE) cable(1);
        else if (!up && state != NET_NO_CABLE) cable(0);
    }
    if (state == NET_NO_CABLE) return;
    address_poll();
    if (state != NET_READY) return;
    for (int i = 0; i < PEERS; i++) peer_poll(i);
}
