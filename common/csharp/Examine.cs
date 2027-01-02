// Taking a signal apart: what is on a line, how its edges, its supply, its beat, its eye, its purity and its levels
// are, and how two signals stand to each other. Each gives numbers ( for a script ) and their report ( the command line ).
// Every definition is written out here, for the viewer counts the same numbers. Pure: a capture in, numbers out.

using System.Globalization;
using System.Text;

namespace AdHocScope;

/// <summary>What an analysis found. ToString() is its report: print it, or read the numbers.</summary>
public abstract class Finding
{
    public Report Report = new();
    public sealed override string ToString() => Report.ToString();
}

public sealed class Identity : Finding
{
    public string Source = "";
    /// <summary>nothing, dc, noise, hum, sine, triangle, sawtooth, analog, step, square, pwm, pulses, servo, uart, midi, eth,
    /// i2c, ir, ws2812, 1-wire, dshot, levels, faster, bus ( a wire of a bus, or a link its check sums prove ).</summary>
    public string Kind = "nothing";
    /// <summary>How sure it is: proven ( check sums are right ), decoded ( a decoder reads it whole, no check sum ), shape
    /// ( measured from the waveform, no protocol claimed ), guess ( fits, and other things fit too ), unknown.</summary>
    public string Sure = "";
    /// <summary>Of the answer about every input: each of them.</summary>
    public List<Identity> Parts = [];
    public double? Freq, Duty, Baud;
    /// <summary>Commands to run next.</summary>
    public List<string> Next = [];
}

public sealed class StepResult : Finding
{
    /// <summary>The settled levels, volts, and the edges found.</summary>
    public double Base, Top;
    public int Rises, Falls;
    /// <summary>Seconds, 10 to 90 %, the median of the edges.</summary>
    public double? RiseTime, FallTime;
    /// <summary>Percent of the swing beyond the new level: after a rising edge, after a falling one.</summary>
    public double? Overshoot, Undershoot;
    /// <summary>Ringing: its frequency, Hz, and the damping ratio of a second order system.</summary>
    public double? RingHz, Damping;
    /// <summary>Seconds from the middle of the edge until the signal stays in the band.</summary>
    public double? Settling;
    /// <summary>Time constant, seconds, where the edge is an exponential ( RC ).</summary>
    public double? Tau;
}

/// <summary>A stretch where a supply left its band: seconds, and the furthest volts.</summary>
public sealed record RailEvent(double From, double To, double Extreme, bool Dip);

public sealed class RailResult : Finding
{
    public double Mean, Median, Min, Max, RipplePp, RippleRms;
    public double? RippleHz, StartUp;
    public List<RailEvent> Events = [];
}

/// <summary>Numbers of one set of times, seconds; Rms is the deviation from the mean.</summary>
public sealed record Spread(int Count, double Mean, double Median, double Min, double Max, double Rms);

public sealed class JitterResult : Finding
{
    public Spread? Period, High, Low;
    /// <summary>Change from a period to the next: rms and the largest, seconds.</summary>
    public double CycleRms, CycleMax;
    /// <summary>What a period changes from the first to the last by a straight line through all, seconds.</summary>
    public double Drift;
    /// <summary>Distance of the rising edges from a steady clock fitted to them, seconds; null with pauses in the train.</summary>
    public double? TieRms, TiePp;
}

/// <summary>Delays from edges of one kind of a to the next edge of one kind of b.</summary>
public sealed record Delays(string From, string To, Spread? Spread, int Unanswered);

public sealed class TimingResult : Finding
{
    public List<Delays> Pairs = [];
    /// <summary>Whole stretches where both are high, and where both are low.</summary>
    public Spread? BothHigh, BothLow;
}

public sealed class PhaseResult : Finding
{
    /// <summary>Phase of b against a, degrees: negative, b lags. Gain: amplitude of b over that of a.</summary>
    public double Hz, Degrees, Gain, GainDb, AmplitudeA, AmplitudeB;
}

public sealed class EyeResult : Finding
{
    /// <summary>Bit rate and bit time.</summary>
    public double Baud, BitTime;
    /// <summary>Volts of the opening, seconds of the opening at the threshold.</summary>
    public double Height, Width;
    public double One, Zero, JitterRms, JitterPp, Distortion;
    public int Bits;
}

public sealed class QualityResult : Finding
{
    /// <summary>Frequency and amplitude ( half of peak to peak ) of the sine; SNR, SINAD, THD and SFDR in dB, effective bits.</summary>
    public double Hz, Amplitude, Snr, Sinad, ThdDb, ThdPercent, Sfdr, Enob, NoiseRms;
    /// <summary>Effective bits against the full range of the input, where it is known.</summary>
    public double? EnobFullScale;
    /// <summary>Harmonics 2 .. 9: ( number, Hz, dB against the sine ).</summary>
    public List<(int Order, double Hz, double Db)> Harmonics = [];
    public double SpurHz;
}

public sealed record Level(double Volts, double Share);

public sealed class LevelsResult : Finding
{
    /// <summary>The levels the signal dwells at, lowest first.</summary>
    public List<Level> Levels = [];
    public string Family = "";
}

public static class Examine
{
    static readonly HashSet<string> Names = ["identify", "step", "rail", "jitter", "timing", "phase", "eye", "quality", "levels"];

    internal static bool Is(string command) => Names.Contains(command);
    internal static IEnumerable<string> Commands => Names;

