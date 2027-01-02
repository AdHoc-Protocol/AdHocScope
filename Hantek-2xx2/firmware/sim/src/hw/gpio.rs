//! The pins: an output level goes to the model (chip selects of the FPGA, the shift registers of the
//! multimeter), an input level comes from it.

use crate::model;

#[derive(Clone, Copy, PartialEq, Eq)]
pub struct Pin(pub u8);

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

pub mod config {
    pub const ANALOG: u32 = 0b0000;
    pub const FLOATING: u32 = 0b0100;
    pub const PULLED: u32 = 0b1000;
    pub const OPEN_DRAIN: u32 = 0b0100;
    pub const ALTERNATE: u32 = 0b1000;
}

#[derive(Clone, Copy)]
pub enum Speed {
    Low = 0b10,
    Medium = 0b01,
    VeryHigh = 0b11,
}

impl Pin {
    pub fn configure(self, _bits: u32) {}
    pub fn alternate(self, _open_drain: bool, _speed: Speed) {}
    pub fn floating(self) {}

    pub fn set(self, high: bool) {
        model::pin_out(self, high);
    }

    pub fn get(self) -> bool {
        model::pin_in(self)
    }
}

pub struct Output(Pin);

impl Output {
    pub fn new(pin: Pin, high: bool, _speed: Speed) -> Self {
        pin.set(high);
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

pub struct OutputOpenDrain(Pin);

impl OutputOpenDrain {
    pub fn new(pin: Pin, high: bool, _speed: Speed) -> Self {
        pin.set(high);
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
    pub fn new(pin: Pin, _pull: Pull) -> Self {
        Self(pin)
    }

    pub fn is_high(&self) -> bool {
        self.0.get()
    }

    pub fn is_low(&self) -> bool {
        !self.0.get()
    }
}
