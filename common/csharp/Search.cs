// Finding things in a trace: its pulses and what their widths say, events by condition, cycles unlike the others,
// places like a given one, the delay between two signals, and what frequencies are there when. Pure.

using System.Text;

namespace AdHocScope;

/// <summary>A stretch at one level: samples From .. To ( fractional ), High or low.</summary>
public readonly record struct Pulse(double From, double To, bool High)
{
    public double Width => To - From;
}

/// <summary>A trace read as two levels.</summary>
public sealed class Digital
{
    public bool First;
    /// <summary>Positions of the level changes, fractional samples.</summary>
    public readonly List<double> Edges = [];
    /// <summary>The two levels of the signal, volts, and the middle between them.</summary>
    public float Low, High, Mid;
    public int Length;

    /// <summary>The levels of a trace without its rare spikes.</summary>
    public static (float Low, float High) Levels(float[] v)
    {
        var step = Math.Max(1, v.Length / 20000);
        var sample = new float[(v.Length + step - 1) / step];
        for (var i = 0; i < sample.Length; i++)
            sample[i] = v[i * step];
        Array.Sort(sample);
        float low = sample[sample.Length / 100], high = sample[sample.Length - 1 - sample.Length / 100];
        // a signal that is nearly always at one level ( a short pulse on an idle line ): the percentiles miss it
        if (high - low < (sample[^1] - sample[0]) / 2)
            (low, high) = (sample[0], sample[^1]);
        return (low, high);
    }

    internal const string Still = "the line does not move";

    /// <summary>The trace swings enough to have two levels.</summary>
    public static bool Moves(float[] v)
    {
        var (low, high) = Levels(v);
        return high - low >= 0.2f;
    }

    public static Digital Of(float[] v, double? level = null)
    {
        var (low, high) = Levels(v);
        var mid = (float)(level ?? (low + high) / 2);
        var band = (high - low) * 0.1f;
        if (high - low < 0.2f)
            throw new ScopeException(Still, $"it stays at {Units.Volts(low)}: check the source, the probe, and that something is being sent");
        var d = new Digital { Low = low, High = high, Mid = mid, Length = v.Length, First = v[0] > mid };
        var on = d.First;
        for (var i = 1; i < v.Length; i++)
            if (on ? v[i] < mid - band : v[i] > mid + band)
            {
                on = !on;
                // back to where the middle was crossed
                var k = i;
                while (k > 1 && (on ? v[k - 1] > mid : v[k - 1] < mid))
                    k--;
                double a = v[k - 1], b = v[k];
                var at = b == a ? k : k - 1 + Math.Clamp((mid - a) / (b - a), 0, 1);
                if (d.Edges.Count > 0 && at <= d.Edges[^1])
                    at = d.Edges[^1] + 0.001;
                d.Edges.Add(at);
            }
        return d;
    }

    /// <summary>The level at a sample.</summary>
    public bool At(double sample)
    {
        var i = Edges.BinarySearch(sample);
        var before = i >= 0 ? i + 1 : ~i;
        return First ^ (before & 1) == 1;
    }

    /// <summary>The whole stretches between edges; with ends, the cut ones at both ends too.</summary>
    public IEnumerable<Pulse> Pulses(bool ends = false)
    {
        var level = First;
        var from = 0.0;
        for (var i = 0; i <= Edges.Count; i++, level = !level)
        {
            var to = i < Edges.Count ? Edges[i] : Length;
            if (ends || i > 0 && i < Edges.Count)
                yield return new Pulse(from, to, level);
            from = to;
        }
    }

    /// <summary>The level the line rests at: that of its longest stretch.</summary>
    public bool Idle => idle ??= Pulses(true).MaxBy(p => p.Width).High;
    bool? idle; // the edges do not change after Of; a decoder asks for every data edge

