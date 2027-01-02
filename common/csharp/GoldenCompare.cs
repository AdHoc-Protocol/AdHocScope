// gc: a point of the unit under test is taken as its sample was and judged ( GoldenSignals.cs ); gb: what was found of
// the unit, point by point, and what a set holds; gp: the two drawn over each other.

using System.Text;

namespace AdHocScope;

internal static partial class Golden
{
    /// <summary>What was found of a point of a unit, kept for gb and gp.</summary>
    internal sealed class Outcome
    {
        public string Point = "", Verdict = "", When = "";
        public List<Difference> Found = [];
        public List<Moment> Moments = [];
        public List<string> Compared = [], NotJudged = [];
        public List<Doubt> Doubts = [];

        static string FileOf(string folder, string unit) => Path.Combine(folder, $"result-{Safe(unit, "unit")}.txt");

        static string Plainly(string text) => text.Replace('\t', ' ').Replace('\n', ' ');

        public void Save(string folder, string unit)
        {
            var text = new StringBuilder($"{Verdict}\t{When}\n");
            foreach (var d in Found)
                text.Append($"d\t{d.Rank}\t{d.Strength.ToString("R", Plain)}\t{d.At?.ToString("R", Plain)}\t{Plainly(d.Text)}\n");
            foreach (var m in Moments)
                text.Append($"m\t{m.Good?.ToString("R", Plain)}\t{m.Here?.ToString("R", Plain)}\t{m.What}\n");
            foreach (var line in Compared)
                text.Append($"c\t{Plainly(line)}\n");
            foreach (var line in NotJudged)
                text.Append($"n\t{Plainly(line)}\n");
            foreach (var d in Doubts)
                text.Append($"u\t{d.Untrusted}\t{Plainly(d.Why)}\t{Plainly(d.Fix)}\n");
            Directory.CreateDirectory(folder);
            File.WriteAllText(FileOf(folder, unit), text.ToString());
        }

        public static Outcome? Read(Sample s, string unit)
        {
            var path = FileOf(s.Folder, unit);
            if (!File.Exists(path))
                return null;
            var lines = File.ReadAllLines(path);
            var head = lines[0].Split('\t');
            var o = new Outcome { Point = s.Name, Verdict = head[0], When = head.Length > 1 ? head[1] : "" };
            double? Number(string t) => double.TryParse(t, Plain, out var x) ? x : null;
            foreach (var line in lines.Skip(1))
            {
                var w = line.Split('\t');
                if (w[0] == "d" && w.Length == 5)
                    o.Found.Add(new(int.Parse(w[1], Plain), Number(w[2]) ?? 0, w[4], Number(w[3])));
                else if (w[0] == "m" && w.Length == 4)
                    o.Moments.Add(new(w[3], Number(w[1]), Number(w[2])));
                else if (w[0] == "c" && w.Length == 2)
                    o.Compared.Add(w[1]);
                else if (w[0] == "n" && w.Length == 2)
                    o.NotJudged.Add(w[1]);
                else if (w[0] == "u" && w.Length == 4)
                    o.Doubts.Add(new(w[2], w[3], w[1] == "True"));
            }
            return o;
        }

