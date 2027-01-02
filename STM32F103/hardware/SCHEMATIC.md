# Analog front end

![The analog front end of both channels, the Blue Pill and the two supplies.](schematic.svg)

The values are calculated. The circuit is not yet tested on hardware.

The drawing is made with KiCad 10: [bluepill-frontend.kicad_sch](bluepill-frontend.kicad_sch). The same sheet is in [schematic.pdf](schematic.pdf).
The designators of channel 2 are the designators of channel 1 plus 100.

## What you get

| | |
|:--|:--|
| Input | 1 MΩ, about 20 pF, for a ×1 or ×10 probe, DC or AC coupling (1.6 Hz) |
| Ranges (full scale, ×1 probe) | ±30, ±15, ±6, ±3, ±1.5, ±0.6 V |
| Bandwidth | 600 kHz (second order Bessel filter before the ADC) |
| Channels | 2, sampled at the same time |

## Why these parts

| Part | Function | Why this part |
|:--|:--|:--|
| TLV3542 (U1) | buffer with switched gain, then filter | 100 MHz, 150 V/µs, 3 pA CMOS input, rail to rail |
| 74HC4051 (U2) | selects the tap of the feedback divider | the resistance of the switch does not change the gain |
| BAV199 (D1) | input protection | leakage of a few picoamperes |
| BAT54S (D2) | protection of the ADC pin | low forward voltage |
| R1 + R2, R3 | divider 1/20.1 | two resistors in series for the voltage rating |
| C2, C3, C4, C5 | compensation of the divider | adjust C5 with the square wave of PA8 |
| R5 to R10 | gain 1, 2, 5, 10, 20, 50 | 249, 150, 49.9, 24.9, 15 and 10 Ω |
| R11 | keeps the feedback loop closed | the loop stays closed while the gain switches |
| R16, R17, C9, C10 | zero position of the trace from PWM | no DAC is necessary |
| LP5907-3.3 (U3) | +3.3 V for the analog part | low noise |
| LM27761 (U4) | −1.8 V | the zero of the input is the true ground |

The output of the filter is `Vadc = 2 · Vp − G · Vin / 20.1`, where `Vp` is the zero voltage and `G` is the gain. The
firmware turns the codes back, so they rise with the input voltage.

The feedback resistors of the LM27761 give `−1.22 V × (237 kΩ + 499 kΩ) / 499 kΩ = −1.8 V`.

Put 1 µF and 10 nF at the pins VDDA and VSSA of the STM32. They filter the reference of the ADC.

## Parts

| Quantity | Designators | Part or value |
|--:|:--|:--|
| 1 | A1 | Blue Pill board, STM32F103C8T6 |
| 2 | U1, U101 | TLV3542 |
| 2 | U2, U102 | 74HC4051 |
| 1 | U3 | LP5907MFX-3.3 |
| 1 | U4 | LM27761 |
| 2 | D1, D101 | BAV199 |
| 2 | D2, D102 | BAT54S |
| 2 | R1, R101 | 442 kΩ, 1 % |
| 2 | R2, R102 | 511 kΩ, 1 % |
| 2 | R3, R103 | 49.9 kΩ, 0.1 % |
| 6 | R12 to R14, R112 to R114 | 1 kΩ, 1 % |
| 2 | R4, R104 | 1 kΩ |
| 2 | R5, R105 | 249 Ω |
| 2 | R6, R106 | 150 Ω |
| 2 | R7, R107 | 49.9 Ω |
| 2 | R8, R108 | 24.9 Ω |
| 2 | R9, R109 | 15 Ω |
| 2 | R10, R110 | 10 Ω |
| 2 | R11, R111 | 100 kΩ |
| 2 | R15, R115 | 100 Ω |
| 4 | R16, R17, R116, R117 | 10 kΩ |
| 1 | R21 | 237 kΩ, 1 % |
| 1 | R22 | 499 kΩ, 1 % |
| 2 | C1, C101 | 100 nF, 630 V |
| 2 | C2, C102 | 15 pF, 1 kV, C0G |
| 2 | C3, C103 | 220 pF, C0G |
| 2 | C4, C104 | 33 pF, C0G |
| 2 | C5, C105 | 6 to 45 pF, trimmer |
| 2 | C6, C106 | 360 pF, C0G |
| 2 | C7, C107 | 120 pF, C0G |
| 2 | C8, C108 | 150 pF, C0G |
| 7 | C9, C10, C21, C22, C24, C109, C110 | 1 µF |
| 8 | C11 to C14, C111 to C114 | 100 nF |
| 2 | C23, C25 | 4.7 µF |
| 1 | C26 | 2.2 µF |
| 2 | J1, J101 | BNC socket |
| 1 | J2 | header, 9 pins: logic inputs |
| 1 | J3 | header, 2 pins: probe compensation |
| 2 | SW1, SW101 | switch: AC or DC coupling |

## Pins of the Blue Pill

| Pin | Use |
|:--|:--|
| PA1, PA3 | CH1 and CH2 to the ADC |
| PA4, PA5, PA6 | range of CH1 (S0, S1, S2) |
| PA7, PB0, PB1 | range of CH2 |
| PB6, PB7 | zero voltage of CH1 and CH2 (PWM, 20 kHz) |
| PA8 | square wave generator |
| PB8 to PB15 | 8 logic inputs, 0 to 3.3 V. Do not apply 5 V: the firmware enables the pull-down resistors |
| PA11, PA12 | USB |

Some Blue Pill boards have a wrong pull-up resistor on USB D+ (R10 of 10 kΩ or 4.7 kΩ). Use 1.5 kΩ.

## Without the front end

The board works without these parts. PA1 and PA3 then take 0 to 3.3 V directly. The firmware is the same: the
calibration says whether the front end is there.

> [!WARNING]
> Do not connect the instrument to mains voltage, or to a circuit that is connected to mains, without USB isolation.
> The ground of the instrument is the ground of the USB port, and thus of your computer.
