// Car electronics, the engine: the crankshaft wheel ( vk ) and the camshaft against it ( vc ), injectors ( vj ), the
// ignition primary ( vi ) and switched actuators ( vp ). Each takes a source of a capture, finds its own thresholds and
// answers with numbers and a verdict with its reason; the numbers are fields, for a script. Pure.

namespace AdHocScope;

public sealed class CrankResult : Finding
{
    /// <summary>"VR" ( inductive ) or "Hall" ( two levels ).</summary>
    public string Sensor = "";
    /// <summary>The wheel: tooth places of a turn and how many of them are left out. 0: no gap was told apart.</summary>
    public int Teeth, Missing;
    public double Rpm, RpmMin, RpmMax;
    /// <summary>Whole turns from gap to gap, and those whose tooth count is wrong.</summary>
    public int Revolutions, BadRevolutions;
    /// <summary>Teeth lost or added where the wheel has none: dropouts and noise.</summary>
    public int Dropouts, ExtraEdges;
    /// <summary>How uneven the tooth spacing is, percent, the median.</summary>
    public double SpacingPercent;
    /// <summary>Where the signal was not there: seconds from the trigger.</summary>
    public List<(double From, double To)> Lost = [];
}

/// <summary>A cam edge: its crank angle from the first tooth after the gap, 0 .. 720, the spread and how often seen.</summary>
public sealed record CamEdge(bool Rise, double Degrees, double Spread, int Seen);

public sealed class CamResult : Finding
{
    public int Teeth, Missing, Cycles;
    public List<CamEdge> Edges = [];
    /// <summary>Degrees of the crankshaft the cam is late ( positive ) against the reference; null: none given.</summary>
    public double? Shift;
}

public sealed record Injection(double At, double OnTime, double Flyback, double OnVolts, double? Pintle);

public sealed class InjectorResult : Finding
{
    public List<Injection> Pulses = [];
    public double Supply, OnTime, Flyback, OnVolts;
    public double? Rpm, PintleTime;
}

public sealed record Spark(double At, double Dwell, double Peak, double BurnVolts, double BurnTime, int Rings);

public sealed class IgnitionResult : Finding
{
    public List<Spark> Sparks = [];
    public double Supply, Dwell, Peak, BurnVolts, BurnTime;
    public double? Rpm;
}

public sealed class ActuatorResult : Finding
{
    public int Pulses, Missing;
    public double Hz, Duty, DutyMin, DutyMax, Supply, OnVolts, Flyback;
}

public static class Vehicle
{
    static readonly HashSet<string> Names = ["crank", "cam", "injector", "ignition", "actuator"];

    internal static bool Is(string command) => Names.Contains(command);
    internal static IEnumerable<string> Commands => Names;

