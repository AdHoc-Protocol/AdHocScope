// What `h guide` tells of the ZT703S beyond what every instrument of the program does ( ../csharp/Welcome.cs ), and the
// settings as command lines that set them again, which gives it u, re, cg and the NOTE about settings changed by others.
// Sources: this driver, common/protocol and ZT703S/README.md.

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.ZT703S_;

namespace AdHocScope;

public sealed partial class Zt703s
{
    public override string Notes => """
        how it takes data
          two inputs, 8 bit, 8 divisions of volts, 20mV .. 10V a division x probe ( x1 .. x10000 ); 50 MHz and 300 V by
          the maker's figures. ZT706S is the same with another generator
          time bases 10ns .. 20s a division, 10 divisions; a record of 64k, 128k, 256k or 512k points shared by the inputs
          that are on: rate and record follow from each other ( se rate= span= len= )
          up to 140 MS/s on each input, 280 on CH1 alone ( tb interleave=on ); less in a slower run mode of the instrument
          d0 is CH1 and d1 is CH2 through a threshold, made by this computer: not inputs of their own
          this firmware and this program have run against a virtual instrument only, never on a real ZT703S
        what it costs
          a capture takes its ten divisions of time ( 1s a division: 10 s ); a long record takes seconds to come: wn
          first= max= brings a part of it
          no stream without gaps: no rc; ts records captures
          while the computer takes captures, meter or counter readings the screen is black with REMOTE CONTROL: any key
          brings it back, and that press does nothing else
        usual tasks
          frequency:        co ( hardware counter, each input that is on ), or m
          amplitude:        a if the signal does not fit, then m ( as is the instrument's own automatic setup )
          a trigger:        se trig=normal edge=rise level=1.6V ( level=mid )
          a pulse by width: tg type=width cond=less max=1us      runt: tg type=runt level=0.5V level2=2.5V
          video:            tg type=video video=pal event=anyline
          one shot:         se trig=single level=..., then c ( every c arms anew; wait= how long for the trigger )
          logic:            se mode=logic level=1.6V, or se mode=one logic=on; th d0 1.6V|mid moves a threshold
          a multimeter:     mt vdc ( vac res cont diode cap adc temp ... ), ml 60 logs it, zs resets min and max
          a test signal:    ge on hz=1kHz wave=sine ampl=1V offset=0.5V ( a square above 100kHz swings 3.3V only )
          your own wave:    tl file, then ge wave=custom hz=1kHz
        what changes it, what stops it
          its keys change settings too; kp presses one from here. x ( or the HOLD key ) holds the capture: it stays as
          taken whatever the settings say after; r goes on
          mt runs the meter beside the scope ( view parallel on ): vw parallel=off ends it
          zr software|hardware writes the zero of the scope into the instrument: without confirm=yes it only says so; no way
          back to the factory zero over the link: both inputs shorted, and confirm=yes only when the person agrees
        when something is wrong
          "Refused": not possible now - held, busy, the last channel, a trigger on a channel that is off: s
          "Unsupported": this model or build has no such function; FAULT in the generator's line: se wave=off, then on
          no capture: fo takes one anyway, se trig=auto, level=mid; cr tells a fault an earlier run ended in
        """;

    static readonly string[] LineUses = ["off", "only", "beside"];          // of th d0 use
    static readonly string[] Views = ["scope", "meter", "gen"];             // InstrumentMode
    static readonly string[] Offs = ["never", "30s", "1", "2", "5", "10", "30"]; // BacklightOff
    static readonly string[] Idles = ["dark", "5", "10", "15", "20", "25"]; // IdleLevel
    static readonly string[] PowerOffs = ["never", "15", "30", "60"];       // PowerOff

    /// <summary>Whether a line is taken from an input: not at all, in place of the analog input, or beside it.</summary>
    void LineUse(int line, int use)
    {
        Refresh();
        (inputs.AsLine[line], inputs.AlsoAnalog[line]) = (use != 0, use == 2);
        Threshold(line, inputs.Threshold[line]); // kept in the file, and the trigger of a line goes to its threshold
        Forget();
    }

    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var h = Horizontal;
        var t = Trigger;
        var g = Generator;
        static string N(double x) => x.ToString("0.######", CultureInfo.InvariantCulture);
        static string On(bool on) => on ? "on" : "off";
        static string Low<T>(T value) => value!.ToString()!.ToLowerInvariant();

        // the order is that of replaying: an input comes on before the trigger moves to it, and goes off after it left
        var lines = new List<string>();
        for (var i = 0; i < 2; i++)
            if (channels[i].enabled)
                lines.Add($"channel ch{i + 1} on");
        lines.Add($"trigger src=ch{(int)t.channel + 1}");
        for (var i = 0; i < 2; i++)
            if (!channels[i].enabled)
                lines.Add($"channel ch{i + 1} off");
        for (var i = 0; i < 2; i++)
        {
            var c = channels[i];
            var ch = $"channel ch{i + 1}";
            var perDiv = PerDivision(c); // with the probe, as vdiv= takes it
            lines.Add($"{ch} probe={c.probe_numerator} probediv={c.probe_denominator}"); // before vdiv, which is counted with it
            lines.Add($"{ch} vdiv={(perDiv < 0.9995 ? N(perDiv * 1000) + "mV" : N(perDiv) + "V")}");
            lines.Add($"{ch} coupling={(c.coupling == Packs.CouplingDcAc.AC ? "ac" : "dc")}");
            lines.Add($"{ch} pos={c.position}");
        }
        for (var i = 0; i < 2; i++)
        {
            lines.Add($"threshold d{i} use {LineUses[!inputs.AsLine[i] ? 0 : inputs.AlsoAnalog[i] ? 2 : 1]}");
            lines.Add($"threshold d{i} {(inputs.Threshold[i] is { } at ? N(at) + "V" : "mid")}");
        }

