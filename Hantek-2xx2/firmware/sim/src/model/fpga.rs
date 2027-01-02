//! The FPGA at the level of the SPI frames of `docs/fpga.md`, "Framing on PA4": register writes,
//! register reads, sample reads from the ring of 6144 bytes, the clock divider and the wave table.
//!
//! An acquisition runs in real time from the write of register 17: the pre-trigger samples are
//! filled, the trigger is waited for, `bak` samples are taken. Its samples are not kept: each byte
//! is computed from its time when it is read. So:
//!
//! - the trigger is the first crossing of the level in the direction asked, from sample `pre` on;
//!   an auto sweep without one goes on after 1500 samples or 0.53 s, the shorter, `force` at once,
//!   a normal one waits for ever;
//! - with one channel every byte is it, with both they alternate; the interleaved sampling doubles
//!   the rate and `pre`/`bak` count pairs, both as `docs/fpga.md` saw it; the two halves of the ADC
//!   are alike here;
//! - the front end is as it was at the start of the acquisition, the generator as it is now;
//! - the state bits of the status follow the states seen on a device; bit 5 is set once the ring
//!   was written round.

use super::Config;
use super::signal::{self, Front, Inputs};
use crate::rt::time::now_nanos;

const MEMORY: usize = 6144;
/// Version bytes of the FPGA of a 2C72 that shows `V07`.
const VERSION: [u8; 8] = [0x02, 0x00, 0x01, 0x09, 0x13, 0x31, 0x07, 0x00];

#[derive(Clone, Copy)]
struct Registers {
    /// 00, 01: the input stage of each channel.
    stage: [u8; 2],
    /// The relay of each stage: the coil last pulsed, low or high scales.
    relay: [bool; 2],
    control: u8,
    level: [u8; 3],
    pre: u16,
    post: u16,
    offset: [u16; 2],
    mode: u8,
    divider: u32,
    clock: u8,
    start: u8,
}

/// An acquisition that runs or is complete.
#[derive(Clone, Copy)]
struct Acquisition {
    /// When it was started, ns.
    began: u64,
    /// From a sample of a channel to the next, ps.
    period: u64,
    both: bool,
    /// The channel that is on alone.
    single: usize,
    fronts: [Front; 2],
    roll: bool,
    pre: i64,
    /// The sample of the trigger, and whether an edge was there; `None` while a normal sweep waits
    /// for one that never comes.
    trigger: Option<(i64, bool)>,
    /// The sample after the last, `u64::MAX` in a roll or without a trigger.
    end: i64,
}

pub struct Fpga {
    generator: bool,
    inputs: Inputs,
    registers: Registers,
    acquisition: Option<Acquisition>,
    /// Register 01 as it was at the last trigger.
    trigger_address: u16,
    /// The frame since the chip select went low: its bytes as far as they are of interest, and how
    /// many there were.
    frame: [u8; 1100],
    len: usize,
}

impl Fpga {
    pub fn new(config: Config) -> Self {
        Self {
            generator: config.generator,
            inputs: Inputs {
                generator: signal::Generator::new(),
                short: config.short,
            },
            registers: Registers {
                stage: [0x02; 2],
                relay: [false; 2],
                control: 0,
                level: [118, 128, 138],
                pre: 1536,
                post: 1536,
                offset: [32767; 2],
                mode: 0x04,
                divider: 99,
                clock: 49,
                start: 0,
            },
            acquisition: None,
            trigger_address: 0,
            frame: [0; 1100],
            len: 0,
        }
    }

    pub fn begin(&mut self) {
        self.len = 0;
    }

    pub fn write(&mut self, bytes: &[u8]) {
        let at = self.len.min(self.frame.len());
        let n = bytes.len().min(self.frame.len() - at);
        self.frame[at..at + n].copy_from_slice(&bytes[..n]);
        self.len += bytes.len();
    }

    /// The bytes read in the middle of a frame.
    pub fn transfer(&mut self, bytes: &mut [u8]) {
        let head = self.frame;
        match head[0] {
            0xa0 if self.len >= 2 => self.read(head[1], bytes),
            0xa4 if self.len >= 4 => {
                self.samples(usize::from(u16::from_le_bytes([head[2], head[3]])), bytes)
            }
            _ => bytes.fill(0xff),
        }
    }

    /// The frame is over: what it wrote is done.
    pub fn end(&mut self) {
        let frame = self.frame;
        let len = self.len.min(frame.len());
        match frame[..len] {
            [0xa8, register, ref value @ ..] => self.set(register, value),
            [0xc8, 0x07, value, ..] => self.registers.clock = value,
            [0x50, 0x00, ref table @ ..] if table.len() >= 1024 => {
                for (sample, pair) in self
                    .inputs
                    .generator
                    .table
                    .iter_mut()
                    .zip(table.as_chunks::<2>().0)
                {
                    *sample = i16::from_be_bytes(*pair);
                }
            }
            _ => {}
        }
    }