    internal static (Report Report, Capture Capture) Run(string command, List<string> words, Func<string, string?> take, Func<Capture> capture)
    {
        double? Number(string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;
        int Count(string key, int fallback) => (int)(Number(key, 'n') ?? fallback);
        var named = words.Count == 0 ? take("src") : null;
        var teeth = take("teeth");
        var edge = take("edge")?.ToLowerInvariant();
        var with = command == "injector" ? take("with") : null;
        var c = capture();
        string Source(int index, string fallback) => (index < words.Count ? words[index] : index == 0 ? named ?? fallback : fallback).ToLowerInvariant();

        Finding found = command switch
        {
            "crank" when words.Count > 1 => CrankEnds(c, words[0].ToLowerInvariant(), words[1].ToLowerInvariant(), teeth, edge, Count("limit", 10)),
            "crank" => c.Crank(Source(0, c.Source), teeth, edge, Count("limit", 10)),
            "cam" => c.Cam(take("crank")?.ToLowerInvariant() ?? Source(0, "ch1"), take("cam")?.ToLowerInvariant() ?? Source(1, "ch2"), teeth,
                take("expect"), take("ref") is { } good ? Tool.Kept(good) : null, Number("tol", 'n') ?? 3),
            "injector" when words.Count > 1 || with != null => Injectors(c, words.Count > 0 ? [.. words.Select(w => w.ToLowerInvariant())] : [.. c.Channels.Select(x => x.Name.ToLowerInvariant())],
                with?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? []),
            "injector" => c.Injector(Source(0, c.Source), Count("limit", 8)),
            "ignition" => c.Ignition(Source(0, c.Source), Count("limit", 8)),
            _ => c.Actuator(Source(0, c.Source), take("side")?.ToLowerInvariant(), Count("limit", 8)),
        };
        return (found.Report, c);
    }

    // ------------------------------------------------------------------------------------------- the crankshaft wheel

    // the teeth of a record: where each passes, its place on the wheel counted on over the gaps
    sealed class Wheel
    {
        public required Dsp.Wave W;
        public string Sensor = "";
        public List<double> At = [];
        public List<float> Swing = []; // of an inductive sensor: peak to peak of each tooth
        public List<double> Extra = [];
        public int[] Skipped = []; // per period: teeth places left out in it
        public long[] Place = []; // per tooth: its place, counted on
        public int Teeth, Missing;
        public List<int> Gaps = []; // the periods that are the gap of the wheel
        public List<int> Faults = []; // periods with places left out where the wheel has its teeth
        public List<int> Silences = []; // periods longer than any gap: the signal stopped, the count begins anew
        public int[] Pattern = []; // teeth places from gap to gap, when the wheel has several

        public double Period(int i) => At[i + 1] - At[i];
        public int Periods => At.Count - 1;
    }

    static Wheel Teeth(Capture c, string source, string? teeth, string? edge)
    {
        var w = Dsp.Read(c, source, 100);
        var v = w.V;
        var two = Dsp.TwoLevels(v);
        var q = Dsp.Quantiles(v, 0.001, 0.5, 0.999);
        if (q[2] - q[0] < 0.1)
            throw new ScopeException($"vk: {source} is flat ( {Dsp.V(q[0])}..{Dsp.V(q[2])} ): no teeth", "crank the engine while capturing; check the sensor, its supply and the input range");
        // a supply with its ripple has beats too, and no tooth
        if (q[0] > 5 && q[2] - q[0] < 0.2 * q[1])
            throw new ScopeException($"vk: {source} is a DC level of {Dsp.V(q[1])} with {Dsp.V(q[2] - q[0])} on it: a supply, not a crank sensor", "probe the signal wire of the sensor; a battery is judged by vb or va");
        var wheel = new Wheel { W = w };
        if (Coarse(w) is { } samples)
            throw Unresolved(source, w, samples);
        if (two.Share >= 0.85 && two.High - two.Low > 0.8)
        {
            wheel.Sensor = "Hall / optical";
            var rising = edge != "fall";
            foreach (var e in Dsp.Edges(v, two.Low + 0.3 * (two.High - two.Low), two.Low + 0.7 * (two.High - two.Low)))
                if (e.Rise == rising)
                    wheel.At.Add(e.At);
        }
        else
        {
            wheel.Sensor = "VR ( inductive )";
            Inductive(wheel, q[1], q[2] - q[1]);
        }
        if (wheel.At.Count < 12)
            throw new ScopeException($"vk: only {wheel.At.Count} teeth in this record", "a longer record: two turns at least ( 0.5 s at cranking speed )");
        Merge(wheel);
        var apart = Dsp.Median([.. Enumerable.Range(0, wheel.Periods).Select(wheel.Period)]);
        if (apart < Fewest)
            throw Unresolved(source, w, apart);
        Places(wheel, teeth);
        return wheel;
    }

    const int Fewest = 6; // samples ( or columns ) a tooth that are needed to find and time it

    static ScopeException Unresolved(string source, Dsp.Wave w, double samples) => new(
        $"vk: {source} is too coarse to tell the teeth apart: about {Dsp.F(samples)} {(w.C.Pairs ? "columns" : "samples")} a tooth, {Fewest} are the least ( one every {w.T(1)} ). A longer record does not help, a faster one does",
        $"a single shot held: me both, then vk {source} ( the record memory has it all ); else vk {source} take ( sets the input, records and judges )");

    // teeth narrower than a few columns of a min/max capture: a column then holds both the low and the high level, and
    // the middle of a column ( Wave.V ) is no value the signal ever had. Null: the record carries the signal
    internal static double? Coarse(Dsp.Wave w)
    {
        if (!w.C.Pairs)
            return null;
        var low = Dsp.Quantiles(w.Low, 0.02)[0];
        var high = Dsp.Quantiles(w.High, 0.98)[0];
        var swing = high - low;
        if (swing < 0.5)
            return null;
        var both = 0;
        for (var i = 0; i < w.N; i++)
            if (w.Low[i] < low + 0.25 * swing && w.High[i] > high - 0.25 * swing)
                both++;
        var share = (double)both / w.N;
        return share > 0.34 ? 2 / share : null;
    }

    // an inductive sensor: the tooth is where the signal falls through its middle, armed by a positive half wave whose
    // height follows the speed, for the voltage of such a sensor grows with it
    static void Inductive(Wheel wheel, double middle, double top)
    {
        var v = wheel.W.V;
        var noise = Grain(v);
        var floor = Math.Max(6 * noise, 0.02 * top);
        var recent = new double[9];
        Array.Fill(recent, 0.5 * top);
        var sorted = new double[9];
        var next = 0;
        var level = Math.Max(floor, 0.15 * top);
        double peak = 0, trough = 0, lastPeriod = 0;
        var armed = false;
        for (var i = 1; i < v.Length; i++)
        {
            var x = v[i] - middle;
            if (x < trough)
                trough = x;
            if (!armed)
            {
                if (x >= level)
                {
                    armed = true;
                    peak = x;
                    if (wheel.At.Count > 0)
                        wheel.Swing[^1] -= (float)trough; // the negative half belongs to the tooth before
                    trough = 0;
                }
                // nothing for long: the engine slowed and the voltage with it
                else if (lastPeriod > 0 && i - wheel.At[^1] > 5 * lastPeriod && level > floor)
                {
                    level = Math.Max(floor, level * 0.6);
                    lastPeriod *= 2;
                }
                continue;
            }
            if (x > peak)
                peak = x;
            if (x > 0)
                continue;
            double before = v[i - 1] - middle;
            var at = before > x ? i - 1 + before / (before - x) : i;
            if (wheel.At.Count > 0)
                lastPeriod = at - wheel.At[^1];
            wheel.At.Add(at);
            wheel.Swing.Add((float)peak); // the trough is added when the next half wave begins
            armed = false;
            trough = x;
            recent[next++ % recent.Length] = peak;
            recent.CopyTo(sorted, 0);
            Array.Sort(sorted);
            // low enough that a chipped tooth with a third of the voltage still counts: it is told as weak, not as lost
            level = Math.Max(floor, 0.2 * sorted[sorted.Length / 2]);
        }
        if (wheel.Swing.Count > 0)
            wheel.Swing[^1] -= (float)trough;
    }

    // the noise by second differences: by first differences the slope of a sine of few samples a tooth counts as noise,
    // and the floor over it then hides a weak tooth
    internal static double Grain(float[] v)
    {
        var n = Math.Min(v.Length - 2, 100_000);
        if (n < 2)
            return 0;
        var step = (v.Length - 2) / n;
        var d = new float[n];
        for (var i = 0; i < n; i++)
            d[i] = Math.Abs(v[i * step + 2] - 2 * v[i * step + 1] + v[i * step]);
        Array.Sort(d);
        return d[n / 2] * 0.6054; // 1 / ( 0.6745 * sqrt 6 )
    }

    // the median of the periods around one, without itself
    static double Around(Wheel wheel, int i)
    {
        Span<double> near = stackalloc double[8];
        var n = 0;
        for (var k = Math.Max(0, i - 4); k < Math.Min(wheel.Periods, i + 5) && n < 8; k++)
            if (k != i)
                near[n++] = wheel.Period(k);
        near = near[..n];
        near.Sort();
        return n == 0 ? wheel.Period(i) : near[(n - 1) / 2];
    }

    // two short periods that make one usual period: an edge that is noise
    static void Merge(Wheel wheel)
    {
        for (var i = 0; i + 1 < wheel.Periods; i++)
        {
            var usual = Around(wheel, i);
            double a = wheel.Period(i), b = wheel.Period(i + 1);
            if (a < 0.65 * usual && a + b < 1.3 * usual)
            {
                wheel.Extra.Add(wheel.At[i + 1]);
                wheel.At.RemoveAt(i + 1);
                if (wheel.Swing.Count > i + 1)
                    wheel.Swing.RemoveAt(i + 1);
                i--;
            }
        }
    }

    const int Widest = 12; // no wheel leaves out so many teeth: a longer period is the signal stopping

    // where the places are left out, how many teeth a turn has and which of the long periods is the gap of the wheel
    static void Places(Wheel wheel, string? teeth)
    {
        var n = wheel.Periods;
        wheel.Skipped = new int[n];
        wheel.Place = new long[n + 1];
        var long_ = new List<int>();
        for (var i = 0; i < n; i++)
        {
            var ratio = wheel.Period(i) / Around(wheel, i);
            if (ratio > 1.6)
            {
                wheel.Skipped[i] = (int)Math.Round(ratio) - 1;
                long_.Add(i);
            }
            wheel.Place[i + 1] = wheel.Place[i] + 1 + wheel.Skipped[i];
        }

        int given = 0, out_ = 0;
        if (teeth != null)
        {
            var parts = teeth.Split('-');
            if (parts.Length > 2 || !int.TryParse(parts[0], out given) || given < 3 || parts.Length == 2 && !int.TryParse(parts[1], out out_))
                throw new ScopeException($"vk: bad teeth={teeth}", "the wheel as teeth=60-2, 36-1, 24 ...");
            if (out_ == 0)
            {
                wheel.Teeth = given;
                wheel.Silences = [.. long_.Where(i => wheel.Skipped[i] >= Widest)];
                wheel.Faults = [.. long_.Except(wheel.Silences)];
                return;
            }
        }
        if (long_.Count == 0)
        {
            if (given > 0)
                (wheel.Teeth, wheel.Missing) = (given, out_);
            return;
        }

        // the gap of the wheel: the widest of those that come back after the same count of places
        foreach (var width in long_.Select(i => wheel.Skipped[i]).Where(x => x < Widest || x == out_).Distinct().OrderDescending().ToList())
        {
            if (out_ > 0 && width != out_)
                continue;
            var at = long_.Where(i => wheel.Skipped[i] == width).ToList();
            // only between gaps with nothing longer between them: across a silence the count of places is a guess
            var steps = new List<int>();
            for (var k = 0; k + 1 < at.Count; k++)
                if (!long_.Any(i => i > at[k] && i < at[k + 1] && wheel.Skipped[i] > width))
                    steps.Add((int)(wheel.Place[at[k + 1]] - wheel.Place[at[k]]));
            if (steps.Count == 0)
            {
                // no two in one stretch: it is the gap when nothing of its width is elsewhere and the wheel is told, or it is wide
                if (given > 0 || width >= 2 && at.Count == long_.Count(i => wheel.Skipped[i] >= 2 && wheel.Skipped[i] < Widest))
                {
                    (wheel.Missing, wheel.Teeth, wheel.Gaps) = (width, given, at);
                    break;
                }
                continue;
            }
            var (count, pattern) = Repeating(steps, given);
            if (count < 8)
                continue;
            (wheel.Missing, wheel.Teeth, wheel.Pattern) = (width, count, pattern);
            break;
        }
        if (wheel.Teeth == 0 && given > 0)
            (wheel.Teeth, wheel.Missing) = (given, out_);
        // longer than the gap of the wheel is the signal stopping
        var longest = wheel.Missing > 0 ? wheel.Missing : Widest - 1;
        wheel.Silences = [.. long_.Where(i => wheel.Skipped[i] > longest)];
        if (wheel.Missing > 0 && wheel.Teeth > 0)
            Lock(wheel);
        wheel.Faults = [.. long_.Except(wheel.Gaps).Except(wheel.Silences)];
    }

    // The places counted through a silence are only as good as the speed held: each stretch between silences is set right
    // by its own gap, against the stretch with the most gaps in step. The gaps are those that then fall where the wheel
    // has them: a short dropout as wide as the gap does not.
    static void Lock(Wheel wheel)
    {
        long count = wheel.Teeth;
        var marks = new HashSet<long>();
        var turn = 0L;
        foreach (var step in wheel.Pattern.Length > 0 ? wheel.Pattern : [wheel.Teeth])
        {
            turn += step;
            marks.Add(turn % count);
        }
        var silent = wheel.Silences.ToHashSet();
        var stretch = new int[wheel.Periods + 1]; // of each tooth
        for (var t = 1; t <= wheel.Periods; t++)
            stretch[t] = stretch[t - 1] + (silent.Contains(t - 1) ? 1 : 0);
        var stretches = stretch[^1] + 1;

        var candidates = Enumerable.Range(0, wheel.Periods).Where(i => wheel.Skipped[i] == wheel.Missing).ToList();
        var votes = new (long Phase, int Votes)[stretches];
        foreach (var group in candidates.GroupBy(i => stretch[i]))
        {
            var best = group.SelectMany(a => marks.Select(m => Mod(wheel.Place[a] - m, count))).GroupBy(p => p).MaxBy(g => g.Count())!;
            votes[group.Key] = (best.Key, best.Count());
        }
        var reference = Enumerable.Range(0, stretches).MaxBy(k => votes[k].Votes);
        if (votes[reference].Votes == 0)
        {
            wheel.Gaps = [];
            return;
        }
        var phase = votes[reference].Phase;

        var offset = new long[stretches];
        long Aligned(int k, long neighbour)
        {
            if (votes[k].Votes == 0)
                return neighbour;
            var delta = Mod(phase - votes[k].Phase - neighbour, count);
            if (delta > count / 2)
                delta -= count;
            // one lone gap far from where the speed puts it is more likely a second dropout than a gap
            return votes[k].Votes >= 2 || Math.Abs(delta) <= Math.Max(2, count / 10) ? neighbour + delta : neighbour;
        }
        for (var k = reference + 1; k < stretches; k++)
            offset[k] = Aligned(k, offset[k - 1]);
        for (var k = reference - 1; k >= 0; k--)
            offset[k] = Aligned(k, offset[k + 1]);
        foreach (var i in wheel.Silences) // a silence loses a tooth at least
            while (wheel.Place[i + 1] + offset[stretch[i + 1]] - wheel.Place[i] - offset[stretch[i]] < 2)
                for (var k = stretch[i + 1]; k < stretches; k++)
                    offset[k] += count;
        for (var t = 0; t <= wheel.Periods; t++)
            wheel.Place[t] += offset[stretch[t]];
        foreach (var i in wheel.Silences)
            wheel.Skipped[i] = (int)(wheel.Place[i + 1] - wheel.Place[i] - 1);
        wheel.Gaps = [.. candidates.Where(a => marks.Contains(Mod(wheel.Place[a] - phase, count)))];
    }

    /// <summary>A toothed wheel with teeth left out, as the other analyses must know it: its long periods are no faults.
    /// Gaps in samples of the capture.</summary>
    internal sealed record Toothed(int Teeth, int Missing, List<(double From, double To)> Gaps)
    {
        /// <summary>Whether this stretch of samples holds the middle of a gap of the wheel.</summary>
        public bool Within(double from, double to) => Gaps.Any(g => (g.From + g.To) / 2 is var mid && mid >= from && mid <= to);

        public string Told(string source) =>
            $"{source} is the signal of a {Teeth}-{Missing} toothed wheel ( or a pattern with a regular gap ): its {Gaps.Count} gaps, one a turn, are not faults ( vk {source} judges the teeth )";
    }

    internal static Toothed? Wheeled(Capture c, string source)
    {
        try
        {
            var wheel = Teeth(c, source.ToLowerInvariant(), null, null);
            if (wheel.Missing < 1 || wheel.Teeth < 12 || wheel.Gaps.Count < 2)
                return null;
            double scale = wheel.W.Scale;
            return new Toothed(wheel.Teeth, wheel.Missing, [.. wheel.Gaps.Select(i => (wheel.At[i] * scale, wheel.At[i + 1] * scale))]);
        }
        catch (ScopeException)
        {
            return null;
        }
    }

    static bool Even(Wheel wheel)
    {
        if (wheel.At.Count < 24)
            return false;
        var usual = Dsp.Median([.. Enumerable.Range(0, wheel.Periods).Select(wheel.Period)]);
        return Enumerable.Range(0, wheel.Periods).Count(i => Math.Abs(wheel.Period(i) - usual) <= 0.2 * usual) >= 0.85 * wheel.Periods;
    }

    static long Mod(long a, long m) => (a % m + m) % m;

    // steps between gaps of one width: the shortest repeating pattern that most of them follow, and its sum
    static (int Teeth, int[] Pattern) Repeating(List<int> steps, int given)
    {
        for (var length = 1; length <= 4 && length <= steps.Count; length++)
        {
            var pattern = new int[length];
            for (var k = 0; k < length; k++)
                pattern[k] = steps.Where((_, i) => i % length == k).GroupBy(s => s).OrderByDescending(g => g.Count()).First().Key;
            var fit = steps.Where((s, i) => s == pattern[i % length]).Count();
            if (fit >= 0.7 * steps.Count && (given == 0 || pattern.Sum() == given))
                return (pattern.Sum(), pattern);
        }
        return given > 0 ? (given, [given]) : (0, []);
    }

    /// <summary>The crankshaft sensor: the wheel, the speed, teeth lost or added, uneven and weak teeth.</summary>
    public static CrankResult Crank(this Capture c, string? source = null, string? teeth = null, string? edge = null, int limit = 10)
    {
        source = (source ?? c.Source).ToLowerInvariant();
        var wheel = Teeth(c, source, teeth, edge);
        // a record too short or too broken to show its wheel: what an earlier record of this job showed
        Fact? remembered = null;
        // ( only of a signal that looks like a wheel: many teeth, nearly all alike - a cam or an injector is not one )
        if (teeth == null && (wheel.Teeth == 0 || wheel.Missing > 0 && wheel.Gaps.Count == 0) && Even(wheel) && Facts.Get("wheel") is { } known)
            (wheel, remembered) = (Teeth(c, source, known.Value, edge), known);
        var w = wheel.W;
        var result = new CrankResult { Sensor = wheel.Sensor, Teeth = wheel.Teeth, Missing = wheel.Missing };
        var report = result.Report;
        var n = wheel.Periods;
        string Name() => $"{wheel.Teeth}-{wheel.Missing}";
        report.Line($"{w.Name}: {wheel.Sensor} sensor, {wheel.At.Count} teeth in {Dsp.S(w.Seconds, 3)}" +
                    (wheel.Missing > 0 && wheel.Teeth > 0 ? $", wheel {Name()}{(remembered != null ? $" ( {remembered.Source} )" : teeth == null ? " ( found )" : "")}" : wheel.Teeth > 0 ? $", wheel of {wheel.Teeth}" : "") +
                    (wheel.Pattern.Length > 1 ? $", gaps every {string.Join(", ", wheel.Pattern)} places" : ""));

        var normal = new List<double>(n);
        for (var i = 0; i < n; i++)
            if (wheel.Skipped[i] == 0)
                normal.Add(wheel.Period(i));
        var tooth = Dsp.Median(normal);
        var lost = wheel.Silences.Concat(wheel.Faults).Order().ToList();
        // edges beside a place where the signal stops are part of the same dropout
        var extra = wheel.Extra.Where(x => !wheel.Silences.Any(i => x > wheel.At[i] - 1.5 * tooth && x < wheel.At[i + 1] + 1.5 * tooth)).ToList();
        (result.Dropouts, result.ExtraEdges) = (lost.Count, extra.Count);
        var first = wheel.Gaps.Count > 0 ? wheel.Place[wheel.Gaps[0] + 1] : 0;
        int Number(int i) => wheel.Teeth > 0 ? (int)Mod(wheel.Place[i] - first, wheel.Teeth) + 1 : i + 1;

        // long and short periods by turns and no wheel known: another kind of signal, its long periods are not faults
        if (wheel.Teeth == 0 && wheel.Gaps.Count == 0 && !Even(wheel) && lost.Count > 0.1 * n)
        {
            result.Dropouts = 0;
            report.Inconclusive($"the periods of {w.Name} are of several lengths, turn by turn: that is no toothed crank wheel - a camshaft sensor ( vc with the crank on the other input ), or a wheel to be named by teeth=");
            return result;
        }

        // ---- first what matters most: the places where the signal is not there
        var sameTooth = wheel.Silences.Count == 0 && lost.Count >= 2 && wheel.Teeth > 0 && lost.Select(Number).Distinct().Count() == 1;
        if (lost.Count > 0)
        {
            var worst = lost.MaxBy(wheel.Period);
            var where = w.Place(wheel.At[worst], wheel.At[worst + 1], "teeth lost");
            if (sameTooth)
                report.Problem($"the tooth after tooth {Number(lost[0])} is missing in {lost.Count} turns, always the same one: a broken or very weak tooth of the wheel ( a wire or connector fault would lose teeth anywhere )", where);
            else
            {
                report.Problem($"{lost.Count} dropout{(lost.Count == 1 ? "" : "s")}: the signal stops where the wheel has teeth ( {Dsp.S(lost.Sum(wheel.Period) / w.Rate, 3)} in all ): the sensor, its wire or connector", where);
                foreach (var i in lost.OrderByDescending(wheel.Period).Take(limit).Order())
                    report.Line($"  t={Report.At(w.Time(wheel.At[i]))} {w.T(wheel.Period(i))}, {wheel.Skipped[i]} teeth lost after tooth {Number(i)}");
                if (lost.Count > limit)
                    report.Line($"  ... {lost.Count - limit} shorter ones ( limit= )");
                foreach (var i in lost.Take(12))
                    report.Places.Add(w.Place(wheel.At[i], wheel.At[i + 1], "dropout"));
            }
        }
        var quiet = (wheel.Missing + 3) * tooth;
        if (wheel.At[0] > quiet)
            report.Warning($"no teeth for the first {w.T(wheel.At[0])} of the record: a dropout there, or the engine did not turn yet", w.Place(0, wheel.At[0], "no teeth"));
        if (w.N - wheel.At[^1] > quiet)
            report.Warning($"no teeth for the last {w.T(w.N - wheel.At[^1])} of the record: a dropout there, or the engine stopped", w.Place(wheel.At[^1], w.N - 1, "no teeth"));

        // ---- speed: of each whole turn; where there is none, of the usual tooth
        var turns = new List<double>();
        var wrong = new List<(int From, long Places, int Events)>();
        var badTurns = 0;
        var perTurn = wheel.Pattern.Length > 1 ? wheel.Pattern.Length : 1;
        for (var g = 0; wheel.Teeth > 0 && g + perTurn < wheel.Gaps.Count; g += perTurn)
        {
            int a = wheel.Gaps[g], b = wheel.Gaps[g + perTurn];
            if (wheel.Silences.Any(i => i > a && i < b))
                continue; // told above as a dropout
            var places = wheel.Place[b] - wheel.Place[a];
            if (places == wheel.Teeth)
                turns.Add(60 * w.Rate / (wheel.At[b + 1] - wheel.At[a + 1]));
            var events = b - a;
            var expected = wheel.Teeth - wheel.Missing * perTurn;
            var added = extra.Any(x => x > wheel.At[a + 1] && x < wheel.At[b + 1]);
            if (places != wheel.Teeth || events != expected || added)
            {
                badTurns++;
                if (!added && !wheel.Faults.Any(i => i > a && i < b))
                    wrong.Add((a, places, events));
            }
            result.Revolutions++;
        }
        result.BadRevolutions = badTurns;
        if (turns.Count > 0)
            (result.Rpm, result.RpmMin, result.RpmMax) = (Dsp.Median(turns), turns.Min(), turns.Max());
        else if (wheel.Teeth > 0 && tooth > 0)
            result.Rpm = result.RpmMin = result.RpmMax = 60 * w.Rate / (tooth * wheel.Teeth);
        if (result.Rpm > 0)
            report.Line($"rpm {Dsp.F(result.Rpm, 0)}" + (turns.Count > 1 ? $" ( turns {Dsp.F(result.RpmMin, 0)}..{Dsp.F(result.RpmMax, 0)} )" : "") +
                        $", {result.Revolutions} whole turns from gap to gap{(result.Rpm < 450 ? ": cranking speed" : "")}");
        else
            report.Line($"a tooth each {w.T(tooth)}: rpm is not known without the count of teeth ( teeth=60-2 ) or two gaps in the record");

        // ---- spacing: each tooth against its neighbours, so that the speed swinging with the compressions is not counted
        bool Near(int i) => lost.Any(k => Math.Abs(k - i) <= 2);
        var deviations = new List<(int Period, int Tooth, double Percent)>();
        for (var i = 1; i + 1 < n; i++)
            if (wheel.Skipped[i - 1] == 0 && wheel.Skipped[i] == 0 && wheel.Skipped[i + 1] == 0 && !Near(i))
                deviations.Add((i, Number(i), 100 * (2 * wheel.Period(i) / (wheel.Period(i - 1) + wheel.Period(i + 1)) - 1)));
        result.SpacingPercent = Dsp.Median([.. deviations.Select(d => Math.Abs(d.Percent))]);
        var sample = 100 / Math.Max(1, tooth); // what one sample is of a tooth, percent
        var usual = Math.Max(result.SpacingPercent, sample);
        report.Line($"tooth spacing: even to {Dsp.F(result.SpacingPercent)} % ( median of each against its neighbours; one sample is {Dsp.F(sample)} % )");

        var bad = new HashSet<int>();
        if (wheel.Teeth > 0)
            foreach (var group in deviations.GroupBy(d => d.Tooth).Where(g => g.Count() >= 2))
            {
                var mean = group.Average(d => d.Percent);
                if (Math.Abs(mean) > Math.Max(5, 4 * usual) && group.Count(d => d.Percent * Math.Sign(mean) > 3) >= 0.8 * group.Count())
                    bad.Add(group.Key);
            }
        // a long tooth makes its neighbours look short: the furthest of a row names the place
        var named = bad.Select(t => (Tooth: t, Mean: deviations.Where(d => d.Tooth == t).Average(d => d.Percent)))
            .OrderByDescending(t => Math.Abs(t.Mean)).ToList();
        var told = new List<int>();
        foreach (var (at, mean) in named)
        {
            if (told.Any(t => Math.Abs(t - at) <= 2) || told.Count >= 4)
                continue;
            told.Add(at);
            var i = deviations.First(d => d.Tooth == at).Period;
            report.Problem($"tooth {at} after the gap is {Dsp.F(Math.Abs(mean))} % {(mean > 0 ? "longer" : "shorter")} than its neighbours, every turn: a damaged tooth or a bent or loose wheel",
                w.Place(wheel.At[i], wheel.At[i + 1], $"tooth {at}"));
        }
        var single = deviations.Where(d => Math.Abs(d.Percent) > Math.Max(25, 6 * usual) && !bad.Any(t => Math.Abs(t - d.Tooth) <= 2)).ToList();
        if (single.Count > 0)
            report.Warning($"{single.Count} teeth come far off their time once ( the worst {Dsp.F(single.Max(d => Math.Abs(d.Percent)), 0)} % ): noise on the wire, or the speed jumps",
                w.Place(wheel.At[single[0].Period], wheel.At[single[0].Period + 1], "off time"));

        // ---- the voltage of an inductive sensor, tooth by tooth
        if (wheel.Swing.Count == wheel.At.Count && wheel.Swing.Count > 20)
        {
            var all = wheel.Swing.Select(x => (double)x).ToList();
            var median = Dsp.Median(all);
            var weak = new List<(int Index, double Share)>();
            for (var i = 3; i + 3 < all.Count; i++)
            {
                if (Enumerable.Range(i - 2, 4).Any(k => k < n && wheel.Skipped[k] > 0))
                    continue; // at the gap the voltage is another by right
                var near = Dsp.Median([all[i - 3], all[i - 2], all[i - 1], all[i + 1], all[i + 2], all[i + 3]]);
                if (all[i] < 0.65 * near)
                    weak.Add((i, all[i] / near));
            }
            report.Line($"sensor voltage {Dsp.V(median)} pp ( teeth {Dsp.V(all.Min())}..{Dsp.V(all.Max())} )" + (median < 0.4 ? ": small" : ""));
            // the same tooth weak in turn after turn is the wheel; weak teeth here and there are dirt, gap or speed
            var always = wheel.Teeth > 0 && wheel.Gaps.Count > 0
                ? weak.GroupBy(x => Number(x.Index)).Where(g => g.Count() >= Math.Max(2, 0.8 * result.Revolutions)).OrderBy(g => g.Key).ToList() : [];
            foreach (var group in always.Take(4))
                report.Problem($"tooth {group.Key} after the gap gives only {Dsp.F(100 * group.Average(x => x.Share), 0)} % of the voltage of its neighbours, every turn: a chipped or bent tooth - the wheel, not the sensor or its wiring",
                    w.Place(wheel.At[group.First().Index - 1], wheel.At[group.First().Index + 1], $"weak tooth {group.Key}"));
            if (weak.Count > 0 && always.Count == 0)
                report.Warning($"{weak.Count} teeth give under 65 % of the voltage of their neighbours, the first tooth {Number(weak[0].Index)}: a chipped tooth, a wheel off centre, or iron chips on the sensor",
                    w.Place(wheel.At[weak[0].Index - 1], wheel.At[weak[0].Index + 1], "weak tooth"));
            if (median < 0.4)
                report.Warning("an inductive sensor gives at least some hundred mV at cranking speed: air gap too wide, a shorted winding, or a probe on the wrong wire");
        }

        // ---- the verdict
        if (extra.Count > 0)
        {
            report.Problem($"{extra.Count} extra edges between teeth: interference ( shield, ground, ignition near the wire ) or a chattering sensor",
                new Place(w.Time(extra[0]), Text: "extra edge"));
            foreach (var at in extra.Take(limit))
                report.Line($"  t={Report.At(w.Time(at))} extra edge");
        }
        foreach (var (from, places, events) in wrong.Take(3))
            report.Problem($"a turn with {events} teeth and {places} places, expected {wheel.Teeth - wheel.Missing * perTurn} and {wheel.Teeth}",
                w.Place(wheel.At[from], wheel.At[from + 1], "wrong count"));

        var sure = wheel.Teeth > 0 && (wheel.Missing == 0 || result.Revolutions > 0);
        if (!sure)
            report.Inconclusive(wheel.Teeth == 0
                ? (wheel.Gaps.Count > 0 ? "one gap only: the teeth of a turn are not known" : "no gap of a wheel found: a wheel without one, or a record under a turn") +
                  $" - no verdict on the wheel: vk {w.Name} take, or give teeth=60-2 ( 24 for a wheel without a gap )"
                : $"no whole turn from gap to gap in this record: no verdict on the wheel: vk {w.Name} take, or a record of two turns and more");
        else if (report.Problems == 0)
        {
            report.Ok(result.Revolutions > 0 ? $"{wheel.Teeth - wheel.Missing * perTurn} teeth in every one of {result.Revolutions} turns, no tooth lost or added"
                : "no tooth lost or added in what was recorded");
            report.Seen(w.Seconds, $"vk {w.Name} take wait=60 waits for a dropout; move the harness and the connector meanwhile");
        }
        if (teeth == null && remembered == null && wheel.Missing > 0 && result.Revolutions > 0)
        {
            Facts.Keep("wheel", Name(), $"{w.Name} of {c.Name}");
            Facts.Keep("rpm", Dsp.F(result.Rpm, 0), $"{w.Name} of {c.Name}");
        }

        var other = c.Channels.Select(x => x.Name.ToLowerInvariant()).FirstOrDefault(x => x != w.Name.ToLowerInvariant() && x.StartsWith("ch"));
        var second = w.Name.Equals("ch2", StringComparison.OrdinalIgnoreCase) ? "ch1" : "ch2";
        foreach (var i in lost)
            result.Lost.Add((w.Time(wheel.At[i]), w.Time(wheel.At[i + 1])));
        report.Line(lost.Count > 0 && !sameTooth
            ? $"next: wire or sensor: {second} on the same signal at the sensor's plug ( both ground clips are one: on the engine ground ), then vk {w.Name} {second} take wait=60"
            : $"next: vc crank={w.Name} cam={other ?? (w.Name == "ch2" ? "ch1" : "ch2")} ( cam timing )");
        return result;
    }

    // one signal at two places at the same moment: what is lost on both is lost before both, what is lost on one is lost
    // on the way to it
    static CrankResult CrankEnds(Capture c, string a, string b, string? teeth, string? edge, int limit)
    {
        var names = new[] { a, b };
        var found = new CrankResult?[2];
        var errors = new string[2];
        for (var i = 0; i < 2; i++)
            try
            {
                found[i] = c.Crank(names[i], teeth, edge, limit);
            }
            catch (ScopeException e)
            {
                errors[i] = e.Message;
            }
        if (found[0] == null && found[1] == null)
            throw new ScopeException(errors[0], "vk of one input says more");
        var side = new CrankResult();
        var report = side.Report;
        for (var i = 0; i < 2; i++)
            report.Line(found[i] is { } f
                ? $"{names[i]}: {(f.Missing > 0 && f.Teeth > 0 ? $"wheel {f.Teeth}-{f.Missing}, " : "")}{(f.Rpm > 0 ? $"rpm {Dsp.F(f.Rpm, 0)}, " : "")}{f.Lost.Count} dropout{(f.Lost.Count == 1 ? "" : "s")}" +
                  (f.Lost.Count > 0 ? $" ( {Dsp.S(f.Lost.Sum(x => x.To - x.From), 3)} in all, the first at t={Report.At(f.Lost[0].From)} )" : "")
                : $"{names[i]}: {errors[i].Replace("vk: ", "")}");
        // what each says of the wheel and the signal besides its dropouts
        for (var i = 0; i < 2; i++)
            foreach (var line in found[i]?.Report.ToString().Split('\n') ?? [])
                if (line.StartsWith("PROBLEM: ") && !line.Contains(" dropout"))
                    report.Problem($"{names[i]}: {line[9..]}");
                else if (line.StartsWith("INCONCLUSIVE: "))
                    report.Inconclusive($"{names[i]}: {line[14..]}");
        if (found[0] == null || found[1] == null)
        {
            var (dead, live) = found[0] == null ? (a, b) : (b, a);
            report.Problem($"no teeth on {dead} while {live} has them: the signal is lost between the two points ( wire, connector ), or the {dead} probe does not touch");
            return side;
        }
        // a dropout is the same one on both when they overlap, with a tooth or two to spare
        bool Also(CrankResult other, (double From, double To) gap) => other.Lost.Any(x => x.From < gap.To + 0.005 && x.To > gap.From - 0.005);
        var both = found[0]!.Lost.Count(x => Also(found[1]!, x));
        for (var i = 0; i < 2; i++)
        {
            var alone = found[i]!.Lost.Where(x => !Also(found[1 - i]!, x)).ToList();
            if (alone.Count == 0)
                continue;
            report.Problem($"{alone.Count} dropout{(alone.Count == 1 ? "" : "s")} on {names[i]} only, {names[1 - i]} whole at those moments: lost between the {names[1 - i]} point and the {names[i]} point - " +
                           $"the wire or a connector between them, not the sensor ( if {names[1 - i]} is at the sensor )", new Place(alone[0].From, alone[0].To, Text: "lost on one end"));
            side.Dropouts += alone.Count;
        }
        if (both > 0)
        {
            report.Problem($"{both} dropout{(both == 1 ? "" : "s")} on both at the same moments: it is lost before both points - the sensor, its supply or ground, or the wheel",
                new Place(found[0]!.Lost[0].From, found[0]!.Lost[0].To, Text: "lost on both"));
            side.Dropouts += both;
        }
        if (report.Problems == 0 && report.Unjudged == 0)
        {
            report.Ok("the signal is whole at both places");
            report.Seen(c.Seconds, $"vk {a} {b} take wait=60 waits for a dropout on {a}; move the harness and the connectors meanwhile");
        }
        return side;
    }

    // ------------------------------------------------------------------------------------------- the camshaft

    /// <summary>The edges of the cam sensor in degrees of the crankshaft from the first tooth after the gap, over two turns,
    /// and how they stand against a good engine: a kept capture, or angles given as "rise:78,fall:168".</summary>
    public static CamResult Cam(this Capture c, string crank = "ch1", string cam = "ch2", string? teeth = null, string? expect = null,
        Capture? reference = null, double tolerance = 3)
    {
        (crank, cam) = (crank.ToLowerInvariant(), cam.ToLowerInvariant());
        if (crank == cam)
            throw new ScopeException($"vc: crank and cam are both {crank}", "vc ch1 ch2: the crankshaft sensor and the camshaft sensor on two inputs");
        // what is wrong with the crank signal is told as of this command
        Wheel Crankshaft(string? wheelTold)
        {
            try
            {
                return Teeth(c, crank, wheelTold, null);
            }
            catch (ScopeException e) when (e.Message.StartsWith("vk: "))
            {
                throw new ScopeException("vc: " + e.Message[4..].Replace($"vk {crank} take", "vc take"));
            }
        }
        var wheel = Crankshaft(teeth);
        if (teeth == null && (wheel.Teeth == 0 || wheel.Gaps.Count == 0) && Even(wheel) && Facts.Get("wheel") is { } known)
            wheel = Crankshaft(known.Value);
        if (wheel.Teeth == 0 || wheel.Missing == 0 || wheel.Gaps.Count == 0)
            throw new ScopeException($"vc: the gap of the wheel is not found on {crank}", "vk shows why; record two turns or more, give teeth=60-2");
        var result = new CamResult { Teeth = wheel.Teeth, Missing = wheel.Missing };
        var report = result.Report;
        var w = Dsp.Read(c, cam);
        var two = Dsp.TwoLevels(w.V);
        if (two.High - two.Low < 0.1)
            throw new ScopeException($"vc: {cam} is flat at {Dsp.V(two.Low)}: no cam signal", "check the cam sensor, its supply and the input");
        var edges = two.Share >= 0.85 && two.High - two.Low > 0.8
            ? Dsp.Edges(w.V, two.Low + 0.3 * (two.High - two.Low), two.Low + 0.7 * (two.High - two.Low))
            : InductiveEdges(c, cam);
        if (edges.Count == 0)
            throw new ScopeException($"vc: no edge on {cam}", "a longer record: two turns of the crankshaft at least");

        var turn = 360.0 / wheel.Teeth;
        var origin = wheel.Place[wheel.Gaps[0] + 1];
        var angles = new List<(bool Rise, double Degrees, double At)>();
        var i = 0;
        foreach (var e in edges)
        {
            var at = e.At * w.Scale / wheel.W.Scale; // in samples of the crank
            while (i + 1 < wheel.At.Count && wheel.At[i + 1] <= at)
                i++;
            if (at < wheel.At[0] || i + 1 >= wheel.At.Count || wheel.Silences.Contains(i))
                continue; // inside a dropout of the crank its angle is not known
            var place = wheel.Place[i] + (at - wheel.At[i]) / (wheel.At[i + 1] - wheel.At[i]) * (wheel.Place[i + 1] - wheel.Place[i]);
            angles.Add((e.Rise, ((place - origin) * turn % 720 + 720) % 720, at));
        }
        result.Cycles = (int)((wheel.Place[^1] - wheel.Place[0]) / (2 * wheel.Teeth));
        var turnsHere = (double)(wheel.Place[^1] - wheel.Place[0]) / wheel.Teeth;
        if (turnsHere >= 1 && edges.Count(e => e.Rise || two.Share < 0.85) > 12 * turnsHere)
            throw new ScopeException($"vc: {cam} has {Dsp.F(edges.Count / turnsHere, 0)} edges a turn of the crankshaft: that is no camshaft signal, it looks like the crank signal a second time",
                "vc ch1 ch2 take with the second probe on the signal wire of the camshaft sensor");
        if (angles.Count == 0 || result.Cycles < 1)
            throw new ScopeException("vc: under one engine cycle ( two turns ) with crank and cam both", "a longer record");

        // the two turns of a cycle look alike on the crank: of the two ways to name them, the one with the smaller first angle
        var found = Clusters(angles, 2 * turn);
        var turned = found.Select(e => e with { Degrees = (e.Degrees + 360) % 720 }).ToList();
        result.Edges = [.. (Least(turned) < Least(found) ? turned : found).OrderBy(e => e.Degrees)];
        static double Least(List<CamEdge> e) => e.Where(x => x.Rise).Select(x => x.Degrees).DefaultIfEmpty(e.Min(x => x.Degrees)).Min();

        report.Line($"{cam} against {crank} ( {wheel.Teeth}-{wheel.Missing}, one tooth = {Dsp.F(turn)} deg ), {result.Cycles} engine cycles; degrees from the first tooth after the gap, over 720");
        foreach (var rise in new[] { true, false })
            if (result.Edges.Where(e => e.Rise == rise).ToList() is { Count: > 0 } list)
                report.Line($"  {(rise ? "rise" : "fall")}: " + string.Join(", ", list.Select(e => $"{Dsp.F(e.Degrees)} deg ( +-{Dsp.F(e.Spread)}, {e.Seen}x )")));

        var rare = result.Edges.Where(e => e.Seen < Math.Max(1, result.Cycles - 1) && result.Cycles > 2).ToList();
        if (rare.Count > 0)
            report.Problem($"{rare.Sum(e => e.Seen)} cam edges that do not come every cycle: the cam sensor drops out or picks up noise");
        if (wheel.Silences.Count > 0)
            report.Warning($"the crank signal {crank} drops out {wheel.Silences.Count} times in this record: the angles stand on what is between ( vk {crank} )");
        var unsteady = result.Edges.Except(rare).Where(e => e.Spread > 2).ToList();
        var wild = unsteady.Count > 0 && unsteady.Max(e => e.Spread) > 20;
        if (wild)
            report.Inconclusive($"the cam edges stand up to +-{Dsp.F(unsteady.Max(e => e.Spread), 0)} deg apart from cycle to cycle, more than a chain can: {cam} is not the cam sensor, or {crank} is not the crank - no verdict on the timing");
        else if (unsteady.Count > 0)
            report.Warning($"the cam moves against the crank by up to +-{Dsp.F(unsteady.Max(e => e.Spread))} deg from cycle to cycle: a worn chain or tensioner, or the variable timing hunting");

        List<(bool Rise, double Degrees)>? wanted = null;
        if (reference != null)
        {
            if (Itself(reference, c))
                throw new ScopeException("vc: ref= is the very record being judged", "the kept record of a good engine, or a new record: take");
            var good = reference.Cam(crank, cam, teeth ?? $"{wheel.Teeth}-{wheel.Missing}");
            wanted = [.. good.Edges.Select(e => (e.Rise, e.Degrees))];
        }
        else if (expect != null)
            wanted = [.. expect.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Expected)];
        if (wild)
            return result;
        if (wanted == null)
        {
            report.Line("no reference: judge against the service data, or keep a good engine ( sa cam-good ) and compare: vc ... ref=cam-good");
            return result;
        }

        var best = double.MaxValue;
        double shift = 0;
        foreach (var half in new[] { 0.0, 360 })
        {
            var differences = new List<double>();
            foreach (var (rise, degrees) in wanted)
                if (result.Edges.Where(e => e.Rise == rise).Select(e => Wrap(e.Degrees - degrees - half)).OrderBy(Math.Abs).Cast<double?>().FirstOrDefault() is { } d)
                    differences.Add(d);
            if (differences.Count == 0)
                continue;
            var total = differences.Sum(Math.Abs) / differences.Count;
            if (total < best)
                (best, shift) = (total, Dsp.Median(differences));
        }
        if (best == double.MaxValue)
            throw new ScopeException("vc: the reference has no edge of the kind measured", "expect=rise:78,fall:168");
        result.Shift = shift;
        if (Math.Abs(shift) > tolerance)
            report.Problem($"the cam is {Dsp.F(Math.Abs(shift))} deg {(shift > 0 ? "late" : "early")} ( {Dsp.F(Math.Abs(shift) / turn)} crank teeth ) against the reference: chain stretched or jumped, belt a tooth off, or a moved sensor wheel; with variable timing compare at the same speed");
        else
        {
            report.Ok($"the cam is within {Dsp.F(tolerance)} deg of the reference ( {Dsp.F(shift)} deg )");
            report.Seen(c.Seconds, $"vc {crank} {cam} take again while the harness is moved");
        }
        return result;

        static double Wrap(double d) => d - 720 * Math.Round(d / 720);
        static (bool, double) Expected(string text)
        {
            var colon = text.IndexOf(':');
            var rise = colon < 0 || text[..colon].Trim().ToLowerInvariant() != "fall";
            return (rise, Units.Parse(text[(colon + 1)..], 'n', "expect"));
        }
    }

