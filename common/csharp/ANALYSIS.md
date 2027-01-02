# Analysis: find faults, read buses, check a specification

The commands below work on a **capture**, the same way on every instrument. Do not read samples yourself and do not
write code for what is here: ask.

Every command is a code of one or two letters or digits, and only the code is typed; `h` lists the commands with their
names.

```
<tool> <command> [source] [key=value ...]
```

Which capture: the last one taken. `new=1` takes a fresh one first, `name=x` reads a kept one, `file=x.csv` a table
from another device. Exit code: 0 - done, 1 - error, 2 - `ck` or `vf` found a problem.

## 0. Before judging anything

A verdict is only as good as the capture. Check these, then ask.

- **10 samples or more in the shortest pulse** (`UART 115200` needs about 1.2 MS/s). The commands warn under 4.
- **Some quiet before the traffic**: trigger on the start of it, or record longer (`rc 2 rate=200k`).
- **The right input**: a logic line (`d0`) shows timing only; rise time, levels, overshoot and noise need an analog
  input (`ch1`).
- A rate too low shows a wrong, slower signal and nothing warns. When in doubt, take it again 10 times faster.

## 1. What to ask

| The task or complaint | Command |
|---|---|
| what is on this line at all - **ask this first** | `id ch1` (without a source: every input) |
| is this signal healthy | `ck ch1` |
| which bus is on these lines, and which line is which | `de` |
| frequency, period, duty, high time, the voltages | `m ch1` |
| how fast are the edges, do they ring, when is it settled | `st ch1` |
| is the supply clean, does it dip | `ra ch1 nominal=3.3` |
| is the clock steady | `ji d0` |
| delay, setup, hold, dead time, overlap of two signals | `tm d0 d1` |
| phase and gain of a filter or amplifier at one frequency | `ph ch1 ch2` |
| is a serial line good enough (eye diagram) | `ey ch1` |
| how good is a sine, an ADC, a DAC, an oscillator | `qa ch1` |
| which logic family, how many levels | `lv ch1` |
| UART gives garbage or nothing | `ck ua d0 baud=115200 fmt=8N1` |
| an I2C part does not answer | `ck i2 scl=d1 sda=d2` (analog `ch1 ch2` also judges the pull-ups) |
| SPI reads wrong or `FF` | `ck sp clk=d4 mosi=d5 miso=d6 cs=d3 mode=0` |
| CAN nodes do not talk | `ck ca ch1-ch2 bitrate=500k` |
| what is on the CAN bus of a car or a machine | `ca ch1-ch2` ( `dbc=` names the signals ) |
| fault codes and live values a scan tool is reading | `ob ch1-ch2`, K-line / J1850: `ob ch1` |
| car: LIN, K-line, J1850, SENT, PSI5, PWM sensors | `ln ch1`, `kl ch1`, `j8 ch1`, `sj ch1`, `p5 ch1-ch2`, `du ch1` |
| laptop battery, charger or a regulator does not report | `pm scl=ch1 sda=ch2` |
| USB-C gives only 5 V | `pd ch1` on CC while plugging in |
| what protocol / speed is this | `pu d0` |
| read a bus | `ua i2 sp ca ow ir ws ln dx et mb nm bi` |
| which protocol is on this wire, proven by check sums | `de ch1` |
| read a debug port, sound, motor or radio link, sensor, card reader, keyboard, PHY | `sd is ds sb cf dh sv wg ps md` |
| read MIDI, a JTAG port, USB at low speed, an RC5 remote, a parallel bus | `mi jg ub r5 pl` |
| which check sum closes these frames | `cc d0` or `cc 01 03 00 00 00 02 C4 0B` |
| something happens now and then | `fd`, `od`, and live: `w` |
| where else does this shape occur | `lk ch1 from=1ms to=1.2ms` |
| how late is one signal against another | `dy ch1 ch2` |
| what frequencies, and when | `f ch1`, `tf ch1` |
| does it meet the data sheet / standard | `vf rules.txt` |
| filtered or computed channels kept as a capture (A-B, mains notch, envelope) | `mx ch1-ch2 ch1/mains:50` |
| something rare in a long record: glitch, dropout, lost pulse | `gl ch1` |
| power of a load | `pf ch1 ch2 shunt=0.1` |
| car: crankshaft sensor, camshaft against it | `vk ch1`, `vc ch1 ch2` |
| car: injector, ignition primary, PWM actuator | `vj ch1`, `vi ch1`, `vp ch1` |
| car: alternator, cranking and compression, swept sensor, oxygen sensor | `va ch1`, `vb ch1`, `vs ch1`, `vo ch1` |

