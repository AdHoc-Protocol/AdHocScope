//! In place of `src/rt/time.rs`: the same types over the clock of the computer, microseconds since
//! the start. The executor sleeps until the earliest deadline a `Timer` told it of.

use core::future::Future;
use core::ops::{Add, Sub};
use core::pin::Pin;
use core::sync::atomic::{AtomicU64, Ordering};
use core::task::{Context, Poll};
use std::sync::OnceLock;

static EPOCH: OnceLock<std::time::Instant> = OnceLock::new();
/// The earliest deadline of the last poll, `u64::MAX` for none.
static ALARM: AtomicU64 = AtomicU64::new(u64::MAX);

pub fn init() {
    let _ = EPOCH.set(std::time::Instant::now());
}

/// Nanoseconds since `init`, for the model.
pub fn now_nanos() -> u64 {
    EPOCH.get_or_init(std::time::Instant::now).elapsed().as_nanos() as u64
}

fn now_micros() -> u64 {
    now_nanos() / 1000
}

pub fn clear_alarm() {
    ALARM.store(u64::MAX, Ordering::Relaxed);
}

/// How long the executor may sleep.
pub fn until_alarm() -> Option<std::time::Duration> {
    let at = ALARM.load(Ordering::Relaxed);
    (at != u64::MAX).then(|| std::time::Duration::from_micros(at.saturating_sub(now_micros())))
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

    fn poll(self: Pin<&mut Self>, _cx: &mut Context<'_>) -> Poll<()> {
        if now_micros() >= self.0 {
            Poll::Ready(())
        } else {
            ALARM.fetch_min(self.0, Ordering::Relaxed);
            Poll::Pending
        }
    }
}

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
