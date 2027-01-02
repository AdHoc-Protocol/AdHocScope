# OWON VDS3102

[AdHocScope](../README.md) · [What changed](#what-changed-from-the-factory-firmware) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

A flat box with two inputs and no screen: 100 MHz, a billion samples each second, a record of up to 10 million samples.
With the factory firmware it talks to one program of OWON on one computer. With this firmware it is an instrument of your
network: several people and programs use it at the same time, it is found by the name that you give it, it serves its own
oscilloscope screen to a browser, and the link can be encrypted.

<p align="center">
<img src="docs/device.svg" alt="A drawing of the OWON VDS3102." width="260">
</p>

> [!IMPORTANT]
> **The firmware is not in this folder**, see [Build and install](#build-and-install). What is the same for all
> instruments is in the [main README](../README.md): [the viewer](../README.md#the-viewer),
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

### All at once, not one at a time

<p align="center">
<img src="docs/vds-before-after.svg" alt="Factory firmware: two ways out, USB and the network, and only one of them on at a time. This firmware: four computers straight over the network, and at the same time one over USB. A gateway takes the instrument by USB or by the network and shares it with any number of pages." width="830">
</p>

| | Factory firmware | This firmware |
|:--|:--|:--|
| USB and network | one of the two: the network is switched off while USB is plugged in | both at the same time |
| Connected at once | one program | 5: one over USB and 4 over the network |
| Through the gateway | | any number of pages, an AI and a recorder |
| Shown in the Network folder of Windows | no | the instrument itself, and the gateway, even for an instrument on USB alone |
| Who is connected | | the page shows each, with its address and since when |
| A newcomer | | takes the settings that the instrument has; it does not overwrite the work of the others |

### Speed of the link

<p align="center">
<img src="docs/vds-speed.svg" alt="Bars of the factory firmware and this one: captures a second, reading the record, speed over the network, power on, change of the time base, switching a channel." width="830">
</p>

| What | Factory firmware | This firmware |
|:--|--:|--:|
| Captures to the computer over USB, each second ¹ | about 145 | 500 |
| The whole record memory over USB (2 × 10 million samples) | 15 s (1.3 MB/s) | 2 s (9.2 MB/s) |
| The same over the network | 40 s or more | 6.5 s (3.1 MB/s) |
| A copy of the whole 4 MB flash memory | not possible | 0.4 s over USB, 1.1 s over the network |
| A request answered over the network | 4.8 ms | 3.6 ms |

¹ 20 µs a division, both inputs, one viewer; several viewers share the link. The factory firmware gives 17 replies a
second with several captures in each.

- **Every capture reaches the computer** as soon as it is taken: up to **1000 a second** over USB at 20 ns a division
  with one input, **400** over the network, **290** encrypted.
- **The live signal goes on** while the memory is read out.
- **A new firmware goes in** in 4 s over USB and 5 s over the network, the page of the instrument in 7 s.

### Faster to answer

| What | Factory firmware | This firmware |
|:--|--:|--:|
| Power on to ready | 4.1 s | 1.35 s |
| &nbsp;&nbsp;of that, loading the FPGA | 1.34 s | 0.65 s |
| &nbsp;&nbsp;of that, the talk with the protection chip | 0.85 s | 0.13 s |
| Change the time per division | 94 ms (165 ms across 250 MS/s) | 1–4 ms |
| Turn a channel on or off | 140 ms | 5–8 ms |
| Change the volts per division | 48 ms | 0–3 ms |
| Move the zero level | 18 ms | ~1 ms |
| An input relay settling | 65 ms | 10 ms |
| Save the settings | 0.33 s | 0.14 s |
| Skip to the end of a full 10M-sample record | 13.7 s | 2.4 s |
| Wait states to read a sample from the FPGA | 31 | 2 |

The factory column of the two tables: the link over USB was measured on the instrument with the factory firmware; the
rest, with its own code for those parts, before each of them was rewritten.

### Accuracy

- **Self calibration** takes 3 minutes. After it the zero stayed within **0.03 of a division** on all 11 ranges of both
  inputs; with the calibration that the instrument had before, it was off by up to 0.23 of a division.
- **Frequency counter:** 1000 Hz reads 1000 Hz, not 1014.7.

### On the network

| What | Factory firmware | This firmware |
|:--|:--|:--|
| Plug in the USB cable | OWON's program on the computer | a drive appears; a double click on it opens the oscilloscope |
| Found in the network | an address that you set by hand | in the Network folder of Windows, by a name that you give it |
| Address | by hand only | by hand or from DHCP; also `owon-vds3102-<serial>.local` |
| A page of its own | none | the whole oscilloscope screen in a browser, on a phone too |
| WebSocket | none | yes, the same stream as its TCP port |
| Encryption | none | on request, keys made with one key press |
| An AI | none | through the gateway |

Each of these is shown in [Connect](#connect).

### New in the instrument

- **Runt, window and dropout triggers**, besides edge, pulse, slope and video.
- **History of captures**: several hundred of the last ones stay in the instrument (2.3 MB of its memory), and you step
  back through them.
- **Mask test** in the instrument: every capture is tested against the limits, at no cost in speed.
- **Zoom**: up to 4 parts of the record in full resolution, together with the whole. With a 10M record at 200 µs a
  division it still gives 19 captures a second with all four.
- **High resolution**: more than 8 bits, by averaging neighbouring samples.
- **A square wave** out of the sync connector, 0.1 Hz to 50 kHz, 3.3 V, with duty.

### Updates and safety

- **Two firmwares side by side.** OWON's stays in the instrument; you start either one from the flasher page.
- **A newer version goes in with the case closed**, from the page, over USB or an encrypted network. It is checked whole
  before a byte of the old one is written over.
- **After a hang it restarts by itself** and keeps a report of what happened; no more than 3 times in a row.
- **Self calibration stops** when the inputs carry a signal, and the old calibration stays.

### Faults of the factory firmware, fixed

- The frequency counter could read wrong.
- The sync connector saved as an output came up as an input after power on.
- The spectrum named a wrong sample rate on some time bases.
- The first capture after a change of the time base was triggered with the numbers of the old one.
- The network link hung until a restart when the settings were asked for before the first capture.
- One short network frame could bring the network down.
- The network could go deaf for good, and its MAC address was not one of a single device.
- A request over USB could be lost.
- Self calibration stored tables counted from clipped samples when the inputs carried noise or a signal.

## Connect

The instrument has a USB socket and a network port, and both work at the same time: one connection over USB and up to
four over the network. Every way here needs our firmware, see [Build and install](#build-and-install).

<p align="center">
<img src="docs/vds-connect.svg" alt="The ways to connect: plug in USB and double-click the drive that appears; the gateway on the USB computer; the page of the instrument over the network; the gateway over the network; a program of your own." width="830">
</p>

| You want | Take |
|:--|:--|
| Plug it in and look | [the drive](#over-usb-plug-it-in) |
| No cable to your computer, or a phone | [the page of the instrument](#over-the-network-the-page-of-the-instrument) |
| Several people, an AI or a recorder | [the gateway](#through-the-gateway) |
| A link that others can not read | [encryption](#encryption) |
| Code of your own | [a program of your own](#a-program-of-your-own) |

### Over USB: plug it in

**1.** Plug the cable in. A CD drive with the picture of an oscilloscope appears in **This PC**. There is nothing to
install, also on a computer that has never seen the instrument.

<p align="center">
<img src="docs/vds-win-drive.png" alt="This PC of Windows: CD Drive OWON VDS3102 powered by AdHoc." width="262">
</p>

**2.** Double-click the drive. The page opens in your browser, out of the instrument itself. Press **USB** and choose the
instrument.

<p align="center">
<img src="docs/vds-drive-page.png" alt="The page opened from the drive: the keys USB, Gateway, Demo and Open, with OWON VDS3102 chosen." width="830">
</p>

- The screen needs **Chrome or Edge** ( WebUSB ). The [viewer](../viewer/README.md) opened by hand does the same.
- The drive holds the page that is [written into the instrument](#what-the-pages-of-the-instrument-need). The firmware of
  2027-01-01 or newer has the drive.
- The running firmware is USB `5345:3102`. The boot loader and the factory firmware are `5345:1234`, where the flasher
  page of [Build and install](#build-and-install) needs WinUSB installed with [Zadig](https://zadig.akeo.ie); that driver
  does not touch the drive. Older firmware of ours is `5345:1234` too, and everything accepts it.

### Over the network: the page of the instrument

The instrument serves the oscilloscope screen to any browser, with nothing to install. Windows lists it in the
**Network** folder: a double click opens the page. Or type `owon-vds3102-<serial>.local`, or its address.

<p align="center">
<img src="docs/vds-win-network.png" alt="The Network folder of Windows: the instrument, its USB Gateway and its Gateway over the network, both gateways with a router icon, all three with the number and the name of the instrument." width="830">
</p>

The first entry is the instrument. The two with the router icon are
[gateways](../README.md#the-gateway-and-the-recorder): one has it by USB, the other over the network.

Set it up once, over USB: **System** → **Network · WebSocket**.

<p align="center">
<img src="docs/vds-card-network.png" alt="The card Network and WebSocket: the name in the network, Web server, DHCP, address, mask, gateway, port, MAC address, and who else is connected." width="320">
</p>

- **Name in the network** is yours to give. The lists of the network show it at once, and the instrument keeps it.
- **Web server** switches on the page, the entry in the Network folder and WebSocket.
- **Address from the DHCP server**, or an address of your own; from the factory it is `192.168.1.60`, port 3000. A new
  address works after a restart of the instrument.
- The card also shows **who else is connected**, and since when.

<p align="center">
<img src="docs/vds-network.svg" alt="Name the instrument, see it in the Network folder of Windows and open it with a double click, or type its name into a browser. The gateway is listed there too." width="830">
</p>

### What the pages of the instrument need

The drive and the page over the network show the viewer page that is written into the instrument ( `tools/web_page.py`
packs it, the card **Firmware** or the tool writes it ). The file of the page is not published yet; without it the drive
says how to write one, and the network ways are the gateway and a program of your own.

### Through the gateway

[The gateway](../README.md#the-gateway-and-the-recorder) works with this instrument as with every other: it shares it,
shows itself in the **Network** folder and gives [an AI its access](../README.md#let-an-ai-use-it). What is particular
here:

```
adhocscope gw device=vds3102 page=<dist/web/index.html>            the instrument on USB
adhocscope gw device=<address>:<port> page=<dist/web/index.html>   the instrument in the network
```

- The gateway takes one place at the instrument: the one over USB, or one of the four of the network.
- With the instrument on USB alone it needs no network cable, no **Web server** and no page written into it.
- The page of the instrument itself has the key **Open AI settings** when a gateway runs on the same computer as the
  browser.

> [!WARNING]
> Through the gateway everyone in your network can control the instrument, with no password:
> [what is refused and how to close it](../README.md#the-gateway-and-the-recorder).

### Encryption

Off at first. **System** → **Encryption and key** → **Turn encryption on**: the keys make themselves, there is nothing to
type.

<p align="center">
<img src="docs/vds-card-encryption.png" alt="The card Encryption and key: the link is not encrypted; keys to turn encryption on, export the key and import a key." width="320">
</p>

<p align="center">
<img src="docs/vds-keys.svg" alt="Make the keys over USB, keep the key file, and from then on only its holder gets in over the network." width="830">
</p>

- From then on only the holder of the key file gets in over the network, by TCP and by WebSocket.
- **USB needs no key**: it is the way back when the file is lost.

### A program of your own

The instrument speaks the [AdHoc protocol](../common/protocol/) over all three links, the same bytes on each:

| Link | Where |
|:--|:--|
| USB | `5345:3102`, the vendor interface |
| TCP | the address and port of the card **Network** |
| WebSocket | `ws://<address>/i`, with **Web server** on; a page of a foreign web site is refused |

## Inside and specifications

<p align="center">
<img src="docs/vds-inside.svg" alt="Each input goes through its input stage to the converter and the FPGA; the processor with the firmware talks over USB and the network; the sync connector is an input or an output." width="830">
</p>

| Item | Value |
|:--|:--|
| Processor | Samsung S3C2416 (ARM926EJ-S) and a Xilinx Spartan-6 FPGA |
| Converter | TI ADC08D500, 8 bits |
| Analog channels | 2, with DC, AC or ground coupling and a 20 MHz limit |
| Sample rate | 1 GS/s with one channel, 500 MS/s with two |
| Bandwidth | 100 MHz |
| Record | 1k, 10k, 100k, 1M or 10M samples |
| Time per division | 2 ns to 100 s, 20 divisions |
| Volts per division | 2 mV to 5 V |
| Input | 1 MΩ with 10 pF |
| Connections | USB 2.0 and a network port |

The bandwidth, the rates, the record, the ranges and the input are the maker's data. The parts were read from the board.

## Functions on this instrument

- Two inputs, `ch1` `ch2`. A 3.3 V square wave out of the sync connector (0.1 Hz to 50 kHz, duty). No logic lines, no
  sine generator, no multimeter. No stream: no stream view, no **Compare with a reference** and no **Catch words**.
- The frequency counter of the instrument.
- Triggers by edge, pulse width, slope and video, from an input or from the external trigger connector, or from the two
  inputs in turn (**Alternate trigger**), with holdoff, noise reject and a tolerance of the times; runt, window and
  dropout triggers on `ch1` or `ch2`.
- **Read the record memory** stops the acquisition and takes the whole record; **Save data** keeps it. Parts of the
  record in full detail, a history of captures, a mask (pass/fail) test, high resolution.
- In **System**: the settings that only this instrument has (record length, averages, invert, the 20 MHz limit, the
  connector of the synchronization, pass/fail and more), its **Network** address and encryption keys, a firmware
  update, **Self calibration** and **Restore factory calibration**.
- A capture denser than the screen comes as pairs of the lowest and the highest sample, so a short spike stays visible.
- The [`adhocscope`](../common/tool/) tool works with it: the gateway, the recorder and the commands for an AI. It has
  been used on a real instrument, through the gateway over the network.

The description has more packs than the page sends: the factory adjustment, the calibration tables and the calibration
script, a copy of the flash memory and a restart into the boot loader.

> [!WARNING]
> **Self calibration** and **Restore factory calibration** change the calibration of your instrument. Before a self
> calibration take the probes off the inputs, or short each to its own ground: it stops when the inputs carry a signal.

## Controls on this instrument

What every instrument has is in [Controls and gestures](../README.md#controls-and-gestures). The instrument has no screen
and no setting keys: what another viewer, the tool or an AI changes shows on the page.

**Inputs and time.** 2 mV to 5 V a division (probe ×1, ×10, ×100, ×1000), DC, AC or GND, 2 ns to 100 s a division, a
screen of 20 × 10 divisions. The views are Y-T and XY.

| Card | Only here |
|:--|:--|
| Vertical | **Voltage at the middle**, typed: ±1 V at the input up to 100 mV a division, ±50 V above. The instrument takes what its offset reaches and shows that |
| Horizontal | **Delay**, typed: the trigger can stand far off the screen. Sample, Average (of as many captures as **Averages** says) or Peak |
| Horizontal | **History of captures**: **Keep the captures**, then the slider, **Older capture** and **Newer capture**. Looking at one stops the acquisition; **Back to the live signal** goes on |
| Trigger | Edge, Video, Slope, Pulse, Runt, Window, Dropout; **Force**; the source **EXT** |

| Trigger | Its settings on the card | Marks on the screen |
|:--|:--|:--|
| Edge | rising or falling | level `T` |
| Pulse | **Pulse condition** (`+` or `−`, longer, equal, shorter), **Pulse width**, **Time tolerance, %** | level `T` |
| Slope | **Slope condition**, **Slope time**, **Time tolerance, %**, the two thresholds | `H`, `L` |
| Video | **Video standard**, **Video sync**, **Video line** (for Line number) | |
| Runt | the two thresholds; the slope keys choose the polarity | `H`, `L` |
| Window | **Window trigger on** (leaving or entering the band), the two thresholds | `H`, `L` |
| Dropout | **Dropout side**, **Dropout time** | level `T` |

Drag `H` or `L`, or type **Upper threshold** and **Lower threshold**; the level knob moves both and keeps their distance.
Runt, Window and Dropout wait as in Normal mode: no trigger, no picture. With **EXT** the trigger is an edge, there is no
level to set, and the sync connector is the input.

<p align="center">
<img src="docs/vds-triggers.svg" alt="The runt, window and dropout triggers, each on a picture of a signal." width="830">
</p>

**Tools.**

- **Generator**: **OUTPUT**, the frequency digit by digit (0.1 Hz to 50 kHz) and **Duty**; 3.3 V, out of the sync
  connector, which the instrument sets to Pass/Fail for it. It does not switch on while **EXT** is the trigger source.
- **Frequency response** works with that square wave, up to 50 kHz.
- **Frequency counter**: a line for `CH1` and one for `CH2`.
- **Mask test**: **Above and below**, **Left and right**, **Make from the screen**, **Test every record**, **Stop on a
  failure**, **Clear**.

**System.**

| Where | What |
|:--|:--|
| Instrument | **Auto set in the instrument** (the **AUTO** key of the screen is the page's own search), **Read the record memory**, **Save settings** (they survive power off), **Self calibration** and **Restore factory calibration** (held), **Restart** (held) |
| Instrument settings | **Record length** 1k to 10M, **Averages**, **Envelope**, **High resolution**, invert and **20 MHz limit** of each input, **Alternate trigger**, **Auto noise reject** (the page sets **Noise reject** from the swing of the signal; moving the slider switches it off), **Holdoff**, **FFT sampling**, **Sync connector** (Trigger input, Trigger output, Pass/Fail), **Pass/Fail output** |
| Other cards | **Network · WebSocket**, **Encryption and key**, **AI access** (also the **AI** key of the top line), **Firmware**, **Diagnostics report**, **Copies from the instrument** (flash, calibration), **Factory adjustment** |

Detailed zoom windows: the instrument sends up to four parts of the record in full resolution.

**On connect** ( see [Your settings when you connect](../README.md#your-settings-when-you-connect) ). This instrument
puts your settings back by itself when nobody else is connected, and a stopped capture stays stopped. It asks instead
with another client, or through the gateway after something was set since the instrument started.

## Build and install

The instrument comes with the firmware of OWON, which does not speak AdHoc. Ours is layered over that firmware, so it is
not in this folder: you get it built and sealed to your one instrument from
**[VDS3102.unirail.org](https://VDS3102.unirail.org)**, the only place it comes from.

> [!WARNING]
> Installing our boot loader overwrites the factory one. It is a one-time step, at your own risk: the instrument may stop
> working, and nobody can undo that for you.

The flasher installs the boot loader only on the board version **V3.3** and writes nothing on another.

<p align="center">
<img src="docs/vds-firmware.svg" alt="Download the flasher page, install the boot loader once, get the firmware for your fingerprint, flash it; both firmwares stay in the instrument." width="830">
</p>

- The flasher page is one file that runs in your own browser (Chrome or Edge, over WebUSB). Nothing of your instrument is
  uploaded anywhere; only the fingerprint, which you paste into the site yourself.
- **Back to the factory firmware:** **Load** under **First firmware**, no flashing needed. **Load** under **Second
  firmware** starts ours again.
- **A newer version** goes in with the case closed: by the flasher page, the card **Firmware** or the tool.
  Over the network only with keys that were made over USB.
- The constant `FACTORY_CALIBRATION` of the description is empty. A calibration belongs to one unit alone: it stays in
  your instrument.

## What was checked

On one instrument, over USB and over the network: the settings are written and read back; the edge, pulse and slope
triggers, a single shot, auto set, the roll of the slow time bases, a change of the network address and port, saving
the settings, the self calibration, the pass/fail and trigger outputs of the sync connector, and the mask test. The page
was used with the instrument through the gateway, over the network also with encryption on and `key=FILE`.

Not checked: the factory functions, the video trigger with a video signal, the instrument's page on a telephone.

## Licenses and credits

- The names OWON and VDS3102 belong to their maker. Nothing of the maker's firmware or programs is in this folder.
- The **picture** is a drawing made for this project.
- The AdHoc runtime library has the PolyForm Shield license. The repository does not contain it or the generated code.
