# Analog front end of the STM32G474CEU6 oscilloscope

> [!WARNING]
> **Nothing on this page is built or measured.** All ranges, bandwidths and noise figures are calculated from datasheets.
> The script [calc.mjs](calc.mjs) does the calculation: `node docs/hardware/calc.mjs`.

The board is presumably a WeAct STM32G474 Core Board.

> [!WARNING]
> **With the firmware of today the three variants do not work as drawn.** They need an offset voltage on PA4 and PA6. The
> firmware does not put it there: `dac_set_mode` in `firmware/src/acq.c` connects those converters inside the chip only.
> B and C also need the 74HC595 on PA9, PA10 and PB11, and no code drives it. A front end that works today, with fixed
> ranges, is [the one of the STM32G431](../../../STM32G431/docs/hardware/SCHEMATIC.md); on this board see
> [its wiring](wiring-frontend.svg).
>
> The WeAct board has no pin named 5V. Its pins VCC carry the 5 V of USB after a diode.

The drawings are made with KiCad 10. Each variant is a KiCad project with a picture and a PDF:

| Variant | KiCad schematic | Picture | PDF |
|:--|:--|:--|:--|
| A: no external chips | [frontend-a.kicad_sch](frontend-a.kicad_sch) | [frontend-a.svg](frontend-a.svg) | [frontend-a.pdf](frontend-a.pdf) |
| B: two op-amps for each channel | [frontend-b.kicad_sch](frontend-b.kicad_sch) | [frontend-b.svg](frontend-b.svg) | [frontend-b.pdf](frontend-b.pdf) |
| C: B plus a direct input | [frontend-c.kicad_sch](frontend-c.kicad_sch) | [frontend-c.svg](frontend-c.svg) | [frontend-c.pdf](frontend-c.pdf) |

## Three variants

| | **A: no chips** | **B: low-cost op-amps** (recommended) | **C: B plus a direct input** |
|:--|:--|:--|:--|
| Ranges (full scale ±, ×1 probe) | 16.5, 8.3, 4.1, 2.1, 1, 0.52, 0.26 V | 35, 17.6, 7, 3.5, 1.76, 0.70 V | as B, and 1.75, 0.88, 0.35 V, 175, 88, 35 mV |
| Input | 1 MΩ, about 20 pF, **to an offset voltage** | 1 MΩ, about 17 pF, to ground | as B |
| Bandwidth, calculated | 13 MHz at ×1 to 0.2 MHz at ×64 | 13 to 5.8 MHz by the range | direct input: 13 to 5.8 MHz |
| Input noise, RMS | 4 mV at ±16.5 V, 0.5 mV at ±0.26 V | 2 mV at ±35 V, 0.54 mV at ±0.7 V | 0.11 mV at ±1.75 V, 34 µV at ±35 mV |
| ADCs for each channel | one, no interleaving | up to five on CH1 | as B |
| Supplies | 3V3 of the board | +3.3 V and −1.8 V from the 5 V of USB | also +5 V and −5 V |
| Maximum input | ±200 V | ±200 V | ±200 V. In the :1 position ±100 V DC |
| Price of the parts, about | 2 $ | 12 $ | 22 $ |
| Changes in the firmware | offset DAC, follower at ×1 | offset DAC, 74HC595 | the same and a relay bit |

The prices are approximate (LCSC, December 2026).

**Build B first.** You can add C later: the relay goes before the divider and the buffer before U1. Put jumpers at these two
places. Variant A uses the most common parts, but it needs changes in the firmware too.

For all three: **the ground of the instrument is the ground of USB and of your computer.** Do not connect mains, or a
circuit that is connected to mains, without USB isolation. The ±200 V limit includes a margin for the resistors and
capacitors. The switch SW101 must have the same voltage rating. Low-cost slide switches are rated 50 V: with them, use a
×10 probe.

## All variants: divider, protection, AC and DC

- **The divider** is compensated. Two 1206 resistors in series give the voltage rating, with one capacitor across them. The
  lower side has a resistor, a capacitor and a trimmer. To adjust, put the probe on the SQUARE output (1 kHz) and turn C104
  (C204) until the top of the square wave is flat.
