//! The work of the protocol, host `Hantek2xx2` of `common/protocol/AdHocScope.cs`: does what the
//! commands of a console ask and sends what it subscribed to. `usb` carries the bytes.
//!
//! The task runs in the main executor, so a command may wait. Settings go to `fpga::task` as
//! `fpga::Remote` and are in force when the reply is sent. The keys work at the same time.
//!
//! Nothing is formatted and nothing is computed for the console: the samples go as the FPGA task has
//! them, their buffer moved into the pack and back, and the rows of the screen as the panel gives
//! them. Of a logic line the samples are turned into bits where they are, see `pack`.

// The packs of the generated code are filled field by field.
#![allow(clippy::field_reassign_with_default)]

use alloc::sync::Arc;
use alloc::vec::Vec;
use core::cell::RefCell;

use hantek_link::Command;
use hantek_link::frame;
use hantek_link::r#gen::__::*;
use hantek_link::r#gen::hantek2xx2::_allocator::{
    Hantek2xx2_Frame as FramePack, Hantek2xx2_ScreenRow as ScreenRowPack,
};
use hantek_link::r#gen::hantek2xx2_link::Connection;
use hantek_link::r#gen::hantek2xx2_link::actor0::start as tx;

use crate::awg::{self, Parameter, Wave as Shape};
use crate::dmm::{self, Function, Unit};
use crate::fft;
use crate::fpga::{self, GeneratorSet, Refused, Remote};
use crate::mcu::Mcu;
use crate::power::Reset;
use crate::record::RATES;
use crate::rt::futures::select;
use crate::rt::sync::Mutex;
use crate::rt::time::{Duration, Instant, Timer};
use crate::{battery, buzzer, cursors, heap, stack, storage, ui, usb, usb_driver};

/// How often what is subscribed is looked at. A capture does not wait for it, see `fpga::CAPTURED`;
/// `FRAME_PERIOD` is how long `until` waits for the line before it looks again.
const PERIOD: Duration = Duration::from_millis(50);
const FRAME_PERIOD: Duration = Duration::from_millis(5);
/// A queue that is full is tried again after this.
const RETRY: Duration = Duration::from_millis(1);
/// A console that takes nothing for this long is taken to be gone.
const PATIENCE: Duration = Duration::from_secs(2);
/// A value of `ZeroInterleave` that was not measured.
const NOT_MEASURED: i16 = i16::MIN;
/// The least `Statistics.exponent` of the description.
const EXPONENT_MIN: i32 = -15;
/// A logic line changes its level only this far past the threshold, in sample steps, so that noise
/// on a slow edge is not a row of edges.
const LOGIC_HYSTERESIS: i16 = 4;

/// An input as a logic line or not, `Vertical.logic`: of the console, gone with its link.
#[derive(Clone, Copy, Default)]
struct Line {
    logic: bool,
    /// In sample steps from the middle of the screen.
    threshold: i8,
}

/// A settings group as it is now.
#[derive(Clone, Copy, PartialEq)]
struct Settings {
    vertical: [Hantek2xx2_Vertical; 2],
    horizontal: Hantek2xx2_Horizontal,
    trigger: Hantek2xx2_Trigger,
    spectrum: Hantek2xx2_Spectrum,
    meter: Hantek2xx2_Meter,
    panel: Hantek2xx2_Panel,
}

struct Link {
    mcu: Mcu,
    reset: Reset,
    /// Of `usb::session`: another one is another console, which subscribed to nothing.
    session: u32,
    frames: bool,
    settings: bool,
    state: bool,
    meter: bool,
    health: bool,
    /// What the console has, of what it subscribed to.
    sent_settings: Settings,
    sent_generator: Hantek2xx2_Generator,
    /// Of `awg::Generator::custom`: the period of the custom wave the console has.
    sent_custom: u8,
    sent_state: Hantek2xx2_State,
    sent_health: Hantek2xx2_Health,
    sent_reading: u32,
    sent_capture: Option<u32>,
    lines: [Line; 2],
}

/// Turns the samples of a logic line into bits in their own place, 8 a byte, the first in bit 0:
/// the line is 1 once a sample is past the threshold by `LOGIC_HYSTERESIS`, 0 once one is that far
/// below. `samples` is the copy that is only sent, `fpga::WAVEFORM`.
fn pack(samples: &mut [u8], threshold: i8) {
    let at = 128 + i16::from(threshold);
    let (low, high) = (at - LOGIC_HYSTERESIS, at + LOGIC_HYSTERESIS);
    let mut level = samples
        .first()
        .is_some_and(|&sample| i16::from(sample) > at);
    let mut byte = 0;
    for i in 0..samples.len() {
        let sample = i16::from(samples[i]);
        level = if level { sample >= low } else { sample > high };
        byte |= u8::from(level) << (i % 8);
        if i % 8 == 7 || i + 1 == samples.len() {
            samples[i / 8] = byte;
            byte = 0;
        }
    }
}

/// Has `fpga::task` do something, and waits for it.
async fn remote(remote: Remote) -> Result<(), Refused> {
    fpga::ANSWER.reset();
    fpga::COMMANDS.send(fpga::Command::Remote(remote)).await;
    fpga::ANSWER.wait().await
}

/// Has `dmm::task` do something, and waits for it: a function takes up to 2 s to be set.
async fn meter(command: dmm::Command) {
    dmm::ANSWER.reset();
    dmm::COMMANDS
        .send(dmm::Request {
            command,
            remote: true,
        })
        .await;
    dmm::ANSWER.wait().await;
}

