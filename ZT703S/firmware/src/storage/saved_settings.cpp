#include "openosc/storage/saved_files.hpp"
#include "../adhoc/files.h"
#include "openosc/i18n/text.hpp"
#include "openosc/acquisition/timebases.hpp"
#include <cstring>
#include <iterator>

namespace openosc::saved {
namespace {
// The pack keeps a language by its place in locales/languages.json, the same in every build: a build's own
// index depends on the languages it takes. A new language is appended here as there.
constexpr const char *Registry[] = {"en", "de", "zh-CN", "ru", "es", "uk", "fr", "sk", "it", "ko", "nl", "pl", "fa"};
uint8_t registryPlace(uint8_t language) {
    for (unsigned i = 0; i < std::size(Registry); ++i)
        if (!std::strcmp(Registry[i], i18n::code(language))) return uint8_t(i);
    return 0; // English.
}
#ifdef OPENOSC_APPLICATION
__attribute__((section(".settings_workspace")))
#endif
zt_settings_t settings; // Off the stack; filled before every use.

// Slot by slot from the top, two bits each.
template <class Block> uint8_t pack(const BlockOrder<Block> &order) {
    unsigned bits = 0;
    for (unsigned slot = 0; slot < BlockOrder<Block>::Size; ++slot) bits |= unsigned(order.at(slot)) << (2 * slot);
    return uint8_t(bits);
}
template <class Block> void unpack(uint8_t bits, BlockOrder<Block> &order) {
    for (unsigned slot = 0; slot < BlockOrder<Block>::Size; ++slot) order.place(slot, Block(bits >> (2 * slot) & 3U));
}
uint32_t pack(const ColorValue &c) { return c.index | c.r << 8 | c.g << 16 | uint32_t(c.b) << 24; }
ColorValue color(uint32_t bits) { return {uint8_t(bits), uint8_t(bits >> 8), uint8_t(bits >> 16), uint8_t(bits >> 24)}; }
static_assert(ScopeAppearance::Roles == ZT_SCOPE_COLORS && MeterAppearance::Roles == ZT_METER_ROLES,
              "A new role: the arrays of the description grow too");
static_assert(sizeof decoding::LinSettings::lengths == ZT_LIN_LENGTHS && scope::ReadoutSelection::PerChannel * 2 == ZT_READOUTS);
static_assert(generator::AwgFilename::Capacity == ZT_AWG_FILE);
} // namespace

size_t encode(const Preferences &v, const char *awg, char *output, size_t capacity) {
    if (!v.valid()) return 0;
    auto &f = settings;
    f = {};
    f.display = {uint8_t(v.brightness), uint8_t(v.theme), v.utcOffsetQuarters, v.showFps, v.tooltipsHidden, v.batteryDisplay,
                 v.batteryColor, v.panReverse != 0, v.clockIndicator != 0, v.holdTime, v.menuLeftStep, uint8_t(v.menuContrast),
                 registryPlace(v.language), v.swapChannels != 0, uint8_t(v.mode), v.legacyIdentity, v.meterRememberFunction,
                 v.scopeAdjustmentPopups, v.meterAdjustmentPopups};
    f.power = {v.batteryGainPermille, v.batteryOffsetMv, v.usbController, v.companionState, uint16_t(v.idle.backlightSeconds),
               uint8_t(v.idle.dimPercent), uint8_t(v.idle.wake), uint8_t(v.idle.powerOffMinutes)};
    const auto &s = v.scope;
    f.ch1 = {s.enabled[0] != 0, s.coupling[0] != 0, uint8_t(s.position[0]), uint16_t(v.millivolts[0]),
             uint16_t(s.probeNumerator[0]), uint16_t(s.probeDenominator[0])};
    f.ch2 = {s.enabled[1] != 0, s.coupling[1] != 0, uint8_t(s.position[1]), uint16_t(v.millivolts[1]),
             uint16_t(s.probeNumerator[1]), uint16_t(s.probeDenominator[1])};
    f.trigger_times = {s.triggerMinimumNs, s.triggerMaximumNs};
    f.trigger = {s.triggerPosition, s.triggerLevel, s.triggerLevel2, s.triggerSource != 0, s.triggerEdge != 0, s.triggerMode,
                 s.triggerReject != 0, s.triggerType, s.triggerCondition, s.triggerVideoLine, s.triggerVideo};
    f.capture = {s.recordPoints, uint8_t(s.runMode), uint8_t(s.rollAuto), uint8_t(s.longerRecord), uint8_t(s.interleave),
                 uint8_t(s.factoryRecordFormat), s.measurements.shortWindowCounter,
                 s.measurements.basis == scope::ReadoutBasis::Record, pack(s.arrangement)};
    for (unsigned c = 0; c < 2; ++c)
        for (unsigned i = 0; i < scope::ReadoutSelection::PerChannel; ++i)
            f.readouts[c * scope::ReadoutSelection::PerChannel + i] = s.measurements.values[c][i];
    f.scheme = uint8_t(s.appearance.scheme);
    for (unsigned i = 0; i < ZT_SCOPE_COLORS; ++i) f.scope_colors[i] = pack(s.appearance.roles[i]);
    const auto &k = s.keys;
    f.keys = {k.automatic == ScopeKeys::Auto::Classic, uint8_t(k.holds[0]), uint8_t(k.holds[1]), uint8_t(k.holds[2]),
              uint8_t(k.holds[3]), k.keepZoom, k.invertScale, k.keepOffset, k.channelMenuCycle, k.allScaleSteps};
    const auto &b = v.bode;
    f.bode = {b.start, b.stop, b.density, b.settle, b.averages, b.drive, b.customLow, b.customHigh};

    f.generator = {v.generatorShape, v.generatorLevel, v.generatorSquareDrive != 0, v.generatorStartup != 0,
                   v.generatorLastOutput != 0, v.generatorReference, v.generatorDutyPermille, v.generatorAmplitudeMillivolts,
                   v.generatorFullScaleMillivolts, pack(v.generatorArrangement)};
    f.generator_codes = {v.generatorMinimumCode, v.generatorMaximumCode, v.generatorArbitraryRate};
    const auto &p = v.generatorProgram;
    f.generator_program = {uint8_t(p.mode), uint8_t(p.direction), p.low, p.high, p.tenths, p.cycles, p.idle};
    f.timebase_ns = v.timebaseNs;
    f.generator_millihertz = v.generatorMillihertz;

    const auto &d = s.decoder;
    f.decode = {d.enabled != 0, uint8_t(d.protocol), uint8_t(d.view), d.update == decoding::Update::Live, d.channel != 0,
                d.hysteresis == decoding::Hysteresis::Manual, d.sbusNormal != 0, d.dshotBidirectional != 0, d.dcf77Inverted != 0,
                d.dcf77Carrier, d.sdi12Normal != 0, d.smbusPec, d.swdTurnaround, d.swdDataPhase, d.crsfBaudUnits};
    f.decode_levels = {d.thresholdMv[0], d.thresholdMv[1]};
    f.decode_noise = {d.hysteresisMv, d.minPulseNs};
    f.uart = {d.uart.baud, d.uart.dataBits, d.uart.parity, d.uart.stopHalfBits, d.uart.msbFirst != 0, d.uart.inverted != 0,
              d.uart.ascii, d.uart.rs232ThresholdMv};
    f.spi = {d.spi.clockChannel != 0, d.spi.mode, d.spi.bits, d.spi.msbFirst != 0, d.spi.manual != 0, d.spi.gapNs};
    f.spi_manual_start = d.spi.manualStart;
    f.can = {d.can.bitrate, d.can.dataBitrate, d.can.samplePointPermille, d.can.dataSamplePointPermille};
    f.can_difference_mv = d.can.differenceMv;
    f.lines = {d.rs485.thresholdMv, d.lin.baud};
    f.wires = {uint8_t(d.can.source), d.rs485.source == decoding::Rs485Source::Receiver, d.rs485.inverted != 0,
               d.i2c.sdaChannel != 0, d.lin.enhanced != 0};
    for (unsigned i = 0; i < ZT_LIN_LENGTHS; ++i) f.lin_lengths[i] = d.lin.lengths[i];

    const auto &m = v.meter;
    f.meter = {m.display, m.statistics != 0, m.automatic != 0, m.range, m.bar != 0, m.diodeTones, m.f2Priority,
               m.f4.temperature, m.f4.currentLoop,
               uint8_t(m.face < MeterPreferences::LegacyFaces ? m.face : MeterPreferences::LegacyFaces - 1), m.palette, uint8_t(m.rangeFunction), m.preset != 0, m.barUnit,
               m.largeReading, m.trendSpan, pack(m.digitalArrangement), pack(m.analogArrangement), uint8_t(v.meterFunction)};
    for (unsigned i = 0; i < ZT_METER_ROLES; ++i) {
        const auto &role = m.appearance.roles[i];
        f.meter_roles[i] = role.color | role.font << 8 | role.style << 16 | uint64_t(role.r) << 24 | uint64_t(role.g) << 32 |
                           uint64_t(role.b) << 40;
    }
    f.log_warn = {m.log.mode() == dmm::LogMode::Event, uint8_t(m.log.intervalIndex()), uint8_t(m.log.durationIndex()),
                  uint8_t(m.log.bandIndex()), m.voltageWarning.enabled, m.voltageWarning.dcVolts, m.voltageWarning.acVolts,
                  m.voltageWarningColor};
    f.hold = {uint8_t(m.hold.mode), m.hold.delayMs, m.hold.stableMs, m.hold.bandDigits};
    f.holding = {m.hold.rearmDigits, m.hold.minReadings, m.hold.zeroDigits};
    f.temperature = {m.temperature.junctionDeciC, m.temperature.fahrenheit, uint8_t(m.temperature.source),
                     uint8_t(m.temperature.type)};
    f.current_loop = {m.currentLoop.lowTenths, m.currentLoop.highTenths, uint8_t(m.currentLoop.unit), m.currentLoop.flags};
    if (awg)
        for (unsigned i = 0; i + 1 < ZT_AWG_FILE && awg[i]; ++i) f.awg_file[i] = awg[i];
    // The second pack. A gas-discharge face is Segment in the first one and counts past it here.
    f.more = true;
    f.extra = {s.triggerHoldoffUs, m.dbmCustom, s.probeKindBits, s.beeperPitch, s.beeperDuty,
               uint8_t(m.face < MeterPreferences::LegacyFaces ? 0 : m.face - (MeterPreferences::LegacyFaces - 1)),
               uint8_t(m.clamp), m.dbmPreset, uint8_t(m.temperature.sensor), m.temperature.leadCentiOhms,
               m.temperature.offsetDeciC};
    return zt_save_settings(&f, reinterpret_cast<uint8_t *>(output), capacity);
}

bool decode(const char *input, size_t bytes, Preferences &output, generator::AwgFilename *awg) {
    auto &f = settings;
    if (!zt_load_settings(reinterpret_cast<const uint8_t *>(input), bytes, &f)) return false;
    Preferences v;
    const auto &x = f.display;
    v.brightness = x.brightness;
    v.theme = Preferences::ThemeMode(x.theme);
    v.utcOffsetQuarters = x.utc_quarters;
    v.showFps = x.show_fps;
    v.tooltipsHidden = x.tooltips_hidden;
    v.batteryDisplay = x.battery_display;
    v.batteryColor = x.battery_color;
    v.panReverse = x.pan_reverse;
    v.clockIndicator = x.clock_indicator;
    v.holdTime = x.hold_time;
    v.menuLeftStep = x.menu_left_step;
    v.menuContrast = MenuContrast(x.menu_contrast);
    // English for a language this build does not take.
    v.language = x.language < std::size(Registry) ? i18n::find(Registry[x.language]) : i18n::English;
    v.swapChannels = x.swap_channels;
    v.mode = x.instrument_mode;
    v.legacyIdentity = x.legacy_identity;
    v.meterRememberFunction = x.meter_remember_function;
    v.scopeAdjustmentPopups = x.scope_popups;
    v.meterAdjustmentPopups = x.meter_popups;
    v.batteryGainPermille = f.power.battery_gain_permille;
    v.batteryOffsetMv = f.power.battery_offset_mv;
    v.usbController = f.power.usb_controller;
    v.companionState = f.power.companion;
    v.idle.backlightSeconds = f.power.backlight_s;
    v.idle.dimPercent = f.power.dim_percent;
    v.idle.wake = IdleSettings::Wake(f.power.wake);
    v.idle.powerOffMinutes = f.power.power_off_minutes;

    auto &s = v.scope;
    const auto probe = [&](const auto &ch, unsigned c) { // ch1 and ch2 are two types of one shape.
        s.enabled[c] = ch.enabled;
        s.coupling[c] = ch.coupling;
        s.position[c] = ch.position;
        v.millivolts[c] = ch.millivolts;
        s.probeNumerator[c] = ch.numerator;
        s.probeDenominator[c] = ch.denominator;
    };
    probe(f.ch1, 0);
    probe(f.ch2, 1);
    s.triggerMinimumNs = f.trigger_times.minimum_ns;
    s.triggerMaximumNs = f.trigger_times.maximum_ns;
    const auto &t = f.trigger;
    s.triggerPosition = t.position;
    s.triggerLevel = t.level;
    s.triggerLevel2 = t.level2;
    s.triggerSource = t.source;
    s.triggerEdge = t.edge;
    s.triggerMode = t.mode;
    s.triggerReject = t.reject;
    s.triggerType = t.kind;
    s.triggerCondition = t.condition;
    s.triggerVideoLine = t.video_line;
    s.triggerVideo = t.video;
    const auto &a = f.capture;
    s.recordPoints = a.record_points;
    s.runMode = a.run_mode;
    s.rollAuto = a.roll_auto;
    s.longerRecord = a.longer_record;
    s.interleave = a.interleave;
    s.factoryRecordFormat = a.factory_record_format;
    s.measurements.shortWindowCounter = a.short_window_counter;
    s.measurements.basis = a.record_basis ? scope::ReadoutBasis::Record : scope::ReadoutBasis::Screen;
    unpack(a.arrangement, s.arrangement);
    for (unsigned c = 0; c < 2; ++c)
        for (unsigned i = 0; i < scope::ReadoutSelection::PerChannel; ++i)
            s.measurements.values[c][i] = f.readouts[c * scope::ReadoutSelection::PerChannel + i];
    s.appearance.scheme = ScopeScheme(f.scheme);
    for (unsigned i = 0; i < ZT_SCOPE_COLORS; ++i) s.appearance.roles[i] = color(f.scope_colors[i]);
    const auto &k = f.keys;
    s.keys.automatic = k.classic_auto ? ScopeKeys::Auto::Classic : ScopeKeys::Auto::Quick;
    s.keys.holds = {ScopeKeys::Shortcut(k.f1_hold), ScopeKeys::Shortcut(k.f2_hold), ScopeKeys::Shortcut(k.f3_hold),
                    ScopeKeys::Shortcut(k.f4_hold)};
    s.keys.keepZoom = k.keep_zoom;
    s.keys.invertScale = k.invert_scale;
    s.keys.keepOffset = k.keep_offset;
    s.keys.channelMenuCycle = k.channel_menu_cycle;
    s.keys.allScaleSteps = k.all_scale_steps;
    v.bode.start = f.bode.start;
    v.bode.stop = f.bode.stop;
    v.bode.density = f.bode.density;
    v.bode.settle = f.bode.settle;
    v.bode.averages = f.bode.averages;
    v.bode.drive = f.bode.drive;
    v.bode.customLow = f.bode.low;
    v.bode.customHigh = f.bode.high;

    const auto &g = f.generator;
    v.generatorShape = g.shape;
    v.generatorLevel = g.level;
    v.generatorSquareDrive = g.square_drive;
    v.generatorStartup = g.startup;
    v.generatorLastOutput = g.last_output;
    v.generatorReference = g.reference;
    v.generatorDutyPermille = g.duty_permille;
    v.generatorAmplitudeMillivolts = g.amplitude_mv;
    v.generatorFullScaleMillivolts = generator::DacScale::valid(g.full_scale_mv) ? g.full_scale_mv : generator::DacScale::Default;
    unpack(g.arrangement, v.generatorArrangement);
    v.generatorMinimumCode = f.generator_codes.minimum;
    v.generatorMaximumCode = f.generator_codes.maximum;
    v.generatorArbitraryRate = f.generator_codes.arbitrary_rate;
    const auto &p = f.generator_program;
    v.generatorProgram = {generator::Program::Mode(p.mode), generator::Program::Direction(p.direction), p.low, p.high,
                          p.tenths, p.cycles, p.idle};
    v.timebaseNs = f.timebase_ns;
    if (v.timebaseNs >= 10 && v.timebaseNs <= 20000000000ULL)
        v.timebaseNs = scope::Timebases::nearest(double(v.timebaseNs));
    v.generatorMillihertz = f.generator_millihertz;
    // A limit lowered since the save: clamped, the rest kept.
    if (v.generatorShape < sizeof generator::ShapeNames / sizeof *generator::ShapeNames &&
        v.generatorLevel <= unsigned(generator::Level::Custom)) {
        const uint64_t limit = generator::Capabilities::maximumMillihertz(generator::Shape(v.generatorShape),
                                                                           generator::Level(v.generatorLevel));
        if (limit && v.generatorMillihertz > limit) v.generatorMillihertz = limit;
    }
    if (!generator::Capabilities::Levels || !v.validProgram()) {
        // Never substitute a continuous output for an unsupported program at startup.
        if (v.generatorProgram.active()) v.generatorLastOutput = 0;
        v.generatorProgram = {};
    }

    auto &d = s.decoder;
    const auto &e = f.decode;
    d.enabled = e.enabled;
    d.protocol = decoding::Protocol(e.protocol);
    d.view = decoding::View(e.view);
    d.update = e.live ? decoding::Update::Live : decoding::Update::Complete;
    d.channel = e.channel;
    d.hysteresis = e.manual_hysteresis ? decoding::Hysteresis::Manual : decoding::Hysteresis::Auto;
    d.sbusNormal = e.sbus_normal;
    d.dshotBidirectional = e.dshot_bidirectional;
    d.dcf77Inverted = e.dcf77_inverted;
    d.dcf77Carrier = e.dcf77_carrier;
    d.sdi12Normal = e.sdi12_normal;
    d.smbusPec = e.smbus_pec;
    d.swdTurnaround = e.swd_turnaround;
    d.swdDataPhase = e.swd_data_phase;
    d.crsfBaudUnits = e.crsf_baud_units;
    d.thresholdMv[0] = f.decode_levels.ch1_mv;
    d.thresholdMv[1] = f.decode_levels.ch2_mv;
    d.hysteresisMv = f.decode_noise.hysteresis_mv;
    d.minPulseNs = f.decode_noise.min_pulse_ns;
    d.uart.baud = f.uart.baud;
    d.uart.dataBits = f.uart.data_bits;
    d.uart.parity = f.uart.parity;
    d.uart.stopHalfBits = f.uart.stop_half_bits;
    d.uart.msbFirst = f.uart.msb_first;
    d.uart.inverted = f.uart.inverted;
    d.uart.ascii = f.uart.ascii;
    d.uart.rs232ThresholdMv = f.uart.rs232_threshold_mv;
    d.spi.clockChannel = f.spi.clock_channel;
    d.spi.mode = f.spi.mode;
    d.spi.bits = f.spi.bits;
    d.spi.msbFirst = f.spi.msb_first;
    d.spi.manual = f.spi.manual;
    d.spi.gapNs = f.spi.gap_ns;
    d.spi.manualStart = f.spi_manual_start;
    d.can.bitrate = f.can.bitrate;
    d.can.dataBitrate = f.can.data_bitrate;
    d.can.samplePointPermille = f.can.sample_point;
    d.can.dataSamplePointPermille = f.can.data_sample_point;
    d.can.differenceMv = f.can_difference_mv;
    d.can.source = decoding::CanSource(f.wires.can_source);
    d.rs485.thresholdMv = f.lines.rs485_threshold_mv;
    d.rs485.source = f.wires.rs485_source ? decoding::Rs485Source::Receiver : decoding::Rs485Source::Difference;
    d.rs485.inverted = f.wires.rs485_inverted;
    d.lin.baud = f.lines.lin_baud;
    d.lin.enhanced = f.wires.lin_enhanced;
    for (unsigned i = 0; i < ZT_LIN_LENGTHS; ++i) d.lin.lengths[i] = f.lin_lengths[i];
    d.i2c.sdaChannel = f.wires.i2c_sda_channel;

    auto &m = v.meter;
    const auto &y = f.meter;
    m.display = y.display;
    m.statistics = y.statistics;
    m.automatic = y.automatic;
    m.range = y.range_index;
    m.bar = y.bar;
    m.diodeTones = y.diode_tones;
    m.f2Priority = y.f2_priority;
    m.f4.temperature = y.f4_temperature;
    m.f4.currentLoop = y.f4_current_loop;
    m.face = y.face;
    m.palette = y.palette;
    m.rangeFunction = y.range_function;
    m.preset = y.preset;
    m.barUnit = y.bar_unit;
    m.largeReading = y.large_reading;
    m.trendSpan = y.trend_span;
    unpack(y.digital_arrangement, m.digitalArrangement);
    unpack(y.analog_arrangement, m.analogArrangement);
    v.meterFunction = y.meter_function;
    for (unsigned i = 0; i < ZT_METER_ROLES; ++i) {
        const uint64_t bits = f.meter_roles[i];
        auto &role = m.appearance.roles[i];
        role.color = uint8_t(bits);
        role.font = uint8_t(bits >> 8);
        role.style = uint8_t(bits >> 16);
        role.r = uint8_t(bits >> 24);
        role.g = uint8_t(bits >> 32);
        role.b = uint8_t(bits >> 40);
    }
    const auto &w = f.log_warn;
    m.log.mode(w.log_events ? dmm::LogMode::Event : dmm::LogMode::Interval);
    if (!m.log.intervalIndex(w.log_interval) || !m.log.durationIndex(w.log_duration) || !m.log.bandIndex(w.log_band)) return false;
    m.voltageWarning.enabled = w.warning;
    m.voltageWarning.dcVolts = w.warning_dc_volts;
    m.voltageWarning.acVolts = w.warning_ac_volts;
    m.voltageWarningColor = w.warning_color;
    m.hold.mode = dmm::HoldMode(f.hold.mode);
    m.hold.delayMs = f.hold.delay_ms;
    m.hold.stableMs = f.hold.stable_ms;
    m.hold.bandDigits = f.hold.band_digits;
    m.hold.rearmDigits = f.holding.rearm_digits;
    m.hold.minReadings = f.holding.min_readings;
    m.hold.zeroDigits = f.holding.zero_digits;
    m.temperature.junctionDeciC = f.temperature.junction_deci_c;
    m.temperature.fahrenheit = f.temperature.fahrenheit;
    m.temperature.source = dmm::JunctionSource(f.temperature.source);
    m.temperature.type = dmm::ThermocoupleType(f.temperature.thermocouple);
    m.currentLoop.lowTenths = f.current_loop.low_tenths;
    m.currentLoop.highTenths = f.current_loop.high_tenths;
    m.currentLoop.unit = dmm::LoopUnit(f.current_loop.unit);
    m.currentLoop.flags = f.current_loop.flags;
    if (f.more) {
        const auto &q = f.extra;
        s.triggerHoldoffUs = q.trigger_holdoff_us;
        s.probeKindBits = q.probe_kinds;
        s.beeperPitch = q.beeper_pitch;
        s.beeperDuty = q.beeper_duty;
        if (m.face == MeterPreferences::LegacyFaces - 1) m.face = uint8_t(m.face + q.meter_tube);
        m.clamp = dmm::CurrentClamp::Scale(q.clamp);
        m.dbmPreset = q.dbm_preset;
        m.dbmCustom = q.dbm_custom;
        m.temperature.sensor = dmm::TemperatureSensor(q.temperature_sensor);
        m.temperature.leadCentiOhms = q.lead_centi_ohm;
        m.temperature.offsetDeciC = q.offset_deci_c;
    }

    if (!v.valid()) return false;
    if (awg) {
        f.awg_file[ZT_AWG_FILE - 1] = 0;
        awg->set(f.awg_file[0] ? f.awg_file : nullptr);
    }
    output = v;
    return true;
}
} // namespace openosc::saved
