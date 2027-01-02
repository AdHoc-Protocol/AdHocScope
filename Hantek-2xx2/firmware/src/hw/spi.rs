//! SPI1 as the FPGA is wired: PA5 clock, PA6 from it, PA7 to it; mode 0, most significant bit
//! first, PCLK2 / 4 = 18 MHz, as the stock firmware. A transfer is waited for; the long reads go
//! by DMA1 (channel 2 receives, channel 3 sends `0xff`), and the other tasks run meanwhile.

use core::future::poll_fn;
use core::sync::atomic::{Ordering, compiler_fence};
use core::task::Poll;

use crate::hw::gpio::{PA5, PA6, PA7, Speed};
use crate::hw::{self, Irq, Priority, pac};
use crate::rt::futures::select;
use crate::rt::sync::AtomicWaker;
use crate::rt::time::{Duration, Timer};

const BASE: u32 = 0x4001_3000;
const CR1: *mut u32 = BASE as *mut u32;
const CR2: *mut u32 = (BASE + 0x04) as *mut u32;
const SR: *const u32 = (BASE + 0x08) as *const u32;
const DR: *mut u32 = (BASE + 0x0c) as *mut u32;

const RXNE: u32 = 1 << 0;
const TXE: u32 = 1 << 1;
const BSY: u32 = 1 << 7;
/// Master, PCLK2/4, software slave select held high, enabled.
const SETUP: u32 = 1 << 2 | 1 << 3 | 1 << 6 | 1 << 8 | 1 << 9;

/// The channels of DMA1 that SPI1 is wired to, from 0: receive and send.
const RECEIVE: u32 = 1;
const SEND: u32 = 2;
/// Peripheral to memory, the memory counted up, bytes, high priority, with the interrupts of the
/// end and of an error.
const RECEIVE_CONTROL: u32 = 1 << 13 | 1 << 7 | 1 << 3 | 1 << 1;
/// Memory to peripheral, the one byte again and again.
const SEND_CONTROL: u32 = 1 << 4;
const ENABLE: u32 = 1;
/// The transfer of the receiving channel is complete, or it failed.
const COMPLETE: u32 = 1 << 5;
const FAILED: u32 = 1 << 7;
/// The global flag of each of the two channels, which clears all of its flags.
const CLEAR: u32 = 1 << 4 | 1 << 8;
/// What goes out while a read by DMA comes in.
static IDLE: u8 = 0xff;
/// A read by DMA that is not done after this is given up: 65535 bytes take 30 ms.
const PATIENCE: Duration = Duration::from_millis(50);

static DONE: AtomicWaker = AtomicWaker::new();

#[unsafe(no_mangle)]
extern "C" fn DMA1_CHANNEL2_IRQ() {
    // The flag stays, for the task to see; the interrupt of it is off until the next read.
    let channel = pac::dma1(RECEIVE);
    channel
        .cr()
        .write_value(channel.cr().read() & !(1 << 3 | 1 << 1));
    DONE.wake();
}

pub struct Spi {
    /// A DMA did not finish once: the reads are polled from then on.
    stuck: bool,
}

/// Stops the two channels when a read by DMA ends, also when its future is dropped: the DMA must
/// not write to memory that is not borrowed any more.
struct Running;

impl Drop for Running {
    fn drop(&mut self) {
        pac::dma1(SEND).cr().write_value(0);
        pac::dma1(RECEIVE).cr().write_value(0);
        // SAFETY: the registers of SPI1.
        unsafe {
            while SR.read_volatile() & BSY != 0 {}
            CR2.write_volatile(0);
            // What a transfer that was given up left in the receiver, and an overrun with it:
            // `DR` and then `SR` are read.
            DR.read_volatile();
            SR.read_volatile();
        }
        pac::DMA1_IFCR.write_value(CLEAR);
        compiler_fence(Ordering::SeqCst);
    }
}

impl Spi {
    pub fn new() -> Self {
        pac::RCC.apb2enr().modify(|w| w.set_spi1(true));
        pac::RCC.ahbenr().modify(|w| w.set_dma1en(true));
        PA5.alternate(false, Speed::VeryHigh);
        PA7.alternate(false, Speed::VeryHigh);
        PA6.floating();
        // SAFETY: `CR1` of SPI1.
        unsafe { CR1.write_volatile(SETUP) };
        hw::set_priority(Irq::DMA1_CHANNEL2, Priority::P10);
        // SAFETY: the handler above is all that runs in it.
        unsafe { hw::enable(Irq::DMA1_CHANNEL2) };
        Spi { stuck: false }
    }

    /// Reads `into.len()` bytes, 1 to 65535, while `0xff` goes out, by DMA: the bytes follow each
    /// other without a pause, and the other tasks of the executor run until they are there.
    /// False if the DMA did not finish: what is in `into` is not what came then, and the reads
    /// after it are polled.
    pub async fn read_dma(&mut self, into: &mut [u8]) -> bool {
        if self.stuck || into.is_empty() || into.len() > 0xffff {
            into.fill(0xff);
            self.transfer(into);
            return true;
        }
        let (receive, send) = (pac::dma1(RECEIVE), pac::dma1(SEND));
        compiler_fence(Ordering::SeqCst);
        pac::DMA1_IFCR.write_value(CLEAR);
        receive.par().write_value(DR as u32);
        receive.mar().write_value(into.as_mut_ptr() as u32);
        receive.ndtr().write_value(into.len() as u32);
        send.par().write_value(DR as u32);
        send.mar().write_value(core::ptr::addr_of!(IDLE) as u32);
        send.ndtr().write_value(into.len() as u32);
        let running = Running;
        // The order of the manual: receive requests, the channels, send requests.
        // SAFETY: the registers of SPI1.
        unsafe { CR2.write_volatile(1) };
        receive.cr().write_value(RECEIVE_CONTROL | ENABLE);
        send.cr().write_value(SEND_CONTROL | ENABLE);
        // SAFETY: as above.
        unsafe { CR2.write_volatile(0b11) };

        let ended = poll_fn(|cx| {
            DONE.register(cx.waker());
            if pac::DMA1_ISR.read() & (COMPLETE | FAILED) != 0 {
                Poll::Ready(())
            } else {
                Poll::Pending
            }
        });
        select(ended, Timer::after(PATIENCE)).await;
        // The flags count, not what woke: the executor may come late to both.
        let status = pac::DMA1_ISR.read();
        drop(running);
        let done = status & COMPLETE != 0 && status & FAILED == 0;
        self.stuck = !done;
        done
    }

    #[inline]
    fn exchange(&mut self, byte: u8) -> u8 {
        // SAFETY: the registers of SPI1. A byte in, a byte out: nothing is left in the receiver.
        unsafe {
            while SR.read_volatile() & TXE == 0 {}
            DR.write_volatile(u32::from(byte));
            while SR.read_volatile() & RXNE == 0 {}
            DR.read_volatile() as u8
        }
    }

    pub fn write(&mut self, bytes: &[u8]) {
        for &b in bytes {
            self.exchange(b);
        }
    }

    /// Sends the bytes and puts what came meanwhile in their place.
    pub fn transfer(&mut self, bytes: &mut [u8]) {
        for b in bytes {
            *b = self.exchange(*b);
        }
    }
}
