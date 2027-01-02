#include "fake_backend.hpp"
#include "openosc/acquisition/interleave.hpp"
#include "openosc/acquisition/ranges.hpp"
#include "openosc/data/raw_capture.hpp"
#include "openosc/update/crc32.hpp"
#include "openosc/screenshot/bmp.hpp"
#include "openosc/settings/run_mode.hpp"
#include <cmath>
#include <cstdio>
#include <cstring>

using namespace openosc;

namespace {
constexpr double Pi = 3.14159265358979323846;
constexpr double CodesPerDivision = 25;

double volts_per_code(const ScopeRequest &r, unsigned channel) {
    return scope::VoltageRanges::millivolts(r.frontend.range[channel]) / 1000.0 / CodesPerDivision;
}
} // namespace

FakeBackend::FakeBackend() {
    request_.frontend.range[0] = 6; // 1 V/div
    request_.frontend.range[1] = 6;
    request_.frontend.position[0] = 110;
    request_.frontend.position[1] = 50;
    meter_.range = dmm::RangeMode::Auto;
    // One file from the start, longer than one part of a download.
    File file{"CAP00001.CSV", {}, (2026u - 1980) << 25 | 5u << 21 | 1u << 16 | 12u << 11};
    for (unsigned i = 0; i < 3000; ++i) file.data.push_back(uint8_t('0' + i % 10));
    files_.push_back(file);
}

void FakeBackend::tick(uint32_t now) {
    now_ = now;
    if (zeroAt_) { // Two seconds.
        const uint32_t past = now - zeroAt_;
        if (past < 2000) zero_.percent = uint8_t(past / 20);
        else {
            zeroAt_ = 0;
            zero_ = {zeroKind_, 2, 0}; // Complete
        }
    }
    if (saveAt_ && now - saveAt_ >= 300) {
        saveAt_ = 0;
        save();
    }
    if (now >= nextCapture_ && !leased_ && !held_) {
        nextCapture_ = now + 50;
        capture();
        if (single_) { held_ = true; single_ = false; }
    }
    if (now >= nextReading_) {
        nextReading_ = now + 250;
        meter_.sequence = ++readings_;
        const double volts = 3.3 + 0.001 * (readings_ % 5);
        meter_.primary = {volts, Quantity::Voltage, DataStatus::Ok};
        meter_.decimals = 3;
        std::snprintf(meter_.mainText, sizeof meter_.mainText, "%.3f", volts);
        std::snprintf(meter_.unit, sizeof meter_.unit, "V");
        meter_.packetHold = hold_;
        meter_.peerRelative = relative_;
        meter_.range = auto_ ? dmm::RangeMode::Auto : dmm::RangeMode::Manual;
    }
}

void FakeBackend::capture() {
    const unsigned channels = request_.channels();
    if (!channels) return;
    const uint32_t samples = request_.depth();
    words_.resize(samples);
    const double window = double(request_.timebaseNs) * 10e-9; // ten divisions
    // The board's ceilings: the fastest profile's, twice as much with CH1 alone through both converters.
    double ceiling = MaximumSampleRate;
    if (interleave().active)
        for (const auto &mode : RunModes) ceiling = std::fmax(ceiling, scope::SelectableInterleave::rate(mode.timerHz()));
    const double rate = samples / window > ceiling ? ceiling : samples / window;
    const uint32_t trigger = uint32_t(uint64_t(samples) * request_.trigger.position / 1000);
    const double zero[2] = {(80 - request_.frontend.position[0]) * 1.25, (80 - request_.frontend.position[1]) * 1.25};
    for (uint32_t i = 0; i < samples; ++i) {
        const double t = (double(i) - trigger) / rate; // the rising edge of both signals at the trigger
        uint16_t word = 0;
        for (unsigned c = 0; c < 2; ++c) {
            const double v = c ? (std::fmod(t * 1000 + 1000000, 1.0) < 0.5 ? 3.3 : 0) : 2.0 * std::sin(2 * Pi * 1000 * t);
            double code = std::round(v / volts_per_code(request_, c) + zero[c]);
            code = code < -128 ? -128 : code > 127 ? 127 : code;
            word |= uint16_t(uint8_t(int8_t(code))) << (8 * c);
        }
        words_[i] = word;
    }

    scope::FrameMetadata m;
    m.sequence = ++sequence_;
    m.timestampUs = uint64_t(sequence_) * 50000;
    m.timebaseNs = request_.timebaseNs;
    m.samplesPerSecond = {uint32_t(rate < 1 ? 1 : rate), 1};
    m.samples = m.ring = samples;
    m.triggerIndex = trigger;
    m.layout = scope::Layout::Linear;
    m.triggered = true;
    m.forced = force_;
    force_ = false;
    for (unsigned c = 0; c < 2; ++c) {
        auto &channel = m.channels[c];
        channel.enabled = request_.frontend.enabled[c];
        channel.millivoltsPerDivision = scope::VoltageRanges::millivolts(request_.frontend.range[c]);
        channel.probeNumerator = request_.probeNumerator[c];
        channel.probeDenominator = request_.probeDenominator[c];
        channel.voltsPerCode = volts_per_code(request_, c);
        channel.zeroCode = zero[c];
        channel.coupling = request_.frontend.coupling[c];
        channel.analogPosition = int16_t(request_.frontend.position[c]);
        channel.calibrated = true;
    }
    metadata_ = m;
    const uint16_t *banks[4] = {words_.data(), words_.data(), words_.data(), words_.data()};
    view_ = scope::FrameView(metadata_, banks, words_.size());
    if (!view_.valid()) std::fprintf(stderr, "sim: invalid frame\n");
}

