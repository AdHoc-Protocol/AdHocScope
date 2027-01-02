//! The signals at the inputs, and the analog front end as far as the registers of the FPGA set it.
//!
//! Channel 1 is on the output of the device's own generator, as with a probe clipped to it; while
//! the output is off it is on a square wave of 1 kHz from 0 V to 2 V. Channel 2 is on a sine of
//! 2.5 kHz and 1 V peak. Both are 0 V with `--short`. All have a count of noise now and then.

/// V/div in mV, offset DAC of the middle and its change for four divisions up, by scale: the values
/// of `docs/calibration.md` the firmware falls back to, and which `ufm` puts into the calibration.
pub const SCALE_MV: [i32; 10] = [10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000];
pub const OFFSET_MIDDLE: [u16; 10] = [
    33407, 33983, 35711, 38655, 44543, 33399, 33967, 35135, 38655, 44543,
];
pub const OFFSET_SPAN: [u16; 10] = [512, 1024, 2560, 5184, 10368, 512, 1024, 2560, 5184, 10368];
/// Where a grounded input reads, from the middle.
pub const GND_LEVEL: i32 = -116;

/// The generator as its registers have it.
pub struct Generator {
    /// Register 18, the phase increment at 250 MHz.
    pub word: u32,
    /// Registers 1c and 1e.
    pub amplitude: u16,
    pub offset: u16,
    /// Bit 6 of register 02.
    pub output: bool,
    /// One period as written: 512 samples, negated by the firmware.
    pub table: [i16; 512],
}

impl Generator {
    pub const fn new() -> Self {
        Self {
            word: 0,
            amplitude: 0,
            offset: 32767,
            output: false,
            table: [0; 512],
        }
    }

    fn on(&self) -> bool {
        self.output && self.amplitude != 0 && self.word != 0
    }

    fn hz(&self) -> f64 {
        f64::from(self.word) * 250e6 / 4_294_967_296.0
    }

    /// Volts of amplitude and offset: the codes are of a full scale of 2.5 V, and a positive offset
    /// takes its code down.
    fn volts(&self) -> (f64, f64) {
        (
            f64::from(self.amplitude) * 2.5 / 32767.0,
            (32767.0 - f64::from(self.offset)) * 2.5 / 32767.0,
        )
    }

    /// The output stage inverts what the table has.
    fn sample(&self, index: usize) -> f64 {
        -f64::from(self.table[index & 511]) / 32767.0
    }
}

pub struct Inputs {
    pub generator: Generator,
    pub short: bool,
}

impl Inputs {
    /// Volts at input `ch` at `t` seconds.
    pub fn volts(&self, ch: usize, t: f64) -> f64 {
        if self.short {
            return 0.0;
        }
        match ch {
            0 if self.generator.on() => {
                let phase = (t * self.generator.hz()).rem_euclid(1.0);
                let (amplitude, offset) = self.generator.volts();
                offset + amplitude * self.generator.sample((phase * 512.0) as usize)
            }
            0 => {
                if (t * 1000.0).rem_euclid(1.0) < 0.5 {
                    2.0
                } else {
                    0.0
                }
            }
            _ => (t * 2500.0 * core::f64::consts::TAU).sin(),
        }
    }

    /// The period of input `ch` in seconds.
    pub fn period(&self, ch: usize) -> f64 {
        match ch {
            0 if self.generator.on() => 1.0 / self.generator.hz(),
            0 => 1e-3,
            _ => 4e-4,
        }
    }

    /// The mean of input `ch`, which AC coupling takes away.
    pub fn mean(&self, ch: usize) -> f64 {
        if self.short {
            return 0.0;
        }
        match ch {
            0 if self.generator.on() => {
                let (amplitude, offset) = self.generator.volts();
                let sum: f64 = (0..512).map(|i| self.generator.sample(i)).sum();
                offset + amplitude * sum / 512.0
            }
            0 => 1.0,
            _ => 0.0,
        }
    }
}

/// The front end of a channel, as registers 00/01 and 0a/0c set it.
#[derive(Clone, Copy)]
pub struct Front {
    pub off: bool,
    pub ground: bool,
    pub ac: bool,
    /// V/div index, 0 to 9.
    pub scale: usize,
    /// Position by the offset DAC, in counts above the middle.
    pub position: i32,
    /// With AC coupling.
    pub mean: f64,
}

/// The V/div index from the gain code of the register and the relay, which latches.
pub fn scale_of(gain: u8, high: bool) -> Option<usize> {
    const LOW: [u8; 5] = [0x80, 0xc0, 0x20, 0x00, 0x60];
    const HIGH: [u8; 5] = [0x80, 0xc0, 0x40, 0x00, 0x60];
    let (codes, first) = if high { (HIGH, 5) } else { (LOW, 0) };
    codes.iter().position(|&c| c == gain).map(|n| first + n)
}

/// A count of noise for sample `i` of channel `ch`: one in eight either way.
pub fn noise(ch: usize, i: i64) -> i32 {
    let h = (i as u64)
        .wrapping_add((ch as u64) << 40)
        .wrapping_mul(0x9e37_79b9_7f4a_7c15)
        >> 61;
    match h {
        0 => -1,
        1 => 1,
        _ => 0,
    }
}

impl Front {
    /// What the ADC gives for `volts` at the input.
    pub fn code(&self, volts: f64, noise: i32) -> u8 {
        let code = if self.off {
            128
        } else if self.ground {
            128 + GND_LEVEL
        } else {
            let volts = if self.ac { volts - self.mean } else { volts };
            let counts = volts * 25_000.0 / f64::from(SCALE_MV[self.scale]);
            128 + counts.round() as i32 + self.position
        };
        (code + noise).clamp(0, 255) as u8
    }
}
