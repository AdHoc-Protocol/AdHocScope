// What every instrument is to a script: settings, captures, streams, and the work built on them - auto setup, watching
// for rare events, frequency response, kept captures. The folder of an instrument says how its own packs do the
// basics; nothing here knows a protocol.

namespace AdHocScope;

/// <summary>Settings to change: what is null stays. An instrument says what it does not have.</summary>
public sealed record Setup
{
    /// <summary>"one" ( CH1 ), "ch2", "both", "logic".</summary>
    public string? Mode { get; init; }
    /// <summary>The logic inputs beside the analog ones.</summary>
    public bool? Logic { get; init; }
    /// <summary>"sample", "avg", "peak".</summary>
    public string? Acquire { get; init; }
    /// <summary>Samples a second.</summary>
    public double? Rate { get; init; }
    /// <summary>Seconds of a capture: sets the rate ( and the length ).</summary>
    public double? Span { get; init; }
    public int? Length { get; init; }
    /// <summary>Where the trigger point stands in the capture, per cent.</summary>
    public double? Pretrigger { get; init; }
    /// <summary>"auto", "normal", "single".</summary>
    public string? Trigger { get; init; }
    /// <summary>Source of the trigger: "ch1", "ch2", "d0" ...</summary>
    public string? Source { get; init; }
    /// <summary>"rise" or "fall".</summary>
    public string? Edge { get; init; }
    /// <summary>Trigger level, volts; NaN - the middle of the signal.</summary>
    public double? Level { get; init; }
    public double? Hysteresis { get; init; }
    /// <summary>Full scale of an input, volts.</summary>
    public double? Range1 { get; init; }
    public double? Range2 { get; init; }
    /// <summary>"dc", "ac".</summary>
    public string? Coupling1 { get; init; }
    public string? Coupling2 { get; init; }
    /// <summary>1, 10 ... as the switch of the probe.</summary>
    public int? Probe1 { get; init; }
    public int? Probe2 { get; init; }
    /// <summary>Generator: Hz; 0 - off.</summary>
    public double? Gen { get; init; }
    /// <summary>Generator: per cent.</summary>
    public double? Duty { get; init; }
    /// <summary>"sine", "square", "triangle" ... where the generator has waveforms.</summary>
    public string? Wave { get; init; }
    /// <summary>Generator: volts.</summary>
    public double? Amplitude { get; init; }
    public double? Offset { get; init; }

    static readonly Dictionary<string, char> Keys = new()
    {
        ["mode"] = 't', ["logic"] = 't', ["acq"] = 't', ["rate"] = 'f', ["span"] = 's', ["len"] = 'n', ["pre"] = '%', ["trig"] = 't', ["src"] = 't',
        ["edge"] = 't', ["level"] = 'v', ["hyst"] = 'v', ["range1"] = 'v', ["range2"] = 'v', ["coupling1"] = 't', ["coupling2"] = 't',
        ["probe1"] = 'n', ["probe2"] = 'n', ["gen"] = 'f', ["duty"] = '%', ["wave"] = 't', ["ampl"] = 'v', ["offset"] = 'v',
    };

    public static bool Has(string key) => Keys.ContainsKey(key);

    // keys of the commands of one instrument or another, which `se` does not take: where to send them
    static readonly Dictionary<string, string> Elsewhere = new()
    {
        ["depth"] = "tb depth=", ["averages"] = "tb averages=", ["envelope"] = "tb envelope=", ["hires"] = "tb hires=", ["delay"] = "tb delay=",
        ["kind"] = "tg kind=", ["holdoff"] = "tg holdoff=", ["tolerance"] = "tg tolerance=", ["alternate"] = "tg alternate=",
        ["vdiv"] = "ch ch1 vdiv=", ["zero"] = "ch ch1 zero=", ["invert"] = "ch ch1 invert=", ["bw"] = "ch ch1 bw=",
    };

    /// <summary>From the k=v of a command line.</summary>
    public static Setup Parse(IReadOnlyDictionary<string, string> kv)
    {
        foreach (var (key, value) in kv)
            if (!Keys.ContainsKey(key))
                throw new ScopeException($"unknown setting {key}", Elsewhere.TryGetValue(key, out var command)
                    ? $"it is set by {command.Replace("=", $"={value}")} ( h {command.Split(' ')[0]} )" : "settings: " + string.Join(' ', Keys.Keys));
        string? T(string k) => kv.TryGetValue(k, out var v) ? v.ToLowerInvariant() : null;
        double? N(string k) => kv.TryGetValue(k, out var v) ? (v is "off" && k == "gen" ? 0 : Units.Parse(v, Keys[k], k)) : null;
        return new Setup
        {
            Mode = T("mode"), Logic = T("logic") is { } on ? on is "on" or "1" or "true" : null, Acquire = T("acq"),
            Rate = N("rate"), Span = N("span"), Length = (int?)N("len"), Pretrigger = N("pre"), Trigger = T("trig"), Source = T("src"), Edge = T("edge"),
            Level = T("level") == "mid" ? double.NaN : N("level"), Hysteresis = N("hyst"), Range1 = N("range1"), Range2 = N("range2"), Coupling1 = T("coupling1"), Coupling2 = T("coupling2"),
            Probe1 = (int?)N("probe1"), Probe2 = (int?)N("probe2"), Gen = N("gen"), Duty = N("duty"), Wave = T("wave"), Amplitude = N("ampl"), Offset = N("offset"),
        };
    }
}

