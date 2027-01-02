// What only the FNIRSI 5012H has: its memory, one shot, its screen and battery, the long record and its calibration
// ( read only ), as typed methods for scripts and as words of the command line. Left out on purpose: writing the
// calibration - it changes the instrument for good. The factory reset writes the calibration it had back.

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO5012H_;
using On = org.unirail.AdHocScope.DSO5012HLink.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.DSO5012HLink;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO5012H;

namespace AdHocScope;

public sealed partial class Dso5012h
{
    D.Problem.Code? problem;

    static void RegisterCommands() =>
        On.DSO5012H_Problem.handlers += (p, c, _) => c.Owner?.Heard(D.Problem.__id_, o => o.problem = p.code);

    // ------------------------------------------------------------------------------------------- run, stop, the memory

    /// <summary>Stops or goes on with the acquisition; stopped, the memory holds the last capture.</summary>
    public void Run(bool running)
    {
        Connect();
        Change(new D.Trigger { running = running });
    }

    /// <summary>A capture now, whatever the trigger says; a stopped instrument gives the one it holds.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>One shot: armed, waited for, the instrument then stays stopped. null: no trigger within the time.</summary>
    public Capture? Single(double waitSeconds = 10)
    {
        Connect();
        Change(new D.Trigger { mode = Packs.BasicTriggerMode.Single, running = true });
        Frames();
        return Next(waitSeconds * 1000 + Allow()) is { } b ? Keep(ToCapture(b)) : null;
    }

    /// <summary>
    /// A part of the capture in the memory of a stopped instrument, without a new capture. first: samples from the
    /// trigger; no first and no count: all the memory holds. peak above 1: the lowest and the highest of each block of
    /// peak samples.
    /// </summary>
    public Capture ReadMemory(int? first = null, int? count = null, int peak = 1)
    {
        Connect();
        var from = first ?? -Memory;
        var n = count ?? 0;
        if (first == null || count == null)
        {
            // one sample asked before the memory: the answer is empty and tells where the memory begins and ends
            var about = Memory_(-Memory, 1, 1).Frame;
            from = first ?? about.memory_first;
            n = count ?? about.memory_last - from + 1;
        }
        if (n < 1)
            throw new ScopeException($"nothing to read from sample {from}", "see: me ( all of the memory )");
        var block = Memory_(Math.Clamp(from, -Memory, Memory - 1), Math.Min(n, Memory), Math.Clamp(peak, 1, 4096));
        return block.Data.Length > 0 ? Keep(ToCapture(block)) :
            throw new ScopeException($"the memory holds nothing from sample {from}", "see: me ( all of the memory )");
    }

    /// <summary>ReadMemory and its answer: a Frame with its Samples, or a Problem.</summary>
    Block Memory_(int first, int count, int peak)
    {
        var pack = new D.ReadMemory { first = first, count = (uint)count, peak = (ushort)peak };
        for (var tries = 0; ; tries++)
        {
            lock (gate)
            {
                (problem, building) = (null, null);
                frames.Clear();
            }
            Send(c => L.Actor0.Start.send(pack, c));
            if (!Wait(() => frames.Count > 0 || problem != null, 5000 + count / 500.0))
                throw new ScopeException("the instrument does not answer", Again);
            if (problem is not { } why)
                lock (gate)
                    return frames.Dequeue();
            if (why == D.Problem.Code.NoCapture)
                throw new ScopeException("there is no complete capture in the memory", "r, then x, or sn");
            if (tries > 20) // Running: the stop takes effect when the capture is complete; Busy: a frame is on its way
                throw new ScopeException(why == D.Problem.Code.Running ? "the acquisition runs" : "the instrument is busy",
                    why == D.Problem.Code.Running ? "x first ( or sn )" : "repeat");
            Thread.Sleep(50);
        }
    }

    // ------------------------------------------------------------------------------------------- screen, battery, monitor

