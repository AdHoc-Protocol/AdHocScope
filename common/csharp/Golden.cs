// The known good sample. gr records a point of a good board ( or car ) with the settings it was taken with, gc takes the
// same point of the one under test with the same settings, puts them back and says what differs ( GoldenCompare.cs ),
// gb keeps the sets and sums up the unit under test, gp draws the two over each other. What is compared is in
// GoldenSignals.cs. With both boards at hand gc .. live compares two inputs at one instant ( GoldenLive.cs ).
//
// The library is captures/golden/<set> ( or SCOPE_GOLDEN ), a set a board or car model: points/<point>/ with meta.txt
// ( the settings ), take001.smp.. and take001.txt ( who, when, which instrument ). The folder is complete in itself: it
// is copied, or packed by gb export=. Nothing is deleted: what is recorded anew moves into old-<time>/.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdHocScope;

internal static partial class Golden
{
    internal static bool Is(string command) => command is "sample" or "collate" or "golden" or "overlay";

    static readonly CultureInfo Plain = CultureInfo.InvariantCulture;

    static string Root => Environment.GetEnvironmentVariable("SCOPE_GOLDEN") is { Length: > 0 } given ? given : Path.Combine(Scope.Folder, "golden");

    static string Number(double value) => value.ToString("R", Plain);

    // ------------------------------------------------------------------------------------------- the library

    /// <summary>A point of a set as it was recorded.</summary>
    internal sealed class Sample
    {
        public string Folder = "", Name = "", Channel = "ch1", Start = "", Reference = "", Bus = "", Group = "", Note = "", When = "";
        /// <summary>The input of the signal whose periods are the cycle of an engine, "self": a toothed wheel tells its
        /// own; "": the signal is compared in time.</summary>
        public string Sync = "";
        /// <summary>The frequency follows a speed that is not the board's.</summary>
        public bool AnySpeed;
        /// <summary>A ground: flat by nature, compared by its offset and its noise.</summary>
        public bool Ground;
        /// <summary>The volts of the window of the takes with AC coupling, for ripple; 0: there are none.</summary>
        public double Ripple;
        public int Probe = 1;
        public double Length;
        public int Samples;
        /// <summary>The settings it was taken with, as command lines.</summary>
        public List<string> Settings = [];

        public string[] Takes => Directory.Exists(Folder)
            ? [.. Directory.GetFiles(Folder, "take*.smp").Where(f => !f.EndsWith(".ac.smp", StringComparison.Ordinal)).OrderBy(f => f, StringComparer.Ordinal)]
            : [];

        static Capture Open(string file) => FullRecord.Load(file) ?? throw new ScopeException($"gc: {file} is not a record", "gr that point new=yes");

        public List<Capture> Load() => [.. Takes.Select(Open)];

        /// <summary>The AC coupled takes beside them.</summary>
        public List<Capture> LoadRipple() => [.. Takes.Select(f => Path.ChangeExtension(f, ".ac.smp")).Where(File.Exists).Select(Open)];

        /// <summary>One more take; ripple: its AC coupled twin.</summary>
        public void Add(Capture c, Capture? ripple, string instrument, string by)
        {
            Directory.CreateDirectory(Folder);
            var number = 1;
            while (File.Exists(Path.Combine(Folder, $"take{number:000}.smp")))
                number++;
            var name = Path.Combine(Folder, $"take{number:000}");
            FullRecord.Write(name + ".smp", c);
            if (ripple != null)
                FullRecord.Write(name + ".ac.smp", ripple);
            File.WriteAllText(name + ".txt", $"when {DateTime.Now:yyyy-MM-dd HH:mm:ss}\nby {by}\ninstrument {instrument}\n");
        }

        public void Save()
        {
            Directory.CreateDirectory(Folder);
            var text = new StringBuilder($"name {Name}\nchannel {Channel}\nstart {Start}\nreference {Reference}\nsync {Sync}\nanyspeed {AnySpeed}\nbus {Bus}\n" +
                                         $"group {Group}\nnote {Note}\nwhen {When}\nprobe {Probe}\nripple {Number(Ripple)}\nlength {Number(Length)}\nsamples {Samples}\nground {Ground}\n");
            foreach (var line in Settings)
                text.Append("> ").Append(line).Append('\n');
            File.WriteAllText(Path.Combine(Folder, "meta.txt"), text.ToString());
        }

        public static Sample? Read(string folder)
        {
            var path = Path.Combine(folder, "meta.txt");
            if (!File.Exists(path))
                return null;
            var s = new Sample { Folder = folder };
            foreach (var line in File.ReadAllLines(path))
            {
                var at = line.IndexOf(' ');
                var (key, value) = at < 0 ? (line, "") : (line[..at], line[(at + 1)..]);
                switch (key)
                {
                    case "name": s.Name = value; break;
                    case "channel": s.Channel = value; break;
                    case "start": s.Start = value; break;
                    case "reference": s.Reference = value; break;
                    case "sync": s.Sync = value; break;
                    case "anyspeed": s.AnySpeed = value == "True"; break;
                    case "ground": s.Ground = value == "True"; break;
                    case "bus": s.Bus = value; break;
                    case "group": s.Group = value; break;
                    case "note": s.Note = value; break;
                    case "when": s.When = value; break;
                    case "probe": int.TryParse(value, out s.Probe); break;
                    case "ripple": double.TryParse(value, Plain, out s.Ripple); break;
                    case "length": double.TryParse(value, Plain, out s.Length); break;
                    case "samples": int.TryParse(value, out s.Samples); break;
                    case ">": s.Settings.Add(value); break;
                }
            }
            return s;
        }
    }

