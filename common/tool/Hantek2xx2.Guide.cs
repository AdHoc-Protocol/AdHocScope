// What `h guide` tells of the Hantek 2xx2 beyond what every instrument of the program does ( ../csharp/Welcome.cs ),
// and its settings as command lines that set them again: what u / re and the NOTE of changed settings compare.

using System.Globalization;
using D = org.unirail.AdHocScope.Viewer.Hantek2xx2_;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.Hantek2xx2;

namespace AdHocScope;

public sealed partial class Hantek2xx2
{
    public override string Notes => """
        how it takes data
          a handheld scope: two inputs, 8 bit, couplings dc ac gnd, bw=on limits to 20 MHz; a multimeter; on the D models
          a signal generator, on the C models a square test signal only ( in says which this one is )
          a capture is 3072 samples of each input that is on; len= is fixed. Up to 200 MS/s with one input, 100 MS/s with
          both ( tb limit=off allows 250 and 125 MS/s, over the rating of the converter ). No filter before the divider of
          the sample rate: a signal above half the rate shows as a lower frequency
          25 codes a division; range= is 8 divisions, the converter sees 10 ( s tells the window of each input in volts )
          d0 d1 are CH1 and CH2 through a threshold, cut on this computer: se mode=logic or logic=on; th sets the level
          acq=sample only: average with c avg=n, filter with smooth=. No gap-free stream, so no rc
        what it costs
          at 100us/div and slower there are 100 samples a division: one capture lasts 30 divisions ( 3 s at 100ms/div,
          30 s at 1s/div ) and c waits for it
          faster than that the trigger stays in the middle of the capture: pre= then moves only the picture on the screen;
          it follows pre= from 100ms/div, and from 5ms/div while it sweeps ( trig=auto or normal )
        usual tasks
          see the signal:   a ( this computer ) or as ( the instrument's own, up to a minute )
          frequency:        m ch1
          one shot:         se trig=normal level=..., then sn; read it with m, st, wv
          a trigger:        tg mode=normal src=ch1 edge=either level=1.6V ( or code=-100..100, steps from the middle )
          logic lines:      se mode=logic, th d0 1.4V ( th d0 line off|on|only: one input alone )
          generator ( D ):  ge on hz=1000 wave=sine ampl=2 offset=0; tl <file> then se wave=custom gen=1k
          multimeter:       mt vdc n=5, ml 60, mt off to return to the scope
          its screen:       sc ( a picture of the instrument's screen )
        what changes it, what stops it
          the multimeter and the generator's screen stop the scope; c, wv, se of the scope go back to it, which turns the
          multimeter off
          while the program watches, the screen of the instrument is dark ( any of its keys brings it back ); tell the
          person, pn remote=off gives the screen back
          x and sn leave it stopped: r. With trig=single each c arms a new shot: read the one you have with m, wv
          zc calibrates the zeros and keeps them in the instrument ( both inputs at 0 V, about half a minute ), zl drops
          them, rt resets every setting: without confirm=yes these only say what they would do; ask the person first
          u does not bring back the table of the custom wave
        when something is wrong
          "no trigger": fo takes a capture anyway, tg mode=auto, or se level=mid
          "the instrument refused: Conflict": the scope is stopped, the multimeter or generator screen is on, or the input
          is off: s, then r or mt off
          "the gateway has no instrument" or no answer: the person connects it ( gw device=COMn )
          the level is kept in steps of the screen: it is inside +-4 divisions of the middle
          this firmware and driver were tried only against a virtual instrument: check a known signal before you believe
          a reading. The USB port is not isolated: the probe ground is the ground of the computer
        """;

