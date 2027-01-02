//! What runs the tasks: two kinds of executor, time and what tasks tell each other with. In place of
//! the crates of embassy, only what this firmware uses.
//!
//! A task is a future. The futures of one executor are joined into one, which is polled whole when
//! any of them was woken: there are few of them, and a poll that finds nothing to do is cheap.
//!
//! * The main executor is thread mode: `run`, which never returns.
//! * The two others run in an interrupt that no peripheral of the board uses: `Interrupt::start`.

pub mod futures;
pub mod sync;
pub mod time;

use core::cell::UnsafeCell;
use core::future::Future;
use core::pin::Pin;
use core::sync::atomic::{AtomicBool, Ordering};
use core::task::{Context, RawWaker, RawWakerVTable, Waker};

use crate::hw::{self, Irq, Priority};

/// The executors, by the number their wakers carry.
pub const MAIN: usize = 0;
pub const KEYS: usize = 1;
pub const POWER: usize = 2;
pub const COUNT: usize = 3;

/// The interrupts of the executors 1 and 2: UART4 and USART3 are not wired on the board.
const IRQS: [Irq; COUNT] = [Irq(0), Irq::UART4, Irq::USART3];

/// Executor `n` was woken since it polled.
static WOKEN: [AtomicBool; COUNT] = [const { AtomicBool::new(false) }; COUNT];

/// Has executor `n` poll again.
pub fn wake(n: usize) {
    WOKEN[n].store(true, Ordering::Release);
    if n == MAIN {
        hw::sev();
    } else {
        hw::pend(IRQS[n]);
    }
}

/// The number of the executor whose task is polled with `cx`.
pub fn executor_of(cx: &Context) -> usize {
    cx.waker().data() as usize
}

const VTABLE: RawWakerVTable = RawWakerVTable::new(
    |data| RawWaker::new(data, &VTABLE),
    |data| wake(data as usize),
    |data| wake(data as usize),
    |_| {},
);

fn waker(n: usize) -> Waker {
    // SAFETY: the data is a number, and the functions above keep the contract of a waker.
    unsafe { Waker::from_raw(RawWaker::new(n as *const (), &VTABLE)) }
}

/// The main executor. The future is polled when it was woken, and the core sleeps in between.
pub fn run(future: Pin<&mut dyn Future<Output = ()>>) -> ! {
    let waker = waker(MAIN);
    let mut cx = Context::from_waker(&waker);
    let mut future = future;
    let mut done = false;
    loop {
        WOKEN[MAIN].store(false, Ordering::Release);
        if !done {
            done = future.as_mut().poll(&mut cx).is_ready();
        }
        // An event set between the load and `wfe` sets the event register: `wfe` returns then.
        if !WOKEN[MAIN].load(Ordering::Acquire) {
            hw::wfe();
        }
    }
}

/// An executor in an interrupt. It runs above the main executor, and below what has a higher
/// priority.
pub struct Interrupt {
    n: usize,
    future: UnsafeCell<Option<*mut dyn Future<Output = ()>>>,
    done: AtomicBool,
}

// SAFETY: `future` is written by `start` before the interrupt is enabled, and used by the interrupt
// only after.
unsafe impl Sync for Interrupt {}

impl Interrupt {
    pub const fn new(n: usize) -> Self {
        Self {
            n,
            future: UnsafeCell::new(None),
            done: AtomicBool::new(false),
        }
    }

    /// Runs `future` in the interrupt of this executor from now on.
    ///
    /// # Safety
    /// `future` must stay where it is for as long as the program runs: it lives in the frame of
    /// `main`, which does not return. Once only.
    pub unsafe fn start(&self, future: Pin<&mut dyn Future<Output = ()>>, priority: Priority) {
        // SAFETY: the interrupt is not enabled yet.
        unsafe {
            let future: *mut (dyn Future<Output = ()> + '_) = future.get_unchecked_mut();
            *self.future.get() = Some(core::mem::transmute::<
                *mut (dyn Future<Output = ()> + '_),
                *mut (dyn Future<Output = ()> + 'static),
            >(future));
            hw::set_priority(IRQS[self.n], priority);
            hw::enable(IRQS[self.n]);
        }
        wake(self.n);
    }

    /// The interrupt handler.
    pub fn on_interrupt(&self) {
        if self.done.load(Ordering::Relaxed) {
            return;
        }
        let waker = waker(self.n);
        let mut cx = Context::from_waker(&waker);
        // SAFETY: only this interrupt uses the future, and it does not nest with itself.
        if let Some(future) = unsafe { *self.future.get() } {
            let future = unsafe { Pin::new_unchecked(&mut *future) };
            if future.poll(&mut cx).is_ready() {
                self.done.store(true, Ordering::Relaxed);
            }
        }
    }
}
