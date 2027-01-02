# FNIRSI 2C23T

[AdHocScope](../README.md) · [What this adds](#what-this-adds-to-the-factory-firmware) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install) · [What was checked](#what-was-checked-and-what-was-not)

A handheld instrument with two oscilloscope channels, a signal generator and a multimeter. This folder gives it an open
firmware: [OpenScope-2C23T](https://github.com/rosenrot00/OpenScope-2C23T), with its own screens, spectrum, math and
generator tools, and on top of it the link of AdHocScope. The factory tools stay, and the instrument also talks to your
computer: plug in the cable, and the traces, the settings and the meter are on the big screen.

<p align="center">
<a href="https://www.fnirsi.com/products/2c23t"><img src="docs/device.svg" alt="A drawing of the FNIRSI 2C23T." width="240"></a>
</p>

> [!WARNING]
> **This firmware has not run on a real 2C23T yet.** It builds and its tests pass on a computer. If you flash it, you
> are the first tester. Read [What was checked](#what-was-checked-and-what-was-not) and
> [Build and install](#build-and-install) first.

> [!IMPORTANT]
> What is the same for all instruments is in the [main README](../README.md): [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [the access for an AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).

## Contents

- [What this adds to the factory firmware](#what-this-adds-to-the-factory-firmware)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [Build and install](#build-and-install)
- [What was checked, and what was not](#what-was-checked-and-what-was-not)
- [Licenses and credits](#licenses-and-credits)

## What this adds to the factory firmware

<p align="center">
<img src="docs/f2c23t-adds.svg" alt="On the instrument, from the base project: more generator waveforms, sweep and frequency modulation, more measurements, a steadier trigger, math, FFT and Bode plot, a better multimeter screen. On the computer: the whole record, every setting and key from the page, files from the drive, firmware updates, the gateway. The factory tools stay. Not run on a real instrument yet." width="830">
</p>

### On your computer

- **The whole record, not the points of the small screen.** One capture of both channels takes about 4,200 bytes on the
  wire: 4,096 bytes of samples and the header. The viewer measures and zooms on every sample.
- **Logic lines in 512 bytes.** A program that asks for the two channels as logic lines, as `adhocscope` can, gets one
  bit for each sample. The page makes the lines itself.
- **Captures back to back.** The firmware has two capture buffers. It sends one while it fills the other.
- **The instrument from your chair.** Settings, generator, multimeter, its own keys, the files on its drive and new
  firmware, all over the one USB cable.

### On the instrument

These are the work of the base project. We did not try them: see [What was checked](#what-was-checked-and-what-was-not).

<p align="center">
<img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/scope-1.png" alt="Oscilloscope screen with two traces and measurements." width="270">
<img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/gen-1.png" alt="Signal generator screen." width="270">
<img src="https://raw.githubusercontent.com/rosenrot00/OpenScope-2C23T/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/dmm-02-dc-voltage.png" alt="Multimeter screen with a DC voltage and minimum, average and maximum." width="270">
</p>

The three screens are drawn by the code of the firmware on a computer, with made-up signals. There are
[more of them](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/docs/screenshots/README.md).

- **A longer record.** On older boards, switch one channel off. The other channel then gets all 4,096 samples.
- **Short pulses.** On older boards, Peak Detect keeps the lowest and highest value of each interval. It works from
  50 µs to 20 ms for each division, and you choose it on the instrument.
- **A steady edge.** The firmware places the trigger between two samples, so fast edges stand steadier on the screen.
- **A hardware trigger** in the FPGA of older boards.
- The [firmware README](firmware/README.md) of the base project lists the rest: measurements, math, FFT, Bode plot,
  sweep and modulation, waveforms from a CSV file, the screens.

## Connect

<p align="center">
<img src="docs/f2c23t-connect.svg" alt="One USB cable: the page in Chrome or Edge, or the gateway with adhocscope gw device=COM5, and the USB drive when you turn it on." width="830">
</p>

### The page

Press **USB** in the [viewer](../README.md#the-viewer) and pick the serial port of the instrument. The page was not
tried with this instrument yet.

### The gateway

The [gateway](../README.md#the-gateway-and-the-recorder) opens the serial port of the instrument:

```
adhocscope gw device=COM5
```

### The USB drive

The instrument shows a drive only after you turn it on: `Settings`, the card at the bottom, `PLAY/OK`. It is off again
after every switch-on. It holds your captures, pictures and firmware files, and takes the waveform files of the
generator.

A capture file that you fetch from the drive is written to your computer, but `adhocscope` cannot open it yet. It holds
the packs `Info` and `Frame` of the link, not the common data format.

### With no instrument

`make -C firmware virtual` builds a virtual 2C23T: the protocol and screen code of the firmware on your computer, with
made-up signals, on TCP port 5550. Start it, then run `adhocscope gw device=127.0.0.1:5550`. It needs the generated code
and Clang, see [Build and install](#build-and-install).

## Inside and specifications

<p align="center">
<img src="docs/f2c23t-inside.svg" alt="The inputs, the FPGA that samples into its own memory, the processor that draws the screen and speaks over USB, the generator played by the FPGA and the multimeter part." width="830">
</p>

The processor does not sample the signal itself. The FPGA samples both channels into its own memory, and the processor
reads the finished record. On older boards, DMA moves all 4,096 bytes while the processor does other work.

There are two hardware versions: older boards, and **HW4.0** boards, which come with stock firmware 2.1.0. They differ
in a few lines of this table.

| Item | Value |
|:--|:--|
| Microcontroller | AT32F403A, Arm Cortex-M4F. 240 MHz on older boards |
| Memory | 1 MB flash. 221,304 bytes of RAM for the firmware |
| Sampling hardware | An FPGA: AG1K on older boards, GW1N-2 on HW4.0 |
| Analog channels | 2, 8 bits |
| Logic analyzer channels | 2: CH1 and CH2 become logic lines with a threshold that you choose |
| Sample rate | Up to 50 MS/s on each channel. On HW4.0, up to 40 MS/s |
| Bandwidth | 10 MHz (maker's data) |
| Record length | 2,048 samples on each channel. 4,096 with one channel on older boards |
| Time base | 50 ns to 10 s for each division, 12 divisions |
| Slow roll | From 50 ms for each division. On HW4.0, from 100 ms |
| Vertical scale | 20 mV to 10 V for each division, ×1 or ×10 probe, AC or DC |
| Input | 1 MΩ, protected up to ±400 V peak (maker's data) |
| Trigger | Auto, Normal, Single, Free. Rising or falling edge of CH1 or CH2 |
| Trigger hardware | In the FPGA on older boards. In software on HW4.0 |
| Generator | 1 Hz to 2 MHz, 0.1 to 3.3 V peak to peak, 15 waveforms and your own from a CSV file |
| Sweep and modulation | Linear or logarithmic sweep, frequency modulation at 1 to 10 Hz |
| Multimeter | DC and AC voltage and current, resistance, capacitance, diode, continuity, temperature, live wire |
| Connection | USB full speed (serial port, and a USB drive when you turn it on) |
| Screen | 320 × 240 |

The numbers marked "maker's data" come from the [product page](https://www.fnirsi.com/products/2c23t). All other
numbers come from the code of this firmware. We did not measure any of them on a real instrument.

The analog input circuit sets the bandwidth. At 50 MS/s, a signal of 10 MHz has 5 samples in each period.

| Size of the firmware | Older boards | HW4.0 |
|:--|--:|--:|
| Flash | 199,116 bytes of 229,376 | 200,748 bytes of 495,616 |
| RAM | 215,940 bytes of 221,304 | 211,052 bytes of 221,304 |

The sizes come from our build with ARM GCC 15.2.1. Most of the RAM is the picture of the screen, 153,600 bytes; what is
left of it is the stack. The protocol has a heap of 5 KB, of which the virtual instrument used 3,592 bytes at most. The
firmware stores the two FPGA images packed: one takes 13,796 bytes in place of 46,808, the other 19,233 in place of
115,639.

## Functions on this instrument

- Two inputs, `ch1` `ch2`; logic lines are made of them through thresholds.
- The stream exists in slow roll only, at most 500 samples a second. What needs the stream, such as
  **Compare with a reference** and **Catch words**, is for slow signals only.
- With peak detection each pair of lowest and highest covers two sample intervals.
- A multimeter with its log, the generator with a custom wave from a table or a CSV file, linear or logarithmic sweep
  and frequency modulation of the generator.

## Controls on this instrument

What every instrument has is in [Controls and gestures](../README.md#controls-and-gestures).

**Inputs and time.** 20 mV to 10 V a division (probe ×1 or ×10), DC or AC, 50 ns to 10 s a division, a screen of 12 × 8
divisions. The battery level is in the top line.

- The instrument has no offset of its own: the vertical position moves the trace on the screen, and the page picks the
  input range that still reaches both edges of it.
- The views are Y-T, **ROLL** and XY. The stream has rates only at 100 ms a division and slower (50 ms before hardware
  4.0).
- The page has no choice of acquisition: peak detection is switched on the instrument.

**Trigger card.** Edge only, rising or falling; **AUTO**, **NORM**, **SINGLE**, **FREE**. There is no **Force** key.

**Generator** (Tools):

- **WAVE** switches the output. 16 shapes, the last is custom (**Draw one period**).
- The frequency digit by digit, 1 Hz to 2 MHz; amplitude 0.1 to 3.3 V in steps of 0.1 V.
- **Duty** for square, triangle and sinker pulse: the other shapes have none.
- Sweep and frequency modulation are not on the page: set them on the instrument or with `adhocscope`.

**Multimeter** (Tools):

- A function key turns the instrument to its multimeter: `AUTO`, `V ⎓`, `V ∿`, `Ω`, `▷|`, `F`, `LIVE`, `•))`, `°C`, `A ∿`,
  `A ⎓`, `mA ∿`, `mA ⎓`, `°F`.
- Meanwhile there are no traces and the generator is silent. **OFF** turns the instrument back to its oscilloscope, and
  so does closing the card of a meter that was started from the page.
- The card follows a function changed on the instrument.

**System.**

| Where | What |
|:--|:--|
| Instrument settings | **Brightness** 1 to 5, **Beep volume** 0 to 4, **Auto power off**, **Start screen** (Main menu, Multimeter, Oscilloscope, Generator) |
| Instrument | **Zero calibration** (held; short both probes to their ground clips), **Save settings**, **Beep**, **Power off** (held) |
| Instrument keys | `Move`, `F2` `F3` `F4`, `Auto`, `Menu`, arrows, `OK`, `CH1`, `CH2`, `Save`: a click presses, keeping the key down is a long press |
| Files on the instrument | **Capture** and **Picture** save to its drive; the captures can be downloaded or deleted (held) |
| Firmware | **Choose file** (`F2C23T-*.bin`), then **Update the instrument…** (held) |

**The instrument and the page.** What its own keys change (inputs, scales, time base, trigger, run and stop) shows on the
page. While the page is connected the screen of the instrument says `REMOTE CONTROL`: a key on it brings the picture back
until you disconnect, and that press does nothing else. Keys pressed from the page act and leave the screen dark.

**On connect** the page takes what the instrument has. If the settings kept in the browser differ, it offers to
[restore them](../README.md#your-settings-when-you-connect); **Restore mine** also shows the oscilloscope on the
instrument.

## Build and install

<p align="center">
<img src="docs/f2c23t-install.svg" alt="Get the maker's factory file, build, open the boot loader with MENU and power, copy the .bin file of your hardware version to the drive." width="830">
</p>

> [!WARNING]
> **Make sure that you can go back before you flash.** This firmware has not run on a real instrument. Get the factory
> firmware file for your hardware version from the maker first, and save the bootloader of your instrument.
>
> **Flash the file of your hardware version.** The two files are not interchangeable.
>
> **Do not give your built firmware files to other people.** See [Licenses and credits](#licenses-and-credits).

### 1. Get the tools

| Tool | What for |
|:--|:--|
| [Arm GNU toolchain](https://developer.arm.com/downloads/-/arm-gnu-toolchain-downloads) `arm-none-eabi-gcc` | the firmware, tried with 15.2.1 |
| `make` with a POSIX shell (Git Bash on Windows) | the firmware |
| A C compiler for your computer, such as Clang, and `curl` | the FPGA images, the tests, the virtual instrument |
| .NET 10 and AdHocAgent | the protocol code and `adhocscope` |

To install AdHocAgent and get your volatile UUID, follow
[Get the code and build](../README.md#get-the-code-and-build). Then generate the protocol code: run
`AdHocAgent AdHocScope.cs` in `common/protocol` ([about it](../common/protocol/README.md)).

### 2. Get the FPGA images

The FPGA images are not in this repository. This script downloads them from the base project and packs them. Run it in
this folder.

```powershell
.\get-fpga.cmd
```

On Linux and macOS, run `sh get-fpga.sh`.

### 3. Build

```bash
make -C firmware release ARM_GCC_DIR=/path/to/arm-gcc/bin/
```

The firmware files are in `firmware/dist/`:

| Your instrument | File |
|:--|:--|
| It never had stock firmware 2.1.0 | `F2C23T-v2026.12.10-08008000.bin` |
| It came with stock firmware 2.1.0, or ran it (HW4.0) | `F2C23T-v2026.12.10-HW4.0-08007000.bin` |

### 4. Flash through the bootloader

1. Turn the instrument off.
2. Hold the `MENU` button and press the power button.
3. Connect the instrument to your computer with USB. A USB drive appears.
4. Copy your `.bin` file to that drive.
5. Wait until the instrument has flashed the firmware.
6. Restart the instrument.

On its first start the firmware takes over the factory calibration that it finds in the flash: on older boards the zero
offsets of stock 2.0.2, on HW4.0 the zeros, slopes and gains of stock 2.1.0. If it finds no valid table, it uses default
values. Settings and calibration that older builds of OpenScope saved are not carried over.

### Go back to the factory firmware

This firmware does not change the bootloader. Enter the bootloader again with `MENU` and the power button, and copy the
factory firmware file of the maker to the drive. The base project says that flashing the application cannot damage the
instrument permanently. We did not check this.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Save the bootloader of your instrument</b> (click to open)</summary>

This needs the firmware of this folder or of the base project on the instrument.

1. Open `Settings`, select `BOOTLOADER / EXPORT`, and press `PLAY/OK`.
2. If the drive is on and USB is connected, eject the drive safely. Then press `PLAY/OK` again. The cable can stay
   connected.
3. To copy the files to your computer, turn the drive on: the card at the bottom of `Settings`.

The drive then holds `boot_old.bin` (older boards, 32 KiB) or `boot_hw4.bin` (HW4.0, 28 KiB), with a `.txt` file that
records its checksum. The function only reads the flash. It does not restore or repair a bootloader. Do not flash the
bootloader of an older board onto HW4.0.

</details>

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Update without the bootloader</b> (click to open)</summary>

When this firmware runs, turn the drive on (`Settings`, the card at the bottom, `PLAY/OK`) and copy the new `.bin`
file to the USB drive that the instrument then shows. Its name must start with `F2C23T` and end in `.bin`. The
instrument checks the file, flashes it and restarts. On HW4.0 this takes about half a minute. Do not turn the
instrument off during this time.

The base project tested this update on a real HW4.0 instrument. The firmware of this folder was not tested there.

The firmware also takes a new image over the serial link (pack `UpdateFirmware`).
[From the viewer](../README.md#update-the-firmware-from-the-page), choose the file `F2C23T-*.bin` of your hardware
version. `adhocscope` can send it too.

| Message | Meaning |
|:--|:--|
| `FILE TOO LARGE` | The file does not fit. |
| `NOT A FIRMWARE FILE` | The file is not for this instrument. |
| `FLASH WRITE FAILED` | Writing failed, or the written bytes differ from the file. |
| `TRANSFER INCOMPLETE` | The instrument did not receive the whole file. |
| `BATTERY TOO LOW` | The battery is below 20 %. Connect USB power and copy the file again. |
| `LOGO BACKUP FAILED` | The instrument could not save the factory logo first. |

</details>

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>macOS stops at 0% on HW4.0</b> (click to open)</summary>

Finder can leave the HW4.0 bootloader at `0%`. A helper of the base project writes the file in the order that the
bootloader expects. Run these commands in the folder `firmware`. The first one only checks the file:

```bash
python3 tools/iap_flash_mac.py --check-image <file>.bin
sudo python3 -I tools/iap_flash_mac.py --hw4 <file>.bin
```

Use the second command only on HW4.0, with the instrument in bootloader mode. Wait for **Success** on the instrument.

</details>

The [firmware README](firmware/README.md) of the base project has more about the instrument, its screens and its flash
layout.

## What was checked, and what was not

| What | How |
|:--|:--|
| The firmware builds with ARM GCC 15.2.1, and its tests pass | on a computer |
| The protocol with `adhocscope` and with the driver of the viewer | against a virtual instrument: the screens and protocol code of the firmware, the hardware replaced |
| The viewer page with this instrument | **not tried** |
| Anything on a real 2C23T | **not tried** |
| The number of captures each second over a real USB cable | **not measured** |

What the base project reports of real hardware, not repeated by us:

- The hardware trigger, on a real older board at 50 MS/s and 50 ns for each division: it found the edge in 641 of 641
  records in Auto and in Normal, and reported no false trigger in 100 tries on a constant voltage.
- The update by copying a file works on a real HW4.0 instrument. Oscilloscope, generator, multimeter and storage on
  HW4.0 still need confirmation there. Older boards are its main tested target.

## Licenses and credits

The firmware is based on [OpenScope-2C23T](https://github.com/rosenrot00/OpenScope-2C23T) and keeps its
[GPL-3.0 license](firmware/LICENSE.md). The AdHoc runtime library of the generated code has the PolyForm Shield license.
This license is not compatible with GPL-3.0. You can build the firmware for yourself. Do not give the binary files to
other people.

The hardware trigger of older boards builds on the
[pretrigger work of Lebensgefahr](https://github.com/Lebensgefahr/OpenScope-2C23T/blob/a40b11cabea6e84a2942e3d4f1d881f2c2064df3/docs/fpga-hwtrigger.md).

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Fonts, icons and libraries</b> (click to open)</summary>

| Part | License |
|:--|:--|
| Inter font on the screen of the instrument | [SIL OFL](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/tools/fonts/Inter-LICENSE.txt) |
| Lucide icons | [ISC](https://github.com/rosenrot00/OpenScope-2C23T/blob/c50965ea6af3f08c8894e7579019f2cb20b060b0/tools/icons/LUCIDE-LICENSE.txt) |
| [AdHoc-uPlot](https://github.com/AdHoc-Protocol/AdHoc-uPlot) (a fork of [uPlot](https://github.com/leeoniya/uPlot)) and [rough.js](https://github.com/rough-stuff/rough) in the page | MIT |

</details>
