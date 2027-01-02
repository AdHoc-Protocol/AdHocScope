//! `print!` and `println!` of the firmware modules: nothing on the device, standard error here with
//! `--verbose`. Declared with `#[macro_use]` before them.

use std::sync::atomic::{AtomicBool, Ordering};

static VERBOSE: AtomicBool = AtomicBool::new(false);

pub fn set_verbose(on: bool) {
    VERBOSE.store(on, Ordering::Relaxed);
}

pub fn verbose() -> bool {
    VERBOSE.load(Ordering::Relaxed)
}

macro_rules! print {
    ($($arg:tt)*) => {
        if $crate::console::verbose() {
            std::eprint!($($arg)*);
        }
    };
}

macro_rules! println {
    () => {
        if $crate::console::verbose() {
            std::eprintln!();
        }
    };
    ($($arg:tt)*) => {
        if $crate::console::verbose() {
            std::eprintln!($($arg)*);
        }
    };
}
