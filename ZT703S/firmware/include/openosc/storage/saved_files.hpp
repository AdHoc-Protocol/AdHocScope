#pragma once
// The settings and the theme as their files hold them: packs of connection Stored ( src/adhoc/files.h ). The other
// files ( calibrations, parts check, start guard ) are mapped where they are used.
#include "openosc/generator/awg_filename.hpp"
#include "openosc/settings/preferences.hpp"
#include "openosc/settings/theme.hpp"
#include <cstddef>

namespace openosc::saved {
constexpr size_t SettingsBytes = 1024, ThemeBytes = 1536; // No file of the kind is longer.

// Bytes written to `output`; 0: the values are not valid, or no room.
size_t encode(const Preferences &values, const char *awg, char *output, size_t capacity);
// false: not a whole settings file, or values this firmware does not take. `awg` - nullptr: not wanted.
bool decode(const char *input, size_t bytes, Preferences &output, generator::AwgFilename *awg);
size_t encode(const Theme &theme, char *output, size_t capacity);
bool decode(const char *input, size_t bytes, Theme &output);
} // namespace openosc::saved
