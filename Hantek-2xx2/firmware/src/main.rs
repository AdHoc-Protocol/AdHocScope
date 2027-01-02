//! Open firmware for the Hantek 2C42, 2C72, 2D42 and 2D72.
//!
//! Started by Hantek's bootloader at `0x08005000`, see `link.x` and
//! `docs/bootloader.md`. What is known of the hardware is in `docs/`.
//!
//! No code from outside but `core`, `alloc`, `compiler_builtins` and the
//! AdHoc runtime: see `hw` and `rt`.

#![no_std]
#![no_main]

extern crate alloc;

#[macro_use]
mod console;

mod awg;
mod battery;
mod buzzer;
mod calibration;
mod cursors;
mod dmm;
mod fft;
mod fpga;
mod gfx;
mod heap;
mod hw;
mod keys;
mod lcd;
mod link;
mod mcu;
mod measure;
mod power;
mod record;
mod rt;
mod stack;
mod storage;
mod timebase;
mod ufm;
mod ui;
mod usb;
mod usb_device;
mod usb_driver;

use core::pin::pin;

use hw::gpio::{self, Output, Speed};
use rt::futures::join;

/// The version of the firmware, from `git describe`: see `build.rs`.
pub const VERSION: &str = env!("FW_VERSION");

#[unsafe(no_mangle)]
extern "C" fn main() -> ! {
    stack::paint();
    hw::start::clocks();
    rt::time::init();

    // Keeps the supply of the board on.
    let _supply = Output::new(gpio::PE1, true, Speed::Low);

    // Chip select of the FPGA's configuration port, low active, which can
    // erase the FPGA for good: see "Read this first" in `docs/README.md`.
    // Set high here, before anything else, and given to `ufm::Port`,
    // which can only read the calibration with it. The other chip
    // select, PA4, is set high too until `fpga::task` takes both,
    // further down.
    let fpga_config = ufm::Port::new(Output::new(gpio::PB4, true, Speed::VeryHigh));
    let fpga_cs = Output::new(gpio::PA4, true, Speed::VeryHigh);

    let mcu = mcu::detect();
    let reset = power::take_reset_cause();

    storage::init();
    if let Some(saved) = storage::settings() {
        buzzer::set_sound(saved.sound);
    }

    // The futures of the executors live in the frame of `main`, which does
    // not return.
    let power_task = pin!(power::task());
    // Above the main executor: the USB and the key scan, which a redraw or
    // a read of a capture would hold up.
    let above = pin!(async {
        join(usb::task(), keys::task()).await;
    });
    // SAFETY: both futures stay here for as long as the program runs.
    unsafe {
        power::start(power_task);
        usb::start(above);
    }

    let main_task = pin!(async {
        join(
            join(battery::task(mcu.kind), power::off_task()),
            join(
                buzzer::task(),
                join(link::task(mcu, reset), async {
                    let lcd = lcd::Lcd::new().await;
                    let fpga = fpga::task(fpga::Pins {
                        cs: fpga_cs,
                        config: fpga_config,
                        led_run: Output::new(gpio::PE5, false, Speed::Low),
                        led_stop: Output::new(gpio::PE3, true, Speed::Low),
                    });
                    // After the LCD, whose timer has the wave of the
                    // multimeter.
                    join(fpga, join(dmm::task(), ui::run(lcd, mcu))).await;
                }),
            ),
        )
        .await;
    });
    rt::run(main_task)
}
