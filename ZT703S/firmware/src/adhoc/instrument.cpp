// The instrument of port.h over scpi::Backend: what SCPI does with a request, done for the AdHoc link.
#include "port.h"
#include "openosc/scpi/backend.hpp"
#include "openosc/scpi/parser.hpp"
#include "openosc/acquisition/probe_attenuation.hpp"
#include "openosc/acquisition/ranges.hpp"
#include "openosc/acquisition/timebases.hpp"
#include "openosc/generator/frequency.hpp"
#include "openosc/platform/diagnostics.hpp"
#include "openosc/platform/input.hpp"
#include "openosc/platform/reset_record.hpp"
#include "openosc/screenshot/bmp.hpp"
#include <cstring>

using namespace openosc;

namespace {
scpi::Backend &backend(void *be) { return *static_cast<scpi::Backend *>(be); }
const scope::FrameView *leased = nullptr; // Between zt_capture_take() and zt_capture_release().

template <size_t N> void text(char (&out)[N], const char *in) { // cut to the field, no formatter
    size_t n = 0;
    while (in && in[n] && n + 1 < N) out[n] = in[n], ++n;
    out[n] = '\0';
}
bool has(uint32_t fields, unsigned bit) { return fields & (1u << bit); }
zt_outcome_t taken(bool ok) { return ok ? ZT_DONE : ZT_REFUSED; }

bool apply(scpi::Backend &b, const ScopeRequest &request, bool level = false) {
    b.releaseFrame(); // A leased record would hold the capture that is about to change.
    leased = nullptr;
    return level ? b.setTrigger(request) : b.configureScope(request);
}

// ---------------------------------------------------------------- the codes of a capture, a block of words a turn

// Inlined against -Os, which would call them once a block.
#define BLOCK_INLINE __attribute__((always_inline)) inline
BLOCK_INLINE uint32_t load32(const void *from) { uint32_t v; __builtin_memcpy(&v, from, sizeof v); return v; }
BLOCK_INLINE void store32(uint8_t *to, uint32_t v) { __builtin_memcpy(to, &v, sizeof v); }
// A byte of the ADC bus pattern AdcBusGlitch::suspect looks for, anywhere in the word: the cursor resolves it.
BLOCK_INLINE bool suspect(uint32_t v) {
    const uint32_t z = (v | 0x40404040U) ^ 0x7F7F7F7FU;
    return ((z - 0x01010101U) & ~z & 0x80808080U) != 0;
}
// Four words of bytes 0 and 2 (the others zero) into two words of four codes each.
BLOCK_INLINE void pack(uint32_t x0, uint32_t x1, uint32_t x2, uint32_t x3, uint32_t &low, uint32_t &high) {
    const uint32_t a = x0 | x1 << 8, b = x2 | x3 << 8;
    low = (a & 0xFFFFU) | b << 16;
    high = a >> 16 | (b & 0xFFFF0000U);
}
// FourBanks: the words of the four lanes hold points 4k+lane, one channel in each byte. Eight points and four
// loads a turn. Returns the points copied: fewer than `points` at a suspect byte.
__attribute__((noinline)) uint32_t wordBlocks(const uint16_t *const (&row)[4], unsigned shift, uint8_t *out, uint32_t points) {
    for (uint32_t done = 0; done != points; done += 8, out += 8) {
        const uint32_t k = done >> 2;
        uint32_t low, high;
        pack(load32(row[0] + k) >> shift & 0x00FF00FFU, load32(row[1] + k) >> shift & 0x00FF00FFU,
             load32(row[2] + k) >> shift & 0x00FF00FFU, load32(row[3] + k) >> shift & 0x00FF00FFU, low, high);
        if (suspect(low) || suspect(high)) return done;
        store32(out, low);
        store32(out + 4, high);
    }
    return points;
}
// FourByteBanks: lane i holds the bytes of points 4k+i. Sixteen points and four loads a turn.
__attribute__((noinline)) uint32_t byteBlocks(const uint8_t *const (&row)[4], uint8_t *out, uint32_t points) {
    for (uint32_t done = 0; done != points; done += 16, out += 16) {
        const uint32_t k = done >> 2;
        const uint32_t w0 = load32(row[0] + k), w1 = load32(row[1] + k), w2 = load32(row[2] + k), w3 = load32(row[3] + k);
        uint32_t o0, o1, o2, o3;
        pack(w0 & 0x00FF00FFU, w1 & 0x00FF00FFU, w2 & 0x00FF00FFU, w3 & 0x00FF00FFU, o0, o2);
        pack(w0 >> 8 & 0x00FF00FFU, w1 >> 8 & 0x00FF00FFU, w2 >> 8 & 0x00FF00FFU, w3 >> 8 & 0x00FF00FFU, o1, o3);
        if (suspect(o0) || suspect(o1) || suspect(o2) || suspect(o3)) return done;
        store32(out, o0);
        store32(out + 4, o1);
        store32(out + 8, o2);
        store32(out + 12, o3);
    }
    return points;
}
// Linear (Roll): a word per point. Four points a turn.
__attribute__((noinline)) uint32_t linearBlocks(const uint16_t *row, unsigned shift, uint8_t *out, uint32_t points) {
    for (uint32_t done = 0; done != points; done += 4, out += 4) {
        uint32_t x0 = load32(row + done) >> shift & 0x00FF00FFU, x1 = load32(row + done + 2) >> shift & 0x00FF00FFU;
        const uint32_t v = ((x0 | x0 >> 8) & 0xFFFFU) | (x1 | x1 >> 8) << 16;
        if (suspect(v)) return done;
        store32(out, v);
    }
    return points;
}
// The points as the cursor reads them: the ends a block cannot take, a suspect block, the other layouts.
uint32_t pointByPoint(const scope::FrameView &frame, unsigned channel, uint32_t first, uint8_t *out, uint32_t count) {
    auto cursor = frame.cursor(scope::Channel(channel), first);
    return cursor.run(count, [&](int16_t code) { *out++ = uint8_t(code); });
}
// `count` codes of a channel from `first`, as their bytes; returns how many the record had. Every code is the one
// FrameView::Cursor gives: the block loops take only what it reads unchanged, and leave the rest to it.
uint32_t codes(const scope::FrameView &frame, unsigned channel, uint32_t first, uint8_t *out, uint32_t count) {
    const auto &m = frame.metadata();
    const bool linear = m.layout == scope::Layout::Linear, bytes = m.layout == scope::Layout::FourByteBanks;
    if (!frame.valid() || channel > 1 || !m.channels[channel].enabled || m.interleaveMatch ||
        !(linear || bytes || m.layout == scope::Layout::FourBanks) || first >= m.samples)
        return pointByPoint(frame, channel, first, out, count);
    if (count > m.samples - first) count = m.samples - first;
    const unsigned shift = 8 * channel;
    // A block starts where its word loads are aligned (the capture banks are): every phase + 1 points.
    const uint32_t block = linear ? 4 : bytes ? 16 : 8, phase = linear ? 1 : block - 1;
    for (uint32_t done = 0; done != count;) {
        const uint32_t logical = uint32_t(m.origin + first + done), p = logical % m.ring;
        uint32_t n = count - done; // of one stretch: no wrap of the ring or of the uint32 origin inside
        if (n > m.ring - p) n = m.ring - p;
        if (logical && n > 0U - logical) n = 0U - logical;
        if (p & phase) {
            const uint32_t head = phase + 1 - (p & phase);
            done += pointByPoint(frame, channel, first + done, out + done, n < head ? n : head);
            continue;
        }
        n -= n % block;
        const uint16_t *row[4];
        if (n && !linear && !bytes) {
            const auto &split = frame.split();
            if (split.active()) {
                uint32_t words = n >> 2;
                const uint16_t *const banks[4] = {frame.bank(0), frame.bank(1), frame.bank(2), frame.bank(3)};
                for (unsigned lane = 0; lane < 4; ++lane) row[lane] = split.contiguous(banks, lane, p >> 2, m.ring >> 2, words);
                if (n > 4 * words) n = (4 * words) - (4 * words) % block;
            } else
                for (unsigned lane = 0; lane < 4; ++lane) row[lane] = frame.bank(lane) + (p >> 2);
        }
        uint32_t copied = 0;
        if (n) {
            if (linear)
                copied = linearBlocks(frame.bank(0) + p, shift, out + done, n);
            else if (bytes) {
                const uint8_t *const lanes[4] = {reinterpret_cast<const uint8_t *>(frame.bank(0)) + (p >> 2),
                                                 reinterpret_cast<const uint8_t *>(frame.bank(1)) + (p >> 2),
                                                 reinterpret_cast<const uint8_t *>(frame.bank(2)) + (p >> 2),
                                                 reinterpret_cast<const uint8_t *>(frame.bank(3)) + (p >> 2)};
                copied = byteBlocks(lanes, out + done, n);
            } else
                copied = wordBlocks(row, shift, out + done, n);
        }
        done += copied;
        if (copied != n || !n) { // a suspect point in the next block, or less than a block is left of the stretch
            const uint32_t rest = count - done < block ? count - done : block;
            done += pointByPoint(frame, channel, first + done, out + done, rest);
        }
    }
    return count;
}
#undef BLOCK_INLINE
} // namespace

