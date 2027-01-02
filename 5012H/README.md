# FNIRSI 5012H

[AdHocScope](../README.md) · [What you get](#what-you-get) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

The FNIRSI 5012H is a yellow pocket oscilloscope with one channel. With this firmware your computer drives it: the
viewer shows the signal and keeps all 131,072 samples of a capture, and your own programs can drive the scope too. The
price is high: you have to solder a new microcontroller into it. The maker's page of the instrument is
[fnirsi.com/products/5012h](https://www.fnirsi.com/products/5012h).

<p align="center"><img src="docs/device.svg" alt="A drawing of the FNIRSI 5012H" width="260"></p>

> [!WARNING]
> **This firmware needs a new microcontroller, and it has never run on a real instrument.**
> The factory microcontroller is locked. You must remove it and solder a new one. Read
> [Build and install](#build-and-install) before you decide. We checked everything here
> [on a computer only](#what-was-checked).

> [!IMPORTANT]
> **What is the same for all instruments is in the [main README](../README.md):** [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [the access for an AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).

## Contents

- [What you get](#what-you-get)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [Build and install](#build-and-install)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What you get

The firmware starts from [open-5012h](https://github.com/ataradov/open-5012h), an open firmware for the instrument that
has no link to a computer. This project adds the link and what comes with it:

- **The instrument on your computer.** Every setting from the page and from your programs; what you change with the keys
  shows on the page.
- **The whole capture memory.** 131,072 samples go to the computer. The tool takes a record of up to 8.6 s without gaps.
- **A logic line.** The input against a threshold, as a second line of the picture.
- **No blind time on slow time bases.** The input is recorded without stops, and a fresh record is cut from it every
  50 ms.
- **The calibration of your instrument can be read** out as a report.

**What you give up:** the factory firmware stays only in the old chip. This firmware has no generator and no multimeter,
and the keys SAVE, MENU, AUTO, 50% and F1 do nothing.

### What the chip does

The GD32F407 is an ordinary microcontroller. These are the tasks that the firmware gives it.

- **125 million samples in a second without the processor.** The ADC has a parallel output of 8 bits for each of its two
  converters. A timer clocks them, and DMA copies the port into RAM. While a capture runs, the processor does nothing for
  each sample.
- **Two converters on one input.** At the fastest time bases the two converters sample the same input, half a period
  apart. Each DMA transfer then takes 16 bits, which are two samples.
- **131,072 samples in the RAM of the chip.** The capture uses all 128 KB of main RAM. The state of the firmware lives in
  a second RAM of 64 KB.
- **A ring on slow time bases.** From 10 ms per division the ADC writes a ring of 65,536 samples without stops. Every
  50 ms the firmware cuts a record of 32,768 samples from it. The record has the same duration and is 4 times coarser.
  Single mode always takes the whole memory.
- **The samples leave the RAM without a copy.** A pack of up to 4,096 bytes points into the capture memory. While it
  sends those bytes the instrument does not record, except on slow time bases, where the ring runs on. Each frame reports
  this blind time.
- **A logic line in 8 times fewer bytes.** The firmware packs the line into bits before it sends them.

## Connect

After you [solder the two wires](#build-and-install), the instrument is a USB serial port.

- **USB cable and the page.** [The viewer](../README.md#connect-an-instrument) opens the port from the browser.
- **The gateway** on the computer with the cable: `adhocscope gw device=COM5`, with the port of your instrument.

A session starts when a program opens the port (DTR rises): the instrument drops what it still held for the former one
and sends the id byte 50 ms later, once. The stream is plain, packs back to back, no framing. The first input that the
firmware cannot read ends the session: it says nothing more until the port is opened again.

None of this was tried on a real instrument.

## Inside and specifications

<p align="center">
<img src="docs/h5012-inside.svg" alt="The input goes through its input stage to two converters, and a timer and DMA of the new microcontroller copy the samples into its RAM, from where they leave over USB." width="830">
</p>

| What | Value |
|:--|:--|
| Microcontroller | GigaDevice GD32F407VET6, Cortex-M4 with FPU, overclocked to 250 MHz |
| Memory of the chip | 512 KB flash, 192 KB RAM |
| ADC | 8 bit, two converters, compatible with the AD9288 |
| Analog channels | 1 |
| Logic analyzer channels | 1: the same input, compared with a threshold. There are no digital inputs. |
| Sample rate | up to 125 MS/s |
| Analog bandwidth | not measured with this firmware, see below |
| Capture memory | 131,072 samples |
| Time base | 50 ns to 500 ms per division, 22 steps |
| Vertical scale | 50 mV to 10 V per division, 8 steps. With a ×10 probe 500 mV to 100 V. The 50 mV step uses the input range of 100 mV and shows it twice as large. |
| Input | DC or AC coupling |
| Trigger | Auto, Normal or Single. Rising edge, falling edge or both. |
| Generator, multimeter | none |
| Connection | USB serial port (CDC, full speed), after you solder two wires |
| Screen | 2.4 inch, 320 × 240 |

The sample rates, the memory, the scales and the trigger follow from the firmware code. The chips on the board come from
[the hardware notes of the base project](https://github.com/ataradov/open-5012h/blob/master/doc/Hardware.md). We did not
measure any of these values on a real instrument.

**Bandwidth.** The maker states 100 MHz for the instrument with its factory firmware. We did not check this figure. This
firmware takes 125 million samples in a second. A signal above 62.5 MHz therefore shows up as a false, lower frequency.
For a useful picture of the shape you want about 10 samples in each period. That means signals up to about 12 MHz.

**Input voltage.** We did not check the limits of the input. Obey the manual of your instrument and of your probe.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Sample rate at each time base</b> (click to open)</summary>

A whole capture holds 131,072 samples. A slower time base spreads them over a longer time.

| Time base per division | Time between samples | Samples in a second | Length of a capture |
|:--|:--|:--|:--|
| 50 ns to 50 µs | 8 ns | 125 M | 1 ms |
| 100 µs | 16 ns | 62.5 M | 2.1 ms |
| 200 µs | 32 ns | 31.25 M | 4.2 ms |
| 500 µs | 64 ns | 15.6 M | 8.4 ms |
| 1 ms | 128 ns | 7.81 M | 16.8 ms |
| 2 ms | 256 ns | 3.9 M | 33.6 ms |
| 5 ms | 512 ns | 1.95 M | 67 ms |
| 10 ms | 1 µs | 977 k | 134 ms |
| 20 ms | 2 µs | 488 k | 268 ms |
| 50 ms | 8.2 µs | 122 k | 1.1 s |
| 100 ms | 16.4 µs | 61 k | 2.1 s |
| 200 ms | 32.8 µs | 30.5 k | 4.3 s |
| 500 ms | 65.5 µs | 15.3 k | 8.6 s |

From 10 ms per division, Auto and Normal modes use shorter records, see [What the chip does](#what-the-chip-does).

</details>

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>What the firmware takes of the chip</b> (click to open)</summary>

| What | Value |
|:--|:--|
| Flash, base firmware without a computer link | 39.6 KB of 512 KB |
| Flash, this firmware with USB, AdHoc and all features | 74,852 bytes of 512 KB |
| Second RAM, this firmware | 50,048 bytes of 64 KB ( 4 KB of them the heap, 1.5 KB of it used ) |
| Memory allocations for each pack | 0 |
| A file with the whole capture memory | 131,452 bytes for 131,072 samples |

The sizes of this firmware come from the ARM build with GCC 16.2, the size of the base firmware from GCC 15.2.1. The
heap and the file size come from the session compiled for a computer ( 32-bit, as the chip ). The speed of the USB link
is not known, because no real instrument has run this code.

</details>

## Functions on this instrument

- One input, `ch1`; the logic line `d0` is that input through a threshold. So it cannot do what needs two signals.
- No stream: no stream view, no **Compare with a reference** and no **Catch words** in the viewer. The tool takes one
  record without gaps from the memory, up to 8.6 s at the lowest rate, and reads the memory of a stopped instrument.
- No generator, so no frequency response. No multimeter, and no firmware update from the page.

## Controls on this instrument

The controls that every instrument has are in [Controls and gestures](../README.md#controls-and-gestures). Here is what
is particular to the 5012H.

### In the viewer

| Control | On the 5012H |
| --- | --- |
| Channels | `CH1`, and the line `D0`, called "Logic": the input through a threshold. |
| V/div | 50 mV to 10 V in 8 steps, times the probe (x1 or x10). |
| Coupling | DC, AC. |
| Vertical position | Up to 4 divisions from the centre. |
| Threshold | A knob that appears when `D0` is on. It is Auto until you turn it. |
| time/div | 50 ns to 500 ms. |
| View | Y-T and XY. With one input, XY draws the signal against itself a quarter of a period later. |
| Trigger | AUTO, NORM, SINGLE. Rising, Falling, Either. The level stays within 4 divisions of the screen centre. With `D0` as the source, the level is its threshold. |
| Not here | Generator, frequency response, meter, counter, trigger types, Force, delay field, Acquisition keys, roll view, stream recording, firmware update, mask test. |

The System card has these:

| Item | What happens |
| --- | --- |
| "Reset settings" (in "Instrument") | Hold it. The default settings come back. The calibration stays. |
| "Brightness", "Measurements" (in "Instrument settings") | The backlight, and the measurement line on the screen of the instrument. |
| "Diagnostics report" | The calibration values of the instrument. It only reads. |
| Information line | Firmware version, battery voltage, "charging", and "Calibration mode" when the instrument is in it. |

In a program of your own: the pack `ResetSettings` also puts back the calibration of the author of the base firmware.
The viewer and the tool write yours back after it.

### The page and the instrument

- The instrument has keys of its own, so on connecting the page takes what it is set to and writes nothing by itself. If
  your saved settings differ, it [asks](../README.md#your-settings-when-you-connect).
- While the page is connected, the screen of the instrument is dark and says "REMOTE CONTROL". The first key press only
  brings the screen back and changes nothing. After that the keys work as usual, and the page follows them: V/div,
  positions, coupling, time/div, trigger, run and stop, brightness, measurements.
- STOP in the page lets the capture that is running finish. A wait for a trigger that may never come stops at once.

### Keys on the instrument

The names are the ones of the firmware. "Shift" is the 1X/10X key, held down. A key that you hold repeats.

| Key | Alone | With Shift |
| --- | --- | --- |
| STOP | Run or stop. | |
| UP, DOWN | Move the trace by one pixel. | UP: more volts per division. DOWN: fewer. |
| UP and DOWN together | Vertical position to zero. | |
| LEFT, RIGHT | Move the trigger point by one pixel. | LEFT: faster time/div. RIGHT: slower. |
| LEFT and RIGHT together | Horizontal position to zero. | |
| TRIG | Auto, Normal, Single in turn, and starts a capture. | |
| EDGE | Rise, Fall, Both in turn. | |
| Trigger up, trigger down | Trigger level by one pixel. | Lower or raise the limit of the sample rate (by half or double). |
| AC/DC | Coupling. | |
| MODE | Measurement line on or off. | |
| F2 | Stops the firmware, for the programmer. Switch the instrument off and on. | |
| SAVE, MENU, AUTO, 50%, F1 | Do nothing in this firmware. | |

At switch-on: Shift with SAVE resets the settings **and the calibration** to the values of the author of the base
firmware. Shift with MODE starts the calibration mode. There, trigger up and down change a value, with Shift they choose
the value (Z zero, D delta, S scale, O offset), and TRIG and EDGE are off.

## Build and install

<p align="center">
<img src="docs/h5012-install.svg" alt="Three steps: change the microcontroller, build the firmware, write it with an SWD programmer. Only the old chip holds the factory firmware." width="830">
</p>

> [!WARNING]
> - **Check your board first.** This firmware is for the board with **one** mechanical relay. The older board has four.
> - **The factory firmware cannot be copied.** The chip is locked. Keep the old chip: it holds the only copy.
> - **Soldering a chip with 100 pins can destroy the instrument.** Do it only if you have done such work before.
> - **The USB cable joins the probe ground to your computer.** A ground clip on a wrong point can damage the
>   circuit, the instrument and the computer.
> - **Never connect the input to mains voltage.**
> - **This firmware has never run on a real instrument.** The USB driver is new, and nobody has seen it run.
> - The USB identifiers `1209:0001` are for tests only. Do not give other people a firmware file with them.

> [!IMPORTANT]
> **First, take the files of the original project.** This folder keeps only our files and the files that we changed.
> Run `setup.cmd` (Windows) or `sh setup.sh` (Linux, macOS) here once. It downloads
> [ataradov/open-5012h](https://github.com/ataradov/open-5012h/tree/bade3db049be36d5c4568b38cb71bbb4a99541f1) and adds
> the rest. [What we changed](base/CHANGES.md).

### 1. Change the microcontroller

1. Remove the factory chip and solder a new GD32F407VET6 in its place.
2. Solder a wire from the D+ pin of the USB connector to PA12. The D+ pin is on the trace to SWCLK.
3. Solder a wire from the D− pin of the USB connector to PA11. The D− pin is on the trace to SWDIO.

<p align="center">
<img src="docs/h5012-wires.svg" alt="The D+ pin of the USB socket already goes to SWCLK and gets a new wire to PA12; the D minus pin already goes to SWDIO and gets a new wire to PA11." width="830">
</p>

The firmware releases the programming pins while USB runs.

### 2. Build the firmware

The firmware needs `make`, ARM GCC and the generated code of the protocol: run `AdHocAgent AdHocScope.cs` in
`../common/protocol` ( the host `DSO5012H` ).

```powershell
make -C firmware/make GCC_BIN=/path/to/arm-none-eabi/bin/ BUILD=build
```

The firmware is `firmware/make/build/open-5012h-adhoc.bin`, and a `.hex` file is beside it.

### 3. Write the firmware into the chip

You need an SWD programmer. The data pins of the USB connector are the programming pins: D− is SWDIO, and D+ is SWCLK.
So you make a short adapter from a USB plug to your programmer.

1. Hold the F2 button and switch the instrument on. The screen stays dark. This is normal.
2. Give your programmer a 3.3 V reference. The instrument does not supply one on the connector.
3. Write the file to the start of the flash, address `0x08000000`.

The base project names [edbg](https://github.com/ataradov/edbg) and OpenOCD for this step.
[Its programming notes](https://github.com/ataradov/open-5012h/blob/master/doc/Programming.md) show the adapter.

You can always come back to programming: hold F2 when you switch on. A press of F2 during operation also stops the
firmware and frees the pins. Switch the instrument off and on to use it again.

**Calibration.** A new chip starts with the calibration values of the author of the base firmware. They do not fit
another instrument: set yours in the calibration mode ([Keys on the instrument](#keys-on-the-instrument)).

### Go back to the factory firmware

There is no firmware file to restore. Only the old chip holds the factory firmware. We have not tried to solder it back.

## What was checked

**On a computer only:**

- the firmware builds;
- its session ( `remote.c` with the generated code and the heap, compiled for the computer, with a model of the
  instrument in place of the capture hardware ) starts, answers and ends as described under [Connect](#connect);
- the drivers of the tool and of the web page were tried against it over a loopback connection only while the stream
  still carried frames.

**On a real instrument: nothing.** The firmware has never run on one, and the driver of the tool was never tried against
one.

## Licenses and credits

| Part | License |
|:--|:--|
| Firmware, based on [open-5012h](https://github.com/ataradov/open-5012h) by Alex Taradov | BSD-3-Clause, in the file headers |
| Headers in `firmware/include` | Apache 2.0 |
| Generated code and the AdHoc runtime library | their own license, in the files beside the generated code |

See also [the licenses of the whole repository](../README.md#licenses). FNIRSI is the name of the maker. This project has
no link to the maker.
