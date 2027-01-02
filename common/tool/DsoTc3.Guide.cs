// What `h guide` tells of the DSO-TC3 beyond what every instrument of the program does ( ../csharp/Welcome.cs ), and the
// settings as command lines that set them again, which gives it u, re, cg and the NOTE about settings changed by others.
// Sources: this driver, common/protocol, DSO-TC3/README.md and DSO-TC3/firmware/src.

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSOTC3;

namespace AdHocScope;

public sealed partial class DsoTc3
{
    public override string Notes => """
        how it takes data
          one input ch1, 12 bit, x1 or x10 probe, ac or dc, 8 divisions of volts; 500 kHz by the maker's figure; d0 is that
          input through a threshold, not a second input. No multimeter here; its component tester works on the instrument
          a capture is always 600 samples with the trigger in the middle: len= and pre= are no settings, span= sets the time
          time bases 1us .. 10s a division, 25 samples a division ( 10.3 MS/s at 1us and 2us, 5.1 at 5us )
          100ms a division and slower is the roll: at most 250 samples a second without gaps, a capture is the next 600
          ( 2.4 s at 100ms, 4 minutes at 10s ), no single shot there
          this extension and this program have run on a computer only, never on a real DSO-TC3
        what it costs
          while the computer takes captures or settings the panel says REMOTE CONTROL: a button brings the screen back,
          and that press does nothing else
          captures are separate bursts with time between them that is not seen ( fr n=10 takes a series, counts the lost )
        usual tasks
          frequency, amplitude:   a ( range, time base, level ), then m ch1
          a trigger:              se trig=normal edge=rise level=1.6V ( level=mid; tg level= is in units of the screen )
          one shot:               se level=..., sn wait=10 ( it stays stopped after; r goes on ); pk the held picture
          logic:                  se mode=logic level=1.6V ( the instrument's own line ) or se mode=one logic=on
                                  ( the line beside the analog input, made here ); lc threshold=mid
          every sample, slow:     rc <s> ( sets 100ms a division for the record and puts yours back ); hours: lg <s>
          a test signal:          se wave=sine gen=1kHz ampl=1V ( sine square pulse triangle ramp dc, 1Hz .. 100kHz,
                                  10mV .. 3.3V ); it can not be switched off: quietest is wave=dc ampl=10mV
          response of a filter:   sw ( the generator to the circuit, its output to the input ): swing only, no phase
        what changes it, what stops it
          its buttons change settings too; kp presses one from here ( back select up down plus minus hold )
          x holds the acquisition: c and fo then give the held picture, not a new one; r goes on
          sn, and se trig=single, leave it stopped after the shot
        when something is wrong
          "the oscilloscope is not on its screen" ( settings refused, no captures ): kp back, then in tells the screen
          "a button of it is being pressed": repeat
          no capture: s ( stopped? trigger? ), fo takes one anyway, se trig=auto
        """;

    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var v = Vertical;
        var tr = Trigger;
        var g = Generator;
        var use = Use;
        static string N(double x) => x.ToString("0.######", CultureInfo.InvariantCulture);
        var perDiv = Constants.UV_PER_DIV[(int)v.volts_div] / 1e6; // at x1, as vt takes it
        // the order is that of replaying: what the trigger level is counted on ( probe, range, position, line ) before it
        var lines = new List<string>
        {
            $"set probe1={FactorNow}",
            $"vertical vdiv={(perDiv < 0.9995 ? N(perDiv * 1000) + "mV" : N(perDiv) + "V")}",
            $"vertical coupling={Couplings[(int)v.coupling]}",
            $"vertical position={v.position}",
            $"horizontal tdiv={Units.Si(Div((int)Horizontal.time_div), "s")}",
        };
        if (use == Packs.Inputs.Analog)
            lines.Add("logic inputs=analog");
        else
        {
            var threshold = use == Packs.Inputs.Logic ? N(VoltsOf(v.threshold)) + "V" : session.Threshold is { } at ? N(at) + "V" : "mid";
            lines.Add($"logic inputs={InputUses[(int)use]} threshold={threshold}");
        }
        lines.Add($"trigger mode={TriggerModes[(int)tr.mode]}");
        lines.Add($"trigger edge={Edges[(int)tr.edge]}");
        lines.Add($"trigger level={tr.level}");
        lines.Add($"set wave={Waves[(int)g.wave]}");
        lines.Add($"set gen={g.frequency_hz}");
        lines.Add($"set duty={g.duty}%");
        lines.Add($"set ampl={N(g.amplitude_mv / 1000.0)}V");
        if (tr.mode != Packs.BasicTriggerMode.Single) // a single shot stops by itself: armed or done is not a setting then
            lines.Add(tr.running ? "run" : "stop");
        return lines;
    }
}