    /// <summary>The instrument's own screen. While a viewer is subscribed it says REMOTE CONTROL at half backlight.</summary>
    public void Screen(int? brightness = null, bool? measurements = null)
    {
        Connect();
        var p = new D.Panel();
        if (brightness is { } b)
            p.brightness = (byte)Math.Clamp(b, 0, 100);
        if (measurements is { } m)
            p.measurements = m;
        Change(p);
    }

    /// <summary>Tells what changes on the instrument ( keys pressed on it, battery ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Refresh();
        string Now() => Settings() + $"\nscreen brightness={Panel.brightness}% measurements={(Panel.measurements ? "on" : "off")}\nbattery={Units.Volts(Supply.battery_mv / 1000.0)}{(Supply.charging ? " charging" : "")}";
        var (settings, health) = (Subscription.settings, Subscription.health);
        Subscribe(new() { settings = true, health = true });
        try
        {
            var seen = Now();
            told(seen);
            var until = Environment.TickCount64 + (long)(seconds * 1000);
            while (Environment.TickCount64 < until)
            {
                Busy.Sleep(100);
                if (broken != null)
                    throw new ScopeException("link: " + broken, Again);
                var now = Now();
                if (now == seen)
                    continue;
                var before = seen.Split('\n').ToHashSet();
                told(Units.Fixed(seconds - (until - Environment.TickCount64) / 1000.0, 1) + "s: " + string.Join("\n  ", now.Split('\n').Where(l => !before.Contains(l))));
                seen = now;
            }
        }
        finally
        {
            if (broken == null)
                Subscribe(new() { settings = settings, health = health });
        }
    }

    // ------------------------------------------------------------------------------------------- long record, calibration

    /// <summary>
    /// For hours: of every interval the lowest, mean and highest volts of the captures that came in it, kept as name.adh
    /// ( LogPoints packs, as the web page writes them ). Between two captures nothing is seen. The file is written every
    /// half minute too, so a break keeps the most of it.
    /// </summary>
    public LongRecord Log(double seconds, double every = 1, string name = "log")
    {
        Connect();
        if (Vertical.logic)
            throw new ScopeException("a logic line tells no voltage", "se mode=one");
        if (Trigger.mode == Packs.BasicTriggerMode.Single)
            throw new ScopeException("trig=single takes one capture", "se trig=auto");
        if (every < 0.1 || seconds < every || seconds / every > LongRecord.Most)
            throw new ScopeException("bad interval or length", "every= from 100ms, the length at least one interval");
        var log = new LongRecord(every, (int)Math.Round(seconds / every), DateTimeOffset.UtcNow);
        var path = PathOf(name);
        Directory.CreateDirectory(Folder);

        void Flush()
        {
            using var file = File.Create(path);
            log.Write(file, Signature, Passport);
        }

        using var series = Series();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var kept = 0.0;
        while (log.Count < log.Min.Length)
        {
            var left = (log.Count + 1) * every - clock.Elapsed.TotalSeconds;
            if (left <= 0)
            {
                log.Close();
                if (clock.Elapsed.TotalSeconds - kept >= 30)
                {
                    Flush();
                    kept = clock.Elapsed.TotalSeconds;
                }
                continue;
            }
            if (Next(left * 1000) is { } b && ToCapture(b) is { Channels.Count: > 0 } c)
                log.Add(c.Ch1);
        }
        Flush();
        return log;
    }

    /// <summary>The factory settings. The reset of the instrument puts back the calibration of the author of the firmware
    /// too, which does not fit another instrument: the one it had is written again, and this waits until the instrument
    /// tells it has it.</summary>
    public void ResetSettings()
    {
        Refresh();
        var kept = Calibration!;
        var told = Count(D.Calibration.__id_);
        Send(c => L.Actor0.Start.send_ResetSettings(c));
        for (var attempt = 0; attempt < 3; attempt++)
        {
            Send(c => L.Actor0.Start.send(kept, c));
            if (Wait(() => heard.GetValueOrDefault(D.Calibration.__id_) > told && Calibration!.Equals(kept), 2000))
            {
                Refresh();
                return;
            }
        }
        throw new ScopeException("the instrument did not confirm its calibration after the reset",
            $"it was: dac_zero={kept.dac_zero} channel_delta={kept.channel_delta} uv_scale={string.Join(',', kept._vs_mult ?? [])} dac_mult={string.Join(',', kept._dac_mult ?? [])}");
    }

    /// <summary>The calibration the instrument keeps in its flash: it is read here, not written.</summary>
    public string CalibrationText()
    {
        Refresh();
        var c = Calibration!;
        return $"dac_zero={c.dac_zero} channel_delta={c.channel_delta}\n" +
               "range a division: uv_scale ( millivolts a code x1024 ), dac_mult ( DAC codes a pixel of offset x1024 )\n" +
               string.Join('\n', Enumerable.Range(0, Ranges).Select(i => $"{Units.Si(PerDivision(i), "V")}: {c._vs_mult?[i]} {c._dac_mult?[i]}"));
    }

    // ------------------------------------------------------------------------------------------- the words

    public override string Extras => """
        a [ch1|d0]                            auto: range, time base and level for the signal, then a capture
        fo                                    force: a capture now, whatever the trigger says
        x / r                                 stop: hold the capture in the memory / run: go on
        sn [wait=10] [name=x]                 single: arm one shot and wait for it; the instrument stays stopped
        me [from=] [count=] [peak=] [name=]   memory of a stopped instrument: all of it, or a part ( from= -2ms or a sample )
        rc <s> [rate=]                        record: one gapless one from the memory ( no stream ): up to 8.6s at the lowest rate
        se edge=both                          set: also either edge; trig= takes auto|normal|single
        vt [vdiv=100mV] [pos=-10..10] [coupling=dc|ac] [probe=1|10]     vertical: V/div at the probe; pos in divisions
        hz [tdiv=1ms] [position=0] [ratelimit=0..13]     horizontal: time base, centre from the trigger, rate at most 125M >> limit
        hz len <samples> / hz pre <%>         the window of the captures alone ( len 0: what the screen shows )
        lc [inputs=analog|mixed|logic] [threshold=1.6V|mid]     logic: d0 = ch1 through a threshold ( inputs=logic: the instrument's )
        lc follow                             the line beside the input takes the middle of each capture again
        th d0 <V|mid>                         threshold: the same one, as other instruments take it
        rt [confirm=yes]                      settings of the factory; the calibration stays; without confirm=yes it only says
                                              what it would do
        pn [brightness=0..100] [measurements=on|off]     panel: the instrument's screen
        he                                    health: the battery
        mn <s>                                monitor: what changes on the instrument ( its keys, battery )
        lg <s> [every=1s] [name=log] [rows=20] [csv=file]     log: long record on this computer: lowest, mean, highest, hours
        lw [name] [rows=20]                   log: a kept long record
        cv <name> [n=]                        captures: every one of a file; n= makes one the last
        cb                                    calibration: the tables of the ranges ( read only )
        """;

    public override string ApiExtras => """

        The 5012H has more: using var g = Instrument.Open<Dso5012h>();
            g.Single(wait)  g.ReadMemory(first, count, peak)  g.Record(seconds, rate)  ( the memory, no stream )
            g.Run(false)  g.ForceNow()  g.Screen(brightness, measurements)  g.Monitoring(seconds, line => ...)
            LongRecord r = g.Log(seconds, every: 1, name: "log")   r.Told(rows)  r.Csv("x.csv")  r.Min r.Avg r.Max
            g.CalibrationText()   g.ResetSettings()   g.Change(pack)  g.Subscribe(pack)   g.VoltsOf(code)
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            g.Vertical  g.Horizontal  g.Trigger  g.Panel  g.Calibration  g.Supply  g.Identity     // the packs as told
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            the one channel is "ch1", the line "d0"; captures on d0 need logic=on or mode=logic
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        double? Number(string key, char kind) => Key(key) is { } t ? Units.Parse(t, kind, key) : null;
        var typed = Codes.All.GetValueOrDefault(name, name); // the code, as it was typed
        int Whole(string text, string what) => int.TryParse(text, CultureInfo.InvariantCulture, out var n) ? n : throw new ScopeException($"{typed}: bad {what} {text}", "a whole number");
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
            case "settings" when words is ["reset"]:
                if (!FirmwareImage.ForGood(values, typed, "puts the factory settings in place of those of the instrument; the calibration stays",
                        "u does not take it back"))
                    return true;
                ResetSettings();
                Console.WriteLine(State());
                return true;
            case "settings":
                throw new ScopeException("rt", "the instrument keeps its settings by itself");
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "stop" or "run":
                Done();
                Run(name == "run");
                Console.WriteLine(State());
                return true;
            case "single":
            {
                var wait = Number("wait", 's') ?? 10;
                var keep = Key("name");
                Done();
                var c = Single(wait) ?? throw new ScopeException($"no trigger in {Units.Fixed(wait, 0)}s; it is still armed", "me later, or se level= inside the signal");
                if (keep != null)
                    Save(keep, c);
                Console.WriteLine(c);
                return true;
            }
            case "mem":
            {
                var from = Key("from");
                var count = Key("count");
                var peak = Key("peak");
                var keep = Key("name");
                Done();
                Refresh();
                int? first = from == null ? null : from.EndsWith('s') ? (int)Math.Round(Units.Parse(from, 's', "from") * 1e9 / PeriodNow()) : Whole(from, "from");
                var c = ReadMemory(first, count == null ? null : Whole(count, "count"), peak == null ? 1 : Whole(peak, "peak"));
                if (keep != null)
                    Save(keep, c);
                Console.WriteLine(c);
                return true;
            }
            case "vertical":
            {
                var probe = Key("probe");
                var vdiv = Key("vdiv");
                var pos = Number("pos", 'n');
                var coupling = Key("coupling");
                Done();
                if (probe != null)
                    Set(new() { Probe1 = Whole(probe, "probe") });
                Refresh();
                var p = new D.Vertical();
                var any = false;
                if (vdiv != null)
                {
                    var volts = Units.Parse(vdiv, 'v', "vdiv");
                    var i = Array.FindIndex(Constants.UV_PER_DIV, uv => Math.Abs(uv / 1e6 * Factor / volts - 1) < 0.01);
                    (p.volts_div, any) = (i >= 0 ? (D.VoltsDiv)i : throw new ScopeException($"bad value vdiv={vdiv}",
                        "one of " + string.Join(' ', Constants.UV_PER_DIV.Select(uv => Units.Si(uv / 1e6 * Factor, "V")))), true);
                }
                if (pos is { } divisions)
                    (p.offset_px, any) = ((short)Math.Clamp(Math.Round(divisions * Pixels), -OffsetMax, OffsetMax), true);
                if (coupling != null)
                    (p.coupling, any) = ((Packs.CouplingDcAc)OneOf(coupling, Couplings, "coupling"), true);
                if (any)
                    ChangeInput(p);
                Console.WriteLine(State());
                return true;
            }
            case "horizontal" when words.Count > 0:
            {
                // the window of the captures alone, kept on this computer: the instrument is not moved
                Done();
                var what = Word(0, "len or pre");
                var value = Word(1, "the value");
                if (what == "len")
                    session.Len = Math.Clamp(Whole(value, "len"), 0, Memory); // 0: what the screen shows
                else if (what == "pre")
                    session.Pre = double.TryParse(value, CultureInfo.InvariantCulture, out var pre) && double.IsFinite(pre)
                        ? pre : throw new ScopeException($"bad value pre {value}", "per cent of the capture before the trigger");
                else
                    throw new ScopeException($"{typed}: {what}?", "hz len <samples> ( 0: the screen ), hz pre <per cent>");
                WriteSession();
                Refresh();
                Console.WriteLine(State());
                return true;
            }
            case "horizontal":
            {
                var tdiv = Number("tdiv", 's');
                var position = Number("position", 's');
                var limit = Key("ratelimit");
                Done();
                Refresh();
                var p = new D.Horizontal();
                var any = false;
                var screen = tdiv != null || position != null; // the capture is the screen again: its centre at position
                if (tdiv is { } seconds)
                {
                    var i = Array.FindIndex(Constants.PS_PER_DIV, ps => Math.Abs(ps * 1e-12 / seconds - 1) < 0.01);
                    (p.time_div, any) = (i >= 0 ? (D.TimeDiv)i : throw new ScopeException($"bad value tdiv={Units.Si(seconds, "s")}",
                        "one of " + string.Join(' ', Constants.PS_PER_DIV.Select(ps => Units.Si(ps * 1e-12, "s")))), true);
                }
                if (position is { } at)
                    (p.position_ns, any) = ((int)Math.Clamp(Math.Round(at * 1e9), -2e9, 2e9), true);
                if (limit != null)
                    (p.rate_limit, any) = ((byte)Math.Clamp(Whole(limit, "ratelimit"), 0, MaxRateLimit), true);
                if (any)
                {
                    Change(p);
                    if (screen)
                    {
                        session.Len = 0;
                        session.Pre = 50 - (double)Horizontal.position_ns / PeriodNow() * 100 / ScreenSamples();
                        WriteSession();
                    }
                }
                Console.WriteLine(State());
                return true;
            }
            case "logic":
            {
                var inputs = Key("inputs");
                var threshold = Key("threshold");
                Done();
                if (words is ["follow"]) // the line beside the input takes the middle of each capture again
                {
                    session.Threshold = null;
                    WriteSession();
                }
                else if (words.Count > 0)
                    throw new ScopeException($"{typed}: {words[0]}?", "lc [inputs=] [threshold=], or lc follow");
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
                    SetThreshold(middle ?? throw new ScopeException("the signal is flat: no middle to take", "give the threshold in volts"));
                    if (use != Packs.Inputs.Logic)
                    {
                        session.Threshold = null; // the line beside the input follows the middle of each capture
                        WriteSession();
                    }
                }
                else if (threshold != null)
                    SetThreshold(Units.Parse(threshold, 'v', "threshold") / Factor);
                Console.WriteLine(State());
                return true;
            }
            case "panel":
            {
                var brightness = Key("brightness");
                var measurements = Key("measurements")?.ToLowerInvariant();
                Done();
                if (measurements is not (null or "on" or "off"))
                    throw new ScopeException($"bad value measurements={measurements}", "on|off");
                if (brightness != null || measurements != null)
                    Screen(brightness == null ? null : Whole(brightness, "brightness"), measurements == null ? null : measurements == "on");
                else
                    Refresh();
                Console.WriteLine($"brightness={Panel.brightness}% measurements={(Panel.measurements ? "on" : "off")}");
                return true;
            }
            case "health":
                Done();
                Refresh();
                Console.WriteLine($"battery {Units.Volts(Supply.battery_mv / 1000.0)}{(Supply.charging ? " charging" : "")}");
                return true;
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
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
            case "captures":
            {
                var n = Key("n");
                Done();
                LongRecord.Captures(this, Word(0, "a name"), n == null ? null : Whole(n, "n"));
                return true;
            }
            case "calibration":
                Done();
                if (words.Count > 0)
                    throw new ScopeException("the calibration is read here, not written", "it is the owner's to change at the instrument");
                Console.WriteLine(CalibrationText());
                return true;
            default:
                return false;
        }
    }
}
