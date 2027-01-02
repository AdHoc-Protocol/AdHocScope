# Diagnosis, worked through

Six cases from a person's first words to a conclusion. The commands are those of [adhocscope](../tool/); the manual of
them is [DIAGNOSIS.md](../csharp/DIAGNOSIS.md) ( `h diagnosis` ).

Cases 1 to 5 run on recordings that [make.cs](make.cs) writes, with a known fault in each, so no board and no instrument
is needed. Case 6 runs on a DSO-510 and its own generator. In the folder of this file:

```
dotnet run make.cs
adhocscope hi reboot
```

The answers below are those of the program, cut to the lines that matter.

## 1. The motherboard does not start

> "I press the power button, the fans twitch or do nothing, the screen stays black."

The specification is [board.spec](board.spec): the points of a desktop board in the order a fault would show, with where
to put the probe. The AI asks for one point at a time.

```
pp spec=board.spec
  not measured STANDBY        purple wire of the 24-pin connector ( +5VSB, pin 9 ), ch1; the PSU plugged in, the board off
next: put the probe on STANDBY - ...
```

The person measures each point; on a real board `pb STANDBY spec=board.spec` takes the capture, here the recorded one:

```
pb STANDBY spec=board.spec name=board-STANDBY          PASS   mean 5.03V, pp 44mV
pb BUTTON spec=board.spec name=board-BUTTON            PASS
pb PS_ON spec=board.spec name=board-PS_ON              PASS
pb RAIL_3V3 spec=board.spec name=board-RAIL_3V3        PASS   mean 3.31V, pp 60mV
pb PWR_OK spec=board.spec name=board-PWR_OK            PASS
pb RTC spec=board.spec name=board-RTC                  PASS   32.77kHz
pb BIOS spec=board.spec name=board-BIOS                FAIL
FAIL line 3: pa spiflash clk=d1 mosi=d2 miso=d3 cs=d0 - 3 of 9 broke, the memory does not answer ( MISO stays high )
```

Power, the request to the supply, its answer and the clock are good. The chipset asks the BIOS memory; the memory is
silent. All that was asked:

```
pa spiflash clk=d1 mosi=d2 miso=d3 cs=d0 rec=board-BIOS
PROBLEM: 3 faulty messages: 3 x the memory does not answer ( MISO stays high ): no power, held in reset, or dead
101.5us  wake from power down
293.5us  read JEDEC ID -> FFFFFF  !! the memory does not answer
477.5us  read 000000 -> FFFFFFFF
```

