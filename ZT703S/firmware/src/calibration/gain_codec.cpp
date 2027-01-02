#include "openosc/calibration/gain_file.hpp"
#include "../adhoc/files.h"
#include <cstring>

namespace openosc::calibration {
static_assert(sizeof GainProfile::gain == sizeof zt_gain_t::gain, "The array of the description");

bool GainCodec::parse(const char *text,size_t bytes,const CalibrationData &factory,GainProfile &output) {
    zt_gain_t file;
    if (!zt_load_gain(reinterpret_cast<const uint8_t *>(text),bytes,&file) || file.factory_crc!=factory.crc()) return false;
    GainProfile candidate; candidate.factoryCrc=factory.crc(); candidate.enabled=file.enabled;
    std::memcpy(candidate.gain,file.gain,sizeof file.gain);
    if (!candidate.valid(factory)) return false;
    output=candidate;
    return true;
}
size_t GainCodec::encode(const GainProfile &values,const CalibrationData &factory,char *output,size_t capacity) {
    if (!values.valid(factory) || !output) return 0;
    zt_gain_t file{values.factoryCrc,values.enabled,{}};
    std::memcpy(file.gain,values.gain,sizeof file.gain);
    return zt_save_gain(&file,reinterpret_cast<uint8_t *>(output),capacity);
}
} // namespace openosc::calibration
