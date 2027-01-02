//! The buzzer's timer: nothing sounds.

use crate::hw::gpio::Pin;
use crate::hw::pac::Tim;

#[derive(Clone, Copy)]
pub enum Channel {
    One,
    Two,
}

pub struct Pwm;

impl Pwm {
    pub fn new(_timer: Tim, _channel: Channel, _pin: Pin, _period: u32) -> Self {
        Pwm
    }

    pub fn set_duty(&mut self, _n: u32, _of: u32) {}

    pub fn enable(&mut self, _on: bool) {}
}
