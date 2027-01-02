//! In place of `src/hw/`: as far as the firmware modules compiled here use it. There are no
//! interrupts: the handlers that matter are called by the model.

pub mod gpio;
pub mod pac;
pub mod pwm;
pub mod spi;

#[derive(Clone, Copy)]
pub struct Irq(pub u8);

impl Irq {
    pub const USB_LP: Irq = Irq(20);
    pub const TIM2: Irq = Irq(28);
    pub const USART2: Irq = Irq(38);
    pub const USART3: Irq = Irq(39);
    pub const UART4: Irq = Irq(52);
}

#[derive(Clone, Copy)]
pub enum Priority {
    P5 = 5,
    P6 = 6,
    P8 = 8,
    P9 = 9,
    P10 = 10,
}

/// # Safety
/// Nothing runs from an interrupt here.
pub unsafe fn enable(_irq: Irq) {}
pub fn disable(_irq: Irq) {}
pub fn pend(_irq: Irq) {}
pub fn unpend(_irq: Irq) {}
pub fn set_priority(_irq: Irq, _priority: Priority) {}

/// The firmware is one thread here: nothing can interrupt it.
pub fn critical<R>(f: impl FnOnce() -> R) -> R {
    f()
}

pub struct CriticalCell<T>(T);

// SAFETY: every user is on the firmware thread, which nothing interrupts.
unsafe impl<T> Sync for CriticalCell<T> {}

impl<T> CriticalCell<T> {
    pub const fn new(value: T) -> Self {
        Self(value)
    }

    pub fn lock<R>(&self, f: impl FnOnce(&T) -> R) -> R {
        f(&self.0)
    }
}

pub fn delay(_cycles: u32) {}