/// Queues a pack, waiting while the queue is full. Gives up with the console.
async fn send(pack: &dyn Fn(&Connection) -> bool) {
    let session = usb::session();
    let began = Instant::now();
    while usb::running() && !usb::send(pack) && usb::session() == session {
        if began.elapsed() >= PATIENCE {
            usb::end();
            return;
        }
        Timer::after(RETRY).await;
    }
}

/// Waits for the line: until `ready` gives something. `None` if the console is gone, which one that
/// takes nothing for `PATIENCE` is: its session ends.
async fn until<T>(session: u32, mut ready: impl FnMut() -> Option<T>) -> Option<T> {
    let began = Instant::now();
    loop {
        usb::PROGRESS.reset();
        if let Some(value) = ready() {
            return Some(value);
        }
        if usb::session() != session {
            return None;
        }
        if began.elapsed() >= PATIENCE {
            usb::end();
            return None;
        }
        select(usb::PROGRESS.wait(), Timer::after(FRAME_PERIOD)).await;
    }
}

/// Queues a pack that takes a buffer, and waits until it was written and the buffer is back. The
/// queue is waited empty first, so that the pack is not refused and the buffer lost with it.
/// `None` if the console is gone; the buffer then went with the connection.
async fn send_held(
    back: &frame::Returned,
    pack: impl FnOnce(&Connection) -> bool,
) -> Option<Vec<u8>> {
    let session = usb::session();
    until(session, || usb::drained().then_some(())).await?;
    let _ = back.take();
    if !usb::send(pack) {
        return None;
    }
    let buffer = until(session, || back.take()).await?;
    (usb::session() == session).then_some(buffer)
}

/// The buffer of the rows of a screenshot, kept from row to row.
static ROW: Mutex<RefCell<Vec<u8>>> = Mutex::new(RefCell::new(Vec::new()));

/// Sends one row of the screen for `ReadScreen`; `ui` reads the panel. `false` if the console is
/// gone.
pub async fn screen_row(row: u8, pixels: &[u8]) -> bool {
    let mut buffer = ROW.lock(|cell| core::mem::take(&mut *cell.borrow_mut()));
    buffer.clear();
    buffer.extend_from_slice(pixels);
    let back = send_held(&frame::PIXELS, |c| {
        let mut pack = ScreenRowPack::default();
        pack._row = row;
        pack._pixels = Some(buffer);
        tx::send_hantek2xx2_screen_row(pack, c)
    })
    .await;
    match back {
        Some(buffer) => {
            ROW.lock(|cell| *cell.borrow_mut() = buffer);
            true
        }
        None => false,
    }
}

async fn problem(code: Hantek2xx2_Problem_Code) {
    send(&|c| tx::send_hantek2xx2_problem(Hantek2xx2_Problem { code }, c)).await;
}

async fn done(action: Hantek2xx2_Done_Action) {
    send(&|c| tx::send_hantek2xx2_done(Hantek2xx2_Done { action }, c)).await;
}

/// Tells why something was not done.
async fn refused(result: Result<(), Refused>) -> bool {
    let Err(refused) = result else {
        return true;
    };
    problem(match refused {
        Refused::Conflict => Hantek2xx2_Problem_Code::Conflict,
        Refused::NoData => Hantek2xx2_Problem_Code::NoData,
        Refused::Failed => Hantek2xx2_Problem_Code::ZeroFailed,
        Refused::NoSignal => Hantek2xx2_Problem_Code::NoSignal,
        Refused::Missing => Hantek2xx2_Problem_Code::NoGenerator,
        Refused::Range => Hantek2xx2_Problem_Code::OutOfRange,
    })
    .await;
    false
}

/// Does the changes of a settings group one after another; each that was refused is told of. One
/// place that waits for `fpga::task`, whatever the number of fields: the code of a wait is large.
async fn apply(changes: &[Option<Remote>]) {
    for &change in changes.iter().flatten() {
        refused(remote(change).await).await;
    }
}

fn vertical(settings: &fpga::Settings, channel: usize, line: Line) -> Hantek2xx2_Vertical {
    let input = &settings.channels[channel];
    let mut v = Hantek2xx2_Vertical::default();
    v.set_channel(Hantek2xx2_ChannelId(channel as u8));
    v.set_on(input.on);
    v.set_coupling(Hantek2xx2_Coupling(input.coupling as u8));
    v.set_volts_div(VoltsDiv(input.scale));
    v.set_position(input.position);
    v.set_probe(Hantek2xx2_Probe(input.probe));
    v.set_bandwidth_limit(input.limit);
    v.set_logic(line.logic);
    v.set_threshold(line.threshold);
    v
}

fn horizontal(settings: &fpga::Settings) -> Hantek2xx2_Horizontal {
    let mut h = Hantek2xx2_Horizontal::default();
    h.set_time_div(Hantek2xx2_TimeDiv(settings.timebase));
    h.set_position(settings.position);
    h.set_view(Hantek2xx2_View(settings.view as u8));
    h.set_rate_limit(Hantek2xx2_RateLimit(settings.rate_limit.index()));
    h.set_interleave(settings.interleave);
    h
}

fn trigger(settings: &fpga::Settings, running: bool) -> Hantek2xx2_Trigger {
    let mut t = Hantek2xx2_Trigger::default();
    t.set_source(Hantek2xx2_ChannelId(settings.trigger.source));
    t.set_slope(Hantek2xx2_Slope(settings.trigger.slope as u8));
    t.set_sweep(Hantek2xx2_Sweep(settings.trigger.sweep as u8));
    t.set_level(settings.trigger.level);
    t.set_running(running);
    t
}

