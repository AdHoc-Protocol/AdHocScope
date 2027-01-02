//! In place of `src/heap.rs`: what is free of the device's 9 KB, by what the firmware thread holds.
//! A computer of 64 bits holds more than the device for the same, so this is an upper bound.

use std::sync::atomic::Ordering;

use crate::count;

const SIZE: i64 = 9 * 1024;

pub fn state() -> (u32, u32) {
    let free = (SIZE - count::LIVE.load(Ordering::Relaxed)).clamp(0, SIZE);
    let low = (SIZE - count::PEAK.load(Ordering::Relaxed)).clamp(0, SIZE);
    (free as u32, low as u32)
}
