#include "openosc/scpi/adhoc_tunnel.hpp"
#include "heap.h"
#include "link.h"
#include <cstring>

namespace openosc::scpi {
namespace {
ZT_RAM uint8_t input[512];
}

bool AdHocTunnel::open(Backend &backend) {
    size_ = 0;
    return adhoc_link_open(&backend);
}
void AdHocTunnel::close() {
    adhoc_link_close();
    size_ = 0;
}
size_t AdHocTunnel::feed(const uint8_t *data, size_t size) {
    const size_t room = sizeof input - size_, n = size < room ? size : room;
    std::memcpy(input + size_, data, n);
    size_ += n;
    return n; // The transport offers the rest again after poll() made room.
}
void AdHocTunnel::poll(uint32_t now) {
    if (busy_) return;
    busy_ = true;
    if (size_) {
        const size_t n = size_;
        adhoc_link_receive(input, n);
        // A handler's FAT wait runs a background pass that may feed more behind the bytes being read.
        if (size_ > n) std::memmove(input, input + n, size_ -= n);
        else size_ = 0;
    }
    adhoc_link_poll(now);
    busy_ = false;
}
size_t AdHocTunnel::read(uint8_t *output, size_t capacity) {
    if (busy_) return 0;
    busy_ = true;
    const size_t n = adhoc_link_transmit(output, capacity);
    busy_ = false;
    return n;
}
bool AdHocTunnel::pending() const { return adhoc_link_pending(); }
void AdHocTunnel::yield() { adhoc_link_yield(); }
bool AdHocTunnel::watched() { return adhoc_link_watched(); }
} // namespace openosc::scpi
