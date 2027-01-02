// What `h guide` tells of the FNIRSI 5012H beyond what every instrument of the program does ( ../csharp/Welcome.cs ),
// and its settings as command lines that set them again: what u / re and the NOTE of changed settings compare.

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO5012H;

namespace AdHocScope;

public sealed partial class Dso5012h
{
    public override string Notes => """
        how it takes data
          a pocket scope with one input, 8 bit, couplings dc ac; no generator, no multimeter, no gap-free stream
          d0 is that input through a threshold: the instrument makes the line alone ( se mode=logic ), or this computer
          makes it beside the input ( se logic=on ); lc tells which and sets the threshold
          up to 125 MS/s in binary steps down to about 15 kS/s; the memory is 131072 samples ( 1 ms at the full rate,
          8.6 s at the lowest )
          a capture is len= samples, pre= per cent of them before the trigger ( len not set: what its screen shows, 12
          divisions ); acq=peak gives the lowest and highest of each block of samples
          range= is 8 divisions of the screen ( s tells the window of the input in volts ); probes x1 and x10
          a signal above 62.5 MHz shows as a lower frequency; for the shape of it take about 10 samples a period, which
          means up to about 12 MHz
        what it costs
          a record longer than 100 ms is cut, with trig=auto and normal, from a running ring at a quarter of the rate (
          s says so ); trig=single records at the full rate
        usual tasks
          see the signal:   a
          frequency:        m ch1
          one shot:         se trig=normal level=1.6V edge=rise, then sn; read it with m, st, wv
          all the memory:   x ( or sn ), then me from= count= peak=
          a gapless record: rc 2 ( one record from the memory, up to 8.6 s; puts the settings back )
          hours:            lg 3600 every=1s ( lowest, mean, highest of every interval; between captures nothing is
                            seen ), lw shows a kept one, cv the captures of a file
          both edges:       se edge=both
          logic:            se mode=logic, lc threshold=1.4V ( or threshold=mid: half way up the signal there is now )
          the input itself: vt vdiv=1V pos=-2 coupling=ac probe=10      the time: hz tdiv=1ms position=0
        what changes it, what stops it
          me wants a stopped instrument, and x and sn leave it stopped: r. A stopped one gives the capture it holds; with
          trig=single each c arms a new shot, so read the one you have with m, wv
          while the program watches, the screen of the instrument is dark and says REMOTE CONTROL; any of its buttons
          brings it back: tell the person
          rt puts the factory settings ( the calibration stays ): without confirm=yes it only says so; ask the person first
          the calibration is read ( cb ), not written
        when something is wrong
          "the acquisition runs" ( me ): x, or sn
          level= outside the trigger: it reaches 4 divisions around the middle of the screen: a wider range1=, or vt pos=
          "no trigger": fo takes a capture anyway, se trig=auto, or se level=mid
          this firmware has never run on a real instrument ( it needs a new microcontroller ); the driver was tried only
          against the firmware compiled for a computer. The USB cable joins the probe ground to the computer: a ground
          clip on a wrong point can do damage
        """;

    static string Exact(double value) => value.ToString("0.############", CultureInfo.InvariantCulture);

    // one setting a line, in an order that sets them again: each line's words without the last ( or its keys ) name it
    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var h = Horizontal;
        var v = Vertical;
        var t = Trigger;
        var use = Use;
        var lines = new List<string>
        {
            $"vertical probe={Factor}",
            $"vertical coupling={(v.coupling == Packs.CouplingDcAc.AC ? "ac" : "dc")}",
            $"vertical vdiv={Exact(PerDivision((int)v.volts_div) * Factor)}V",
            $"vertical pos={Exact(v.offset_px / (double)Pixels)}",
            $"horizontal tdiv={Exact(Constants.PS_PER_DIV[(int)h.time_div] * 1e-12)}s",
            $"horizontal ratelimit={h.rate_limit}",
            $"horizontal position={Exact(h.position_ns / 1e9)}s",
            // the window of the captures, kept on this computer: after the time base, which sets it to the screen
            $"horizontal len {session.Len}",
            $"horizontal pre {session.Pre.ToString("R", CultureInfo.InvariantCulture)}",
            $"set acq={(session.Peak ? "peak" : "sample")}",
            $"logic inputs={InputUses[(int)use]}",
        };
        if (use == Packs.Inputs.Logic)
            lines.Add($"logic threshold={Exact(VoltsOf(v.threshold))}V");
        else if (use == Packs.Inputs.Mixed)
            lines.Add(session.Threshold is { } at ? $"logic threshold={Exact(at * Factor)}V" : "logic follow");
        lines.Add($"set trig={TriggerModes[(int)t.mode]}");
        lines.Add($"set edge={Edges[(int)t.edge]}");
        if (use != Packs.Inputs.Logic) // of the line alone the threshold is the level
            lines.Add($"set level={Exact(LevelVolts() * Factor)}V");
        lines.Add($"panel brightness={Panel.brightness}");
        lines.Add($"panel measurements={(Panel.measurements ? "on" : "off")}");
        // a single shot stops by itself: armed or done is not a setting then
        if (TriggerModes[(int)t.mode] != "single")
            lines.Add(t.running ? "run" : "stop");
        return lines;
    }
}