fn spectrum(settings: &fpga::Settings) -> Hantek2xx2_Spectrum {
    let average = fft::AVERAGES
        .iter()
        .position(|&n| n == settings.fft_average)
        .unwrap_or(0);
    let mut s = Hantek2xx2_Spectrum::default();
    s.set_log_frequency(settings.log_frequency);
    s.set_window(Hantek2xx2_Window(settings.fft_window as u8));
    s.set_average(Hantek2xx2_Average(average as u8));
    s.set_reference_cdb(settings.fft_reference);
    s.set_db_per_division(settings.fft_scale);
    s
}

fn generator() -> Hantek2xx2_Generator {
    let status = fpga::generator();
    let s = &status.settings;
    let mut g = Hantek2xx2_Generator::default();
    g.set_on_screen(status.on);
    g.set_output(s.output);
    g.set_wave(Hantek2xx2_Wave(s.wave as u8));
    g.frequency_hz = s.frequency;
    g.amplitude_mv = s.amplitude;
    g.offset_mv = s.offset;
    g.set_duty_percent(s.duty);
    g.set_symmetry_percent(s.symmetry);
    g.set_rise_percent(s.trapezoid[0]);
    g.set_high_percent(s.trapezoid[1]);
    g.set_fall_percent(s.trapezoid[2]);
    g.set_forced(status.forced);
    g.set_present(status.present);
    g
}

fn custom_revision() -> u8 {
    fpga::generator().settings.custom
}

fn wave_table() -> Arc<Hantek2xx2_WaveTable> {
    let mut table = Hantek2xx2_WaveTable::default();
    table.samples = Some(awg::custom());
    Arc::new(table)
}

fn meter_group() -> Hantek2xx2_Meter {
    let status = dmm::status();
    let mut m = Hantek2xx2_Meter::default();
    m.set_on(status.on);
    m.set_measure(Hantek2xx2_MeterFunction(status.function.index()));
    m.set_hold(status.hold);
    m.set_relative(status.relative);
    m
}

fn panel() -> Hantek2xx2_Panel {
    let cursors = ui::cursors();
    let mut p = Hantek2xx2_Panel::default();
    p.set_backlight(ui::backlight() / 10);
    p.set_sound(buzzer::sound());
    p.set_persistence(Hantek2xx2_Persistence(ui::persistence()));
    p.set_cursor_mode(Hantek2xx2_CursorMode(cursors.mode.index()));
    p.set_cursor_xa(cursors.x[0]);
    p.set_cursor_xb(cursors.x[1]);
    p.set_cursor_ya(cursors.y[0] as i8);
    p.set_cursor_yb(cursors.y[1] as i8);
    p.set_keys_channel(Hantek2xx2_ChannelId(ui::keys_channel() as u8));
    p.set_remote(ui::remote());
    p
}

fn settings(lines: &[Line; 2]) -> Settings {
    let status = fpga::status();
    Settings {
        vertical: [
            vertical(&status.settings, 0, lines[0]),
            vertical(&status.settings, 1, lines[1]),
        ],
        horizontal: horizontal(&status.settings),
        trigger: trigger(&status.settings, status.running),
        spectrum: spectrum(&status.settings),
        meter: meter_group(),
        panel: panel(),
    }
}

fn state() -> Hantek2xx2_State {
    let screen = if dmm::status().on {
        Hantek2xx2_Screen::Meter
    } else if fpga::generator().on {
        Hantek2xx2_Screen::Generator
    } else {
        Hantek2xx2_Screen::Scope
    };
    let mut state = Hantek2xx2_State::default();
    state.set_acquisition(Hantek2xx2_Acquisition(fpga::status().state as u8));
    state.set_screen(screen);
    state
}

fn health() -> Hantek2xx2_Health {
    let (mv, external, charging) = battery::HEALTH.lock(|h| h.get());
    let mut health = Hantek2xx2_Health::default();
    health.set_battery_mv(mv as u16);
    health.set_external_power(external);
    health.set_charging(charging);
    health
}

/// The statistics in one power of ten: the finest in which the least and the most fit.
fn statistics(statistics: &dmm::Statistics) -> Hantek2xx2_MeterReading_Statistics {
    let (mean, finest) = statistics.mean();
    let fits = |value, exponent| dmm::scaled(value, exponent).unsigned_abs() <= i32::MAX as u64;
    // The description carries no power of ten under -15 (`Statistics.exponent`).
    let mut exponent = finest.max(EXPONENT_MIN);
    while exponent < finest + 24
        && !(fits(statistics.min, exponent) && fits(statistics.max, exponent))
    {
        exponent += 1;
    }
    let mut s = Hantek2xx2_MeterReading_Statistics::default();
    s.count = statistics.count;
    s.min = dmm::scaled(statistics.min, exponent) as i32;
    s.max = dmm::scaled(statistics.max, exponent) as i32;
    s.mean = if exponent == finest {
        mean
    } else {
        let by = 10i64.pow((exponent - finest).min(18) as u32);
        (mean + by / 2 * mean.signum()) / by
    };
    s.set_exponent(exponent as i8);
    s
}

