# DSO150

[AdHocScope](../README.md) · [What changed](#what-changed-from-the-factory-firmware) · [Connect](#connect) ·
[Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

The DSO150 by JYE Tech is the oscilloscope kit that many people solder as their first instrument: one channel, a small
color screen, one knob and four keys, an STM32F103 inside. This folder gives it **new firmware**. The instrument still
works on its own, with its screen and its keys. It also talks to your computer or phone, where
[the viewer](../README.md#the-viewer) shows the signal large and does the heavy work.

<img src="docs/device.svg" alt="A pencil drawing of the DSO150 oscilloscope." width="300">

<sub>The instrument:
[maker's page](https://jyetech.com/dso-150-shell-oscilloscope/).</sub>

> [!IMPORTANT]
> **This firmware has never run on a real DSO150.** It was checked on a computer only, see
> [What was checked](#what-was-checked). And **writing it erases the factory firmware**, on a read-protected chip for
> good: read [Build and install](#build-and-install) first.
>
> What is the same for all instruments is in the [main README](../README.md): [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the DSO150.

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

<p align="center"><img src="docs/dso150-gain.svg" width="830"
alt="Fastest sampling 1 MS/s with the factory firmware and 5.14 MS/s with this one, a capture of 1,024 and of 4,400 samples. Added: a link to a computer and a phone. The factory firmware goes further in volts and in slow time bases."></p>

| | Factory firmware ([maker's page](https://jyetech.com/dso-150-shell-oscilloscope/)) | This firmware (from its code) |
|:--|:--|:--|
| Computer or phone | None named on the page | Live picture, all settings, stream and recording, over UART, or USB after a board change |
| Fastest sampling | 1 MS/s | 5.14 MS/s. [The fastest rates overclock the ADC](#514-million-samples-each-second) |
| Capture | 1,024 samples | Up to 4,400 |
| Trigger | Auto, Normal, Single; rising or falling edge; in the middle of the record | Free, Auto, Normal, Single; rising, falling or either; position set from the viewer |
| Averaging, peak detect | Not named on the page | Both, up to 857 kS/s |
| Volts per division | 5 mV to 20 V | 5 mV to 5 V on the instrument, to 10 V in the viewer |
| Time per division | 10 µs to 500 s | 10 µs to 50 ms on the instrument, 1 µs to 500 ms in the viewer |

The last two rows are where the factory firmware goes further. The analog part of the instrument stays as it is, so the
bandwidth does too.

## Connect

<p align="center"><img src="docs/dso150-connect.svg" width="830"
alt="UART on header J5 through a USB serial adapter at 921,600 baud, or USB after a change to the board. The viewer opens the port itself, or the gateway passes it on."></p>

- **UART**, with the board as it is: a USB serial adapter on the header J5 (PA9, PA10 and ground), at 921,600 baud.
- **USB**, after a change to the board: wire PA11 and PA12 to a USB socket and put a 1.5 kΩ resistor from D+ (PA12) to
  3.3 V. On the copies by FNIRSI those two pins are keys, so they have the UART only.

The viewer in Chrome or Edge opens the serial port itself. For a phone or other computers, start
[the gateway](../README.md#the-gateway-and-the-recorder) and give it the speed of the UART:
`adhocscope gw device=COM4@921600`.

### For your own program

The links carry a plain stream: no frames and no checksums. A session begins only when the host asks for one. Over USB
that is the opening of the port (DTR goes up). Over the UART it is a serial break: the instrument sends nothing there
until one has ended. It then throws away what was left of the session before and, 100 ms later, says the id of the link
once. So a program must send a break each time it opens the serial port, and also after the instrument has restarted.
A byte the instrument cannot read, or an overflow of its buffer, ends the session until the next break or reopening.
This has not been tried on a real instrument.

## Inside and specifications

<p align="center"><img src="docs/dso150-inside.svg" width="830"
alt="BNC, coupling switch and range selection, two 12-bit converters of the STM32F103C8, DMA into a buffer of 9 KB, then screen and keys, UART or USB, and the square generator."></p>

| Item | Value |
|:--|:--|
| Microcontroller | STM32F103C8: Arm Cortex-M3 at 72 MHz, 64 KB flash, 20 KB RAM |
| Converters | The two 12-bit ADCs of the chip. No FPGA and no other converter |
| Analog channels | 1 (BNC) |
| Logic analyzer channels | 1 (`D0`), made from the same BNC input by a threshold |
| Sample rate | Up to 5.14 MS/s |
| Analog bandwidth | 0 to 200 kHz (maker's data) |
| Resolution | 12 bits. Averaging keeps steps of 1/16 of a code |
| Record length | 4,400 samples. About 3,500 with averaging and 1,600 with peak detect |
| Time per division | 10 µs to 50 ms on the instrument, 1 µs to 500 ms in the viewer |
| Volts per division | 5 mV to 5 V on the instrument, and ground |
| Input | 1 MΩ, at most 50 V peak with a ×1 probe (maker's data) |
| Coupling | DC, AC or ground, with the switch of the instrument |
| Trigger | Free, Auto, Normal, Single. Rising, falling or both edges, with level, hysteresis and position |
| Test signal | Square wave on the test lug, 1 Hz to 1 MHz, duty 0 to 100 %, 3.3 V or 0.1 V |
| Multimeter and component tester | None |
| Connection | UART at 921,600 baud. USB after a change of the board |
| Screen | 2.4 inch, 320 × 240 |
| Power | 9 V DC, at most 10 V (maker's data) |

"Maker's data" comes from the [maker's page](https://jyetech.com/dso-150-shell-oscilloscope/). The other values follow
from the code. Nothing was measured on a real DSO150. The analog part before the converter limits the bandwidth, so a
faster sample rate does not raise it. At 5.14 MS/s a signal of 200 kHz gets 25 samples in each period.

The STM32F103 is a cheap and old chip, but it has two ADCs, DMA channels and timers that work without the processor.
The firmware builds on them.

### 5.14 million samples each second

The two ADCs take the input in turns, and DMA puts their values into a buffer of 9 KB. The processor does no work for a
sample.

| Sample rate | Who takes the samples | ADC clock |
|:--|:--|:--|
| 5.14 MS/s | Two ADCs in turns | 36 MHz, above the data sheet |
| 2.57 MS/s | Two ADCs in turns | 18 MHz, above the data sheet |
| 1.71 MS/s | Two ADCs in turns | 12 MHz |
| 1.29 MS/s | One ADC | 18 MHz, above the data sheet |
| 857 kS/s | One ADC | 12 MHz |
| 706 kS/s and lower | A timer starts each conversion | 12 MHz |

> [!WARNING]
> The data sheet allows an ADC clock of 14 MHz. At 5.14, 2.57 and 1.29 MS/s the firmware goes above it, and the accuracy
> at these rates is unknown. The screen of the instrument never asks for them. The viewer asks for 5.14 MS/s at the
> fastest time bases.

### A trigger that the ADC finds itself

Above 500 kS/s the processor cannot look at each sample. The analog watchdog of the ADC sees the level crossing, and a
timer stops the converters after the rest of the record. Then the firmware looks back for the exact sample.

### Less noise, or no lost spikes

For slow time bases the converters run faster than you ask, up to 1.71 MS/s. The processor then combines up to 4,096
readings into one point, with about 40 clock cycles for each reading at the top rate.

- **Average** gives the mean, with less noise and finer steps.
- **Peak detect** gives the lowest and the highest reading, so a short spike stays visible.

Both work at sample rates up to 857 kS/s.

### A live picture on slow time bases

A record longer than 100 ms does not make you wait in Auto or Free mode. The converters write a ring without a stop, and
20 times each second the firmware copies a picture out of it. Such a record has up to 2,240 samples (896 with peak
detect).

### A stream without gaps

The instrument can send samples one after another, as long as you like. Two 12-bit samples travel in 3 bytes, or one
sample in 1 byte, or one logic sample in 1 bit. Averaged samples take 2 bytes. Two packs are prepared at a time. If the
line is too slow, a `Lost` pack says exactly how many samples are missing.

| UART speed | 12-bit samples each second (computed) |
|:--|:--|
| 921,600 | About 60,000 |
| 2,000,000 | About 130,000 |
| 4,500,000 | About 295,000 |

The firmware takes a faster UART speed when a program asks for it; the viewer and adhocscope do not ask. The speed of
the USB was not measured.

### All of it in 64 KB

The whole firmware has the screen, the menu, the capture and the protocol. It uses no HAL and no operating system. Its
only library is the AdHoc runtime.

| Build | Flash, of 62 KB | RAM, of 20 KB |
|:--|--:|--:|
| UART and USB | 50,540 bytes | 19,412 bytes |
| UART only | 49,680 bytes | 19,196 bytes |
| USB only | 49,704 bytes | 18,604 bytes |
| FNIRSI copies | 49,676 bytes | 19,196 bytes |

The last 2 KB of flash keep the calibration. The RAM includes the sample buffer of 9 KB, the stack and a heap of 4 KB.
With every command of adhocscope and several connections in a row on a 32-bit virtual instrument, the heap never held
more than 2,248 bytes (measured when the links still carried frames). These sizes come from GCC 16.2.

## Functions on this instrument

The functions themselves are in [every processing function](../README.md#every-processing-function). On the DSO150:

- There is one input, `ch1`; the logic line `d0` is that input through a threshold. So it cannot do what needs two
  signals.
- The generator is a square wave only. The frequency response of `adhocscope` gives the gain (no phase) at the
  amplitude you choose, and can set it against a sweep you kept before.
- The stream is 8 or 12 bits; the speed of the link sets its limit.
- There is no multimeter, and no firmware update from the page.

## Controls on this instrument

The controls that every instrument has are in [Controls and gestures](../README.md#controls-and-gestures). Here is what
is particular to the DSO150.

### In the viewer

| Control | On the DSO150 |
| --- | --- |
| Channels | `CH1`, and the line `D0`: the input through a threshold. |
| V/div | 5 mV to 10 V, times the probe (x1 or x10). 5 mV and 10 mV use the same input range, and so do 500 mV and 1 V. |
| Coupling | No keys: GND, DC or AC is a mechanical switch. The information line in the System card says where it is. The channel badge shows no coupling sign. |
| Acquisition | Sample, Average, Peak. With Sample and a smoothing other than Off, the instrument averages. |
| Threshold | A knob that appears when `D0` is on. It shows Auto while the instrument holds its default, 1.5 V. |
| time/div | 1 µs to 500 ms. |
| Trigger | FREE, AUTO, NORM, SINGLE. Rising, Falling, Either. Force and 50 %. With `D0` alone, the level is the threshold of the line. |
| Generator | The "Generator" key opens it. "OUTPUT" switches it. Square only: frequency 1 Hz to 1 MHz, duty 1 to 99 %, amplitude 0.1 V or 3.3 V. The FNIRSI copies give 3.3 V only, and the page shows no amplitude knob once it has heard from one. "Frequency response" in the Tools card uses it. |
| Roll view | In the Horizontal card: sample rate from 1 kS/s to 5.14 MS/s ("· 8 bit" marks 8-bit values), time window, "Live", "Record", "Save data". Above 90 kS/s (700 kS/s for `D0` alone) the link loses samples. The line under the keys counts them ("lost", "recorded"). |
| Not here | Meter, counter, trigger types, firmware update. |

The System card has these. Hold a key of the "Instrument" group for it to act.

| Item | What happens |
| --- | --- |
| "Restart" | Restarts the instrument. |
| "Zero calibration" | Short the probe to its ground clip first. Measures 0 V of every range, for the present position of the switch (AC or DC). |
| "Clear the zero calibration" | Factory zeros, AC and DC. The gain stays. |
| "5 V calibration" | Switch at DC, 5 V DC on the input. Corrects the gain. |
| "Instrument keys" | V/DIV, SEC/DIV, TRIGGER, OK, ADJ ●, ADJ −, ADJ + press the keys and turn the knob of the instrument. Hold V/DIV, SEC/DIV, TRIGGER, OK or ADJ ● in the page for its long press. |
| Information line | "DSO150 kit" or "FNIRSI DSO-150", and "Coupling switch: ...". |

### The page and the instrument

- On connect the page takes the settings of the instrument. It does not write its own by itself:
  [your settings when you connect](../README.md#your-settings-when-you-connect).
- The page follows the keys of the instrument: V/div, time/div, horizontal position, trigger edge, mode and level, run
  and hold, generator, "Inputs" and the threshold.
- While the page is connected, the screen of the instrument shows "REMOTE CONTROL". The first key press only brings
  the screen back. After that the keys work as usual. A key pressed from the page also brings the screen back.
- While the instrument is in its menu or in a calibration, no captures come to the page.

### Keys and knob on the instrument

A long press is 0.8 s. The knob turns the item that is lit in the bar at the bottom or in the tile. On the FNIRSI
copies the Up and Down keys turn; held, they repeat.

| Key | Short press | Long press |
| --- | --- | --- |
| V/DIV | Knob on V/div, and on the vertical offset ("V OFFSET") in turn. | Auto setup. Any key stops it. |
| SEC/DIV | Knob on time/div. | Vertical offset to zero. |
| TRIGGER | Knob on edge, level, mode and V/div in turn. | Level (and threshold of `D0`) to the middle of the signal. |
| OK | Statistics tile on or off. With cursors: time cursors or voltage cursors. | Cursors on or off. |
| Knob press | Run or hold. With cursors: the other cursor. While a stream runs: stops it. | Menu. |

With cursors on, turning the knob moves the selected cursor: 1 pixel, or 5 pixels when you turn fast.

### Menu

Turn to move, press the knob to choose. OK or a long knob press goes back.

| Item | Inside |
| --- | --- |
| "Test signal" | "Output" on or off, "Amplitude" 100 mV or 3.3 V (not on the FNIRSI copies), "Frequency" (100 Hz, 1 kHz, 10 kHz, 50 kHz in turn), "Duty" (a press sets 50 %). |
| "Calibration" | "Basic calibrate": probe to ground, switch at DC, OK, then the same for AC. "5V calibrate": 5 V at DC, OK; V/DIV there sets the gain back to 1. "Wipe calibration". A long knob press leaves a calibration. |
| "Control" | "Knob normal" or "Knob reversed". |
| "Misc" | "Info", "VCC ADC", "Format data" (all settings and the calibration back to default). |
| "Inputs" | A press changes CH1, CH1 + D0, D0 in turn. |

## Build and install

<p align="center"><img src="docs/dso150-install.svg" width="830"
alt="Build the firmware, connect an ST-Link and remove read protection, which erases the factory firmware for good, write the file at 0x08000000, then connect and calibrate."></p>

> [!WARNING]
> **Flashing erases the factory firmware.** A read-protected chip must lose its protection first, and that erases the
> factory firmware for good. The converters, the display, the keys, USB and UART of this firmware never ran on a real
> board. Expect faults.

### Build

For the firmware you need `arm-none-eabi-gcc`, `make` and the code generated from
[AdHocScope.cs](../common/protocol/README.md), which the repository does not contain:

```bash
make -C firmware
```

If the compiler is not on your PATH, add `GCC_BIN=<its bin folder>/`. The result is `firmware/build/dso150.bin`. As it
is, it has both links.

| Option | Effect |
|:--|:--|
| `LINK=uart` or `LINK=usb` | Only one link |
| `BOARD=fnirsi` | The keys and the switch of the FNIRSI copies, without USB and the 0.1 V test signal |
| `FULL_STEP=1` | For a knob with four steps in each click |

The knob works on the board as sold (PB0, PB1) and on a board whose knob was moved to PB14 and PB15, as lnDSO150 asks.

### Flash

The firmware starts at the beginning of the flash and replaces any boot loader. There is no update over the USB.

An update or a step back to an older build keeps the calibration, as long as the tool erases only the pages it writes: a
full erase of the chip takes the calibration with it.

- Use an ST-Link on the SWD pins PA13 and PA14, with GND and 3.3 V. The
  [lnDSO150 wiki](https://github.com/mean00/lnDSO150/wiki) shows where the pads are.

  ```bash
  st-flash --reset write firmware/build/dso150.bin 0x08000000
  ```

- Or use the serial boot loader of the chip on the header J5, with BOOT0 set to 1, and a tool such as `stm32flash`.

### Back to the factory firmware

This folder does not contain the factory firmware. JYE Tech gives it on its
[firmware page](https://jyetech.com/firmware-dso-150-shell), with a
[guide to the upgrade](https://jyetech.com/wp-content/uploads/2019/01/dso150-shell-how-to-upgrade-firmware.pdf). Read
that page first:

- Some boards need an activation code from JYE for version 110 or later.
- Version 113-15015-122 is for the assembled instrument, not for the kit.

Nobody tried this way back with this project.

## What was checked

On a computer only:

- The firmware builds.
- The tests of the capture pass.
- A virtual instrument (this firmware with made-up converters and keys) answered the drivers of the viewer and of the
  tool.

Never on a real DSO150: the converters and with them every voltage and speed, the display, the keys and the knob, the
range selection, USB, the UART and its session, calibration, and the way back to the factory firmware.

## Licenses and credits

- **Firmware** is our own. The facts about the board (pins, ranges, calibration, display) come from
  [lnDSO150](https://github.com/mean00/lnDSO150) by mean00. Its code is not part of this folder.
- **Generated code** in `gen` is free to use. The AdHoc runtime library in `lib` has the PolyForm Shield 1.0.0 license.
  The repository does not contain either of them.