void zt_info(void *be, zt_info_t *out) {
    auto &b = backend(be);
    const auto features = b.instrumentFeatures();
    *out = {};
#if OPENOSC_BOARD == 706
    out->model = 1;
#endif
#ifdef OPENOSC_GD32H737
    out->mcu = 1;
#endif
    out->version = b.version();
    out->serial = b.serial();
    out->max_record_points = scope::RecordBudget::Maximum;
    out->generator_levels = features.board.generator == board::GeneratorDriver::Dac;
    out->square_only = generator::PwmOnly;
    out->arbitrary_min_points = generator::ArbitraryLimits::MinimumPoints;
    out->arbitrary_max_points = generator::ArbitraryLimits::MaximumPoints;
    out->interleave = b.interleave().supported;
}

void zt_state(void *be, zt_state_t *out) {
    auto &b = backend(be);
    out->held = b.held();
    out->running = !out->held;
    out->waiting = b.waiting();
    out->triggered = b.triggered();
}

bool zt_health(void *be, zt_health_t *out) {
    power::BatteryState state;
    if (!backend(be).battery(state)) return false;
    *out = {state.millivolts, state.percent, state.external, state.full, state.low};
    return true;
}

bool zt_crash(zt_crash_t *out) {
    const volatile Diagnostics &d = boot_diagnostics;
    if (!d.lastCause) return false;
    *out = {uint8_t(d.lastCause - uint32_t(ResetRecord::Cause::Fault)),
            uint8_t(d.lastSource - uint32_t(ResetRecord::Source::Recovery)),
            d.lastPc, d.lastLr, d.lastCfsr, d.lastHfsr, d.lastDetail};
    return true;
}

