//! What the device says of itself and answers on endpoint 0: a CDC ACM serial port and nothing
//! else. The peripheral is `usb_driver.rs`.

use crate::usb_driver::{self as bus, Endpoint, PACKET};

/// A test number of pid.codes, for devices that are not given away. To
/// be replaced before this firmware is.
const VENDOR_ID: u16 = 0x1209;
const PRODUCT_ID: u16 = 0x0001;

/// USB 2.0, a device of several interfaces that are told of by an interface association.
const DEVICE: [u8; 18] = [
    18,
    1,
    0x00,
    0x02,
    0xef,
    0x02,
    0x01,
    PACKET as u8,
    VENDOR_ID as u8,
    (VENDOR_ID >> 8) as u8,
    PRODUCT_ID as u8,
    (PRODUCT_ID >> 8) as u8,
    // Release 1.0.
    0x00,
    0x01,
    // The strings of the manufacturer, the product and the serial number.
    1,
    2,
    3,
    1,
];

/// The serial number is string 3; a device without one says 0 here.
const SERIAL_INDEX: usize = 16;

#[rustfmt::skip]
const CONFIGURATION: [u8; 70] = [
    // The configuration: 2 interfaces, powered by the bus, 500 mA, which the battery charges from.
    9, 2, 70, 0, 2, 1, 0, 0x80, 250,
    // Interfaces 0 and 1 are one function: CDC ACM.
    8, 11, 0, 2, 2, 2, 0, 0,
    // Interface 0, of the control: one endpoint.
    9, 4, 0, 0, 1, 2, 2, 0, 0,
    // CDC 1.10; line coding and control line state; interface 0 rules interface 1.
    5, 0x24, 0, 0x10, 0x01,
    4, 0x24, 2, 0x02,
    5, 0x24, 6, 0, 1,
    // The notifications, of which there are none: interrupt, 8 bytes, 255 ms.
    7, 5, 0x81, 3, 8, 0, 255,
    // Interface 1, of the data: two bulk endpoints.
    9, 4, 1, 0, 2, 10, 0, 0, 0,
    7, 5, 0x02, 2, PACKET as u8, 0, 0,
    7, 5, 0x83, 2, PACKET as u8, 0, 0,
];

const GET_STATUS: u8 = 0;
const CLEAR_FEATURE: u8 = 1;
const SET_FEATURE: u8 = 3;
const SET_ADDRESS: u8 = 5;
const GET_DESCRIPTOR: u8 = 6;
const GET_CONFIGURATION: u8 = 8;
const SET_CONFIGURATION: u8 = 9;
const GET_INTERFACE: u8 = 10;
const SET_INTERFACE: u8 = 11;
const SET_LINE_CODING: u8 = 0x20;
const GET_LINE_CODING: u8 = 0x21;
const SET_CONTROL_LINE_STATE: u8 = 0x22;
const SEND_BREAK: u8 = 0x23;

/// Bytes of the longest string: the manufacturer or a serial number of 24 characters.
const STRING: usize = 2 + 2 * 24;

/// The strings, in ASCII.
pub struct Strings<'a> {
    pub manufacturer: &'a str,
    pub product: &'a str,
    /// None for a device without one, not a string that two devices would share.
    pub serial: Option<&'a str>,
}

/// What a request told that the one who runs the device is to know.
pub enum Told {
    Nothing,
    /// The host gave the device an address.
    Addressed,
    /// A program opened the port or closed it: DTR rose, or it is low. Also false when a request
    /// of the host dropped a packet on its way: the session that it was part of is over.
    Open(bool),
}

pub struct Device<'a> {
    strings: Strings<'a>,
    configured: bool,
    /// DTR as the host set it last.
    dtr: bool,
    /// 115200 baud, 8 bits, no parity: nothing depends on it, a program may ask.
    line_coding: [u8; 7],
}

impl<'a> Device<'a> {
    pub fn new(strings: Strings<'a>) -> Self {
        Self {
            strings,
            configured: false,
            dtr: false,
            line_coding: [0x00, 0xc2, 0x01, 0x00, 0, 0, 8],
        }
    }

    /// After a reset of the bus: the driver turned the endpoints off.
    pub fn reset(&mut self) {
        self.configured = false;
        self.dtr = false;
    }