    /// <summary>The time of one bit in samples, when no more than `longest` alike follow each other: the stretches between
    /// edges shortest first, a longer one counted with what is known by then. A bit that is not a whole number of samples
    /// comes out so, where the shortest stretch alone would be too short.</summary>
    public double Unit(int longest)
    {
        var unit = Shortest;
        if (unit <= 0)
            return 0;
        double width = 0;
        var count = 0;
        foreach (var w in Pulses().Select(p => p.Width).Where(w => w >= 1.5).Order())
        {
            var n = (int)Math.Floor(w / unit + 0.5);
            if (n > longest)
                break;
            if (n < 1)
                continue;
            width += w;
            count += n;
            unit = width / count;
        }
        return unit;
    }

    public double Shortest
    {
        get
        {
            var widths = Pulses().Select(p => p.Width).Where(w => w >= 1.5).Order().ToArray();
            return widths.Length == 0 ? 0 : widths[widths.Length / 50];
        }
    }
}

public static class Search
{
    // ------------------------------------------------------------------------------------------- pulse widths

    // widths that are near each other, shortest first
    static List<(double Width, double Min, double Max, int Count)> Groups(IEnumerable<double> widths)
    {
        var sorted = widths.Order().ToArray();
        var groups = new List<(double, double, double, int)>();
        for (var i = 0; i < sorted.Length;)
        {
            var j = i;
            double sum = 0;
            while (j < sorted.Length && (j == i || sorted[j] - sorted[j - 1] <= Math.Max(2.5, sorted[j - 1] * 0.12)) && sorted[j] <= sorted[i] * 1.35 + 2.5)
                sum += sorted[j++];
            groups.Add((sum / (j - i), sorted[i], sorted[j - 1], j - i));
            i = j;
        }
        return groups;
    }

