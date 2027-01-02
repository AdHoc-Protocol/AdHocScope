// What `h guide` tells of the FNIRSI 2C23T beyond what every instrument of the program does ( ../csharp/Welcome.cs ),
// and its settings as command lines that set them again: what u / re and the NOTE of changed settings compare.

using System.Globalization;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C23T_;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

public sealed partial class F2c23t
{
    public override string Notes => """
        how it takes data
          a handheld with two inputs, 8 bit, couplings dc ac, probes x1 and x10; a signal generator and a multimeter. Its
          screen is one of scope, meter, generator: captures are taken on the scope screen only, readings on the meter's,
          and the generator is silent while the meter has it. The tool switches the screen as a command needs it: tell
          the person
          a capture is 12 divisions: 2048 samples of each input with both on, 4096 of one input alone ( hardware 4.0: 2048
          ), about 150 samples a division ( 25 on hardware 4.0 ), at most 50 MS/s ( 40 ); the analog input takes about
          10 MHz ( the maker's figure )
          range= is 8 divisions, 20mV..10V a division; the converter sees 128 codes each side of the middle, about 25 a
          division ( s tells the window of each input in volts )
          d0 d1 are CH1 and CH2 through a threshold, made by the instrument: se mode=logic or ch ch1 logic=on
          threshold=1.4V; they go off again when the connection ends
          from 50ms/div ( hardware 4.0: 100ms ) in the yt display it rolls: points as they come, at most 500 a second
        what it costs
          a stream of every sample ( rc ) exists only in that roll: for slow signals. acq=sample only ( peak detection is
          chosen on the instrument, on older boards )
          as waits for the instrument's own auto set, up to 20 s; zr takes a minute or more
        usual tasks
          see the signal:   a ( this computer ) or as ( the instrument's own )
          frequency:        m ch1
          one shot:         se trig=normal level=1.6V edge=rise, then sn wait=30; read it with m, st, wv
          the screen:       vw scope|meter|gen
          generator:        ge 1000 wave=sine ampl=3V duty=50; ge sweep=log from=100 to=10000 ms=1000; ge fm=on fmhz=2;
                            ge off. A wave of your own: tl <file>, or wf <file.csv> drive=path
                            sweep and FM go one at a time: switching one on switches the other off
          multimeter:       mt dcv n=5, ml 60 dcv ( the leads and jacks must fit the function: ask the person )
          its screen:       sc drive=path ( a screenshot goes to the drive of the instrument ); dv lists the drive
        what changes it, what stops it
          x and sn leave it stopped: r. A held capture keeps its time base: r first ( coupling and offset are ignored
          while it is held ). With trig=single each c arms a new shot, so read the one you have with m, wv; a stopped
          instrument otherwise gives the capture it holds
          fo takes a capture now: a held one is replaced
          while the program watches, the screen says REMOTE CONTROL ( any key brings it back )
          zr calibrates the zero of the inputs ( both probes shorted ) and changes the calibration; ss stores the settings;
          dd deletes a file of its drive; fw writes the firmware: without confirm=yes these only say what they would do;
          add it only when the person agrees
          u does not bring back the table of the custom wave; hold and rel of the meter are taken anew
        when something is wrong
          "level= is outside the input": give one inside the window of the input, se level=mid, or a wider range1=
          "no trigger": fo, se trig=auto, or se level=mid
          no answer: the person checks the cable and the gateway ( gw device=COMn )
          a file fetched from the drive ( dg ) can not be opened by this program yet
          this firmware has not run on a real 2C23T; the driver was tried only against its virtual instrument: check a
          known signal before you believe a reading
        """;

    static string Exact(double value) => value.ToString("0.############", CultureInfo.InvariantCulture);
    static string Switched(bool on) => on ? "on" : "off";

