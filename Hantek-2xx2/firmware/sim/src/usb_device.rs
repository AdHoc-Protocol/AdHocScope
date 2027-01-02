//! In place of `src/usb_device.rs`: no descriptors, only DTR, which `usb_driver::setup` gives.

pub struct Strings<'a> {
    pub manufacturer: &'a str,
    pub product: &'a str,
    pub serial: Option<&'a str>,
}

pub enum Told {
    Nothing,
    Addressed,
    Open(bool),
}

pub struct Device<'a> {
    _strings: Strings<'a>,
}

impl<'a> Device<'a> {
    pub fn new(strings: Strings<'a>) -> Self {
        crate::count::uncounted(|| {
            std::println!(
                "sim: USB strings: {} {}, serial {}",
                strings.manufacturer,
                strings.product,
                strings.serial.unwrap_or("none")
            )
        });
        Self { _strings: strings }
    }

    pub fn reset(&mut self) {}

    pub async fn request(&mut self, packet: [u8; 8]) -> Told {
        Told::Open(packet[0] != 0)
    }
}
