//! Makes of the ELF of the firmware what goes to the device, and checks that it fits: the plain
//! image for 0x08005000 and the .dfu file for Hantek's bootloader, beside the ELF. Nothing but the
//! standard library: no objcopy, no size, no Python.
//!
//!     cargo image [ELF]           # from the top of the repository, see .cargo/config.toml
//!     cargo image flash [ELF]     # and writes it with the flasher of flasher/
//!
//! `cargo run --release` for the firmware ends here too, as its runner.

use std::path::{Path, PathBuf};
use std::process::{Command, ExitCode};

/// The area of the application, see link.x and docs/bootloader.md.
const BASE: u32 = 0x0800_5000;
const LIMIT: u32 = 0x0804_b000;
const RAM: u32 = 64 * 1024;
/// The least RAM that is to be left for the stack. The futures of all tasks are on it, 40 KB, and
/// the calls above them, which took 6652 bytes at the most on a device in the firmware this one was
/// made from. Not measured on a device since: `Diagnostics::stack_unused` of the protocol tells what
/// there is.
const LEAST_STACK: u32 = 48 * 1024;
/// A page of the flash: an image starts on one.
const PAGE: u32 = 0x800;

struct Section {
    name: String,
    size: u32,
}

struct Elf {
    image: Vec<u8>,
    sections: Vec<Section>,
}

fn u16_at(bytes: &[u8], at: usize) -> Option<u16> {
    Some(u16::from_le_bytes(
        bytes.get(at..at.checked_add(2)?)?.try_into().ok()?,
    ))
}

fn u32_at(bytes: &[u8], at: usize) -> Option<u32> {
    Some(u32::from_le_bytes(
        bytes.get(at..at.checked_add(4)?)?.try_into().ok()?,
    ))
}

/// What is loaded into the flash, and the sizes of the sections, of a little endian ELF32.
fn parse(bytes: &[u8]) -> Result<Elf, &'static str> {
    const PT_LOAD: u32 = 1;
    const SHORT: &str = "the ELF is cut short";
    if !bytes.starts_with(b"\x7fELF\x01\x01") {
        return Err("not a little endian ELF32");
    }
    let header = |at| u32_at(bytes, at).map(|v| v as usize).ok_or(SHORT);
    let half = |at| u16_at(bytes, at).map(usize::from).ok_or(SHORT);
    let (programs, sections) = (header(28)?, header(32)?);
    let (program_size, program_count) = (half(42)?, half(44)?);
    let (section_size, section_count, names) = (half(46)?, half(48)?, half(50)?);

    let mut image = Vec::new();
    for n in 0..program_count {
        let at = programs + n * program_size;
        let kind = header(at)? as u32;
        let offset = header(at + 4)?;
        let address = header(at + 12)? as u32;
        let size = header(at + 16)?;
        if kind != PT_LOAD || size == 0 {
            continue;
        }
        if address < BASE || address as u64 + size as u64 > u64::from(LIMIT) {
            return Err("a part of the image is outside 0x08005000..0x0804b000");
        }
        let start = (address - BASE) as usize;
        if image.len() < start + size {
            image.resize(start + size, 0);
        }
        image[start..start + size].copy_from_slice(bytes.get(offset..offset + size).ok_or(SHORT)?);
    }

    let section = |n: usize| sections + n * section_size;
    let strings = header(section(names) + 16)?;
    let mut list = Vec::with_capacity(section_count);
    for n in 0..section_count {
        let name = strings + header(section(n))?;
        let name = bytes.get(name..).ok_or(SHORT)?;
        let end = name.iter().position(|&b| b == 0).ok_or(SHORT)?;
        list.push(Section {
            name: String::from_utf8_lossy(&name[..end]).into_owned(),
            size: header(section(n) + 20)? as u32,
        });
    }
    Ok(Elf {
        image,
        sections: list,
    })
}

/// CRC-32 as a .dfu file has it: that of zlib without the last inversion.
fn crc(bytes: &[u8]) -> u32 {
    let mut crc = u32::MAX;
    for &byte in bytes {
        crc ^= u32::from(byte);
        for _ in 0..8 {
            crc = crc >> 1 ^ (0xedb8_8320 & (crc & 1).wrapping_neg());
        }
    }
    crc
}

/// ST's DfuSe format, version 1, one target with one element, as Hantek's own updates are. The
/// layout is in docs/bootloader.md.
fn dfu(image: &[u8]) -> Vec<u8> {
    /// The ids of the bootloader. Hantek's own files have product 0, which dfu-util then looks for
    /// and does not find.
    const VENDOR: u16 = 0x0483;
    const PRODUCT: u16 = 0xdf11;

    let mut name = [0; 255];
    name[..5].copy_from_slice(b"ST...");
    let element = 8 + image.len();
    let target = 6 + 1 + 4 + name.len() + 4 + 4 + element;
    let mut file = Vec::with_capacity(11 + target + 16);
    file.extend_from_slice(b"DfuSe\x01");
    file.extend_from_slice(&(11 + target as u32).to_le_bytes());
    file.push(1);
    file.extend_from_slice(b"Target\x00");
    file.extend_from_slice(&1u32.to_le_bytes());
    file.extend_from_slice(&name);
    file.extend_from_slice(&(element as u32).to_le_bytes());
    file.extend_from_slice(&1u32.to_le_bytes());
    file.extend_from_slice(&BASE.to_le_bytes());
    file.extend_from_slice(&(image.len() as u32).to_le_bytes());
    file.extend_from_slice(image);
    // The suffix: the device, the product, the vendor, DFU 1.1a, "UFD", its length, the CRC.
    for word in [0, PRODUCT, VENDOR, 0x011a] {
        file.extend_from_slice(&word.to_le_bytes());
    }
    file.extend_from_slice(b"UFD\x10");
    let crc = crc(&file);
    file.extend_from_slice(&crc.to_le_bytes());
    file
}

