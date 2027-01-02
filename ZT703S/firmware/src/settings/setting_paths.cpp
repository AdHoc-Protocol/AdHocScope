#include "openosc/settings/setting_paths.hpp"
#include "openosc/acquisition/record_depths.hpp"
#include "openosc/i18n/text.hpp"
#include <cstdio>
#include <cstring>
#include <strings.h>

namespace openosc {
namespace {
enum class Kind : uint8_t { Bool, Number, Name };
enum : uint8_t { Capture = 1, RunModeRow = 2, InterleaveRow = 4 };
constexpr size_t NameBytes = 24, ValueBytes = 32;
struct Value { // As the command wrote it.
    bool flag = false, negative = false;
    uint32_t magnitude = 0;
    char name[NameBytes]{};
    char text[ValueBytes]{}; // As read() writes it: true, 65, "volts".
};
} // namespace
struct SettingPaths::Setting {
    const char *path;
    Kind kind;
    uint8_t flags;
    void (*get)(const Preferences &from, char *out);  // ValueBytes
    bool (*set)(Preferences &to, const Value &value); // False: a value this setting cannot hold.
    void (*copy)(Preferences &to, const Preferences &from);
    bool (*option)(Preferences &values, unsigned index); // The menu's choices in its order; nullptr: true/false, or a number in its range.
};
namespace {
using Setting = SettingPaths::Setting;
using Status = SettingPaths::Status;
void flag(char *out, bool value) { std::strcpy(out, value ? "true" : "false"); }
void number(char *out, long value) { std::snprintf(out, ValueBytes, "%ld", value); }
void number(char *out, unsigned long value) { std::snprintf(out, ValueBytes, "%lu", value); }
void quoted(char *out, const char *name) { std::snprintf(out, ValueBytes, "\"%s\"", name); }
// The value as the field's own type; false when it does not fit there.
template <class T> bool store(T &field, const Value &v) {
    if (v.negative) {
        if (T(-1) > T(0) || v.magnitude > 32768U) return false;
        const long n = -long(v.magnitude);
        if (long(T(n)) != n) return false;
        field = T(n);
    } else {
        field = T(v.magnitude);
        if (uint32_t(field) != v.magnitude || (T(-1) < T(0) && int32_t(field) < 0)) return false;
    }
    return true;
}
template <class T, size_t N> bool named(T &field, const Value &v, const char *const (&names)[N]) {
    for (unsigned i = 0; i < N; ++i)
        if (!std::strcmp(v.name, names[i])) { field = T(i); return true; }
    return false;
}
template <class T> bool indexed(T &field, unsigned index, unsigned count) {
    if (index >= count) return false;
    field = T(index);
    return true;
}
template <class T, class V, size_t N> bool listed(T &field, unsigned index, const V (&values)[N]) {
    if (index >= N) return false;
    field = T(values[index]);
    return true;
}
constexpr const char *batteryDisplays[] = {"icon", "volts", "percent"};
constexpr const char *usbControllers[] = {"disabled", "enabled", "auto"};
static_assert(sizeof usbControllers / sizeof *usbControllers == Preferences::UsbControllerCount);
constexpr const char *generatorStartups[] = {"off", "restore"};
constexpr const char *autoKeys[] = {"quick", "classic"};
constexpr const char *shortcuts[] = {"probe", "coupling", "home_view", "reset_zoom_pan", "trigger_midpoint",
                                     "cursor_settings", "measurements", "acquisition", "record_memory", "recorder",
                                     "interleave_ch1", "decoder",
#if OPENOSC_PLUGINS
                                     "plugin",
#endif
};
static_assert(sizeof autoKeys / sizeof *autoKeys == unsigned(ScopeKeys::Auto::Count) &&
              sizeof shortcuts / sizeof *shortcuts == unsigned(ScopeKeys::Shortcut::Count));
using P = Preferences;
#define COPY(field) [](P &t, const P &f) { t.field = f.field; }
// A true/false field.
#define BOOL(field) [](const P &p, char *o) { flag(o, p.field); }, [](P &p, const Value &v) { p.field = v.flag; return true; }, COPY(field), nullptr
// A number field.
#define NUMBER(field, as) [](const P &p, char *o) { number(o, as(p.field)); }, [](P &p, const Value &v) { return store(p.field, v); }, COPY(field)
template <ScopeKeys::Function Key> constexpr Setting hold(const char *path) {
    return {path, Kind::Name, 0, [](const P &p, char *o) { quoted(o, shortcuts[unsigned(p.scope.keys.destination(Key))]); },
            [](P &p, const Value &v) {
                auto shortcut = p.scope.keys.holds[Key];
                if (!named(shortcut, v, shortcuts) || !ScopeKeys::available(shortcut)) return false;
                p.scope.keys.holds[Key] = shortcut;
                return true;
            },
            COPY(scope.keys.holds[Key]), [](P &v, unsigned i) {
                if (i >= ScopeKeys::shortcutCount()) return false;
                v.scope.keys.holds[Key] = ScopeKeys::shortcutAt(i);
                return true;
            }};
}
// The Settings pages' rows that take a value, in the menu's order: Language, Display (and its Scope
// shortcuts and Tooltips), Files & USB, Device > Performance and Power.
constexpr Setting Settings[] = {
    {"display.language", Kind::Name, 0, [](const P &p, char *o) { quoted(o, i18n::code(p.language)); },
     [](P &p, const Value &v) { p.language = i18n::find(v.name); return true; }, COPY(language),
     [](P &v, unsigned i) { return indexed(v.language, i, i18n::languageCount()); }},
    {"display.brightness", Kind::Number, 0, NUMBER(brightness, (unsigned long)), nullptr},
    {"display.show_fps", Kind::Bool, 0, [](const P &p, char *o) { flag(o, p.showFps == 1); },
     [](P &p, const Value &v) { if (v.flag) p.showFps = 1; else if (p.showFps == 1) p.showFps = 0; return true; }, COPY(showFps), nullptr},
    {"display.show_sample_rate", Kind::Bool, 0, [](const P &p, char *o) { flag(o, p.showFps == 2); },
     [](P &p, const Value &v) { if (v.flag) p.showFps = 2; else if (p.showFps == 2) p.showFps = 0; return true; }, COPY(showFps), nullptr},
    {"display.battery", Kind::Name, 0, [](const P &p, char *o) { quoted(o, batteryDisplays[p.batteryDisplay]); },
     [](P &p, const Value &v) { return named(p.batteryDisplay, v, batteryDisplays); }, COPY(batteryDisplay),
     [](P &v, unsigned i) { return indexed(v.batteryDisplay, i, 3); }},
    // GitHub #502: "default" (the screen's own colour), then the named colours in ColorCatalog's order.
    {"display.battery_color", Kind::Name, 0,
     [](const P &p, char *o) { quoted(o, p.batteryColor < ColorCatalog::Swatches ? ColorCatalog::swatch(p.batteryColor).key : "default"); },
     [](P &p, const Value &v) {
         const uint8_t index = ColorCatalog::byKey(v.name);
         if (index >= ColorCatalog::Swatches && std::strcmp(v.name, "default")) return false;
         p.batteryColor = index < ColorCatalog::Swatches ? index : ColorValue::Inherit;
         return true;
     },
     COPY(batteryColor), [](P &v, unsigned i) {
         if (i > ColorCatalog::Swatches) return false;
         v.batteryColor = i ? uint8_t(i - 1) : ColorValue::Inherit;
         return true;
     }},
    {"display.clock_indicator", Kind::Bool, 0, BOOL(clockIndicator)},
    {"display.pan_moves_waveform", Kind::Bool, 0, BOOL(panReverse)},
    {"display.menu_left_step", Kind::Bool, 0, BOOL(menuLeftStep)},
    {"display.swap_channels", Kind::Bool, 0, BOOL(swapChannels)},
    {"display.scope_adjustment_popups", Kind::Bool, 0, BOOL(scopeAdjustmentPopups)},
    {"display.dmm_adjustment_popups", Kind::Bool, 0, BOOL(meterAdjustmentPopups)},
    {"scope.keys.auto", Kind::Name, 0, [](const P &p, char *o) { quoted(o, autoKeys[unsigned(p.scope.keys.automatic)]); },
     [](P &p, const Value &v) { return named(p.scope.keys.automatic, v, autoKeys); }, COPY(scope.keys.automatic),
     [](P &v, unsigned i) { return indexed(v.scope.keys.automatic, i, unsigned(ScopeKeys::Auto::Count)); }},
    {"scope.keys.keep_offset", Kind::Bool, 0, BOOL(scope.keys.keepOffset)},
    hold<ScopeKeys::F1>("scope.keys.f1_hold"), hold<ScopeKeys::F2>("scope.keys.f2_hold"),
    hold<ScopeKeys::F3>("scope.keys.f3_hold"), hold<ScopeKeys::F4>("scope.keys.f4_hold"),
    {"scope.keys.keep_zoom", Kind::Bool, 0, BOOL(scope.keys.keepZoom)},
    {"scope.keys.invert_scale", Kind::Bool, 0, BOOL(scope.keys.invertScale)},
    {"display.tooltips_off", Kind::Number, 0, NUMBER(tooltipsHidden, (unsigned long)), nullptr},
    {"display.menu_contrast", Kind::Name, 0, [](const P &p, char *o) { quoted(o, MenuContrastKeys[unsigned(p.menuContrast)]); },
     [](P &p, const Value &v) { return named(p.menuContrast, v, MenuContrastKeys); }, COPY(menuContrast),
     [](P &v, unsigned i) { return indexed(v.menuContrast, i, MenuContrastCount); }},
    {"multimeter.large_reading", Kind::Bool, 0, BOOL(meter.largeReading)},
    {"multimeter.remember_function", Kind::Bool, 0, BOOL(meterRememberFunction)},
    {"usb.controller", Kind::Name, 0, [](const P &p, char *o) { quoted(o, usbControllers[p.usbController]); },
     [](P &p, const Value &v) { return named(p.usbController, v, usbControllers); }, COPY(usbController),
     [](P &v, unsigned i) { return indexed(v.usbController, i, Preferences::UsbControllerCount); }},
    {"scope.run_mode", Kind::Number, Capture | RunModeRow, NUMBER(scope.runMode, (unsigned long)),
     [](P &v, unsigned i) { return indexed(v.scope.runMode, i, RunModeCount); }},
    {"scope.interleave_mode", Kind::Number, Capture | InterleaveRow, NUMBER(scope.interleave, (unsigned long)),
     [](P &v, unsigned i) { return indexed(v.scope.interleave, i, 3); }},
    {"scope.record_points", Kind::Number, Capture, NUMBER(scope.recordPoints, (unsigned long)),
     [](P &v, unsigned i) { return listed(v.scope.recordPoints, i, scope::RecordBudget::Steps); }},
    {"display.backlight_timeout_s", Kind::Number, 0, NUMBER(idle.backlightSeconds, (unsigned long)),
     [](P &v, unsigned i) { return listed(v.idle.backlightSeconds, i, IdleSettings::BacklightChoices); }},
    {"display.backlight_idle_percent", Kind::Number, 0, NUMBER(idle.dimPercent, (unsigned long)),
     [](P &v, unsigned i) { return listed(v.idle.dimPercent, i, IdleSettings::DimLevels); }},
    // The offered choices: an older file's 1/10/120 minutes is read, never chosen.
    {"power_off_minutes", Kind::Number, 0, NUMBER(idle.powerOffMinutes, (unsigned long)),
     [](P &v, unsigned i) { return listed(v.idle.powerOffMinutes, i, IdleSettings::OffChoices); }},
    {"power.wake", Kind::Name, 0, [](const P &p, char *o) { quoted(o, IdleSettings::WakeKeys[unsigned(p.idle.wake)]); },
     [](P &p, const Value &v) { return named(p.idle.wake, v, IdleSettings::WakeKeys); }, COPY(idle.wake),
     [](P &v, unsigned i) { return indexed(v.idle.wake, i, IdleSettings::WakeCount); }},
    {"hold_ms", Kind::Number, 0, [](const P &p, char *o) { number(o, (unsigned long)p.holdMs()); },
     [](P &p, const Value &v) {
         for (unsigned i = 0; i < 3; ++i)
             if (!v.negative && P::HoldTimes[i] == v.magnitude) { p.holdTime = uint8_t(i); return true; }
         return false;
     },
     COPY(holdTime), [](P &v, unsigned i) { return indexed(v.holdTime, i, 3); }},
    {"generator.startup_output", Kind::Name, 0, [](const P &p, char *o) { quoted(o, generatorStartups[p.generatorStartup]); },
     [](P &p, const Value &v) { return named(p.generatorStartup, v, generatorStartups); }, COPY(generatorStartup),
     [](P &v, unsigned i) { return indexed(v.generatorStartup, i, 2); }},
    {"generator.reference_output", Kind::Bool, 0, BOOL(generatorReference)},
    {"power.battery_gain_permille", Kind::Number, 0, NUMBER(batteryGainPermille, (long)), nullptr},
    {"power.battery_offset_mv", Kind::Number, 0, NUMBER(batteryOffsetMv, (long)), nullptr},
    {"scope.keys.channel_menu_cycle", Kind::Bool, 0, BOOL(scope.keys.channelMenuCycle)},
    {"usb.legacy_identity", Kind::Bool, 0, BOOL(legacyIdentity)},
    {"scope.keys.all_scale_steps", Kind::Bool, 0, BOOL(scope.keys.allScaleSteps)},
};
#undef NUMBER
#undef BOOL
#undef COPY
bool word(const char *text, const char *a, const char *b, const char *c) {
    return !strcasecmp(text, a) || !strcasecmp(text, b) || !strcmp(text, c);
}
// true/false/ON/OFF/1/0, a decimal integer (no fraction, exponent or unit), or a quoted name.
Status literal(Kind kind, const char *in, Value &value) {
    const bool isQuoted = *in == '"' || *in == '\'';
    if (kind == Kind::Name) {
        if (!isQuoted) return Status::Type;
        const char quote = *in++;
        size_t n = 0;
        while (*in && *in != quote) {
            const char ch = *in++;
            const bool plain = (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '_' || ch == '-';
            if (!plain || n + 1 >= sizeof value.name) return Status::Illegal;
            value.name[n++] = ch;
        }
        if (*in != quote || in[1]) return Status::Type;
        if (!n) return Status::Illegal;
        quoted(value.text, value.name);
        return Status::Ok;
    }
    if (isQuoted || !*in) return Status::Type;
    if (kind == Kind::Bool) {
        if (word(in, "true", "on", "1")) value.flag = true;
        else if (!word(in, "false", "off", "0")) return Status::Illegal;
        flag(value.text, value.flag);
        return Status::Ok;
    }
    value.negative = *in == '-';
    const char *digits = in + value.negative;
    const size_t n = std::strspn(digits, "0123456789");
    if (!n || digits[n]) return Status::Type;
    if (n > 10) return Status::Range;
    uint64_t magnitude = 0;
    for (size_t i = 0; i < n; ++i) magnitude = magnitude * 10 + unsigned(digits[i] - '0');
    if (magnitude > (value.negative ? 2147483648ULL : 4294967295ULL)) return Status::Range;
    value.magnitude = uint32_t(magnitude);
    if (!magnitude) value.negative = false; // -0 is 0.
    std::snprintf(value.text, sizeof value.text, value.negative ? "-%lu" : "%lu", (unsigned long)value.magnitude);
    return Status::Ok;
}
// Only where the board has the choice.
bool shown(const Setting &s) { return !(s.flags & InterleaveRow) || board::Current::Features.interleaveControl(); }
Status valueOf(const Preferences &values, const Setting &s, char *out, size_t size) {
    if (!shown(s)) return Status::Unavailable;
    char text[ValueBytes];
    s.get(values, text);
    const size_t n = std::strlen(text);
    if (n >= size) return Status::Range;
    std::memcpy(out, text, n + 1);
    return Status::Ok;
}
bool under(const char *path, const char *prefix, size_t length) {
    return !length || (!std::strncmp(path, prefix, length) && path[length] == '.');
}
} // namespace

const SettingPaths::Setting *SettingPaths::find(const char *path) {
    for (const auto &s : Settings) if (!std::strcmp(s.path, path)) return &s;
    return nullptr;
}
const char *SettingPaths::path(const Setting &setting) { return setting.path; }
bool SettingPaths::capture(const Setting &setting) { return setting.flags & Capture; }
bool SettingPaths::runMode(const Setting &setting) { return setting.flags & RunModeRow; }
SettingPaths::Status SettingPaths::read(const Preferences &values, const Setting &setting, char *out, size_t size) {
    if (size) *out = 0;
    return valueOf(values, setting, out, size);
}
bool SettingPaths::same(const Preferences &a, const Preferences &b, const Setting &setting) {
    char first[ValueBytes], second[ValueBytes];
    return read(a, setting, first, sizeof first) == Status::Ok && read(b, setting, second, sizeof second) == Status::Ok &&
           !std::strcmp(first, second);
}
SettingPaths::Status SettingPaths::choose(const Preferences &current, const Setting &s, const char *input, Preferences &chosen, bool &changes) {
    changes = false;
    Value value;
    if (const auto status = literal(s.kind, input, value); status != Status::Ok) return status;
    char before[ValueBytes], after[ValueBytes];
    if (const auto status = valueOf(current, s, before, sizeof before); status != Status::Ok) return status;
    changes = std::strcmp(before, value.text) != 0;
    const Status refused = s.kind == Kind::Number ? Status::Range : Status::Illegal;
    // The settings in force with this one value, checked as at power-on.
    Preferences edited = current;
    if (!s.set(edited, value) || !edited.valid()) return refused;
    // Read back: a value read as another one (an unknown language as English) is refused, never taken as
    // that other one.
    s.get(edited, after);
    if (std::strcmp(after, value.text)) return refused;
    chosen = current;
    s.copy(chosen, edited);
    if (!s.option) return Status::Ok;
    for (unsigned i = 0;; ++i) { // One of the menu's own choices.
        edited = current;
        if (!s.option(edited, i)) return refused;
        if (!edited.valid()) continue;
        s.get(edited, after);
        if (!std::strcmp(after, value.text)) return Status::Ok;
    }
}
SettingPaths::Status SettingPaths::keys(const Preferences &values, const char *path, uint32_t start, char *out, size_t size,
                                        uint32_t &count, uint32_t &total) {
    count = total = 0;
    if (size) *out = 0;
    size_t used = 0;
    bool full = false;
    const auto add = [&](const char *item) { // From `start`, while whole items fit.
        if (total++ < start || full) return;
        const size_t n = std::strlen(item), need = n + (used ? 1 : 0);
        if (used + need >= size) { full = true; return; }
        if (used) out[used++] = ',';
        std::memcpy(out + used, item, n + 1);
        used += n; ++count;
    };
    if (const Setting *s = find(path)) {
        if (!shown(*s)) return Status::Unavailable;
        if (s->kind == Kind::Bool) { add("false"); add("true"); }
        else if (s->option) {
            Preferences probe;
            char item[ValueBytes];
            for (unsigned i = 0; probe = values, s->option(probe, i); ++i)
                if (probe.valid()) { s->get(probe, item); add(item); }
        }
        return Status::Ok;
    }
    const size_t length = std::strlen(path);
    bool known = false;
    for (const auto &s : Settings) {
        if (!under(s.path, path, length)) continue;
        known = true;
        if (!shown(s)) continue;
        char item[52];
        std::snprintf(item, sizeof item, "\"%s\"", s.path);
        add(item);
    }
    return known ? Status::Ok : Status::Unknown;
}
} // namespace openosc
