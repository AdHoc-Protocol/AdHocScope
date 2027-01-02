//! The firmware prints nothing: a device in the field has no probe on PA9, and what a program needs
//! to know it gets as numbers in packs (`Diagnostics`). `print!` and `println!` only check their
//! arguments and leave no code.

#[macro_export]
macro_rules! print {
    ($($arg:tt)*) => {
        if false {
            let _ = format_args!($($arg)*);
        }
    };
}

#[macro_export]
macro_rules! println {
    () => {};
    ($($arg:tt)*) => {
        $crate::print!($($arg)*)
    };
}
