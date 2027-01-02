//! The counting allocator: every allocation of the firmware thread, which is the firmware modules
//! and the AdHoc runtime. The threads of the network and the model's own buffers, made at start, are
//! not counted.

use std::alloc::{GlobalAlloc, Layout, System};
use std::cell::Cell;
use std::sync::atomic::{AtomicI64, AtomicU64, Ordering};

pub static ALLOCATIONS: AtomicU64 = AtomicU64::new(0);
pub static ALLOCATED: AtomicU64 = AtomicU64::new(0);
/// Below zero if a block taken before counting began was given back by the firmware thread.
pub static LIVE: AtomicI64 = AtomicI64::new(0);
pub static PEAK: AtomicI64 = AtomicI64::new(0);

thread_local! {
    static FIRMWARE: Cell<bool> = const { Cell::new(false) };
}

/// From now on the allocations of this thread are the firmware's.
pub fn firmware_thread() {
    FIRMWARE.set(true);
}

/// Runs `f` without counting: for what the model itself needs.
pub fn uncounted<R>(f: impl FnOnce() -> R) -> R {
    let was = FIRMWARE.replace(false);
    let r = f();
    FIRMWARE.set(was);
    r
}

fn counted() -> bool {
    FIRMWARE.try_with(Cell::get).unwrap_or(false)
}

fn took(size: usize) {
    ALLOCATIONS.fetch_add(1, Ordering::Relaxed);
    ALLOCATED.fetch_add(size as u64, Ordering::Relaxed);
    let live = LIVE.fetch_add(size as i64, Ordering::Relaxed) + size as i64;
    PEAK.fetch_max(live, Ordering::Relaxed);
}

fn gave(size: usize) {
    LIVE.fetch_sub(size as i64, Ordering::Relaxed);
}

pub struct Count;

// SAFETY: everything goes to `System`.
unsafe impl GlobalAlloc for Count {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        if counted() {
            took(layout.size());
        }
        unsafe { System.alloc(layout) }
    }

    unsafe fn dealloc(&self, ptr: *mut u8, layout: Layout) {
        if counted() {
            gave(layout.size());
        }
        unsafe { System.dealloc(ptr, layout) }
    }

    unsafe fn realloc(&self, ptr: *mut u8, layout: Layout, new_size: usize) -> *mut u8 {
        if counted() {
            gave(layout.size());
            took(new_size);
        }
        unsafe { System.realloc(ptr, layout, new_size) }
    }
}
