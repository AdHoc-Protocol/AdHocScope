#include "openosc/application/boot_guard.hpp"
#include "openosc/i18n/text.hpp"
#include "openosc/settings/run_mode.hpp"
#include "openosc/storage/directories.hpp"
#include "openosc/storage/filesystem.hpp"
#include "openosc/storage/stored_files.hpp"
#include "../adhoc/files.h"
#include "openosc/storage/layout.hpp"

namespace openosc {
namespace {
enum : uint8_t { Starting, Confirmed, Stopped }; // SavedGuard.state
bool clear(const char *bytes, size_t size) {
    zt_guard_t guard;
    return zt_load_guard(reinterpret_cast<const uint8_t *>(bytes), size, &guard) && guard.profile == GuardedRunMode &&
           (guard.state == Confirmed || guard.state == Stopped);
}
} // namespace

// Read only (StoredFiles::read): unlike the theme and calibration profiles, nothing is archived.
BootGuard::State BootGuard::read() {
    if (!fs_.mounted()) return State::Unreadable;
    char file[16];
    size_t bytes = 0;
    switch (StoredFiles::read(storage::Layout::BootGuardFile, file, sizeof file, bytes)) {
    case StoredFiles::ReadResult::StorageError: return State::Unreadable;
    case StoredFiles::ReadResult::BadSize: return State::Pending;
    case StoredFiles::ReadResult::Complete: return clear(file, bytes) ? State::Clear : State::Pending;
    case StoredFiles::ReadResult::Missing: break;
    }
    // No current file: only a previous one means a write was cut between its renames.
    switch (StoredFiles::read(storage::Layout::BootGuardPrevious, file, sizeof file, bytes)) {
    case StoredFiles::ReadResult::Missing: return State::Clear;
    case StoredFiles::ReadResult::StorageError: return State::Unreadable;
    default: return State::Pending;
    }
}
bool BootGuard::write(uint8_t state) {
    const zt_guard_t guard{GuardedRunMode, state};
    char file[16];
    const size_t bytes = zt_save_guard(&guard, reinterpret_cast<uint8_t *>(file), sizeof file);
    return bytes && fs_.mounted() && storage::ensureDirectory(storage::Layout::Settings) == FR_OK &&
           StoredFiles::write(storage::Layout::BootGuardFile, file, bytes);
}
bool BootGuard::arm() { return write(Starting); }
bool BootGuard::confirm() { return write(Confirmed); }
bool BootGuard::stop() { return write(Stopped); }

BootGuard::Start BootGuard::start(uint32_t requested, Setting &setting) {
    constexpr TextId Unavailable = TextId::BootGuardUnavailable, None = TextId::Count;
    if (requested != GuardedRunMode) return {requested, false, None};
    switch (read()) {
    case State::Clear: return arm() ? Start{requested, true, None} : Start{0, false, Unavailable};
    case State::Unreadable: return {0, false, Unavailable}; // Not evidence of a failed start: nothing written.
    case State::Pending: break;
    }
    // An unconfirmed start forces the default profile.
    if (!setting.saveRunMode(0)) return {0, false, TextId::BootGuardNotConfirmed};
    stop(); // Safe only now: the default is already saved. A failed write leaves a harmless marker.
    return {0, false, TextId::BootGuardNotConfirmedSaved};
}
} // namespace openosc