- **AC/DC** is a switch across a 100 nF 630 V capacitor. The cut-off of the AC input is 1.6 Hz. The instrument does not know
  the position of the switch.
- **Protection:** a BAV199 from the divider tap to the supply rails, and 1 kΩ before the input. At 400 V, 0.4 mA flows
  through 950 kΩ, and the load of the rail takes it. Use a BAV199, not a Schottky diode. The leakage of a Schottky diode is
  microamperes, and on 50 kΩ of divider that is an error of volts at the input.
- **Negative voltages:** B and C have real ones, because they have a −1.8 V rail. In A, the offset lifts the whole tap.

## Variant A: only what is in the chip

The tap of the 1:10 divider goes to an op-amp in the chip: OPAMP1 for CH1 and OPAMP3 for CH2. The lower resistor does not
go to ground. It goes to a DAC output (PA4, PA6, **without the internal buffer**). The DAC voltage sets the zero. For gain
G you need `Vdac = 1.83 V / G`. So a bipolar signal needs no negative supply and no chips.

The price of this:

- A probe in the air shows the offset voltage, not zero. A source of 10 kΩ gives an error up to 18 mV.
- The tap has a high impedance (90 kΩ). So even ×1 goes through a follower to PA2 or PB1, with one ADC for each channel
  (2.8 MS/s without overclock).
- The datasheet allows a pin leakage up to ±150 nA, which is up to 136 mV at the input. It is usually much less.
  Calibration removes it, but it drifts with temperature.
- The op-amps in the chip have much noise (90 nV/√Hz at 10 kHz, and the calculation uses this value). They are not exact
  either: gain ±1 to 2 %, offset up to ±3 mV.

## Variant B: two op-amps for each channel

The chain of a channel is: divider 1:20, U1 (×1 or ×10), a summing node with the offset, U2 (×2, ×4, ×10), 49.9 Ω, ADC.

**Why TLV3542** (datasheet SBOS756A): 200 MHz at unity gain, 90 MHz gain bandwidth, 150 V/µs, 7.5 nV/√Hz, 3 pA input
current, rail to rail at input and output. Its supply of 2.5 to 5.5 V fits +3.3 V and −1.8 V. A part for the same
package is the OPA2354 (250 / 100 MHz, 6.5 nV/√Hz, more expensive). The offset of these op-amps is large (up to ±8 to
10 mV). The DAC and a calibration of each range remove it.

**Gain switching** uses a 74HC4053. The switch selects where the feedback comes from, so its resistance (about 70 Ω) is not
part of the gain. A 74HC595 drives it: three pins of the chip for both channels.

**The offset (trace position)** comes from the DAC on PA4 or PA6, added at node P:
`P = 0.472·V1 + 0.478·Vdac − 0.090 V`, and the ADC gets `G2·P`. For a zero in the middle, `Vdac` is 1.91 V at G2 = 2,
1.05 V at ×4 and 0.53 V at ×10. The calibration corrects the offset of the op-amps. Here the DAC is **buffered**.

**U2 has only the +3.3 V supply.** It cannot put a negative voltage, or more than 3.3 V, on the pin of the chip. So the
ADC inputs need no diodes. The working swing at the ADC is 0.1 to 3.2 V: the outer 4 % of the scale are the saturation of
the op-amp.

**Ranges**, calculated:

| U1 | U2 | Total | Input ± | Bandwidth | Input noise | One step |
|:--|:--|:--|:--|:--|:--|:--|
| ×1 | ×2 | 0.94 | 35 V | 13 MHz | 2 mV | 17 mV |
| ×1 | ×4 | 1.88 | 17.6 V | 12 MHz | 1.9 mV | 8.6 mV |
| ×1 | ×10 | 4.7 | 7 V | 7.5 MHz | 1.5 mV | 3.4 mV |
| ×10 | ×2 | 9.4 | 3.5 V | 7.4 MHz | 0.61 mV | 1.7 mV |
| ×10 | ×4 | 18.8 | 1.76 V | 7.1 MHz | 0.59 mV | 0.86 mV |
| ×10 | ×10 | 47 | 0.70 V | 5.8 MHz | 0.54 mV | 0.34 mV |

B and C do not use the amplifiers in the chip. The firmware keeps `Gain` at ×1, because they amplify from ground and would
clip a signal with the offset in the middle of the scale.

