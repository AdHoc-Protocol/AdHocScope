// What `h guide` tells of the DSO-510 beyond what every instrument of the program does ( ../csharp/Welcome.cs ): how it
// takes data, what limits it, what changes it. Numbers: the README of the instrument ( those of bandwidth and input
// voltage are the maker's ); behaviour: its firmware.

namespace AdHocScope;

public sealed partial class Dso510
{
    public override string Notes => """
        how it takes data
          one input ( ch1, BNC ), 8 bit: 25 codes a division, 8 divisions of volts ( range1= is all 8 ). d0 is the same input
              through a threshold, not a second signal ( logic=on )
          the time base rules rate and length: a capture is four screens of ten divisions, 4800 samples at most; 48 MS/s from
              50ns to 2us/div, 24 at 5us, 12 at 10us, then 6 MS/s down to 2.4 kS/s at 50ms. Ask span= or rate=, not len= alone
          the clip of the probe is the ground of the USB cable
        what limits it
          10mV to 10V a division at probe x1, up to 40V ( x10: ten times that ); bandwidth 10MHz ( both the maker's figures )
          acq=low|medium|high ( avg = high ) lower the noise but flatten pulses shorter than what is averaged; at 24 and
              48 MS/s a filter removes a spike of one sample, also a real pulse of 20ns
          about 1 capture of 100 at 48 MS/s has one sample in four read 20ns late: repeat before believing such a jitter
          a pickup of 2mV is enough for the trigger. There is no hyst= to set
        usual tasks
          frequency, volts, duty:   m ch1, or ms ( the instrument's own twelve numbers; it ENDS a running stream )
          the settings do not fit:  a ( for ch1 it is the Auto key of the instrument ); a d0 for a line
          one shot:                 se trig=normal level=1V, then sn
          every sample:             rc 5 ( the stream: 1k to 500k samples a second, rate= )
          a test signal:            se wave=sine gen=1kHz ampl=1V ( 1Hz..50kHz, 0.1..3Vpp, offset= 0..3.1V, duty= for square; tl for
                                    your own wave ); it runs while the scope captures
          a circuit:                sw from=20 to=50k: the generator drives it, the input takes its output ( amplitude only, no phase )
          keep on the instrument:   dw, dv, dg <n> ( its own drive )
        what changes it, what stops it
          x stops it: it holds that capture and c gives it again; r goes on. fo takes a new one in its place
          a single shot stops it too: r or sn arms it again
          a stream ( sm, or the recording of another viewer ) gives nobody captures: sm off ends it for all
          a menu or the generator page open on the instrument holds the captures: kp Mode closes it
          while a program is served the screen of the instrument is dark: any key on it brings it back
          the person turns its keys while you work: a NOTE line or s tells what stands now
          zr zeroes all ranges ( 1-2 min, the probe shorted to its ground clip, nothing else is answered ); po switches it
              off and only its Power key switches it on again
          zr, ss, rt, dd and fw write for good: without confirm=yes they only say what they would do; add it only when
              the person agrees
          the instrument stores its settings as it is switched off ( ss stores them at once )
        when something is wrong
          "no capture from the instrument": s ( STOPPED? a stream? ), a menu on its screen, then fo
          "no trigger": fo, trig=auto, or level=mid
          a flat line: the probe and its ground, coupling1=, probe1=, range1=, then try a
        """;
}
