# Inputs, outputs and wires of the bare board

This page follows from the datasheet and the reference manual of the STM32G474. **Treat it as calculated: most of it is not
checked on a board.** The board is presumably a WeAct STM32G474 Core Board (8 MHz crystal, VREF+ joined to 3V3, not checked).

## Without any part

| What | Pin | Levels |
|:--|:--|:--|
| 19 analog inputs | PA0…PA9, PB0…PB2, PB11…PB15, PC4 | 0 … 3.3 V |
| 16 logic lines D0 … D15 | PB0 … PB15 | 3.3 V (PB0, PB1, PB2 do **not** tolerate 5 V) |
| Square generator | PA15 | 0 / 3.3 V |
| DAC signal (sine, triangle and more) | PB12 | 0 … 3.3 V, up to 500 µA |
| "Connected" LED | PC6 | on the board |
| USB | PA11, PA12 | the connector of the board |

> [!WARNING]
> **The inputs have no protection.** A voltage below 0 V or above 3.3 V on any input damages the chip, and through it the
> USB port of your computer. Do not connect mains voltage, or anything with a galvanic connection to it.

A pin that you use as an analog input is not a logic line. PB12 is also the output of the DAC generator: while a signal
is on, input B12 and line D12 read the generator. The outputs of the amplifiers in the chip are read inside the chip and
take no pins.

A flash memory chip soldered to the empty footprint takes PB0 and PB1. USB takes PA11 and PA12. PB8 is BOOT0: nothing may
hold it high after a reset. Errata 2.10.1 of the chip: with gain, fast edges on PA3 and PB2 leak into the amplifiers, even
when the pins are analog. Disconnect the signal from these pins then.

## Wires: several converters on one input

The chip can take one signal with several ADCs in turn, so the sample rate grows. ADC1 and ADC2 share PA1 inside the chip.
The others need a wire to PA1:

| Converters on PA1 | Join to PA1 | Samples per second, calculated (with ADC overclock) |
|:--|:--|:--|
| 1 (with gain) | none | 2.8 M (5.7 M) |
| 2 (default) | none | 5.3 M (10.6 M) |
| 3 | PB13 | 8.5 M (17 M) |
| 4 | PB13, PB14 | 10.6 M (21 M) |
| 5 | PB13, PB14, PA8 | 14.2 M (28 M) |

Tell the instrument about the joined pins on the page (System, Instrument, field of joined pins: `a1+b13+b14+a8`) or with
the command `set join=a1+b13+b14+a8`. It keeps them in its flash memory. You can join other inputs in the same way.

For a repeated signal, the program on the computer puts many frames together into a grid up to 16 times finer (equivalent
time). The firmware tells where between two samples the trigger came, to one clock of the core.

The gain ×2 … ×64 comes from the op-amps in the chip. Then one converter takes the input.

## What to add

**A front end with a divider, protection and op-amps is calculated and drawn in [ANALOG.md](ANALOG.md)** (three variants
with part lists, not checked on a board). If the CH2 output of those drawings is on PB13, do not fit the wire from PA1 to
PB13. Use a switch. The measures below are simple ones, for when you have none of those parts.

1. **Protection (do this first).** A resistor of 100 to 220 Ω in series with the probe, and a BAT54S Schottky diode pair
   from the pin to 3V3 and ground. It helps against short spikes, not against a lasting voltage of more than a few volts.
2. **A probe for higher voltages.** A divider of 900 kΩ and 100 kΩ with compensation capacitors to ground, to PA1 (×10,
   0 … 33 V). The ADC reads a high impedance badly: take such an input through the amplifier in the chip (any scale more
   sensitive than 500 mV/div) or through an external follower.
3. **Negative voltages.** A bias of the middle at 1.65 V (two resistors), or an external amplifier with offset.

The pins of the component tester are in [tester.svg](tester.svg). Before you add parts, check that they do not overlap with
this page.
