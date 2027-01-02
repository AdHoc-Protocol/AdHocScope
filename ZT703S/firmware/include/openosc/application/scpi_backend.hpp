#pragma once
#include "ff.h"
#include "openosc/scpi/backend.hpp"
#include "openosc/acquisition/mailbox.hpp"
#include "openosc/decode/record_key.hpp"
#include "openosc/generator/arbitrary.hpp"

namespace openosc {
class ApplicationController;
class InstrumentBackend final : public scpi::Backend {
public:
    explicit InstrumentBackend(ApplicationController &application);
    bool multimeter() const override;
    bool parallel() const override;
    bool parallel(bool enabled) override;
    const ScopeRequest &scopeRequest() const override;
    const scope::FrameMetadata *configuration() const override;
    bool configureScope(const ScopeRequest &) override;
    bool setTrigger(const ScopeRequest &) override;
    bool run(bool single) override;
    bool autoScale() override;
    bool forceTrigger() override;
    uint32_t frameSequence() const override;
    void stop() override;
    bool held() const override;
    bool waiting() const override;
    bool triggered() const override;
    const scope::FrameView *frame(bool refresh) override;
    void releaseFrame() override;
    bool leased() const override { return lease_.valid(); }
    void endSession() override;
    const dmm::Result &meter() const override;
    dmm::Function meterFunction() const override;
    DataStatus meterStatus() const override;
    bool selectFunction(dmm::Function) override;
    dmm::TemperatureSettings meterTemperature() const override;
    bool meterTemperature(dmm::TemperatureSettings settings) override;
    bool setAuto(bool) override;
    bool setRange(unsigned) override;
    bool holdMeter(bool) override;
    bool relativeMeter(bool) override;
    dmm::StatisticsView meterStatistics() const override;
    void resetMeterStatistics() override;
    MeasurementMode screen() const override;
    bool screen(MeasurementMode) override;
    bool pressKey(uint32_t key, uint32_t ms) override;
    bool busy() const override;
    uint32_t operationTimeoutMs() const override;
    DataStatus operationStatus() const override;
    generator::Snapshot generator() const override;
    bool configureGenerator(const generator::Settings &) override;
    bool output(bool) override;
    int16_t arbitraryBegin(const void *owner, uint32_t bytes) override;
    void arbitraryByte(const void *owner, uint8_t byte) override;
    int16_t arbitraryCommit(const void *owner) override;
    void arbitraryAbort(const void *owner) override;
    size_t arbitraryRead(uint32_t revision, uint32_t offset, uint8_t *out, size_t size) override;
    bool generatorStartup() const override;
    bool generatorStartup(bool restore) override;
    InterleaveStatus interleave() const override;
    bool interleave(bool on) override;
    bool remote() const override;
    bool remote(bool) override;
    bool performance(PerformanceSnapshot &) const override;
    uint32_t screenCapture() override;
    void screenEnd(uint32_t ticket) override;
    size_t screenRead(uint32_t ticket, uint32_t offset, uint8_t *out, size_t size) override;
    int calibrate(Calibration kind, unsigned channel, unsigned range, double referenceVolts) override;
    void calibrationAbort() override;
    bool counter(unsigned channel,scope::CounterReading &reading) const override;
    bool idleSettings(IdleSettings &) const override;
#if OPENOSC_PLUGINS
#endif
    int fileOpen(const char *path, uint32_t &bytes) override;
    size_t fileRead(uint32_t at, uint8_t *out, size_t size) override;
    void fileClose() override;
    int fileDelete(const char *path) override;
    uint32_t brightness() const override;
    int screenSettings(uint32_t percent, const IdleSettings &) override;
    bool zeroState(ZeroState &) const override;
    int captureList(CaptureVisit visit, void *context, uint32_t &freeBytes) override;
    int captureOpen(const char *name, uint32_t &bytes) override;
    int captureDelete(const char *name) override;
    int captureSaved() const override;
    scope::CaptureProgress captureProgress() const override;
    // Menus (GitHub #333, remote/menu_backend.cpp): ApplicationController::remoteMenu and remoteAction.
    int16_t menuAction(scpi::Menu menu, const char *name, bool &capture) override;
    const char *serial() const override { return serial_; }
    const char *version() const override;
    bool battery(power::BatteryState &out) const override;
    scpi::InstrumentFeatures instrumentFeatures() const override;
private:
    bool configure(const ScopeRequest &request, bool level); // configureScope and setTrigger: LevelIntent.
    bool leaveForRecovery(const char *install); // SYST:REC (nullptr) and SYST:REC:INST (the image's name).
    // SOUR:ARB:DATA's block, decoded into the generator's stage as it comes (remote/arbitrary.cpp).
    struct ArbitraryStage {
        const void *owner = nullptr; // The session whose block is staged (none: no stage of this backend's).
        generator::ArbitraryBlock block;
    } arbitrary_;
    ApplicationController &application_;
    scope::FrameLease lease_;
    decoding::RecordKey leaseKey_; // The lease's full key, frozen when it was taken (WAV:KEY?).
    bool decodedRecords() const;   // Complete in RUN: only decoded records are served.
    bool record(scope::FrameLease &out);
    unsigned host_; // Its slot in DataAccess::frameHosts().
    void demand() const; // This session reads records: the accepted one on show is kept for it.
    uint64_t previousFrameTime_ = 0;
    uint32_t previousFrameSequence_ = 0;
    bool freshFrame_ = false;
    mutable dmm::Result reading_;
    char serial_[25]{};
    FIL file_{};
    bool fileOpen_ = false, fileShot_ = false, fileCapture_ = false; // The open file counts as a screenshot or a waveform reader.
};
} // namespace openosc
