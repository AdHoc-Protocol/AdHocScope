//! The connection to the viewer over any stream of bytes, and the commands that come on it. The
//! stream is plain: packs (id, headers, body) back to back, with nothing around them. So a `Port`
//! serves one session: its owner makes a new one when the next starts, and drops it at once when
//! `feed` refuses a byte, for nobody can find the next pack in a stream that was lost once.
//!
//! The one who owns a `Port` calls it from one context at a time: the runtime takes no lock against
//! interrupts. Feed it what came byte by byte and look for a command after each byte: a command
//! that was not taken before the next one is whole is lost.

use core::sync::atomic::{AtomicBool, Ordering};

use alloc::boxed::Box;
use alloc::sync::Arc;

use crate::gen::__::*;
use crate::gen::hantek2xx2_link::{self as link, Connection, connection, receiver};
use crate::lib::adhoc::connection::external::External;
use crate::lib::adhoc::connection::receiver::{EventsHandler, Receiver, RxState};
use crate::lib::adhoc::connection::transmitter::Transmitter;
use crate::lib::adhoc::{BytesDst, BytesSrc};

/// The byte an instrument starts a session with: which instrument it is.
pub const MUX_ID: u8 = Connection::MUX_ID;

/// Room for bytes taken from the serializer and not given yet. A value that does not fit into the
/// rest of a buffer waits for the next one, so the serializer is given a whole buffer of its own.
const STAGE: usize = 64;

/// A command of the viewer.
pub enum Command {
    GetState,
    AutoSet,
    ForceTrigger,
    ZeroCalibrate,
    ZeroClear,
    ReadZeroInterleave,
    ResetSettings,
    PressKey { key: Hantek2xx2_Key, hold_ms: u16 },
    ResetStatistics,
    ReadScreen,
    GetDiagnostics,
    Vertical(Hantek2xx2_Vertical),
    Horizontal(Hantek2xx2_Horizontal),
    Trigger(Hantek2xx2_Trigger),
    Spectrum(Hantek2xx2_Spectrum),
    Generator(Hantek2xx2_Generator),
    /// Boxed: a period is larger than all the other commands together.
    WaveTable(Box<Hantek2xx2_WaveTable>),
    Meter(Hantek2xx2_Meter),
    Panel(Hantek2xx2_Panel),
    Subscription(Hantek2xx2_Subscription),
}

/// The one command that came and was not taken yet.
struct Mailbox {
    full: AtomicBool,
    command: core::cell::UnsafeCell<Option<Command>>,
}

// SAFETY: written only while `full` is false, read only while it is true.
unsafe impl Sync for Mailbox {}

static MAILBOX: Mailbox = Mailbox {
    full: AtomicBool::new(false),
    command: core::cell::UnsafeCell::new(None),
};

fn put(command: Command) {
    if !MAILBOX.full.load(Ordering::Acquire) {
        // SAFETY: the reader leaves the cell alone while `full` is false.
        unsafe { *MAILBOX.command.get() = Some(command) };
        MAILBOX.full.store(true, Ordering::Release);
    }
}

/// Whether a command waits to be taken.
pub fn waiting() -> bool {
    MAILBOX.full.load(Ordering::Acquire)
}

pub fn take() -> Option<Command> {
    if !MAILBOX.full.load(Ordering::Acquire) {
        return None;
    }
    // SAFETY: the writer leaves the cell alone while `full` is true.
    let command = unsafe { (*MAILBOX.command.get()).take() };
    MAILBOX.full.store(false, Ordering::Release);
    command
}

struct Hear;

