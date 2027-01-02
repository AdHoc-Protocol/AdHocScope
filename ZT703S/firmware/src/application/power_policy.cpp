#include "openosc/application/controller.hpp"
#include "openosc/i18n/text.hpp"
#include "openosc/platform/power.hpp"
#include "openosc/platform/input_service.hpp"
#include "openosc/scpi/adhoc_tunnel.hpp"
#include "openosc/ui/fonts.hpp"
#if OPENOSC_PLUGINS
#include "openosc/plugin/session.hpp"
#endif
#include "openosc/usb/instrument_usb.hpp"

namespace openosc {
// The one place the backlight follows the settings: the working brightness, or while idle the
// chosen idle level (never brighter than it). A confirmed power hold blanks it through shutdown.
void ApplicationController::applyBrightness() {
    if (!uiReady_) return;
    const unsigned level = dark_ ? 50 // The words of the dark screen are read at half light.
        : dimmed_ ? prefs_.idle.dimmedBrightness(prefs_.brightness) : prefs_.brightness;
    PowerControl::brightness(shutdownBacklightOff_ ? 0 : level);
}
// The DMM's settled reading (Session::live: no resistance settling packet) is usable while fresh,
// confirmed (no selection under way) and not held (the manual HOLD, the meter's own, a hold mode's
// capture); a thermocouple reads millivolts, never a range. A fresh OL or blank is usable too: the
// Ohm group's open probes read OL (GitHub #460), and dmm::ActivityDetector decides per function.
// Off or another instrument on show: nothing else is read, only the trigger serial is followed.
bool ApplicationController::measurementActivity() {
    MeasurementWake::Pass pass;
    pass.wake = prefs_.idle.wake;
    pass.mode = state_.mode;
    pass.triggers = data_.scopeTriggerEvents();
    const bool meterWakes = prefs_.idle.meterWakes() && state_.mode == MeasurementMode::Multimeter;
    const bool scopeWakes = prefs_.idle.scopeWakes() && state_.mode == MeasurementMode::Oscilloscope;
    if (meterWakes || scopeWakes)
        pass.instrument = shutdown_ == Shutdown::None && !autoBusy() && !bodeOwns() && !data_.zeroBusy();
    if (meterWakes && pass.instrument) {
        const auto &meter = data_.meter();
        const DataStatus status = meter.status(data_.nowUs(), 2000000);
        pass.reading = &meter.live();
        pass.usable = (status == DataStatus::Ok || status == DataStatus::Overload || status == DataStatus::NoReading) && !meter.awaitingFunction() &&
                      data_.dmmSelectionStatus() != DataStatus::Busy && !meter.held() && !meter.holding() && !meter.thermocouple();
    }
    return measurementWake_.poll(pass);
}
uint32_t ApplicationController::servicePower(uint32_t keys,uint32_t now,bool measured) {
    battery_.poll(now);
    if (uiReady_) { view_.batteryDisplay(prefs_.batteryDisplay, prefs_.batteryColor); view_.battery(battery_.state()); }
    // By the idle level the keys were pressed under, before their activity restores the working brightness.
    const uint32_t taken=prefs_.idle.wakeTakes(dimmed_,prefs_.brightness,keys);
    if (keys) idle_.activity(now);
    if (shutdown_!=Shutdown::None) return taken;
    if (measured) idle_.measured(now); // The backlight and the idle power-off restart; no key is taken.
    const auto low=lowBattery_.poll(battery_.state(),now);
    if (low.warning) screenTaken_ = true; // It has to be seen.
    if (low.warning && uiReady_) view_.notify(Tooltip::Critical, tr(TextId::MsgLowBatteryPowerOffIn20Seconds),now);
    if (low.powerOff) {
        confirmAction_=ShutdownAction::PowerOff; requestShutdown(now); return taken;
    }
    // Work in progress keeps the instrument on: a configured USB host, Remote, GEN output, Serial DMM,
    // recordings, AUTO, calibrations, screenshots and image files. External power (PC9,
    // BatteryState::external) does not keep it on. PC9 is not proven VBUS: on a ZT703S it stayed HIGH on
    // battery after the cable was pulled (GitHub #23), and it then held the idle timer forever (#104).
    const bool inhibited=recorderBusy() || remote_ || dark_ || (usb_ && usb_->connected()) || data_.generator().enabled() ||
#if OPENOSC_PLUGINS
        (pluginPicture() && plugin::Session::instance().armed()) ||
#endif
        autoBusy() || data_.zeroBusy() || shots_.busy() || imageReader_.busy() || images_.clearing() || data_.scopeRecording() || data_.meterLogger().active() || data_.meterSession().active() ||
        (captures_ && captures_->clearing()) || logsClearing() || data_.meterSerial().enabled();
    const auto state=idle_.poll(now,inhibited);
    if (state.dimmed!=dimmed_) {
        dimmed_=state.dimmed;
        applyBrightness();
    }
    if (state.warning && uiReady_) view_.notify(Tooltip::Critical, tr(TextId::MsgIdlePowerOffIn20Seconds),now);
    if (state.powerOff) { confirmAction_=ShutdownAction::PowerOff; requestShutdown(now); }
    return taken;
}
// While a client takes captures or readings, the instrument serves it alone: the screen says REMOTE CONTROL once and
// nothing is drawn or worked out for it, so the capture and the link get what the display took. A key brings the
// screen back until the client lets go, and that press does nothing else. A key the client presses itself
// (PressKey) acts and leaves the screen dark; a picture of the screen is drawn and then taken (link.c).
// Out of line: the loop it is called from is GD32H737's hot code, with 20 KiB for all of it.
__attribute__((noinline)) void ApplicationController::serviceWatched(uint32_t now) {
    const bool watched = scpi::AdHocTunnel::watched();
    if (!watched) screenTaken_ = false;
    if (dark_ && InputService::keys() && !InputService::injecting()) {
        screenTaken_ = true;
        InputService::wake(Keypad::All);
        autoKey_.cancel();
    }
    const bool dark = watched && !screenTaken_ && uiReady_ && shutdown_ == Shutdown::None && !recoveryPending_ && !shots_.busy();
    if (dark != dark_) {
        dark_ = dark;
        if (dark) {
            cover_ = lv_obj_create(lv_layer_top());
            lv_obj_remove_style_all(cover_);
            lv_obj_set_size(cover_, LV_PCT(100), LV_PCT(100));
            lv_obj_set_style_bg_color(cover_, lv_color_black(), LV_PART_MAIN);
            lv_obj_set_style_bg_opa(cover_, LV_OPA_COVER, LV_PART_MAIN);
            auto *word = lv_label_create(cover_);
            lv_label_set_text_static(word, "REMOTE CONTROL\nPress any button to show the screen");
            lv_obj_set_style_text_font(word, &openosc_ui_24, LV_PART_MAIN);
            lv_obj_set_style_text_align(word, LV_TEXT_ALIGN_CENTER, LV_PART_MAIN);
            lv_obj_set_style_text_color(word, lv_color_white(), LV_PART_MAIN);
            lv_obj_center(word);
            coverAt_ = now;
            coverShown_ = false;
        } else {
            if (coverShown_) lv_display_enable_invalidation(lv_display_get_default(), true);
            lv_obj_delete(cover_);
            cover_ = nullptr;
            coverShown_ = false;
            dataRefresh_ = true;
        }
        applyBrightness();
    }
    if (!dark_) return;
    // Once the cover is on the panel nothing is invalidated any more, so LVGL has nothing to draw.
    if (!coverShown_ && uint32_t(now - coverAt_) >= 200) {
        lv_display_enable_invalidation(lv_display_get_default(), false);
        coverShown_ = true;
    }
    if (state_.mode == MeasurementMode::Oscilloscope) { // displayData() does not run: the record is passed on here.
        readouts_.suspend(data_);
        if (prefs_.scope.decoder.enabled && data_.frameHosts().demanding(now)) feedDecoder();
        else data_.skipScopeDisplayFrame();
    }
}
} // namespace openosc