    /// <summary>One command of the command line.</summary>
    internal static (Report Report, Capture Capture) Run(string command, List<string> words, Func<string, string?> take, Func<Capture> capture,
                                                      Func<Capture, string?, Dictionary<string, string>>? proven = null, Longer? longer = null)
    {
        double? Number(string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;
        var named = words.Count == 0 ? take("src") : null;
        var c = capture();
        string Source(int index = 0, string? fallback = null) =>
            (index < words.Count ? words[index] : index == 0 ? named ?? fallback ?? c.Source : fallback ?? c.Source).ToLowerInvariant();

        Finding found = command switch
        {
            "identify" => SaidCut(Asked(c), words.Count == 0 && named == null ? null : Source()),
            "step" => c.Step(Source(), Number("band", '%') ?? 2),
            "rail" => Supply(c, words, Source, take, Number),
            "jitter" => c.Jitter(Source(), take("hist") is "on" or "yes" or "1"),
            "timing" => c.Timing(Source(0, c.Channels.Count == 0 ? "d0" : "ch1"), Source(1, c.Channels.Count == 0 ? "d1" : "ch2"), take("edges")),
            "phase" => c.Phase(Source(0, c.Channels.Count == 0 ? "d0" : "ch1"), Source(1, c.Channels.Count == 0 ? "d1" : "ch2")),
            "eye" => c.Eye(Source(), Number("baud", 'f'), take("pic") is "on" or "yes" or "1"),
            "quality" => c.Quality(Source()),
            _ => c.Levels(Source(), Number("least", '%') ?? 2),
        };
        return (found.Report, c);

        // what a check sum or a bus of several lines has shown is told as that, not guessed from the shape
        Identity Of(Capture on) => words.Count == 0 && named == null ? All(on, proven?.Invoke(on, null)) :
            proven?.Invoke(on, Source()) is { } known && known.TryGetValue(Source(), out var told) ? Told(Source(), told) : on.Identify(Source());

        // levels and swing told of a signal that runs out of its window are those of the window
        Identity SaidCut(Identity told, string? only)
        {
            foreach (var channel in c.Channels.Where(x => x.Ranged && (only == null || x.Name.Equals(only, StringComparison.OrdinalIgnoreCase))))
            {
                var name = channel.Name.ToLowerInvariant();
                if (CutThere(channel))
                    told.Report.Line($"NOTE: {name} is cut at an end of its window {Units.Volts(channel.Low)}..{Units.Volts(channel.High)}: " +
                                     $"levels and swing are of the cut signal - widen range{(name == "ch2" ? "2" : "1")}= and capture again");
            }
            return told;
        }

        // a capture that shows too little of a slow bus: a longer record is taken, and the answer of the two that tells
        // more is given
        Identity Asked(Capture on)
        {
            var first = Of(on);
            // a long capture is recorded anew only where it is too coarse for its signal: the record memory has every sample
            var coarse = (first.Parts.Count > 0 ? first.Parts : [first]).Any(p => p.Kind == "faster");
            if (longer == null || !TooLittle(first) || on.Seconds >= 0.1 && !coarse)
                return first;
            var inputs = words.Count == 0 && named == null ? on.Channels.Select(x => x.Name.ToLowerInvariant()).ToList() : [Source()];
            if (inputs.Count == 0 || inputs.Any(i => i is not ("ch1" or "ch2")) || longer(on, inputs) is not { } again)
                return first;
            var second = Of(again.Capture);
            // as much is not more: the capture of the person stays
            var better = Worth(second) > Worth(first);
            var told = better ? second : first;
            if (better)
                told.Report.Reading(again.Capture.Name);
            told.Report.Line($"( {Units.Si(on.Seconds, "s", 2)} showed too little, {again.Told.Split('\n')[0]}" +
                (better ? ": that record is told here, and the commands offered read it )" : ": it tells no more )"));
            foreach (var warning in again.Told.Split('\n').Skip(1))
                told.Report.Line(warning);
            if (better)
                c = again.Capture;
            return told;
        }
    }

    /// <summary>Records an input anew and longer, the settings as before after it; null: the instrument gives none.</summary>
    internal delegate (Capture Capture, string Told)? Longer(Capture first, IReadOnlyList<string> inputs);

    // min/max pairs that stay wide open one after another, in more than a fiftieth of the capture: a burst the points
    // do not follow. An edge opens one pair alone
    static bool Bursts(Trace t)
    {
        if (t.Scale != 2)
            return false;
        var (low, high) = (t.Lo.Min(), t.Hi.Max());
        if (high - low < 0.5)
            return false;
        int run = 0, inside = 0;
        for (var i = 0; i < t.Lo.Length; i++)
        {
            run = t.Hi[i] - t.Lo[i] > 0.6 * (high - low) ? run + 1 : 0;
            inside += run == 3 ? 3 : run > 3 ? 1 : 0;
        }
        return inside > t.Lo.Length / 50;
    }

    // the signal stands at an end of the window of its input
    static bool CutThere(Channel channel)
    {
        var (low, high) = Measure.Range(channel.Volts);
        var end = (channel.High - channel.Low) / 2000;
        return high >= channel.High - end || low <= channel.Low + end;
    }

    // nothing of it is recognized: every line still, or a signal of which the piece says too little
    static bool TooLittle(Identity id) => (id.Parts.Count > 0 ? id.Parts : [id])
        .All(p => p.Kind is "nothing" or "dc" or "step" or "faster" || p.Sure is "unknown" or "guess");

    static int Worth(Identity id) => (id.Parts.Count > 0 ? id.Parts : [id])
        .Sum(p => p.Sure == "proven" ? 1000 : p.Sure == "decoded" ? 100 : p.Kind is "nothing" or "dc" or "faster" ? 0 : p.Sure == "shape" ? 10 : p.Sure == "guess" ? 2 : 1);

    // ra: a supply; with a second point or max= the voltage between two points; with around= a rail while another line works
    static RailResult Supply(Capture c, List<string> words, Func<int, string?, string> source, Func<string, string?> take, Func<string, char, double?> number)
    {
        var a = source(0, null);
        var b = words.Count > 1 ? words[1].ToLowerInvariant() : null;
        var max = number("max", 'v');
        var around = take("around")?.ToLowerInvariant();
        var (nominal, tol, thr) = (number("nominal", 'v'), number("tol", '%') ?? 5, number("thr", 'v'));
        if (around != null)
            return b == null && max == null && thr == null ? c.RailAround(a, around, nominal, tol, number("gap", 's'), number("pad", 's')) :
                throw new ScopeException("ra: around= goes with one rail, nominal= tol= gap= pad=", "h ra");
        if (b != null || max != null)
            return nominal == null && thr == null ? c.Drop(a, b, max) : throw new ScopeException("ra: between two points it is judged by max= alone", "ra ch1 ch2 max=0.2V");
        return c.Rail(a, nominal, tol, thr);
    }

    /// <summary>One code of an input's converter; 0: not known. A clean signal of a few values does not show it: the
    /// smallest step of its samples is then the step of the signal.</summary>
    internal static double ConverterStep(Capture c, string source)
    {
        if (c.Channels.Find(x => x.Name.Equals(source, StringComparison.OrdinalIgnoreCase)) is { Ranged: true } channel)
            return (channel.High - channel.Low) / 250;
        var v = c[source];
        var seen = new HashSet<float>();
        for (var i = 0; i < v.Length && seen.Count < 8; i += 1 + v.Length / 20000)
            seen.Add(v[i]);
        return seen.Count < 8 ? 0 : Measure.CodeStep(v);
    }

    static double Percentile(double[] sorted, double share) => sorted[(int)Math.Round(share * (sorted.Length - 1))];

    /// <summary>The voltage between two points ( b: null - between a and the ground clip ) as a drop along a ground or a
    /// feed is judged: the mean, the worst millisecond and the highest sample; max - the most the worst millisecond may
    /// be.</summary>
    public static RailResult Drop(this Capture c, string a, string? b = null, double? max = null)
    {
        var one = Dsp.Read(c, a.ToLowerInvariant());
        var two = b == null ? null : Dsp.Read(c, b.ToLowerInvariant());
        var n = Math.Min(one.N, two?.N ?? int.MaxValue);
        var d = new double[n];
        double sum = 0;
        for (var i = 0; i < n; i++)
            sum += d[i] = one.V[i] - (two?.V[i] ?? 0f);
        var sign = sum >= 0 ? 1 : -1;
        var window = Math.Clamp((int)Math.Round(0.001 * one.Rate), 1, Math.Max(1, n / 10));
        double running = 0, worst = double.MinValue, highest = 0;
        int at = 0, top = 0;
        for (var i = 0; i < n; i++)
        {
            d[i] *= sign;
            running += d[i];
            if (i >= window)
                running -= d[i - window];
            if (i >= window - 1 && running / window > worst)
                (worst, at) = (running / window, i - window + 1);
            if (Math.Abs(d[i]) > highest)
                (highest, top) = (Math.Abs(d[i]), i);
        }
        var mean = sign * sum / n;
        var result = new RailResult { Mean = mean, Median = mean, Min = d.Min(), Max = d.Max() };
        var report = result.Report;
        var between = two == null ? $"{one.Name} to the ground clip" : sign > 0 ? $"{one.Name} above {two.Name}" : $"{two.Name} above {one.Name}";
        var span = Units.Si(window / one.Rate, "s", 3);
        report.Line($"drop {between}: mean {Fine(mean)}, worst {span} {Fine(worst)} at t={Report.At(one.Time(at))}, highest sample {Fine(highest)} at t={Report.At(one.Time(top))}");
        // one step of the converter on the coarser of the two inputs: under it nothing is measured
        var step = Math.Max(ConverterStep(c, one.Name), two == null ? 0 : ConverterStep(c, two.Name));
        var where = new Place(one.Time(at), one.Time(at + window), Text: $"drop {Fine(worst)}");
        if (max is not { } limit)
        {
            report.Line("max= judges it ( usual: 0.2V a ground or a feed under load, 0.1V a signal ground )");
            return result;
        }
        if (step > limit)
        {
            report.Inconclusive($"a step of the range is {Fine(step)}, coarser than the limit {Fine(limit)}: a finer range on both inputs ( ch ), then anew");
            return result;
        }
        if (step > limit / 2)
            report.Warning($"a step of the range is {Fine(step)}: coarse for a limit of {Fine(limit)}, a finer range tells more");
        if (worst > limit)
            report.Problem($"{Fine(worst)} over {span} is more than {Fine(limit)}: resistance between the two points ( corrosion, a loose terminal, a thin or broken wire )", where);
        else
        {
            report.Ok($"the worst {span}, {Fine(worst)}, is within {Fine(limit)}");
            if (worst < 0.2 * limit)
                report.Line("a drop shows only while current flows: crank or switch the load on for this capture");
        }
        return result;
    }

    /// <summary>A rail while another line works: its level between the bursts of that line, how far it goes during them.
    /// gap: a pause this long ends a burst ( else five times the usual distance of the edges ); pad: how much before and
    /// after a burst belongs to it.</summary>
    public static RailResult RailAround(this Capture c, string rail, string line, double? nominal = null, double tol = 5, double? gap = null, double? pad = null)
    {
        var v = Dsp.Read(c, rail.ToLowerInvariant());
        var w = Dsp.Read(c, line.ToLowerInvariant());
        var (low, high) = Dsp.TwoLevels(w.V) is var levels ? (levels.Low, levels.High) : default;
        if (high - low < Math.Max(0.1, 6 * Dsp.Noise(w.V)))
            throw new ScopeException($"ra: {w.Name} does not move in this capture", "capture while it works ( sn src= the line )");
        var edges = Dsp.Edges(w.V, low + 0.35 * (high - low), low + 0.65 * (high - low));
        if (edges.Count == 0)
            throw new ScopeException($"ra: {w.Name} has no edge in this capture", "a longer record, or capture while it works");
        var steps = edges.Zip(edges.Skip(1), (x, y) => y.At - x.At).ToList();
        var pause = gap is { } g ? g * w.Rate : steps.Count > 0 ? Math.Max(3, 5 * Dsp.Median(steps)) : 3;
        var bursts = new List<(double From, double To)> { (edges[0].At, edges[0].At) };
        foreach (var e in edges.Skip(1))
            if (e.At - bursts[^1].To <= pause)
                bursts[^1] = (bursts[^1].From, e.At);
            else
                bursts.Add((e.At, e.At));
        var n = Math.Min(v.N, w.N);
        var inside = new bool[n];
        var windows = bursts.Select(x =>
        {
            var margin = pad is { } p ? p * w.Rate : Math.Max(2, 0.1 * (x.To - x.From));
            var (from, to) = ((int)Math.Clamp(x.From - margin, 0, n - 1), (int)Math.Clamp(Math.Ceiling(x.To + margin) + 1, 1, n));
            for (var i = from; i < to; i++)
                inside[i] = true;
            return (From: from, To: to);
        }).ToList();
        var outside = Enumerable.Range(0, n).Where(i => !inside[i]).ToList();
        if (outside.Count < Math.Max(10, n / 100))
            throw new ScopeException($"ra: {w.Name} works all the time: there is no quiet part to compare with", "gap= smaller, or a longer record");
        var quiet = outside.Select(i => (double)v.V[i]).ToArray();
        Array.Sort(quiet);
        var level = Percentile(quiet, 0.5);
        var lows = outside.Select(i => (double)v.Low[i]).Order().ToArray();
        var highs = outside.Select(i => (double)v.High[i]).Order().ToArray();
        double usualLow = Percentile(lows, 0.002), usualHigh = Percentile(highs, 0.998);
        var each = windows.Select(x =>
        {
            float min = float.MaxValue, max = float.MinValue;
            double sum = 0;
            var lowest = x.From;
            for (var i = x.From; i < x.To; i++)
            {
                if (v.Low[i] < min)
                    (min, lowest) = (v.Low[i], i);
                max = Math.Max(max, v.High[i]);
                sum += v.V[i];
            }
            return (x.From, x.To, Min: (double)min, Max: (double)max, Sum: sum, Lowest: lowest);
        }).ToList();
        var worst = each.MinBy(x => x.Min);
        var up = each.Max(x => x.Max);
        var mean = each.Sum(x => x.Sum) / each.Sum(x => x.To - x.From);
        var result = new RailResult { Mean = mean, Median = level, Min = Math.Min(worst.Min, lows[0]), Max = Math.Max(up, highs[^1]) };
        var report = result.Report;
        var long_ = Dsp.Median([.. bursts.Select(x => x.To - x.From)]);
        report.Line($"{v.Name} around {bursts.Count} burst{(bursts.Count == 1 ? "" : "s")} of {w.Name} ( {w.T(long_)} each" +
                    (bursts.Count > 1 ? $", every {w.T(Dsp.Median([.. bursts.Zip(bursts.Skip(1), (x, y) => y.From - x.From)]))}" : "") + " )");
        report.Line($"between them {Fine(level)}, {Fine(usualHigh - usualLow)} pp; during them down to {Fine(worst.Min)} ( {Fine(worst.Min - level)} ), " +
                    $"up to {Fine(up)} ( +{Fine(up - level)} ), mean {Fine(mean)}");
        var floor = Math.Max(ConverterStep(c, v.Name), 0.005);
        var dipping = each.Count(x => x.Min < usualLow - floor);
        var where = new Place(v.Time(worst.From), v.Time(worst.To), Text: $"down to {Fine(worst.Min)}");
        report.Line(dipping == 0 ? $"no burst takes it below what it does between them" :
            $"{dipping} of {bursts.Count} bursts take it below its quiet lowest {Fine(usualLow)}; deepest at t={Report.At(v.Time(worst.Lowest))}");
        report.Places.Add(where);
        if (nominal is { } nom)
        {
            var bound = nom - Math.Abs(nom) * tol / 100;
            if (worst.Min < bound)
                report.Problem($"during a burst it falls to {Fine(worst.Min)}, under {Fine(bound)}", where);
            else
                report.Ok($"it stays above {Fine(bound)} during every burst");
        }
        return result;
    }

    // ------------------------------------------------------------------------------------------- common to all

    /// <summary>The samples of one source. With peak detection ( two samples an instant ) their middles, at half the rate.</summary>
    sealed class Trace
    {
        public required Capture C;
        public required string Name;
        public required double[] V;
        /// <summary>The lowest and the highest sample of each instant of a peak-detect record; else V itself.</summary>
        public required double[] Lo, Hi;
        /// <summary>The signal is faster than the points follow ( <see cref="Capture.Faster"/> ): V shows none of it.</summary>
        public bool Fast;
        public double Rate;
        public int Scale = 1;

        public int N => V.Length;
        public double Time(double i) => C.Time(i * Scale);
        public bool Broken(double from, double to) => C.Gaps.Exists(g => from * Scale < g.From + g.Count && to * Scale > g.From - 1);
        public string T(double samples) => Units.Si(samples / Rate, "s", 4);
    }

    static Trace Read(Capture c, string source)
    {
        var f = c[source];
        var scale = c.Pairs ? 2 : 1;
        var v = new double[f.Length / scale];
        for (var i = 0; i < v.Length; i++)
            v[i] = scale == 2 ? ((double)f[2 * i] + f[2 * i + 1]) / 2 : f[i];
        if (v.Length < 8)
            throw new ScopeException($"{source}: {v.Length} samples are too few", "a longer record");
        var (lo, hi) = (v, v);
        if (scale == 2)
        {
            (lo, hi) = (new double[v.Length], new double[v.Length]);
            for (var i = 0; i < v.Length; i++)
                (lo[i], hi[i]) = (Math.Min(f[2 * i], f[2 * i + 1]), Math.Max(f[2 * i], f[2 * i + 1]));
        }
        return new Trace { C = c, Name = source, V = v, Lo = lo, Hi = hi, Fast = c.Faster(f), Rate = c.Rate / scale, Scale = scale };
    }

    // for the analyses of time and shape: they would tell those of the points, not of the signal
    static Trace Followed(Trace t, string what) =>
        !t.Fast ? t : throw new ScopeException($"{what}: {t.Name} is {t.C.FasterText}", "me reads the record memory, where the instrument has it");

    // the whole number nearest to x, halves upwards
    static int Near(double x) => (int)Math.Floor(x + 0.5);

    static double[] Sorted(IEnumerable<double> values)
    {
        var s = values.ToArray();
        Array.Sort(s);
        return s;
    }

    // the value below which the share p of the sorted values lies
    static double Q(double[] sorted, double p) => sorted[Near(p * (sorted.Length - 1))];
    static double Median(IEnumerable<double> values) => Q(Sorted(values), 0.5);

    static (double Mean, double Std) Moments(IReadOnlyList<double> x)
    {
        double sum = 0;
        foreach (var v in x)
            sum += v;
        var mean = sum / x.Count;
        double square = 0;
        foreach (var v in x)
            square += (v - mean) * (v - mean);
        return (mean, Math.Sqrt(square / x.Count));
    }

    // straight line y = a + b x by least squares; Fit: the share of the spread of y it explains ( R squared )
    static (double A, double B, double Fit) Line(IReadOnlyList<double> x, IReadOnlyList<double> y)
    {
        double mx = 0, my = 0;
        for (var i = 0; i < x.Count; i++)
        {
            mx += x[i];
            my += y[i];
        }
        mx /= x.Count;
        my /= y.Count;
        double xx = 0, xy = 0, yy = 0;
        for (var i = 0; i < x.Count; i++)
        {
            xx += (x[i] - mx) * (x[i] - mx);
            xy += (x[i] - mx) * (y[i] - my);
            yy += (y[i] - my) * (y[i] - my);
        }
        var b = xx > 0 ? xy / xx : 0;
        return (my - b * mx, b, xx > 0 && yy > 0 ? xy * xy / (xx * yy) : 1);
    }

    static Spread? Stats(IReadOnlyList<double> x)
    {
        if (x.Count == 0)
            return null;
        var s = Sorted(x);
        var (mean, std) = Moments(x);
        return new Spread(x.Count, mean, Q(s, 0.5), s[0], s[^1], std);
    }

    // rising crossings of a level, armed hyst below it, placed between the samples
    static List<double> Crossings(double[] v, double level, double hyst)
    {
        var found = new List<double>();
        var armed = false;
        for (var i = 0; i < v.Length; i++)
        {
            var x = v[i] - level;
            if (x <= -hyst)
                armed = true;
            else if (armed && x >= 0)
            {
                armed = false;
                var before = i > 0 ? v[i - 1] - level : x;
                found.Add(i > 0 && x != before ? i - 1 - before / (x - before) : i);
            }
        }
        return found;
    }

    /// <summary>The two levels a signal rests on, and the share of the samples within 15 % of the swing of them.</summary>
    readonly record struct Two(double Base, double Top, double Share)
    {
        public double A => Top - Base;
        public double Mid => (Top + Base) / 2;
    }

    // medians of the halves, apart from rare spikes, then the mean of what is near each
    static Two Settled(double[] v)
    {
        var s = Sorted(v);
        double lo = Q(s, 0.01), hi = Q(s, 0.99);
        // a signal nearly always at one level ( a short pulse on an idle line ): the percentiles miss it
        if (hi - lo < (s[^1] - s[0]) / 2)
            (lo, hi) = (s[0], s[^1]);
        var mid = (lo + hi) / 2;
        var split = 0;
        while (split < s.Length && s[split] < mid)
            split++;
        var bottom = split > 0 ? s[Near(0.5 * (split - 1))] : s[0];
        var top = split < s.Length ? s[split + Near(0.5 * (s.Length - 1 - split))] : s[^1];
        var reach = 0.1 * (top - bottom);
        double low = 0, high = 0;
        int lows = 0, highs = 0;
        foreach (var x in v)
            if (x < mid && Math.Abs(x - bottom) <= reach)
            {
                low += x;
                lows++;
            }
            else if (x >= mid && Math.Abs(x - top) <= reach)
            {
                high += x;
                highs++;
            }
        if (lows > 0)
            bottom = low / lows;
        if (highs > 0)
            top = high / highs;
        var near = 0.15 * (top - bottom);
        var on = 0;
        foreach (var x in v)
            if (Math.Abs(x - bottom) <= near || Math.Abs(x - top) <= near)
                on++;
        return new Two(bottom, top, (double)on / v.Length);
    }

    /// <summary>A change of level: At - where the middle is crossed, fractional samples; K - the first sample past it.</summary>
    readonly record struct Edge(double At, bool Rise, int K);

    // a change counts at 65 % of the swing ( 35 % downwards ), so noise at the middle makes none
    static List<Edge> Edges(double[] v, Two two)
    {
        var edges = new List<Edge>();
        double low = two.Base + 0.35 * two.A, high = two.Base + 0.65 * two.A, mid = two.Mid;
        var on = v[0] > mid;
        for (var i = 1; i < v.Length; i++)
            if (on ? v[i] <= low : v[i] >= high)
            {
                on = !on;
                var k = i;
                while (k > 1 && (on ? v[k - 1] >= mid : v[k - 1] <= mid))
                    k--;
                double a = v[k - 1], b = v[k];
                var at = a == b ? k : k - 1 + Math.Clamp((mid - a) / (b - a), 0, 1);
                if (edges.Count > 0 && at <= edges[^1].At)
                    (at, k) = (edges[^1].At + 0.001, i);
                edges.Add(new Edge(at, on, k));
            }
        return edges;
    }

    // a signal as two levels, for the analyses of time
    static (Trace T, Two Two, List<Edge> Edges) Digits(Capture c, string source, string what)
    {
        var t = Followed(Read(c, source), what);
        var two = Settled(t.V);
        if (two.A < 0.2)
            throw new ScopeException($"{what}: {source} does not move between two levels, it stays near {Units.Volts(two.Mid)}", "id tells what is on it");
        return (t, two, Edges(t.V, two));
    }

    static string S(double seconds, int digits = 4) => Units.Si(seconds, "s", digits);
    static string F(double x, int digits) => Units.Fixed(x, digits);
    static string Hz(double f, int digits = 4) => Units.Si(f, "Hz", digits);
    // volts, without a minus before nothing
    static string V(double x) => Math.Abs(x) < 0.0005 ? "0mV" : Units.Volts(x);

    // ------------------------------------------------------------------------------------------- identify

    /// <summary>What is on this line, and which commands to run next.</summary>
    public static Identity Identify(this Capture c, string? source = null)
    {
        source = (source ?? c.Source).ToLowerInvariant();
        var t = Read(c, source);
        var v = t.V;
        var sorted = Sorted(v);
        double min = sorted[0], max = sorted[^1], pp = max - min;
        var (mean, std) = Moments(v);
        var id = new Identity { Source = source };
        var levels = $"{V(min)}..{V(max)}";

        Identity Is(string kind, string what, params string[] next)
        {
            id.Kind = kind;
            if (id.Sure.Length == 0)
                id.Sure = kind is "analog" or "pulses" or "faster" ? "unknown" : kind == "eth" ? "proven" : kind is "i2c" or "midi" or "bus" ? "decoded" : "shape";
            id.Report.Line($"{source}: {what} [{id.Sure}]");
            id.Next = [.. next.Select(Codes.Line)];
            if (id.Next.Count > 0)
                id.Report.Line("  next: " + string.Join("; ", id.Next));
            return id;
        }

        if (t.Fast)
        {
            var (low, high) = (t.Lo.Min(), t.Hi.Max());
            return Is("faster", $"a signal {V(low)}..{V(high)}, {c.FasterText}: what it is, can not be told from this capture", $"c span={Units.Si(c.Seconds / 20, "s", 1)}");
        }
        // bursts of it: in those the middle of a pair is no level of the signal, and two levels told from the middles
        // would be half the real swing
        if (Bursts(t))
            return Is("faster", $"bursts of a signal faster than this time base shows, {V(t.Lo.Min())}..{V(t.Hi.Max())}: what it is, can not be told from this capture", $"c span={Units.Si(c.Seconds / 20, "s", 1)}");
        if (pp < 0.06)
        {
            if (Math.Abs(mean) < 0.3)
                return Is("nothing", $"nothing: flat at {V(mean)} ( noise {Units.Volts(pp)} pp ) - no signal, the probe not connected, or the line held low ( take a capture while the thing sends )", $"meas {source}");
            return Is("dc", $"a steady level {V(mean)}, ripple and noise {Units.Volts(pp)} pp{Ripple(t, mean, pp)}", $"rail {source}", $"levels {source}");
        }
        // a supply: much level, little change. A logic signal that rests nearly always high is told apart by its two levels
        var two = Settled(v);
        if (Math.Abs(mean) > 0.5 && pp < 0.3 * Math.Abs(mean))
            return Is("dc", $"a supply or a steady level {V(mean)} with {Units.Volts(pp)} pp of ripple or noise ( {Units.Volts(std)} rms ){Ripple(t, mean, pp)}", $"rail {source}", $"spec {source}");

        // 10BASE-T rests between its two levels: it is told by its frames, not by its shape
        if (c.Rate >= 40e6 && pp > 0.4)
        {
            var good = 0;
            try
            {
                good = Bus.Ethernet(c.Count > 2_000_000 ? c.Slice(0, 2_000_000) : c, source).Count(f => f.Fault == null);
            }
            catch (ScopeException)
            {
            }
            if (good > 0)
                return Is("eth", $"10BASE-T Ethernet, {good} frames with a right FCS, {levels}", $"eth {source}");
        }

        // gaussian noise lies anywhere, not on two levels
        var digital = two.A >= 0.2 && two.Share >= 0.75;
        var sine = digital ? null : Sine(t, min, max);
        // a sine or a triangle also dwells near its ends: it is told before the logic
        if (sine != null && sine.Value.Residual < 0.12)
            digital = false;
        else if (!digital && two.A >= 0.2 && two.Share >= 0.6)
            digital = Edges(v, two).Count >= 4;

        // logic spends next to no time half way: a distorted sine, and the hum a hanging probe picks up, do
        var halfway = two.A > 0 ? (double)v.Count(x => Math.Abs(x - two.Mid) < 0.25 * two.A) / v.Length : 0;
        var hum = digital && halfway <= 0.12 ? null : Mains(t, mean, std);
        if (halfway > 0.12 && (hum != null || sine is { Residual: < 0.3 }))
            digital = false;

        if (digital)
            return Logic(c, t, two, id, Is);

        // mains: a clean sine is told as a sine of that frequency, below
        if (hum is { } mains && !(sine is { Residual: < 0.06 } && pp <= 60))
        {
            var nominal = mains.Hz < 55 ? 50 : 60; // a few periods do not tell the mains more closely
            id.Freq = nominal;
            var big = pp > 60;
            return Is("hum", $"{(big ? "mains voltage itself" : "mains hum")}: {Hz(nominal, 3)}{(mains.Share < 0.9 ? " with harmonics or noise" : "")}, {Units.Volts(pp)} pp around {V(mean)}" +
                (big ? " - mind the ground clip, it is the protective earth" : " - picked up: the probe open, or its ground not connected"), $"spec {source}", $"meas {source}");
        }

        if (sine is { } wave)
        {
            id.Freq = wave.Hz;
            var about = $"{Hz(wave.Hz)}, {Units.Volts(pp)} pp around {V(mean)} ( {levels} ){(Math.Abs(wave.Hz - 50) < 0.4 || Math.Abs(wave.Hz - 60) < 0.4 ? " - the mains frequency" : "")}";
            // the form tells a triangle from a sine that is noisy or distorted: rms over pp 0.289 and 0.354
            var form = std / pp;
            if (wave.Residual < 0.06 || wave.Residual < 0.2 && Math.Abs(form - 0.3536) < 0.03)
                return Is("sine", $"a sine {about}", $"quality {source}", $"meas {source}", $"spec {source}");
            if (Math.Abs(form - 0.2887) < 0.015)
            {
                // over a sixteenth of the period: from one sample to the next the noise says more than the slope
                double up = 0, down = 0;
                var lag = Math.Max(1, (int)(t.Rate / wave.Hz / 16));
                for (var i = lag; i < v.Length; i++)
                    if (v[i] > v[i - lag]) up++;
                    else if (v[i] < v[i - lag]) down++;
                var saw = up > 3 * down || down > 3 * up;
                return Is(saw ? "sawtooth" : "triangle", $"a {(saw ? "sawtooth" : "triangle")} {about}", $"meas {source}", $"spec {source}");
            }
            return Is("analog", $"a repeating waveform {about}", $"spec {source}", $"odd {source}", $"jitter {source}");
        }

        // how much a sample says about the next one: none of white noise
        double together = 0, alone = 0;
        for (var i = 0; i < v.Length; i++)
        {
            alone += (v[i] - mean) * (v[i] - mean);
            if (i > 0)
                together += (v[i] - mean) * (v[i - 1] - mean);
        }
        // an input with nothing on it flickers between two or three codes of the converter: those are no levels of a signal
        var code = double.MaxValue;
        for (var i = 1; i < sorted.Length; i++)
            if (sorted[i] > sorted[i - 1] && sorted[i] - sorted[i - 1] < code)
                code = sorted[i] - sorted[i - 1];
        if (alone > 0 && together / alone < 0.6 || pp <= 3.5 * code)
            return Is("noise", $"noise: {Units.Volts(std)} rms, {Units.Volts(pp)} pp around {V(mean)}, no period ( a shorter span or an edge trigger may show what it hides )", $"spec {source}", $"levels {source}");
        var dwells = c.Levels(source);
        if (dwells.Levels.Count >= 3 && dwells.Levels.Sum(l => l.Share) >= 0.8)
            return Is("levels", $"{dwells.Levels.Count} levels it dwells at, {string.Join(' ', dwells.Levels.Take(8).Select(l => V(l.Volts)))}", $"levels {source}", $"step {source}", $"pulses {source}");
        var edges = two.A >= 0.2 ? Edges(v, two) : [];
        if (edges.Count is 1 or 2)
            return Is("step", $"a single change of level, {levels}", $"step {source}", $"wave {source}");
        return Is("analog", $"an analog signal without a steady period, {levels}", $"spec {source}", $"tf {source}", $"levels {source}", $"wave {source}");
    }

    // identify without a source: every analog input, and every logic line that moves
    static Identity Told(string source, string what)
    {
        var id = new Identity { Source = source, Kind = "bus" };
        id.Sure = what.Contains("[proven") ? "proven" : what.Contains("[decoded") ? "decoded" : "unknown";
        id.Report.Line($"{source}: {what}");
        return id;
    }

    static Identity All(Capture c, Dictionary<string, string>? known = null)
    {
        var all = new Identity { Source = "all" };
        var still = new List<string>();
        var first = true;
        var sources = c.Channels.Select(x => x.Name.ToLowerInvariant()).ToList();
        if (c.Logic != null)
            for (var line = 0; line < c.LogicLines; line++)
                if (c.Logic.Any(w => (w >> line & 1) != (c.Logic[0] >> line & 1)))
                    sources.Add($"d{line}");
                else
                    still.Add($"d{line}={c.Logic[0] >> line & 1}");
        var buses = new HashSet<string>(); // a bus of several wires is told in full once
        foreach (var source in sources)
        {
            var one = known != null && known.TryGetValue(source, out var told)
                ? Told(source, told.IndexOf(" of ", StringComparison.Ordinal) is var of and > 0 && !buses.Add(told[told.IndexOf('\n')..]) ? told[..of] + " of the same bus" : told)
                : c.Identify(source);
            all.Report.Line(one.ToString());
            all.Next.AddRange(one.Next);
            all.Parts.Add(one);
            if (first)
                (all.Kind, all.Freq, all.Duty, all.Baud, first) = (one.Kind, one.Freq, one.Duty, one.Baud, false);
        }
        if (still.Count > 0)
            all.Report.Line("still lines: " + string.Join(' ', still));
        return all;
    }

    // how far widths keep from whole bits, of one bit: 0 - all whole
    static double Off(double[] widths, double bit) => widths.Average(w => Math.Abs(w / bit - Math.Max(1, Math.Floor(w / bit + 0.5))));

    // the serial line as its widths away from rest show it. The speed found from all the pulses is pulled off by pauses of
    // odd lengths - half of it, some percent beside it: where the widths do not stand on whole bits of it, the usual
    // speeds they do stand on are tried, and the one that reads without a broken frame is taken
    static Uart Framed(Capture c, string source, double[] away, double rate)
    {
        var u = c.Uart(source);
        if (away.Length == 0 || u.Errors == 0 && Off(away, rate / u.Baud) < 0.05)
            return u;
        var best = (Read: u, Off: u.Errors * 50 <= u.Bytes.Length ? Off(away, rate / u.Baud) : double.MaxValue);
        // the slowest first: of two that fit alike it stays
        foreach (var baud in Decoders.Bauds)
        {
            if (rate / baud < 3 || Off(away, rate / baud) is var off && (off > 0.08 || off > best.Off - 0.02))
                continue;
            try
            {
                var other = c.Uart(source, baud);
                if (other.Errors * 50 <= other.Bytes.Length && other.Bytes.Length >= 2)
                    best = (other, off);
            }
            catch (ScopeException)
            {
            }
        }
        return best.Read;
    }

    // 50 or 60 Hz that makes up most of what changes: its frequency and the share of the spread a sine of it explains.
    // null: none, or the record is under two periods of it
    static (double Hz, double Share)? Mains(Trace t, double mean, double std)
    {
        var v = t.V;
        var seconds = v.Length / t.Rate;
        if (seconds < 1.8 / 50 || std <= 0)
            return null;
        // block means: noise far above the mains does not count against it
        var step = Math.Max(1, v.Length / 2000);
        if (t.Rate / step < 1000)
            step = Math.Max(1, (int)(t.Rate / 1000));
        var x = new double[v.Length / step];
        for (var i = 0; i < x.Length; i++)
        {
            double s = 0;
            for (var k = 0; k < step; k++)
                s += v[i * step + k];
            x[i] = s / step - mean;
        }
        var spread = 0.0;
        foreach (var y in x)
            spread += y * y;
        spread /= x.Length;
        if (spread <= 0)
            return null;
        var rate = t.Rate / step;
        // the share of the spread a sine of f explains: least squares, for over a few periods the sine and the cosine
        // are not apart
        double Share(double f)
        {
            double xc = 0, xs = 0, cc = 0, ss = 0, cs = 0;
            for (var i = 0; i < x.Length; i++)
            {
                var (s, co) = Math.SinCos(2 * Math.PI * f * i / rate);
                xc += x[i] * co;
                xs += x[i] * s;
                cc += co * co;
                ss += s * s;
                cs += co * s;
            }
            var d = cc * ss - cs * cs;
            return d > 0 ? (xc * xc * ss - 2 * xc * xs * cs + xs * xs * cc) / d / (x.Length * spread) : 0;
        }
        var (best, share) = (0.0, 0.0);
        foreach (var nominal in new[] { 50.0, 60.0 })
            for (var f = nominal - 1; f <= nominal + 1.001; f += 0.1)
                if (Share(f) is var got && got > share)
                    (best, share) = (f, got);
        // a peak at the end of the window is the slope of another frequency
        if (share < 0.3 || Math.Abs(Math.Abs(best - (best < 55 ? 50 : 60)) - 1) < 0.05)
            return null;
        // hum of a lamp or of a rectifier: its odd harmonics and the second carry much
        var all = share;
        foreach (var k in new[] { 2, 3, 5, 7 })
            all += Share(k * best);
        return share >= 0.5 || all >= 0.75 ? (best, share) : null;
    }

    // the ripple a rectified mains leaves on a level, when it is there
    static string Ripple(Trace t, double mean, double pp)
    {
        var at = Crossings(t.V, mean, Math.Max(pp / 5, 1e-3));
        if (at.Count < 3)
            return "";
        var periods = Sorted(at.Skip(1).Select((x, i) => x - at[i]));
        if (Q(periods, 0.75) - Q(periods, 0.25) > 0.1 * Q(periods, 0.5))
            return "";
        var hz = t.Rate * (at.Count - 1) / (at[^1] - at[0]);
        foreach (var (nominal, what) in new[] { (100.0, "full wave rectified mains"), (120, "full wave rectified mains"), (50, "the mains"), (60, "the mains") })
            if (Math.Abs(hz - nominal) < 0.02 * nominal)
                return $", ripple at {Hz(hz, 3)} ( {what} )";
        return "";
    }

    // a repeating wave: its frequency and how much of it a sine of that frequency does not explain ( 0 .. 1 )
    static (double Hz, double Residual)? Sine(Trace t, double min, double max)
    {
        var v = t.V;
        double mid = (min + max) / 2;
        var rises = Crossings(v, mid, Math.Max((max - min) / 8, 0.01));
        if (rises.Count < 3)
            return null;
        var mean = (rises[^1] - rises[0]) / (rises.Count - 1);
        var periods = Sorted(rises.Skip(1).Select((x, i) => x - rises[i]));
        if (Q(periods, 0.75) - Q(periods, 0.25) > 0.1 * Q(periods, 0.5) || mean < 4)
            return null;
        // least squares of a sine, a cosine and a level over whole periods
        int from = (int)Math.Ceiling(rises[0]), to = (int)Math.Ceiling(rises[^1]);
        double sum = 0;
        for (var i = from; i < to; i++)
            sum += v[i];
        var level = sum / (to - from);
        double re = 0, im = 0;
        for (var i = from; i < to; i++)
        {
            var a = 2 * Math.PI * i / mean;
            re += (v[i] - level) * Math.Cos(a);
            im += (v[i] - level) * Math.Sin(a);
        }
        re *= 2.0 / (to - from);
        im *= 2.0 / (to - from);
        double rest = 0, whole = 0;
        for (var i = from; i < to; i++)
        {
            var a = 2 * Math.PI * i / mean;
            var d = v[i] - level - re * Math.Cos(a) - im * Math.Sin(a);
            rest += d * d;
            whole += (v[i] - level) * (v[i] - level);
        }
        return (t.Rate / mean, whole > 0 ? Math.Sqrt(rest / whole) : 1);
    }

    delegate Identity Answer(string kind, string what, params string[] next);

    // a signal of two levels: the protocol it reads as, else clock, PWM or pulses
    static Identity Logic(Capture c, Trace t, Two two, Identity id, Func<string, string, string[], Identity> answer)
    {
        Identity Is(string kind, string what, params string[] next) => answer(kind, what, next);
        var source = id.Source;
        // the answer after a try of the decoder: as sure as asked where it reads frames and none is wrong, else a guess
        Answer Proven(string sure, Func<Decoded[]>? decoder)
        {
            var read = Array.Empty<Decoded>();
            try
            {
                read = decoder?.Invoke() ?? read;
            }
            catch (ScopeException)
            {
            }
            var good = read.Count(f => f.Fault == null);
            id.Sure = good > 0 && good * 10 >= read.Length * 9 ? sure : "guess";
            return Is;
        }
        var edges = Edges(t.V, two);
        var family = Family(two.Base, two.Top) is var named && named != "no usual logic family" ? named :
            two.Base is > -1 and < 3 && two.Top is > 9 and < 16 ? "12V levels" : "";
        // of a signal that runs out of its window the top or the base is the window's: no family is told by it
        if (c.Channels.Find(x => x.Name.Equals(source, StringComparison.OrdinalIgnoreCase)) is { Ranged: true } window && CutThere(window))
            family = "";
        var levels = $"{V(two.Base)}..{V(two.Top)}{(family.Length > 0 ? $" ( {family} )" : "")}";
        if (edges.Count < 2)
            return Is("step", $"a single change of level, {levels}", $"step {source}");
        var us = t.Rate / 1e6;

        // the whole stretches between the edges: width in samples, high or low
        var widths = new double[edges.Count - 1];
        var high = new bool[edges.Count - 1];
        for (var i = 0; i < widths.Length; i++)
            (widths[i], high[i]) = (edges[i + 1].At - edges[i].At, edges[i].Rise);
        var highs = widths.Where((_, i) => high[i]).ToArray();
        var lows = widths.Where((_, i) => !high[i]).ToArray();
        // the level the line rests at: that of its longest stretch, the cut ones at the ends too
        double longest = edges[0].At;
        var idle = !edges[0].Rise;
        for (var i = 0; i < edges.Count; i++)
        {
            var w = (i + 1 < edges.Count ? edges[i + 1].At : t.N) - edges[i].At;
            if (w > longest)
                (longest, idle) = (w, edges[i].Rise);
        }
        var rises = edges.Where(e => e.Rise).Select(e => e.At).ToArray();
        var periods = rises.Skip(1).Select((x, i) => x - rises[i]).ToArray();
        var period = periods.Length > 0 ? Median(periods) : 0;

        // addressable LEDs: a bit each 1.25 us, told by the width of its high
        if (us >= 4 && periods.Length >= 16 && highs.Length >= 16 &&
            periods.Count(p => p > 0.9 * us && p < 1.7 * us) >= 0.85 * periods.Length && highs.Count(w => w > 0.15 * us && w < 1.1 * us) >= 0.98 * highs.Length &&
            highs.Count(w => w < 0.55 * us) > 0 && highs.Count(w => w > 0.65 * us) > 0)
            return Proven("decoded", () => Bus.Ws2812(c, source))("ws2812", $"WS2812 data ( {highs.Length + 1} bits, one each {t.T(period)} ), levels {levels}", $"ws2812 {source}", $"jitter {source}");

        // DShot: frames of 16 bits, a one three times in eight of the bit longer than a zero
        if (periods.Length >= 15 && us >= 4)
        {
            var shortPeriod = Q(Sorted(periods), 0.25);
            var bit = periods.Where(p => p < 2 * shortPeriod).Average();
            var bitUs = bit / us;
            if ((Math.Abs(bitUs - 6.67) < 0.7 || Math.Abs(bitUs - 3.33) < 0.35 || Math.Abs(bitUs - 1.67) < 0.2) && highs.All(w => w > 0.25 * bit && w < 0.9 * bit))
            {
                var runs = new List<int>();
                var run = 1;
                foreach (var p in periods)
                    if (p < 2 * bit)
                        run++;
                    else
                    {
                        runs.Add(run);
                        run = 1;
                    }
                runs.Add(run);
                if (runs.Count(r => r == 16) >= Math.Max(1, runs.Count - 2))
                    return Proven("proven", () => Bus.Dshot(c, source).Frames)("dshot", $"DShot ( 16 bit frames, {Units.Si(t.Rate / bit, "bit/s", 3)} ), levels {levels}", $"dshot {source}", $"jitter {source}");
            }
        }

        // 1-wire: a long low to reset, then many short lows for the bits
        var resets = lows.Count(w => w >= 400 * us && w < 1000 * us);
        var slots = lows.Count(w => w < 130 * us);
        if (us >= 0.3 && resets > 0 && slots >= 8 * resets && slots + resets >= lows.Length - 2)
            return Proven("decoded", () => Bus.OneWire(c, source))("1-wire", $"1-wire ( reset pulses and time slots ), levels {levels}", $"onewire {source}", $"pulses {source}");

        // infrared: the NEC frame of a receiver output, or the raw carrier
        var ms = t.Rate / 1000;
        if (lows.Any(w => w > 7 * ms && w < 11 * ms) || highs.Any(w => w > 7 * ms && w < 11 * ms))
        {
            Decoded[] frames = [];
            try
            {
                frames = Bus.Nec(c, source);
            }
            catch (ScopeException)
            {
            }
            if (frames.Any(f => f.Fault == null && f.Text != "repeat")) // a repeat alone is only two pulses of its widths
                return Proven("proven", () => frames)("ir", $"infrared, NEC: {frames.First(f => f.Fault == null).Text}, levels {levels}", $"ir {source}", $"pulses {source}");
        }
        if (periods.Length >= 20 && period > 20 * us && period < 35 * us && periods.Count(p => p > 4 * period) >= 2 && periods.Count(p => Math.Abs(p - period) < 0.1 * period) >= 0.8 * periods.Length)
            return Proven("guess", null)("ir", $"an infrared carrier of {Hz(t.Rate / period, 3)} sent in bursts, levels {levels}", $"pulses {source}", $"tf {source}");

        // I2C needs its second line: try every other source that moves
        foreach (var other in Others(c, source))
            foreach (var (scl, sda) in new[] { (other, source), (source, other) })
                if (I2c(c, scl, sda) is { } found)
                    return Is("i2c", $"I2C, this line is {(sda == source ? "SDA" : "SCL")} and {other} is {(sda == source ? "SCL" : "SDA")}: {found}, levels {levels}",
                        $"i2c scl={scl} sda={sda}", $"check i2c scl={scl} sda={sda}");

        // one beat: clock, PWM, servo
        var steady = periods.Length >= 2 && periods.Count(p => Math.Abs(p - period) <= Math.Max(2, 0.03 * period)) >= periods.Length - periods.Length / 20;
        if (steady)
        {
            var duties = new List<double>();
            var k = 0;
            for (var i = 0; i + 1 < edges.Count; i++)
                if (edges[i].Rise && i + 2 < edges.Count)
                    duties.Add((edges[i + 1].At - edges[i].At) / (edges[i + 2].At - edges[i].At));
            var duty = duties.Count > 0 ? Median(duties) : 0.5;
            var seconds = period / t.Rate;
            var freq = t.Rate / period;
            (id.Freq, id.Duty) = (freq, duty);
            var on = highs.Length > 0 ? Median(highs) : 0;
            if (seconds > 2.5e-3 && seconds < 25e-3 && highs.Length > 0 && highs.All(w => w > 0.7 * ms && w < 2.3 * ms) && (duty < 0.45 || seconds > 0.01))
                return Is("servo", $"servo pulses {t.T(on)} at {Hz(freq)} ( a PWM of that frequency and width is the same thing ), levels {levels}", $"servo {source}", $"jitter {source}");
            var lo = duties.Count > 0 ? duties.Min() : duty;
            var hi = duties.Count > 0 ? duties.Max() : duty;
            var changing = hi - lo > 0.05 && (hi - lo) * period > 2.5;
            if (!changing && Math.Abs(duty - 0.5) <= 0.05)
            {
                // 'U' sent without a pause is a square of half the bit rate: said where that rate is a usual one
                var usual = new[] { 1200.0, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800, 921600 }.FirstOrDefault(b => Math.Abs(2 * freq / b - 1) < 0.012);
                return Is("square", $"a square wave {Hz(freq)}, duty {F(duty * 100, 1)} %, levels {levels}{(usual > 0 ? $"; a serial line sending only 'U' at {Units.Si(usual, "Bd")} looks the same" : "")}",
                    $"meas {source}", $"jitter {source}", $"step {source}");
            }
            return Is("pwm", $"PWM {Hz(freq)}, {(changing ? $"duty changing {F(lo * 100, 1)}..{F(hi * 100, 1)} %" : $"duty {F(duty * 100, 1)} %")}, levels {levels}",
                $"meas {source}", $"jitter {source}", $"meas {source}/duty");
        }

        if (edges.Count < 6)
            return Is("step", $"{edges.Count} changes of level, {levels}", $"step {source}", $"wave {source}");

        // UART: the widths are whole bits and the bytes have their stop bits
        try
        {
            // the rest level of the line is that of its longest stretch
            var u = Framed(c, source, [.. widths.Where((_, i) => high[i] != idle)], t.Rate);
            var bit = u.SamplesPerBit / t.Scale;
            // spikes of noise, far shorter than a bit, are not of the line: with many of them only clean text is believed
            var spiky = widths.Count(w => w / bit <= 0.25) * 10 > widths.Length;
            // away from its rest level the line stays whole bits; at rest a pause of any length follows a stop bit. The
            // bit of the standard speed too: pauses of odd lengths pull the measured one off
            var away = widths.Where((w, i) => high[i] == u.Invert && w / bit is > 0.25 and < 12).ToArray();
            var rested = widths.Where((w, i) => high[i] != u.Invert && w / bit > 0.25).ToArray();
            bool Whole(double w, double b) => Math.Abs(w / b - Math.Floor(w / b + 0.5)) < 0.2 && w > 0.6 * b;
            var bits = new[] { bit, t.Rate / u.Baud }.MaxBy(b => away.Count(w => Whole(w, b)));
            var fits = away.Length > 0 && away.Count(w => Whole(w, bits)) >= 0.9 * away.Length && rested.Count(w => w > 0.75 * bits) >= 0.95 * rested.Length;
            // widths that keep off whole bits: the speed is not well known
            var off = away.Length > 0 ? Off(away, bits) : 0.5;
            var text8 = u.Errors == 0 && u.Bytes.Length >= 8 && u.Bytes.Count(x => x is >= 32 and < 127 or 10 or 13) >= 0.95 * u.Bytes.Length;
            // every pulse away from rest one bit long: a clock, or pulses of one width, that happen to read as bytes
            var ticking = !text8 && away.Length >= 8 && away.Count(w => w < 1.4 * bits) >= 0.97 * away.Length;
            if (bit >= 3 && u.Baud >= 45 && u.Bytes.Length >= 2 && u.Errors * 50 <= u.Bytes.Length && !ticking && (spiky ? text8 : fits))
            {
                id.Baud = u.Baud;
                var text = new string([.. u.Bytes.Take(24).Select(b => b is >= 32 and < 127 ? (char)b : '.')]);
                var sbus = u.Invert && Math.Abs(u.Baud / 100_000 - 1) < 0.03;
                var crsf = Math.Abs(u.Baud / 420_000 - 1) < 0.03 || Math.Abs(u.Baud / 416_666 - 1) < 0.02;
                var midi = !u.Invert && u.Format == "8N1" && u.Errors == 0 && Math.Abs(u.Baud / 31_250 - 1) < 0.03 ? Try(Bus.Midi) : [];
                if (midi.Length >= 4 && midi.All(m => m.Fault == null))
                    return Is("midi", $"MIDI: {midi.Length} messages, the first {midi[0].Text}, levels {levels}", $"midi {source}", $"uart {source}");
                // a few bytes, or some of them broken, prove little: pulses of any kind read so now and then
                id.Sure = u.Errors == 0 && off < 0.09 && (u.Bytes.Length >= 8 || u.Bytes.Length >= 4 && fits && away.Length >= 6) ? "decoded" : "guess";
                var set = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"baud={u.Baud:0} fmt={u.Format}") + (u.Invert ? " inv=on" : "");
                return Is("uart", $"UART {Units.Si(u.Baud, "Bd")} {u.Format}{(u.Invert ? " inverted" : "")}: {u.Bytes.Length} bytes, {u.Errors} errors, \"{text}{(u.Bytes.Length > 24 ? "..." : "")}\"{(u.Also != null ? ", also fits " + u.Also : "")}, levels {levels}",
                    sbus ? $"sbus {source}" : crsf ? $"crsf {source}" : $"uart {source} {set}", $"check uart {source} {set.Replace(" inv=on", "")}",
                    string.Create(System.Globalization.CultureInfo.InvariantCulture, $"eye {source} baud={u.Baud:0}"));
            }
        }
        catch (ScopeException)
        {
        }

        // protocols of uneven pulses that prove themselves: a decoder reads them whole, and they are all there is on the line
        Decoded[] Try(Func<Capture, string, Decoded[]> decoder)
        {
            try
            {
                return decoder(c, source);
            }
            catch (ScopeException)
            {
                return [];
            }
        }
        var rc5 = Try(Bus.Rc5);
        if (rc5.Length >= 2 && edges.Count >= rc5.Length * 14 && edges.Count <= rc5.Length * 28)
            return Proven("decoded", () => rc5)("ir", $"infrared, RC5: {rc5.Length} frames, the first {rc5[0].Text}, levels {levels}", $"rc5 {source}", $"pulses {source}");
        var servo = Try(Bus.Servo);
        if (servo.Length >= 3 && !idle && servo.Count(f => f.Fault == null) * 4 >= servo.Length * 3
            && (servo[0].Text.StartsWith("PPM", StringComparison.Ordinal) || period > 12 * ms && servo.Length * 2 >= edges.Count - 2))
            return Is("servo", $"{(servo[0].Text.StartsWith("PPM", StringComparison.Ordinal) ? $"PPM, {servo.Length} frames" : $"servo pulses, {servo.Length} of them")}, the first {servo[0].Text}, levels {levels}",
                $"servo {source}", $"jitter {source}");

        // a clock that runs a byte or a word at a time
        var runsOf = new List<int>();
        var inRun = 1;
        foreach (var p in periods)
            if (p < 1.6 * period)
                inRun++;
            else
            {
                runsOf.Add(inRun);
                inRun = 1;
            }
        runsOf.Add(inRun);
        if (runsOf.Count >= 3 && runsOf[1] is 8 or 16 or 24 or 32 && runsOf.Count(r => r == runsOf[1]) >= runsOf.Count - 2)
            return Proven("guess", null)("pulses", $"a clock in bursts of {runsOf[1]} pulses at {Hz(t.Rate / period, 3)} ( SPI or a like bus ), rests {(idle ? "high" : "low")}, levels {levels}",
                $"spi clk={source} mosi=<the data line>", $"check spi clk={source} mosi=<the data line>", $"pulses {source}");

        var shortest = Q(Sorted(widths), 0.02);
        return Is("pulses", $"a pulse train without one beat: {edges.Count} edges, shortest pulse {t.T(shortest)}, longest {t.T(widths.Max())}, rests {(idle ? "high" : "low")}, levels {levels}",
            $"pulses {source}", $"bits {source} code=nrz", $"find {source} 'gap>{t.T(widths.Max() / 2)}'");
    }