// ---------------------------------------------------------------- settings groups

void zt_channel(void *be, unsigned channel, zt_channel_t *out) {
    const auto &r = backend(be).scopeRequest();
    const auto &f = r.frontend;
    const int position = f.position[channel];
    *out = {f.enabled[channel], uint8_t(f.range[channel]), uint8_t(position < 0 ? 0 : position > 160 ? 160 : position),
            uint8_t(f.coupling[channel]), uint16_t(r.probeNumerator[channel]), uint16_t(r.probeDenominator[channel])};
}

zt_outcome_t zt_set_channel(void *be, unsigned channel, const zt_channel_t *v, uint32_t fields) {
    auto &b = backend(be);
    if (channel > 1) return ZT_OUT_OF_RANGE;
    auto r = b.scopeRequest();
    auto &f = r.frontend;
    if (has(fields, ZT_CH_VOLTS_DIV)) {
        if (v->volts_div >= scope::VoltageRanges::Count) return ZT_OUT_OF_RANGE;
        f.range[channel] = v->volts_div;
    }
    if (has(fields, ZT_CH_POSITION)) {
        if (v->position > 160) return ZT_OUT_OF_RANGE;
        f.position[channel] = v->position;
    }
    if (has(fields, ZT_CH_COUPLING)) {
        if (v->coupling > 1) return ZT_OUT_OF_RANGE; // no ground coupling on this board
        f.coupling[channel] = v->coupling ? scope::Coupling::Ac : scope::Coupling::Dc;
    }
    if (has(fields, ZT_CH_PROBE_NUMERATOR) || has(fields, ZT_CH_PROBE_DENOMINATOR)) {
        const uint32_t n = has(fields, ZT_CH_PROBE_NUMERATOR) ? v->probe_numerator : r.probeNumerator[channel];
        const uint32_t d = has(fields, ZT_CH_PROBE_DENOMINATOR) ? v->probe_denominator : r.probeDenominator[channel];
        if (!d || !scope::ProbeAttenuation::contains(r.probeKind[channel], double(n) / d)) return ZT_OUT_OF_RANGE;
        r.probeNumerator[channel] = n;
        r.probeDenominator[channel] = d;
    }
    // The panel's rule: never the last channel off; the trigger follows the remaining one.
    if (has(fields, ZT_CH_ENABLED) && !r.setChannel(channel, v->enabled)) return ZT_REFUSED;
    return taken(apply(b, r));
}

void zt_horizontal(void *be, zt_horizontal_t *out) {
    auto &b = backend(be);
    const auto &r = b.scopeRequest();
    unsigned time_div = 0;
    while (time_div + 1 < std::size(scope::Timebases::Values) && scope::Timebases::Values[time_div] < r.timebaseNs) ++time_div;
    unsigned length = 0;
    while (length + 1 < scope::RecordBudget::StepCount && scope::RecordBudget::Steps[length] < r.recordPoints) ++length;
    *out = {uint8_t(time_div), uint8_t(length), r.rollAuto, r.longerRecord, b.interleave().requested};
}

