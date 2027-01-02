# Analog front end for the STM32G431 and STM32G474

![The front end: one channel from the BNC socket to two converter pins, and the two supplies.](schematic.svg)

> [!CAUTION]
> The values are calculated with [calc.mjs](calc.mjs) (`node docs/hardware/calc.mjs`). The circuit was not built and not
> tested on hardware.

The same circuit serves both chips, on the same pins. Where to connect it:
[on the G431 board](wiring-frontend.svg), [on the G474 board](../../../STM32G474/docs/hardware/wiring-frontend.svg).
The designators of channel 2 are the designators of channel 1 plus 100, but U3B for U3A.

## What you get

| | |
|:--|:--|
| Input | 1 MΩ, about 20 pF, for a ×1 or ×10 probe. DC, or AC from 1.6 Hz with the switch SW1 |
| Range on the ×1 pin, ×1 probe | ±14 V, one step of the converter is 8.1 mV |
| Range on the ×5 pin, ×1 probe | ±3 V, one step of the converter is 1.6 mV |
| Bandwidth | above 10 MHz (estimate). The sample rate sets the limit, see [Limits](#limits) |
| Control wires | none |

With a ×10 probe the ranges are ten times larger.

## Why it is so simple

The bare chip takes 0 to 3.3 V. A front end has to do four things: lower a large voltage, move 0 V to the middle of the
converter, protect the pins and drive the converter from a low resistance.

The firmware of the G431 and G474 does not switch any part outside the chip. Therefore this circuit has no range switch.
Each channel has **two outputs with fixed ranges**, and you choose the range when you choose the pin: `ip a1` or
`ip a3`. The viewer and the tool turn the codes into volts with the calibration that the board keeps for each pin.

Leave the amplifiers of the chip at ×1. They amplify from ground, and here 0 V sits in the middle of the scale.

## How it works

1. R1, R2 and R3 take one tenth of the input. C2, C3 and the trimmer C4 keep this true at high frequencies.
2. D1 holds this point between −1.8 V and +3.3 V. Its leakage is very low.
3. U1A is a follower. R5, R6 and U1B add 1.65 V, so that 0 V at the input is the middle of the converter.
4. R9 and D2 protect the ×1 pin.
5. U3A amplifies five times around 1.65 V, for the ×5 pin. U3 runs from 3.3 V, so its output cannot leave the range of
   the pin.
6. U4 turns 5 V into −5 V, and U5 makes a clean −1.8 V from it.

| At the input | Voltage on the ×1 pin | Voltage on the ×5 pin |
|--:|--:|--:|
| −14 V | 0.26 V | at the lower end |
| −3 V | 1.35 V | 0.15 V |
| 0 V | 1.65 V | 1.65 V |
| +3 V | 1.95 V | 3.15 V |
| +14 V | 3.04 V | at the upper end |

## Pins of the board

| Front end | Board pin | Range |
|:--|:--|:--|
| CH1 ×1 out (after R9) | PA1 | ±14 V |
| CH1 ×5 out (after R13) | PA3 | ±3 V |
| CH2 ×1 out (after R109) | PA7 | ±14 V |
| CH2 ×5 out (after R113) | PA6 | ±3 V |
| +3V3 in (before FB1) | 3V3 | |
| 5 V in | 5V on the DevEBox board, VCC on the WeAct board | |
| GND | GND | |

## Parts

For two channels.

| Quantity | Designators | Part or value |
|--:|:--|:--|
| 3 | U1, U101, U3 | TLV3542 (SOIC-8) |
| 1 | U4 | TPS60403 (SOT-23-5) |
| 1 | U5 | TPS72301 (SOT-23-5) |
| 2 | D1, D101 | BAV199 (SOT-23) |
| 2 | D2, D102 | BAT54S (SOT-23) |
| 4 | R1, R2, R101, R102 | 453 kΩ, 1 %, size 1206 |
| 2 | R3, R103 | 100 kΩ, 0.1 % |
| 2 | R4, R104 | 1 kΩ |
| 4 | R5, R7, R105, R107 | 1.00 kΩ, 0.1 % |
| 8 | R6, R8, R11, R12, R106, R108, R111, R112 | 2.00 kΩ, 0.1 % |
| 2 | R9, R109 | 100 Ω |
| 2 | R10, R110 | 4.02 kΩ, 0.1 % |
| 2 | R13, R113 | 49.9 Ω |
| 1 | R14 | 34.0 kΩ, 1 % |
| 1 | R15 | 66.5 kΩ, 1 % |
| 2 | C1, C101 | 100 nF, 630 V |
| 2 | C2, C102 | 22 pF, 1 kV, C0G |
| 2 | C3, C103 | 160 pF, C0G |
| 2 | C4, C104 | 6 to 45 pF, trimmer |
| 3 | C5, C6, C7 | 1 µF |
| 1 | C8 | 2.2 µF |
| 1 | C9 | 10 µF |
| 5 | C10 to C14 | 100 nF: both supply pins of U1 and U101, pin 8 of U3 |
| 1 | FB1 | ferrite bead, about 600 Ω at 100 MHz |
| 2 | J1, J101 | BNC socket |
| 2 | SW1, SW101 | switch, one contact |

You can leave out C1 and SW1 and connect the BNC socket to R1. The page has its own AC coupling. The switch helps when a
small ripple rides on a large DC voltage, which would leave the range of the converter.

## Assembly, step by step

1. Solder the supply part: U4, U5, C5 to C8, R14, R15. Use a ground plane if you draw a board. Keep the wires short.
2. Give it 5 V and measure the output of U5. It must be between −1.75 and −1.85 V. U4 takes at most 5.25 V.
3. Solder both channels. Do not connect the four outputs to the board yet.
4. Connect GND, 5 V and 3V3 of the board. Connect each BNC center to its shell. All four outputs must be near 1.65 V.
   Before a calibration, up to 0.2 V away is normal.
5. Still with the inputs closed, check that no output is below 0 V or above 3.3 V. Then unplug USB.
6. Connect the four outputs to PA1, PA3, PA7 and PA6, and plug in USB.
7. [Calibrate](#calibration), then [trim](#trim-the-input).

A breadboard adds capacitance and noise. Expect a poor square wave on it.

## Calibration

The board keeps two numbers for each pin: `uv_per_code`, the microvolts of one step, and `zero_code`, the step that means
0 V. The [tool](../../../README.md#let-an-ai-use-it) writes them.

1. Save what the board has now:

   ```
   bs cal.txt
   ```

2. Open `cal.txt`. Each line begins with a name, then one number for each pin in the order A0 to A9, B0, B1, B2, B11,
   B12, B13, B14, B15, C4. So A1 is the 2nd number, A3 the 4th, A6 the 7th and A7 the 8th. Put these values there, in the
   lines `uv_per_code` and `zero_code`, and leave the other numbers:

   | Pins | uv_per_code | zero_code |
   |:--|--:|--:|
   | A1 and A7 (×1) | 8107 | 2048 |
   | A3 and A6 (×5) | 1615 | 2048 |

   Write the file into the board:

   ```
   bl cal.txt confirm=yes
   ```

3. **Zero.** Connect the input of the channel to ground and read `avg` of `m a1`. Call it `V0`. The new `zero_code` is
   `2048 + V0 × 1 000 000 / uv_per_code`. Write it into the file and load the file again. `avg` must now be near 0.
4. **Scale.** Connect a known DC voltage, for example a battery that you measured with a multimeter. Read `avg` again.
   The new `uv_per_code` is `uv_per_code × true voltage / avg`. Use 9 V for the ×1 pin and 1.5 V for the ×5 pin.
5. Do steps 3 and 4 for each of the four pins.

Without any calibration of your own, the values of step 2 give the zero within 0.4 V and the scale within 1.2 % (worst
case of the parts, calculated; typical parts are about 0.1 V off). With a ×10 probe, tell the board: `pb a1 10`.

## Trim the input

1. Connect the input (×1 probe or a short wire) to the square wave of the board: PB9 on the G431, PA15 on the G474. Both
   give 1 kHz from power-up.
2. Show A1 and turn C4 until the corners of the square wave are square: no peak and no slow rise.
3. Do the same for channel 2 with C104 and A7.
4. Then adjust the trimmer of a ×10 probe on the same square wave.

## Limits

| | |
|:--|:--|
| What it stands | a steady ±100 V on the input with a ×1 probe: about 0.1 mA through D1 (calculated). Measure only inside the range |
| What it does not stand | mains voltage, or a circuit connected to mains. A spark or a fast pulse of hundreds of volts |
| Ground | the ground of the circuit under test becomes the ground of your computer. There is no isolation |
| Aliasing | there is no filter before the converter. Above half of the sample rate (2.65 MHz at 5.3 MS/s) a signal appears at a false, lower frequency |
| Noise | the converter alone gives about 7 mV RMS on the ×1 pin and 1.5 mV on the ×5 pin (from 0.9 steps measured on a G431 board without this circuit) |
| Supply | about 40 mA from the 3V3 pin and 25 mA from 5 V |

Only a built circuit can tell the real bandwidth, the noise, the overshoot, the heat of the board's regulator and how
well the parts of your layout let the trimmer reach its point.