    fn set(&mut self, register: u8, value: &[u8]) {
        let r = &mut self.registers;
        let mut bytes = [0; 4];
        let n = value.len().min(4);
        bytes[..n].copy_from_slice(&value[..n]);
        let word = u32::from_le_bytes(bytes);
        match register {
            0x00 | 0x01 => {
                let ch = usize::from(register);
                r.stage[ch] = word as u8;
                // The coils: 0x01 of the low scales, 0x08 of the high ones.
                if word & 0x01 != 0 {
                    r.relay[ch] = false;
                } else if word & 0x08 != 0 {
                    r.relay[ch] = true;
                }
            }
            0x02 => {
                r.control = word as u8;
                self.inputs.generator.output = word & 0x40 != 0;
            }
            0x03 => r.level = [bytes[0], bytes[1], bytes[2]],
            0x06 => r.pre = word as u16,
            0x08 => r.post = word as u16,
            0x0a => r.offset[0] = word as u16,
            0x0c => r.offset[1] = word as u16,
            0x0e => r.mode = word as u8,
            0x0f => r.divider = word,
            0x17 => {
                r.start = word as u8;
                self.start();
            }
            0x18 => self.inputs.generator.word = word,
            0x1c => self.inputs.generator.amplitude = word as u16,
            0x1e => self.inputs.generator.offset = word as u16,
            _ => {}
        }
    }

    fn front(&self, ch: usize) -> Front {
        let r = &self.registers;
        let stage = r.stage[ch];
        let gain = stage & 0xe0;
        let scale = signal::scale_of(gain, r.relay[ch]).unwrap_or(5);
        let middle = i32::from(signal::OFFSET_MIDDLE[scale]);
        let span = i32::from(signal::OFFSET_SPAN[scale]);
        let position = (i32::from(r.offset[ch]) - middle) * 100 / span;
        let ac = stage & 0x10 == 0;
        Front {
            off: stage & 0x02 != 0,
            ground: gain == 0xe0,
            ac,
            scale,
            position,
            mean: if ac { self.inputs.mean(ch) } else { 0.0 },
        }
    }

    /// The sample `i` of channel `ch` of an acquisition.
    fn sample(&self, a: &Acquisition, ch: usize, i: i64) -> u8 {
        let t = (a.began as f64 * 1e-9) + (i as f64) * (a.period as f64 * 1e-12);
        a.fronts[ch].code(self.inputs.volts(ch, t), signal::noise(ch, i))
    }

    fn start(&mut self) {
        let r = self.registers;
        let interleaved = r.mode & 0x01 != 0;
        let mut period = 2000 * (u64::from(r.clock) + 1) * (u64::from(r.divider) + 1);
        if interleaved {
            period /= 2;
        }
        let pairs = if interleaved { 2 } else { 1 };
        let both = r.mode & 0x0c == 0x0c;
        let single = usize::from(r.mode & 0x0c == 0x08);
        let mut a = Acquisition {
            began: now_nanos(),
            period,
            both,
            single,
            fronts: [self.front(0), self.front(1)],
            roll: r.start & 0x02 != 0,
            pre: i64::from(r.pre) * pairs,
            trigger: None,
            end: i64::MAX,
        };
        if !a.roll {
            a.trigger = self.trigger(&a);
            if let Some((at, _)) = a.trigger {
                let mut end = at + i64::from(r.post) * pairs;
                // One channel: the write address counts pairs of bytes.
                if !a.both {
                    end += end & 1;
                }
                a.end = end;
            }
        }
        self.acquisition = Some(a);
    }

