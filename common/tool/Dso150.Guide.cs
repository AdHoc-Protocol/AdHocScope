// What `h guide` tells of the DSO150 beyond what every instrument of the program does ( ../csharp/Welcome.cs ), and the
// settings as command lines that set them again, which gives it u, re, cg and the NOTE about settings changed by others.
// Sources: this driver, common/protocol, DSO150/README.md and DSO150/firmware/src.

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO150_;

namespace AdHocScope;

public sealed partial class Dso150
{
    public override string Notes => """
        how it takes data
          one input ch1, 12 bit, 0 .. 200 kHz ( the maker's figure ), x1 or x10 probe; 11 input ranges ( rg lists them,
          rg 0 grounds the input ); d0 is that input through a threshold, not a second input
          coupling gnd/dc/ac is a switch on the case: s shows where it stands, only a hand moves it
          the rate asked is made as near as the converters can, with acq=avg and peak in coarser steps: s tells it
          a capture is 64 .. 4400 samples ( shorter with acq=avg or peak ), up to 5.14 MS/s; at 5.14, 2.57 and 1.29 MS/s
          the converter runs above its data sheet, so the accuracy there is unknown
          in trig=free or auto a record longer than 100 ms comes while it fills: without a trigger it may stop at about
          2000 samples ( 800 with acq=peak ), however long the len= asked
          this firmware and this program have run against a virtual instrument only, never on a real DSO150
        what it costs
          the link is a serial port: a stream carries about 60k values a second of 12 bits, rc <s> bits=8 goes faster
          while the computer takes captures, settings or a stream, the screen of the instrument is off; a key brings it back
          while a stream runs ( sm <rate>, rc, a recording of the gateway ) nobody gets captures: rc takes it, sm off ends it
        usual tasks
          frequency, amplitude:   a if the signal does not fit, then m ch1
          a trigger:              se trig=normal edge=rise level=1.6V hyst=0.1V ( edge=both too; level=mid )
          one shot:               se trig=single level=..., then c ( every c arms anew; wait= how long for the trigger )
          logic:                  se mode=logic level=1.6V ( the line alone ) or se mode=one logic=on; th 1.6V moves the threshold
          a test signal:          se gen=1kHz duty=50 ( square only, on the test lug; ampl=3.3V, on some boards also 0.1V )
          response of a filter:   ro from=100 to=100k points=10, the test lug to the circuit, its output to the input
        what changes it, what stops it
          the keys of the instrument change settings too; while a menu of it is open, no captures come
          x holds ( c then says "the acquisition is held" ), r goes on; a push of its knob ends a stream
          zr, zl, bz, bv, bg, br and bt write the calibration into the instrument: without confirm=yes they only say what
          they would do; add it when the person agrees ( zr and bz want the input shorted; bk <name> keeps the present one )
        when something is wrong
          "no captures now: a stream runs": sm off ( it ends it for every viewer )
          no capture: fo takes one anyway, se trig=auto, or level=mid; check rg is not 0 and the switch not at gnd
          a calibration is refused as busy: repeat; rs restarts the firmware
        """;

    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var h = Horizontal;
        var t = Trigger;
        var v = Vertical;
        var g = Generator;
        static string N(double x) => x.ToString("0.######", CultureInfo.InvariantCulture);
        var mode = v.inputs == Packs.Inputs.Logic ? "mode=logic logic=on" : v.inputs == Packs.Inputs.Mixed ? "mode=one logic=on" : "mode=one logic=off";
        // the order is that of replaying: what levels are counted in ( probe, range ) before the levels
        var lines = new List<string>
        {
            $"set probe1={N(Probe(0))}",
            $"set {mode}",
            $"range {v.input_range}",
            $"set acq={Acquires[(int)h.acquire]}",
            $"set rate={h.rate_hz}",
            $"set len={h.length}",
            $"set pre={N(h.pretrigger_permille / 10.0)}%",
            $"set trig={TriggerModes[(int)t.mode]}",
            $"set edge={Edges[(int)t.edge]}",
        };
        if (v.input_range != 0) // a grounded input has no volts
        {
            if (v.inputs != Packs.Inputs.Logic)
            {
                lines.Add($"set level={N(VoltsOf(t.level))}V");
                lines.Add($"set hyst={N(t.hysteresis * Scale().Per * Probe(0))}V");
            }
            if (v.inputs != Packs.Inputs.Analog)
                lines.Add($"threshold {N(VoltsOf(v.threshold))}V");
        }
        if (g.frequency_hz > 0)
            lines.Add($"set gen={g.frequency_hz}"); // it switches the generator on: the next line switches it off again
        lines.Add($"set wave={(g.on ? "square" : "off")}");
        lines.Add($"set duty={N(g.duty_permille / 10.0)}%");
        if (Identity?.board != D.Info.Board.Fnirsi)
            lines.Add($"set ampl={(g.low_amplitude ? "0.1V" : "3.3V")}");
        lines.Add(Subscription.stream_hz > 0 ? $"stream {Subscription.stream_hz}" : "stream off");
        if (t.mode != D.TriggerMode.Single) // a single shot stops by itself: armed or done is not a setting then
            lines.Add(t.running ? "run" : "stop");
        return lines;
    }
}