zt_outcome_t zt_set_horizontal(void *be, const zt_horizontal_t *v, uint32_t fields) {
    auto &b = backend(be);
    if (has(fields, ZT_H_INTERLEAVE)) {
        if (!b.interleave().supported) return ZT_UNSUPPORTED;
        if (!b.interleave(v->interleave)) return ZT_REFUSED;
    }
    auto r = b.scopeRequest();
    bool changed = false;
    if (has(fields, ZT_H_TIME_DIV)) {
        if (v->time_div >= std::size(scope::Timebases::Values)) return ZT_OUT_OF_RANGE;
        r.timebaseNs = scope::Timebases::Values[v->time_div];
        changed = true;
    }
    if (has(fields, ZT_H_RECORD_LENGTH)) {
        if (v->record_length >= scope::RecordBudget::StepCount) return ZT_UNSUPPORTED;
        r.recordPoints = scope::RecordBudget::Steps[v->record_length];
        changed = true;
    }
    if (has(fields, ZT_H_ROLL_AUTO)) { r.rollAuto = v->roll_auto; changed = true; }
    if (has(fields, ZT_H_LONGER_RECORD)) { r.longerRecord = v->longer_record; changed = true; }
    return changed ? taken(apply(b, r)) : ZT_DONE;
}

void zt_trigger(void *be, zt_trigger_t *out) {
    const auto &t = backend(be).scopeRequest().trigger;
    *out = {uint8_t(t.channel), uint8_t(t.edge), uint8_t(t.mode), uint8_t(t.type), uint8_t(t.condition),
            uint8_t(t.videoStandard), uint8_t(t.videoEvent), t.reject, t.level, t.level2, t.position, t.videoLine,
            t.minimumNs, t.maximumNs};
}

zt_outcome_t zt_set_trigger(void *be, const zt_trigger_t *v, uint32_t fields) {
    auto &b = backend(be);
    auto r = b.scopeRequest();
    auto &t = r.trigger;
    if (has(fields, ZT_T_CHANNEL)) {
        if (v->channel > 1 || !r.frontend.enabled[v->channel]) return ZT_REFUSED;
        t.channel = scope::Channel(v->channel);
    }
    if (has(fields, ZT_T_EDGE)) t.edge = scope::Edge(v->edge);
    if (has(fields, ZT_T_MODE)) t.mode = scope::TriggerMode(v->mode);
    if (has(fields, ZT_T_TYPE)) t.type = scope::TriggerType(v->type);
    if (has(fields, ZT_T_CONDITION)) t.condition = scope::TriggerCondition(v->condition);
    if (has(fields, ZT_T_VIDEO_STANDARD)) t.videoStandard = scope::VideoStandard(v->video_standard);
    if (has(fields, ZT_T_VIDEO_EVENT)) t.videoEvent = scope::VideoEvent(v->video_event);
    if (has(fields, ZT_T_REJECT)) t.reject = v->reject;
    if (has(fields, ZT_T_LEVEL)) t.level = v->level;
    if (has(fields, ZT_T_LEVEL2)) t.level2 = v->level2;
    if (has(fields, ZT_T_POSITION)) t.position = v->position;
    if (has(fields, ZT_T_VIDEO_LINE)) t.videoLine = v->video_line;
    if (has(fields, ZT_T_MIN_NS)) t.minimumNs = v->min_ns;
    if (has(fields, ZT_T_MAX_NS)) t.maximumNs = v->max_ns;
    if (!t.valid()) return ZT_OUT_OF_RANGE;
    return taken(apply(b, r, has(fields, ZT_T_LEVEL)));
}

void zt_mode(void *be, zt_mode_t *out) {
    auto &b = backend(be);
    *out = {uint8_t(b.screen()), b.parallel()};
}

zt_outcome_t zt_set_mode(void *be, const zt_mode_t *v, uint32_t fields) {
    auto &b = backend(be);
    if (has(fields, ZT_M_PARALLEL) && !b.parallel(v->parallel)) return ZT_REFUSED;
    if (!has(fields, ZT_M_SCREEN)) return ZT_DONE;
    if (v->screen >= InstrumentModeCount) return ZT_OUT_OF_RANGE;
    return taken(b.screen(MeasurementMode(v->screen)));
}

