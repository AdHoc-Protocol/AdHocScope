#pragma once
#include <cstddef>
#include <cstdint>

namespace openosc::scpi {
class Backend;
// A binary session that takes an engine's byte stream over (SYSTem:ADHoc) until Engine::reset(). The engine
// forwards its own transport calls to it, so no transport knows of it.
class Tunnel {
public:
    virtual bool open(Backend &backend) = 0;          // false: taken by another engine's session
    virtual void close() = 0;
    virtual size_t feed(const uint8_t *data, size_t size) = 0; // bytes taken; the rest is offered again
    virtual void poll(uint32_t now) = 0;              // foreground; Backend is called only here
    virtual size_t read(uint8_t *output, size_t capacity) = 0;
    virtual bool pending() const = 0;                 // read() has bytes
    virtual void yield() = 0;                         // a capture change: any frame lease goes
protected:
    ~Tunnel() = default;
};
} // namespace openosc::scpi