**Bandwidth and aliasing.** There is no filter for the sample rate. At 2.8 MS/s, all above 1.4 MHz folds down, as in each
oscilloscope with a bandwidth above half the sample rate. ADC interleaving, peak detection and equivalent time help. For
less bandwidth, solder C107: 33 pF gives about 2 MHz.

## Variant C: a direct input and a FET-input buffer

A relay for each channel takes the divider out. The input then goes, over 1 MΩ to ground, 1 kΩ and 100 kΩ with 10 nF in
parallel, straight to an AD8066 follower with ±5 V. This gives 20 times less noise on small signals, and this is the whole
gain of the variant. The bandwidth does not grow from it.

The AD8066 has a FET input, 7 nV/√Hz, 0.4 mV typical offset, picoamperes of input current, 120 to 145 MHz at unity gain
and 180 V/µs. It works as a follower, and the same TLV3542 amplify: at ×10 the AD8066 itself would be slower than they are.
The datasheet allows +2.4 V at the follower input with a +5 V supply. The signals here are up to ±1.75 V.

A 2N7002 drives the coil of each relay. Its gate has 100 Ω from the 74HC595 and 100 kΩ to ground. A 1N4148 is across the
coil.

The KiCad symbol of the relay does not use the pin numbers of Omron. Check the pins with a meter before you solder:

| Omron pin | 1 (+) | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
|:--|:--|:--|:--|:--|:--|:--|:--|:--|
| KiCad symbol | A1 | 12 | 11 | 14 | 24 | 21 | 22 | A2 |

## External trigger and outputs

- **EXT** (J5): 1 MΩ, divider 1:2, up to 6.6 V, to PA0 = COMP3. DAC3 sets the threshold, TIM5 (input 6) or TIM2 takes the
  moment for the frequency counter. No chips. A diode cuts a negative voltage.
- **GEN** (J6, PB12): in B and C a TLV3541 follower with 49.9 Ω, 0 to 3.2 V, for a load from 100 Ω. For a symmetrical
  signal, add an external capacitor. In A only 100 Ω, for a load of 5 kΩ or more.
- **SQUARE** (J7, PA15): in B and C a 74LVC1G17 buffer with 49.9 Ω. It is also the signal to adjust probes and dividers.

## Pins of the board

| Pin | Use | Firmware |
|:--|:--|:--|
| PA1, PB13 | ADC input of CH1 and CH2 | no change |
| PA4, PA6 | offset (DAC1_1, DAC2_1) | new: without buffer in A, with buffer in B and C |
| PA9, PA10, PB11 | 74HC595: SER, SRCLK, RCLK (B and C) | new. Change them only between captures |
| PA0 | external trigger (COMP3, threshold DAC3 channel 1, TIM5 TISEL = 6) | new |
| PA2, PB1 | outputs of the op-amps in the chip | needed only in A. PB1 is also the logic line D1 |
| PB12, PA15 | generators | no change |

The bits of the 74HC595: QA = 1 sets U1 to ×10, QA = 0 to ×1. QB = 1 sets U2 to ×2. With QB = 0, QC = 0 gives ×4 and
QC = 1 gives ×10. QD to QF do the same for CH2. QG and QH are the relays of CH1 and CH2: 1 selects the direct input. In the
packs of the protocol, `Vertical` then needs the range (0 to 5, in C also the direct input) and the offset. `Calibration`
needs volts for each code and the zero code for each channel and range.

**Interleaving and two channels.** Do not fit the wire from CH1 to PB13 of [SCHEMATIC.md](SCHEMATIC.md) while the CH2 output
is on PB13: two op-amps would drive each other. Use a three-pin switch: PB13 gets R216 or the CH1 output (after R116). PB14
and PA8 are free and need no switch.

**After power-on, the outputs of the 74HC595 are random** until the firmware writes zeros (and all the time in the
bootloader of the chip). So a relay can be on. Do not put more than ±100 V on the input until the instrument has started.

**Overlap with the component tester** ([tester.svg](tester.svg)): it uses PA4 and PA6 too. Put jumpers into the offset
circuit and take them out for the tester. Its frequency counter on PA0 is the same input as EXT. It uses PB14 for a probe,
and here PB14 is an interleaving wire.