    // the falling crossings of an inductive cam sensor, as edges
    static List<Dsp.Edge> InductiveEdges(Capture c, string source)
    {
        var w = Dsp.Read(c, source);
        var q = Dsp.Quantiles(w.V, 0.001, 0.5, 0.999);
        var wheel = new Wheel { W = w };
        Inductive(wheel, q[1], q[2] - q[1]);
        return [.. wheel.At.Select(at => new Dsp.Edge(at, false))];
    }

    // edges of one kind at about one angle: their mean and how far they stray
    static List<CamEdge> Clusters(List<(bool Rise, double Degrees, double At)> angles, double reach)
    {
        reach = Math.Max(reach, 15);
        var found = new List<CamEdge>();
        foreach (var rise in new[] { true, false })
        {
            var sorted = angles.Where(a => a.Rise == rise).Select(a => a.Degrees).Order().ToList();
            if (sorted.Count == 0)
                continue;
            // begin after the widest hole of the circle, so that no group lies over its end
            var start = 0;
            var widest = sorted[0] + 720 - sorted[^1];
            for (var k = 1; k < sorted.Count; k++)
                if (sorted[k] - sorted[k - 1] > widest)
                    (widest, start) = (sorted[k] - sorted[k - 1], k);
            var group = new List<double>();
            for (var k = 0; k <= sorted.Count; k++)
            {
                var value = k < sorted.Count ? sorted[(start + k) % sorted.Count] + (start + k >= sorted.Count ? 720 : 0) : double.MaxValue;
                if (group.Count > 0 && value - group[^1] > reach)
                {
                    var mean = group.Average();
                    found.Add(new CamEdge(rise, (mean % 720 + 720) % 720, group.Max(x => Math.Abs(x - mean)), group.Count));
                    group.Clear();
                }
                group.Add(value);
            }
        }
        return found;
    }

