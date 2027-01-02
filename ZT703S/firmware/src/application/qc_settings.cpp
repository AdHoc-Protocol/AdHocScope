// Keep each DMM function's limits separate. Only parameters survive a restart.
#include "openosc/application/controller.hpp"
#include "openosc/measurement/meter_function.hpp"
#include "openosc/measurement/dmm/qc_statistics.hpp"
#include "openosc/settings/scratch.hpp"
#include "../adhoc/files.h"
#include "openosc/storage/directories.hpp"
#include "openosc/storage/stored_files.hpp"
#include "openosc/storage/layout.hpp"
#include <new>

namespace openosc {
namespace {
constexpr const char *SettingsPath = "/openosc/SETTINGS/qc.adh";
static_assert(MeterFunctionCount == unsigned(dmm::Function::Unknown) && MeterFunctionCount <= ZT_CHECKS, "A check of the file for each function");
static_assert(dmm::QcSettings::StatisticsWindows <= 16, "window: 4 bits");

// A check of the file without a tolerance (never a valid one) is absent.
dmm::QcSettings decode(const zt_qc_t &file, unsigned i) {
    const auto &check = file.checks[i];
    const auto function = dmm::Function(i);
    dmm::QcSettings s;
    if (!dmm::QcSettings::supported(function) || !check.tolerance_permille) return s;
    s.function = function;
    s.beep = check.beep;
    s.directional = check.directional;
    s.mode = check.limits ? dmm::QcMode::Limits : dmm::QcMode::Tolerance;
    s.tolerancePermille = check.tolerance_permille;
    s.cpkOnScreen = check.cpk_on_screen;
    s.statisticsWindow = check.window;
    s.nominalSet = check.nominal_set;
    s.lowSet = check.low_set;
    s.highSet = check.high_set;
    s.nominal = file.values[i * 3];
    s.low = file.values[i * 3 + 1];
    s.high = file.values[i * 3 + 2];
    return s.valid() ? s : dmm::QcSettings{};
}
} // namespace

bool ApplicationController::ensureQcProfiles() {
    if (qcProfiles_) return true;
    void *memory = lv_malloc(sizeof(QcProfiles));
    if (!memory) return false;
    qcProfiles_ = new (memory) QcProfiles;
    return true;
}
void ApplicationController::selectQcProfile(dmm::Function f) {
    if (!dmm::QcSettings::supported(f)) { qc_ = {}; return; }
    if (!qcLoaded_ && fs_.mounted()) qcLoaded_ = loadQc();
    qc_ = qcProfiles_ ? qcProfiles_->byFunction[unsigned(f)] : dmm::QcSettings{};
    qc_.function = f;
}
bool ApplicationController::loadQc() {
    if (!ScratchWorkspace::idle()) return false;
    ScratchWorkspace::Text text;
    if (!text) return false;
    size_t bytes = 0;
    const auto result = StoredFiles::read(SettingsPath, text.data(), text.capacity(), bytes);
    if (result == StoredFiles::ReadResult::StorageError) return false;
    zt_qc_t file;
    if (result != StoredFiles::ReadResult::Complete || !zt_load_qc(reinterpret_cast<const uint8_t *>(text.data()), bytes, &file)) return true;
    if (!ensureQcProfiles()) return false;
    for (unsigned i = 0; i < MeterFunctionCount; ++i)
        if (qcProfiles_->byFunction[i].function == dmm::Function::Unknown) // Else edited before mounting.
            qcProfiles_->byFunction[i] = decode(file, i);
    return true;
}
bool ApplicationController::storeQc() {
    if (!fs_.mounted() || fs_.readOnly() || !ScratchWorkspace::idle() ||
        storage::ensureDirectory(storage::Layout::Settings) != FR_OK) return false;
    ScratchWorkspace::Text text;
    if (!text) return false;
    zt_qc_t file{};
    for (const auto &s : qcProfiles_->byFunction) {
        if (!dmm::QcSettings::supported(s.function)) continue;
        const unsigned i = unsigned(s.function);
        file.checks[i] = {s.beep, s.directional, s.mode == dmm::QcMode::Limits, s.cpkOnScreen, s.statisticsWindow,
                          s.tolerancePermille, s.nominalSet, s.lowSet, s.highSet};
        file.values[i * 3] = s.nominal;
        file.values[i * 3 + 1] = s.low;
        file.values[i * 3 + 2] = s.high;
    }
    const size_t bytes = zt_save_qc(&file, reinterpret_cast<uint8_t *>(text.data()), text.capacity());
    return bytes && StoredFiles::write(SettingsPath, text.data(), bytes);
}
} // namespace openosc