bool FakeBackend::configureScope(const ScopeRequest &request) {
    if (!request.trigger.valid() || !request.channels()) return false;
    request_ = request;
    held_ = false;
    nextCapture_ = 0;
    return true;
}

scpi::Backend::InterleaveStatus FakeBackend::interleave() const {
    const bool has = board::Current::Features.interleaveControl();
    const bool ch1 = request_.frontend.enabled[0] && !request_.frontend.enabled[1];
    return {has, interleave_, has && interleave_ && ch1, 0, has, false};
}

bool FakeBackend::run(bool single) {
    held_ = false;
    single_ = single;
    if (single) request_.trigger.mode = scope::TriggerMode::Single;
    nextCapture_ = 0;
    return true;
}

const scope::FrameView *FakeBackend::frame(bool) {
    if (!view_.valid()) return nullptr;
    leased_ = true; // No new capture overwrites the words meanwhile.
    return &view_;
}

bool FakeBackend::battery(power::BatteryState &out) const {
    out = {};
    out.millivolts = 3900;
    out.percent = 70;
    out.measured = true;
    return true;
}

bool FakeBackend::pressKey(uint32_t key, uint32_t) {
    lastKey = key;
    std::printf("sim: key mask 0x%X\n", unsigned(key));
    return true;
}

generator::Snapshot FakeBackend::generator() const {
    generator::Snapshot s;
    s.requested = generator_;
    s.enabled = output_;
    s.status = DataStatus::Ok;
    if (output_) s.applied.actualHz = {generator_.frequencyHz.numerator, generator_.frequencyHz.denominator};
    s.arbitraryPoints = uint16_t(arbitrary.size());
    return s;
}

bool FakeBackend::configureGenerator(const generator::Settings &s) {
    if (!s.valid()) return false;
    generator_ = s;
    return true;
}

int16_t FakeBackend::arbitraryBegin(const void *, uint32_t bytes) {
    incoming_.clear();
    incoming_.reserve(bytes);
    return 0;
}
void FakeBackend::arbitraryByte(const void *, uint8_t byte) { incoming_.push_back(byte); }
int16_t FakeBackend::arbitraryCommit(const void *) {
    arbitrary.clear();
    for (size_t i = 0; i + 1 < incoming_.size(); i += 2) arbitrary.push_back(uint16_t(incoming_[i] | incoming_[i + 1] << 8));
    std::printf("sim: arbitrary waveform of %zu points\n", arbitrary.size());
    return 0;
}

bool FakeBackend::counter(unsigned channel, scope::CounterReading &reading) const {
    reading = {};
    reading.hertz = 1000;
    reading.edges = channel ? 100 : 101;
    reading.gateUs = 100000;
    reading.valid = true;
    return true;
}

size_t FakeBackend::screenRead(uint32_t ticket, uint32_t offset, uint8_t *out, size_t size) {
    if (ticket != screenTicket_ || offset >= BmpImage::FileBytes) return 0;
    const size_t n = size < BmpImage::FileBytes - offset ? size : BmpImage::FileBytes - offset;
    for (size_t i = 0; i < n; ++i) {
        const uint32_t at = offset + uint32_t(i);
        out[i] = at == 0 ? 'B' : at == 1 ? 'M' : uint8_t(at * 7);
    }
    return n;
}

scpi::InstrumentFeatures FakeBackend::instrumentFeatures() const {
    scpi::InstrumentFeatures f;
    f.model = "ZT703S-SIM";
    f.board = board::Current::Features;
    return f;
}