    // ------------------------------------------------------------------------------------------- injectors

    /// <summary>The voltage at an injector switched to ground: on time, the kick at switching off, the voltage left while
    /// on, and the closing of the needle.</summary>
    public static InjectorResult Injector(this Capture c, string? source = null, int limit = 8)
    {
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 100);
        var v = w.V;
        var q = Dsp.Quantiles(v, 0.001, 0.6, 0.999);
        var result = new InjectorResult { Supply = q[1] };
        var report = result.Report;
        var supply = q[1];
        if (supply < 5)
        {
            var low = q[2] < 5;
            throw new ScopeException($"vj: {w.Name} rests at {Dsp.V(supply)}{(low ? "" : $" and rises to {Dsp.V(q[2])}")}: not the switched wire of an injector",
                low ? "probe the ECU side of the injector, ignition on: it rests at battery voltage ( range 0..100 V, x10 probe )" : "for a driver that switches the supply side use vp side=high");
        }

        var edges = Dsp.Edges(v, 0.3 * supply, 0.6 * supply);
        // the stretches held low; short breaks are the current being chopped to hold the needle
        var on = new List<(double From, double To, int Chops)>();
        var merge = 0.0004 * w.Rate;
        for (var k = 0; k < edges.Count; k++)
        {
            if (edges[k].Rise || k + 1 >= edges.Count)
                continue;
            double from = edges[k].At, to = edges[k + 1].At;
            if (on.Count > 0 && from - on[^1].To < merge)
                on[^1] = (on[^1].From, to, on[^1].Chops + 1);
            else
                on.Add((from, to, 0));
        }
        on = [.. on.Where(p => p.To - p.From > 0.0002 * w.Rate)];
        if (1 / w.Rate > 0.0005)
        {
            report.Line($"{w.Name}: rests at {Dsp.V(supply)}, one sample every {w.T(1)}");
            report.Inconclusive($"an injector is open for some milliseconds: too coarse to judge: vj {w.Name} take");
            return result;
        }
        if (on.Count == 0 && w.Seconds < 0.3)
        {
            report.Line($"{w.Name}: rests at {Dsp.V(supply)}, lowest {Dsp.V(q[0])}");
            report.Inconclusive($"no injection in {Dsp.S(w.Seconds, 2)}, too short to say that there is none: vj {w.Name} take ( while the engine turns )");
            return result;
        }
        if (on.Count == 0)
        {
            report.Line($"{w.Name}: rests at {Dsp.V(supply)}, lowest {Dsp.V(q[0])}");
            return Fail("no injection pulse: the ECU does not switch it ( no crank or cam signal, immobiliser ), or the record is too short ( crank while capturing )");
        }
        InjectorResult Fail(string what)
        {
            report.Problem(what);
            return result;
        }

