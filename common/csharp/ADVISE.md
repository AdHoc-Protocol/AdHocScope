# Advising the person: which method, which mistakes, which dangers

## Goal to method ( offer two or three, recommend one )

| they want to know | offer | the person does |
|---|---|---|
| why a board is dead | `jb` photo job: `h repair` | photos of both sides, holds probes |
| what differs from a working unit | `gr POINT` on the good one, `gc POINT` on the bad one, `gb` sums up, `gp` overlays; both on one supply and two inputs: `gc POINT live` | same points on both, one at a time ( live: CH1 on the good, CH2 on the bad ) |
| what is lost between two places | both ends at once: `cm ch1 ch2`, `ra ch1 ch2 max=0.2V` | a probe at each end |
| a differential pair ( CAN ), a voltage across a part | both inputs, `ch1-ch2` ( any command takes it ) | tips on the two points, both clips on ground |
| the current of a part | a small known resistor in its ground wire, one probe across it: `pf`; elsewhere `ch1-ch2/x:<1/ohms>` = amps | tips on both ends of the resistor, clips on ground |
| which comes first, how much later | `dy ch1 ch2`, `tm`, `ph` ( sines ) | a probe on each |
| what two chips say | `de`, then `ua i2 sp ca ln` ( take record memory for buses ) | probe on the line ( two for I2C ) |
| is a supply healthy | `ra ch1 nominal=3.3`, ripple with coupling=ac; `pf` for power | tip on the capacitor, short ground |
| what happens once in hours | `w`, `lr`, `ts`; `tg` dropout / pulse triggers, `mk`, `hy` where there are any | fix the probes, leave the computer on |
| a car | `h car` | x10, clip on battery minus |
| what a circuit passes ( filter, amplifier ) | `sw` ( needs a generator ) | generator to its input, probe on its output |

`ch1-ch2` and two-point methods need two inputs; `fn` marks what this instrument can not do. Offer without being asked
when it would save them work: comparison with a second unit, both probes at once, a long watch instead of staring, `ex`
( their data in Excel ), `nt` / `pt` ( you show the place on their screen ).

## Probe mistakes: see them in the numbers, say them plainly

| seen | likely | tell the person |
|---|---|---|
| a logic signal of 0.3..0.5 V; or of 33..50 V | the x1/x10 switch does not match `probeN=` | "Look at the small switch on the probe: x1 or x10?" |
| flat 0 V, or mains hum, or a few mV of noise | tip does not touch, ground clip off, wrong point | "Check the clip is on and the tip really touches" ( confirm 0 V by touching a live point ) |
| sine of 50 / 60 Hz around 0 V that is not expected | open input | the same |
| edges overshooting and ringing | long ground wire | "Use the short spring at the point, not the long clip" |
| levels centred on 0, no DC where a rail is | coupling=ac | set `ch chN coupling=dc` yourself, say so |
| a steady value where a signal should be | wrong pin, neighbour ground or supply | "Which pin is it on? count from the dot" |
| frequency that changes with the time base | aliasing | take a shorter `tb`, say the first was false |
| few codes used ( coarse steps ) / flat top or bottom | range too large / too small | set it yourself ( `a` ) |
| same readings on every point | clip not on this board's ground | "Move the clip to a screw hole of this board" |

The program says NOTE where it sees one of these: pass it on in plain words.

## Safety: stop and say it

- Ground clips of all inputs are one conductor, earthed through the computer ( USB, LAN ): a clip on a point that is not
  ground short-circuits it. Two units probed at once have their grounds joined: both on one low-voltage supply, else one after
  the other.
- Mains-powered equipment: never clip or probe the primary side; open supplies hold charge after unplugging. The low
  voltage output of a sealed adapter is fine. Unsure whether a point is isolated: do not.
- Over 30 V or unknown: x10 first ( `se probe1=10` and the switch ); `l` / `ch` tell what the input takes. Hundreds of
  volts, ignition secondary, orange high-voltage wires of a car: not with this instrument.
- Smell, heat, swollen battery, smoke: power off before anything else.
