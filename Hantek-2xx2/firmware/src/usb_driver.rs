//! A driver for the USB device peripheral of the processor. Made after the one of embassy-stm32 0.6
//! (`usb/usb.rs`, MIT or Apache-2.0) and after what the stock firmware does.
//!
//! Why not as embassy has it: that is written for ST's part and counts on what
//! that part does by itself. It changes the status bits of an endpoint
//! register, which toggle when 1 is written, from the state the hardware
//! is known to have left them in. The processor of kind 3
//! (`docs/clones.md`), which seems to be an HK32F103, leaves them
//! otherwise. Seen on a device with embassy's driver:
//!
//! - The endpoint registers are not zero when the interrupt of a bus
//!   reset comes.
//! - On the SETUP packet after the address was set, endpoint 0 is VALID
//!   towards the host instead of NAK, and the next IN packet is answered
//!   with what happens to be in the buffer. The maker's application note
//!   19, "HK32F103xC/D/E USB enumeration analysis", has this one.
//! - The host set the address and got no further; the driver then span
//!   in a loop over a SETUP packet that it could not read, and nothing
//!   below it ran any more.
//!
//! So this driver does as the library of ST in the stock firmware does:
//!
//! - The status bits are set from what the register holds at that
//!   moment, see `set`.
//! - A bus reset is dealt with in the interrupt: the endpoint registers
//!   are made zero, endpoint 0 is set up, the device enabled.
//! - A SETUP packet puts both directions of endpoint 0 to NAK, in the
//!   interrupt.
//! - The peripheral is never suspended: the stock handler (`0x0803e4d8`)
//!   knows the transfer and the reset interrupt and nothing else.
//! - An endpoint other than 0 has one direction, see `available`.
//!
//! The endpoints are those of `usb_device`: 0 for control, 1 interrupt to the host, 2 bulk from
//! it, 3 bulk to it.

use core::future::poll_fn;
use core::sync::atomic::{AtomicBool, AtomicU32, Ordering};
use core::task::Poll;

use crate::hw::pac::{self, EpType, Epr, Istr, Stat, usbram};
use crate::hw::{self, Irq};
use crate::rt::sync::{AtomicWaker, Signal};
use crate::rt::time::{Duration, Timer};

/// Bytes of a packet of the control and the bulk endpoints.
pub const PACKET: usize = 64;

/// The endpoints in use.
const EP_COUNT: usize = 4;
/// Of the endpoint registers.
const EP_REGISTERS: usize = 8;
const EP_NOTIFY: usize = 1;
const EP_RECEIVE: usize = 2;
const EP_TRANSMIT: usize = 3;

/// Where the buffers are in the packet memory of 512 bytes, after the table of the endpoints.
const EP0_RECEIVE_AT: u16 = 64;
const EP0_TRANSMIT_AT: u16 = 128;
const NOTIFY_AT: u16 = 192;
const RECEIVE_AT: u16 = 200;
const TRANSMIT_AT: u16 = 264;
/// What tells the peripheral that a buffer it receives into has 64 bytes: two blocks of 32.
const RECEIVE_64: u16 = 0x8000 | 1 << 10;

/// Bits of an endpoint register that toggle when 1 is written: the data
/// toggles and the status of each direction.
const EPR_TOGGLES: u32 = 0x7070;
/// What the stock firmware writes to `ISTR` to clear `RESET`: a flag is
/// cleared by 0 and left by 1.
const CLEAR_RESET: u32 = 0x0000_fbff;

static BUS_WAKER: AtomicWaker = AtomicWaker::new();
static EP_IN_WAKERS: [AtomicWaker; EP_COUNT] = [const { AtomicWaker::new() }; EP_COUNT];
static EP_OUT_WAKERS: [AtomicWaker; EP_COUNT] = [const { AtomicWaker::new() }; EP_COUNT];
/// A SETUP packet is in the buffer of endpoint 0.
static EP0_SETUP: AtomicBool = AtomicBool::new(false);
/// A packet went from endpoint 0 to the host since the last SETUP.
static EP0_IN_DONE: AtomicBool = AtomicBool::new(false);
/// The driver has a packet waiting in endpoint 0 for the host.
static EP0_ARMED: AtomicBool = AtomicBool::new(false);
/// The bus was reset, and `reset` has not told yet.
static IRQ_RESET: AtomicBool = AtomicBool::new(false);
/// The reset interrupt was masked, for `reset_gate` to let in again.
static RESET_MASKED: Signal<()> = Signal::new();

