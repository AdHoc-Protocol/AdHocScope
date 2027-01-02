//! A timer that makes a wave on one channel: the backlight (TIM1, channel 1) and the buzzer (TIM8,
//! channel 2). Both timers run at 72 MHz; `period` is in ticks of that.

use crate::hw::gpio::{Pin, Speed};
use crate::hw::pac::{self, Tim};

#[derive(Clone, Copy)]
pub enum Channel {
    One,
    Two,
}

pub struct Pwm {
    timer: Tim,
    channel: Channel,
    period: u32,
}

impl Pwm {
    /// `pin` is where the channel comes out without a remap.
    pub fn new(timer: Tim, channel: Channel, pin: Pin, period: u32) -> Self {
        pac::RCC.apb2enr().modify(|w| {
            if matches!(channel, Channel::One) {
                w.set_tim1(true);
            } else {
                w.set_tim8(true);
            }
        });
        pin.alternate(false, Speed::VeryHigh);
        timer.psc().write_value(0);
        timer.arr().write_value(period - 1);
        // PWM mode 1 with the compare value preloaded.
        match channel {
            Channel::One => timer.ccmr1().modify(|w| *w = *w & !0x00ff | 0x0068),
            Channel::Two => timer.ccmr1().modify(|w| *w = *w & !0xff00 | 0x6800),
        }
        timer.egr().write_value(1);
        // The advanced timers drive their outputs only with `MOE`.
        timer.bdtr().modify(|w| w.set_moe(true));
        // Enabled, with the period preloaded.
        timer.cr1().write_value(1 << 7 | 1);
        Self {
            timer,
            channel,
            period,
        }
    }

    /// The part `n` of `of` of the period is high.
    pub fn set_duty(&mut self, n: u32, of: u32) {
        let compare = (u64::from(self.period) * u64::from(n) / u64::from(of)) as u32;
        match self.channel {
            Channel::One => self.timer.ccr1().write_value(compare),
            Channel::Two => self.timer.ccr2().write_value(compare),
        }
    }

    pub fn enable(&mut self, on: bool) {
        let bit = match self.channel {
            Channel::One => 1u32,
            Channel::Two => 1 << 4,
        };
        self.timer
            .ccer()
            .modify(|w| *w = if on { *w | bit } else { *w & !bit });
    }
}
