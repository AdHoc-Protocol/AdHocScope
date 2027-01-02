// What a run of the virtual instrument costs: the allocations of the protocol, the bytes of the port, the time in the
// session. Built by virtual.mk only, the Makefile's `virtual` knows nothing of it.
//
// A client of 127.0.0.1:<--stats port> sends one letter a question:
//   s   a line of counters since the start, name=value
//   T   turbo on: a new capture in every turn of the main loop - the session alone limits the stream
//   t   turbo off
//   K   the key Ok of the front panel is pressed
#include <stdio.h>
#include <stdlib.h>
#ifdef _WIN32
#include <winsock2.h>
#include <windows.h>
typedef SOCKET sock_t;
#define NO_SOCKET INVALID_SOCKET
#define would_block() (WSAGetLastError() == WSAEWOULDBLOCK)
#else
#include <errno.h>
#include <fcntl.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <time.h>
#include <unistd.h>
typedef int sock_t;
#define NO_SOCKET (-1)
#define closesocket close
#define would_block() (errno == EAGAIN || errno == EWOULDBLOCK || errno == EINTR)
#endif

#include "stats.h"
#include "vdev.h"

static struct {
    uint64_t allocs, frees, alloc_bytes, alloc_failed, live, live_peak;
    uint64_t rx_bytes, tx_bytes, tx_calls, tx_ns, tx_empty, polls, poll_ns, sessions;
    uint64_t clock_ns; // what one pair of stats_clock costs: already in every *_ns, a part to take off per call
} count;
static bool turbo;
static sock_t server = NO_SOCKET, asker = NO_SOCKET;

#ifdef VDEV_ASAN // the C library's heap, watched by the sanitizer: there is no arena to measure
uint32_t heap_peak(void) { return 0; }
#else
// heap.c is compiled with arena.h: its functions are arena_*, and what the protocol calls ( alloc.h ) is counted here.
void *arena_malloc(size_t size);
void arena_free(void *p);
void *arena_calloc(size_t n, size_t size);
void *arena_aligned_alloc(size_t align, size_t size);

static void *counted(void *p, size_t size) {
    if (!p) {
        count.alloc_failed++;
        return p;
    }
    count.allocs++;
    count.alloc_bytes += size;
    if (++count.live > count.live_peak) count.live_peak = count.live;
    return p;
}
void *dev_malloc(size_t size) { return counted(arena_malloc(size), size); }
void *dev_calloc(size_t n, size_t size) { return counted(arena_calloc(n, size), n * size); }
void *dev_aligned_alloc(size_t align, size_t size) { return counted(arena_aligned_alloc(align, size), size); }
void dev_free(void *p) {
    if (p) {
        count.frees++;
        count.live--;
    }
    arena_free(p);
}
#endif

uint64_t stats_clock(void) {
#ifdef _WIN32
    static LARGE_INTEGER f;
    LARGE_INTEGER c;
    if (!f.QuadPart) QueryPerformanceFrequency(&f);
    QueryPerformanceCounter(&c);
    return (uint64_t)((double)c.QuadPart * 1e9 / (double)f.QuadPart);
#else
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return (uint64_t)t.tv_sec * 1000000000u + (uint64_t)t.tv_nsec;
#endif
}

bool stats_turbo(void) { return turbo; }
void stats_polled(uint64_t since) {
    count.poll_ns += stats_clock() - since;
    count.polls++;
}
void stats_transmitted(uint64_t since, uint32_t n) {
    count.tx_ns += stats_clock() - since;
    if (n) {
        count.tx_calls++;
        count.tx_bytes += n;
    } else {
        count.tx_empty++;
    }
}
void stats_received(uint32_t n) { count.rx_bytes += n; }
void stats_opened(void) { count.sessions++; }

static void nonblocking(sock_t s) {
#ifdef _WIN32
    u_long on = 1;
    ioctlsocket(s, FIONBIO, &on);
#else
    fcntl(s, F_SETFL, O_NONBLOCK);
#endif
}

void stats_listen(unsigned short port) {
    uint64_t total = 0;
    for (int i = 0; i < 100000; ++i) {
        const uint64_t since = stats_clock();
        total += stats_clock() - since;
    }
    count.clock_ns = total / 100000u;
    server = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
#ifndef _WIN32
    int again = 1;
    setsockopt(server, SOL_SOCKET, SO_REUSEADDR, &again, sizeof again);
#endif
    struct sockaddr_in at = {0};
    at.sin_family = AF_INET;
    at.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    at.sin_port = htons(port);
    if (bind(server, (struct sockaddr *)&at, sizeof at) || listen(server, 1)) {
        printf("stats port %u: not free\n", port);
        exit(1);
    }
    nonblocking(server);
    printf("stats on 127.0.0.1:%u\n", port);
}

static void answer(void) {
    char line[768];
    unsigned screen_off, picture, shot_of_screen;
    vdev_screen(&screen_off, &picture, &shot_of_screen);
#define U(name) (unsigned long long)count.name
    const int n = snprintf(line, sizeof line,
        "allocs=%llu frees=%llu alloc_bytes=%llu alloc_failed=%llu live=%llu live_peak=%llu heap_peak=%u "
        "rx_bytes=%llu tx_bytes=%llu tx_calls=%llu tx_empty=%llu tx_ns=%llu polls=%llu poll_ns=%llu clock_ns=%llu "
        "sessions=%llu screen_off=%u picture=%u shot_of_screen=%u\n",
        U(allocs), U(frees), U(alloc_bytes), U(alloc_failed), U(live), U(live_peak), (unsigned)dev_heap_peak(),
        U(rx_bytes), U(tx_bytes), U(tx_calls), U(tx_empty), U(tx_ns), U(polls), U(poll_ns), U(clock_ns),
        U(sessions), screen_off, picture, shot_of_screen);
#undef U
    send(asker, line, n, 0);
}

void stats_service(void) {
    if (server == NO_SOCKET) return;
    if (asker == NO_SOCKET) {
        asker = accept(server, NULL, NULL);
        if (asker == NO_SOCKET) return;
        nonblocking(asker);
    }
    char asked[16];
    const int n = (int)recv(asker, asked, sizeof asked, 0);
    if (n == 0 || (n < 0 && !would_block())) {
        closesocket(asker);
        asker = NO_SOCKET;
        turbo = false; // the measurement is over, however it ended
    }
    for (int i = 0; i < n; ++i) {
        if (asked[i] == 's') answer();
        else if (asked[i] == 'T') turbo = true;
        else if (asked[i] == 't') turbo = false;
        else if (asked[i] == 'K') vdev_press();
    }
}