fn reading() -> Hantek2xx2_MeterReading {
    let status = dmm::status();
    let mut r = Hantek2xx2_MeterReading::default();
    r.sequence = status.sequence;
    r.time_ms = (status.time / 1000) as u32;
    r.set_measure(Hantek2xx2_MeterFunction(status.function.index()));
    r.set_hold(status.hold);
    r.set_relative(status.relative);
    r.statistics = status.statistics.as_ref().map(statistics);
    let kind = match (&status.frame, &status.reading) {
        (None, _) => Hantek2xx2_MeterReading_Status::NoData,
        (Some(_), None) => Hantek2xx2_MeterReading_Status::NoNumber,
        (Some(_), Some(value)) => {
            let digits = value.digits.unwrap_or(0) as i16;
            r.digits = if value.negative { -digits } else { digits };
            r.set_decimals(value.decimals);
            r.set_prefix(value.prefix);
            r.set_unit(Hantek2xx2_MeterUnit(match value.unit {
                Unit::None => 0,
                Unit::Volt => 1,
                Unit::Ampere => 2,
                Unit::Ohm => 3,
                Unit::Farad => 4,
                Unit::Hertz => 5,
                Unit::Percent => 6,
            }));
            r.set_ac(value.ac);
            r.set_dc(value.dc);
            r.set_auto_range(value.auto);
            r.set_low_battery(value.low_battery);
            if value.digits.is_some() {
                Hantek2xx2_MeterReading_Status::Ok
            } else {
                Hantek2xx2_MeterReading_Status::Overload
            }
        }
    };
    r.set_status(kind);
    r
}

impl Link {
    fn info(&self) -> Hantek2xx2_Info {
        let generator = fpga::generator();
        let mut info = Hantek2xx2_Info::default();
        let version = crate::VERSION.as_bytes();
        info.version = Some(version[..version.len().min(20)].to_vec());
        info.serial = fpga::status()
            .serial
            .map(|serial| serial.as_str().as_bytes().to_vec());
        info.fpga_version = fpga::VERSION.lock(|v| v.get()).map(Vec::from);
        info.mcu_id = self.mcu.j_id;
        info.set_reset(match self.reset {
            Reset::PowerOn => Hantek2xx2_Info_Reset::PowerOn,
            Reset::Pin => Hantek2xx2_Info_Reset::Pin,
            Reset::Software => Hantek2xx2_Info_Reset::Software,
            Reset::Watchdog => Hantek2xx2_Info_Reset::Watchdog,
            Reset::LowPower => Hantek2xx2_Info_Reset::LowPower,
            Reset::Unknown => Hantek2xx2_Info_Reset::Unknown,
        });
        info.set_generator(generator.present && !generator.forced);
        info
    }

    /// What the console has from now on, so that only changes after are sent.
    fn remember(&mut self) {
        self.sent_settings = settings(&self.lines);
        self.sent_generator = generator();
        self.sent_custom = custom_revision();
        self.sent_state = state();
        self.sent_health = health();
        self.sent_reading = dmm::status().sequence;
    }

    fn subscription(&self) -> Hantek2xx2_Subscription {
        let mut s = Hantek2xx2_Subscription::default();
        s.set_frames(self.frames);
        s.set_settings(self.settings);
        s.set_state(self.state);
        s.set_meter(self.meter);
        s.set_health(self.health);
        s
    }

    async fn get_state(&mut self) {
        let info = Arc::new(self.info());
        send(&|c| tx::send_hantek2xx2_info(info.clone(), c)).await;
        let health = health();
        send(&|c| tx::send_hantek2xx2_health(health, c)).await;
        let state = state();
        send(&|c| tx::send_hantek2xx2_state(state, c)).await;
        let now = settings(&self.lines);
        for vertical in now.vertical {
            send(&|c| tx::send_hantek2xx2_vertical(vertical, c)).await;
        }
        send(&|c| tx::send_hantek2xx2_horizontal(now.horizontal, c)).await;
        send(&|c| tx::send_hantek2xx2_trigger(now.trigger, c)).await;
        send(&|c| tx::send_hantek2xx2_spectrum(now.spectrum, c)).await;
        let generator = generator();
        send(&|c| tx::send_hantek2xx2_generator(generator.clone(), c)).await;
        let table = wave_table();
        send(&|c| tx::send_hantek2xx2_wave_table(table.clone(), c)).await;
        send(&|c| tx::send_hantek2xx2_meter(now.meter, c)).await;
        send(&|c| tx::send_hantek2xx2_panel(now.panel, c)).await;
        let subscription = self.subscription();
        send(&|c| tx::send_hantek2xx2_subscription(subscription, c)).await;
        let reading = reading();
        send(&|c| tx::send_hantek2xx2_meter_reading(reading.clone(), c)).await;
        self.remember();
    }

