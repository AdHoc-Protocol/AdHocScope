// What `h guide` tells of the STM32F103 "Blue Pill" beyond what every instrument of the program does
// ( ../csharp/Welcome.cs ): how it takes data, what limits it, what changes it. Numbers: the README of the board and
// its firmware.

namespace AdHocScope;

public sealed partial class Stm32F103
{
    public override string Notes => """
        how it takes data
          two 12-bit inputs inside the chip: ch1 = PA1, ch2 = PA3; eight logic lines d0..d7 = PB8..PB15 ( logic=on beside
              the analog ones, mode=logic alone ). The ground of the board is the ground of the computer
          the bare board takes 0..3.3V and has no protection: a negative or higher voltage can destroy the chip. Ranges
              and offsets exist only with a front end fitted ( fe tells; then s shows the span of each input )
          rate at most: one input 5.14 MS/s, both 2.57, logic alone 6, analog with logic 1.71
          samples a capture: one input 6000, both 2900, logic alone 12000, with logic along 3900 ( one ) / 2300 ( both );
              average and peak captures are shorter
          acq=avg and acq=peak act only at about half the top rate and below ( above it they are as sample ); with the
              logic lines along only acq=sample
        what limits it
          the bare board has no amplifier and no filter: the sample rate is the limit, the shape of a signal up to about
              500kHz; above half the rate a signal appears at a false, lower frequency. Use a source of low output resistance
          noise 2.3..2.6 codes of 4096 ( 0.6..1 with acq=avg ); an open input shows about 0.15V with a period of
              4 samples: that is no signal
          captures of 1000 samples: about 22 a second, so a rare event may pass unseen. No counter, no multimeter
          settings are not stored: after power-up one input, 1 MS/s, auto trigger on ch1, the square wave at 1kHz
          this program was checked with an emulated firmware, not yet on a board: check a first result against a known signal
        usual tasks
          frequency, volts, duty:   m ch1
          the settings do not fit:  a ( finds rate, length, level )
          a line, a bus:            se logic=on ( or mode=logic ), then st d0, ua, i2, sp, de
          one shot:                 se trig=normal level=1.6V, then sn ( trig stays single: se trig=auto after it )
          every sample:             rc 5 ( whole up to 400k values/s at 12 bits, 700k at 8 bits, over all inputs together )
          a test signal:            se gen=1kHz duty=50% ( 3.3V square on PA8, 1Hz..36MHz ); wire PA8 to an input
          a circuit:                sw from=100 to=10k: PA8 drives the circuit and ch1, ch2 takes its output ( a square
                                    wave: the gain is that of its fundamental )
        what changes it, what stops it
          a stream ( sm, or the recording of another viewer ) gives nobody captures: sm off ends it for all
          x holds the screen for the person, but keeps nothing to take later: the next c or w sets it running again
          a long record ( from about 100ms ) is shown while it fills and may come shorter than asked: sn takes it whole
          the turbo rates are for the web page ( its Turbo box ): these commands measure at the normal rates
          fe on|off writes the mark into the flash: confirm=yes, and only when the person agrees; a wrong mark makes
              every voltage wrong
        when something is wrong
          "no trigger": fo takes a capture anyway, trig=auto, or level=mid
          a flat line: the wire and the common ground, the source of the trigger, se range1= with a front end, then try a
          "no answer from the instrument": see whether the gateway runs and has the board; rs restarts the firmware
        """;
}
