//! The buzzer: TIM8 channel 2 on PC7, at the 3.03 kHz of the stock
//! firmware. See "Beep" in `docs/keys.md`.

use core::sync::atomic::{AtomicBool, Ordering};

use crate::hw::gpio;
use crate::hw::pac;
use crate::hw::pwm::{Channel, Pwm};
use crate::rt::sync::Signal;
use crate::rt::time::{Duration, Timer};

/// 72 MHz / 720 / 33, as the stock firmware has it.
/// The period of the tone in ticks of 72 MHz: 3030 Hz.
const TONE: u32 = 72_000_000 / 3030;
/// The stock firmware's beep is 40 to 60 ms, by its scan of the keys.
const BEEP: Duration = Duration::from_millis(40);

static BEEP_NOW: Signal<()> = Signal::new();
/// The setting `Sound`: off, `beep` does nothing.
static SOUND: AtomicBool = AtomicBool::new(true);

pub fn set_sound(on: bool) {
    SOUND.store(on, Ordering::Relaxed);
}

pub fn sound() -> bool {
    SOUND.load(Ordering::Relaxed)
}

/// Starts a short beep. One asked for while another sounds follows it.
///
/// The task that ends it runs in the main executor, with the screen and
/// the scope, and that on purpose: a beep that is longer than the others
/// tells that something kept the executor for too long.
pub fn beep() {
    if sound() {
        BEEP_NOW.signal(());
    }
}

pub async fn task() {
    let mut pwm = Pwm::new(pac::TIM8, Channel::Two, gpio::PC7, TONE);
    pwm.set_duty(1, 2);

    loop {
        BEEP_NOW.wait().await;
        pwm.enable(true);
        Timer::after(BEEP).await;
        pwm.enable(false);
    }
}
