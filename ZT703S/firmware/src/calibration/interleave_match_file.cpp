#include "openosc/calibration/interleave_match_file.hpp"
#include "../adhoc/files.h"
#include "openosc/acquisition/ranges.hpp"
#include "openosc/calibration/interleave_profile.hpp"
#include "openosc/settings/run_mode.hpp"
#include "openosc/settings/scratch.hpp"
#include "openosc/storage/directories.hpp"
#include "openosc/storage/stored_files.hpp"
#include "openosc/storage/layout.hpp"

namespace openosc::calibration {
namespace {
StoredFiles::ReadResult readProfile(char *text, size_t capacity, size_t &bytes) {
    const auto result = StoredFiles::read(storage::Layout::InterleaveMatchFile, text, capacity, bytes);
    if (result != StoredFiles::ReadResult::Missing) return result;
    return StoredFiles::read(storage::Layout::InterleaveMatchPrevious, text, capacity, bytes);
}
}
bool InterleaveMatchProfiles::load(uint16_t factoryCrc, const uint32_t uid[3]) {
    if (!empty()) return false;
    ScratchWorkspace::Text text;
    size_t bytes = 0;
    return text && readProfile(text.data(), MaxBytes + 1, bytes) ==
                       StoredFiles::ReadResult::Complete && parse(text.data(), bytes, factoryCrc, uid);
}

bool InterleaveMatchProfiles::parse(const char *text, size_t bytes, uint16_t factoryCrc, const uint32_t uid[3]) {
    static_assert(MaxProfiles == ZT_FRONTS && scope::InterleaveMatch::Taps == ZT_TAPS, "The arrays of the description");
    zt_match_t file;
    if (!empty() || !zt_load_match(reinterpret_cast<const uint8_t *>(text), bytes, &file) || file.factory_crc != factoryCrc ||
        file.serial[0] != uid[0] || file.serial[1] != uid[1] || file.serial[2] != uid[2] || !file.count ||
        file.count > MaxProfiles)
        return false;
    InterleaveMatchProfiles candidate;
    for (unsigned n = 0; n < file.count; ++n) {
        const auto &item = file.fronts[n];
        auto &entry = candidate.entries_[candidate.count_];
        entry.clockMhz = item.clock_mhz;
        entry.rate = {file.rates[2 * n], file.rates[2 * n + 1]};
        entry.rangeMv = item.range_mv;
        entry.position = item.position;
        const uint32_t clock = uint32_t(entry.clockMhz) * 1000000U;
        const uint32_t timer = clock / RunMode::TimerDivider;
        const auto divider = interleaveDividerAt(timer);
        if (!InterleaveProfile::timing(clock, divider) || !entry.rate.valid() ||
            entry.rate.value() > double(timer) * 2 / divider ||
            !scope::VoltageRanges::contains(entry.rangeMv) || entry.position < 0 || entry.position > 160)
            return false;
        entry.coupling = static_cast<scope::Coupling>(item.ac);
        for (unsigned i = 0; i < scope::InterleaveMatch::Taps; ++i) entry.filter.q15[i] = file.taps[n * ZT_TAPS + i];
        scope::ChannelMetadata channel;
        channel.millivoltsPerDivision = entry.rangeMv;
        channel.coupling = entry.coupling;
        channel.analogPosition = entry.position;
        if (!entry.filter.valid() || candidate.find(clock, entry.rate, channel)) return false;
        ++candidate.count_;
    }
    *this = candidate;
    return true;
}

DataStatus InterleaveMatchProfiles::save(uint32_t clockHz, const Rational &rate, const scope::ChannelMetadata &channel,
                                         const scope::InterleaveMatch &filter, const uint32_t uid[3]) {
    const uint32_t timer = clockHz / RunMode::TimerDivider;
    const auto divider = interleaveDividerAt(timer);
    if (!InterleaveProfile::timing(clockHz, divider) || !rate.valid() || rate.value() > double(timer) * 2 / divider ||
        !channel.calibrated || !scope::VoltageRanges::contains(channel.millivoltsPerDivision) ||
        channel.analogPosition < 0 || channel.analogPosition > 160 || unsigned(channel.coupling) > 1 || !filter.valid())
        return DataStatus::InvalidArgument;
    InterleaveMatchProfiles candidate;
    ScratchWorkspace::Text text;
    if (!text) return DataStatus::Busy;
    const auto path = storage::Layout::InterleaveMatchFile;
    size_t bytes = 0;
    const auto read = readProfile(text.data(), MaxBytes + 1, bytes);
    // Read disk each time: another profile may have been saved since this boot.
    if (read == StoredFiles::ReadResult::Complete) {
        if (!candidate.parse(text.data(), bytes, channel.calibrationCrc, uid)) return DataStatus::InvalidPacket;
    } else if (read != StoredFiles::ReadResult::Missing) return DataStatus::IoError;
    const auto *existing = candidate.find(clockHz, rate, channel);
    if (!existing && candidate.count_ == MaxProfiles) return DataStatus::NoSpace;
    unsigned index = 0;
    if (existing) {
        while (&candidate.entries_[index].filter != existing) ++index;
    } else index = candidate.count_++;
    candidate.entries_[index] = {rate, uint16_t(clockHz / 1000000), uint16_t(channel.millivoltsPerDivision),
                                 channel.analogPosition, channel.coupling, filter};
    {
        zt_match_t file{};
        file.factory_crc = channel.calibrationCrc;
        for (unsigned i = 0; i < 3; ++i) file.serial[i] = uid[i];
        file.count = uint8_t(candidate.count_);
        for (unsigned n = 0; n < candidate.count_; ++n) {
            const auto &entry = candidate.entries_[n];
            file.fronts[n] = {entry.clockMhz, entry.rangeMv, entry.position, entry.coupling != scope::Coupling(0)};
            file.rates[2 * n] = entry.rate.numerator;
            file.rates[2 * n + 1] = entry.rate.denominator;
            for (unsigned i = 0; i < scope::InterleaveMatch::Taps; ++i) file.taps[n * ZT_TAPS + i] = entry.filter.q15[i];
        }
        bytes = zt_save_match(&file, reinterpret_cast<uint8_t *>(text.data()), MaxBytes);
    }
    if (!bytes || storage::ensureDirectory(storage::Layout::Calibration) != FR_OK) return DataStatus::IoError;
    return StoredFiles::write(path, text.data(), bytes) ? DataStatus::Ok : DataStatus::IoError;
}
} // namespace openosc::calibration