    async fn string(&self, index: u8, asked: usize) {
        let text = match index {
            // The languages: US English.
            0 => return bus::data_in(&[4, 3, 0x09, 0x04], asked).await,
            1 => Some(self.strings.manufacturer),
            2 => Some(self.strings.product),
            3 => self.strings.serial,
            _ => None,
        };
        let Some(text) = text else {
            return bus::reject();
        };
        let mut string = [0; STRING];
        let mut len = 2;
        for (pair, byte) in string[2..]
            .as_chunks_mut::<2>()
            .0
            .iter_mut()
            .zip(text.bytes())
        {
            pair[0] = byte;
            len += 2;
        }
        string[0] = len as u8;
        string[1] = 3;
        bus::data_in(&string[..len], asked).await;
    }

    /// Answers the request of a SETUP packet.
    pub async fn request(&mut self, packet: [u8; 8]) -> Told {
        let [
            kind,
            request,
            value_low,
            value_high,
            index,
            _,
            length_low,
            length_high,
        ] = packet;
        let value = u16::from_le_bytes([value_low, value_high]);
        let asked = usize::from(u16::from_le_bytes([length_low, length_high]));
        match (kind, request) {
            (0x80, GET_DESCRIPTOR) => match value_high {
                1 => {
                    let mut device = DEVICE;
                    if self.strings.serial.is_none() {
                        device[SERIAL_INDEX] = 0;
                    }
                    bus::data_in(&device, asked).await;
                }
                2 => bus::data_in(&CONFIGURATION, asked).await,
                3 => self.string(value_low, asked).await,
                // The device qualifier among them: full speed only.
                _ => bus::reject(),
            },
            (0x00, SET_ADDRESS) => {
                bus::accept_address(value_low & 0x7f).await;
                return Told::Addressed;
            }
            (0x80, GET_STATUS) | (0x81, GET_STATUS) => bus::data_in(&[0, 0], asked).await,
            (0x80, GET_CONFIGURATION) => {
                bus::data_in(&[u8::from(self.configured)], asked).await;
            }
            (0x00, SET_CONFIGURATION) if value <= 1 => {
                self.configured = value == 1;
                // The endpoints start anew, and what was in them is gone.
                for endpoint in [Endpoint::Notify, Endpoint::Receive, Endpoint::Transmit] {
                    endpoint.enable(self.configured);
                }
                self.dtr = false;
                bus::accept().await;
                return Told::Open(false);
            }
            (0x81, GET_INTERFACE) => bus::data_in(&[0], asked).await,
            (0x01, SET_INTERFACE) if value == 0 => bus::accept().await,
            (0x82, GET_STATUS) => match Endpoint::from_address(index) {
                Some(endpoint) => {
                    bus::data_in(&[u8::from(endpoint.stalled()), 0], asked).await;
                }
                None => bus::reject(),
            },
            // The one feature of an endpoint is its halt.
            (0x02, CLEAR_FEATURE | SET_FEATURE) if value == 0 => {
                match Endpoint::from_address(index) {
                    Some(endpoint) => {
                        let lost = !matches!(endpoint, Endpoint::Notify) && endpoint.holds_packet();
                        endpoint.stall(request == SET_FEATURE);
                        bus::accept().await;
                        if lost {
                            return Told::Open(false);
                        }
                    }
                    None => bus::reject(),
                }
            }
            (0x21, SET_LINE_CODING) if asked == self.line_coding.len() => {
                let mut coding = [0; 7];
                match bus::data_out(&mut coding).await {
                    Ok(7) => {
                        self.line_coding = coding;
                        bus::accept().await;
                    }
                    Ok(_) => bus::reject(),
                    Err(_) => {}
                }
            }
            (0xa1, GET_LINE_CODING) => bus::data_in(&self.line_coding, asked).await,
            (0x21, SET_CONTROL_LINE_STATE) => {
                let dtr = value & 1 != 0;
                let rose = dtr && !self.dtr;
                self.dtr = dtr;
                if rose {
                    // What the host sent before is of the program that had the port open last.
                    bus::discard_receive();
                }
                bus::accept().await;
                if rose || !dtr {
                    return Told::Open(dtr);
                }
            }
            (0x21, SEND_BREAK) => bus::accept().await,
            _ => bus::reject(),
        }
        Told::Nothing
    }
}
