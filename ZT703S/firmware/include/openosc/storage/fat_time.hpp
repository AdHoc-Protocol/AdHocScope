#pragma once
#include <cstdint>

namespace openosc::storage {
// The FAT date and time of `seconds` since 1970, which lie in 1980..2107: the calendar by arithmetic, in place of
// the C library's gmtime_r and its struct tm.
constexpr uint32_t fatTime(uint64_t seconds) {
    const uint32_t days = uint32_t(seconds >> 7) / 675U; // 86400 = 128 x 675: no 64-bit division.
    const uint32_t rest = uint32_t(seconds - uint64_t(days) * 86400U);
    // Days since 1 March of year 0: in such a year February, and its leap day, come last.
    const uint32_t shifted = days + 719468U, era = shifted / 146097U, day = shifted - era * 146097U;
    const uint32_t year = (day - day / 1460U + day / 36524U - day / 146096U) / 365U;
    const uint32_t ofYear = day - (365U * year + year / 4U - year / 100U);
    const uint32_t march = (5U * ofYear + 2U) / 153U; // 0: March.
    const uint32_t date = ofYear - (153U * march + 2U) / 5U + 1U, month = march < 10 ? march + 3 : march - 9;
    return (era * 400U + year + (month <= 2) - 1980U) << 25 | month << 21 | date << 16 |
           (rest / 3600U) << 11 | (rest / 60U % 60U) << 5 | rest % 60U / 2U;
}
} // namespace openosc::storage