        lines.Add($"timebase len={Low(h.record_length)[1..]}k");
        lines.Add($"timebase long={On(h.longer_record)}");
        if (Identity!.interleave)
            lines.Add($"timebase interleave={On(h.interleave)}");
        lines.Add($"timebase roll={On(h.roll_auto)}");
        lines.Add($"timebase div={Units.Si(TimeDivSeconds((int)h.time_div), "s")}");

        lines.Add($"trigger type={Low(t.tYpe)}");
        lines.Add($"trigger edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}");
        lines.Add($"trigger pos={N(t.position / 10.0)}%");
        lines.Add($"trigger reject={On(t.reject)}");
        lines.Add($"trigger code={t.level}");
        if (t.condition_hasValue)
            lines.Add($"trigger cond={Low(t.condition)}");
        if (t.min_ns_hasValue)
            lines.Add($"trigger min={t.min_ns}ns");
        if (t.max_ns_hasValue)
            lines.Add($"trigger max={t.max_ns}ns");
        if (t.level2_hasValue)
            lines.Add($"trigger code2={t.level2}");
        if (t.video_standard_hasValue)
            lines.Add($"trigger video={Low(t.video_standard)}");
        if (t.video_event_hasValue)
            lines.Add($"trigger event={Low(t.video_event)}");
        if (t.video_line_hasValue && t.video_line > 0)
            lines.Add($"trigger line={t.video_line}");
        lines.Add($"trigger mode={TriggerModes[(int)t.mode]}");

        if (g.arbitrary_rate_hz_hasValue && g.arbitrary_rate_hz > 0)
            lines.Add($"gen rate={g.arbitrary_rate_hz}");
        if (g.square_drive_hasValue)
            lines.Add($"gen drive={Low(g.square_drive)}");
        if (g.dac_scale_mv_hasValue && g.dac_scale_mv >= 1000)
            lines.Add($"gen dac={g.dac_scale_mv}");
        if (Identity.generator_levels)
        {
            if (g.minimum_code_hasValue && g.maximum_code_hasValue)
                lines.Add($"gen codes={g.minimum_code}..{g.maximum_code}"); // it takes the custom level: the next line follows
            if (g.level_hasValue)
                lines.Add($"gen level={Low(g.level)}");
        }
        else if (g.amplitude_mv_hasValue)
            lines.Add($"gen ampl={N(g.amplitude_mv / 1000.0)}V");
        if (g.shape_hasValue)
            lines.Add($"gen wave={Waves[(int)g.shape]}");
        if (g.frequency_millihertz_hasValue && g.frequency_millihertz > 0)
            lines.Add($"gen hz={N(g.frequency_millihertz / 1000.0)}");
        if (g.duty_permille_hasValue)
            lines.Add($"gen duty={N(g.duty_permille / 10.0)}%");
        if (g.restore_at_start_hasValue)
            lines.Add($"gen restore={On(g.restore_at_start)}");
        if (g.sweep_mode_hasValue)
            lines.Add($"gen sweep={Low(g.sweep_mode)}");
        if (g.sweep_direction_hasValue)
            lines.Add($"gen dir={Low(g.sweep_direction)}");
        if (g.low_step_hasValue && g.low_step < SweepHz.Length)
            lines.Add($"gen from={SweepHz[g.low_step]}");
        if (g.high_step_hasValue && g.high_step < SweepHz.Length)
            lines.Add($"gen to={SweepHz[g.high_step]}");
        if (g.time_tenths_hasValue && g.time_tenths > 0)
            lines.Add($"gen time={N(g.time_tenths / 10.0)}s");
        if (g.cycles_hasValue)
            lines.Add($"gen cycles={g.cycles}");
        if (g.idle_hasValue)
            lines.Add($"gen idle={g.idle}");
        if (g.enabled_hasValue)
            lines.Add($"gen {On(g.enabled)}");

        lines.Add($"view {Views[(int)Mode.screen]}");
        lines.Add($"view parallel={On(Mode.parallel)}");
        var p = Panel;
        if (p.brightness_hasValue)
            lines.Add($"panel brightness={p.brightness}");
        if (p.backlight_off_hasValue)
            lines.Add($"panel off={Offs[(int)p.backlight_off]}");
        if (p.idle_level_hasValue)
            lines.Add($"panel idle={Idles[(int)p.idle_level]}");
        if (p.power_off_hasValue)
            lines.Add($"panel poweroff={PowerOffs[(int)p.power_off]}");
        if (p.wake_hasValue)
            lines.Add($"panel wake={Low(p.wake)}");

        if (t.mode != Packs.BasicTriggerMode.Single) // a single shot stops by itself: armed or done is not a setting then
            lines.Add(Stopped ? "stop" : "run");
        return lines;
    }
}
