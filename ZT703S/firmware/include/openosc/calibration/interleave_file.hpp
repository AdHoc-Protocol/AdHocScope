#pragma once
#include "openosc/calibration/interleave_profile.hpp"
#include "openosc/calibration/calibration_file.hpp"
#include <cstddef>

namespace openosc::calibration {
// scope_interleave.adh: pack SavedInterleave.
class InterleaveCodec {
public:
    using Profile = InterleaveProfile;
    static constexpr const char *Path = storage::Layout::InterleaveFile, *Previous = storage::Layout::InterleavePrevious;
    static constexpr size_t MaxBytes = 128;
    static constexpr CalibrationFileText Text{TextId::CalInvalidInterleaveOffset, TextId::CalCannotReadInterleaveJson, TextId::CalCannotSaveInterleaveJson, TextId::CalCannotPreserveInvalidInterleaveJson, TextId::CalInterleaveLoadedFileRestoreFailed};
    static InterleaveProfile empty(const CalibrationData &factory) { InterleaveProfile profile; profile.factoryCrc = factory.crc(); return profile; }
    static bool parse(const char *text, size_t bytes, const CalibrationData &factory, InterleaveProfile &output);
    static size_t encode(const InterleaveProfile &values, const CalibrationData &factory, char *output, size_t capacity);
};
class InterleaveFile final : public CalibrationFile<InterleaveCodec> {
public:
    using CalibrationFile::CalibrationFile;
};
} // namespace openosc::calibration
