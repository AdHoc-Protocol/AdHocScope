# ZOYI ZT703S and ZT706S

[AdHocScope](../README.md) · [What changed](#what-changed-from-the-factory-firmware) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

The ZT703S is a two-channel oscilloscope, a multimeter and a signal generator in one hand-held case. This folder gives it
[OpenOSC](https://github.com/bve/OpenOSC), an open firmware, with the AdHoc protocol added: you open
[the viewer](../README.md#the-viewer), and the small screen of the instrument grows to the size of your monitor. The
scope, the meter and the generator all have their controls on that page. The ZT706S is the same instrument with another
generator, and the same sources build it.

<p align="center">
<a href="https://zotektools.com/?lm1%2F37.html="><img src="docs/device.svg" alt="The ZOYI ZT703S" width="300"></a><br>
<sub><a href="https://zotektools.com/?lm1%2F37.html=">The ZT703S at its maker</a>. The picture is a drawing, see
<a href="../docs/PHOTOS.md">picture credits</a>.</sub>
</p>

> [!WARNING]
> Treat this firmware as untested. Nobody ran it on a real instrument yet. A virtual instrument and tests on a computer
> are all the checks it has.

> [!IMPORTANT]
> **What is the same for all instruments is in the [main README](../README.md):** [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the ZT703S.

## Contents

- [What changed from the factory firmware](#what-changed-from-the-factory-firmware)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [Build and install](#build-and-install)
- [What is cut from OpenOSC](#what-is-cut-from-openosc)
- [Take a newer OpenOSC](#take-a-newer-openosc)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What changed from the factory firmware

ZOYI's firmware is replaced by OpenOSC 0.24.8 with AdHoc in place of OpenOSC's own protocol. The boot code and the
calibration of your unit stay as they are, and you can go back to the factory firmware.

<p align="center">
<img src="docs/zt703s-changes.svg" alt="The boot code and calibration stay. ZOYI's firmware is replaced by OpenOSC 0.24.8 with AdHoc, installed through the OpenOSC Recovery; it talks to the computer over USB, or over Wi-Fi with an added module." width="830">
</p>

| | Factory firmware | This firmware |
|:--|:--|:--|
| Boot code and calibration | the factory's | the same, not written |
| The computer | no AdHoc | the viewer, the tool and an AI, over USB or over a Wi-Fi module you add |
| Processor clock of the STM32H7B0 | 200 or 280 MHz | 200, 250 or 280 MHz, or 360 MHz overclocked, on trial |
| Both converters on CH1 of the ZT703S | never | your choice, off by default |
| Way back | | copy the factory file: the factory bootloader installs it |

**On the instrument** you get what OpenOSC does, as its own documents describe it; this project did not check it:

- Records up to 512K points, [math](https://github.com/bve/OpenOSC/blob/4b2ed0dc99e9daad8b848224c95fdb1194321a85/docs/SCOPE_MATH.md) on the signals, phosphor, FFT and waterfall views, a
  Bode sweep, and current clamps read in amperes.
- Protocol decoders on the screen: UART, CAN FD, I²C, I3C, SMBus, SWD, cJTAG and [MIDI](https://github.com/bve/OpenOSC/blob/4b2ed0dc99e9daad8b848224c95fdb1194321a85/docs/DECODER_MIDI.md).
- A multimeter that also measures temperature, charge and 4–20 mA loops, checks parts against limits and records
  readings.
- A generator with your own sample table, which can copy a signal from the scope.
- [Plugins](https://github.com/bve/OpenOSC/blob/4b2ed0dc99e9daad8b848224c95fdb1194321a85/docs/PLUGINS.md).

The [OpenOSC project](https://github.com/bve/OpenOSC) has screenshots and a user guide.

## Connect

<p align="center">
<img src="docs/zt703s-connect.svg" alt="Three ways: the USB cable from the page in Chrome or Edge, the USB cable through the gateway, and Wi-Fi through the gateway with a module that you solder in. None was tried with a real instrument." width="830">
</p>

No way was tried with a real instrument: the page and the gateway only against the virtual instrument, over TCP, and
Wi-Fi not at all.

- **The viewer over the USB cable,** in Chrome or Edge: choose ZT703S in the instrument list of the page, then press its
  **USB** button. The page asks the instrument for AdHoc by itself.
- **adhocscope** goes through the gateway: `adhocscope gw device=zt703s:COM4`, with the port of your computer. The
  gateway asks for AdHoc by itself.
- **Over Wi-Fi,** with the module: switch **Wi-Fi SCPI** on in the web page of the module, then start
  `adhocscope gw device=zt703s:<address of the module>:5025`. That switch opens the port of the module, which passes
  bytes both ways without reading them. The viewer goes through the gateway. While the USB serial port is open, the
  instrument turns the wireless client away.

The module is an ESP32 board that you solder into the case. Its wiring, firmware and menu are those of OpenOSC: see
[the guide of the module](https://github.com/bve/OpenOSC/blob/4b2ed0dc99e9daad8b848224c95fdb1194321a85/src/esp32/README.md).

If your computer ran OpenOSC before and now shows no serial port for the instrument, remove the device once in the Device
Manager of Windows and plug the cable in again. The list of USB interfaces is shorter than OpenOSC's.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>What goes over the serial port</b> (click to open)</summary>

The instrument waits on its USB serial port for the line `SYSTem:ADHoc` and answers no other line. It answers that one
with `ADHOC 1`, 50 ms later sends the id of its link once, and from there packs go back to back both ways, with no framing
around them. Bytes it cannot read end the session: it sends nothing more until the port is closed and opened again. Its
link in the protocol is `ZT703SLink`; it takes the place of the web page, the SDK and the AI tool of the former protocol.

</details>

## Inside and specifications

A microcontroller alone does the work that many oscilloscopes give to an FPGA.

<p align="center">
<img src="docs/zt703s-inside.svg" alt="Block diagram: two input stages and two converters that the microcontroller reads itself, the generator, the multimeter chip, USB-C and an optional Wi-Fi and BLE module." width="830">
</p>

| | |
|:--|:--|
| Microcontroller | STM32H7B0, Arm Cortex-M7, 280 MHz. OpenOSC also supports, as an experiment, a board where a GD32H737 replaces it. |
| Memory | 1.4 MB of RAM on the STM32H7B0. The firmware takes 1.54 MB of flash. |
| Converters | Two 8-bit ADCs. The microcontroller reads them directly, without an FPGA. |
| Analog channels | 2, BNC |
| Logic channels | Up to 2. Each analog channel can work as a logic line. |
| Bandwidth | 50 MHz |
| Sampling rate | Up to 140 MS/s per channel and 280 MS/s on CH1 alone on the STM32H7B0. See below. |
| Record length | 64K, 128K, 256K or 512K points, shared by the channels that are on |
| Time base | 10 ns to 20 s per division |
| Input ranges | 20 mV to 10 V per division, probes from 1× to 10,000× |
| Input limit | 300 V |
| Trigger | Edge, pulse width, runt, rise or fall time, video (PAL, NTSC). Auto, normal and single. |
| Generator, ZT703S | Sine to 344 kHz (223 kHz at the 200 and 250 MHz clocks), square to 1 MHz, triangle to 100 kHz, your own shape of up to 1,024 points |
| Generator, ZT706S | A separate generator module: sine to 10 MHz, sawtooth to 200 kHz, square and triangle to 2 MHz. The page and the tool set up to 1 MHz. |
| Multimeter | 25,000 counts, True RMS, up to 1000 V DC, 750 V AC and 10 A |
| Frequency counter | On each channel |
| Connection | USB-C. Wi-Fi with an add-on module ( see [Connect](#connect) ). |
| Screen | 3.5 inch IPS, 320 × 240 |
| Power and size | One 18650 cell, charging over USB-C, 177 × 89 × 40 mm, 390 g |

The sampling rate depends on the chip and on the run mode you select on the instrument:

| Channels | STM32H7B0 at 200 MHz | at 250 MHz | at 280 MHz | at 360 MHz, overclocked | Replacement GD32H737 |
|:--|--:|--:|--:|--:|--:|
| Two channels, each | 100 MS/s | 125 MS/s | 140 MS/s | 90 MS/s | up to 150 MS/s |
| CH1 alone, both converters on it ¹ | 200 MS/s | 250 MS/s | 280 MS/s | 180 MS/s | up to 300 MS/s |

¹ On a ZT703S with **Interleave CH1** on. A ZT706S does it by itself at 10 and 25 ns/div at 280 MHz.

The USB link works in every run mode.

**Where the numbers come from.** The maker's page gives the bandwidth, the input limit, the meter, the screen, the cell
and the size. The rates, records, ranges, triggers and generator limits come from the firmware code. Nobody measured them
on a real instrument.

For signals of many megahertz, use a 10× probe. A 1× probe passes only a few megahertz.

### What the small chip does

- **It reads its own converters.** A timer paces the DMA, and the samples go to memory without the processor. On the
  STM32H7B0 this gives 140 MS/s per channel, or 280 MS/s with both converters on CH1.
- **It keeps long records.** Up to 512K points stay in RAM. A client can ask for only a window of them.
- **A logic line costs one bit per sample.** The chip compares each sample with your threshold before it sends it. A logic
  channel takes 8 times less room on the link than an analog one.
- **You tune the threshold on a stopped record.** The instrument sends the same record again with the new threshold.
- **A slow link loses whole captures, never parts.** The instrument sends the newest capture, and each capture has a
  number. A gap in the numbers shows what you missed.
- **The screen rests while you work.** When a client takes data, the screen turns black and shows `REMOTE CONTROL`. The
  chip then draws no signal and computes nothing for the screen. Any key brings the screen back.
- **A crash leaves a report.** After a restart, the instrument sends the cause and the fault addresses to the client. The
  `firmware.map` of your build names the place.

These are the sizes of the builds with ARM GCC 15.2.1:

| Build | Flash, bytes | RAM, bytes |
|:--|--:|--:|
| ZT703S | 1,544,260 | 1,340,616 |
| ZT706S | 1,527,980 | 1,339,060 |
| ZT703S with a replacement GD32H737 | 1,560,808 | 976,284 |

The base OpenOSC 0.24.8 for the ZT703S takes 1,580,180 bytes of flash and 1,338,292 bytes of RAM. With AdHoc added and
SCPI cut out, the firmware takes 36 KB less flash and 2 KB more RAM. The protocol works in a heap of 10 KB.

The settings, the theme and the calibration on the disk of the instrument are AdHoc packs too. Eight sample files of
OpenOSC 0.24.3 took 11,007 bytes as JSON. The same data took 2,597 bytes as packs. The packs for what 0.24.8 added make
the settings file 13 bytes longer and a theme file 9 bytes longer.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Size of each settings file</b> (click to open)</summary>

The samples follow the file format of OpenOSC. They do not come from a real instrument.

| File | JSON, bytes | AdHoc pack with CRC-32, bytes |
|:--|--:|--:|
| settings | 4,509 | 510 |
| theme | 3,862 | 427 |
| PWM calibration | 993 | 317 |
| zero calibration | 831 | 625 |
| gain calibration | 262 | 97 |
| interleave match | 211 | 153 |
| interleave | 181 | 70 |
| quality check | 158 | 398 |

The quality check file grew, because its pack carries each field, and the small JSON file did not.

</details>

## Functions on this instrument

- Two inputs, `ch1` `ch2`; logic lines `d0` `d1` are those inputs through thresholds.
- No stream of samples without gaps: no stream view, no **Compare with a reference** and no **Catch words** in the
  viewer. The recorder of the gateway keeps captures, and the tool reads a part of a long record.
- A multimeter with its statistics, a hardware frequency counter and the generator with a custom waveform.
- No firmware update from the page or the tool.
- Plugins, channel filters, themes, trigger holdoff, current probes, MIDI decoding, the gas-discharge meter faces and the
  RTD sensors work on the instrument itself. The viewer and the tool have no controls for them. They label a channel with
  a current probe in volts.
- The serial port of the instrument answers nothing until it is asked for AdHoc; [Connect](#connect) tells how.

## Controls on this instrument

What every instrument has is in [Controls and gestures](../README.md#controls-and-gestures).

**Inputs and time.** 20 mV to 10 V a division (probe ×1 to ×10000), DC or AC, 10 ns to 20 s a division, a screen of
10 × 8 divisions. The views are Y-T and XY. The battery level is in the top line. The page has no control for **Interleave
CH1** (both converters on CH1): set it on the instrument, under Settings, Device, Performance, or with the tool.

**Trigger card.** Edge, Width, Runt, Transition, Video; rising or falling; **AUTO**, **NORM**, **SINGLE**; **Force**. The
page sets the type, the source, the edge and the level. The widths, conditions, second level and video standard of the
other types are set on the instrument or with the tool.

**Generator** (Tools):

- **WAVE** switches the output. The shapes: sine, square, triangle, half sine, positive sine, sawtooth, custom (**Draw one
  period**).
- The frequency digit by digit, 1 mHz to 1 MHz.
- The amplitude up to 2.54 V and the middle level. Setting either puts the instrument to its custom level. A square wave
  above 100 kHz goes out at the fixed 3.3 V drive.
- **Duty** is there for the square wave only.
- The card shows what the instrument says it has. The module of a ZT706S takes no middle level: its amplitude goes up to
  5 V in steps of 0.1 V, its frequency starts at 1 Hz, and a drawn period goes out in up to 255 points. A ZT703S on a
  GD32H737 plays the 3.3 V square alone, with its frequency and **Duty**.

**Multimeter** (Tools):

- A function key starts the meter, beside the oscilloscope: `V ⎓`, `V ∿`, `Ω`, `•))`, `▷|`, `F`, `A ⎓`, `A ∿`, `mV ⎓`,
  `mV ∿`, `mA ⎓`, `mA ∿`, `°C`, `4–20`. **OFF** stops the readings, and so does closing the card or opening another.
- The card follows a function changed on the instrument, and shows `OL`, `HOLD` and `REL`.
- **Frequency counter** below has a line for each input; that of an input that is off shows `—`.

**System.**

| Where | What |
|:--|:--|
| Instrument settings | **Screen view** (Oscilloscope, Multimeter, Generator), **Brightness**, **Backlight timeout**, **Idle backlight**, **Auto power off**, **Wake on measurement**, **Multimeter hold**, **Multimeter relative**, **Thermocouple**, **Cold junction** and its temperature, **Fahrenheit on the instrument** |
| Instrument | **Zero calibration** (held; disconnect both inputs), **Hardware zero calibration** (held; ground both inputs), **Cancel the zero calibration**, **Reset statistics**, **Power off** (held) |
| Instrument keys | `F1` `F2` `F3` `F4` `MENU`, arrows, `MODE` `HOLD` `AUTO` `REL`: a click presses, keeping the key down is a long press |
| Instrument screen | **Take a picture**, then **Save** |
| Files on the instrument | **Capture** saves one on its drive; download, or delete (held) |
| Diagnostics report | The state and the faults of the instrument |

**The instrument and the page.** What its own keys change (inputs, scales, time base, trigger, run and stop) shows on the
page. While the page is connected the screen of the instrument says `REMOTE CONTROL`: a key on it brings the picture back
until you disconnect, and that press does nothing else. Keys pressed from the page act and leave the screen dark.

**On connect** ( see [Your settings when you connect](../README.md#your-settings-when-you-connect) ). This instrument
cannot tell whether somebody else has set it up, so the page asks whenever your kept settings differ.

## Build and install

> [!WARNING]
> Never measure mains voltages with the USB cable connected. The USB port is not isolated from the inputs. For a circuit
> with another ground potential, unplug USB and run on the cell, or use a USB isolator.

> [!WARNING]
> Do not measure resistance, capacitance or diodes on a circuit under power. Do not measure while the instrument charges.

<p align="center">
<img src="docs/zt703s-install.svg" alt="Four steps: save the factory file and the files of the instrument, install the OpenOSC Recovery, install the firmware through it, connect. A unit that runs OpenOSC starts by converting its settings, and the way back is the factory file." width="830">
</p>

This folder has the whole source of the firmware, based on
[bve/OpenOSC 0.24.8](https://github.com/bve/OpenOSC/tree/4b2ed0dc99e9daad8b848224c95fdb1194321a85).

### Build the firmware

First make the code of the protocol, once and after every change of its description:

```bash
cd ../common/protocol
AdHocAgent AdHocScope.cs     # the code of this instrument arrives in AdHocScope/InC/ZT703S
```

Then you need `arm-none-eabi-gcc` (tried with 15.2.1), `make` and Python. On Windows, run the script in Git Bash. The
first build downloads the engine of the plugins (WAMR, 6 MB) and checks its SHA-256. With another version of the compiler
the GD32H737 build can stop at the link: its fast code memory has 848 bytes to spare.

```bash
bash tools/build-fw.sh firmware work/fw zt703s  # or zt706s, zt703s_gd32h737
```

The firmware is `work/fw/OpenOSC-Firmware-ZT703S.OSC`. The variable `GEN_DIR` names another folder of the generated code.

**The virtual instrument** runs the protocol code of the firmware on your computer, over TCP in place of the USB serial
port. It needs `clang`, `llvm-ar` and Python:

```bash
bash tools/build-sim.sh work/sim work/fw/generated
work/sim/zt703s-sim.exe 5530 adhoc                        # listens on 127.0.0.1:5530
adhocscope gw device=127.0.0.1:5530                       # in another window
```

Without the word `adhoc` it starts as the instrument does: it waits for the line `SYSTem:ADHoc`, and the gateway asks for
it with `device=zt703s:127.0.0.1:5530`.

### Flash the firmware

> [!WARNING]
> Before you flash, get the factory firmware file for your exact model, and copy the files from the disk of the
> instrument. You flash at your own risk.

These steps are for the ZT703S with its own STM32H7B0. The ZT706S and the GD32H737 use other files, so follow the
[OpenOSC installation guide](https://github.com/bve/OpenOSC/wiki/Installation) for them.

**If OpenOSC already runs on your instrument,** convert its JSON settings and calibration first. This firmware does not
read JSON. See [Keep your settings](#keep-your-settings). The files that the former AdHoc build of this firmware wrote
need nothing: it still reads them. What OpenOSC added since then starts at its default.

**The first installation needs the OpenOSC Recovery,** a small second bootloader:

1. Get `OpenOSC-Recovery-ZT703S` (a `.ZTK` file) from the
   [OpenOSC releases](https://github.com/bve/OpenOSC/releases).
2. Switch the instrument off. Hold **F1** and switch it on. Release **F1** when the screen shows `USB: Disk Driver`.
3. Connect USB. Copy the `.ZTK` file into the `firmware` folder of the drive `FLASH`. Keep the extension in capitals.
4. Wait until the instrument restarts into the Recovery.

If the file disappears but the Recovery does not start, rename it to `ZOYI-703S-FW-V143.ZTK` and copy it again.

**Install this firmware:**

1. Hold **F2** while you switch the instrument on. The Recovery opens.
2. Copy `OpenOSC-Firmware-ZT703S.OSC` into `/openosc/UPDATE/` and eject the drive safely.
3. Select **UPDATE FIRMWARE**, choose the file and confirm with **F3**.

**Return to the factory firmware.** Start the USB mode with **F1**, as above, and copy the factory `.ZTK` file into the
`firmware` folder. The factory bootloader installs it.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Back up the boot block</b> (click to open)</summary>

The first 128 KB of the flash hold the boot code and the calibration of your unit. OpenOSC does not write there. In the
Recovery, select **BACKUP FACTORY BOOT** and confirm with **F3**. Copy both files from `/openosc/BACKUP/` to your
computer. Never write the backup of one unit to another. A restore needs an SWD programmer.

</details>

To update this firmware later, repeat the three steps of its installation. Nothing writes firmware over the USB data
link: the protocol has no pack for it on this instrument.

### Keep your settings

The converter turns the JSON files of OpenOSC into the AdHoc packs of this firmware. It needs the generated code, `clang`,
`llvm-ar`, `git` and Python, and it gets the old OpenOSC parsers from GitHub ( or from a checkout of the commit above,
named in `UPSTREAM` ).

```bash
bash tools/build-convert.sh work/convert zt703s
work/convert/zt703s-convert.exe <disk of the instrument>
```

It converts the settings, the calibration, the theme and the themes of your list: a folder with `theme.json` in
`/openosc/UI` gets `theme.adh`, a `.json` file there gets a `.adh` file. This firmware lists only the `.adh` themes.

Run it before the first start of this firmware. If the firmware already wrote default settings, add `--force`. The `.json`
files stay on the disk, so you can go back to OpenOSC. The converter was tried with sample files, not with files from a
real instrument.

## What is cut from OpenOSC

AdHoc does the work of SCPI, so SCPI is not in this firmware.

| Cut | What goes with it |
|:--|:--|
| SCPI on the USB serial port | All commands, and firmware upload over SCPI. `SYSTem:ADHoc` is the one line left. |
| The USBTMC interface of USB | Control by VISA programs |

This saves 75 KB of flash and 5 KB of RAM.

The Wi-Fi/BLE module stays, with its firmware as OpenOSC has it. Its file browser, settings, wireless SWD, network
time and buzzer do not use SCPI. What in it speaks SCPI gets no answer now: **OpenOSC Panel** and access over
the internet, whose relay server is cut.

[tools/strip/strip.py](tools/strip/strip.py) does the cut. It finds each place by its name in the sources, deletes and
edits, and puts the few files of [tools/strip/files](tools/strip/files/) in place of the SCPI engine. It works on plain
OpenOSC too:

```bash
python tools/strip/strip.py <folder of OpenOSC> --check   # tells what it would do
python tools/strip/strip.py <folder of OpenOSC>
```

It changes nothing unless it finds every place. When OpenOSC moved or renamed one, the script names it, and its lists
need a correction. The documents of OpenOSC in [firmware](firmware/) still describe what was cut.

## Take a newer OpenOSC

```bash
bash tools/strip/update.sh work/update <new commit>
```

The script clones OpenOSC, cuts both the commit this firmware is based on ( [upstream.txt](tools/strip/upstream.txt) ) and
the new one, and merges this firmware into the new one. So the merge meets only what OpenOSC changed and what AdHoc
changes. It leaves `firmware/` as it is: the result is in `work/update/OpenOSC`.

1. Resolve the conflicts the script names, if any.
2. Put the result in place of `firmware/`, without `.git` and `.github`. The script writes it with LF line ends.
3. Write the new commit into `tools/strip/upstream.txt`.
4. [Build](#build-the-firmware) the three targets and try the virtual instrument.

## What was checked

**Checked on a computer, with OpenOSC 0.24.8 after the cut:** the three builds, the virtual instrument ([sim](sim/))
driven by `adhocscope`, and the converter with sample settings and themes. Settings and theme files written by the former
AdHoc build still load; this was checked before the cut, which does not touch them. The viewer's driver of this instrument
was tried against the virtual instrument over TCP, with OpenOSC 0.24.3 only; the packs it uses did not change.

**Not checked:** anything on a real instrument. The USB serial port, the Wi-Fi/BLE module (read in the code, never
tried), the converter on files from a real instrument, the speed of the link, and the rates and limits in the table above.

## Licenses and credits

> [!WARNING]
> Build the firmware for yourself only. Do not give its binary files to other people.

The firmware is [OpenOSC](https://github.com/bve/OpenOSC) under [GPL-3.0](firmware/LICENSE). The AdHoc runtime library has
the PolyForm Shield license, which is not compatible with GPL-3.0.

The libraries in [firmware/vendor](firmware/vendor/) keep their own licenses.
The drawing of the instrument was made for this project. The product names belong to their makers.
