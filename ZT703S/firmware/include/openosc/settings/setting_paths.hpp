#pragma once
#include "openosc/settings/preferences.hpp"
#include <cstddef>
#include <cstdint>

namespace openosc {
// The Settings pages' values by their keys ("display.battery", "scope.keys.f4_hold", "power_off_minutes"),
// for SYSTem:SET (GitHub #333). A value is written as 65, true or "volts". A write is checked as the settings
// are at power-on (Preferences::valid with that one value), read back, and kept only when it is one of the
// menu's own choices; the result differs from the settings in force in that setting alone.
class SettingPaths {
public:
    enum class Status : uint8_t {
        Ok,
        Unknown,     // No such setting (or, for keys(), no setting under that path).
        Unavailable, // A setting this board's menu does not show.
        Type,        // Not the setting's kind of value (a number, true/false, a quoted name).
        Range,       // A number the settings or the menu do not take.
        Illegal,     // A name (or true/false) the settings or the menu do not take.
        Busy,        // The workspace is in use.
    };
    struct Setting;
    static const Setting *find(const char *path);
    static const char *path(const Setting &setting);
    // Run mode, interleave and record memory: the capture restarts with the new value.
    static bool capture(const Setting &setting);
    static bool runMode(const Setting &setting); // Settings > Performance > Run mode (applySettings' committed row).
    // The value in force.
    static Status read(const Preferences &values, const Setting &setting, char *out, size_t size);
    // `current` with `value` (65, true/ON/1, "volts") in that setting; changes: it differs from current.
    static Status choose(const Preferences &current, const Setting &setting, const char *value, Preferences &chosen, bool &changes);
    // Both hold the same value of the setting.
    static bool same(const Preferences &a, const Preferences &b, const Setting &setting);
    // From `start`: the menu's choices of a setting (true/false; none for a number
    // without fixed choices), or the quoted paths of the settings under a path ("" all, "display",
    // "scope.keys"). `out`: the items, comma-separated; `count` of `total` fit.
    static Status keys(const Preferences &values, const char *path, uint32_t start, char *out, size_t size,
                       uint32_t &count, uint32_t &total);
};
} // namespace openosc
