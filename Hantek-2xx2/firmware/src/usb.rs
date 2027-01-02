//! USB: a serial port (CDC ACM) with the protocol of `common/protocol/AdHocScope.cs` on it, and the
//! pins that go with the cable. See "Charging" in `docs/power.md`. The driver of the peripheral is
//! `usb_driver.rs`, what the device says of itself `usb_device.rs`, and what the protocol asks is
//! done in `link.rs`.
//!
//! The pins, as the stock firmware drives them:
//!
//! - PC1, input: high with external power, which is the cable.
//! - PC15: the pull-up of D+. Off at start, for 200 ms at the least and
//!   until `fpga::task` told what the device is (`identify`), and on
//!   from then on, cable or not; the stock firmware has it follow PC1.
//! - PC0: low from the moment a host gave the device an address until the
//!   cable is pulled, high otherwise. A guess of the docs that it chooses
//!   the charge current.
//! - PC2: low.

use core::cell::RefCell;
use core::fmt::Write as _;
use core::future::{Future, poll_fn};
use core::pin::{Pin, pin};
use core::sync::atomic::{AtomicBool, AtomicU32, Ordering};
use core::task::Poll;

use hantek_link::r#gen::hantek2xx2_link::Connection;
use hantek_link::{Command, Port, port};

use crate::calibration::Serial;
use crate::hw::gpio::{self, Input, Output, Pull, Speed};
use crate::hw::{self, Irq, Priority};
use crate::rt::futures::{Either, join, select, with_timeout};
use crate::rt::sync::{Mutex, Signal};
use crate::rt::time::{Duration, Ticker, Timer};
use crate::rt::{self, Interrupt};
use crate::usb_device::{Device, Strings, Told};
use crate::usb_driver::{self as bus, Endpoint, PACKET};

/// How long the pull-up of D+ is off at start, for the host to see the
/// device gone after the bootloader or a reset. The stock time.
const DETACH: Duration = Duration::from_millis(200);
/// How long the device stays off the bus for `identify`, which comes
/// 0.7 s after the start (seen on a device). Far longer than that: it is
/// for an FPGA that hangs, and USB is to work then too, without the
/// serial number.
const IDENTITY_TIMEOUT: Duration = Duration::from_secs(5);
/// How often the cable is looked at.
const CABLE_PERIOD: Duration = Duration::from_millis(50);
/// How long after the port was opened the session starts: a host that opens a port discards what
/// came in before it did.
const LEAD: Duration = Duration::from_millis(50);

/// The protocol on the port while a session runs. A session starts when a program opens the port
/// (DTR rises) and ends when DTR goes low, the bus is reset, the cable is taken out, what came is
/// not the protocol or the host takes nothing; with no session nothing is sent and what comes is
/// dropped. The stream has no framing: what was queued or half received goes with the `Port`.
static PORT: Mutex<RefCell<Option<Port>>> = Mutex::new(RefCell::new(None));
/// A command came.
pub static COMMAND: Signal<()> = Signal::new();
/// It was taken: the next may come.
static TAKEN: Signal<()> = Signal::new();
/// A pack was queued.
static QUEUED: Signal<()> = Signal::new();
/// Bytes of packs went out, and a pack may be done with.
pub static PROGRESS: Signal<()> = Signal::new();
/// Nothing is queued and nothing is in the port waiting to go.
static DRAINED: AtomicBool = AtomicBool::new(true);
/// The port was opened: the session starts with the byte that says what this instrument is.
static ANNOUNCE: AtomicBool = AtomicBool::new(false);
/// A program has the port open: the host set DTR.
static OPEN: AtomicBool = AtomicBool::new(false);
/// How often a session started or ended.
static SESSION: AtomicU32 = AtomicU32::new(0);
/// External power is there.
static EXTERNAL: AtomicBool = AtomicBool::new(false);
/// A host gave the device an address since the cable was put in.
static HOST: AtomicBool = AtomicBool::new(false);

/// Another number with every session that starts or ends: what a console subscribed to ends with
/// it.
pub fn session() -> u32 {
    SESSION.load(Ordering::Relaxed)
}

/// Whether there is external power, as of the last look at PC1. False
/// until the task has run once.
pub fn external_power() -> bool {
    EXTERNAL.load(Ordering::Relaxed)
}

fn wake() {
    QUEUED.signal(());
}

/// Whether a session runs.
pub fn running() -> bool {
    PORT.lock(|cell| cell.borrow().is_some())
}

/// Drops the session there is, with what was queued and what was half received, and starts
/// another one if `start` says so.
fn renew(start: bool) {
    // The runtime takes no lock against interrupts: everything of a `Port` is done with them off.
    PORT.lock(|cell| {
        let mut cell = cell.borrow_mut();
        // The old one first: the heap holds one.
        *cell = None;
        if start {
            *cell = Some(Port::new(wake));
        }
        DRAINED.store(true, Ordering::Relaxed);
        // The session starts with the byte that says what this instrument is.
        ANNOUNCE.store(start, Ordering::Relaxed);
        let _ = port::take();
        bus::discard_transmit();
        SESSION.store(session().wrapping_add(1), Ordering::Relaxed);
    });
    TAKEN.signal(());
    COMMAND.signal(());
    PROGRESS.signal(());
    QUEUED.signal(());
}