/// How long the reset interrupt stays masked after a reset. Seen on a
/// device with embassy's driver: the interrupt came again and again
/// with `RESET` set, and nothing else ran.
const RESET_REST: Duration = Duration::from_millis(2);

static RESETS: AtomicU32 = AtomicU32::new(0);

/// Interrupts since `watch` was called last.
static INTERRUPTS: AtomicU32 = AtomicU32::new(0);
/// More interrupts than this between two calls of `watch`, 50 ms apart,
/// is an interrupt that does not go away: USB is turned off.
const STORM_INTERRUPTS: u32 = 200_000;

/// Sets the status of the directions of an endpoint, and its `EP_KIND`
/// bit, to what is given, and leaves the rest of the register as it is.
/// The status bits toggle, so what is written depends on what is there:
/// interrupts are off in between, and the hardware changes a status only
/// when a packet is done, which it is not while the status is NAK.
fn set(index: usize, rx: Option<Stat>, tx: Option<Stat>, kind: Option<bool>) {
    hw::critical(|| {
        let reg = pac::USB.epr(index);
        let r = reg.read();
        let mut w = r;
        // The two flags are cleared by 0 and kept by 1.
        w.set_ctr_rx(true);
        w.set_ctr_tx(true);
        w.set_dtog_rx(false);
        w.set_dtog_tx(false);
        w.set_stat_rx(Stat(match rx {
            Some(s) => r.stat_rx().0 ^ s.0,
            None => 0,
        }));
        w.set_stat_tx(Stat(match tx {
            Some(s) => r.stat_tx().0 ^ s.0,
            None => 0,
        }));
        if let Some(kind) = kind {
            w.set_ep_kind(kind);
        }
        reg.write_value(w);
    });
}

/// Puts the data toggle of one direction of an endpoint back to DATA0.
fn clear_toggle(index: usize, transmit: bool) {
    hw::critical(|| {
        let reg = pac::USB.epr(index);
        let r = reg.read();
        let mut w = r;
        w.set_ctr_rx(true);
        w.set_ctr_tx(true);
        w.set_dtog_rx(!transmit && r.dtog_rx());
        w.set_dtog_tx(transmit && r.dtog_tx());
        w.set_stat_rx(Stat(0));
        w.set_stat_tx(Stat(0));
        reg.write_value(w);
    });
}

