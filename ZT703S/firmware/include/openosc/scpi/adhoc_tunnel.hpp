#pragma once
#include "openosc/scpi/tunnel.hpp"
#include "openosc/scpi/backend.hpp"

namespace openosc::scpi {
// The AdHoc protocol of common/protocol/AdHocScope.cs ( host ZT703S ) on an engine's stream (src/adhoc). Input waits in a small
// buffer: its handlers change the instrument, so it is read in poll() only, never in a transport's background pass.
// Output is serialized straight into the transport's buffer, in a background pass too: read() then takes the next
// part of a capture or a screenshot from the Backend, as SCPI does. One object at a time (the link is one). The object
// lives in ApplicationController::run()'s frame: it stays small, so the loop's GD32H737 hot code does not grow.
class AdHocTunnel final : public Tunnel {
public:
    bool open(Backend &backend) override;
    void close() override;
    size_t feed(const uint8_t *data, size_t size) override;
    void poll(uint32_t now) override;
    size_t read(uint8_t *output, size_t capacity) override;
    bool pending() const override;
    void yield() override;
    // A client takes captures or readings: the instrument's own screen need not be drawn.
    static bool watched();
private:
    size_t size_ = 0;
    bool busy_ = false; // Inside the protocol: a background pass does not enter it again.
};
} // namespace openosc::scpi
