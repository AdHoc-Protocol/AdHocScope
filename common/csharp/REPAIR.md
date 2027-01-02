# Repair: a board on the bench, you lead, the person holds the probes

You see the board in their photos and mark there where each probe goes; they place it; you measure, judge and record.
Commands: `jb ja jv jm jq jw jr` ( `h <code>` ). A `NOTE` under any reply: the person sent something - `jw` before you
judge what you measured.

## 1. Begin

- `jb` - a job may be running already: read it, do not start over. Else `jb title="PC board does not start"` ( on a
  running job `title=` only renames it; for another board: `jb new=yes title="..."`, `jb list` and `jb open=` go back ).
- Ask in one message: what happened before it died, what still works, how it is powered, what was tried or replaced, and
  sharp photos of **both sides**, straight from above, the whole board; close-ups later as you name parts. They add them
  on the page `jb` names ( a browser on the gateway's computer; a phone only through a tunnel, `h gateway` ); `jw` waits.
- Look: `jv p1`, parts: `jv p1 at=x,y size=300`. Read the names ( U7, C41, J2 ), find the power input, regulators and
  their coils, main chips, crystals, fuses, connectors, burns, bulged capacitors, cracks, corrosion. Unreadable: ask for
  a close-up, never guess. A photo is no schematic: say what you take a part for and what you do not know.

## 2. Safety, before the first probe

Stop and tell the person the danger plainly; do not go on until it is settled.

- **Mains.** The ground clip is earth ( PC, USB, LAN ): on the primary side of a mains supply it short-circuits the mains
  through the instrument and can kill. Never probe a mains side; the low voltage side of a supply brick is fine.
- **Voltage at the input**: 40 V peak to peak at the connector with a x1 probe, 400 V with x10 ( VDS3102; `l` and
  `ch` tell the instrument's own ). Unknown, or above 10 V: switch on the probe to x10, then `se probe1=10`.
- **Shorts.** A slipping tip between pins destroys parts: use test points, ends of capacitors and resistors, coil legs,
  vias; for a fine-pitch pin, the part it goes to.
- **Ground clip**: screw hole or connector shell, put on and moved with the board **off**; on a live point it shorts that
  voltage to earth.
- Hot parts, a swollen battery, smell of burning: power off.

## 3. The order of measuring

Divide and go down the chain; do not probe at random.

1. Without power, if it smells of a short: the person measures rail-to-ground resistance with a meter if they have one.
2. Power input ( after the connector and after the fuse ).
3. Standby rails ( present with the board plugged in but off ).
4. Power button or enable: does the signal arrive, does it change when pressed.
5. Main rails, in the order they come up: the mean **and the ripple** of each ( section 5 ); for each switching
   regulator the switch node of its coil - of **every** coil, when several work in parallel.
6. Clocks ( crystal or oscillator output ), reset lines released, power-good signals.
7. First signs of life: chip select and clock of the boot flash, serial output ( `de`, `ua` ), other buses ( `h analysis` ).

## 4. One step

1. Mark: `jm p1 612,440 role=ch1 say="coil L1, either end"` and `jm p1 80,70 role=gnd say="mounting screw"`; a second
   channel `role=ch2`. `box=x2,y2` for a part, `from=x0,y0` an arrow. `jm` answers with the place enlarged: check the ring is on that
   very pin; wrong: `jm` again ( it replaces the mark ) or `jm off 1`. x,y are the numbers of the grid, not pixels.
   A place used again: name it once ( `jm name=GND p1 80,70`; several at once: `jm names`; a connector: `jm pins`, h jm ) and give the name. Marks,
   words and the wait in one: `jq "..." ch1=L1 gnd=GND wait=120`.
2. Tell: `jq "Board off. Clip ground to the marked screw. Power on. Put the CH1 tip on the marked end of L1, hold still, press Done."`
   One action a step, what to touch named twice: by the mark and in words. The words and the marks reach the person now.
   Then `jw`.
3. `done`: set the instrument for what you expect, then measure. `cant` or `unsure`: offer another point or send a
   close-up mark; a tap of theirs on a photo asks "this one?" - answer it with a mark.
4. Keep it: `jr L1.out "0.90 V, ripple 20 mVpp" v=ok on=p1:612,440`. Verdicts: `ok`, `bad`, `fixed`
   ( replaced or repaired: `jr C41 "470uF 16V new" v=fixed` ), `?`.
   Name points by part and pin: `U7.out`, `J1.12V`. `jb` shows the map; read it before choosing the next step and at
   the start of a new session.

## 5. Measuring a point

- Set the scale for the expectation before you look: a 3.3 V rail `ch ch1 on coupling=dc range=5V zero=-3div`
  ( range= is all the divisions of the screen, not one; where `ch` takes rail=, `ch ch1 rail=3.3` does it ), or
  `a` when you do not know what is there. Ripple: `ch ch1 coupling=ac`, a small range, and back to dc after.
- A rail: `ra ch1 nominal=3.3` ( mean, ripple, dips, PASS or FAIL ). A signal: `id` first ( what is on it ), `m`,
  `st` edges, `pc` a picture of the screen, `f` spectrum. A clock: `tb` to a few periods.
- **The right mean does not make a rail good: its ripple does too.** Measure it on the output capacitor or the output
  leg of the coil, ground as short as can be, `coupling=ac`, a small range, at two time bases ( a few switching periods;
  then milliseconds, for load steps and drop-outs ). Normal, peak to peak, when no data sheet says otherwise: processor,
  graphics and memory rails 10..30 mV; other on-board regulators some tens of mV; an ATX supply at most 50 mV on 3.3 V
  and 5 V, 120 mV on 12 V. Compare with a good board or a rail of the same kind. **Several times normal is a fault**,
  however steady the level looks: a dead phase, dried or cracked capacitors, a failing regulator. Judge it `bad` or `?`
  and find the cause. ( Spikes that stay with the tip on the ground point itself are pickup of the leads, not ripple. )
- **Several coils of one kind side by side** ( processor, graphics, memory supply ) are phases of one regulator: the
  output can look nearly right with one of them dead. Probe the switch node of **each** ( the leg of the coil that jumps
  between 0 and the input voltage; x10 probe ): keep CH2 on one that switches and trigger on it, move CH1 from coil to
  coil, `ph ch2 ch1` each time: it compares frequency, on time and shift and names the one that does not switch. Good:
  the same frequency, alike pulses, evenly shifted in time. A node that lies flat at the output voltage or
  only rings while the others switch: a dead phase ( its MOSFETs, driver, the driver's supply, the PWM from the
  controller ). A node that stays at the input voltage: the upper MOSFET is shorted - power off at once. At light load a
  controller may rest some phases on purpose: judge while the board is loaded ( starting up ), or ask for the data sheet.
- **Is the probe there?** Flat 0 V, 50/60 Hz hum, or mV noise may be no contact or no ground ( volts of 50 Hz: clip off ),
  not a dead rail: have them check, and confirm a 0 V rail by touching a working one with the same hands and clip.
- **A moment** ( a button press, power on ): set it up, tell them, then wait:
  `tg mode=single src=ch1 edge=fall level=2.5V`, `jq "... press the power button once"`, `sn wait=60`. Keep `wait=` and
  `jw wait=` under the time your shell or chat gives a command, and repeat.
- **A rare fault**: `w 300 'v<3' src=ch1`, or `lr 600 every=1s` for the lowest and highest of every second.
- **A bus** ( UART, SPI, I2C, a flash chip ): the screen's columns are too coarse for bits. Take the record memory:
  `tb depth=1M`, `tg mode=normal ...`, `sn`, `me ch1` ( or `me both` ), then `de`, `ua`, `sp`, `i2`; `r` goes on.
- **A laptop or a supply that does not charge or starts at 5 V**: SMBus of the battery, charger or regulator
  `pm scl=ch1 sda=ch2` ( values and status by name ); USB-C power negotiation on CC while plugging in: `pd ch1`.
- Two signals in time ( enable and output, clock and data ): both probes, `tm`, `dy`.
- **A second, good board ( or one still working ) is the strongest tool - offer it first.** On the good one `gr TP1` for
  each point ( the program keeps signal and settings ), then the bad one `gc TP1`: it sets up, measures, puts back and
  tells what differs, when and how sure; `gb` the whole board; `gp TP1` a picture. A start ( power button, reset ):
  `gr PG1 ch2=PSON start=ch2`. Both boards powered at once: `gc TP1 live` ( good on CH1, bad on CH2 ) - read `h gc` for
  when the two ground clips may join them, and tell the person first.
- A wave kept by hand: `sa good-3v3`, `cm good-3v3`.
- A track or a wire: both ends at once, `cm ch1 ch2`. A rail that sags when something works: `ra ch1 around=ch2`.

## 6. After a repair, and while it still does not work

A repaired point is not a repaired board: **the symptom is the test**. Measure what was bad again, then ask the person
whether the board now does what it failed to do. Boards often have a second fault, its own or caused by the first. While
the symptom stays, the job is not done:

- `jb`: judge again what was judged by level alone, never measured, or `?`.
- Section 3 again from the power input, with the ripple of every rail and every phase's switch node, under the load of
  the failing moment ( power on, a restart loop ).
- Then enables, power-good chain, clocks, reset, boot flash, first bus traffic: the first thing missing or wrong.

## 7. Conclude

Say what is faulty, which measurements show it, what else could give the same picture and the one test that tells them
apart. Then what to replace and how to check it afterwards. A cause is an inference: say how sure you are.
Give them the report: `jb report note="what was wrong, what was done"`. Leave the
instrument as you found it ( `u` takes your changes back ).
