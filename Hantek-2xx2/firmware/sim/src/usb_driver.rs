//! In place of `src/usb_driver.rs`: the endpoints as `src/usb.rs` uses them, over `net`. A
//! connection is the cable with a program that raises DTR; its end is DTR going low.

use core::future::{Future, poll_fn};
use core::sync::atomic::{AtomicU32, AtomicU64, Ordering};
use core::task::Poll;

use crate::net::{self, In};
use crate::rt::time::{Instant, Timer};
use crate::stats;

pub const PACKET: usize = 64;

pub struct Gone;

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Endpoint {
    Notify = 0x81,
    Receive = 0x02,
    Transmit = 0x83,
}

pub fn start() {}

pub fn watch() {}

pub fn resets() -> u32 {
    0
}

pub fn reset_gate() -> impl Future<Output = ()> {
    core::future::pending()
}

/// The bus is never reset here.
pub fn reset() -> impl Future<Output = ()> {
    core::future::pending()
}

/// The next SETUP packet of the host, which `usb_device` reads: byte 0 is whether DTR went high.
pub async fn setup() -> [u8; 8] {
    poll_fn(|_| {
        let mut shared = net::shared();
        let open = match shared.inbound.front() {
            Some(In::Open) => true,
            Some(In::Close) => false,
            _ => return Poll::Pending,
        };
        shared.inbound.pop_front();
        drop(shared);
        net::taken();
        if open {
            stats::opened();
        } else {
            stats::closed();
        }
        Poll::Ready([u8::from(open), 0, 0, 0, 0, 0, 0, 0])
    })
    .await
}

pub async fn enabled(_endpoint: Endpoint) {}

pub async fn receive(bytes: &mut [u8; PACKET]) -> Result<usize, Gone> {
    poll_fn(|_| {
        let mut shared = net::shared();
        let Some(&In::Data { len, bytes: data }) = shared.inbound.front() else {
            return Poll::Pending;
        };
        shared.inbound.pop_front();
        drop(shared);
        net::taken();
        bytes.copy_from_slice(&data);
        Poll::Ready(Ok(usize::from(len)))
    })
    .await
}

/// `--line KB`: what the "cable" takes a second, in thousands of bytes; 0: what the network takes.
pub static LINE_KB: AtomicU32 = AtomicU32::new(0);
/// When it is free again, in the microseconds of `Instant`.
static FREE_AT: AtomicU64 = AtomicU64::new(0);

async fn line(bytes: usize) {
    let kb = u64::from(LINE_KB.load(Ordering::Relaxed));
    if kb == 0 {
        return;
    }
    let now = Instant::now().as_micros();
    let at = FREE_AT.load(Ordering::Relaxed).max(now);
    FREE_AT.store(at + bytes as u64 * 1_000 / kb, Ordering::Relaxed);
    Timer::after_micros(at - now).await;
}

/// Done when the "host" took the packet: there is room for it in the queue of the connection. A
/// console that does not read holds it, as on the device.
pub async fn transmit(packet: &[u8]) -> Result<(), Gone> {
    line(packet.len()).await;
    poll_fn(|_| {
        let mut shared = net::shared();
        if !shared.connected || shared.outbound.len() + packet.len() > net::OUTBOUND_LIMIT {
            return Poll::Pending;
        }
        shared.outbound.extend_from_slice(packet);
        drop(shared);
        net::written();
        Poll::Ready(Ok(()))
    })
    .await
}

pub fn discard_transmit() {
    net::shared().outbound.clear();
}
