#pragma once
// In place of OpenOSC's SCPI engine ( tools/strip/strip.py ): the door of the serial stream. It reads lines and knows one of
// them, SYSTem:ADHoc; from then on the bytes of the stream belong to the tunnel. It keeps the name and the calls of the
// engine, so the USB and main loop code stays as upstream has it.
#include "openosc/scpi/backend.hpp"
#include "openosc/scpi/tunnel.hpp"
#include <cstddef>
#include <cstdint>

namespace openosc::scpi {
class Engine final {
public:
    enum class Transport : uint8_t { Other, Usb, Companion };
    explicit Engine(Backend &backend, Transport = Transport::Other) : backend_(backend) {}
    Engine(const Engine &) = delete;
    Engine &operator=(const Engine &) = delete;
    bool feed(uint8_t byte, uint32_t now);
    size_t feed(const uint8_t *data, size_t size, uint32_t now); // The bytes taken; the rest is offered again.
    bool endMessage(uint32_t) { return true; }                   // USBTMC's, which is cut.
    void poll(uint32_t now);                                     // The main loop only.
    size_t read(uint8_t *output, size_t capacity);
    size_t readBurst(uint8_t *output, size_t capacity) { return read(output, capacity); }
    size_t available() const;
    void reset(); // Bus clear or disconnect drops the session, never the acquisition.
    void transport(Transport) {}
    void idle(uint32_t) { yieldFrame(); } // Instead of poll() while there is no host.
    void yieldFrame() { if (tunneled_) tunnel_->yield(); }
    void closeFile() {}
    void refill() {}
    bool more() const { return false; }
    void tunnel(Tunnel *tunnel) { tunnel_ = tunnel; }
    bool tunneled() const { return tunneled_; }

private:
    void line();
    Backend &backend_;
    Tunnel *tunnel_ = nullptr;
    bool tunneled_ = false;
    char line_[24]{};
    uint8_t length_ = 0, replyAt_ = 0, replySize_ = 0;
    char reply_[9]{};
};
} // namespace openosc::scpi
