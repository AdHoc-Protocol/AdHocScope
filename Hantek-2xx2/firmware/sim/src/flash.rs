//! The flash `storage` keeps its pages in, as memory mapped where the device has it: `storage` reads
//! and programs it through raw addresses. Blank at start and gone with the process.

/// Mapped whole: the four pages of `storage` are at 0x0805e000, the granularity of Windows is 64 KB.
const BASE: usize = 0x0805_0000;
const SIZE: usize = 0x1_0000;
/// A page of the STM32F103 high density.
const PAGE: usize = 2048;

#[cfg(unix)]
fn reserve() -> *mut u8 {
    unsafe extern "C" {
        fn mmap(
            at: *mut u8,
            len: usize,
            prot: i32,
            flags: i32,
            fd: i32,
            offset: i64,
        ) -> *mut u8;
    }
    // Read and write; private, anonymous, at that address or not at all.
    const PROT: i32 = 1 | 2;
    const FLAGS: i32 = 0x02 | 0x20 | 0x10_0000;
    // SAFETY: an anonymous mapping of an address nothing else has.
    let at = unsafe { mmap(BASE as *mut u8, SIZE, PROT, FLAGS, -1, 0) };
    at
}

#[cfg(windows)]
fn reserve() -> *mut u8 {
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn VirtualAlloc(at: *mut u8, len: usize, kind: u32, protect: u32) -> *mut u8;
    }
    // Reserve and commit, read and write.
    // SAFETY: fails if the address is taken.
    unsafe { VirtualAlloc(BASE as *mut u8, SIZE, 0x3000, 0x04) }
}

pub fn map() {
    let at = reserve();
    if at as usize != BASE {
        std::eprintln!("sim: cannot map the flash at {BASE:#x}");
        std::process::exit(1);
    }
    // SAFETY: just mapped, `SIZE` bytes.
    unsafe { at.write_bytes(0xff, SIZE) };
}

/// Erases the page that holds `address`.
pub fn erase(address: u32) {
    let address = address as usize & !(PAGE - 1);
    if (BASE..BASE + SIZE).contains(&address) {
        // SAFETY: within the mapping.
        unsafe { (address as *mut u8).write_bytes(0xff, PAGE) };
    }
}
