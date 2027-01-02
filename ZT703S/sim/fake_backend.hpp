#pragma once
// The instrument of the virtual ZT703S: scpi::Backend without hardware. CH1 is a 1 kHz sine of 2 V, CH2 a 1 kHz
// square of 3.3 V; the meter reads about 3.3 V DC. The captures are real FrameViews over a word per point.
#include "openosc/scpi/backend.hpp"
#include <cstdint>
#include <vector>

class FakeBackend final : public openosc::scpi::Backend {
public:
    FakeBackend();
    void tick(uint32_t now); // A new capture and meter reading when they are due.

    bool multimeter() const override { return screen_ == openosc::MeasurementMode::Multimeter; }
    bool parallel() const override { return parallel_; }
    bool parallel(bool on) override { parallel_ = on; return true; }
    const openosc::ScopeRequest &scopeRequest() const override { return request_; }
    const openosc::scope::FrameMetadata *configuration() const override { return &metadata_; }
    bool configureScope(const openosc::ScopeRequest &request) override;
    bool run(bool single) override;
    bool autoScale() override { return true; }
    bool forceTrigger() override { force_ = true; return true; }
    InterleaveStatus interleave() const override;
    bool interleave(bool on) override { interleave_ = on; nextCapture_ = 0; return true; }
    uint32_t frameSequence() const override { return metadata_.sequence; }
    void stop() override { held_ = true; }
    bool held() const override { return held_; }
    bool waiting() const override { return false; }
    bool triggered() const override { return !held_; }
    const openosc::scope::FrameView *frame(bool refresh) override;
    void releaseFrame() override { leased_ = false; }
    bool leased() const override { return leased_; }
    bool battery(openosc::power::BatteryState &out) const override;
    const openosc::dmm::Result &meter() const override { return meter_; }
    openosc::DataStatus meterStatus() const override { return openosc::DataStatus::Ok; }
    bool selectFunction(openosc::dmm::Function f) override { function_ = f; return true; }
    openosc::dmm::Function meterFunction() const override { return function_; }
    openosc::dmm::TemperatureSettings meterTemperature() const override { return temperature_; }
    bool meterTemperature(openosc::dmm::TemperatureSettings t) override { temperature_ = t; return true; }
    bool setAuto(bool on) override { auto_ = on; return true; }
    bool setRange(unsigned) override { auto_ = false; return true; }
    bool holdMeter(bool on) override { hold_ = on; return true; }
    bool relativeMeter(bool on) override { relative_ = on; return true; }
    openosc::dmm::StatisticsView meterStatistics() const override { return {}; }
    void resetMeterStatistics() override { ++statisticsResets_; }
    openosc::MeasurementMode screen() const override { return screen_; }
    bool screen(openosc::MeasurementMode mode) override { screen_ = mode; return true; }
    bool pressKey(uint32_t key, uint32_t ms) override;
    bool busy() const override { return false; }
    openosc::DataStatus operationStatus() const override { return openosc::DataStatus::Ok; }
    openosc::generator::Snapshot generator() const override;
    bool configureGenerator(const openosc::generator::Settings &s) override;
    bool output(bool on) override { output_ = on; return true; }
    int16_t arbitraryBegin(const void *owner, uint32_t bytes) override;
    void arbitraryByte(const void *owner, uint8_t byte) override;
    int16_t arbitraryCommit(const void *owner) override;
    bool generatorStartup() const override { return startup_; }
    bool generatorStartup(bool on) override { startup_ = on; return true; }
    bool remote() const override { return false; }
    bool remote(bool) override { return true; }
    bool counter(unsigned channel, openosc::scope::CounterReading &reading) const override;
    uint32_t screenCapture() override { return ++screenTicket_; }
    size_t screenRead(uint32_t ticket, uint32_t offset, uint8_t *out, size_t size) override;
    uint32_t brightness() const override { return brightness_; }
    bool idleSettings(openosc::IdleSettings &out) const override { out = idle_; return true; }
    int screenSettings(uint32_t percent, const openosc::IdleSettings &idle) override;
    bool zeroState(ZeroState &out) const override { out = zero_; return true; }
    int calibrate(Calibration kind, unsigned, unsigned, double) override;
    void calibrationAbort() override;
    int16_t menuAction(openosc::scpi::Menu menu, const char *name, bool &capture) override;
    int captureList(CaptureVisit visit, void *context, uint32_t &freeBytes) override;
    int captureOpen(const char *name, uint32_t &bytes) override;
    size_t fileRead(uint32_t at, uint8_t *out, size_t size) override;
    void fileClose() override { open_ = -1; }
    int captureDelete(const char *name) override;
    int captureSaved() const override { return saveAt_ ? 1 : saved_ ? 0 : -1; }
    openosc::scpi::InstrumentFeatures instrumentFeatures() const override;
    const char *serial() const override { return "SIM000000000000000000001"; }
    const char *version() const override { return "0.24.8-sim"; }

    // What the test asks the instrument about.
    uint32_t lastKey = 0;
    unsigned statisticsResets_ = 0;
    std::vector<uint16_t> arbitrary;

private:
    void capture();
    void save(); // The record on show into the captures, as a RAW.GZ file.
    struct File { char name[24]; std::vector<uint8_t> data; uint32_t written; };
    std::vector<File> files_;
    int open_ = -1; // the file fileRead() reads
    uint32_t brightness_ = 65, now_ = 0, saveAt_ = 0, zeroAt_ = 0, saves_ = 0;
    bool saved_ = true;
    uint8_t zeroKind_ = 0; // the zeroing that runs: 1 software, 2 hardware
    openosc::IdleSettings idle_{};
    ZeroState zero_{};
    openosc::ScopeRequest request_;
    openosc::scope::FrameMetadata metadata_;
    openosc::scope::FrameView view_;
    std::vector<uint16_t> words_;
    bool leased_ = false, held_ = false, single_ = false, force_ = false, parallel_ = false, interleave_ = false;
    openosc::MeasurementMode screen_ = openosc::MeasurementMode::Oscilloscope;
    openosc::dmm::Result meter_{};
    openosc::dmm::Function function_ = openosc::dmm::Function::VoltageDc;
    openosc::dmm::TemperatureSettings temperature_{};
    bool auto_ = true, hold_ = false, relative_ = false;
    openosc::generator::Settings generator_{};
    bool output_ = false, startup_ = false;
    std::vector<uint8_t> incoming_;
    uint32_t screenTicket_ = 0, nextCapture_ = 0, nextReading_ = 0, sequence_ = 0, readings_ = 0;
};