## 2. Sources: filters and math are part of the name

Wherever a source is named - `ch1`, `ch2`, `d0`..`d15` - an expression may stand, in every command and in scripts:

```
ch1-ch2                difference of two inputs (also + and *)
ch1/lp:10k             low pass
ch1/hp:100/med:5       high pass, then median
ch1-ch2/notch:50/env:1ms
```

| Stage | What it does |
|---|---|
| `lp:f` `hp:f` `bp:f1:f2` `bs:f1:f2` `notch:f[:q]` `mains:50[:n]` | filters, no shift in time; `mains` takes the hum and `n` harmonics out |
| `ma:n` `med:n` `smooth:1..4` | moving average, median (removes glitches), smoothing; `n` samples or a time `10us` |
| `wden[:k]` | wavelet noise removal that keeps edges (k 3) |
| `dc` `abs` `inv` `x:g` `add:v` `clip:lo:hi` | remove the mean, math |
| `sch:lo:hi` | Schmitt trigger: a clean 0 / 3.3 V signal from a noisy one, then decode it |
| `diff` `int` | slope (V/s), integral |
| `hi:t` `lo:t` | highest, lowest of a sliding window |
| `minus:src` `plus:src` `times:src` `over:src` | math with another source after stages: `ch1/lp:5k/times:ch2` |
| `env:t` `rms:t` | envelope (demodulate a carrier), running RMS |
| `shift:t` | delay, to line two signals up |
| `freq` `period` `duty` | the value of each cycle over time: see how it drifts, jitters or is modulated |

`m ch1/lp:5k`, `wv ch1-ch2`, `f ch1/hp:20k`, `ua ch1/sch:1:2`, `m ch1/freq` all work.

## 3. Verdicts: `ck`

The protocol after `ck` is named by the code of its command. Lines start with `PROBLEM:` (it does not work), `WARNING:` (no margin) or `ok:`. Each states the measured number.

- `ck [source]` - levels and logic family, overshoot, edge speed against the pulse width, noise, glitches, runts,
  clipping.
- `ck ua src [baud=] [fmt=]` - speed error against the expected one (over 2.5 % loses bytes), parity or format
  mismatch, framing errors, polarity, RS-232 levels.
- `ck i2 scl= sda=` - nobody answers an address (and the 7/8-bit mistake), refused data bytes, stuck or swapped
  lines, clock speed, stretching, and on analog inputs rise time and low level against the bus limits.
- `ck sp clk= [mosi=] [miso=] [cs=] [mode=]` - which mode the lines really show, clocks per selection not a
  multiple of 8, a MISO nobody drives, CS timing.
- `ck ca src [bitrate=]` - missing acknowledge, error frames, CRC and stuffing errors, differential swing.

`m src` tells of a periodic signal f, T ( period ), duty ( the share above the middle ) and high ( its time ); where the periods are uneven, a second line gives their
average. `de`, the decoders and `m` read a capture, a kept one ( `name=` ), a table ( `file=` ) and a recording
( `rec=` ).

A verdict says what was seen in this capture. Tell the user the numbers and the likely cause; a cause is an inference.

## 4. Reading buses

Few messages are listed, one a line with its time; many are counted by kind, with their pace, and the faults ( `!!` )
come first. `list=on` or `limit=` lists them, `grep=`, `since=`, `until=`, `errors=on` narrow. Speed, format, polarity
and thresholds are found from the signal; levels may be noisy, ringing or offset.

