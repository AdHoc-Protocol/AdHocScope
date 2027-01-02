//! What tasks and interrupt handlers tell each other with. Everything is kept by turning the
//! interrupts off for the few instructions it takes.
//!
//! A future of one of these keeps one waker. A second one that waits wakes the first, which polls
//! again and takes the place back: both go on, at the price of some polls. Within one executor the
//! two wakers are the same, and this does not happen.

use core::cell::{Cell, RefCell};
use core::future::poll_fn;
use core::task::{Context, Poll, Waker};

use crate::hw::CriticalCell;

/// A cell that is only used with the interrupts off.
pub type Mutex<T> = CriticalCell<T>;

/// A cell that is only used by one executor: the interrupts stay as they are.
pub struct LocalMutex<T>(T);

// SAFETY: the one user of this, the screen of `fpga`, is of the main executor, as is what reads it.
unsafe impl<T> Sync for LocalMutex<T> {}

impl<T> LocalMutex<T> {
    pub const fn new(value: T) -> Self {
        Self(value)
    }

    pub fn lock<R>(&self, f: impl FnOnce(&T) -> R) -> R {
        f(&self.0)
    }
}

fn register(slot: &mut Option<Waker>, cx: &Context) {
    match slot {
        Some(old) if old.will_wake(cx.waker()) => {}
        _ => {
            if let Some(old) = slot.replace(cx.waker().clone()) {
                old.wake();
            }
        }
    }
}

fn wake(slot: &mut Option<Waker>) {
    if let Some(waker) = slot.take() {
        waker.wake();
    }
}

/// The waker of one task that waits for an interrupt.
pub struct AtomicWaker(CriticalCell<Cell<Option<Waker>>>);

impl AtomicWaker {
    pub const fn new() -> Self {
        Self(CriticalCell::new(Cell::new(None)))
    }

    pub fn register(&self, waker: &Waker) {
        self.0.lock(|cell| cell.set(Some(waker.clone())));
    }

    pub fn wake(&self) {
        if let Some(waker) = self.0.lock(|cell| cell.take()) {
            waker.wake();
        }
    }
}

struct SignalState<T> {
    value: Option<T>,
    waker: Option<Waker>,
}

/// The last value one task told another.
pub struct Signal<T>(CriticalCell<RefCell<SignalState<T>>>);

impl<T> Signal<T> {
    pub const fn new() -> Self {
        Self(CriticalCell::new(RefCell::new(SignalState {
            value: None,
            waker: None,
        })))
    }

    pub fn signal(&self, value: T) {
        self.0.lock(|s| {
            let mut s = s.borrow_mut();
            s.value = Some(value);
            wake(&mut s.waker);
        });
    }

    pub fn reset(&self) {
        self.0.lock(|s| s.borrow_mut().value = None);
    }

    pub async fn wait(&self) -> T {
        poll_fn(|cx| {
            self.0.lock(|s| {
                let mut s = s.borrow_mut();
                match s.value.take() {
                    Some(v) => Poll::Ready(v),
                    None => {
                        register(&mut s.waker, cx);
                        Poll::Pending
                    }
                }
            })
        })
        .await
    }
}

struct Queue<T, const N: usize> {
    items: [Option<T>; N],
    first: usize,
    len: usize,
    receiver: Option<Waker>,
    sender: Option<Waker>,
}

/// A queue of `N` values.
pub struct Channel<T, const N: usize>(CriticalCell<RefCell<Queue<T, N>>>);

impl<T, const N: usize> Channel<T, N> {
    pub const fn new() -> Self {
        Self(CriticalCell::new(RefCell::new(Queue {
            items: [const { None }; N],
            first: 0,
            len: 0,
            receiver: None,
            sender: None,
        })))
    }

    /// How many wait.
    pub fn len(&self) -> usize {
        self.0.lock(|q| q.borrow().len)
    }

    fn push(q: &mut Queue<T, N>, value: T) -> Result<(), T> {
        if q.len == N {
            return Err(value);
        }
        let at = (q.first + q.len) % N;
        q.items[at] = Some(value);
        q.len += 1;
        wake(&mut q.receiver);
        Ok(())
    }

