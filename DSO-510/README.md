# FNIRSI DSO-510

[AdHocScope](../README.md) · [What changed](#what-changed-from-the-factory-firmware) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

The DSO-510 is an oscilloscope with a signal generator that fits in one hand. It has one input, a 320×240 screen and a
USB port. With this firmware the cable is a link to your computer in both directions: the signal is on the big screen,
the instrument obeys the page and your programs, a stream of samples runs without gaps, and a saved capture is data
that you can measure again.

<p align="center">
<img src="docs/device.svg" alt="The FNIRSI DSO-510" width="220">
</p>

The picture is a drawing ([picture credits](../docs/PHOTOS.md)). The instrument itself is on the
[maker's page](https://www.fnirsi.com/products/dso-510).

![The viewer shows a sine wave of 1 kHz with two pairs of cursors, the channel controls and the measurements.](docs/screenshots/main.png)

> [!IMPORTANT]
> **This firmware runs on a real unit**, see [What was checked](#what-was-checked). Before you install it, read
> [how to keep a way back](#install-the-firmware).
>
> What is the same for all instruments is in the [main README](../README.md): [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [the access for an AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).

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

<p align="center">
<img src="docs/dso510-before-after.svg" alt="With the factory firmware the computer sees a drive with saved pictures and waveform files. With this firmware the cable carries live captures, a stream, every setting and new firmware both ways." width="830">
</p>

| What | Factory firmware | This firmware |
|:--|:--|:--|
| What the computer sees | a USB drive | a serial port that carries everything, and the drive when you ask for it |
| Settings and keys from the computer | none | all of them |
| Live captures and a stream on the computer | none | captures of 4,800 samples, a stream of up to 500 kS/s |
| A saved capture | a picture of the screen, or 301 pairs of lowest and highest value | the raw codes of 4,800 samples with the sample rate and the scale |
| The drive on the computer | there whenever the cable is in | only after **USB drive** is switched on in the menu; off again after power-on |
| A newer firmware | the update mode | the update mode, or from the page over the USB link |

The factory column comes from the [notes of the base project](https://github.com/jRossel0310/FNIRSIDSO510-Firmware/blob/7fccb303e37f990ffef4888f9dc6dbfa55d68431/NOTES.md) on the factory firmware that its
author studied. We did not measure the factory firmware.

**What stays:** the oscilloscope and the generator work by themselves, with the measurements on the screen. The
bootloader of the maker, its update mode and the factory calibration are not touched.

**What you give up:** the menus are in English only; the factory firmware also has German, Spanish and Portuguese. This
firmware saves no pictures of the screen.

### What the chip does

A Cortex-M4 at 240 MHz drives an 8-bit converter, a screen, a generator and a USB port here. We measured these results on
one real instrument.

- **48 million samples each second.** One DMA stream cannot read the port that fast. Four timers start four DMA streams,
  each one converter clock later than the one before, and the four read the same port in turn.
- **More than 8 bits.** On slower time bases the converter runs faster than the picture needs, and the chip averages. On
  the faster ones a filter takes over. With medium smoothing, the noise of a shorted probe drops from about 0.7 converter
  codes to 0.2.
- **A stream without gaps.** At 500 kS/s the instrument sends each sample over USB full speed, at every smoothing level.
  It lost no samples.
- **A fast picture on a slow time base.** At 20 ms per division, one record takes 0.8 s. The firmware draws the newest
  samples every 50 ms, so the page gets 20 frames each second.
- **A trigger on small signals.** A pickup of 2 mV, only 5 converter codes high, is enough for the trigger.
- **Accuracy.** Auto-zero leaves at most 0.2 codes of offset on each range. After the gain calibration against a
  multimeter, a DC voltage agrees with the meter. We checked this up to 3 V.
- **Scope and generator together.** The generator gives all nine waveforms while the scope captures. From the generator
  to the input, the response stays between +0.2 and −0.1 dB from 20 Hz to 50 kHz.
- **All effort for your computer.** While a program takes data, the screen says `REMOTE CONTROL` and the chip draws
  nothing more.

## Connect

- **USB cable and the page.** The instrument is a USB serial port. [The viewer](../README.md#connect-an-instrument)
  opens it from the browser; this way was not tried on the real unit.
- **The gateway** on the computer with the cable: `adhocscope gw device=COM7`, with the port of your instrument.
- **One client at a time** talks to the instrument; the cable wins over the network.

A session starts when a program opens the port (DTR rises): the instrument sends the id byte of its link 50 ms later,
once. The stream is plain, packs back to back, no framing. Input that the firmware cannot read ends the session: close
the port and open it again. The same holds after a suspend of the computer.

**Ethernet, not tried.** The firmware can drive a W5500 network module that you solder on the SPI lines. It then takes
an address by DHCP and serves the page from the file `DSO510.WEB` of its drive, on port 8510, encrypted with Noise, for
up to 4 paired computers. The network needs the chip set up for 224 KB of RAM. No program in this repository pairs a
computer with it or writes that page yet, and none of this was tried on hardware.

## Inside and specifications

<p align="center">
<img src="docs/dso510-inside.svg" alt="CH1 goes through its input stage to an 8-bit converter and to the microcontroller, which drives the generator, the screen, the flash, USB and an optional network module." width="830">
</p>

| | |
|:--|:--|
| Microcontroller | Artery AT32F403A, Cortex-M4 at 240 MHz |
| RAM | 96 KB. The chip can give 224 KB, and only the network needs that. |
| Flash | 256 KB for the firmware, after the bootloader of the maker. 165 KB are in use. |
| Storage | 8 MB SPI flash. 5 MB of it are the USB drive of the instrument. |
| Converter | External 8-bit ADC (3PEAK 3PA1030) |
| Analog channels | 1 (BNC) |
| Logic analyzer channels | 1: the same input, divided into two levels by a threshold |
| Sample rate of a capture | Up to 48 MS/s |
| Continuous stream | 1 kS/s to 500 kS/s, without gaps |
| Analog bandwidth | 10 MHz (the maker states this) |
| Resolution | 8 bits. With smoothing, steps of 1/16 of a converter code. |
| Record length | 4,800 samples (four screens) |
| Time base | 50 ns to 50 ms per division, 19 steps |
| Vertical scale | 10 mV to 10 V per division with a ×1 probe, 10 steps. The ×10 setting multiplies it. |
| Input voltage | ±40 V with a ×1 probe, ±400 V with a ×10 probe (the maker states this) |
| Coupling | DC and AC |
| Trigger | Auto, Normal, Single. Rising or falling edge. |
| Measurements | 12: frequency, period, both duty cycles, both pulse widths, max, min, peak to peak, amplitude, RMS, average |
| Generator | 1 Hz to 50 kHz, 0.1 to 3.0 Vpp, 9 waveforms and your own |
| Multimeter, component tester | None |
| Connection | USB. Ethernet with a W5500 module that you solder (not tried on hardware). |
| Screen and battery | 2.8 inch 320×240, 1000 mAh (the maker states this) |

The sample rate follows the time base:

| Time per division | Sample rate | How the chip reads the converter |
|:--|:--|:--|
| 50 ns to 2 µs | 48 MS/s | Four DMA streams in turn |
| 5 µs | 24 MS/s | Two DMA streams in turn |
| 10 µs | 12 MS/s | One DMA stream |
| 20 µs to 50 ms | 6 MS/s down to 2.4 kS/s | One DMA stream, 120 samples per division |

**Where the numbers come from.** The bandwidth, the input voltage, the screen and the battery come from the maker. We did
not measure them. The other limits follow from the code. Measured results are in
[What the chip does](#what-the-chip-does).

**About the bandwidth.** The input circuit of the board sets it, and the firmware cannot raise it. At 48 MS/s, a 10 MHz
signal gets about five samples in each period. The generator of the instrument stops at 50 kHz, so we could not check
the input up to 10 MHz.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Where the flash and the RAM go</b> (click to open)</summary>

These sizes come from the map file of a build with `arm-none-eabi-gcc` 16.2.

| Part | Flash |
|:--|--:|
| Application, drivers and screen | 81.6 KB |
| Protocol code from the description | 26.5 KB |
| AdHoc runtime library | 25.1 KB |
| Encryption for the network (Monocypher) | 22.7 KB |
| FAT file system | 6.8 KB |
| Compiler helpers and alignment | 1.9 KB |
| **Total** | **165 KB of 256 KB** |

The static data takes 82 KB of the 96 KB of RAM. A heap of 12 KB, which holds the protocol connection, is part of that.

</details>

## Functions on this instrument

- One input, `ch1`; the logic line `d0` is that input through a threshold (`logic=on`). So it cannot do what needs two
  signals.
- The stream is 1 kS/s to 500 kS/s. The generator stops at 50 kHz, and so does the frequency sweep of the tool, which
  gives the amplitude without the phase.
- No multimeter.
- The instrument also measures by itself, on its own screen.

## Controls on this instrument

The knobs, gestures, keys and cards that every instrument shares are in
[Controls and gestures](../README.md#controls-and-gestures). Here is only what is particular to the DSO-510.

### The cards of the page

| Card | What you find |
|:--|:--|
| Vertical | `CH1` and the logic line `D0 · Logic` with a **Threshold** knob. 10 mV to 10 V per division with a ×1 probe (10 steps), ×1 or ×10, DC or AC. The position goes 4 divisions up or down. **Smoothing** sets the smoothing of the instrument itself. |
| Horizontal | 50 ns to 50 ms per division (19 steps). There are no acquisition keys. |
| Trigger | Source `CH1` or `D0`; edge only, rising or falling; **AUTO**, **NORM**, **SINGLE**. There is no **Force** key. |
| Generator | Sine, square, triangle, sawtooth, DC, half wave, full wave, exponential rise and fall, **Draw one period**. 1 Hz to 50 kHz, AMPL 0.1 to 3.0 Vpp, MID 0 to 3.0 V, both in 0.1 V steps. For DC only MID is there: it is the level. DUTY is for the square. |

The **ROLL** view streams at 1, 2, 5, 10, 20, 50, 100, 200 or 500 kS/s. The **Run** key of the instrument ends the
stream. While it runs, the instrument refuses auto set, zero calibration and saving a capture.

### Instrument cards (System)

| Card | What you find |
|:--|:--|
| Instrument keys | **Power**, **Run**, **Up**, **Down**, **Mode**, **Auto**, **Wheel +**, **Wheel ●**, **Wheel −**. Keeping **Power**, **Run**, **Mode** or **Auto** down gives their long press; **Up**, **Down**, **Wheel +** and **Wheel −** repeat while kept down, as on the instrument; **Wheel ●** kept down is pressed once. **Auto** here is the instrument's own; the **AUTO** key of the page is the page's. |
| Files on the instrument | The captures on its drive ( `CAP0001.ADH` ...): download, delete (hold). **Save to the instrument**: **Capture**. |
| Instrument | **Zero calibration** (hold; short the probe to its ground clip first), **Save settings**, **Reset settings** (hold), **Beep**, **Power off** (hold). |
| Instrument settings | **Brightness**, **Auto power off** (Never, 5, 10, 30 min), **Screen view** (Trace, Spectrum), **Reading 1** to **3** (the measurements on its screen). |
| Firmware | Choose `APP_DSO-510_*.bin`, then hold **Update the instrument…**. |

### The page and the instrument

- The instrument has keys of its own, so on connecting the page takes what it is set to and writes nothing by itself. If
  your saved settings differ, it [asks](../README.md#your-settings-when-you-connect).
- What you change with the keys shows on the page (time and vertical settings, trigger, smoothing, **Inputs**,
  run / stop, generator, brightness and the other instrument settings).

### The keys of the instrument

| Key | Short press | Held for 0.7 s |
|:--|:--|:--|
| **Mode** | Changes what the wheel and Up / Down turn: time and volts → trigger position and offset → trigger position and level → generator frequency and amplitude | Opens or closes the settings menu |
| **Wheel** left / right | Time per division, trigger position or generator frequency, by the mode | |
| **Up** / **Down** | Volts per division (Up is more sensitive), offset, trigger level or generator amplitude (level for DC) | They repeat |
| **Wheel** press | In generator mode: fine frequency steps | |
| **Run** | Run / stop | Saves the capture to the drive |
| **Auto** | Auto set | Zero calibration (short the probe first) |
| **Power** | | Switches off |

- **Settings menu**: Up / Down choose a row, the wheel changes it, **Mode** or a wheel press closes. Rows: Coupling,
  Probe, Trigger, Edge, Generator, Meas 1 to 3, Auto off, Smoothing, View, Inputs (CH1, CH1+Logic, Logic), USB drive.
- **Generator page** (the Generator row): Up / Down choose Output, Waveform, Frequency, Amplitude, Offset or Duty, the
  wheel changes it, a wheel press on Frequency switches fine steps, **Mode** closes.
- **While a program takes data** the screen says **REMOTE CONTROL**, **Press any button to show the screen**, at half
  light, and the menu closes. The first press only brings the screen back, even a held **Power**. Keys pressed from
  the page do not wake it.
- **Settings are kept** when you switch off with the Power key, or when a program asks for it (**Save settings**).

## Build and install

<p align="center">
<img src="docs/dso510-install.svg" alt="Four steps: switch off, hold the wheel and press Power, connect the cable, copy the firmware file to the drive. Later versions go over the USB link from the page." width="830">
</p>

> [!IMPORTANT]
> **First, take the files of the original project.** This folder keeps only our files and the files that we changed.
> Run `setup.cmd` (Windows) or `sh setup.sh` (Linux, macOS) here once. It downloads
> [jRossel0310/FNIRSIDSO510-Firmware](https://github.com/jRossel0310/FNIRSIDSO510-Firmware/tree/7fccb303e37f990ffef4888f9dc6dbfa55d68431) and adds the rest.
> [What we changed](base/CHANGES.md).

### Build

The firmware needs `arm-none-eabi-gcc` and `make`, and the code generated from the description: run
`AdHocAgent AdHocScope.cs` in [common/protocol](../common/protocol/README.md) once.

```sh
make -C firmware/fw                      # firmware/fw/build/APP_DSO-510_app.bin
```

### Install the firmware

> [!WARNING]
> **Keep a way back.** Write down the factory version of your instrument before you install. The maker may not offer that
> version for download. In December 2026 the newest one on the site was 2.0.5, and our instrument came with 2.2.1.
>
> **Mind the ground.** The ground clip of the probe is connected to the ground of the USB cable. Never connect it to a
> point that is at another potential, and never measure mains voltage.

1. Switch the instrument off.
2. Press the wheel down and hold it, then press **Power**.
3. Connect the cable. A drive with the name `DSO-510` appears.
4. Copy `APP_DSO-510_app.bin` to this drive. The maker says to hold **Power** until the copy ends; on our unit, which
   came with factory firmware 2.2.1, the drive stays without that.

The instrument writes the file and starts the new firmware. On Linux, `firmware/tools/flash.sh <file>` waits for the
drive and copies the file.

The bootloader of the maker stays untouched. If a firmware does not start, go into the update mode and copy another file.

**Later versions** go over the USB link, without a key of the instrument:
[from the page](../README.md#update-the-firmware-from-the-page), choose the file `APP_DSO-510_*.bin`. The instrument
checks its CRC-32, installs it and starts it. The link takes a file of up to 192 KB. If the power fails while it
installs, use the update mode.

### Go back to the factory firmware

Download the firmware from the website of FNIRSI and install it in the same update mode. This firmware never writes the
factory calibration or the system files of the maker.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Windows messages, early units and calibration</b> (click to open)</summary>

**"There's a problem with this drive".** Windows can offer to scan and fix the `DSO-510` drive. You can close the message.
The drive opens and the files are fine. We did not try the repair, so copy your captures first if you run it.

**Units that came with firmware 1.0.0** may keep their factory calibration in another format. Then the instrument shows
"No factory cal" and a red `!`, and the trace can sit off zero. The calibration is not erased. Run auto-zero once: short
the probe tip to its ground clip and hold **Auto**.

**Gain calibration.** Each instrument differs a little. To correct yours, measure a DC voltage with a multimeter. Build the
firmware with your two factors, where 65536 means 1:

```sh
make -C firmware/fw UNITCAL="-DCAL_INPUT_GAIN_Q16=64251 -DCAL_GEN_GAIN_Q16=66873"
```

These are made-up example factors. They fit an input that reads 1.02 times the true voltage, and a generator that gives
0.98 times the set one. Each factor is 65536 divided by that ratio. A build without `UNITCAL` uses no correction.

</details>

## What was checked

On one real instrument, which left the factory with firmware 2.2.1:

- the firmware goes in through the update mode and runs;
- over USB through the gateway: settings read and changed, measurements, the factory calibration read, captures saved
  on the drive and deleted;
- the stream at 500 kS/s without a lost sample, at every smoothing level;
- all nine waveforms of the generator (1 kHz, 2 Vpp, into its own input);
- a newer firmware over the USB link, from the tool and from the page, with the settings kept;
- the numbers under [What the chip does](#what-the-chip-does).

Most of these numbers were found in December 2026 with the protocol that the instrument had before. With the protocol of
this repository, the files on the drive, the settings and firmware updates were checked again on the unit, and on
2 January 2027 it took the present stream without framing.

**Not tried on hardware:**

- the network module, the page served by the instrument and sending that page to it;
- the serial port opened by the browser itself (the page was used through the gateway);
- the keys of the case, one by one;
- the logic line `D0` and the **Inputs** menu on a real signal;
- going back to the factory firmware: we have no record of it;
- macOS.

**Known limits:**

- In about 1 of 100 captures at 48 MS/s, one of the four streams reads 20 ns late.
- At 24 and 48 MS/s, a filter removes a spike of one sample. It also removes a real pulse of 20 ns.
- We did not compare the 5 V and 10 V ranges with a multimeter.

## Licenses and credits

The firmware is based on [FNIRSIDSO510-Firmware](https://github.com/jRossel0310/FNIRSIDSO510-Firmware) by Jacob Rossel,
under the [MIT license](firmware/LICENSE). The protocol is new.
[firmware/README.md](firmware/README.md) and [firmware/NOTES.md](https://github.com/jRossel0310/FNIRSIDSO510-Firmware/blob/7fccb303e37f990ffef4888f9dc6dbfa55d68431/NOTES.md) tell about the hardware.

| Part | License |
|:--|:--|
| FatFs, by ChaN | Its own permissive license |
| [adhoc-crypto](https://github.com/AdHoc-Protocol/adhoc-crypto) with Monocypher | Apache 2.0 and `NOTICE` |
| The 8×8 font | Permissive notice in its file |
| [AdHoc-uPlot](https://github.com/AdHoc-Protocol/AdHoc-uPlot) (a fork of [uPlot](https://github.com/leeoniya/uPlot)), [rough.js](https://github.com/rough-stuff/rough) | MIT |
| Handwritten fonts of the hints | SIL OFL, and Apache 2.0 for Coming Soon |
| AdHoc runtime library in the generated folders | Its own license (PolyForm Shield), next to the code |

This project is not connected with FNIRSI. The name belongs to its owner.
