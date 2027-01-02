#include "openosc/storage/saved_files.hpp"
#include "../adhoc/files.h"
#include "openosc/storage/layout.hpp"
#include <cstring>

namespace openosc::saved {
namespace {
#ifdef OPENOSC_APPLICATION
__attribute__((section(".settings_workspace")))
#endif
zt_theme_t stored; // Off the stack; filled before every use.

uint32_t Theme::*const Colors[] = {&Theme::background, &Theme::foreground, &Theme::accent, &Theme::grid, &Theme::channel1,
                                   &Theme::channel2, &Theme::panel, &Theme::muted, &Theme::generator, &Theme::math,
                                   &Theme::reference, &Theme::cursor};
static_assert(sizeof(plot::ChannelFilters) == ZT_FILTERS);
static_assert(sizeof Colors / sizeof *Colors == ZT_COLORS && InstrumentModeCount == ZT_SCREENS &&
              InstrumentModeCount * ElementCount == ZT_ELEMENTS && sizeof ElementStyle::icon == ZT_ICON);

bool fontOffered(unsigned f) { return f == 12 || f == 14 || f == 24 || f == 32 || f == 40 || f == 56 || f == 64; }
// As the JSON theme was checked: inside the screen, a known font, an icon only of the icon folder.
bool usable(const ElementStyle &e) {
    if (e.x < 0 || e.y < 0 || e.width < 0 || e.height < 0 || e.x + e.width > 320 || e.y + e.height > 240) return false;
    if (e.zOrder > ElementZOrderMax || !fontOffered(e.font)) return false;
    return !e.icon[0] || (!std::strncmp(e.icon, storage::Layout::IconPrefix, std::strlen(storage::Layout::IconPrefix)) &&
                          !std::strstr(e.icon, ".."));
}
} // namespace

size_t encode(const Theme &t, char *output, size_t capacity) {
    const plot::Options &o = t.plot;
    if (!o.valid() || unsigned(t.layout) > unsigned(LayoutPreset::Legacy)) return 0;
    auto &f = stored;
    f = {};
    f.layout = uint8_t(t.layout);
    for (unsigned i = 0; i < ZT_COLORS; ++i) f.colors[i] = t.*Colors[i];
    for (unsigned mode = 0; mode < InstrumentModeCount; ++mode) {
        for (unsigned i = 0; i < ElementCount; ++i) {
            const auto &e = t.elements[mode][i];
            const unsigned at = mode * ElementCount + i;
            f.elements[at] = {uint16_t(e.x), uint16_t(e.y), uint16_t(e.width), uint16_t(e.height), e.font, e.visible, e.zOrder};
            f.element_colors[at] = e.color;
        }
        std::memcpy(f.icons[mode], t.elements[mode][unsigned(ElementId::Icon)].icon, ZT_ICON);
    }
    f.view = {uint8_t(o.mode), uint8_t(o.style), uint8_t(o.grid), uint8_t(o.math), uint8_t(o.reduction),
              uint8_t(o.interpolation), uint8_t(o.delayLabel), o.mathInput, o.mathFilter, o.eyePacked0, o.eyePacked1, o.eyePacked2};
    f.zoom = {o.zoom, o.persistenceMs, o.averaging, o.zoomOut, o.gridBrightness, o.lockTrigger, o.showTrigger, o.showZero,
              o.glow, o.peakHold, o.showScale, o.showGeneratorDetails, o.triggerLinesOnFocus};
    const auto &s = o.spectrum;
    f.extra = {o.panPpb, o.squareGrid, uint8_t(s.window), uint8_t(s.scale), s.channel != 0, s.removeDc, s.fullRate, s.thd,
               s.distortion, s.averages};
    const auto trace = [](const plot::ChannelOptions &c, auto &position, auto &look) {
        position = {c.positionPermille, c.gainPercent};
        look = {c.width, c.opacity, c.visible, c.invert, uint8_t(c.grade), c.gradeColor, c.brightness, c.densityDuration};
    };
    trace(o.channels[0], f.ch1, f.ch1_look);
    trace(o.channels[1], f.ch2, f.ch2_look);
    const auto &c = o.cursors;
    f.cursors = {c.xA, c.xB, c.yA, c.yB, c.channel != 0, c.time, c.voltage, c.paired};
    const auto &n = o.counter;
    f.counter = {n.source, n.average, n.ppm, n.estimate != 0, n.timed != 0, n.decimals};
    f.math_trace = {o.mathView.positionPermille, o.mathView.gainPercent, o.mathView.removeDc, o.mathView.scaleStep};
    f.more = true;
    for (unsigned c = 0; c < 2; ++c) {
        const auto &filter = t.filters.channels[c];
        f.channel_filters[3 * c] = filter.head;
        f.channel_filters[3 * c + 1] = filter.low;
        f.channel_filters[3 * c + 2] = filter.high;
    }
    f.channel_filters[6] = t.filters.hideDetails;
    return zt_save_theme(&f, reinterpret_cast<uint8_t *>(output), capacity);
}

bool decode(const char *input, size_t bytes, Theme &output) {
    auto &f = stored;
    if (!zt_load_theme(reinterpret_cast<const uint8_t *>(input), bytes, &f) || f.layout > uint8_t(LayoutPreset::Legacy))
        return false;
    Theme &t = output; // The caller's candidate: taken only when this returns true.
    t = Theme{};
    t.layout = LayoutPreset(f.layout);
    for (unsigned i = 0; i < ZT_COLORS; ++i) t.*Colors[i] = f.colors[i];
    for (unsigned mode = 0; mode < InstrumentModeCount; ++mode)
        for (unsigned i = 0; i < ElementCount; ++i) {
            auto &e = t.elements[mode][i];
            const unsigned at = mode * ElementCount + i;
            const auto &x = f.elements[at];
            e.x = int16_t(x.x);
            e.y = int16_t(x.y);
            e.width = int16_t(x.width);
            e.height = int16_t(x.height);
            e.font = x.font;
            e.visible = x.visible;
            e.zOrder = x.z;
            e.color = f.element_colors[at];
            if (i == unsigned(ElementId::Icon)) {
                std::memcpy(e.icon, f.icons[mode], ZT_ICON);
                e.icon[ZT_ICON - 1] = 0;
            }
            if (!usable(e)) return false;
        }
    if (f.more) {
        for (unsigned c = 0; c < 2; ++c) {
            auto &filter = t.filters.channels[c];
            filter.head = f.channel_filters[3 * c];
            filter.low = f.channel_filters[3 * c + 1];
            filter.high = f.channel_filters[3 * c + 2];
            if ((filter.head & 15U) >= unsigned(plot::FilterKind::Count)) return false;
        }
        t.filters.hideDetails = f.channel_filters[6] != 0;
    }
    plot::Options &o = t.plot;
    const auto &v = f.view;
    o.mode = plot::Mode(v.mode);
    o.style = plot::Style(v.style);
    o.grid = plot::Grid(v.grid);
    o.math = plot::Math(v.math);
    o.reduction = plot::Reduction(v.reduction);
    o.interpolation = plot::Interpolation(v.interpolation);
    o.delayLabel = plot::DelayLabel(v.delay_label);
    o.mathInput = v.math_input;
    o.mathFilter = v.math_filter;
    o.eyePacked0 = v.eye0;
    o.eyePacked1 = v.eye1;
    o.eyePacked2 = v.eye2;
    const auto &z = f.zoom;
    o.zoom = z.zoom;
    o.persistenceMs = z.persistence_ms;
    o.averaging = z.averaging;
    o.zoomOut = z.zoom_out;
    o.gridBrightness = z.grid_brightness;
    o.lockTrigger = z.lock_trigger;
    o.showTrigger = z.show_trigger;
    o.showZero = z.show_zero;
    o.glow = z.glow;
    o.peakHold = z.peak_hold;
    o.showScale = z.show_scale;
    o.showGeneratorDetails = z.generator_details;
    o.triggerLinesOnFocus = z.trigger_lines_on_focus;
    const auto &x = f.extra;
    o.panPpb = x.pan_ppb;
    o.squareGrid = x.square_grid;
    auto &s = o.spectrum;
    s.window = scope::SpectrumWindow(x.window);
    s.scale = scope::SpectrumScale(x.scale);
    s.channel = x.channel;
    s.removeDc = x.remove_dc;
    s.fullRate = x.full_rate;
    s.thd = x.thd;
    s.distortion = x.distortion;
    s.averages = x.averages;
    const auto trace = [](plot::ChannelOptions &c, const auto &position, const auto &look) {
        c.positionPermille = position.position_permille;
        c.gainPercent = position.gain_percent;
        c.width = look.width;
        c.opacity = look.opacity;
        c.visible = look.visible;
        c.invert = look.invert;
        c.grade = plot::Grade(look.grade);
        c.gradeColor = look.grade_color;
        c.brightness = look.brightness;
        c.densityDuration = look.density_duration;
    };
    trace(o.channels[0], f.ch1, f.ch1_look);
    trace(o.channels[1], f.ch2, f.ch2_look);
    const auto &c = f.cursors;
    o.cursors.xA = c.x_a;
    o.cursors.xB = c.x_b;
    o.cursors.yA = c.y_a;
    o.cursors.yB = c.y_b;
    o.cursors.channel = c.channel;
    o.cursors.time = c.time;
    o.cursors.voltage = c.voltage;
    o.cursors.paired = c.paired;
    const auto &n = f.counter;
    o.counter.source = n.source;
    o.counter.average = n.average;
    o.counter.ppm = n.ppm;
    o.counter.estimate = n.estimate;
    o.counter.timed = n.timed;
    o.counter.decimals = n.decimals;
    o.mathView.positionPermille = f.math_trace.position_permille;
    o.mathView.gainPercent = f.math_trace.gain_percent;
    o.mathView.removeDc = f.math_trace.remove_dc;
    o.mathView.scaleStep = f.math_trace.scale_step;
    return o.valid();
}
} // namespace openosc::saved
