#include "openosc/calibration/interleave_file.hpp"
#include "../adhoc/files.h"

namespace openosc::calibration {
static_assert(InterleaveProfile::Clocks <= ZT_CLOCKS, "The array of the description");

bool InterleaveCodec::parse(const char *text,size_t bytes,const CalibrationData &factory,InterleaveProfile &output) {
    zt_interleave_t file;
    if (!zt_load_interleave(reinterpret_cast<const uint8_t *>(text),bytes,&file) || file.factory_crc!=factory.crc() ||
        file.count>InterleaveProfile::Clocks) return false;
    InterleaveProfile candidate; candidate.factoryCrc=factory.crc();
    candidate.enabled=file.enabled; candidate.offset=file.offset;
    for (unsigned i=0;i<file.count;++i) {
        const auto &entry=file.clocks[i];
        const uint32_t hz=uint32_t(entry.core_mhz)*1000000U;
        if (!InterleaveProfile::timing(hz,entry.adc_divider) || candidate.at(hz,entry.adc_divider)) return false;
        candidate.clocked[candidate.clockedCount++]={entry.core_mhz,entry.adc_divider,entry.offset};
    }
    if (!candidate.valid(factory)) return false;
    output=candidate;
    return true;
}
size_t InterleaveCodec::encode(const InterleaveProfile &values,const CalibrationData &factory,char *output,size_t capacity) {
    if (!values.valid(factory) || !output) return 0;
    zt_interleave_t file{};
    file.factory_crc=values.factoryCrc; file.enabled=values.enabled; file.offset=values.offset;
    file.count=values.clockedCount;
    for (unsigned i=0;i<values.clockedCount;++i)
        file.clocks[i]={values.clocked[i].coreMhz,values.clocked[i].adcDivider,values.clocked[i].offset};
    return zt_save_interleave(&file,reinterpret_cast<uint8_t *>(output),capacity);
}
} // namespace openosc::calibration