#[unsafe(no_mangle)]
extern "C" fn USB_LP_IRQ() {
    let regs = pac::USB;
    let istr = regs.istr().read();

    if INTERRUPTS.fetch_add(1, Ordering::Relaxed) >= STORM_INTERRUPTS {
        regs.cntr().write(|w| {
            w.set_fres(true);
            w.set_pdwn(true);
        });
        hw::disable(Irq::USB_LP);
        return;
    }

    if istr.reset() {
        RESETS.fetch_add(1, Ordering::Relaxed);
        regs.istr().write_value(Istr(CLEAR_RESET));
        // No other reset interrupt until the stack has heard of this
        // one: see `RESET_REST`.
        regs.cntr().modify(|w| w.set_resetm(false));
        RESET_MASKED.signal(());

        // ST's part clears the endpoint registers at a reset; here they
        // are made zero: the toggling bits that are set get a 1.
        for i in 0..EP_REGISTERS {
            let epr = regs.epr(i).read().0;
            if epr != 0 {
                regs.epr(i).write_value(Epr(epr & EPR_TOGGLES));
            }
        }
        // Endpoint 0 answers NAK until a SETUP packet comes, which is
        // taken whatever the status, and the device has address 0.
        regs.epr(0).write(|w| {
            w.set_ep_type(EpType::CONTROL);
            w.set_stat_rx(Stat::NAK);
            w.set_stat_tx(Stat::NAK);
        });
        regs.daddr().write(|w| {
            w.set_ef(true);
            w.set_add(0);
        });

        EP0_SETUP.store(false, Ordering::Relaxed);
        EP0_IN_DONE.store(false, Ordering::Relaxed);
        EP0_ARMED.store(false, Ordering::Relaxed);
        IRQ_RESET.store(true, Ordering::Relaxed);
        BUS_WAKER.wake();
        for waker in EP_IN_WAKERS.iter().chain(&EP_OUT_WAKERS) {
            waker.wake();
        }
    } else if istr.ctr() {
        let index = istr.ep_id() as usize;
        if index >= EP_COUNT {
            return;
        }
        let r = regs.epr(index).read();
        let mut w = r;
        // Clears the flag that is set, by 0, and leaves the other.
        w.set_ctr_rx(!r.ctr_rx());
        w.set_ctr_tx(!r.ctr_tx());
        w.set_dtog_rx(false);
        w.set_dtog_tx(false);
        w.set_stat_rx(Stat(0));
        w.set_stat_tx(Stat(0));
        if r.ctr_rx() && index == 0 && r.setup() {
            // A SETUP packet leaves both directions at NAK on ST's
            // part. Not always here, see the top of the file.
            w.set_stat_rx(Stat(r.stat_rx().0 ^ Stat::NAK.0));
            w.set_stat_tx(Stat(r.stat_tx().0 ^ Stat::NAK.0));
            w.set_ep_kind(false);
            // Should the peripheral answer the host by itself, as it
            // was seen to do after a SETUP packet without a data stage,
            // it is to be with an empty packet, which is what the
            // status stage of such a request is.
            usbram::write(1, 0);
            EP0_IN_DONE.store(false, Ordering::Relaxed);
            EP0_ARMED.store(false, Ordering::Relaxed);
            EP0_SETUP.store(true, Ordering::Relaxed);
        }
        if r.ctr_tx() && index == 0 {
            EP0_ARMED.store(false, Ordering::Relaxed);
            EP0_IN_DONE.store(true, Ordering::Relaxed);
        }
        regs.epr(index).write_value(w);
        if r.ctr_rx() {
            EP_OUT_WAKERS[index].wake();
        }
        if r.ctr_tx() {
            EP_IN_WAKERS[index].wake();
        }
    }
}

/// Lets the reset interrupt in again after the handler masked it. Does
/// not return; to be run beside the stack.
pub async fn reset_gate() -> ! {
    loop {
        RESET_MASKED.wait().await;
        Timer::after(RESET_REST).await;
        hw::critical(|| {
            pac::USB.istr().write_value(Istr(CLEAR_RESET));
            pac::USB.cntr().modify(|w| w.set_resetm(true));
        });
    }
}

/// To be called every 50 ms or so: starts the count of interrupts anew.
pub fn watch() {
    INTERRUPTS.store(0, Ordering::Relaxed);
}

/// Resets of the bus so far.
pub fn resets() -> u32 {
    RESETS.load(Ordering::Relaxed)
}

fn packet_read(at: u16, bytes: &mut [u8]) {
    for (i, pair) in bytes.chunks_mut(2).enumerate() {
        let value = usbram::read(usize::from(at) / 2 + i);
        pair.copy_from_slice(&value.to_le_bytes()[..pair.len()]);
    }
}

fn packet_write(at: u16, bytes: &[u8]) {
    for (i, pair) in bytes.chunks(2).enumerate() {
        let mut value = [0; 2];
        value[..pair.len()].copy_from_slice(pair);
        usbram::write(usize::from(at) / 2 + i, u16::from_le_bytes(value));
    }
}

/// Puts a packet into a buffer for the host to fetch.
fn put(index: usize, at: u16, bytes: &[u8]) {
    packet_write(at, bytes);
    usbram::write(index * 4 + 1, bytes.len() as u16);
}

/// Takes the packet that the host sent out of a buffer: its length, or the error of one too long.
fn take(index: usize, at: u16, bytes: &mut [u8]) -> Result<usize, Gone> {
    let len = usize::from(usbram::read(index * 4 + 3) & 0x3ff);
    let into = bytes.get_mut(..len).ok_or(Gone)?;
    packet_read(at, into);
    Ok(len)
}

/// The host is gone, or went on to something else.
#[derive(Debug)]
pub struct Gone;