        var noise = Dsp.Noise(v);
        foreach (var (from, to, _) in on)
        {
            var off = (int)Math.Ceiling(to);
            var peak = double.MinValue;
            var peakAt = off;
            for (var i = Math.Max(0, off - 2); i < Math.Min(v.Length, off + (int)(0.0015 * w.Rate)); i++)
                if (w.High[i] > peak)
                    (peak, peakAt) = (w.High[i], i);
            var inside = new List<double>();
            int a = (int)(from + 0.15 * (to - from)), b = (int)(to - 0.15 * (to - from));
            for (var i = a; i < b; i += Math.Max(1, (b - a) / 200))
                inside.Add(v[i]);
            var next = on.FirstOrDefault(p => p.From > to).From;
            var end = (int)Math.Min(v.Length - 1, Math.Min(off + 0.005 * w.Rate, next > 0 ? next : double.MaxValue));
            var pintle = Pintle(w, peakAt, end, supply, peak, noise);
            result.Pulses.Add(new Injection(w.Time(from), (to - from) / w.Rate, peak, Dsp.Median(inside), pintle is { } at ? (at - to) / w.Rate : null));
        }

        var pulses = result.Pulses;
        result.OnTime = Dsp.Median([.. pulses.Select(p => p.OnTime)]);
        result.Flyback = Dsp.Median([.. pulses.Select(p => p.Flyback)]);
        result.OnVolts = Dsp.Median([.. pulses.Select(p => p.OnVolts)]);
        var pintles = pulses.Where(p => p.Pintle is > 0).Select(p => p.Pintle!.Value).ToList();
        result.PintleTime = pintles.Count * 2 > pulses.Count ? Dsp.Median(pintles) : null;
        var spacing = on.Zip(on.Skip(1), (x, y) => (y.From - x.From) / w.Rate).ToList();
        var period = Dsp.Median(spacing);
        if (period > 0.01)
            result.Rpm = 120 / period;