    static string Exact(double value) => value.ToString("0.############", CultureInfo.InvariantCulture);
    static string Switched(bool on) => on ? "on" : "off";
    static string Lower<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    // one setting a line, in an order that sets them again: each line's words without the last ( or its keys ) name it
    public override IReadOnlyList<string> Snapshot()
    {
        Refresh();
        var lines = new List<string>();
        var h = Horizontal;
        // the time base and the view before the inputs: a view may switch an input on or off
        lines.Add($"timebase div={Exact(TimeDivSeconds((int)h.time_div))}s");
        lines.Add($"timebase view={Lower(h.view)}");
        lines.Add($"timebase limit={Lower(h.rate_limit)}");
        lines.Add($"timebase interleave={Switched(h.interleave)}");
        lines.Add($"timebase pos={Exact(h.position / (double)Steps)}");

        // those that are on first: the instrument does not let the last one be switched off
        foreach (var i in new[] { 0, 1 }.OrderByDescending(i => channels[i].on))
            lines.Add($"channel ch{i + 1} {Switched(channels[i].on)}");
        for (var i = 0; i < 2; i++)
        {
            var v = channels[i];
            var channel = $"channel ch{i + 1}";
            lines.Add($"{channel} probe={Factor(v.probe)}");
            lines.Add($"{channel} vdiv={Exact(PerDivision(v))}V");
            lines.Add($"{channel} coupling={Couplings[(int)v.coupling]}");
            lines.Add($"{channel} pos={Exact(v.position / (double)Steps)}");
            lines.Add($"{channel} bw={Switched(v.bandwidth_limit)}");
        }

        // the logic lines, kept on this computer; a threshold moves the trigger level of a line, so before the trigger
        for (var i = 0; i < 2; i++)
        {
            var line = inputs.AsLine[i] || channels[i].logic;
            var use = !line ? "off" : inputs.AlsoAnalog[i] && !channels[i].logic ? "on" : "only";
            lines.Add($"threshold d{i} line {use}");
            lines.Add($"threshold d{i} {(inputs.Threshold[i] is { } t ? Exact(t) + "V" : "mid")}");
        }

        var trigger = Trigger;
        lines.Add($"trigger mode={TriggerModes[(int)trigger.sweep]}");
        lines.Add($"trigger src=ch{(int)trigger.source + 1}");
        lines.Add($"trigger edge={Edges[(int)trigger.slope]}");
        lines.Add($"trigger code={trigger.level}");

        if (Count(D.Spectrum.__id_) > 0)
        {
            var s = Spectrum;
            lines.Add($"spectrum log={Switched(s.log_frequency)}");
            lines.Add($"spectrum window={Lower(s.window)}");
            lines.Add($"spectrum avg={Lower(s.average)}");
            lines.Add($"spectrum ref={Exact(s.reference_cdb / 100.0)}");
            lines.Add($"spectrum db={s.db_per_division}");
        }

        var g = Generator;
        var whole = Identity!.generator || g.forced; // a C model has the frequency and the duty cycle of its test signal
        if (!Identity.generator)
            lines.Add($"gen forced={Switched(g.forced)}");
        if (whole)
        {
            lines.Add($"gen {Switched(g.output)}");
            lines.Add($"gen wave={Lower(g.wave)}");
            lines.Add($"gen sym={g.symmetry_percent}");
            lines.Add($"gen rise={g.rise_percent}");
            lines.Add($"gen high={g.high_percent}");
            lines.Add($"gen fall={g.fall_percent}");
            lines.Add($"gen ampl={Exact(g.amplitude_mv / 500.0)}V"); // peak to peak: the instrument keeps the peak
            lines.Add($"gen offset={Exact(g.offset_mv / 1000.0)}V");
        }
        if (g.frequency_hz >= Constants.GEN_MIN_MHZ / 1000.0)
            lines.Add($"gen hz={g.frequency_hz}");
        lines.Add($"gen duty={g.duty_percent}");

        var panel = Panel;
        if (Count(D.Panel.__id_) > 0) // remote ( the screen dark while watched ) is left out: watching changes it
        {
            if (panel.backlight is >= 1 and <= 10)
                lines.Add($"panel brightness={panel.backlight}");
            lines.Add($"panel sound={Switched(panel.sound)}");
            lines.Add($"panel persist={Lower(panel.persistence)}");
            lines.Add($"panel cursors={Lower(panel.cursor_mode)}");
            lines.Add($"panel xa={panel.cursor_xa}");
            lines.Add($"panel xb={panel.cursor_xb}");
            lines.Add($"panel ya={panel.cursor_ya}");
            lines.Add($"panel yb={panel.cursor_yb}");
        }

        // The multimeter and the generator's screen stop the scope, which then refuses some of the lines above. So
        // leaving them goes before all of those, and taking them after all: u replays the lines in this order
        var leave = new List<string>();
        (g.on_screen ? lines : leave).Add($"gen screen={Switched(g.on_screen)}");
        if (Multimeter.on)
        {
            lines.Add($"meter {MeterWord(Multimeter.measure)}");
            lines.Add($"meter hold={Switched(Multimeter.hold)}");
            lines.Add($"meter rel={Switched(Multimeter.relative)}");
        }
        else
            leave.Add("meter off");
        lines.InsertRange(0, leave);

        // a single shot stops by itself: armed or done is not a setting then
        if (Acquisition.screen == D.Screen.Scope && trigger.sweep != D.Sweep.Single)
            lines.Add(trigger.running ? "run" : "stop");
        return lines;
    }
}
