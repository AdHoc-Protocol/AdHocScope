# Diagnosing with recorded data

An oscilloscope shows the last few milliseconds. A fault often shows once a minute, or only next to what the design says
should be there. These commands let an AI ( or a person ) record, look back over the whole recording, read every message
on a bus, and compare what happens with a specification - what a protocol analyzer does for a network, here for the
signals of a board.

Every command is a code of one or two letters or digits, and only the code is typed; `h` lists the commands with their
names.

Worked examples, with recordings made by a script so they can be run without any board: [scenarios](../scenarios/)
( `h scenarios` ).

## Where the data comes from

| Source | Make it | Name it |
|:--|:--|:--|
| the recorder of the gateway: every capture and the stream | `ts` ... `tx` | `rec=night` |
| one capture | `c name=x`, `pb POINT spec=f` | `name=x`, `rec=x` |
| the stream for some seconds, no gaps | `rc 5 name=x` | `rec=x` |
| a data file from anywhere ( the viewer saves them ) | | `rec=C:\data\x.adh` |
| a table of another device | | `rec=x.csv`, `file=x.csv` |

`rec=` takes a recording as a time line: its captures one after another at their clock, its stream as one piece. A
recording of captures has pauses between them; what happened in a pause is not known, and no command guesses it.

## Looking back

Start wide, then go to the moment.

```
hi night                                       what it holds: length, clock, every input over the whole as two rows of digits
tr rec=night ch1 step=10s expect=3.3+-5%       mean, min, max, pp of each 10 s, and every stretch outside the limits
tr rec=night ch1 what=high expect=1ms..2ms     one number per cycle: what=freq, period, duty, high or low ( pulse width )
fd 'v<3.0' ch1 rec=night                       every place, with its moment and how far apart they are
fd 'high>2.05ms' ch1 rec=night                 the pulses that are too wide
fd rise ch2 rec=night                          every edge: what switched, and when
fd rise ch2 rec=night look=ch1 within=10ms     and what ch1 did around each: before, after, how long after
od ch1 rec=night                               the cycles unlike their neighbours
wv ch1 rec=night at=2133s span=10ms            the shape around one moment
m ch1 rec=night at=12s                         measurements of the capture at a moment ( also f, ua, any analysis )
```

| Key | Command | |
|:--|:--|:--|
| `since=` `until=` | every one with `rec=` | a window of the recording's time |
| `at=` `span=` | every one with `rec=` | one moment: the capture there; `span=` cuts a piece around it |
| `step=` | `tr` | the width of a row |
| `expect=` | `tr` | the limits, in the unit of what is shown: `3.3+-5%`, `4.75..5.25`, `<=2ms`, `5..10%` |
| `what=` | `tr` | `mean` ( the signal ), `freq`, `period`, `duty`, `high`, `low` |
| `join=` | `tr` | crossings closer than this are one excursion ( without it: 100 samples ) |
| `look=` `within=` | `fd` | another source to read around every place, and how far ( 10ms ) |
| `limit=` | `fd` `od` `pa` | how many lines |

Every time told about a recording is a time of the recording, from its start ( `tr`, `fd`, `wv`, `vf` alike );
the clock is given beside it where it helps.

A supply rail is not a data line: judge it with `tr expect=` or the rules `mean`, `min`, `ripple`, not with `ck`.

Noise around a limit makes many short crossings. Filter in the source name: `fd 'v<3.0' ch1/med:9 rec=night`,
`tr rec=night ch1/lp:1k`. Stages: `lp: hp: bp: notch: ma: med: sg: smooth: wden dc abs inv x: add: clip: sch: diff
int env: rms: shift: freq period duty` ( `h analysis` ). `sg:` ( Savitzky-Golay ) keeps peaks and edges better than a
moving average.

## Messages of a bus

```
pa ua ch1 rec=night grep=ERR                    every message ( a burst of bytes ) with its moment, its bytes and text
pa i2 scl=ch1 sda=ch2 rec=night stats=on         who talks: how many, how often, faults for each address
pa i2 scl=d1 sda=d2 rec=night errors=on          only what went wrong: nobody answers, a byte refused
pa spiflash clk=d1 mosi=d2 miso=d3 cs=d0 rec=boot         the commands to a SPI memory, and what it answered
pa ca ch1 rec=night                              also ln, mb, nm, ow, ir, dx,
                                                  sd, is, ds, sb, cf, dh, sv, wg, ps, md
```

