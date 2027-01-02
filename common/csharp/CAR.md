# Car electronics: you lead, the person holds the probes

As for a board ( `h jb`; `h repair` section 4: one step ), with `jb title="P0335, engine stalls" kind=car`. Photos: engine
bay, the module and its connectors ( pin numbers readable ), the **wiring diagram or pinout** - mark probes on it too.

## No start, stalls, crank or cam code: the short way

1. Ask ( section 1 ), agree the plan with them, `jb title="P0335, stalls" kind=car`. Probe x10: `ch ch1 probe=10`.
2. CH1 on the computer's crank pin ( clip on the engine ground ): `vk ch1 take` - say "crank when I tell you"; the record
   starts when the signal moves. `vc ch1 ch2 take` adds the cam ( both clips on that one ground: say so first ).
3. Dropouts, or a fault that comes and goes: CH2 on the same signal at the sensor's plug, `vk ch1 ch2 take wait=60` while
   they move the harness: it waits for a dropout and says wire or sensor.
4. After the repair the same line again. "No fault in 1 s" never excludes an intermittent one.

## 1. Ask first

Make, model, year, engine; fault codes, symptom, when ( cold, hot, bumps, load ); what was replaced; meter, probes,
attenuators they have; a charger or jump pack connected. Never guess a pin: take it from their diagram, or ask.

## 2. Safety - before the first probe

- **Ground is one**: the clip goes to chassis or battery negative **only**. It is earth through the PC ( and a mains
  charger ): on any other point it can short and burn wiring or a module. Across two live wires: two probes, `ch1-ch2`.
  Laptop on battery, charger unplugged.
- **Input limit**: 40 Vpp with x1, 400 V with x10 ( VDS3102 ): **always x10** on a car ( probe switch and `se probe1=10` ).
  Injector and relay coils kick 40..90 V; ignition primary 300..450 V: x100 or an ignition attenuator only.
  **Ignition secondary: never** - only a capacitive pick-up made for it. Hybrid / electric: never the orange wiring.
- **Running engine**: belts, the fan ( starts by itself ), exhaust heat: leads routed before cranking, hands away,
  neutral or park, brake on. Never pull ignition leads while cranking.
- **Probing**: back-probe from the wire side with a thin pin; no spreading terminals, no piercing. Airbag wiring: not at
  all. Disconnect modules with ignition off.

## 3. The order

