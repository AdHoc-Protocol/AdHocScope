# Hantek 2C42, 2C72, 2D42, 2D72

[AdHocScope](../README.md) · [What changed](#what-changed-from-the-factory-firmware) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

A handheld oscilloscope with two channels and a multimeter, and on the D models a signal generator too. This folder
gives the whole family a new firmware, written in Rust. The screen and the keys of the instrument work as an
oscilloscope on their own. Plug in the cable, and the same signal is on your computer, with its settings one click away.

<p align="center">
<img src="docs/device.svg" alt="A drawing of the Hantek 2D72 handheld oscilloscope." width="260"><br>
<a href="https://www.hantek.com/products/detail/13174">Maker's page</a>
</p>

> [!WARNING]
> **This firmware has never run on a real instrument.** It was tried only as a virtual instrument on a computer. A new
> firmware can make a real instrument unusable. Back up the whole flash before you write anything.
> See [Build and install](#build-and-install).

> [!IMPORTANT]
> **What is the same for all instruments is in the [main README](../README.md):** [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the Hantek 2xx2.

## Contents

- [What changed from the factory firmware](#what-changed-from-the-factory-firmware)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [Build and install](#build-and-install)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What changed from the factory firmware

The firmware is [hantek2xx2-fw](https://github.com/thomasj/hantek2xx2-fw) by thomasj, an open replacement for Hantek's
firmware, written by reverse engineering it. This project replaced its text command console with the AdHoc protocol,
removed the outside Rust libraries, and moved to the computer what the computer does better: measurements as text,
spectrum levels, the values at the cursors.

<p align="center">
<img src="docs/hantek-changes.svg" alt="The factory firmware hands out a capture 64 bytes at a time, each time the computer asks. This firmware sends each capture on its own to the gateway or the page, and from there it reaches the viewer, an AI and a recorder." width="830">
</p>

| | Factory firmware | This firmware |
|:--|:--|:--|
| The computer | Hantek's own USB protocol | AdHoc: the viewer, the tool, an AI |
| Reading a capture | 64 bytes for each request, and each request waits until the screen is drawn: 6,000 bytes in 4.2 s ¹ | sent on its own when ready; the screen is off meanwhile. Speed not measured |
| A key pressed after a request of the computer | lost ¹ | not lost. While a program is connected, a key first brings the dark screen back |
| A capture read that is left halfway | can spoil the saved settings of the generator, the cursors and the trigger ¹ | not copied |
| A read of the whole sample memory | does not arrive ¹ | not copied |
| Sample rate | 250 MS/s, over the rating of the converter | 200 MS/s, and 250 MS/s [if you choose it](#about-250-mss) |
| Spectrum on the instrument | none in its menus | FFT of one channel: three windows, averaging, max hold, linear or logarithmic frequency |
| Persistence on the instrument | none in its menus | 1 s, 5 s or infinite |
| Multimeter: relative, minimum, average, maximum | none in its menus | yes |

¹ Seen on a 2C72 in the project that this firmware comes from, with Hantek's application `2021090901`: see
[quirks.md](firmware/docs/quirks.md).

### What the factory firmware has and this one does not

- Reference traces, and six saved waveforms.
- Two saved setups of your own, with a key that calls them.
- 18 measurements on the screen. This firmware shows five pairs there; the viewer has its own measurements.
- Inverting a channel.
- 6K samples when one channel is on. Here a capture is 3,072 samples of each channel.
- Four stored shapes for the generator. Here one shape drawn on the computer is kept until power off.
- Languages other than English, and the boot logo.
- Dimming the screen and switching off by itself. This firmware stays on until you press the power key or the battery is
  nearly empty.

## Connect

A USB cable, in one of two ways. Both were tried only against the virtual instrument.

- **From the page:** the **USB** button in Chrome or Edge, then choose the port of the instrument.
- **Through the gateway:** `adhocscope gw device=COM5`, with the port of your computer.

## Inside and specifications

<p align="center">
<img src="docs/hantek-inside.svg" alt="Block diagram: two input stages, the AD9288 converter, the FPGA with the trigger, the sample memory and the generator, the STM32F103 processor with the firmware, the multimeter chip, the screen, the keys and USB." width="830">
</p>

| Item | Value |
|:--|:--|
| Microcontroller | STM32F103VET6 or a copy: Cortex-M3, 72 MHz, 512 KB flash, 64 KB RAM |
| Other parts | Lattice MachXO2 FPGA, two 8-bit converters (AD9288), 320 × 240 screen |
| Analog channels | 2, with DC, AC or GND coupling and a 20 MHz limit |
| Logic analyzer | No digital inputs. Each analog channel can work as one logic line. |
| Sample rate | 200 MS/s with one channel and 100 MS/s with two. An option gives 250 MS/s and 125 MS/s, see below. |
| Bandwidth | 70 MHz (2C72, 2D72), 40 MHz (2C42, 2D42), 6 MHz with a 1X probe. Maker's data. |
| Resolution | 8 bits |
| Record | 3,072 samples for each channel |
| Time base | 5 ns/div to 500 s/div. Roll mode from 100 ms/div. |
| Input | 10 mV/div to 10 V/div. 1 MΩ, 25 pF, 150 Vrms at most (maker's data). Probes 1X to 1000X. |
| Trigger | Edge, rising, falling or both, on CH1 or CH2. Auto, normal and single. |
| Generator, D models | Sine to 25 MHz, square to 10 MHz, trapezoid to 5 MHz, ramp to 1 MHz, a waveform that you draw to 25 MHz. Up to 5 V peak to peak. |
| Test signal, C models | Square wave from 0 V to 2 V, with a frequency and a duty cycle that you choose |
| Multimeter | DC and AC voltage and current, resistance, continuity, diode, capacitance |
| Connection | USB |

The numbers come from the code of the firmware, except where the table says "maker's data". None of them was measured
with this firmware on an instrument. The firmware is the same for the 40 MHz and the 70 MHz models. It tells the computer
whether the instrument has a generator.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Sample rate at each time base</b> (click to open)</summary>

| Time base | One channel | Two channels, each |
|:--|--:|--:|
| 5 ns to 500 ns/div | 200 MS/s | 100 MS/s |
| 1 µs/div | 100 MS/s | 100 MS/s |
| 2 µs/div | 50 MS/s | 50 MS/s |
| 5 µs/div | 20 MS/s | 20 MS/s |
| 10 µs/div | 10 MS/s | 10 MS/s |
| 20 µs/div | 5 MS/s | 5 MS/s |
| 50 µs/div | 2 MS/s | 2 MS/s |
| 100 µs/div and slower | 100 samples in each division | 100 samples in each division |

These are the rates with the default limit. With the limit off, the time bases from 5 ns to 200 ns/div give 250 MS/s with
one channel and 125 MS/s with two. You can also choose lower limits for slower converters: 142.9 MS/s or 76.9 MS/s with
one channel.

There is no filter in front of the sample divider. A signal above half the sample rate shows up as a lower frequency.

</details>

### About 250 MS/s

The converter has two halves. With one channel on, both halves sample it in turn, which doubles the rate. At 250 MS/s
each half runs at 125 MHz. No version of the AD9288 is rated for that: they are made for 100, 80 or 40 MS/s.

The project that this firmware comes from tried it on a 2C72. Flat parts of a signal showed spikes of 2 or 3 steps. A
false copy of the signal in the spectrum grew, up to 27 dB below the signal. At 200 MS/s the same copy stayed 36 dB or
more below.

For this reason the default is 200 MS/s. To get 250 MS/s, switch the limit off in the tool, or in the menu of the
instrument, which calls the same choice `250 MS/s (over spec)`. The factory firmware samples at that rate. Some units
have a slower converter, and then even 200 MS/s is above its rating. The lower limits are for them.

The zero calibration measures the difference of the two halves and corrects their offsets.

### A small chip

The microcontroller is small, and the FPGA next to it takes the samples. The work of the firmware is to move them out
fast, run the instrument, and fit all of this into 64 KB of RAM.

| Where the memory goes | Bytes |
|:--|--:|
| Firmware image, of 286,720 available | 216,216 |
| Static data, of 65,536 of RAM, the heap of 9 KB in it | 14,968 |
| Stack frame that holds all tasks | 38,656 |
| Left for calls and interrupts | about 11,900 |

The first two numbers come from the build. The other two follow from the build, but the deepest stack was not measured
on an instrument. The **Diagnostics report** shows the RAM that was never used.

- **DMA reads the samples** from the FPGA. Other tasks run while the bytes arrive.
- **A capture is free for the next one before it is sent.** A slow cable does not stop the acquisition.
- **A logic line takes an eighth of the bytes.** A record is 384 bytes instead of 3,072.
- **The screen goes dark while a program is connected.** The firmware then reads each capture as soon as it is ready,
  and does not draw it. Any key of the instrument brings the screen back.
- **A lost capture is counted.** If the link is slower than the instrument, the next capture says how many were skipped.
- **The FPGA sometimes does not answer.** About one transfer in 200 gets no answer, and a write may not be heard (seen
  on a 2C72). The firmware asks again, sends every write twice, checks each capture and counts what went wrong.
- **No outside Rust crates run on the instrument.** The start code, the clocks, the pins, the task executor, the heap, the
  font and the USB driver are in this folder.

## Functions on this instrument

- Two inputs, `ch1` `ch2`; logic lines `d0` `d1` are those inputs through thresholds, made on the computer.
- No stream of samples without gaps: no stream view, no **Compare with a reference** and no **Catch words** in the
  viewer. The recorder of the gateway keeps captures.
- A multimeter with its statistics. The generator of the D models with a custom waveform; the C models have a square test
  signal only.
- No firmware update from the page.
- The driver of the tool was tried against the virtual instrument, not against a real one.

## Controls on this instrument

What every instrument has is in [Controls and gestures](../README.md#controls-and-gestures).

**Inputs and time.** 10 mV to 10 V a division (probe ×1, ×10, ×100, ×1000), DC, AC or GND, 5 ns to 500 s a division, a
screen of 12 × 8 divisions. The views are Y-T and XY. The battery level is in the top line. The page has no control for
the 20 MHz limit, the limit of the sample rate and the interleaved sampling: they are set on the instrument or with the
tool.

**Trigger card.** Edge only: rising, falling or either (`↕`); **AUTO**, **NORM**, **SINGLE**; **Force**.

**Generator** (Tools, D models):

- **WAVE** switches the output. Square, sawtooth, sine, trapezoid, custom (**Draw one period**).
- The frequency digit by digit, 1 Hz to 25 MHz; amplitude 0 to 5 V; middle level ±2.5 V.
- **Duty** is there for the square wave only. Choosing the sawtooth sets its symmetry to 100 %; another symmetry (a
  triangle at 50 %) and the rise, high and fall of the trapezoid are set on the instrument or with the tool.
- The C models have no generator: the page shows neither this card nor **Frequency response**.

**Multimeter** (Tools):

- A function key starts the meter: `V ⎓`, `V ∿`, `mV ⎓`, `Ω`, `•))`, `▷|`, `F`, `A ⎓`, `A ∿`, `mA ⎓`, `mA ∿`. **OFF** stops
  it, and so does closing the card or opening another.
- The card follows a function changed on the instrument, and shows `OL`, `HOLD` and `REL`.

**System.**

| Where | What |
|:--|:--|
| Instrument settings | **Brightness**, **Key sound**, **Persistence** (Off, 1 s, 5 s, Infinite), **Cursors on the instrument** (Off, Time, Voltage, Both), **Screen off while connected**, **Multimeter hold**, **Multimeter relative** |
| Instrument | **Zero calibration** (held; short both inputs), **Clear the zero calibration** (held), **Reset settings** (held), **Reset statistics** |
| Instrument keys | `F1` to `F4`, `Menu`, `AWG`, `DMM`, `Scope`, `Enter`, arrows, `Multi`, `Auto`, `Trig`, `Run/Stop`, `Time`, `Channel`: a click presses, keeping the key down is a long press |
| Instrument screen | **Take a picture** (a dark screen is lit for it), then **Save** |
| Diagnostics report | The counters of the firmware |

**The instrument and the page.** What its own keys change (inputs, scales, time base, trigger, run and stop) shows on the
page. While the page is connected the screen of the instrument says `REMOTE CONTROL`: a key on it brings the picture back
until the connection ends, and that press does nothing else. Keys pressed from the page act and leave the screen dark.
**Screen off while connected** does the same from the page.

**On connect** ( see [Your settings when you connect](../README.md#your-settings-when-you-connect) ). This instrument
cannot tell whether somebody else has set it up, so the page asks whenever your kept settings differ. **Restore mine**
also switches the instrument to its oscilloscope.

## Build and install

> [!WARNING]
> **Back up the whole flash first, and keep the file.** It is your way back to the factory firmware.
>
> - This firmware has never run on an instrument.
> - Never write below address `0x08005000`. The Hantek bootloader is there, and it is your way back.
> - `dfu-util` checks no address. It writes what you tell it to write, over the bootloader too.
> - Do not unplug the instrument before the program says that it is done.
> - The USB port is not isolated. The probe ground is connected to the ground of your computer.

Use this firmware at your own risk. Hantek does not make or support it. It was written by reverse engineering, not from
Hantek documents. Flashing it, or a fault in it, can damage the instrument, erase its calibration or void its warranty.
The authors accept no responsibility for damage or loss. There is no warranty, as the [license](LICENSE) says.

<p align="center">
<img src="docs/hantek-install.svg" alt="The parts of the flash of the processor and four steps: build, DFU mode, back up, write. To go back, restore the backup." width="830">
</p>

**Your backup does not hold the calibration.** The factory calibration and the serial number are in the FPGA, not in the
flash of the processor; only a copy of one part is at `0x0806f000`. This firmware only reads them from the FPGA and has
no code that erases or writes it.

> [!IMPORTANT]
> **First, take the files of the original project.** This folder keeps only our files and the files that we changed.
> Run `setup.cmd` (Windows) or `sh setup.sh` (Linux, macOS) here once. It downloads
> [thomasj/hantek2xx2-fw](https://github.com/thomasj/hantek2xx2-fw/tree/278c6d5564adc4aaa02f055b6da89114aceba5d7) and adds the rest.
> [What we changed](base/CHANGES.md).

### Build the firmware

You need [rustup](https://rustup.rs). It installs the toolchain and the target from `firmware/rust-toolchain.toml`. The
code of the protocol is generated and is not kept in Git: run `AdHocAgent AdHocScope.cs` in
[common/protocol](../common/protocol/README.md) once ( the host `Hantek2xx2`;
[how to get the generator](../README.md#get-the-code-and-build) ).

```bash
cd firmware
cargo build --release
cargo image
```

`cargo image` writes a `.bin` image and a `.dfu` file into `target/thumbv7m-none-eabi/release/`, and shows their sizes.

### Write the firmware

Hantek's bootloader writes the firmware, and it stays on the instrument. Put the instrument into DFU mode: hold `F1`
while you turn it on. The screen stays dark, and the computer sees the USB device `0483:df11`.

The flasher is in `firmware/flasher/`. It has a command line, `hantek-flash`, and a window, `hantek-flash-gui`:

```bash
cd firmware/flasher
cargo build --release
```

The programs are then in `target/<target>/release/`. Your system must let them open the device:

- **Linux**: install the rule in `60-hantek2xx2-dfu.rules`, as the file says. Then enter DFU mode again.
- **Windows**: install the WinUSB driver once with [Zadig](https://zadig.akeo.ie). In DFU mode, choose the device
  `0483` `DF11`. You find it under "Options", "List All Devices". Then choose "Install Driver" or "Replace Driver".
- **macOS**: nothing to do.

The WinUSB driver replaces the driver of ST's DfuSe Demo, if you have it.

Back up the whole flash. The flasher reads it twice and saves it only if both reads are equal:

```bash
hantek-flash backup backup.bin
```

Then write the firmware:

```bash
hantek-flash flash hantek2xx2-fw.dfu
```

The flasher writes the pages that differ, reads them back and starts the firmware. It refuses a file that reaches outside
the area of the firmware, `0x08005000` to `0x0804b000`. `cargo run --release` in `firmware/` builds and writes in one
step. The window does the same with buttons (`Back up the flash`, `Write firmware`, `Restore a backup`,
`Start the firmware`), and `hantek-flash --help` lists the other actions.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>With dfu-util instead of the flasher</b> (click to open)</summary>

Read the whole flash twice and compare the files. The bootloader has no checksum of its own.

```bash
dfu-util -d 0483:df11 -a 0 -s 0x08000000:0x80000 -U backup.bin
dfu-util -d 0483:df11 -a 0 -s 0x08000000:0x80000 -U backup2.bin
cmp backup.bin backup2.bin
```

Then write the firmware from the `firmware/` folder. The device leaves DFU mode and starts it:

```bash
dfu-util -d 0483:df11 -a 0 -s 0x08005000:leave -D target/thumbv7m-none-eabi/release/hantek2xx2-fw.bin
```

ST's DfuSe Demo on Windows also takes the `.dfu` file.

</details>

### Go back to the factory firmware

The bootloader checks the `F1` key before it looks at the firmware. For this reason DFU mode works even if the firmware
does not start.

With the flasher, write your backup back:

```bash
hantek-flash restore backup.bin
```

This puts back the factory firmware with its saved settings, and leaves the bootloader as it is. Or write a `.dfu` file
from Hantek:

```bash
hantek-flash flash HantekHTX2021090901.dfu
```

`restore` keeps the calibration page at `0x0806f000` of the instrument. The option `--calibration` writes the page from
the backup. Use it only with a backup of the same instrument.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Go back with dfu-util</b> (click to open)</summary>

From your backup:

```bash
dd if=backup.bin of=stock_app.bin bs=1024 skip=20 count=280
dfu-util -d 0483:df11 -a 0 -s 0x08005000:leave -D stock_app.bin
```

From a `.dfu` file of Hantek, take the image out first. `dfu-util` does not accept the file as it is:

```bash
tail -c +294 firmware.dfu | head -c -16 > stock_app.bin
dfu-util -d 0483:df11 -a 0 -s 0x08005000:leave -D stock_app.bin
```

</details>

The firmware saves its own settings and its zero calibration at `0x0805e000` to `0x08060000`. The factory firmware
leaves that area blank.

## What was checked

**Checked, on a computer only:** the firmware builds; the tests of its modules and of the link pass; a virtual
instrument ( this firmware with a made-up FPGA, inputs and multimeter ) answered the drivers of the viewer and of
`adhocscope` over a loopback connection.

**Not checked:** it has **never run on a real instrument**. The original open firmware was tried on a 2C72 by its
author; the changes of this project, among them a new start code, clocks, pins and task executor, were not. No speed and
no stack depth of it were measured. The firmware has no debug output: a crash turns the instrument off without a word.

## Licenses and credits

- The firmware comes from [hantek2xx2-fw](https://github.com/thomasj/hantek2xx2-fw) by thomasj, at commit `278c6d5`. It
  is under [GPL-3.0-or-later](LICENSE). Its tests on a 2C72 are the source of the facts about 250 MS/s.
- The documents about the hardware in `firmware/docs/` are under [CC BY-SA 4.0](firmware/docs/LICENSE).
- The AdHoc runtime library has the PolyForm Shield license. This license is not compatible with GPL-3.0. You can build
  this firmware for yourself. Do not give its binary files to other people.
