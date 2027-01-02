//! The multimeter chip: what `dmm` sets through its two shift registers (PE0 data, PC4 clock, PE6 and
//! PB0 latches) decides what it shows, and it sends a frame of 14 bytes three times a second through
//! USART2, byte by byte into `USART2_IRQ` of `dmm`. The readings are made up, one per function, and
//! their last digit moves.

use core::sync::atomic::Ordering;

use crate::hw::gpio::{self, Pin};
use crate::hw::pac;
use crate::rt::time::{Duration, Ticker};

unsafe extern "C" {
    /// The handler in `src/dmm.rs`, which the interrupt of USART2 calls on the device.
    fn USART2_IRQ();
}

/// The shift registers and what was latched into them.
pub struct Shift {
    data: bool,
    clock: bool,
    latches: [bool; 2],
    shift: u8,
    a: u8,
    b: u8,
    /// Presses of the `SELECT` key since the function code changed.
    selects: u8,
}

/// What the registers choose.
#[derive(Clone, Copy, Default)]
pub struct Selected {
    /// Bits 4 to 1 of register A.
    code: u8,
    b: u8,
    selects: u8,
}

impl Shift {
    pub fn new() -> Self {
        Self {
            data: false,
            clock: false,
            latches: [false; 2],
            shift: 0,
            a: 0xff,
            b: 0xff,
            selects: 0,
        }
    }

    pub fn pin(&mut self, pin: Pin, high: bool) {
        match pin {
            gpio::PE0 => self.data = high,
            gpio::PC4 => {
                if high && !self.clock {
                    self.shift = self.shift << 1 | u8::from(self.data);
                }
                self.clock = high;
            }
            gpio::PE6 => {
                if high && !self.latches[0] {
                    let new = self.shift;
                    if new & 0x1e != self.a & 0x1e {
                        self.selects = 0;
                    } else if self.a & 0x40 != 0 && new & 0x40 == 0 {
                        // The SELECT key went down.
                        self.selects = self.selects.wrapping_add(1);
                    }
                    self.a = new;
                }
                self.latches[0] = high;
            }
            gpio::PB0 => {
                if high && !self.latches[1] {
                    self.b = self.shift;
                }
                self.latches[1] = high;
            }
            _ => {}
        }
    }

    pub fn selected(&self) -> Selected {
        Selected {
            code: self.a & 0x1e,
            b: self.b & 0xfe,
            selects: self.selects,
        }
    }
}

/// What is on the display of the chip.
struct Shown {
    digits: u16,
    negative: bool,
    /// Digits behind the point.
    decimals: u8,
    /// Byte and bit of every annunciator that is on.
    on: &'static [(usize, u8)],
}

const AC: (usize, u8) = (0, 3);
const DC: (usize, u8) = (0, 2);
const AUTO: (usize, u8) = (0, 1);
const DIODE: (usize, u8) = (9, 0);
const KILO: (usize, u8) = (9, 1);
const NANO: (usize, u8) = (9, 2);
const BEEP: (usize, u8) = (10, 0);
const MILLI: (usize, u8) = (10, 3);
const OHM: (usize, u8) = (11, 2);
const FARAD: (usize, u8) = (11, 3);
const VOLT: (usize, u8) = (12, 2);
const AMPERE: (usize, u8) = (12, 3);

fn shown(selected: Selected, n: u16) -> Shown {
    let jitter = n % 3;
    let (digits, negative, decimals, on): (u16, bool, u8, &'static [(usize, u8)]) =
        match (selected.code, selected.b) {
            (0x14, _) => (1500 + jitter, false, 3, &[DC, AUTO, VOLT]),
            (0x12, _) => (2305 + jitter, false, 1, &[AC, AUTO, VOLT]),
            (0x16, _) => (1234 + jitter, true, 1, &[DC, AUTO, MILLI, VOLT]),
            // 0x0e alone is the capacitance, the last arm.
            (0x1a, _) => match selected.selects {
                // Continuity is the diode pressed twice more.
                0 => (4700 + jitter, false, 3, &[AUTO, KILO, OHM]),
                1 => (612 + jitter, false, 3, &[DIODE, VOLT]),
                _ => (3 + jitter, false, 1, &[BEEP, OHM]),
            },
            (0x10, _) if selected.selects % 2 == 0 => (250 + jitter, false, 3, &[DC, AMPERE]),
            (0x10, _) => (100 + jitter, false, 3, &[AC, AMPERE]),
            (0x1c, _) if selected.selects % 2 == 0 => {
                (1234 + jitter, false, 2, &[DC, MILLI, AMPERE])
            }
            (0x1c, _) => (567 + jitter, false, 2, &[AC, MILLI, AMPERE]),
            _ => (1000 + jitter, false, 1, &[AUTO, NANO, FARAD]),
        };
    Shown {
        digits,
        negative,
        decimals,
        on,
    }
}

/// The frame of the chip: each byte has its number from 1 in the high nibble.
fn frame(shown: &Shown) -> [u8; 14] {
    let mut frame = [0u8; 14];
    let mut digits = [0u8; 4];
    let mut left = shown.digits;
    for digit in digits.iter_mut().rev() {
        *digit = (left % 10) as u8;
        left /= 10;
    }
    for (n, &digit) in digits.iter().enumerate() {
        let segments = crate::dmm::SEGMENTS[usize::from(digit)];
        frame[1 + 2 * n] = segments & 7;
        frame[2 + 2 * n] = segments >> 4;
        // The point is before the digit that has it; bit 3 of the first digit is the sign.
        if n != 0 && shown.decimals == 4 - n as u8 {
            frame[1 + 2 * n] |= 8;
        }
    }
    if shown.negative {
        frame[1] |= 8;
    }
    for &(byte, bit) in shown.on {
        frame[byte] |= 1 << bit;
    }
    for (n, byte) in frame.iter_mut().enumerate() {
        *byte = *byte & 0x0f | (n as u8 + 1) << 4;
    }
    frame
}

/// Sends a frame three times a second for as long as the device runs, as the chip does; `dmm` takes
/// them while the multimeter is on.
pub async fn chip() {
    let mut ticker = Ticker::every(Duration::from_millis(333));
    let mut n = 0u16;
    loop {
        ticker.next().await;
        n = n.wrapping_add(1);
        for byte in frame(&shown(super::meter_state(), n)) {
            pac::USART_BYTE.store(u32::from(byte), Ordering::Relaxed);
            // SAFETY: the firmware thread, which is where the handler's data is used.
            unsafe { USART2_IRQ() };
        }
    }
}
