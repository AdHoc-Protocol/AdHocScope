# FNIRSI 1013D

[AdHocScope](../README.md) · [What changes](#what-changes-from-the-factory-firmware) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

The FNIRSI 1013D is an oscilloscope in the shape of a tablet: two channels, a 7 inch touch screen and a capture chip that
reads 200 million samples each second. With this firmware it keeps a screen and menus of its own, with captures of up to
16,382 samples, filters, a spectrum and a frequency response, and it gets a second life on your computer and your phone,
in [the viewer](../README.md#the-viewer).

<p align="center">
<img src="docs/device.svg" alt="The FNIRSI 1013D tablet oscilloscope (a drawing)" width="360">
</p>

[The instrument at the maker](https://www.fnirsi.com/products/1013d). The picture is a drawing, not a photograph.

> [!IMPORTANT]
> **What is the same for all instruments is in the [main README](../README.md):** [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the 1013D.
>
> Its link in the protocol is `FNIRSI1013DLink`. The web page, the SDK and the AI tool that came with its former
> protocol are replaced by the common ones.

> [!WARNING]
> **This firmware never ran on a real FNIRSI 1013D.** It builds, its tests pass, and it works with a *virtual
> instrument*: the same firmware logic, compiled for a computer, with imitated hardware. If you install it on the tablet,
> you are the first tester. [What was checked](#what-was-checked) says exactly what was tried.
>
> To install it you open the case and write a new bitstream into the FPGA:
> [read the warnings first](#build-and-install).

## Contents

- [What changes from the factory firmware](#what-changes-from-the-factory-firmware)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [Build and install](#build-and-install)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What changes from the factory firmware

The firmware grew from [mikljohansson/fnirsi-1013d-mcp](https://github.com/mikljohansson/fnirsi-1013d-mcp), which gives
the tablet its screens and measurements, with this project's link to the computer in place of its own. It starts from a
micro SD card. The factory firmware stays in the instrument; to go back to it you need the backup of the FPGA flash that
you make before the install.

<p align="center">
<img src="docs/f1013d-gain.svg" alt="On the tablet: long captures, filters, spectrum, frequency response, generator, averaging and counter. Through the USB cable: the viewer, a gateway with pages, an AI and a recorder, files, and a new firmware." width="830">
</p>

| | Factory firmware | This firmware |
|:--|:--|:--|
| Samples of a capture, each channel | 3,000 | up to 16,382 |
| A slow time base | skips samples, and can show signals that are not there | the FPGA filters before it slows down, or keeps the lowest and the highest value (peak detect) |

The factory column is what the
[base project says](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/README.md). Nobody compared the two
with the firmware of this folder.

- **Also on the tablet:** triggers by pulse width, Nth edge and timeout besides the edge, an external trigger input, X-Y,
  roll, persistence, cursors and measurements, pictures and waveforms saved to the card.
- **From the computer:** the instrument speaks the protocol of the gallery, so the viewer, the gateway, the recorder and
  an AI work with it. What it offers them is in [Functions on this instrument](#functions-on-this-instrument).

## Connect

One USB cable; the tablet shows up on the computer as a serial port.

| You want | Do |
|:--|:--|
| The page and nothing else | Open [the viewer](../viewer/README.md) in Chrome or Edge, press **USB** and choose the serial port of the tablet |
| Several pages, an AI or a recorder at once | Start [the gateway](../README.md#the-gateway-and-the-recorder): `adhocscope gw device=<serial port> page=<viewer/dist/AdHocScope.html>` |
| The files of the card as a drive | Choose **USB drive** in the menu of the tablet. The page and the tool are cut off meanwhile: eject the drive on the computer, then tap **Back** |
| To try it without a tablet | [Build](#3-build) the virtual instrument and start `adhocscope gw device=127.0.0.1:5540` |

## Inside and specifications

<p align="center">
<img src="docs/f1013d-inside.svg" alt="Each input goes through an AD9288 converter into the Anlogic FPGA; the F1C100s processor runs the firmware from the SD card, draws the touch screen and talks over USB; the FPGA has a flash of its own for the bitstream." width="830">
</p>

| | |
|:--|:--|
| Processor | Allwinner F1C100s: an ARM926EJ-S core at 600 MHz, no floating point unit |
| Memory | 32 MB of RAM inside the processor package. This firmware starts from a micro SD card |
| Capture hardware | Anlogic AL3A10 FPGA and one AD9288 converter for each channel |
| Analog channels | 2 |
| **Logic analyzer channels** | **2**: the same inputs, cut by a threshold (automatic, 1.8 V, 3.3 V or 5 V). No separate digital inputs |
| **Sample rate** | **200 MS/s** for each channel. A slower rate is 200 MS/s divided by a number from 1 to 1,048,576 |
| **Bandwidth** | **about 30 MHz**, see below |
| Resolution | 8 bits. A filter in the FPGA gives 16-bit samples. Peak detect keeps the lowest and the highest value |
| Record length | up to 16,382 samples for each channel, up to 8,190 with a filter |
| Segments and average | up to 256 segments, or the sum of up to 65,536 captures |
| Stream without gaps | up to about 500 KB each second: 500 kS/s for one channel |
| Time base | 5 ns to 200 ms per division for captures, 20 ms to 50 s per division in roll mode |
| Vertical scale | 50 mV to 5 V per division with a ×1 probe, 8 divisions, DC or AC coupling |
| Input voltage | this project did not check the limit. Use a ×10 probe above about 40 V peak |
| Trigger | CH1, CH2 or external. Edge, pulse width, Nth edge, timeout. Auto, normal, single. Hold-off |
| Generator | square wave on the calibration post, 0.024 Hz to 25 MHz, duty 0 to 100 % |
| Frequency counter | in the FPGA, 5 ns resolution, gate 10 ms, 100 ms or 1 s |
| Multimeter, component tester | none |
| Connection | USB, as a serial port |
| Screen | 7 inches, 800 × 480, touch |

**Where the numbers come from.** Most of them follow from the firmware code and the
description of this instrument in [AdHocScope.cs](../common/protocol/AdHocScope.cs). The converters, the bandwidth and the probe advice come from the
[base project](https://github.com/mikljohansson/fnirsi-1013d-mcp). Nobody measured them with this firmware on a real
instrument.

**About the bandwidth.** The maker sells the 1013D as a 100 MHz, 1 GS/s instrument. The sample rate is not the limit,
the analog input of the board is. The base project
[reports a roll-off near 30 MHz](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/agent-measurement-guide.md)
on the unit of its author. For this reason a rise time below about 12 ns shows the instrument, not your signal.

## Functions on this instrument

- Two inputs, `ch1` `ch2`; logic lines are made of them through thresholds.
- Long memory: segments and averaging made in the instrument, in the viewer and with the tool.
- A hardware frequency counter, and no multimeter.
- Captures and pictures on the memory card, screenshots, settings saved in the instrument, a diagnostics report.
- A stream that already runs can be joined: the viewer and the recorder take it from the moment they
  come, because the instrument tells the form of the stream again to a program that asks for its state.

## Controls on this instrument

The knobs, gestures, keys and cards that every instrument shares are in
[Controls and gestures](../README.md#controls-and-gestures). Here is only what is particular to the 1013D.

### The cards of the page

| Card | What you find |
|:--|:--|
| Vertical | `CH1`, `CH2` and the logic lines `D0 · CH1`, `D1 · CH2`. 50 mV to 5 V per division with a ×1 probe (7 steps). Probe ×0.5, ×1, ×10, ×20, ×50, ×100, ×1000. DC or AC. A logic line has a **Threshold** knob. |
| Horizontal | 5 ns to 200 ms per division (24 steps). **Sample**, **Average**, **Peak** set the filter of the capture chip (none, moving average, minimum and maximum). A finer average set on the instrument (anti-alias) shows as **Average** and stays when you change the time base. For slower signals use the **ROLL** view. |
| Trigger | Source `CH1`, `CH2`, `D0`, `D1` or **EXT**. EXT has no level, the page shows no type keys while it is chosen, and the instrument switches its generator off (they share the pin). Type Edge, PulseWidth, NthEdge, Timeout; rising or falling; **AUTO**, **NORM**, **SINGLE**; **Force**. Beside them: **Pulse condition** (`<` or `>`) and **Pulse width**, **Edges** of NthEdge, **Time** of Timeout; a time is rounded to whole samples of the trigger. Idle time and hold-off are set on the instrument (Trigger menu) or with `tg`. |
| Generator | One square wave on the calibration post: **OUTPUT** key, frequency 0.024 Hz to 25 MHz, **DUTY** 1 to 99 %, **Actual** frequency. The level is 3.3 V and cannot be changed, so there is no AMPL or MID knob. |
| Multimeter key | There is no multimeter; the card holds only the **Frequency counter**. The page opens a 1 s gate if the counter is off. The counted input is chosen on the instrument or with `co`. |

### Segments and averaging (Horizontal card)

The instrument takes these into its own memory; its screen acquisition stops meanwhile.

| Control | What it does |
|:--|:--|
| **Segments** | Takes **Count** captures one after another (the box shows how many fit). With **Go round until Stop** it keeps overwriting the oldest. |
| **Average** | Sums **Captures summed** captures. **Positions** (1 to 50, 25 with a filter) is the number of averaged records kept; more positions make each record shorter. A Peak record cannot be averaged; with Sample at most 257 captures are summed. |
| **Record length** | 80 to 16,382 samples (8,190 with a filter; an average takes 4,000 at most). |
| **Holdoff** | A pause before each restart, in ms. |
| **Acquire** / **Stop** | Starts / ends the job. |
| Slider and arrows | Show one record at a time: number, time, **Trig'd** or **Not triggered**. |
| **RUN** | Leaves the sequence and puts the old record length back. |

### Stream (ROLL view)

- Rates from 500 S/s up to 500 kS/s with one input and 250 kS/s with two; Peak halves these limits. A rate marked
  **· 8 bit** is sent with 8 bits a sample.
- Captures stop while the stream runs. When you leave it, the instrument runs again if it was running before.
- A stream keeps the **Invert** it started with.

### Instrument cards (System)

| Card | What you find |
|:--|:--|
| Instrument | **Restart** (hold), **Save settings**, **Reset settings** (hold), **Set the clock** (to the time of this computer; only with a DS3231 clock module fitted). |
| Instrument screen | **Take a picture**, then **Save**. |
| Files on the instrument | Pictures (`.bmp`) and waveforms (`.wav`) of the memory card: download, delete (hold). **Save to the instrument**: **Picture** or **Capture**. |
| Instrument settings | **Brightness**, **Grid brightness**. |
| Diagnostics report | The instrument's own report. |
| Firmware | Choose `fnirsi_1013d.bin`, then hold **Update the instrument…**. A file that is not a whole image is refused. |

### The page and the instrument

- On connecting, the page takes the settings of the instrument and writes nothing; if yours differ, it
  [asks](../README.md#your-settings-when-you-connect). This instrument cannot tell whether someone set it up.
- What you change on the instrument shows on the page (inputs, vertical and time settings, trigger, run / stop,
  generator, brightness).
- **Invert** is set on the instrument only; the page and its recordings show such a channel turned over. The trigger of
  the instrument looks at the signal as it comes in: on an inverted channel **Rising** fires on the edge that is shown
  falling.

### On the instrument

- While a program takes captures, settings or the stream, the screen is dark and says **REMOTE CONTROL**, **Touch the
  screen to show the oscilloscope**. A touch brings the screen back and does nothing else; it then stays until the
  program has gone.
- Nothing is drawn while it is dark, so a picture of the screen ( **Take a picture**, or **Picture** on the card ) shows
  what was there before it went dark.
- A setting changed from the computer closes a menu that is open on the instrument.
- During calibration, saving or USB drive mode the instrument answers that it is busy.

## Build and install

> [!WARNING]
> Read this before you buy parts or open the case:
>
> - **Only one board variant works:** the one with the **Anlogic AL3A10** FPGA
>   ([how to tell](#41-identify-your-board)).
> - **You must write a new bitstream into the FPGA.** The firmware needs bitstream **0x153F**. For this you need a 3.3 V
>   SPI programmer, and you solder a 2×3 header. A wrong pin or 5 V signals can destroy the board.
> - **The factory firmware stops working** with the new bitstream, until you write your backup of the factory bitstream
>   back. Make that backup first, two times.

> [!NOTE]
> This repository has no ready firmware image, so you build it yourself. The firmware is GPL-3.0 and links the AdHoc
> runtime library, which has the PolyForm Shield license. Nobody may distribute a binary under both licenses. Do not give
> the image that you build to other people. See [Licenses](#licenses-and-credits).

**What the install writes, and what it leaves alone:**

<p align="center">
<img src="docs/f1013d-places.svg" alt="The factory firmware in the flash of the processor is never written; the bitstream in the flash of the FPGA is replaced, so back it up twice; this firmware goes to a spare micro SD card." width="830">
</p>

The path, end to end:

<p align="center">
<img src="docs/f1013d-install.svg" alt="Get the sources, install the tools, build; then identify the board, back up the card and the FPGA flash, write the bitstream, prepare a card, write it, first start and calibration." width="830">
</p>

1. [Get the sources](#1-get-the-sources)
2. [Install the tools](#2-install-the-tools)
3. [Build](#3-build)
4. [Install on the instrument](#4-install-on-the-instrument)

Later you may need [Update the firmware](#update-the-firmware),
[Recovery and return to factory](#recovery-and-return-to-factory) or [Troubleshooting](#troubleshooting).

**What you need.** To build and try, a Windows 10/11 or Linux computer is enough. This folder has the whole source of
the firmware. To install on the instrument, you also need:

| Item | Notes |
|:--|:--|
| FNIRSI 1013D with an **Anlogic AL3A10** FPGA | [identify it](#41-identify-your-board) before you buy anything else |
| Spare **micro SD card**, 2 to 32 GB | you create a new partition, which erases the files. Keep the original card as it is |
| USB card reader | |
| **3.3 V** SPI programmer | the base project tested a Sipeed USB-JTAG/TTL debugger (FTDI FT2232D). An FT232H or FT2232H board, or a Raspberry Pi with `flashrom`, also works. **Do not use a plain CH341A**, many of them drive 5 V |
| Soldering iron, 2×3 pin header (2.54 mm), 6 female-female jumper wires | |
| Multimeter with a continuity beeper | to check the pins of the header |
| USB cable to the computer | |

### 1. Get the sources

Install [Git](https://git-scm.com/downloads) (Windows: `winget install --id Git.Git -e`). Clone the AdHocScope
repository with the address of its **Code** button, and go into this folder:

```
git clone <address of this repository>
cd AdHocScope/FNIRSI-1013D
```

Run all commands below **from this folder**.

### 2. Install the tools

| Tool | What for | Tested version |
|:--|:--|:--|
| Arm GNU toolchain `arm-none-eabi-gcc` | the firmware image | xPack 15.2.1-1.1 |
| Node.js, 23 or newer | build scripts | 26 |
| C compiler for your computer | virtual instrument | clang 21 with Visual Studio 2022 |
| .NET 10 SDK | runs AdHocAgent | 10.0 |
| AdHocAgent | gets the generated protocol code | latest release |

The build needs no `make` and no Python.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Install the tools in Windows</b> (click to open)</summary>

Run these commands in **PowerShell**. They install Node.js, .NET, the compiler LLVM clang, and the C++ libraries and
Windows SDK that clang uses:

```powershell
winget install --id OpenJS.NodeJS.LTS -e
```

```powershell
winget install --id Microsoft.DotNet.SDK.10 -e
```

```powershell
winget install --id LLVM.LLVM -e
```

```powershell
winget install --id Microsoft.VisualStudio.2022.BuildTools -e --override "--wait --passive --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
```

The LLVM installer does not add itself to `PATH`. Do it one time:

```powershell
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$env:ProgramFiles\LLVM\bin", "User")
```

Unpack the Arm toolchain into `tools` in your home folder
([all releases](https://github.com/xpack-dev-tools/arm-none-eabi-gcc-xpack/releases)):

```powershell
$ProgressPreference = "SilentlyContinue"
$v = "15.2.1-1.1"
Invoke-WebRequest "https://github.com/xpack-dev-tools/arm-none-eabi-gcc-xpack/releases/download/v$v/xpack-arm-none-eabi-gcc-$v-win32-x64.zip" -OutFile "$env:TEMP\arm-gcc.zip"
Expand-Archive "$env:TEMP\arm-gcc.zip" -DestinationPath "$HOME\tools"
[Environment]::SetEnvironmentVariable("CROSS_COMPILE", "$HOME\tools\xpack-arm-none-eabi-gcc-$v\bin\arm-none-eabi-", "User")
```

`CROSS_COMPILE` is the start of the names `gcc`, `ar` and `objcopy` that the build runs. Open a new PowerShell window and
check the tools:

```powershell
node --version; clang --version; dotnet --version; & "${env:CROSS_COMPILE}gcc" --version
```

</details>

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Install the tools in Linux (Ubuntu 24.04 or similar)</b> (click to open)</summary>

```
sudo apt update
sudo apt install git curl xz-utils clang gcc-multilib dotnet-sdk-10.0
```

For other distributions see [installing .NET](https://learn.microsoft.com/en-us/dotnet/core/install/linux). With
`gcc-multilib` the virtual instrument builds as a 32-bit program, like the chip.

Unpack Node.js and the Arm toolchain into `~/tools`:

```
mkdir -p ~/tools && cd ~/tools
curl -fsSL https://nodejs.org/dist/v26.15.1/node-v26.15.1-linux-x64.tar.xz | tar -xJ
curl -fsSL https://github.com/xpack-dev-tools/arm-none-eabi-gcc-xpack/releases/download/v15.2.1-1.1/xpack-arm-none-eabi-gcc-15.2.1-1.1-linux-x64.tar.gz | tar -xz
cat >> ~/.profile <<'EOF'
export PATH="$HOME/tools/node-v26.15.1-linux-x64/bin:$PATH"
export CROSS_COMPILE="$HOME/tools/xpack-arm-none-eabi-gcc-15.2.1-1.1/bin/arm-none-eabi-"
EOF
. ~/.profile
```

For an ARM64 computer, take the `linux-arm64` files from the same two places.

</details>

### 3. Build

**The protocol code** is generated from [AdHocScope.cs](../common/protocol/AdHocScope.cs) and is not kept in Git
([how to get the generator](../README.md#get-the-code-and-build)):

```
cd ../common/protocol
AdHocAgent AdHocScope.cs
cd ../../FNIRSI-1013D
```

**Firmware.** The result is `firmware/build/fnirsi_1013d.bin`:

```
node firmware/build.mjs
```

The output ends with the section sizes and a line such as `image 632832 firmware/build/fnirsi_1013d.bin`.

**Without the instrument.** `node firmware/build.mjs test` runs the tests of the firmware, `node firmware/build.mjs
virtual` builds the virtual instrument, `firmware/build/dso1013-virtual`. It listens at `127.0.0.1:5540`:
`adhocscope gw device=127.0.0.1:5540`.

### 4. Install on the instrument

This part follows the install of the base project, which its author tested on their own unit. Also open
[Prepare and back up](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/guide/prepare.md) and
[Install](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/guide/install.md), because they have
photos. There is one difference: **you write the image that you built**, not theirs.

> [!TIP]
> Do you want to find hardware problems apart from problems of this firmware? First install the released image of the
> base project (`fnirsi_1013d-fw-0.4.4.bin`) with the same steps. Check that the scope works and calibrate it. Then
> replace the image with yours (step 4.6 again). Calibration and settings stay on the card.

#### 4.1. Identify your board

Switch off, remove the USB cable and open the back cover. Compare with
[this photo of the supported board](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/photos/board-al3a10-programmer.jpg):

| You see | Board | Supported |
|:--|:--|:--|
| a large **unmarked** 144-pin FPGA, next to it an 8-pin flash marked 25Q80 (or ZB25VQ80, 25VQ16, 25VQ32) and an **empty 2×3 footprint** | Anlogic AL3A10 | **yes** |
| FPGA marked Anlogic EF2L45 | | no, do not flash |
| FPGA marked Altera EP4CE6 | | no, do not flash |

#### 4.2. Back up the SD card of the scope

If the scope has a card with firmware, save an image of the **whole card** first. Calibration and settings are in sectors
outside the file system, so a copy of the files does not save them. In Windows, use
[Win32DiskImager](https://sourceforge.net/projects/win32diskimager/): press **Read**, then **Verify Only**. In Linux,
check the device name with `lsblk` first, because a wrong name destroys a disk:

```
sudo dd if=/dev/sdX of=sd-before.img bs=4M status=progress conv=fsync
```

#### 4.3. Back up the factory FPGA bitstream two times

1. Switch the scope off, unplug the battery and remove the USB cable.
2. Solder a 2×3 pin header into the empty footprint next to the flash of the FPGA
   ([photo](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/photos/fpga-flash-header.jpg)).
3. **Find the pins of your board with the continuity beeper.** Measure between each header pin and the pins of the 8-pin
   flash chip. The chip pins count counter-clockwise from the dot: 1 /CS, 2 DO, 3 /WP, 4 GND, 5 DI, 6 CLK, 7 /HOLD,
   8 VCC. On the unit of the base project, with the connectors at the top and header pin 1 at the top left:

   | Header pin | 1 | 2 | 3 | 4 | 5 | 6 |
   |:--|:--|:--|:--|:--|:--|:--|
   | Signal | /CS | DO | CLK | DI | VCC | GND |
   | Flash chip pin | 1 | 2 (through a small resistor, about 34 Ω) | 6 | 5 | 8 (also 3, 7) | 4 |

   Do not rely on this table. **Measure.** If something does not match, stop.
4. Connect the programmer: /CS, DO, CLK, DI, GND. **Do not connect VCC** or any 3V3 or 5V pin of the programmer. On the
   Sipeed debugger the labels are TMS for /CS, TDO for DO, TCK for CLK, TDI for DI, and GND.
5. Plug in the battery and switch the scope **on, on battery power, without USB**. The FPGA reads its flash only at power
   on, so the running scope leaves the flash to you.

**With the Sipeed FT2232D debugger in Windows,** use the tool of the base project. It needs
[Python](https://www.python.org/downloads/) (`winget install --id Python.Python.3.13 -e`):

```powershell
git clone --branch v0.4.4 https://github.com/mikljohansson/fnirsi-1013d-mcp ..\fnirsi-1013d-mcp
cd ..\fnirsi-1013d-mcp
python -m pip install --user ftd2xx
python firmware/tools/spiflash_d2xx.py wiring
python firmware/tools/spiflash_d2xx.py probe
python firmware/tools/spiflash_d2xx.py read -o backups/fpga-flash-before.bin --twice
```

> [!WARNING]
> `probe` must print the ID of the chip: `ef 40 14` for Winbond 25Q80DV, `5e 60 14` for ZB25VQ80. If it prints only
> zeros or only `ff`, the wiring is wrong: **write nothing**.

The backup must have 1,048,576 bytes. Keep it, with its SHA-256, in two places that are not the scope. It is your only
way back to the factory firmware.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Other programmers: flashrom</b> (click to open)</summary>

Use [flashrom](https://flashrom.org/). Read the chip two times with `-r`, compare the two files, and continue only if they
are equal. For the programmer names and the wires, see
[hardware preparation, section 2](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/hardware-prep.md).

</details>

#### 4.4. Write bitstream 0x153F

Download from [release v0.4.4](https://github.com/mikljohansson/fnirsi-1013d-mcp/releases/tag/v0.4.4) of the base
project:
[`fnirsi_1013d-fpga-al3-0x153f-flash1m.bin`](https://github.com/mikljohansson/fnirsi-1013d-mcp/releases/download/v0.4.4/fnirsi_1013d-fpga-al3-0x153f-flash1m.bin)
(1,048,576 bytes). The release also has a file of 282,898 bytes without `-flash1m`. It is the same bitstream without
padding. Write the padded file.

Check the file **before** you write it. Its SHA-256 must be
`d255ca3824786d80d507c94e7c21b2497e035c98753b5db1d2f395ab5052d5bc`:

```powershell
Get-FileHash fnirsi_1013d-fpga-al3-0x153f-flash1m.bin -Algorithm SHA256
```

Write and verify it:

```powershell
python firmware/tools/spiflash_d2xx.py write -i fnirsi_1013d-fpga-al3-0x153f-flash1m.bin --yes
python firmware/tools/spiflash_d2xx.py verify -i fnirsi_1013d-fpga-al3-0x153f-flash1m.bin
```

With `flashrom`, use `-w` with the same file. It verifies by itself.

> [!WARNING]
> If a step fails, **do not switch the scope off**. Write your backup back first.

Then disconnect the programmer, switch the scope off and on. The source of the bitstream (GPL-3.0) is in
[`fpga/al3`](https://github.com/mikljohansson/fnirsi-1013d-mcp/tree/v0.4.4/fpga/al3) of the base project, and
[`BITSTREAMS.md`](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/fpga/al3/dist/BITSTREAMS.md) has the
details.

#### 4.5. Prepare the new SD card

The card needs an **MBR** partition table (not GPT) and one FAT32 partition that starts at **8 MiB** (sector 16384). The
boot loader and the firmware are in the sectors before it. Most cards have their partition earlier, so make it again.

> [!WARNING]
> The next commands **erase the disk** that you choose. Check the number or the name of the card two times.

In Windows, in PowerShell as administrator:

```
diskpart
list disk
select disk N
clean
create partition primary offset=8192
format fs=fat32 quick
assign
exit
```

In Linux:

```
sudo parted /dev/sdX --script mklabel msdos mkpart primary fat32 8MiB 100%
sudo mkfs.vfat -F 32 /dev/sdX1
```

#### 4.6. Write the boot loader and your firmware to the card

The boot loader and the updater are [Atlan4's](https://github.com/Atlan4/Fnirsi1013D), published only as binary files.
A script of the base project downloads them from that repository to your computer and checks their hashes.

The base project tests card writing in **Linux or WSL**. In Windows, install WSL (`wsl --install`) and give the card
reader to it with [usbipd-win](https://github.com/dorssel/usbipd-win):

```
usbipd list
usbipd bind --busid <id>
usbipd attach --wsl --busid <id>
```

Run `bind` one time in an administrator PowerShell, and `attach` each time. Then, in Linux or WSL, download
[`fnirsi_1013d-sdtools-0.4.4.zip`](https://github.com/mikljohansson/fnirsi-1013d-mcp/releases/download/v0.4.4/fnirsi_1013d-sdtools-0.4.4.zip)
and unpack it. Put your `fnirsi_1013d.bin` next to the scripts (in WSL, your Windows files are under `/mnt/c/...`):

```
python3 make_release_sd_package.py build --scope fnirsi_1013d.bin --parts parts
lsblk
sudo python3 make_sd_image.py write --device /dev/sdX --bootloader parts/bootloader.bin --updater parts/updater.bin --scope parts/scope.bin --boot-mode 4
```

The first command reports the firmware version as `unknown`. This is expected, because the tool looks for the version
text of the base firmware. The last command asks you to type the device path again. It saves the old sectors, writes only
these three parts and reads them back.

> [!WARNING]
> Do **not** write a whole SD package with `dd`. It erases calibration and settings.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Without Python: sdcard.mjs (tested only on card image files)</b> (click to open)</summary>

[`firmware/tools/sdcard.mjs`](firmware/tools/sdcard.mjs) writes the image at sector 750. With `--loader <package>` it
also writes the boot loader and the updater from a full SD package (Atlan4's `fnirsi_1013d.bin`). It does not set the
boot mode byte. Without `--write` it only says what it would do. A raw disk needs administrator rights. It refuses a
card without an MBR table or with a partition that starts before 8 MiB, saves the old sectors to a file before it
writes, and reads back what it wrote.

```powershell
node firmware/tools/sdcard.mjs \\.\PhysicalDriveN firmware/build/fnirsi_1013d.bin --loader <package> --write
```

</details>

#### 4.7. First start and calibration

Put the card in and switch on. The boot menu shows four buttons: **PECO** (this firmware), FEL, FNIRSI and Update. After
about 2 seconds it starts PECO.

A new unit shows **First start**. Let the scope warm up for 5 minutes, then press *Calibrate now*. You can also do it
later: Menu, Diagnostics, Calibrate. Calibrate again after each change of the bitstream. See
[first run](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/guide/first-run.md) and
[calibration](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/v0.4.4/docs/guide/calibration.md).

If the screen says that the firmware needs bitstream 0x153F, step 4.4 did not work.

### Update the firmware

Build the new image. Then write it to the card as in 4.6.

The firmware also takes a new image over USB (the pack `UpdateFirmware`, with the CRC-32 of the image: it is checked,
written to the card and read back). [From the viewer](../README.md#update-the-firmware-from-the-page), choose
`fnirsi_1013d.bin`, or give that file to `adhocscope`; the instrument then restarts and runs it. A scope that still
runs a firmware with the former protocol takes the new image from the card only.

> [!WARNING]
> Nobody tried the update over USB on a real instrument.
>
> - A build that does not work, or a card error while writing, leaves an instrument that does not start: take the card
>   out and write a known image on a computer.
> - Do not switch the instrument off or pull the cable while it writes.

### Recovery and return to factory

| Situation | What to do |
|:--|:--|
| The firmware does not start, or works badly | Write a known image to the card (4.6), for example `fnirsi_1013d-fw-0.4.4.bin` of the base project |
| You want to try an image without writing the card | Choose **FEL** in the boot menu. In Linux or WSL (`sudo apt install sunxi-tools`) run the command below |
| The card does not boot at all | Remove the card and write it again |
| You want the factory firmware back | **First** write your FPGA backup back. **Then** remove the card, or choose FNIRSI in the boot menu |

The image runs from RAM until you switch off. In WSL, first attach the device `1f3a:efe8` with `usbipd`.

```
sudo sunxi-fel -p write 0x7FFFFFE0 fnirsi_1013d.bin exe 0x80000000
```

To write the FPGA backup back, run these commands in the folder of the base project:

```powershell
python firmware/tools/spiflash_d2xx.py write -i backups/fpga-flash-before.bin --yes
python firmware/tools/spiflash_d2xx.py verify -i backups/fpga-flash-before.bin
```

> [!WARNING]
> The factory firmware does not work with the new bitstream. Write your backup back first.

Nothing here overwrites the factory firmware. It stays in the flash of the instrument.

### Troubleshooting

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Symptoms, causes and fixes</b> (click to open)</summary>

| Symptom | Cause and fix |
|:--|:--|
| `arm-none-eabi-gcc` not found, or `spawn … ENOENT` | `CROSS_COMPILE` is not set in this terminal. It is the path up to `arm-none-eabi-`, with that text |
| `AdHocAgent is not installed` | open a new terminal after the install, and check that `AdHocAgent` runs |
| the generator rejects the UUID | get the current UUID from your sign-up repository and store it again |
| clang cannot find `stdio.h` or `.lib` files (Windows) | install Visual Studio Build Tools with the C++ workload |
| the build finds no `gen` folder | the protocol code is not generated yet: see [Build](#3-build) |

</details>

## What was checked

**On a real FNIRSI 1013D: nothing.** What is known comes from a computer:

| What | Result |
|:--|:--|
| Build and tests | The image builds; 29 of 29 tests of the firmware pass |
| `adhocscope` with the virtual instrument | Captures, segments, averages, the stream, the counter, the files of the card, a screenshot, the report and the settings; a firmware image was sent to it |
| The viewer page with the virtual instrument | The cards of the instrument were tried. It was never used with a tablet |
| Since the link changed on 2 January 2027 (no frames) | The build, the tests and a short session with the virtual instrument; the runs above were made before |
| The install steps | Taken from the base project, whose author tried them on one unit |
| `sdcard.mjs` | Only on card image files |

## Licenses and credits

- **Firmware** (`firmware/`): [GPL-3.0](LICENSE). It is based on
  [mikljohansson/fnirsi-1013d-mcp](https://github.com/mikljohansson/fnirsi-1013d-mcp) (commit `ee01421`), which grew from
  [pecostm32/FNIRSI_1013D_Firmware](https://github.com/pecostm32/FNIRSI_1013D_Firmware). The boot loader and much of the
  first work are by [Atlan4](https://github.com/Atlan4/Fnirsi1013D). The bitstream and the install steps come from the
  base project.
- **Generated code and AdHoc runtime library** (they come from the generator): you may use the generated code. The library has
  the [PolyForm Shield 1.0.0](https://polyformproject.org/licenses/shield/1.0.0) license. The license files arrive with
  the code. This license and GPL-3.0 do not allow you to distribute the built firmware.
- **FatFs** by ChaN (its license is in the header of [ff.c](https://github.com/mikljohansson/fnirsi-1013d-mcp/blob/ee0142109909bd5a4e7637e85951eeee9430e3b2/firmware/scope/ff.c)).

This project is not connected with FNIRSI. You change your instrument at your own risk.
