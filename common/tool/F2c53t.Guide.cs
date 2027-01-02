// What `h guide` tells of the FNIRSI 2C53T beyond what every instrument of the program does ( ../csharp/Welcome.cs ),
// and its settings as command lines that set them again: what u / re and the NOTE of changed settings compare.

using System.Globalization;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C53T_;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

public sealed partial class F2c53t
{
    public override string Notes => """
        how it takes data
          a handheld with two inputs, 8 bit, couplings dc ac, probes x1 and x10; a signal generator and a multimeter.
          Captures are taken on its scope screen and readings on its meter screen; the tool switches the screen as a
          command needs it: tell the person
          a capture is always 1024 samples of both inputs; no gap-free stream, no rc. The time base is one of the codes
          0..20 ( tb lists them with their rates ); se rate= or span= picks one, not both
          32 codes a division; the converter clips at about 3.1 divisions above 0 V and 3.9 below: a signal must fit
          that window ( s tells it in volts; NOTE says when it is left ). Ranges not calibrated show nominal volts ( cb )
          d0 d1 are CH1 and CH2 cut above a threshold on this computer ( th d0 1.4V, or mid ); vt 1 input=logic keeps the
          input as a line
          acq=peak and acq=avg only with the own FPGA design of the firmware; with the stock one the trigger stays in the
          middle of the capture and pre= moves only the picture on the screen
        what it costs
          1024 samples are few: a period is counted when the signal is several samples a period and a few periods long
          ( a takes care of that; it wants a signal several codes high )
        usual tasks
          before DC levels:  zr ( both probes shorted to their ground clips: ask the person ). The code of 0 V differs
                            from unit to unit and from range to range; s, in and cb say whether it was measured
          see the signal:   a
          frequency:        m ch1
          one shot:         se trig=normal level=1.6V edge=rise, then sn wait=30; read it with m, st, wv
          generator:        se gen=1kHz wave=sine ampl=3V offset=0V duty=50; se wave=off ( 0.1 Hz..25 kHz, 0..3.3 V peak
                            to peak, duty 10..90 ). A wave of your own: tl <file>, then se wave=custom gen=1k
          multimeter:       mt dcv, mt auto, ml 60 ( the leads and jacks must fit the function: ask the person )
          the screen:       vw scope|meter|gen|settings; pn view=spectrum, math=on mathop=subtract
        what changes it, what stops it
          x and a single shot leave it stopped: r. A stopped instrument gives the capture it holds; fo takes a new one
          vt range= keeps the code of the trigger level, so its volts change: give se level= again. A switched off input
          loses the trigger to the other one
          lt 0 darkens the screen until a key; po switches off, and only its Power key switches it on again
          ss stores the settings, rt puts the factory ones, fw writes the firmware: without confirm=yes these only say
          what they would do; add it only when the person agrees
          u does not bring back the table of the custom wave; hold and rel of the meter are taken anew
        when something is wrong
          a DC level off by volts, or "zero not measured": zr. A zero holds with the offset references it was measured
          with: after the X-Y view was changed by a debug command it reads as not measured, zr again
          "level= is outside the input": give one inside the window of the input, se level=mid, or a wider range1=
          "no trigger": fo, se trig=auto, or se level=mid
          no answer: the person checks the cable and the gateway, which needs the speed: gw device=COM5@576000
          the meter of the builds with "DC volts only" changes only the label: the reading stays a DC voltage. Check what
          a reading means before you believe it
          this firmware has not run on a real instrument; the driver was tried only against its virtual instrument: do
          not trust the readings before a known signal, and never measure mains with it
        """;

    static string Exact(double value) => value.ToString("0.############", CultureInfo.InvariantCulture);
    static string Switched(bool on) => on ? "on" : "off";
    static string Lower<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    // one setting a line, in an order that sets them again: each line's words without the last ( or its keys ) name it
    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var lines = new List<string>();
        for (var channel = 0; channel < 2; channel++)
        {
            var v = vertical[channel];
            var of = $"vertical ch{channel + 1}";
            lines.Add($"{of} probe={(v.probe == Packs.Probe.X10 ? 10 : 1)}");
            lines.Add($"{of} on={Switched(v.enabled)}");
            lines.Add($"{of} input={Lower(v.input)}");
            lines.Add($"{of} range={v.Range}");
            lines.Add($"{of} coupling={(v.coupling == Packs.CouplingDcAc.AC ? "ac" : "dc")}");
        }
        for (var line = 0; line < 2; line++)
            lines.Add($"threshold d{line} {(manual[line] is { } t ? Exact(t) + "V" : "mid")}");

        var h = Horizontal;
        lines.Add($"timebase {h.time_base}");
        lines.Add($"timebase column={h.trigger_column}");
        lines.Add($"set acq={Acquires[(int)h.acquire]}");

        var trigger = Trigger;
        lines.Add($"set trig={TriggerModes[(int)trigger.mode]}");
        lines.Add($"set src=ch{Watched + 1}");
        lines.Add($"set edge={(trigger.edge == Packs.Edge.Falling ? "fall" : "rise")}");
        lines.Add($"set level={Exact(LevelVolts())}V");

        // the generator by `set`: what makes it tells its frequency only while it is on
        var g = Generator;
        if (g.on)
        {
            var wave = (int)g.waveform < Waves.Length ? $" wave={Waves[(int)g.waveform]}" : "";
            lines.Add($"set gen={Exact((double)(decimal)new Packs.Hertz(g.frequency_hz))}{wave}");
            if (g.duty_percent is >= 10 and <= 90)
                lines.Add($"set duty={g.duty_percent}");
            lines.Add($"set ampl={Exact((double)(decimal)new Packs.GeneratorVolts(g.amplitude_v))}V");
            lines.Add($"set offset={Exact((double)(decimal)new Packs.GeneratorVolts(g.offset_v))}V");
        }
        else
            lines.Add("set wave=off");

        var m = Meter;
        lines.Add($"meter mode={ModeName(m.mode)}");
        lines.Add($"meter view={Lower(m.view)}");
        lines.Add($"meter hold={Switched(m.hold)}");
        lines.Add($"meter rel={Switched(m.relative)}");

        var p = Panel;
        lines.Add($"panel view={Lower(p.view)}");
        lines.Add($"panel active={(p.active == Packs.TwoChannels.CH2 ? 2 : 1)}");
        lines.Add($"panel math={Switched(p.math)}");
        lines.Add($"panel mathop={Lower(p.math_op)}");
        lines.Add($"panel persist={Switched(p.persistence)}");
        lines.Add($"panel bars={Lower(p.bars)}");
        lines.Add($"panel theme={Lower(p.theme)}");
        lines.Add($"panel autooff={AutoOffs[(int)p.auto_off]}");
        lines.Add($"panel startup={Lower(p.startup)}");
        if (Count(F.Backlight.__id_) > 0)
            lines.Add($"panel brightness={Backlight.percent}");

        // a single shot stops by itself: armed or done is not a setting then
        if (TriggerModes[(int)trigger.mode] != "single")
            lines.Add(trigger.running ? "run" : "stop");
        // the screen last: the lines above switch it as they need
        if (p.mode_hasValue)
            lines.Add($"view {(p.mode == F.DeviceMode.Generator ? "gen" : Lower(p.mode))}");
        return lines;
    }
}