/// <summary>What an instrument can do.</summary>
public sealed record Limits
{
    public int Analog = 1, LogicLines;
    public double MaxRate, MaxRateBoth, MaxRateLogic;
    public int MaxLength, MaxLengthBoth, MaxLengthLogic;
    public bool Generator, Stream;
}

public sealed record WatchEvent(double Time, string Why, Capture Capture);

public sealed class WatchReport
{
    public int Captures;
    /// <summary>Share of the time the instrument looked at the signal: of overlapping captures a moment counts once.</summary>
    public double Coverage;
    public double Seconds;
    /// <summary>The seconds of all captures added up.</summary>
    public double Screens;
    /// <summary>How many captures met each condition.</summary>
    public readonly Dictionary<string, int> Hits = [];
    /// <summary>When they came, seconds from the start.</summary>
    public readonly Dictionary<string, List<double>> Times = [];
    /// <summary>The first three.</summary>
    public readonly List<WatchEvent> Events = [];

    public override string ToString() =>
        $"watched {Units.Si(Seconds, "s", 3)}: {Captures} captures, the signal was seen {(Screens > 1.05 * Seconds ? "at most " : "")}" +
        $"{Units.Fixed(Coverage * 100, Coverage < 0.1 ? 2 : 0)}% of the time" +
        (Screens > 1.05 * Seconds ? $" ( their screens add up to {Units.Si(Screens, "s", 3)}: they overlap, and what overlaps is counted once )" : "") + "\n" +
        (Hits.Count == 0 ? "nothing met a condition" : string.Join('\n', Hits.Select(h =>
            $"{h.Key}: {h.Value} captures ( {Units.Fixed(100.0 * h.Value / Math.Max(1, Captures), 0)}% of them ){When(Times[h.Key])}"))) +
        string.Concat(Events.Select((e, i) => $"\nevent-{i + 1} @{Units.Si(e.Time, "s", 3)}: {e.Why}")) +
        (Events.Count > 0 ? "\nkept: event-N ( the next w writes over them ); save=name keeps one" : "");

    string When(List<double> at)
    {
        var shown = string.Join(' ', at.Take(8).Select(t => Units.Si(t, "s", 3)));
        var text = $" at {shown}{(at.Count > 8 ? " ..." : "")}";
        if (at.Count < 3)
            return text;
        var gaps = at.Zip(at.Skip(1), (a, b) => b - a).Order().ToArray();
        return text + $"; median gap {Units.Si(gaps[gaps.Length / 2], "s", 3)}" + (Coverage < 0.8 ? " ( only what was seen: it may come more often )" : "");
    }
}

public sealed record SweepPoint(double Hz, double In, double Out, double GainDb, double? Phase)
{
    public override string ToString() =>
        $"{Units.Si(Hz, "Hz"),-10} in {Units.Volts(In),-7} out {Units.Volts(Out),-7} gain {Units.Fixed(GainDb, 1),6}dB" + (Phase is { } p ? $" phase {Units.Fixed(p, 0),4}deg" : "");
}

