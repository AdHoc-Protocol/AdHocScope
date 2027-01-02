# What to solder to the STM32G474CEU6 board

Three identical probes, a frequency counter input and power protection. The board needs no modification, and you cut no
traces.

## A probe (three times)

The example is for TP1; TP2 and TP3 are the same, with the pins from the table.

```
   PC4 ──[ 100 Ω 1 %    ]──┐
   PB9 ──[ 680 Ω 0.1 %  ]──┤
   PA4 ──[ 470 kΩ 0.1 % ]──┼──●──────── probe TP1 (terminal, hook, ZIF socket)
   PA3 ──[ 470 Ω 1 %    ]──┘  │
                              ├──▶|── 3V3      BAV199: a diode up, with its cathode on 3V3
                              └──|◀── GND      and a diode down, with its anode on GND
```

The four resistors of a probe meet at one point: this is the probe. The middle point of the BAV199 connects there too.

| Probe | 100 Ω | 680 Ω | 470 kΩ | 470 Ω (reading) |
|---|---|---|---|---|
| TP1 | PC4 | PB9 | PA4 | PA3 |
| TP2 | PC10 | PB10 | PA5 | PA7 |
| TP3 | PC11 | PB15 | PA6 | PB14 |

## Frequency counter input

```
   input ──[1 kΩ]──●──── PA0
                   │
              BAV199 to 3V3 and GND
```

The signal has logic levels of 0…3.3 V. Nothing above 3.3 V and nothing negative.

## Power protection

A 3.6 V Zener diode (or a 3.3 V suppressor) between 3V3 and GND, one for everything: a charge that comes to a probe goes
through the BAV199 into the 3V3 rail, and without the Zener diode it would raise the rail.

## Parts list

| Part | Quantity | Why this one |
|---|---|---|
| 680 Ω 0.1 % | 3 | the main resistance references |
| 470 kΩ 0.1 % | 3 | references for large resistances and capacitances |
| 100 Ω 1 % | 3 | a hard drive: ESR, inductance, thyristors |
| 470 Ω 1 % | 3 | protection of the ADC input |
| 1 kΩ | 1 | protection of the frequency counter input |
| BAV199 | 4 | protection diodes with a low leakage current (picoamps); a BAV99 does not fit: its leakage is hundreds of nanoamps |
| Zener diode 3.6 V, 0.5 W | 1 | the 3V3 rail |
| terminals, hooks or a ZIF socket | 3 contacts | probes |

Keep the wires from the board to the probes shorter than 10 cm: each centimeter adds capacitance.

## The other pins

- The **button** on the board (PC13) is "identify the part".
- The **LED** on the board (PC6) is on while a console is connected.
- PB8 (BOOT0) is not used.

## If the oscilloscope is soldered on the same board

The tester needs pins that are also in the input stage of the oscilloscope (`../docs/hardware/ANALOG.md`):

| Pin | In the oscilloscope | What to do |
|---|---|---|
| PA4, PA6 | offset of the traces | jumpers: disconnect them while you use the tester |
| PA0 | external trigger EXT (1:2 divider and protection, up to 6.6 V) | the tester reads PA0 as a digital input, so a signal through EXT needs 4.6 V or more; for 3.3 V logic, disconnect the divider (reading through the comparator COMP3 with a threshold would remove this limit, but the firmware does not have it) |
| PB14 | jumper for ADC interleaving with PB13 (needed only with 4-5 ADCs on CH1) | remove it |

Extra SPI/QSPI memory, if it is soldered on the board, takes PA6, PA7 and PB10: then you cannot build the tester on this
board. The easiest way is to give the tester a board of its own.

## Rules

- **Discharge a capacitor before you connect it.** The instrument discharges only what it charged itself, or what is no
  higher than 3.3 V. A capacitor charged to tens of volts burns the resistors, the diodes and the microcontroller.
- Only parts that are out of the circuit. Nothing under voltage.
