#pragma once
#include "openosc/calibration/calibration_file.hpp"
#include "openosc/calibration/pwm_codec.hpp"

namespace openosc::calibration {
// The hardware-zero profile on the calibration disk (scope_pwm.adh, as ZeroFile).
class PwmFile final : public CalibrationFile<PwmCodec> {
public:
    using CalibrationFile::CalibrationFile;
};
} // namespace openosc::calibration