    /// <summary>The widths of the pulses in groups, and what kind of coding they look like.</summary>
    public static Report Pulses(Capture c, string source, double? level = null)
    {
        var d = Digital.Of(c[source], level);
        var pulses = d.Pulses().ToArray();
        var report = new Report().Line($"{source}: {d.Edges.Count} edges, levels without spikes {Units.Volts(d.Low)}..{Units.Volts(d.High)}, threshold {Units.Volts(d.Mid)}, idle {(d.Idle ? "high" : "low")}");
        if (pulses.Length < 2)
            return report.Line("under two whole pulses: a longer record");
        string T(double samples) => Units.Si(samples / c.Rate, "s", 4);
        foreach (var high in new[] { true, false })
        {
            var groups = Groups(pulses.Where(p => p.High == high).Select(p => p.Width));
            report.Line($"{(high ? "high" : "low ")}: " + string.Join(", ", groups.OrderByDescending(g => g.Count).Take(8).OrderBy(g => g.Width)
                .Select(g => $"{T(g.Width)} x{g.Count}" + (g.Max - g.Min > g.Width * 0.08 + 2 ? $" ({T(g.Min)}..{T(g.Max)})" : ""))) +
                (groups.Count > 8 ? $", {groups.Count} groups in all" : ""));
        }
        foreach (var high in new[] { true, false })
        {
            var mine = pulses.Where(p => p.High == high).ToArray();
            if (mine.Length == 0)
                continue;
            var (least, most) = (mine.MinBy(p => p.Width), mine.MaxBy(p => p.Width));
            report.Line($"{(high ? "high" : "low ")} of the whole record: shortest {T(least.Width)} at t={Report.At(c.Time(least.From))}, longest {T(most.Width)} at t={Report.At(c.Time(most.From))}");
        }
        if (pulses.Length < 8)
            return report;

        // what the widths are multiples of
        var short_ = Groups(pulses.Select(p => p.Width)).Where(g => g.Count >= Math.Max(2, pulses.Length / 50)).ToList();
        if (short_.Count == 0)
            return report.Line("coding: no width repeats - noise, an analog signal, or a record too short");
        var unit = short_[0].Width;
        var inside = pulses.Where(p => p.Width < unit * 12).Select(p => p.Width / unit).ToArray();
        // refine: the mean unit over all pulses that are a whole number of it
        var whole = inside.Where(k => Math.Abs(k - Math.Round(k)) < 0.22 && k > 0.5).ToArray();
        if (whole.Length > 0)
            unit *= whole.Sum() / whole.Sum(k => Math.Round(k));
        var fit = inside.Length == 0 ? 0 : (double)whole.Length / inside.Length;
        var multiples = whole.Select(k => (int)Math.Round(k)).Distinct().Order().ToArray();

        var rises = d.Pulses().Where(p => p.High).Select(p => p.From).ToArray();
        var periods = rises.Zip(rises.Skip(1), (a, b) => b - a).Order().ToArray();
        var steady = periods.Length > 4 && periods[periods.Length * 3 / 4] - periods[periods.Length / 4] < periods[periods.Length / 2] * 0.1;
        var highs = Groups(pulses.Where(p => p.High).Select(p => p.Width)).Where(g => g.Count > 1).ToList();

        var baud = c.Rate / unit;
        // a protocol that id tells by its frames goes before any guess from the widths
        var told = level == null ? c.Identify(source) : null;
        if (told is { Kind: "uart" or "midi" or "eth" or "ir" or "dshot" or "ws2812" or "1-wire" or "i2c" or "servo" })
            report.Line("coding: " + told.Report.ToString().Split('\n')[0][(told.Source.Length + 2)..] + (told.Next.Count > 0 ? ": " + string.Join(" | ", told.Next.Where(n => !n.StartsWith("pu ", StringComparison.Ordinal))) : ""));
        else if (unit < 2.5)
            report.Line("coding: not told, the pulses are sampled too coarsely");
        else if (steady && highs.Count >= 2)
            report.Line($"coding: a steady bit period {T(periods[periods.Length / 2])} with {highs.Count} high widths - pulse width coding ( WS2812 or a like one ): bi {source} code=pwm");
        else if (steady && highs.Count == 1)
            report.Line($"coding: a plain clock or PWM, {Units.Si(c.Rate / periods[periods.Length / 2], "Hz")}");
        else if (fit > 0.95 && multiples.Length == 2 && multiples[0] == 1 && multiples[1] == 2)
            report.Line($"coding: widths of one and two units of {T(unit)} only - Manchester or biphase ( bit rate {Units.Si(baud / 2, "Hz")} ): bi {source} code=man | diffman");
        else if (fit > 0.9 && multiples.Length > 2)
            report.Line($"coding: whole multiples of {T(unit)} - NRZ like UART or CAN, {Units.Si(baud, "Bd")}: ua {source} | ca {source} | bi {source} code=nrz");
        else if (multiples.Length <= 4 && fit >= 0.8)
            report.Line($"coding: unit {T(unit)} ( {Units.Si(baud, "Bd")} ), widths in units {string.Join(' ', multiples)}, {Units.Fixed(fit * 100, 0)}% fit");
        else
            report.Line("coding: the widths keep no common unit");
        if (unit < 4)
            report.Warning($"only {Units.Fixed(unit, 1)} samples in the shortest width: raise rate=");
        return report;
    }

    // ------------------------------------------------------------------------------------------- events by condition

    public const string Conditions = "high<2us high>.. low<.. low>.. pulse<.. period<.. period>.. gap>1ms slow>1us runt v>3.5 v<-0.2 rise fall edge";

    /// <summary>Every place that meets a condition.</summary>
    public static Report Find(Capture c, string source, IReadOnlyList<string> conditions, int limit = 10, double? level = null)
    {
        var v = c[source];
        var report = new Report();
        foreach (var condition in conditions)
        {
            var found = Found(c, v, condition, level);

            report.Line($"{condition}: {found.Count} found" + (found.Count > limit ? $", the first {limit}" : ""));
            foreach (var (from, to, what) in found.Take(limit))
            {
                report.Line($"  t={Report.At(c.Time(from))} {what}");
                if (report.Places.Count < 16)
                    report.Places.Add(new Place(c.Time(from), c.Time(from) + Math.Max(to - from, 1) / c.Rate, Text: what));
            }
        }
        return report;
    }

