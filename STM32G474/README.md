# STM32G474

[AdHocScope](../README.md) · [What the board becomes](#what-the-board-becomes) · [Connect](#connect) · [Inside](#inside-and-specifications) · [Controls](#controls-on-this-instrument) · [Component tester](#the-component-tester) · [Build and install](#build-and-install)

A bare board with one STM32G474 microcontroller, a USB connector and pins, with no screen. With this firmware and a web
page it is an oscilloscope with 19 analog inputs, a logic analyzer with 16 lines and two signal generators, and there is
nothing to solder for that. A second firmware turns the same board into a tester of resistors, capacitors, coils, diodes
and transistors, with three probes that you solder.

<p align="center">
<a href="https://github.com/WeActStudio/WeActStudio.STM32G474CoreBoard"><img src="docs/device.svg" alt="A drawing of the STM32G474 board." width="260"></a>
</p>

The chip is an STM32G474CEU6. The board is presumably a
[WeAct STM32G474 Core Board](https://github.com/WeActStudio/WeActStudio.STM32G474CoreBoard). The crystal, the buttons and
the pins agree with it, but the exact model is not confirmed. The firmware uses no vendor library and no third-party code.

> [!IMPORTANT]
> - **Keep every pin between 0 V and 3.3 V.** The board has no protection, see [Connect](#to-your-circuit).
> - **The oscilloscope runs on a real board**, and its screen is the viewer. The measurements on this page are of December
>   2026. The latest change of the firmware (2 January 2027, how the packs go over USB) was built and tested on a
>   computer, not run on the board.
> - **The component tester has never measured a real part.** Its probe resistors were never soldered. Its ranges and
>   accuracies come from a simulator.
>
> What is the same for all instruments is in the [main README](../README.md): [the viewer](../README.md#the-viewer),
> [how to connect](../README.md#connect-an-instrument), [the gateway and the recorder](../README.md#the-gateway-and-the-recorder),
> [access for AI](../README.md#let-an-ai-use-it) and [every processing function](../README.md#every-processing-function).
> Here is only what is particular to the STM32G474.

## Contents

- [What the board becomes](#what-the-board-becomes)
- [Connect](#connect)
- [The analog front end](#the-analog-front-end)
- [Inside and specifications](#inside-and-specifications)
- [Functions on this instrument](#functions-on-this-instrument)
- [Controls on this instrument](#controls-on-this-instrument)
- [The component tester](#the-component-tester)
- [Build and install](#build-and-install)
- [What was checked](#what-was-checked)
- [Licenses and credits](#licenses-and-credits)

## What the board becomes

<p align="center">
<img src="docs/g474-becomes.svg" alt="The first firmware, with nothing to solder, makes the board an oscilloscope with 19 analog inputs, a logic analyzer with 16 lines and two generators. A second firmware makes it a component tester with three soldered probes, checked only on a simulator." width="830">
</p>

![The page shows a sine on an analog input and, below it, a pulse train on a logic line.](docs/screenshots/analog-and-digital.png)

A real board. The upper trace is a sine on the analog input A1. The lower trace is the logic line D12, which reads a
generator of the board.

### Read its own 1 MHz sine

![A sine of 1 MHz at 1 µs for each division, read by the same chip that makes it.](docs/screenshots/sine-1-mhz.png)

The DAC of the chip makes a 1 MHz sine on PB12, and its own ADC reads it back. The page shows 999.8 kHz. The converters
take up to 10.6 million samples each second here. The signal repeats, so the page puts many captures together into a grid
of 170 MS/s. This works for a repeated signal only.

### Stream to the computer

USB Full Speed is the narrow place. The board sends 890 to 905 KB each second.

| Stream | Without gaps, measured |
|:--|:--|
| Analog, 12 bits | 500,000 samples each second |
| Analog, 8 bits | 850,000 samples each second |
| 16 logic lines at 10 MHz | a square wave of up to 300 kHz on one line |
| 1 logic line at 18.9 MHz | a square wave of up to 300 kHz |
| Quiet logic lines | any rate up to 26.7 MHz |

The two analog rates count all inputs together. A faster stream does not stop. The board sends what the link takes and
counts the rest, so you see each gap.

Logic lines stay quiet most of the time, so the firmware can send only their changes. For each pack it takes the shorter of
two forms: the changes, or one bit for each line and sample.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>How much the change records save</b> (click to open)</summary>

The same encoder ran on a computer with generated signals. The values are KB each second.

| Signal | Every sample as 16 bits | What the board sends |
|:--|--:|--:|
| 16 quiet lines at 20 MHz | 40,000 | 10 |
| UART 115200 at 2 MHz, one line | 4,000 | 32 |
| I²C 400 kHz at 5 MHz | 10,000 | 329 |
| SPI 1 MHz, busy 30 % of the time, at 10 MHz | 20,000 | 720 |
| 16 different lines at 10 MHz | 20,000 | 1,072 |
| Noise on 8 lines at 2 MHz | 4,000 | 2,032 |

</details>

## Connect

### To the computer

Plug the USB connector of the board into a computer and open [the viewer](../README.md#the-viewer). It uses WebUSB, and
Windows installs the driver by itself. Through the [gateway](../README.md#the-gateway-and-the-recorder):

```
adhocscope gw device=g474
```

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Linux: the udev rule</b> (click to open)</summary>

Linux needs a udev rule for the running instrument (1209:0002; the component tester is 1209:0003) and for the boot loader
of the chip (0483:df11), which writes a new firmware. For example, in `/etc/udev/rules.d/60-g474.rules`:

```
SUBSYSTEM=="usb", ATTR{idVendor}=="1209", ATTR{idProduct}=="0002", TAG+="uaccess"
SUBSYSTEM=="usb", ATTR{idVendor}=="1209", ATTR{idProduct}=="0003", TAG+="uaccess"
SUBSYSTEM=="usb", ATTR{idVendor}=="0483", ATTR{idProduct}=="df11", TAG+="uaccess"
```

We did not try the board on Linux.

</details>

The two 1209 identifiers of the board are test numbers from [pid.codes](https://pid.codes). Get your own numbers before you
give the device to others.

### To your circuit

![The WeAct board with the function of every pin: inputs, logic lines, generator outputs, power and ground.](docs/hardware/wiring-bare.svg)

> [!WARNING]
> **Keep every pin between 0 V and 3.3 V.** A higher or a negative voltage damages the chip, and through it the USB port
> of your computer. Never connect mains voltage or anything with a connection to it.

You can start with no parts at all: a wire from your circuit to an input, and a wire between the grounds. To protect an
input against short spikes, add 100 to 220 Ω in series and a BAT54S diode pair to 3V3 and ground. These parts do not
protect against a lasting high voltage, and we did not test them.

1. Put the firmware on the board, see [Build and install](#build-and-install). Then unplug USB.
2. Connect **GND** of the board to the ground of the circuit that you measure. Connect this wire first and remove it last.
3. Connect **channel 1** to **A1** and **channel 2** to **A7**. The signal must stay between 0 and 3.3 V.
4. Connect **logic signals** to B0 to B15. They are D0 to D15. Switch the waveform generator off before you use B12. B8
   is also BOOT0: a signal that is high while the board starts brings it into the boot loader of the chip.
5. A **generator output** is A15 (square wave, 1 kHz from power-up) or B12 (waveform, for a load of 5 kΩ or more).
   Connect it to your circuit through 220 Ω, and connect the grounds.
6. Plug in USB, open the viewer and choose the inputs with their keys, for example A1 and A7.

A test without any circuit: one wire from A15 to A1 shows the square wave of the board.

The order of the pins is from the schematic of the
[WeAct STM32G474 Core Board](https://github.com/WeActStudio/WeActStudio.STM32G474CoreBoard), version 1.0, the short board.
We did not compare the drawing with a board in our hands, and the exact model of the board that ran the firmware is not
confirmed. **Compare the names that are printed on your board with the drawing before you solder.**

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Pins of the bare board and wires for faster sampling</b> (click to open)</summary>

| Function | Pin |
|:--|:--|
| Analog inputs | PA0…PA9, PB0…PB2, PB11…PB15, PC4 |
| Logic lines D0 … D15 | PB0 … PB15 |
| Square generator | PA15 |
| Waveform generator | PB12, for a load of 5 kΩ or more, with no protection. While it runs, B12 and D12 read it. |
| "Connected" LED | PC6, on the board |
| USB | PA11, PA12, the connector of the board |

More than one ADC can take one signal in turn. ADC1 and ADC2 share PA1 inside the chip. The others need a wire to PA1.

| ADCs on PA1 | Wire to PA1 | Samples per second, calculated (with overclock) |
|:--|:--|:--|
| 2 | none | 5.3 M (10.6 M) |
| 3 | PB13 | 8.5 M (17 M) |
| 4 | PB13, PB14 | 10.6 M (21 M) |
| 5 | PB13, PB14, PA8 | 14.2 M (28 M) |

Tell the instrument about the wires on the page (System, Instrument), for example `a1+b13+b14+a8`. It keeps them in its
flash memory. You can join other inputs in the same way.

A memory chip soldered to the empty footprint of the board takes PB0 and PB1. PB8 is the BOOT0 pin: nothing may hold it
high after a reset.

</details>

## The analog front end

A front end with a divider, protection and op-amps gives a 1 MΩ input for an oscilloscope probe, larger and negative
voltages.

> [!CAUTION]
> All front ends on this page are calculated. None was built or tested on hardware.

### The one that works with the firmware of today

The front end of the [STM32G431](../STM32G431/docs/hardware/SCHEMATIC.md) serves this chip too, on the same pins. It has
fixed ranges and no control wires. Each channel has two outputs, and you choose the range with the input.

| | ×1 pin, ±14 V | ×5 pin, ±3 V |
|:--|:--|:--|
| Channel 1 | A1 | A3 |
| Channel 2 | A7 | A6 |

![Which wire of the front end goes to which pin of the WeAct board.](docs/hardware/wiring-frontend.svg)

1. Build the circuit: [SCHEMATIC.md](../STM32G431/docs/hardware/SCHEMATIC.md) has the
   [circuit](../STM32G431/docs/hardware/schematic.svg), the parts and the steps of assembly. Test it before you connect it
   to the board.
2. With USB unplugged, connect 5 V (the pin **VCC** of header P1: this board has no pin named 5V), 3V3, GND and the four
   outputs: A1, A3, A7, A6.
3. Plug in USB. [Calibrate](../STM32G431/docs/hardware/SCHEMATIC.md#calibration) the four pins and
   [trim](../STM32G431/docs/hardware/SCHEMATIC.md#trim-the-input) the inputs with the square wave of A15.
4. Measure: the probe tip goes to the signal, the ground clip of the probe to the ground of the circuit. Choose the range
   with the input: A1 for ±14 V, A3 for ±3 V, A1 and A7 for two channels.

PA6 and PA7 are also pads of the empty footprint for a memory chip. If your board has a chip there, its chip select PB11
must stay high.

### Three designs with switched ranges

We also calculated and drew three variants with switched ranges.

> [!WARNING]
> **With the firmware of today these three do not work as drawn.** They need an offset voltage on PA4 and PA6, and the
> firmware keeps its converters for that inside the chip. B and C also need the shift register 74HC595 on PA9, PA10 and
> PB11, and no code drives it.

| | A: no chips | B: two op-amps for each channel | C: B plus a direct input |
|:--|:--|:--|:--|
| Ranges, full scale ±, ×1 probe | 0.26 V to 16.5 V | 0.7 V to 35 V | as B, and 35 mV to 1.75 V |
| Input | 1 MΩ to an offset voltage | 1 MΩ to ground | as B |
| Bandwidth, calculated | 13 MHz at ×1, 0.2 MHz at ×64 | 13 to 5.8 MHz | as B |
| Input noise RMS, calculated | 0.5 to 4 mV | 0.54 to 2 mV | 34 µV to 0.11 mV on the small ranges |
| Price of the parts, about | 2 $ | 12 $ | 22 $ |

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Schematics of the three front ends</b> (click to open)</summary>

Variant A: two dividers with protection diodes. The amplifiers are inside the chip.
[KiCad](docs/hardware/frontend-a.kicad_sch), [PDF](docs/hardware/frontend-a.pdf).

![KiCad schematic of variant A: two input channels, trigger input and generator outputs.](docs/hardware/frontend-a.svg)

Variant B: two op-amps and analog switches for each channel.
[KiCad](docs/hardware/frontend-b.kicad_sch), [PDF](docs/hardware/frontend-b.pdf).

![KiCad schematic of variant B: two channels, power supply, range control, trigger input and outputs.](docs/hardware/frontend-b.svg)

Variant C: variant B with a relay and a buffer for a direct input.
[KiCad](docs/hardware/frontend-c.kicad_sch), [PDF](docs/hardware/frontend-c.pdf).

![KiCad schematic of variant C: variant B plus relays and a buffer for each channel.](docs/hardware/frontend-c.svg)

Click a drawing to see it at full size. The values are calculated, not tested. The part lists and the calculations are in
[docs/hardware/ANALOG.md](docs/hardware/ANALOG.md).

</details>

## Inside and specifications

<p align="center">
<img src="docs/g474-inside.svg" alt="The analog pins go to five 12-bit converters, seven of them through an amplifier of the chip. DMA writes the samples and the 16 logic lines into 96 KB of memory. The processor triggers and sends over USB Full Speed to the page. PA15 gives a square wave, PB12 a waveform." width="830">
</p>

| Item | Value |
|:--|:--|
| Microcontroller | STM32G474CEU6: Arm Cortex-M4F at 170 MHz, 512 KB flash, 128 KB RAM |
| Converters | five 12-bit ADCs inside the chip, no external parts |
| Analog channels | 19: PA0…PA9, PB0…PB2, PB11…PB15, PC4. Take any set of them at once. |
| Logic analyzer | 16 lines, D0…D15 = PB0…PB15. A pin that you take as analog input is not a logic line. |
| Sample rate, one input | 5.3 MS/s on A0, A1, B0, B1, B11, B12, B14 and B15, and 2.8 MS/s on the others |
| One input, ADC overclock | 10.6 MS/s and 5.7 MS/s |
| One input, wires between pins | up to 14 MS/s, or 28 MS/s with overclock |
| All 19 inputs together | 0.7 MS/s on each, or 1.4 MS/s with overclock |
| Logic sample rate | 18.9 MHz, or 26.7 MHz with the core at 240 MHz |
| Repeated signals | a grid up to 16 times finer (equivalent time) |
| Analog bandwidth | not measured, see below |
| Resolution | 12 bits, finer in the Average mode |
| Record length | 49,152 samples, shared by the inputs that are on; the page asks for up to 32,768 |
| Time base | 1 µs to 1 s for each division |
| Vertical scale | 5 mV to 10 V for each division, and 10 times more with a ×10 probe |
| Input voltage | **0 … 3.3 V, with no protection on the board**. ±14 V with the [front end](#the-analog-front-end) (calculated, not built) |
| Input gain | ×1 … ×64 from the amplifiers in the chip, on PA1, PA3, PA7, PB0, PB12, PB13 and PB14 |
| Trigger | Auto, Normal, Single. Edge, level, hysteresis and position. An analog input or a logic line. |
| Square generator | PA15, 1 Hz to 85 MHz. You set the duty, with fewer steps at high frequencies. |
| Waveform generator | PB12, 1 Hz to 7 MHz: sine, triangle, sawtooth, square, noise, DC or your own table. At 7 MHz a period has about 2 points. |
| Connection | USB Full Speed with WebUSB. Windows needs no driver from you. |
| Screen | none: the page on a computer or a phone is the screen |

**Where the numbers come from.** The sample rates, the ranges and the generator limits follow from the firmware and the
clock of the chip. On a real board we measured capture up to 10.6 MS/s, logic sampling up to 26.7 MHz and the
[stream rates](#stream-to-the-computer). We did not try the wires between pins, the input amplifiers or the output on PA15.

**Analog bandwidth.** The pins go straight to the converters, with no amplifier and no filter in front. The pin, the
sampling capacitor and the resistance of your signal source set the limit. Use a source with a low resistance. A signal
above half the sample rate folds down to a false low frequency.

### How it does that

- **DMA does the sampling.** The converters write straight into 96 KB of capture memory. The processor does not touch a
  sample while it arrives.
- **Converters take turns.** Two ADCs read one pin half a period apart. Wires between pins let five of them work on one
  signal.
- **Hardware finds the edge.** On inputs with a comparator, a timer captures the trigger moment to one clock of the core,
  about 6 ns.
- **The hot loops run from the fast memory** of the core, and the CORDIC unit of the chip computes the sine table.

### Noise and overclock

We fitted a 1 kHz sine and measured the RMS of what remains, in steps of the 12-bit ADC. It includes the distortion of the
generator, so the real noise is lower.

| Samples each second | What runs | RMS, steps |
|:--|:--|:--|
| 1 million | one ADC, inside the datasheet | 3.9 |
| 5.3 million | two ADCs, inside the datasheet | 4.7 to 5.1 |
| 7.5 million | core at 240 MHz, ADC at 60 MHz | 5.8 |
| 10.6 million | ADC at 85 MHz | 8.0 to 8.2 |

> [!WARNING]
> **The fastest rates run the chip beyond its datasheet.** The page switches the overclock on by itself when you ask for
> more than the rated rate. The noise about doubles.

### It is small

The oscilloscope firmware of December 2026 took 70,804 bytes of the 510 KB flash. The protocol code and the AdHoc library
were 29,850 bytes of that. It used 29,424 bytes of RAM, next to the 96 KB of capture memory.

## Functions on this instrument

- 19 analog inputs and 16 logic lines, so every function for two signals and for logic lines works. Inputs are pins, any
  set of them; some have an amplifier, and each has its own probe factor.
- Overclock, wires fitted between pins so that converters share a signal, a custom wave from a file, a frequency sweep
  from a generator pin.
- The stream is 8 or 12 bits.
- No multimeter. The [component tester](#the-component-tester) is a second firmware with its own page.
- The driver of the AI tool for this board was built but not yet run on a board.

## Controls on this instrument

The controls that every instrument has are in [Controls and gestures](../README.md#controls-and-gestures). Here is what
is particular to the STM32G474. The keys of the board change no setting of the oscilloscope.

| Control | On the STM32G474 |
| --- | --- |
| Channels | One key for each analog pin (A0 to A9, B0 to B2, B11 to B15, C4) and the lines `D0` to `D15` (PB0 to PB15). A line whose pin is an analog input is greyed. "D0–D15" drops all the lines and brings them back, "All" takes all sixteen. |
| V/div | 5 mV to 10 V, times the probe (x1 or x10). On a pin with an amplifier (A1, A3, A7, B0, B12, B13, B14; the tooltip of the key says "with an amplifier") a finer scale raises the gain. |
| Coupling | DC, AC. |
| Vertical position | Moves the trace. On a pin with an amplifier it can change the gain too, so that the top of the screen still fits. |
| Acquisition | Sample, Average, Peak. With Sample and a smoothing other than Off, the board averages. Peak works for one or two analog inputs, at rates low enough for the processor; otherwise you get ordinary samples. |
| time/div | 1 µs to 1 s. |
| Overclock | No key. A time/div that needs more than the rated rate uses it. |
| Finer than the converters | No key. At a still faster time/div, a triggered, repeating signal is put together from several captures (equivalent time, up to 16 times). Not with logic lines or Peak. A signal that does not repeat shows as noise. |
| Trigger | AUTO, NORM, SINGLE. Rising, Falling. Force and 50 %. The source is an input or a line that is in use. With a line there is no level to set. On an input with a comparator, an edge must hold for one step between samples (1.5 µs at most): a shorter pulse does not trigger. |
| Generators | The "Generator" key opens one card with both. "OUTPUT" switches the square wave on PA15: 1 Hz to 85 MHz, duty. "WAVE" switches the waveform on PB12: 1 Hz to 7 MHz, sine, triangle, sawtooth, square, noise, DC or your own; amplitude and middle level 0 to 3.3 V; duty for square and triangle. Your own shape is drawn in the card. "Actual" shows the frequency that the board makes. "Frequency response" in the Tools card uses the square wave. |
| Roll view | In the Horizontal card: sample rate, time window, "Live", "Record", "Save data". A rate marked "· 8 bit" sends 8-bit values. With an analog input in use, the stream carries no logic lines. The line under the keys counts "lost" and "recorded". |
| Not here | Threshold knob (the lines are real pins), meter, counter, trigger types, keys of an instrument. |

The System card has these:

| Item | What happens |
| --- | --- |
| "Wired pins" (in "Instrument") | Type the pins that wires join, for example `a2+a4,a3+a5`: `+` joins, a comma starts the next group. Empty: no wires. The board keeps it, at most five groups. An unknown name gives "No such pin". |
| "Restart" (in "Instrument") | Hold it. The board restarts. |
| Information line | Firmware version, the frequency of the crystal and the voltage of the analog supply. |
| "Firmware" | Writes a new `g474.bin` over USB. |

Connection. The page follows the [common rule for your saved settings](../README.md#your-settings-when-you-connect). Here:

- A board that still has the settings of its start gets the saved settings with no question.
- A page that connects to a stopped board does not start it.
- The knobs of the page follow what another program changes: the inputs and lines in use, time/div, horizontal position,
  acquisition, V/div of the inputs with an amplifier, trigger source (the digital line too), edge, level and mode,
  RUN/STOP and the generators. Two time/div can make the same sampling; then the page can show the next one.
- A calibration or new wired pins do not write over what another program has set.

## The component tester

The same board with another firmware, in [tester](tester), and a page of its own. The board only drives the three probes
and reads them; the program on the computer or the telephone works out what the part is. `adhocscope` has no command for
it.

### What you solder

Each of the three probes is four resistors from four pins that meet at one point, with a BAV199 diode pair there to 3V3
and ground. One more such input serves the frequency counter on PA0, and a 3.6 V Zener diode protects the 3V3 rail. The
parts, the pins and the rules are in **[tester/SCHEMATIC.md](tester/SCHEMATIC.md)**. Read it first: a BAV99 does not fit,
the wires to the probes must be shorter than 10 cm, and a memory chip on the footprint of the board takes pins that the
tester needs.

> [!WARNING]
> **Discharge a capacitor before you connect it**: one charged to tens of volts burns the resistors, the diodes and the
> microcontroller. Test only parts that are out of their circuit, with nothing under voltage. The counter input takes logic
> of 0 to 3.3 V.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Schematic of the probes</b> (click to open)</summary>

[KiCad](docs/hardware/tester.kicad_sch), [PDF](docs/hardware/tester.pdf). Not built.

![KiCad schematic of the component tester: three probes of four resistors and a diode pair each, the input of the frequency counter and the protection of the supply.](docs/hardware/tester.svg)

</details>

### What it is made to measure

| Part | What it shows |
|:--|:--|
| Resistor, potentiometer | resistance; which pin of a potentiometer is the wiper |
| Coil | inductance and resistance of the winding |
| Capacitor | capacitance, ESR (from 0.5 µF), leakage |
| Diode, LED, Schottky, pairs | anode and cathode, forward voltage at three currents, reverse current, junction capacitance |
| Bipolar transistor | NPN or PNP, the three pins, gain, base-emitter voltage, leakage, a built-in diode |
| MOSFET | channel, the three pins, threshold, on resistance, gate capacitance, body diode |
| JFET | channel, gate, pinch-off voltage, saturation current |
| Thyristor, triac | pins, on-state voltage and gate voltage |
| Frequency counter on PA0 | frequency and duty |

Limits **on the simulator** (ideal models, so a real board will do worse): resistance 0.1 Ω to about 15 MΩ, capacitance
10 pF to 10 mF, inductance from 10 µH. It cannot measure, by the way it is built: Zener diodes and junctions above 3 V,
MOSFETs and IGBTs with a threshold of about 3 V or more, large thyristors and triacs, parts inside a circuit.

### Its page

The page identifies the part and draws it with its pins on the probes, measures between two probes (also again and again),
remembers a part and compares the next ones with it, counts frequency, calibrates the probes (first joined, then empty),
takes voice commands and speaks, and has 13 languages. A command line and a C# client are in
[tester/client-web](tester/client-web) and [tester/sdk/csharp](tester/sdk/csharp).

| Input | What happens |
| --- | --- |
| The KEY button of the board (PC13) | Identifies the part, as "Identify the part" does. |
| Space | The same, from the keyboard. |
| `r`, `c`, `l` | Measure "Resistance", "Capacitance and ESR", "Inductance". |
| `1`, `2`, `3` | Choose the pair of probes: 1-2, 1-3, 2-3. |
| `f` | Frequency counter on PA0, on or off. |
| `s` | Stop the measurement. |
| Esc | Closes the hints or the card. |

## Build and install

<p align="center">
<img src="docs/g474-install.svg" alt="Make the protocol code with AdHocAgent, build with make, flash with an ST-Link or through the boot loader of the chip (this replaces the firmware; back up first), plug in USB and open the page." width="830">
</p>

Install these tools first:

- Node.js 23 or newer, and `make`.
- The ARM GNU toolchain. We used version 15.2.
- A C compiler for the USB helpers.
- .NET 10 for AdHocAgent.

### Make the protocol code

The repository does not contain the generated code. Set up AdHocAgent as
[Get the code and build](../README.md#get-the-code-and-build) tells. For the oscilloscope run `AdHocAgent AdHocScope.cs`
in `common/protocol`. For the component tester run `AdHocAgent G474Tester.cs` in `STM32G474/tester/protocol`.

### Build the oscilloscope

In the folder `STM32G474`:

```bash
make -C firmware GCC_BIN=/path/to/arm-none-eabi-gcc/bin/
```

The firmware is `firmware/build/g474.elf` and `g474.bin`.

### Build the component tester

```bash
make -C tester/firmware GCC_BIN=/path/to/arm-none-eabi-gcc/bin/
cd tester/client-web && npm install && node build.mjs
```

The firmware is `tester/firmware/build/tester.elf` and `tester.bin`. The page is `tester/client-web/dist/index.html`.

### Flash the board

> [!WARNING]
> **A new firmware replaces the one that is on the board.** The board runs the oscilloscope or the tester, one at a time.
> To keep what is there now, make a backup first. The calibrations of both instruments stay in their own flash pages.

**With an ST-Link** and [probe-rs](https://probe.rs). This is how we flash our board:

```bash
probe-rs download --chip STM32G474CEUx --verify firmware/build/g474.elf
probe-rs reset --chip STM32G474CEUx
```

Just after `probe-rs reset` the debugger can disturb the crystal measurement. The board then runs from its internal clock
until the next reset. The tester goes on in the same way, with `tester/firmware/build/tester.elf`.

**Without a programmer,** use the boot loader inside the chip. We tried this way on our board too.

<details>
<summary><picture><img src="../docs/open-hand.svg" alt="" width="34" height="34" align="middle"></picture> <b>Flash over USB on Windows, and keep a backup</b> (click to open)</summary>

1. Hold the BOOT0 button, press and release RST, then release BOOT0.
2. In Device Manager, select the new device "DFU in FS Mode" (0483:df11).
3. Choose Update driver, then Browse, then Let me pick.
4. In the list of device types select **Universal Serial Bus devices** (not "controllers"). Then take the maker
   **WinUsb Device** and the model **WinUsb Device**. Do this once. The driver is part of Windows.
5. Build the flasher:

   ```powershell
   clang -O2 -o tools/dfu.exe tools/dfu.c -lwinusb -lsetupapi -ladvapi32 -luser32
   ```

6. Save what is on the board, the whole flash of 512 KB:

   ```powershell
   tools\dfu.exe --backup backup.bin
   ```

7. Write the new firmware:

   ```powershell
   tools\dfu.exe firmware\build\g474.bin
   ```

**To go back,** write the backup:

```powershell
tools\dfu.exe backup.bin
```

`dfu.exe` writes the program that is in the copy and leaves the last 8 KB of the flash alone. The calibrations are there,
so they stay as they are on the board. We did not try the way back on the board.

The boot loader is in the ROM of the chip, so a bad firmware does not remove it.

After the first time you need no buttons: `dfu.exe` asks the running instrument to restart into the boot loader. Close the
page and the command lines first. The tester has its own copy of the flasher in `tester/tools/dfu.c`, which asks the
running tester.

</details>

**From the page.** The [viewer can write `g474.bin`](../README.md#update-the-firmware-from-the-page) into the running
oscilloscope. We did not try this on the board.

## What was checked

On a real board, in December 2026:

- The oscilloscope: capture of 1, 2, 5 and 19 inputs, up to 10.6 MS/s with overclock; Average, Peak, analog and logic
  together; logic sampling up to 26.7 MHz; a trigger on an analog input and on a logic line, both edges; the
  [stream rates](#stream-to-the-computer) and the [noise](#noise-and-overclock); its own 1 MHz sine.
- With an earlier version of two inputs: a 1 kHz sine of 2 V from the generator of another instrument read 2.00 V of swing
  and 1000.0 Hz.
- The component tester, without anything soldered: USB, reading records, all nine drive pins of the probes switch, the
  frequency counter from 1 Hz to 500 kHz on edges from the chip itself, calibration kept in flash over a restart.

Not tried:

- Logic lines with a signal from outside (only a generator of the board), decoding of protocols on this board.
- Three to five converters on one signal, the input amplifiers, the output PA15.
- The page over WebUSB on a telephone, a long run, Linux.
- The front ends: none was built.
- The component tester with real parts, its frequency counter with an outside source, its page with the board, its flashing
  through the boot loader.

## Licenses and credits

- The firmware is written for this board. This repository has no license file of its own yet.
- The generated code comes with its `LICENSE-GRANT.md`. The AdHoc runtime library has the PolyForm Shield license.
- The drawing of the board was made for this project. The names of the board and the chip belong to their makers.