/// Ends the session: nothing more is sent, and what comes is not taken until the host opens the
/// port again. Ends the remote mode, which the program asked for.
pub fn end() {
    renew(false);
    crate::ui::end_remote();
}

/// The command that came, if one did.
pub fn take() -> Option<Command> {
    let command = hw::critical(port::take);
    if command.is_some() {
        TAKEN.signal(());
    }
    command
}

/// Queues a pack with one of the functions of `gen::hantek2xx2_link::actor0::start`: false if the
/// queue is full or no session runs.
pub fn send(pack: impl FnOnce(&Connection) -> bool) -> bool {
    PORT.lock(|cell| {
        cell.borrow().as_ref().is_some_and(|port| {
            DRAINED.store(false, Ordering::Relaxed);
            pack(port.connection())
        })
    })
}

/// Whether every pack queued so far was taken to the line: the queue is empty.
pub fn drained() -> bool {
    DRAINED.load(Ordering::Relaxed)
}

/// Runs the USB task from an interrupt, above everything the main
/// executor runs and below the interrupt of USB itself and the power
/// key. The host waits some milliseconds for an answer at places, most
/// of all for the new address to be in force after it set one, and the
/// tasks of the main executor take longer than that over a capture or a
/// line of text on the screen. Seen on a device: from the main executor
/// the host got as far as setting the address, and no further. UART4
/// is not connected to anything on the board; only its interrupt is
/// used.
static EXECUTOR: Interrupt = Interrupt::new(rt::KEYS);

#[unsafe(no_mangle)]
extern "C" fn UART4_IRQ() {
    EXECUTOR.on_interrupt();
}

/// Starts what runs above the main executor: `task`, and the key scan, which a redraw or a read of
/// a capture in the main executor made take so long that a short press was not seen (seen on a
/// device).
///
/// # Safety
/// `future` must stay where it is for as long as the program runs.
pub unsafe fn start(future: Pin<&mut dyn Future<Output = ()>>) {
    // SAFETY: the caller keeps the future where it is.
    unsafe { EXECUTOR.start(future, Priority::P9) };
}

/// What the strings of the device descriptor are made of.
struct Identity {
    serial: Option<Serial>,
    generator: bool,
}

static IDENTITY: Signal<Identity> = Signal::new();

/// Tells the serial number and whether there is a generator, for the
/// strings of the device descriptor, by which a host tells one device
/// from another without opening the port. The device is not on the bus
/// before this, or `IDENTITY_TIMEOUT`; later it changes nothing.
pub fn identify(serial: Option<Serial>, generator: bool) {
    IDENTITY.signal(Identity { serial, generator });
}

/// A product string: `Hantek 2C72`.
struct Product {
    text: [u8; 16],
    len: usize,
}

impl Product {
    fn as_str(&self) -> &str {
        core::str::from_utf8(&self.text[..self.len]).unwrap_or("Hantek 2xx2")
    }
}

impl core::fmt::Write for Product {
    fn write_str(&mut self, s: &str) -> core::fmt::Result {
        let end = self.len + s.len();
        self.text
            .get_mut(self.len..end)
            .ok_or(core::fmt::Error)?
            .copy_from_slice(s.as_bytes());
        self.len = end;
        Ok(())
    }
}

/// The program that had the port open is gone: DTR went low, the bus was reset, or the cable was
/// taken out.
fn closed() {
    if OPEN.swap(false, Ordering::Relaxed) {
        end();
    }
}

/// Feeds the protocol what the host sends. While a command waits to be taken the host is held off.
async fn receive() -> ! {
    let mut packet = [0; PACKET];
    loop {
        bus::enabled(Endpoint::Receive).await;
        let Ok(n) = bus::receive(&mut packet).await else {
            continue;
        };
        let session = session();
        for &byte in &packet[..n] {
            while port::waiting() {
                TAKEN.reset();
                if port::waiting() {
                    TAKEN.wait().await;
                }
            }
            // What came for a connection that is over is not for the one now.
            if session != SESSION.load(Ordering::Relaxed) {
                break;
            }
            let fine = PORT.lock(|cell| cell.borrow_mut().as_mut().map(|port| port.feed(byte)));
            if port::waiting() {
                COMMAND.signal(());
            }
            match fine {
                Some(true) => {}
                // No session: what comes is dropped.
                None => break,
                // Not the protocol.
                Some(false) => {
                    end();
                    break;
                }
            }
        }
    }
}