/// Turns the peripheral on, out of its reset: from now on the host may find it.
pub fn start() {
    pac::RCC.apb1rstr().modify(|w| w.set_usb(true));
    pac::RCC.apb1rstr().modify(|w| w.set_usb(false));
    pac::RCC.apb1enr().modify(|w| w.set_usb(true));

    let regs = pac::USB;
    regs.cntr().write(|w| w.set_fres(true));
    // The transceiver takes 1 us to start on ST's part. More here.
    hw::delay(72_000);
    regs.btable().write_value(0);

    // The table: for each endpoint where it transmits from, how much, where it receives into and
    // how much fits and came.
    for (index, transmit, receive) in [
        (0, EP0_TRANSMIT_AT, Some(EP0_RECEIVE_AT)),
        (EP_NOTIFY, NOTIFY_AT, None),
        (EP_RECEIVE, 0, Some(RECEIVE_AT)),
        (EP_TRANSMIT, TRANSMIT_AT, None),
    ] {
        usbram::write(index * 4, transmit);
        usbram::write(index * 4 + 1, 0);
        usbram::write(index * 4 + 2, receive.unwrap_or(0));
        usbram::write(
            index * 4 + 3,
            if receive.is_some() { RECEIVE_64 } else { 0 },
        );
    }

    // Out of reset as the library of ST does it: everything off, the
    // flags cleared, among them the `RESET` that the forced reset
    // set, and then the two interrupts that are used.
    regs.cntr().write(|_| {});
    regs.istr().write_value(Istr(0));
    hw::unpend(Irq::USB_LP);
    // SAFETY: the handler above is all that runs in it.
    unsafe { hw::enable(Irq::USB_LP) };
    regs.cntr().write(|w| {
        w.set_resetm(true);
        w.set_ctrm(true);
    });
}

/// Waits for a reset of the bus. The other endpoints are off after it until `configure`.
pub async fn reset() {
    poll_fn(|cx| {
        BUS_WAKER.register(cx.waker());
        if !IRQ_RESET.swap(false, Ordering::Relaxed) {
            return Poll::Pending;
        }
        // Endpoint 0 and the address were done in the interrupt.
        for (index, ep_type) in [
            (EP_NOTIFY, EpType::INTERRUPT),
            (EP_RECEIVE, EpType::BULK),
            (EP_TRANSMIT, EpType::BULK),
        ] {
            pac::USB.epr(index).write(|w| {
                w.set_ea(index as u32);
                w.set_ep_type(ep_type);
            });
        }
        Poll::Ready(())
    })
    .await
}

/// An endpoint other than 0, by its address as the host knows it.
#[derive(Clone, Copy)]
pub enum Endpoint {
    Notify = 0x81,
    Receive = 0x02,
    Transmit = 0x83,
}

impl Endpoint {
    pub fn from_address(address: u8) -> Option<Self> {
        [Self::Notify, Self::Receive, Self::Transmit]
            .into_iter()
            .find(|&e| e as u8 == address)
    }

    fn index(self) -> usize {
        usize::from(self as u8 & 0x0f)
    }

    fn transmits(self) -> bool {
        self as u8 & 0x80 != 0
    }

    fn set_status(self, status: Stat) {
        let index = self.index();
        if self.transmits() {
            set(index, None, Some(status), None);
            EP_IN_WAKERS[index].wake();
        } else {
            set(index, Some(status), None, None);
            EP_OUT_WAKERS[index].wake();
        }
    }

    /// On, from DATA0; or off.
    pub fn enable(self, on: bool) {
        if on {
            clear_toggle(self.index(), self.transmits());
        }
        self.set_status(match (on, self.transmits()) {
            (false, _) => Stat::DISABLED,
            (true, true) => Stat::NAK,
            (true, false) => Stat::VALID,
        });
    }

    fn status(self) -> Stat {
        let r = pac::USB.epr(self.index()).read();
        if self.transmits() {
            r.stat_tx()
        } else {
            r.stat_rx()
        }
    }

    pub fn stall(self, stalled: bool) {
        match (stalled, self.status()) {
            (_, Stat::DISABLED) => {}
            (true, _) => self.set_status(Stat::STALL),
            // Clearing a halt starts the toggle anew, stalled or not.
            (false, _) => self.enable(true),
        }
    }

