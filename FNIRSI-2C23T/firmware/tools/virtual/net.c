// The virtual 2C23T: the firmware's protocol session ( remote.c ), heap and screens on the computer, its USB serial port
// a TCP port. Opening the connection stands for opening the port ( DTR ). Windows and Linux.
//
//   make virtual                                     -> build/virtual/f2c23t_virtual.exe            ( Windows )
//   make -f tools/virtual/virtual.mk host            -> build/virtual-host/f2c23t_virtual[.exe]     ( Windows, Linux )
//   f2c23t_virtual [port]                               127.0.0.1:5550 by default, one client at a time
//   f2c23t_virtual --pty                                Linux: a pseudo-terminal in place of the port, to open it is DTR
//   f2c23t_virtual ... --stats <port>                   built by virtual.mk: the counters of the run ( stats.c )
//
// The session is never waited for: while the client does not take its bytes, the main loop goes on and the serializer
// is not asked, as on the chip while the host leaves the IN endpoint busy.
#ifndef _GNU_SOURCE
#define _GNU_SOURCE
#endif
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
typedef SOCKET sock_t;
#define NO_SOCKET INVALID_SOCKET
#define would_block() (WSAGetLastError() == WSAEWOULDBLOCK)
#else
#include <errno.h>
#include <fcntl.h>
#include <netinet/in.h>
#include <netinet/tcp.h>
#include <poll.h>
#include <signal.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <termios.h>
#include <time.h>
#include <unistd.h>
typedef int sock_t;
#define NO_SOCKET (-1)
#define closesocket close
#define would_block() (errno == EAGAIN || errno == EWOULDBLOCK || errno == EINTR)
#endif

#include "remote.h"
#include "vdev.h"
#ifdef VDEV_STATS
#include "stats.h"
#else
#define stats_listen(port) ((void)(port))
#define stats_service() ((void)0)
#define stats_turbo() false
#define stats_clock() 0u
#define stats_polled(since) ((void)(since))
#define stats_transmitted(since, n) ((void)(since))
#define stats_received(n) ((void)0)
#define stats_opened() ((void)0)
#define vdev_new_capture() ((void)0)
#endif

#ifdef _WIN32
uint32_t board_millis(void) { return (uint32_t)GetTickCount64(); }
#else
uint32_t board_millis(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return (uint32_t)((uint64_t)t.tv_sec * 1000u + (uint64_t)t.tv_nsec / 1000000u);
}
#endif

// ---------------------------------------------------------------- the port

enum { PACKET = 64, BATCH = 16384 }; // as the port: 64 bytes at a time; turbo gathers them into larger writes

static sock_t server = NO_SOCKET, client = NO_SOCKET;
#ifndef _WIN32
static int pty = -1; // --pty: the master end
static volatile sig_atomic_t quit;
static void on_quit(int signal_number) { (void)signal_number; quit = 1; }
#else
static const int quit = 0;
#endif
static bool connected;
static uint8_t out[BATCH];
static uint32_t out_at, out_len; // of the bytes taken from the session: written up to out_at

static void opened(void) {
    connected = true;
    stats_opened();
    puts("client: connected");
}

static void gone(const char *why) {
    if (client != NO_SOCKET) closesocket(client);
    client = NO_SOCKET;
    connected = false;
    out_at = out_len = 0;
    remote_poll(false); // at once: the next client may be taken before the main loop gets there, and its session is new
    printf("client: %s, heap peak %u B\n", why, (unsigned)dev_heap_peak());
}

static bool listen_tcp(unsigned short port) {
    server = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
#ifndef _WIN32
    int again = 1; // a restart right after a run: the old connections still wait out their time
    setsockopt(server, SOL_SOCKET, SO_REUSEADDR, &again, sizeof again);
#endif
    struct sockaddr_in at = {0};
    at.sin_family = AF_INET;
    at.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    at.sin_port = htons(port);
    if (bind(server, (struct sockaddr *)&at, sizeof at) || listen(server, 1)) {
        printf("port %u: not free\n", port);
        return false;
    }
    printf("virtual 2C23T on 127.0.0.1:%u\n", port);
    return true;
}

#ifndef _WIN32
static bool open_pty(void) {
    pty = posix_openpt(O_RDWR | O_NOCTTY);
    if (pty < 0 || grantpt(pty) || unlockpt(pty)) return false;
    const char *name = ptsname(pty);
    int host = open(name, O_RDWR | O_NOCTTY); // raw from the start; once closed, the master hears HUP until a host opens
    if (host < 0) return false;
    struct termios t;
    tcgetattr(host, &t);
    cfmakeraw(&t);
    tcsetattr(host, TCSANOW, &t);
    close(host);
    fcntl(pty, F_SETFL, O_NONBLOCK);
    printf("virtual 2C23T on %s\n", name);
    return true;
}
#endif

