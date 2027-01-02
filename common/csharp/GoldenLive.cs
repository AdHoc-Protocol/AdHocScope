// gc POINT live: the good board on one input, the one under test on the other, taken at one instant. No library is
// needed, and what both boards share at that instant ( mains, temperature, a signal that drives both ) does not count.
// The ground clips of the two probes are one conductor: it is done only where the person was told and it is safe.

using System.Text;

namespace AdHocScope;

internal static partial class Golden
{
    /// <summary>The line that goes to the person before a second probe is connected.</summary>
    const string GroundLine = "tell the person, before the second probe goes on: \"The ground clips of the two probes are joined inside the instrument ( and, through " +
                              "the computer, usually to earth ). Clip both to the ground of one and the same supply. Never to two boards on different supplies, never " +
                              "to anything powered by the mains or connected to it: that shorts them through the instrument.\"";

    /// <summary>The line about the grounds, once for a unit under test ( and again after half a day ); else empty.</summary>
    static string Ground()
    {
        if (GroundsTold)
            return "";
        Choose("told-ground.txt", Unit);
        return GroundLine;
    }

    static bool GroundsTold
    {
        get
        {
            var file = Path.Combine(Root, "told-ground.txt");
            return File.Exists(file) && File.ReadAllText(file).Trim() == Unit && DateTime.Now - File.GetLastWriteTime(file) < TimeSpan.FromHours(12);
        }
    }

    /// <summary>Before a command that measures with both probes: the person must have heard that the ground clips are one
    /// before the second one goes on, so the first such line of a unit is refused with what to tell them; grounds=ok says
    /// it was told.</summary>
    internal static void GroundsAgreed(string? grounds)
    {
        if (grounds is "ok")
        {
            Choose("told-ground.txt", Unit);
            return;
        }
        if (grounds is not null)
            throw new ScopeException($"grounds={grounds}", "grounds=ok, once the person has been told");
        if (!GroundsTold)
            throw new ScopeException($"nothing is measured yet: two probes go on, and their ground clips are one wire. {char.ToUpperInvariant(GroundLine[0])}{GroundLine[1..]}",
                "tell them that, then the same command with grounds=ok");
    }

    /// <summary>The person answered a step with a second probe: its page showed them that the ground clips are one.</summary>
    internal static void GroundsSeen() => Choose("told-ground.txt", Unit);