    /// <summary>Every place of the source that meets one condition, in samples.</summary>
    internal static List<(double From, double To, string What)> Found(Capture c, float[] v, string condition, double? level)
    {
        var found = new List<(double From, double To, string What)>();
        var (bottom, top) = Measure.Range(v);
        if (!condition.StartsWith('v') && top - bottom < 0.2f)
            return found;
        var at = condition.IndexOfAny(['<', '>']);
        var key = (at < 0 ? condition : condition[..at]).ToLowerInvariant();
        var less = at >= 0 && condition[at] == '<';
        var value = at < 0 ? "" : condition[(at + 1)..].TrimStart('=');
        double Time() => Units.Parse(value, 's', condition) * c.Rate;
        bool Meets(double x, double limitValue) => less ? x < limitValue : x > limitValue;
        string T(double samples) => Units.Si(samples / c.Rate, "s", 4);

        if (key == "v")
        {
            var bound = Units.Parse(value, 'v', condition);
            for (var i = 0; i < v.Length; i++)
                if (Meets(v[i], bound))
                {
                    int from = i;
                    var extreme = v[i];
                    for (; i < v.Length && Meets(v[i], bound); i++)
                        extreme = less ? Math.Min(extreme, v[i]) : Math.Max(extreme, v[i]);
                    found.Add((from, i, $"to {Units.Volts(extreme)} for {T(i - from)}"));
                }
        }
        else if (key == "runt")
        {
            var (low, high) = Digital.Levels(v);
            float a = low + (high - low) * 0.3f, b = low + (high - low) * 0.7f;
            // left one rail, and came back to it without reaching the other. It has to get well into the swing: the noise
            // of a slow edge that crosses a threshold several times comes barely past it
            var deep = (high - low) * 0.4f;
            int side = v[0] > b ? 1 : v[0] < a ? -1 : 0, left = -1;
            float reach = v[0];
            for (var i = 1; i < v.Length; i++)
            {
                var now = v[i] > b ? 1 : v[i] < a ? -1 : 0;
                if (now == 0 && side != 0 && left < 0)
                {
                    left = i;
                    reach = v[i];
                }
                if (left >= 0 && now == 0)
                    reach = side < 0 ? Math.Max(reach, v[i]) : Math.Min(reach, v[i]);
                if (now != 0)
                {
                    if (left >= 0 && now == side && (side < 0 ? reach - low : high - reach) > deep)
                        found.Add((left, i, $"reached only {Units.Volts(reach)}"));
                    side = now;
                    left = -1;
                }
            }
        }
        else
        {
            var d = Digital.Of(v, level);
            switch (key)
            {
                case "high" or "low" or "pulse":
                    foreach (var p in d.Pulses())
                        if ((key == "pulse" || p.High == (key == "high")) && Meets(p.Width, Time()))
                            found.Add((p.From, p.To, $"{(p.High ? "high" : "low")} {T(p.Width)}"));
                    break;
                case "period":
                    var rises = d.Pulses(true).Where(p => p.High && p.From > 0).Select(p => p.From).ToArray();
                    for (var i = 1; i < rises.Length; i++)
                        if (Meets(rises[i] - rises[i - 1], Time()))
                            found.Add((rises[i - 1], rises[i], $"period {T(rises[i] - rises[i - 1])}"));
                    break;
                case "gap":
                    foreach (var p in d.Pulses(true))
                        if (p.Width > Units.Parse(value, 's', condition) * c.Rate)
                            found.Add((p.From, p.To, $"quiet {(p.High ? "high" : "low")} for {T(p.Width)}"));
                    break;
                case "slow":
                    double lo = d.Low + (d.High - d.Low) * 0.1, hi = d.Low + (d.High - d.Low) * 0.9;
                    foreach (var edge in d.Edges)
                    {
                        int a = (int)edge, b = a;
                        var up = d.At(edge + 0.01);
                        while (a > 0 && (up ? v[a] > lo : v[a] < hi)) a--;
                        while (b < v.Length - 1 && (up ? v[b] < hi : v[b] > lo)) b++;
                        if (b - a > Time())
                            found.Add((a, b, $"{(up ? "rise" : "fall")} takes {T(b - a)}"));
                    }
                    break;
                case "rise" or "fall" or "edge":
                    foreach (var edge in d.Edges)
                        if (key == "edge" || d.At(edge + 0.01) == (key == "rise"))
                            found.Add((edge, edge, d.At(edge + 0.01) ? "rise" : "fall"));
                    break;
                default:
                    throw new ScopeException($"fd: unknown condition {condition}", "conditions: " + Conditions);
            }
        }
        return found;
    }

