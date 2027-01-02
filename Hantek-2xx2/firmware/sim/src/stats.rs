//! What a console got and what it cost: packs of samples and rows of the screen sent, frames per
//! second, allocations of the firmware per pack. Printed when the console goes, and on `stats` from
//! standard input.
//!
//! A pack of samples is one `Frame`, one channel of a capture; a row is one `ScreenRow`. Both are
//! counted by `frame::written`, which counts them once they are written.

use std::io::BufRead;
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicU32, AtomicU64, Ordering::Relaxed};
use std::time::Instant;

use hantek_link::frame;

use crate::{count, fpga, lcd};

/// The counters at a moment.
#[derive(Clone, Copy)]
struct Mark {
    at: Instant,
    released: u32,
    rows: u32,
    allocations: u64,
    bytes: u64,
    captures: u32,
    sent: u64,
}

impl Mark {
    fn now() -> Self {
        Self {
            at: Instant::now(),
            released: frame::written(),
            rows: lcd::ROWS_READ.load(Relaxed),
            allocations: count::ALLOCATIONS.load(Relaxed),
            bytes: count::ALLOCATED.load(Relaxed),
            captures: fpga::COUNTERS.lock(|c| c.get()).captures,
            sent: crate::net::SENT.load(Relaxed),
        }
    }
}

/// Of the console that is connected: when it came, and the counters at the first and at the last
/// pack of samples it was sent.
struct Session {
    number: u32,
    began: Mark,
    first: Option<Mark>,
    last: Option<Mark>,
}

static SESSION: Mutex<Option<Session>> = Mutex::new(None);
static SESSIONS: AtomicU32 = AtomicU32::new(0);
static SEEN: AtomicU32 = AtomicU32::new(0);
static ASKED: AtomicBool = AtomicBool::new(false);
static POLLS: AtomicU64 = AtomicU64::new(0);

/// A console came.
pub fn opened() {
    let number = SESSIONS.fetch_add(1, Relaxed) + 1;
    *SESSION.lock().unwrap() = Some(Session {
        number,
        began: Mark::now(),
        first: None,
        last: None,
    });
}

/// It went.
pub fn closed() {
    if let Some(session) = SESSION.lock().unwrap().take() {
        report(&session, "gone");
    }
}

/// After every poll of the firmware.
pub fn after_poll() {
    POLLS.fetch_add(1, Relaxed);
    let released = frame::written();
    if released != SEEN.load(Relaxed) {
        SEEN.store(released, Relaxed);
        if let Some(session) = SESSION.lock().unwrap().as_mut() {
            let now = Mark::now();
            // Rows of the screen are not captures: they do not start the measure of the packs.
            if now.released - session.began.released > now.rows - session.began.rows {
                session.first.get_or_insert(now);
                session.last = Some(now);
            }
        }
    }
    if ASKED.swap(false, Relaxed) {
        match SESSION.lock().unwrap().as_ref() {
            Some(session) => report(session, "connected"),
            None => std::println!("stats: no console, {} so far", SESSIONS.load(Relaxed)),
        }
    }
}

fn report(session: &Session, state: &str) {
    count::uncounted(|| {
        let now = Mark::now();
        let began = &session.began;
        let seconds = (now.at - began.at).as_secs_f64();
        let rows = now.rows - began.rows;
        let packs = now.released - began.released - rows;
        std::println!(
            "stats: console {} {state} after {seconds:.1} s: {packs} sample packs, {rows} screen rows, {} captures read, {} bytes sent, {} allocations ({} bytes), heap live {} peak {}",
            session.number,
            now.captures - began.captures,
            now.sent - began.sent,
            now.allocations - began.allocations,
            now.bytes - began.bytes,
            count::LIVE.load(Relaxed),
            count::PEAK.load(Relaxed),
        );
        // From the first pack to the last: the rate while they came, and what each cost.
        if let (Some(first), Some(last)) = (session.first, session.last) {
            let time = (last.at - first.at).as_secs_f64();
            let packs = last.released - first.released - (last.rows - first.rows);
            if packs > 0 && time > 0.0 {
                std::println!(
                    "stats: console {}: {:.1} sample packs/s over {time:.1} s, {:.3} allocations per sample pack, {:.1} bytes of them",
                    session.number,
                    f64::from(packs) / time,
                    (last.allocations - first.allocations) as f64 / f64::from(packs),
                    (last.bytes - first.bytes) as f64 / f64::from(packs),
                );
            }
        }
    });
}

/// Reads `stats` from standard input, if there is one.
pub fn commands() {
    std::thread::spawn(|| {
        for line in std::io::stdin().lock().lines() {
            match line.as_deref() {
                Ok("stats") => {
                    ASKED.store(true, Relaxed);
                    crate::net::kick();
                }
                Ok(_) => std::println!("sim: the one command is `stats`"),
                Err(_) => return,
            }
        }
    });
}