bool zt_meter_settings(void *be, zt_meter_settings_t *out) {
    auto &b = backend(be);
    const auto &reading = b.meter();
    const auto temperature = b.meterTemperature();
    *out = {uint8_t(b.meterFunction()), 0, uint8_t(temperature.type), uint8_t(temperature.source),
            reading.range == dmm::RangeMode::Auto, reading.packetHold, reading.peerRelative, temperature.fahrenheit,
            int16_t(temperature.manualConfigured() ? temperature.junctionDeciC : dmm::TemperatureSettings::DefaultJunction)};
    return true;
}

zt_outcome_t zt_set_meter(void *be, const zt_meter_settings_t *v, uint32_t fields) {
    auto &b = backend(be);
    if (has(fields, ZT_MS_FUNCTION) && !b.selectFunction(dmm::Function(v->function))) return ZT_REFUSED;
    if (has(fields, ZT_MS_AUTO_RANGE) && !b.setAuto(v->auto_range)) return ZT_REFUSED;
    if (has(fields, ZT_MS_RANGE_INDEX) && !b.setRange(v->range_index)) return ZT_REFUSED;
    if (has(fields, ZT_MS_HOLD) && !b.holdMeter(v->hold)) return ZT_REFUSED;
    if (has(fields, ZT_MS_RELATIVE) && !b.relativeMeter(v->relative)) return ZT_REFUSED;
    if (!has(fields, ZT_MS_THERMOCOUPLE) && !has(fields, ZT_MS_JUNCTION_SOURCE) && !has(fields, ZT_MS_JUNCTION_DECI_C) &&
        !has(fields, ZT_MS_FAHRENHEIT)) return ZT_DONE;
    auto t = b.meterTemperature();
    if (has(fields, ZT_MS_THERMOCOUPLE)) t.type = dmm::ThermocoupleType(v->thermocouple);
    if (has(fields, ZT_MS_JUNCTION_SOURCE)) t.source = dmm::JunctionSource(v->junction_source);
    if (has(fields, ZT_MS_JUNCTION_DECI_C)) t.junctionDeciC = v->junction_deci_c;
    if (has(fields, ZT_MS_FAHRENHEIT)) t.fahrenheit = v->fahrenheit;
    if (!t.valid()) return ZT_OUT_OF_RANGE;
    return taken(b.meterTemperature(t));
}

bool zt_generator(void *be, zt_generator_t *out) {
    auto &b = backend(be);
    const auto snapshot = b.generator();
    const auto &s = snapshot.requested;
    *out = {snapshot.enabled, b.generatorStartup(), uint8_t(s.shape), uint8_t(s.level), uint8_t(s.squareDrive),
            uint8_t(s.program.mode), uint8_t(s.program.direction), s.program.low, s.program.high, s.program.cycles,
            s.program.idle, s.minimumCode, s.maximumCode, s.dutyPermille, s.amplitudeMillivolts, s.program.tenths,
            s.scale.millivolts, s.arbitrarySamplesPerSecond, generator::Frequency::millihertz(s.frequencyHz)};
    return true;
}

zt_outcome_t zt_set_generator(void *be, const zt_generator_t *v, uint32_t fields) {
    auto &b = backend(be);
    if (has(fields, ZT_G_RESTORE_AT_START) && !b.generatorStartup(v->restore_at_start)) return ZT_REFUSED;
    const auto snapshot = b.generator();
    auto s = snapshot.requested;
    if (has(fields, ZT_G_SHAPE)) s.shape = generator::Shape(v->shape);
    if (has(fields, ZT_G_LEVEL)) s.level = generator::Level(v->level);
    if (has(fields, ZT_G_SQUARE_DRIVE)) s.squareDrive = generator::SquareDrive(v->square_drive);
    if (has(fields, ZT_G_FREQUENCY)) s.frequencyHz = generator::Frequency::rational(v->frequency_millihertz);
    if (has(fields, ZT_G_MINIMUM_CODE)) s.minimumCode = v->minimum_code;
    if (has(fields, ZT_G_MAXIMUM_CODE)) s.maximumCode = v->maximum_code;
    if (has(fields, ZT_G_DUTY)) s.dutyPermille = v->duty_permille;
    if (has(fields, ZT_G_AMPLITUDE)) s.amplitudeMillivolts = v->amplitude_mv;
    if (has(fields, ZT_G_ARBITRARY_RATE)) s.arbitrarySamplesPerSecond = v->arbitrary_rate_hz;
    if (has(fields, ZT_G_SWEEP_MODE)) s.program.mode = generator::Program::Mode(v->sweep_mode);
    if (has(fields, ZT_G_SWEEP_DIRECTION)) s.program.direction = generator::Program::Direction(v->sweep_direction);
    if (has(fields, ZT_G_LOW_STEP)) s.program.low = v->low_step;
    if (has(fields, ZT_G_HIGH_STEP)) s.program.high = v->high_step;
    if (has(fields, ZT_G_TIME_TENTHS)) s.program.tenths = v->time_tenths;
    if (has(fields, ZT_G_CYCLES)) s.program.cycles = v->cycles;
    if (has(fields, ZT_G_IDLE)) s.program.idle = v->idle;
    if (has(fields, ZT_G_DAC_SCALE)) s.scale.millivolts = v->dac_scale_mv;
    if (!s.valid()) return ZT_OUT_OF_RANGE;
    if (!s.same(snapshot.requested) && !b.configureGenerator(s)) return ZT_REFUSED;
    if (has(fields, ZT_G_ENABLED) && !b.output(v->enabled)) return ZT_REFUSED;
    return ZT_DONE;
}