    // one setting a line, in an order that sets them again: each line's words without the last ( or its keys ) name it
    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var lines = new List<string>();
        for (var channel = 0; channel < 2; channel++)
        {
            var v = Vertical[channel];
            var of = $"channel ch{channel + 1}";
            // the probe before the volts a division, which are told at its tip
            lines.Add($"{of} probe={Times(v.probe)}");
            lines.Add($"{of} on={Switched(v.enabled)}");
            lines.Add($"{of} vdiv={Exact(VoltsDivs[(int)v.volts_div] * Times(v.probe))}V");
            lines.Add($"{of} coupling={(v.coupling == Packs.CouplingAcDc.AC ? "ac" : "dc")}");
            lines.Add($"{of} offset={v.zero_offset}");
            lines.Add($"{of} logic={Switched(v.logic)}");
            lines.Add($"{of} threshold={Exact(v.threshold_mv / 1000.0)}V");
        }

        var h = Horizontal;
        // by the time of the whole screen: this way goes for a held capture too
        lines.Add($"set span={Exact(ScreenSeconds((int)h.time_div))}s");
        lines.Add($"timebase pos={h.trigger_position}");
        lines.Add($"timebase display={Displays[(int)h.display]}");

        var t = Trigger;
        lines.Add($"set trig={TriggerModes[(int)t.mode]}");
        lines.Add($"set src=ch{(int)t.source + 1}");
        lines.Add($"set edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}");
        lines.Add($"set level={Exact(LevelVolts)}V");

        var g = Generator;
        lines.Add(g.on && g.frequency_hz > 0 ? $"gen {g.frequency_hz}" : $"gen {Switched(g.on)}");
        lines.Add($"gen wave={Waves[(int)g.waveform]}");
        if (g.duty_percent is >= 1 and <= 100)
            lines.Add($"gen duty={g.duty_percent}");
        lines.Add($"gen ampl={Exact(g.amplitude_dv / 10.0)}V");
        if (g.sweep_hasValue)
            lines.Add($"gen sweep={(g.sweep == F.SweepMode.Off ? "off" : g.sweep == F.SweepMode.Linear ? "lin" : "log")}");
        if (g.sweep_start_hz_hasValue)
            lines.Add($"gen from={g.sweep_start_hz}");
        if (g.sweep_stop_hz_hasValue)
            lines.Add($"gen to={g.sweep_stop_hz}");
        if (g.sweep_ms_hasValue && g.sweep_ms is >= 100 and <= 9999)
            lines.Add($"gen ms={g.sweep_ms}");
        if (g.fm_hasValue)
            lines.Add($"gen fm={Switched(g.fm)}");
        if (g.fm_source_hasValue)
            lines.Add($"gen fmsrc={g.fm_source.ToString().ToLowerInvariant()}");
        if (g.fm_hz_hasValue && g.fm_hz is >= 1 and <= 10)
            lines.Add($"gen fmhz={g.fm_hz}");

        // the function before hold and rel, which a change of it drops; rel before hold, which it drops too
        lines.Add($"meter {Functions[(int)Meter.mode]}");
        lines.Add($"meter rel={Switched(Meter.relative)}");
        lines.Add($"meter hold={Switched(Meter.hold)}");

        var p = Panel;
        if (p.brightness_hasValue)
            lines.Add($"panel brightness={p.brightness}");
        if (p.beep_volume_hasValue)
            lines.Add($"panel beep={p.beep_volume}");
        if (p.sleep_hasValue)
            lines.Add($"panel autooff={Sleeps[(int)p.sleep]}");
        if (p.startup_hasValue)
            lines.Add($"panel startup={Starts[(int)p.startup]}");

        // the acquisition is told on the scope screen only, and a single shot stops by itself
        if (p.mode_hasValue && p.mode == F.DeviceMode.Scope && TriggerModes[(int)t.mode] != "single")
            lines.Add(t.running ? "run" : "stop");
        // the screen last: the lines above switch it as they need
        if (p.mode_hasValue)
            lines.Add($"view {(p.mode == F.DeviceMode.Scope ? "scope" : p.mode == F.DeviceMode.Meter ? "meter" : "gen")}");
        return lines;
    }
}
