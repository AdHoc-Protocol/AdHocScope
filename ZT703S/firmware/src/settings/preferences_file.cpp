#include "openosc/settings/preferences_file.hpp"
#include "openosc/i18n/text.hpp"
#include "openosc/storage/saved_files.hpp"
#include "openosc/settings/scratch.hpp"
#include "openosc/storage/directories.hpp"
#include "openosc/storage/stored_files.hpp"

namespace openosc {
bool PreferencesFile::readValid(const char* path, Preferences& output, bool& storageError, generator::AwgFilename *file) const {
    static_assert(saved::SettingsBytes + 1 <= ScratchWorkspace::TextCapacity);
    ScratchWorkspace::Text file_; size_t bytes = 0; // Off the stack (ScratchWorkspace).
    if (!file_) { storageError = true; return false; } // Busy, not invalid.
    const auto read = StoredFiles::read(path, file_.data(), saved::SettingsBytes + 1, bytes);
    storageError = read == StoredFiles::ReadResult::StorageError;
    return read == StoredFiles::ReadResult::Complete && saved::decode(file_.data(), bytes, output, file);
}
bool PreferencesFile::load(bool keepAwg) {
    // A busy workspace is unreadable now: nothing changes, nothing is archived or written.
    if (!ScratchWorkspace::idle()) { error_ = TextId::MsgCannotReadSettingsJson; repaired_ = restored_ = false; return false; }
    values_ = Preferences{}; error_ = TextId::Count; repaired_ = restored_ = false;
    if (!fs_.mounted()) { error_ = TextId::MsgSettingsDiskIsNotAvailable; return false; }
    bool storageError = false;
    Preferences candidate;
    auto *file = keepAwg ? nullptr : &awgFile_;
    // A valid primary: read only, nothing written (SETCOPY is written by save(), the shutdown's).
    if (readValid(Path, candidate, storageError, file)) { values_ = candidate; return true; }
    if (storageError) { error_ = TextId::MsgCannotReadSettingsJson; return false; }
    FILINFO info{};
    if (!fs_.readOnly() && f_stat(Path, &info) == FR_OK) { // Present but invalid: kept aside, never overwritten.
        if (!StoredFiles::archiveBad(Path)) { error_ = TextId::MsgCannotPreserveInvalidSettings; return false; }
        repaired_ = true;
    }
    // The previous file, then SETCOPY and its previous.
    // A missing or invalid primary is repaired by the save below (with SETCOPY): the one start-up write.
    const char *const files[] = {Path, storage::Layout::SettingsCopy};
    char previous[StoredFiles::PathBytes];
    for (unsigned i = 1; i < 4; ++i) {
        const char *const path = !(i & 1) ? files[i / 2] : StoredFiles::previousPath(files[i / 2], previous, sizeof previous) ? previous : nullptr;
        if (!path) continue;
        if (readValid(path, candidate, storageError, file)) { values_ = candidate; restored_ = true; break; }
        if (storageError) { error_ = TextId::MsgCannotReadSettingsJson; return false; }
    }
    if (!restored_ && file) file->set(nullptr);
    return fs_.readOnly() ? restored_ : save(values_);
}
bool PreferencesFile::save(const Preferences& values, bool forgetAwg) {
    error_ = TextId::Count;
    if (fs_.readOnly()) { error_ = TextId::MsgCheckFatRecovery; return false; }
    if (!fs_.mounted() || storage::ensureDirectory(storage::Layout::Settings) != FR_OK) { error_ = TextId::MsgSettingsDiskIsNotAvailable; return false; }
    {
        ScratchWorkspace::Text file; // Off the stack (ScratchWorkspace); released before backup() takes it.
        const size_t bytes = file ? saved::encode(values, forgetAwg ? nullptr : awgFile(), file.data(), saved::SettingsBytes) : 0;
        if (!bytes || !StoredFiles::write(Path, file.data(), bytes)) { error_ = TextId::MsgCannotSaveSettingsJson; return false; }
    }
    if (forgetAwg) awgFile_.set(nullptr);
    values_ = values;
    Preferences check; bool storageError = false; // The copy only from a file that reads back valid.
    if (readValid(Path, check, storageError)) backup(); // At the save (power-off), not as a boot-time NOR write.
    return true;
}
// After a save whose file reads back valid (the shutdown's, or the start-up repair of a missing or invalid
// primary); written only when it differs. Never on an ordinary load.
void PreferencesFile::backup() {
    ScratchWorkspace::Text file;
    const size_t bytes = file ? saved::encode(values_, awgFile(), file.data(), saved::SettingsBytes) : 0;
    if (!bytes || storage::ensureDirectory(storage::Layout::SettingsCopyDirectory) != FR_OK) return;
    StoredFiles::write(storage::Layout::SettingsCopy, file.data(), bytes); // Writes nothing when it is the same.
}
}
