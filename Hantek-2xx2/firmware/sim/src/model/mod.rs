//! What is outside the processor: the FPGA with its sample memory and generator behind PA4, its UFM
//! behind PB4, the multimeter chip behind the shift registers and USART2, and the signals at the two
//! inputs. See `fpga.rs` for what is taken from `docs/fpga.md` and what is a guess.

mod fpga;
pub mod meter;
mod signal;
mod ufm;

use std::sync::atomic::{AtomicBool, AtomicU32, Ordering};
use std::sync::{Mutex, MutexGuard};

use crate::hw::gpio::{self, Pin};

#[derive(Clone, Copy)]
pub struct Config {
    /// The D models, which have a signal generator.
    pub generator: bool,
    /// Both inputs at 0 V, as with the probes shorted, for the zero calibration.
    pub short: bool,
}

struct Model {
    fpga: fpga::Fpga,
    ufm: ufm::Ufm,
    meter: meter::Shift,
    /// The chip selects, low active.
    fpga_selected: bool,
    ufm_selected: bool,
}

static MODEL: Mutex<Option<Model>> = Mutex::new(None);

/// The key `Run/Stop`, row PB13 and column PB6: `SIGUSR1` holds it down for a few scans.
static PRESS: AtomicU32 = AtomicU32::new(0);
static ROW_DOWN: AtomicBool = AtomicBool::new(false);
const PRESS_SCANS: u32 = 8;

extern "C" fn press(_signal: i32) {
    PRESS.store(PRESS_SCANS, Ordering::Relaxed);
}

unsafe extern "C" {
    fn signal(signum: i32, handler: extern "C" fn(i32)) -> usize;
}

pub fn init(config: Config) {
    const SIGUSR1: i32 = 10;
    // SAFETY: the handler only stores into an atomic.
    unsafe { signal(SIGUSR1, press) };
    let model = Model {
        fpga: fpga::Fpga::new(config),
        ufm: ufm::Ufm::new(),
        meter: meter::Shift::new(),
        fpga_selected: false,
        ufm_selected: false,
    };
    *MODEL.lock().unwrap() = Some(model);
}

fn model() -> MutexGuard<'static, Option<Model>> {
    MODEL.lock().unwrap()
}

pub fn pin_out(pin: Pin, high: bool) {
    let mut model = model();
    let Some(m) = model.as_mut() else { return };
    match pin {
        gpio::PA4 => {
            if !high && !m.fpga_selected {
                m.fpga.begin();
            } else if high && m.fpga_selected {
                m.fpga.end();
            }
            m.fpga_selected = !high;
        }
        gpio::PB4 => {
            if !high && !m.ufm_selected {
                m.ufm.begin();
            }
            m.ufm_selected = !high;
        }
        gpio::PB13 => ROW_DOWN.store(!high, Ordering::Relaxed),
        _ => m.meter.pin(pin, high),
    }
}

pub fn pin_in(pin: Pin) -> bool {
    match pin {
        // PC1, external power: the cable is in.
        gpio::PC1 => true,
        // The columns of the keys are pulled up; a key that is down connects its column to its row.
        gpio::PB6 if ROW_DOWN.load(Ordering::Relaxed) && PRESS.load(Ordering::Relaxed) > 0 => {
            PRESS.fetch_sub(1, Ordering::Relaxed);
            false
        }
        gpio::PB5 | gpio::PB6 | gpio::PB12 | gpio::PC6 => true,
        // PB7 low is charging.
        gpio::PB7 => true,
        _ => false,
    }
}

pub fn spi_write(bytes: &[u8]) {
    let mut model = model();
    let Some(m) = model.as_mut() else { return };
    if m.fpga_selected {
        m.fpga.write(bytes);
    } else if m.ufm_selected {
        m.ufm.write(bytes);
    }
}

pub fn spi_transfer(bytes: &mut [u8]) {
    let mut model = model();
    let Some(m) = model.as_mut() else { return };
    if m.fpga_selected {
        m.fpga.transfer(bytes);
    } else if m.ufm_selected {
        m.ufm.transfer(bytes);
    } else {
        bytes.fill(0xff);
    }
}

/// What the chip of the multimeter is set to, by its shift registers.
fn meter_state() -> meter::Selected {
    model().as_ref().map_or_else(meter::Selected::default, |m| m.meter.selected())
}