        report.Line($"{w.Name}: {pulses.Count} injections, supply {Dsp.V(supply)}" + (on.Any(p => p.Chops > 2) ? ", peak and hold driver ( the current is chopped )" : ""));
        report.Line($"on time {Dsp.S(result.OnTime, 3)}" + (pulses.Count > 1 ? $" ( {Dsp.S(pulses.Min(p => p.OnTime), 3)}..{Dsp.S(pulses.Max(p => p.OnTime), 3)} )" : "") +
                    (spacing.Count > 0 ? $", every {Dsp.S(period, 3)}" + (result.Rpm is { } rpm ? $" = {Dsp.F(rpm, 0)} rpm if once in two turns, duty {Dsp.F(100 * result.OnTime / period)} %" : "") : ""));
        report.Line($"kick at off {Dsp.V(result.Flyback)}, voltage while on {Dsp.V(result.OnVolts)}" +
                    (result.PintleTime is { } closes ? $", needle closes {Dsp.S(closes, 3)} after off" : ", no needle bump seen"));
        foreach (var p in pulses.Take(limit))
            report.Line($"  t={Report.At(p.At)} on {Dsp.S(p.OnTime, 3)}, kick {Dsp.V(p.Flyback)}{(p.Pintle is { } x ? $", closes +{Dsp.S(x, 3)}" : "")}");

