//! The registers this firmware uses, with the names the reference manual RM0008 gives them.

#![allow(non_snake_case, dead_code)]

use core::marker::PhantomData;
use core::ptr::{read_volatile, write_volatile};

/// A register that holds a `T`, which is a word.
#[derive(Clone, Copy)]
pub struct Reg<T> {
    at: u32,
    value: PhantomData<T>,
}

impl<T: Copy + From<u32> + Into<u32>> Reg<T> {
    const fn new(at: u32) -> Self {
        Self {
            at,
            value: PhantomData,
        }
    }

    #[inline]
    pub fn read(self) -> T {
        // SAFETY: the address of a register of the manual, which is all `new` is given.
        T::from(unsafe { read_volatile(self.at as *const u32) })
    }

    #[inline]
    pub fn write_value(self, value: T) {
        // SAFETY: as above.
        unsafe { write_volatile(self.at as *mut u32, value.into()) }
    }

    /// Writes a value that begins all zeros.
    #[inline]
    pub fn write(self, f: impl FnOnce(&mut T)) {
        let mut value = T::from(0);
        f(&mut value);
        self.write_value(value);
    }

    #[inline]
    pub fn modify(self, f: impl FnOnce(&mut T)) {
        let mut value = self.read();
        f(&mut value);
        self.write_value(value);
    }
}

macro_rules! field {
    (flag $get:ident $set:ident $bit:literal) => {
        #[inline]
        pub fn $get(&self) -> bool {
            self.0 >> $bit & 1 != 0
        }
        #[inline]
        pub fn $set(&mut self, on: bool) {
            self.0 = self.0 & !(1 << $bit) | u32::from(on) << $bit;
        }
    };
    (num $get:ident $set:ident $bit:literal $width:literal) => {
        #[inline]
        pub fn $get(&self) -> u32 {
            self.0 >> $bit & ((1u32 << $width) - 1)
        }
        #[inline]
        pub fn $set(&mut self, value: u32) {
            let mask = (1u32 << $width) - 1;
            self.0 = self.0 & !(mask << $bit) | (value & mask) << $bit;
        }
    };
}

/// A register value with its fields.
macro_rules! register {
    ($name:ident { $($kind:ident $get:ident $set:ident $bit:literal $($width:literal)?;)* }) => {
        #[derive(Clone, Copy, Default)]
        pub struct $name(pub u32);

        impl From<u32> for $name {
            #[inline]
            fn from(v: u32) -> Self {
                Self(v)
            }
        }

        impl From<$name> for u32 {
            #[inline]
            fn from(v: $name) -> u32 {
                v.0
            }
        }

        impl $name {
            $( field!($kind $get $set $bit $($width)?); )*
        }
    };
}

/// A peripheral: its registers at their offsets.
macro_rules! peripheral {
    ($block:ident $NAME:ident at $base:literal { $($reg:ident: $type:ty = $offset:literal;)* }) => {
        #[derive(Clone, Copy)]
        pub struct $block(u32);

        impl $block {
            $(
                #[inline]
                pub fn $reg(self) -> Reg<$type> {
                    Reg::new(self.0 + $offset)
                }
            )*
        }

        pub const $NAME: $block = $block($base);
    };
}

register!(RccCr {
    flag hsion set_hsion 0;
    flag hsirdy set_hsirdy 1;
    flag hseon set_hseon 16;
    flag hserdy set_hserdy 17;
    flag pllon set_pllon 24;
    flag pllrdy set_pllrdy 25;
});
register!(RccCfgr {
    num sw set_sw 0 2;
    num sws set_sws 2 2;
});
register!(AhbEnr {
    flag dma1en set_dma1en 0;
    flag dma2en set_dma2en 1;
    flag fsmcen set_fsmcen 8;
});
register!(Apb2 {
    flag afio set_afio 0;
    flag iopa set_iopa 2;
    num ports set_ports 2 5;
    flag adc1 set_adc1 9;
    flag tim1 set_tim1 11;
    flag spi1 set_spi1 12;
    flag tim8 set_tim8 13;
});
register!(Apb1 {
    flag tim2en set_tim2en 0;
    flag usart2 set_usart2 17;
    flag usb set_usb 23;
    flag pwren set_pwren 28;
});
register!(RccCsr {
    flag lsion set_lsion 0;
    flag rmvf set_rmvf 24;
    flag pinrstf set_pinrstf 26;
    flag porrstf set_porrstf 27;
    flag sftrstf set_sftrstf 28;
    flag iwdgrstf set_iwdgrstf 29;
    flag wwdgrstf set_wwdgrstf 30;
    flag lpwrrstf set_lpwrrstf 31;
});
peripheral!(Rcc RCC at 0x4002_1000 {
    cr: RccCr = 0x00;
    cfgr: RccCfgr = 0x04;
    apb2rstr: Apb2 = 0x0c;
    apb1rstr: Apb1 = 0x10;
    ahbenr: AhbEnr = 0x14;
    apb2enr: Apb2 = 0x18;
    apb1enr: Apb1 = 0x1c;
    csr: RccCsr = 0x24;
});

