//! In place of `src/battery.rs`: a battery on external power whose reading moves a little, as a
//! real one does, so that a subscription to the health gets packs.

use core::cell::Cell;

use crate::mcu::Kind;
use crate::rt::sync::Mutex;
use crate::rt::time::{Duration, Ticker};
use crate::ui::{EVENTS, Event};

pub const EMPTY_NOTICE: Duration = Duration::from_secs(3);

/// The last reading: mV, external power, charging.
pub static HEALTH: Mutex<Cell<(u32, bool, bool)>> = Mutex::new(Cell::new((0, false, false)));

pub async fn task(_kind: Kind) {
    let mut ticker = Ticker::every(Duration::from_secs(1));
    let mut n = 0u32;
    loop {
        let state = (4050 + n % 3, true, true);
        HEALTH.lock(|h| h.set(state));
        if n % 10 == 0 {
            let _ = EVENTS.try_send(Event::Battery {
                mv: state.0,
                external: state.1,
                charging: state.2,
            });
        }
        n += 1;
        ticker.next().await;
    }
}
