# Rules the code relies on

What can brick a device and what the code takes for granted. Read it before changing the firmware. How the code is put
together is in [ARCHITECTURE.md](../ARCHITECTURE.md), what is known of the hardware in [README.md](README.md).

## Things that can brick a device

- **PB4 is the chip select of the FPGA's configuration port.** The same SPI port that reads the calibration out of the FPGA's user flash (UFM) can erase the FPGA's configuration, of which no copy exists anywhere. The firmware may have code for reading and writing the UFM on that port and for nothing else. The calibration and serial number live in that UFM, not in the processor's flash. See "Read this first" in [README.md](README.md) and [calibration.md](https://github.com/thomasj/hantek2xx2-fw/blob/278c6d5564adc4aaa02f055b6da89114aceba5d7/docs/calibration.md).
- **Flash layout** (`link.x`, which asserts these at link time; `tools/image` and the flasher in `flasher/` check them again):
  - `0x08000000..0x08005000`: Hantek's bootloader. Not write-protected; never in an image.
  - `0x08005000..0x0804b000`: this firmware.
  - `0x0804b000..0x0805e000`: data saved by the stock application; left alone so that going back to the stock firmware works.
  - `0x0805e000..0x08060000`: four pages where this firmware saves its settings and its zero calibration (`src/storage.rs`), in an area the stock firmware leaves blank. They are the only flash the firmware writes. The bootloader is in the same flash without write protection: `storage::address` is the one place an address for a write is made, from a page number, and it panics on any outside the four pages. Keep it so, and give no function there an address to write to.
  - `0x0806f000..0x0806f800`: stock copy of a part of the calibration; leave alone unless explicitly asked: the flasher's `restore` writes it only with `--calibration` or the box ticked in the window.
- **PE1 keeps the supply of the board on.** A firmware that hangs with PE1 high cannot be turned off by the power key and drains the battery. Hence the panic handler and `HardFault` in `src/power.rs` call `power::off()` (standby mode). Keep every failure path ending there.

## Rules

- `src/ufm.rs` can only read the UFM, with the frames of the stock read as constants: no erase, program or refresh opcode there or anywhere, and no way to pass an opcode in.
- Pins are held by keeping their `hw::gpio::Output` alive: dropping one turns the pin into an input, which for PE1 means power off.
- Only `ui` draws on the screen; other tasks send it an `Event` through `ui::EVENTS`. There is no frame buffer: the RAM (64 KB) does not have room for one.
- A new setting goes at the end of `record::Settings` with its default in `Saved::START`; nothing there is removed, moved or given another meaning, and `SETTINGS_VERSION` stays.
- Every new setting gets a field in the protocol, so that it can be tried without the keys.
- Every write to the FPGA is sent twice (`Fpga::write`), except the start, register `17` (`Fpga::write_start`). Reads go through `Fpga::receive`.
- No floats where whole numbers do: numbers are whole units of a power of ten.
- The version string (`FW_VERSION`, from `build.rs`) has to fit into a `Label`, 20 characters.
- Timers: TIM1 (backlight, multimeter wave), TIM4 and TIM8 (buzzer) are taken; the clock of `rt::time` is on TIM2.
- `src/usb_driver.rs` is the firmware's own USB driver: the one of embassy did not work on some clones ([clones.md](https://github.com/thomasj/hantek2xx2-fw/blob/278c6d5564adc4aaa02f055b6da89114aceba5d7/docs/clones.md)), and what was learned from it is in this one.

## How much the documents know

- Statements in the docs come from disassembly and emulation, untested on hardware unless the text says "seen on a device". Tables mark C (read from the code) and G (guessed). Keep that distinction.
- The docs were written in another repository (`../hanteker`). Names such as `FIRMWARE.md`, `firmware/`, `flash.py`, `dfu.py` and `hanteker_lib/` in them point there.
