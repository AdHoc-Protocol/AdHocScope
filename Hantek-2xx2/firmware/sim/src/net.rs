//! The TCP connection in place of the USB cable, one console at a time. Its threads only move bytes
//! between the sockets and two queues; `usb_driver` takes them on the firmware thread. The queues are
//! made once and do not grow.

use std::collections::VecDeque;
use std::io::{Read, Write};
use std::net::{Shutdown, TcpListener, TcpStream};
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::{Condvar, Mutex, MutexGuard};
use std::time::Duration;

/// Bytes the "host" has not yet taken: what a `transmit` of the firmware waits for when full.
const OUTBOUND: usize = 4096;
/// Items of `inbound` before the reader waits, so that a fast console does not grow the queue.
const INBOUND: usize = 256;

/// What the console side did, in order: a `DTR` high, bytes, a `DTR` low.
#[derive(Clone, Copy)]
pub enum In {
    Open,
    Data { len: u8, bytes: [u8; 64] },
    Close,
}

pub struct Shared {
    pub inbound: VecDeque<In>,
    pub outbound: Vec<u8>,
    pub connected: bool,
    /// Counts the connections: a writer of an old one stops.
    connection: u64,
    /// Something happened since the firmware thread looked.
    event: bool,
}

static SHARED: Mutex<Shared> = Mutex::new(Shared {
    inbound: VecDeque::new(),
    outbound: Vec::new(),
    connected: false,
    connection: 0,
    event: false,
});
/// The firmware thread waits here.
static WOKEN: Condvar = Condvar::new();
/// The writer waits here for bytes.
static TO_WRITE: Condvar = Condvar::new();
/// The reader waits here for room.
static ROOM: Condvar = Condvar::new();

/// Bytes written to sockets since the start.
pub static SENT: AtomicU64 = AtomicU64::new(0);

pub fn shared() -> MutexGuard<'static, Shared> {
    SHARED.lock().unwrap()
}

fn signal(shared: &mut Shared) {
    shared.event = true;
    WOKEN.notify_one();
}

/// Wakes the firmware thread.
pub fn kick() {
    signal(&mut shared());
}

/// The firmware thread sleeps until something happened or `timeout` passed.
pub fn wait(timeout: Option<Duration>) {
    let mut shared = shared();
    if !shared.event {
        shared = match timeout {
            Some(timeout) => WOKEN.wait_timeout(shared, timeout).unwrap().0,
            None => WOKEN.wait(shared).unwrap(),
        };
    }
    shared.event = false;
}

/// `transmit` took bytes into `outbound`: the writer has them now.
pub fn written() {
    TO_WRITE.notify_one();
}

/// An item was taken from `inbound`.
pub fn taken() {
    ROOM.notify_one();
}

fn push(item: In) {
    let mut shared = shared();
    while shared.inbound.len() >= INBOUND {
        shared = ROOM.wait(shared).unwrap();
    }
    shared.inbound.push_back(item);
    signal(&mut shared);
}

/// Listens on `at`; returns the address it got.
pub fn listen(at: &str) -> std::net::SocketAddr {
    let listener = TcpListener::bind(at).unwrap_or_else(|e| {
        std::eprintln!("sim: cannot listen on {at}: {e}");
        std::process::exit(1);
    });
    let address = listener.local_addr().unwrap();
    {
        let mut shared = shared();
        shared.inbound.reserve(INBOUND);
        shared.outbound.reserve(OUTBOUND);
    }
    std::thread::spawn(move || {
        for stream in listener.incoming() {
            let Ok(stream) = stream else { continue };
            serve(stream);
        }
    });
    address
}

/// One console, until it closes.
fn serve(mut stream: TcpStream) {
    let _ = stream.set_nodelay(true);
    let Ok(writer) = stream.try_clone() else {
        return;
    };
    let connection = {
        let mut shared = shared();
        shared.connection += 1;
        shared.connected = true;
        shared.outbound.clear();
        shared.connection
    };
    let writing = std::thread::spawn(move || write(writer, connection));
    push(In::Open);

    loop {
        let mut bytes = [0; 64];
        match stream.read(&mut bytes) {
            Ok(0) | Err(_) => break,
            Ok(n) => push(In::Data {
                len: n as u8,
                bytes,
            }),
        }
    }
    {
        let mut shared = shared();
        shared.connected = false;
        shared.connection += 1;
        shared.outbound.clear();
        TO_WRITE.notify_all();
    }
    let _ = stream.shutdown(Shutdown::Both);
    let _ = writing.join();
    push(In::Close);
}

/// Writes what `transmit` put into `outbound`, with a buffer of its own so that the firmware fills
/// the other meanwhile.
fn write(mut stream: TcpStream, connection: u64) {
    let mut bytes = Vec::with_capacity(OUTBOUND);
    loop {
        {
            let mut shared = shared();
            while shared.outbound.is_empty() && shared.connection == connection {
                shared = TO_WRITE.wait(shared).unwrap();
            }
            if shared.connection != connection {
                return;
            }
            std::mem::swap(&mut shared.outbound, &mut bytes);
            // Room again: the firmware may be waiting.
            signal(&mut shared);
        }
        if stream.write_all(&bytes).is_err() {
            let _ = stream.shutdown(Shutdown::Both);
            return;
        }
        SENT.fetch_add(bytes.len() as u64, Ordering::Relaxed);
        bytes.clear();
    }
}

pub const OUTBOUND_LIMIT: usize = OUTBOUND;