/// <summary>An instrument. The one of a folder is opened by <c>Instrument.Open()</c>.</summary>
public abstract class Scope : IDisposable
{
    public abstract Limits Limits { get; }
    /// <summary>What the connected instrument can: settings and commands it lacks are not offered.</summary>
    public abstract Profile Profile { get; }
    /// <summary>One instrument for the many commands of a process that stays: what changes between them it tells by
    /// itself, a plain command line by a file ( Others ).</summary>
    internal virtual bool Stays => false;
    /// <summary>Why there is no instrument behind this one ( files are still read and written ); null - there is.</summary>
    public virtual ScopeException? Absent => null;
    /// <summary>What a script has of this instrument beyond the common calls, for the text of `api`.</summary>
    public virtual string ApiExtras => "";
    /// <summary>The settings as they are now, as command lines that set them again, in an order that is safe to run:
    /// what undo and redo go by. One setting a line as far as the commands allow. null: the driver does not tell them.
    /// </summary>
    public virtual IReadOnlyList<string>? Snapshot() => null;
    /// <summary>The settings that make a capture what it is ( inputs, time base ), as one string; ask: of the instrument
    /// now, else as last told. null: the driver does not tell them.</summary>
    internal virtual string? Stamp(bool ask) => null;
    static string StampFile => Path.Combine(Folder, "last.stamp");
    /// <summary>What math made `last` of; the file is there only while `last` is its result, and prev its input.</summary>
    internal static string MadeFile => Path.Combine(Folder, "last.made");
    /// <summary>Pages open at the gateway, its address; null: not known.</summary>
    internal virtual int? Pages => null;
    /// <summary>Shows a note on the job page of the gateway ( /j ). True: that page is open.</summary>
    internal virtual bool NoteToJobPage(string text) => false;
    internal virtual string PageAt => "";
    /// <summary>Since when the link to the instrument stands: it changes when the instrument or the gateway started anew.</summary>
    internal virtual string? Session => null;
    /// <summary>The time across the screen as it is set; null: the driver does not tell.</summary>
    internal virtual double? SpanNow => null;
    /// <summary>Whether `last` was taken with other settings than the instrument has now.</summary>
    internal bool LastIsStale() => Absent == null && File.Exists(StampFile) && Stamp(true) is { } now && File.ReadAllText(StampFile) != now;
    // the instrument `last` was taken from: the folder of the captures is one for all of them, the file reads with any
    static string OfFile => Path.Combine(Folder, "last.of");
    /// <summary>The other instrument `last` was taken from; null: from this one, or it is not known.</summary>
    internal string? LastOfAnother() => Absent == null && File.Exists(OfFile) && File.ReadAllText(OfFile) is var of && of != Profile.Instrument ? of : null;
    /// <summary>The instrument holds a capture and takes no new one.</summary>
    internal virtual bool Halted => false;
    /// <summary>A line of Snapshot() that has changed because the instrument itself did it ( a test that stopped it ):
    /// what the NOTE says of it instead of laying it to the person or another program; null: it was someone.</summary>
    public virtual string? Itself(string setting) => null;
    /// <summary>A change as it is told ( "tg code=0>50" ): a number of the instrument's own as what it stands for now.</summary>
    internal virtual string Readable(string change) => change;
    /// <summary>To whom a change is laid that neither this program nor the instrument made; a driver that knows who
    /// else is connected names them.</summary>
    internal virtual string Whose => "by the person or another program";
    /// <summary>Firmware, rates, lengths and inputs as the instrument told them.</summary>
    public abstract string Info();
    /// <summary>The settings as they are now.</summary>
    public abstract string State();
    /// <summary>What the running command has set on the instrument, so that only that is taken back ( Undo ); null:
    /// nobody asks.</summary>
    internal Own? Mine;

    /// <summary>What is said while a capture is waited for, where the command has more to say than that: the moment it
    /// is shown the trigger is armed ( the person may switch the thing under test on ).</summary>
    internal string? Waiting;

    /// <summary>A driver sends every setting through this: what it changes is the command's own.</summary>
    protected internal void Setting(Action send)
    {
        if (Mine == null)
            send();
        else
            Mine.Follow(this, send);
    }

    protected internal T Setting<T>(Func<T> send)
    {
        var result = default(T)!;
        Setting((Action)(() => result = send()));
        return result;
    }

    /// <summary>Changes what is given and waits until the instrument tells how it took it.</summary>
    public void Set(Setup setup)
    {
        Profile.Check(setup);
        foreach (var probe in new[] { setup.Probe1, setup.Probe2 })
            if (probe is { } factor && Profile.Probes.Length > 0 && !Profile.Probes.Contains(factor))
                throw new ScopeException($"no probe factor {factor}", "probe1= probe2= are one of " + string.Join('|', Profile.Probes));
        if (setup.Probe1 != null || setup.Probe2 != null) // the program's own setting, a change of the command like any other
            Setting(() => KeepProbes(setup.Probe1 ?? probes.One, setup.Probe2 ?? probes.Two));
        var mid = setup.Level is { } level && double.IsNaN(level) && !SetsMiddle(setup);
        Setting(() => Apply(mid ? setup with { Level = null } : setup));
        if (!mid)
            return;
        // a capture that waits for no trigger tells where the middle is
        var c = Force();
        var source = setup.Source ?? c.Source;
        var m = c.Measure(source);
        Setting(() => Apply(new Setup { Source = source, Level = Middle(m), Hysteresis = Math.Max(3.3 / 1024, m.Pp / 8) }));
    }

    /// <summary>Where a trigger level goes: between the two levels of a two level signal, else half way up the swing.</summary>
    static double Middle(Meas m) => m.Top - m.Base > 0.7 * m.Pp ? (m.Top + m.Base) / 2 : (m.Min + m.Max) / 2;

    /// <summary>The instrument takes the settings.</summary>
    protected abstract void Apply(Setup setup);
    /// <summary>The instrument finds the middle of level=mid itself in these settings: Apply gets the NaN.</summary>
    protected virtual bool SetsMiddle(Setup setup) => false;

    /// <summary>Captures follow one another until it is disposed: the instrument need not be asked anew for each.</summary>
    protected virtual IDisposable? Series() => null;

