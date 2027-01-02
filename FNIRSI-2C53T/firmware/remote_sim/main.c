/*
 * The virtual 2C53T: the firmware's AdHoc code on the PC, its USB serial port a TCP port.
 *
 *   remote_sim [port [ms]]   127.0.0.1:5520 by default, one client at a time; a capture every `ms` ( 30; 0 - as
 *                            fast as the link takes them, to measure the chain )
 *
 * One thread stands for the firmware's two tasks: receive, apply ( the input task ), poll, send.
 */
#include <stdio.h>
#include <stdlib.h>

#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
#define net_error()   WSAGetLastError()
#define net_blocked() (WSAGetLastError() == WSAEWOULDBLOCK)
#else
#include <errno.h>
#include <fcntl.h>
#include <netinet/in.h>
#include <netinet/tcp.h>
#include <signal.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <time.h>
#include <unistd.h>
typedef int SOCKET;
#define INVALID_SOCKET (-1)
#define closesocket(s) close(s)
#define net_error()    errno
#define net_blocked()  (errno == EAGAIN || errno == EWOULDBLOCK)
#endif

#include "remote.h"
#include "remote_device.h"
#include "scope_state.h"
#include "fpga.h"
#include "signal_gen.h"
#include "heap.h"
#include "sim.h"

uint32_t sim_millis(void)
{
#ifdef _WIN32
    return (uint32_t)GetTickCount64();
#else
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return (uint32_t)((uint64_t)t.tv_sec * 1000u + (uint32_t)t.tv_nsec / 1000000u);
#endif
}

static void set_nonblocking(SOCKET s)
{
#ifdef _WIN32
    u_long on = 1;
    ioctlsocket(s, FIONBIO, &on);
#else
    fcntl(s, F_SETFL, fcntl(s, F_GETFL) | O_NONBLOCK);
#endif
}

static bool send_all(SOCKET s, const char *p, int n)
{
    while (n > 0) {
        int sent = send(s, p, n, 0);
        if (sent > 0) {
            p += sent;
            n -= sent;
        } else if (net_blocked()) {
            fd_set w;
            FD_ZERO(&w);
            FD_SET(s, &w);
            struct timeval tv = { 1, 0 };
            if (select((int)s + 1, NULL, &w, NULL, &tv) <= 0) return false;   /* Windows ignores the first argument */
        } else return false;
    }
    return true;
}

/* What the firmware's screen task does with this: drawn, or dark because a client is at work. */
static void say_screen(void)
{
    static bool dark;
    if (remote_dark() == dark) return;
    dark = !dark;
    puts(dark ? "screen: off" : "screen: on");
}

static void session(SOCKET s)
{
    static uint8_t rx[512], tx[512];                            /* tx: as much as the port asks for at once */
    uint32_t told_ms = sim_millis();
    set_nonblocking(s);
    static uint8_t scratch[REMOTE_SCRATCH];
    if (!remote_open(scratch)) {
        puts("no memory for a session");
        return;
    }
    puts("client: connected");

    for (;;) {
        fd_set r;
        FD_ZERO(&r);
        FD_SET(s, &r);
        struct timeval tv = { 0, sim_capture_ms ? 5000 : 0 };   /* captures may be faster than this loop passes */
        if (select((int)s + 1, &r, NULL, NULL, &tv) > 0) {
            int n = recv(s, (char *)rx, sizeof rx, 0);
            if (n == 0 || (n < 0 && !net_blocked())) break;
            if (n > 0 && !remote_receive(rx, (uint32_t)n)) {
                puts("client: broken stream");
                break;
            }
        }
        remote_apply();
        sim_acquire();
        remote_poll(0, 0);
        say_screen();
        if (sim_millis() - told_ms >= 5000u) {
            told_ms = sim_millis();
            printf("heap now: %u free\n", (unsigned)heap_free_bytes());
        }
        uint32_t n;
        while ((n = remote_transmit(tx, sizeof tx)) != 0)
            if (!send_all(s, (const char *)tx, (int)n)) goto done;
    }
done:
    remote_close();
    while (rd_zeroing()) {                  /* the input task goes on with a zero calibration without a client */
        struct timeval tv = { 0, 10000 };
        fd_set r;
        FD_ZERO(&r);
        FD_SET(s, &r);
        (void)select((int)s + 1, NULL, NULL, &r, &tv);          /* a sleep of 10 ms */
        remote_apply();
        sim_acquire();
    }
    say_screen();
    printf("client: gone, heap %u free\n", (unsigned)heap_free_bytes());
}

int main(int argc, char **argv)
{
    unsigned short port = argc > 1 ? (unsigned short)atoi(argv[1]) : 5520;
    if (argc > 2) sim_capture_ms = (uint32_t)atoi(argv[2]);
    setvbuf(stdout, NULL, _IONBF, 0);
    sim_init();
    scope_state_init(scope_state_get());
    fpga_apply_timebase(scope_state_get()->timebase_idx);   /* as the firmware does at boot */
    siggen_init(NULL);

#ifdef _WIN32
    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa)) return 1;
#else
    signal(SIGPIPE, SIG_IGN);                  /* a client gone in the middle of a send ends the session, not the program */
#endif
    SOCKET server = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
#ifndef _WIN32
    int reuse = 1;                             /* the port again at once after an InstallFirmware has ended the program */
    setsockopt(server, SOL_SOCKET, SO_REUSEADDR, &reuse, sizeof reuse);
#endif
    struct sockaddr_in at = { 0 };
    at.sin_family = AF_INET;
    at.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    at.sin_port = htons(port);
    if (bind(server, (struct sockaddr *)&at, sizeof at) || listen(server, 1)) {
        printf("port %u: error %d\n", port, net_error());
        return 1;
    }
    printf("virtual 2C53T on 127.0.0.1:%u\n", port);
    for (;;) {
        SOCKET s = accept(server, NULL, NULL);
        if (s == INVALID_SOCKET) return 1;
        int one = 1;
        setsockopt(s, IPPROTO_TCP, TCP_NODELAY, (const char *)&one, sizeof one);
        session(s);
        closesocket(s);
    }
}