    pub fn stalled(self) -> bool {
        self.status() == Stat::STALL
    }

    /// Whether a packet is on its way through the endpoint: one to the host that it did not fetch,
    /// or one of the host that was not taken. A new status of the endpoint loses it.
    pub fn holds_packet(self) -> bool {
        self.status() == if self.transmits() { Stat::VALID } else { Stat::NAK }
    }
}

/// Waits until the endpoint is on.
pub async fn enabled(endpoint: Endpoint) {
    let index = endpoint.index();
    poll_fn(|cx| {
        if endpoint.transmits() {
            EP_IN_WAKERS[index].register(cx.waker());
        } else {
            EP_OUT_WAKERS[index].register(cx.waker());
        }
        if endpoint.status() == Stat::DISABLED {
            Poll::Pending
        } else {
            Poll::Ready(())
        }
    })
    .await
}

/// The next packet from the host. A future that is dropped before it is ready took nothing.
pub async fn receive(bytes: &mut [u8; PACKET]) -> Result<usize, Gone> {
    // NAK: the peripheral took a packet and holds the host off.
    let status = poll_fn(|cx| {
        EP_OUT_WAKERS[EP_RECEIVE].register(cx.waker());
        let status = Endpoint::Receive.status();
        if matches!(status, Stat::NAK | Stat::DISABLED) {
            Poll::Ready(status)
        } else {
            Poll::Pending
        }
    })
    .await;
    if status == Stat::DISABLED {
        return Err(Gone);
    }
    let len = take(EP_RECEIVE, RECEIVE_AT, bytes);
    set(EP_RECEIVE, Some(Stat::VALID), None, None);
    len
}

/// Gives the host a packet of `PACKET` bytes at the most, once the one before is gone. A future
/// that is dropped before it is ready wrote nothing.
pub async fn transmit(bytes: &[u8]) -> Result<(), Gone> {
    // NAK: the packet before this one is gone.
    let status = poll_fn(|cx| {
        EP_IN_WAKERS[EP_TRANSMIT].register(cx.waker());
        let status = Endpoint::Transmit.status();
        if matches!(status, Stat::NAK | Stat::DISABLED) {
            Poll::Ready(status)
        } else {
            Poll::Pending
        }
    })
    .await;
    if status == Stat::DISABLED {
        return Err(Gone);
    }
    put(EP_TRANSMIT, TRANSMIT_AT, bytes);
    set(EP_TRANSMIT, None, Some(Stat::VALID), None);
    Ok(())
}

/// Drops a packet of the host that was not taken: it is of a connection that is over.
pub fn discard_receive() {
    if Endpoint::Receive.holds_packet() {
        set(EP_RECEIVE, Some(Stat::VALID), None, None);
    }
}

/// Takes back a packet that waits for the host: it is of a connection that is over.
pub fn discard_transmit() {
    if Endpoint::Transmit.status() == Stat::VALID {
        set(EP_TRANSMIT, None, Some(Stat::NAK), None);
        EP_IN_WAKERS[EP_TRANSMIT].wake();
    }
}

/// What ended a wait on endpoint 0.
enum Ended {
    /// The status is NAK: the packet is through.
    Done,
    /// Another SETUP packet came, or the bus was reset: what was going
    /// on is over.
    Aborted,
}

fn aborted() -> bool {
    EP0_SETUP.load(Ordering::Relaxed) || IRQ_RESET.load(Ordering::Relaxed)
}

/// Waits until a direction of endpoint 0 is at NAK.
async fn control_wait(transmit: bool) -> Ended {
    poll_fn(|cx| {
        EP_IN_WAKERS[0].register(cx.waker());
        EP_OUT_WAKERS[0].register(cx.waker());
        if aborted() {
            return Poll::Ready(Ended::Aborted);
        }
        let r = pac::USB.epr(0).read();
        let status = if transmit { r.stat_tx() } else { r.stat_rx() };
        if status == Stat::NAK {
            Poll::Ready(Ended::Done)
        } else {
            Poll::Pending
        }
    })
    .await
}

