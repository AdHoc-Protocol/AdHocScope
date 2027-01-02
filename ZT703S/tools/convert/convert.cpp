// The JSON files of OpenOSC 0.24 as the files this firmware reads. Run on the computer, over the instrument's
// disk (Recovery's USB disk) or a copy of it:
//   zt703s-convert <disk root> [--force]
// Each file is read as the old firmware read it (the upstream parsers themselves), written as a pack beside
// it (.adh) and read back. The .json files stay. An existing .adh is kept unless --force.
// The themes of the list in /openosc/UI ( a folder with a theme.json, or a .json file of its own ) convert the same way.
// The calibration files carry their factory CRC over: the firmware checks it, and the values, when it reads
// them, as it did with the JSON.
#include "../../firmware/src/adhoc/files.h"
#include "openosc/acquisition/ranges.hpp"
#include "openosc/calibration/interleave_profile.hpp"
#include "openosc/calibration/pwm_profile.hpp"
#include "openosc/calibration/gain_profile.hpp"
#include "openosc/calibration/zero_profile.hpp"
#include "openosc/measurement/dmm/qc_statistics.hpp"
#include "openosc/measurement/meter_function.hpp"
#include "openosc/settings/preferences_json.hpp"
#include "openosc/settings/theme.hpp"
#include "openosc/settings/theme_json.hpp"
#include "openosc/storage/saved_files.hpp"
#include <ArduinoJson.h>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <string>
#include <vector>

using namespace openosc;