A bus is named by the code of its command ( `spiflash`, the SPI memory, has none ). `grep=` text, `errors=on` faults only, `stats=on` ( or many messages unasked ) a count by kind ( I2C: address and direction; SPI: first byte; CAN and
LIN: the identifier ), `limit=` lines. `spiflash` names the commands of common SPI NOR memories ( BIOS chips of boards )
and says when the memory is silent: MISO that stays high or low.

## Comparing with a specification

**Rules** say what a signal must do, one line each ( `vf` without a file tells every kind ):

```
power: mean ch1 3.135..3.465
noise: ripple ch1 <=0.1
baud:  uart ch1 115200 8N1
servo: pulse ch1 high 1ms..2ms
beat:  period ch1 20ms+-1%
reset: pulse d0 low >=10ms
bios:  packets spiflash clk=d1 mosi=d2 miso=d3 cs=d0
```

`packets` as a rule passes when every message of the bus is read without a fault: a memory that answers, a part that
acknowledges.

`vf board.rules` checks the last capture; `vf board.rules rec=night` every capture of the recording, and tells
each finding once, with the number of captures it was in and the first of them. `ck ua ch1 rec=night baud=9600`,
`ck i2 ...` and `ck signal ...` work the same way.

Write the rules from the data sheet or the design, not from the signal you see: a signal that is wrong would pass rules
made of itself. Give each limit a tolerance that the measurement can keep: one period of a fast signal is only as exact as
the sample rate, and `freq` and `period` check every period.

**Points** are the places of a board to look at, one after another, each with where to put the probe, how to set the
instrument and what is expected:

```
point STANDBY "purple wire of the 24-pin connector ( +5VSB ), ch1; the board off"
se span=10ms range1=2V coupling1=dc trig=auto        # the keys of se, taken for the capture
note nothing works without it                          # what a fault here means
mean 4.75..5.25                                       # rules; a source left out is ch1
ripple <=0.1
```

```
pp spec=board.spec                     every point: PASS, FAIL or not measured, and which to measure next
pb STANDBY spec=board.spec             measure it now ( keys like range1=4V change its settings ), judge it, keep it
pb STANDBY spec=board.spec name=x      judge a capture taken before
pb STANDBY spec=board.spec note="the fan twitches when it is pressed"
```

The captures are kept in `captures/cases/<name of the specification>/`, so the work can go on another day, and each point
can be looked at again: `pa spiflash ... rec=<path>` or `wv file=<path>` ( `pb` prints the path ).

## Diagnosing with the person

The person holds the probe; the AI decides where it goes. A loop that works:

1. **Ask what happens**, exactly: what was done, what was expected, what was seen, what changed lately. Write or find the
   specification: rules for one signal, points for a board.
2. **One point at a time.** Say where the probe goes in words a person can follow ( connector, pin, wire colour ), where
   the ground clip goes, and what to do while it measures ( press a button, start the board ). Wait for the answer.
3. **Measure and judge** with `pb`, and say in a sentence what it showed. Choose the next point by what was found: a
   bad rail makes the signals behind it meaningless.
4. **A fault that comes and goes** needs a recording: `ts`, let it happen, `tx`, then `hi`, `tr`,
   `fd`, `pa`. Record two signals together when one may cause the other: `fd ... look=` shows what one did
   around every event of the other.
5. **Show it** on the screen of the viewer with `pt` and `nt` ( `h pt` ) when the person should see the place.
6. **Conclude** with the evidence: which measurement, at which moment, against which limit; how sure it is; what would
   prove it, and what to do. Say what was not measured.

### Safety, before the first point

- The ground clip of an oscilloscope powered or connected by USB is joined to the earth of the computer. Put it only on
  the ground of the board. On any other point it is a short circuit.
- Do not measure the mains side of a power supply, or anything not isolated from the mains.
- A 10x probe for crystals and fast clocks; a 1x probe loads them and can stop them.
- Say when a measurement needs the board powered off and back on, or a connector moved.

## In a script

```csharp
History h = scope.LoadHistory("night");          // captures on one time line: h.Parts[i].At, .Capture
foreach (var bin in h.Bins("ch1", 100, 0, h.Seconds)) Console.WriteLine($"{h.Stamp(bin.From)} {bin.Min} {bin.Max}");
foreach (var x in h.Outside("ch1/med:5", 3.135, 3.465)) Console.WriteLine($"{h.Stamp(x.From)} {x.Worst}");
foreach (var (at, c) in h.Parts) foreach (var m in c.I2c("ch1", "ch2")) Console.WriteLine($"{h.Stamp(at + m.At / c.Rate)} {m}");
```

A recording of your own ( a part cut out, captures a script took, a table of another device ) is written with
`AdHocScope.Files.Recordings.Write("x.adh", history)`; the viewer plays it and every command reads it.