/// Gives the host what is queued.
async fn transmit() -> ! {
    let mut packet = [0; PACKET];
    // The last packet was full: a transfer is not over for the host until a
    // short one, or an empty one, follows.
    let mut full = false;
    loop {
        bus::enabled(Endpoint::Transmit).await;
        QUEUED.reset();
        let n = if ANNOUNCE.load(Ordering::Relaxed) {
            // The session starts with the id of the link, ahead of anything queued.
            let announced = session();
            Timer::after(LEAD).await;
            // The session ended in the meantime, or another one started: that one has a lead of
            // its own.
            if announced != session() {
                continue;
            }
            ANNOUNCE.store(false, Ordering::Relaxed);
            packet[0] = port::MUX_ID;
            1
        } else {
            PORT.lock(|cell| {
                cell.borrow_mut().as_mut().map_or(0, |port| {
                    let n = port.read(&mut packet);
                    // Less than a packet: all there was is out of the queue.
                    if n < PACKET {
                        DRAINED.store(true, Ordering::Relaxed);
                    }
                    n
                })
            })
        };
        // What `link` waits for: a pack written whole, or the queue empty.
        PROGRESS.signal(());
        if n == 0 && !full {
            QUEUED.wait().await;
            continue;
        }
        full = n == PACKET;
        let session = session();
        // A host that takes nothing holds this until the session ends.
        while session == SESSION.load(Ordering::Relaxed) {
            // `renew` wakes what waits for the endpoint, which would then take this packet of the
            // old session: the session is looked at before every try.
            let mut sending = pin!(bus::transmit(&packet[..n]));
            let here = poll_fn(|cx| {
                if session != SESSION.load(Ordering::Relaxed) {
                    return Poll::Ready(());
                }
                sending.as_mut().poll(cx).map(|_| ())
            });
            if with_timeout(CABLE_PERIOD, here).await.is_ok() {
                break;
            }
        }
        // Nothing of the old session is to be ended in the new one.
        full &= session == SESSION.load(Ordering::Relaxed);
    }
}

/// The pins of the cable and the bus. Does not return.
pub async fn task() {
    let mut pull_up = Output::new(gpio::PC15, false, Speed::Low);
    let external = Input::new(gpio::PC1, Pull::Down);
    let mut charge = Output::new(gpio::PC0, true, Speed::Low);
    let _charge_low = Output::new(gpio::PC2, false, Speed::Low);

    // For the battery task, which must not take a device without a
    // battery for one with an empty battery.
    EXTERNAL.store(external.is_high(), Ordering::Relaxed);

    // Off the bus, the pull-up of D+ off, until it is known what the
    // strings are to say: a host reads them once, when the device
    // appears.
    let (_, identity) = join(
        Timer::after(DETACH),
        with_timeout(IDENTITY_TIMEOUT, IDENTITY.wait()),
    )
    .await;
    let identity = identity.unwrap_or(Identity {
        serial: None,
        generator: false,
    });
    let serial = identity.serial.as_ref().map(|s| s.as_str());
    let (letter, digit) = crate::fpga::model(identity.generator, serial.unwrap_or(""));
    let mut product = Product {
        text: [0; 16],
        len: 0,
    };
    let _ = write!(product, "Hantek 2{}{}2", letter, digit);

    port::init();

    // Below the power key, which is to work whatever USB does (see
    // `power::start`), and above everything else: the driver has to
    // answer a SETUP packet before the host goes on.
    hw::set_priority(Irq::USB_LP, Priority::P8);
    // The pull-up is on before the USB peripheral is let out of its
    // reset, and stays on. A precaution: without it a host pulls both
    // lines low, which is a bus reset for as long as it lasts. Whether
    // that would do harm was not tried.
    pull_up.set_high();
    bus::start();

    let mut device = Device::new(Strings {
        manufacturer: "hantek2xx2-fw",
        product: product.as_str(),
        serial: serial.filter(|s| !s.is_empty()),
    });
    let control = async {
        loop {
            match select(bus::reset(), bus::setup()).await {
                Either::First(()) => {
                    device.reset();
                    closed();
                }
                Either::Second(packet) => match device.request(packet).await {
                    Told::Nothing => {}
                    Told::Addressed => HOST.store(true, Ordering::Relaxed),
                    Told::Open(true) => {
                        if !OPEN.swap(true, Ordering::Relaxed) {
                            // Nothing old to a new reader.
                            renew(true);
                        }
                    }
                    Told::Open(false) => closed(),
                },
            }
        }
    };

    // The pins of the cable.
    let cable = async {
        let mut ticker = Ticker::every(CABLE_PERIOD);
        loop {
            bus::watch();
            let on = external.is_high();
            EXTERNAL.store(on, Ordering::Relaxed);
            if !on {
                HOST.store(false, Ordering::Relaxed);
                // DTR does not go low with the cable out, and no bus
                // reset comes until it is put back: without this the
                // keys would stay locked in the remote mode.
                closed();
            }
            charge.set_level(!HOST.load(Ordering::Relaxed));
            ticker.next().await;
        }
    };

    join(
        control,
        join(cable, join(bus::reset_gate(), join(receive(), transmit()))),
    )
    .await;
}
