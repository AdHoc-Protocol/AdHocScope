//! Time in microseconds since the start, from TIM2: the counter is 16 bits wide, the interrupt of
//! its overflow counts the rest. A `Timer` that waits tells its deadline each time it is polled;
//! the compare of channel 1 wakes the executors whose earliest deadline has passed.

use core::cell::Cell;
use core::future::Future;
use core::ops::{Add, Sub};
use core::pin::Pin;
use core::sync::atomic::{AtomicU32, Ordering};
use core::task::{Context, Poll};

use crate::hw::{self, CriticalCell, Irq, Priority, pac};

/// Overflows of the counter.
static OVERFLOWS: AtomicU32 = AtomicU32::new(0);
/// The earliest deadline of each executor, `u64::MAX` for none.
static ALARMS: CriticalCell<Cell<[u64; super::COUNT]>> =
    CriticalCell::new(Cell::new([u64::MAX; super::COUNT]));

/// Starts TIM2 at 1 MHz.
pub fn init() {
    let rcc = pac::RCC;
    rcc.apb1enr().modify(|w| w.set_tim2en(true));
    let timer = pac::TIM2;
    // APB1 runs at half the clock, its timers at twice APB1: 72 MHz.
    timer.psc().write_value(72 - 1);
    timer.arr().write_value(0xffff);
    // Takes the prescaler at once, and sets the flag of an update with it.
    timer.egr().write_value(1);
    timer.sr().write_value(0);
    // The overflow and the compare of channel 1.
    timer.dier().write_value(0b11);
    timer.cr1().write_value(1);
    hw::set_priority(Irq::TIM2, Priority::P5);
    // SAFETY: the handler below is all that runs in it.
    unsafe { hw::enable(Irq::TIM2) };
}

fn now_micros() -> u64 {
    hw::critical(|| {
        let timer = pac::TIM2;
        let mut high = OVERFLOWS.load(Ordering::Relaxed);
        let mut low = timer.cnt().read();
        // An overflow whose interrupt has not run yet.
        if timer.sr().read() & 1 != 0 {
            high = high.wrapping_add(1);
            low = timer.cnt().read();
        }
        u64::from(high) << 16 | u64::from(low & 0xffff)
    })
}

/// Sets the compare to the earliest deadline, if it is within one round of the counter; the
/// overflow looks again otherwise. With interrupts off.
fn arm(alarms: [u64; super::COUNT]) {
    let earliest = alarms[0].min(alarms[1]).min(alarms[2]);
    let now = now_micros();
    if earliest <= now {
        hw::pend(Irq::TIM2);
    } else if earliest - now < 0x1_0000 {
        let timer = pac::TIM2;
        timer.ccr1().write_value(earliest as u32 & 0xffff);
        // The counter may have passed it meanwhile.
        if now_micros() >= earliest {
            hw::pend(Irq::TIM2);
        }
    }
}

/// Has executor `n` polled again at `deadline`.
fn alarm(n: usize, deadline: u64) {
    ALARMS.lock(|cell| {
        let mut alarms = cell.get();
        if deadline < alarms[n] {
            alarms[n] = deadline;
            cell.set(alarms);
            arm(alarms);
        }
    });
}

#[unsafe(no_mangle)]
extern "C" fn TIM2_IRQ() {
    let timer = pac::TIM2;
    let status = timer.sr().read();
    // A flag is cleared by 0 and left by 1.
    timer.sr().write_value(!status & 0x1f);
    if status & 1 != 0 {
        OVERFLOWS.fetch_add(1, Ordering::Relaxed);
    }
    ALARMS.lock(|cell| {
        let mut alarms = cell.get();
        let now = now_micros();
        for (n, alarm) in alarms.iter_mut().enumerate() {
            if *alarm <= now {
                *alarm = u64::MAX;
                super::wake(n);
            }
        }
        cell.set(alarms);
        arm(alarms);
    });
}

#[derive(Clone, Copy, PartialEq, Eq, PartialOrd, Ord, Debug)]
pub struct Duration(u64);

impl Duration {
    pub const fn from_secs(secs: u64) -> Self {
        Self(secs * 1_000_000)
    }

    pub const fn from_millis(millis: u64) -> Self {
        Self(millis * 1_000)
    }

    pub const fn from_micros(micros: u64) -> Self {
        Self(micros)
    }

    pub const fn as_millis(&self) -> u64 {
        self.0 / 1_000
    }

    pub const fn as_micros(&self) -> u64 {
        self.0
    }

    pub fn checked_sub(self, other: Self) -> Option<Self> {
        self.0.checked_sub(other.0).map(Self)
    }
}

impl core::ops::AddAssign for Duration {
    fn add_assign(&mut self, other: Duration) {
        *self = *self + other;
    }
}

impl Add for Duration {
    type Output = Self;
    fn add(self, other: Self) -> Self {
        Self(self.0.saturating_add(other.0))
    }
}

impl Sub for Duration {
    type Output = Self;
    fn sub(self, other: Self) -> Self {
        Self(self.0.saturating_sub(other.0))
    }
}

impl core::ops::Mul<u32> for Duration {
    type Output = Self;
    fn mul(self, n: u32) -> Self {
        Self(self.0 * u64::from(n))
    }
}

impl core::ops::Div<u32> for Duration {
    type Output = Self;
    fn div(self, n: u32) -> Self {
        Self(self.0 / u64::from(n))
    }
}

#[derive(Clone, Copy, PartialEq, Eq, PartialOrd, Ord, Debug)]
pub struct Instant(u64);

impl Instant {
    pub fn now() -> Self {
        Self(now_micros())
    }

    pub const fn as_micros(&self) -> u64 {
        self.0
    }

    pub fn elapsed(&self) -> Duration {
        Duration(now_micros().saturating_sub(self.0))
    }

    pub fn duration_since(&self, earlier: Self) -> Duration {
        Duration(self.0.saturating_sub(earlier.0))
    }
}

impl Add<Duration> for Instant {
    type Output = Self;
    fn add(self, d: Duration) -> Self {
        Self(self.0.saturating_add(d.0))
    }
}

impl Sub<Duration> for Instant {
    type Output = Self;
    fn sub(self, d: Duration) -> Self {
        Self(self.0.saturating_sub(d.0))
    }
}

impl Sub for Instant {
    type Output = Duration;
    fn sub(self, other: Self) -> Duration {
        self.duration_since(other)
    }
}

/// Ready at its deadline.
#[must_use]
pub struct Timer(u64);

impl Timer {
    pub fn at(at: Instant) -> Self {
        Self(at.0)
    }

    pub fn after(d: Duration) -> Self {
        Self(now_micros().saturating_add(d.0))
    }

    pub fn after_micros(micros: u64) -> Self {
        Self::after(Duration::from_micros(micros))
    }

    pub fn after_millis(millis: u64) -> Self {
        Self::after(Duration::from_millis(millis))
    }
}

impl Future for Timer {
    type Output = ();

    fn poll(self: Pin<&mut Self>, cx: &mut Context<'_>) -> Poll<()> {
        if now_micros() >= self.0 {
            Poll::Ready(())
        } else {
            alarm(super::executor_of(cx), self.0);
            Poll::Pending
        }
    }
}

/// A beat of `period`, from when it was made. A beat that was missed comes at once, one after the
/// other.
pub struct Ticker {
    next: u64,
    period: u64,
}

impl Ticker {
    pub fn every(period: Duration) -> Self {
        Self {
            next: now_micros() + period.0,
            period: period.0,
        }
    }

    pub async fn next(&mut self) {
        Timer(self.next).await;
        self.next += self.period;
    }
}
