# FNIRSI DSO-TC3

[AdHocScope](../README.md) · [What it adds](#what-this-adds-to-the-factory-firmware) · [Connect](#connect) ·
[Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

<p align="center"><img src="docs/device.svg" alt="A drawing of the FNIRSI DSO-TC3" width="260"></p>

The FNIRSI DSO-TC3 is a small blue box with an oscilloscope, a signal generator and a component tester. This project
**adds a computer link to its factory firmware**: a web page and your own programs then drive the scope and the
generator, and the signal shows large on a computer or phone. All functions of the factory firmware stay. The maker's
page of the instrument is [fnirsi.com/products/dso-tc3](https://www.fnirsi.com/products/dso-tc3).

> [!WARNING]
> **This extension has never run on a real instrument.** We checked everything here on a computer only, see
> [What was checked](#what-was-checked). Read [Build and install](#build-and-install) before you write anything into
> your device.

> [!IMPORTANT]
> **What is the same for all instruments is in the [main README](../README.md):** [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the DSO-TC3.

## Contents

- [What this adds to the factory firmware](#what-this-adds-to-the-factory-firmware)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [Build and install](#build-and-install)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What this adds to the factory firmware

<p align="center"><img src="docs/dsotc3-adds.svg" width="830"
alt="FNIRSI's firmware stays: oscilloscope, signal generator, component tester, keys. The extension adds a live picture on a computer or phone, settings from there, recording and programs. Never run on a real instrument."></p>

| | The instrument as you bought it | With the extension |
|:--|:--|:--|
| Who drives the scope and the generator | Its buttons | Its buttons, the page and your programs |
| Where you see the signal | On its 2.4 inch screen | There, or large on a computer or phone |
| Slow signals (100 ms per division and slower) | On the screen | Also a stream to the computer without gaps, up to 250 samples a second, which you can record |
| Component tester | On the instrument | The same; its results stay on the instrument |

## Connect

<p align="center"><img src="docs/dsotc3-connect.svg" width="830"
alt="One USB serial port. The viewer in Chrome or Edge opens it with the USB button, or the gateway opens it for a phone and other computers. A session begins and ends with 8 bytes."></p>

The instrument connects with its USB cable and is a serial port (`19F5:5740`). Use one of these:

- **The viewer** in Chrome or Edge: the **USB** button opens the port and the session by itself.
- **[The gateway](../README.md#the-gateway-and-the-recorder)**, for a phone, other computers and programs. A serial port
  does not tell what is on it, so name the instrument: `adhocscope gw device=tc3:COM5`. (Where the gateway asks what is
  on a port, choose DSO-TC3.) The tool was not tried this way on a real instrument.

### For your own program

The port is shared with the console of the factory firmware. A client opens a session with one write of 8 bytes,
`AD 0C 41 64 48 6F 63 01` (`00` at the end closes it). The instrument does not notice that the port was closed.

In a session the packs follow one another, as a plain stream: no frames and no checksums. The instrument says the id of
the link once, 50 ms after the write that opened the session, and throws away what was left of the session before. So a
client starts each time with a new session: it closes, reads off what still comes, and opens. Bytes the instrument
cannot read, or more than its buffer takes, end the session: it says nothing until the next opening.

## Inside and specifications

<p align="center"><img src="docs/dsotc3-inside.svg" width="830"
alt="BNC, the factory input stage, the 12-bit converters of the N32G45x and FNIRSI's firmware. The extension in free flash is reached from twelve places of the firmware and talks over USB serial."></p>

| What | Value |
|:--|:--|
| Microcontroller | Nations N32G45x, Cortex-M4 |
| ADC | 12 bit, inside the microcontroller. At the fastest time bases two converters take turns |
| Analog channels | 1 |
| Logic analyzer channels | 1: the same input, compared with a threshold. There are no digital inputs |
| Sample rate | Up to 10.3 MS/s |
| Analog bandwidth | 500 kHz by the maker's figure, not measured here |
| Capture | 600 samples, or a continuous stream on slow time bases |
| Time base | 1 µs to 10 s per division, 22 steps |
| Vertical scale | 10 mV to 10 V per division, 10 steps, with ×1 or ×10 probe setting |
| Input | AC or DC coupling |
| Trigger | Auto, Normal or Single. Rising or falling edge |
| Generator | Sine, square, pulse, triangle, sawtooth, DC, 1 Hz to 100 kHz, up to 3.3 V |
| Component tester | The one of the factory firmware |
| Connection | USB serial port of the instrument (`19F5:5740`) |
| Screen | 2.4 inch, 320 × 240 |

The ranges, the sample rates, the capture and the generator limits come from the code of the extension and from the
[base project](https://github.com/edupsousa/dso-tc3-custom). That project analyzed the factory firmware. It also names
the microcontroller. We did not measure any value on a real instrument.

**Bandwidth.** The maker states 500 kHz. The extension does not change the input stage. A signal far above that frequency
comes out smaller than it is.

**Input voltage.** We did not check the limits of the input or of the test pins. Obey the manual of your instrument.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Sample rate at each time base</b> (click to open)</summary>

| Time base per division | Samples in a second | What the computer gets |
|:--|:--|:--|
| 1 µs, 2 µs | 10.3 M | captures of 600 samples |
| 5 µs | 5.1 M | captures of 600 samples |
| 10 µs, 20 µs | 2.5 M, 1.25 M | captures of 600 samples |
| 50 µs, 100 µs, 200 µs | 500 k, 250 k, 125 k | captures of 600 samples |
| 500 µs, 1 ms, 2 ms | 50 k, 25 k, 12.5 k | captures of 600 samples |
| 5 ms, 10 ms, 20 ms, 50 ms | 5 k, 2.5 k, 1.25 k, 500 | captures of 600 samples |
| 100 ms to 10 s | 250 down to 2.5 | a continuous stream, no gaps |

The rates come from the numbers that the factory firmware reports. From 10 µs per division they are 25 samples in each
division.

</details>

### How the extension sits in the firmware

The factory firmware keeps running. The extension adds its own code to free space in the flash. The image changes twelve
places of 4 bytes in the factory firmware: eleven send it into that code, and one takes out a reset of the generator.

- **10.3 million samples in a second.** At 1 µs and 2 µs per division two 12-bit converters take turns on one input.
- **A copy only when someone listens.** The extension copies a capture only while a program asks for captures. It has two
  buffers. One goes to the line while the next one fills.
- **A stream without gaps on slow time bases.** The interrupt of the ADC stores each sample with its range in the top 4
  bits. A change of range therefore loses nothing.
- **A logic line in about 96 bytes.** A capture of 600 samples takes about 1,250 bytes on the line. As a logic line it
  takes about 96.
- **No drawing for a screen that nobody watches.** The extension stops the factory drawing while a program listens.
- **Honest counts.** The line can be slower than the ADC. The instrument then tells how many captures and samples it did
  not send.

| What the extension takes | Value |
|:--|:--|
| Flash | 31,992 bytes of the 135,168 bytes that were free |
| RAM | 13,968 bytes of 16,384 |
| Peak of the heap (32-bit, measured on a computer) | 1,728 of 3,072 bytes |
| Memory allocations for each capture | 0 |

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Speed in the model</b> (click to open)</summary>

These numbers come from the extension run on a computer with a model of the factory firmware, at 5 µs per division. The
model gives the line 55 µs for each USB packet. They are not speeds of a real instrument.

| Where | Analog captures in a second | Logic line captures in a second |
|:--|:--|:--|
| Windows | about 500 | about 5,500 |

</details>

## Functions on this instrument

The functions themselves are in [every processing function](../README.md#every-processing-function). On the DSO-TC3:

- There is one input, `ch1`; the logic line `d0` is that input through a threshold. So it cannot do what needs two
  signals.
- The stream exists on slow time bases only (roll mode), at most 250 samples a second. **Compare with a reference**,
  **Catch words** and recording are for slow signals only.
- A frequency response from `adhocscope` gives the swing at the input against the amplitude of the generator, without
  the phase.
- Captures have no "triggered" flag, and one of a served instrument begins anywhere. The page searches each for the edge
  itself. `adhocscope` does not: in auto mode it shows `trig=no(auto)`, and in normal and single mode it calls a capture
  triggered although the instrument says nothing of that.
- There is no multimeter, and no firmware update from the page.

## Controls on this instrument

The knobs, gestures, keys and cards that every instrument shares are in
[Controls and gestures](../README.md#controls-and-gestures). Here is only what is particular to the DSO-TC3.

### The cards of the page

| Card | What you find |
|:--|:--|
| Vertical | `CH1` and the logic line `D0 · Logic` with a **Threshold** knob. 10 mV to 10 V per division with a ×1 probe (10 steps), ×1 or ×10, DC or AC. The position goes 4 divisions up or down. With `CH1` off the instrument compares the line itself and sends only its bits. |
| Horizontal | 1 µs to 10 s per division (22 steps). There are no acquisition keys. The horizontal position belongs to the page; nothing is sent to the instrument. From 100 ms per division the screen fills as the signal comes, newest at the right edge, without a trigger. |
| Trigger | Source `CH1` or `D0`; edge only, rising or falling; **AUTO**, **NORM**, **SINGLE**. There is no **Force** key. The level reaches as far as the screen of the instrument. The page finds the edge in each capture itself and shows **Wait** where there is none; captures without an edge come in **NORM** too, so the picture is not held. |
| Generator | Sine, square, pulse, triangle, sawtooth, DC. 1 Hz to 100 kHz, AMPL up to 3.3 V in 33 mV steps, DUTY on square, pulse, triangle and sawtooth. No MID knob; AMPL sets the level of DC. The generator cannot be switched off, so the page has no output key for it. |

> [!WARNING]
> **The trigger level of the instrument may go the wrong way.** A reading of the factory firmware suggests that the
> instrument counts its level in the opposite direction to what the extension and the programs here send. Only a real
> instrument can tell.

The **ROLL** view streams at 2.5 to 250 samples a second. The rate is a time base of the instrument (250 S/s is
100 ms per division, 2.5 S/s is 10 s). A time per division that you turn meanwhile is set when the stream ends.

<p align="center"><img src="docs/screenshots/generator.png" width="720"
alt="The page with the DSO-TC3: a trace of serial data, the card of the generator at the right."></p>

<sub>The page with the card of the generator. The signal on it is not from a real instrument.</sub>

### Instrument cards (System)

| Card | What you find |
|:--|:--|
| Instrument keys | **Back**, **Select**, **Up**, **Down**, **+**, **−**. Only **Select** has a long press: it opens the settings screen. The keys work on every screen of the instrument. |
| Diagnostics report | The firmware version, the screen that is shown and the calibration of the component tester. |

There are no files, screen picture or firmware update. Vertical, time, trigger and run / stop work only while the
instrument shows its oscilloscope; elsewhere the page says **The instrument is not on its scope screen**.

### The page and the instrument

- The page takes the settings of the instrument and writes nothing by itself:
  [your settings when you connect](../README.md#your-settings-when-you-connect).
- What you change with the buttons shows on the page: time and vertical settings, trigger, run / stop, generator.
- The generator screen of the instrument opens on the waveform, frequency, duty and amplitude that are on the output,
  also when the page set them.

### On the instrument

- While a program takes data or settings, the screen says **REMOTE CONTROL**, **Press any button to show the screen**,
  at half light, and nothing else is drawn. A button brings the screen back until the session ends, and that press does
  nothing else; **Back** held still switches the instrument off. Keys pressed from the page do not wake the screen.
- The notice of a low battery before a power off is shown in any case.
- If the page goes away without closing the session, the notice stays until you press a button.

## Build and install

<p align="center"><img src="docs/dsotc3-install.svg" width="830"
alt="Get FNIRSI's firmware V0.3, build the image, switch off and hold DOWN while pressing POWER, write the image. The factory file written the same way undoes it. Nobody has written this image into an instrument yet."></p>

> [!WARNING]
> - **Nobody has written this image into an instrument.** It may not start.
> - The image holds the factory firmware V0.3. It replaces the version that your instrument has now.
> - **Do not give the built files to other people.** The extension is GPL-3.0. The AdHoc runtime library has another
>   license, which GPL does not accept.
> - The factory firmware belongs to FNIRSI. It is not part of this repository.
> - **Treat the probe ground as joined to the ground of your computer.** Never connect the input to mains voltage.
> - Discharge a capacitor before you test it.

### 1. Build the image

Get the factory firmware V0.3 from the maker and put it into `image/stock/`. [image/README.md](image/README.md) gives the
file name and its SHA-256. The image needs `make`, ARM GCC and clang.

The protocol code is generated: first run `AdHocAgent AdHocScope.cs` in [../common/protocol](../common/protocol/README.md)
(host `DSOTC3`). Then:

```powershell
make -C image ARM=/path/to/arm-none-eabi/bin/
```

The image is `image/out/DSO-TC3_adhoc.s19`. `make -C firmware/make GCC_BIN=/path/to/arm-none-eabi/bin/ BUILD=build`
builds the extension alone, without the factory file.

### 2. Write the image into the instrument

1. Switch the instrument off.
2. Hold the DOWN button and press POWER. The screen shows the USB update icon.
3. Write the image with the update tool from the maker's archive, or with `flash_update.py` of the base project.

We have not run either tool with this image.

### Go back to the factory firmware

Write the factory file `DSO-TC3_V0.3.s19` in the same way. The image does not change the bootloader, and it does not
touch the calibration sector.

## What was checked

On a computer only:

- The extension, compiled for Windows with a model of the factory firmware, answered the driver of the viewer.
- It answered `adhocscope` too, through a relay that opened the session for it.

Never on a real instrument: that the image starts, writing it and going back, every voltage, speed and time base, the
keys and the screen notice, the generator, and the direction of the trigger level.

## Licenses and credits

| Part | License |
|:--|:--|
| Extension in `firmware/`, based on [dso-tc3-custom](https://github.com/edupsousa/dso-tc3-custom) | GPL-3.0, see `firmware/LICENSE` |
| Font of the notice on the screen | DejaVu license |
| Generated code and the AdHoc runtime library | their own license, in the files beside the generated code |

See also [the licenses of the whole repository](../README.md#licenses). FNIRSI is the name of the maker. This project has
no link to the maker.
