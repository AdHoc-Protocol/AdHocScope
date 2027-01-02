#include "openosc/calibration/zero_file.hpp"
#include "openosc/storage/directories.hpp"
#include "openosc/storage/layout.hpp"
#include "openosc/calibration/zero_codec.hpp"
#include "openosc/storage/stored_files.hpp"
#include "openosc/calibration/profile_store.hpp"
#include "openosc/settings/scratch.hpp"

namespace openosc::calibration {
bool ZeroFile::save(const ZeroProfile &values) {
    error_=TextId::Count;
    if (!values.valid() || values.factoryCrc!=factoryCrc_) { error_=TextId::CalInvalidZeroCorrection; return false; }
    if (!fs_.mounted() || storage::ensureDirectory(storage::Layout::Calibration) != FR_OK) { error_=TextId::CalCalibrationDiskUnavailable; return false; }
    ScratchWorkspace::Text json; // Off the stack (ScratchWorkspace).
    const size_t bytes=json ? ZeroCodec::encode(values,json.data(),ZeroCodec::MaxBytes+1) : 0;
    if (!bytes || !StoredFiles::write(Path,json.data(),bytes)) { error_=TextId::CalCannotSaveScopeZeroJson; return false; }
    values_=values; loaded_=true;
    return true;
}
bool ZeroFile::load(uint16_t factoryCrc) {
    // A busy workspace is unreadable now: the profile in force (and loaded()), the file and its
    // names stay; the same load passes once the workspace is idle.
    if (!ScratchWorkspace::idle()) { error_=TextId::CalCannotReadScopeZeroJson; repaired_=false; return false; }
    loaded_=read(factoryCrc);
    return loaded_;
}
bool ZeroFile::read(uint16_t factoryCrc) {
    factoryCrc_=factoryCrc; error_=TextId::Count; repaired_=false;
    if (values_.factoryCrc!=factoryCrc) { values_={}; values_.factoryCrc=factoryCrc; }
    if (!fs_.mounted()) { error_=TextId::CalCalibrationDiskUnavailable; return false; }
    static_assert(ZeroCodec::MaxBytes+1<=ScratchWorkspace::TextCapacity);
    ZeroProfile candidate; candidate.factoryCrc=factoryCrc;
    using Load=ProfileStore::Load;
    Load load;
    {   // The text is held only while the file is read: a restoring save() takes it again.
        ScratchWorkspace::Text json;
        if (!json) { error_=TextId::CalCannotReadScopeZeroJson; return false; }
        load=ProfileStore::load(Path,Previous,json.data(),ZeroCodec::MaxBytes+1,repaired_,[&](const char *text,size_t bytes) {
            return ZeroCodec::parse(text,bytes,factoryCrc,candidate); });
    }
    switch (load) {
    case Load::Current: values_=candidate; return true;
    case Load::Previous:
        // Recovery after a power loss between the two renames. Keep the
        // verified previous profile usable even if restoring its name fails.
        values_=candidate;
        if (!save(candidate)) error_=TextId::CalZeroLoadedFileRestoreFailed;
        return true;
    case Load::StorageError: error_=TextId::CalCannotReadScopeZeroJson; return false;
    case Load::ArchiveError: error_=TextId::CalCannotPreserveInvalidZeroJson; return false;
    case Load::Repaired:
        candidate={}; candidate.factoryCrc=factoryCrc;
        return save(candidate);
    case Load::Missing: break;
    }
    values_={}; values_.factoryCrc=factoryCrc; // An absent optional file means the original factory zero.
    return true;
}
} // namespace openosc::calibration
