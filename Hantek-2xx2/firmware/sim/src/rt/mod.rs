//! In place of `src/rt/mod.rs`: one executor on the one firmware thread, which sleeps until the next
//! `Timer` or something from the network. `futures` and `sync` are the firmware's own.

#[path = "../../../src/rt/futures.rs"]
pub mod futures;
#[path = "../../../src/rt/sync.rs"]
pub mod sync;
pub mod time;

use core::future::Future;
use core::pin::Pin;
use core::sync::atomic::{AtomicBool, Ordering};
use core::task::{Context, RawWaker, RawWakerVTable, Waker};

use crate::hw::Priority;

pub const MAIN: usize = 0;
pub const KEYS: usize = 1;
pub const POWER: usize = 2;
pub const COUNT: usize = 3;

static WOKEN: AtomicBool = AtomicBool::new(false);

pub fn wake(_executor: usize) {
    WOKEN.store(true, Ordering::Release);
}

pub fn executor_of(_cx: &Context) -> usize {
    MAIN
}

const VTABLE: RawWakerVTable = RawWakerVTable::new(
    |data| RawWaker::new(data, &VTABLE),
    |_| wake(MAIN),
    |_| wake(MAIN),
    |_| {},
);

/// Polls `future` when it was woken, its deadline passed or the network has something.
pub fn run(mut future: Pin<&mut dyn Future<Output = ()>>, mut after_poll: impl FnMut()) -> ! {
    // SAFETY: the functions of the table do nothing with the data.
    let waker = unsafe { Waker::from_raw(RawWaker::new(core::ptr::null(), &VTABLE)) };
    let mut cx = Context::from_waker(&waker);
    loop {
        WOKEN.store(false, Ordering::Release);
        time::clear_alarm();
        if future.as_mut().poll(&mut cx).is_ready() {
            std::process::exit(0);
        }
        after_poll();
        if !WOKEN.load(Ordering::Acquire) {
            crate::net::wait(time::until_alarm());
        }
    }
}

/// The executor of an interrupt: nothing runs in one here.
pub struct Interrupt;

impl Interrupt {
    pub const fn new(_n: usize) -> Self {
        Self
    }

    /// # Safety
    /// Nothing to keep: the future is not used.
    pub unsafe fn start(&self, _future: Pin<&mut dyn Future<Output = ()>>, _priority: Priority) {}

    pub fn on_interrupt(&self) {}
}
