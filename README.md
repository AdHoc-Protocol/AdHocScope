# AdHocScope

Small oscilloscopes are wonderful machines, and many of them deserve better firmware than they get. AdHocScope gives
13 of them, from a pocket instrument to a bare board for the price of a coffee, a new way to talk to the outside world.

All of this runs on [AdHoc](https://github.com/AdHoc-Protocol/AdHoc-protocol), one protocol that carries the data, the
settings and the files, and that feels at home both on a chip with 20 KB of RAM and on a large computer.

### ▶ [Play with the viewer in your browser](https://adhoc-protocol.github.io/AdHocScope/)

No instrument needed: the live demo runs a simulated one inside the page.

> [!IMPORTANT]
> **All instruments are described in one file,** [AdHocScope.cs](common/protocol/AdHocScope.cs)
> ([about it](common/protocol/README.md)), with one data file for all of them.
>
> The firmware of 12 of them is here and builds; that of the [OWON VDS3102](VDS3102/) is not, its page says why. The
> STM32G431, the STM32G474, the STM32F103, the DSO-510 and the VDS3102 work with the one [viewer](viewer/README.md) on
> real hardware; the other 8 were checked only on a computer. The AI tool has a driver for every instrument; live, it was
> checked on the VDS3102, the DSO-510 and the STM32G431 ( the folder of each instrument says what was checked ).

This page holds everything that is the same for all instruments. The README in the folder of an instrument holds what is
true only for that instrument.

## Contents

- [Meet the instruments](#meet-the-instruments)
- [Save money: buy a broken one](#save-money-buy-a-broken-one)
- [Why AdHoc](#why-adhoc)
- [The viewer](#the-viewer)
- [Controls and gestures](#controls-and-gestures)
- [Download and run](#download-and-run)
- [Connect an instrument](#connect-an-instrument)
- [The gateway and the recorder](#the-gateway-and-the-recorder)
- [Let an AI use it](#let-an-ai-use-it), also [from a chat in a browser](#a-chat-in-a-browser)
- [Every processing function](#every-processing-function)
- [Extend the protocol](#extend-the-protocol)
- [Repository](#repository)
- [Get the code and build](#get-the-code-and-build)
- [Licenses](#licenses)

## Meet the instruments

Some of them may already be lying on your desk. Click a picture to open its folder. They stand in the
order of the sampling rate that the firmware here reaches, from the most modest to the fastest.

<table>
<tr>
<td align="center" valign="top" width="25%">
<a href="DSO150/"><img src="DSO150/docs/device.svg" alt="The DSO150" width="180"></a><br>
<a href="DSO150/"><b>DSO150</b></a><br>
The famous build-it-yourself kit.<br>
<sub>5 MS/s, 1 channel</sub><br>
<sub><a href="https://jyetech.com/dso-150-shell-oscilloscope/">maker's page</a></sub>
</td>
<td align="center" valign="top" width="25%">
<a href="STM32F103/"><img src="STM32F103/docs/device.svg" alt="The STM32F103 Blue Pill" width="180"></a><br>
<a href="STM32F103/"><b>STM32F103 Blue Pill</b></a><br>
A board for the price of a coffee becomes a scope with 8 logic inputs.<br>
<sub>9 MS/s, 2 analog and 8 digital inputs</sub><br>
<sub><a href="https://www.st.com/en/microcontrollers-microprocessors/stm32f103c8.html">the chip at ST</a></sub><br>
✅ <i>tried on real hardware</i>
</td>
<td align="center" valign="top" width="25%">
<a href="DSO-TC3/"><img src="DSO-TC3/docs/device.svg" alt="The FNIRSI DSO-TC3" width="180"></a><br>
<a href="DSO-TC3/"><b>FNIRSI DSO-TC3</b></a><br>
Scope, generator and component tester in a small blue box.<br>
<sub>10 MS/s, 1 channel</sub><br>
<sub><a href="https://www.fnirsi.com/products/dso-tc3">maker's page</a></sub>
</td>
<td align="center" valign="top" width="25%">
<a href="STM32G431/"><img src="STM32G431/docs/device.svg" alt="The STM32G431" width="180"></a><br>
<a href="STM32G431/"><b>STM32G431</b></a><br>
The smaller sister of the STM32G474: two converters, 16 analog inputs, the same page.<br>
<sub>10 MS/s overclocked, 16 analog inputs</sub><br>
<sub><a href="https://www.st.com/en/microcontrollers-microprocessors/stm32g431cb.html">the chip at ST</a></sub><br>
✅ <i>tried on real hardware</i>
</td>
</tr>
<tr>
<td align="center" valign="top" width="25%">
<a href="STM32G474/"><img src="STM32G474/docs/device.svg" alt="The STM32G474" width="180"></a><br>
<a href="STM32G474/"><b>STM32G474</b></a><br>
A bare board with 19 analog inputs and 16 digital lines. A second firmware is a transistor tester: it needs probes that you solder, and it never measured a real part.<br>
<sub>10 MS/s, 19 analog inputs</sub><br>
<sub><a href="https://github.com/WeActStudio/WeActStudio.STM32G474CoreBoard">the board at WeAct</a></sub><br>
✅ <i>tried on real hardware</i>
</td>
<td align="center" valign="top" width="25%">
<a href="DSO-510/"><img src="DSO-510/docs/device.svg" alt="The FNIRSI DSO-510" width="180"></a><br>
<a href="DSO-510/"><b>FNIRSI DSO-510</b></a><br>
The pocket scope where it all began. One channel and a signal generator.<br>
<sub>48 MS/s, 1 channel</sub><br>
<sub><a href="https://www.fnirsi.com/products/dso-510">maker's page</a></sub><br>
✅ <i>tried on real hardware</i>
</td>
<td align="center" valign="top" width="25%">
<a href="FNIRSI-2C23T/"><img src="FNIRSI-2C23T/docs/device.svg" alt="The FNIRSI 2C23T" width="180"></a><br>
<a href="FNIRSI-2C23T/"><b>FNIRSI 2C23T</b></a><br>
Scope, generator and multimeter in one hand.<br>
<sub>50 MS/s, 2 channels (40 on HW4.0)</sub><br>
<sub><a href="https://www.fnirsi.com/products/2c23t">maker's page</a></sub>
</td>
<td align="center" valign="top" width="25%">
<a href="5012H/"><img src="5012H/docs/device.svg" alt="The FNIRSI 5012H" width="180"></a><br>
<a href="5012H/"><b>FNIRSI 5012H</b></a><br>
A yellow pocket scope that keeps 128K samples. It needs a new chip.<br>
<sub>125 MS/s, 1 channel</sub><br>
<sub><a href="https://www.fnirsi.com/products/5012h">maker's page</a></sub>
</td>
</tr>
<tr>
<td align="center" valign="top" width="25%">
<a href="FNIRSI-2C53T/"><img src="FNIRSI-2C53T/docs/device.svg" alt="The FNIRSI 2C53T" width="180"></a><br>
<a href="FNIRSI-2C53T/"><b>FNIRSI 2C53T</b></a><br>
The bigger relative. It takes new firmware over the cable.<br>
<sub>125 MS/s, 2 channels</sub><br>
<sub><a href="https://www.fnirsi.com/products/2c53t">maker's page</a></sub>
</td>
<td align="center" valign="top" width="25%">
<a href="FNIRSI-1013D/"><img src="FNIRSI-1013D/docs/device.svg" alt="The FNIRSI 1013D" width="180"></a><br>
<a href="FNIRSI-1013D/"><b>FNIRSI 1013D</b></a><br>
A tablet with two channels and 200 million samples each second.<br>
<sub>200 MS/s, 2 channels</sub><br>
<sub><a href="https://www.fnirsi.com/products/1013d">maker's page</a></sub>
</td>
<td align="center" valign="top" width="25%">
<a href="Hantek-2xx2/"><img src="Hantek-2xx2/docs/device.svg" alt="The Hantek 2D72" width="180"></a><br>
<a href="Hantek-2xx2/"><b>Hantek 2D72</b></a><br>
New firmware in Rust for the whole 2C42 to 2D72 family.<br>
<sub>200 MS/s on one channel (250 over the ADC rating)</sub><br>
<sub><a href="https://www.hantek.com/products/detail/13174">maker's page</a></sub>
</td>
<td align="center" valign="top" width="25%">
<a href="ZT703S/"><img src="ZT703S/docs/device.svg" alt="The ZOYI ZT703S" width="180"></a><br>
<a href="ZT703S/"><b>ZOYI ZT703S, ZT706S</b></a><br>
A multimeter that is also a scope, with Wi-Fi after you solder a module.<br>
<sub>280 MS/s on one channel, 140 on two</sub><br>
<sub><a href="https://zotektools.com/?lm1%2F37.html=">maker's page</a></sub>
</td>
</tr>
<tr>
<td align="center" valign="top" width="25%">
<a href="VDS3102/"><img src="VDS3102/docs/device.svg" alt="The OWON VDS3102" width="180"></a><br>
<a href="VDS3102/"><b>OWON VDS3102</b></a><br>
A box with no screen: two inputs, USB and a network port.<br>
With our firmware: 5 users at once, found in the network by its name, its own web page, encryption.<br>
<sub>1 GS/s on one channel, 500 MS/s on two</sub><br>
<sub><a href="https://www.owon.com.hk/">maker's page</a></sub><br>
✅ <i>tried on real hardware</i>
</td>
<td align="center" valign="middle" width="25%">
<h3>Yours?</h3>
Describe it in one C# file.<br>
<a href="#extend-the-protocol">Extend the protocol</a>
</td>
</tr>
</table>

<sub>The pictures are pencil drawings of the instruments. See [picture credits](docs/PHOTOS.md).</sub>

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Inputs of each instrument</b> (click to open)</summary>

| Instrument | Inputs and tools | Ran on a real device |
|:--|:--|:--|
| [DSO150](DSO150/) | 1 channel | not yet |
| [STM32F103](STM32F103/) (Blue Pill) | 2 analog, 8 digital, generator | yes |
| [FNIRSI DSO-TC3](DSO-TC3/) | 1 channel, generator, component tester | not yet |
| [STM32G431](STM32G431/) | 16 analog, 16 digital, 2 generators | yes, by a test over USB |
| [STM32G474](STM32G474/) | 19 analog, 16 digital, 2 generators | yes |
| [FNIRSI DSO-510](DSO-510/) | 1 channel, generator | yes |
| [FNIRSI 2C23T](FNIRSI-2C23T/) | 2 channels, generator, multimeter | not yet |
| [FNIRSI 5012H](5012H/) | 1 channel | not yet |
| [FNIRSI 2C53T](FNIRSI-2C53T/) | 2 channels, generator, multimeter | not yet |
| [FNIRSI 1013D](FNIRSI-1013D/) | Tablet, 2 channels, 200 MS/s | not yet |
| [Hantek 2C42 to 2D72](Hantek-2xx2/) | 2 channels, generator on 2D models, multimeter | not yet |
| [ZT703S, ZT706S](ZT703S/) | 2 channels, generator, multimeter | not yet |
| [OWON VDS3102](VDS3102/) | 2 channels, external trigger, counter | yes |

</details>

> [!WARNING]
> Eight instruments never ran on a real device. A new firmware can make a real instrument unusable.
> Read the README of your instrument, and keep a way back to the factory firmware.

## Save money: buy a broken one

This project is good news if you want to save money. With the new firmware you see the signal and set the instrument
on the page, on your computer or phone. So a unit with a cracked case or a broken screen, which often sells for much
less, can still serve you: what you need of it is what is inside.

| Instrument | Broken screen | What must still work |
|:--|:--|:--|
| [OWON VDS3102](VDS3102/) | it has none | No key is needed at all. The board version must be V3.3, with its factory firmware |
| [FNIRSI DSO-510](DSO-510/) | should be fine | **Power** and the wheel |
| [FNIRSI 2C23T](FNIRSI-2C23T/) | should be fine | **Power** and **MENU**. Learn the hardware version from the seller: a dead screen cannot tell you |
| [Hantek 2C42 to 2D72](Hantek-2xx2/) | should be fine | **Power** and **F1** |
| [FNIRSI 5012H](5012H/) | should be fine | The power switch and **F2**. Its microcontroller is replaced in any case |
| [DSO150](DSO150/) | should be fine | The GND / DC / AC switch. No key is needed to write the firmware |
| [ZT703S, ZT706S](ZT703S/) | better not | Installing goes through menus on the screen |
| [FNIRSI DSO-TC3](DSO-TC3/) | better not | The screen shows when it is ready to be written |
| [FNIRSI 2C53T](FNIRSI-2C53T/) | no | Saving its factory calibration needs the screen. Also **MENU** and **Power** |
| [FNIRSI 1013D](FNIRSI-1013D/) | no | The touch screen: it is the only control on the instrument, and calibration needs it |

The bare boards (STM32F103, G431, G474) have no screen and no case to begin with.

Before you buy:

- **The electronics and the battery must be healthy.** Without a screen you may learn that only after you wrote the
  firmware.
- **A key that is stuck is worse than a key that is dead.** A crushed case can hold a key down, and then the instrument
  may not start. A broken key can be repaired: solder a new switch.
- **A broken case is a danger** where it bares the battery or live contacts. Never measure high voltage with a damaged
  instrument.
- **We have not tried this on a damaged unit.** The table comes from reading the firmware and the instructions. Read
  "Build and install" of your model first.

## Why AdHoc

Every oscilloscope project starts the same innocent way, with a few text commands. Then somebody needs the waveform, and
a binary packet appears, with its own parser on each side. Captures go to CSV. Settings go to JSON. A web page wants a
web server with an API of its own. A year later one new setting means changes in five places, and nobody dares to touch
them.

AdHocScope could never have grown that way. It has 13 instruments, firmware in C and in Rust, web pages in TypeScript,
gateways, client libraries, files and settings. Writing all those parsers by hand, and keeping them in step, is more
work than the instruments themselves.

So the data is described only once, and AdHoc writes the code for every side.

| Task | The usual way | With one AdHoc description |
|:--|:--|:--|
| Commands | Text commands and a parser on each side | Typed packs. AdHoc writes both sides. |
| A new setting | Change the firmware, the parser, the client and the documents | Add a field, generate, use it |
| Capture files | CSV text | The same packs as on the wire |
| Settings | A JSON file and a JSON library | The same packs |
| Encryption | A separate layer | One line in the description |
| Web page and data | A web server and a separate API | One port, one line in the description |
| A client in another language | Write it by hand | Add the language to the description |

### One format for everything

The bytes of a pack are the same on each connection and in a file. Commands and data between an instrument and the
viewer, and the data files (`.adh`), are the same packs. What an instrument can do is written in the same description,
as constants that only the viewer gets: the instrument itself keeps none of them.

A session starts with one byte from the instrument that names its link (`ViewerPort` of the description). The packs
follow it one after another, with nothing around them: AdHoc can put every pack in a frame with a checksum, and we took
that out of every link after measuring [what it costs](docs/framing.md). The gateway reads the packs with the generated
receivers, so it knows where each one ends, and forwards their bytes untouched.

## The viewer

One [viewer](viewer/README.md) for all instruments: a web page in one file. It learns which instrument it talks to from
the link that the instrument chose, and takes what the instrument can do from the constants of the description
([instrument.ts](common/typescript/core/instrument.ts)). Its charts are drawn by
[AdHoc-uPlot](https://github.com/AdHoc-Protocol/AdHoc-uPlot), our chart library for live and very large time series.

It reaches an instrument over the gateway, over WebUSB or over a serial port. It has a driver for every instrument.
Apart from the five on real hardware, the drivers were checked against virtual instruments only.

Every instrument gets the same window for what it has, in the same words. A part that the instrument does not have is
not shown.

| Part of the page | What it does |
|:--|:--|
| The screen | The traces and the logic lines; cursors with Δt, 1/Δt and ΔV; a kept reference trace; a spectrum (Hann window, dB of 1 V); zoom and move with the mouse or the fingers; zoom windows: parts between two numbered lines, each shown larger in a window of its own - on a computer a window of the browser - several at once; the highest and the lowest voltage of what is seen marked at the right edge; a crosshair under the mouse with the time and the voltages there |
| Persistence | An afterglow of the captures that came, off or 0.5 s, 2 s, 10 s or for good: the more of them passed a point, the brighter it is, so a rare glitch stays faint but seen ([how](#persistence)) |
| Math trace | An [expression over the inputs](#filters-and-math) drawn over the capture with a pen and a scale of its own: `ch1 − ch2`, `ch1 + ch2`, `ch1 × ch2`, low pass, high pass, slope, integral or your own; frequency, peak to peak, maximum, minimum, average, RMS; its spectrum |
| XY view | An input, the math trace or an expression against another on equal divisions, with persistence (0.5 s, 2 s or for good); with one input, the signal against itself a quarter period later |
| Run, Single, Auto set | Start and stop, one shot, find the range and the time base for what is on the input |
| Vertical | Which analog inputs and lines are taken; volts per division, position, coupling, probe factor, smoothing, the colour of the beam; the threshold of a logic line made from an analog input |
| Horizontal | Time per division, position, acquisition mode, Y-T, roll or XY; the stream view; segments and averaging, a history of captures on instruments that have them |
| Stream view | The samples without gaps in a window from 0.1 s to 60 s or all of it: live, record, save, and a count of lost samples |
| Trigger | Source, type, level, 50 %, edge, Force, mode |
| Zone trigger | Rectangles drawn on the screen that the signal of a channel must or must not pass through: only a capture that satisfies all of them is shown ([how](#zone-trigger)) |
| Generator | Shape, one period drawn by hand, amplitude, duty, middle level, frequency; one block for each generator |
| Measurements | Twenty values for every input that is taken, each in the colour of its trace, three of them under the screen: frequency, period, duty and width of both signs, rise and fall time ( 10 to 90 %, a dash where the edge is quicker than two samples ), maximum, minimum, peak to peak, amplitude, top, base, overshoot, preshoot, RMS, average, and the delay from the first input to each of the others on rising and falling edges ( positive: the other one is later ); a voltmeter with large digits for a steady voltage |
| Multimeter and counter | On instruments that have them: the meter functions and the hardware frequency counter |
| Save and open | Open a `.adh` file (through the gateway a long one shows in time: a strip of the whole and a window that you move; the program reads it), save the data, save a PNG, step through the captures; through the gateway: record to disk, the list of recordings, **Show to AI** |
| Tools | Probe mode, voice control, signal decoder, analysis, compare with a reference, voltage watchdog, long recorder, frequency response, demo signals, what an AI can do |
| AI | The key in the top line: access for [a chat in a browser](#a-chat-in-a-browser), set up on the page of the gateway's computer |
| System | Language of the page and of the voice (13 languages); how dates and times are written (24 or 12 hours, the order of day, month and year); the network and its encryption key, where the instrument has them; AI access; the settings of this viewer as a file; the front end, the wired pins, restart; and the instrument's own parts, below |

The instrument's own parts, where it has them: its keys, the picture of its screen, the files on its drive, its commands
(zero calibration, save and reset of the settings, beep, power off, set the clock), its own settings, a diagnostics
report and a [firmware update](#update-the-firmware-from-the-page).

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>The tools of the page</b> (click to open)</summary>

- **Signal** says what is on the line (steady, UART, 1-Wire, NEC, square, PWM, servo, digital, sine, triangle,
  sawtooth and others), checks a serial line (levels, speed, format, edges, noise), finds the bus on several lines by
  itself and reads it as one of [26 protocols](#buses-and-protocols). **Catch words** takes every word off the stream.
- **Analysis** (needs the gateway) runs any command of the program - the [analyses](#analyses-of-a-signal), the
  [bus decoders](#buses-and-protocols), the car checks, math - on the screen, on the instrument, on a recording or on the
  open file: its report, its places over the trace, its pictures and files. A source may be a
  [filter or math expression](#filters-and-math). **On every capture** runs it again on each new one. The page only
  shows: the counting is the program's.
- **Compare with a reference** records the pulses and levels of a point on a board that works, and lights the
  differences on the board that does not. The records stay in the browser and save as `.adh`. It needs the stream.
- **Mask test** ( where the instrument checks its records itself ): limits made around the trace on the screen; the
  count of records tested and failed, and a stop on a failure.
- **Voltage watchdog** calls out with a tone, a buzz and a message when the voltage leaves the limits.
- **Long recorder** keeps the lowest, mean and highest value of each interval, from 1 s to 5 minutes, for hours, and
  draws them.
- **Frequency response** (Bode) drives a circuit with a square wave of one frequency after another and shows gain and
  -3 dB. A reference sweep takes the generator and the cable out. It needs a generator.
- **Probe mode**: touch a point. The page sets itself, writes large what is there, says it aloud, and keeps it after
  the probe is away.
- **Voice control** in Chrome, Edge and Safari, in the 13 languages: run, stop, auto, bigger, smaller, what is this,
  record a reference, compare and more. **Hints on controls** show the words.

</details>

How to work it with a mouse, fingers and keys: [Controls and gestures](#controls-and-gestures). A zoomed part is shown
with as many samples as the capture has, and by an instrument that can cut them out of its record ( the VDS3102, four
parts at once ) with all of them. On a phone the page can be saved as an app.

### Update the firmware from the page

In **System**, **Firmware**, choose the file, then hold **Update the instrument**. The STM32 boards take it over their
USB boot loader; the DSO-510, the 1013D, the 2C23T, the 2C53T and the VDS3102 take it over the same link that carries
the data (the VDS3102 over its network only with encryption keys made over USB). The README of your instrument names the
file and tells how to get back to the factory firmware. The program does the same. The other instruments are flashed as
their README tells.

## Controls and gestures

Everything here works the same for every instrument. What only one instrument has, its README tells under "Controls on
this instrument". What you turn is saved in the browser.

### The round knobs

A knob is a ring of values around the value it stands on, from the smallest at the bottom left, clockwise, to the
largest at the bottom right. Volts are bare numbers: `.2` is 0.2 V.

| You do | What happens |
|:--|:--|
| Click a value on the ring | The knob goes to it |
| Drag around the middle | Turns, clockwise is more. Move further from the middle to turn finer |
| Wheel over the knob | One step a notch. On volts and time a division, wheel up is a smaller number (a larger picture) |
| Arrow keys, with the knob focused | One step, like the wheel |
| Click the middle, or Enter | The knob's own shortcut, below |

The ring shows at most eleven values. The others are reached by the wheel, the drag and the arrows; then a lit arc shows
between which two of the shown values you stand.

| Knob | Click on the middle |
|:--|:--|
| Volts per division | The largest number of volts per division: the whole signal on the screen |
| Vertical position | Zero to the middle of the screen |
| Horizontal position | The trigger to the middle |
| Trigger level | 50 % of the signal |
| Threshold of a logic line | Back to Auto |
| Scale and position of the math trace | Back to automatic |

A number with too many values to turn (delay, voltage at the middle) is typed with its unit, such as `250 mV` or `.36`:
Enter or leaving the field sets it. The frequency of a generator is set digit by digit: ▲ ▼, the wheel over a digit, the
arrows, or type the digit.

### On the screen with a mouse

| You do | What happens |
|:--|:--|
| Wheel | Time per division; the moment under the pointer stays where it is |
| Shift held | The trace nearest to the pointer lights up, the others dim, a tag names it and its volts per division |
| Shift + wheel | Volts per division of that trace; the voltage under the pointer stays where it is |
| Ctrl + wheel | Moves that trace up or down, 0.2 division a notch |
| Wheel over a zero mark at the left | Volts per division of that input, its zero stays. With Ctrl it moves |
| Wheel over the voltage axis at the left | Volts per division of the chosen input |
| Move over the traces | A crosshair with the time, the voltage of that height and the value of each trace there |

A pinch on a touchpad zooms the time.

### On the screen with a mouse or a finger

| You do | What happens |
|:--|:--|
| Drag up or down on the traces | Moves the trace you took, which becomes the chosen input |
| Drag sideways on the traces | Moves the trigger position |
| Drag a zero mark (left) | Vertical position of that input. Double tap: zero to the middle |
| Drag the trigger level mark (right) | Trigger level. Double tap: 50 % |
| Drag the threshold marks | The thresholds of the triggers that have two |
| Drag the position mark (top) | Where the trigger stands. Double tap: the middle |
| Drag the math mark `M` | Where the math trace stands. Double tap: automatic |
| Drag a cursor line | Moves it. The cursors are switched by the cursor key or `c` |
| Two fingers side by side, apart or together | Time per division |
| Two fingers one above the other | Volts per division of the chosen input |
| Tap on a logic line | Chooses it |
| Double tap on the traces | A zoom window on that place; on a part that already has one, closes it |
| Double tap, keep the second press and drag sideways | A zoom window on exactly what you dragged over |

### Persistence

In the **Horizontal** card, under the views, **Persistence** is off, 0.5 s, 2 s, 10 s or for good; the trash key beside
it clears. The choice is kept in the browser.

Every capture that comes is counted, also one that is never drawn. A point of the screen is the brighter, the larger the
share of the captures that passed it: the usual trace glows bright, what came once in thousands is faint and there. Each
input glows in its own colour, under the live trace. With a time, a capture stays at least that long, at most a quarter
longer, and a trace that no longer comes goes out in steps.

- It starts afresh when what the traces are of changes: time per division, the trigger (position, source, level, edge,
  type), which inputs are taken, their volts per division, position, coupling, probe or smoothing, the acquisition mode,
  or the screen is moved along the record. Also with another duration, a new connection, an opened file and a demo
  signal.
- Stopped, it stays as it is: nothing is added and nothing fades.
- With the zone trigger only the captures that meet the zones are counted. After the zones change, the old picture stays
  until the first capture meets the new ones: a rare event seen in it can be framed by one zone after another.
- Pairs of lowest and highest (Peak, a packed record) glow as the band between them.
- On a time base so slow that the instrument slides the picture along, the afterglow smears with it.
- Of the analog inputs on the main screen only: not of the logic lines, the math trace, zoom windows or files. The XY
  view has its own; the stream view has none, and going to it clears.
- A saved PNG holds it.

### Zone trigger

Draw rectangles on the screen, and a capture is shown only when its traces satisfy every one of them: the last good one
stays meanwhile. Press **Zone trigger** in the **Trigger** card to draw.

| You do, in the drawing mode | What happens |
|:--|:--|
| Drag with the mouse or a finger | A zone for the chosen input, **Must pass** or **Must not pass** as chosen above the screen |
| Drag inside a zone | Moves it |
| Drag the square at its corner | Changes its size |
| × of a zone | Removes it; **Clear** removes all |
| **Done** or Esc | Leaves the drawing mode: every gesture of the screen works again, through the zones |

- Up to eight zones, each for one input, named on it with ✓ (must pass) or ✕ (must not pass). The **Zone trigger** box
  above the screen switches them all off and keeps them. They are not kept over a reload.
- A zone is held in time from the trigger and in volts, so it moves with the signal when you change volts or time per
  division, move a trace or move along the record.
- Above the screen: **Passed** *n* / *m*, the captures that satisfied the zones of those checked, and **waiting** when
  none has passed for a second. The count starts again when the zones change, on Run or Single and on a new connection.
- **This is a check in the page, not a trigger of the instrument.** The instrument triggers as it is set and does not
  know of the zones; only the captures that reach the page are checked, and what happens between them is not seen.
- The line between two samples counts: it passes through a zone though no sample is inside. Pairs of lowest and highest
  (Peak, a packed record) count as the band between them; where the instrument merges several captures into one, they are
  checked together. The trace is checked as it is drawn, after smoothing, AC coupling and averaging.
- A zone outside the record is not passed: **Must pass** fails, **Must not pass** holds. A zone of an input that is not
  taken is hidden and ignored.
- The screen, measurements, spectrum, decoder, math trace and persistence have only the captures that passed; probe
  mode, the long recorder, the voltage watchdog and the decoder's **Catch words** still get every one. A saved PNG and
  the zoom windows show no zones.
- **Single**: the page arms the instrument again after every capture that fails, and it stays stopped on the first that
  passes; the captures between two shots are not seen. This works for a shot started from this page.
- In Normal and Auto, the instrument's own memory may hold after Stop a later capture than the good one on the screen.
- Not checked: the XY, roll and stream views, and a record you ask the instrument for (its memory, history,
  segments).

### The strip above the screen

It appears when the record is longer than the screen, or a zoomed part lies outside it. Drag or tap to move the screen
along the record; drag the band of a zoomed part to move that part; double tap to go back to the trigger.

### Zoom windows

The Zoom key, `z` or a double tap opens one, up to six. Two lines with numbered tags mark its part on the screen: drag
the left tag to move the part, the right one to change its width, double tap a tag to close the window. On a computer a
zoom window is a window of the browser; after a reload press Zoom or click a tag to open it again (allow pop-ups).

Inside a window the wheel or two fingers magnify, a drag moves, two taps close. Its header has Zoom out, Zoom in, The
whole part, Full screen and Close. On a phone drag the header to move the window and its corner to size it. While the
capture is stopped, an instrument with a record memory offers **Read the record memory** for a finer part.

### The badges and the panel

The badges under the screen show how the channel, the time base, the trigger, the generator and the math trace are set.
Tap one to open its card; tap it again to put the panel away. The wheel works on them too: the channel badge turns volts
per division, the `+` badge goes from one input or line to the next, the time badge turns time per division, the trigger
badge moves the level. A tap on a measurement under the screen opens the Measurements card; a tap on a measurement there
puts it under the screen (three places, the oldest gives way).

In the Vertical card a tap takes an input or a line, or turns the knobs to it; a tap on the chosen one lets it go.
**Beam color** is a row of dots for the input the knobs are on: yellow, cyan, green, pink, blue or white (and the input's
own colour where that is another one; choosing it gives the default back). Everything drawn for that input takes the
colour: the trace, its marks and tags, the knobs, the measurements, the zoom windows, the spectrum, the XY view. The
choice is kept in the browser for each instrument and goes with the settings file.
**Big digits when steady** chooses, for each input, large digits on the screen or a small tag at the right edge while its
voltage does not change. "Out of range: tap to fit" brings such a voltage back on the screen.

The panel is put away and brought back by the tab at its edge, by `P`, and on a touch screen by a swipe: from the right
edge to bring it, across a free part of it to push it away (up and down where the panel is under the screen). **Screen only** in the top line hides everything else;
**Full screen** is next to it.

### Keyboard

| Key | What it does |
|:--|:--|
| Space | Run / stop |
| ← → | Time per division |
| ↑ ↓ | Volts per division of the chosen input |
| `a` | Auto set |
| `s` | Save the capture |
| `c` | Cursor lines |
| `z` | A zoom window |
| `f` | Spectrum |
| `P` | Panel away and back |
| Esc | Leaves, in this order: the zone drawing mode, a full-screen zoom window, the long file view, the open card, the XY view, Screen only |

### Charts of the stream, the spectrum and long files

Drag to pan, wheel or two fingers to zoom, double click or double tap to go back (to the live end of the stream, to the
automatic span of the spectrum). The long file view has also a strip of the whole recording to move along, and keys:
Earlier, Later, Zoom in, Zoom out, All, Open.

### On a phone

- Hold a finger anywhere to magnify what is there; it returns as you lift it. On the traces it also reads the voltage and
  the time under the finger. Knobs are left alone: holding them turns nothing and magnifies nothing.
- A double tap away from the traces and the controls keeps the page magnified: drag to move, tap to return.
- While magnified, a second finger changes the strength.

### Other ways to drive it

- **Voice**: the microphone key in the top line. Rest the mouse on it, or switch on **Hints on controls** (Tools, Voice
  control), and balloons show what to say at every control.
- **Probe mode** (Tools): touch a point with the probe, the page sets itself and says what is there.
- **Demo signals**: the Demo key without an instrument; with one connected, Tools, Demo signals. The instrument is let go
  while a demo signal plays, **Back** in the top line returns to it.
- **Draw one period** (Generator card): draw the waveform with a finger or the mouse; **Smooth** takes the jitter out.
- The dangerous keys (restart, delete, firmware update, new keys) act only when held.

### Your settings when you connect

The page keeps your settings for each instrument. Where it can tell that nobody else has set the instrument up, it
puts them back by itself. Otherwise, if they differ from what the instrument has, a card asks **Restore your settings
from last time?** and shows what would change: **Restore mine** writes them, **Use the current ones** keeps the
instrument's. Not every instrument takes part; the README of yours says how it behaves.

## Download and run

You do not have to build anything. The [releases page](https://github.com/AdHoc-Protocol/AdHocScope/releases) has ready
files for each version.

**The order.** The factory firmware of an instrument does not speak AdHoc, so the viewer cannot talk to it. Therefore:

1. Put [the firmware](#the-firmware) into the instrument. You do this once, and later only to update it.
2. Each time you work, open [the viewer](#the-viewer-alone) or start [the program](#the-program).

You can look around without an instrument: open the viewer and press **Demo**.

### Which file to take

| File of the release | What it is | Take it when |
|:--|:--|:--|
| `AdHocScope-viewer-<version>.zip` | The viewer: one web page. | One person looks at one instrument on a cable. |
| `AdHocScope-win-x64-<version>.zip` | The program with the viewer, for Windows. | You want to share the instrument, record, let an AI use it, or see it from a phone or another computer. Also when your browser has no USB. |
| `AdHocScope-linux-x64-…`, `-linux-arm64-…`, `-osx-arm64-….tar.gz` | The same for Linux (a PC, or a 64-bit board such as a Raspberry Pi) and for macOS (Apple silicon). | The same. |
| `DSO-510-…`, `5012H-…`, `DSO150-…`, `STM32F103-…`, `STM32G431-…`, `STM32G474-<version>.zip` | The firmware of one instrument. | Step 1, for this instrument. |
| `SHA256SUMS` | The checksums of all these files. | You want to check a download. |

The release holds no ready files for these instruments ( [why](#licenses) ). Download the sources and build the firmware:
the steps are in the folder of each instrument. The DSO-TC3 folder holds its whole source. In the other folders a
`setup` script downloads the original project by itself.

| Instrument | Our sources and steps | The original project |
|:--|:--|:--|
| DSO-TC3 | [DSO-TC3](DSO-TC3/README.md#build-and-install), needs the factory firmware of FNIRSI as well | [dso-tc3-custom](https://github.com/edupsousa/dso-tc3-custom/tree/466121725dd3d1839e7518b517b706f7257e1ce9) |
| FNIRSI 1013D | [FNIRSI-1013D](FNIRSI-1013D/README.md#build-and-install) | [fnirsi-1013d-mcp](https://github.com/mikljohansson/fnirsi-1013d-mcp/tree/ee0142109909bd5a4e7637e85951eeee9430e3b2) |
| FNIRSI 2C23T | [FNIRSI-2C23T](FNIRSI-2C23T/README.md#build-and-install) | [OpenScope-2C23T](https://github.com/rosenrot00/OpenScope-2C23T/tree/c50965ea6af3f08c8894e7579019f2cb20b060b0) |
| FNIRSI 2C53T | [FNIRSI-2C53T](FNIRSI-2C53T/README.md#build-and-install) | [OpenScope-2C53T](https://github.com/DavidClawson/OpenScope-2C53T/tree/0850244d3d83c4c47be65629a59d9e3f14531989) |
| Hantek 2xx2 | [Hantek-2xx2](Hantek-2xx2/README.md#build-and-install) | [hantek2xx2-fw](https://github.com/thomasj/hantek2xx2-fw/tree/278c6d5564adc4aaa02f055b6da89114aceba5d7) |
| ZT703S | [ZT703S](ZT703S/README.md#build-and-install) | [OpenOSC](https://github.com/bve/OpenOSC/tree/4b2ed0dc99e9daad8b848224c95fdb1194321a85) |

To have everything at once, download "Source code" of the release. The firmware of the OWON VDS3102 comes from
[its own site](VDS3102/README.md#build-and-install), which builds it for your instrument.

To check a download, compare its checksum with the line in `SHA256SUMS`:

```powershell
Get-FileHash .\<file> -Algorithm SHA256          # Windows
```

```bash
sha256sum -c SHA256SUMS --ignore-missing         # Linux
shasum -a 256 <file>                             # macOS
```

**Unpack an archive before you use it**, into a folder where you may write. A program started from inside a zip does not
find the page beside it.

### The viewer alone

Open `AdHocScope.html` from the archive in Chrome or Edge and press **USB** ( see
[Connect an instrument](#connect-an-instrument) ). The page needs no server and no internet. You can copy it to another
computer or to a phone and open it there as a file. Other browsers cannot reach USB: use the program.

### The program

**Windows**

1. Double-click `adhocscope.exe`.
2. The file is not signed, so Windows may say "Windows protected your PC". Press **More info**, then **Run anyway**.
3. Windows Firewall may ask about the program. **Allow** lets every computer in your network view and control the
   instrument, with no password. **Cancel** keeps it to this computer.
4. A window opens and lists what is connected. If it holds one instrument only, the program takes it by itself; else press
   the digit of yours. Then press **V** to open the viewer.
5. Leave the window open while you work: closing it stops the gateway and the recorder. Recordings are in the folder
   `captures` beside the program.

**Linux and macOS.** Use a terminal:

```bash
tar -xzf AdHocScope-linux-x64-<version>.tar.gz
cd AdHocScope-linux-x64
./adhocscope gw page=AdHocScope.html
```

Open the address that it prints.

- On Linux, a serial port needs your user in the group of the ports ( `sudo usermod -aG dialout $USER`, then sign in
  again ), and an STM32 board on USB needs a udev rule: its README tells which.
- macOS holds back a downloaded program until you run `xattr -d com.apple.quarantine adhocscope` once. On macOS the
  program reaches instruments over a serial port or the network, not directly over USB: use the viewer alone for those.

What else the program does: [The gateway and the recorder](#the-gateway-and-the-recorder), [Let an AI use
it](#let-an-ai-use-it), and `adhocscope h`.

### The firmware

> [!WARNING]
> New firmware can make an instrument stop working, and on some instruments there is no way back. Read the
> "Build and install" part of your instrument **before** you write anything. You do it at your own risk.

An archive holds the firmware files, their `SHA256SUMS`, the licenses and `READ-ME.txt`. Skip the build steps of the
README: where it names a file such as `firmware/build/…` or `tools\dfu.exe`, use the file of that name from the archive.
`dfu.exe` runs on Windows only.

| Instrument | The first time | Later versions |
|:--|:--|:--|
| [DSO-510](DSO-510/README.md#build-and-install) | Start its update mode and copy `APP_DSO-510_app.bin` to the drive that appears. | The same, or from the page. |
| [5012H](5012H/README.md#build-and-install) | It needs a new microcontroller soldered in. Then write `open-5012h-adhoc.bin` with an SWD programmer. **Never tried on a real instrument.** | The same. |
| [DSO150](DSO150/README.md#build-and-install) | Write `dso150.bin` with an ST-Link or the serial boot loader of the chip. **This erases the factory firmware for good, and parts of this firmware never ran on a real board.** | The same. |
| [STM32F103](STM32F103/README.md#build-and-install) | Write `bluepill-full.bin` with an ST-Link. | `dfu.exe --backup backup.bin bluepill.bin`, or from the page. |
| [STM32G431](STM32G431/README.md#build-and-install) | Write `boot.bin` with a programmer, then `dfu.exe g431.bin`. | `dfu.exe g431.bin`, or from the page. |
| [STM32G474](STM32G474/README.md#build-and-install) | `dfu.exe g474.bin` through the boot loader of the chip ( Windows asks for a driver once ), or `g474.elf` with probe-rs. | `dfu.exe g474.bin`, or from the page. |

The STM32G474 archive also has the **component tester**, a second firmware for the same board: `dfu.exe tester.bin`
writes it over the oscilloscope, `tester.html` is its page, and `tester-dfu.exe g474.bin` brings the oscilloscope back.

"From the page" means [Update the firmware from the page](#update-the-firmware-from-the-page).

## Connect an instrument

| Way | How |
|:--|:--|
| USB, from the page | The **USB** button in Chrome or Edge. The STM32 boards use WebUSB (no driver to install), the [VDS3102](VDS3102/#connect) WebUSB too, the other instruments a serial port. On Windows the VDS3102 also appears in **This PC** as a CD drive, and a double click on it opens the page. |
| The instrument's own page | The [VDS3102](VDS3102/#connect) serves the page itself to your network, once its web server is switched on. |
| Through the gateway | [The gateway](#the-gateway-and-the-recorder) serves the page at `http://localhost:8510/` and shares the instrument among several pages, the AI and a recorder. |
| From another computer in your network | Double-click the gateway in the **Network** folder of Windows, or open the address it prints. See [the gateway](#the-gateway-and-the-recorder). |
| A page opened from a file | Press **Gateway** and paste the address that the gateway prints when it starts, `127.0.0.1:8510/<key>`. The page keeps a list of the gateways it reached. |
| No instrument | The **Demo** button; then choose the instrument and the signal on its inputs in the top line (a link names both: `?instrument=<name>&demo&signal=<id>`). A `.adh` file of any instrument opens on the screen of that instrument. |

The page opens with the screen of the instrument it saw last; the list of instruments chooses another one, and the
instrument that answers switches the page to itself. The page is ready in the [releases](#download-and-run), or build
it as [viewer/README.md](viewer/README.md) tells: `npm install esbuild`, then `node build.mjs`, with Node.js 23 or newer.

`adhocscope` takes the instrument from its window ( [the console](common/csharp/GATEWAY.md#the-console) ), or from the
`device=` word:

| `device=` | For |
|:--|:--|
| `g431`, `g474`, `f103` | the STM32 boards over USB; `f103:<serial number>` where several of one kind are connected |
| `vds3102` | the OWON VDS3102 over USB |
| `COM4`, `/dev/ttyUSB0` | a serial port; `COM4@921600` sets the speed (115200 otherwise) |
| `tc3:<serial port>`, `zt703s:<serial port or host:port>` | two instruments whose session the gateway has to open |
| `host:port` | a virtual instrument, or the VDS3102 over the network |

On Linux, USB access to the STM32 boards needs a udev rule; the README of the board tells which one.

## The gateway and the recorder

One program, [adhocscope](common/tool/), does everything on the computer side: the gateway, the recorder, the access for
an AI and every command. The program tells its commands and their options itself. To start the gateway with the web
page ( the recorder comes with it ):

```
adhocscope gw device=<port> page=<viewer/dist/AdHocScope.html>
```

The gateway is a proxy between the instrument and WebSockets. It gives one instrument to any number of pages, an AI and
a recorder at once: what one of them changes is changed for all, and every one of them is told. Its own programs and pages reach it on
127.0.0.1, at port 8510 ( a second gateway takes 8520 ). It has an MCP server for a [chat in a browser](#a-chat-in-a-browser), and a second server for
outside, port 8512, which is off until you switch it on in the page.

**You do not have to name the instrument.** The window of the gateway lists what is connected to the computer, and a
digit connects to it; on Windows a double click on the program is enough to start. The list is printed anew when a cable
is plugged or pulled:

```
 The gateway runs on port 8520. The viewer: http://127.0.0.1:8520/
 Connected: FNIRSI DSO-510 ( COM7 )

   1  STM32F103 on USB   - the gateway on port 8510 has it
   2  OWON VDS3102 on USB
 > 3  COM7  FNIRSI DSO-510
   4  COM11  Silicon Labs CP210x USB to UART Bridge

 1-4: connect   A: an address in the network   V: open the viewer   Enter: this list again
```

Several instruments mean several gateways, one window each; every list marks what the others hold
([the console](common/csharp/GATEWAY.md#the-console)).

**An instrument on a cable becomes an instrument of your network.** The instrument needs no network of its own: the
cable to one computer is enough. Started there with `page=`, the gateway shows itself to the network. Windows lists it in
the **Network** folder with a router icon, and a double click opens the oscilloscope screen on that computer, already
connected: nothing to install there, no address to type.

<p align="center">
<img src="docs/gateway-network-folder.png" alt="The Network folder of Windows with two gateways, both with a router icon: USB Gateway powered by AdHoc protocol and Gateway powered by AdHoc protocol, each with the number and the name of the instrument." width="558">
</p>

The name says how the gateway has the instrument:

| Name in the Network folder | The gateway has the instrument |
|:--|:--|
| **USB Gateway powered by AdHoc protocol …** | on a cable of its computer, USB or a serial port |
| **Gateway powered by AdHoc protocol …** | over the network |

The instrument follows in the name: its model, or, for the [VDS3102](VDS3102/), which tells them, its number and the
name that you gave it ( as in the picture ). The two kinds can run side by side, also for one instrument ( tried with
the VDS3102 ).

- **Everyone in your network can view and control the instrument, with no password.** `lan=off` keeps the gateway to
  this computer. It keeps to itself too, not opened and not announced, with `key=FILE` and while a VDS3102 has
  encryption of its network link on.
- From the network, a new firmware and new or cleared keys are refused. Settings and calibration are not, so do not
  count on more than that.
- The first time, Windows Firewall on the computer of the gateway may ask to allow the program. Without that, other
  computers do not reach it.
- Other computers get the screen from port 8514; the analyses, the recordings and the AI stay with the computer of the
  gateway, where the same icon opens the full page. More in
  [GATEWAY.md](common/csharp/GATEWAY.md#in-the-local-network).

The **recorder** writes into `captures/<name>.adh`, and goes on after the viewer that started it is gone. A recording
also comes out over HTTP, as it is, as an Excel workbook ( an overview with the settings and the signal drawn, a
summary, every sample ) or as a Power Query for Excel. The signal of this moment comes into Excel as well, in a workbook
that asks the gateway again by itself ( **Save and open → Live data in Excel** on the page ).

You and the AI look at the same signal. The model marks places on your screen; you press **Show to AI**, and it gets the
capture with your words.

Options, paths, the protocol between the viewers and the script calls: [GATEWAY.md](common/csharp/GATEWAY.md).

## Let an AI use it

An AI model can work with the instrument in two ways. It reads the same signals, changes the same settings and marks
places on the same screen in both.

1. **The AI writes code and runs it** on the computer of the instrument: the command [`adhocscope`](common/tool/) and
   C# scripts on the same SDK and the same protocol that everything else runs on. This is the main way.
2. **A chat calls the tools of an MCP server** that is built into the gateway. This is the spare way, for a chat that
   cannot run code, for example a chat in a browser or on a phone.

In one sentence: **code for those who can run it, MCP for those who cannot, one AdHoc protocol under both.**

**The AI guides the person**, who need not be a specialist. On connecting it is told to ask what is wrong, to hear
their ideas, to propose its own ways and then to lead one step at a time, and to warn that the ground clips of both
channels are one wire, earthed through the computer. The help of the program holds which method answers which question, the common
mistakes with a probe and the dangers; the program itself adds a NOTE where the signal shows such a mistake. On the web
page, **What an AI can do** ( Tools, and System → AI access ) shows the person what to ask for.

### Which way to use

| | The AI writes code | A chat over MCP |
|:--|:--|:--|
| Which AI | One that runs commands on your computer: a coding agent such as Claude Code or Codex | Any chat that takes a remote MCP server: a browser, a phone, a desktop app |
| What it can do | Every command, and whatever it writes itself: a new decoder, a filter, its own analysis | The commands of the tool. It cannot write a program of its own |
| Where the samples go | Into files and programs on your computer. The model sees short results | Through the model, as text, to the servers of the chat's provider |
| Large amounts of data | Any size, hours of recording | Poorly: the model reads text |
| Repeating a measurement | A script runs again as it is | The chat calls the commands again |
| To set up | Build the tool once | Switch the access on, start a tunnel, add a connector |
| Who else can get in | Nobody: nothing is opened to the internet | Whoever has the link with the secret |

**Use code** when your AI can run it: for diagnosis of a board, long recordings, protocols of your own, anything that
you want to repeat, and whenever the data must stay on your computer.

**Use MCP** when the chat is all you have: a quick look at a signal from a phone, a question in a browser chat, help at a
bench where nothing is installed for the AI. Do not use it for large amounts of data, or for data that must not leave
your computer.

Both ways work at the same time, together with the web page. One instrument is shared: what one of them changes is
changed for all.

### The AI writes code

**Here an AI does not press buttons: it programs the instrument.** So:

- **Everything is open to it.** There is no separate, cut-down set of functions for AI. What is missing, it writes
  itself.
- **The data does not pass through the model.** Samples, spectra and recordings go as binary AdHoc packs straight into
  the program that the AI wrote. The model sees its code and a few lines of result.
- **Numbers do not turn into text and back.** Types, limits and names are declared once, in the protocol description,
  and the same classes serve the live instrument, the recording and saved data.
- **There is nothing to reconnoitre.** On connecting it gets the whole description of the instrument and of the SDK at
  once.

[Build the tool](#get-the-code-and-build), then start the gateway and leave it running:

```
adhocscope gw device=<port>
```

Then tell your agent where the program is and what you want, for example: "Run `common/tool/out/adhocscope h`, look at
the instrument and tell me why the serial line on ch1 gives garbage." It finds the rest by itself:

The help of the program is written from the connected instrument, so a model is not offered a generator or a range that
the instrument does not have. For what is not one command, the model writes a C# script and runs it.

One short command gives a few lines of answer, and the samples stay in a file. There is nothing to set up, and no list
of tools fills the memory of the model. Anthropic shows why this is economical in
[Code execution with MCP](https://www.anthropic.com/research/code-execution-with-mcp).
[More about this](common/csharp/README.md).

The tool is one for all instruments. It works with them live through their gateway, reads and writes data files of the
[common format](common/protocol/) (without an instrument too), and has the tools of a protocol
analyzer, so that the model judges measured facts and does not read samples by eye
([the manual](common/csharp/ANALYSIS.md)):

- in the tool, a decoder answers with counts, faults and timing, and finds the speed and the levels by itself; it tells
  which protocol is on a line when its check sums prove it;
- verdicts on a signal and on UART, I2C, SPI and CAN: what is wrong, the number that shows it, and the likely cause;
- decoders of the common buses and of any line code;
- filters and math as a part of the name of a signal, search for rare and odd places, a wavelet picture;
- a check of the signal against rules that the model takes from your data sheet or protocol specification.

**Looking back and diagnosing.** A recording of hours is one time line: trends and every excursion outside a limit,
every message of a bus with its moment, a check over the whole of it. With a specification, the model walks a person
through a board, point by point: where to put the probe, what it shows, what is wrong
([manual](common/csharp/DIAGNOSIS.md), [six worked cases](common/scenarios/)).

### A chat in a browser

An AI that you use in a web browser or on a telephone runs on the servers of its maker. It cannot run code on your
computer, and it cannot reach your instrument directly. But the chats in the browser, such as Claude, ChatGPT, Gemini and
Grok, can connect an **MCP server**, and the gateway has one. MCP (Model Context Protocol) is the way for an AI chat to use
the tools of another program. So you give your chat one link, and through it the AI reaches the gateway on your computer.

![How an AI in a web browser reaches your instrument. Once, you give the AI the secret link of your instrument: you add it to your chat. You ask in your chat. The AI model on the servers of its maker sends an HTTPS request to that link. Cloudflare passes it through a tunnel to the program cloudflared on your computer. The server for outside of the gateway lets it in only with the secret path, and the MCP server runs the command on the instrument. The answer goes back the same way, and the AI answers you in the chat.](docs/chain.svg)

This is what happens when you ask, for example, whether a signal is healthy. The numbers are those of the picture:

1. You write your question in the chat. The browser only shows the talk: the AI model itself runs far away, on the servers
   of its maker.
2. The model sees that it needs the instrument and calls the tool of your MCP server. The call is an ordinary HTTPS request
   to your secret link: this link, which you added to the chat, is the access that you gave to the AI.
3. The link is an address of Cloudflare. The program `cloudflared` on your computer holds a connection to Cloudflare open,
   so the request comes down this tunnel. You open no port on your router, and your computer needs no public address.
4. `cloudflared` passes the request to the **server for outside** of the gateway, on port 8512. This server is off until
   you switch it on, and it answers only a request with the secret that is in your link.
5. The **MCP server** gets the command, and the gateway runs it: it sets the instrument, captures, measures and decodes.
6. The answer, in words, pictures or files, goes back the same way, and the AI tells you in the chat what it found.

To set this up, once:

1. [Build](#get-the-code-and-build) the tool and the page. In `common/tool`, start the gateway:
   `out/adhocscope gw device=<port> page=../../viewer/dist/AdHocScope.html` (`device=` as in
   [Connect an instrument](#connect-an-instrument)).
2. Open `http://127.0.0.1:8510/`. Press **AI** in the top line. Under **AI in a browser: access by a secret link
   (MCP)** select **Open access from outside**. The same switch turns the access off again. The gateway makes a long
   random secret for you, and **New secret** replaces it: the old link then stops working.

   <img src="docs/card-ai.png" alt="The card AI access: a switch that opens access from outside, the secret, the address for a chat in a browser, the command of a tunnel, and the address for a chat program on this computer." width="320">

3. Install the tunnel program (`winget install --id Cloudflare.cloudflared` on Windows). Then open a new window and start
   the tunnel: `cloudflared tunnel --url http://127.0.0.1:8512`. It shows an address like `https://….trycloudflare.com`.
4. Paste this address into **Public address of the tunnel**, press Enter, and then press **Copy** below **Address for a
   chat and a browser**.
5. In your AI chat, add the copied link as an MCP server (a "connector"), with no sign-in.

The link opens the whole gateway, not only the MCP server, and **whoever has it controls your instrument**. Keep it like a
password, and stop the tunnel when you do not use it. The guide with a check after each step is
**[docs/MCP.md](docs/MCP.md)**. It also shows where to add the link in Claude and in ChatGPT, how to open the page on a
telephone, and how to get [an address that stays the same](docs/MCP.md#a-permanent-address).

A chat program on this computer that takes an MCP server needs no tunnel, no secret and no switch: give it
`http://127.0.0.1:8510/m`.

## Every processing function

Here is everything that works on a signal. **Viewer** means the web page, **Tool** means the program `adhocscope`.
The functions are the same in both.

The column **Needs** says what the instrument must have. **Two** means two signals: a logic line made from an analog
input is the same signal, so an instrument with one input (DSO150, 5012H, DSO-510, DSO-TC3) has one signal. **Stream**
means the samples without gaps, which the 5012H, the 2C53T, the Hantek and the ZT703S do not have (on the 2C23T and the
DSO-TC3 it is slow). The program marks what the connected
instrument cannot do.

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Looking at a signal and measuring it</b> (click to open)</summary>

| Function | What it answers | Viewer | Tool | Needs |
|:--|:--|:--|:--|:--|
| Auto set | Which range and time base fit the signal? | yes | yes | |
| Single shot | What happens at the next trigger? | yes | yes | |
| Cursors | How far apart in time and volts are two places? | yes | yes | |
| Reference trace | How does this capture differ by eye from the last one? | yes | yes | |
| Math trace | What do the difference, the sum, the product or a filtered input look like, and what are its numbers? | yes | yes | |
| XY view | How does one signal go with another: phase, gain, transfer curve? | yes | yes | two |
| Measurements | Frequency, period, duty, widths, maximum, minimum, peak to peak, amplitude, RMS, average | yes | yes, also rise and fall | |
| Picture of the screen | What does it look like? | yes | yes | |
| Voltmeter | What is this steady voltage? | yes | yes | |
| Shape as text | What does the signal look like, in two rows of digits? | | yes | |
| Spectrum | Which frequencies are there, with their harmonics and THD? | yes | yes | |
| Wavelet picture | Which frequency is there at which time? | | yes | |
| Stream without gaps | What happens over seconds, with no dead time? | yes | yes | stream |
| Multimeter | Volts, ohms, continuity, diode, capacitance, amperes and the other ranges of the meter | yes | yes | a meter |
| Frequency counter | What is the frequency, counted by the hardware? | yes | yes | a counter |
| Frequency response | What gain does a circuit have at each frequency? | yes (Bode) | yes | a generator; the tool needs two signals, except on the DSO150, DSO-510 and DSO-TC3 (no phase) |

</details>

### Analyses of a signal

Each gives measured numbers and names the places. The definitions are in [ANALYSIS.md](common/csharp/ANALYSIS.md).

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Faults, quality, timing and places</b> (click to open)</summary>

| Function | What it answers | Viewer | Tool | Needs |
|:--|:--|:--|:--|:--|
| Identify | What is on the inputs? Says the kind of signal or the protocol, proven by decoding it, how sure it is, and the decoder to run with its speed and lines filled in. Ask this first. | yes | yes | |
| Check | Is this signal healthy: levels, overshoot, edges, noise, glitches, runts, clipping? | yes | yes | |
| Check UART | Why does a serial line give garbage or nothing? | yes | yes | |
| Check I2C | Why does a part on I2C not answer? | yes | yes | two |
| Check SPI | Why does SPI read wrong or `FF`? | yes | yes | two |
| Check CAN | Why do CAN nodes not talk? | yes | yes | |
| Step | How fast are the edges, do they ring, when is the value settled? | yes | yes | |
| Rail | Is the supply clean, does it dip or spike? | yes | yes | |
| Jitter | Is the clock steady? | yes | yes | |
| Timing | Delay, setup, hold, dead time and overlap of two signals | yes | yes | two |
| Phase | Phase and gain of a filter or amplifier at one frequency | yes | yes | two |
| Delay | By how much is one signal later than the other? | yes | yes | two |
| Eye | Is a serial line good enough? | yes | yes | |
| Quality | How good is a sine, an ADC, a DAC or an oscillator? | yes | yes | |
| Levels | Which logic family is this, how many levels, which inputs read it? | yes | yes | |
| Pulse widths | Which widths are there, and what coding and speed do they suggest? | yes | yes | |
| Find events | Where is every place that meets a condition (short pulse, long gap, over a voltage, runt)? | yes | yes | |
| Odd cycles | Which cycles of a periodic signal are unlike the typical one? | yes | yes | |
| Places alike | Where else does this shape occur? | yes | yes | |
| Which check sum | Which CRC or sum closes these frames? | yes | yes | |

</details>

### Comparing and watching

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Specifications, references and alarms</b> (click to open)</summary>

| Function | What it answers | Viewer | Tool | Needs |
|:--|:--|:--|:--|:--|
| Verify | Does the signal meet the rules of a data sheet or a standard? PASS, FAIL or NOT TESTED | | yes | |
| Compare with a capture | Does this capture differ from a kept one? | | yes | |
| Compare with a reference | Which pulses and levels differ between a good board and a bad one? | yes | yes | stream |
| Catch words | What did a quiet serial line say, however rarely? | yes | yes | stream |
| Wait for a rare event | When does a short pulse or a high voltage happen? Keeps the first three | | yes | |
| Voltage watchdog | Did the voltage leave the limits? Calls out | yes | | |
| Judge a test point | Does this point of a board meet its specification? | | yes | |
| Board overview | Which points passed or failed, and which to measure next? | | yes | |

</details>

### Filters and math

Wherever a source is named, an expression may stand in its place: in the tool, in scripts, and in the viewer - the
source field of **Analysis**, the **Math** trace (under the inputs of **Vertical**, drawn over the capture with its own
units a division) and an axis of the **XY** view (**Horizontal**). For example `ch1-ch2/lp:10k`. The viewer takes the
inputs as the screen shows them, smoothed and coupled.

An expression can take the difference, sum or product of two inputs; low, high, band pass and notch filters with no
shift in time; moving average, median, smoothing and noise removal that keeps edges; mean removal, scale, offset, clip
and a Schmitt trigger; slope and integral; envelope, running RMS and delay; the frequency, period and duty of each
cycle. Over the field the viewer shows how to write each; the tool tells it in its help.

### Buses and protocols

The tool reads a bus with a command of its own, also over a whole recording. The viewer reads
it in **Signal**, **Read as**, and finds several of them by itself.

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>The decoders</b> (click to open)</summary>

| Bus | What is read | Viewer | Tool | Needs |
|:--|:--|:--|:--|:--|
| UART | Bytes and text of a serial line; speed and format found by itself | yes | yes | |
| I2C | Address, read or write, data, ACK | yes | yes | two |
| SPI | MOSI and MISO bytes by the chip select | yes | yes | two |
| SPI memory | The commands to a flash chip and what it answered | | yes | two or more |
| I2S | Digital sound: left and right samples, sample rate, level | yes | yes | three |
| 1-Wire | Reset, presence, ROM, DS18B20 temperature | yes | yes | |
| CAN | Classic CAN, 11 and 29 bit identifiers | yes | yes | |
| CAN FD, CAN databases | In the tool: CAN FD, a table of the identifiers with what changes in them, signals by a `.dbc` file | | yes | |
| Car diagnostics | OBD-II, UDS, KWP2000 and J1939: fault codes, live values, refusals, from CAN, K-line, J1850 or LIN | | yes | |
| LIN | Break, identifier, checksum | yes | yes | |
| K-line, J1850 | Wake up, frames, check sums and their meaning | | yes | |
| SENT, PSI5 | Values of car sensors, CRC, status | | yes | PSI5: a shunt |
| PWM sensors and actuators | The states of the signal: frequency, duty, dropouts | | yes | |
| FlexRay | Slot, cycle, data, CRCs | | yes | 80 MS/s |
| SMBus, PMBus | Smart battery, charger and regulator registers by name and value | | yes | two |
| USB Power Delivery | Offers, request and contract on the CC wire | | yes | |
| HDMI CEC | Messages between devices | | yes | |
| Modbus RTU | Function, registers, CRC, exceptions | yes | yes | |
| DMX512 | Break and channels of stage lighting | yes | yes | |
| MIDI | Messages of a music instrument | yes | yes | |
| SBUS | Channels, lost frames and failsafe of a radio control receiver | yes | yes | |
| CRSF | Channels, link quality, battery, GPS and attitude of Crossfire and ExpressLRS | yes | yes | |
| NMEA | GPS sentences, position, check sums | yes | yes | |
| DHT11, DHT22 | Humidity, temperature, check sum | yes | yes | |
| DShot | Throttle and commands of a motor controller | yes | yes | |
| RC servo, PPM | Width of every pulse | yes | yes | |
| WS2812 | Colors of an LED strip | yes | yes | 8 MS/s in the tool |
| Infrared NEC | Address and command of a remote control | yes | yes | |
| Infrared RC5 | Address and command of a remote control | yes | yes | |
| SWD | Debug port of an ARM chip: requests, ACK, data | yes | yes | two |
| JTAG | Test and debug port: states and data | yes | yes | three lines |
| MDIO | Management bus of an Ethernet PHY, register names | yes | yes | two |
| Wiegand | Card reader: facility, card number, keys | yes | yes | two |
| PS/2 | Keyboard or mouse, both ways, key names | yes | yes | two |
| USB low speed | Packets on D+ and D- | yes | yes | two |
| Parallel | A clock and data lines | yes | yes | logic lines |
| 10BASE-T Ethernet | Addresses, type, IPv4 and ARP, check sum | | yes | 40 MS/s; the pair as `ch1-ch2` |
| Line codes | NRZ, NRZI, Manchester, differential Manchester, PWM of a code not listed above | | yes | |
| Logic lines | What every logic line does | | yes | logic lines |
| Which bus | Which bus runs on these lines, and on which of them? | yes | yes | two or more |

</details>

### Recordings, trends and the person at the screen

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Look back over hours, and show each other places</b> (click to open)</summary>

| Function | What it answers | Viewer | Tool | Needs |
|:--|:--|:--|:--|:--|
| Recorder of the gateway | Keeps every capture and the stream to disk | yes | yes | the gateway |
| Long recorder | How did the lowest, mean and highest value go over hours? | yes | yes | |
| What a recording holds | Length, clock, every input over the whole | yes (the strip) | yes | |
| Trend | How did a value go over time, and where did it leave a limit? | | yes | |
| Messages of a bus | Every message with its moment; errors only, statistics, a text to find | | yes | |
| Any analysis over a recording | The same questions over every capture, or at one moment | | yes | |
| Keep and open captures | A capture as a `.adh` file, for later or for another program | yes | yes | |
| Excel | A finished workbook with the overview, the signal drawn and every sample; or a query that refreshes | yes | yes, also live | the gateway |
| Point and note | Marks a place on the screen of the person, with words | | yes | the gateway |
| Show to AI | The person sends the screen, the marks and words to the model | yes | yes | the gateway |

</details>

A file of another scope or logic analyzer (CSV) works with the same commands. A script can do what a
command does, and more; see [ANALYSIS.md](common/csharp/ANALYSIS.md) and [DIAGNOSIS.md](common/csharp/DIAGNOSIS.md).

## Extend the protocol

Sooner or later you want something that the instrument does not send yet. This is where AdHoc pays back the most: you
do not write a parser and you do not count bytes. You say what you want to send, and the code on both sides appears.

For example, the logic line mode of the DSO-510 needed one new pack, `Logic`. The old packs and their bytes did not
change. Old capture files still open.

```csharp
class Logic
{
    Inputs?               inputs;
    [MinMax(0, 228)] byte? threshold; // ADC code; 0 - the middle between the lowest and the highest sample
}
```

The `?` marks a field that you can omit. `[MinMax]` gives the range of a value, and AdHoc makes the field smaller.

1. Open [AdHocScope.cs](common/protocol/AdHocScope.cs).
2. Add a pack or a field. Put the pack into the list of its connection.
3. Generate the code. See [Get the code and build](#get-the-code-and-build).
4. Send the pack and receive it in the firmware and in the viewer.

Your own programs can talk to every instrument in the same way, in any of the 10 languages that AdHoc generates: add the
language to the description.

The [component tester of the STM32G474](STM32G474/tester/protocol/G474Tester.cs) is a second firmware with a description
of its own on the same USB connection.

## Repository

```text
AdHocScope/
  <instrument>/
    README.md          what is true only for this instrument
    firmware/          the firmware
    docs/              pictures
  STM32G431/client-web/  its web page
  viewer/              the web page of all instruments
  common/protocol/     all instruments described in one file, and the one data file for all of them
  common/typescript/   what the web pages share
  common/csharp/       the C# code of the AI tool and its manuals
  common/tool/         the AI tool, the gateway and the recorder
  common/scenarios/    diagnosis worked through, with recordings to try it on
  pages/               the site with the live demo of the viewer
  docs/                MCP.md ( an AI in a browser ), the pictures and the sources of the diagrams
```

## Get the code and build

Ready files are in the [releases](#download-and-run): this part is for who builds from the sources.

The repository does not contain the generated code. AdHocAgent sends the description to the AdHoc generator. You need
.NET 10.

1. Install AdHocAgent. In Windows PowerShell:

   ```powershell
   irm https://raw.githubusercontent.com/AdHoc-Protocol/AdHoc-protocol/main/install.ps1 | iex
   ```

   In Linux or macOS:

   ```bash
   curl -fsSL https://raw.githubusercontent.com/AdHoc-Protocol/AdHoc-protocol/main/install.sh | bash
   ```

2. Get your personal volatile UUID. See
   [Getting started](https://github.com/AdHoc-Protocol/AdHoc-protocol/blob/main/GETTING_STARTED.md).
3. Store it: `AdHocAgent <your-uuid>`.
4. In `common/protocol`, run `AdHocAgent AdHocScope.cs`. [AdHocScope.md](common/protocol/AdHocScope.md) says where
   each part of the code goes.
5. Build the firmware as the README of your instrument tells.
6. Build the viewer as [viewer/README.md](viewer/README.md) tells, and the tool with `dotnet build -c Release` in
   `common/tool`. The program is `out/adhocscope` (`out/adhocscope.exe` on Windows). The first build downloads one
   package, `AdHoc.Crypto`, from GitHub.

## Licenses

The AdHoc runtime library has the PolyForm Shield license. This license is not compatible with GPL-3.0. You can build the
GPL firmware for yourself. Do not give the binary files of this firmware to other people.

Where a firmware starts from another project, its folder keeps only our files and the changed ones: `setup` downloads
the rest from the original, and `base/CHANGES.md` of the folder lists what we changed. The changes stay under the
license of the original.

<details>
<summary><picture><img src="docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Base of each firmware and its license</b> (click to open)</summary>

| Instrument | Base of the firmware | License of the base |
|:--|:--|:--|
| DSO-510 | [FNIRSIDSO510-Firmware](https://github.com/jRossel0310/FNIRSIDSO510-Firmware) | MIT |
| 1013D | [FNIRSI_1013D_Firmware](https://github.com/pecostm32/FNIRSI_1013D_Firmware), [fnirsi-1013d-mcp](https://github.com/mikljohansson/fnirsi-1013d-mcp) | GPL-3.0 |
| 2C23T | [OpenScope-2C23T](https://github.com/rosenrot00/OpenScope-2C23T) | GPL-3.0 |
| 2C53T | [OpenScope-2C53T](https://github.com/DavidClawson/OpenScope-2C53T) | GPL-3.0 |
| Hantek 2xx2 | [hantek2xx2-fw](https://github.com/thomasj/hantek2xx2-fw) | GPL-3.0 or later |
| ZT703S | [OpenOSC](https://github.com/bve/OpenOSC) | GPL-3.0 |
| DSO-TC3 | [dso-tc3-custom](https://github.com/edupsousa/dso-tc3-custom) | GPL-3.0 |
| 5012H | [open-5012h](https://github.com/ataradov/open-5012h) | BSD-3-Clause in the file headers |
| DSO150 | Own firmware. Hardware facts from [lnDSO150](https://github.com/mean00/lnDSO150) | |
| STM32F103, STM32G431, STM32G474 | Own firmware | |
| VDS3102 | Not in this repository: built on the factory firmware of OWON | |

The page of the STM32G431 uses [AdHoc-uPlot](https://github.com/AdHoc-Protocol/AdHoc-uPlot) (a fork of [uPlot](https://github.com/leeoniya/uPlot)), MIT.

</details>