    // the factor of the probe switch is the computer's to know: it is kept beside the captures
    (int One, int Two) probes = ReadProbes();
    static string ProbeFile => Path.Combine(Folder, "probes");
    static (int, int) ReadProbes()
    {
        if (!File.Exists(ProbeFile))
            return (1, 1);
        var words = File.ReadAllText(ProbeFile).Split(' ');
        return words.Length == 2 && int.TryParse(words[0], out var a) && int.TryParse(words[1], out var b) ? (a, b) : (1, 1);
    }
    void KeepProbes(int one, int two)
    {
        probes = (one, two);
        Directory.CreateDirectory(Folder);
        File.WriteAllText(ProbeFile, $"{one} {two}");
    }
    /// <summary>The factor of the probe of a channel, 0 is CH1.</summary>
    public int Probe(int channel) => channel == 0 ? probes.One : probes.Two;
    /// <summary>One capture as the settings are now; null: no trigger within the time.</summary>
    protected abstract Capture? Take(double waitSeconds);
    /// <summary>A capture whatever the trigger says.</summary>
    protected abstract Capture Force();

    /// <summary>The samples without gaps for that long.</summary>
    public virtual Capture Record(double seconds, double? rate = null) =>
        throw new ScopeException("this instrument has no stream", "take captures: c, or w");

    /// <summary>A data file of packs, as the instrument saves them.</summary>
    protected abstract void Write(Stream to, Capture capture);
    protected abstract Capture Read(Stream from);

    public abstract void Dispose();

    /// <summary>What one who has never used this instrument should know beyond what every one of the program does ( Guide ):
    /// how it takes data, what costs what, what changes it, what it does that others do not. "": nothing of its own.</summary>
    public virtual string Notes => "";

    /// <summary>Which instrument this is, in words; no keys.</summary>
    public virtual string Where => "";

    /// <summary>The divisions of the instrument's screen, across and up: pc draws them.</summary>
    internal virtual (int Across, int Up) ScreenDivisions => (10, Profile.VoltsDivisions);

    /// <summary>The volts of the lowest line of the screen and of one division, of an input as a capture holds it; null: its
    /// window is not known ( a computed capture holds the ends of its data ), pc fits a scale.</summary>
    internal virtual (double Bottom, double Step)? ScreenOf(Channel channel)
    {
        var step = (channel.High - channel.Low) / ScreenDivisions.Up;
        return Nice(step) ? (channel.Low, step) : null;
    }

    /// <summary>1, 2 or 5 of a power of ten: a division an input can be set to.</summary>
    internal static bool Nice(double step) => step is > 0 and < 1e5 &&
        Math.Pow(10, Math.Log10(step) - Math.Floor(Math.Log10(step))) is var m && (Math.Abs(m - 1) < 0.01 || Math.Abs(m - 2) < 0.02 || Math.Abs(m - 5) < 0.05 || m > 9.95);

    /// <summary>The kinds of trigger beyond the edge, for im; "": none.</summary>
    internal virtual string TriggerKinds => "";

    /// <summary>What goes on beside the commands ( a recording ), a line for l; "": nothing.</summary>
    internal virtual string InProgress => "";

    /// <summary>A capture as the data file of the instrument, into any stream.</summary>
    internal void Put(Stream to, Capture capture) => Write(to, capture);

    /// <summary>What is on the input now: one capture with the settings as they are; without a trigger where none comes.</summary>
    public Capture Look(double wait = 2) => Keep(Take(wait) ?? Force());

    /// <summary>The capture the last call gave.</summary>
    public Capture? Last { get; private set; }

    protected Capture Keep(Capture c)
    {
        // where the range of an input is set, its ends are a window: a signal that reaches them is cut ( Capture.Describe )
        if (Profile.Ranges)
            c.Channels = [.. c.Channels.Select(channel => channel with { Ranged = true })];
        Last = c;
        c.Name = "last";
        Save("last", c);
        File.WriteAllText(OfFile, Profile.Instrument);
        if (Stamp(false) is { } taken)
            File.WriteAllText(StampFile, taken);
        return c;
    }

    // ------------------------------------------------------------------------------------------- captures

