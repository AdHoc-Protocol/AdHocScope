//! The processor and its peripherals, as far as this firmware uses them: in place of cortex-m,
//! cortex-m-rt and embassy-stm32.

pub mod gpio;
pub mod pac;
pub mod pwm;
pub mod spi;
pub mod start;

use core::arch::asm;
use core::ptr::{read_volatile, write_volatile};

/// An interrupt by its number.
#[derive(Clone, Copy)]
pub struct Irq(pub u8);

impl Irq {
    pub const DMA1_CHANNEL2: Irq = Irq(12);
    pub const USB_LP: Irq = Irq(20);
    pub const TIM2: Irq = Irq(28);
    pub const USART2: Irq = Irq(38);
    pub const USART3: Irq = Irq(39);
    pub const UART4: Irq = Irq(52);
}

/// The lower the number, the higher the priority. STM32F1 has 16 of them.
#[derive(Clone, Copy)]
pub enum Priority {
    P5 = 5,
    P6 = 6,
    P8 = 8,
    P9 = 9,
    P10 = 10,
}

const ISER: u32 = 0xe000_e100;
const ICER: u32 = 0xe000_e180;
const ISPR: u32 = 0xe000_e200;
const ICPR: u32 = 0xe000_e280;
const IPR: u32 = 0xe000_e400;

fn bit_of(irq: Irq, base: u32) -> (*mut u32, u32) {
    (
        (base + u32::from(irq.0 / 32) * 4) as *mut u32,
        1 << (irq.0 % 32),
    )
}

fn set_bit_of(irq: Irq, base: u32) {
    let (register, bit) = bit_of(irq, base);
    // SAFETY: a register of the NVIC where a 1 sets or clears and a 0 does nothing.
    unsafe { write_volatile(register, bit) }
}

/// # Safety
/// The handler of the interrupt must be ready to run.
pub unsafe fn enable(irq: Irq) {
    set_bit_of(irq, ISER);
}

pub fn disable(irq: Irq) {
    set_bit_of(irq, ICER);
}

pub fn pend(irq: Irq) {
    set_bit_of(irq, ISPR);
}

pub fn unpend(irq: Irq) {
    set_bit_of(irq, ICPR);
}

pub fn set_priority(irq: Irq, priority: Priority) {
    // SAFETY: the priority byte of the interrupt.
    unsafe { write_volatile((IPR + u32::from(irq.0)) as *mut u8, (priority as u8) << 4) }
}

/// Runs `f` with the interrupts off.
#[inline]
pub fn critical<R>(f: impl FnOnce() -> R) -> R {
    let primask: u32;
    // SAFETY: reads the mask and turns the interrupts off; no memory is reordered across this.
    unsafe {
        asm!("mrs {}, PRIMASK", "cpsid i", out(reg) primask, options(nostack, preserves_flags))
    };
    let r = f();
    if primask & 1 == 0 {
        // SAFETY: they were on.
        unsafe { asm!("cpsie i", options(nostack, preserves_flags)) };
    }
    r
}

/// A value that is used only with the interrupts off.
pub struct CriticalCell<T>(T);

// SAFETY: `lock` gives the value with the interrupts off, and there is one core.
unsafe impl<T> Sync for CriticalCell<T> {}

impl<T> CriticalCell<T> {
    pub const fn new(value: T) -> Self {
        Self(value)
    }

    #[inline]
    pub fn lock<R>(&self, f: impl FnOnce(&T) -> R) -> R {
        critical(|| f(&self.0))
    }
}

pub fn interrupts_off() {
    // SAFETY: turns the interrupts off.
    unsafe { asm!("cpsid i", options(nostack, preserves_flags)) };
}

pub fn wfi() {
    // SAFETY: waits for an interrupt.
    unsafe { asm!("wfi", options(nomem, nostack, preserves_flags)) };
}

pub fn wfe() {
    // SAFETY: waits for an event.
    unsafe { asm!("wfe", options(nostack, preserves_flags)) };
}

pub fn sev() {
    // SAFETY: sets the event register.
    unsafe { asm!("sev", options(nostack, preserves_flags)) };
}

/// Passes at least `cycles` cycles of the core.
#[inline]
pub fn delay(cycles: u32) {
    // SAFETY: counts a register down.
    unsafe {
        asm!("1:", "subs {0}, #1", "bne 1b", inout(reg) 1 + cycles / 2 => _, options(nomem, nostack))
    };
}

/// The stack pointer.
pub fn stack_pointer() -> u32 {
    let sp: u32;
    // SAFETY: reads a register.
    unsafe { asm!("mrs {}, MSP", out(reg) sp, options(nomem, nostack, preserves_flags)) };
    sp
}

const SCB_ICSR: *mut u32 = 0xe000_ed04 as *mut u32;
const SCB_SCR: *mut u32 = 0xe000_ed10 as *mut u32;
const SYST_CSR: *mut u32 = 0xe000_e010 as *mut u32;

/// Turns off what could wake the core, and sleeps as deep as `PWR_CR` says. Does not return.
pub fn deep_sleep() -> ! {
    // SAFETY: registers of the core; nothing else runs from here on.
    unsafe {
        write_volatile(SYST_CSR, read_volatile(SYST_CSR) & !0b10);
        write_volatile(SCB_SCR, read_volatile(SCB_SCR) | 1 << 2);
    }
    loop {
        for n in 0..2 {
            // SAFETY: as above.
            unsafe {
                write_volatile((ICER + n * 4) as *mut u32, u32::MAX);
                write_volatile((ICPR + n * 4) as *mut u32, u32::MAX);
            }
        }
        // SysTick and PendSV.
        // SAFETY: as above.
        unsafe { write_volatile(SCB_ICSR, 1 << 25 | 1 << 27) };
        wfi();
    }
}