namespace {
std::string root;
bool force = false;
unsigned written = 0, kept = 0, failed = 0;

bool readFile(const std::string &path, std::string &text) {
    FILE *f = std::fopen(path.c_str(), "rb");
    if (!f) return false;
    text.clear();
    char block[4096];
    for (size_t n; (n = std::fread(block, 1, sizeof block, f)) > 0;) text.append(block, n);
    std::fclose(f);
    return true;
}
bool writeFile(const std::string &path, const void *data, size_t size) {
    FILE *f = std::fopen(path.c_str(), "wb");
    if (!f) return false;
    const bool ok = std::fwrite(data, 1, size, f) == size;
    return std::fclose(f) == 0 && ok;
}
// The first of `sources` that `encode` takes becomes `target`. encode(text) -> the file's bytes, empty: refused.
template <class Encode> void convert(const char *target, const std::vector<const char *> &sources, Encode encode) {
    const std::string to = root + target;
    std::string text, old;
    if (!force && readFile(to, old)) {
        std::printf("kept     %s (--force replaces it)\n", target);
        ++kept;
        return;
    }
    bool found = false;
    for (const char *source : sources) {
        if (!readFile(root + source, text)) continue;
        found = true;
        const std::vector<uint8_t> file = encode(text);
        if (file.empty()) {
            std::printf("refused  %s: the old firmware would not have taken it either\n", source);
            continue;
        }
        std::string back;
        if (!writeFile(to, file.data(), file.size()) || !readFile(to, back) || back.size() != file.size() ||
            std::memcmp(back.data(), file.data(), file.size())) {
            std::printf("FAILED   %s not written\n", target);
            ++failed;
            return;
        }
        std::printf("written  %s from %s (%zu -> %zu bytes)\n", target, source, text.size(), file.size());
        ++written;
        return;
    }
    if (found) ++failed;
}
std::vector<uint8_t> packed(const uint8_t *data, size_t size) { return std::vector<uint8_t>(data, data + size); }

std::vector<uint8_t> settings(const std::string &text) {
    Preferences values;
    generator::AwgFilename awg;
    if (!PreferencesJson::parse(text.data(), text.size(), values, &awg)) return {};
    char file[saved::SettingsBytes], again[saved::SettingsBytes];
    const size_t size = saved::encode(values, awg.get(), file, sizeof file);
    Preferences decoded;
    generator::AwgFilename name;
    if (!size || !saved::decode(file, size, decoded, &name)) {
        std::printf("FAILED   settings do not go into the file and back (%zu bytes)\n", size);
        return {};
    }
    // Read back: the pack holds what the parser read, and writes the same bytes again.
    if (saved::encode(decoded, name.get(), again, sizeof again) != size || std::memcmp(file, again, size)) {
        std::printf("FAILED   the settings file is not the same when written again\n");
        return {};
    }
    char before[PreferencesJson::MaxBytes + 1], after[PreferencesJson::MaxBytes + 1];
    const size_t a = PreferencesJson::encode(values, before, sizeof before, false, awg.get());
    const size_t b = PreferencesJson::encode(decoded, after, sizeof after, false, name.get());
    if (!a || a != b || std::memcmp(before, after, a)) {
        std::printf("FAILED   settings read back differently:\n%s\n%s\n", before, after);
        return {};
    }
    return packed(reinterpret_cast<const uint8_t *>(file), size);
}
std::vector<uint8_t> theme(const std::string &text) {
    static Theme values, decoded;
    values = Theme{};
    decoded = Theme{};
    if (!ThemeParser::parse(text.data(), text.size(), values)) return {};
    char file[saved::ThemeBytes], again[saved::ThemeBytes];
    const size_t size = saved::encode(values, file, sizeof file);
    if (!size || !saved::decode(file, size, decoded) || saved::encode(decoded, again, sizeof again) != size ||
        std::memcmp(file, again, size))
        return {};
    // Nothing of the theme may be lost: the old encoder says the same of both.
    static char before[ThemeParser::MaxBytes + 1], after[ThemeParser::MaxBytes + 1];
    const size_t a = ThemeJson::encode(values, before, sizeof before), b = ThemeJson::encode(decoded, after, sizeof after);
    if (!a || a != b || std::memcmp(before, after, a)) {
        std::printf("FAILED   theme read back differently:\n%s\n%s\n", before, after);
        return {};
    }
    return packed(reinterpret_cast<const uint8_t *>(file), size);
}
// The parts check, read as the old qc_settings.cpp read it.
std::vector<uint8_t> qc(const std::string &text) {
    DynamicJsonDocument document(32768);
    if (deserializeJson(document, text)) return {};
    const auto top = document.as<JsonObjectConst>();
    const unsigned legacy = top["function"] | MeterFunctionCount; // Original single-function file.
    zt_qc_t file{};
    for (unsigned i = 0; i < MeterFunctionCount && i < ZT_CHECKS; ++i) {
        const auto profile = i == legacy ? top : top[MeterFunctions[i].key].as<JsonObjectConst>();
        if (!dmm::QcSettings::supported(dmm::Function(i)) || !profile) continue;
        dmm::QcSettings s;
        s.function = dmm::Function(i);
        auto &check = file.checks[i];
        check.beep = profile["beep"] | true;
        check.directional = profile["directional"] | false;
        check.limits = profile["mode"] == 1;
        s.mode = check.limits ? dmm::QcMode::Limits : dmm::QcMode::Tolerance;
        check.tolerance_permille = s.tolerancePermille = profile["tolerance"] | uint16_t(50);
        check.cpk_on_screen = profile["cpk_on_screen"] | false;
        const unsigned parts = profile["statistics_parts"] | 0U;
        for (unsigned n = 0; n < dmm::QcStatistics::WindowCount; ++n)
            if (dmm::QcStatistics::Windows[n] == parts) check.window = s.statisticsWindow = uint8_t(n);
        const auto read = [&](const char *key, const char *flag, double &value) {
            if (!profile[key].is<double>() || !(profile[flag] | true)) return false;
            value = profile[key].as<double>();
            return true;
        };
        check.nominal_set = read("nominal", "nominal_set", file.values[i * 3]);
        check.low_set = read("low", "low_set", file.values[i * 3 + 1]);
        check.high_set = read("high", "high_set", file.values[i * 3 + 2]);
        s.nominal = file.values[i * 3];
        s.low = file.values[i * 3 + 1];
        s.high = file.values[i * 3 + 2];
        if (!s.valid()) {
            file.checks[i] = {};
            file.values[i * 3] = file.values[i * 3 + 1] = file.values[i * 3 + 2] = 0;
        }
    }
    uint8_t out[1024];
    return packed(out, zt_save_qc(&file, out, sizeof out));
}

// The calibration files. The positions and V/div the values were made for must be this firmware's.
bool header(JsonObjectConst top, unsigned schema) {
    return top["schema"].is<unsigned>() && top["schema"].as<unsigned>() == schema && top["enabled"].is<bool>() &&
           top["factory_crc16"].is<uint16_t>();
}
bool ranges(JsonObjectConst top) {
    const auto scales = top["millivolts_per_division"].as<JsonArrayConst>();
    if (scales.size() != calibration::ZeroProfile::Ranges) return false;
    for (unsigned r = 0; r < calibration::ZeroProfile::Ranges; ++r)
        if (scales[r].as<unsigned>() != scope::VoltageRanges::millivolts(r)) return false;
    return true;
}
bool positions(JsonObjectConst top) {
    const auto list = top["positions"].as<JsonArrayConst>();
    if (list.size() != calibration::ZeroProfile::Points) return false;
    for (unsigned p = 0; p < calibration::ZeroProfile::Points; ++p)
        if (list[p].as<int>() != calibration::ZeroProfile::Positions[p]) return false;
    return true;
}
// [channel][range][position] into the flat array of the pack.
template <class T> bool cube(JsonArrayConst channels, T *out) {
    using P = calibration::ZeroProfile;
    if (channels.size() != P::Channels) return false;
    for (unsigned c = 0; c < P::Channels; ++c) {
        const auto rows = channels[c].as<JsonArrayConst>();
        if (rows.size() != P::Ranges) return false;
        for (unsigned r = 0; r < P::Ranges; ++r) {
            const auto points = rows[r].as<JsonArrayConst>();
            if (points.size() != P::Points) return false;
            for (unsigned p = 0; p < P::Points; ++p) {
                if (!points[p].is<T>()) return false;
                *out++ = points[p].as<T>();
            }
        }
    }
    return true;
}
template <class Use> std::vector<uint8_t> calibrationFile(const std::string &text, Use use) {
    DynamicJsonDocument document(65536);
    if (deserializeJson(document, text)) return {};
    uint8_t out[1024];
    const size_t size = use(document.as<JsonObjectConst>(), out, sizeof out);
    return packed(out, size);
}
std::vector<uint8_t> zero(const std::string &text) {
    return calibrationFile(text, [](JsonObjectConst top, uint8_t *out, size_t capacity) -> size_t {
        static zt_zero_t file, back; // static and cleared: padding compares too
        std::memset(&file, 0, sizeof file);
        if (!header(top, 1) || !ranges(top) || !positions(top) || !cube(top["zero_codes"].as<JsonArrayConst>(), file.codes))
            return 0;
        file.factory_crc = top["factory_crc16"];
        file.enabled = top["enabled"];
        const size_t size = zt_save_zero(&file, out, capacity);
        return size && zt_load_zero(out, size, &back) && !std::memcmp(&back, &file, sizeof file) ? size : 0;
    });
}
std::vector<uint8_t> pwm(const std::string &text) {
    return calibrationFile(text, [](JsonObjectConst top, uint8_t *out, size_t capacity) -> size_t {
        static zt_pwm_t file, back; // static and cleared: padding compares too
        std::memset(&file, 0, sizeof file);
        if (!header(top, 1) || !ranges(top) || !positions(top) || !cube(top["compare"].as<JsonArrayConst>(), file.compare))
            return 0;
        file.factory_crc = top["factory_crc16"];
        file.enabled = top["enabled"];
        const size_t size = zt_save_pwm(&file, out, capacity);
        return size && zt_load_pwm(out, size, &back) && !std::memcmp(&back, &file, sizeof file) ? size : 0;
    });
}
std::vector<uint8_t> gain(const std::string &text) {
    return calibrationFile(text, [](JsonObjectConst top, uint8_t *out, size_t capacity) -> size_t {
        const auto channels = top["gain"].as<JsonArrayConst>();
        static zt_gain_t file, back;
        std::memset(&file, 0, sizeof file);
        if (!header(top, 1) || !ranges(top) || channels.size() != calibration::GainProfile::Channels) return 0;
        unsigned at = 0;
        for (unsigned c = 0; c < calibration::GainProfile::Channels; ++c) {
            const auto row = channels[c].as<JsonArrayConst>();
            if (row.size() != calibration::GainProfile::Ranges) return 0;
            for (unsigned r = 0; r < calibration::GainProfile::Ranges; ++r) {
                if (!row[r].is<float>()) return 0;
                file.gain[at++] = row[r];
            }
        }
        file.factory_crc = top["factory_crc16"];
        file.enabled = top["enabled"];
        const size_t size = zt_save_gain(&file, out, capacity);
        return size && zt_load_gain(out, size, &back) && !std::memcmp(&back, &file, sizeof file) ? size : 0;
    });
}
std::vector<uint8_t> interleave(const std::string &text) {
    return calibrationFile(text, [](JsonObjectConst top, uint8_t *out, size_t capacity) -> size_t {
        static zt_interleave_t file, back;
        std::memset(&file, 0, sizeof file);
        const unsigned schema = top["schema"] | 0U;
        const auto clocks = top["clocks"].as<JsonArrayConst>();
        if ((schema != 1 && schema != 2) || !header(top, schema) || !top["offset_codes"].is<float>() || clocks.size() > ZT_CLOCKS)
            return 0;
        file.factory_crc = top["factory_crc16"];
        file.enabled = top["enabled"];
        file.offset = top["offset_codes"];
        for (JsonObjectConst entry : clocks) {
            if (!entry["core_mhz"].is<uint16_t>() || !entry["adc_divider"].is<uint8_t>() || !entry["offset_codes"].is<float>())
                return 0;
            auto &clock = file.clocks[file.count++];
            clock.core_mhz = entry["core_mhz"];
            clock.adc_divider = entry["adc_divider"];
            clock.offset = entry["offset_codes"];
        }
        const size_t size = zt_save_interleave(&file, out, capacity);
        return size && zt_load_interleave(out, size, &back) && !std::memcmp(&back, &file, sizeof file) ? size : 0;
    });
}
std::vector<uint8_t> match(const std::string &text) {
    return calibrationFile(text, [](JsonObjectConst top, uint8_t *out, size_t capacity) -> size_t {
        static zt_match_t file, back;
        std::memset(&file, 0, sizeof file);
        const char *serial = top["serial"] | "";
        const auto profiles = top["profiles"].as<JsonArrayConst>();
        if ((top["schema"] | 0U) != 1 || !top["factory_crc16"].is<uint16_t>() || std::strlen(serial) != 24 ||
            !profiles.size() || profiles.size() > ZT_FRONTS)
            return 0;
        file.factory_crc = top["factory_crc16"];
        for (unsigned i = 0; i < 24; ++i) { // Three words as 24 upper-case hex digits.
            const char c = serial[i];
            const int digit = c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;
            if (digit < 0) return 0;
            file.serial[i / 8] = file.serial[i / 8] << 4 | unsigned(digit);
        }
        for (JsonObjectConst item : profiles) {
            const auto taps = item["q15"].as<JsonArrayConst>();
            if (!item["core_mhz"].is<uint16_t>() || !item["rate_num"].is<uint32_t>() || !item["rate_den"].is<uint32_t>() ||
                !item["range_mv"].is<uint16_t>() || !item["coupling"].is<uint8_t>() || !item["position"].is<int16_t>() ||
                taps.size() != ZT_TAPS)
                return 0;
            const unsigned n = file.count++;
            auto &front = file.fronts[n];
            front.clock_mhz = item["core_mhz"];
            front.range_mv = item["range_mv"];
            front.position = item["position"];
            front.ac = item["coupling"].as<uint8_t>() != 0;
            file.rates[2 * n] = item["rate_num"];
            file.rates[2 * n + 1] = item["rate_den"];
            for (unsigned i = 0; i < ZT_TAPS; ++i) file.taps[n * ZT_TAPS + i] = taps[i];
        }
        const size_t size = zt_save_match(&file, out, capacity);
        return size && zt_load_match(out, size, &back) && !std::memcmp(&back, &file, sizeof file) ? size : 0;
    });
}
} // namespace