/// The status stage of a request without data to the host: an empty
/// packet to the host, waited for until it is out.
///
/// Seen on a device of kind 3: after the SETUP packet of such a
/// request the peripheral answers the host by itself, within 60 us,
/// though the register says NAK, and the packet put there afterwards
/// is never fetched. The interrupt handler sees to it that what goes
/// out then is an empty packet too; here it counts as the status
/// stage.
async fn status_stage() -> Ended {
    if !EP0_IN_DONE.load(Ordering::Relaxed) {
        put(0, EP0_TRANSMIT_AT, &[]);
        EP0_ARMED.store(true, Ordering::Relaxed);
        set(0, Some(Stat::STALL), Some(Stat::VALID), None);
    }
    let ended = poll_fn(|cx| {
        EP_IN_WAKERS[0].register(cx.waker());
        EP_OUT_WAKERS[0].register(cx.waker());
        if aborted() {
            Poll::Ready(Ended::Aborted)
        } else if EP0_IN_DONE.load(Ordering::Relaxed) {
            Poll::Ready(Ended::Done)
        } else {
            Poll::Pending
        }
    })
    .await;
    if let Ended::Done = ended {
        // Nothing is to wait there for the host any more, whoever
        // sent the packet.
        EP0_ARMED.store(false, Ordering::Relaxed);
        set(0, Some(Stat::STALL), Some(Stat::NAK), None);
    }
    ended
}

/// The next SETUP packet. A future that is dropped before it is ready took nothing.
pub async fn setup() -> [u8; 8] {
    loop {
        poll_fn(|cx| {
            EP_OUT_WAKERS[0].register(cx.waker());
            if EP0_SETUP.load(Ordering::Relaxed) {
                Poll::Ready(())
            } else {
                Poll::Pending
            }
        })
        .await;

        let mut bytes = [0; 8];
        let len = take(0, EP0_RECEIVE_AT, &mut bytes);
        // Before the next wait in any case: a packet that cannot be
        // read is dropped, not read again and again.
        EP0_SETUP.store(false, Ordering::Relaxed);
        if matches!(len, Ok(8)) {
            return bytes;
        }
    }
}

/// The data of a request from the host, which fits in one packet.
pub async fn data_out(bytes: &mut [u8]) -> Result<usize, Gone> {
    // The host may send now; after it, it is held off until `accept` or `reject`.
    set(0, Some(Stat::VALID), Some(Stat::NAK), None);
    if let Ended::Aborted = control_wait(false).await {
        return Err(Gone);
    }
    let len = take(0, EP0_RECEIVE_AT, bytes);
    set(0, Some(Stat::STALL), None, None);
    len
}

/// The data of a request to the host, `asked` bytes at the most.
pub async fn data_in(data: &[u8], asked: usize) {
    let data = &data[..data.len().min(asked)];
    // A transfer shorter than asked for ends with a short packet: an empty one if need be.
    let empty_at_end = data.len() < asked && data.len().is_multiple_of(PACKET);
    let count = data.len().div_ceil(PACKET) + usize::from(empty_at_end || data.is_empty());
    let mut parts = data.chunks(PACKET);
    for n in 0..count {
        let part = parts.next().unwrap_or(&[]);
        let (first, last) = (n == 0, n + 1 == count);
        // With the last packet the peripheral takes the status stage by
        // itself: an empty packet from the host, and no other
        // (`EP_KIND`). Before that the host gets a STALL for one.
        if first || last {
            let rx = if last { Stat::VALID } else { Stat::STALL };
            set(0, Some(rx), None, Some(last));
        }
        if let Ended::Aborted = control_wait(true).await {
            return;
        }
        put(0, EP0_TRANSMIT_AT, part);
        EP0_ARMED.store(true, Ordering::Relaxed);
        set(0, None, Some(Stat::VALID), Some(last));
    }
}

pub async fn accept() {
    status_stage().await;
}

pub fn reject() {
    set(0, Some(Stat::STALL), Some(Stat::STALL), None);
}

pub async fn accept_address(address: u8) {
    // Not before the status stage is through, which still goes to
    // the old address, and not at all if it did not get through.
    if let Ended::Done = status_stage().await {
        pac::USB.daddr().write(|w| {
            w.set_ef(true);
            w.set_add(u32::from(address));
        });
    }
}