    async fn set_vertical(&mut self, v: Hantek2xx2_Vertical) {
        let channel = usize::from(v.channel().0.min(1));
        apply(&[
            v.on_hasValue().then(|| Remote::Display {
                channel,
                on: v.on(),
            }),
            v.coupling_hasValue().then(|| Remote::Coupling {
                channel,
                coupling: match v.coupling() {
                    Hantek2xx2_Coupling::DC => fpga::Coupling::Dc,
                    Hantek2xx2_Coupling::AC => fpga::Coupling::Ac,
                    _ => fpga::Coupling::Gnd,
                },
            }),
            v.probe_hasValue().then(|| Remote::Probe {
                channel,
                probe: v.probe().0.min(3),
            }),
            v.volts_div_hasValue().then(|| Remote::Scale {
                channel,
                scale: v.volts_div().0.min(9),
            }),
            v.position_hasValue().then(|| Remote::Vertical {
                channel,
                position: v.position(),
            }),
            v.bandwidth_limit_hasValue().then(|| Remote::Limit {
                channel,
                on: v.bandwidth_limit(),
            }),
        ])
        .await;
        let line = &mut self.lines[channel];
        if v.threshold_hasValue() {
            line.threshold = v.threshold();
        }
        if v.logic_hasValue() {
            line.logic = v.logic();
        }
        if v.logic_hasValue() || v.threshold_hasValue() {
            self.sent_capture = None; // a capture that is held is sent anew, as it is wanted now
        }
        let now = vertical(&fpga::status().settings, channel, self.lines[channel]);
        self.sent_settings.vertical[channel] = now;
        send(&|c| tx::send_hantek2xx2_vertical(now, c)).await;
    }

    async fn set_horizontal(&mut self, h: Hantek2xx2_Horizontal) {
        // The view is up to three switches: the new one on, or all of them off.
        let mut views = [None; 3];
        if h.view_hasValue() {
            match h.view() {
                Hantek2xx2_View::Roll => views[0] = Some(Remote::Roll(true)),
                Hantek2xx2_View::XY => views[0] = Some(Remote::Xy(true)),
                Hantek2xx2_View::FFT => views[0] = Some(Remote::Fft(true)),
                _ => {
                    views = [
                        Some(Remote::Roll(false)),
                        Some(Remote::Xy(false)),
                        Some(Remote::Fft(false)),
                    ];
                }
            }
        }
        let rate_limit = h
            .rate_limit_hasValue()
            .then(|| fpga::RateLimit::from_index(h.rate_limit().0));
        if rate_limit == Some(None) {
            problem(Hantek2xx2_Problem_Code::OutOfRange).await;
        }
        let [view0, view1, view2] = views;
        apply(&[
            view0,
            view1,
            view2,
            h.time_div_hasValue()
                .then(|| Remote::Timebase(h.time_div().0)),
            h.position_hasValue()
                .then(|| Remote::Position(h.position())),
            rate_limit.flatten().map(Remote::RateLimit),
            h.interleave_hasValue()
                .then(|| Remote::Interleave(h.interleave())),
        ])
        .await;
        let now = horizontal(&fpga::status().settings);
        self.sent_settings.horizontal = now;
        send(&|c| tx::send_hantek2xx2_horizontal(now, c)).await;
    }

    async fn set_trigger(&mut self, t: Hantek2xx2_Trigger) {
        apply(&[
            t.source_hasValue()
                .then(|| Remote::Source(usize::from(t.source().0.min(1)))),
            t.slope_hasValue().then(|| {
                Remote::Slope(match t.slope() {
                    Hantek2xx2_Slope::Rising => fpga::Slope::Rising,
                    Hantek2xx2_Slope::Falling => fpga::Slope::Falling,
                    _ => fpga::Slope::Either,
                })
            }),
            t.sweep_hasValue().then(|| {
                Remote::Sweep(match t.sweep() {
                    Hantek2xx2_Sweep::Auto => fpga::Sweep::Auto,
                    Hantek2xx2_Sweep::Normal => fpga::Sweep::Normal,
                    _ => fpga::Sweep::Single,
                })
            }),
            t.level_hasValue().then(|| Remote::Level(t.level())),
            t.running_hasValue().then(|| Remote::Run(t.running())),
        ])
        .await;
        let status = fpga::status();
        let now = trigger(&status.settings, status.running);
        self.sent_settings.trigger = now;
        send(&|c| tx::send_hantek2xx2_trigger(now, c)).await;
    }

    async fn set_spectrum(&mut self, s: Hantek2xx2_Spectrum) {
        let average = s
            .average_hasValue()
            .then(|| fft::AVERAGES.get(usize::from(s.average().0)).copied());
        let scale = s.db_per_division_hasValue().then(|| {
            let db = s.db_per_division();
            fft::SCALES.contains(&db).then_some(db)
        });
        if average == Some(None) || scale == Some(None) {
            problem(Hantek2xx2_Problem_Code::OutOfRange).await;
        }
        apply(&[
            s.log_frequency_hasValue()
                .then(|| Remote::LogFrequency(s.log_frequency())),
            s.window_hasValue().then(|| {
                Remote::FftWindow(match s.window() {
                    Hantek2xx2_Window::Rectangular => fft::Window::Rectangular,
                    Hantek2xx2_Window::Hann => fft::Window::Hann,
                    _ => fft::Window::FlatTop,
                })
            }),
            average.flatten().map(Remote::FftAverage),
            s.reference_cdb_hasValue()
                .then(|| Remote::FftReference(s.reference_cdb())),
            scale.flatten().map(Remote::FftScale),
        ])
        .await;
        let now = spectrum(&fpga::status().settings);
        self.sent_settings.spectrum = now;
        send(&|c| tx::send_hantek2xx2_spectrum(now, c)).await;
    }