impl EventsHandler<receiver::Pack> for Hear {
    fn on_received(&self, _st: &mut RxState, pack: &receiver::Pack) {
        use receiver::Pack;
        put(match pack {
            Pack::GetState(_) => Command::GetState,
            Pack::AutoSet(_) => Command::AutoSet,
            Pack::ForceTrigger(_) => Command::ForceTrigger,
            Pack::Hantek2xx2_ZeroCalibrate(_) => Command::ZeroCalibrate,
            Pack::Hantek2xx2_ZeroClear(_) => Command::ZeroClear,
            Pack::Hantek2xx2_ReadZeroInterleave(_) => Command::ReadZeroInterleave,
            Pack::ResetSettings(_) => Command::ResetSettings,
            Pack::Hantek2xx2_PressKey(p) => Command::PressKey {
                key: p.key(),
                hold_ms: p.hold_ms(),
            },
            Pack::ResetStatistics(_) => Command::ResetStatistics,
            Pack::ReadScreen(_) => Command::ReadScreen,
            Pack::Hantek2xx2_GetDiagnostics(_) => Command::GetDiagnostics,
            Pack::Hantek2xx2_Vertical(p) => Command::Vertical(*p),
            Pack::Hantek2xx2_Horizontal(p) => Command::Horizontal(*p),
            Pack::Hantek2xx2_Trigger(p) => Command::Trigger(*p),
            Pack::Hantek2xx2_Spectrum(p) => Command::Spectrum(*p),
            Pack::Hantek2xx2_Meter(p) => Command::Meter(*p),
            Pack::Hantek2xx2_Panel(p) => Command::Panel(*p),
            Pack::Hantek2xx2_Subscription(p) => Command::Subscription(*p),
            // The groups that are not numbers come in a place of the receiver, which a handler
            // of the actor gets: `generator` and `wave_table` below.
            _ => return,
        });
    }
}

fn generator(pack: &mut Hantek2xx2_Generator, _: &Connection, _: &link::Actor0) {
    put(Command::Generator(pack.clone()));
}

fn wave_table(pack: &mut Hantek2xx2_WaveTable, _: &Connection, _: &link::Actor0) {
    put(Command::WaveTable(Box::new(pack.clone())));
}

/// The transport, as the runtime sees it: it only has to be told that there is something to send.
struct Wire {
    wake: fn(),
    broken: AtomicBool,
}

impl External for Wire {
    fn is_open(&self) -> bool {
        true
    }
    fn wake_transmit(&self) {
        (self.wake)()
    }
    fn receive_timeout(&self) -> i32 {
        0
    }
    fn set_receive_timeout(&self, _ms: i32) {}
    fn transmit_timeout(&self) -> i32 {
        0
    }
    fn set_transmit_timeout(&self, _ms: i32) {}
    fn abort(&self) {
        self.broken.store(true, Ordering::Relaxed);
    }
}

pub struct Port {
    connection: Arc<Connection>,
    wire: Arc<Wire>,
    receiver: Receiver<connection::Receiver>,
    transmitter: Transmitter<Connection>,
    /// Bytes of packs not yet taken by `read`: `from..to`.
    stage: [u8; STAGE],
    from: u8,
    to: u8,
}

/// Sets up what is done once for all the ports.
pub fn init() {
    link::actor0::start::on_receive_d::Hantek2xx2_Generator.add(generator);
    link::actor0::start::on_receive_d::Hantek2xx2_WaveTable.add(wave_table);
    crate::frame::init();
}

impl Port {
    /// A port with nothing received and nothing to send. `wake` is called when a pack is queued.
    pub fn new(wake: fn()) -> Self {
        // A queue of 8 packs.
        let connection = Connection::new(3);
        let wire = Arc::new(Wire {
            wake,
            broken: AtomicBool::new(false),
        });
        connection.set_ext_connection(Some(wire.clone()));
        connection.receiver_handler.exchange(Some(Arc::new(Hear)));
        Self {
            receiver: Receiver::new(
                connection::Receiver::new(connection.clone()),
                connection::Receiver::ID_BYTES,
            ),
            transmitter: Transmitter::new(connection.clone()),
            stage: [0; STAGE],
            from: 0,
            to: 0,
            connection,
            wire,
        }
    }

