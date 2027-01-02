//! The Network framing of AdHoc, which the viewer and its tools speak.
//!
//! A `0xFF` starts every pack and is nowhere else on the line. Behind it come the bytes of the pack
//! and their CRC-32C, high byte first, in blocks: `[n][n bytes]`, n up to 253, stands for the bytes
//! and a `0xFF` behind them, but not behind the last block of the pack; `[254][n % 255][n / 255]
//! [n bytes]` stands for the bytes alone. The receiver knows by the pack where it ends. After
//! anything that does not fit, the bytes up to the next `0xFF` are skipped.
//!
//! The generated runtime of this host comes without its framing modules
//! (`adhoc::connection::{receiver, transmitter}::framing`); this does their work until it has them.

use crate::lib::adhoc::connection::receiver::{RxHost, RxState};
use crate::lib::adhoc::connection::transmitter::{TxHost, TxState};
use crate::lib::adhoc::crc32c::crc32c;

const MARK: u8 = 0xFF;
const LONG: u8 = 254;

/// The room in front of the bytes of a pack that the encoder needs: it writes the blocks over them
/// from below.
const GAP: usize = 16;
/// The most bytes of a pack taken at once: with the CRC they go into one short block.
const CHUNK: usize = 240;
/// The room the end of a pack takes behind its bytes: the CRC and the codes of its blocks.
const TAIL: usize = 8;
/// The buffer `Sender::read` is to be given: a whole chunk and its room fit into it.
pub const STAGE: usize = 256;

/// The sending side.
pub struct Sender {
    crc: u32,
}

impl Sender {
    pub const fn new() -> Self {
        Self { crc: 0 }
    }

    /// Writes queued packs into `dst`, framed: how much. 0: there is nothing to send, or `dst` has
    /// no room for what comes next.
    pub fn read<H: TxHost>(&mut self, dst: &mut [u8], tx: &mut TxState, host: &mut H) -> usize {
        let mut at = 0;
        while at + GAP + TAIL < dst.len() {
            let raw = at + GAP;
            let room = (dst.len() - raw - TAIL).min(CHUNK);
            let (n, started, ended) = tx.read_one(&mut dst[raw..raw + room], host);
            if started {
                dst[at] = MARK;
                at += 1;
            }
            if n < 0 {
                break;
            }
            let end = raw + n as usize;
            // Before the blocks are written over them.
            self.crc = crc32c(self.crc, &dst[raw..end]);
            at = self.encode(dst, raw, end, at, ended);
            if !ended && n == 0 {
                break;
            }
        }
        at
    }

    /// Puts the bytes `raw..end` of `dst` into blocks from `at`, which is `GAP - 1` or more below
    /// them; the CRC behind them when the pack ends with them. Returns where the blocks end.
    fn encode(
        &mut self,
        dst: &mut [u8],
        mut raw: usize,
        end: usize,
        mut at: usize,
        ended: bool,
    ) -> usize {
        while let Some(n) = dst[raw..end].iter().position(|&byte| byte == MARK) {
            // A short block: its code takes the place of the 0xFF.
            dst[at] = n as u8;
            dst.copy_within(raw..raw + n, at + 1);
            at += n + 1;
            raw += n + 1;
        }
        let n = end - raw;
        if !ended {
            if n != 0 {
                dst[at] = LONG;
                dst[at + 1] = (n % 255) as u8;
                dst[at + 2] = (n / 255) as u8;
                dst.copy_within(raw..end, at + 3);
                at += n + 3;
            }
            return at;
        }
        // The bytes left and the CRC in short blocks, the last of which ends the pack.
        let mut code = at;
        at += 1;
        dst.copy_within(raw..end, at);
        at += n;
        for byte in self.crc.to_be_bytes() {
            if byte == MARK {
                dst[code] = (at - code - 1) as u8;
                code = at;
            } else {
                dst[at] = byte;
            }
            at += 1;
        }
        dst[code] = (at - code - 1) as u8;
        self.crc = 0;
        at
    }
}

/// The receiving side: takes the line a byte at a time.
pub struct Receiver {
    /// A `0xFF` came and the pack behind it is not over.
    open: bool,
    /// The bytes left of the block, 0: a code comes next.
    left: u16,
    /// The bytes of the length of a long block that are still to come.
    length: u8,
    /// The block before was a short one: a `0xFF` of the data stands before the next.
    implied: bool,
    /// The pack is whole, its CRC comes.
    whole: bool,
    crc: u32,
    /// The CRC behind the pack, as much of it as came.
    sent: u32,
    got: u8,
}

impl Receiver {
    pub const fn new() -> Self {
        Self {
            open: false,
            left: 0,
            length: 0,
            implied: false,
            whole: false,
            crc: 0,
            sent: 0,
            got: 0,
        }
    }