    static IEnumerable<string> Others(Capture c, string source)
    {
        foreach (var x in c.Channels)
            if (!x.Name.Equals(source, StringComparison.OrdinalIgnoreCase))
                yield return x.Name.ToLowerInvariant();
        if (c.Logic != null)
            for (var line = 0; line < c.LogicLines; line++)
                if ($"d{line}" != source && c.Logic.Any(w => (w >> line & 1) != (c.Logic[0] >> line & 1)))
                    yield return $"d{line}";
    }

    // the two lines read as I2C: the clock serves only the bytes, nine a byte
    static string? I2c(Capture c, string scl, string sda)
    {
        try
        {
            var v = c[scl];
            var (low, high) = Digital.Levels(v);
            if (high - low < 0.2f || !Digital.Moves(c[sda]))
                return null;
            var messages = c.I2c(scl, sda);
            if (messages.Length == 0)
                return null;
            var clocks = Digital.Of(v).Pulses(true).Count(p => p.High && p.From > 0);
            var bytes = messages.Sum(m => 1 + m.Data.Length);
            // ( the last message may be cut by the end of the record: its bits are clocks without a whole byte )
            if (bytes < 1 || clocks < 9 * bytes || clocks > 9 * bytes + 3 * messages.Length + 9 || !messages.Any(m => m.Stopped || m.Data.Length > 0))
                return null;
            return $"{messages.Length} messages, addresses {string.Join(' ', messages.Select(m => $"0x{m.Address:X2}").Distinct().Take(8))}";
        }
        catch (ScopeException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------------------------------- step response

    // 10 and 90 % of the swing around an edge, seen rising; T90At: the sample that reached 90 %
    static (double? T10, double? T90, int At90) Around(double[] v, Two two, Edge e, int before, int after)
    {
        double W(int i) => e.Rise ? v[i] : two.Base + two.Top - v[i];
        double lo = two.Base + 0.1 * two.A, hi = two.Base + 0.9 * two.A;
        double? t10 = null, t90 = null;
        var i = e.K - 1;
        while (i > before && W(i) > lo)
            i--;
        if (i >= 0 && W(i) <= lo)
            t10 = i + (lo - W(i)) / (W(i + 1) - W(i));
        var j = e.K;
        while (j < after && W(j) < hi)
            j++;
        if (j < after)
            t90 = j - 1 + Math.Clamp((hi - W(j - 1)) / (W(j) - W(j - 1)), 0, 1);
        return (t10, t90, j);
    }

    // the levels from the ends of the stretches between the edges: from 60 to 90 % of each, where it has settled
    // Cut: the level that is nowhere at rest - the record holds a part of an edge only, and levels taken from a slope give
    // times that are wrong
    static (Two Two, double Noise, string? Cut) Tails(double[] v, List<Edge> edges, Two first)
    {
        var high = new List<double>();
        var low = new List<double>();
        var (highRests, lowRests) = (false, false);
        var swing = Math.Abs(first.Top - first.Base);
        var each = Math.Max(1, v.Length / 10_000);
        var differences = new List<double>();
        for (var i = 0; i + 1 < v.Length; i += each)
            differences.Add(Math.Abs(v[i + 1] - v[i]));
        var still = Math.Max(0.08 * swing, 4 * Median(differences));
        for (var s = 0; s <= edges.Count; s++)
        {
            var from = s == 0 ? 0 : edges[s - 1].K;
            var to = s < edges.Count ? edges[s].K : v.Length;
            var level = s == 0 ? !edges[0].Rise : edges[s - 1].Rise;
            // the flatter of two windows: before the first edge the level is where the record begins, after a change it
            // is where the ringing is over
            (int A, int B) Window(int begin, int end)
            {
                var a = from + (int)((long)(to - from) * begin / 10);
                return (a, Math.Min(to, Math.Max(a + 1, from + (int)((long)(to - from) * end / 10))));
            }
            double Drift((int A, int B) w)
            {
                if (w.B - w.A < 2)
                    return 0;
                var half = (w.A + w.B) / 2;
                return Math.Abs(Median(Some(w.A, half)) - Median(Some(half, w.B)));
            }
            IEnumerable<double> Some(int a, int b) // evenly taken, a long record has millions
            {
                for (var i = a; i < b; i += Math.Max(1, (b - a) / 2000))
                    yield return v[i];
            }
            var (early, late) = (Window(1, 4), Window(6, 9));
            var (drift, later) = (Drift(early), Drift(late));
            var pick = drift < later ? early : late;
            for (var i = pick.A; i < pick.B; i++)
                (level ? high : low).Add(v[i]);
            // between two edges the signal has been there; an end of the record holds a level when it is flat for a while
            if (s > 0 && s < edges.Count || to - from >= 8 && Math.Min(drift, later) <= still)
                (highRests, lowRests) = level ? (true, lowRests) : (highRests, true);
        }
        var top = high.Count > 0 ? Median(high) : first.Top;
        var bottom = low.Count > 0 ? Median(low) : first.Base;
        // the noise: the median distance from the level, as of a normal spread
        var off = high.Select(x => Math.Abs(x - top)).Concat(low.Select(x => Math.Abs(x - bottom))).ToArray();
        return (new Two(bottom, top, first.Share), off.Length > 0 ? 1.4826 * Median(off) : 0,
            highRests && lowRests ? null : highRests ? "low level" : lowRests ? "high level" : "low nor the high level");
    }

    /// <summary>Edges and what follows them. band: percent of the swing that counts as settled.</summary>
    public static StepResult Step(this Capture c, string? source = null, double band = 2)
    {
        var (t, first, edges) = Digits(c, (source ?? c.Source).ToLowerInvariant(), "step");
        if (edges.Count == 0)
            throw new ScopeException($"st: no edge in {t.Name}", "take a capture with the change in it: trig on the edge");
        var (two, noise, cut) = Tails(t.V, edges, first);
        edges = Edges(t.V, two);
        if (edges.Count == 0)
            throw new ScopeException($"st: no edge in {t.Name}", "take a capture with the change in it: trig on the edge");
        var v = t.V;
        var a = two.A;
        // a step stays at its levels most of the time: a ripple or a saw is at neither, and has no edges to measure
        if (cut == null && v.Count(x => Math.Abs(x - two.Base) < 0.1 * a || Math.Abs(x - two.Top) < 0.1 * a) < 0.3 * v.Length)
            throw new ScopeException($"st: {t.Name} steps between no two steady levels ( {V(v.Min())}..{V(v.Max())} )", $"m {t.Name}, ra {t.Name}, f {t.Name}");
        if (cut != null)
        {
            var piece = new StepResult { Base = two.Base, Top = two.Top, Rises = edges.Count(e => e.Rise), Falls = edges.Count(e => !e.Rise) };
            piece.Report.Line($"{t.Name}: {V(v.Min())}..{V(v.Max())} in {S(t.N / t.Rate)}, {piece.Rises} rising and {piece.Falls} falling edges");
            piece.Report.Warning($"the window does not hold the {cut} at rest: the edge is cut, rise, fall and settling can not be told from it - take a longer window with the signal flat before and after the edge");
            return piece;
        }
        var span = new (double? T10, double? T90, int At90)[edges.Count];
        for (var i = 0; i < edges.Count; i++)
            span[i] = Around(v, two, edges[i], i > 0 ? edges[i - 1].K : 0, i + 1 < edges.Count ? edges[i + 1].K : t.N);

        List<double> rise = [], fall = [], over = [], under = [], ringing = [], damping = [], settle = [], tau = [], fit = [];
        var halves = 0;
        var unsettled = 0;
        var settled = 0;
        double worst = -1, worstAt = 0;
        var threshold = Math.Max(0.01 * a, 4 * noise);
        for (var k = 0; k < edges.Count; k++)
        {
            var e = edges[k];
            var (t10, t90, at90) = span[k];
            double W(int i) => e.Rise ? v[i] : two.Base + two.Top - v[i];
            if (t10 is { } x10 && t90 is { } x90)
                (e.Rise ? rise : fall).Add((x90 - x10) / t.Rate);
            if (t90 == null)
                continue;
            // the stretch of this edge ends one edge time before the next change begins
            var end = t.N;
            if (k + 1 < edges.Count)
                end = span[k + 1].T10 is { } n10 && span[k + 1].T90 is { } n90 ? (int)Math.Floor(n10 - (n90 - n10)) : edges[k + 1].K - 1;
            if (end - at90 < 2)
                continue;

            var peak = double.MinValue;
            var peakAt = at90;
            for (var i = at90; i < end; i++)
                if (W(i) > peak)
                    (peak, peakAt) = (W(i), i);
            var beyond = Math.Max(0, (peak - two.Top) / a * 100);
            (e.Rise ? over : under).Add(beyond);
            if (beyond > worst)
                (worst, worstAt) = (beyond, peakAt);

            // the band: the last moment outside it
            var reach = band / 100 * a;
            var last = -1;
            for (var i = e.K; i < end; i++)
                if (Math.Abs(W(i) - two.Top) > reach)
                    last = i;
            if (last >= end - 1)
                unsettled++;
            else if (last >= 0)
            {
                double now = W(last) - two.Top, next = W(last + 1) - two.Top;
                var bound = now > 0 ? reach : -reach;
                settle.Add((last + (now == next ? 0 : (now - bound) / (now - next)) - e.At) / t.Rate);
                settled++;
            }

            // ringing: the half waves about the new level, from the first one beyond it
            var sign = 0;
            double amplitude = 0;
            var tops = new List<(double Size, double At)>();
            var zeros = new List<double>();
            var topAt = 0.0;
            double Zero(int from)
            {
                // the last change of sign before the sample
                var i = from;
                while (i > e.K && (W(i - 1) - two.Top >= 0) == (W(from) - two.Top >= 0))
                    i--;
                double p = W(i - 1) - two.Top, q = W(i) - two.Top;
                return p == q ? i : i - 1 + p / (p - q);
            }
            for (var i = e.K; i < end; i++)
            {
                var r = W(i) - two.Top;
                if (sign == 0)
                {
                    if (r > threshold)
                    {
                        (sign, amplitude, topAt) = (1, r, i);
                        zeros.Add(Zero(i));
                    }
                }
                else if (r * sign < -threshold)
                {
                    tops.Add((amplitude, topAt));
                    zeros.Add(Zero(i));
                    (sign, amplitude, topAt) = (-sign, Math.Abs(r), i);
                }
                else if (r * sign > amplitude)
                    (amplitude, topAt) = (r * sign, i);
            }
            if (sign != 0 && (W(end - 1) - two.Top) * sign < 0.5 * amplitude)
                tops.Add((amplitude, topAt));
            if (tops.Count >= 2)
            {
                var half = zeros.Count >= 2 ? (zeros[^1] - zeros[0]) / (zeros.Count - 1) : tops[1].At - tops[0].At;
                if (half > 0)
                    ringing.Add(t.Rate / (2 * half));
                var (_, slope, _) = Line([.. Enumerable.Range(0, tops.Count).Select(i => (double)i)], [.. tops.Select(x => Math.Log(x.Size))]);
                if (slope < 0)
                    damping.Add(-slope / Math.Sqrt(Math.PI * Math.PI + slope * slope));
                halves = Math.Max(halves, tops.Count);
            }

            // an exponential: the logarithm of what is left to go falls along a straight line
            if (beyond < 3 && t10 is { } from10 && t90 is { } to90 && to90 - from10 >= 5)
            {
                List<double> x = [], y = [];
                for (var i = (int)Math.Ceiling(from10); i <= (int)Math.Floor(to90); i++)
                    if (two.Top - W(i) > 0.02 * a)
                    {
                        x.Add(i);
                        y.Add(Math.Log(two.Top - W(i)));
                    }
                if (x.Count >= 5)
                {
                    var (_, slope, r2) = Line(x, y);
                    if (slope < 0)
                    {
                        tau.Add(-1 / slope / t.Rate);
                        fit.Add(r2);
                    }
                }
            }
        }

        var result = new StepResult
        {
            Base = two.Base, Top = two.Top, Rises = edges.Count(e => e.Rise), Falls = edges.Count(e => !e.Rise),
            RiseTime = rise.Count > 0 ? Median(rise) : null, FallTime = fall.Count > 0 ? Median(fall) : null,
            Overshoot = over.Count > 0 ? Median(over) : null, Undershoot = under.Count > 0 ? Median(under) : null,
            RingHz = ringing.Count > 0 ? Median(ringing) : null, Damping = damping.Count > 0 ? Median(damping) : null,
            Settling = settle.Count > 0 ? Median(settle) : null,
        };
        var report = result.Report;
        report.Line($"{t.Name}: {V(two.Base)} <-> {V(two.Top)} ( swing {V(a)} ), {result.Rises} rising and {result.Falls} falling edges, noise on the levels {V(noise)} rms");
        string Times(List<double> x)
        {
            var s = Sorted(x);
            if (Q(s, 0.5) * t.Rate < 3) // the samples do not show how fast it is
                return $"<{S(3 / t.Rate)} ( samples {S(1 / t.Rate, 3)} apart )";
            return $"{S(Q(s, 0.5))}" + (x.Count > 1 ? $" ( {x.Count} edges, {S(s[0])}..{S(s[^1])} )" : "");
        }
        if (rise.Count > 0)
            report.Line($"rise 10-90 %: {Times(rise)}");
        if (fall.Count > 0)
            report.Line($"fall 90-10 %: {Times(fall)}");
        if (rise.Count + fall.Count == 0)
            report.Line("no edge is whole from 10 to 90 %: a longer record, or the levels are not reached");
        var floor = 3 * noise / a * 100;
        string Beyond(List<double> x) => Median(x) < Math.Max(floor, 0.5) ? "none above the noise" : $"{F(Median(x), 1)} % of the swing" + (x.Count > 1 ? $" ( worst {F(x.Max(), 1)} % )" : "");
        if (over.Count > 0)
            report.Line($"overshoot ( after rising ): {Beyond(over)}");
        if (under.Count > 0)
            report.Line($"undershoot ( after falling ): {Beyond(under)}");
        if (result.RingHz is { } hz)
            report.Line($"ringing {Hz(hz)}" + (result.Damping is { } z ? $", damping ratio {F(z, 2)}" : "") + $" ( {halves} half waves )");
        if (settle.Count > 0)
            report.Line($"settling to +-{F(band, 1)} % of the swing: {S(result.Settling!.Value)} after the middle of the edge" + (settle.Count > 1 ? $" ( worst {S(settle.Max())} )" : ""));
        if (unsettled > 0)
            report.Line($"not settled to +-{F(band, 1)} % before the next change at {unsettled} of {unsettled + settled} edges" + (3 * noise > band / 100 * a ? " ( the noise is larger than the band: band= wider )" : ""));
        if (tau.Count > 0 && Median(fit) >= 0.995)
        {
            result.Tau = Median(tau);
            report.Line($"exponential edge ( RC-like ): tau={S(result.Tau.Value)}, corner {Hz(1 / (2 * Math.PI * result.Tau.Value))} ( fit {F(Median(fit), 4)} )");
        }
        var fastest = rise.Concat(fall).DefaultIfEmpty(double.MaxValue).Min();
        if (fastest * t.Rate < 3)
            report.Warning($"an edge takes under 3 samples ( {S(1 / t.Rate, 3)} each ): it is faster than this rate shows, raise rate=");
        if (worst > Math.Max(15, floor))
            report.Warning($"{F(worst, 0)} % of the swing beyond the level: with a long ground clip of the probe this shows too; if it stays with a short one, a series resistor at the driver",
                new Place(t.Time(worstAt - 2), t.Time(worstAt + 2), Text: $"overshoot {F(worst, 0)} %"));
        else if (worst > Math.Max(1, floor))
            report.Places.Add(new Place(t.Time(worstAt - 2), t.Time(worstAt + 2), Text: $"furthest beyond the level {F(worst, 1)} %"));
        for (var i = 0; i < edges.Count; i++)
            if (span[i].T10 is { } p10 && span[i].T90 is { } p90)
            {
                report.Places.Add(new Place(t.Time(p10), t.Time(p90), Text: $"{(edges[i].Rise ? "rise" : "fall")} {t.T(p90 - p10)}"));
                break;
            }
        if (result.RingHz != null)
            report.Line($"next: tf {t.Name}");
        return result;
    }

    // ------------------------------------------------------------------------------------------- a supply

    /// <summary>A supply rail: mean, ripple, dips and spikes, start-up. nominal and tol ( percent ) judge it; thr - volts
    /// from the median that make an event.</summary>
    public static RailResult Rail(this Capture c, string? source = null, double? nominal = null, double tol = 5, double? thr = null)
    {
        var t = Read(c, (source ?? c.Source).ToLowerInvariant());
        var v = t.V;
        // of a peak-detect record the levels are those of the lowest and highest values: the middle of the two of an
        // instant would take off the ripple and the spikes it is there to keep
        var (bottoms, tops) = (t.Lo, t.Hi);
        var n = t.N;
        var result = new RailResult { Min = bottoms.Min(), Max = tops.Max() };
        var report = result.Report;

        // start-up: the record begins far under the level it ends at
        var final = Median(v.Skip(n / 2));
        var head = Math.Max(5, n / 200);
        double begin = 0;
        for (var i = 0; i < Math.Min(head, n); i++)
            begin += v[i];
        begin /= Math.Min(head, n);
        var start = 0;
        var starting = Math.Abs(final) > 0.3 && begin * Math.Sign(final) < 0.5 * Math.Abs(final);
        string? rising = null;
        if (starting)
        {
            var up = Math.Sign(final);
            var band = tol / 100 * Math.Abs(final);
            int First(double share)
            {
                for (var i = 0; i < n; i++)
                    if (v[i] * up >= share * Math.Abs(final))
                        return i;
                return -1;
            }
            int i10 = First(0.1), i90 = First(0.9);
            var hold = Math.Max(20, n / 50);
            var ready = -1;
            var inside = 0;
            for (var i = Math.Max(0, i10); i < n; i++)
            {
                inside = Math.Abs(v[i] - final) <= band ? inside + 1 : 0;
                if (inside >= hold)
                {
                    ready = i - inside + 1;
                    break;
                }
            }
            if (i10 >= 0 && ready >= 0)
            {
                // the figures of the rail begin one start-up time later, when its tail is over ( a quarter of the rest stays )
                start = Math.Min(ready + (ready - i10), n - Math.Max(16, (n - ready) / 4));
                start = Math.Clamp(start, ready, n - 8);
                result.StartUp = (ready - i10) / t.Rate;
                double peak = double.MinValue;
                for (var i = i10; i < n && i < ready + hold; i++)
                    peak = Math.Max(peak, v[i] * up);
                var beyond = Math.Max(0, (peak - Math.Abs(final)) / Math.Abs(final) * 100);
                rising = $"start-up: from 10 % of the level to within {F(tol, 0)} % in {S(result.StartUp.Value)}" + (i90 >= 0 ? $" ( 10-90 % {S((i90 - i10) / t.Rate)} )" : "") +
                         $", begins at t={Report.At(t.Time(i10))}, overshoot {F(beyond, 1)} %";
                report.Places.Add(new Place(t.Time(i10), t.Time(ready), Text: $"start-up {S(result.StartUp.Value)}"));
            }
            else
                rising = $"the level is not reached and held: it does not settle within {F(tol, 0)} % of {Units.Volts(final)} for {S(hold / t.Rate)}";
        }

        var rest = new double[n - start];
        Array.Copy(v, start, rest, 0, rest.Length);
        var sorted = Sorted(rest);
        result.Median = Q(sorted, 0.5);
        result.Mean = Moments(rest).Mean;
        var sortedLow = Sorted(bottoms.Skip(start));
        var sortedHigh = Sorted(tops.Skip(start));
        result.Min = sortedLow[0];
        result.Max = sortedHigh[^1];

        // events: what lies far beyond the usual spread of the middle 80 %
        var code = Measure.CodeStep(c[t.Name]);
        var floor = Math.Max(0.02, 3 * code);
        double p10 = Q(sortedLow, 0.1), p90 = Q(sortedHigh, 0.9), margin = Math.Max(1.5 * (p90 - p10), floor);
        double under = thr is { } d ? result.Median - d : p10 - margin, above = thr is { } u ? result.Median + u : p90 + margin;
        var gap = Math.Max(10, n / 1000);
        var events = new List<(int From, int To, double Extreme, bool Dip)>();
        for (var i = start; i < n; i++)
        {
            var dip = bottoms[i] < under;
            if (!dip && tops[i] <= above)
                continue;
            var at = dip ? bottoms[i] : tops[i];
            if (events.Count > 0 && events[^1].Dip == dip && i - events[^1].To < gap)
                events[^1] = (events[^1].From, i + 1, dip ? Math.Min(events[^1].Extreme, at) : Math.Max(events[^1].Extreme, at), dip);
            else
                events.Add((i, i + 1, at, dip));
        }
        result.Events = [.. events.Select(e => new RailEvent(t.Time(e.From), t.Time(e.To), e.Extreme, e.Dip))];

        // ripple: the samples outside the events
        var outside = new bool[n];
        foreach (var e in events)
            for (var i = e.From; i < e.To; i++)
                outside[i] = true;
        var clean = new List<int>(n - start);
        for (var i = start; i < n; i++)
            if (!outside[i])
                clean.Add(i);
        if (clean.Count < 2)
            clean = [.. Enumerable.Range(start, n - start)];
        var level = clean.Average(i => v[i]);
        var rms = Math.Sqrt(clean.Average(i => ((bottoms[i] - level) * (bottoms[i] - level) + (tops[i] - level) * (tops[i] - level)) / 2));
        double bottom = clean.Min(i => bottoms[i]), top = clean.Max(i => tops[i]);
        (result.RipplePp, result.RippleRms) = (top - bottom, rms);

        // its frequency: crossings of the mean that keep a beat
        if (result.RipplePp >= Math.Max(2 * code, 0.002) && !t.Fast)
        {
            var smooth = new double[n - start];
            for (var i = start; i < n; i++)
                smooth[i - start] = outside[i] ? level : v[i];
            var rises = Crossings(smooth, level, 0.25 * result.RipplePp);
            if (rises.Count >= 3)
            {
                var periods = Sorted(rises.Skip(1).Select((x, i) => x - rises[i]));
                if (Q(periods, 0.75) - Q(periods, 0.25) <= 0.2 * Q(periods, 0.5) && Q(periods, 0.5) >= 3)
                {
                    // the periods of the beat: an event that hid one is not counted
                    var usual = Q(periods, 0.5);
                    result.RippleHz = t.Rate / periods.Where(p => Math.Abs(p - usual) <= 0.2 * usual).Average();
                }
            }
        }

        report.Line($"{t.Name}: mean {Fine(result.Mean)} ( median {Fine(result.Median)} ), min {Fine(result.Min)}, max {Fine(result.Max)}" + (starting && result.StartUp != null ? ", after the start-up" : ""));
        // what a few steps of the converter make is the noise of the range, not the ripple of the rail
        var step = c.Channels.Find(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase)) is { Ranged: true } held ? (held.High - held.Low) / 256 : 0;
        if (step > 0 && result.RipplePp <= 4.5 * step)
            report.Line($"ripple: not measured - {Units.Volts(result.RipplePp)} pp is the noise of this range ( a step is {Units.Volts((float)step)} ), a smaller ripple is hidden in it -> " +
                        (c.AcCoupled(t.Name) ? "a finer range" : $"ch {t.Name} coupling=ac and a finer range ( then ra {t.Name} )"));
        else
            report.Line($"ripple: {Units.Volts(result.RipplePp)} pp, {Units.Volts(result.RippleRms)} rms" + (result.RippleHz is { } f ? $", {Hz(f)}" :
                        t.Fast ? $", faster than the points follow ( one every {S(1 / t.Rate, 2)} ): its frequency is not told" : ", no steady frequency ( f shows its lines )") +
                        (events.Count > 0 ? " ( without the dips and spikes )" : ""));
        if (result.RippleHz == null && !t.Fast && c.Seconds < 0.03)
            report.Warning($"the record is {S(c.Seconds, 2)}: a slower ripple ( mains, 10 ms ) does not show in it, take c span=40ms too");
        if (rising != null)
            report.Line(rising);
        var dips = events.Count(e => e.Dip);
        report.Line(events.Count == 0 ? "no single dip or spike outside the ripple" :
            $"dips: {dips}, spikes: {events.Count - dips} ( beyond {Fine(under)} .. {Fine(above)} )" + (events.Count > 8 ? ", the 8 deepest:" : ":"));
        foreach (var e in events.OrderByDescending(e => Math.Abs(e.Extreme - result.Median)).Take(8).OrderBy(e => e.From))
        {
            var what = $"{(e.Dip ? "dip" : "spike")} to {Fine(e.Extreme)} for {t.T(e.To - e.From)}";
            report.Line($"  t={Report.At(t.Time(e.From))} {what}");
            if (report.Places.Count < 16)
                report.Places.Add(new Place(t.Time(e.From), t.Time(e.To), Text: what));
        }

        if (nominal is { } nom)
        {
            double low = nom - Math.Abs(nom) * tol / 100, high = nom + Math.Abs(nom) * tol / 100;
            var off = (result.Mean / nom - 1) * 100;
            if (result.Mean < low || result.Mean > high)
                report.Problem($"the mean {Fine(result.Mean)} is {F(off, 1)} % off {Fine(nom)}: beyond +-{F(tol, 0)} %");
            else
                report.Ok($"the mean is {F(off, 1)} % off {Fine(nom)}, within +-{F(tol, 0)} %");
            if (result.Min < low)
                report.Problem($"it falls to {Fine(result.Min)}, under {Fine(low)}");
            if (result.Max > high)
                report.Problem($"it rises to {Fine(result.Max)}, over {Fine(high)}");
            if (result.Min >= low && result.Max <= high)
                report.Ok($"every sample{(starting ? " after the start-up" : "")} is within {Fine(low)} .. {Fine(high)}");
        }
        // a fault: where else it happens, by a limit a dip can cross - the nominal one, else just under what the ripple reaches
        var limit = nominal is { } wanted ? wanted - Math.Abs(wanted) * tol / 100 : bottom - Math.Max(0.1 * result.RipplePp, 2 * floor);
        if (report.Problems > 0)
            report.Line($"next: fd {t.Name} 'v<{F(limit, 3)}'");
        else if (nominal != null)
            report.Seen(c.Seconds, $"wait for a dip: tg mode=single src={t.Name} edge=fall level={F(limit, 3)}V, then sn wait=60 while the board works");
        return result;
    }

    // volts with the digits a rail needs
    static string Fine(double x) => Math.Abs(x) < 0.00005 ? "0.0mV" : Math.Abs(x) < 0.0995 ? $"{F(x * 1000, 1)}mV" : $"{F(x, 3)}V";

    // ------------------------------------------------------------------------------------------- jitter

    static string Told(Spread s) => $"mean {S(s.Mean, 6)}, min {S(s.Min, 6)}, max {S(s.Max, 6)}, rms {S(s.Rms, 3)}, pp {S(s.Max - s.Min, 3)} ( {s.Count} )";

    static void Histogram(Report report, IReadOnlyList<double> seconds, double rate)
    {
        double min = seconds.Min(), max = seconds.Max();
        if ((max - min) * rate < 0.05)
        {
            report.Line($"  all {seconds.Count} are {S(min, 6)}");
            return;
        }
        const int bins = 10;
        var count = new int[bins];
        foreach (var x in seconds)
            count[Math.Min(bins - 1, (int)((x - min) / (max - min) * bins))]++;
        var most = count.Max();
        for (var i = 0; i < bins; i++)
            report.Line($"  {S(min + (max - min) * i / bins, 6),10} {count[i],6} {new string('#', count[i] == 0 ? 0 : Math.Max(1, Near(40.0 * count[i] / most)))}");
    }

    /// <summary>Periods and pulse widths of a repeating signal.</summary>
    public static JitterResult Jitter(this Capture c, string? source = null, bool histogram = false)
    {
        var (t, _, edges) = Digits(c, (source ?? c.Source).ToLowerInvariant(), "jitter");
        var rises = edges.Where(e => e.Rise).Select(e => e.At).ToArray();
        if (rises.Length < 4)
            throw new ScopeException($"ji: too few periods of {t.Name} here ( {Math.Max(0, rises.Length - 1)}; three are the least )", "a longer record");
        List<double> periods = [], starts = [], highs = [], lows = [];
        var long_ = new List<(double From, double To)>();
        var all = rises.Skip(1).Select((x, i) => x - rises[i]).ToArray();
        var usual = Median(all);
        List<int> index = [];
        for (var i = 0; i + 1 < rises.Length; i++)
        {
            if (t.Broken(rises[i], rises[i + 1]))
                continue;
            if (rises[i + 1] - rises[i] > 1.5 * usual)
            {
                long_.Add((rises[i], rises[i + 1]));
                continue;
            }
            periods.Add((rises[i + 1] - rises[i]) / t.Rate);
            starts.Add(rises[i] / t.Rate);
            index.Add(i);
        }
        for (var i = 0; i + 1 < edges.Count; i++)
            if (!t.Broken(edges[i].At, edges[i + 1].At) && edges[i + 1].At - edges[i].At <= 1.5 * usual)
                (edges[i].Rise ? highs : lows).Add((edges[i + 1].At - edges[i].At) / t.Rate);
        if (periods.Count < 3)
            throw new ScopeException($"ji: {t.Name} has no run of periods alike", "pu shows its widths");

        var result = new JitterResult { Period = Stats(periods), High = Stats(highs), Low = Stats(lows) };
        var report = result.Report;
        double square = 0;
        var pairs = 0;
        for (var i = 1; i < periods.Count; i++)
            if (index[i] == index[i - 1] + 1)
            {
                var d = periods[i] - periods[i - 1];
                square += d * d;
                result.CycleMax = Math.Max(result.CycleMax, Math.Abs(d));
                pairs++;
            }
        result.CycleRms = pairs > 0 ? Math.Sqrt(square / pairs) : 0;
        var (_, slope, _) = Line(starts, periods);
        result.Drift = slope * (starts[^1] - starts[0]);
        var p = result.Period!;
        report.Line($"{t.Name}: {Hz(1 / p.Mean, 6)}, one sample is {S(1 / t.Rate, 3)}");
        report.Line($"period: {Told(p)}");
        if (result.High is { } h)
            report.Line($"high:   {Told(h)}");
        if (result.Low is { } l)
            report.Line($"low:    {Told(l)}");
        report.Line($"cycle to cycle: rms {S(result.CycleRms, 3)}, largest {S(result.CycleMax, 3)}");
        report.Line($"drift: the period changes by {(result.Drift >= 0 ? "+" : "")}{S(result.Drift, 3)} over the capture ( {F(result.Drift / p.Mean * 1e6, 0)} ppm, a straight line through all )");
        if (long_.Count == 0 && periods.Count == rises.Length - 1)
        {
            var x = Enumerable.Range(0, rises.Length).Select(i => (double)i).ToArray();
            var y = rises.Select(r => r / t.Rate).ToArray();
            var (a, b, _) = Line(x, y);
            var off = y.Select((value, i) => value - a - b * i).ToArray();
            (result.TieRms, result.TiePp) = (Math.Sqrt(off.Sum(o => o * o) / off.Length), off.Max() - off.Min());
            report.Line($"against a steady clock of {Hz(1 / b, 6)} the rising edges are off {S(result.TieRms.Value, 3)} rms, {S(result.TiePp.Value, 3)} pp");
        }
        else if (long_.Count > 0)
        {
            report.Line($"{long_.Count} periods over 1.5 of the usual ( pauses or missing pulses ) are left out, the first at t={Report.At(t.Time(long_[0].From))}");
            report.Places.Add(new Place(t.Time(long_[0].From), t.Time(long_[0].To), Text: $"period {t.T(long_[0].To - long_[0].From)}"));
        }
        if (histogram)
        {
            report.Line("periods:");
            Histogram(report, periods, t.Rate);
        }
        var longest = periods.IndexOf(p.Max);
        var shortest = periods.IndexOf(p.Min);
        foreach (var (i, name) in new[] { (longest, "longest"), (shortest, "shortest") })
            report.Places.Add(new Place(t.Time(starts[i] * t.Rate), t.Time((starts[i] + periods[i]) * t.Rate), Text: $"{name} period {S(periods[i], 5)}"));
        return result;
    }

    // ------------------------------------------------------------------------------------------- timing of two

    /// <summary>From each edge of a to the next edge of b. edges: "rise,fall" - of a, of b ( rise, fall, any ); null - the
    /// four pairs of rise and fall, with the overlaps.</summary>
    public static TimingResult Timing(this Capture c, string a = "ch1", string b = "ch2", string? edges = null)
    {
        var (ta, _, ea) = Digits(c, a.ToLowerInvariant(), "timing");
        var (tb, _, eb) = Digits(c, b.ToLowerInvariant(), "timing");
        var result = new TimingResult();
        var report = result.Report;
        if (ea.Count == 0 || eb.Count == 0)
            throw new ScopeException($"tm: no edge in {(ea.Count == 0 ? ta.Name : tb.Name)}", "a longer record");

        string[] kinds = ["rise", "fall", "any"];
        var chosen = new List<(string A, string B)> { ("rise", "rise"), ("rise", "fall"), ("fall", "rise"), ("fall", "fall") };
        if (edges != null)
        {
            var parts = edges.ToLowerInvariant().Split(',');
            if (parts.Length > 2 || parts.Any(x => !kinds.Contains(x)))
                throw new ScopeException($"tm: bad edges={edges}", "rise, fall or any, for a then b: edges=rise,fall");
            chosen = [(parts[0], parts[^1])];
        }
        static bool Of(Edge e, string kind) => kind == "any" || e.Rise == (kind == "rise");

        report.Line($"delay from each edge of {ta.Name} to the next of {tb.Name} ( one sample is {S(1 / ta.Rate, 3)} ):");
        var listed = new List<double>();
        var places = new List<(double From, double Delay)>();
        foreach (var (ka, kb) in chosen)
        {
            var from = ea.Where(e => Of(e, ka)).ToArray();
            var to = eb.Where(e => Of(e, kb)).ToArray();
            var delays = new List<double>();
            var unanswered = 0;
            var at = 0;
            for (var i = 0; i < from.Length; i++)
            {
                // an edge half a sample before counts as the same moment
                while (at < to.Length && to[at].At < from[i].At - 0.5)
                    at++;
                if (at == to.Length || i + 1 < from.Length && from[i + 1].At < to[at].At || ta.Broken(from[i].At, to[at].At))
                {
                    unanswered++;
                    continue;
                }
                var delay = (to[at].At - from[i].At) / ta.Rate;
                delays.Add(delay);
                if (result.Pairs.Count == 0)
                    places.Add((from[i].At, delay));
            }
            if (from.Length == 0 || to.Length == 0)
                continue;
            var stats = Stats(delays);
            result.Pairs.Add(new Delays(ka, kb, stats, unanswered));
            report.Line($"  {ta.Name} {ka,-4} -> {tb.Name} {kb,-4}: " + (stats == null ? $"no pair ( {unanswered} edges without an answer )" :
                $"min {S(stats.Min)}, median {S(stats.Median)}, max {S(stats.Max)}, rms {S(stats.Rms, 3)} ( {stats.Count}{(unanswered > 0 ? $", {unanswered} without an answer" : "")} )"));
            if (chosen.Count == 1)
                listed = delays;
        }
        if (listed.Count > 1)
            Histogram(report, listed, ta.Rate);

        if (edges == null)
        {
            // the stretches between any change of either: both high, both low
            var changes = ea.Select(e => (e.At, A: true, e.Rise)).Concat(eb.Select(e => (e.At, A: false, e.Rise))).OrderBy(x => x.At).ToArray();
            bool onA = !ea[0].Rise, onB = !eb[0].Rise;
            List<double> high = [], low = [];
            var highSince = double.NaN;
            var lowSince = double.NaN;
            (double From, double To) worst = (0, 0);
            foreach (var (at, isA, rise) in changes)
            {
                if (isA) onA = rise;
                else onB = rise;
                if (onA && onB)
                    highSince = double.IsNaN(highSince) ? at : highSince;
                else if (!double.IsNaN(highSince))
                {
                    high.Add((at - highSince) / ta.Rate);
                    if (at - highSince > worst.To - worst.From)
                        worst = (highSince, at);
                    highSince = double.NaN;
                }
                if (!onA && !onB)
                    lowSince = double.IsNaN(lowSince) ? at : lowSince;
                else if (!double.IsNaN(lowSince))
                {
                    low.Add((at - lowSince) / ta.Rate);
                    lowSince = double.NaN;
                }
            }
            (result.BothHigh, result.BothLow) = (Stats(high), Stats(low));
            string Both(Spread? s, List<double> x) => s == null ? "never" : $"{s.Count} times, min {S(s.Min)}, median {S(s.Median)}, max {S(s.Max)}, {F(100 * x.Sum() / (ta.N / ta.Rate), 2)} % of the record";
            report.Line($"both high ( overlap ): {Both(result.BothHigh, high)}");
            report.Line($"both low ( dead time of a pair that works in turn ): {Both(result.BothLow, low)}");
            if (result.BothHigh != null)
                report.Places.Add(new Place(ta.Time(worst.From), ta.Time(worst.To), Text: $"both high {ta.T(worst.To - worst.From)}"));
        }
        if (places.Count > 0)
        {
            var (min, max) = (places.MinBy(x => x.Delay), places.MaxBy(x => x.Delay));
            report.Places.Add(new Place(ta.Time(min.From), ta.Time(min.From + min.Delay * ta.Rate), Text: $"shortest delay {S(min.Delay)}"));
            report.Places.Add(new Place(ta.Time(max.From), ta.Time(max.From + max.Delay * ta.Rate), Text: $"longest delay {S(max.Delay)}"));
        }
        return result;
    }

    // ------------------------------------------------------------------------------------------- phase and gain

    /// <summary>Two signals of one frequency: the phase and the gain of b against a, by their fundamentals.</summary>
    public static PhaseResult Phase(this Capture c, string a = "ch1", string b = "ch2")
    {
        (a, b) = (a.ToLowerInvariant(), b.ToLowerInvariant());
        if (Switching(c, a, b) is { } phases)
            return phases;
        (double Hz, double First, double Last, bool Even) Beat(string source)
        {
            var t = Followed(Read(c, source), "ph");
            var sorted = Sorted(t.V);
            var pp = sorted[^1] - sorted[0];
            var rises = pp < 0.01 ? [] : Crossings(t.V, (sorted[^1] + sorted[0]) / 2, pp / 8);
            return rises.Count < 3 ? throw new ScopeException($"ph: {source} has no two whole periods ( {Units.Volts(pp)} pp )", "a longer record, or a larger signal")
                : (t.Rate * (rises.Count - 1) / (rises[^1] - rises[0]), rises[0] * t.Scale, rises[^1] * t.Scale, Even(rises));
        }
        static bool Even(List<double> rises)
        {
            var mean = (rises[^1] - rises[0]) / (rises.Count - 1);
            return rises.Skip(1).Select((r, i) => r - rises[i]).All(d => Math.Abs(d - mean) <= mean * 0.05);
        }
        var x = Beat(a);
        var y = Beat(b);
        if (!x.Even || !y.Even || Math.Abs(y.Hz / x.Hz - 1) > 0.02)
        {
            // noise, hum and spikes add or take crossings: then the fundamentals of the spectra say what repeats
            var (p, q) = (c.Spectrum(a).F0?.Hz ?? x.Hz, c.Spectrum(b).F0?.Hz ?? y.Hz);
            var periods = Math.Floor(c[a].Length / c.Rate * p);
            if (Math.Abs(q / p - 1) > 0.02 || periods < 2)
                throw new ScopeException($"ph: not one frequency: {a} {Hz(p, 5)}, {b} {Hz(q, 5)}", "both must repeat at the same rate; f shows the lines of each");
            x = (p, 0, periods / p * c.Rate, false);
        }
        // whole periods of a, both over the same samples
        int from = (int)Math.Ceiling(x.First), to = (int)Math.Ceiling(x.Last);
        var one = Measure.Tone(c[a].AsSpan(from, to - from), c.Rate, x.Hz);
        var two = Measure.Tone(c[b].AsSpan(from, to - from), c.Rate, x.Hz);
        var degrees = two.Degrees - one.Degrees;
        degrees -= 360 * Math.Floor((degrees + 180) / 360);
        var result = new PhaseResult { Hz = x.Hz, AmplitudeA = one.Volts, AmplitudeB = two.Volts, Degrees = degrees };
        result.Gain = one.Volts > 0 ? two.Volts / one.Volts : double.NaN;
        result.GainDb = 20 * Math.Log10(result.Gain);
        var report = result.Report;
        report.Line($"{b} against {a} at {Hz(x.Hz, 5)} ( the fundamental of each, over {Near((to - from) * x.Hz / c.Rate)} periods )");
        report.Line($"amplitude: {a} {Units.Volts(one.Volts)}, {b} {Units.Volts(two.Volts)}; gain {F(result.Gain, 3)} = {F(result.GainDb, 2)} dB");
        var shift = Math.Abs(degrees) / 360 / x.Hz;
        report.Line($"phase: {(degrees >= 0 ? "+" : "")}{F(degrees, 1)} deg: " +
                    (Math.Abs(degrees) < 0.5 ? "in step" : Math.Abs(degrees) > 179.5 ? "opposite" : $"{b} {(degrees < 0 ? "lags" : "leads")} {a} by {F(Math.Abs(degrees), 1)} deg = {S(shift)}"));
        return result;
    }

    /// <summary>ph of two switching lines ( the phases of a regulator, two drivers ): frequency, on time, shift, and the
    /// one that does not switch. null: neither is one, they are compared as sines.</summary>
    static PhaseResult? Switching(Capture c, string a, string b)
    {
        (bool Two, double Pp, double High, List<double> Rises, double Duty, double Hz) Of(string source)
        {
            var t = Followed(Read(c, source), "ph");
            var sorted = Sorted(t.V);
            var (low, high) = (Q(sorted, 0.01), Q(sorted, 0.99));
            var pp = high - low;
            // two levels: most samples lie near one of them ( a sine has about half there )
            var two = pp > 0.05 && t.V.Count(v => v < low + 0.15 * pp || v > high - 0.15 * pp) > 0.75 * t.V.Length;
            var rises = two ? Crossings(t.V, (high + low) / 2, pp / 4) : [];
            if (rises.Count < 3)
                return (false, pp, high, rises, 0, 0);
            int from = (int)Math.Ceiling(rises[0]), to = (int)rises[^1];
            var on = 0;
            for (var i = from; i < to; i++)
                if (t.V[i] > (high + low) / 2)
                    on++;
            return (true, pp, high, [.. rises.Select(r => r * t.Scale / c.Rate)], (double)on / Math.Max(1, to - from), (rises.Count - 1) / ((rises[^1] - rises[0]) * t.Scale / c.Rate));
        }
        var x = Of(a);
        var y = Of(b);
        if (!x.Two && !y.Two)
            return null;
        var result = new PhaseResult();
        var report = result.Report;
        string Told(string name, double hz, double duty, double high) => $"{name}: {Hz(hz, 4)}, on {F(100 * duty, 1)} % of the period, high level {Units.Volts(high)}";
        if (!x.Two || !y.Two)
        {
            var (on, off, name, silent) = x.Two ? (x, y, a, b) : (y, x, b, a);
            // a line that moves as much without two levels may be a signal of another kind: compared as before
            if (off.Pp > 0.25 * on.Pp)
                return null;
            report.Line(Told(name, on.Hz, on.Duty, on.High));
            report.Problem($"{silent} does not switch ( {Units.Volts(off.Pp)} pp: pickup or nothing ) while {name} does: that phase or driver is dead, or the tip is not on it");
            return result;
        }
        result.Hz = x.Hz;
        report.Line(Told(a, x.Hz, x.Duty, x.High));
        report.Line(Told(b, y.Hz, y.Duty, y.High));
        if (Math.Abs(y.Hz / x.Hz - 1) > 0.02)
        {
            report.Problem($"not one frequency: the phases of one regulator switch at the same rate");
            return result;
        }
        // from each rise of a to the next of b, as a share of the period
        var period = 1 / x.Hz;
        var shifts = Sorted(x.Rises.Select(r => (y.Rises.FirstOrDefault(s => s >= r, double.NaN) - r) / period).Where(d => !double.IsNaN(d)).Select(d => d - Math.Floor(d)));
        if (shifts.Length > 0)
        {
            result.Degrees = 360 * Q(shifts, 0.5);
            report.Line($"{b} rises {Units.Si(Q(shifts, 0.5) * period, "s", 3)} after {a} = {F(result.Degrees, 0)} deg ( interleaved phases are spread evenly: 180 for two, 120 for three )");
        }
        var unlike = new List<string>();
        if (Math.Abs(y.Duty - x.Duty) > 0.2 * Math.Max(x.Duty, y.Duty))
            unlike.Add("on time");
        if (Math.Abs(y.High - x.High) > 0.2 * Math.Max(Math.Abs(x.High), Math.Abs(y.High)))
            unlike.Add("high level");
        if (unlike.Count > 0)
            report.Warning($"{a} and {b} differ in {string.Join(" and ", unlike)}: phases that share the load switch alike");
        else
            report.Ok($"{a} and {b} switch alike ( frequency, on time within 20 %, high level within 20 % )");
        return result;
    }

    // ------------------------------------------------------------------------------------------- eye

    /// <summary>A serial line of two levels folded at its bit time. Every edge sets the bit clock again, as a receiver does.</summary>
    public static EyeResult Eye(this Capture c, string? source = null, double? baud = null, bool picture = false)
    {
        var (t, two, edges) = Digits(c, (source ?? c.Source).ToLowerInvariant(), "eye");
        if (edges.Count < 8)
            throw new ScopeException($"ey: too few edges in {t.Name} ( {edges.Count}; eight are the least )", "a longer record with traffic on it");
        var v = t.V;
        var widths = edges.Skip(1).Select((e, i) => e.At - edges[i].At).ToArray();
        // the level the line rests at is that of the longest stretch: the other one never holds a pause
        double longest = edges[0].At;
        var idle = !edges[0].Rise;
        for (var i = 0; i < edges.Count; i++)
        {
            var w = (i + 1 < edges.Count ? edges[i + 1].At : t.N) - edges[i].At;
            if (w > longest)
                (longest, idle) = (w, edges[i].Rise);
        }

        double bit;
        if (baud is { } given)
            bit = t.Rate / given;
        else
        {
            var sorted = Sorted(widths.Where(w => w >= 1.5));
            if (sorted.Length == 0)
                throw new ScopeException("ey: the pulses are a sample wide", "raise rate=");
            var shortest = Q(sorted, 0.02);
            bit = sorted.Where(w => w < 1.4 * shortest).Average();
            double sum = 0, units = 0;
            foreach (var w in widths)
            {
                var k = Math.Floor(w / bit + 0.5);
                if (k >= 1 && k <= 10 && Math.Abs(w / bit - k) < 0.25)
                {
                    sum += w;
                    units += k;
                }
            }
            if (units > 0)
                bit = sum / units;
            // the pulses of the active level, against their number of bits: the slope is the bit, the rest distortion
            List<double> x = [], y = [];
            for (var i = 0; i < widths.Length; i++)
            {
                var k = Math.Floor(widths[i] / bit + 0.5);
                if (edges[i].Rise != idle && k >= 1 && k <= 10 && Math.Abs(widths[i] / bit - k) < 0.3)
                {
                    x.Add(k);
                    y.Add(widths[i]);
                }
            }
            if (x.Count >= 8 && Moments(x).Std > 0.5)
            {
                var (_, slope, _) = Line(x, y);
                if (Math.Abs(slope / bit - 1) < 0.1)
                    bit = slope;
            }
        }
        if (bit < 3)
            throw new ScopeException($"ey: {F(bit, 1)} samples a bit are too few", "raise rate= to 10 samples a bit");

        // each bit: where it begins and its level
        var bits = new List<(double From, bool High)>();
        var errors = new List<(double E, double From, double To)>();
        for (var i = 0; i < edges.Count; i++)
        {
            var high = edges[i].Rise;
            if (i + 1 == edges.Count)
            {
                if (edges[i].At + bit < t.N)
                    bits.Add((edges[i].At, high));
                continue;
            }
            var w = widths[i];
            var count = Math.Max(1, (int)Math.Floor(w / bit + 0.5));
            var whole = count;
            // a pause at the resting level may end anywhere within a bit
            if (high == idle && (count >= 2 ? Math.Abs(w - count * bit) >= 0.2 * bit : w < 0.75 * bit))
                whole = count - 1;
            for (var k = 0; k < Math.Min(whole, 12); k++)
                bits.Add((edges[i].At + k * bit, high));
            if (high != idle && count <= 12 && !t.Broken(edges[i].At, edges[i + 1].At))
                errors.Add((w - count * bit, edges[i].At, edges[i + 1].At));
        }
        if (bits.Count > 4000)
            bits = bits[..4000];
        double At(double x)
        {
            var i = Math.Clamp((int)Math.Floor(x), 0, t.N - 2);
            var f = Math.Clamp(x - i, 0, 1);
            return v[i] + (v[i + 1] - v[i]) * f;
        }
        List<double> ones = [], zeros = [];
        var worstOne = (V: double.MaxValue, At: 0.0);
        var worstZero = (V: double.MinValue, At: 0.0);
        double[] centre = [0.4, 0.45, 0.5, 0.55, 0.6];
        foreach (var (from, high) in bits)
            foreach (var p in centre)
            {
                var x = from + p * bit;
                if (x >= t.N - 1)
                    continue;
                var value = At(x);
                if (high)
                {
                    ones.Add(value);
                    if (value < worstOne.V)
                        worstOne = (value, x);
                }
                else
                {
                    zeros.Add(value);
                    if (value > worstZero.V)
                        worstZero = (value, x);
                }
            }
        if (ones.Count == 0 || zeros.Count == 0 || errors.Count == 0)
            throw new ScopeException("ey: no bits of both levels", "a record with traffic on the line");
        var (one, sigmaOne) = Moments(ones);
        var (zero, sigmaZero) = Moments(zeros);
        var deviations = errors.Select(e => e.E / t.Rate).ToArray();
        var (bias, jitter) = Moments(deviations);
        double first = Math.Min(0, deviations.Min()), last = Math.Max(0, deviations.Max());
        var result = new EyeResult
        {
            Baud = t.Rate / bit, BitTime = bit / t.Rate, Bits = bits.Count, One = one, Zero = zero,
            Height = worstOne.V - worstZero.V, Width = Math.Max(0, bit / t.Rate - (last - first)),
            JitterRms = jitter, JitterPp = deviations.Max() - deviations.Min(), Distortion = bias,
        };
        var report = result.Report;
        var nearest = Decoders.Bauds.MinBy(b => Math.Abs(Math.Log(b / result.Baud)));
        report.Line($"{t.Name}: eye of {result.Bits} bits, bit time {S(result.BitTime, 5)} = {Units.Si(result.Baud, "Bd", 5)}" +
                    (baud != null ? " ( as given )" : Math.Abs(result.Baud / nearest - 1) < 0.03 ? $" ( {Units.Si(nearest, "Bd")}, {F((result.Baud / nearest - 1) * 100, 2)} % off )" : "") +
                    $", {F(bit, 1)} samples a bit");
        report.Line($"levels in the middle of the bits: one {Units.Volts(one)} ( rms {Units.Volts(sigmaOne)} ), zero {Units.Volts(zero)} ( rms {Units.Volts(sigmaZero)} )" +
                    (sigmaOne + sigmaZero > 1e-6 ? $", Q {F((one - zero) / (sigmaOne + sigmaZero), 1)}" : ""));
        report.Line($"eye height {Units.Volts(Math.Max(0, result.Height))} ( {F(Math.Max(0, result.Height) / (one - zero) * 100, 0)} % of the swing ), " +
                    $"eye width {S(result.Width)} ( {F(result.Width / result.BitTime * 100, 0)} % of a bit )");
        report.Line($"jitter at the crossing: rms {S(result.JitterRms, 3)}, pp {S(result.JitterPp, 3)}; pulses of the active level ( {(idle ? "low" : "high")} ) are " +
                    $"{S(Math.Abs(result.Distortion), 3)} {(result.Distortion >= 0 ? "longer" : "shorter")} than whole bits");

        // the picture: from half a bit before a bit to half a bit after it
        const int columns = 64, rows = 12;
        var values = new double[bits.Count * columns];
        double lowest = double.MaxValue, highest = double.MinValue;
        var used = 0;
        for (var i = 0; i < bits.Count; i++)
        {
            var from = bits[i].From;
            if (from - 0.5 * bit < 0 || from + 1.5 * bit >= t.N - 1)
                continue;
            for (var j = 0; j < columns; j++)
            {
                var value = At(from + (-0.5 + 2.0 * (j + 0.5) / columns) * bit);
                values[used * columns + j] = value;
                lowest = Math.Min(lowest, value);
                highest = Math.Max(highest, value);
            }
            used++;
        }
        if (picture && used > 0 && highest > lowest)
        {
            var grid = new int[rows, columns];
            for (var i = 0; i < used; i++)
                for (var j = 0; j < columns; j++)
                    grid[Near((values[i * columns + j] - lowest) / (highest - lowest) * (rows - 1)), j]++;
            var most = 0;
            foreach (var n in grid)
                most = Math.Max(most, n);
            report.Line($"2 bit times a picture, the bit in the middle; top {Units.Volts(highest)}, bottom {Units.Volts(lowest)}; the darker, the more often:");
            const string shades = " .:-=+*#%@";
            for (var r = rows - 1; r >= 0; r--)
            {
                var line = new StringBuilder("  |");
                for (var j = 0; j < columns; j++)
                {
                    var n = grid[r, j];
                    line.Append(shades[n == 0 ? 0 : most <= 1 ? 9 : 1 + (int)(8 * Math.Log(n) / Math.Log(most))]);
                }
                report.Line(line.Append('|').ToString());
            }
        }

        var widest = errors.MaxBy(e => Math.Abs(e.E));
        report.Places.Add(new Place(t.Time(widest.From), t.Time(widest.To), Text: $"edge off by {S(widest.E / t.Rate, 3)}"));
        report.Places.Add(new Place(t.Time((worstOne.V - zero < one - worstZero.V ? worstOne.At : worstZero.At) - bit / 2),
            t.Time((worstOne.V - zero < one - worstZero.V ? worstOne.At : worstZero.At) + bit / 2), Text: "the most closed bit"));
        if (bit < 5)
            report.Warning("under 5 samples a bit: the eye is rough, raise rate=");
        if (result.Height <= 0)
            report.Problem("the eye is closed: in some bit a one and a zero can not be told apart - noise, a slow edge for this speed, or the wrong bit rate");
        else if (result.Height < 0.5 * (one - zero) || result.Width < 0.6 * result.BitTime)
            report.Warning("the eye is under half open in height or 60 % in width: little margin for a receiver");
        else
            report.Ok("the eye is open");
        return result;
    }

    // ------------------------------------------------------------------------------------------- purity of a sine

    /// <summary>A sine: noise, distortion, spurs and effective bits, by a spectrum with a 4 term Blackman-Harris window.</summary>
    public static QualityResult Quality(this Capture c, string? source = null)
    {
        var t = Followed(Read(c, (source ?? c.Source).ToLowerInvariant()), "qa");
        if (t.N < 64)
            throw new ScopeException($"qa: {t.N} samples are too few", "64 at least, better some thousands and ten periods or more");
        // all of the record ( up to 1M ), padded with zeros to a power of two: a cut to a power of two would leave half out
        var n = Math.Min(t.N, 1 << 20);
        var size = 64;
        while (size < n)
            size *= 2;
        double[] re = new double[size], im = new double[size];
        // the offset weighted by the window: the plain mean of a sine over a part of a period is no offset
        double mean = 0, weights = 0;
        for (var i = 0; i < n; i++)
        {
            var x = 2 * Math.PI * i / n;
            var w = 0.35875 - 0.48829 * Math.Cos(x) + 0.14128 * Math.Cos(2 * x) - 0.01168 * Math.Cos(3 * x);
            mean += w * t.V[i];
            weights += w;
        }
        mean /= weights;
        {
            var found = Measure.Spectrum([.. t.V.Take(n).Select(x => (float)x)], t.Rate);
            if (found.F0 is { } line && line.Hz * n / t.Rate < 4.9)
            {
                var hz = found.Beat ?? line.Hz;
                throw new ScopeException($"qa: only {F(hz * n / t.Rate, 1)} periods of {Hz(hz, 4)} in this record: its lines can not be told apart",
                    $"10 periods or more: c span={Units.Si(10 / hz, "s", 2)}");
            }
        }
        double window = 0;
        for (var i = 0; i < n; i++)
        {
            var x = 2 * Math.PI * i / n;
            var w = 0.35875 - 0.48829 * Math.Cos(x) + 0.14128 * Math.Cos(2 * x) - 0.01168 * Math.Cos(3 * x);
            window += w * w;
            re[i] = (t.V[i] - mean) * w;
        }
        Measure.Fft(re, im);
        var half = size / 2;
        var power = new double[half + 1];
        for (var k = 0; k <= half; k++)
            power[k] = re[k] * re[k] + im[k] * im[k];
        var lobe = (int)Math.Ceiling(4.0 * size / n); // bins of the main lobe of the window, wider with the zeros behind
        var owner = new int[half + 1]; // 0 noise, 1 DC, 2 the sine, 3 + h a harmonic
        for (var k = 0; k <= lobe; k++)
            owner[k] = 1;
        var peak = lobe + 1;
        for (var k = lobe + 1; k <= half; k++)
            if (power[k] > power[peak])
                peak = k;
        if (power[peak] <= 0)
            throw new ScopeException($"qa: {t.Name} is flat", "a sine is expected");
        double Take(int at, int who)
        {
            double sum = 0;
            for (var k = Math.Max(0, at - lobe); k <= Math.Min(half, at + lobe); k++)
                if (owner[k] == 0)
                {
                    owner[k] = who;
                    sum += power[k];
                }
            return sum;
        }
        // the top of a line between the bins, by a parabola through the logarithms
        double Top(int k)
        {
            if (k < 1 || k >= half)
                return k;
            double a = Math.Log(power[k - 1] + 1e-30), b = Math.Log(power[k] + 1e-30), d = Math.Log(power[k + 1] + 1e-30), bend = a - 2 * b + d;
            return k + (bend < 0 ? Math.Clamp((a - d) / 2 / bend, -0.5, 0.5) : 0);
        }
        var bin = Top(peak);
        var f0 = bin * t.Rate / size;
        var signal = Take(peak, 2);
        var result = new QualityResult { Hz = f0, Amplitude = 2 * Math.Sqrt(signal / (size * window)) };
        var report = result.Report;
        double distortion = 0;
        // above h9 only a line that stands out of the noise counts, as in f
        var ordered = (double[])power.Clone();
        Array.Sort(ordered);
        var floor = ordered[ordered.Length / 2];
        for (var h = 2; h <= 40; h++)
        {
            if (h > 9 && h * bin >= half)
                break;
            var at = h * bin % size;
            if (at > half)
                at = size - at;
            var near = Near(at);
            var best = -1;
            var reach = Math.Max(2, lobe / 2);
            for (var k = Math.Max(0, near - reach); k <= Math.Min(half, near + reach); k++)
                if (owner[k] == 0 && (best < 0 || power[k] > power[best]))
                    best = k;
            if (best < 0 || Math.Abs(best - peak) <= 2 * lobe || best <= 2 * lobe)
                continue;
            if (h > 9 && !(power[best] > 36 * floor && power[best] > 1e-6 * power[peak] && power[best] >= power[Math.Max(0, best - 1)] && power[best] >= power[Math.Min(half, best + 1)]))
                continue;
            var p = Take(best, 3 + h);
            distortion += p;
            result.Harmonics.Add((h, at * t.Rate / size, 10 * Math.Log10(p / signal + 1e-30)));
        }
        double noise = 0;
        var free = 0;
        for (var k = 0; k <= half; k++)
            if (owner[k] == 0)
            {
                noise += power[k];
                free++;
            }
        // the bins taken away hold noise too: as much as the others on average
        noise = free > 0 ? noise * (half - lobe) / free : 0;
        noise = Math.Max(noise, signal * 1e-20);
        // the strongest line that is not the sine
        var spur = -1;
        for (var k = 2 * lobe + 1; k <= half; k++)
            if (Math.Abs(k - peak) > 2 * lobe && (spur < 0 || power[k] > power[spur]))
                spur = k;
        double spurPower = 0;
        for (var k = Math.Max(0, spur - lobe); spur >= 0 && k <= Math.Min(half, spur + lobe); k++)
            spurPower += power[k];
        result.SpurHz = spur >= 0 ? Top(spur) * t.Rate / size : 0;
        result.Sfdr = 10 * Math.Log10(signal / Math.Max(spurPower, signal * 1e-20));
        result.Snr = 10 * Math.Log10(signal / noise);
        result.Sinad = 10 * Math.Log10(signal / (noise + distortion));
        result.ThdDb = 10 * Math.Log10(distortion / signal + 1e-30);
        result.ThdPercent = 100 * Math.Sqrt(distortion / signal);
        result.Enob = (result.Sinad - 1.76) / 6.02;
        result.NoiseRms = Math.Sqrt(2 * noise / (size * window));
        var channel = c.Channels.Find(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase));
        double low = t.V.Min(), high = t.V.Max();
        if (channel != null && channel.High - channel.Low < 1e6 && result.Amplitude > 0)
            result.EnobFullScale = result.Enob + Math.Log2((channel.High - channel.Low) / (2 * result.Amplitude));

        var periods = f0 * n / t.Rate;
        report.Line($"{t.Name}: {Hz(f0, 6)}, amplitude {Fine(result.Amplitude)} around {Fine(mean)}; {n} samples, {F(periods, 1)} periods, bins of {Hz(t.Rate / size, 3)}");
        report.Line($"SNR {F(result.Snr, 1)} dB, SINAD {F(result.Sinad, 1)} dB, THD {F(result.ThdDb, 1)} dB = {F(result.ThdPercent, result.ThdPercent < 1 ? 3 : 2)} %, SFDR {F(result.Sfdr, 1)} dB");
        report.Line($"effective bits {F(result.Enob, 2)} of this amplitude" + (result.EnobFullScale is { } full ? $", {F(full, 2)} of the full range of the input" : "") + $"; noise {Fine(result.NoiseRms)} rms");
        var strong = result.Harmonics.Where(h => h.Db > -50).Select(h => $"h{h.Order}={F(h.Db, 1)}dB").ToList();
        report.Line("harmonics: " + (result.Harmonics.Count == 0 ? "none can be told ( they fall on the sine or on DC )" :
            string.Join(' ', strong) + (strong.Count < result.Harmonics.Count ? $"{(strong.Count > 0 ? ", " : "")}the others under -50dB" : "")));
        var order = spur >= 0 && owner[spur] >= 3 ? owner[spur] - 3 : 0;
        report.Line($"strongest spur: {Hz(result.SpurHz, 5)}, {F(-result.Sfdr, 1)} dB{(order > 0 ? $" ( harmonic {order} )" : " ( not a harmonic: interference or a clock )")}");
        if (periods < 8)
            report.Warning($"only {F(periods, 1)} periods: the lines are not apart enough, take a longer record");
        if (channel != null && channel.High - channel.Low < 1e6 && (high >= channel.High - (channel.High - channel.Low) / 500 || low <= channel.Low + (channel.High - channel.Low) / 500 && channel.Low < -0.05))
            report.Warning("the signal touches the end of the input range: clipped, the numbers are of the clipping");
        if (result.Sinad < 10)
            report.Warning("most of the power is not one sine: quality is meant for a sine");
        return result;
    }