int main(int argc, char **argv) {
    for (int i = 1; i < argc; ++i)
        if (!std::strcmp(argv[i], "--force")) force = true;
        else if (root.empty()) root = argv[i];
        else root.clear(), i = argc;
    if (root.empty()) {
        std::printf("zt703s-convert <disk root> [--force]\n");
        return 2;
    }
    while (!root.empty() && (root.back() == '/' || root.back() == '\\')) root.pop_back();
    convert("/openosc/SETTINGS/settings.adh",
            {"/openosc/SETTINGS/settings.json", "/openosc/SETTINGS/settings.previous.json", "/openosc/SETCOPY/settings.json",
             "/openosc/SETCOPY/settings.previous.json", "/openosc/BACKUP/settings.json",
             "/openosc/BACKUP/settings.previous.json"}, settings);
    convert("/openosc/SETTINGS/qc.adh", {"/openosc/SETTINGS/qc.json", "/openosc/SETTINGS/qc.previous.json"}, qc);
    convert("/openosc/UI/theme.adh", {"/openosc/UI/theme.json", "/openosc/UI/theme.previous.json"}, theme);
// The themes of Settings > Display > Appearance > Theme.
    std::error_code error;
    for (const auto &entry : std::filesystem::directory_iterator(std::filesystem::u8path(root + "/openosc/UI"), error)) {
        const std::string name = entry.path().filename().u8string();
        std::string from, to;
        if (entry.is_directory()) {
            std::string text;
            from = "/openosc/UI/" + name + "/theme.json";
            to = "/openosc/UI/" + name + "/theme.adh";
            if (!readFile(root + from, text)) continue; // An icon folder.
        } else {
            const size_t n = name.size();
            if (n <= 5 || name.compare(n - 5, 5, ".json") || !name.compare(0, 6, "theme.")) continue;
            from = "/openosc/UI/" + name;
            to = "/openosc/UI/" + name.substr(0, n - 5) + ".adh";
        }
        convert(to.c_str(), {from.c_str()}, theme);
    }
#define CALIBRATION(name, file) \
    convert("/openosc/CALIBRATION/" name ".adh", \
            {"/openosc/CALIBRATION/" name ".json", "/openosc/CALIBRATION/" name ".previous.json"}, file)
    CALIBRATION("scope_zero", zero);
    CALIBRATION("scope_pwm", pwm);
    CALIBRATION("scope_gain", gain);
    CALIBRATION("scope_interleave", interleave);
    CALIBRATION("scope_interleave_match", match);
    std::printf("%u written, %u kept, %u failed\n", written, kept, failed);
    return failed ? 1 : 0;
}
