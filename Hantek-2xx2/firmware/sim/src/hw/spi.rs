//! SPI1: the bytes go to the model, which knows which chip select is low.

use crate::model;

pub struct Spi;

impl Spi {
    pub fn new() -> Self {
        Spi
    }

    /// On the device the bytes come by DMA while the other tasks run; here they are there at once,
    /// and the others get a turn.
    pub async fn read_dma(&mut self, into: &mut [u8]) -> bool {
        into.fill(0xff);
        model::spi_transfer(into);
        crate::rt::futures::yield_now().await;
        true
    }

    pub fn write(&mut self, bytes: &[u8]) {
        model::spi_write(bytes);
    }

    pub fn transfer(&mut self, bytes: &mut [u8]) {
        model::spi_transfer(bytes);
    }
}
