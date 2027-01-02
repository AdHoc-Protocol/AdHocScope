// What only the DSO-TC3 has: its buttons, its held picture, series of bursts, the long record, the calibration of its
// component tester and the frequency response of its one input, as typed methods for scripts and as words of the command
// line. Left out on purpose: writing that calibration into the flash - it changes the instrument for good.

using System.Globalization;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSOTC3_;
using L = org.unirail.AdHocScope.DSOTC3Link;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSOTC3;

namespace AdHocScope;

public sealed partial class DsoTc3
{
    /// <summary>The buttons of the instrument, in the order of the protocol.</summary>
    static readonly string[] Keys = ["back", "select", "up", "down", "plus", "minus", "hold"];

    /// <summary>Stops or goes on with the acquisition; stopped, the picture is held.</summary>
    public void Run(bool running)
    {
        Connect();
        Change(new D.Trigger { running = running });
    }

    /// <summary>A capture now, whatever the trigger says; a stopped instrument gives the picture it holds.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>One shot: armed, waited for, the instrument then stays stopped. null: no trigger within the time.</summary>
    public Capture? Single(double waitSeconds = 10)
    {
        Connect();
        if ((int)Horizontal.time_div >= RollDiv)
            throw new ScopeException("a roll has no single shot", "a faster time base: se span= below 2.4s");
        Change(new D.Trigger { mode = Packs.BasicTriggerMode.Single });
        return Take(waitSeconds) is { } c ? Keep(c) : null;
    }

    /// <summary>Presses a button as a person would: back select up down plus minus hold ( hold of select: the settings screen ).</summary>
    public void Press(string key) => Setting(() =>
    {
        var button = OneOf(key, Keys, "key");
        Connect();
        problem = null;
        Send(c => L.Actor0.Start.send(new D.Press((D.Button)button), c));
        Busy.Sleep(100); // the main loop of the instrument takes the press
        Barrier();
        Refresh();
        Forget();
    });

    /// <summary>That many captures one after another, not a gapless stream; all of them kept in name.adh.</summary>
    public Capture[] Bursts(int count, string name = "frames", double waitSeconds = 3)
    {
        if (count is < 1 or > 10_000)
            throw new ScopeException("bad value n", "1..10000 captures");
        var path = PathOf(name);
        Connect();
        var taken = new Capture[count];
        for (var i = 0; i < count; i++)
        {
            taken[i] = Take(waitSeconds) ?? throw new ScopeException($"no trigger: {i} of {count} captures came", "se trig=auto, or wait=");
            taken[i].Name = "frame-" + (i + 1);
        }
        Keep(taken[^1]);
        taken[^1].Name = "frame-" + count; // Keep calls it "last"
        Directory.CreateDirectory(Folder);
        using var file = File.Create(path);
        var writer = new DataWriter(file).Put(Signature).Put(Passport);
        foreach (var c in taken)
            writer.Put((Packs.Capture)c.Raw!);
        return taken;
    }

