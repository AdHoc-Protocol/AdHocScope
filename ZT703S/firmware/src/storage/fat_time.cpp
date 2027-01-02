#if defined(__arm__)
#include "ff.h"
#if defined(OPENOSC_APPLICATION)
#include "openosc/companion/link.hpp"
#include "openosc/platform/board.hpp"
#include "openosc/storage/fat_time.hpp"
#include <time.h>
#endif

extern "C" DWORD get_fattime() {
#if defined(OPENOSC_APPLICATION)
    using namespace openosc;
    // FAT stores the wall clock: the module's UTC moved by the chosen time zone (Wireless Module > Time zone).
    const time_t seconds = companion::link().localTime(Board::milliseconds());
    // 1980-01-01 .. 2107-12-31: what FAT can say.
    if (seconds >= 315532800 && int64_t(seconds) < 4354819200LL) return openosc::storage::fatTime(uint64_t(seconds));
#endif
    return 0; // Leave FAT timestamps unset until a clock has been synchronized.
}
#endif
