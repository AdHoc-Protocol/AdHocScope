//! In place of `src/lcd.rs`: the panel is a picture of 320 by 240 in memory, which `ReadScreen`
//! reads back row by row.

use std::sync::atomic::{AtomicU32, Ordering};

use crate::gfx::{DrawTarget, OriginDimensions, Pixel, Rectangle, Rgb565, Size};

pub const WIDTH: u16 = 320;
pub const HEIGHT: u16 = 240;
pub const BACKLIGHT_STEP: u32 = 60;
/// The background of the stock firmware.
const GREY: u16 = 0x528a;

/// Rows read by `read_row` since the start.
pub static ROWS_READ: AtomicU32 = AtomicU32::new(0);

pub struct Lcd {
    /// Row by row from the top.
    pixels: Vec<u16>,
}

impl Lcd {
    pub async fn new() -> Self {
        let pixels = crate::count::uncounted(|| vec![GREY; usize::from(WIDTH) * usize::from(HEIGHT)]);
        Self { pixels }
    }

    /// Told on the console: the script of the chain looks for the level of the screen that is off.
    pub fn set_backlight(&mut self, level: u32) {
        println!("panel: backlight {level}");
    }

    /// `pixels` in the order of the panel: column by column from the left, each from the bottom up;
    /// `top` from the top of the screen.
    pub fn blit(&mut self, x: u16, top: u16, width: u16, height: u16, pixels: &[u16]) {
        if width == 0
            || height == 0
            || x + width > WIDTH
            || top + height > HEIGHT
            || pixels.len() != usize::from(width) * usize::from(height)
        {
            return;
        }
        let (x, top, width, height) = (
            usize::from(x),
            usize::from(top),
            usize::from(width),
            usize::from(height),
        );
        for (column, of) in pixels.chunks_exact(height).enumerate().take(width) {
            for (n, &pixel) in of.iter().enumerate() {
                let y = top + height - 1 - n;
                self.pixels[y * usize::from(WIDTH) + x + column] = pixel;
            }
        }
    }

    pub fn read_row(&mut self, y: u16, pixels: &mut [u16]) {
        if y >= HEIGHT {
            return;
        }
        let from = usize::from(y) * usize::from(WIDTH);
        let n = pixels.len().min(usize::from(WIDTH));
        pixels[..n].copy_from_slice(&self.pixels[from..from + n]);
        ROWS_READ.fetch_add(1, Ordering::Relaxed);
    }

    fn put(&mut self, x: i32, y: i32, colour: u16) {
        if (0..i32::from(WIDTH)).contains(&x) && (0..i32::from(HEIGHT)).contains(&y) {
            self.pixels[y as usize * usize::from(WIDTH) + x as usize] = colour;
        }
    }
}

impl OriginDimensions for Lcd {
    fn size(&self) -> Size {
        Size::new(u32::from(WIDTH), u32::from(HEIGHT))
    }
}

impl DrawTarget for Lcd {
    fn draw_iter<I>(&mut self, pixels: I)
    where
        I: IntoIterator<Item = Pixel>,
    {
        for Pixel(at, colour) in pixels {
            self.put(at.x, at.y, colour.into_storage());
        }
    }

    fn fill_solid(&mut self, area: &Rectangle, colour: Rgb565) {
        let area = area.intersection(&self.bounding_box());
        for at in area.points() {
            self.put(at.x, at.y, colour.into_storage());
        }
    }
}