    // ------------------------------------------------------------------------------------------- the odd cycle out

    /// <summary>Every cycle against the typical one: the ones that differ most, and by how much.</summary>
    public static Report Odd(Capture c, string source, int limit = 5)
    {
        const int points = 64;
        var v = c[source];
        var (min, max) = Measure.Range(v);
        var rises = Measure.Crossings(v, (min + max) / 2.0, Measure.Hysteresis(max - min));
        if (rises.Count < 5)
            throw new ScopeException($"od: {Math.Max(0, rises.Count - 1)} cycles here, five are the least", "a longer record; for a signal without a beat use fd or lk");
        var cycles = new float[rises.Count - 1][];
        var lengths = new double[cycles.Length];
        for (var k = 0; k < cycles.Length; k++)
        {
            lengths[k] = rises[k + 1] - rises[k];
            cycles[k] = new float[points];
            for (var i = 0; i < points; i++)
            {
                var at = rises[k] + lengths[k] * i / points;
                var a = Math.Min((int)at, v.Length - 2);
                cycles[k][i] = (float)(v[a] + (v[a + 1] - v[a]) * (at - a));
            }
        }
        var typical = new float[points];
        var column = new float[cycles.Length];
        for (var i = 0; i < points; i++)
        {
            for (var k = 0; k < cycles.Length; k++)
                column[k] = cycles[k][i];
            Array.Sort(column);
            typical[i] = column[column.Length / 2];
        }
        var usual = lengths.Order().ElementAt(lengths.Length / 2);
        var scored = cycles.Select((cycle, k) =>
        {
            double square = 0, worst = 0;
            var where = 0;
            for (var i = 0; i < points; i++)
            {
                float before = typical[Math.Max(0, i - 1)], after = typical[Math.Min(points - 1, i + 1)];
                float low = Math.Min(typical[i], Math.Min(before, after)), high = Math.Max(typical[i], Math.Max(before, after));
                var d = cycle[i] < low ? cycle[i] - low : cycle[i] > high ? cycle[i] - high : 0;
                square += d * d;
                if (Math.Abs(d) > Math.Abs(worst))
                    (worst, where) = (d, i);
            }
            var shape = Math.Sqrt(square / points) / Math.Max(1e-9, max - min);
            var length = lengths[k] / usual - 1;
            return (K: k, Shape: shape, Length: length, Worst: worst, Where: where, Score: shape + Math.Max(0, Math.Abs(length) - 2.0 / usual));
        }).ToArray();
        var middle = scored.Select(s => s.Score).Order().ElementAt(scored.Length / 2);
        var odd = scored.Where(s => s.Score > Math.Max(middle * 2.5, middle + 0.03)).OrderByDescending(s => s.Score).ToArray();
        // the long cycle over the gap of a crankshaft wheel comes once a turn on purpose
        var wheel = odd.Length > 0 ? Vehicle.Wheeled(c, source) : null;
        if (wheel != null)
            odd = [.. odd.Where(s => !wheel.Within(rises[s.K], rises[s.K + 1]))];
        var report = new Report().Line($"{source}: {cycles.Length} cycles of {Units.Si(usual / c.Rate, "s", 4)}, the typical one differs from its neighbours by {Units.Fixed(middle * 100, 1)}% of the swing");
        if (wheel != null)
            report.Line(wheel.Told(source));
        if (odd.Length == 0)
            return report.Line("no cycle stands out");
        report.Line($"{odd.Length} stand out" + (odd.Length > limit ? $", the worst {limit}" : "") + ":");
        foreach (var s in odd.Take(limit))
        {
            var from = c.Time(rises[s.K]);
            var what = $"{Units.Fixed(s.Shape * 100, 1)}% off" + (Math.Abs(s.Length) > 0.02 ? $", {(s.Length > 0 ? "longer" : "shorter")} by {Units.Fixed(Math.Abs(s.Length) * 100, 1)}%" : "") +
                       $", up to {Units.Volts(s.Worst)} away, {Units.Fixed(100.0 * s.Where / points, 0)}% into the cycle";
            report.Line($"  cycle {s.K + 1} t={Report.At(from)}: {what}");
            report.Places.Add(new Place(from, from + lengths[s.K] / c.Rate, Text: what));
        }
        return report;
    }

