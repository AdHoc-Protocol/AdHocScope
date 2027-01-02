// What `h guide` tells of the FNIRSI 1013D beyond what every instrument of the program does ( ../csharp/Welcome.cs ), and
// the settings as command lines that set them again, which gives it u, re, cg and the NOTE about settings changed by others.
// Sources: this driver, common/protocol, FNIRSI-1013D/README.md and FNIRSI-1013D/firmware/scope.

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.FNIRSI1013D_;

namespace AdHocScope;

public sealed partial class F1013d
{
    public override string Notes => """
        how it takes data
          two inputs, 8 bit, 8 divisions of volts, 200 MS/s each, or that divided by 1 .. 1048576
          about 30 MHz of real bandwidth ( the maker sells it as 100 MHz ): a rise under 12 ns shows the instrument
          a record is 80 .. 16382 samples an input, 8190 with a filter ( acq=boxcar cic2 cic3 peak )
          d0 is CH1 and d1 is CH2 through a threshold: an input is analog or a line ( ch ch1 mode=analog|logic|1v8|3v3|5v )
          this firmware and this program have run against a virtual instrument only, never on a real 1013D
        what it costs
          a capture takes the time of its record; level= in volts before any capture takes a short capture first
          a stream carries about 500 KB a second ( 500 kS/s of one input ); there is one for the instrument: rc can not
          join a running one ( the recorder ts can ), and no captures until it ends
        usual tasks
          frequency:        co src=ch1 ( the counter of the FPGA ), or m ch1
          amplitude:        a if it does not fit the screen, then m
          a trigger:        se trig=normal edge=rise level=1.6V ( src=ch1|ch2|ext; level=mid )
          a pulse by width: tg kind=pulse longer=off time=1us      the n-th edge: tg kind=nth count=5 idle=1000
          a level held:     tg kind=timeout time=1ms
          one shot:         se trig=single level=..., then c ( wait= how long )
          a series:         gs count=20, then gm <n>; a quiet picture of a repeating signal: av 64
          what the screen holds, nothing armed: pk
          a test signal:    se gen=1kHz duty=50 ( square only, 24 mHz .. 25 MHz, on the calibration post )
        what changes it, what stops it
          every capture from the computer ( c, m, a, gs, av, rc ) stops the instrument's own acquisition and leaves it
          stopped: r when the person is to see it run again. pk does not stop it
          while the computer follows it ( pk, mn, rc, the recorder ) its screen is dark: a touch brings it back
          the ext trigger and the generator share one pin: not both
          ss stores the settings in the instrument, rt puts the factory ones back, dd deletes a file of the card: without
          confirm=yes they only say what they would do; add it only when the person agrees
        when something is wrong
          "not now": a capture or a stream runs ( x, sm off ), its screen shows another view, or ext and the generator
          FPGA bitstream MISMATCH ( in ): no captures until the FPGA is given the bitstream the firmware needs
          "busy": calibration, saving or USB drive mode: repeat; "the FPGA does not answer": rs
        """;

    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var h = Horizontal;
        var t = Trigger;
        var g = Generator;
        static string N(double x) => x.ToString("0.######", CultureInfo.InvariantCulture);
        static string On(bool on) => on ? "on" : "off";
        var lines = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var c = Channel(i);
            var ch = $"channel ch{i + 1}";
            var perDiv = VoltsPerDiv(c); // with the probe, as vdiv= takes it
            lines.Add($"{ch} on={On(c.on)}");
            lines.Add($"{ch} mode={InputModes[(int)c.mode]}");
            lines.Add($"{ch} probe={Probes[(int)c.probe]}"); // before vdiv, which is counted with it
            lines.Add($"{ch} vdiv={(perDiv < 0.9995 ? N(perDiv * 1000) + "mV" : N(perDiv) + "V")}");
            lines.Add($"{ch} coupling={Couplings[(int)c.coupling]}");
            lines.Add($"{ch} invert={On(c.invert)}");
            lines.Add($"{ch} offset={c.offset}");
        }

        // the filter before the record: a filter holds half as many samples. `set` makes the record fit on its way
        lines.Add($"set acq={(h.filter == D.Filter.Off ? "sample" : Filters[(int)h.filter])}");
        lines.Add($"horizontal fir={On(h.fir)}");
        lines.Add($"horizontal divider={h.divider}");

        lines.Add($"trigger src={Sources[(int)t.source]}");
        lines.Add($"trigger edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}");
        lines.Add($"trigger code={t.level}");
        lines.Add($"trigger mode={TriggerModes[(int)t.mode]}");
        if (t.samples_hasValue && t.pretrigger_hasValue)
            lines.Add($"trigger samples={t.samples} pre={t.pretrigger}");
        // one line: a kind that counts is taken only with its count
        lines.Add($"trigger kind={Kinds[(int)t.kind]} longer={On(t.longer_hasValue && t.longer)} count={(t.count_hasValue ? t.count : 0)} idle={(t.idle_hasValue ? t.idle : 0)}");
        if (t.holdoff_hasValue)
            lines.Add($"trigger holdoff={t.holdoff * 5UL}ns"); // a period of the 200 MHz clock

        // RUN / STOP is left out: every capture of the computer stops the instrument, it is no setting to take back
        if (g.frequency_mhz_hasValue)
            lines.Add($"set gen={N(g.frequency_mhz / 1000.0)}"); // it switches the generator on: the next line switches it off again
        lines.Add($"set wave={(g.on ? "square" : "off")}");
        if (g.duty_hasValue)
            lines.Add($"set duty={N(g.duty / 100.0)}%");

        if (Panel.brightness_hasValue && Panel.grid_brightness_hasValue)
            lines.Add($"panel brightness={Panel.brightness} grid={Panel.grid_brightness}");
        return lines;
    }
}
