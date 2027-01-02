//! The heap, which the AdHoc runtime takes its connection and its packs from. A list of free
//! blocks in the order of their addresses; the first that fits is taken, a block given back joins
//! its neighbours.

use core::alloc::{GlobalAlloc, Layout};
use core::cell::UnsafeCell;
use core::mem::MaybeUninit;
use core::ptr::null_mut;
use core::sync::atomic::{AtomicU32, Ordering};

use crate::hw::critical;

/// Bytes of the heap: the packs being sent, the samples of a capture (3 KB, kept) and a row of the
/// screen among them. `Diagnostics` tells what is free and the least it was.
const SIZE: usize = 9 * 1024;
/// Every block is a multiple of this and starts at one: no type of the runtime asks for more.
const UNIT: usize = 8;

struct Free {
    size: usize,
    next: *mut Free,
}

#[repr(C, align(8))]
struct Arena {
    memory: UnsafeCell<MaybeUninit<[u8; SIZE]>>,
    free: UnsafeCell<*mut Free>,
    ready: UnsafeCell<bool>,
}

// SAFETY: used only with the interrupts off.
unsafe impl Sync for Arena {}

static ARENA: Arena = Arena {
    memory: UnsafeCell::new(MaybeUninit::uninit()),
    free: UnsafeCell::new(null_mut()),
    ready: UnsafeCell::new(false),
};

static FREE: AtomicU32 = AtomicU32::new(SIZE as u32);
static LOW: AtomicU32 = AtomicU32::new(SIZE as u32);

/// The bytes free now, and the least there were.
pub fn state() -> (u32, u32) {
    (FREE.load(Ordering::Relaxed), LOW.load(Ordering::Relaxed))
}

fn rounded(size: usize) -> usize {
    size.max(UNIT).next_multiple_of(UNIT)
}

struct Heap;

// SAFETY: blocks do not overlap, are aligned to `UNIT`, and the list is used with the interrupts
// off.
unsafe impl GlobalAlloc for Heap {
    unsafe fn alloc(&self, layout: Layout) -> *mut u8 {
        if layout.align() > UNIT {
            return null_mut();
        }
        let size = rounded(layout.size());
        critical(|| {
            // SAFETY: the list holds blocks of the arena only, each at least `UNIT` long, which a
            // `Free` fits in.
            unsafe {
                let mut link = ARENA.free.get();
                if !*ARENA.ready.get() {
                    *ARENA.ready.get() = true;
                    let first = ARENA.memory.get().cast::<Free>();
                    first.write(Free {
                        size: SIZE,
                        next: null_mut(),
                    });
                    *link = first;
                }
                while !(*link).is_null() {
                    let block = *link;
                    if (*block).size >= size {
                        let left = (*block).size - size;
                        if left == 0 {
                            *link = (*block).next;
                        } else {
                            let rest = block.cast::<u8>().add(size).cast::<Free>();
                            rest.write(Free {
                                size: left,
                                next: (*block).next,
                            });
                            *link = rest;
                        }
                        let free = FREE.load(Ordering::Relaxed) - size as u32;
                        FREE.store(free, Ordering::Relaxed);
                        if free < LOW.load(Ordering::Relaxed) {
                            LOW.store(free, Ordering::Relaxed);
                        }
                        return block.cast::<u8>();
                    }
                    link = &mut (*block).next;
                }
                null_mut()
            }
        })
    }

    unsafe fn dealloc(&self, ptr: *mut u8, layout: Layout) {
        let size = rounded(layout.size());
        critical(|| {
            // SAFETY: `ptr` is a block `alloc` gave out with this layout; it goes back into the
            // list between its neighbours by address.
            unsafe {
                let block = ptr.cast::<Free>();
                let mut link = ARENA.free.get();
                let mut before: *mut Free = null_mut();
                while !(*link).is_null() && *link < block {
                    before = *link;
                    link = &mut (**link).next;
                }
                block.write(Free { size, next: *link });
                *link = block;
                let next = (*block).next;
                if !next.is_null() && block.cast::<u8>().add(size) == next.cast::<u8>() {
                    (*block).size += (*next).size;
                    (*block).next = (*next).next;
                }
                if !before.is_null()
                    && before.cast::<u8>().add((*before).size) == block.cast::<u8>()
                {
                    (*before).size += (*block).size;
                    (*before).next = (*block).next;
                }
                FREE.fetch_add(size as u32, Ordering::Relaxed);
            }
        });
    }
}

#[global_allocator]
static HEAP: Heap = Heap;