/// Writes the image and the .dfu file beside the ELF and prints the sizes: the image.
fn make(elf: &Path) -> Result<PathBuf, String> {
    let fail = |what: &str, e: std::io::Error| format!("{what}: {e}");
    let bytes = std::fs::read(elf).map_err(|e| fail(&elf.display().to_string(), e))?;
    let parsed = parse(&bytes)?;
    if parsed.image.is_empty() {
        return Err("the ELF gives an empty image".into());
    }
    const _: () = assert!(BASE.is_multiple_of(PAGE));
    let size = |name| {
        parsed
            .sections
            .iter()
            .find(|s| s.name == name)
            .map_or(0, |s| s.size)
    };
    let (data, bss) = (size(".data"), size(".bss"));
    let stack = RAM.saturating_sub(data + bss);

    println!("| Section | Bytes |");
    println!("| --- | ---: |");
    for name in [".vector_table", ".text", ".rodata", ".data", ".bss"] {
        println!("| {name} | {} |", size(name));
    }
    println!("| Image, of {} | {} |", LIMIT - BASE, parsed.image.len());
    println!("| Left for the stack, of {RAM} of RAM | {stack} |");
    if stack < LEAST_STACK {
        return Err(format!(
            "the stack is too small: {stack} bytes, {LEAST_STACK} are needed"
        ));
    }

    let bin = elf.with_extension("bin");
    std::fs::write(&bin, &parsed.image).map_err(|e| fail("the image", e))?;
    let file = elf.with_extension("dfu");
    std::fs::write(&file, dfu(&parsed.image)).map_err(|e| fail("the .dfu file", e))?;
    eprintln!("{}\n{}", bin.display(), file.display());
    Ok(bin)
}

/// Writes the image with the flasher, and starts it. Enter DFU mode first: hold F1 while turning
/// the device on. `HANTEK_FLASH` names a hantek-flash to use instead of the one built from
/// flasher/, as one of the builds of GitHub Actions.
fn flash(root: &Path, bin: &Path) -> Result<(), String> {
    let bin = std::path::absolute(bin).map_err(|e| e.to_string())?;
    let mut command = match std::env::var_os("HANTEK_FLASH") {
        Some(flasher) => Command::new(flasher),
        None => {
            // From flasher/: its .cargo/config.toml builds for the computer, the one at the top
            // for the oscilloscope.
            let mut cargo = Command::new("cargo");
            cargo.current_dir(root.join("flasher")).args([
                "run",
                "--quiet",
                "--release",
                "--locked",
                "-p",
                "hantek2xx2-flash",
                "--bin",
                "hantek-flash",
                "--",
            ]);
            cargo
        }
    };
    let status = command
        .arg("flash")
        .arg(bin)
        .status()
        .map_err(|e| format!("the flasher did not start: {e}"))?;
    status
        .success()
        .then_some(())
        .ok_or_else(|| "the flasher failed".into())
}

fn run() -> Result<(), String> {
    let root = Path::new(env!("CARGO_MANIFEST_DIR")).join("../..");
    let mut arguments: Vec<_> = std::env::args_os().skip(1).collect();
    let to_flash = arguments.first().is_some_and(|a| a == "flash");
    if to_flash {
        arguments.remove(0);
    }
    let elf = match arguments.as_slice() {
        [] => root.join("target/thumbv7m-none-eabi/release/hantek2xx2-fw"),
        [elf] => PathBuf::from(elf),
        _ => return Err("usage: cargo image [flash] [ELF]".into()),
    };
    let bin = make(&elf)?;
    if to_flash {
        flash(&root, &bin)?;
    }
    Ok(())
}

fn main() -> ExitCode {
    match run() {
        Ok(()) => ExitCode::SUCCESS,
        Err(e) => {
            eprintln!("{e}");
            ExitCode::FAILURE
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn crc_of_the_check_string() {
        assert_eq!(crc(b"123456789"), !0xcbf4_3926);
    }

    #[test]
    fn lengths_of_a_dfu_file() {
        let file = dfu(&[1, 2, 3, 4]);
        let total = u32::from_le_bytes(file[6..10].try_into().unwrap()) as usize;
        assert_eq!(total + 16, file.len());
        assert_eq!(&file[11..17], b"Target");
        // The element is the last before the suffix.
        assert_eq!(&file[total - 4..total], &[1, 2, 3, 4]);
        assert_eq!(crc(&file[..file.len() - 4]).to_le_bytes(), file[file.len() - 4..]);
    }
}