    // ------------------------------------------------------------------------------------------- levels

    /// <summary>The levels the signal dwells at ( the peaks of its histogram ), least - percent of the time a level needs.</summary>
    public static LevelsResult Levels(this Capture c, string? source = null, double least = 2)
    {
        var t = Read(c, (source ?? c.Source).ToLowerInvariant());
        var v = t.Scale == 1 ? t.V : [.. t.Lo, .. t.Hi];
        var result = new LevelsResult();
        var report = result.Report;
        double min = v.Min(), max = v.Max(), pp = max - min;
        if (pp < 0.03)
        {
            result.Levels.Add(new Level(Moments(v).Mean, 1));
        }
        else
        {
            // bins of a two hundredth of the range, a whole number of converter steps
            var code = Measure.CodeStep(c[t.Name]);
            var width = pp / 200;
            if (code > pp / 1000)
                width = code * Math.Ceiling(pp / 200 / code - 1e-6);
            var count = (int)Math.Floor(pp / width + 0.5) + 1;
            var h = new double[count];
            foreach (var x in v)
                h[Math.Min(count - 1, Near((x - min) / width))]++;
            // smoothed over 1.5 % of the range: values that a near whole number of samples a period repeats do not stand
            // out as levels. A few dozen values in all ( a logic line, a coarse converter ) are each a level of their own
            var few = count <= 33;
            var passes = few ? 0 : Near(2 * Math.Pow(0.015 * count, 2));
            for (var pass = 0; pass < passes; pass++)
            {
                var s = new double[count];
                for (var i = 0; i < count; i++)
                    s[i] = ((i > 0 ? h[i - 1] : 0) + 2 * h[i] + (i + 1 < count ? h[i + 1] : 0)) / 4;
                h = s;
            }
            // peaks, two of them one unless the valley between is under half of the lower
            var peaks = new List<int>();
            for (var i = 0; i < count; i++)
                if (h[i] > 0 && (few || (i == 0 || h[i] > h[i - 1]) && (i == count - 1 || h[i] >= h[i + 1])))
                {
                    if (!few && peaks.Count > 0)
                    {
                        var last = peaks[^1];
                        var valley = double.MaxValue;
                        for (var k = last; k <= i; k++)
                            valley = Math.Min(valley, h[k]);
                        if (valley > 0.5 * Math.Min(h[last], h[i]))
                        {
                            if (h[i] > h[last])
                                peaks[^1] = i;
                            continue;
                        }
                    }
                    peaks.Add(i);
                }
            // the share of each: the samples near it
            var reach = few ? Math.Min(0.05 * pp, 0.45 * width) : 0.05 * pp;
            var centres = new List<(double Volts, int Count)>();
            foreach (var p in peaks)
            {
                var at = min + p * width;
                for (var round = 0; round < 2; round++)
                {
                    double sum = 0;
                    var n = 0;
                    foreach (var x in v)
                        if (Math.Abs(x - at) <= reach)
                        {
                            sum += x;
                            n++;
                        }
                    if (n > 0)
                        at = sum / n;
                }
                var near = 0;
                foreach (var x in v)
                    if (Math.Abs(x - at) <= reach)
                        near++;
                centres.Add((at, near));
            }
            foreach (var (volts, n) in centres.OrderByDescending(x => x.Count))
                if (100.0 * n / v.Length >= least && result.Levels.All(l => Math.Abs(l.Volts - volts) > reach))
                    result.Levels.Add(new Level(volts, (double)n / v.Length));
            result.Levels.Sort((a, b) => a.Volts.CompareTo(b.Volts));
        }

        var total = result.Levels.Sum(l => l.Share);
        report.Line($"{t.Name}: {V(min)}..{V(max)}, {result.Levels.Count} level{(result.Levels.Count == 1 ? "" : "s")} it dwells at");
        foreach (var l in result.Levels.Take(16))
            report.Line($"  {Fine(l.Volts),9}  {F(l.Share * 100, 1),5} % of the time");
        if (result.Levels.Count > 0)
            report.Line($"on the way between them: {F(Math.Max(0, 1 - total) * 100, 1)} %");
        if (result.Levels.Count < 2)
        {
            report.Line(pp < 0.06 ? "a single steady level" : "no two levels: this is not logic");
            return result;
        }
        if (total < 0.5)
        {
            report.Line("most of the time it is between levels: an analog waveform, no logic family is told of it");
            return result;
        }
        double lo = result.Levels[0].Volts, hi = result.Levels[^1].Volts;
        result.Family = Family(lo, hi);
        report.Line($"logic: low {Fine(lo)}, high {Fine(hi)}, swing {Fine(hi - lo)}: {result.Family}");
        if (lo > -0.5 && lo < 1.5 && hi > 1 && hi < 6)
        {
            // what inputs read these levels with certainty: low at most VIL, high at least VIH
            (string Name, double Low, double High, double Most)[] inputs =
            [
                ("1.8V CMOS", 0.63, 1.17, 2.0), ("2.5V CMOS", 0.7, 1.7, 2.8), ("3.3V CMOS / LVTTL", 0.8, 2.0, 3.6), ("5V TTL", 0.8, 2.0, 5.5), ("5V CMOS", 1.5, 3.5, 5.5),
            ];
            var reads = inputs.Where(i => lo <= i.Low && hi >= i.High && hi <= i.Most).Select(i => i.Name).ToArray();
            var over = inputs.Where(i => hi > i.Most).Select(i => i.Name).ToArray();
            report.Line($"read surely by: {(reads.Length > 0 ? string.Join(", ", reads) : "no usual family")}" +
                        (over.Length > 0 ? $"; too high ( unless 5V tolerant ) for: {string.Join(", ", over)}" : ""));
        }
        if (result.Levels.Count > 2)
            report.Line($"{result.Levels.Count} levels: a multi level code, or a line that floats or is driven from two sides");
        return result;
    }

    static string Family(double lo, double hi)
    {
        if (lo < -3 && hi > 3)
            return "RS-232 levels";
        if (lo < -0.5 && hi > 0.5 && Math.Abs(lo + hi) < 0.3 * (hi - lo))
            return "a differential or bipolar signal ( RS-485, CAN as CAN_H-CAN_L, Ethernet )";
        if (lo >= 0.85 && lo <= 1.25 && hi >= 1.25 && hi <= 1.6)
            return "LVDS";
        if (lo >= 2.2 && lo <= 2.8 && hi >= 3.0 && hi <= 4.2)
            return "CAN_H ( against ground )";
        if (lo >= 0.9 && lo <= 2.0 && hi >= 2.2 && hi <= 2.8)
            return "CAN_L ( against ground )";
        if (lo > -0.5 && lo < 0.2 * hi)
            foreach (var (volts, name) in new (double, string)[] { (1.2, "1.2V logic"), (1.5, "1.5V logic"), (1.8, "1.8V logic"), (2.5, "2.5V logic"), (3.3, "3.3V logic"), (5.0, "5V logic") })
                if (Math.Abs(hi / volts - 1) <= 0.1)
                    return name;
        return "no usual logic family";
    }
}
