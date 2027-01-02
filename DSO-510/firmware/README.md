# DSO-510 open firmware

Replacement firmware for the **FNIRSI DSO-510** handheld oscilloscope + signal generator, written from
scratch in C, not from the stock firmware, by Jacob Rossel
([FNIRSIDSO510-Firmware](https://github.com/jRossel0310/FNIRSIDSO510-Firmware), [MIT](LICENSE)); the AdHoc protocol in
it is new. It keeps what the stock firmware does well and adds what it lacks:

- **Captures as data** instead of BMP screenshots: long-press Run and the capture lands on the scope's USB drive as
  a file of AdHoc protocol packs - the raw ADC codes and everything needed to turn
  them into volts and seconds.
- **USB drive on demand**: the computer sees no drive until **USB drive** is turned on in the menu of the instrument;
  off again after power-on.
- **Full control and all data over USB** in the AdHoc protocol: live frames, measurements and a
  gap-free sample stream at 1 kS/s ... 500 kS/s - each by subscription, every setting, the captures on the drive, firmware update - from a
  program on the computer.
- **Its own network**, with a W5500 module on the SPI ( see the [project](../README.md) ): the instrument serves the web
  page from its drive and the connection behind it on one port, encrypted with Noise. Not yet tried on hardware.
- **Scope and generator at the same time**: 9 waveforms, 1 Hz ... 50 kHz, 0.1 ... 3.0 Vpp, offset and duty.
- **Real-time 24 / 48 MS/s** capture (four interleaved DMA streams) and the 50 / 100 / 200 ns/div timebases.
- **12 measurements**, any three shown at once in the bottom bar.
- **Settings remembered** across power-off, including the auto-zero result; auto shutdown (5 / 10 / 30 min).

The FNIRSI bootloader and the factory calibration are never touched, so you can always go back to the stock
firmware (see [Going back to stock](#going-back-to-stock)).

## Screens

These images are rendered on a PC by the firmware's own drawing code (see [`sim/`](#screen-emulator)), so they
show exactly what the LCD shows, without the glare of a photo. Photos of the real device are in
[`docs/photos/`](https://github.com/jRossel0310/FNIRSIDSO510-Firmware/tree/7fccb303e37f990ffef4888f9dc6dbfa55d68431/docs/photos).

| | |
|---|---|
| ![1 kHz sine](docs/screens/scope_sine.png) | ![square wave with width and RMS](docs/screens/scope_square.png) |
| 1 kHz sine from the built-in generator | Square wave; the three measurement slots set to Freq / Width+ / RMS |
| ![settings menu](docs/screens/menu.png) | ![generator page](docs/screens/generator.png) |
| Settings menu (long-press Mode) | Generator page (menu → Generator) |
| ![48 MS/s capture](docs/screens/fast_48msps.png) | ![sample stream](docs/screens/logger.png) |
| 50 kHz at 2 µs/div, 48 MS/s (the generator's 20 DAC steps are visible) | The screen while a client takes the sample stream |

## Installing

1. Build the firmware: `make -C fw` writes `fw/build/APP_DSO-510_app.bin`.
2. Switch the scope off. Press the **wheel** down and, holding it, press **Power**. Plug the cable in: the scope
   appears on your PC as a USB drive named `DSO-510` containing `Ready.TXT`. The maker's manual says to keep Power
   held until the copy ends; on a unit that shipped with stock 2.2.1 the drive stays without that.
3. Copy the `.bin` file onto that drive. The scope flashes it, disconnects, and starts the new firmware.

On Linux, [`tools/flash.sh`](https://github.com/jRossel0310/FNIRSIDSO510-Firmware/blob/7fccb303e37f990ffef4888f9dc6dbfa55d68431/tools/flash.sh) waits for the update drive and copies the file for you:
`tools/flash.sh fw/build/APP_DSO-510_app.bin`.

### Windows: "There's a problem with this drive"

When the scope is plugged into a Windows PC, Windows may offer to *scan and fix* the `DSO-510` drive. You can
close that message: the drive opens and the files are fine. The prompt most likely comes from the FAT
"volume dirty" flag, which another computer (or Windows itself) leaves set when the drive is unplugged or the
scope disconnects to save a capture while the drive is mounted; on Linux, `fsck.vfat -n` reports only that flag
and no real errors. Running the repair has not been tested; if you do run it, copy your capture files off first.

### Early units (shipped with stock firmware 1.0.0)

This firmware was developed on a unit running the stock 2.0.x firmware. Early units that shipped with stock
firmware 1.0.0 may store their factory calibration in a different format. If so, the scope shows
"No factory cal" at power-on and a red `!` in the top bar, and the trace may sit off zero. The calibration is
not erased: this firmware only reads FNIRSI's calibration page and never writes it, and going back to stock
brings it back.

Until that format is supported, run **auto-zero** once (short the probe tip to its ground clip, long-press
Auto). It measures the offsets on every range, saves them, and the `!` goes away. If you have such a unit,
please flash the `caldump` test app (`fw/apps/caldump`, built with `make -C fw APP=caldump`), which shows the raw
calibration page on screen, and post a photo in an issue so the format can be added.

### Going back to stock

Download the stock firmware from FNIRSI's website and install it the same way (update button + Power, copy
the file). The stock firmware's own settings and calibration are untouched by this firmware.

## Using it

| Key | Short press | Long press |
|---|---|---|
| **Mode** | cycle what the wheel and Up/Down control: Time \| Volts → TrigPos \| Offset → TrigPos \| Level → Gen Freq \| Amp | open / close the settings menu |
| **Wheel** left/right | timebase, trigger position or generator frequency (per the mode above) | |
| **Up / Down** | V/div, offset, trigger level or generator amplitude | |
| **Wheel press** | in Gen mode: fine frequency steps (`~`) | |
| **Run** | run / stop | save the capture to the drive |
| **Auto** | auto-set (timebase, V/div, offset, trigger for the input signal) | auto-zero (short the probe first) |
| **Power** | | switch off |

- **Top bar**: timebase, RUN/STOP, the current control mode, `G` while the generator output is on, `USB` while
  a PC streams frames, battery. A red `!` means the scope has no factory calibration and has not been auto-zeroed.
- **Bottom bar**: V/div, trigger mode, probe, coupling, edge; below it the three measurements.
- **Settings menu**: coupling, probe ×1/×10, trigger mode (Auto / Normal / Single), edge, the generator page,
  the three measurement slots (frequency, period, duty ±, pulse width ±, max, min, peak-peak, amplitude, RMS,
  average), auto shutdown, smoothing, view (trace / spectrum), inputs (CH1, CH1+Logic, Logic) and USB drive.
- **Generator page**: output on/off, waveform (sine, square, triangle, sawtooth, DC, half-wave, full-wave,
  exponential rise / fall), frequency, amplitude, offset (DC: level), duty (square). The `actual` line shows the
  frequency the hardware really produces.
- Settings are saved when you switch off with the Power key, or at once on a client's request (file `DSO510.ADH`
  on the drive). Delete it to get the defaults back; a `DSO510.CFG` left by the previous version is read while there
  is no `DSO510.ADH`, so delete that one too. Nothing is saved if the battery runs flat or the PC is using the drive
  at that moment.

### Smoothing

`Smoothing` in the settings menu (also `Vertical.smoothing` over the protocol) is how much the trace is averaged:
`Off`, `Low`, `Medium` (default), `High` - aiming at 0, 1, 2 and 3 bits more than the 8 of the converter. Where the
time base leaves the converter speed to spare (slower than 10 us/div) it reads faster and averages (high resolution);
where it does not, a Gaussian FIR takes over, with the filter lengths of the ERES of LeCroy (no overshoot). The
filter costs bandwidth, and a pulse shorter than the averaged stretch is flattened: take `Off` to see the raw
readings. In the stream only the averaging works, and at 500 kS/s `High` averages as `Medium` does.

## Capture files

Long-press **Run** (or **Save capture** on a client) saves the capture on screen to `CAPTURE/CAP0001.ADH`,
`CAP0002.ADH`, ... on the scope's drive (5 MB; a capture is about 5 KB, so there is room for hundreds). If the PC
has the drive mounted, the scope briefly disconnects while it writes, then reconnects.

A file holds the same binary packs the link carries, described as `DataFile` in the
former protocol of this instrument: `Info`, then `Frame` - 4800 raw 8-bit ADC codes (four screens) with the
sample rate, V/div, coupling, probe, trigger and calibration. Volts and time are computed by the reader. A part of the
sample stream saved by a client is `StreamScale`, `Samples` and `Lost`. The page and the SDK that opened these files are not in the repository now.

## Using the scope from a PC or a phone

The instrument is a USB serial port that speaks the AdHoc protocol. The [common viewer](../../viewer/README.md) drives it,
and [adhocscope](../../common/tool/README.md) is its gateway, recorder and AI access; see the [instrument](../README.md).

The stream on the port is plain: packs back to back, no framing. A session starts when a program opens the port (DTR
rises): the instrument sends the id byte 50 ms later, once. Input that the firmware cannot read ends the session; close
the port and open it again. A session that a suspend of the computer ended is not started again either. (The settings
file on the drive is storage, not a link: its packs keep their frames and CRC.)

## Building from source

Needs `arm-none-eabi-gcc` (any recent version) and `make`; the tests need a host C compiler.

```sh
make -C fw            # firmware: fw/build/APP_DSO-510_app.bin
make -C tests         # host unit tests (no hardware needed)
make -C sim/device    # a virtual instrument: this firmware on the PC, its USB port on TCP 127.0.0.1:5510
```

The virtual instrument forgets its drive on exit; run it with `DSO_FLASH=file` to keep the flash in that file, and
with `DSO_SCREEN=file.ppm` to watch its screen.

`make -C fw everything` also builds the small hardware test apps in `fw/apps/` (key test, flash test, the
interleave bench, ...); each is installed the same way and every one of them powers off with a long Power press.

### Screen emulator

`make -C sim` builds the firmware's UI code (`fw/app/ui.c` and `fw/core/`) for the PC, feeds it the generator's
own waveform tables sampled like the real ADC, and writes the screenshots above to `docs/screens/`
(needs Node for the PNG step).

## Repository layout

| Path | What |
|---|---|
| `fw/app/` | the scope application (main loop, UI, capture and settings files: `store.c`, the link: `remote.c`) |
| `fw/core/` | hardware-independent logic, all host-tested (trigger, measurements, generator maths, settings, USB protocol, ...) |
| `fw/common/` | drivers: LCD, ADC capture (single and interleaved), front end, DAC generator, SPI flash, USB device |
| `fw/storage/` | FAT volume on the SPI flash (FatFs), capture and settings files |
| `fw/third_party/fatfs/` | FatFs R0.15a by ChaN |
| `tests/` | host unit tests |
| `tools/` | flash helper, font generator, Ghidra scripts |
| `sim/` | screen emulator for the README images; `sim/device` - the virtual instrument |
| `docs/` | screenshots and photos |
| `NOTES.md` | reverse-engineering notes and hardware test results |

## State

Version 2.0.0 runs on a real unit that left the factory with stock firmware 2.2.1. The factory calibration is read,
settings and measurements go over USB, captures are saved to the drive, the sample stream at 500 kS/s loses nothing,
the generator gives all nine waveforms (checked at 1 kHz, 2 Vpp on the scope's own input), and a newer firmware goes in
over the USB link. Many of these checks were made in December 2026 with the protocol that the instrument had before.
With the present protocol ( [common/protocol](../../common/protocol/README.md) ), the files on the drive, the settings
and firmware updates were checked again on the unit, and on 2 January 2027 it took the present stream without framing.

Not tried or not confirmed on hardware: the network module, the keys of the case one by one, the backlight brightness,
the buzzer. The complete list is in [What was checked](../README.md#what-was-checked). The bootloader is not touched,
so the update mode and a copy of a `.bin` file bring a unit back.

The generated code of the protocol is not kept in the repository: run `AdHocAgent AdHocScope.cs` in `common/protocol`
before you build.

## Hardware notes

Artery AT32F403A at 240 MHz, external 8-bit ADC (3PEAK 3PA1030) on GPIOB, ST7789 320×240 LCD, 8 MB SPI NOR
flash (5 MB user drive), USB full speed. The pin map, timer and DMA usage, and what was learned from the stock
firmware are in [`NOTES.md`](https://github.com/jRossel0310/FNIRSIDSO510-Firmware/blob/7fccb303e37f990ffef4888f9dc6dbfa55d68431/NOTES.md).

Known limitations: about 1 % of 48 MS/s frames have one stream sampled 20 ns late (a bus-timing limit of the
chip); at 24 / 48 MS/s an isolated one-sample spike is filtered out, which would also remove a genuine 20 ns
pulse; file timestamps are fixed because the scope has no clock. Tested mainly on Linux; on Windows the
drive works but Windows may suggest repairing it (see above). macOS is untested.

## Licence

MIT — see [LICENSE](LICENSE). FatFs (`fw/third_party/fatfs/`) and the 8×8 font (`fw/common/font8x8.h`) carry
their own permissive notices. This project is not affiliated with FNIRSI.