1. Battery at the posts: resting 12.4..12.8 V. Cranking: `vb ch1 take` ( send it engine off, then they crank; lowest
   usually above 9.6 V ). Charging, engine running: `va ch1 take` ( 13.8..14.7 V, ripple under 0.5 Vpp, uneven = broken
   diode; smart charging: the car's data ).
2. **Grounds** before parts: module ground pin to battery negative under load, `ra ch1 max=0.2V` ( or two points at once:
   `ra ch1 ch2 max=0.2V` ). Fuses and module power pins, also while cranking.
3. The part of the fault code: supply, ground, signal - at the part, then at the module ( a difference is the wiring ):
   `cm ch1 ch2` with ch1 at the part, ch2 at the module.
4. Communication: is the bus alive, then what is on it.

After a repair the code and the symptom are the test: clear the code, they drive or crank. Back again: repeat the order -
a second fault is common ( corroded ground plus dead sensor ); `jb` shows what was never measured. A right mean does not
prove a supply: look at ripple and drops under load.

A healthy car of the same model ( or the car before the fault ): `gb MODEL`, on it `gr ECU.23 ch2=BAT+` per point, on
the sick one `gc ECU.23 ch2=BAT+` - a crank or cam signal is compared angle for angle at any speed ( `sync=ch2` for
what goes with it: injector, coil ), `gr .. start=ch2` for key-on and cranking. `h gc`.

## 4. Signals

The program gives numbers and verdicts; never read samples. One command per signal: `take` sets inputs, ranges, time base
and trigger, records, judges, restores ( `h take` ). `vk ch1 ch2 take wait=60`: the crank signal at two places, waits for a dropout. Set the probe switch once ( `ch ch1 probe=10` ), ask for what the
signal needs: `vk ch1 take` crank sensor, `vc ch1 ch2 take` cam vs crank, `vj ch1 take` injector ( `vj ch1 ch2` two side by side, `with=name` more ), `vi ch1 take` coil
primary, `vp ch1 take` PWM valve or fan, `va` charging, `vb` cranking, `vs ch1 take` sensor sweep, `vo ch1 take` lambda,
`ca ch1-ch2 take` CAN, `ln ch1 take` LIN. INCONCLUSIVE is no verdict: it says what record would give one.
A screen ( 1000 min/max columns ) is too coarse for bits. To **decode a bus**: `tb depth=1M` ( more for longer ),
`tg mode=normal ...`, `sn`, `me ch1` ( CAN on two inputs: `me both` ), the decoder; then `r`.

| Signal | Probe and settings | Look for |
|---|---|---|
| CAN high speed ( OBD pins 6 H, 14 L ) | CH1 on H, CH2 on L, clip on chassis; 500 kb/s: `tb div=2ms` for the record | 2.5 V idle, H up to 3.5, L down to 1.5; `ck ca ch1-ch2`, `ca ch1-ch2` reads it; one line flat or both equal: wiring or a module; unpowered, 60 ohm between them ( a meter ) |
| CAN comfort / fault tolerant | the same, 83..125 kb/s | levels differ: take them from the diagram |
| LIN | one wire, x10; `tb div=5ms` for the record | about 12 V idle, pulled under 2 V; `ln ch1` |
| K-line ( OBD pin 7 ) | one wire | silent until a tester asks; `kl ch1` frames, `ob ch1` what they say |
| J1850 ( OBD pin 2, and 10 ) | one wire, bus+ | `j8 ch1`; `ob ch1` |
| Scan tool talking ( any of CAN, K-line, J1850 ) | listen while it asks | `ob ch1-ch2`: fault codes, live values, VIN, refusals, what got no answer |
| SENT sensor ( throttle, air flow, pressure ) | signal wire, `tb div=1ms` | `sj ch1`: values, CRC errors, status |
| Sensor or actuator coded in PWM | signal wire | `du ch1`: frequency and duty state by state, dropouts |
| Crankshaft / camshaft, Hall | signal wire; 5 V or 12 V square | teeth and the gap, levels reaching ground; both at once for their timing |
| Crankshaft, inductive ( VR ) | across its two wires ( `ch1-ch2` ); AC that grows with speed, tens of volts | the gap, missing or weak teeth; unplugged and off: some hundred ohm ( a meter ) |
| Injector ( low side ) | x10, at the injector's control wire; trigger `edge=fall` | on time, the flyback spike and its evenness between cylinders |
| PWM actuators ( idle, EGR, turbo, pump ) | x10; `tb` a few periods | frequency and duty ( `m` ), ringing or a missing spike |
| Ignition primary | only with x100 or an attenuator | dwell and spark burn time |
| Analog sensors ( throttle, MAP, temperature ) | dc, the whole sweep: `lr 20 every=100ms` or `tb div=500ms` | a smooth curve without dropouts while they move it |

## 5. Intermittent faults

The person clips on ( back-probe pins, leads routed safely ) and the program waits: `tg kind=dropout ...`,
`tg mode=single`, `sn wait=600`; `w 900 'gap>50ms' src=ch1`; `mk` ( every record against the good shape, `stop=on` ); `lr`
for hours. Meanwhile they wiggle the harness part by part, heat or cool a sensor, and say which: note the time of each
answer against what was caught.

## 6. Limits

Two inputs, the clip not isolated, no current clamp unless theirs ( another voltage: scale by `ch1/x:...` ), no code
reader ( codes from their scan tool ), decode buses only, never transmit.