| Command | Source | Notes |
|---|---|---|
| `ua src [baud= fmt= inv= hex=on]` | the data line | speed and format are found |
| `i2 scl= sda=` / `sp clk= mosi= miso= cs= [mode= lsb=on]` | logic or analog | |
| `ca src [bitrate=] [dbitrate=] [id=] [dbc=]` | RXD, CAN_H, or `ch1-ch2` | CAN and CAN FD, 11 and 29 bit: a line per identifier, J1939 names, DBC signals |
| `ob src [bus=]` | the bus a scan tool uses | ISO-TP, OBD-II, UDS, KWP: fault codes, live values, refusals; J1939 parameter groups |
| `kl src [baud=]` | K-line | 5 baud and fast init, KWP2000 and ISO 9141-2 frames |
| `j8 src [mode=]` | J1850 bus+ | VPW and PWM, CRC |
| `sj src [tick=]` | a SENT sensor | two 12 bit signals, status, CRC, slow channel |
| `p5 src [baud=] [bits=] [check=]` | shunt in the PSI5 supply wire | frames with parity or CRC3 |
| `du src [low=on] [tol=]` | a PWM coded signal | states, duty and frequency, dropouts |
| `fx src [baud=]` | FlexRay BP - BM | slots, cycle, header and frame CRC; 80 MS/s |
| `pm scl= sda= [chip=]` | SMBus / PMBus | smart battery, charger, regulator registers by name, PEC |
| `pd src` | CC of USB-C | offers, request, contract, CRC |
| `hd src` | CEC of HDMI | who tells what to whom |
| `ow src` | DQ | reset, presence, ROM, DS18B20 temperature |
| `ir src` | output of an IR receiver | NEC |
| `r5 src` | output of an IR receiver | RC5: address, command, toggle bit |
| `mi src` | the data line | 31250 Bd: notes, controls, programs, pitch bend, clock, running status |
| `jg tck= tms= tdi= [tdo=]` | a JTAG port | every shift of IR and DR with its length, TDI / TDO in hex ( first bit lowest ), test-logic reset |
| `ub dp= dm=` | both wires of USB at low speed | tokens with address and endpoint, DATA0 / DATA1, handshakes, CRC5 and CRC16; 6 MS/s or more |
| `pl clk=` | a clock and the other lines | the word on the first eight sources ( d0.., then inputs ) at each rising edge of the clock |
| `de [sources]` | logic lines and inputs | finds SPI, I2S, USB, PS/2, SWD, MDIO, Wiegand, I2C across the lines with their pins and the command to read each; names only what is beyond doubt, else the clock-and-data pairs |
| `ws src` | DIN of the LEDs | needs 8 MS/s |
| `ln src` / `dx src` | the data line | LIN: identifiers with their data and both check sums / DMX channels |
| `mb src [baud= fmt=]` | RTU line (TXD or RXD) | function, registers, CRC, exceptions |
| `nm src` | GPS line | fields, latitude and longitude in degrees too, check sums |
| `sd clk= dio= [turn=1]` | SWCLK and SWDIO of an ARM debugger | requests, ACK, data with parity, line reset, JTAG switch; an AP read gives the value of the read before it |
| `is clk= ws= data= [fmt=i2s\|left\|right] [bits=]` | a digital audio link | a frame a line, L and R signed; the sample rate and the level of each side |
| `ds src` | signal wire of a motor controller | DShot150..1200, also bidirectional: throttle, commands, telemetry bit, check sum; 10 samples a bit |
| `sb src [inv=]` | radio control receiver | 16 channels, lost frames and failsafe; raw 992 = 1500 us |
| `cf src [baud= inv=]` | Crossfire / ExpressLRS receiver or module | channels, link quality, battery, GPS, attitude, flight mode, CRC |
| `dh src [type=11\|22]` | DHT11 / DHT22 sensor wire | humidity, temperature, check sum, a sensor that does not answer |
| `sv src` | RC servo or PPM line | every pulse width in µs, missing pulses; PPM channel by channel |
| `wg d0= d1=` | card reader | facility and card of 26 / 34 bits with parity, keypad keys |
| `ps clk= data=` | PS/2 keyboard or mouse | bytes both ways, key names, parity |
| `md mdc= mdio=` | management bus of an Ethernet PHY | clause 22 and 45, register names, a PHY that does not answer |
| `et src` | 10BASE-T pair, `ch1-ch2` | addresses, type, IPv4/ARP, FCS; needs 40 MS/s (rarely within reach of a small scope: use a `file=`) |
| `bi src code= [baud=] [lsb=on]` | anything | `nrz`, `nrzi`, `man` (IEEE), `man-thomas`, `diffman`, `pwm`: for a code not listed above |