    /// <summary>
    /// One capture. average: the mean of that many triggered captures. smooth: 1 .. 4, filtered on the computer.
    /// Throws with the levels of the signal when no trigger comes within wait seconds.
    /// </summary>
    public Capture Capture(Setup? setup = null, double wait = 3, int average = 1, int smooth = 0)
    {
        if (setup != null)
            Set(setup);
        using var series = average > 1 ? Series() : null;
        Capture? first;
        using (Busy.Step(Waiting ?? "waiting for the trigger", wait))
            first = Take(wait);
        var c = first ?? throw NoTrigger(wait);
        if (average > 1)
        {
            // of a peak-detect record the lowest and the highest of each instant are averaged apart: which of the two
            // comes first differs from capture to capture
            var per = c.Pairs ? 2 : 1;
            var sums = c.Channels.Select(ch => new double[ch.Volts.Length]).ToList();
            void Add(Capture x, int shift)
            {
                for (var k = 0; k < sums.Count; k++)
                {
                    var from = x.Channels[k].Volts;
                    for (var i = 0; i < sums[k].Length / per; i++)
                    {
                        var j = Math.Clamp(i + shift, 0, from.Length / per - 1);
                        if (per == 1)
                            sums[k][i] += from[j];
                        else
                        {
                            sums[k][2 * i] += Math.Min(from[2 * j], from[2 * j + 1]);
                            sums[k][2 * i + 1] += Math.Max(from[2 * j], from[2 * j + 1]);
                        }
                    }
                }
            }
            Add(c, 0);
            var got = 1;
            using var averaging = Busy.Step($"averaging {average} captures");
            while (got < average)
            {
                Busy.Halt();
                Busy.Done((double)got / average);
                var next = Take(wait) ?? throw NoTrigger(wait);
                if (next.Count != c.Count || next.Pairs != c.Pairs)
                    continue;
                Add(next, next.Triggered && c.Triggered ? next.TriggerIndex / per - c.TriggerIndex / per : 0);
                got++;
            }
            c.Channels = [.. c.Channels.Select((ch, k) => ch with { Volts = Array.ConvertAll(sums[k], x => (float)(x / got)) })];
            c.Raw = null;
            c.Chain();
            c.Mode = $"{c.Mode} mean of {got}".TrimStart();
        }
        var taken = Keep(smooth > 0 ? c.Smoothed(smooth) : c);
        SingleShot = Shot(taken);
        return taken;
    }

    /// <summary>The capture taken last by <see cref="Capture(Setup?, double, int, int)"/> is a single shot that is kept
    /// apart.</summary>
    internal bool SingleShot;

    /// <summary>A driver that keeps a single shot apart does it here; true: it did.</summary>
    protected virtual bool Shot(Capture c) => false;

    protected virtual ScopeException NoTrigger(double wait)
    {
        var c = Force();
        var seen = string.Join(", ", c.Channels.Select(ch =>
        {
            var (lo, hi) = Measure.Range(ch.Volts);
            return $"{ch.Name} is {Units.Volts(lo)}..{Units.Volts(hi)}";
        }));
        return new ScopeException($"no trigger in {Units.Fixed(wait, 0)}s" + (seen.Length > 0 ? "; " + seen : ""),
            "put the level inside that range, with hyst= smaller than the swing on the other side of it ( se level=mid hyst=... ), or se trig=auto, or wait longer for a rare event") { KeepsSettings = true };
    }

    /// <summary>Sets an input so that low .. high volts are within what it shows; an instrument with ranges does it.</summary>
    protected internal virtual void Cover(string source, double low, double high)
    {
        var full = 2 * Math.Max(Math.Abs(low), Math.Abs(high));
        Set(source == "ch2" ? new Setup { Range2 = full } : new Setup { Range1 = full });
    }

    /// <summary>One record of about that many seconds, for an analysis: the record memory where the instrument has one.
    /// The trigger is as it is set. samples: how much of it a channel, 0 - the usual.</summary>
    protected internal virtual Capture Deep(bool ch1, bool ch2, double seconds, double wait, int samples = 0)
    {
        Set(new Setup { Span = seconds });
        return Capture(wait: wait);
    }

    /// <summary>The narrowest input range that holds the signal; an instrument with ranges does it.</summary>
    protected virtual void FitRange(string source, double min, double max) { }

    /// <summary>Finds the beat, the level and a time base for the signal of the source, sets them, takes a capture.</summary>
    public virtual Capture Auto(string source = "ch1")
    {
        source = source.ToLowerInvariant();
        if (source.StartsWith('d'))
            return AutoLogic(source);
        var both = source is "both" or "ch1+2";
        var watched = source == "ch2" ? "ch2" : "ch1";
        var mode = both ? "both" : watched == "ch2" ? "ch2" : "one";
        var max = both ? Limits.MaxRateBoth : Limits.MaxRate;
        var most = both ? Limits.MaxLengthBoth : Limits.MaxLength;
        Set(new Setup { Mode = Limits.Analog > 1 ? mode : null, Trigger = "auto", Source = watched, Edge = "rise", Pretrigger = 50 });
        var channel = watched == "ch2" ? 1 : 0;
        Widest(channel);
        Capture? seen = null;
        var found = false;
        foreach (var (rate, length) in new[] { (max, most), (250_000d, most), (10_000d, most), (1000d, Math.Min(2000, most)) })
        {
            Set(new Setup { Rate = Math.Min(rate, max), Length = length });
            seen = Take(3) ?? Force();
            var probe = seen.Measure(watched);
            if (probe.Pp >= 0.06 && probe.Rises.Length >= 3) { found = true; break; }
        }
        var m = seen!.Measure(watched);
        var flat = m.Pp < 0.06;
        double newRate = 100_000;
        var newLength = Math.Min(2000, most);
        var edge = "rise";
        var pre = 50.0;
        if (found && m.Freq is { } f)
        {
            // about five periods in the window
            newLength = Math.Min(4000, most);
            newRate = f * newLength / 5;
            if (newRate > max) { newRate = max; newLength = Math.Max(Math.Min(2000, most), (int)Math.Min(most, max * 5 / f)); }
        }
        else if (found)
        {
            // no beat: a digital line; ten samples in the shortest pulse, as long a record as there is
            var v = seen[watched];
            var mid = (m.Min + m.Max) / 2;
            var h = Measure.Hysteresis(m.Pp);
            var edges = Measure.Crossings(v, mid, h);
            edges.AddRange(Measure.Crossings(v, mid, h, -1));
            edges.Sort();
            var shortest = double.PositiveInfinity;
            for (var i = 1; i < edges.Count; i++)
                shortest = Math.Min(shortest, edges[i] - edges[i - 1]);
            if (double.IsFinite(shortest))
                newRate = Math.Min(max, 10 * seen.Rate / Math.Max(1, shortest));
            newLength = most;
            if (m.Mean > mid) { edge = "fall"; pre = 5; } // a line idle high
        }
        Set(new Setup
        {
            Rate = newRate, Length = newLength, Edge = edge, Pretrigger = pre,
            Level = flat ? null : Middle(m), Hysteresis = flat ? null : Math.Max(3.3 / 1024, m.Pp / 8),
        });
        if (!flat)
            FitRange(watched, m.Min, m.Max);
        return Keep(Take(3) ?? Force());
    }