    async fn set_generator(&mut self, g: Hantek2xx2_Generator) {
        let set = async |set: GeneratorSet| {
            refused(remote(Remote::Generator(set)).await).await;
        };
        if g.forced_hasValue() {
            set(GeneratorSet::Force(g.forced())).await;
        }
        if g.on_screen_hasValue() {
            set(GeneratorSet::Mode(g.on_screen())).await;
        }
        if g.wave_hasValue() {
            let wave = Shape::ALL[usize::from(g.wave().0.min(4))];
            set(GeneratorSet::Wave(Some(wave))).await;
        }
        let values = [
            (
                Parameter::Frequency,
                g.frequency_hz_hasValue().then_some(g.frequency_hz as i32),
            ),
            (
                Parameter::Amplitude,
                g.amplitude_mv_hasValue().then(|| i32::from(g.amplitude_mv)),
            ),
            (
                Parameter::Offset,
                g.offset_mv_hasValue().then(|| i32::from(g.offset_mv)),
            ),
            (
                Parameter::Duty,
                g.duty_percent_hasValue()
                    .then(|| i32::from(g.duty_percent())),
            ),
            (
                Parameter::Symmetry,
                g.symmetry_percent_hasValue()
                    .then(|| i32::from(g.symmetry_percent())),
            ),
            (
                Parameter::Rise,
                g.rise_percent_hasValue()
                    .then(|| i32::from(g.rise_percent())),
            ),
            (
                Parameter::High,
                g.high_percent_hasValue()
                    .then(|| i32::from(g.high_percent())),
            ),
            (
                Parameter::Fall,
                g.fall_percent_hasValue()
                    .then(|| i32::from(g.fall_percent())),
            ),
        ];
        for (parameter, value) in values {
            if let Some(value) = value {
                set(GeneratorSet::Value(parameter, value)).await;
            }
        }
        if g.output_hasValue() {
            set(GeneratorSet::Output(Some(g.output()))).await;
        }
        let now = generator();
        self.sent_generator = now.clone();
        send(&|c| tx::send_hantek2xx2_generator(now.clone(), c)).await;
    }

    async fn set_meter(&mut self, m: Hantek2xx2_Meter) {
        if m.measure_hasValue() {
            match Function::ALL.get(usize::from(m.measure().0)) {
                Some(&function) => meter(dmm::Command::Function(function)).await,
                None => problem(Hantek2xx2_Problem_Code::OutOfRange).await,
            }
        }
        if m.on_hasValue() {
            meter(dmm::Command::On(m.on())).await;
        }
        if m.hold_hasValue() {
            meter(dmm::Command::Hold(m.hold())).await;
        }
        if m.relative_hasValue() {
            meter(dmm::Command::Relative(m.relative())).await;
        }
        let now = meter_group();
        self.sent_settings.meter = now;
        send(&|c| tx::send_hantek2xx2_meter(now, c)).await;
    }

    /// A period of the custom wave; without one the pack asks for the one that is.
    async fn set_wave_table(&mut self, t: &Hantek2xx2_WaveTable) {
        if let Some(period) = &t.samples {
            awg::set_custom(period);
            refused(remote(Remote::Generator(GeneratorSet::Custom)).await).await;
        }
        self.sent_custom = custom_revision();
        let table = wave_table();
        send(&|c| tx::send_hantek2xx2_wave_table(table.clone(), c)).await;
    }

    async fn set_panel(&mut self, p: Hantek2xx2_Panel) {
        if p.backlight_hasValue() {
            ui::request_backlight(p.backlight()).await;
        }
        if p.sound_hasValue() {
            buzzer::set_sound(p.sound());
        }
        if p.persistence_hasValue() {
            ui::request_persistence(p.persistence().0).await;
        }
        let mut cursors = ui::cursors();
        let before = (cursors.mode.index(), cursors.x, cursors.y);
        if p.cursor_mode_hasValue() {
            cursors.mode = cursors::Mode::ALL[usize::from(p.cursor_mode().0.min(3))];
        }
        if p.cursor_xa_hasValue() {
            cursors.x[0] = p.cursor_xa();
        }
        if p.cursor_xb_hasValue() {
            cursors.x[1] = p.cursor_xb();
        }
        if p.cursor_ya_hasValue() {
            cursors.y[0] = i16::from(p.cursor_ya());
        }
        if p.cursor_yb_hasValue() {
            cursors.y[1] = i16::from(p.cursor_yb());
        }
        if before != (cursors.mode.index(), cursors.x, cursors.y) {
            ui::request_cursors(cursors).await;
        }
        if p.remote_hasValue() {
            ui::set_remote(p.remote()).await;
        }
        let now = panel();
        self.sent_settings.panel = now;
        send(&|c| tx::send_hantek2xx2_panel(now, c)).await;
    }

    async fn zero_interleave(&self) {
        let status = fpga::status();
        let mut tenths = [NOT_MEASURED; 4 * RATES];
        for (channel, (found, input)) in status
            .interleave
            .iter()
            .zip(&status.settings.channels)
            .enumerate()
        {
            let Some(found) = found else {
                continue;
            };
            for (rate, trim) in found.iter().enumerate() {
                let at = (channel * RATES + rate) * 2;
                tenths[at..at + 2].copy_from_slice(&trim.pair(usize::from(input.scale)));
            }
        }
        let pack = Hantek2xx2_ZeroInterleave {
            tenths: Some(tenths),
        };
        send(&|c| tx::send_hantek2xx2_zero_interleave(pack.clone(), c)).await;
    }

    async fn diagnostics(&self) {
        let counters = fpga::COUNTERS.lock(|c| c.get());
        let (sequence, used) = storage::pages();
        let (free, low) = heap::state();
        let mut d = Hantek2xx2_Diagnostics::default();
        d.stack_unused = stack::unused() as u32;
        d.heap_free = free;
        d.heap_low = low;
        d.transfers = counters.transfers;
        d.unanswered = counters.unanswered;
        d.failed = counters.failed;
        d.captures = counters.captures;
        d.dropped = counters.dropped;
        d.skipped = counters.skipped;
        d.unheard = counters.unheard;
        d.usb_resets = usb_driver::resets();
        d.page_sequence = Some(sequence);
        d.page_used = Some(used);
        let d = Arc::new(d);
        send(&|c| tx::send_hantek2xx2_diagnostics(d.clone(), c)).await;
    }