    /// A byte of the line. A pack whose CRC matches goes to `host`; one that is torn, not of the
    /// protocol or has another CRC is dropped, and the next `0xFF` is waited for.
    pub fn push<H: RxHost>(&mut self, byte: u8, rx: &mut RxState, host: &mut H) {
        if byte == MARK {
            if self.open {
                drop_pack(rx, host);
            }
            *self = Self::new();
            self.open = true;
            return;
        }
        if !self.open {
            return;
        }
        if self.length != 0 {
            self.left += u16::from(byte) * if self.length == 2 { 1 } else { 255 };
            self.length -= 1;
        } else if self.left != 0 {
            self.left -= 1;
            self.data(byte, rx, host);
        } else {
            // A code. The 0xFF the block before stands for comes first, and may end the pack.
            if self.implied {
                self.implied = false;
                self.data(MARK, rx, host);
                if !self.open {
                    return;
                }
            }
            if byte == LONG {
                self.length = 2;
            } else {
                self.left = u16::from(byte);
                self.implied = true;
            }
        }
    }

    /// A byte of the pack or of its CRC.
    fn data<H: RxHost>(&mut self, byte: u8, rx: &mut RxState, host: &mut H) {
        if !self.whole {
            self.crc = crc32c(self.crc, &[byte]);
            let (taken, whole) = rx.write(&[byte], host);
            if taken < 0 {
                drop_pack(rx, host);
                self.open = false;
            } else {
                self.whole = whole;
            }
            return;
        }
        self.sent = self.sent << 8 | u32::from(byte);
        self.got += 1;
        if self.got < 4 {
            return;
        }
        self.open = false;
        if self.sent != self.crc {
            drop_pack(rx, host);
        } else if rx.drop_received {
            rx.drop_received = false;
            host.on_dropped(rx);
        } else {
            host.on_received(rx);
        }
    }
}

/// Forgets the pack that is being received.
fn drop_pack<H: RxHost>(rx: &mut RxState, host: &mut H) {
    host.on_abandon();
    rx.close();
}

/// Run on a computer: `cargo test -p hantek-link --target host-tuple` in `sim/`.
#[cfg(test)]
mod tests {
    use crate::gen::__::*;
    use crate::gen::hantek2xx2_link::actor0::start as tx;
    use crate::port::{self, Command, Port};
    use alloc::sync::Arc;
    use alloc::vec::Vec;

    /// The wave table as the other side would send it, framed, taken `piece` bytes at a time.
    fn framed(samples: [u8; 512], piece: usize) -> Vec<u8> {
        let mut from = Port::new(|| {});
        let mut pack = Hantek2xx2_WaveTable::default();
        pack.samples = Some(samples);
        assert!(tx::send_hantek2xx2_wave_table(Arc::new(pack), from.connection()));
        let mut line = Vec::new();
        let mut part = [0; 64];
        loop {
            let n = from.read(&mut part[..piece]);
            line.extend_from_slice(&part[..n]);
            if n == 0 {
                return line;
            }
        }
    }

    fn received(port: &mut Port, line: &[u8]) -> Vec<[u8; 512]> {
        let mut got = Vec::new();
        for &byte in line {
            assert!(port.feed(byte));
            if let Some(command) = port::take() {
                match command {
                    Command::WaveTable(table) => got.push(table.samples.unwrap()),
                    _ => panic!("another pack"),
                }
            }
        }
        got
    }

    /// Bytes of an LCG, one in `every` of them made a `0xFF`.
    fn samples(seed: u32, every: u32) -> [u8; 512] {
        let mut state = seed;
        core::array::from_fn(|_| {
            state = state.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
            if every != 0 && (state >> 8) % every == 0 {
                0xFF
            } else {
                ((state >> 16) % 255) as u8
            }
        })
    }

    /// One test: the handlers and the mailbox are one for all ports.
    #[test]
    fn packs_go_over_the_line() {
        port::init();
        let mut to = Port::new(|| {});
        // Long blocks, short ones, empty ones; CRCs with a 0xFF come among so many.
        for seed in 0..600 {
            let every = [0, 1, 2, 7, 100, 300][seed as usize % 6];
            let table = samples(seed, every);
            let line = framed(table, [64, 9, 33, 64, 2, 64][seed as usize / 6 % 6]);
            assert_eq!(line[0], super::MARK);
            assert!(!line[1..].contains(&super::MARK), "seed {seed}");
            assert_eq!(received(&mut to, &line), [table], "seed {seed}");
        }
        // Noise, a torn pack and a distorted one are lost alone.
        let good = samples(7, 100);
        let line = framed(good, 64);
        assert_eq!(received(&mut to, &[1, 2, 3]), [] as [[u8; 512]; 0]);
        assert_eq!(received(&mut to, &line[..line.len() / 2]), [] as [[u8; 512]; 0]);
        assert_eq!(received(&mut to, &line), [good]);
        for at in [1, 2, 30, line.len() / 2, line.len() - 1] {
            let mut bad = line.clone();
            bad[at] ^= 0x10;
            assert_eq!(received(&mut to, &bad), [] as [[u8; 512]; 0], "at {at}");
            assert_eq!(received(&mut to, &line), [good], "after {at}");
        }
    }
}