    /// <summary>Sets the widest input range before a signal is looked for.</summary>
    protected virtual void Widest(int channel) { }

    Capture AutoLogic(string source)
    {
        if (Limits.LogicLines == 0)
            throw new ScopeException("this instrument has no logic inputs", "use ch1");
        var line = int.Parse(source.AsSpan(1));
        var max = Limits.MaxRateLogic;
        Set(new Setup { Mode = "logic", Source = source, Trigger = "auto", Edge = "rise", Pretrigger = 10 });
        Capture? c = null;
        double shortest = double.PositiveInfinity, fastest = double.PositiveInfinity;
        foreach (var rate in new[] { max, 500_000, 20_000 })
        {
            Set(new Setup { Rate = Math.Min(rate, max), Length = Limits.MaxLengthLogic });
            c = Take(3) ?? Force();
            var lines = c.Lines();
            foreach (var other in lines)
                fastest = Math.Min(fastest, other.MinPulse ?? double.PositiveInfinity);
            if (lines[line].Edges >= 4) { shortest = lines[line].MinPulse!.Value; break; }
        }
        if (double.IsFinite(shortest))
        {
            // the lines beside the source must not be lost either: four samples in the shortest pulse of any
            Set(new Setup { Rate = Math.Min(max, Math.Max(12 / shortest, 4 / fastest)) });
            c = Take(3) ?? Force();
        }
        return Keep(c!);
    }

    // ------------------------------------------------------------------------------------------- watching

