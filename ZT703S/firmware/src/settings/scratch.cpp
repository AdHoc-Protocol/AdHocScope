#include "openosc/settings/scratch.hpp"

namespace openosc {
namespace {
// SRAM4 (NOLOAD, not zeroed): a theme is constructed on every lease.
#ifdef OPENOSC_APPLICATION
#define SCRATCH __attribute__((section(".settings_workspace")))
#else
#define SCRATCH
#endif
alignas(uint32_t) char textStorage[ScratchWorkspace::TextCapacity] SCRATCH;
alignas(Theme) uint8_t themeStorage[sizeof(Theme)] SCRATCH;
// Foreground only (the main loop and its file operations).
bool textLeased = false, themeLeased = false;
void (*reclaimText)() = nullptr;
}
char *ScratchWorkspace::acquireText() {
    if (textLeased) return nullptr;
    if (reclaimText) reclaimText();
    textLeased = true;
    return textStorage;
}
char *ScratchWorkspace::borrowText(void (*reclaim)()) {
    if (textLeased || reclaimText) return nullptr;
    reclaimText = reclaim;
    return textStorage;
}
void ScratchWorkspace::returnText() { reclaimText = nullptr; }
void ScratchWorkspace::releaseText() { textLeased = false; }
void *ScratchWorkspace::acquireTheme() {
    if (themeLeased) return nullptr;
    themeLeased = true;
    return themeStorage;
}
void ScratchWorkspace::releaseTheme() { themeLeased = false; }
bool ScratchWorkspace::idle() { return !textLeased && !themeLeased; }
bool ScratchWorkspace::textHeld() { return textLeased; }
} // namespace openosc
