//! The virtual oscilloscope. The firmware itself - `link`, `usb`, `fpga`, `ui`, `dmm`, `storage`,
//! `record`, `measure`, `fft` and the rest, compiled from `../src` - on a computer, with the lowest
//! layer replaced:
//!
//! | firmware | here |
//! |---|---|
//! | `hw` (registers, pins, SPI, PWM) | `hw/`: pins and SPI go to `model`, registers are a table |
//! | `rt::time`, the executor | `rt/`: the clock of the computer, one thread |
//! | `lcd` (ILI9341 over FSMC) | `lcd.rs`: a picture in memory |
//! | `usb_driver`, `usb_device` | a TCP connection in place of the CDC port |
//! | FPGA, its UFM, the multimeter chip | `model/`: answers SPI frames and USART bytes |
//! | `power`, `mcu`, `stack`, `heap`, `battery` | stubs |
//!
//! `sim [--listen host:port] [--no-generator] [--short] [--line KB] [--verbose]`. `SIGUSR1` presses `Run/Stop`. One console at a time; closing
//! the connection is DTR going low. `stats` on standard input prints the counters, which are also
//! printed when a console goes.

// The firmware's modules are compiled as they are: what only the device uses is dead here.
#![allow(dead_code, unused_imports, clippy::all)]

extern crate alloc;

mod count;
mod flash;
mod model;
mod net;
mod stats;

mod battery;
mod heap;
mod hw;
mod lcd;
mod mcu;
mod power;
mod rt;
mod stack;
mod usb_device;
mod usb_driver;
// Its `println!` is what the modules below see.
#[macro_use]
mod console;

#[path = "../../src/awg.rs"]
mod awg;
#[path = "../../src/buzzer.rs"]
mod buzzer;
#[path = "../../src/calibration.rs"]
mod calibration;
#[path = "../../src/cursors.rs"]
mod cursors;
#[path = "../../src/dmm.rs"]
mod dmm;
#[path = "../../src/fft.rs"]
mod fft;
#[path = "../../src/fpga.rs"]
mod fpga;
#[path = "../../src/gfx.rs"]
mod gfx;
#[path = "../../src/keys.rs"]
mod keys;
#[path = "../../src/link.rs"]
mod link;
#[path = "../../src/measure.rs"]
mod measure;
#[path = "../../src/record.rs"]
mod record;
#[path = "../../src/storage.rs"]
mod storage;
#[path = "../../src/timebase.rs"]
mod timebase;
#[path = "../../src/ufm.rs"]
mod ufm;
#[path = "../../src/ui/mod.rs"]
mod ui;
#[path = "../../src/usb.rs"]
mod usb;

use core::pin::pin;

use hw::gpio::{self, Output, Speed};
use rt::futures::join;

pub const VERSION: &str = env!("FW_VERSION");

#[global_allocator]
static ALLOCATOR: count::Count = count::Count;

struct Args {
    listen: String,
    model: model::Config,
}

fn arguments() -> Args {
    let mut args = Args {
        listen: "127.0.0.1:5560".into(),
        model: model::Config {
            generator: true,
            short: false,
        },
    };
    let mut given = std::env::args().skip(1);
    while let Some(arg) = given.next() {
        match arg.as_str() {
            "--listen" => args.listen = given.next().expect("--listen host:port"),
            "--no-generator" => args.model.generator = false,
            "--short" => args.model.short = true,
            "--line" => {
                let kb = given.next().and_then(|v| v.parse().ok()).expect("--line KB");
                usb_driver::LINE_KB.store(kb, core::sync::atomic::Ordering::Relaxed);
            }
            "--verbose" => console::set_verbose(true),
            other => {
                std::eprintln!("sim: unknown argument {other}");
                std::eprintln!("sim [--listen host:port] [--no-generator] [--short] [--line KB] [--verbose]");
                std::process::exit(2);
            }
        }
    }
    args
}

fn main() {
    let args = arguments();
    flash::map();
    model::init(args.model);
    let at = net::listen(&args.listen);
    std::println!(
        "sim: listening on {at}, {} generator, inputs {}",
        if args.model.generator { "with" } else { "without" },
        if args.model.short { "shorted" } else { "with signals" }
    );
    stats::commands();

    // From here on the thread is the firmware: its allocations are counted.
    count::firmware_thread();
    firmware();
}

/// As `main` of the firmware, `src/main.rs`.
fn firmware() -> ! {
    stack::paint();
    rt::time::init();

    let _supply = Output::new(gpio::PE1, true, Speed::Low);
    let fpga_config = ufm::Port::new(Output::new(gpio::PB4, true, Speed::VeryHigh));
    let fpga_cs = Output::new(gpio::PA4, true, Speed::VeryHigh);

    let mcu = mcu::detect();
    let reset = power::take_reset_cause();

    storage::init();
    if let Some(saved) = storage::settings() {
        buzzer::set_sound(saved.sound);
    }

    let above = async { join(usb::task(), keys::task()).await };

    let main_task = async {
        join(
            battery::task(mcu.kind),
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
                    join(fpga, join(dmm::task(), ui::run(lcd, mcu))).await;
                }),
            ),
        )
        .await;
    };

    // The device runs `above` in an interrupt of its own; here all share one executor.
    let all = pin!(async {
        join(above, join(main_task, model::meter::chip())).await;
    });
    rt::run(all, stats::after_poll)
}
