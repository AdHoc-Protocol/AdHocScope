// The virtual ZT703S: the firmware's serial gate ( scpi::Engine ), AdHoc tunnel and generated code over FakeBackend, on TCP.
// A connection is a CDC port: it waits for the line "SYSTem:ADHoc", then speaks AdHoc until it closes.
//   zt703s-sim [port] [crashed] [adhoc]  default 5530, 127.0.0.1 only
//   crashed: as if the previous run ended in a fault
//   adhoc:   as if the client had asked for AdHoc already: the connection speaks it from its first byte
#include "fake_backend.hpp"
#include "openosc/platform/diagnostics.hpp"
#include "openosc/platform/reset_record.hpp"
#include "openosc/scpi/engine.hpp"
#include "openosc/scpi/adhoc_tunnel.hpp"
#include <cstdio>
#include <cstdlib>
#include <cstring>
#ifdef _WIN32
#include <winsock2.h>
#include <ws2tcpip.h>
#else
#include <arpa/inet.h>
#include <netinet/tcp.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <unistd.h>
#include <chrono>
using SOCKET = int;
constexpr int INVALID_SOCKET = -1;
#define closesocket close
#endif

using namespace openosc;

volatile Diagnostics openosc::boot_diagnostics; // The firmware's: here only the previous run's record is used.

namespace {
uint32_t milliseconds() {
#ifdef _WIN32
    return GetTickCount();
#else
    return uint32_t(std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now().time_since_epoch()).count());
#endif
}

bool wait(SOCKET socket, bool write, int microseconds) {
    fd_set set;
    FD_ZERO(&set);
    FD_SET(socket, &set);
    timeval limit{0, microseconds};
    return select(int(socket) + 1, write ? nullptr : &set, write ? &set : nullptr, nullptr, &limit) > 0;
}

#ifndef MSG_NOSIGNAL
#define MSG_NOSIGNAL 0 // Windows has no SIGPIPE.
#endif

bool send_all(SOCKET socket, const uint8_t *data, size_t size) {
    while (size) {
        const int n = send(socket, reinterpret_cast<const char *>(data), int(size), MSG_NOSIGNAL);
        if (n <= 0) return false;
        data += n;
        size -= size_t(n);
    }
    return true;
}

// The sim has no screen of its own: what the firmware would do with it is said here.
void screen() {
    static bool dark = false;
    if (dark != scpi::AdHocTunnel::watched()) std::printf("screen %s\n", (dark = !dark) ? "off" : "on");
}

void session(SOCKET client, FakeBackend &backend, bool adhoc) {
    scpi::Engine engine(backend, scpi::Engine::Transport::Usb);
    scpi::AdHocTunnel tunnel;
    engine.tunnel(&tunnel);
    uint8_t input[512], output[512]; // A high-speed CDC packet.
    int have = 0, at = 0;
    bool answer = adhoc; // the reply line to the SYSTem:ADHoc given here is nobody's: it is not sent
    if (adhoc) {
        static const char ask[] = "SYSTem:ADHoc\n";
        std::memcpy(input, ask, size_t(have = int(sizeof ask) - 1));
    }
    for (;;) {
        const uint32_t now = milliseconds();
        backend.tick(now);
        if (at == have && wait(client, false, 1000)) {
            have = recv(client, reinterpret_cast<char *>(input), int(sizeof input), 0);
            at = 0;
            if (have <= 0) break;
        }
        for (size_t taken; at < have && (taken = engine.feed(input + at, size_t(have - at), now)) != 0;) at += int(taken);
        engine.poll(now);
        screen();
        engine.refill();
        while (engine.available() && wait(client, true, 0)) {
            const size_t n = engine.read(output, sizeof output);
            if (!n) break;
            size_t from = 0;
            if (answer) {
                while (from < n && output[from] != '\n') ++from;
                if (from == n) continue;
                ++from;
                answer = false;
            }
            if (!send_all(client, output + from, n - from)) { engine.reset(); return; }
        }
    }
    engine.reset(); // The cable is out: the AdHoc session goes with it.
    screen();
}
} // namespace

int main(int argc, char **argv) {
    std::setvbuf(stdout, nullptr, _IONBF, 0);
    const int port = argc > 1 ? std::atoi(argv[1]) : 5530;
#ifdef _WIN32
    WSADATA data;
    WSAStartup(MAKEWORD(2, 2), &data);
#endif
    const SOCKET server = socket(AF_INET, SOCK_STREAM, 0);
    sockaddr_in address{};
    address.sin_family = AF_INET;
    address.sin_port = htons(uint16_t(port));
    inet_pton(AF_INET, "127.0.0.1", &address.sin_addr);
#ifndef _WIN32 // There it would let a second simulator take a port in use.
    const int reuse = 1;
    setsockopt(server, SOL_SOCKET, SO_REUSEADDR, &reuse, sizeof reuse);
#endif
    if (server == INVALID_SOCKET || bind(server, reinterpret_cast<sockaddr *>(&address), sizeof address) || listen(server, 1)) {
        std::fprintf(stderr, "cannot listen on 127.0.0.1:%d\n", port);
        return 1;
    }
    std::printf("virtual ZT703S on 127.0.0.1:%d\n", port);
    static FakeBackend backend;
    bool crashed = false, adhoc = false;
    for (int i = 2; i < argc; ++i) crashed |= !std::strcmp(argv[i], "crashed"), adhoc |= !std::strcmp(argv[i], "adhoc");
    if (crashed) {
        boot_diagnostics.lastCause = uint32_t(ResetRecord::Cause::Fault);
        boot_diagnostics.lastSource = uint32_t(ResetRecord::Source::Application);
        boot_diagnostics.lastPc = 0x08041234; boot_diagnostics.lastLr = 0x08040001;
        boot_diagnostics.lastCfsr = 0x00008200; boot_diagnostics.lastHfsr = 0x40000000;
    }
    for (;;) {
        const SOCKET client = accept(server, nullptr, nullptr);
        if (client == INVALID_SOCKET) continue;
        const int one = 1;
        setsockopt(client, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char *>(&one), sizeof one);
        std::printf("sim: connected\n");
        session(client, backend, adhoc);
        closesocket(client);
        std::printf("sim: disconnected\n");
    }
}