    // ------------------------------------------------------------------------------------------- places alike

    /// <summary>Where a piece of a trace ( the template ) is met: by the correlation of the shapes, 1 - the same.</summary>
    public static Report Like(Capture c, string source, float[] template, int? skip = null, double least = 0.85, int limit = 10)
    {
        var v = c[source];
        // long ones are thinned, so that the work stays within seconds
        var thin = (int)Math.Max(1, Math.Sqrt((double)v.Length * template.Length / 2e8));
        float[] a = Thin(v, thin), b = Thin(template, thin);
        if (b.Length < 4 || b.Length > a.Length)
            throw new ScopeException("lk: the template is empty or longer than the record", "from= to= around the piece to look for");
        double mean = b.Average(x => (double)x), norm = 0;
        var shape = new double[b.Length];
        for (var i = 0; i < b.Length; i++)
        {
            shape[i] = b[i] - mean;
            norm += shape[i] * shape[i];
        }
        if (norm < 1e-9)
            throw new ScopeException("lk: the template is flat", "take a piece with a shape in it");
        var score = new float[a.Length - b.Length + 1];
        double sum = 0, square = 0;
        for (var i = 0; i < b.Length; i++)
        {
            sum += a[i];
            square += (double)a[i] * a[i];
        }
        for (var at = 0; at < score.Length; at++)
        {
            var spread = square - sum * sum / b.Length;
            if (spread > norm * 0.04) // a flat piece is like nothing
            {
                double dot = 0;
                for (var i = 0; i < b.Length; i++)
                    dot += shape[i] * a[at + i];
                score[at] = (float)(dot / Math.Sqrt(norm * spread));
            }
            if (at + b.Length < a.Length)
            {
                sum += a[at + b.Length] - a[at];
                square += (double)a[at + b.Length] * a[at + b.Length] - (double)a[at] * a[at];
            }
        }
        var found = new List<(int At, float Score)>();
        foreach (var at in Enumerable.Range(0, score.Length).Where(i => score[i] >= least).OrderByDescending(i => score[i]))
            if (found.TrueForAll(f => Math.Abs(f.At - at) > b.Length / 2))
                found.Add((at, score[at]));
        found.Sort((x, y) => x.At.CompareTo(y.At));
        if (skip is { } self)
            found.RemoveAll(f => Math.Abs(f.At * thin - self) <= template.Length / 2);
        var length = Units.Si(template.Length / c.Rate, "s", 3);
        var report = new Report().Line(skip is { } own && found.Count == 0
            ? $"{source}: only the piece itself ( t={Report.At(c.Time(own))}, {length} ): nothing else in the record is like it ( score from {Units.Fixed(least, 2)} )"
            : $"{source}: {found.Count} {(skip != null ? "other places like the piece" : "places like the template")} of {length} ( score from {Units.Fixed(least, 2)} )" + (found.Count > limit ? $", the first {limit}" : ""));
        foreach (var (at, s) in found.Take(limit))
        {
            var from = c.Time(at * thin);
            report.Line($"  t={Report.At(from)} score {Units.Fixed(s, 3)}");
            if (report.Places.Count < 16)
                report.Places.Add(new Place(from, from + template.Length / c.Rate, Text: $"like {Units.Fixed(s, 2)}"));
        }
        if (found.Count > 1)
        {
            var steps = found.Zip(found.Skip(1), (x, y) => (y.At - x.At) * thin / c.Rate).Order().ToArray();
            report.Line($"between them: {Units.Si(steps[0], "s", 4)} .. {Units.Si(steps[^1], "s", 4)}, median {Units.Si(steps[steps.Length / 2], "s", 4)}");
        }
        return report;
    }