**An unknown or private protocol**: `pu` (unit width and coding), then `bi` with that code or `ua`/`sp`, then
`cc` on the frames, then `lk` / `fd` for the structure. Script the rest (section 8).

## 4a. Taking a signal apart

Each of these answers with measured numbers, names the places (`mark=on` shows them), and tells what to run next.
They take any source (section 2), a kept capture (`name=`), a table (`file=`), one moment of a recording
(`rec= at=`) or the whole of it (`rec=`). A verdict (`PROBLEM:` `WARNING:` `ok:`) comes only where a number decides.

**Start with `id`.** It says what is on the inputs: a dc level or a supply (with its ripple), nothing (a flat
line), noise, mains hum, a sine, triangle or sawtooth, a single change of level, a square wave, PWM (with a changing
duty too), servo pulses, a pulse train, several levels; UART with its speed and format and what goes over it (NMEA,
Modbus RTU, MIDI, DMX, SBUS, CRSF); CAN and CAN FD, FlexRay (on `ch1-ch2`), LIN, K-line, J1850, SENT, USB PD, 1-Wire,
WS2812, DShot, infrared, HDMI CEC, DHT, 10BASE-T; the buses of several lines (I2C with which line is SCL, SPI) - and
the commands to run next, a decoder with its speed and lines filled in.

A protocol is named because a decoder reads the capture, not because the timing looks like it. The first line of an
answer ends with how sure it is:

| | |
|---|---|
| `[proven]` | frames with right check sums |
| `[decoded]` | a decoder reads it whole; the protocol carries no check sum |
| `[shape]` | measured from the wave; no protocol is claimed |
| `[guess]` | it looks like this, the decoder does not bear it out |
| `[unknown]` | none of the above fits |

Where a capture of `ch1` / `ch2` as they are now shows too little (a slow bus, a burst, a time base too coarse), `id`
takes a longer record by itself, puts the settings back and offers the commands with that record's `name=`.
`id take=no` never records; `id take=2s` records that long.

It cannot tell apart what is the same on the wire: a serial line sending only `U` from a square wave, a stream of
`00` or `FF` from a PWM, MOSI from MISO, a servo signal from a PWM of the same times, a 50 Hz generator from the mains.
It is a judgement of one capture: confirm it with the command it names.