    fn pop(q: &mut Queue<T, N>) -> Option<T> {
        if q.len == 0 {
            return None;
        }
        let value = q.items[q.first].take();
        q.first = (q.first + 1) % N;
        q.len -= 1;
        wake(&mut q.sender);
        value
    }

    pub fn try_send(&self, value: T) -> Result<(), T> {
        self.0.lock(|q| Self::push(&mut q.borrow_mut(), value))
    }

    pub async fn send(&self, value: T) {
        let mut value = Some(value);
        poll_fn(|cx| {
            self.0.lock(|q| {
                let mut q = q.borrow_mut();
                let Some(v) = value.take() else {
                    return Poll::Ready(());
                };
                match Self::push(&mut q, v) {
                    Ok(()) => Poll::Ready(()),
                    Err(v) => {
                        value = Some(v);
                        register(&mut q.sender, cx);
                        Poll::Pending
                    }
                }
            })
        })
        .await
    }

    pub fn try_receive(&self) -> Option<T> {
        self.0.lock(|q| Self::pop(&mut q.borrow_mut()))
    }

    pub async fn receive(&self) -> T {
        poll_fn(|cx| {
            self.0.lock(|q| {
                let mut q = q.borrow_mut();
                match Self::pop(&mut q) {
                    Some(v) => Poll::Ready(v),
                    None => {
                        register(&mut q.receiver, cx);
                        Poll::Pending
                    }
                }
            })
        })
        .await
    }

    pub async fn ready_to_receive(&self) {
        poll_fn(|cx| {
            self.0.lock(|q| {
                let mut q = q.borrow_mut();
                if q.len != 0 {
                    Poll::Ready(())
                } else {
                    register(&mut q.receiver, cx);
                    Poll::Pending
                }
            })
        })
        .await
    }
}

/// A value one task has at a time, for longer than the interrupts may be off.
pub struct AsyncMutex<T> {
    taken: CriticalCell<RefCell<(bool, Option<Waker>)>>,
    value: core::cell::UnsafeCell<T>,
}

// SAFETY: `value` is used only through a `Guard`, of which there is one at a time.
unsafe impl<T: Send> Sync for AsyncMutex<T> {}

pub struct Guard<'a, T> {
    mutex: &'a AsyncMutex<T>,
}

impl<T> AsyncMutex<T> {
    pub const fn new(value: T) -> Self {
        Self {
            taken: CriticalCell::new(RefCell::new((false, None))),
            value: core::cell::UnsafeCell::new(value),
        }
    }

    pub fn try_lock(&self) -> Result<Guard<'_, T>, ()> {
        self.taken.lock(|t| {
            let mut t = t.borrow_mut();
            if t.0 {
                Err(())
            } else {
                t.0 = true;
                Ok(Guard { mutex: self })
            }
        })
    }

    pub async fn lock(&self) -> Guard<'_, T> {
        poll_fn(|cx| {
            self.taken.lock(|t| {
                let mut t = t.borrow_mut();
                if t.0 {
                    register(&mut t.1, cx);
                    Poll::Pending
                } else {
                    t.0 = true;
                    Poll::Ready(Guard { mutex: self })
                }
            })
        })
        .await
    }
}

impl<T> core::ops::Deref for Guard<'_, T> {
    type Target = T;
    fn deref(&self) -> &T {
        // SAFETY: this is the one guard there is.
        unsafe { &*self.mutex.value.get() }
    }
}

impl<T> core::ops::DerefMut for Guard<'_, T> {
    fn deref_mut(&mut self) -> &mut T {
        // SAFETY: as above.
        unsafe { &mut *self.mutex.value.get() }
    }
}

impl<T> Drop for Guard<'_, T> {
    fn drop(&mut self) {
        self.mutex.taken.lock(|t| {
            let mut t = t.borrow_mut();
            t.0 = false;
            wake(&mut t.1);
        });
    }
}
