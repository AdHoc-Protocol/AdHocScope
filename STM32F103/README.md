# STM32F103 Blue Pill

[AdHocScope](../README.md) · [What the board becomes](#what-the-board-becomes) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Build and install](#build-and-install)

A Blue Pill is a small board for the price of a coffee. With this firmware it becomes an oscilloscope with two
analog inputs, a logic analyzer with eight lines and a square wave generator. You can use the inputs and the lines one
at a time or all together. Plug the board into USB, open [the viewer](../README.md#the-viewer), and the signal is on
your computer or phone. Windows needs no driver, and the bare board needs no extra parts.

The board only takes samples, catches the trigger, switches its inputs and drives the generator. The page does the
rest.

<p>
<img src="docs/device.svg" alt="A pencil drawing of a Blue Pill board with an STM32F103C8 microcontroller and a USB connector." width="300"><br>
<sub><a href="https://www.st.com/en/microcontrollers-microprocessors/stm32f103c8.html">The chip at ST</a>.</sub>
</p>

> [!IMPORTANT]
> **What is the same for all instruments is in the [main README](../README.md):** [the viewer](../README.md#the-viewer),
> [its controls and gestures](../README.md#controls-and-gestures), [how to connect](../README.md#connect-an-instrument),
> [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the Blue Pill.
>
> **The firmware runs on a real board.** The pins of the bare board take only 0 to 3.3 V: read the warnings in
> [Connect](#connect) before you wire anything.

## Contents

- [What the board becomes](#what-the-board-becomes)
- [Connect](#connect)
- [Inside and specifications](#inside-and-specifications)
- [What this chip can do](#what-this-chip-can-do)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [The recommended analog input](#the-recommended-analog-input)
- [Build and install](#build-and-install)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What the board becomes

![A Blue Pill becomes an oscilloscope, a logic analyzer and a square wave generator on one USB cable.](docs/f103-becomes.svg)

The STM32F103 is an old and small chip: 72 MHz, 20 KB of RAM. This is what the firmware gets out of it.

- **Two converters read one input in turn**: 5.14 MS/s, far above the rating of the chip.
- **Eight logic lines at 6 MS/s**, moved to memory by the DMA hardware.
- **Turbo**: the chip is overclocked for one capture at a time, up to 9.14 MS/s of one input and 10.67 MS/s of the lines.
- **A stream without gaps**, up to 700 kS/s of one input in 8 bits. For the lines the board sends only the changes when
  that is shorter.
- **A trigger in hardware** for fast signals, and slow records that show while they run.
- **New firmware over USB**, with no programmer after the first time.
- **A circuit for an analog input** up to ±30 V, drawn and calculated, [not built](#the-recommended-analog-input).

![Sample rates with the normal clock and with Turbo, for each set of inputs.](docs/f103-speed.svg)

## Connect

> [!WARNING]
> Keep PA1, PA3 and PB8 to PB15 between 0 and 3.3 V. A negative voltage or a higher voltage can destroy the chip. The
> firmware turns on the pull-down resistors of the logic pins, so these pins do not accept 5 V.

> [!WARNING]
> The ground of the instrument is the ground of your computer. Do not connect it to mains power or to a circuit that has
> a connection to the mains.

![The Blue Pill with the function of every pin: inputs, logic lines, square wave output, power and ground.](hardware/wiring-bare.svg)

You need the board, a USB cable and a few wires with sockets.

1. Put the firmware on the board, see [Build and install](#build-and-install). Then unplug USB.
2. Connect a **G** pin of the board to the ground of the circuit that you measure. Connect this wire first and remove it
   last.
3. Connect **channel 1** to **A1** and **channel 2** to **A3**. The signal must stay between 0 and 3.3 V. A 100 Ω resistor
   in series and a BAT54S pair to 3.3 V and ground protect a pin against short spikes.
4. Connect **logic signals** to B8 to B15. They are D0 to D7: B8 is D0, B15 is D7.
5. The **square wave** comes out of **A8**. Connect it to your circuit through 220 Ω, and connect the grounds.
6. Plug in USB and open [the viewer](../README.md#the-viewer).

A test without any circuit: one wire from A8 to A1 shows the square wave of the board.

The names in the drawing are the names that are printed on the common Blue Pill. Clone boards can differ: compare before
you solder.

The page takes the board on the USB cable, or through the [gateway](../README.md#the-gateway-and-the-recorder):

    adhocscope gw device=f103

On Linux, USB access needs a udev rule, for the firmware (1209:0001) and for its boot loader (1209:0004), for example
in `/etc/udev/rules.d/70-bluepill.rules`. This was not tried here.

    SUBSYSTEM=="usb", ATTR{idVendor}=="1209", ATTR{idProduct}=="0001", TAG+="uaccess"
    SUBSYSTEM=="usb", ATTR{idVendor}=="1209", ATTR{idProduct}=="0004", TAG+="uaccess"

The two identifiers are test numbers from [pid.codes](https://pid.codes). Get your own numbers before you give the
device to others.

## Inside and specifications

![The signal path: inputs, two converters, DMA and memory, the processor, USB, the trigger and the generator.](docs/f103-inside.svg)

| Item | Value |
|:--|:--|
| Microcontroller | STM32F103C8: Cortex-M3, 72 MHz, 64 KB flash, 20 KB RAM, two 12-bit converters |
| Analog channels | 2: CH1 on PA1, CH2 on PA3 |
| Logic analyzer | 8 lines: D0 to D7 on PB8 to PB15 |
| Analog input voltage | 0 to 3.3 V on the bare board. Up to ±30 V with the [recommended input](#the-recommended-analog-input) |
| Logic input voltage | 0 to 3.3 V |
| Vertical resolution | 12 bits. Averaging gives finer values |
| Volts per division | 5 mV to 10 V, with a ×1 or ×10 probe setting and AC or DC coupling in the page |
| Time per division | 1 µs to 1 s. The ROLL view records for longer |
| Trigger | Auto, Normal or Single. Rising or falling edge of CH1, CH2 or any logic line, with hysteresis |
| Acquisition | Sample, Average and Peak (the last two without logic lines) |
| Generator | Square wave on PA8, 1 Hz to 36 MHz, adjustable duty cycle. The board reports the frequency that it makes |
| Link | USB full speed, seen as a WinUSB and WebUSB device |
| Screen | None. The LED on PC13 is on while a program is connected |

### Sample rates and record length

"MS/s" means millions of samples each second. Turbo is the mode with a [raised clock](#turbo-for-one-capture-at-a-time).

| Inputs in use | Sample rate | With Turbo | Samples in one capture, for each input |
|:--|--:|--:|--:|
| CH1 or CH2 | 5.14 MS/s | 9.14 MS/s | 6,000 |
| CH1 and CH2 | 2.57 MS/s | 4.57 MS/s | 2,900 |
| D0 to D7 only | 6 MS/s | 10.67 MS/s | 12,000 |
| One analog input and D0 to D7 | 1.71 MS/s | 3.05 MS/s | 3,900 |
| CH1, CH2 and D0 to D7 | 1.71 MS/s | 3.05 MS/s | 2,300 |

The first three rows were measured on a board. The last two rows come from the code. Average and Peak captures are
shorter. From 5 ms per division, a running capture uses half of the memory to refresh sooner. Press Single to get the
whole record.

### The gap-free stream

The ROLL view takes a stream without gaps. When the cable cannot keep up, the board counts the missed samples and tells
the page.

The list of rates in the page has both columns of this table. With a rate of the second one, some samples are lost.

| Inputs in use | Stream rates without a loss | Rates that lose samples |
|:--|:--|:--|
| One analog input | 1 kS/s to 700 kS/s. Above 400 kS/s with 8 bits | none |
| CH1 and CH2 | 1 kS/s to 350 kS/s. Above 200 kS/s with 8 bits | 400 and 700 kS/s, with 8 bits |
| D0 to D7 only | 1 kS/s to 6 MS/s. The board sends only the changes when that is shorter | none |
| One analog input and D0 to D7 | 1 kS/s to 200 kS/s | 350, 400 and 700 kS/s |
| CH1, CH2 and D0 to D7 | 1 kS/s to 100 kS/s | 200, 350, 400 and 700 kS/s |

A board carried 400 kS/s with 16 bits and 700 kS/s with 8 bits without a loss. The rates above 700 kS/s for the logic
lines were measured in an emulator, not on a board.

### Bandwidth of the bare board

The bare board has no amplifier and no filter. The signal goes from the pin straight to the converter. For this reason
the sample rate sets the limit of what you see.

| You want to see | Up to about |
|:--|:--|
| The shape of a signal (10 samples in each period or more) | 500 kHz. With Turbo 900 kHz |
| Only the frequency and the size of a sine wave | 1 to 2 MHz |
| An edge | One sample each 195 ns. With Turbo each 109 ns. A faster edge looks like a step |

These limits follow from the sample rates. Above half of the sample rate, a signal appears at a false,
lower frequency.

A sine wave of 2 V from a DSO-510 generator was measured on a board. From 10 Hz to 10 kHz its size stayed within 0.1 %.
At 20 kHz it was 0.3 % lower, and at 50 kHz 1.6 % lower, which can be the generator itself. Frequencies above 50 kHz
were not measured.

At high sample rates the converter looks at the pin for a very short time. Use a source with a low output resistance.

## What this chip can do

These are the methods that give the numbers above.

### Two converters in turn

For one analog input, both converters read the same pin in turn, with their clock at 36 MHz. The result is 5.14 MS/s.
This is interleave. It works by itself when one analog input is on and no logic lines, at 50 µs per division and
faster. With Average or Peak, it works at slow time bases too. The Horizontal card says when it is at work.
The data sheet promises 1 MS/s for one converter at 14 MHz. The firmware runs them far outside that rating, and a board
did it.

### Direct memory access

The DMA hardware moves each sample to memory by itself. For the eight lines this gives 6 MS/s. At 7.2 MS/s the transfer
fails. The sample memory is 12 KB.

### Turbo, for one capture at a time

![The board raises its clock in a pause of the USB cable, takes one capture and returns.](docs/f103-turbo.svg)

Keep **Turbo** on in the Horizontal card and choose a time base that needs more than the normal rate: 10 µs per division
and faster with one analog input, 20 µs with two or with logic lines alone, 50 µs with inputs and lines together. The
program that holds the USB cable gives the board a pause: the page itself, or the
[gateway](../README.md#the-gateway-and-the-recorder). In the pause the board raises its core to 128 MHz and its
converters to 64 MHz, takes one capture and returns to 72 MHz. The USB connection stays open. A board gave about 20
captures each second on a direct connection, and about 30 through the gateway at 5 µs per division. The stream of the
ROLL view does not use Turbo.

<img src="docs/card-turbo.png" alt="The Horizontal card of the page at 5 µs per division: Turbo is at work, both converters read the input in turn." width="360">

> [!WARNING]
> Turbo runs the chip far above the ratings of its data sheet (72 MHz core, 14 MHz converters). It was tried on one
> board. Your board can behave differently.

Turbo shows the shape of edges well, but it is less exact for volts:

- The firmware corrects the gain of the converters. On DC at 0.3, 1, 2 and 3 V the result matched the normal mode
  within 4 mV.
- Near one quarter and three quarters of the scale, an error of up to 30 codes of 4096 remains. Elsewhere it is about 10.
- In 10 minutes with 10,000 captures, the board connected again by itself 2 times. Each pause was about 1.5 s.
- For volts and spectrum, use the normal rates. There the error is about 1 code.

### A trigger in hardware

Above 500 kS/s, software cannot check each sample. The analog watchdog of the converter, or the edge of a logic pin,
catches the trigger.

A slow record does not make you wait. From 100 ms of record length, the page gets new pictures while the converters run
on. A record longer than 1 s appears while it fills.

### Compression of eight lines

Lines are quiet most of the time. In a stream of D0 to D7, the board codes each change as a line number and a time gap.
When that is longer than one byte for each sample, it sends the bytes. The choice is per block.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Bytes and processor cycles for 1000 samples</b> (click to open)</summary>

At 4 MS/s, the core has 18,000 cycles for 1000 samples. These numbers come from an emulator that counts Cortex-M3
cycles, not from a board.

| Signal on the lines | Changes | Cycles | Bytes instead of 1000 |
|:--|--:|--:|--:|
| Quiet | 0 | 2,033 | 0 |
| UART 9600 | 0 to 1 | 2,275 | 2 |
| UART 115200 | 14 | 4,113 | 22 |
| UART 921600 | 116 | 18,650 | 127 |
| I²C 100 kHz | 63 | 9,521 | 74 |
| I²C 400 kHz | 247 | 33,566 | 212 |
| SPI 250 kHz | 186 | 22,716 | 183 |
| SPI 1 MHz | 742 | 81,421 | 509 |
| 8 lines at 100 kHz | 98 | 9,287 | 94 |
| Noise on 8 lines | 3,991 | 284,100 | 2,303 |

At 4 MS/s, continuous I²C at 400 kHz, SPI at 1 MHz or UART at 921600 do not pass whole. Messages with pauses between
them pass. The core handles about 300,000 to 400,000 changes each second.

</details>

## Functions on this instrument

- Two analog inputs, `ch1` `ch2`, and logic lines `d0` .. `d7` ( `logic=on` ), so every function for two signals and for
  logic lines works.
- The generator is a square wave only: no sine sweep.
- The stream is 8 or 12 bits.
- At slow time bases a capture may come shorter than asked.
- The [Turbo](#turbo-for-one-capture-at-a-time) rates are for the web page, on its own USB or through the gateway. The
  commands of the tool measure at the normal rates, which are more exact for volts.
- The tool writes no calibration values. Its one write to the flash is the mark "Analog front end fitted".
- No multimeter.

## Controls on this instrument

The controls that every instrument has are in [Controls and gestures](../README.md#controls-and-gestures). Here is what
is particular to the Blue Pill. The board has no keys of its own for the oscilloscope: everything is done in the page.

| Control | On the Blue Pill |
| --- | --- |
| Channels | `CH1` (PA1), `CH2` (PA3), lines `D0` to `D7` (PB8 to PB15). "D0–D7" drops all the lines and brings them back, "All" takes all eight. |
| V/div | 5 mV to 10 V, times the probe (x1 or x10). Without a front end it only changes the drawing. With it, the page also picks the input range. |
| Vertical position | Without a front end it only moves the drawing. With it, the board moves the signal before the converter (DC coupling). |
| Coupling | DC, AC. |
| Acquisition | Sample, Average, Peak. With logic lines in use it is always Sample. With Sample, no lines and a smoothing other than Off, the board averages. |
| time/div | 1 µs to 1 s. |
| Turbo | A check box in the Horizontal card, on by default, kept in this browser. A time/div that needs more than the normal rate uses [Turbo](#turbo-for-one-capture-at-a-time). Off: the rates stay normal. |
| Trigger | AUTO, NORM, SINGLE. Rising, Falling. Force and 50 %. The source is an input or a line that is in use. With a line there is no level to set. |
| Generator | The "Generator" key opens it. "OUTPUT" switches the square wave on PA8. Frequency 1 Hz to 36 MHz, duty 1 to 99 %. "Actual" shows the frequency that the board makes. No amplitude or middle level: it is 0 to 3.3 V. "Frequency response" in the Tools card uses it. |
| Roll view | In the Horizontal card: sample rate, time window, "Live", "Record", "Save data". A rate marked "· 8 bit" sends 8-bit values. The list also has rates that the link cannot carry whole; the line under the keys counts "lost" and "recorded". |
| Not here | Threshold knob (the lines are real pins), meter, counter, trigger types, keys of an instrument. |

The System card has these:

| Item | What happens |
| --- | --- |
| "Analog front end fitted" (in "Instrument") | Tells the board that the [recommended input](#the-recommended-analog-input) is built. The board keeps it. |
| "Restart" (in "Instrument") | The board restarts. |
| "Firmware" | Writes a new `bluepill.bin` over USB. |

When the page connects ( [your settings when you connect](../README.md#your-settings-when-you-connect) ):

- The Blue Pill tells the page enough to know whether it still has the settings of its start. If so, the settings saved
  in the browser go back with no question. If not, the board keeps its settings and the page shows them; if the saved
  ones differ, the card asks.
- A page that connects to a stopped board does not start it.
- After that, the knobs of the page follow what another program changes: the inputs in use, time/div, horizontal
  position, acquisition, V/div and vertical position (with a front end), trigger source (the logic line too), edge, level
  and mode, RUN/STOP and the generator. Two time/div can make the same sampling; then the page can show the next one.
- A calibration, or "Analog front end fitted", does not write over what another program has set.

## The recommended analog input

The bare board takes only 0 to 3.3 V. This circuit is the recommended way to measure real signals: negative voltages,
higher voltages, small signals and a standard oscilloscope probe.

> [!CAUTION]
> The values of this circuit are calculated. The circuit was not built and not tested on hardware.

| With this input | |
|:--|:--|
| Input | 1 MΩ, about 20 pF, for a ×1 or ×10 probe, AC or DC coupling (AC from 1.6 Hz) |
| Full scale with a ×1 probe | ±30, ±15, ±6, ±3, ±1.5 and ±0.6 V |
| Bandwidth | 600 kHz, set by a second order Bessel filter before the converter |
| Channels | 2, sampled at the same instant |

![The circuit of the analog input for the Blue Pill.](hardware/schematic.svg)

A divider takes one twentieth of the signal, and two diodes protect the amplifier. An analog switch chooses one of six
gains. A filter removes high frequencies and moves the signal into the 0 to 3.3 V range of the converter. A PWM output
of the board sets the position of the trace.

### Connect it to the board

![Which wire of the front end goes to which pin of the Blue Pill.](hardware/wiring-frontend.svg)

1. Build the circuit of [hardware/SCHEMATIC.md](hardware/SCHEMATIC.md). Give it 5 V alone first and measure its two
   supplies: 3.3 V after U3 and −1.8 V after U4.
2. With USB unplugged, connect the power: **5V** and **G** of the board.
3. Connect the two signals: CH1 out to **A1**, CH2 out to **A3**.
4. Connect the control wires: **A4, A5, A6** to S0, S1, S2 of U2; **A7, B0, B1** to S0, S1, S2 of U102; **B6** to R16 and
   **B7** to R116.
5. Connect **A8** to the header J3, and **B8 to B15** to the header J2, if you want the probe compensation and the logic
   inputs on the front end.
6. Plug in USB. Open the System sheet, then Instrument, and check "Analog front end fitted". The board keeps this choice.
   The same firmware serves the board with and without the circuit.
7. Connect the probe to the square wave of PA8 (J3). Adjust the trimmer capacitors C5 and C105 until the corners of the
   square wave are square.
8. Measure: the probe tip goes to the signal, the ground clip of the probe to the ground of the circuit.

All parts and their values are in [hardware/SCHEMATIC.md](hardware/SCHEMATIC.md). The drawing is
[hardware/schematic.svg](hardware/schematic.svg), also as a [PDF](hardware/schematic.pdf) and as a
[KiCad project](hardware/bluepill-frontend.kicad_sch).

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Main parts and pins</b> (click to open)</summary>

| Part | What it does |
|:--|:--|
| TLV3542, two amplifiers | Buffer with a switched gain, then the filter |
| 74HC4051 | Chooses one of six gains. The resistance of its switches does not change the gain |
| BAV199 | Protects the input. Very low leakage |
| BAT54S | Protects the converter pin |
| LP5907-3.3 | Clean 3.3 V for the analog parts, from the 5 V of USB |
| LM27761 | −1.8 V, so that the zero of the input is the real ground |

Each channel has its own amplifiers, switch and diodes. Both channels share the two supplies.

| Pin | Purpose |
|:--|:--|
| PA1, PA3 | CH1 and CH2 into the converter |
| PA4, PA5, PA6 | Range of CH1 |
| PA7, PB0, PB1 | Range of CH2 |
| PB6, PB7 | Zero voltage of CH1 and CH2 (PWM at 20 kHz) |
| PA8 | Square wave generator |
| PB8 to PB15 | 8 logic inputs |
| PA11, PA12 | USB |

</details>

## Build and install

![Build, save the old program, flash once with an ST-Link, later over USB.](docs/f103-install.svg)

You need:

- a Blue Pill board with an STM32F103C8 and an ST-Link V2 programmer,
- `arm-none-eabi-gcc` and `make` for the firmware,
- Node.js 23 or newer for the page,
- AdHocAgent (it needs .NET 10) and your personal volatile UUID for the protocol code.

A board with an STM32F103C8 of revision 0x2003 was used. Boards with copies of this chip from other makers were not
tried.

### 1. Build the firmware

```sh
make -C firmware
```

If the compiler is not on the `PATH`, set `GCC_BIN` to its `bin` folder, with a slash at the end.

It makes two files in `firmware/build`:

| File | What it is |
|:--|:--|
| `bluepill-full.bin` | The boot loader and the firmware. Write it with the ST-Link |
| `bluepill.bin` | The firmware alone. The boot loader takes it over USB |

### 2. Save the old program

> [!WARNING]
> Flashing erases the program that is on the board now. If you want to keep it, read it first. A board with read
> protection cannot be read, and removing the protection erases it.

With the ST-Link tools:

```sh
st-flash read backup.bin 0x08000000 0x10000
```

To go back later, write this file with `st-flash write backup.bin 0x08000000`. The chip has a boot loader in ROM, so you
can always flash it again.

### 3. Flash

You need the ST-Link once. Connect it to the SWD pins of the board. Then run:

```sh
probe-rs download --chip STM32F103C8 --protocol swd --binary-format bin --base-address 0x08000000 firmware/build/bluepill-full.bin
```

`make -C firmware flash` does the same and resets the board. It expects an ST-Link V2.

Do not write `bluepill.bin` or `bluepill.elf` alone into an empty board: without the boot loader it does not start.

### 4. Later versions go over USB

On Windows, with no programmer and no button. `make -C firmware` also builds the tool, `firmware/build/dfu.exe` (from
[tools/dfu.c](tools/dfu.c), with clang). Close the viewer first. Then run:

```sh
firmware/build/dfu.exe --backup backup.bin firmware/build/bluepill.bin
```

It asks the running oscilloscope to restart into its boot loader, reads the whole flash into `backup.bin`, writes the
firmware, reads it back and starts it. The boot loader and the calibration stay. To go back, give it the file of the
backup: `dfu.exe backup.bin`.

If an update was interrupted, the board stays in the boot loader: run the command again. If the firmware does not answer
at all, set the BOOT1 jumper to 1, press reset and run the command. Then put the jumper back to 0.

The [viewer can do this too](../README.md#update-the-firmware-from-the-page): choose `bluepill.bin`.

## What was checked

The firmware runs on a board, and its screen is the viewer. Through the gateway the board gave 9.14 MS/s of one input
at 5 µs per division, and 5.14 MS/s with Turbo off. The link of the packs, a plain stream with no frames, was checked
on the board too.

| What | Result |
|:--|:--|
| Noise of a constant voltage | 2.3 to 2.6 codes of 4096 at all rates. With Average 0.6 to 1 code |
| Captures of 1000 samples | 22 each second |
| Flash | The firmware takes 51,964 bytes of 59 KB. The boot loader has the first 4 KB, the last kilobyte keeps the calibration |
| RAM | 20,376 bytes of 20,480 |
| Share of AdHoc | About 22,000 bytes of flash are the protocol code and its library |

The speeds and the noise were measured on a board with an earlier build of this firmware. The memory sizes are of the
current build.

Not checked, or only in an emulator:

- CH2 alone, the mixed mode, the compressed line stream and the slow live record ran in the emulator only.
- The logic stream above 700 kS/s was measured in an emulator.
- The [recommended analog input](#the-recommended-analog-input) was not built.
- The driver of the tool was checked against an emulated firmware, not yet on a board.
- Clone chips, Linux.

An input with nothing connected shows a pattern of about 0.15 V with a period of 4 samples. That is interference on the
pin itself.

## Licenses and credits

The firmware is not based on another firmware.

The generated code uses the AdHoc runtime library, which has the PolyForm Shield license. See
[Licenses](../README.md#licenses) on the overview page.
