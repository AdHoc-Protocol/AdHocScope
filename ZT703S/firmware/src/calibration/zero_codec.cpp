#include "openosc/calibration/zero_codec.hpp"
#include "../adhoc/files.h"
#include <cstring>

namespace openosc::calibration {
static_assert(sizeof ZeroProfile::codes == sizeof zt_zero_t::codes, "The array of the description");

bool ZeroCodec::parse(const char *text,size_t bytes,uint16_t factoryCrc,ZeroProfile &output) {
    zt_zero_t file;
    if (!zt_load_zero(reinterpret_cast<const uint8_t *>(text),bytes,&file) || file.factory_crc!=factoryCrc) return false;
    ZeroProfile candidate; candidate.factoryCrc=factoryCrc; candidate.enabled=file.enabled;
    std::memcpy(candidate.codes,file.codes,sizeof file.codes);
    if (!candidate.valid()) return false;
    output=candidate;
    return true;
}
size_t ZeroCodec::encode(const ZeroProfile &values,char *output,size_t capacity) {
    if (!values.valid() || !output) return 0;
    zt_zero_t file{values.factoryCrc,values.enabled,{}};
    std::memcpy(file.codes,values.codes,sizeof file.codes);
    return zt_save_zero(&file,reinterpret_cast<uint8_t *>(output),capacity);
}
} // namespace openosc::calibration