    /// The settings of the first start: what `*RST` of the old remote control did.
    async fn reset_settings(&mut self) {
        meter(dmm::Command::On(false)).await;
        meter(dmm::Command::Function(Function::DcV)).await;
        refused(remote(Remote::Generator(GeneratorSet::Mode(false))).await).await;
        self.lines = [Line::default(); 2];
        // As the row `Reset settings` of the list: the scope, the generator and the screen.
        fpga::COMMANDS.send(fpga::Command::Reset).await;
        // Answered after it was done.
        refused(remote(Remote::Lease(false)).await).await;
    }

    async fn execute(&mut self, command: Command) {
        match command {
            Command::GetState => self.get_state().await,
            Command::AutoSet => {
                if refused(remote(Remote::AutoSet).await).await {
                    done(Hantek2xx2_Done_Action::AutoSet).await;
                }
            }
            Command::ForceTrigger => {
                if refused(remote(Remote::Force).await).await {
                    done(Hantek2xx2_Done_Action::ForceTrigger).await;
                }
            }
            Command::ZeroCalibrate => {
                if refused(remote(Remote::ZeroCalibration).await).await {
                    done(Hantek2xx2_Done_Action::ZeroCalibrate).await;
                }
            }
            Command::ZeroClear => {
                if refused(remote(Remote::ZeroClear).await).await {
                    done(Hantek2xx2_Done_Action::ZeroClear).await;
                }
            }
            Command::ReadZeroInterleave => self.zero_interleave().await,
            Command::ResetSettings => {
                self.reset_settings().await;
                done(Hantek2xx2_Done_Action::ResetSettings).await;
            }
            Command::PressKey { key, hold_ms } => {
                let key = key.0;
                ui::EVENTS.send(ui::Event::Key { key, down: true }).await;
                Timer::after_millis(u64::from(hold_ms.min(10_000))).await;
                ui::EVENTS.send(ui::Event::Key { key, down: false }).await;
                done(Hantek2xx2_Done_Action::PressKey).await;
            }
            Command::ResetStatistics => {
                meter(dmm::Command::ResetStatistics).await;
                done(Hantek2xx2_Done_Action::ResetStatistics).await;
            }
            Command::ReadScreen => {
                ui::SCREEN_SENT.reset();
                ui::EVENTS.send(ui::Event::Screen).await;
                ui::SCREEN_SENT.wait().await;
                // The heap gets the row back.
                ROW.lock(|cell| *cell.borrow_mut() = Vec::new());
            }
            Command::GetDiagnostics => self.diagnostics().await,
            Command::Vertical(v) => self.set_vertical(v).await,
            Command::Horizontal(h) => self.set_horizontal(h).await,
            Command::Trigger(t) => self.set_trigger(t).await,
            Command::Spectrum(s) => self.set_spectrum(s).await,
            Command::Generator(g) => self.set_generator(g).await,
            Command::WaveTable(t) => self.set_wave_table(&t).await,
            Command::Meter(m) => self.set_meter(m).await,
            Command::Panel(p) => self.set_panel(p).await,
            Command::Subscription(s) => {
                self.remember();
                if s.frames_hasValue() {
                    self.frames = s.frames();
                    self.sent_capture = None;
                }
                if s.settings_hasValue() {
                    self.settings = s.settings();
                }
                if s.state_hasValue() {
                    self.state = s.state();
                }
                if s.meter_hasValue() {
                    self.meter = s.meter();
                }
                if s.health_hasValue() {
                    self.health = s.health();
                }
                // The screen is off while the console watches, see `ui::remote`.
                ui::follow_client(self.frames || self.settings || self.state || self.meter).await;
                let subscription = self.subscription();
                send(&|c| tx::send_hantek2xx2_subscription(subscription, c)).await;
            }
        }
    }

