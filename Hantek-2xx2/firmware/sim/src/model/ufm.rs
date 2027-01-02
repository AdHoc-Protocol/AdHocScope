//! The configuration port of the FPGA, chip select PB4: the status and the 768 bytes of the UFM with
//! a calibration of a made up unit, `docs/calibration.md`. Its offsets and gains are those the model
//! of the front end uses.

use super::signal::{GND_LEVEL, OFFSET_MIDDLE, OFFSET_SPAN};

/// The serial number; its end `-70` makes the model a 2x72.
const SERIAL: &[u8] = b"T2D72SIM0001-70";

pub struct Ufm {
    record: [u8; 768],
    /// The first byte of the frame.
    command: u8,
    /// Bytes read of this frame so far.
    read: usize,
}

impl Ufm {
    pub fn new() -> Self {
        let mut record = [0; 768];
        let mut put = |at: usize, value: u32| record[at..at + 4].copy_from_slice(&value.to_le_bytes());
        // CaliResult: offset DAC of the middle and of four divisions either way, GND.
        for mode in 0..2 {
            for ch in 0..2 {
                for scale in 0..10 {
                    let at = 4 * ((mode * 2 + ch) * 10 + scale);
                    let zero = u32::from(OFFSET_MIDDLE[scale]);
                    let span = u32::from(OFFSET_SPAN[scale]);
                    put(at, zero);
                    put(160 + at, zero + span);
                    put(320 + at, zero - span);
                    // CaliParam: the gains, all 1.
                    put(504 + 4 + at, 1.0f32.to_bits());
                }
            }
        }
        put(480, GND_LEVEL as u32);
        put(484, GND_LEVEL as u32);
        record[504 + 184..504 + 184 + SERIAL.len()].copy_from_slice(SERIAL);
        // The flags of CaliParam and CaliResult; no factors of the current ranges.
        record[756] = 1;
        record[757] = 1;
        Self {
            record,
            command: 0,
            read: 0,
        }
    }

    pub fn begin(&mut self) {
        self.command = 0;
        self.read = 0;
    }

    pub fn write(&mut self, bytes: &[u8]) {
        if self.command == 0 {
            self.command = bytes.first().copied().unwrap_or(0);
        }
    }

    pub fn transfer(&mut self, bytes: &mut [u8]) {
        match self.command {
            // Status: ready, not busy.
            0x3c => bytes.fill(0),
            // A dummy page, then the record.
            0xca => {
                for byte in bytes {
                    *byte = match self.read.checked_sub(16) {
                        None => 0,
                        Some(at) => self.record.get(at).copied().unwrap_or(0),
                    };
                    self.read += 1;
                }
            }
            _ => bytes.fill(0xff),
        }
    }
}