// Waits for the client's bytes ( or a client ) and, while it holds the port busy, for room. True: something to read.
static bool port_wait(long us) {
    const bool busy = out_at < out_len;
#ifndef _WIN32
    if (pty >= 0) {
        struct pollfd p = {pty, (short)(POLLIN | (busy ? POLLOUT : 0)), 0};
        const struct timespec t = {0, us * 1000};
        ppoll(&p, 1, &t, NULL);
        if (p.revents & POLLHUP) { // nobody has the port open
            if (connected) gone("gone");
            uint8_t stale[256]; // what the last host left unread is not the next one's
            while (read(pty, stale, sizeof stale) > 0) {}
            const struct timespec idle = {0, 2000000};
            nanosleep(&idle, NULL);
            return false;
        }
        if (!connected) {
            opened();
            return false; // the session is opened in this turn of the main loop, the bytes wait for the next
        }
        return (p.revents & POLLIN) != 0;
    }
#endif
    fd_set r, w;
    FD_ZERO(&r);
    FD_ZERO(&w);
    const sock_t s = connected ? client : server;
    FD_SET(s, &r);
    if (connected && busy) FD_SET(s, &w);
    struct timeval tv = {0, us};
    if (select((int)s + 1, &r, &w, NULL, &tv) <= 0 || !FD_ISSET(s, &r)) return false;
    if (connected) return true;
    client = accept(server, NULL, NULL);
    if (client == NO_SOCKET) return false;
#ifdef _WIN32
    u_long nonblocking = 1;
    ioctlsocket(client, FIONBIO, &nonblocking);
#else
    fcntl(client, F_SETFL, O_NONBLOCK);
#endif
    int one = 1;
    setsockopt(client, IPPROTO_TCP, TCP_NODELAY, (const char *)&one, sizeof one);
    opened();
    return false;
}

static int port_read(uint8_t *to, int room) {
#ifndef _WIN32
    if (pty >= 0) return (int)read(pty, to, (size_t)room);
#endif
    return (int)recv(client, (char *)to, room, 0);
}

static int port_write(void) {
#ifndef _WIN32
    if (pty >= 0) return (int)write(pty, out + out_at, out_len - out_at);
    return (int)send(client, out + out_at, out_len - out_at, MSG_NOSIGNAL);
#else
    return send(client, (const char *)out + out_at, (int)(out_len - out_at), 0);
#endif
}

// Bytes to write: what is left of the last take, else the next of the session - remote_transmit gets a packet's room.
static bool take(void) {
    if (out_at < out_len) return true;
    out_at = out_len = 0;
    const uint32_t room = stats_turbo() ? BATCH : PACKET;
    while (out_len + PACKET <= room) {
        const uint64_t since = stats_clock();
        const uint32_t n = remote_transmit(out + out_len, PACKET);
        stats_transmitted(since, n);
        if (!n) break;
        out_len += n;
    }
    return out_len != 0;
}

int main(int argc, char **argv) {
    unsigned short port = 5550, stats_port = 0;
    bool use_pty = false;
    for (int i = 1; i < argc; ++i) {
        if (!strcmp(argv[i], "--pty")) use_pty = true;
        else if (!strcmp(argv[i], "--stats") && i + 1 < argc) stats_port = (unsigned short)atoi(argv[++i]);
        else port = (unsigned short)atoi(argv[i]);
    }
    setvbuf(stdout, NULL, _IONBF, 0);
    vdev_init();

#ifdef _WIN32
    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa)) return 1;
    if (use_pty) return 2;
    if (!listen_tcp(port)) return 1;
#else
    signal(SIGINT, on_quit);
    signal(SIGTERM, on_quit);
    if (use_pty ? !open_pty() : !listen_tcp(port)) return 1;
#endif
    if (stats_port) stats_listen(stats_port);

    uint32_t last = board_millis();
    while (!quit) {
        static uint8_t packet[PACKET];
        // turbo measures the session alone: the capture at hand is sent again, none is taken
        const bool busy = vdev_busy() && !stats_turbo();
        if (port_wait((stats_turbo() || busy) && out_at == out_len ? 0 : 2000)) {
            int n = port_read(packet, PACKET);
            if (n > 0) {
                stats_received((uint32_t)n);
                remote_receive(packet, (uint32_t)n);
            } else if (n == 0 || !would_block()) {
                gone("gone");
            }
        }
        uint32_t now = board_millis();
        if (now != last) {
            vdev_tick(now - last);
            last = now;
            stats_service();
        } else if (busy) {
            vdev_tick(0); // as the firmware's main loop: captures one after another
        }
        if (stats_turbo() && connected && out_at == out_len) vdev_new_capture();
        const uint64_t since = stats_clock();
        remote_poll(connected);
        remote_work();
        stats_polled(since);
        while (connected && take()) {
            int sent = port_write();
            if (sent > 0) {
                out_at += (uint32_t)sent;
            } else {
                if (!would_block()) gone("lost");
                break;
            }
        }
    }
    remote_poll(false); // a clean end: the session closes, a sanitizer sees what is left
    return 0;
}