| Command | What comes back | Definitions |
|---|---|---|
| `st src [band=2]` | swing; rise and fall 10-90 %; overshoot (after rising) and undershoot (after falling), % of the swing; ringing frequency and damping ratio; settling; `tau` of an RC-like edge | levels are taken where each stretch has settled; settling is from the 50 % point until the signal stays within `band` % of the swing; damping from the logarithmic fall of the half waves; `tau` only where the edge fits an exponential |
| `ra src [nominal= tol=5 thr=]` | mean, min, max; ripple pp, rms and frequency; each dip and spike with its moment, depth and width; start-up time and overshoot | an event lies beyond the middle 80 % of the samples by 1.5 times their spread (or beyond `thr` volts from the median); ripple is of what is left; a start-up is a record that begins under half of where it ends, and the figures begin one start-up time after it |
| `ji src` | frequency; period, high and low: mean, min, max, rms, pp; cycle to cycle; drift over the capture; error against a steady clock; a histogram of periods | edges at the middle between the samples; periods over 1.5 of the usual are pauses, counted apart; on a logic line nothing under a sample shows |
| `tm a b [edges=x,y]` | without `edges=`: delays of the four pairs of rise and fall, and how long both are high and both low; with it: one pair and its histogram | from each edge of `a` to the next edge of `b`; a next edge of `a` before it leaves the first without an answer. Setup: `tm data clk edges=any,rise`, the smallest. Hold: `tm clk data edges=rise,any`, the smallest |
| `ph a b` | frequency, both amplitudes, gain and dB, phase in degrees and as time | of the fundamentals over whole periods; negative: `b` lags `a` (the sign of `sw`; the capture summary counts a delay as positive) |
| `ey src [baud=]` | bit rate, levels, Q, eye height and width, jitter at the crossing, duty distortion, a picture | every edge sets the bit clock again, as a receiver does; the height is of the middle fifth of each bit |
| `qa src` | frequency, amplitude, SNR, SINAD, THD, SFDR, effective bits, harmonics, the strongest spur | a 4 term Blackman-Harris spectrum of up to 65536 samples; harmonics 2..9, folded back above half the rate; 10 periods or more |
| `lv src [least=2]` | each level the signal dwells at and its share of the time, the logic family, which inputs read it | peaks of the histogram that hold `least` % of the samples |

In scripts the same, with the numbers as fields: `c.Identify("ch1").Kind`, `c.Step("ch1").RiseTime`,
`c.Rail("ch1", nominal: 3.3).Events`, `c.Jitter("d0").Period.Rms`, `c.Timing("d0", "d1").Pairs`,
`c.Phase("ch1", "ch2").Degrees`, `c.Eye("ch1").Height`, `c.Quality("ch1").Enob`, `c.Levels("ch1").Levels`;
`ToString()` of each is the report.

## 5. Finding places

- `pu src [level=]` - widths of high and low pulses in groups, the shortest and longest of the whole record with their
  moments, the coding and speed they suggest.
- `fd src cond ...` - every place that meets a condition, with its time. Quote conditions with `<` `>`:
  `fd ch1 'pulse<2us' 'gap>1ms' runt`. Conditions: `high<t high>t low<t low>t pulse<t period<t period>t gap>t slow>t`
  `v>volts v<volts runt rise fall edge`.
- `od src` - cuts a periodic signal into cycles and lists those unlike the typical one, with how much and where in
  the cycle. The first thing to try when "sometimes it fails".
- `lk src from= to= [min=0.85]` - places with the same shape as that piece; `ref=name` takes the piece from a kept
  capture.
- `dy a b` - the shift at which two signals agree best.
- `tf src [from= to=] [fmin= fmax=] [rows=12 cols=64]` - wavelet picture: a row a frequency, a column a piece of
  time, digit 9 the strongest, each step 5 dB weaker, `.` under -45 dB.

## 6. Checking against a specification: `vf`

The user gives a data sheet, a standard or their own description. Turn each limit into one line of a rules file, run
it, report. `vf` with no file prints the grammar.

```
# rules.txt - I2C fast mode on the analog inputs ( limits from the bus specification )
scl-clock:  i2c ch1 ch2 speed <=400k
acks:       i2c ch1 ch2 ack
rise-time:  rise ch1 <=300ns
low-level:  low ch1 <=0.4
tLOW:       pulse ch1 low >=1.3us
tHIGH:      pulse ch1 high >=0.6us
data-setup: setup ch2 ch1 rise >=100ns

# a serial protocol of your own
uart d0 115200 8N1
frame d0 115200 = AA 55 ?? * crc16-modbus low
```

```
vf rules.txt mark=on
```

Each rule gives `PASS` or `FAIL` with how many broke, the worst value and its time (a settled level or an overshoot is
one value of the whole capture, with no time), or `NOT TESTED` when the capture
holds nothing to judge it by - say so to the user, it is not a pass.