void zt_output(void *be, zt_output_t *out) {
    const auto s = backend(be).generator();
    const double hertz = s.enabled ? s.applied.actualHz.value() : 0;
    *out = {uint64_t(hertz * 1000 + 0.5), s.enabled, uint8_t(s.status), uint8_t(s.fault), s.faults, s.arbitraryPoints};
}

// ---------------------------------------------------------------- commands

zt_outcome_t zt_run(void *be, bool single) {
    auto &b = backend(be);
    b.releaseFrame();
    leased = nullptr;
    return taken(b.run(single));
}
zt_outcome_t zt_stop(void *be) { backend(be).stop(); return ZT_DONE; }
zt_outcome_t zt_force(void *be) { return taken(backend(be).forceTrigger()); }
zt_outcome_t zt_auto_setup(void *be) { return taken(backend(be).autoScale()); }
zt_outcome_t zt_reset_statistics(void *be) { backend(be).resetMeterStatistics(); return ZT_DONE; }

zt_outcome_t zt_press_key(void *be, unsigned key, unsigned hold_ms) {
    if (key > 12 || hold_ms < scpi::Backend::KeyMinMs || hold_ms > scpi::Backend::KeyMaxMs) return ZT_OUT_OF_RANGE;
    return taken(backend(be).pressKey(1u << key, hold_ms)); // Keypad::Key is this bit.
}
static_assert(Keypad::F1 == 1 && Keypad::Mode == 1u << 9 && Keypad::Relative == 1u << 12, "Key of the protocol");

zt_outcome_t zt_arbitrary(void *be, const void *owner, const uint16_t *points, size_t count) {
    auto &b = backend(be);
    if (!generator::ArbitraryLimits::points(uint32_t(count))) return ZT_OUT_OF_RANGE;
    for (size_t i = 0; i < count; ++i)
        if (points[i] > generator::ArbitraryLimits::MaximumCode) return ZT_OUT_OF_RANGE;
    const int16_t begun = b.arbitraryBegin(owner, uint32_t(count * 2));
    if (begun) return begun == -241 ? ZT_UNSUPPORTED : ZT_REFUSED;
    for (size_t i = 0; i < count; ++i) {
        b.arbitraryByte(owner, uint8_t(points[i]));
        b.arbitraryByte(owner, uint8_t(points[i] >> 8));
    }
    const int16_t done = b.arbitraryCommit(owner);
    return !done ? ZT_DONE : done == -241 ? ZT_UNSUPPORTED : ZT_REFUSED;
}

// ---------------------------------------------------------------- captures

bool zt_capture_take(void *be, uint32_t after, zt_capture_t *out) {
    auto &b = backend(be);
    const uint32_t newest = b.frameSequence();
    if (!newest || newest == after) return false;
    const scope::FrameView *frame = b.frame(true);
    if (!frame) return false;
    const auto &m = frame->metadata();
    if (m.sequence == after || !m.samples) { b.releaseFrame(); return false; }
    *out = {};
    out->sequence = m.sequence;
    out->rate_numerator = m.samplesPerSecond.numerator;
    out->rate_denominator = m.samplesPerSecond.denominator;
    out->samples = m.samples;
    out->trigger_index = m.triggerIndex;
    out->time_div_ns = m.timebaseNs;
    out->trigger_shift = m.triggerShift;
    out->event_offset = m.eventKnown ? m.eventOffset : 0;
    out->triggered = m.triggered;
    out->rolling = m.rolling;
    out->forced = m.forced;
    for (unsigned c = 0; c < 2; ++c) {
        const auto &channel = m.channels[c];
        out->enabled[c] = channel.enabled && !(m.layout == scope::Layout::InterleavedCh1 && c);
        const int position = channel.analogPosition;
        out->channel[c] = {channel.voltsPerCode, channel.zeroCode, uint16_t(channel.millivoltsPerDivision),
                           uint16_t(channel.probeNumerator), uint16_t(channel.probeDenominator), uint8_t(channel.coupling),
                           uint8_t(position < 0 ? 0 : position > 160 ? 160 : position), channel.calibrated};
    }
    leased = frame;
    return true;
}