    fn trigger(&self, a: &Acquisition) -> Option<(i64, bool)> {
        let r = &self.registers;
        if r.control & 0x04 != 0 {
            return Some((a.pre, false));
        }
        let ch = if a.both {
            usize::from(r.control & 0x01 == 0)
        } else {
            a.single
        };
        // An edge counts once the signal was beyond the threshold on its other side: what the two thresholds of
        // register 03 are for, as far as is guessed here.
        let [low, level, high] = r.level;
        let crosses = |before: u8, after: u8| {
            let rising = before < level && after >= level;
            let falling = before > level && after <= level;
            match r.control & 0x18 {
                0x08 => falling,
                0x10 => rising || falling,
                _ => rising,
            }
        };
        let auto = r.start & 0x01 != 0;
        let wait = (530_000_000_000 / a.period as i64).clamp(1, 1500);
        // One period of the signal and a little more, in samples, searched in steps of at most
        // 1/4096 of it, then to the sample.
        let samples = self.inputs.period(ch) / (a.period as f64 * 1e-12);
        let step = ((samples / 4096.0) as i64).max(1);
        let mut horizon = a.pre + (samples * 1.2) as i64 + 64;
        if step == 1 {
            horizon = horizon.min(a.pre + 8192);
        }
        if auto {
            horizon = horizon.min(a.pre + wait);
        }
        let mut before = self.sample(a, ch, a.pre - 1);
        let mut at = a.pre;
        // Whether the signal was below the lower threshold, and above the upper one, in the period before the trigger may
        // come and since.
        let back = (samples as i64).clamp(1, a.pre.max(1));
        let (mut below, mut above) = (before < low, before > high);
        let mut i = a.pre - back;
        while i < a.pre {
            let v = self.sample(a, ch, i);
            (below, above) = (below || v < low, above || v > high);
            i += step;
        }
        while at <= horizon {
            let now = self.sample(a, ch, at);
            (below, above) = (below || now < low, above || now > high);
            let armed = if now >= before { below } else { above };
            if crosses(before, now) && armed {
                let (mut low, mut low_value, mut high) = (at - step, before, at);
                if step == 1 {
                    return Some((at, true));
                }
                low = low.max(a.pre - 1);
                while high - low > 1 {
                    let middle = low + (high - low) / 2;
                    let value = self.sample(a, ch, middle);
                    if crosses(low_value, value) {
                        high = middle;
                    } else {
                        (low, low_value) = (middle, value);
                    }
                }
                return Some((high, true));
            }
            before = now;
            at += step;
        }
        auto.then_some((a.pre + wait, false))
    }

    /// Samples taken since the start.
    fn taken(a: &Acquisition) -> i64 {
        let ps = u128::from(now_nanos().saturating_sub(a.began)) * 1000;
        (ps / u128::from(a.period)) as i64
    }

    /// Of the acquisition: the samples written, and the status.
    fn status(&mut self) -> (i64, u8) {
        let generator = if self.generator { 0x40 } else { 0 };
        let Some(a) = self.acquisition else {
            // As seen after power on.
            return (0, 0x13 | generator);
        };
        let taken = Self::taken(&a);
        let written = if a.roll { taken } else { taken.min(a.end) };
        let per_sample = if a.both { 2 } else { 1 };
        let wrapped = if written * per_sample >= MEMORY as i64 { 0x20 } else { 0 };
        if a.roll {
            return (written, wrapped | generator);
        }
        let triggered = a.trigger.filter(|&(at, _)| written >= at);
        if let Some((at, _)) = triggered {
            let per_pair = 2 / per_sample;
            self.trigger_address = ((at / per_pair) % (MEMORY as i64 / 2)) as u16;
        }
        let (state, complete) = if written < a.pre {
            (1, false)
        } else if triggered.is_none() {
            (2, false)
        } else if written < a.end {
            (3, false)
        } else {
            (4, true)
        };
        let status = state << 2
            | u8::from(complete) << 1
            | u8::from(triggered.is_some_and(|(_, edge)| edge))
            | wrapped
            | generator;
        (written, status)
    }

    /// The write address, in pairs of bytes.
    fn end_address(&mut self) -> u16 {
        let (written, _) = self.status();
        let Some(a) = self.acquisition else { return 0 };
        let per_sample = if a.both { 2 } else { 1 };
        ((written * per_sample / 2) % (MEMORY as i64 / 2)) as u16
    }

    fn read(&mut self, register: u8, value: &mut [u8]) {
        let mut give = |bytes: &[u8]| {
            for (to, &from) in value.iter_mut().zip(bytes) {
                *to = from;
            }
        };
        match register {
            0x00 => {
                let (_, status) = self.status();
                give(&[status]);
            }
            0x01 => {
                self.status();
                give(&self.trigger_address.to_le_bytes());
            }
            0x03 => give(&self.end_address().to_le_bytes()),
            0x05 => give(&VERSION),
            _ => give(&[0; 8]),
        }
    }

    /// Bytes of the ring from a byte address: for each the latest sample written there.
    fn samples(&mut self, address: usize, bytes: &mut [u8]) {
        let (written, _) = self.status();
        let Some(a) = self.acquisition else {
            bytes.fill(128);
            return;
        };
        let per_sample: i64 = if a.both { 2 } else { 1 };
        let end = written * per_sample;
        for (n, byte) in bytes.iter_mut().enumerate() {
            let at = ((address + n) % MEMORY) as i64;
            let latest = end - 1 - (end - 1 - at).rem_euclid(MEMORY as i64);
            let (ch, i) = if a.both {
                (latest.rem_euclid(2) as usize, latest.div_euclid(2))
            } else {
                (a.single, latest)
            };
            *byte = self.sample(&a, ch, i);
        }
    }
}
