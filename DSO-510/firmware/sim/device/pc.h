/* The sockets and the clock of the PC under the virtual instrument: Windows and Linux. */
#pragma once
#include <stdint.h>

#ifdef _WIN32
#include <winsock2.h>
#include <windows.h>

#define PC_NOSIGNAL 0

static inline void pc_net_start(void) { WSADATA w; WSAStartup(MAKEWORD(2, 2), &w); }
static inline void pc_nonblocking(SOCKET s) { u_long on = 1; ioctlsocket(s, FIONBIO, &on); }
static inline int pc_would_block(void) { return WSAGetLastError() == WSAEWOULDBLOCK; }
/* Windows binds a port whose last connection is still closing as it is. */
static inline void pc_reusable(SOCKET s) { (void)s; }
static inline uint64_t pc_microseconds(void) {
    static LARGE_INTEGER freq;
    LARGE_INTEGER t;
    if (!freq.QuadPart) { QueryPerformanceFrequency(&freq); timeBeginPeriod(1); }
    QueryPerformanceCounter(&t);
    return (uint64_t)(t.QuadPart / freq.QuadPart) * 1000000u + (uint64_t)(t.QuadPart % freq.QuadPart) * 1000000u / (uint64_t)freq.QuadPart;
}
static inline void pc_sleep_ms(unsigned ms) { Sleep(ms); }

#else
#include <arpa/inet.h>
#include <errno.h>
#include <fcntl.h>
#include <netinet/in.h>
#include <sys/socket.h>
#include <time.h>
#include <unistd.h>

typedef int SOCKET;
#define INVALID_SOCKET (-1)
#define closesocket close
/* a send to a client that has left answers with an error instead of ending the process */
#define PC_NOSIGNAL MSG_NOSIGNAL

static inline void pc_net_start(void) {}
static inline void pc_nonblocking(SOCKET s) { fcntl(s, F_SETFL, fcntl(s, F_GETFL) | O_NONBLOCK); }
static inline int pc_would_block(void) { return errno == EAGAIN || errno == EWOULDBLOCK; }
/* an instrument switched on again takes its port at once */
static inline void pc_reusable(SOCKET s) { int on = 1; setsockopt(s, SOL_SOCKET, SO_REUSEADDR, &on, sizeof on); }
static inline uint64_t pc_microseconds(void) {
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return (uint64_t)t.tv_sec * 1000000u + (uint64_t)t.tv_nsec / 1000u;
}
static inline void pc_sleep_ms(unsigned ms) {
    struct timespec t = {ms / 1000u, (long)(ms % 1000u) * 1000000L};
    nanosleep(&t, NULL);
}
#endif