    /// Sends the capture that is held, a channel at a time, each from the memory `fpga` put it in.
    async fn capture(&mut self) {
        let status = fpga::status();
        if !status.held || self.sent_capture == Some(status.sequence) {
            return;
        }
        if remote(Remote::Lease(true)).await.is_err() {
            return;
        }
        let mut sequence = None;
        let mut leased = true;
        for channel in 0..2 {
            if !fpga::status().settings.channels[channel].on {
                continue;
            }
            if remote(Remote::Waveform {
                channel,
                raw: false,
            })
            .await
            .is_err()
            {
                continue;
            }
            let mut waveform = fpga::WAVEFORM.lock().await;
            // A key changed a setting, or the lease ended and another capture was read.
            if sequence.is_some_and(|n| n != waveform.sequence) {
                break;
            }
            // The first pack of a capture tells how many were read since the last one sent.
            let lost = match (sequence, self.sent_capture) {
                (None, Some(sent)) => waveform.sequence.wrapping_sub(sent).saturating_sub(1),
                _ => 0,
            };
            sequence = Some(waveform.sequence);
            let line = self.lines[channel];
            let points = waveform.points;
            if line.logic {
                pack(&mut waveform.samples[..points], line.threshold);
            }
            let input = &waveform.settings.channels[channel];
            let channels = waveform.settings.channels;
            let mut head = FramePack::default();
            head._channel = Hantek2xx2_ChannelId(channel as u8);
            head._channels = u8::from(channels[0].on) | u8::from(channels[1].on) << 1;
            head._time_div = Hantek2xx2_TimeDiv(waveform.settings.timebase);
            head._volts_div = VoltsDiv(input.scale);
            head._probe = Hantek2xx2_Probe(input.probe);
            head._coupling = Hantek2xx2_Coupling(input.coupling as u8);
            head._position = input.position;
            head._sample_period_ps = waveform.settings.sample_period() as u64;
            head._trigger_index = waveform
                .trigger
                .clamp(i32::from(i16::MIN), i32::from(i16::MAX)) as i16;
            // 0 of these two: the field is not sent.
            head._lost = lost.min(u32::from(u16::MAX)) as u16;
            head._logic_samples = if line.logic { points as u16 } else { 0 };
            let bytes = if line.logic {
                points.div_ceil(8)
            } else {
                points
            };
            let number = waveform.sequence;
            // After the copy of the last channel the FPGA may give its next capture while this one
            // goes out: what is sent is in `WAVEFORM`, not in the memory of the samples.
            if channel == 1 || !fpga::status().settings.channels[1].on {
                let _ = remote(Remote::Lease(false)).await;
                leased = false;
            }
            // The buffer goes into the pack and comes back; `fpga` sizes it anew if it did not.
            let mut samples = core::mem::take(&mut waveform.samples);
            samples.truncate(bytes);
            let back = send_held(&frame::SAMPLES, |c| {
                head._samples = Some(samples);
                tx::send_hantek2xx2_frame(head, number, c)
            })
            .await;
            let Some(samples) = back else {
                break;
            };
            waveform.samples = samples;
        }
        if leased {
            let _ = remote(Remote::Lease(false)).await;
        }
        self.sent_capture = sequence.or(Some(status.sequence));
    }

    /// Sends what changed of what the console subscribed to.
    async fn publish(&mut self) {
        if self.settings {
            let now = settings(&self.lines);
            for (channel, vertical) in now.vertical.into_iter().enumerate() {
                if vertical != self.sent_settings.vertical[channel] {
                    send(&|c| tx::send_hantek2xx2_vertical(vertical, c)).await;
                }
            }
            if now.horizontal != self.sent_settings.horizontal {
                send(&|c| tx::send_hantek2xx2_horizontal(now.horizontal, c)).await;
            }
            if now.trigger != self.sent_settings.trigger {
                send(&|c| tx::send_hantek2xx2_trigger(now.trigger, c)).await;
            }
            if now.spectrum != self.sent_settings.spectrum {
                send(&|c| tx::send_hantek2xx2_spectrum(now.spectrum, c)).await;
            }
            if now.meter != self.sent_settings.meter {
                send(&|c| tx::send_hantek2xx2_meter(now.meter, c)).await;
            }
            if now.panel != self.sent_settings.panel {
                send(&|c| tx::send_hantek2xx2_panel(now.panel, c)).await;
            }
            self.sent_settings = now;
            let generator = generator();
            if generator != self.sent_generator {
                send(&|c| tx::send_hantek2xx2_generator(generator.clone(), c)).await;
                self.sent_generator = generator;
            }
            if custom_revision() != self.sent_custom {
                self.sent_custom = custom_revision();
                let table = wave_table();
                send(&|c| tx::send_hantek2xx2_wave_table(table.clone(), c)).await;
            }
        }
        if self.state {
            let now = state();
            if now != self.sent_state {
                send(&|c| tx::send_hantek2xx2_state(now, c)).await;
                self.sent_state = now;
            }
        }
        if self.health {
            let now = health();
            if now != self.sent_health {
                send(&|c| tx::send_hantek2xx2_health(now, c)).await;
                self.sent_health = now;
            }
        }
        if self.meter && dmm::status().sequence != self.sent_reading {
            let now = reading();
            self.sent_reading = now.sequence;
            send(&|c| tx::send_hantek2xx2_meter_reading(now.clone(), c)).await;
        }
        if self.frames {
            self.capture().await;
        }
    }
}

pub async fn task(mcu: Mcu, reset: Reset) {
    let mut link = Link {
        mcu,
        reset,
        session: 0,
        frames: false,
        settings: false,
        state: false,
        meter: false,
        health: false,
        sent_settings: settings(&[Line::default(); 2]),
        sent_generator: generator(),
        sent_custom: custom_revision(),
        sent_state: state(),
        sent_health: health(),
        sent_reading: 0,
        sent_capture: None,
        lines: [Line::default(); 2],
    };
    loop {
        let session = usb::session();
        if session != link.session {
            link.session = session;
            link.frames = false;
            link.settings = false;
            link.state = false;
            link.meter = false;
            link.health = false;
            link.lines = [Line::default(); 2];
            ui::follow_client(false).await;
        }
        while let Some(command) = usb::take() {
            link.execute(command).await;
        }
        link.publish().await;
        if link.frames {
            // A new capture is sent at once: the line, not the poll, sets the pace.
            select(
                usb::COMMAND.wait(),
                select(fpga::CAPTURED.wait(), Timer::after(PERIOD)),
            )
            .await;
        } else if link.settings || link.state || link.meter || link.health {
            select(usb::COMMAND.wait(), Timer::after(PERIOD)).await;
        } else {
            usb::COMMAND.wait().await;
        }
    }
}