        var first = new Place(pulses[0].At, pulses[0].At + pulses[0].OnTime, Text: $"injection {Dsp.S(result.OnTime, 3)}");
        report.Places.Add(first);
        var top = c.Channels.Find(x => x.Name.Equals(w.Name, StringComparison.OrdinalIgnoreCase));
        if (top is { Ranged: true } && result.Flyback >= top.High - (top.High - top.Low) / 500)
            report.Warning($"the kick is cut at {Dsp.V(top.High)}, the end of the input's range: its true height is more ( x10 probe or a wider range )", first);
        else if (result.Flyback < supply + 10)
            report.Problem($"no inductive kick at switching off ( {Dsp.V(result.Flyback)} ): open or shorted winding, open wire between injector and supply, or a clamping diode where none belongs", first);
        else if (result.Flyback < 30)
            report.Warning($"the kick is low ( {Dsp.V(result.Flyback)} ): shorted turns, high resistance, or an ECU that clamps low - compare with the other injectors", first);
        if (result.OnVolts > 1.5)
            report.Problem($"{Dsp.V(result.OnVolts)} stays across the driver while on: a weak driver in the ECU or a bad ground of the ECU", first);
        if (supply < 11.5)
            report.Warning($"the supply is {Dsp.V(supply)}: a low battery makes injectors open late");
        var weak = pulses.Count(p => Math.Abs(p.Flyback - result.Flyback) > 0.2 * (result.Flyback - supply));
        if (weak > 0 && pulses.Count > 2)
            report.Warning($"{weak} injections have a kick unlike the others: a loose connector");
        if (result.PintleTime == null)
            report.Line("the needle bump needs 100 kS/s or more over the decay after the kick; where the other injectors show one and this does not, its needle sticks");
        if (report.Problems == 0)
        {
            report.Ok("switched and released as an injector should be");
            report.Seen(w.Seconds, $"vj {w.Name} take=30s while the harness is moved");
        }
        // one injector alone cannot say whether it is like the others
        report.Line("next: vj ch1 ch2 ( or with=<kept capture> ) puts injectors side by side");
        return result;
    }

    // several injectors, of this capture and of kept ones ( with= ): a row each, what each has wrong, where they differ
    static InjectorResult Injectors(Capture c, string[] sources, string[] with)
    {
        var all = sources.Select(s => (Label: s, Found: c.Injector(s, 0))).ToList();
        foreach (var name in with)
        {
            var kept = Tool.Kept(name);
            if (Itself(kept, c))
                throw new ScopeException($"vj: with={name} is the very record being judged", "another kept one ( fi lists them ), or a new record: take");
            var theirs = sources.Where(s => kept.Channels.Any(x => x.Name.Equals(s, StringComparison.OrdinalIgnoreCase))).ToList();
            if (theirs.Count == 0)
                theirs = [.. kept.Channels.Select(x => x.Name.ToLowerInvariant())];
            all.AddRange(theirs.Select(s => (Label: $"{name}:{s}", Found: kept.Injector(s, 0))));
        }
        var side = new InjectorResult();
        var report = side.Report;
        var width = all.Max(x => x.Label.Length);
        foreach (var (label, f) in all)
            report.Line($"{label.PadRight(width)}  " + (f.Pulses.Count == 0 ? "no injection judged" :
                $"on {Dsp.S(f.OnTime, 3)}, kick {Dsp.V(f.Flyback)}, while on {Dsp.V(f.OnVolts)}, needle {(f.PintleTime is { } p ? Dsp.S(p, 3) : "not seen")}, " +
                $"supply {Dsp.V(f.Supply)}, {f.Pulses.Count} pulses"));
        foreach (var (label, f) in all)
            foreach (var line in f.Report.ToString().Split('\n'))
                if (line.StartsWith("PROBLEM: "))
                    report.Problem($"{label}: {line[9..]}");
                else if (line.StartsWith("WARNING: "))
                    report.Warning($"{label}: {line[9..]}");
                else if (line.StartsWith("INCONCLUSIVE: "))
                    report.Inconclusive($"{label}: {line[14..]}");
        report.Places.AddRange(all.SelectMany(x => x.Found.Report.Places));
        var judged = all.Where(x => x.Found.Pulses.Count > 0).ToList();
        if (judged.Count < 2)
            return side;
        var differs = false;
        void Unlike(string what, Func<InjectorResult, double> of, Func<double, double> allowed, Func<double, string> told, string means)
        {
            var values = judged.Select(x => of(x.Found)).ToList();
            var middle = Dsp.Median(values);
            if (values.Max() - values.Min() <= allowed(middle))
                return;
            differs = true;
            var far = judged.Where(x => Math.Abs(of(x.Found) - middle) > allowed(middle)).ToList();
            var odd = judged.Count > 2 && far.Count == 1 ? $"{far[0].Label} is the odd one, " : "";
            report.Warning($"{what} differs ( {odd}{told(values.Min())}..{told(values.Max())} ): {means}");
        }
        Unlike("on time", f => f.OnTime, m => Math.Max(0.1 * m, 0.0002), v => Dsp.S(v, 3), "the ECU trims one cylinder, or a capture at another load or temperature");
        Unlike("kick", f => f.Flyback, m => 0.15 * Math.Abs(m - judged[0].Found.Supply), Dsp.V, "shorted turns or resistance in the lower one");
        Unlike("voltage while on", f => f.OnVolts, _ => 0.3, Dsp.V, "that driver or its wire");
        var needles = judged.Where(x => x.Found.PintleTime != null).ToList();
        if (needles.Count > 0 && needles.Count < judged.Count)
        {
            differs = true;
            report.Warning($"needle bump not seen on {string.Join(", ", judged.Where(x => x.Found.PintleTime == null).Select(x => x.Label))}, seen on the others: a sticking or clogged injector");
        }
        else if (needles.Count > 1)
            Unlike("needle closing time", f => f.PintleTime!.Value, m => 0.2 * m, v => Dsp.S(v, 3), "a slow or sticking needle");
        if (!differs && report.Problems == 0 && report.Unjudged == 0)
        {
            report.Ok($"the {judged.Count} injectors are alike ( within: on time 10%, kick 15%, voltage while on 0.3V, needle closing 20% )");
            report.Seen(c.Seconds, $"vj {string.Join(' ', sources)} take=30s while the harness is moved");
        }
        return side;
    }

    /// <summary>Whether two captures hold the same samples: one record under two names says nothing of each other.</summary>
    internal static bool Itself(Capture a, Capture b) => a.Channels.Count == b.Channels.Count &&
        a.Channels.Zip(b.Channels).All(x => x.First.Volts.AsSpan().SequenceEqual(x.Second.Volts));

    // the needle seating: in the fall of the voltage after the kick the slope flattens or turns and then steepens again
    static double? Pintle(Dsp.Wave w, int peakAt, int end, double supply, double peak, double noise)
    {
        var width = Math.Max(1, (int)(0.00006 * w.Rate));
        var h = Math.Max(1, (int)(0.00005 * w.Rate));
        var v = w.V;
        var start = peakAt;
        while (start < end && v[start] > supply + 0.35 * (peak - supply))
            start++;
        if (end - start < 6 * h + 2 * width)
            return null;
        var smooth = new double[end - start];
        double sum = 0;
        for (var i = start - width; i < end; i++)
        {
            sum += v[Math.Clamp(i, 0, v.Length - 1)];
            if (i >= start)
            {
                sum -= v[Math.Clamp(i - width, 0, v.Length - 1)];
                smooth[i - start] = sum / width;
            }
        }
        var margin = Math.Max(0.08, 6 * noise / Math.Sqrt(width));
        var flattest = double.MinValue;
        var at = 0;
        for (var i = h + width; i + h < smooth.Length; i++)
        {
            var slope = smooth[i + h] - smooth[i - h];
            if (slope > flattest)
                (flattest, at) = (slope, i);
            else if (slope < flattest - margin)
                return start + at - width / 2.0;
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------- ignition primary

    /// <summary>The primary of an ignition coil at the ECU: dwell, the spike at switching off, the burn of the spark and
    /// the ringing after it, spark by spark.</summary>
    public static IgnitionResult Ignition(this Capture c, string? source = null, int limit = 8)
    {
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 100);
        var v = w.V;
        var supply = Dsp.Quantiles(v, 0.5)[0];
        var (_, max) = Measure.Range(w.High);
        var result = new IgnitionResult { Supply = supply };
        var report = result.Report;
        if (1 / w.Rate > 0.0001)
        {
            report.Line($"{w.Name}: one sample every {w.T(1)}");
            report.Inconclusive($"a spark burns for a millisecond or two: too coarse to judge: vi {w.Name} take");
            return result;
        }
        if (max < supply + 50)
            throw new ScopeException($"vi: no spike above {Dsp.V(supply + 50)} on {w.Name} ( highest {Dsp.V(max)} )",
                "probe the coil's switched terminal at the ECU side; the primary spikes to 300..400 V: use a x100 attenuator, set probe1=100, and crank while capturing");

        var threshold = supply + Math.Max(60, 0.45 * (max - supply));
        if (max < supply + 70)
            threshold = supply + 0.8 * (max - supply);
        var apart = (int)(0.008 * w.Rate);
        for (var i = 0; i < v.Length; i++)
        {
            if (w.High[i] < threshold)
                continue;
            var peak = (double)w.High[i];
            for (var k = i; k < Math.Min(v.Length, i + (int)(0.0001 * w.Rate) + 1); k++)
                peak = Math.Max(peak, w.High[k]);
            // where the switch opened: back to the last sample held low
            var s = i;
            while (s > 0 && i - s < 0.0002 * w.Rate && v[s - 1] > 0.6 * supply)
                s--;
            var from = s - 1;
            while (from > 0 && v[from] < 0.7 * supply)
                from--;
            var dwell = from > 0 && s - from > 0.0002 * w.Rate ? (s - from) / w.Rate : 0;

            int At(double seconds) => (int)Math.Min(v.Length - 1, s + seconds * w.Rate);
            double Median(int a, int b)
            {
                var list = new List<double>();
                for (var k = a; k < b; k += Math.Max(1, (b - a) / 200))
                    list.Add(v[k]);
                return Dsp.Median(list);
            }
            var burn = Median(At(0.0001), At(0.0004));
            var end = 0;
            var sparks = burn > supply + 8;
            if (sparks)
            {
                var limitLevel = supply + 0.4 * (burn - supply);
                var hold = Math.Max(2, (int)(0.00003 * w.Rate));
                var under = 0;
                for (var k = At(0.0001); k < At(0.006); k++)
                {
                    under = v[k] < limitLevel ? under + 1 : 0;
                    if (under >= hold)
                    {
                        end = k - hold;
                        break;
                    }
                }
            }
            var burnTime = end > 0 ? (end - s) / w.Rate : 0;
            var burnVolts = end > 0 && burnTime > 0.0003 ? Median(At(0.0001), end - (int)(0.0001 * w.Rate)) : sparks ? burn : 0;
            // the ringing of what is left in the coil: crossings of the supply after the burn
            var rings = 0;
            var after = end > 0 ? end : At(0.0001);
            var side = 0;
            for (var k = after; k < At(burnTime + 0.002); k++)
            {
                var now = v[k] > supply + 1.5 ? 1 : v[k] < supply - 1.5 ? -1 : 0;
                if (now != 0 && now != side)
                {
                    if (side != 0 && now > 0)
                        rings++;
                    side = now;
                }
            }
            result.Sparks.Add(new Spark(w.Time(s), dwell, peak, burnVolts, burnTime, rings));
            i = s + apart;
        }

        var list2 = result.Sparks;
        result.Dwell = Dsp.Median([.. list2.Where(x => x.Dwell > 0).Select(x => x.Dwell)]);
        result.Peak = Dsp.Median([.. list2.Select(x => x.Peak)]);
        result.BurnVolts = Dsp.Median([.. list2.Select(x => x.BurnVolts)]);
        result.BurnTime = Dsp.Median([.. list2.Select(x => x.BurnTime)]);
        var spacing = list2.Zip(list2.Skip(1), (x, y) => y.At - x.At).ToList();
        if (spacing.Count > 0 && Dsp.Median(spacing) > 0.01)
            result.Rpm = 120 / Dsp.Median(spacing);
        var rings2 = (int)Dsp.Median([.. list2.Select(x => (double)x.Rings)]);

        report.Line($"{w.Name}: {list2.Count} sparks, supply {Dsp.V(supply)}" + (result.Rpm is { } rpm ? $", {Dsp.F(rpm, 0)} rpm if one spark in two turns" : ""));
        report.Line($"dwell {(result.Dwell > 0 ? Dsp.S(result.Dwell, 3) : "not seen ( record begins in it )")}, spike {Dsp.F(result.Peak, 0)} V, " +
                    (result.BurnTime > 0 ? $"burn {Dsp.F(result.BurnVolts, 0)} V for {Dsp.S(result.BurnTime, 3)}, {rings2} rings after it" : "no burn line"));
        foreach (var s in list2.Take(limit))
            report.Line($"  t={Report.At(s.At)} dwell {Dsp.S(s.Dwell, 3)}, spike {Dsp.F(s.Peak, 0)} V, burn {Dsp.F(s.BurnVolts, 0)} V {Dsp.S(s.BurnTime, 3)}");
        var place = new Place(list2[0].At, list2[0].At + Math.Max(result.BurnTime, 0.001), Text: $"spark {Dsp.F(result.Peak, 0)} V");
        report.Places.Add(place);

        var channel = c.Channels.Find(x => x.Name.Equals(w.Name, StringComparison.OrdinalIgnoreCase));
        if (channel is { Ranged: true } && result.Peak >= channel.High - (channel.High - channel.Low) / 500)
            report.Warning($"the spike is cut at {Dsp.V(channel.High)}: its height is more than shown ( x100 attenuator )", place);
        else if (result.Peak < 200)
            report.Warning($"the spike is low ( {Dsp.F(result.Peak, 0)} V, a healthy coil gives 300..400 V clamped ): weak coil or driver, shorted turns, or a probe that loads it", place);
        if (result.BurnTime == 0)
            report.Problem("no spark burns: the secondary is open ( lead, plug, coil ) or nothing fires", place);
        else
        {
            if (result.BurnTime < 0.0007)
                report.Problem($"the spark burns only {Dsp.S(result.BurnTime, 3)} ( 1..2 ms is usual ): high resistance in the secondary ( wide gap, broken lead ), lean mixture, or a weak coil", place);
            else if (result.BurnTime > 0.0025)
                report.Warning($"the spark burns long, {Dsp.S(result.BurnTime, 3)}: fouled or narrow-gap plug, rich mixture, or low compression", place);
            if (result.BurnVolts > supply + 40)
                report.Warning($"the burn voltage is high ( {Dsp.F(result.BurnVolts, 0)} V ): much resistance - gap, lead, lean mixture", place);
        }
        if (rings2 < 1 && result.BurnTime > 0)
            report.Warning("no ringing after the spark: shorted turns in the coil, or the rate is too low", place);
        if (result.Dwell is > 0 and < 0.0015)
            report.Warning($"dwell {Dsp.S(result.Dwell, 3)} is short: the coil does not charge fully ( low supply correction, ECU, or a coil with its own driver )", place);
        var odd = list2.Where(s => Math.Abs(s.BurnTime - result.BurnTime) > 0.3 * result.BurnTime || Math.Abs(s.Peak - result.Peak) > 0.2 * result.Peak).ToList();
        if (odd.Count > 0 && list2.Count > 3)
            report.Warning($"{odd.Count} of {list2.Count} sparks differ from the usual one ( the first at t={Report.At(odd[0].At)} ): misfire of one cylinder or a loose connection",
                new Place(odd[0].At, Text: "odd spark"));
        if (report.Problems == 0 && report.Warnings == 0)
        {
            report.Ok("dwell, spike, burn and ringing as they should be");
            report.Seen(w.Seconds, $"vi {w.Name} take=10s while the harness is moved");
        }
        if (report.Problems > 0 || report.Warnings > 0)
            report.Line("next: vi of another coil, compare burn time and voltage");
        return result;
    }

    // ------------------------------------------------------------------------------------------- switched actuators

    /// <summary>A solenoid, valve or motor switched by pulses: frequency, duty and how it moves, the voltage left while
    /// on, the kick at switching off and missing pulses. side: "low" - switched to ground, "high" - to the supply.</summary>
    public static ActuatorResult Actuator(this Capture c, string? source = null, string? side = null, int limit = 8)
    {
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 50);
        var v = w.V;
        var two = Dsp.Rails(v);
        var result = new ActuatorResult();
        var report = result.Report;
        if (two.High - two.Low < 1)
        {
            report.Line($"{w.Name}: stays at {Dsp.V(two.Low)}..{Dsp.V(two.High)}");
            if (c.Channels.FirstOrDefault(x => x.Name.Equals(w.Name, StringComparison.OrdinalIgnoreCase)) is { } shown && Takes.Cut(shown, (two.Low, two.High)))
                report.Inconclusive($"the signal lies outside what the input shows, {Units.Volts(shown.Low)}..{Units.Volts(shown.High)}: set the probe to x10 ( ch {w.Name} probe=10 ) or a wider range, and take it again");
            else if (w.Seconds < 1)
                report.Inconclusive($"nothing switches in {Dsp.S(w.Seconds, 2)}, too short to say that nothing ever does: vp {w.Name} take while it should work");
            else
                report.Problem("it is not switched: no drive from the ECU, an open wire, or the record missed the moment it works");
            return result;
        }
        if (side is not (null or "low" or "high"))
            throw new ScopeException($"vp: side={side}", "side=low ( the ECU switches to ground ) or side=high");
        var low = side == null ? two.High >= 6 : side == "low";
        var span = two.High - two.Low;
        var edges = Dsp.Edges(v, two.Low + 0.3 * span, two.Low + 0.7 * span);
        var supply = low ? two.High : two.Low;
        result.Supply = low ? two.High : 0;
        var starts = new List<int>();
        for (var i = 0; i + 1 < edges.Count; i++)
            if (edges[i].Rise != low) // switched on: down for a low side driver
                starts.Add(i);
        if (starts.Count < 2)
            throw new ScopeException($"vp: under two pulses on {w.Name}", "a longer record");

        var periods = new List<double>();
        var duties = new List<(double At, double Duty)>();
        var on = new List<double>();
        var kicks = new List<double>();
        foreach (var i in starts)
        {
            var (from, to) = (edges[i].At, edges[i + 1].At);
            var off = (int)to;
            var peak = 0.0;
            for (var k = off; k < Math.Min(v.Length, off + (int)(0.0003 * w.Rate) + 2); k++)
                peak = Math.Max(peak, low ? w.High[k] - two.High : two.Low - w.Low[k]);
            kicks.Add(peak);
            int a = (int)(from + 0.2 * (to - from)), b = (int)(to - 0.2 * (to - from));
            var inside = new List<double>();
            for (var k = a; k < b; k += Math.Max(1, (b - a) / 50))
                inside.Add(v[k]);
            if (inside.Count > 0)
                on.Add(Dsp.Median(inside));
            if (i + 2 < edges.Count)
            {
                var period = (edges[i + 2].At - from) / w.Rate;
                periods.Add(period);
                duties.Add((w.Time(from), 100 * (to - from) / w.Rate / period));
            }
        }
        var usual = Dsp.Median(periods);
        var regular = duties.Where((_, k) => Math.Abs(periods[k] - usual) <= 0.3 * usual).ToList();
        result.Pulses = starts.Count;
        result.Missing = periods.Where(p => p > 1.6 * usual && p < 5 * usual).Sum(p => (int)Math.Round(p / usual) - 1);
        result.Hz = usual > 0 ? 1 / usual : 0;
        result.Duty = Dsp.Median([.. regular.Select(d => d.Duty)]);
        result.DutyMin = regular.Count > 0 ? regular.Min(d => d.Duty) : 0;
        result.DutyMax = regular.Count > 0 ? regular.Max(d => d.Duty) : 0;
        result.OnVolts = Dsp.Median(on);
        result.Flyback = Dsp.Median(kicks);

        report.Line($"{w.Name}: {(low ? "switched to ground" : "switched to the supply")}, levels {Dsp.V(two.Low)}..{Dsp.V(two.High)}, {result.Pulses} pulses, {Units.Si(result.Hz, "Hz", 4)}");
        report.Line($"duty ( share switched on ) {Dsp.F(result.Duty)} %" + (result.DutyMax - result.DutyMin > 2 ? $", moving {Dsp.F(result.DutyMin)}..{Dsp.F(result.DutyMax)} %" : ", steady"));
        report.Line($"while on {Dsp.V(result.OnVolts)}, kick at off {Dsp.V(result.Flyback)} beyond the {(low ? "supply" : "ground")}");
        if (regular.Count > 8 && result.DutyMax - result.DutyMin > 5)
        {
            var tenth = Math.Max(1, regular.Count / 10);
            report.Line($"duty from {Dsp.F(regular.Take(tenth).Average(d => d.Duty))} % at the start to {Dsp.F(regular.TakeLast(tenth).Average(d => d.Duty))} % at the end; tr {w.Name}/duty shows its course");
        }
        // where a pulse should have come and did not: a period after the last one before the hole
        var holes = Enumerable.Range(0, periods.Count).Where(k => periods[k] > 1.6 * usual).ToList();
        foreach (var k in holes.Take(limit))
            report.Line($"  t={Report.At(duties[k].At + usual)} no pulse ( {Dsp.S(periods[k], 3)} from the one before to the next )");

        var first = new Place(w.Time(edges[starts[0]].At), w.Time(edges[starts[0] + 1].At), Text: "switched on");
        report.Places.Add(first);
        if (result.Missing > 0)
        {
            var k = holes.Find(x => periods[x] < 5 * usual);
            var missed = new Place(duties[k].At + usual, duties[k].At + periods[k], Text: "missing pulse");
            report.Warning($"{result.Missing} pulses are missing from an otherwise steady train: a broken wire that moves, or the ECU switching off for a fault", missed);
        }
        var drop = low ? result.OnVolts : two.High - result.OnVolts;
        if (low && drop > 1.2)
            report.Problem($"{Dsp.V(drop)} stays across the driver while on: weak driver, bad ECU ground, or a shorted load drawing too much", first);
        if (result.Flyback < 1.5 && low)
            report.Warning("no kick at switching off: a diode clamp in the load ( normal for many ), a load that is not inductive, or an open load", first);
        else if (result.Flyback > 100)
            report.Problem($"a kick of {Dsp.V(result.Flyback)}: nothing clamps it - a failed clamp in the driver or a diode that is gone", first);
        if (report.Problems == 0)
        {
            report.Ok("switched cleanly");
            report.Seen(w.Seconds, $"vp {w.Name} take=30s while the harness is moved");
        }
        if (report.Problems > 0)
            report.Line("next: unplug and measure the winding's resistance");
        return result;
    }
}