    /// <summary>Tells what changes on the instrument ( its buttons, its screen ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Refresh();
        Subscribe(new() { settings = true });
        var seen = Settings();
        told(seen);
        var until = Environment.TickCount64 + (long)(seconds * 1000);
        while (Environment.TickCount64 < until)
        {
            Busy.Sleep(100);
            if (broken != null)
                throw new ScopeException("link: " + broken, Again);
            var now = Settings();
            if (now == seen)
                continue;
            var before = seen.Split('\n').ToHashSet();
            told(Units.Fixed(seconds - (until - Environment.TickCount64) / 1000.0, 1) + "s: " + string.Join("\n  ", now.Split('\n').Where(l => !before.Contains(l))));
            seen = now;
        }
    }

    // ------------------------------------------------------------------------------------------- the component tester

    /// <summary>The calibration of the component tester until power off: what the flash keeps stays.</summary>
    public void WriteTester(float[] strayPf, float scale5V)
    {
        if (strayPf.Length != 6)
            throw new ScopeException("stray takes six values, one for each pair of test pins");
        var pack = new D.WriteTester { scale_5v = scale5V, save = false };
        strayPf.CopyTo(pack.stray_pf_new()!, 0);
        Group(D.Tester.__id_, c => L.Actor0.Start.send(pack, c));
    }

    public string TesterText()
    {
        Ask(D.Tester.__id_, c => L.Actor0.Start.send_GetState(c));
        return $"component tester calibration: stray pF {string.Join(' ', Tester.StrayPf.Select(x => x.ToString(CultureInfo.InvariantCulture)))}, " +
               $"5V scale {Tester.Scale5V.ToString(CultureInfo.InvariantCulture)}";
    }

    // ------------------------------------------------------------------------------------------- frequency response

    /// <summary>
    /// The frequency response of a circuit between the generator and the input: a sine of each frequency, its swing at
    /// the input ( Out ) against the swing set ( In, ampl= of the generator ). No phase: the instrument has one input.
    /// The generator, the time base, the range and the trigger come back after.
    /// </summary>
    public override SweepPoint[] Sweep(double from, double to, int points = 10, string input = "ch1", string output = "ch1")
    {
        if (!(from >= 1 && to >= from && to <= 100_000 && points is >= 1 and <= 1000))
            throw new ScopeException($"cannot sweep {points} points from {from} to {to} Hz", "1Hz <= from <= to <= 100kHz, 1 .. 1000 points");
        Refresh();
        if (Vertical.logic)
            throw new ScopeException("the response is measured on volts", "se mode=one");
        var (generator, horizontal, range, trigger) = (Generator, Horizontal.time_div, Vertical.volts_div, Trigger);
        var set = generator.amplitude_mv / 1000.0; // the output swings from 0 to it
        var result = new List<SweepPoint>();
        try
        {
            Change(new D.Generator { wave = D.Wave.Sine });
            Change(new D.Trigger { mode = Packs.BasicTriggerMode.Auto, running = true });
            // the narrowest range that holds the whole output of the generator on the screen
            var narrow = 0;
            while (narrow < Ranges - 1 && 4 * VoltsPerDiv(narrow, FactorNow) < set * 1.1)
                narrow++;
            ChangeInput(new D.Vertical { volts_div = (Packs.VoltsDiv)narrow });
            for (var i = 0; i < points; i++)
            {
                var hz = Math.Round(points > 1 ? from * Math.Pow(to / from, (double)i / (points - 1)) : from);
                Change(new D.Generator { frequency_hz = (uint)hz });
                var made = Made(hz);
                var timeDiv = BaseForSpan(8 / made); // eight periods in the capture
                if (timeDiv != (int)Horizontal.time_div)
                    Change(new D.Horizontal { time_div = (D.TimeDiv)timeDiv });
                Busy.Sleep(Math.Min(500, 3000 / hz) + 5);
                Forget();
                var c = Take(5) ?? Force();
                var swing = 2 * Measure.Tone(c.Ch1, c.Rate, made).Volts;
                result.Add(new SweepPoint(made, set, swing, 20 * Math.Log10(Math.Max(1e-6, swing) / set), null));
            }
        }
        finally
        {
            if (broken == null)
            {
                Change(new D.Generator { wave = generator.wave, frequency_hz = generator.frequency_hz });
                Change(new D.Horizontal { time_div = horizontal });
                ChangeInput(new D.Vertical { volts_div = range });
                Change(new D.Trigger { mode = trigger.mode, running = trigger.running });
            }
        }
        return [.. result];
    }

    // ------------------------------------------------------------------------------------------- the words

    public override string Extras => """
        a [ch1|d0]                            auto: range, time base and level for the signal, then a capture
        fo                                    force: a capture now, whatever the trigger says
        x / r / pk                            stop: hold the acquisition / run: go on / peek: the picture a stopped scope holds
        sn [wait=10] [name=x]                 single: arm one shot and wait for it; the instrument stays stopped
        vt [vdiv=10mV..10V] [probe=1|10] [coupling=ac|dc] [position=-99..99]     vertical: vdiv at x1; position: of the trace, units
        hz [tdiv=1us..10s]                    horizontal: the time base a division ( 100ms and slower: the roll )
        tg [mode=auto|normal|single] [edge=rise|fall] [level=-99..99] [running=on|off]     trigger: level in units of the screen
        lc [inputs=analog|mixed|logic] [threshold=1.6V|mid]     logic: d0 = ch1 through a threshold ( inputs=logic: the instrument's )
        th d0 <V|mid>                         threshold: the same one, as other instruments take it
        kp <back|select|up|down|plus|minus|hold>     key: a button of the instrument ( hold: the settings screen )
        mn <s>                                monitor: what changes on the instrument ( its buttons, its screen )
        fr [n=10] [name=frames] [wait=3]      frames: n captures, a line each, all kept in one file
        cv <name> [n=]                        captures: every one of a file; n= makes one the last
        lg <s> [every=1s] [name=log] [rows=20] [csv=file]     log: long record on this computer: lowest, mean, highest, hours
        lw [name] [rows=20]                   log: a kept long record
        sw                                    sweep with one input: the swing at the input against ampl= of the generator, no phase
        te [stray=a,b,c,d,e,f] [scale=]       tester: calibration of the component tester, until power off
        """;

    public override string ApiExtras => """

        The DSO-TC3 has more: using var g = Instrument.Open<DsoTc3>();
            g.Single(wait)  g.Held()  g.Run(false)  g.ForceNow()  g.Press("back")  Capture[] all = g.Bursts(n, "frames")
            g.Record(seconds, rate)   g.Monitoring(seconds, line => ...)
            LongRecord r = g.Log(seconds, every: 1, name: "log")   r.Told(rows)  r.Csv("x.csv")  r.Min r.Avg r.Max
            g.Sweep(from, to, points)   g.TesterText()   g.WriteTester(strayPf, scale5V)     // until power off
            g.Change(pack)  g.Subscribe(pack)  g.VoltsOf(code)  DsoTc3.Made(hz)
            g.Vertical  g.Horizontal  g.Trigger  g.Generator  g.Status  g.Identity     // the packs as told
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            the one channel is "ch1", the line "d0"; captures on d0 need logic=on or mode=logic
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        double? Number(string key, char kind) => Key(key) is { } t ? Units.Parse(t, kind, key) : null;
        var typed = Codes.All.GetValueOrDefault(name, name); // the code, as it was typed
        int Whole(string text, string what) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n :
            throw new ScopeException($"{typed}: bad {what} {text}", "a whole number");
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", "see h");
        void Done()
        {
            if (values.Count > 0)
                throw new ScopeException($"{typed}: unknown {string.Join(' ', values.Keys.Select(k => k + "="))}", "see h");
        }

        // the words other instruments have for the same
        if (name == "channel")
        {
            name = "vertical";
            if (words.Count > 0 && words[0].ToLowerInvariant() is not ("ch1" or "1"))
                throw new ScopeException($"no channel {words[0]}", "the one channel is ch1");
        }
        if (name == "timebase")
        {
            name = "horizontal";
            if (values.Remove("div", out var division))
                values["tdiv"] = division;
        }

        switch (name)
        {
            case "threshold" when words.Count == 2 && words[0].ToLowerInvariant() == "d0":
                Done();
                return Command("logic", [], new Dictionary<string, string> { ["threshold"] = words[1] });
            case "threshold":
                throw new ScopeException("th d0 <V|mid>", "d0 is CH1 as a logic line");
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "stop" or "run":
                Done();
                Run(name == "run");
                Console.WriteLine(State());
                return true;
            case "held" or "peek":
                Done();
                Console.WriteLine(Held());
                return true;
            case "single":
            {
                var wait = Number("wait", 's') ?? 10;
                var keep = Key("name");
                Done();
                var c = Single(wait) ?? throw new ScopeException($"no trigger in {Units.Fixed(wait, 0)}s; it is still armed", "pk later, or se level= inside the signal");
                if (keep != null)
                    Save(keep, c);
                Console.WriteLine(c);
                return true;
            }
            case "vertical":
            {
                var probe = Key("probe");
                var vdiv = Key("vdiv");
                var coupling = Key("coupling");
                var position = Key("position");
                Done();
                if (probe != null)
                    Set(new() { Probe1 = Whole(probe, "probe") });
                Refresh();
                var p = new D.Vertical();
                var any = false;
                if (vdiv != null)
                {
                    var volts = Units.Parse(vdiv, 'v', "vdiv"); // at x1
                    var i = Array.FindIndex(Constants.UV_PER_DIV, uv => Math.Abs(uv / 1e6 / volts - 1) < 0.01);
                    (p.volts_div, any) = (i >= 0 ? (Packs.VoltsDiv)i : throw new ScopeException($"bad value vdiv={vdiv}",
                        "one of " + string.Join(' ', Constants.UV_PER_DIV.Select(uv => Units.Si(uv / 1e6, "V"))) + " ( at x1 )"), true);
                }
                if (coupling != null)
                    (p.coupling, any) = ((Packs.CouplingAcDc)OneOf(coupling, Couplings, "coupling"), true);
                if (position != null)
                    (p.position, any) = (Whole(position, "position") is var at and >= -PositionMax and <= PositionMax ? (sbyte)at :
                        throw new ScopeException($"bad value position={position}", "-99..99, units of the screen, 25 to a division"), true);
                if (any)
                    ChangeInput(p);
                Console.WriteLine(State());
                return true;
            }
            case "horizontal":
            {
                var tdiv = Number("tdiv", 's');
                Done();
                Connect();
                if (tdiv is { } seconds)
                {
                    var i = Array.FindIndex(Constants.PS_PER_DIV, ps => Math.Abs(ps * 1e-12 / seconds - 1) < 0.01);
                    if (i < 0)
                        throw new ScopeException($"bad value tdiv={Words(seconds)}", "1us 2us 5us 10us ... 1s 2s 5s 10s: steps of 1, 2, 5");
                    Change(new D.Horizontal { time_div = (D.TimeDiv)i });
                }
                Console.WriteLine(State());
                return true;
            }
            case "trigger":
            {
                var mode = Key("mode");
                var edge = Key("edge");
                var level = Key("level");
                var running = Key("running")?.ToLowerInvariant();
                Done();
                var p = new D.Trigger();
                var any = false;
                if (mode != null)
                    (p.mode, any) = ((Packs.BasicTriggerMode)OneOf(mode, TriggerModes, "mode"), true);
                if (edge != null)
                    (p.edge, any) = ((Packs.Edge)OneOf(edge, Edges, "edge"), true);
                if (level != null)
                    (p.level, any) = (Whole(level, "level") is var units and >= -PositionMax and <= PositionMax ? (sbyte)units :
                        throw new ScopeException($"bad value level={level}", "-99..99, units of the screen; in volts: se level=1.6V"), true);
                if (running != null)
                    (p.running, any) = (running is "on" or "1" or "true" ? true : running is "off" or "0" or "false" ? false :
                        throw new ScopeException($"bad value running={running}", "on|off"), true);
                Connect();
                if (any)
                    Change(p);
                if (level != null)
                    wantedLevel = null;
                Console.WriteLine(State());
                return true;
            }
            case "logic":
            {
                var inputs = Key("inputs");
                var threshold = Key("threshold");
                Done();
                Refresh();
                if (inputs != null)
                {
                    var use = (Packs.Inputs)OneOf(inputs, InputUses, "inputs");
                    if (use != Use)
                        SetUse(use, threshold == null);
                }
                if (threshold == "mid")
                {
                    var use = Use;
                    var middle = Middle(); // of the analog input: the line alone is switched off for it
                    if (use == Packs.Inputs.Logic)
                        Change(new D.Vertical { logic = true });
                    if (middle == null && use == Packs.Inputs.Logic)
                        throw new ScopeException("the signal is flat: no middle to take", "give the threshold in volts");
                    if (middle is { } at) // the line beside a flat input has nothing to take now
                        SetThreshold(at);
                    if (use != Packs.Inputs.Logic)
                    {
                        session.Threshold = null; // the line beside the input follows the middle of each capture
                        WriteSession();
                    }
                }
                else if (threshold != null)
                    SetThreshold(Units.Parse(threshold, 'v', "threshold"));
                Console.WriteLine(State());
                return true;
            }
            case "key":
                Done();
                Press(Word(0, "the button: " + string.Join(' ', Keys)));
                Console.WriteLine(State());
                return true;
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "frames":
            {
                var n = Key("n") is { } t ? Whole(t, "n") : words.Count > 0 ? Whole(words[0], "n") : 10;
                var file = Key("name") ?? "frames";
                var wait = Number("wait", 's') ?? 3;
                Done();
                Connect();
                var lost = LostBursts;
                var all = Bursts(n, file, wait);
                foreach (var c in all.Take(10))
                    Console.WriteLine($"{c.Name}: {(c.Channels.Count > 0 ? c.Describe("ch1") : c.Lines()[0].ToString())}");
                Console.WriteLine($"{n} captures kept in {file}.adh" + (n > 10 ? ", the first 10 shown" : "") +
                                  (LostBursts > lost ? $"; {LostBursts - lost} bursts between them were not sent" : ""));
                return true;
            }
            case "captures":
            {
                var n = Key("n");
                Done();
                LongRecord.Captures(this, Word(0, "a name"), n == null ? null : Whole(n, "n"));
                return true;
            }
            case "log":
            {
                var every = Number("every", 's') ?? 1;
                var file = Key("name");
                var rows = Key("rows") is { } r ? Whole(r, "rows") : 20;
                var csv = Key("csv");
                Done();
                if (Word(0, "the seconds ( lw shows a kept record )") == "show")
                {
                    Console.WriteLine(LongRecord.Show(words.Count > 1 ? words[1] : file ?? "log", rows));
                    return true;
                }
                var log = Log(Units.Parse(words[0], 's', "seconds"), every, file ?? "log");
                if (csv != null)
                    log.Csv(csv);
                Console.WriteLine(log.Told(rows));
                Console.WriteLine($"kept in {file ?? "log"}.adh" + (csv != null ? $" and {csv}" : ""));
                return true;
            }
            case "tester":
            {
                var stray = Key("stray");
                var scale = Number("scale", 'n');
                Done();
                var text = TesterText();
                if (stray != null || scale != null)
                {
                    var values1 = stray == null ? Tester.StrayPf : [.. stray.Split(',').Select(x => (float)Units.Parse(x, 'n', "stray"))];
                    WriteTester(values1, (float?)scale ?? Tester.Scale5V);
                    text = TesterText() + "\nin force until power off";
                }
                Console.WriteLine(text);
                return true;
            }
            default:
                return false;
        }
    }
}
