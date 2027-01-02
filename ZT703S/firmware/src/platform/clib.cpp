// Text formatting by LVGL's own formatter, which the interface links anyway, in place of newlib's stdio: no
// _svfprintf_r and its reentrancy data, no allocator hooks. No %f, as with newlib-nano before it.
#include "lvgl.h"
#include <cstdarg>
#include <cstddef>
#include <cstdint>

namespace {
// ASCII is all the names compared here hold; newlib's versions bring its 257-byte character table.
unsigned lower(char c) { return unsigned(c - 'A') < 26 ? unsigned(c) + 32U : uint8_t(c); }
}

extern "C" {
__attribute__((used, externally_visible)) int strncasecmp(const char *a, const char *b, size_t count) noexcept {
    for (; count; --count, ++a, ++b) {
        const unsigned x = lower(*a), y = lower(*b);
        if (x != y || !x) return int(x) - int(y);
    }
    return 0;
}
__attribute__((used, externally_visible)) int strcasecmp(const char *a, const char *b) noexcept { return strncasecmp(a, b, SIZE_MAX); }
__attribute__((used, externally_visible)) int vsnprintf(char *out, size_t size, const char *format, va_list arguments) {
    return lv_vsnprintf(out, size, format, arguments);
}
__attribute__((used, externally_visible)) int snprintf(char *out, size_t size, const char *format, ...) {
    va_list arguments;
    va_start(arguments, format);
    const int length = lv_vsnprintf(out, size, format, arguments);
    va_end(arguments);
    return length;
}
}
