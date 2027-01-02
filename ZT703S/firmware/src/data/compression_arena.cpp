#include "openosc/data/compression_arena.hpp"
#include "openosc/acquisition/arena.hpp"

namespace openosc {
bool CompressionArena::claim(scope::AcquisitionArena &arena) {
    if (arena_ || !arena.claim(scope::AcquisitionArena::Trial)) return false;
    arena_ = &arena;
    used_ = 0;
    return true;
}
void CompressionArena::release() {
    if (!arena_) return;
    arena_->release(scope::AcquisitionArena::Trial);
    arena_ = nullptr;
}
uint8_t *CompressionArena::allocate(size_t bytes) {
    constexpr size_t Alignment = alignof(std::max_align_t);
    const size_t offset = (used_ + Alignment - 1) & ~(Alignment - 1);
    if (!arena_ || offset > scope::AcquisitionArena::TrialBytes || bytes > scope::AcquisitionArena::TrialBytes - offset)
        return nullptr;
    used_ = offset + bytes;
    return reinterpret_cast<uint8_t *>(scope::AcquisitionArena::trialMemory()) + offset;
}
} // namespace openosc