size_t zt_capture_copy(void *, unsigned channel, uint32_t first, uint8_t *out, size_t count) {
    return leased ? codes(*leased, channel, first, out, uint32_t(count)) : 0;
}

void zt_capture_release(void *be) {
    if (!leased) return;
    leased = nullptr;
    backend(be).releaseFrame();
}

// ---------------------------------------------------------------- readings

bool zt_meter_reading(void *be, uint32_t after, zt_reading_t *out) {
    auto &b = backend(be);
    const auto &r = b.meter();
    if (!r.sequence || r.sequence == after) return false;
    *out = {};
    out->sequence = r.sequence;
    out->function = uint8_t(b.meterFunction());
    out->quantity = uint8_t(r.primary.quantity);
    out->status = uint8_t(r.primary.status);
    out->range_mode = uint8_t(r.range);
    out->decimals = r.decimals;
    out->has_value = r.primary.valid();
    out->value = out->has_value ? r.primary.si : 0;
    out->has_secondary = r.secondary.valid();
    out->secondary_quantity = uint8_t(r.secondary.quantity);
    out->secondary_value = out->has_secondary ? r.secondary.si : 0;
    out->hold = r.packetHold;
    out->relative = r.peerRelative;
    out->true_rms = r.trueRms;
    text(out->text, r.mainText);
    text(out->unit, r.unit);
    text(out->secondary_text, r.secondaryText);
    return true;
}

bool zt_counter(void *be, unsigned channel, zt_counter_t *out) {
    auto &b = backend(be);
    if (channel > 1 || !b.scopeRequest().frontend.enabled[channel]) return false;
    scope::CounterReading reading;
    *out = {};
    out->present = b.counter(channel, reading) && reading.valid;
    if (out->present) {
        out->hertz = reading.hertz;
        out->edges = reading.edges;
        out->gate_us = reading.gateUs;
        out->quality = uint8_t(reading.quality);
    }
    return true;
}

// ---------------------------------------------------------------- the screen and power settings

namespace {
template <size_t N> bool choice(const uint32_t (&choices)[N], uint32_t value, uint8_t &index) {
    for (size_t i = 0; i < N; ++i)
        if (choices[i] == value) { index = uint8_t(i); return true; }
    return false;
}
} // namespace

uint32_t zt_panel(void *be, zt_panel_t *out) {
    *out = {};
    IdleSettings idle;
    const uint32_t brightness = backend(be).brightness();
    if (!brightness || !backend(be).idleSettings(idle)) return 0;
    out->brightness = uint8_t(brightness);
    out->wake = uint8_t(idle.wake);
    uint32_t fields = ZT_F(ZT_P_BRIGHTNESS) | ZT_F(ZT_P_WAKE);
    if (choice(IdleSettings::BacklightChoices, idle.backlightSeconds, out->backlight_off)) fields |= ZT_F(ZT_P_BACKLIGHT_OFF);
    if (choice(IdleSettings::DimLevels, idle.dimPercent, out->idle_level)) fields |= ZT_F(ZT_P_IDLE_LEVEL);
    if (choice(IdleSettings::OffChoices, idle.powerOffMinutes, out->power_off)) fields |= ZT_F(ZT_P_POWER_OFF); // else a legacy value
    return fields;
}

