//! The bytes of the two packs that carry much of them, the samples of a capture and a row of the
//! screen. The sender moves its buffer into the pack, no copy of it, and gets it back here once the
//! pack is written; with the connection a pack still unwritten goes, and its buffer is freed.

use alloc::vec::Vec;
use core::cell::UnsafeCell;
use core::sync::atomic::{AtomicBool, AtomicU32, Ordering};

use crate::gen::hantek2xx2_link::actor0::start::on_serialize_d;

/// A buffer on its way back.
pub struct Returned {
    full: AtomicBool,
    buffer: UnsafeCell<Vec<u8>>,
}

// SAFETY: written only while `full` is false, read only while it is true.
unsafe impl Sync for Returned {}

impl Returned {
    const fn new() -> Self {
        Self {
            full: AtomicBool::new(false),
            buffer: UnsafeCell::new(Vec::new()),
        }
    }

    fn put(&self, buffer: Vec<u8>) {
        if !self.full.load(Ordering::Acquire) {
            // SAFETY: the reader leaves the cell alone while `full` is false.
            unsafe { *self.buffer.get() = buffer };
            self.full.store(true, Ordering::Release);
        }
    }

    /// The buffer that came back, if one did.
    pub fn take(&self) -> Option<Vec<u8>> {
        if !self.full.load(Ordering::Acquire) {
            return None;
        }
        // SAFETY: the writer leaves the cell alone while `full` is true.
        let buffer = unsafe { core::mem::take(&mut *self.buffer.get()) };
        self.full.store(false, Ordering::Release);
        Some(buffer)
    }
}

static WRITTEN: AtomicU32 = AtomicU32::new(0);

/// How many of these packs were written since the start.
pub fn written() -> u32 {
    WRITTEN.load(Ordering::Acquire)
}

fn came(back: &Returned, buffer: Vec<u8>) {
    back.put(buffer);
    WRITTEN.store(WRITTEN.load(Ordering::Relaxed).wrapping_add(1), Ordering::Release);
}

/// The samples of `Frame`.
pub static SAMPLES: Returned = Returned::new();
/// The pixels of `ScreenRow`.
pub static PIXELS: Returned = Returned::new();

/// Sets up what is done once for all the ports.
pub(crate) fn init() {
    on_serialize_d::Hantek2xx2_Frame.add(|pack, _, _, _| {
        if let Some(samples) = pack._samples.take() {
            came(&SAMPLES, samples);
        }
    });
    on_serialize_d::Hantek2xx2_ScreenRow.add(|pack, _, _| {
        if let Some(pixels) = pack._pixels.take() {
            came(&PIXELS, pixels);
        }
    });
}