    static string Safe(string name, string what)
    {
        var safe = string.Concat(name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' ? '_' : c));
        return safe.Trim('.').Length > 0 ? safe : throw new ScopeException($"bad {what} '{name}'", "a name like TP1, U6.OUT, ECU.23");
    }

    static string Current(string file, string fallback) =>
        File.Exists(Path.Combine(Root, file)) && File.ReadAllText(Path.Combine(Root, file)).Trim() is { Length: > 0 } t ? t : fallback;

    static void Choose(string file, string value)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, file), value);
    }

    internal static string SetName => Current("current.txt", "default");
    internal static string Unit => Current("unit.txt", "unit1");
    static string SetFolder => Path.Combine(Root, SetName);
    static string PointFolder(string point) => Path.Combine(SetFolder, "points", Safe(point, "point"));

    static Sample? Find(string point) => Sample.Read(PointFolder(point));

    /// <summary>The points of a set, in the order they were first recorded.</summary>
    static List<Sample> Points(string? set = null)
    {
        var folder = Path.Combine(Root, set ?? SetName, "points");
        return Directory.Exists(folder)
            ? [.. Directory.GetDirectories(folder).Select(Sample.Read).OfType<Sample>()
                .OrderBy(s => s.When, StringComparer.Ordinal).ThenBy(s => s.Name, StringComparer.Ordinal)]
            : [];
    }

    static Sample Point(string name, bool two = false) => Find(name) ?? throw new ScopeException(
        $"no sample of {name} in set {SetName}",
        (Points() is { Count: > 0 } have ? "it has: " + string.Join(' ', have.Select(p => p.Name)) + " ( gb list: the other sets ); " : "") +
        $"record it on a good one: gr {name}" + (two && Ground() is var line ? $". Or with both boards here: gc {name} live ( good on CH1, this one on CH2 ){(line.Length > 0 ? "; " + line : "")}" : ""));

    // ------------------------------------------------------------------------------------------- the commands

    internal static int Run(Scope scope, string command, List<string> words, Dictionary<string, string> kv)
    {
        string? Take(string key) => kv.Remove(key, out var v) ? v : null;
        return command switch
        {
            "sample" => Record(scope, words, kv, Take),
            "collate" => Compare(scope, words, kv, Take),
            "golden" => Sets(words, Take, kv),
            _ => Picture(words, Take, kv),
        };
    }

    static void Unknown(Dictionary<string, string> kv, string code)
    {
        if (kv.Count > 0)
            throw new ScopeException($"{code}: not understood: {string.Join(' ', kv.Select(p => $"{p.Key}={p.Value}"))}", $"h {code}");
    }

    // ---- what a line names: points and the inputs they are on

    static List<(string Name, string Channel)> Named(string code, List<string> words, Func<string, string?> take)
    {
        var channel = "ch1";
        var names = new List<string>();
        foreach (var word in words)
            if (word.ToLowerInvariant() is "ch1" or "ch2")
                channel = word.ToLowerInvariant();
            else
                names.Add(word);
        var other = channel == "ch1" ? "ch2" : "ch1";
        var points = new List<(string, string)>();
        if (names.Count == 1)
            points.Add((names[0], channel));
        if (take(other) is { Length: > 0 } second)
            points.Add((second, other));
        if (take(channel) is { Length: > 0 } first)
            points.Insert(0, (first, channel));
        if (names.Count > 1 || points.Count == 0)
            throw new ScopeException($"{code}: name the point on the probe", $"{code} TP1 [ch1|ch2] [ch2=OTHER.POINT]");
        return points;
    }

    // ------------------------------------------------------------------------------------------- gr

    static readonly string[] BusKeys = ["src", "scl", "sda", "clk", "mosi", "miso", "cs", "baud", "fmt", "inv", "mode", "lsb"];

    static int Record(Scope scope, List<string> words, Dictionary<string, string> kv, Func<string, string?> Take)
    {
        var note = Take("note") ?? "";
        var by = Take("by") ?? Environment.UserName;
        var fresh = Take("new") != null;
        var start = Take("start")?.ToLowerInvariant();
        var edge = Take("edge")?.ToLowerInvariant();
        var level = Take("level") is { } l ? Units.Parse(l, 'v', "level") : (double?)null;
        var sync = Take("sync")?.ToLowerInvariant();
        var speed = Take("speed");
        var takes = Take("n") is { } n ? (int)Units.Parse(n, 'n', "n") : 0;
        var length = Take("len") is { } t ? Units.Parse(t, 's', "len") : (double?)null;
        var depth = Take("depth") is { } d ? (int)Units.Parse(d, 'n', "depth") : 0;
        var wait = Take("wait") is { } w ? Units.Parse(w, 's', "wait") : (double?)null;
        var fit = Take("fit") is not ("no" or "off" or "0");
        var ac = Take("ripple") is not ("no" or "off" or "0");
        var windows = new Dictionary<string, (double, double)>();
        foreach (var (key, channel) in new[] { ("v", "ch1"), ("v2", "ch2") })
            if (Take(key) is { } v)
                windows[channel] = Window(key, v);
        var bus = Take("bus")?.ToLowerInvariant();
        var busKeys = new List<string>();
        if (bus != null)
        {
            bus = Codes.Name(bus) ?? bus;
            foreach (var key in BusKeys)
                if (Take(key) is { } value)
                    busKeys.Add($"{key}={value}");
        }
        var from = Take("name") ?? Take("file");
        var grounds = Take("grounds");
        var asGround = Take("ground")?.ToLowerInvariant();
        var points = Named("gr", words, Take);
        if (asGround is not (null or "yes" or "no"))
            throw new ScopeException($"gr: ground={asGround}", "ground=yes: the point is a ground, its offset and noise are compared");
        bool IsGround(string name) => asGround != null ? asGround == "yes" : System.Text.RegularExpressions.Regex.IsMatch(name, "(^|[._-])(A?GND|GROUND|CHASSIS)($|[._\\d-])",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        if (start is not (null or "ch1" or "ch2") || sync is not (null or "ch1" or "ch2" or "self" or "no"))
            throw new ScopeException("gr: start= and sync= name an input", "start=ch2: every take begins at its edge; sync=ch2: its periods are the engine's cycle");
        if (speed is not (null or "any" or "same"))
            throw new ScopeException($"gr: speed={speed}", "speed=any: the frequency follows a speed that is not the board's");
        if (takes == 0)
            takes = start != null || from != null ? 1 : 3;
        if (takes is < 1 or > 30)
            throw new ScopeException($"gr: n={takes}", "1..30 takes");

        var samples = points.Select(p => Find(p.Name)).ToList();
        var have = fresh ? null : samples.FirstOrDefault(s => s != null);
        if (have != null)
        {
            // the same word again is no new setting: the line that recorded it adds takes
            var changed = kv.Count > 0 || windows.Count > 0 || length != null || depth != 0 ||
                          start != null && !have.Start.StartsWith(start + " ", StringComparison.Ordinal) ||
                          level != null && !have.Start.EndsWith(" " + Number(Math.Round(level.Value, 3)), StringComparison.Ordinal) ||
                          sync is "ch1" or "ch2" && have.Sync != sync || bus != null && have.Bus.Split(' ')[0] != bus;
            if (changed)
                throw new ScopeException($"gr: {have.Name} has a sample already; its takes all use the same settings",
                    "gr with no settings adds takes of another good one; new=yes records it anew");
            if (samples.Any(s => s == null || s.Group != have.Group))
                throw new ScopeException("gr: these points were not recorded together", "add takes a point at a time, or new=yes");
            if (samples.Where((s, i) => s!.Channel != points[i].Channel).Any())
                throw new ScopeException($"gr: {have.Name} was recorded on {have.Channel}", $"put it on {have.Channel}, or new=yes");
            start = have.Start.Length > 0 ? have.Start.Split(' ')[0] : null;
            if (start != null)
                takes = 1;
        }

        var setup = kv.Count > 0 ? Setup.Parse(kv) : null;
        kv.Clear();
        var group = have?.Group ?? DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", Plain);
        var taken = new List<Capture>();
        var ripples = new List<Capture>();
        var rippleWindow = new Dictionary<string, double>();
        foreach (var (s, i) in samples.Select((s, i) => (s, i)))
            if (have != null && s!.Ripple > 0)
                rippleWindow[points[i].Channel] = s.Ripple;
        var settings = have?.Settings ?? [];
        var startText = have?.Start ?? "";
        var seconds = have?.Length ?? length ?? 0;
        var instrument = scope.Absent == null ? scope.Profile.Instrument : "a kept capture";
        var second = false;
        if (from != null)
        {
            // a kept capture or a table is the sample: there are no settings to set up again
            var c = scope.Load(from);
            taken.Add(c);
            seconds = c.Seconds;
            if (start != null && startText.Length == 0)
                startText = StartOf(c, start, edge, level);
        }
        else
        {
            if (scope.Absent is { } none)
                throw none;
            var one = points.Any(p => p.Channel == "ch1") || start == "ch1" || sync == "ch1" || have?.Sync == "ch1";
            var two = points.Any(p => p.Channel == "ch2") || start == "ch2" || sync == "ch2" || have?.Sync == "ch2";
            second = two;
            if (two && scope.Profile.Inputs.Length < 2)
                throw new ScopeException($"gr: {scope.Profile.Instrument} has one input", "one point a command; start= and sync= need a second input");
            if (one && two)
                GroundsAgreed(grounds);
            using var held = Held.On(scope);
            if (have != null)
                held.Apply(have.Settings);
            else
            {
                held.Quietly(() =>
                {
                    held.Try(new Setup { Mode = scope.Profile.Inputs.Length < 2 ? null : one && two ? "both" : two ? "ch2" : "one" }, "mode=");
                    held.Try(new Setup { Trigger = "auto" }, "trig=");
                    held.Try(new Setup { Coupling1 = one ? "dc" : null, Coupling2 = two ? "dc" : null }, "coupling=");
                    if (setup != null)
                        scope.Set(setup);
                    foreach (var (channel, used) in new[] { ("ch1", one), ("ch2", two) })
                    {
                        if (!used)
                            continue;
                        if (windows.TryGetValue(channel, out var window))
                            scope.Cover(channel, window.Item1, window.Item2);
                        // a ground is seen in a narrow window: its offset is some tens of mV
                        else if (points.Any(p => p.Channel == channel && IsGround(p.Name)))
                            scope.Cover(channel, -0.5, 0.5);
                        else if (fit && scope.Profile.Ranges && (channel == "ch1" ? setup?.Range1 : setup?.Range2) == null)
                        {
                            // what a start event brings up is not there yet to be looked at: logic, 3.3 V, 5 V and 12 V fit
                            if (start != null)
                                scope.Cover(channel, -1, 14);
                            else
                                Fit(scope, channel);
                        }
                    }
                });
                if (seconds <= 0)
                    seconds = start != null ? 1 : sync != null ? 1 : Suited(scope, held, points.Select(p => p.Channel));
                if (start != null)
                    held.Quietly(() => startText = Armed(scope, start, edge, level));
            }

            var record = depth > 0 ? depth : have?.Samples is > 0 and var kept ? kept : 1_000_000;
            depth = record;
            for (var attempt = 0; ; attempt++)
            {
                taken.Clear();
                for (var i = 0; i < takes; i++)
                {
                    Busy.Halt();
                    using var step = Busy.Step(start != null
                        ? $"setting up take {i + 1} of {takes}: switch it on only when `armed` is said"
                        : $"take {i + 1} of {takes} of the good one");
                    var c = held.Take(one, two, seconds, record, startText, wait);
                    taken.Add(c);
                    if (i == 0 && have == null)
                        settings = held.Settings();
                }
                // a clipped sample would pass whatever is beyond its window: the window is opened and the takes made
                // again; where that is not to be done, nothing is kept
                var cut = points.Where(p => taken.Any(c => Clipped(c, p.Channel))).ToList();
                if (cut.Count == 0)
                    break;
                var (name, channel) = cut[0];
                var held_ = taken[0].Channels.First(x => x.Name.Equals(channel, StringComparison.OrdinalIgnoreCase));
                var size = held_.High - held_.Low;
                if (attempt < 2 && have == null && start == null && !windows.ContainsKey(channel))
                {
                    Busy.Halt();
                    held.Quietly(() =>
                    {
                        foreach (var (_, input) in cut)
                        {
                            var x = taken[0].Channels.First(x => x.Name.Equals(input, StringComparison.OrdinalIgnoreCase));
                            var (low, high) = taken.Select(c => Measure.Range(c[input])).Aggregate((a, b) => (Math.Min(a.Item1, b.Item1), Math.Max(a.Item2, b.Item2)));
                            var more = x.High - x.Low;
                            var one_ = more / 256;
                            scope.Cover(input, low <= x.Low + one_ ? x.Low - more : x.Low, high >= x.High - one_ ? x.High + more : x.High);
                        }
                    });
                    Busy.Sleep(200);
                    continue;
                }
                throw new ScopeException($"gr: {name} on {channel} is cut off at the end of its window {Units.Volts(held_.Low)}..{Units.Volts(held_.High)}: nothing is kept",
                    have != null ? $"the sample was taken in a narrower window: if this is another good one, gr {name} {channel} {(channel == "ch2" ? "v2" : "v")}={Units.Volts(held_.Low - 0.5 * size)}..{Units.Volts(held_.High + 0.5 * size)} new=yes; if it is the one under test, gc {name}"
                        : $"a probe at x10 shows 10 times more ( ch {channel} probe=10 ), else {WindowWords(name, channel)}{Units.Volts(held_.Low - size)}..{Units.Volts(held_.High + size)}" + (start != null ? ", switched off first" : ""));
            }

            // a rail: its ripple is taken AC coupled, at a range that shows it
            if (have == null && ac && start == null && sync is null or "no" && bus == null && CanRipple(scope))
                foreach (var (_, channel) in points)
                {
                    var shape = Shape.Of(taken[0], channel, 0, int.MaxValue);
                    if (Rail(shape))
                        rippleWindow[channel] = Math.Round(Math.Max(0.04, 0.8 * shape.Swing + 2 * shape.Code + 0.01 * Math.Abs(shape.Level)), 3);
                }
            if (rippleWindow.Count > 0)
                ripples = held.Ripple(one, two, seconds, record, rippleWindow, taken.Count, wait);
        }

        var told = new StringBuilder();
        for (var p = 0; p < points.Count; p++)
        {
            var (name, channel) = points[p];
            var sample = have != null ? samples[p]! : new Sample
            {
                Folder = PointFolder(name), Name = name, Channel = channel, Start = startText, Length = seconds, Samples = depth,
                Reference = points.Where(x => x.Channel != channel).Select(x => x.Name).FirstOrDefault() ?? "",
                Group = group, Note = note, When = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Plain), Settings = settings,
                AnySpeed = speed == "any", Ground = IsGround(name), Probe = scope.Probe(channel == "ch2" ? 1 : 0), Ripple = rippleWindow.GetValueOrDefault(channel),
                Bus = bus == null ? "" : string.Join(' ', new[] { bus }.Concat(busKeys.Any(k => k.StartsWith("src=", StringComparison.Ordinal)) || bus is "i2c" or "spi" ? busKeys : busKeys.Prepend($"src={channel}"))),
            };
            var mine = taken.Select(c => Only(c, channel, sample.Start, sync ?? sample.Sync)).ToList();
            if (have == null)
            {
                // a toothed wheel carries its own cycle
                sample.Sync = sync is "ch1" or "ch2" ? sync : sync != "no" && start == null && bus == null && Toothed(mine[0][channel], mine[0].Rate) ? "self" : "";
                Aside(sample.Folder);
            }
            foreach (var (c, i) in mine.Select((c, i) => (c, i)))
                sample.Add(c, sample.Ripple > 0 && i < ripples.Count ? Only(ripples[i], channel, "", "") : null, instrument, by);
            sample.Save();
            var all = sample.Load();
            told.Append($"recorded {name} ({channel}), set {SetName}: {all.Count} take{(all.Count > 1 ? "s" : "")} of {Units.Si(seconds, "s", 3)}" +
                        (sample.Start.Length > 0 ? $" from {sample.Start}" : "") + (sample.Sync.Length > 0 ? $", cycles of {(sample.Sync == "self" ? "its own teeth" : sample.Sync)}" : "") +
                        ": " + Summary(sample, all) + "\n");
            foreach (var warning in Warnings(sample, all))
                told.Append("  warning: ").Append(warning).Append('\n');
            if (sample.Ground)
                told.Append("  a ground: gc compares its offset and noise ( while the same current flows as now )\n");
            if (all.Count == 1)
                told.Append($"  one take tells no spread ( gc can not answer SAME yet ): {(sample.Start.Length > 0 ? "switch it off, then " : "")}gr {name} adds one, best of another good board\n");
        }
        // a start that is the point itself tells nothing of how late it comes
        var lone = start != null && have == null && from == null && points.Count == 1 && points[0].Channel == start && scope.Profile.Inputs.Length > 1;
        if (lone)
            told.Append($"  the start is the point itself, so its delay is not seen: better with the other probe on the power or reset line, gr {points[0].Name} start={(start == "ch1" ? "ch2" : "ch1")} new=yes\n");
        // the second probe is on by now, or is about to go on: it is said once
        if ((second || lone) && Ground() is { Length: > 0 } ground)
            told.Append(ground).Append('\n');
        Console.Write(told);
        return 0;
    }

    static bool CanRipple(Scope scope) => scope.Absent == null && scope.Profile.Ranges && scope.Profile.Couplings.Contains("ac", StringComparer.OrdinalIgnoreCase);

    // a level that stands, its swing a small part of it
    static bool Rail(Shape s) => !s.Logic && Math.Abs(s.Level) > 0.5 && s.Swing < 0.3 * Math.Abs(s.Level);

    /// <summary>"lo..hi" volts, or one voltage a signal reaches from 0.</summary>
    static (double, double) Window(string key, string text)
    {
        var at = text.IndexOf("..", StringComparison.Ordinal);
        if (at > 0)
        {
            var (low, high) = (Units.Parse(text[..at], 'v', key), Units.Parse(text[(at + 2)..], 'v', key));
            if (high > low)
                return (low, high);
        }
        else if (Units.Parse(text, 'v', key) is var v && v != 0)
            return (Math.Min(0, v) - 0.05 * Math.Abs(v), Math.Max(0, v) + 0.15 * Math.Abs(v));
        throw new ScopeException($"bad {key}={text}", $"{key}=3.3 ( the voltage expected ) or {key}=-1..5");
    }

    // at least so many samples at an end of the window: the signal was cut there, not one grain of noise
    static bool Clipped(Capture c, string channel)
    {
        if (c.Channels.Find(x => x.Name.Equals(channel, StringComparison.OrdinalIgnoreCase)) is not { Ranged: true } held)
            return false;
        var code = (held.High - held.Low) / 256;
        var at = 0;
        var most = Math.Max(3, held.Volts.Length / 100_000);
        foreach (var x in held.Volts)
            if ((x >= held.High - code || x <= held.Low + code) && ++at >= most)
                return true;
        return false;
    }

    /// <summary>The words that give a point's window, before the volts.</summary>
    static string WindowWords(string name, string channel) => channel == "ch2" ? $"gr {name} ch2 new=yes v2=" : $"gr {name} new=yes v=";

    // what an engine or a board does now and then ( an injector at idle: every 140 ms ) is looked for so long
    const double LookSpan = 0.5;

    // widest first, then around what was seen: ground stays in view ( a dead rail of the other board is in the window )
    static (double Low, double High) Fit(Scope scope, string channel)
    {
        var window = (Low: -40.0, High: 40.0);
        scope.Cover(channel, window.Low, window.High);
        scope.Set(new Setup { Span = LookSpan });
        for (var pass = 0; pass < 2; pass++)
        {
            var c = scope.Look();
            if (c.Channels.All(x => !x.Name.Equals(channel, StringComparison.OrdinalIgnoreCase)))
                break;
            var (low, high) = Measure.Range(c[channel]);
            var size = Math.Max(Math.Max(high - low, 0.1), Math.Max(Math.Abs(low), Math.Abs(high)));
            window = (Math.Min(0, low) - 0.02 * size, Math.Max(0, high) + 0.1 * size);
            scope.Cover(channel, window.Low, window.High);
        }
        return window;
    }

    // a fast signal asks for a short record, so that its shape is in it; one that pulses now and then for a record that
    // holds some of its pulses; all else is read over 20 ms
    static double Suited(Scope scope, Held held, IEnumerable<string> channels)
    {
        var length = 0.02;
        held.Quietly(() =>
        {
            held.Try(new Setup { Span = LookSpan }, "span=");
            var slow = scope.Look();
            foreach (var channel in channels)
                if (slow.Channels.Any(x => x.Name.Equals(channel, StringComparison.OrdinalIgnoreCase)))
                    length = Math.Max(length, Repeats(Dsp.Read(slow, channel)));
            if (length > 0.02)
                return;
            held.Try(new Setup { Span = 0.002 }, "span=");
            var c = scope.Look();
            foreach (var channel in channels)
                if (c.Channels.Any(x => x.Name.Equals(channel, StringComparison.OrdinalIgnoreCase)))
                {
                    var v = c[channel];
                    if (c.Faster(v))
                        length = 0.001;
                    else if (Measure.Of(v, c.Rate) is { Freq: > 100_000 } && length > 0.002)
                        length = 0.002;
                }
        });
        return length;
    }

    /// <summary>The length of a record that holds some repeats of what the signal does, seen over LookSpan: 20 ms where
    /// it does nothing or repeats fast; at most a second.</summary>
    internal static double Repeats(Dsp.Wave w)
    {
        var (min, _) = Measure.Range(w.Low);
        var (_, max) = Measure.Range(w.High);
        var code = w.C.Channels.Find(x => x.Name.Equals(w.Name, StringComparison.OrdinalIgnoreCase)) is { Ranged: true } held ? (held.High - held.Low) / 256 : 0;
        var swing = max - min;
        if (swing < Math.Max(0.1, 6 * code))
            return 0.02;
        var rest = Dsp.Quantiles(w.V, 0.5)[0];
        // the stretches away from the resting level: a pulse narrower than a column shows in its lowest or highest
        var starts = new List<int>();
        var (away, held_) = (0, false);
        // each side by its own reach: the pulse to ground of an injector is small against its kick
        var up = Math.Max(0.3 * (max - rest), 0.15 * swing);
        var down = Math.Max(0.3 * (rest - min), 0.15 * swing);
        for (var i = 0; i < w.N; i++)
        {
            var far = w.High[i] - rest > up || rest - w.Low[i] > down;
            if (far)
                away++;
            if (far && !held_)
                starts.Add(i);
            held_ = far;
        }
        if (away > 0.3 * w.N) // high and low about evenly: the beat of the signal instead
        {
            starts = [.. Measure.Crossings(w.V, (min + max) / 2, 0.2 * swing, 1).Select(x => (int)x)];
            if (starts.Count < 3)
                return 0.02; // it swings within a column: a fast ripple, not a slow signal
        }
        else if (starts.Count < 3) // once or twice in the look: pulses of a slow signal; a lone spike is none
            return away / w.Rate > 0.001 * starts.Count ? 1 : 0.02;
        var between = starts.Zip(starts.Skip(1), (a, b) => (b - a) / w.Rate).Order().ToList();
        var (usual, longest) = (between[between.Count / 2], between[^1]);
        if (usual < 1e-4)
            return 0.02; // a bus or a converter: its pauses are not what a sample is about
        // a gap of a wheel, pauses between bursts: the record holds the pattern, not only its beat
        var wanted = longest > 2 * usual ? Math.Max(3 * longest, 5 * usual) : 5 * usual;
        return longest > 2 * usual && usual < 0.02 ? 1 : Math.Clamp(wanted, 0.02, 1);
    }

    // the level and the direction of the start, from what the input rests at now
    static string Armed(Scope scope, string channel, string? edge, double? level)
    {
        scope.Set(new Setup { Span = 0.02 });
        var rest = Dsp.Quantiles(scope.Look()[channel], 0.5)[0];
        edge ??= rest > 0.8 ? "fall" : "rise";
        if (edge is not ("rise" or "fall"))
            throw new ScopeException($"gr: edge={edge}", "edge=rise or edge=fall");
        var at = level ?? (edge == "rise" ? rest + 0.8 : rest / 2);
        return StartText(channel, edge, at);
    }

    static string StartText(string channel, string edge, double level) => $"{channel} {edge} {Number(Math.Round(level, 3))}";

    static string StartOf(Capture c, string channel, string? edge, double? level)
    {
        var (min, max) = Measure.Range(c[channel]);
        var at = level ?? (min + max) / 2.0;
        return StartText(channel, edge ?? (c[channel][0] > at ? "fall" : "rise"), at);
    }

    /// <summary>The take of one point: its channel, and the channel of the start or the cycle where that is another.</summary>
    static Capture Only(Capture c, string channel, string start, string sync)
    {
        var wanted = new List<string> { channel };
        if (start.Length > 0)
            wanted.Add(start.Split(' ')[0]);
        if (sync is "ch1" or "ch2")
            wanted.Add(sync);
        var chosen = c.Channels.Where(x => wanted.Contains(x.Name.ToLowerInvariant())).ToList();
        if (chosen.All(x => !x.Name.Equals(channel, StringComparison.OrdinalIgnoreCase)))
            throw new ScopeException($"gr: the record has no {channel}", "it has: " + string.Join(' ', c.Channels.Select(x => x.Name)));
        return new Capture
        {
            Rate = c.Rate, TriggerIndex = c.TriggerIndex, Triggered = c.Triggered, Offset = c.Offset, Pairs = c.Pairs, Mode = c.Mode,
            Lost = c.Lost, Gaps = c.Gaps, Channels = chosen,
        };
    }

    // what was recorded before is kept, out of the way
    static void Aside(string folder)
    {
        if (!Directory.Exists(folder))
            return;
        var old = Path.Combine(folder, "old-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", Plain));
        foreach (var file in Directory.GetFiles(folder))
        {
            Directory.CreateDirectory(old);
            File.Move(file, Path.Combine(old, Path.GetFileName(file)), true);
        }
    }

    // ------------------------------------------------------------------------------------------- a set as a file

    // what belongs to the model, not to a unit that was tested
    static bool OfTheModel(string file) => Path.GetFileName(file) is var name && (name == "meta.txt" || name.StartsWith("take", StringComparison.Ordinal));

    static string Export(string path)
    {
        var points = Points();
        if (points.Count == 0)
            throw new ScopeException($"gb: set {SetName} has no points", "gr POINT on a good one first; gb list: the sets");
        path = Scope.Local(path);
        if (File.Exists(path))
            throw new ScopeException($"gb: {path} is there already", "another name");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        var files = 0;
        foreach (var point in points)
            foreach (var from in Directory.GetFiles(point.Folder).Where(OfTheModel))
            {
                zip.CreateEntryFromFile(from, $"{SetName}/points/{Path.GetFileName(point.Folder)}/{Path.GetFileName(from)}");
                files++;
            }
        return $"set {SetName}: {points.Count} points, {files} files in {path}; on the other computer: gb import={Path.GetFileName(path)}";
    }

    static string Import(string path)
    {
        path = Scope.Local(path);
        if (!File.Exists(path))
            throw new ScopeException($"gb: no file {path}", "a file made by gb export=");
        using var zip = ZipFile.OpenRead(path);
        // <set>/points/<point>/<file>, nothing else
        bool Plainly(string part) => part.Length > 0 && part.Trim('.').Length > 0 && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        var entries = zip.Entries.Select(e => (Entry: e, Part: e.FullName.Split('/')))
            .Where(x => x.Part.Length == 4 && x.Part[1] == "points" && x.Part.All(Plainly))
            .ToList();
        if (entries.Count == 0)
            throw new ScopeException($"gb: {path} holds no set", "a file made by gb export=");
        var set = entries[0].Part[0];
        var (added, kept) = (new List<string>(), new List<string>());
        foreach (var point in entries.Where(x => x.Part[0] == set).GroupBy(x => x.Part[2]))
        {
            var folder = Path.Combine(Root, set, "points", point.Key);
            if (File.Exists(Path.Combine(folder, "meta.txt")))
            {
                kept.Add(point.Key);
                continue;
            }
            Directory.CreateDirectory(folder);
            foreach (var (entry, part) in point)
                if (OfTheModel(part[3]))
                    entry.ExtractToFile(Path.Combine(folder, part[3]), false);
            added.Add(point.Key);
        }
        Choose("current.txt", set);
        return $"set {set} ( now current ): {added.Count} points taken in{(added.Count > 0 ? ": " + string.Join(' ', added) : "")}" +
               (kept.Count > 0 ? $"; {kept.Count} you have already, yours stay: {string.Join(' ', kept)}" : "");
    }

    // ------------------------------------------------------------------------------------------- the instrument

    /// <summary>The instrument while a sample or a test is taken: what was set is put back when it is disposed, whatever
    /// happened.</summary>
    sealed class Held : IDisposable
    {
        readonly Scope scope;
        readonly IReadOnlyList<string>? before;
        readonly Own? mine;

        Held(Scope scope)
        {
            this.scope = scope;
            before = Undo.Before(scope);
            mine = scope.Mine;
            scope.Mine = new Own();
        }

        public static Held On(Scope scope) => new(scope);

        /// <summary>What the settings commands print of themselves is not wanted.</summary>
        public void Quietly(Action act)
        {
            var console = Console.Out;
            Console.SetOut(new Undo.Muted(console, Environment.CurrentManagedThreadId));
            try
            {
                act();
            }
            finally
            {
                Console.SetOut(console);
            }
        }

        /// <summary>A setting an instrument may lack: the sample is taken without it.</summary>
        public void Try(Setup setup, string what)
        {
            try
            {
                scope.Set(setup);
            }
            catch (ScopeException e) when (!e.KeepsSettings)
            {
                Console.Error.WriteLine($"( {what} not set: {e.Message} )");
            }
        }

        public void Apply(List<string> lines)
        {
            var errors = Undo.Apply(scope, lines);
            if (errors.Count > 0)
                Console.WriteLine("warning: not set as in the sample: " + string.Join("; ", errors));
        }

        public Capture Take(bool one, bool two, double seconds, int samples, string start, double? wait)
        {
            Capture? taken = null;
            var waiting = wait ?? (start.Length > 0 ? 120 : 3 + 2 * seconds);
            Quietly(() =>
            {
                if (start.Length > 0)
                {
                    var word = start.Split(' ');
                    scope.Set(new Setup { Source = word[0], Edge = word[1], Level = double.Parse(word[2], Plain), Trigger = "single" });
                    Try(new Setup { Hysteresis = 0.2 }, "hyst=");
                    if (scope.Profile.Pretrigger)
                        Try(new Setup { Pretrigger = 10 }, "pre=");
                }
                else
                    Try(new Setup { Trigger = "auto" }, "trig=");
                try
                {
                    if (start.Length > 0)
                        scope.Waiting = $"armed on {start}: switch it on ( press the button, turn the key ) now";
                    taken = scope.Deep(one, two, seconds, waiting, samples);
                }
                catch (ScopeException e) when (start.Length > 0 && e.Message.StartsWith("no trigger", StringComparison.Ordinal))
                {
                    throw new ScopeException($"no start in {Units.Fixed(waiting, 0)}s: {start} did not come ( {e.Message} )",
                        "switch it on once `armed` is said, within wait=; if it was on already, switch it off first");
                }
                finally
                {
                    scope.Waiting = null;
                }
            });
            return taken!;
        }

        /// <summary>Takes with AC coupling on the rails, each at the window given: the ripple in all the steps of the
        /// converter.</summary>
        public List<Capture> Ripple(bool one, bool two, double seconds, int samples, Dictionary<string, double> windows, int takes, double? wait)
        {
            using var step = Busy.Step("the ripple, AC coupled");
            // ripple repeats fast: a long record adds nothing to it but time
            seconds = Math.Min(seconds, 0.1);
            Quietly(() =>
            {
                foreach (var (channel, window) in windows)
                {
                    scope.Set(channel == "ch2" ? new Setup { Coupling2 = "ac" } : new Setup { Coupling1 = "ac" });
                    scope.Cover(channel, -window, window);
                }
            });
            Busy.Sleep(400); // the coupling capacitor settles
            List<Capture> Takes() => [.. Enumerable.Range(0, takes).Select(_ => Take(one, two, seconds, samples, "", wait))];
            var taken = Takes();
            // the ripple is larger than the window that was made for it: opened, so that its size is told
            var wider = false;
            foreach (var (channel, window) in windows)
                if (Shape.Of(taken[0], channel, 0, int.MaxValue).Cut)
                {
                    Quietly(() => scope.Cover(channel, -5 * window, 5 * window));
                    wider = true;
                }
            if (wider)
            {
                Busy.Sleep(200);
                taken = Takes();
            }
            // back to DC for what follows
            Quietly(() =>
            {
                foreach (var channel in windows.Keys)
                    Try(channel == "ch2" ? new Setup { Coupling2 = "dc" } : new Setup { Coupling1 = "dc" }, "coupling=");
            });
            return taken;
        }

        /// <summary>The settings as they are now, those of the capture only: never an output of the instrument.</summary>
        public List<string> Settings() =>
            [.. (Undo.Before(scope) ?? Plainly()).Where(l => l.Split(' ')[0] is "set" or "channel" or "fft" or "timebase" or "trigger" or "pulse" or "slope" or "video" or "runt" or "band" or "dropout")];

        // a driver that does not tell its settings: what a Setup can say
        List<string> Plainly()
        {
            var c = scope.Last;
            if (c == null)
                return [];
            var line = new StringBuilder("set");
            for (var i = 0; i < c.Channels.Count && i < 2; i++)
            {
                if (scope.Profile.Ranges)
                    line.Append($" range{i + 1}={Number(Math.Max(Math.Abs(c.Channels[i].Low), Math.Abs(c.Channels[i].High)))}");
                line.Append($" probe{i + 1}={scope.Probe(i)}");
            }
            return [line.ToString()];
        }

        public void Dispose()
        {
            try
            {
                if (before != null)
                {
                    var missed = Undo.Restore(scope, before, scope.Mine);
                    if (missed.Count > 0)
                        Console.WriteLine("NOTE: not set back: " + string.Join("; ", missed.Select(Codes.Line)));
                }
            }
            catch (ScopeException e)
            {
                Console.WriteLine("NOTE: setting back failed ( s tells the settings ): " + e.Message);
            }
            finally
            {
                scope.Mine = mine;
            }
        }
    }
}