**Conclusion.** The board starts to boot and reads nothing from its BIOS memory: three tries, the identification comes
back FF FF FF. Next: measure 3.3 V on pin 8 of the chip, and pins 3 ( WP# ) and 7 ( HOLD# ), which must be high; if they
are, the chip or its MISO trace is bad - reprogram or replace it. Not measured: the CPU power stage.

## 2. A device that restarts by itself

> "Every few seconds, at random, our board restarts. It has a relay on it."

Two signals together, the 3.3 V rail and the drive of the relay coil, recorded for half a minute.

```
hi reboot
reboot: 120 captures, 29.85s long, 12s of it recorded
ch1: 2.54V .. 3.32V, mean 3.30V
tr rec=reboot ch1/med:9 step=10s expect=3.3+-5%
PROBLEM: ch1/med:9 leaves 3.14V .. 3.47V 5 times ( 5 below, 0 above ), 15.3ms in all
  3.53041s (12:00:03.530): down to 2.58V for 3.02ms
  9.2804s (12:00:09.280): down to 2.57V for 3.12ms
  ...
fd rise ch2 rec=reboot look=ch1 within=10ms
ch2 rise: 5 found in 120 captures of reboot
  3.53s (12:00:03.529)  rise   ch1 before 3.30V, after 2.55V..3.31V, furthest +415us
  9.27999s (12:00:09.279)  rise   ch1 before 3.30V, after 2.55V..3.31V, furthest +415us
  ...
```

Every dip starts 0.4 ms after the relay is switched on; no other dips, and no switching without a dip.

**Conclusion.** The rail falls to 2.55 V for 3 ms each time the relay is switched on; below the reset threshold of a
3.3 V controller. The coil or the load behind the contacts draws its current from the supply of the logic. Feed the coil
from before the regulator, add capacitance at the regulator output, or soft-start the load; then record again and expect
no excursion. Not proven: that the restart follows the dip - a third channel on the reset pin, or a brown-out flag read
by the program, would show it.

## 3. A console with garbage now and then

> "Our device prints to a serial port. Now and then the terminal shows garbage."

```
hi console
console: 60 captures, 29.54s long, 2.4s of it recorded
ck ua ch1 rec=console baud=115200
ck over 60 captures of console: 60 with problems
[60 of 60] PROBLEM: baud error 3.6% against 115.2kBd: over 2.5% a receiver set to 115.2kBd breaks some bytes now and then
pa ua ch1 rec=console grep=ERR
8.504s  4552522073656E736F722074696D656F75740D0A  "ERR sensor timeout.."
20.504s 4552522073656E736F722074696D656F75740D0A  "ERR sensor timeout.."
```

**Conclusion.** The device sends at 119.3 kBd, 3.6 % fast: its clock or its baud divider is off ( a chip without a
crystal, or a divider computed for another clock ). That is the garbage. The log also shows the sensor timing out twice -
case 4.

## 4. A sensor that does not answer

> "The temperature sensor on I2C gives no data. The display on the same bus works."

```
pa i2 scl=ch1 sda=ch2 rec=sensor stats=on
sensor i2c: 20 messages, 9 with faults, in 9 of 9 captures
  count  every   first    kind
      9  1s      200us    3C W
      9  1s      724us    48 W  ( 9 with faults )
      1  -       1.248ms  49 W
      1  -       1.772ms  50 W
```

At power-up the program looks over the bus: 0x3C, 0x49 and 0x50 answer, 0x48 does not. Then it asks only 0x48.

**Conclusion.** The bus is healthy ( `ck i2` passes its speed, the other parts answer ). The sensor sits at 0x49, not
0x48: its address pin A0 is tied high on this board. Change the address in the program, or tie A0 to ground. Check the
schematic for what else answers at 0x49 before deciding.

## 5. A servo that twitches

> "The servo jerks now and then for no reason."

The specification of a servo signal is short:

```
width: pulse ch1 high 1ms..2ms
beat:  period ch1 20ms+-1%
level: max ch1 >=3
```

```
vf servo.rules rec=servo
[4 of 140, first at 6.6s] FAIL width: pulse ch1 high 1ms..2ms - 1 of 10 broke, worst 2.602ms
[140 of 140] PASS beat: period ch1 20ms+-1%
tr rec=servo ch1 what=high expect=1ms..2ms step=5s
      time  clock             mean      min      max   cycles
        0s  12:00:00.000   1.776ms    1.5ms    1.9ms      250
        5s  12:00:05.000   1.278ms    1.1ms  2.602ms      250  OUT
  ...
PROBLEM: ch1 high leaves 1ms .. 2ms 4 times ( 0 below, 4 above ) of 1400 cycles
  6.641s (12:00:06.640): up to 2.602ms
  6.841s (12:00:06.840): up to 2.602ms
  18.241s (12:00:18.240): up to 2.602ms
  25.441s (12:00:25.440): up to 2.602ms
```

**Conclusion.** The period is right, but four of 1400 pulses are 2.6 ms - beyond the range of the servo, so it jumps to
its end. The signal source, not the servo, is at fault: look for an update of the timer compare register in the middle
of a period, or an interrupt that delays the edge.

## 6. A PWM output against its specification ( a real instrument )

> "This pin must give 1 kHz at 30 %, 0 to 2.5 V. Check it."

On the bench with a DSO-510 alone: the probe hook on the generator output, the generator playing the device.
[pwm.spec](pwm.spec) holds the one point.

```
se gen=1k wave=square duty=30 ampl=2.5 offset=1.25        ( play the device )
pb OUTPUT spec=pwm.spec
point OUTPUT ( the output pin, ch1, a 10x probe ): PASS
ch1 pwm f=1kHz duty=30.0% lo=40mV hi=2.56V
PASS line 1: freq 1k+-1% ( 7 checked, 1kHz .. 1kHz )
PASS line 2: duty 30+-2 ( 7 checked, 30.0% .. 30.0% )
```

The "firmware" changed ( `se duty=36` ):

```
pb OUTPUT spec=pwm.spec note="after the firmware change"
point OUTPUT ( ... ): FAIL
FAIL line 2: duty 30+-2 - 7 of 7 broke, worst 36.0% at t=2.999ms
```

## Writing a new case

Say what the person sees, write the limits from the data sheet or the design ( not from the measured signal ), pick the
points in the order a fault would show, record what comes and goes, and end with the evidence, what is still unknown, and
what to do next.
