//! The power key and turning off. See `docs/power.md`.
//!
//! The processor is never without power: "off" is its standby mode, which
//! lets go of PE1 and with it of the supply of everything else. The power
//! key on PA0, the wake-up pin, starts it again from reset.

use core::future::Future;
use core::panic::PanicInfo;
use core::pin::Pin;
use core::sync::atomic::{AtomicBool, Ordering};

use crate::hw::gpio::{self, Input, Pull};
use crate::hw::{self, Priority, pac};
use crate::rt::sync::Signal;
use crate::rt::time::{Duration, Instant, Ticker, Timer};
use crate::rt::{self, Interrupt};

use crate::buzzer;
use crate::storage;

/// A press of the power key, as in the stock firmware: down for this
/// long.
const PRESS: Duration = Duration::from_millis(100);
/// Held for this long the key turns the device off even if the main
/// executor does not answer. As in the stock firmware too.
const HOLD: Duration = Duration::from_millis(3000);
/// Polls in a row that have to find the key up after power-on before
/// it counts.
const RELEASED: u32 = 3;
/// Between the key going up and power off: for the key to stop
/// bouncing and for the beep to end.
const SETTLE: Duration = Duration::from_millis(60);
const POLL: Duration = Duration::from_millis(20);

/// Turns the device off. Does not return: the next thing the processor
/// runs is the bootloader.
pub fn off() -> ! {
    hw::interrupts_off();

    // With this bit set standby keeps the core running and ends in a
    // reset. `main` leaves it clear; this is for a panic before that.
    pac::DBGMCU.cr().modify(|w| w.set_dbg_standby(false));

    // The stock firmware does this for two of the four kinds of processor;
    // it does no harm on the others. See `docs/clones.md`.
    pac::RCC.ahbenr().modify(|w| w.set_fsmcen(false));
    pac::RCC.apb1enr().modify(|w| w.set_pwren(true));
    // 20 ms, as the stock firmware waits. At least: the loop takes more
    // than a cycle a turn.
    hw::delay(72_000_000 / 50);

    pac::PWR.cr().modify(|w| w.set_cwuf(true));
    pac::PWR.csr().modify(|w| w.set_ewup(true));
    pac::PWR.cr().modify(|w| {
        w.set_cwuf(true);
        // Standby, not stop.
        w.set_pdds(true);
    });
    // A pending interrupt makes `wfi` return at once, masked or not, and
    // the processor never gets to standby: `deep_sleep` clears them all.
    hw::deep_sleep()
}

/// Why the processor started, as far as the bootloader left the flags of
/// `RCC_CSR`.
#[derive(Clone, Copy)]
pub enum Reset {
    PowerOn,
    Pin,
    Software,
    Watchdog,
    LowPower,
    Unknown,
}

/// Reads why the processor started and clears the flags.
pub fn take_reset_cause() -> Reset {
    let rcc = pac::RCC.csr().read();
    pac::RCC.apb1enr().modify(|w| w.set_pwren(true));

    let reset = if rcc.porrstf() {
        Reset::PowerOn
    } else if rcc.sftrstf() {
        Reset::Software
    } else if rcc.iwdgrstf() || rcc.wwdgrstf() {
        Reset::Watchdog
    } else if rcc.lpwrrstf() {
        Reset::LowPower
    } else if rcc.pinrstf() {
        Reset::Pin
    } else {
        Reset::Unknown
    };

    pac::RCC.csr().modify(|w| w.set_rmvf(true));
    // The stock firmware turns the wake-up pin off at start too: PA0 is
    // read as an ordinary input while the device is on.
    pac::PWR.csr().modify(|w| w.set_ewup(false));
    pac::PWR.cr().modify(|w| {
        w.set_cwuf(true);
        w.set_csbf(true);
    });
    reset
}

/// Set when the power key was pressed: the device is to turn off in
/// good order.
static OFF_ASKED: Signal<()> = Signal::new();

/// Whether the power key is down, as `key_task` saw it last.
static KEY_DOWN: AtomicBool = AtomicBool::new(false);

/// Runs `key_task` from an interrupt, so that it goes on while a task of
/// the main executor hangs. USART3 is not connected to anything on the
/// board; only its interrupt is used.
static KEY_EXECUTOR: Interrupt = Interrupt::new(rt::POWER);

#[unsafe(no_mangle)]
extern "C" fn USART3_IRQ() {
    KEY_EXECUTOR.on_interrupt();
}

/// Starts the watch of the power key, `key_task`.
///
/// # Safety
/// `task` must stay where it is for as long as the program runs.
pub unsafe fn start(task: Pin<&mut dyn Future<Output = ()>>) {
    // SAFETY: the caller keeps the task where it is.
    unsafe { KEY_EXECUTOR.start(task, Priority::P6) };
}

/// Watches the power key, as the tick interrupt of the stock firmware
/// does: a press asks the main executor to turn the device off, and a
/// hold of 3 s turns it off from here, whatever the rest is doing.
pub async fn task() {
    // High while pressed.
    let key = Input::new(gpio::PA0, Pull::Down);
    let mut ticker = Ticker::every(POLL);

    // The press that turned the device on does not count: the key has to
    // be let go first, and seen up a few times in a row, since it may
    // bounce while it is down. The stock firmware asks for three too.
    let mut up = 0;
    while up < RELEASED {
        ticker.next().await;
        up = if key.is_low() { up + 1 } else { 0 };
    }

    let mut pressed_since: Option<Instant> = None;
    let mut asked = false;
    loop {
        ticker.next().await;
        KEY_DOWN.store(key.is_high(), Ordering::Relaxed);
        if key.is_low() {
            pressed_since = None;
            asked = false;
            continue;
        }
        let held = pressed_since.get_or_insert_with(Instant::now).elapsed();
        if held >= PRESS && !asked {
            asked = true;
            OFF_ASKED.signal(());
        }
        if held >= HOLD {
            println!("power key held, power off");
            off();
        }
    }
}

/// Turns the device off in good order when the power key was pressed:
/// saves the settings first. A hold of 3 s with a main executor that
/// hangs turns it off without. Of the main executor.
pub async fn off_task() {
    OFF_ASKED.wait().await;
    println!("power key, power off");
    buzzer::beep();
    storage::save_settings();
    // Not before the key is let go: a rising edge on it is what wakes the
    // processor from standby, and a key that bounces on its way up would
    // turn the device on again. A key that stays down ends in the forced
    // power off of `key_task`.
    while KEY_DOWN.load(Ordering::Relaxed) {
        Timer::after(POLL).await;
    }
    Timer::after(SETTLE).await;
    off();
}

// A device that hangs with its supply on cannot be turned off by its key
// and empties its battery. So, as the stock firmware does on a fault:
// turn off.

#[panic_handler]
fn panic(_: &PanicInfo) -> ! {
    off()
}

#[unsafe(no_mangle)]
extern "C" fn HARD_FAULT() {
    off()
}