## Parts

The designators of CH2 are those of CH1 plus 100.

### Variant A, two channels

| Designators | Part | Quantity |
|:--|:--|:--|
| J101, J201, J5, J6, J7 | BNC socket (J7 can be a pin) | 5 |
| SW101, SW201 | one-pole switch, voltage by the task | 2 |
| C101, C201 | 100 nF 630 V film | 2 |
| R101, R102, R201, R202 | 453 kΩ 1 % 1206 | 4 |
| C102, C202 | 22 pF C0G 1 kV | 2 |
| R103, R203 | 88.7 kΩ 0.1 % | 2 |
| C103, C203 | 180 pF C0G | 2 |
| C104, C204 | trimmer 5 to 30 pF | 2 |
| D101, D201, D301 | BAV199 | 3 |
| R104, R204 | 1 kΩ 1 % | 2 |
| R301 | 499 kΩ 1 % 1206 | 1 |
| R302 | 499 kΩ 1 % | 1 |
| C301 | 12 pF C0G | 1 |
| R303, R401 | 100 Ω | 2 |
| R402 | 220 Ω | 1 |

### Variant B, two channels

| Designators | Part | Quantity |
|:--|:--|:--|
| U1, U2 | TLV3542 SOIC-8 | 2 |
| U103, U203 | 74HC4053 SOIC-16 | 2 |
| U5 | LP5907-3.3 SOT-23-5 | 1 |
| U6 | TPS60403 SOT-23-5 | 1 |
| U7 | TPS72301 SOT-23-5 | 1 |
| U8 | 74HC595 SOIC-16 | 1 |
| U9 | TLV3541 SOT-23-5 | 1 |
| U10 | 74LVC1G17 SOT-23-5 | 1 |
| D101, D201, D301 | BAV199 | 3 |
| J101, J201, J5, J6, J7 | BNC socket (J7 can be a pin) | 5 |
| SW101, SW201 | switch | 2 |
| C101, C201 | 100 nF 630 V film | 2 |
| C102, C202 | 12 pF C0G 1 kV | 2 |
| C103, C203 | 200 pF C0G | 2 |
| C104, C204 | trimmer 6 to 45 pF | 2 |
| C107, C207 | 33 pF, do not fit (place only) | 0 |
| C108, C208 | 100 pF C0G | 2 |
| C301 | 12 pF C0G | 1 |
| R101, R102, R201, R202 | 475 kΩ 1 % 1206 | 4 |
| R103, R203 | 49.9 kΩ 0.1 % | 2 |
| R104, R204, R109, R209 | 1 kΩ 1 % | 4 |
| R105, R205 | 1.8 kΩ 0.1 % | 2 |
| R106, R206 | 200 Ω 0.1 % | 2 |
| R107, R207 | 4.99 kΩ 0.1 % | 2 |
| R108, R208 | 3.92 kΩ 0.1 % | 2 |
| R110, R210 | 24.9 kΩ 1 % | 2 |
| R111, R211 | 22 kΩ 1 % | 2 |
| R112, R212 | 499 Ω 0.1 % | 2 |
| R113, R213 | 249 Ω 0.1 % | 2 |
| R114, R214 | 150 Ω 0.1 % | 2 |
| R115, R215 | 100 Ω 0.1 % | 2 |
| R116, R216, R401, R402 | 49.9 Ω 1 % | 4 |
| R301 | 499 kΩ 1 % 1206 | 1 |
| R302 | 499 kΩ 1 % | 1 |
| R303 | 100 Ω | 1 |
| R1, R2 | 34.0 kΩ, 66.5 kΩ, 1 % | 2 |
| FB1 | ferrite bead 600 Ω | 1 |
| C1, C4 | 10 µF | 2 |
| C2, C3, C6, C7, C8 | 1 µF | 5 |
| C5 | 2.2 µF | 1 |
| C11 to C17, C105, C106, C109, C110, C205, C206, C209, C210 | 100 nF | 15 |

### Add-on for variant C, two channels

