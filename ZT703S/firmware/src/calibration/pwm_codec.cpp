#include "openosc/calibration/pwm_codec.hpp"
#include "../adhoc/files.h"
#include <cstring>

namespace openosc::calibration {
static_assert(sizeof PwmProfile::compare == sizeof zt_pwm_t::compare, "The array of the description");

bool PwmCodec::parse(const char *text,size_t bytes,const CalibrationData &factory,PwmProfile &output) {
    zt_pwm_t file;
    if (!zt_load_pwm(reinterpret_cast<const uint8_t *>(text),bytes,&file) || file.factory_crc!=factory.crc()) return false;
    PwmProfile candidate; candidate.factoryCrc=factory.crc(); candidate.enabled=file.enabled;
    std::memcpy(candidate.compare,file.compare,sizeof file.compare);
    if (!candidate.valid(factory)) return false;
    output=candidate;
    return true;
}
size_t PwmCodec::encode(const PwmProfile &values,const CalibrationData &factory,char *output,size_t capacity) {
    if (!values.valid(factory) || !output) return 0;
    zt_pwm_t file{values.factoryCrc,values.enabled,{}};
    std::memcpy(file.compare,values.compare,sizeof file.compare);
    return zt_save_pwm(&file,reinterpret_cast<uint8_t *>(output),capacity);
}
} // namespace openosc::calibration
