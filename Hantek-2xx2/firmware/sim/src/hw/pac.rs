//! The registers the compiled modules touch: of the multimeter's USART2 and TIM1, and of the flash
//! controller of `storage`. Each is a word of a table; the few with a behaviour of their own are
//! marked in `read` and `write_value`.

#![allow(non_snake_case)]

use core::marker::PhantomData;
use core::sync::atomic::{AtomicU32, Ordering};

use crate::flash;

#[derive(Clone, Copy)]
enum At {
    RccCr,
    RccApb1Enr,
    FlashKeyr,
    FlashSr,
    FlashCr,
    FlashAr,
    UsartSr,
    UsartDr,
    UsartBrr,
    UsartCr1,
    TimArr,
    TimCcr3,
    TimCcmr2,
    TimCcer,
    TimBdtr,
    Count,
}

static WORDS: [AtomicU32; At::Count as usize] = [const { AtomicU32::new(0) }; At::Count as usize];

/// The byte the model gave the USART, which `USART2_IRQ` of `dmm` reads.
pub static USART_BYTE: AtomicU32 = AtomicU32::new(0);

#[derive(Clone, Copy)]
pub struct Reg<T> {
    at: At,
    value: PhantomData<T>,
}

impl<T: Copy + From<u32> + Into<u32>> Reg<T> {
    const fn new(at: At) -> Self {
        Self {
            at,
            value: PhantomData,
        }
    }

    pub fn read(self) -> T {
        let word = WORDS[self.at as usize].load(Ordering::Relaxed);
        T::from(match self.at {
            // The internal oscillator is ready as soon as it is on.
            At::RccCr => word | (word & 1) << 1,
            // A byte is there.
            At::UsartSr => 1 << 5,
            At::UsartDr => USART_BYTE.load(Ordering::Relaxed),
            _ => word,
        })
    }

    pub fn write_value(self, value: T) {
        let mut value: u32 = value.into();
        match self.at {
            At::FlashCr => {
                // `PER` and `STRT`: the page at `AR` is erased.
                if value & (1 << 1 | 1 << 6) == (1 << 1 | 1 << 6) {
                    flash::erase(WORDS[At::FlashAr as usize].load(Ordering::Relaxed));
                    value &= !(1 << 6);
                }
            }
            // Flags that are cleared by writing them back.
            At::FlashSr => value = 0,
            _ => {}
        }
        WORDS[self.at as usize].store(value, Ordering::Relaxed);
    }

    pub fn write(self, f: impl FnOnce(&mut T)) {
        let mut value = T::from(0);
        f(&mut value);
        self.write_value(value);
    }

    pub fn modify(self, f: impl FnOnce(&mut T)) {
        let mut value = self.read();
        f(&mut value);
        self.write_value(value);
    }
}

macro_rules! register {
    ($name:ident { $($get:ident $set:ident $bit:literal;)* }) => {
        #[derive(Clone, Copy)]
        pub struct $name(pub u32);

        impl From<u32> for $name {
            fn from(v: u32) -> Self {
                Self(v)
            }
        }

        impl From<$name> for u32 {
            fn from(v: $name) -> u32 {
                v.0
            }
        }

        impl $name {
            $(
                pub fn $get(&self) -> bool {
                    self.0 >> $bit & 1 != 0
                }
                pub fn $set(&mut self, on: bool) {
                    self.0 = self.0 & !(1 << $bit) | u32::from(on) << $bit;
                }
            )*
        }
    };
}

register!(RccCr { hsion set_hsion 0; hsirdy set_hsirdy 1; });
register!(Apb1 { usart2 set_usart2 17; });
register!(FlashSr { bsy set_bsy 0; pgerr set_pgerr 2; wrprterr set_wrprterr 4; });
register!(FlashCr { pg set_pg 0; per set_per 1; strt set_strt 6; lock set_lock 7; });
register!(UsartSr { fe set_fe 1; ne set_ne 2; rxne set_rxne 5; });
register!(UsartCr1 { re set_re 2; rxneie set_rxneie 5; ue set_ue 13; });
register!(TimBdtr { moe set_moe 15; });

#[derive(Clone, Copy)]
pub struct Rcc;
pub const RCC: Rcc = Rcc;
impl Rcc {
    pub fn cr(self) -> Reg<RccCr> {
        Reg::new(At::RccCr)
    }
    pub fn apb1enr(self) -> Reg<Apb1> {
        Reg::new(At::RccApb1Enr)
    }
}

#[derive(Clone, Copy)]
pub struct Flash;
pub const FLASH: Flash = Flash;
impl Flash {
    pub fn keyr(self) -> Reg<u32> {
        Reg::new(At::FlashKeyr)
    }
    pub fn sr(self) -> Reg<FlashSr> {
        Reg::new(At::FlashSr)
    }
    pub fn cr(self) -> Reg<FlashCr> {
        Reg::new(At::FlashCr)
    }
    pub fn ar(self) -> Reg<u32> {
        Reg::new(At::FlashAr)
    }
}

#[derive(Clone, Copy)]
pub struct Usart;
pub const USART2: Usart = Usart;
impl Usart {
    pub fn sr(self) -> Reg<UsartSr> {
        Reg::new(At::UsartSr)
    }
    pub fn dr(self) -> Reg<u32> {
        Reg::new(At::UsartDr)
    }
    pub fn brr(self) -> Reg<u32> {
        Reg::new(At::UsartBrr)
    }
    pub fn cr1(self) -> Reg<UsartCr1> {
        Reg::new(At::UsartCr1)
    }
}

#[derive(Clone, Copy)]
pub struct Tim;
pub const TIM1: Tim = Tim;
pub const TIM8: Tim = Tim;
impl Tim {
    pub fn arr(self) -> Reg<u32> {
        Reg::new(At::TimArr)
    }
    pub fn ccr3(self) -> Reg<u32> {
        Reg::new(At::TimCcr3)
    }
    pub fn ccmr2(self) -> Reg<u32> {
        Reg::new(At::TimCcmr2)
    }
    pub fn ccer(self) -> Reg<u32> {
        Reg::new(At::TimCcer)
    }
    pub fn bdtr(self) -> Reg<TimBdtr> {
        Reg::new(At::TimBdtr)
    }
}