Rules of conduct: take every limit from the document, say which page or table; do not invent one. A `PASS` covers this
capture only, not the design. The instrument has its own tolerance: a value within one or two samples of a limit is
not proven either way.

## 7. Showing what was found on the screen

Add `mark=on` (or `say="look here"`) to `fd od lk ck vf` and to the bus commands: the places are drawn on
the web page of the person, on this capture. It needs a gateway connection and an instrument that can show marks; the
tool says when it cannot. Each pointing replaces the one before. Point, then explain in words what to look at, and ask.

## 8. Tables of other devices, and scripts

`file=x.csv`: a header line with the names, then a row a sample. A column `t` (or `time`) in seconds gives the rate
and the trigger (t = 0); without it give `fs=1m`. Columns `d0`..`d15` are logic lines, others are volts (`ch1`,
`ch2`). So a capture of a faster scope or a logic analyzer is analyzed with the same commands.

`file=x.adh`: a data file by its path. A tool of one instrument reads the files of that instrument; the tool of
`common/tool` reads the file of any instrument in the common format.

In a C# script (`h` / `ap` show how to start one):

```csharp
Capture c = Csv.Read("x.csv");                        // or scope.Capture(), scope.Load("name")
float[] v = c["ch1-ch2/lp:10k"];                      // samples of an expression
Search.Find(c, "ch1", ["pulse<2us"]).Places;          // Place: From, To, Low, High, Text
Search.Like(c, "ch1", template);  Search.Odd(c, "ch1");  Search.Delay(c, "ch1", "ch2");
Diagnose.Spi(c, "d4", "d5", "d6", "d3", mode: 0);     // Report: Problems, Places, ToString()
Rules.Check(c, File.ReadAllText("rules.txt"));
var (rate, frames) = Bus.Can(c, "d0");                // Decoded: From, To ( samples ), Text, Fault, Bytes
var can = Bus.CanFrames(c, "ch1-ch2");                // Rate, DataRate, CanFrame[]: Id, Data, Fd, Acked, Fault
var messages = Bus.IsoTp(can.Frames);                 // long diagnostic messages joined: Source, Data
Bus.Lin(c, "ch1");  Bus.KLineRead(c, "ch1");  Bus.J1850(c, "ch1");  Bus.Sent(c, "ch1");  Probe.Protocols(c);
Bus.OneWire(c, "d0");  Bus.Nec(c, "d0");  Bus.Ethernet(c, "ch1");  Bus.Bits(c, "d0", "nrz", 9600);
Bus.Crc(bytes, width: 16, poly: 0x8005, init: 0xFFFF, reflected: true, xorOut: 0);
Bus.Swd(c, "d0", "d1");  Bus.Mdio(c, "d0", "d1");  Bus.Ps2(c, "d0", "d1");  Bus.Wiegand(c, "d0", "d1");
var audio = Bus.I2s(c, "d0", "d1", "d2");             // FrameRate, Bits, int[] Left and Right, Frames
Bus.Servo(c, "d0");  Bus.Dht(c, "d0");  Bus.Dshot(c, "d0").Frames;  Bus.Sbus(c, "d0").Frames;  Bus.Crsf(c, "d0").Frames;
Bus.Midi(c, "d0");  Bus.Rc5(c, "d0");  Bus.Jtag(c, "d0", "d1", "d2", "d3");  Bus.Usb(c, "d0", "d1");  Bus.Parallel(c, "d7");
BusFound[] buses = c.DetectBuses();                   // Id, Name, Wires ( Name, Key, Source ), Mode, Command
Detect.Pairs(c, buses: buses);                        // clock and data of the lines that are in none
var m = c.Measure("ch1");                             // m.Freq, Period, Duty, DutyMinus, WidthPlus, WidthMinus
```

A decoder that is not here: take `Digital.Of(c[source])` - `Edges` (sample positions), `Pulses()`, `At(sample)` - and
write the protocol on top of it.