zt_outcome_t zt_set_panel(void *be, const zt_panel_t *value, uint32_t fields) {
    auto &b = backend(be);
    IdleSettings idle;
    uint32_t brightness = b.brightness();
    if (!brightness || !b.idleSettings(idle)) return ZT_UNSUPPORTED;
    if (has(fields, ZT_P_BRIGHTNESS)) brightness = value->brightness;
    if (has(fields, ZT_P_BACKLIGHT_OFF)) {
        if (value->backlight_off >= sizeof IdleSettings::BacklightChoices / sizeof *IdleSettings::BacklightChoices) return ZT_OUT_OF_RANGE;
        idle.backlightSeconds = IdleSettings::BacklightChoices[value->backlight_off];
    }
    if (has(fields, ZT_P_IDLE_LEVEL)) {
        if (value->idle_level >= sizeof IdleSettings::DimLevels / sizeof *IdleSettings::DimLevels) return ZT_OUT_OF_RANGE;
        idle.dimPercent = IdleSettings::DimLevels[value->idle_level];
    }
    if (has(fields, ZT_P_POWER_OFF)) {
        if (value->power_off >= sizeof IdleSettings::OffChoices / sizeof *IdleSettings::OffChoices) return ZT_OUT_OF_RANGE;
        idle.powerOffMinutes = IdleSettings::OffChoices[value->power_off];
    }
    if (has(fields, ZT_P_WAKE)) {
        if (value->wake >= IdleSettings::WakeCount) return ZT_OUT_OF_RANGE;
        idle.wake = IdleSettings::Wake(value->wake);
    }
    const int e = b.screenSettings(brightness, idle);
    return e == 0 ? ZT_DONE : e == -222 ? ZT_OUT_OF_RANGE : ZT_REFUSED;
}

// ---------------------------------------------------------------- the zero of the scope

bool zt_zeroing(void *be, zt_zeroing_t *out) {
    scpi::Backend::ZeroState s;
    if (!backend(be).zeroState(s)) return false;
    *out = {s.inForce, s.result, s.percent};
    return true;
}

zt_outcome_t zt_zero(void *be, unsigned zero) {
    if (zero != 1 && zero != 2) return ZT_OUT_OF_RANGE; // Factory is no zeroing.
    zt_capture_release(be); // As apply(): a leased record would hold the captures the zeroing takes.
    auto &b = backend(be);
    return taken(b.calibrate(zero == 1 ? scpi::Backend::Calibration::SoftwareZero : scpi::Backend::Calibration::HardwareZero) == 0);
}

void zt_zero_cancel(void *be) { backend(be).calibrationAbort(); }

// ---------------------------------------------------------------- the captures of the drive

namespace {
struct Listing { zt_file_t *out; uint32_t skip, room, count, total; };
void listed(void *context, const char *name, uint32_t bytes, uint32_t written) {
    auto &l = *static_cast<Listing *>(context);
    if (std::strlen(name) > ZT_FILE_NAME) return; // No name the firmware or a person gives a capture.
    if (l.total++ < l.skip || l.count == l.room) return;
    zt_file_t &file = l.out[l.count++];
    text(file.name, name);
    file.bytes = bytes;
    file.written = written;
}
// The name of a pack as a C string; false: longer than a name may be, or with a 0 in it.
bool cName(char (&out)[ZT_FILE_NAME + 1], const char *name, size_t length) {
    if (!length || length > ZT_FILE_NAME || std::memchr(name, 0, length)) return false;
    std::memcpy(out, name, length);
    out[length] = '\0';
    return true;
}
} // namespace

bool zt_files(void *be, uint32_t skip, zt_file_t *out, uint32_t room, uint32_t *count, uint32_t *total, uint32_t *free_bytes) {
    Listing l{out, skip, room, 0, 0};
    const int e = backend(be).captureList(listed, &l, *free_bytes);
    *count = l.count;
    *total = l.total;
    return e == 0;
}
bool zt_file_open(void *be, const char *name, size_t length, uint32_t *bytes) {
    char n[ZT_FILE_NAME + 1];
    return cName(n, name, length) && backend(be).captureOpen(n, *bytes) == 0;
}
size_t zt_file_read(void *be, uint32_t offset, uint8_t *out, size_t count) { return backend(be).fileRead(offset, out, count); }
void zt_file_close(void *be) { backend(be).fileClose(); }
zt_outcome_t zt_file_delete(void *be, const char *name, size_t length) {
    char n[ZT_FILE_NAME + 1];
    return taken(cName(n, name, length) && backend(be).captureDelete(n) == 0);
}
zt_outcome_t zt_save_capture(void *be) {
    zt_capture_release(be);
    bool restarted = false; // ANAL:ACT SAVERAW: the record on show, saved as the menu saves it.
    return taken(backend(be).menuAction(scpi::Menu::Analyze, "SAVERAW", restarted) == 0);
}
int zt_capture_saved(void *be) { return backend(be).captureSaved(); }

// ---------------------------------------------------------------- screen

uint32_t zt_screen_capture(void *be, uint32_t *bytes) {
    *bytes = BmpImage::FileBytes;
    return backend(be).screenCapture();
}
size_t zt_screen_read(void *be, uint32_t ticket, uint32_t offset, uint8_t *out, size_t count) {
    return backend(be).screenRead(ticket, offset, out, count);
}
void zt_screen_end(void *be, uint32_t ticket) { backend(be).screenEnd(ticket); }