| Designators | Part | Quantity |
|:--|:--|:--|
| U301 | AD8066 SOIC-8 | 1 |
| K101, K201 | relay G6K-2F-Y, 5 V | 2 |
| Q1, Q2 | 2N7002 | 2 |
| D121, D221 | BAV199 | 2 |
| D122, D222 | 1N4148 | 2 |
| R121, R221 | 1 MΩ 1 % 1206 | 2 |
| R122, R222 | 1 kΩ 1206 | 2 |
| R123, R223 | 100 kΩ 1 % | 2 |
| R124, R224 | 1 kΩ 1 % | 2 |
| R125, R225 | 100 Ω | 2 |
| R126, R226 | 100 kΩ | 2 |
| C121, C221 | 10 nF 1 kV | 2 |
| C122, C123 | 100 nF | 2 |

## How to solder

- Make one side of the board a solid ground under all of the analog part. Put the divider, U1 and U2 in a row from the
  connector to the chip. Keep the digital wires (74HC595, square wave) away from the divider tap.
- Picofarads count at the divider tap: short tracks, no extra copper. Wash the flux off after soldering.
- Keep the wires to PA1 and PB13 short. Put the 49.9 Ω resistors at the op-amps.
- A breadboard without a solid ground does not give a bandwidth of megahertz.

Test in this order: supplies without the op-amps (+3.3, −4.7, −1.8 V), then the op-amps, the zeros of all ranges with the
input on ground, the divider compensation with a square wave, the gains with a known voltage, the bandwidth with a
generator.

## How to check an overclocked ADC

On an STM32F103, an overclocked ADC (64 MHz) showed a local nonlinearity up to 30 codes, against 1 code at the rated clock.
For the G474 this is unknown until measured. The datasheet (table 68: 60 MHz, VREF+ = 3 V, 25 °C, one ADC, single-ended)
gives these typical values: ENOB 10.6, differential nonlinearity 1.1 steps, integral 2.3.

Check on the board, with the front end disconnected:

1. Connect GEN (PB12) to PA1. Set a 37 Hz triangle from 0.1 to 3.2 V. It gives an even spread of codes.
2. At the rated clock, take at least one million samples (20 captures of 49,000). Make a histogram of the codes:
   `DNL = h[code] / mean − 1`, and `INL` is the running sum of `DNL`. Do it **for each of the five ADCs** by itself: the
   samples of a frame come in blocks by converter.
3. Do the same at each overclock step (Core208, Core240, Converters) with the same signal. The nonlinearity of the DAC is
   the same in all runs, so the difference between runs is what the overclock adds.
4. Spikes of `DNL` many times above the rated run, or steps of `INL` of tens of codes, mean that the overclock is not fit
   for measuring. Keep it then only to look at fast edges.

Without overclock: core 170 MHz, ADC 42.5 MHz. That is 2.8 MS/s for each ADC, 5.3 MS/s with two ADCs on CH1 (no wires),
and about 14 MS/s with five and wires. The accuracy is that of the datasheet, as far as the supply and the layout allow
(VREF+ on the WeAct board is its digital 3.3 V).

## What is not checked and where errors can be

- No circuit is built. The bandwidths count only the op-amps and 5 pF of stray capacitance at node P. A real board is
  worse.
- Check the stability of the op-amps with the 4053 switch in the feedback (its capacitance is on the inverting input) with
  an oscilloscope. If there is overshoot, put 2 to 5 pF across the upper part of the feedback chain.
- The pin numbers of the TLV354x, 74HC4053, TPS72301 and 74LVC1G17 come from their datasheets. Those of the 74HC595,
  LP5907, TPS60403 and BAV199 are the standard ones. Check them before you solder.
- The TLV354x allows at most 5.5 V between its supply rails (here 5.1 V). Do not change R1 or R2 by eye.
- The :1 position of variant C: ±100 V is a DC voltage. A high-frequency AC voltage goes through C121 and heats R122. Do not
  apply more than ±25 V of it. At overload, the AD8066 input goes about half a volt beyond its datasheet limit (rail +
  0.5 V), and R104 limits the current.
- Measure the 5 V of your board. The TPS60403 allows at most 5.25 V at its input.
- Public designs helped little: [FoxilloScope](https://github.com/elmot/FoxilloScope) uses only resistors and diodes, and
  [Oscilloscope in a Matchbox](https://www.instructables.com/Oscilloscope-in-a-Matchbox-Arduino/) uses a direct input and
  an LM358 for AC.
