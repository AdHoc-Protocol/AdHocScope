//! `FW_VERSION`, which the firmware modules read through `crate::VERSION`: at most 20 bytes of it
//! go into `Info`.

fn main() {
    let version = std::env::var("FW_VERSION").unwrap_or_else(|_| "sim".into());
    println!("cargo:rustc-env=FW_VERSION={version}");
    println!("cargo:rerun-if-env-changed=FW_VERSION");
    println!("cargo:rerun-if-changed=build.rs");
}