    static float[] Thin(float[] v, int by)
    {
        if (by <= 1)
            return v;
        var o = new float[v.Length / by];
        for (var i = 0; i < o.Length; i++)
        {
            float sum = 0;
            for (var k = 0; k < by; k++)
                sum += v[i * by + k];
            o[i] = sum / by;
        }
        return o;
    }

    // ------------------------------------------------------------------------------------------- delay between two

    /// <summary>How much later b is than a, by the shift at which their shapes agree best.</summary>
    public static Report Delay(Capture c, string first, string second)
    {
        float[] x = c[first], y = c[second];
        var thin = (int)Math.Max(1, Math.Sqrt((double)x.Length * x.Length / 2 / 2e8));
        float[] a = Thin(x, thin), b = Thin(y, thin);
        var n = Math.Min(a.Length, b.Length);
        double ma = 0, mb = 0;
        for (var i = 0; i < n; i++) { ma += a[i]; mb += b[i]; }
        ma /= n;
        mb /= n;
        var reach = n / 2;
        var score = new double[2 * reach + 1];
        for (var lag = -reach; lag <= reach; lag++)
        {
            double dot = 0, na = 0, nb = 0;
            for (int i = Math.Max(0, -lag), end = Math.Min(n, n - lag); i < end; i++)
            {
                double p = a[i] - ma, q = b[i + lag] - mb;
                dot += p * q;
                na += p * p;
                nb += q * q;
            }
            score[lag + reach] = na > 0 && nb > 0 ? dot / Math.Sqrt(na * nb) : 0;
        }
        // of a periodic signal many shifts fit equally: the smallest of the good ones is told
        var top = score.Max();
        var best = -1;
        for (var k = 1; k < score.Length - 1; k++)
            if (score[k] >= top - 0.02 && score[k] >= score[k - 1] && score[k] >= score[k + 1] && (best < 0 || Math.Abs(k - reach) < Math.Abs(best - reach)))
                best = k;
        if (best < 0)
            return new Report().Line($"{second} against {first}: no shift makes them agree");
        double l = score[best - 1], m = score[best], r = score[best + 1], bend = l - 2 * m + r;
        var shift = best - reach + (bend < 0 ? (l - r) / 2 / bend : 0);
        var seconds = shift * thin / c.Rate;
        // whether the two are one signal: their sizes, and what is left of one less the other at that shift
        var by = (int)Math.Round(shift * thin);
        double sa = 0, sb = 0, aa = 0, bb = 0, left = 0;
        int from = Math.Max(0, -by), to = Math.Min(x.Length, y.Length - by), count = to - from;
        for (var i = from; i < to; i++)
        {
            double p = x[i], q = y[i + by];
            (sa, sb, aa, bb, left) = (sa + p, sb + q, aa + p * p, bb + q * q, left + (q - p) * (q - p));
        }
        var size = count > 0 && aa / count - sa / count * (sa / count) is > 0 and var spread ? Math.Sqrt(Math.Max(0, bb / count - sb / count * (sb / count)) / spread) : 0;
        return new Report().Line($"{second} is {(seconds >= 0 ? "later" : "earlier")} than {first} by {Units.Si(Math.Abs(seconds), "s", 4)} ( correlation {Units.Fixed(m, 3)}" +
                                 (m < 0.6 ? ", weak: they are not alike" : "") + $" ), {Units.Fixed(size, 2)} x its swing, {second}-{first} {Units.Volts(Math.Sqrt(left / Math.Max(1, count)))} rms");
    }

