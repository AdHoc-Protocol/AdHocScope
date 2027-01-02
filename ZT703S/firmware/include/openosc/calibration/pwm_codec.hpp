#pragma once
#include "openosc/calibration/pwm_profile.hpp"
#include "openosc/calibration/calibration_file.hpp"
#include "openosc/storage/layout.hpp"
#include <cstddef>

namespace openosc::calibration {
// scope_pwm.adh: pack SavedPwm.
class PwmCodec {
public:
    using Profile = PwmProfile;
    static constexpr const char *Path = storage::Layout::PwmFile, *Previous = storage::Layout::PwmPrevious;
    static constexpr size_t MaxBytes = 384;
    static constexpr CalibrationFileText Text{TextId::CalInvalidHardwareZero, TextId::CalCannotReadHardwareZeroJson, TextId::CalCannotSaveHardwareZeroJson, TextId::CalCannotPreserveInvalidHardwareZeroJson, TextId::CalHardwareZeroLoadedFileRestoreFailed};
    static PwmProfile empty(const CalibrationData &factory) { PwmProfile profile; profile.factoryCrc = factory.crc(); return profile; }
    static bool parse(const char *text, size_t bytes, const CalibrationData &factory, PwmProfile &output);
    static size_t encode(const PwmProfile &values, const CalibrationData &factory, char *output, size_t capacity);
};
} // namespace openosc::calibration
