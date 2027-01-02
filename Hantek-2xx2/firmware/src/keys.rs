//! The key matrix. See `docs/keys.md`.
//!
//! 5 rows by 4 columns. A row is driven low, and a column with a pull-up
//! reads low where a key of that row is down. Scanned every 20 ms, and a
//! key counts as down or up once three scans in a row agree, both as in
//! the stock firmware.
//!
//! Two things are not as there. The rows are open drain, so that two keys
//! of one column do not short a row that is low to one that is high. And
//! every key is followed by itself, where the stock firmware sees a key
//! only while it is the only one down.
//!
//! The task runs in the executor of `usb`, above the main one. In the
//! main one every wait of a scan took as long as a strip of the screen
//! or a read of a capture, three scans took longer than a short press,
//! and the press was not seen (seen on a device, with a redraw every
//! 33 ms).

use crate::hw::gpio::{self, Input, OutputOpenDrain, Pin, Pull, Speed};
use crate::rt::time::{Duration, Ticker, Timer};

use crate::buzzer;
use crate::ui::{self, EVENTS, Event};

const ROWS: usize = 5;
const COLUMNS: usize = 4;

const SCAN: Duration = Duration::from_millis(20);
/// Between driving a row and reading the columns, and after letting it
/// go: the columns rise through a pull-up of some 40 kOhm only.
const SETTLE: Duration = Duration::from_micros(100);

/// Names of the pins, for the messages.
const ROW_PINS: [&str; ROWS] = ["PD13", "PD12", "PC3", "PB14", "PB13"];
const COLUMN_PINS: [&str; COLUMNS] = ["PB6", "PB5", "PC6", "PB12"];

/// By the code of the stock firmware less one: row * 4 + column.
const NAMES: [&str; ROWS * COLUMNS] = [
    "F4", "F3", "F2", "F1", //
    "Menu", "AWG", "DMM", "Scope", //
    "Enter", "Up", "Left", "Multi", //
    "Auto", "Right", "Down", "Trig", //
    "Run/Stop", "Time", "Channel", "(none)",
];

/// The name of a key, by its number: row * 4 + column.
pub fn name(key: u8) -> &'static str {
    NAMES.get(key as usize).copied().unwrap_or("?")
}

/// The rows PD13, PD12, PC3, PB14, PB13 and the columns PB6, PB5, PC6, PB12.
const ROW_PIN: [Pin; ROWS] = [gpio::PD13, gpio::PD12, gpio::PC3, gpio::PB14, gpio::PB13];
const COLUMN_PIN: [Pin; COLUMNS] = [gpio::PB6, gpio::PB5, gpio::PC6, gpio::PB12];

/// One scan: a bit for every key that is down, bit row * 4 + column.
async fn scan(rows: &mut [OutputOpenDrain; ROWS], columns: &[Input]) -> u32 {
    let mut keys = 0;
    for (r, row) in rows.iter_mut().enumerate() {
        row.set_low();
        Timer::after(SETTLE).await;
        for (c, column) in columns.iter().enumerate() {
            if column.is_low() {
                keys |= 1 << (r * COLUMNS + c);
            }
        }
        row.set_high();
        Timer::after(SETTLE).await;
    }
    keys
}

/// Scans the keys and prints every one that goes down or up.
pub async fn task() {
    let mut rows = ROW_PIN.map(|pin| OutputOpenDrain::new(pin, true, Speed::Low));
    let columns = COLUMN_PIN.map(|pin| Input::new(pin, Pull::Up));

    let mut ticker = Ticker::every(SCAN);
    let mut last = [0u32; 3];
    let mut down = 0u32;

    loop {
        ticker.next().await;
        last = [last[1], last[2], scan(&mut rows, &columns).await];

        // Down where all three scans say so, up where none does, and as
        // it was where they differ.
        let all = last[0] & last[1] & last[2];
        let any = last[0] | last[1] | last[2];
        let now = (down | all) & any;

        let changed = now ^ down;
        down = now;
        for n in 0..ROWS * COLUMNS {
            if changed & 1 << n != 0 {
                println!(
                    "key {} {}: code {}, row {} ({}), column {} ({}); down = {:#07x}",
                    NAMES[n],
                    if now & 1 << n != 0 { "down" } else { "up" },
                    n + 1,
                    n / COLUMNS,
                    ROW_PINS[n / COLUMNS],
                    n % COLUMNS,
                    COLUMN_PINS[n % COLUMNS],
                    now,
                );
                // While a client watches the screen is off, see `ui::remote`:
                // a key brings it back and does nothing else. A key that goes
                // up is told always: one that was held then would go on
                // repeating.
                if ui::remote() && now & 1 << n != 0 {
                    ui::take_back();
                    continue;
                }
                if now & 1 << n != 0 {
                    buzzer::beep();
                }
                EVENTS
                    .send(Event::Key {
                        key: n as u8,
                        down: now & 1 << n != 0,
                    })
                    .await;
            }
        }
    }
}
