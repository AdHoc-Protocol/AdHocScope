//! `FxHasher` and `FxBuildHasher`: a multiply and a rotate for each word.

#![no_std]

use core::hash::{BuildHasher, Hasher};

#[derive(Default, Clone, Copy)]
pub struct FxHasher {
    hash: usize,
}

const SEED: usize = 0x9e37_79b9;

impl FxHasher {
    #[inline]
    fn add(&mut self, word: usize) {
        self.hash = (self.hash.rotate_left(5) ^ word).wrapping_mul(SEED);
    }
}

impl Hasher for FxHasher {
    fn write(&mut self, bytes: &[u8]) {
        for &b in bytes {
            self.add(usize::from(b));
        }
    }

    #[inline]
    fn write_u8(&mut self, i: u8) {
        self.add(usize::from(i));
    }

    #[inline]
    fn write_u16(&mut self, i: u16) {
        self.add(usize::from(i));
    }

    #[inline]
    fn write_u32(&mut self, i: u32) {
        self.add(i as usize);
    }

    #[inline]
    fn write_u64(&mut self, i: u64) {
        self.add(i as usize);
        self.add((i >> 32) as usize);
    }

    #[inline]
    fn write_usize(&mut self, i: usize) {
        self.add(i);
    }

    #[inline]
    fn finish(&self) -> u64 {
        self.hash as u64
    }
}

#[derive(Default, Clone, Copy)]
pub struct FxBuildHasher;

impl BuildHasher for FxBuildHasher {
    type Hasher = FxHasher;

    #[inline]
    fn build_hasher(&self) -> FxHasher {
        FxHasher::default()
    }
}
