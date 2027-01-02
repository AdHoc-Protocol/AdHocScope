//! The pins. A pin stays as it was set until it is set otherwise: nothing here turns it back into
//! an input, so dropping a value does nothing to PE1, which keeps the supply on.

use core::ptr::{read_volatile, write_volatile};

/// A pin: the port from A in the upper four bits, the number in the lower.
#[derive(Clone, Copy)]
pub struct Pin(u8);

macro_rules! pins {
    ($($name:ident = $port:literal $n:literal;)*) => {
        $( pub const $name: Pin = Pin($port << 4 | $n); )*
    };
}

pins! {
    PA0 = 0 0; PA3 = 0 3; PA4 = 0 4; PA5 = 0 5; PA6 = 0 6; PA7 = 0 7; PA8 = 0 8;
    PB0 = 1 0; PB4 = 1 4; PB5 = 1 5; PB6 = 1 6; PB7 = 1 7; PB9 = 1 9; PB12 = 1 12; PB13 = 1 13; PB14 = 1 14; PB15 = 1 15;
    PC0 = 2 0; PC1 = 2 1; PC2 = 2 2; PC3 = 2 3; PC4 = 2 4; PC5 = 2 5; PC6 = 2 6; PC7 = 2 7; PC15 = 2 15;
    PD0 = 3 0; PD1 = 3 1; PD3 = 3 3; PD4 = 3 4; PD5 = 3 5; PD7 = 3 7; PD8 = 3 8; PD9 = 3 9; PD10 = 3 10; PD11 = 3 11;
    PD12 = 3 12; PD13 = 3 13; PD14 = 3 14; PD15 = 3 15;
    PE0 = 4 0; PE1 = 4 1; PE3 = 4 3; PE5 = 4 5; PE6 = 4 6; PE7 = 4 7; PE8 = 4 8; PE9 = 4 9; PE10 = 4 10; PE11 = 4 11;
    PE12 = 4 12; PE13 = 4 13; PE14 = 4 14; PE15 = 4 15;
}

/// The four bits of a pin in `CRL` and `CRH`: the mode and the configuration.
pub mod config {
    pub const ANALOG: u32 = 0b0000;
    pub const FLOATING: u32 = 0b0100;
    pub const PULLED: u32 = 0b1000;
    /// Outputs; the lower two bits are the speed.
    pub const OPEN_DRAIN: u32 = 0b0100;
    pub const ALTERNATE: u32 = 0b1000;
}

#[derive(Clone, Copy)]
pub enum Speed {
    /// 2 MHz.
    Low = 0b10,
    /// 10 MHz.
    Medium = 0b01,
    /// 50 MHz.
    VeryHigh = 0b11,
}

impl Pin {
    fn base(self) -> u32 {
        0x4001_0800 + 0x400 * u32::from(self.0 >> 4)
    }

    fn number(self) -> u32 {
        u32::from(self.0 & 0x0f)
    }

    /// Writes the four bits of the pin.
    pub fn configure(self, bits: u32) {
        let n = self.number();
        let register = (self.base() + 4 * (n / 8)) as *mut u32;
        let shift = 4 * (n % 8);
        crate::hw::critical(|| {
            // SAFETY: `CRL` or `CRH` of the port of the pin.
            unsafe {
                let value = read_volatile(register) & !(0xf << shift) | bits << shift;
                write_volatile(register, value);
            }
        });
    }

    #[inline]
    pub fn set(self, high: bool) {
        let bit = if high {
            self.number()
        } else {
            self.number() + 16
        };
        // SAFETY: `BSRR` of the port: a write sets or clears the one pin.
        unsafe { write_volatile((self.base() + 0x10) as *mut u32, 1 << bit) }
    }

    #[inline]
    pub fn get(self) -> bool {
        // SAFETY: `IDR` of the port.
        let idr = unsafe { read_volatile((self.base() + 0x08) as *const u32) };
        idr >> self.number() & 1 != 0
    }

    /// An output driven by a peripheral.
    pub fn alternate(self, open_drain: bool, speed: Speed) {
        let drain = if open_drain { config::OPEN_DRAIN } else { 0 };
        self.configure(config::ALTERNATE | drain | speed as u32);
    }

    pub fn floating(self) {
        self.configure(config::FLOATING);
    }
}

/// A push-pull output.
pub struct Output(Pin);

impl Output {
    pub fn new(pin: Pin, high: bool, speed: Speed) -> Self {
        pin.set(high);
        pin.configure(speed as u32);
        Self(pin)
    }

    pub fn set_high(&mut self) {
        self.0.set(true);
    }

    pub fn set_low(&mut self) {
        self.0.set(false);
    }

    pub fn set_level(&mut self, high: bool) {
        self.0.set(high);
    }
}

/// An output that pulls low or lets go.
pub struct OutputOpenDrain(Pin);

impl OutputOpenDrain {
    pub fn new(pin: Pin, high: bool, speed: Speed) -> Self {
        pin.set(high);
        pin.configure(config::OPEN_DRAIN | speed as u32);
        Self(pin)
    }

    pub fn set_high(&mut self) {
        self.0.set(true);
    }

    pub fn set_low(&mut self) {
        self.0.set(false);
    }
}

#[derive(Clone, Copy)]
pub enum Pull {
    Up,
    Down,
}

pub struct Input(Pin);

impl Input {
    pub fn new(pin: Pin, pull: Pull) -> Self {
        // With the input pulled, the output register says to which side.
        pin.set(matches!(pull, Pull::Up));
        pin.configure(config::PULLED);
        Self(pin)
    }

    pub fn is_high(&self) -> bool {
        self.0.get()
    }

    pub fn is_low(&self) -> bool {
        !self.0.get()
    }
}
