//! In place of `src/mcu.rs`, which reads the identification of the processor.

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Kind {
    St,
    Arm,
    GigaDevice,
    NoJep106,
}

#[derive(Clone, Copy, Debug)]
pub struct Mcu {
    pub j_id: u32,
    pub kind: Kind,
}

pub fn detect() -> Mcu {
    Mcu {
        j_id: 0x477,
        kind: Kind::Arm,
    }
}