register!(FlashSr {
    flag bsy set_bsy 0;
    flag pgerr set_pgerr 2;
    flag wrprterr set_wrprterr 4;
});
register!(FlashCr {
    flag pg set_pg 0;
    flag per set_per 1;
    flag strt set_strt 6;
    flag lock set_lock 7;
});
peripheral!(Flash FLASH at 0x4002_2000 {
    acr: u32 = 0x00;
    keyr: u32 = 0x04;
    sr: FlashSr = 0x0c;
    cr: FlashCr = 0x10;
    ar: u32 = 0x14;
});

register!(PwrCr {
    flag pdds set_pdds 1;
    flag cwuf set_cwuf 2;
    flag csbf set_csbf 3;
});
register!(PwrCsr {
    flag wuf set_wuf 0;
    flag sbf set_sbf 1;
    flag ewup set_ewup 8;
});
peripheral!(Pwr PWR at 0x4000_7000 {
    cr: PwrCr = 0x00;
    csr: PwrCsr = 0x04;
});

register!(DbgCr {
    num low_power set_low_power 0 3;
    flag dbg_standby set_dbg_standby 2;
});
peripheral!(Dbgmcu DBGMCU at 0xe004_2000 {
    cr: DbgCr = 0x04;
});

peripheral!(Afio AFIO at 0x4001_0000 {
    mapr: u32 = 0x04;
});

register!(AdcSr {
    flag eoc set_eoc 1;
});
register!(AdcCr2 {
    flag adon set_adon 0;
    flag cal set_cal 2;
    flag rstcal set_rstcal 3;
    num extsel set_extsel 17 3;
    flag exttrig set_exttrig 20;
    flag swstart set_swstart 22;
    flag tsvrefe set_tsvrefe 23;
});
peripheral!(Adc ADC1 at 0x4001_2400 {
    sr: AdcSr = 0x00;
    cr2: AdcCr2 = 0x08;
    smpr1: u32 = 0x0c;
    sqr3: u32 = 0x34;
    dr: u32 = 0x4c;
});

register!(UsartSr {
    flag fe set_fe 1;
    flag ne set_ne 2;
    flag rxne set_rxne 5;
});
register!(UsartCr1 {
    flag re set_re 2;
    flag rxneie set_rxneie 5;
    flag ue set_ue 13;
});
peripheral!(Usart USART2 at 0x4000_4400 {
    sr: UsartSr = 0x00;
    dr: u32 = 0x04;
    brr: u32 = 0x08;
    cr1: UsartCr1 = 0x0c;
});

register!(TimBdtr {
    flag moe set_moe 15;
});
peripheral!(Tim TIM1 at 0x4001_2c00 {
    cr1: u32 = 0x00;
    dier: u32 = 0x0c;
    sr: u32 = 0x10;
    egr: u32 = 0x14;
    ccmr1: u32 = 0x18;
    ccmr2: u32 = 0x1c;
    ccer: u32 = 0x20;
    cnt: u32 = 0x24;
    psc: u32 = 0x28;
    arr: u32 = 0x2c;
    ccr1: u32 = 0x34;
    ccr2: u32 = 0x38;
    ccr3: u32 = 0x3c;
    bdtr: TimBdtr = 0x44;
});
pub const TIM2: Tim = Tim(0x4000_0000);
pub const TIM8: Tim = Tim(0x4001_3400);

/// A channel of DMA1 or DMA2, from 0.
#[derive(Clone, Copy)]
pub struct DmaChannel(u32);

