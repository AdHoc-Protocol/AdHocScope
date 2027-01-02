# FNIRSI 2C53T

[AdHocScope](../README.md) · [What you get](#what-this-adds-to-the-factory-firmware) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install) · [What was checked](#what-was-checked-and-what-was-not)

A handheld instrument with two oscilloscope channels, a multimeter and a signal generator. This folder gives it an open
firmware: [OpenScope-2C53T](https://github.com/DavidClawson/OpenScope-2C53T) by David Clawson, and on top of it the
[AdHoc](https://github.com/AdHoc-Protocol/AdHoc-protocol) link of AdHocScope. The instrument then also talks to your
computer: plug in the USB cable, and the signal fills the big screen and the instrument obeys the buttons of the page.

<p align="center">
<a href="https://www.fnirsi.com/products/2c53t"><img src="docs/device.svg" alt="A drawing of the FNIRSI 2C53T." width="300"></a>
</p>

> [!WARNING]
> **Our changes have not run on a real 2C53T yet.** The base firmware runs on real instruments, and its author calls it
> development firmware. Do not trust the readings. Do not measure mains or other dangerous voltages with this firmware.
> **Back up the factory calibration before you flash**, see [Build and install](#build-and-install).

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
<img src="docs/f2c53t-adds.svg" alt="On the instrument, from the base project: spectrum, waterfall and X-Y views, pass/fail masks, meter with hold and relative, themes, an optional own FPGA design. On the computer: the record of both channels, settings and keys from the page, firmware updates, the gateway. Our changes have not run on a real instrument." width="830">
</p>

### On your computer

- **The record of both channels**, 1,024 samples each, not the picture of the small screen.
- **Settings from the page**: inputs, time base, trigger, generator, multimeter, and the instrument's own settings.
- **A measured zero**: a [zero calibration](#zero-calibration) of every range, so that DC levels on the computer are right.
- **The instrument's keys**, pressed from the page.
- **New firmware over the same cable.**

### On the instrument

Spectrum, waterfall and X-Y views, pass/fail masks, the meter and the themes are the work of the base project, described
in [its README](https://github.com/DavidClawson/OpenScope-2C53T/blob/0850244/README.md). There, math channels, protocol
decoders, the Bode plot and screenshots are listed as not working yet. Math is worked out from the captured signal here
(see below). The **Bode Plot** and **Component Tester** screens say that they are not available, and the resistor screen
only calculates a value from the colour bands.

### The own FPGA design

The FPGA of the 2C53T is loaded by the firmware at every boot. The base project has a design of its own for it, in the
[fpga folder](https://github.com/DavidClawson/OpenScope-2C53T/blob/0850244d3d83c4c47be65629a59d9e3f14531989/fpga/README.md), in place of the design of FNIRSI:

| | Design of FNIRSI | Own design |
|:--|:--|:--|
| Trigger | fires on both edges, and the firmware throws the wrong ones away | captures the edge that you asked for |
| After a capture | a pause of about 200 ms | no pause |
| Auto, with a level that misses the signal | reads the memory while it is being written | asks for a whole record |
| Short pulses at slow time bases | no peak detect | peak detect |
| Small signals | no averaging | averaging of 64 to 4,096 converter readings, with 8 more bits |

Both sample up to 125 MS/s. The own design is **experimental**: its author tested it on one instrument, and the normal
builds still use the design of FNIRSI.

## Connect

<p align="center">
<img src="docs/f2c53t-connect.svg" alt="One USB cable and a serial port. At 576000 baud it speaks AdHoc to the page or the gateway; at any other speed it is the text shell of the base firmware." width="830">
</p>

**The speed of the port chooses what it speaks.** The firmware speaks the AdHoc protocol only when the port is opened at
576000 baud. At another speed the port is the text shell of the base firmware.

### The page

Press **USB** in the [viewer](../README.md#the-viewer) and pick the serial port of the instrument. The page sets the
speed by itself. It was not tried with this instrument yet.

### The gateway

Give the [gateway](../README.md#the-gateway-and-the-recorder) the speed too:

```
adhocscope gw device=COM5@576000
```

### With no instrument

`make -C firmware/remote_sim` builds a virtual instrument: the protocol code and the scope settings of the firmware on
your computer, with a made-up signal. Start `firmware/remote_sim/build/remote_sim`, then run
`adhocscope gw device=127.0.0.1:5520`.

## Inside and specifications

<p align="center">
<img src="docs/f2c53t-inside.svg" alt="The inputs, the AD9288 converter, the FPGA, the processor that draws the screen and speaks over USB, the generator, and the meter chip." width="830">
</p>

| Item | Value |
|:--|:--|
| Microcontroller | AT32F403A, Arm Cortex-M4F, 240 MHz |
| Memory | 1 MB flash, 224 KB RAM, and 16 MB of external flash (W25Q128) |
| Sampling hardware | AD9288 converter, two channels of 8 bits, and a Gowin GW1N-2 FPGA |
| Logic analyzer channels | 2: CH1 and CH2 become logic lines with a threshold that you choose |
| Sample rate | Up to 125 MS/s |
| Record length | 1,024 samples on each channel |
| Time base | 256 ns to 64 ms for each division (17 steps), 10 divisions |
| Vertical scale | 5 mV to 10 V for each division with ×1 (11 steps), ×1 or ×10 probe, DC or AC |
| Trigger | Auto, Normal, Single. Rising or falling edge of CH1 or CH2 |
| Generator | 0.1 Hz to 25 kHz, 0 to 3.3 V peak to peak, from the converter of the microcontroller |
| Multimeter | DC and AC voltage and current, resistance, continuity, diode, capacitance, temperature |
| Connection | USB serial port |
| Screen | 320 × 240 |

The numbers come from the code of this firmware and from the description of the board by the base project. We did not
measure any of them on a real instrument.

## Functions on this instrument

- Two inputs, `ch1` `ch2`; logic lines are made of them through thresholds.
- No stream: no stream view, no **Compare with a reference** and no **Catch words** in the viewer. The recorder of the
  gateway keeps the captures.
- A multimeter with its log (also into a recording), and the generator with a custom wave from a file.
- The views of its own screen: time, spectrum, split, waterfall and XY.
- **Math** in the time view (Settings, Math / Persist; also in the instrument settings of the page): CH1+CH2, CH1−CH2, CH1×CH2, −CH1 or −CH2, shown as A+B, A−B, A×B, −A and −B. It takes the
  AC part of each channel, because the code that stands for 0 V differs from unit to unit. Zero is the middle of the
  plot, the trace is scaled to fit, and the label gives its peak-to-peak value. It needs the channels it reads to be on,
  and does not work in Peak.
- **Persistence** in the time view: earlier captures stay on the screen and fade out. The vertical scale is held while
  it is on, so a change of amplitude shows. A change of the time base, a range, a probe or the trigger clears the trail
  and fits the scale again.

## Controls on this instrument

What every instrument has is in [Controls and gestures](../README.md#controls-and-gestures).

### The cards of the page

| Card | What you find |
|:--|:--|
| Vertical | `CH1`, `CH2` and the logic lines `D0 · CH1`, `D1 · CH2`, each with a **Threshold** knob. 5 mV to 10 V per division with a ×1 probe (11 steps), ×1 or ×10, DC or AC. The page has no vertical offset for this instrument: it takes the finest input range that reaches both edges of the screen, so moving a trace can change the range of the instrument. |
| Horizontal | 256 ns to 64 ms per division (17 steps). **Sample**, **Average**, **Peak** with the own FPGA design, where the last two act at the slower time bases only; the design of FNIRSI samples only, and the page shows no such keys. With the design of FNIRSI the trigger position cannot reach the very edges of the screen. There is no **ROLL** view. |
| Trigger | Source `CH1`, `CH2`, `D0` or `D1`; edge only, rising or falling; **AUTO**, **NORM**, **SINGLE**. There is no **Force** key. |
| Generator | Sine, square, triangle, sawtooth, full wave, half wave, pulse, noise and **Draw one period**. 0.1 Hz to 25 kHz, AMPL 0 to 3.3 Vpp, MID −3.3 to +3.3 V. **DUTY** on the square and the pulse: the instrument takes 10 to 90 %, and a value outside that becomes 10 or 90. |
| Multimeter | Keys **AUTO**, **V ⎓**, **V ∿**, **mA ⎓**, **A ⎓**, **mA ∿**, **A ∿**, **Ω**, **•))** (continuity), **▷\|** (diode), **F**, **°C**, **OFF**. Choosing a function turns the instrument to its meter screen, **OFF** turns it back to the oscilloscope, and so does closing the card of a meter that was started from the page. A function chosen on the instrument lights its key on the page; **HOLD** and **REL** set there are shown. |

### Instrument cards (System)

| Card | What you find |
|:--|:--|
| Instrument keys | **CH1**, **CH2**, **Move**, **Select**, **Trigger**, **Prm**, **Auto**, **Save**, **Menu**, **Up**, **Down**, **Left**, **Right**, **OK**. Short presses only; there is no Power key. **Auto** here is the instrument's own; the **AUTO** key of the page is the page's. |
| Instrument | **Zero calibration** (hold, see below), **Save settings**, **Reset settings** (hold), **Beep**, **Power off** (hold). |
| Instrument settings | **Brightness**, **Auto power off**, **Screen view** (in a build with the spectrum), **Active channel**, **Math** and **Math operation**, **Persistence**, **Info bars**, **Theme**, **Start screen**. |
| Firmware | Choose `firmware.bin`, then hold **Update the instrument…**. |

### Zero calibration

The converter code that stands for 0 V differs from unit to unit, from channel to channel and from range to range.
**Do this once, before you trust a DC level:**

1. Disconnect both inputs from your circuit and short each probe: its tip to its own ground clip.
2. Hold **Zero calibration** on the Instrument card (in the program: `zr confirm=yes`).
3. Wait a few seconds. The instrument measures every range of both inputs, keeps the result in its flash and puts your
   settings back. A signal on an input stops it, and what was measured before stays.

Until then the page and the program take 0 V at code 128 and say that the zero was not measured; DC levels can be far
off. In the X-Y view the instrument moves the offset of its inputs, and it reports the zero as not measured until you
leave that view. Saved data carries the zero it was taken with. The screen of the instrument is as before.

### The page and the instrument

- On connecting, the page takes the settings of the instrument and writes nothing. If yours differ, it offers to
  [restore them](../README.md#your-settings-when-you-connect).
- What you change on the instrument shows on the page (inputs, range, probe, coupling, time base, trigger, run / stop,
  generator, backlight, and Sample / Average / Peak with the own FPGA design).

### On the instrument

- While a program takes captures, meter readings or settings, the screen says **REMOTE CONTROL**, **Press any button to
  show the screen**, and the backlight is at half or lower. Nothing else is drawn.
- The first press only brings the screen back (**POWER** also does its own job). The screen then stays until the
  program has gone. Keys pressed from the page do not wake it.

## Build and install

<p align="center">
<img src="docs/f2c53t-install.svg" alt="Back up the calibration, build, open the boot loader with MENU and Power, copy firmware.bin to the drive IAP. If it does not start, hold MENU and press the reset button. The factory firmware goes back the same way." width="830">
</p>

> [!WARNING]
> **This firmware is for the 2C53T only.** Do not put it on a 2C23T, a 2C53P or another model.

> [!WARNING]
> **Back up the factory calibration first.** Each instrument has its own, and you cannot make it again. This firmware
> writes over it. Follow the [backup guide of the base firmware](https://github.com/DavidClawson/OpenScope-2C53T/blob/0850244/docs/install.md#back-up-your-factory-calibration-first).
> It uses the backup file of their release.

> [!WARNING]
> **Our changes did not run on a real instrument.** Do not trust the readings. Do not measure mains or other dangerous
> voltages with this firmware.

### 1. Build the firmware

You need the Arm GNU toolchain (`arm-none-eabi-gcc`) and `make`. Before the first build, generate the protocol code:
run `AdHocAgent AdHocScope.cs` in `../common/protocol` (it needs .NET 10). The build takes it from
`../common/protocol/AdHocScope/InC/FNIRSI2C53T` (make variable `ADHOC`). The header in `firmware/src/alloc` takes the
place of the generated one of the same name: it gives the generated code the place of a new firmware.

Build the firmware, the page and the program from the same state of the sources: their protocol changes together.

Select one of three builds:

| Command | FPGA design | Multimeter |
|:--|:--|:--|
| `make -C firmware guest-coldtrace` | FNIRSI, needs the factory file | DC volts only |
| `make -C firmware guest-coldtrace-meter` | FNIRSI, needs the factory file | All functions |
| `make -C firmware guest-ownfpga-coldtrace` | Open, from the `fpga` folder | DC volts only |

> [!WARNING]
> In the two builds with "DC volts only", the function buttons of the meter change only the label. The reading stays a DC
> voltage.

Do not use a plain `make`: that firmware does not capture signals. Do not use the option `-j`.

The FNIRSI design is not ours to publish. The script takes it out of the factory firmware of your instrument. Download the
file from the maker's page, then run:

```sh
node tools/stock-bitstream.mjs APP_2C53T_V1.2.0_251015.bin
```

The result of each build is `firmware/build/firmware.bin`. Of the three we built the third one only
(ARM GCC 15.2.1: 535,312 bytes); the other two need the factory file.

### 2. Put the firmware on the instrument

The factory bootloader stays where it is. It takes the new firmware over USB.

1. Disconnect the USB cable.
2. Hold **MENU** and tap **Power**.
3. Connect the USB cable. A drive with the name `IAP` appears.
4. On Windows, drag `firmware.bin` onto this drive.

> [!WARNING]
> On macOS and Linux, do not copy the file with the file manager: this can damage it. Use
> [iap_flash.py](https://github.com/DavidClawson/OpenScope-2C53T/blob/0850244/scripts/iap_flash.py) of the base firmware.

The protocol can also take a new firmware over the link into one of two places in the external flash, and install it
(packs `UpdateFirmware` and `InstallFirmware`). [The viewer](../README.md#update-the-firmware-from-the-page) does both
in one step: choose `firmware.bin`. The instrument checks only the size and the start of the image, so make sure that the
file is built for the 2C53T. The text shell takes one too, as
[cdc_flash.py](https://github.com/DavidClawson/OpenScope-2C53T/blob/0850244/scripts/cdc_flash.py) of the base firmware
sends it.

**To return to the factory firmware**, do the same steps with the firmware file of FNIRSI.

**If the instrument does not start**, leave the USB cable connected. Hold **MENU** and press the reset button in the
pinhole. Hold **MENU** for some more seconds. The upgrade mode of the factory bootloader comes back. A bad file does not
destroy the instrument.

> [!WARNING]
> When you change from the FNIRSI design to the open design, remove all power. Hold **Power** until "Goodbye", disconnect
> USB and wait until the screen is dark. Without this step the screen shows "Old FPGA design running".

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Rare cases and deeper recovery</b> (click to open)</summary>

An instrument that ran the factory firmware already has the 224 KB RAM setting. An instrument with the 96 KB setting needs
the ROM loader of the chip. The same loader is the last way back after a damaged bootloader. You open the case for it. See
the [install guide of the base firmware](https://github.com/DavidClawson/OpenScope-2C53T/blob/0850244/docs/install.md).

</details>

## What was checked, and what was not

| What | How |
|:--|:--|
| The build with the own FPGA design | builds on a computer |
| The two builds with the design of FNIRSI, with the present code | **not built here**: they need the factory file |
| The protocol with `adhocscope` and with the driver of the viewer | against the virtual instrument |
| The zero calibration | its storage by a host test; the volts of the page by a viewer test; the command, and `zr` of the program, against the virtual instrument |
| The viewer page with this instrument | **not tried** |
| Our changes on a real 2C53T | **not tried** |

What the base project reports of real hardware, not repeated by us: its firmware runs on real instruments, tested on one
or two of them; it is development firmware, and its author says not to rely on its readings for anything that matters.
The own FPGA design was tested on one instrument.

## Licenses and credits

- The firmware, the FPGA design and the scripts have the GPL-3.0 license, see [firmware/LICENSE](firmware/LICENSE)
  and [fpga/LICENSE](fpga/LICENSE).
- The base is [OpenScope-2C53T](https://github.com/DavidClawson/OpenScope-2C53T) by David Clawson. Thanks to maksidze and
  Stlkv for their work on the start of the FPGA.
- The AdHoc runtime library has the PolyForm Shield license. It is not compatible with GPL-3.0. You can build the firmware
  for yourself. Do not give the binary files to other people.
- The description of the FPGA chip comes from [Apicula](https://github.com/YosysHQ/apicula) (MIT).