int FakeBackend::screenSettings(uint32_t percent, const IdleSettings &idle) {
    if (percent < 10 || percent > 100 || !idle.valid()) return -222;
    brightness_ = percent;
    idle_ = idle;
    std::printf("sim: brightness %u %%, backlight off after %u s\n", unsigned(percent), unsigned(idle.backlightSeconds));
    return 0;
}

int FakeBackend::calibrate(Calibration kind, unsigned, unsigned, double) {
    if (zeroAt_ || (kind != Calibration::SoftwareZero && kind != Calibration::HardwareZero)) return -221;
    zeroKind_ = kind == Calibration::SoftwareZero ? 1 : 2;
    zeroAt_ = now_ ? now_ : 1;
    zero_.result = 1; // Running
    zero_.percent = 0;
    return 0;
}

void FakeBackend::calibrationAbort() {
    if (!zeroAt_) return;
    zeroAt_ = 0;
    zero_.result = 3; // Cancelled
    zero_.percent = 0;
}

int16_t FakeBackend::menuAction(scpi::Menu menu, const char *name, bool &capture) {
    capture = false;
    if (menu != scpi::Menu::Analyze || std::strcmp(name, "SAVERAW")) return -113;
    if (saveAt_ || !view_.valid()) return -221;
    saveAt_ = now_ ? now_ : 1;
    return 0;
}

void FakeBackend::save() {
    RawCaptureStream raw;
    saved_ = raw.begin(view_);
    if (!saved_) return;
    std::vector<uint8_t> data(raw.size());
    raw.read(0, data.data(), data.size());
    // A gzip member whose deflate part is stored blocks.
    File file{{}, {0x1F, 0x8B, 8, 0, 0, 0, 0, 0, 0, 0xFF},
              (2026u - 1980) << 25 | 5u << 21 | 1u << 16 | 12u << 11 | ++saves_ << 5};
    for (size_t at = 0; at < data.size();) {
        const size_t left = data.size() - at;
        const uint16_t size = uint16_t(left < 0xFFFF ? left : 0xFFFF);
        file.data.insert(file.data.end(), {uint8_t(size == left), uint8_t(size), uint8_t(size >> 8), uint8_t(~size), uint8_t(~size >> 8)});
        file.data.insert(file.data.end(), data.begin() + std::ptrdiff_t(at), data.begin() + std::ptrdiff_t(at + size));
        at += size;
    }
    const uint32_t crc = Crc32::compute(data.data(), data.size());
    for (unsigned i = 0; i < 4; ++i) file.data.push_back(uint8_t(crc >> 8 * i));
    for (unsigned i = 0; i < 4; ++i) file.data.push_back(uint8_t(uint32_t(data.size()) >> 8 * i));
    for (unsigned number = 1;; ++number) { // the lowest free number, as FatFile
        std::snprintf(file.name, sizeof file.name, "CAP%05u.RAW.GZ", number);
        bool taken = false;
        for (const File &other : files_) taken |= !std::strcmp(other.name, file.name);
        if (!taken) break;
    }
    files_.push_back(file);
    std::printf("sim: saved %s\n", file.name);
}

int FakeBackend::captureList(CaptureVisit visit, void *context, uint32_t &freeBytes) {
    size_t used = 0;
    for (const File &file : files_) used += file.data.size();
    freeBytes = uint32_t(8 * 1024 * 1024 - used);
    for (const File &file : files_) visit(context, file.name, uint32_t(file.data.size()), file.written);
    return 0;
}

int FakeBackend::captureOpen(const char *name, uint32_t &bytes) {
    for (size_t i = 0; i < files_.size(); ++i)
        if (!std::strcmp(files_[i].name, name)) {
            open_ = int(i);
            bytes = uint32_t(files_[i].data.size());
            return 0;
        }
    bytes = 0;
    return -256;
}

size_t FakeBackend::fileRead(uint32_t at, uint8_t *out, size_t size) {
    if (open_ < 0 || at >= files_[size_t(open_)].data.size()) return 0;
    const auto &data = files_[size_t(open_)].data;
    const size_t n = size < data.size() - at ? size : data.size() - at;
    std::memcpy(out, data.data() + at, n);
    return n;
}

int FakeBackend::captureDelete(const char *name) {
    for (size_t i = 0; i < files_.size(); ++i)
        if (!std::strcmp(files_[i].name, name)) {
            if (open_ >= 0) return -221; // Being read.
            files_.erase(files_.begin() + std::ptrdiff_t(i));
            return 0;
        }
    return -256;
}