impl DmaChannel {
    pub fn cr(self) -> Reg<u32> {
        Reg::new(self.0)
    }
    pub fn ndtr(self) -> Reg<u32> {
        Reg::new(self.0 + 4)
    }
    pub fn par(self) -> Reg<u32> {
        Reg::new(self.0 + 8)
    }
    pub fn mar(self) -> Reg<u32> {
        Reg::new(self.0 + 12)
    }
}

pub const fn dma2(n: u32) -> DmaChannel {
    DmaChannel(0x4002_0408 + 20 * n)
}

pub const fn dma1(n: u32) -> DmaChannel {
    DmaChannel(0x4002_0008 + 20 * n)
}

/// The flags of the channels of DMA1, four a channel, and the register that clears them.
pub const DMA1_ISR: Reg<u32> = Reg::new(0x4002_0000);
pub const DMA1_IFCR: Reg<u32> = Reg::new(0x4002_0004);

pub const FSMC_BCR1: Reg<u32> = Reg::new(0xa000_0000);
pub const FSMC_BTR1: Reg<u32> = Reg::new(0xa000_0004);

/// The status of one direction of an endpoint.
#[derive(Clone, Copy, PartialEq, Eq)]
pub struct Stat(pub u32);

impl Stat {
    pub const DISABLED: Stat = Stat(0);
    pub const STALL: Stat = Stat(1);
    pub const NAK: Stat = Stat(2);
    pub const VALID: Stat = Stat(3);
}

#[derive(Clone, Copy, PartialEq, Eq)]
pub struct EpType(pub u32);

impl EpType {
    pub const BULK: EpType = EpType(0);
    pub const CONTROL: EpType = EpType(1);
    pub const INTERRUPT: EpType = EpType(3);
}

register!(Epr {
    num ea set_ea 0 4;
    flag dtog_tx set_dtog_tx 6;
    flag ctr_tx set_ctr_tx 7;
    flag ep_kind set_ep_kind 8;
    flag setup set_setup 11;
    flag dtog_rx set_dtog_rx 14;
    flag ctr_rx set_ctr_rx 15;
});

impl Epr {
    pub fn stat_tx(&self) -> Stat {
        Stat(self.0 >> 4 & 3)
    }
    pub fn set_stat_tx(&mut self, s: Stat) {
        self.0 = self.0 & !(3 << 4) | s.0 << 4;
    }
    pub fn stat_rx(&self) -> Stat {
        Stat(self.0 >> 12 & 3)
    }
    pub fn set_stat_rx(&mut self, s: Stat) {
        self.0 = self.0 & !(3 << 12) | s.0 << 12;
    }
    pub fn set_ep_type(&mut self, t: EpType) {
        self.0 = self.0 & !(3 << 9) | t.0 << 9;
    }
}

register!(Cntr {
    flag fres set_fres 0;
    flag pdwn set_pdwn 1;
    flag resetm set_resetm 10;
    flag ctrm set_ctrm 15;
});
register!(Istr {
    num ep_id set_ep_id 0 4;
    flag reset set_reset 10;
    flag ctr set_ctr 15;
});
register!(Daddr {
    num add set_add 0 7;
    flag ef set_ef 7;
});

#[derive(Clone, Copy)]
pub struct Usb;

impl Usb {
    pub fn epr(self, n: usize) -> Reg<Epr> {
        Reg::new(0x4000_5c00 + 4 * n as u32)
    }
    pub fn cntr(self) -> Reg<Cntr> {
        Reg::new(0x4000_5c40)
    }
    pub fn istr(self) -> Reg<Istr> {
        Reg::new(0x4000_5c44)
    }
    pub fn daddr(self) -> Reg<Daddr> {
        Reg::new(0x4000_5c4c)
    }
    pub fn btable(self) -> Reg<u32> {
        Reg::new(0x4000_5c50)
    }
}

pub const USB: Usb = Usb;

/// The packet memory of USB: halfwords, each at a word of the address space.
pub mod usbram {
    use core::ptr::{read_volatile, write_volatile};

    fn at(n: usize) -> *mut u16 {
        (0x4000_6000 + 4 * n) as *mut u16
    }

    pub fn read(n: usize) -> u16 {
        // SAFETY: the 512 bytes of the packet memory are 256 halfwords; `n` is below that.
        unsafe { read_volatile(at(n)) }
    }

    pub fn write(n: usize, value: u16) {
        // SAFETY: as above.
        unsafe { write_volatile(at(n), value) }
    }
}