    /// Takes a byte that came. False: it is not the protocol, or the connection gave up. The
    /// session is over then: the port is to be dropped, with all that it holds.
    pub fn feed(&mut self, byte: u8) -> bool {
        self.receiver.on_bytes(&[byte]) && !self.wire.broken.load(Ordering::Relaxed)
    }

    /// Writes what is queued into `into`: the bytes written, fewer than `into` holds only when
    /// nothing more is queued.
    pub fn read(&mut self, into: &mut [u8]) -> usize {
        let mut n = 0;
        while n < into.len() {
            if self.from == self.to {
                let got = self.transmitter.read(&mut self.stage);
                // 0 or less: nothing is queued.
                if got <= 0 {
                    break;
                }
                self.from = 0;
                self.to = got as u8;
            }
            let (from, to) = (usize::from(self.from), usize::from(self.to));
            let part = (to - from).min(into.len() - n);
            into[n..n + part].copy_from_slice(&self.stage[from..from + part]);
            n += part;
            self.from += part as u8;
        }
        n
    }

    /// Where packs are sent: the functions of `gen::hantek2xx2_link::actor0::start`.
    pub fn connection(&self) -> &Connection {
        &self.connection
    }
}

impl Drop for Port {
    fn drop(&mut self) {
        self.connection.set_ext_connection(None);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::gen::hantek2xx2_link::actor0::start as tx;
    use alloc::vec::Vec;

    /// The wave table as the other side would send it, `count` of them in one stream, taken `piece`
    /// bytes at a time.
    fn sent(tables: &[[u8; 512]], piece: usize) -> Vec<u8> {
        let mut from = Port::new(|| {});
        for &samples in tables {
            let mut pack = Hantek2xx2_WaveTable::default();
            pack.samples = Some(samples);
            assert!(tx::send_hantek2xx2_wave_table(
                Arc::new(pack),
                from.connection()
            ));
        }
        let mut line = Vec::new();
        let mut part = [0; 64];
        loop {
            let n = from.read(&mut part[..piece]);
            line.extend_from_slice(&part[..n]);
            // A short part only when nothing more is queued.
            if n < piece {
                assert_eq!(from.read(&mut part[..piece]), 0);
                return line;
            }
        }
    }

    fn received(port: &mut Port, line: &[u8]) -> Vec<[u8; 512]> {
        let mut got = Vec::new();
        for &byte in line {
            assert!(port.feed(byte));
            if let Some(command) = take() {
                match command {
                    Command::WaveTable(table) => got.push(table.samples.unwrap()),
                    _ => panic!("another pack"),
                }
            }
        }
        got
    }

    /// Bytes of an LCG.
    fn samples(seed: u32) -> [u8; 512] {
        let mut state = seed;
        core::array::from_fn(|_| {
            state = state.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
            (state >> 16) as u8
        })
    }

    /// One test: the handlers and the mailbox are one for all ports.
    #[test]
    fn packs_go_over_the_line() {
        init();
        let mut to = Port::new(|| {});
        for seed in 0..60 {
            let tables: Vec<_> = (0..1 + seed % 4).map(|i| samples(seed * 8 + i)).collect();
            let line = sent(&tables, [64, 9, 33, 64, 2, 1][seed as usize % 6]);
            assert_eq!(received(&mut to, &line), tables, "seed {seed}");
        }
        // Pulse_, a pack that is its id alone, says nothing and leaves the stream in order.
        let table = [samples(1)];
        assert_eq!(received(&mut to, &[255]), [] as [[u8; 512]; 0]);
        assert_eq!(received(&mut to, &sent(&table, 64)), table);
        // What is not the protocol is refused: there is no pack with this id.
        assert!(!to.feed(200));
        assert!(take().is_none());
        // The next port starts anew, whatever the one before was in the middle of.
        let line = sent(&table, 64);
        let mut to = Port::new(|| {});
        assert_eq!(received(&mut to, &line[..line.len() / 2]), [] as [[u8; 512]; 0]);
        let mut to = Port::new(|| {});
        assert_eq!(received(&mut to, &line), table);
    }
}