    // ------------------------------------------------------------------------------------------- time and frequency

    /// <summary>
    /// A wavelet ( Morlet ) picture: a row a frequency, a column a piece of time, a digit the strength there -
    /// 9 the strongest, each step 5 dB weaker, '.' weaker than -45 dB.
    /// </summary>
    public static Report TimeFrequency(Capture c, string source, int from, int to, int columns = 64, int rows = 12, double? lowest = null, double? highest = null)
    {
        var v = c[source].AsSpan(from, to - from).ToArray();
        var thin = Math.Max(1, v.Length / 32768);
        v = Thin(v, thin);
        var rate = c.Rate / thin;
        var n = v.Length;
        if (n < 32)
            throw new ScopeException("tf: too few samples", "a longer piece");
        var size = 1;
        while (size < 2 * n)
            size *= 2;
        double[] re = new double[size], im = new double[size];
        var mean = v.Average(x => (double)x);
        for (var i = 0; i < n; i++)
            re[i] = v[i] - mean;
        Measure.Fft(re, im);

        var top = highest ?? 0;
        var bottom = lowest ?? 0;
        if (top == 0 || bottom == 0)
        {
            // where the power is: from the lowest line that matters to a few times the strongest
            double best = 0;
            var peak = 1;
            for (var k = Math.Max(1, size / n * 2); k < size / 2; k++)
                if (re[k] * re[k] + im[k] * im[k] is var p && p > best)
                    (best, peak) = (p, k);
            var f = peak * rate / size;
            if (top == 0)
                top = Math.Min(rate / 2.5, f * 8);
            if (bottom == 0)
                bottom = Math.Max(rate / n * 4, f / 8);
        }
        if (!(bottom > 0 && top > bottom && top <= rate / 2))
            throw new ScopeException("tf: bad frequencies", $"0 < fmin < fmax <= {Units.Si(rate / 2, "Hz")}");
        columns = Math.Clamp(columns, 4, Math.Min(200, n));
        rows = Math.Clamp(rows, 2, 40);
        var power = new double[rows, columns];
        double strongest = 0;
        var frequencies = new double[rows];
        for (var r = 0; r < rows; r++)
        {
            var f = frequencies[r] = top * Math.Pow(bottom / top, (double)r / (rows - 1));
            double[] wr = new double[size], wi = new double[size];
            var sigma = f / 6; // of a Morlet wavelet of 6 cycles, in Hz
            for (var k = 1; k < size / 2; k++)
            {
                var d = (k * rate / size - f) / sigma;
                if (Math.Abs(d) > 5)
                    continue;
                var g = 2 * Math.Exp(-d * d / 2);
                wr[k] = re[k] * g;
                wi[k] = -im[k] * g; // conjugated: the forward transform then turns it back
            }
            Measure.Fft(wr, wi);
            for (var i = 0; i < n; i++)
            {
                var amplitude = Math.Sqrt(wr[i] * wr[i] + wi[i] * wi[i]) / size;
                var col = (int)((long)i * columns / n);
                power[r, col] = Math.Max(power[r, col], amplitude);
                strongest = Math.Max(strongest, amplitude);
            }
        }
        var report = new Report().Line($"{source} time-frequency: {Units.Si(n / rate / columns, "s", 3)}/col from t={Report.At(c.Time(from))}, 9 = {Units.Volts(strongest)} amplitude, a step -5dB, . under -45dB");
        for (var r = 0; r < rows; r++)
        {
            var line = new StringBuilder($"{Units.Si(frequencies[r], "Hz", 3),9} ");
            for (var col = 0; col < columns; col++)
            {
                var db = 20 * Math.Log10(power[r, col] / Math.Max(strongest, 1e-12) + 1e-12);
                line.Append(db < -45 ? '.' : (char)('0' + Math.Clamp(9 + (int)Math.Floor((db + 2.5) / 5), 0, 9)));
            }
            report.Line(line.ToString());
        }
        return report;
    }
}
