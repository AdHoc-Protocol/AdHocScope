//! The few ways of waiting for more than one thing.
//!
//! Each is a future of its own, not an `async fn`: that keeps every future it is given twice, once
//! as the argument and once pinned, and four of them one in another took a megabyte.

use core::future::Future;
use core::pin::Pin;
use core::task::{Context, Poll};

use super::time::{Duration, Instant, Timer};

pub enum Either<A, B> {
    First(A),
    Second(B),
}

/// The first of the two to be done; the other one is dropped.
pub struct Select<A, B> {
    a: A,
    b: B,
}

pub fn select<A: Future, B: Future>(a: A, b: B) -> Select<A, B> {
    Select { a, b }
}

impl<A: Future, B: Future> Future for Select<A, B> {
    type Output = Either<A::Output, B::Output>;

    fn poll(self: Pin<&mut Self>, cx: &mut Context<'_>) -> Poll<Self::Output> {
        // SAFETY: `a` and `b` are not moved out of the pinned `self`.
        let this = unsafe { self.get_unchecked_mut() };
        if let Poll::Ready(v) = unsafe { Pin::new_unchecked(&mut this.a) }.poll(cx) {
            return Poll::Ready(Either::First(v));
        }
        if let Poll::Ready(v) = unsafe { Pin::new_unchecked(&mut this.b) }.poll(cx) {
            return Poll::Ready(Either::Second(v));
        }
        Poll::Pending
    }
}

/// One of the two of a `Join`: running, or done with what it gave.
struct Side<F: Future> {
    future: F,
    output: Option<F::Output>,
}

impl<F: Future> Side<F> {
    fn new(future: F) -> Self {
        Self {
            future,
            output: None,
        }
    }

    /// Whether it is done.
    ///
    /// # Safety
    /// `self` must be pinned.
    unsafe fn poll(&mut self, cx: &mut Context<'_>) -> bool {
        if self.output.is_none() {
            // SAFETY: the caller's.
            let future = unsafe { Pin::new_unchecked(&mut self.future) };
            if let Poll::Ready(v) = future.poll(cx) {
                self.output = Some(v);
            }
        }
        self.output.is_some()
    }
}

/// Both of them, side by side.
pub struct Join<A: Future, B: Future> {
    a: Side<A>,
    b: Side<B>,
}

pub fn join<A: Future, B: Future>(a: A, b: B) -> Join<A, B> {
    Join {
        a: Side::new(a),
        b: Side::new(b),
    }
}

impl<A: Future, B: Future> Future for Join<A, B> {
    type Output = (A::Output, B::Output);

    fn poll(self: Pin<&mut Self>, cx: &mut Context<'_>) -> Poll<Self::Output> {
        // SAFETY: the futures are not moved out of the pinned `self`, only what they gave is.
        let this = unsafe { self.get_unchecked_mut() };
        // Both, whatever the first one says.
        let a = unsafe { this.a.poll(cx) };
        let b = unsafe { this.b.poll(cx) };
        if a && b
            && let (Some(a), Some(b)) = (this.a.output.take(), this.b.output.take())
        {
            return Poll::Ready((a, b));
        }
        Poll::Pending
    }
}

/// Lets the other tasks of the executor run once.
pub fn yield_now() -> impl Future<Output = ()> {
    struct Yield(bool);
    impl Future for Yield {
        type Output = ();
        fn poll(mut self: Pin<&mut Self>, cx: &mut Context<'_>) -> Poll<()> {
            if self.0 {
                Poll::Ready(())
            } else {
                self.0 = true;
                cx.waker().wake_by_ref();
                Poll::Pending
            }
        }
    }
    Yield(false)
}

/// The deadline passed first.
#[derive(Debug)]
pub struct Timeout;

/// A future with a deadline.
pub struct Deadline<F> {
    inner: Select<F, Timer>,
}

pub fn with_deadline<F: Future>(at: Instant, future: F) -> Deadline<F> {
    Deadline {
        inner: select(future, Timer::at(at)),
    }
}

pub fn with_timeout<F: Future>(d: Duration, future: F) -> Deadline<F> {
    with_deadline(Instant::now() + d, future)
}

impl<F: Future> Future for Deadline<F> {
    type Output = Result<F::Output, Timeout>;

    fn poll(self: Pin<&mut Self>, cx: &mut Context<'_>) -> Poll<Self::Output> {
        // SAFETY: `inner` is not moved out of the pinned `self`.
        let inner = unsafe { self.map_unchecked_mut(|d| &mut d.inner) };
        inner.poll(cx).map(|either| match either {
            Either::First(v) => Ok(v),
            Either::Second(()) => Err(Timeout),
        })
    }
}