        public static Outcome Of(string point, Judged j) => new()
        {
            Point = point, Verdict = j.Verdict, When = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Plain),
            Found = j.Found, Moments = j.Moments, Compared = j.Compared, NotJudged = j.NotJudged, Doubts = j.Doubts,
        };
    }

    // ------------------------------------------------------------------------------------------- gc

    static Terms TermsOf(Func<string, string?> Take)
    {
        double Share(string key, double usual) => Take(key) is { } text
            ? Units.Parse(text.TrimEnd('%'), 'n', key) is > 0 and <= 100 and var x ? x / 100 : throw new ScopeException($"gc: {key}={text}", $"{key}= is per cent, 0.1..100")
            : usual;
        var speed = Take("speed");
        if (speed is not (null or "any" or "same"))
            throw new ScopeException($"gc: speed={speed}", "speed=any: the frequency follows a speed that is not the board's");
        return new Terms(Share("tol", 0.03), Share("ftol", 0.025), speed == "any", Take("switch") == "ok");
    }

    static int Compare(Scope scope, List<string> words, Dictionary<string, string> kv, Func<string, string?> Take)
    {
        if (Take("unit") is { Length: > 0 } unit)
            Choose("unit.txt", Safe(unit, "unit"));
        // the word `live` after the point ( a point may be called so itself )
        var at = words.FindLastIndex(w => w.Equals("live", StringComparison.OrdinalIgnoreCase));
        var live = at >= 0 && (kv.ContainsKey("grounds") || words.Count(w => w.ToLowerInvariant() is not ("ch1" or "ch2")) > 1);
        if (live)
            words.RemoveAt(at);
        if (Take("live") is { } side)
            return Live(scope, words, kv, Take, side.ToLowerInvariant());
        if (live)
            return Live(scope, words, kv, Take, "ch1");
        var from = Take("name") ?? Take("file");
        var wait = Take("wait") is { } w ? Units.Parse(w, 's', "wait") : (double?)null;
        var takes = Take("n") is { } n ? (int)Units.Parse(n, 'n', "n") : 1;
        if (takes is < 1 or > 30)
            throw new ScopeException($"gc: n={takes}", "1..30 takes");
        var terms = TermsOf(Take);
        var grounds = Take("grounds");
        var points = Named("gc", words, Take);
        Unknown(kv, "gc");
        var two = scope.Absent == null && scope.Profile.Inputs.Length > 1;
        var samples = points.Select(p => (p.Channel, Sample: Point(p.Name, two))).ToList();
        foreach (var (channel, s) in samples)
            if (points.Count > 1 && s.Channel != channel)
                throw new ScopeException($"gc: {s.Name} was recorded on {s.Channel}", $"put its probe on {s.Channel}: gc {s.Name} {s.Channel}");
        if (from == null && samples.SelectMany(x => new[] { x.Sample.Channel, x.Sample.Sync, x.Sample.Start.Split(' ')[0] }).Where(IsAnalogInput).Distinct().Count() > 1)
            GroundsAgreed(grounds);

        var result = new StringBuilder();
        var verdicts = new List<string>();
        // points recorded together are taken together
        foreach (var together in samples.GroupBy(x => x.Sample.Group + " " + x.Sample.Start + " " + x.Sample.Length))
        {
            var group = together.Select(x => x.Sample).ToList();
            var (here, fine) = from != null ? ([scope.Load(from)], []) : TakeHere(scope, group, takes, wait, result);
            // nothing on a point may be the tip that did not touch: a second take is made without being asked
            if (from == null && takes == 1 && together.First().Sample.Start.Length == 0 && group.Any(s => Dead(s, here[0])))
            {
                using var again = Busy.Step("nothing on the point: a second take");
                Busy.Sleep(1000);
                var (more, moreFine) = TakeHere(scope, group, 1, wait, result);
                here.AddRange(more);
                fine.AddRange(moreFine);
            }

            foreach (var s in group)
            {
                var good = s.Load();
                if (good.Count == 0)
                    throw new ScopeException($"gc: {s.Name} has no takes", $"gr {s.Name} new=yes");
                var ripple = s.LoadRipple();
                var mine = here.Select(c => Only(c, s.Channel, s.Start, s.Sync)).ToList();
                var mineFine = fine.Select(c => Only(c, s.Channel, "", "")).ToList();
                var judged = mine.Select((c, i) => Judge(s, good, ripple, c, i < mineFine.Count ? mineFine[i] : null, terms)).ToList();
                var worst = Worst(judged);
                var j = judged[worst];
                if (judged.Count > 1 && j.Found.Count > 0 && judged.Count(x => x.Found.Count > 0) is var times && times < judged.Count)
                    j.Found = [.. j.Found.Select(d => d with { Text = $"{d.Text} [ in {times} of {judged.Count} takes: comes and goes ]" })];
                else if (from == null && judged.Count > 1 && judged.All(x => x.Found.Any(d => d.Rank == 100)))
                    j.Found = [.. j.Found.Select(d => d.Rank != 100 ? d : d with { Text = $"{d.Text} [ in {judged.Count} takes a second apart; if the tip may not have touched: have it held on the point, gc {s.Name} again ]" })];

                Outcome.Of(s.Name, j).Save(s.Folder, Unit);
                Keep(s, mine[worst], worst < mineFine.Count ? mineFine[worst] : null);
                if (from == null)
                    scope.Save("gc-" + Safe(s.Name, "point"), here[worst]);
                verdicts.Add(j.Verdict);
                Tell(result, s.Name, s.Channel, j, $"vs {good.Count} good take{(good.Count > 1 ? "s" : "")} of {SetName}" + (s.Start.Length > 0 ? $", times from {s.Start}" : ""), good[0],
                    mine.Count, s.Start.Length > 0 ? $"switch off and on, gc {s.Name} again" : $"gc {s.Name} n=20, moving the harness or warming the board");
            }
        }

        // one next step: the next point, else the picture for the person
        if (verdicts.Any(v => v != "SAME") && Next(samples.Select(x => x.Sample.Name)) is { } next)
            result.Append(next).Append('\n');
        else if (verdicts.Contains("DIFFERS"))
            result.Append($"next: gp {points[0].Name} ( the two drawn over each other, to show the person ); gb\n");
        Console.Write(result);
        return verdicts.All(v => v == "SAME") ? 0 : 2;
    }

    static bool IsAnalogInput(string word) => word is "ch1" or "ch2";

    // of several takes: a difference counts wherever it shows, a doubt where no take differs
    static int Worst(List<Judged> judged) => Enumerable.Range(0, judged.Count)
        .OrderByDescending(i => judged[i].Verdict switch { "DIFFERS" => 2, "INCONCLUSIVE" => 1, _ => 0 })
        .ThenByDescending(i => judged[i].Found.Count > 0 ? judged[i].Found[0].Rank * 1000 + judged[i].Found[0].Strength : 0)
        .First();

    static void Keep(Sample s, Capture here, Capture? fine)
    {
        Directory.CreateDirectory(s.Folder);
        var name = Path.Combine(s.Folder, $"test-{Safe(Unit, "unit")}");
        FullRecord.Write(name + ".smp", here);
        if (fine != null)
            FullRecord.Write(name + ".ac.smp", fine);
    }

    // the takes of the one under test, with the settings of the sample
    static (List<Capture> Here, List<Capture> Fine) TakeHere(Scope scope, List<Sample> group, int takes, double? wait, StringBuilder told)
    {
        if (scope.Absent is { } none)
            throw none;
        var first = group[0];
        var one = group.Any(s => s.Channel == "ch1" || s.Sync == "ch1") || first.Start.StartsWith("ch1", StringComparison.Ordinal);
        var two = group.Any(s => s.Channel == "ch2" || s.Sync == "ch2") || first.Start.StartsWith("ch2", StringComparison.Ordinal);
        if (two && scope.Profile.Inputs.Length < 2)
            throw new ScopeException($"gc: {first.Name} was recorded on two inputs and {scope.Profile.Instrument} has one", "record it here: gr with one input");
        var samples = first.Samples > 0 ? first.Samples : 1_000_000;
        var here = new List<Capture>();
        var fine = new List<Capture>();
        using var held = Held.On(scope);
        if (first.Settings.Count > 0)
            held.Apply(first.Settings);
        else
            // a sample taken in from a file: the windows and the length are what it shows
            held.Quietly(() =>
            {
                held.Try(new Setup { Trigger = "auto" }, "trig=");
                foreach (var s in group)
                    if (scope.Profile.Ranges && s.Load() is [var c, ..] && c.Channels.Find(x => x.Name.Equals(s.Channel, StringComparison.OrdinalIgnoreCase)) is { } held1)
                        scope.Cover(s.Channel, held1.Low, held1.High);
            });
        for (var i = 0; i < takes; i++)
        {
            Busy.Halt();
            using var step = Busy.Step(first.Start.Length > 0
                ? $"setting up take {i + 1} of {takes}: switch it on only when `armed` is said"
                : $"take {i + 1} of {takes} of the one under test");
            try
            {
                var c = held.Take(one, two, first.Length, samples, first.Start, wait);
                if (i == 0 && first.Start.Length == 0 && Widen(scope, held, group, c))
                    c = held.Take(one, two, first.Length, samples, "", wait);
                here.Add(c);
            }
            catch (ScopeException e) when (first.Start.Length > 0 && e.Message.StartsWith("no start", StringComparison.Ordinal))
            {
                // no start is an answer: what stands on the inputs is taken, and the comparison says it
                told.Append($"( {e.Message}. Switched on before `armed` was said? then send it again )\n");
                using var still = Busy.Step("no start came: taking what is there");
                here.Add(held.Take(one, two, first.Length, samples, "", wait));
                break;
            }
        }
        var windows = group.Where(s => s.Ripple > 0).ToDictionary(s => s.Channel, s => s.Ripple);
        if (windows.Count > 0 && first.Start.Length == 0 && CanRipple(scope))
            fine = held.Ripple(one, two, first.Length, samples, windows, takes, wait);
        return (here, fine);
    }

    // the good one has a voltage here and this take has none
    static bool Dead(Sample s, Capture here)
    {
        if (s.Load() is not [var good, ..])
            return false;
        var theirs = Shape.Of(good, s.Channel, 0, int.MaxValue);
        var mine = Shape.Of(Only(here, s.Channel, s.Start, s.Sync), s.Channel, 0, int.MaxValue);
        var volts = Math.Max(Math.Abs(theirs.Low), Math.Abs(theirs.High));
        return volts > 0.3 && Math.Max(Math.Abs(mine.Low), Math.Abs(mine.High)) < Math.Max(3 * mine.Code, 0.1 * volts);
    }

    // where the one under test leaves the window the sample was taken in, the window is opened: what it reaches is told
    static bool Widen(Scope scope, Held held, List<Sample> group, Capture here)
    {
        if (!scope.Profile.Ranges)
            return false;
        var wider = false;
        foreach (var s in group)
        {
            var good = s.Load();
            if (good.Count == 0)
                continue;
            var mine = Shape.Of(here, s.Channel, 0, int.MaxValue);
            var theirs = Shape.Of(good[0], s.Channel, 0, int.MaxValue);
            if (!mine.Cut || theirs.Cut)
                continue;
            var size = Math.Max(Math.Max(Math.Abs(theirs.Min), Math.Abs(theirs.Max)), 1);
            held.Quietly(() => scope.Cover(s.Channel, Math.Min(0, theirs.Min) - 2 * size, Math.Max(0, theirs.Max) + 2 * size));
            wider = true;
        }
        return wider;
    }

    // the verdict first, then what it stands on
    // again: the line that watches longer, for what comes and goes
    static void Tell(StringBuilder text, string name, string channel, Judged j, string against, Capture good, int takes, string again)
    {
        var verdict = j.Verdict;
        text.Append($"{verdict} {name} ({channel}) {against}");
        if (verdict == "SAME")
            text.Append($" ( {Units.Si(good.Seconds, "s", 3)}, {Units.Si(good.Count, "", 3)} points at {Units.Si(good.Rate, "S/s", 3)} )");
        text.Append('\n');
        if (verdict == "DIFFERS")
        {
            Lines(text, j.Found, name);
            var names = j.Found.Select(d => d.Text).ToList();
            var unchanged = j.Compared.Select(c => c.Split(' ')[0]).Distinct().Where(n => !names.Any(t => t.StartsWith(n.Split('-')[0], StringComparison.Ordinal))).ToList();
            if (unchanged.Count > 0)
                text.Append($"unchanged: {string.Join(", ", unchanged)}\n");
            foreach (var speed in j.NotJudged.Where(n => n.StartsWith("speed ", StringComparison.Ordinal)))
                text.Append($"{speed}\n");
            if (j.Found.All(d => d.Rank is 78 or 60 or 56))
                text.Append("note: if the frequency follows a speed that is not the board's ( fan, engine ): speed=any\n");
            foreach (var doubt in j.Doubts)
                text.Append($"note: {doubt.Why} -> {doubt.Fix}\n");
            return;
        }
        if (verdict == "INCONCLUSIVE")
        {
            foreach (var doubt in j.Doubts.OrderByDescending(d => d.Untrusted))
                text.Append($"why: {doubt.Why} -> {doubt.Fix}\n");
            if (j.Found.Count > 0)
            {
                text.Append("seen, not to be trusted until that is settled:\n");
                Lines(text, j.Found, name);
            }
        }
        if (j.Compared.Count > 0)
            text.Append($"compared good|here: {string.Join("; ", j.Compared)}\n");
        if (j.NotJudged.Count > 0)
            text.Append($"not judged: {string.Join("; ", j.NotJudged)}\n");
        if (verdict == "SAME")
            text.Append($"{Units.Si(takes * good.Seconds, "s", 3)} seen: a fault that comes and goes less often is not excluded -> {again}\n");
    }

    static void Lines(StringBuilder text, List<Difference> found, string point)
    {
        foreach (var (d, i) in found.Take(5).Select((d, i) => (d, i)))
            text.Append($"{i + 1} {d.Text}; {d.Sure}\n");
        if (found.Count > 5)
            text.Append($"+{found.Count - 5} more: gb {point}\n");
    }

    // the point to probe next: one of the set not compared yet on this unit, first of them in the order of recording
    static string? Next(IEnumerable<string> done)
    {
        var skip = done.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var open = Points().Where(p => !skip.Contains(p.Name) && Outcome.Read(p, Unit) == null).ToList();
        return open.Count == 0 ? null : $"next: gc {open[0].Name} ( recorded, not compared yet; {open.Count} such )";
    }

    // ------------------------------------------------------------------------------------------- what a sample holds

    static string Summary(Sample s, List<Capture> good)
    {
        var shape = Shape.Of(good[0], s.Channel, 0, int.MaxValue);
        var text = shape.ToString();
        if (s.Start.Length > 0 && Began(good[0], s.Start) is { } began)
        {
            var last = Shape.Of(good[0], s.Channel, (int)((began + 0.6 * (good[0].Seconds - began)) * good[0].Rate), int.MaxValue);
            text = $"after the start {last}";
            var (low, high) = (shape.Low, shape.High);
            if (high - low > Math.Max(10 * shape.Code, 0.3) && Crosses(good[0], s.Channel, began, (low + high) / 2, 0.15 * (high - low)) is { Count: > 0 and <= 8 } moves)
                text += ", " + string.Join(", ", moves.Take(3).Select(m => $"{(m.Up ? "high" : "low")} at {Time(m.At)}"));
        }
        if (s.LoadRipple() is [var fine, ..])
            text = $"{Units.Volts(shape.Level)}, ripple {Units.Volts(Shape.Of(fine, s.Channel, 0, int.MaxValue).Swing)}pp";
        if (s.Sync.Length > 0)
        {
            var sync = s.Sync == "self" ? s.Channel : s.Sync;
            var gap = Gap(Rising(good[0][sync]));
            var starts = Boundaries(good[0][sync], gap);
            if (starts.Count > 1)
                text += $"; cycle of {Units.Fixed(60 * good[0].Rate / ((starts[^1] - starts[0]) / (starts.Count - 1)), 0)}/min";
        }
        if (s.Bus.Length > 0)
        {
            var bus = s.Bus.Split(' ')[0];
            var messages = Messages(good[0], s.Bus, 0);
            text += $"; {Codes.Of(bus)}: {messages.Count} messages" + (Addressed.Contains(bus) ? $" ( {string.Join(' ', messages.Select(m => m.Kind).Distinct().Take(8))} )" : "");
        }
        return text;
    }

    // what will keep a comparison from telling, said while the good one is still on the bench
    static List<string> Warnings(Sample s, List<Capture> good)
    {
        if (s.Ground)
            return [];
        var j = new Judged();
        Doubts(j, s, good, good[^1], new Terms());
        var warnings = j.Doubts.Where(d => !d.Why.StartsWith("one good take", StringComparison.Ordinal)).Select(d => $"{d.Why} -> {d.Fix}").ToList();
        if (s.Start.Length == 0 && good.Count > 1)
        {
            var first = Shape.Of(good[0], s.Channel, 0, int.MaxValue);
            foreach (var c in good.Skip(1))
            {
                var apart = new Judged();
                Steady(apart, [first], Shape.Of(c, s.Channel, 0, int.MaxValue), new Terms(), timing: s.Sync.Length == 0 && s.Bus.Length == 0, shape: false);
                if (apart.Found.FirstOrDefault(d => d.Rank >= 70 && d.Strength >= 2) is not { } differs)
                    continue;
                warnings.Add($"the takes differ among themselves ( {differs.Text.Replace("good", "first").Replace("here", "later")} ): a probe that slipped ( new=yes ), " +
                             "or something that happens once - record that from a start: start=ch2 on a power or reset line");
                break;
            }
        }
        if (s.Bus.Length > 0 && good.All(c => Messages(c, s.Bus, 0).Count == 0))
            warnings.Add($"the {Codes.Of(s.Bus.Split(' ')[0])} decoder reads no message of {s.Channel}: the bus is not compared ( h {Codes.Of(s.Bus.Split(' ')[0])}; new=yes )");
        if (s.Start.Length > 0 && good.Any(c => Began(c, s.Start) == null))
            warnings.Add($"the start {s.Start} is not in the record: level= or edge= other, new=yes");
        return warnings;
    }

    // ------------------------------------------------------------------------------------------- gb

    static int Sets(List<string> words, Func<string, string?> Take, Dictionary<string, string> kv)
    {
        if (Take("unit") is { Length: > 0 } unit)
            Choose("unit.txt", Safe(unit, "unit"));
        var (export, import) = (Take("export"), Take("import"));
        Unknown(kv, "gb");
        if (import != null)
        {
            Console.WriteLine(Import(import));
            return 0;
        }
        if (words is ["list"])
        {
            var folders = Directory.Exists(Root) ? Directory.GetDirectories(Root) : [];
            Console.WriteLine(folders.Length == 0 ? "no sets yet: gb NAME, then gr POINT on the good one" : string.Join('\n', folders.Select(f =>
            {
                var set = Path.GetFileName(f);
                var points = Points(set);
                return $"{set}{(set == SetName ? " (current)" : "")}: " + (points.Count == 0 ? "no points" : string.Join(' ', points.Select(p => p.Name)));
            })));
            return 0;
        }
        if (words.Count > 2)
            throw new ScopeException("gb: not understood", "gb [SET] [unit=ID] | gb list | gb POINT | gb export=FILE.zip | gb import=FILE.zip");
        var point = null as Sample;
        if (words.Count == 1)
        {
            point = Sample.Read(PointFolder(words[0]));
            if (point == null)
            {
                Choose("current.txt", Safe(words[0], "set"));
                Directory.CreateDirectory(SetFolder);
            }
        }
        if (export != null)
        {
            Console.WriteLine(Export(export));
            return 0;
        }
        return point != null ? Told(point) : Board();
    }

    static int Told(Sample point)
    {
        var o = Outcome.Read(point, Unit);
        var good = point.Load();
        var text = new StringBuilder($"{point.Name} of {SetName}: {point.Channel}, {good.Count} take{(good.Count == 1 ? "" : "s")} of {Units.Si(point.Length, "s", 3)}" +
                                     (point.Start.Length > 0 ? $" from {point.Start}" : "") + (point.Note.Length > 0 ? $", {point.Note}" : "") + $"\ngood: {Summary(point, good)}\n");
        foreach (var file in point.Takes)
        {
            var about = Path.ChangeExtension(file, ".txt");
            if (File.Exists(about))
                text.Append($"  {Path.GetFileNameWithoutExtension(file)}: {string.Join(", ", File.ReadAllLines(about).Select(l => l[(l.IndexOf(' ') + 1)..]))}\n");
        }
        if (o == null)
            text.Append($"{Unit}: not compared yet\n");
        else
        {
            text.Append($"{Unit}: {o.Verdict} at {o.When}\n");
            foreach (var (d, i) in o.Found.Select((d, i) => (d, i)))
                text.Append($"{i + 1} {d.Text}; {d.Sure}\n");
            foreach (var d in o.Doubts)
                text.Append($"why: {d.Why} -> {d.Fix}\n");
            if (o.Compared.Count > 0)
                text.Append($"compared good|here: {string.Join("; ", o.Compared)}\n");
            if (o.NotJudged.Count > 0)
                text.Append($"not judged: {string.Join("; ", o.NotJudged)}\n");
        }
        Console.Write(text);
        return o == null || o.Verdict == "SAME" ? 0 : 2;
    }

    static int Board()
    {
        var all = Points();
        if (all.Count == 0)
        {
            Console.WriteLine($"set {SetName}: no points yet. On the good one: gr TP1 ( a point a command, named as on the photos )");
            return 0;
        }
        var results = all.Select(p => (Point: p, Result: Outcome.Read(p, Unit))).ToList();
        var bad = results.Where(r => r.Result?.Verdict == "DIFFERS").OrderByDescending(r => r.Result!.Found.Count > 0 ? r.Result.Found[0].Rank : 0).ToList();
        var same = results.Where(r => r.Result?.Verdict == "SAME").Select(r => r.Point.Name).ToList();
        var unsure = results.Where(r => r.Result?.Verdict == "INCONCLUSIVE").ToList();
        var open = results.Where(r => r.Result == null).Select(r => r.Point.Name).ToList();
        var verdict = bad.Count > 0 ? "DIFFERS" : unsure.Count > 0 ? "INCONCLUSIVE" : open.Count > 0 ? "NOT DONE" : "SAME";
        var text = new StringBuilder($"{verdict}: set {SetName}, unit {Unit}: {all.Count} points, {bad.Count} differ, {same.Count} same, {unsure.Count} inconclusive, {open.Count} not compared\n");
        foreach (var (p, o) in bad)
            text.Append($"DIFFERS {p.Name}: {o!.Found[0].Text}; {o.Found[0].Sure}{(o.Found.Count > 1 ? $" ( +{o.Found.Count - 1}: gb {p.Name} )" : "")}\n");
        foreach (var (p, o) in unsure)
            text.Append($"INCONCLUSIVE {p.Name}: {o!.Doubts.OrderByDescending(d => d.Untrusted).Select(d => d.Why + " -> " + d.Fix).FirstOrDefault()}\n");
        if (same.Count > 0)
            text.Append($"same: {string.Join(' ', same)}\n");
        if (open.Count > 0)
            text.Append($"not compared: {string.Join(' ', open)}\n");

        // what parts first points at the cause
        var parted = bad.SelectMany(r => r.Result!.Found.Where(d => d.At != null && r.Point.Start.Length > 0).Select(d => (r.Point, At: d.At!.Value, d.Text))).OrderBy(x => x.At).ToList();
        if (parted.Count > 0)
            text.Append($"first divergence in time: {parted[0].Point.Name} at {Time(parted[0].At)} after {parted[0].Point.Start}: {parted[0].Text}\n");
        var moments = results.Where(r => r.Result != null).SelectMany(r => r.Result!.Moments).DistinctBy(m => m.What).OrderBy(m => m.Good ?? m.Here ?? 0).ToList();
        if (moments.Count > 0)
            text.Append("order after the start ( good | here ): " + string.Join("; ", moments.Select(m =>
                $"{m.What} {(m.Good is { } g ? Time(g) : "never")}|{(m.Here is { } h ? Time(h) : "never")}")) + "\n");
        if (open.Count > 0)
            text.Append($"next: gc {open[0]}\n");
        Console.Write(text);
        return verdict == "SAME" ? 0 : 2;
    }

    // ------------------------------------------------------------------------------------------- gp

    static int Picture(List<string> words, Func<string, string?> Take, Dictionary<string, string> kv)
    {
        if (Take("unit") is { Length: > 0 } unit)
            Choose("unit.txt", Safe(unit, "unit"));
        var from = Take("from") is { } a ? Units.Parse(a, 's', "from") : (double?)null;
        var to = Take("to") is { } b ? Units.Parse(b, 's', "to") : (double?)null;
        Unknown(kv, "gp");
        if (words.Count != 1)
            throw new ScopeException("gp: name the point", "gp TP1 [from=t to=t]");
        var s = Point(words[0]);
        var good = s.Load();
        var path = Path.Combine(s.Folder, $"test-{Safe(Unit, "unit")}.smp");
        var here = File.Exists(path) ? FullRecord.Load(path) : null;
        var at = Outcome.Read(s, Unit)?.Found.FirstOrDefault(d => d.At != null)?.At;
        var told = Draw(s, good, here, from, to, at, Path.Combine(Scope.Folder, $"gp-{Safe(s.Name, "point")}.png"));
        Console.WriteLine(told);
        return 0;
    }

    static string Draw(Sample s, List<Capture> good, Capture? here, double? from, double? to, double? at, string path)
    {
        const int Width = 960, Height = 420, Left = 70, Top = 34, W = Width - Left - 14, H = Height - Top - 34;
        const uint Back = 0x101418, Lines = 0x384048, Good = 0x40C060, Here = 0xFFD21F, Bad = 0xE04040, Ink = 0xE3E7EE;

        // where each take is set against the others: the start event, else the first rise through the middle
        double Aligned(Capture c)
        {
            if (s.Start.Length > 0)
                return Began(c, s.Start) ?? 0;
            var v = c[s.Channel];
            var (min, max) = Measure.Range(v);
            var rises = Measure.Crossings(v, (min + max) / 2.0, Measure.Hysteresis(max - min), 1);
            return rises.Count > 0 ? rises[0] / c.Rate : 0;
        }
        var zero = good.Select(Aligned).ToList();
        var now = here != null ? Aligned(here) : 0;
        var moves = Shape.Of(good[0], s.Channel, 0, int.MaxValue);
        var start = from ?? (s.Start.Length > 0 ? -zero.Append(here != null ? now : zero[0]).Min() : 0);
        var end = to ?? Math.Min(good.Select((c, i) => c.Seconds - zero[i]).Min(), here != null ? here.Seconds - now : double.MaxValue);
        var degrees = false;
        var lengths = good.Select(_ => 0.0).ToList();
        var own = 0.0;
        if (s.Sync.Length > 0 && from == null && to == null)
        {
            // one cycle of each, over its angle: of the one under test the cycle the difference was found in
            var sync = s.Sync == "self" ? s.Channel : s.Sync;
            var gap = Gap(Rising(good[0][sync]));
            (double Zero, double Length) Cycle(Capture c, double? wanted)
            {
                var starts = Boundaries(c[sync], gap);
                if (starts.Count < 2)
                    return (0, c.Seconds);
                var i = wanted is { } t ? Math.Clamp(starts.FindLastIndex(x => x / c.Rate <= t + 1e-9), 0, starts.Count - 2) : 0;
                return (starts[i] / c.Rate, (starts[i + 1] - starts[i]) / c.Rate);
            }
            var theirs = good.Select(c => Cycle(c, null)).ToList();
            (zero, lengths) = ([.. theirs.Select(x => x.Zero)], [.. theirs.Select(x => x.Length)]);
            if (here != null)
                (now, own) = Cycle(here, at);
            (start, end, degrees) = (0, 360, true);
        }
        // a fast periodic signal: some periods of it, else it is a solid band
        else if (s.Start.Length == 0 && from == null && to == null && (moves.Freq ?? (here != null ? Shape.Of(here, s.Channel, 0, int.MaxValue).Freq : null)) is { } f && (end - start) * f > 40)
        {
            var window = 12 / f;
            // around the difference, where it has a place in time
            if (at is { } t && here != null && t - now > window / 2 && t - now < end - window / 2)
                (start, end) = (t - now - window / 2, t - now + window / 2);
            else
                end = start + window;
        }
        if (!(end > start))
            throw new ScopeException("gp: nothing between from and to", $"the take is 0..{Time(good[0].Seconds)}");

        var envelopes = good.Select((c, i) => Envelope(c, s.Channel, zero[i], degrees ? 0 : start, degrees ? lengths[i] : end, W)).ToList();
        var mine = here != null ? Envelope(here, s.Channel, now, degrees ? 0 : start, degrees ? own : end, W) : default;
        var low = envelopes.Min(e => e.Low.Min());
        var high = envelopes.Max(e => e.High.Max());
        if (here != null)
            (low, high) = (Math.Min(low, mine.Low.Min()), Math.Max(high, mine.High.Max()));
        low = Math.Min(low, 0);
        var span = Math.Max(high - low, 0.1f);
        int Y(double v) => Top + H - 1 - (int)Math.Round((v - low + 0.05 * span) / (1.1 * span) * (H - 1));

        var image = new Picture(Width, Height);
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                image.Dot(x, y, Back);
        var parts = 0;
        var tolerance = Math.Max(Math.Max(0.12 * moves.Swing, 4 * moves.Code), 0.08);
        var apart = here != null ? Apart(envelopes, mine, tolerance, s.Start.Length > 0 || degrees ? W / 200 : W / 60) : new bool[W];
        for (var x = 0; x < W; x++)
            if (apart[x])
            {
                if (x == 0 || !apart[x - 1])
                    parts++;
                image.Line(Left + x, Top, Left + x, Top + H - 1, 1, Bad, 0.2);
            }
        var step = Division(1.1 * span / 6);
        for (var v = Math.Ceiling((low - 0.05 * span) / step) * step; v <= high + 0.05 * span; v += step)
        {
            image.Line(Left, Y(v), Left + W - 1, Y(v), 1, Lines);
            image.Text(6, Y(v) - 4, Units.Volts(Math.Abs(v) < step / 1000 ? 0 : v), 1, Ink);
        }
        var across = degrees ? 45 : Division((end - start) / 8);
        for (var t = Math.Ceiling(start / across) * across; t <= end; t += across)
        {
            var x = Left + (int)((t - start) / (end - start) * (W - 1));
            image.Line(x, Top, x, Top + H - 1, 1, Lines);
            image.Text(x - 12, Top + H + 6, degrees ? Units.Fixed(t, 0) : Units.Si(Math.Abs(t) < across / 1000 ? 0 : t, "s", 3), 1, Ink);
        }
        for (var x = 0; x < W; x++)
            image.Line(Left + x, Y(envelopes.Max(e => e.High[x])), Left + x, Y(envelopes.Min(e => e.Low[x])) + 1, 1, Good, 0.75);
        if (here != null)
            for (var x = 0; x < W; x++)
            {
                var (top, bottom) = (mine.High[x], mine.Low[x]);
                if (x > 0)
                    (top, bottom) = (Math.Max(top, mine.Low[x - 1]), Math.Min(bottom, mine.High[x - 1]));
                image.Line(Left + x, Y(top), Left + x, Y(bottom) + 1, 1, Here);
            }
        image.Text(Left, 10, $"{s.Name} {s.Channel}", 2, Ink);
        image.Text(Width - 420, 14, $"green: good ({good.Count})  " + (here != null ? $"yellow: {Unit}  red: apart" : "nothing compared yet"), 1, Ink);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Views.Png(path, image);
        return $"picture: {path} ( green: good, yellow: {(here != null ? Unit : "-")}" + (here != null ? $", red: {parts} stretch{(parts == 1 ? "" : "es")} apart" : $"; gc {s.Name} first to see the one under test") +
               (degrees ? "; one cycle, 0..360°" : $"; {Time(start)}..{Time(end)} from {(s.Start.Length > 0 ? "the start" : "a rising edge")}") + " )";
    }

    static double Division(double least)
    {
        var ten = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(least, 1e-12))));
        return ten * (least / ten <= 1 ? 1 : least / ten <= 2 ? 2 : least / ten <= 5 ? 5 : 10);
    }
}
