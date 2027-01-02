//! The link of the oscilloscope over a stream of bytes: the AdHoc code of host `Hantek2xx2`,
//! generated from `common/protocol/AdHocScope.cs`, and what the firmware puts on it - the buffers
//! of the capture samples and screen rows, the commands as they come, the transport.

#![cfg_attr(target_os = "none", no_std)]
#![allow(warnings)]

extern crate alloc;

#[path = "../../../../common/protocol/AdHocScope/InRS/Hantek2xx2/lib/mod.rs"]
pub mod lib;

#[path = "../../../../common/protocol/AdHocScope/InRS/Hantek2xx2/gen/mod.rs"]
pub mod gen;

pub mod frame;
pub mod port;

pub use gen::__::*;
pub use port::{Command, Port};