    /// <summary>
    /// Takes captures one after another for that long. test gets each and returns why it matters, or null. The first
    /// captures that matter are kept as event-1 .. event-3.
    /// </summary>
    public virtual WatchReport Watch(double seconds, Func<Capture, string?> test)
    {
        var report = new WatchReport();
        using var series = Series();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double seen = 0, covered = 0;
        using var watching = Busy.Step("watching", seconds);
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            Busy.Halt();
            var c = Take(Math.Max(0.2, seconds - clock.Elapsed.TotalSeconds));
            if (c == null)
                continue;
            report.Captures++;
            // a capture ends about when it comes: what of it is older than the one before it was counted with that one
            var now = clock.Elapsed.TotalSeconds;
            seen += Math.Clamp(now - covered, 0, c.Seconds);
            covered = now;
            report.Screens += c.Seconds;
            if (test(c) is not { } why)
                continue;
            var kind = why.Split(':')[0];
            report.Hits[kind] = report.Hits.GetValueOrDefault(kind) + 1;
            if (!report.Times.TryGetValue(kind, out var times))
                report.Times[kind] = times = [];
            times.Add(clock.Elapsed.TotalSeconds);
            if (report.Events.Count < 3)
            {
                c.Name = "event-" + (report.Events.Count + 1);
                Save(c.Name, c);
                report.Events.Add(new WatchEvent(clock.Elapsed.TotalSeconds, why, c));
            }
        }
        report.Seconds = clock.Elapsed.TotalSeconds;
        report.Coverage = Math.Min(1, seen / report.Seconds);
        return report;
    }

    /// <summary>Conditions as text: "pulse&lt;2us", "vmax&gt;3.2", "vmin&lt;0.1", "pp&lt;1", "freq&lt;990", "duty&gt;60".</summary>
    public WatchReport Watch(double seconds, string source, params string[] conditions)
    {
        var tests = conditions.Select(text =>
        {
            var at = text.IndexOfAny(['<', '>']);
            if (at < 1)
                throw new ScopeException($"bad condition {text}", "for example pulse<2us vmax>3.2 vmin<0.1 pp<1 freq<990 duty>60");
            var what = text[..at].ToLowerInvariant();
            var less = text[at] == '<';
            if (what is "high" or "low" or "period" or "gap" or "slow" or "runt" or "v") // the conditions of find
                return (Text: text, What: what, Less: less, Limit: 0.0);
            if (what is not ("pulse" or "vmax" or "vmin" or "pp" or "freq" or "duty"))
                throw new ScopeException($"unknown condition {what}", "pulse vmax vmin pp freq duty, and those of find: high low period gap slow v");
            var limit = Units.Parse(text[(at + 1)..], what == "pulse" ? 's' : what == "freq" ? 'f' : what == "duty" ? '%' : 'v', what);
            return (Text: text, What: what, Less: less, Limit: limit);
        }).ToArray();
        return Watch(seconds, c =>
        {
            var v = c[source];
            var m = c.Measure(source);
            foreach (var t in tests)
            {
                if (t.What is "high" or "low" or "period" or "gap" or "slow" or "runt" or "v")
                {
                    var places = Search.Found(c, v, t.Text, null);
                    if (places.Count > 0)
                        return $"{t.Text}: {places[0].What}";
                    continue;
                }
                double? value = t.What switch
                {
                    "vmax" => m.Max, "vmin" => m.Min, "pp" => m.Pp, "freq" => m.Freq, "duty" => m.Duty * 100,
                    "pulse" => ShortestPulse(v, m, c.Rate),
                    _ => throw new ScopeException($"unknown condition {t.What}", "pulse vmax vmin pp freq duty"),
                };
                if (value is { } x && (t.Less ? x < t.Limit : x > t.Limit))
                    return $"{t.Text}: {t.What} = {(t.What == "pulse" ? Units.Si(x, "s", 3) : t.What == "freq" ? Units.Si(x, "Hz") : Units.Fixed(x, 3))}";
            }
            return null;
        });
    }

    static double? ShortestPulse(float[] v, Meas m, double rate)
    {
        if (m.Pp < 0.3)
            return null;
        var mid = (m.Min + m.Max) / 2;
        var edges = Measure.Crossings(v, mid, m.Pp / 8);
        edges.AddRange(Measure.Crossings(v, mid, m.Pp / 8, -1));
        edges.Sort();
        double? shortest = null;
        for (var i = 1; i < edges.Count; i++)
        {
            var w = (edges[i] - edges[i - 1]) / rate;
            if (shortest == null || w < shortest)
                shortest = w;
        }
        return shortest;
    }

    // ------------------------------------------------------------------------------------------- frequency response

    /// <summary>
    /// The generator steps from one frequency to another, at each both signals are captured: the fundamental of the
    /// output against the one of the input. Connect the generator to the circuit and to "input", the circuit's output
    /// to "output".
    /// </summary>
    public virtual SweepPoint[] Sweep(double from, double to, int points = 10, string input = "ch1", string output = "ch2")
    {
        if (Limits.Analog < 2)
            throw new ScopeException($"{Profile.Instrument}: sw compares two inputs, this instrument has one", "drive the circuit and measure its output with c / m");
        if (!(from > 0 && to >= from && points is >= 1 and <= 1000))
            throw new ScopeException($"cannot sweep {points} points from {from} to {to} Hz", "0 < from <= to, 1 .. 1000 points");
        if (!Limits.Generator)
            throw new ScopeException("this instrument has no generator", "drive the circuit from another source and capture");
        var both = input != output && Limits.Analog > 1;
        var result = new List<SweepPoint>();
        using var sweeping = Busy.Step($"sweeping {points} points");
        for (var i = 0; i < points; i++)
        {
            Busy.Halt();
            Busy.Done((double)i / points);
            var hz = points > 1 ? from * Math.Pow(to / from, (double)i / (points - 1)) : from;
            var max = both ? Limits.MaxRateBoth : Limits.MaxRate;
            var most = both ? Limits.MaxLengthBoth : Limits.MaxLength;
            var rate = Math.Min(max, hz * 400);
            Set(new Setup { Gen = hz, Mode = both ? "both" : null, Trigger = "auto", Source = input, Rate = rate, Length = (int)Math.Min(most, rate * 8 / hz) });
            Busy.Sleep(Math.Min(500, 3000 / hz) + 5);
            var c = Take(5) ?? Force();
            // the input tells the frequency the generator really makes; both are measured at it alone
            var made = c.Spectrum(input).F0 is { } line && Math.Abs(line.Hz / hz - 1) < 0.1 ? line.Hz : hz;
            var a = Measure.Tone(c[input], c.Rate, made);
            var b = Measure.Tone(c[output], c.Rate, made);
            var phase = (b.Degrees - a.Degrees + 540) % 360 - 180;
            result.Add(new SweepPoint(made, a.Volts, b.Volts, a.Volts > 0 ? 20 * Math.Log10(b.Volts / a.Volts) : double.NaN, both ? phase : null));
        }
        return [.. result];
    }

    // ------------------------------------------------------------------------------------------- kept captures

    /// <summary>Where captures are kept: the folder "captures" of the current one, or SCOPE_DATA.</summary>
    public static string Folder => Environment.GetEnvironmentVariable("SCOPE_DATA") ?? "captures";

    /// <summary>Set while a command of a chat from outside runs ( MCP through a tunnel ): the files it names stay in the
    /// folder of the captures. Whoever holds the link works the instrument, not the files of the computer.</summary>
    internal static readonly AsyncLocal<bool> Outside = new();

    /// <summary>A path a command was given, to read or to write: taken as it is; from outside only inside Folder.</summary>
    internal static string Local(string path)
    {
        if (!Outside.Value || Path.GetFullPath(path).StartsWith(Path.GetFullPath(Folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return path;
        throw new ScopeException($"not inside the folder of captures: {path}", $"from outside a file is {Folder}/<name>");
    }

    /// <summary>A file of the folder of the captures named by its bare name, as fi, fp and the person see it: its path.
    /// null: not such a name, or there is such a file where the command runs. any: whatever the extension.</summary>
    internal static string? Found(string word, bool any = false)
    {
        if (word.Length == 0 || word.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !any && Path.GetExtension(word).ToLowerInvariant() is not (".rules" or ".spec" or ".csv" or ".dbc" or ".txt" or ".cal" or ".adh") || File.Exists(word))
            return null;
        var path = Path.Combine(Folder, word);
        return File.Exists(path) ? path : null;
    }

    internal static string PathOf(string name)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ScopeException($"bad name {name}", "a plain file name");
        return Path.Combine(Folder, name + ".adh");
    }

    /// <summary>Keeps a capture ( default: the last one ) as an .adh file.</summary>
    public string Save(string name, Capture? capture = null)
    {
        capture ??= Last ?? Load("last");
        Directory.CreateDirectory(Folder);
        var path = PathOf(name);
        if (name == "last")
        {
            File.Delete(StampFile); // Keep() writes it anew for a capture just taken
            File.Delete(OfFile);
            File.Delete(MadeFile);
        }
        using (var file = File.Create(path))
            Write(file, capture);
        FullRecord.Keep(path, capture);
        return path;
    }

    public Capture Load(string name = "last")
    {
        if (name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return Csv.Read(name);
        var path = PathOf(name);
        if (!File.Exists(Local(path)))
            throw new ScopeException($"no capture {name}", "see: fi");
        using var file = File.OpenRead(path);
        var c = FullRecord.Read(path) ?? Read(file);
        c.Name = name;
        return c;
    }

    /// <summary>A capture of a file by its path: .csv, or .adh of this instrument ( the common tool: of any ).</summary>
    public virtual Capture OpenFile(string path)
    {
        if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return Csv.Read(path);
        if (!File.Exists(Local(path)))
            throw new ScopeException($"no file {path}");
        using var file = File.OpenRead(path);
        var c = Read(file);
        c.Name = Path.GetFileName(path);
        return c;
    }

    /// <summary>A kept recording or capture as a time line: all its captures with their clock, or its stream.</summary>
    public virtual History LoadHistory(string name) => History.Of(Load(name));

    public static string[] Files() =>
        Directory.Exists(Folder) ? [.. Directory.EnumerateFiles(Folder, "*.adh").Select(f => Path.GetFileNameWithoutExtension(f)!).Order()] : [];

    /// <summary>A kept capture against a new one taken with its time base ( or against another kept one ).</summary>
    public Comparison CompareWith(string reference, string? other = null, string? source = null, double tolerance = 0.1)
    {
        var r = Load(reference);
        if (other != null)
        {
            var second = Load(other);
            return Vehicle.Itself(r, second)
                ? throw new ScopeException($"cm: {reference} and {other} are one and the same record", "two different captures")
                : Compare.Traces(r, second, source, tolerance);
        }
        // the live one is taken on the time base of the reference ( of pairs of the lowest and the highest the rate is
        // twice that of the instrument: its time across is what tells the base ), and the settings are as before after
        var before = Undo.Before(this);
        var mine = Mine;
        Mine ??= new Own();
        try
        {
            var live = Capture(r.Pairs ? new Setup { Span = r.Seconds } : new Setup { Rate = r.Rate, Length = r.Count });
            return Compare.Traces(r, live, source, tolerance);
        }
        finally
        {
            if (before != null)
                Undo.Restore(this, before, Mine);
            Mine = mine;
        }
    }

    // ------------------------------------------------------------------------------------------- the commands of one instrument

    /// <summary>Shows places of a capture to the person at the screen; what it told, or null: there is no way here.</summary>
    public virtual string? ShowPlaces(IReadOnlyList<Place> places, string text, Capture on) => this is ITalk talk ? Talk.ShowOn(talk, places, text, on) : null;

    /// <summary>Commands this instrument has beyond the common ones, one line each, for the help.</summary>
    public virtual string Extras => "";
    /// <summary>Runs one of them; false: there is no such command.</summary>
    public virtual bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv) => false;
}
