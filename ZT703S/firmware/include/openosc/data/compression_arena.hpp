#pragma once
#include <cstddef>
#include <cstdint>

namespace openosc::scope { class AcquisitionArena; }

namespace openosc {
// The memory of compression in the 16 KiB AcquisitionArena::Trial area, shared by PNG screenshots and the
// waveform gzip exports (GitHub #166). claim() is the foreground's, refused while a trial capture's DMA or a
// trial frame on show holds the area (or another user); allocate() bumps through it, aligned, and
// release() returns it as a whole.
class CompressionArena {
public:
    CompressionArena() = default;
    CompressionArena(const CompressionArena &) = delete;
    CompressionArena &operator=(const CompressionArena &) = delete;
    bool claim(scope::AcquisitionArena &arena);
    void release();
    bool claimed() const { return arena_ != nullptr; }
    uint8_t *allocate(size_t bytes);
    size_t used() const { return used_; }

private:
    scope::AcquisitionArena *arena_ = nullptr;
    size_t used_ = 0;
};
} // namespace openosc
