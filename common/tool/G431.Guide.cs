// What `h guide` tells of the STM32G431 and STM32G474 beyond what every instrument of the program does
// ( ../csharp/Welcome.cs ): how they take data, what limits them, what changes them. Numbers: the README of each board,
// Chip.cs and the firmware.

namespace AdHocScope;

public abstract partial class Stm32G4
{
    public override string Notes
    {
        get
        {
            var big = Chip.Board == "STM32G474";
            return $"""
                how it takes data
                  the inputs are pins of the chip: any set of them ( ip a1,a3,b0 ), 12 bits, 0..3.3V, no protection on the board; a
                      wire and a common ground is all a signal needs. Lines d0..d15 = PB0..PB15: a pin taken as analog input is no line
                  ch1 and ch2 name the first and the second input that is on; gn <pin> x1..x64 is an amplifier in the chip, on
                      {Amplified(Chip)} alone
                  rate of one input alone at most: {(big ? "5.3 MS/s on a0 a1 b0 b1 b11 b12 b14 b15, 2.8 on the others" : "5.3 MS/s on a0 a1 b11; 2.8 on a2 a3 a6 a7 b14 c4; 2.2 on a4 a5 b0 b1 b2 b12 b15")}; more
                      inputs share the converters ( in tells the rates ). Logic lines alone 18.9 MHz
                  the record memory: {Chip.Memory} samples for all inputs together ( acq=peak takes two a sample )
                  a rate= above the rated one raises the clocks by itself ( overclock, beyond the datasheet{(big ? ": the noise about doubles" : "")} );
                      a lower rate brings them back
                what limits it
                  no amplifier or filter in front beside gn: above half the rate a signal appears at a false, lower frequency. Use a
                      source of low output resistance
                  no multimeter; settings are not stored: after power-up a1, 1 MS/s, 2000 samples, auto trigger, the square wave
                      on at 1kHz
                  {(big ? "the program was built for this board and not yet run on one: check a first result against a known signal"
                        : "the accuracy of the volts and the amplifiers were not checked with signals from outside")}
                generators
                  square wave on {Chip.SquarePin} ( se gen= duty= ), waveforms on {Chip.WavePin} ( se wave=sine gen=1k ampl= offset=, or tl then
                      wave=table ). The square wave drives from power-up
                  {(big ? "the waveform pin is b12 and d12 too: switch it off ( se wave=off ) before a signal is connected there"
                        : "both pins are inputs or lines too ( b1 and d1, d9 ): se gen=off wave=off before a signal is connected there")}
                  without any wire: {(big ? "se wave=sine gen=1k shows on b12 itself" : "the waveform reads as b1, the square wave as the line d9")}
                usual tasks
                  frequency, volts, duty:   ip a1, then m ch1
                  find the settings:        a a1 ( a d0 for a line, a both for two )
                  one shot:                 se trig=normal level=1.6V, then sn ( trig stays single: se trig=auto after it )
                  a line, a bus:            ip none d=0-7, then st d0, ua, i2, sp, de
                  every sample:             rc 5 ( whole to about 500k values/s at 12 bits, 850k at 8, over all inputs; what the
                                            link does not take is counted and told )
                  a circuit:                sw from=100 to=100k in=a1 out=a3: {Chip.WavePin} drives it and a1, its output on a3
                what changes it, what stops it
                  a stream ( sm, or the recording of another viewer ) gives nobody captures: sm off ends it for all
                  x holds the screen for the person, but keeps nothing to take later: the next c or w sets it running again
                  a long record ( from about 0.1s ) is shown while it goes on and may come shorter than asked: sn takes it whole
                  jn ( wires fitted between pins ) and bl ( calibration ) are written into the flash and u does not take them back:
                      without confirm=yes they only say what they would do; add it only when the person agrees. A wrong jn or
                      calibration gives wrong volts or times
                when something is wrong
                  "no trigger": fo takes a capture anyway, trig=auto, or level=mid
                  a flat line: ip ( is the pin taken? ), the wire and the common ground, the source of the trigger, then try a
                  "PB.. is an analog input now": take another line, or take that input away
                  "no answer from the instrument": see whether the gateway runs and has the board; rs restarts it; bo and fw write
                      a new firmware ( confirm=yes )
                """;
        }
    }
}
