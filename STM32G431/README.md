# STM32G431

[AdHocScope](../README.md) · [What the board becomes](#what-the-board-becomes) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

Flash a bare board with an STM32G431 microcontroller, plug in the USB cable, and you have an oscilloscope with 16 analog
inputs, a logic analyzer with 16 lines and two signal generators. It is the smaller sister of the
[STM32G474](../STM32G474/README.md): two converters instead of five, the same packs.

<img src="docs/device.svg" alt="A drawing of the STM32G431 board." width="260">

The board is a DevEBox board with an STM32G431CBT6 ( 170 MHz, 128 KB of flash, 32 KB of RAM, 8 MHz and 32.768 kHz
crystals, USB-C ). The firmware uses no vendor library and no third-party code.

> [!IMPORTANT]
> **What is the same for all instruments is in the [main README](../README.md):** [the viewer](../README.md#the-viewer),
> [its controls and gestures](../README.md#controls-and-gestures), [how to connect](../README.md#connect-an-instrument),
> [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the STM32G431.
>
> **This board is the first instrument built from the common description**: the host `STM32G431` of
> [AdHocScope.cs](../common/protocol/AdHocScope.cs), with the packs of the STM32G474. It was checked on a real board, see
> [What was checked](#what-was-checked).
>
> **Every pin of the bare board takes only 0 to 3.3 V,** and the generators drive pins that are also inputs: read the
> warnings in [Connect](#connect) before you wire anything.

## Contents

- [What the board becomes](#what-the-board-becomes)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [The analog front end](#the-analog-front-end)
- [Build and install](#build-and-install)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What the board becomes

![A bare STM32G431 board becomes an oscilloscope, a logic analyzer and two generators on one USB cable.](docs/g431-becomes.svg)

- **16 analog inputs**, any set of them at once, each with its own probe factor.
- **Up to 5.3 MS/s** of one input, read by both converters in turn, and **10.6 MS/s** with overclock. The page raises
  the clock by itself when a time/div needs it.
- **A repeating signal can be looked at finer than the converters sample**: the page puts it together from several
  captures, up to 16 times.
- **Amplifiers in the chip**, up to ×64, on five pins.
- **A logic analyzer** with 16 lines at 18.9 MHz.
- **Two generators**: a square wave, and a waveform of your own shape too.
- **A stream without gaps**: 500 kS/s of one input as tried.
- **New firmware over USB** with no programmer and no button, after the boot loader is written once.
- **A circuit for an analog input** up to ±14 V, drawn and calculated, [not built](#the-analog-front-end).

![Sample rates of one input, with the rated clock and with overclock, for the three groups of pins.](docs/g431-speed.svg)

The overclock runs the converters and the core above the ratings of the data sheet. On one board, a test firmware
measured 5.31 and 10.6 MS/s with both converters on PA1, and 2.83 and 5.67 MS/s with one converter. The other rates
come from the tables of the program. [docs/CHIP.md](docs/CHIP.md) has what was measured of this chip.

## Connect

> [!WARNING]
> **The bare board takes only 0 to 3.3 V on every pin.** A higher or a negative voltage can destroy the chip. The ground
> of the board is the ground of your computer. Never connect mains, or a circuit that is connected to mains.

> [!WARNING]
> **The generators drive pins that are also inputs.** PB9 drives a square wave from power-up, and PB1 drives the
> waveform when it is on. Switch a generator off before you connect a signal to its pin.

![The DevEBox board with the function of every pin: inputs, logic lines, generator outputs, power and ground.](docs/hardware/wiring-bare.svg)

You need the board, a USB-C cable and a few wires with sockets.

1. Put the firmware on the board, see [Build and install](#build-and-install).
2. Unplug USB. Connect **GND** of the board to the ground of the circuit that you measure. Connect this wire first and
   remove it last.
3. Connect **channel 1** to **A1** and **channel 2** to **A7**. The signal must stay between 0 and 3.3 V. A 100 Ω resistor
   in series and a BAT54S pair to 3V3 and GND protect a pin against short spikes.
4. Connect **logic signals** to B0 to B15. They are D0 to D15. Leave B1 and B9 for the generators, or switch the
   generator off first. B8 is also BOOT0: a signal that is high while the board starts brings it into the boot loader of
   the chip.
5. A **generator output** is B9 (square wave, 1 kHz from power-up) or B1 (waveform). Connect it to your circuit through
   220 Ω, and connect the grounds.
6. Plug in USB, open [the viewer](../README.md#the-viewer) and choose the inputs A1 and A7.

A test without any circuit: one wire from B9 to A1 shows the square wave of the board. **Without any wire** the board
measures its own generators: the waveform as the analog input B1, the square wave as the logic line D9.

A pin that you did not connect shows noise. On this board the unused logic lines have no pull resistors and change at
random. K1 is on PA0, which is the analog input A0 too. Pressed under the firmware it leads to the boot loader, but not
while A0 is an input of the instrument: then it only shorts A0 to the ground.

The order of the pins is taken from the [UHF RFID tag emulator of klks](https://github.com/klks/UHF-RFID-Tag-Emulator-Rev2),
a project that carries this board. We found no schematic of the board from its maker, and we did not compare the drawing
with a board in our hands. **Compare the names that are printed on your board with the drawing before you solder.** The
buttons and the LED are not drawn. PC4, the input C4 of the firmware, is not on the headers.

The page takes the board on the USB cable, or through the [gateway](../README.md#the-gateway-and-the-recorder) (alone
on the computer, the board is taken without `device=` too):

    adhocscope gw device=g431

On Linux, USB access needs a udev rule, for the firmware (1209:0006) and for its boot loader (1209:0005), for example
in `/etc/udev/rules.d/70-stm32g431.rules`. This was not tried here.

    SUBSYSTEM=="usb", ATTR{idVendor}=="1209", ATTR{idProduct}=="0006", TAG+="uaccess"
    SUBSYSTEM=="usb", ATTR{idVendor}=="1209", ATTR{idProduct}=="0005", TAG+="uaccess"

The two identifiers are test numbers from [pid.codes](https://pid.codes). Get your own numbers before you give the
device to others.

## Inside and specifications

![The signal path: analog pins, amplifiers, two converters, DMA and memory, the processor, USB, the trigger and the generators.](docs/g431-inside.svg)

| Item | Value |
|:--|:--|
| Microcontroller | STM32G431CBT6: Arm Cortex-M4F at 170 MHz, 128 KB flash, 32 KB RAM |
| Converters | two 12-bit ADCs inside the chip, no external parts |
| Analog channels | 16: PA0…PA7, PB0…PB2, PB11, PB12, PB14, PB15, PC4. Take any set of them at once. PA8, PA9 and PB13 reach no converter. |
| Logic analyzer | 16 lines, D0…D15 = PB0…PB15. A pin that you take as analog input is not a logic line. |
| Sample rate, one input | 5.3 MS/s on A0, A1 and B11; 2.8 MS/s on A2, A3, A6, A7, B14 and C4; 2.2 MS/s on A4, A5, B0, B1, B2, B12 and B15 |
| With overclock | 10.6 MS/s on A0; B1 reaches 4.5 MS/s |
| Logic sample rate | 18.9 MHz |
| Record length | 7,168 values, shared by the inputs and the logic lines that are on |
| Stream over USB | 500 kS/s of one input without loss, as tried; what the link does not take is counted and told |
| Input voltage | **0 … 3.3 V, with no protection on the board**. ±14 V with the [front end](#the-analog-front-end) (calculated, not built) |
| Input gain | ×1 … ×64 from the amplifiers in the chip, on PA1, PA3, PA7, PB0 and PB14 |
| Trigger | Auto, Normal, Single. Edge, level, hysteresis and position. An analog input or a logic line. |
| Square generator | PB9, on at 1 kHz after power-up |
| Waveform generator | PB1: sine, triangle, sawtooth, square, noise, DC or your own table ( up to 2048 points, played with 512 ) |
| Connection | USB Full Speed with WebUSB. Windows needs no driver from you. |

## Functions on this instrument

- 16 analog inputs and 16 logic lines, so every function for two signals and for logic lines works. Inputs are pins, any
  set of them; some have an amplifier.
- Overclock, wires fitted between pins so that converters share a signal, a custom wave from a file, a frequency sweep
  from a generator pin.
- The stream is 8 or 12 bits.
- No multimeter.

## Controls on this instrument

The controls that every instrument has are in [Controls and gestures](../README.md#controls-and-gestures). Here is what
is particular to the STM32G431. The keys of the board change no setting of the oscilloscope.

| Control | On the STM32G431 |
| --- | --- |
| Channels | One key for each analog pin (A0 to A7, B0 to B2, B11, B12, B14, B15, C4) and the lines `D0` to `D15` (PB0 to PB15). A line whose pin is an analog input is greyed. "D0–D15" drops all the lines and brings them back, "All" takes all sixteen. |
| V/div | 5 mV to 10 V, times the probe (x1 or x10). On a pin with an amplifier (A1, A3, A7, B0, B14; the tooltip of the key says "with an amplifier") a finer scale raises the gain. Moving the trace up or down can change the gain too, so that the top of the screen still fits. |
| Coupling | DC, AC. |
| Vertical position | Only moves the drawing. |
| Acquisition | Sample, Average, Peak. With Sample and a smoothing other than Off, the board averages. |
| time/div | 1 µs to 1 s. |
| Overclock | No key. A time/div that needs more than the rated rate uses it. |
| Finer than the converters | No key. At a still faster time/div, a triggered, repeating signal is put together from several captures (equivalent time, up to 16 times). Not with logic lines or Peak. A signal that does not repeat shows as noise. |
| Trigger | AUTO, NORM, SINGLE. Rising, Falling. Force and 50 %. The source is an input or a line that is in use. With a line there is no level to set. |
| Generators | The "Generator" key opens one card with both. "OUTPUT" switches the square wave on PB9: 1 Hz to 85 MHz, duty. "WAVE" switches the waveform on PB1: 1 Hz to 7 MHz, sine, triangle, sawtooth, square, noise, DC or your own; amplitude and middle level 0 to 3.3 V; duty for square and triangle. Your own shape is drawn in the card. "Actual" shows the frequency that the board makes. "Frequency response" in the Tools card uses the square wave. |
| Roll view | In the Horizontal card: sample rate, time window, "Live", "Record", "Save data". A rate marked "· 8 bit" sends 8-bit values. With an analog input in use, the stream carries no logic lines. The line under the keys counts "lost" and "recorded". |
| Not here | Threshold knob (the lines are real pins), meter, counter, trigger types, keys of an instrument. |

The System card has these:

| Item | What happens |
| --- | --- |
| "Wired pins" (in "Instrument") | Type the pins that wires join, for example `a2+a4,a3+a5`: `+` joins, a comma starts the next group. Empty: no wires. The board keeps it, at most two groups. An unknown name gives "No such pin". |
| "Restart" (in "Instrument") | The board restarts. |
| Information line | Firmware version, the frequency of the crystal and the voltage of the analog supply. |
| "Firmware" | Writes a new `g431.bin` over USB. |

When the page connects ( [your settings when you connect](../README.md#your-settings-when-you-connect) ):

- The board tells the page enough to know whether it still has the settings of its start. If so, the settings saved in
  the browser go back with no question. If not, the board keeps its settings and the page shows them; if the saved
  ones differ, the card asks.
- A page that connects to a stopped board does not start it.
- After that, the knobs of the page follow what another program changes: the inputs and lines in use, time/div,
  horizontal position, acquisition, V/div of the inputs with an amplifier, trigger source (the digital line too), edge,
  level and mode, RUN/STOP and the generators. Two time/div can make the same sampling; then the page can show the next
  one.
- A calibration or new wired pins do not write over what another program has set.

## The analog front end

The front end adds what the bare chip does not have: a 1 MΩ input for an oscilloscope probe, negative voltages and
protection. It needs no change of the firmware.

> [!CAUTION]
> The values of this circuit are calculated. The circuit was not built and not tested on hardware.

| With the front end | |
|:--|:--|
| Channels | 2 |
| Range with a ×1 probe | ±14 V on the ×1 pin, ±3 V on the ×5 pin. With a ×10 probe ten times more |
| Input | 1 MΩ, about 20 pF, DC or AC |
| Channel 1 | ×1 pin A1, ×5 pin A3 |
| Channel 2 | ×1 pin A7, ×5 pin A6 |

![Which wire of the front end goes to which pin of the DevEBox board.](docs/hardware/wiring-frontend.svg)

1. Build the circuit: [docs/hardware/SCHEMATIC.md](docs/hardware/SCHEMATIC.md) has the
   [circuit](docs/hardware/schematic.svg), the parts and the steps of assembly. Test it before you connect it to the board.
2. With USB unplugged, connect 5V (the first pin of the left header), 3V3, GND and the four outputs: A1, A3, A7, A6.
3. Plug in USB. [Calibrate](docs/hardware/SCHEMATIC.md#calibration) the four pins and
   [trim](docs/hardware/SCHEMATIC.md#trim-the-input) the inputs with the square wave of B9.
4. Measure: the probe tip goes to the signal, the ground clip of the probe to the ground of the circuit. Choose the range
   with the input: A1 for ±14 V, A3 for ±3 V, A1 and A7 for two channels.

With four pins at once, each gets fewer samples per second than with two.

## Build and install

![Build, write the boot loader once, then write the firmware over USB.](docs/g431-install.svg)

### 1. Build

You need `arm-none-eabi-gcc` on `PATH` ( or `GCC_BIN=<its bin folder>/` ), `make`, `clang` for the two tools of the
computer, and the generated code of the protocol: run `AdHocAgent AdHocScope.cs` in `../common/protocol`
( [AdHocScope.md](../common/protocol/AdHocScope.md) says where it goes: the host `STM32G431` and the viewer ).

    make -C firmware

### 2. The boot loader, once

With a programmer on the SWD pins, for example an ST-Link and [probe-rs](https://probe.rs):

    probe-rs download --chip STM32G431CBTx --binary-format bin --base-address 0x08000000 firmware/build/boot.bin

After that no programmer and no button are needed.

### 3. Write a firmware over USB

    firmware\build\dfu.exe firmware\build\g431.bin

A running firmware of this folder restarts into the boot loader by itself. Else the board is in the boot loader when

* no whole firmware is in the flash, or
* K1 is held while RST is pressed and released, or K1 is pressed under the firmware ( see [Connect](#connect) ).

The LED D2 blinks 4 times a second there; under the firmware it is lit while a program is connected.
`dfu.exe --backup flash.bin` reads the whole flash, and `dfu.exe flash.bin` writes the firmware of such a copy back:
the boot loader and the calibration stay as they are on the board. We did not try the way back on the board. The vectors
of a firmware are written last: an interrupted update leaves none, and the board stays in the boot loader. The boot loader
in the ROM of the chip stays as it was: `PB8` to 3V3 and RST.

The [viewer can write it too](../README.md#update-the-firmware-from-the-page): choose `g431.bin`.

A firmware of your own: link it at `0x08001000`, keep the last 16 bytes of the RAM free, ask for the boot loader as
`firmware/boot/test/blink.c` does.

### What is in this folder

| | |
|---|---|
| `firmware/boot/` | the USB boot loader, the first 4 KB of the flash |
| `firmware/src/` | the firmware: `app.c` the connection, `scope.c` the packs, `acq.c`, `acq_core.c`, `inputs.c` the acquisition, `gen.c` the generators, `logic_enc.c` the digital stream, `store.c` the settings in flash, `usb.c`, `clock.c`, `chip.h` |
| `firmware/bench/` | a firmware that measures the converters, the reading of the pins and the USB |
| `client-web/` | the page the board had before the viewer |
| `tools/` | `dfu.c` writes a firmware over USB, `pipe.c` gives a program the bytes of the board ( Windows; `pipe.c` has a Linux part, not tried here ) |
| `test/` | `hello.mjs` drives the board and checks what it measures, `bench.mjs` prints the report of the bench |

### The earlier page

[The viewer](../README.md#the-viewer) drives this board. The page in `client-web/` was there before it:

    cd client-web
    node build.mjs

It makes one file, `client-web/dist/G431.html`. Open it in Chrome or Edge. `?demo` after its address shows it without a
board. `node build.mjs` takes `esbuild` from `node_modules`, or from the folder `ESBUILD` names. It saves and opens the
common data file of AdHocScope, has no component tester, and sets the board as its panel stands when it is opened. It
works through the gateway too, with the recording to the disk, the places an AI points at and **Show to AI**:

    adhocscope gw device=g431 page=dist/G431.html

Then open `http://localhost:8510/`.

## What was checked

Checked on the board with Windows 11, 2026-12-27:

* the boot loader: Windows binds WinUSB by itself; a firmware is written over USB, read back and started; an update cut
  after its first page leaves the board in the loader; a request to erase the loader is refused; K1 and K1 with RST
  lead to it. Once the computer did not show the loader after K1; it did not repeat, the cause is not known;
* `dfu.exe` restarts a running firmware into the loader without a button;
* `hello.mjs`: captures, the analog and the digital trigger, two converters in turn, averaging, your own waveform, the
  stream and the logic stream, the three overclock profiles, a write of the calibration to the flash. In one of the runs
  the stream of 500 kS/s in 8 bits lost a part of its samples and said how many.

The page: it builds, its tests pass, and it runs in the demo mode in Edge. It shows the captures of
the board through the gateway. Not checked: the page in a browser over WebUSB, so also the firmware update from the
page.

Also checked on the board, before the link lost its framing: `hello.mjs`; through the gateway, `adhocscope` looks, captures and
takes 3 s of the stream at 500 kS/s with nothing lost, the recorder records, and the page shows the signal, starts and
stops a recording, marks what the AI points at and sends it what is on the screen. The link has since become a plain
stream: the byte that names it, then packs back to back. Write this firmware before you use the page or `adhocscope` of
this folder: an older one sends frames, which they no longer read. The plain stream has not been tried on the board.

Not checked: any signal from outside on the pins ( the board measured only its own generators ), the input amplifiers,
the accuracy of the voltages, the button and the crash restart under this firmware, Linux, dfu-util.

### Try it

    node test/hello.mjs

The test talks to the board with the code that AdHoc writes for the viewer, and checks what the board measures on its
own generators. A part of its answer:

    capture of B1 and D9: 3450 samples at 988372.0625 /s; B1 548..3542, 999.9 Hz; D9 2000.1 Hz
    digital trigger on D9: rising edge at zero
    A0 alone: 5.313 Msps of 2 converters
    stream 500 kS/s, 12 bits: 500.2 kS/s came, lost 0, gaps 0, sine 1000.0 Hz
    logic stream 1 MS/s: 2012057 instants, 8048 edges ( 4000 a second of signal ), lost 0
    Core240: 3.158 Msps, ticks 240 MHz, sine read as 99.99 kHz
    OK

`hello.mjs` takes `esbuild` from `node_modules`, or from the folder `ESBUILD` names.

## Licenses and credits

The firmware uses no vendor library and no third-party code. The generated code uses the AdHoc runtime library, which
has the PolyForm Shield license. See [Licenses](../README.md#licenses) on the overview page.

The order of the pins in the drawing comes from the
[UHF RFID tag emulator of klks](https://github.com/klks/UHF-RFID-Tag-Emulator-Rev2).