    static int Live(Scope scope, List<string> words, Dictionary<string, string> kv, Func<string, string?> Take, string good)
    {
        if (good is not ("ch1" or "ch2"))
            throw new ScopeException($"gc: live={good}", "live=ch1 or live=ch2: the input of the good one");
        var bad = good == "ch1" ? "ch2" : "ch1";
        var grounds = Take("grounds");
        var wait = Take("wait") is { } w ? Units.Parse(w, 's', "wait") : (double?)null;
        var takes = Take("n") is { } n ? (int)Units.Parse(n, 'n', "n") : 3;
        if (takes is < 1 or > 30)
            throw new ScopeException($"gc: n={takes}", "1..30 takes");
        var length = Take("len") is { } t ? Units.Parse(t, 's', "len") : (double?)null;
        var asked = Take("v") is { } v ? Window("v", v) : ((double, double)?)null;
        var by = Take("by") ?? Environment.UserName;
        var terms = TermsOf(Take);
        var names = words.Where(x => x.ToLowerInvariant() is not ("ch1" or "ch2")).ToList();
        if (names.Count != 1)
            throw new ScopeException("gc live: name the point, both probes on the same one of the two boards", "gc TP1 live grounds=ok");
        Unknown(kv, "gc");
        var name = names[0];
        if (scope.Absent is { } none)
            throw none;
        if (scope.Profile.Inputs.Length < 2)
            throw new ScopeException($"gc live: {scope.Profile.Instrument} has one input", $"gr {name} on the good one, then gc {name} on this one ( the same probe )");
        if (grounds != "ok")
        {
            Choose("told-ground.txt", Unit);
            throw new ScopeException("gc live joins the grounds of the two boards through the instrument: not done without grounds=ok",
                $"{GroundLine} Agreed and safe ( same supply or battery, or both on floating low voltage ): gc {name} live grounds=ok. " +
                $"Not sure: one board at a time - gr {name} on the good one, then gc {name}");
        }

        var have = Find(name);
        var captures = new List<Capture>();
        var fine = new List<Capture>();
        List<string> settings;
        var seconds = length ?? have?.Length ?? 0;
        double ripple = 0;
        using (var held = Held.On(scope))
        {
            held.Quietly(() =>
            {
                held.Try(new Setup { Mode = "both" }, "mode=");
                held.Try(new Setup { Trigger = "auto", Source = good, Edge = "rise" }, "trig=");
                held.Try(new Setup { Coupling1 = "dc", Coupling2 = "dc" }, "coupling=");
                if (asked is { } window)
                {
                    scope.Cover(good, window.Item1, window.Item2);
                    scope.Cover(bad, window.Item1, window.Item2);
                }
                else if (scope.Profile.Ranges)
                {
                    var fitted = Fit(scope, good);
                    scope.Cover(bad, fitted.Low, fitted.High);
                }
            });
            if (seconds <= 0 || have?.Start.Length > 0)
                seconds = length ?? Suited(scope, held, [good]);

            List<Capture> Takes() => [.. Enumerable.Range(0, takes).Select(i =>
            {
                Busy.Halt();
                using var step = Busy.Step($"take {i + 1} of {takes} of both");
                return held.Take(true, true, seconds, 1_000_000, "", wait);
            })];
            captures = Takes();
            var theirs = Shape.Of(captures[0], good, 0, int.MaxValue);
            var mine = Shape.Of(captures[0], bad, 0, int.MaxValue);
            if (scope.Profile.Ranges && asked == null && mine.Cut && !theirs.Cut)
            {
                // the suspect leaves the window of the good one: both inputs get one window that holds the two
                held.Quietly(() =>
                {
                    var own = Fit(scope, bad);
                    var other = Fit(scope, good);
                    scope.Cover(good, Math.Min(own.Low, other.Low), Math.Max(own.High, other.High));
                    scope.Cover(bad, Math.Min(own.Low, other.Low), Math.Max(own.High, other.High));
                });
                captures = Takes();
                theirs = Shape.Of(captures[0], good, 0, int.MaxValue);
            }
            settings = held.Settings();
            if (Rail(theirs) && CanRipple(scope))
            {
                ripple = Math.Round(Math.Max(0.04, 0.8 * theirs.Swing + 2 * theirs.Code + 0.01 * Math.Abs(theirs.Level)), 3);
                fine = held.Ripple(true, true, seconds, 1_000_000, new() { [good] = ripple, [bad] = ripple }, takes, wait);
            }
        }

        // the good input is the sample of this instant, the other one is judged against it under its name
        Capture Of(Capture c, string from)
        {
            var one = Only(c, from, "", "");
            one.Channels = [.. one.Channels.Select(x => x with { Name = good })];
            return one;
        }
        var goods = captures.Select(c => Of(c, good)).ToList();
        var suspects = captures.Select(c => Of(c, bad)).ToList();
        var bus = have?.Bus ?? "";
        if (bus.Length > 0)
            bus = string.Join(' ', bus.Split(' ').Select(x => x.StartsWith("src=", StringComparison.Ordinal) ? "src=" + good : x));
        var sample = new Sample
        {
            Folder = PointFolder(name), Name = name, Channel = good, Length = seconds, Samples = 1_000_000, Ripple = ripple, Bus = bus,
            Sync = bus.Length == 0 && Toothed(goods[0][good], goods[0].Rate) ? "self" : "", AnySpeed = have?.AnySpeed ?? false,
        };
        var goodFine = fine.Select(c => Of(c, good)).ToList();
        var badFine = fine.Select(c => Of(c, bad)).ToList();
        var judged = suspects.Select((c, i) =>
        {
            var j = Judge(sample, goods, goodFine, c, i < badFine.Count ? badFine[i] : null, terms);
            if (sample.Sync.Length == 0 && sample.Bus.Length == 0)
                Trace(j, captures[i], good, bad);
            j.Found = [.. j.Found.OrderByDescending(d => d.Rank).ThenByDescending(d => d.Strength)];
            return j;
        }).ToList();
        var worst = Worst(judged);
        var result = judged[worst];
        if (result.Found.Count > 0 && judged.Count(x => x.Found.Count > 0) is var times && times < judged.Count)
            result.Found = [.. result.Found.Select(d => d with { Text = $"{d.Text} [ in {times} of {judged.Count} takes: comes and goes ]" })];

        var text = new StringBuilder();
        var kept = have == null;
        if (kept)
        {
            // what was measured on the good board serves from now on
            (sample.Group, sample.When, sample.Settings) = (DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", Plain), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Plain), settings);
            (sample.Note, sample.Probe) = ("from a live comparison", scope.Probe(good == "ch2" ? 1 : 0));
            for (var i = 0; i < goods.Count; i++)
                sample.Add(goods[i], i < goodFine.Count ? goodFine[i] : null, scope.Profile.Instrument, by);
            sample.Save();
        }
        // here both are measured again by the same command: what is advised for a sample is said for this one
        result.Doubts = [.. result.Doubts.Select(d => d with
        {
            Fix = d.Fix.Replace($"gr {name} v=", $"gc {name} live grounds=ok v=").Replace($"gr {name} len=", $"gc {name} live grounds=ok len=")
                .Replace($"gr {name} new=yes v=", $"gc {name} live grounds=ok v=").Replace($"gr {name} ch2 new=yes v2=", $"gc {name} live grounds=ok v=")
                .Replace(" new=yes", "")
        })];
        Outcome.Of(name, result).Save(sample.Folder, Unit);
        Keep(sample, suspects[worst], worst < badFine.Count ? badFine[worst] : null);
        var both = "gc-" + Safe(name, "point");
        scope.Save(both, captures[worst]);

        Tell(text, name, bad, result, $"vs {good.ToUpperInvariant()} ( the good one, at the same instant ), {goods.Count} take{(goods.Count > 1 ? "s" : "")}", goods[0],
            goods.Count, $"gc {name} live grounds=ok n=20, moving the harness or warming the board");
        if (kept)
            text.Append($"kept as the sample of {name} in set {SetName} from {good.ToUpperInvariant()} ( if that was not the good board: gr {name} new=yes on it )\n");
        text.Append($"both traces: capture {both} ( mx {bad}-{good} name={both}; pc name={both} )\n");
        Console.Write(text);
        return result.Verdict == "SAME" ? 0 : 2;
    }

    // the shift in samples of b against a over a stretch: where they differ least
    static int Lag(float[] a, float[] b, int from, int to, int most)
    {
        var (best, least) = (0, double.MaxValue);
        var step = Math.Max(1, (to - from) / 4000);
        double Misfit(int lag)
        {
            var (sum, count) = (0.0, 0);
            for (var i = Math.Max(from, -lag); i < to && i + lag < b.Length; i += step, count++)
                sum += Math.Abs(b[i + lag] - a[i]);
            return count == 0 ? double.MaxValue : sum / count;
        }
        var coarse = Math.Max(1, most / 200);
        for (var lag = -most; lag <= most; lag += coarse)
            if (Misfit(lag) is var m && m < least - 1e-12 || m <= least + 1e-12 && Math.Abs(lag) < Math.Abs(best))
                (best, least) = (lag, Math.Min(m, least));
        var centre = best;
        for (var lag = centre - coarse; lag <= centre + coarse; lag++)
            if (Misfit(lag) is var m && m < least - 1e-12)
                (best, least) = (lag, m);
        return best;
    }

    /// <summary>The difference of the two inputs, taken at one instant: where and how large, apart from the edges and
    /// the skew between the two.</summary>
    static void Trace(Judged j, Capture c, string good, string bad)
    {
        var (a, b) = (c[good], c[bad]);
        var trace = $"{bad.ToUpperInvariant()}-{good.ToUpperInvariant()}";
        var n = Math.Min(a.Length, b.Length);
        if (n < 64 || j.Found.Any(d => d.Rank >= 95))
            return;
        var x = Shape.Of(c, good, 0, int.MaxValue);
        var code = Math.Max(x.Code, Shape.Of(c, bad, 0, int.MaxValue).Code);
        // a short pulse on a still line leaves the percentiles alone: its levels tell its size
        var swing = x.Logic ? x.Top - x.Bottom : x.Swing;
        var moving = swing > Math.Max(10 * code, 0.3);
        var lag = 0;
        var slack = 0;
        // a beat of their own has to be found before the two can be laid over each other; what happens once is taken at
        // the instant it happened
        if (moving && x.Freq != null && (!x.Logic || x.Edges >= 4))
        {
            var most = Math.Min(n / 40, 20_000);
            if (x.Freq is > 0 and var f)
                most = Math.Max(1, Math.Min(most, (int)(0.45 * c.Rate / f)));
            var (early, late) = (Lag(a, b, 0, n / 4, most), Lag(a, b, 3 * n / 4, n, most));
            var drift = Math.Abs(late - early);
            var period = x.Freq is > 0 and var g ? c.Rate / g : n / 20.0;
            if (drift > Math.Max(4, 0.08 * period))
            {
                j.NotJudged.Add($"difference {trace} ( the two are not in step, each runs on its own clock: their properties are compared )");
                return;
            }
            (lag, slack) = ((early + late) / 2, drift);
        }
        var threshold = Math.Max(Math.Max(4 * code, moving ? 0.15 * swing : 1.5 * x.Swing + 3 * code), 0.08);
        if (!moving)
            threshold = Math.Max(threshold, 0.03 * Math.Abs(x.Level));
        // the neighbourhood of an edge differs by the skew alone
        var near = new bool[n];
        if (moving)
        {
            var reach = slack + 3 + (int)Math.Ceiling(Math.Max(x.Rise ?? 0, x.Fall ?? 0) * c.Rate);
            var middle = x.Logic ? (x.Bottom + x.Top) / 2 : (x.Low + x.High) / 2;
            for (var i = 1; i < n; i++)
                if (Math.Abs(a[i] - a[i - 1]) > 0.2 * swing || Math.Abs(a[i] - middle) < 0.3 * swing)
                    for (var k = Math.Max(0, i - reach); k <= Math.Min(n - 1, i + reach); k++)
                        near[k] = true;
        }
        var (over, looked, largest, at, run) = (0, 0, 0.0, 0, 0);
        double? first = null;
        for (var i = Math.Max(0, -lag); i < n && i + lag < n; i++)
        {
            if (near[i])
            {
                run = 0;
                continue;
            }
            looked++;
            var d = b[i + lag] - a[i];
            if (Math.Abs(d) <= threshold)
            {
                run = 0;
                continue;
            }
            over++;
            if (++run >= 3)
            {
                first ??= (i - 2) / c.Rate;
                if (Math.Abs(d) > Math.Abs(largest))
                    (largest, at) = (d, i);
            }
        }
        if (looked == 0)
            return;
        if (first is { } when)
            j.Found.Add(new(50, Math.Abs(largest) / threshold, $"{trace} reaches {(largest > 0 ? "+" : "")}{Units.Volts(largest)} at {Time(at / c.Rate)}, beyond ±{Units.Volts(threshold)} for " +
                                                               $"{Units.Fixed(100.0 * over / looked, 1)}% of the time from {Time(when)}" + (lag != 0 ? $" ( skew of {Time(lag / c.Rate)} taken out )" : ""), when));
        else
            j.Compared.Add($"difference {trace} within ±{Units.Volts(threshold)}" + (lag != 0 ? $" ( skew {Time(lag / c.Rate)} )" : ""));
    }
}
