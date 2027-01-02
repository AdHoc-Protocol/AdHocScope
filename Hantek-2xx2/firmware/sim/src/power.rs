//! In place of `src/power.rs`: turning off ends the process.

#[derive(Clone, Copy)]
pub enum Reset {
    PowerOn,
    Pin,
    Software,
    Watchdog,
    LowPower,
    Unknown,
}

pub fn take_reset_cause() -> Reset {
    Reset::PowerOn
}

pub fn off() -> ! {
    std::println!("sim: the device turned off");
    std::process::exit(0);
}
