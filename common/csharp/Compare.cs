// A trace against a kept one of the same rate. A repeating logic signal is its beat, duty and levels; a single train of
// pulses is compared pulse by pulse; a wave point by point after the best shift.

namespace AdHocScope;

public sealed record Comparison(bool Pass, string Detail)
{
    public override string ToString() => (Pass ? "PASS " : "FAIL ") + Detail;
}

public static class Compare
{
    /// <summary>A word that names an input of a capture.</summary>
    internal static bool IsInput(string word) => word.Length > 1 && (word.StartsWith("ch", StringComparison.OrdinalIgnoreCase) && int.TryParse(word[2..], out _) ||
                                                                     (word[0] is 'd' or 'D') && int.TryParse(word[1..], out _));

    /// <summary>The two ends of one wire in one capture: near - where the signal is made, far - where it arrives. Told: a
    /// level lost on the way, places where only one end moves or they differ, and whether it arrives at all. tol: volts
    /// the two may differ by ( else a tenth of the swing, or what noise and the converter's step need ).</summary>
    public static Report Ends(Capture c, string near, string far, double? tol = null)
    {
        var a = Dsp.Read(c, near.ToLowerInvariant());
        var b = Dsp.Read(c, far.ToLowerInvariant());
        var n = Math.Min(a.N, b.N);
        var report = new Report();
        // columns that hold both levels stand for the middle of the two: an end that is all there would read as dead
        if (new[] { a, b }.FirstOrDefault(w => Vehicle.Coarse(w) != null || c.Faster(c[w.Name])) is { } blind)
            return report.Inconclusive($"{blind.Name} is too coarse in this capture ( a column holds both its levels, one every {blind.T(1)} ): the ends cannot be compared " +
                                       $"-> me both, then cm {a.Name} {b.Name} ( the record memory ), or a shorter tb span=");
        var qa = Dsp.Quantiles(a.V, 0.02, 0.98);
        var qb = Dsp.Quantiles(b.V, 0.02, 0.98);
        var noise = Math.Max(Dsp.Noise(a.V), Dsp.Noise(b.V));
        var (min, max) = Measure.Range(a.V);
        var (min2, max2) = Measure.Range(b.V);
        double swing = Math.Max(max - min, max2 - min2);
        var code = Math.Max(Examine.ConverterStep(c, a.Name), Examine.ConverterStep(c, b.Name));
        if (!(swing > Math.Max(0.1, Math.Max(8 * noise, 4 * code))))
            return report.Line($"{a.Name} {Units.Volts(qa[0])}..{Units.Volts(qa[1])}, {b.Name} {Units.Volts(qb[0])}..{Units.Volts(qb[1])}")
                .Inconclusive("neither end moves: capture while the signal is sent ( for a supply or a ground: ra a b max= )");
        swing = Math.Max(Math.Max(qa[1] - qa[0], qb[1] - qb[0]), swing / 2);
        var thr = tol ?? Math.Max(0.1 * swing, Math.Max(4 * noise, 3 * code));
        report.Line($"{a.Name} ( near ) {Units.Volts(qa[0])}..{Units.Volts(qa[1])}, {b.Name} ( far ) {Units.Volts(qb[0])}..{Units.Volts(qb[1])}; a difference over {Units.Volts(thr)} counts");

        // an edge a little later at one end is no difference: each end is held against the other within a skew around it
        var skew = (int)Math.Clamp(Math.Round(2e-6 * a.Rate), 1, 50);
        float Apart(Dsp.Wave x, Dsp.Wave y, int i)
        {
            float low = float.MaxValue, high = float.MinValue;
            for (var k = Math.Max(0, i - skew); k <= Math.Min(n - 1, i + skew); k++)
                (low, high) = (Math.Min(low, y.Low[k]), Math.Max(high, y.High[k]));
            return Math.Max(0, Math.Max(low - x.V[i], x.V[i] - high));
        }
        var pieces = new List<(int From, int To, float Most)>();
        float largest = 0;
        for (var i = 0; i < n; i++)
        {
            var d = Math.Max(Apart(a, b, i), Apart(b, a, i));
            largest = Math.Max(largest, d);
            if (d <= thr)
                continue;
            if (pieces.Count > 0 && i - pieces[^1].To <= 4 * skew + 2)
                pieces[^1] = (pieces[^1].From, i + 1, Math.Max(pieces[^1].Most, d));
            else
                pieces.Add((i, i + 1, d));
        }

        double swingA = qa[1] - qa[0], swingB = qb[1] - qb[0], lostHigh = qa[1] - qb[1], raisedLow = qb[0] - qa[0];
        var covered = pieces.Sum(p => (double)(p.To - p.From)) / n;
        if (swingA > 4 * thr && swingB < 0.25 * swingA)
            report.Problem($"the signal does not arrive at {b.Name} ( it moves {Units.Volts(swingB)} of {Units.Volts(swingA)} ): open wire or connector, or a short at the far end");
        else
        {
            if (lostHigh > thr)
                report.Problem($"high arrives {Units.Volts(lostHigh)} lower: resistance in the wire or connector, or a load at the far end");
            if (raisedLow > thr)
                report.Problem($"low arrives {Units.Volts(raisedLow)} higher: the ground of the far end, or resistance toward the sender");
            if (-lostHigh > thr || -raisedLow > thr)
                report.Problem($"{b.Name} has {(-lostHigh > thr ? "a higher high" : "a lower low")} than {a.Name}: a ground offset between the two ends, or the ends are given the wrong way round");
        }
        // where a level is lost the whole time, the places say the same again
        if (pieces.Count > 0 && !(report.Problems > 0 && covered > 0.2))
        {
            string Kind((int From, int To, float Most) p)
            {
                double Moves(Dsp.Wave x)
                {
                    float low = float.MaxValue, high = float.MinValue;
                    for (var k = Math.Max(0, p.From - skew - 1); k < Math.Min(n, p.To + skew + 1); k++)
                        (low, high) = (Math.Min(low, x.Low[k]), Math.Max(high, x.High[k]));
                    return high - low;
                }
                double moveA = Moves(a), moveB = Moves(b);
                return moveA > 0.5 * swing && moveB < 0.25 * swing ? $"missing at {b.Name}" :
                       moveB > 0.5 * swing && moveA < 0.25 * swing ? $"only at {b.Name}" : "differ";
            }
            var kinds = pieces.Select(Kind).ToList();
            var first = pieces[0];
            report.Problem($"{pieces.Count} place{(pieces.Count == 1 ? "" : "s")} where the ends differ, {a.T(pieces.Sum(p => (long)(p.To - p.From)))} in all: " +
                           string.Join(", ", kinds.GroupBy(k => k).Select(g => $"{g.Count()} {g.Key}")) +
                           ( kinds.Any(k => k != "differ") ? " - a wire or connector that opens, or noise it picks up: wiggle it and capture anew" : ""),
                new Place(a.Time(first.From), a.Time(first.To), Text: $"ends differ by {Units.Volts(first.Most)}"));
            foreach (var (p, kind) in pieces.Zip(kinds).OrderByDescending(x => x.First.Most * (x.First.To - x.First.From)).Take(5).OrderBy(x => x.First.From))
                report.Line($"  t={Report.At(a.Time(p.From))} {a.T(p.To - p.From)} {kind}, by {Units.Volts(p.Most)}");
        }
        if (report.Problems == 0)
        {
            report.Ok($"the same at both ends ( largest difference {Units.Volts(largest)} )");
            report.Seen(c.Seconds, $"cm {a.Name} {b.Name} again while the wire and its plugs are moved");
        }
        return report;
    }

    /// <summary>tolerance: volts a point of a wave ( or a level ) may differ by; pulse widths may differ by 5 %.</summary>
    public static Comparison Traces(Capture reference, Capture live, string? source = null, double tolerance = 0.1)
    {
        source ??= reference.Source;
        if (Math.Abs(live.Rate / reference.Rate - 1) > 0.001)
            throw new ScopeException($"different sample rates: reference {Units.Si(reference.Rate, "Hz")}, live {Units.Si(live.Rate, "Hz")}", "compare captures of one time base");
        float[] a = reference[source], b = live[source];
        Meas x = Measure.Of(a, reference.Rate), y = Measure.Of(b, live.Rate);
        var two = x.Ampl > 0.5 && a.Count(v => Math.Abs(v - x.Top) < x.Ampl * 0.12 || Math.Abs(v - x.Base) < x.Ampl * 0.12) > a.Length * 0.9;
        var wrong = new List<string>();
        if (two && x.Freq != null)
        {
            if (y.Freq == null)
                wrong.Add("no steady period now: " + Odd(live, b, y, x).Told);
            else
            {
                if (Math.Abs(y.Freq.Value / x.Freq.Value - 1) > 0.02) wrong.Add($"frequency {Units.Si(x.Freq.Value, "Hz")} -> {Units.Si(y.Freq.Value, "Hz")}");
                if (Math.Abs(y.Duty!.Value - x.Duty!.Value) > 0.02) wrong.Add($"duty {Units.Fixed(x.Duty.Value * 100, 1)}% -> {Units.Fixed(y.Duty.Value * 100, 1)}%");
                // a single wrong pulse moves neither: one the reference does not have is told by itself
                if (wrong.Count == 0 && Odd(live, b, y, x) is var odd && odd.Count > Odd(reference, a, x, x).Count)
                    wrong.Add(odd.Told);
            }
            if (Math.Abs(y.Base - x.Base) > tolerance + 0.15) wrong.Add($"low level {Units.Volts(x.Base)} -> {Units.Volts(y.Base)}");
            if (Math.Abs(y.Top - x.Top) > tolerance + 0.15) wrong.Add($"high level {Units.Volts(x.Top)} -> {Units.Volts(y.Top)}");
            return new Comparison(wrong.Count == 0, wrong.Count > 0 ? string.Join("; ", wrong) : "same frequency ( 2% ), duty ( 2 points ) and levels");
        }
        if (two)
        {
            var p = Widths(a, x);
            var q = Widths(b, y);
            // two captures of traffic begin at different places of it: the shift with the fewest differing pulses
            int shift = 0, fewest = int.MaxValue, overlap = 0, first = -1;
            var slide = Math.Min(p.Count, q.Count) / 2;
            for (var k = -slide; k <= slide && fewest > 0; k++)
            {
                int different = 0, compared = 0, at = -1;
                for (var i = Math.Max(0, -k); i < p.Count && i + k < q.Count; i++, compared++)
                    if (Math.Abs(p[i].Width - q[i + k].Width) > Math.Max(2, p[i].Width * 0.05))
                    {
                        different++;
                        if (at < 0) at = i + k;
                    }
                if (compared > 0 && (different < fewest || different == fewest && Math.Abs(k) < Math.Abs(shift)))
                    (shift, fewest, overlap, first) = (k, different, compared, at);
            }
            var n = overlap;
            if (n < Math.Min(p.Count, q.Count) / 2 || n == 0) wrong.Add("too few edges to compare: take a longer capture");
            else if (fewest > 0) wrong.Add($"{fewest} of {n} pulses differ, the first at {Units.Si(live.Time(q[first].At), "s", 3)}");
            if (Math.Abs(y.Top - x.Top) > tolerance + 0.15 || Math.Abs(y.Base - x.Base) > tolerance + 0.15) wrong.Add("levels differ");
            return new Comparison(wrong.Count == 0, wrong.Count > 0 ? string.Join("; ", wrong) : $"the same {n} pulses ( widths within 5%{(shift != 0 ? $", shifted by {shift}" : "")} ) and levels");
        }
        // point by point: by the trigger points first, then by the shift with the least squares
        var reach = Math.Min(a.Length / 4, x.Period is { } t ? (int)Math.Ceiling(t * reference.Rate / 2) : 50);
        var start = live.TriggerIndex - reference.TriggerIndex;
        var step = Math.Max(1, a.Length / 600);
        double Error(int shift)
        {
            double sum = 0;
            var count = 0;
            for (var i = 0; i < a.Length; i += step)
            {
                var j = i + shift;
                if (j >= 0 && j < b.Length)
                {
                    sum += (b[j] - a[i]) * (double)(b[j] - a[i]);
                    count++;
                }
            }
            return count > a.Length / step / 4 ? sum / count : double.PositiveInfinity;
        }
        var best = start;
        var least = Error(start);
        for (var s = start - reach; s <= start + reach; s++)
            if (Error(s) is var e && e < least)
                (best, least) = (s, e);
        double worst = 0, squares = 0;
        int where = 0, used = 0;
        for (var i = 0; i < a.Length; i++)
        {
            var j = i + best;
            if (j < 0 || j >= b.Length) continue;
            var d = b[j] - a[i];
            squares += d * (double)d;
            used++;
            if (Math.Abs(d) > Math.Abs(worst)) (worst, where) = (d, i);
        }
        return new Comparison(used > 0 && Math.Abs(worst) <= tolerance,
            $"rms difference {Units.Fixed(Math.Sqrt(squares / Math.Max(1, used)), 3)}V, max {Units.Fixed(worst, 3)}V at {Units.Si(reference.Time(where), "s", 3)} from the trigger ( tolerance {Units.Volts(tolerance)} )");
    }

    /// <summary>The pulses of a signal that lost its period, told against the period of the reference: how many are of
    /// another width, and the first of them with their places.</summary>
    static (int Count, string Told) Odd(Capture live, float[] v, Meas now, Meas was)
    {
        double high = was.WidthPlus!.Value, low = was.Period!.Value - high;
        var pulses = now.Ampl > 0.5 ? Widths(v, now) : [];
        if (pulses.Count == 0)
            return (0, "no pulses");
        var odd = new List<string>();
        var count = 0;
        foreach (var (at, width) in pulses)
        {
            var up = v[Math.Min(v.Length - 1, at + (int)(width / 2) + 1)] > (now.Top + now.Base) / 2;
            var expected = up ? high : low;
            var seconds = width / live.Rate;
            if (Math.Abs(seconds - expected) <= Math.Max(2 / live.Rate, expected * 0.05))
                continue;
            if (count++ < 5)
                odd.Add($"t={Units.Si(live.Time(at), "s", 4)} {(up ? "high" : "low")} {Units.Si(seconds, "s", 3)} for {Units.Si(expected, "s", 3)}");
        }
        return (count, count == 0 ? $"{pulses.Count} pulses of the right widths" : $"{count} of {pulses.Count} pulses differ: {string.Join(", ", odd)}{(count > 5 ? ", ..." : "")}");
    }

    static List<(int At, double Width)> Widths(float[] v, Meas m)
    {
        var mid = (m.Top + m.Base) / 2;
        var edges = Measure.Crossings(v, mid, m.Ampl / 8);
        edges.AddRange(Measure.Crossings(v, mid, m.Ampl / 8, -1));
        edges.Sort();
        var widths = new List<(int, double)>();
        for (var i = 1; i < edges.Count; i++)
            widths.Add(((int)edges[i - 1], edges[i] - edges[i - 1]));
        return widths;
    }
}

// ------------------------------------------------------------------------------------------------ a signal against a reference
//
// Not what the signal says - it may be coded or ciphered - only its pulses, their order and widths, and its levels. The
// reference is taken on a board that works, from the first change on the probe, and the board that does not is taken the
// same way. The same as the web page does it ( viewer/page/compare.ts, versus.ts ). Pure: samples in, differences out.

/// <summary>A signal from its first change on. Run i begins at Times[i] at the level First, turned over with every run;
/// the last run has no end of its own, it lasts as long as the record does. No times: the signal never changed.</summary>
public sealed class Pulses
{
    public bool First;          // the level of the first run, true - high
    public double[] Times = []; // seconds of the edges, the first one at 0
    public double Seconds;      // the record from the first edge on
    public double Sample;       // seconds between two samples: an edge is not timed closer than that
    public double Low, High;    // volts, the two levels; equal when it never changed
    public bool Quiet;          // the line was quiet before: two such records begin at the same place

    const double MinSwing = 0.3; // volts; less is noise of a level, not a pulse
    const double QuietS = 0.005;

    /// <summary>The pulses of a record. by - the levels of the reference: the other record is cut at the same voltage, so
    /// a pulse that does not reach it is missing, as it is for the chip that reads it.</summary>
    public static Pulses Of(float[] v, double rate, Pulses? by = null)
    {
        var n = v.Length;
        if (n == 0)
            throw new ScopeException("the record is empty");
        float min = float.PositiveInfinity, max = float.NegativeInfinity; // of three samples in a row the middle one: a single wild sample is no level
        for (var i = 1; i < n - 1; i++)
        {
            float a = v[i - 1], b = v[i], c = v[i + 1];
            var m = a > b ? b > c ? b : a > c ? c : a : a > c ? a : b > c ? c : b;
            if (m < min) min = m;
            if (m > max) max = m;
        }
        if (n < 3)
            min = max = v[0];
        var flat = max - min < MinSwing;
        double mid, hysteresis;
        if (by != null && by.High - by.Low >= MinSwing)
            (mid, hysteresis) = ((by.Low + by.High) / 2, (by.High - by.Low) * 0.15);
        else
            (mid, hysteresis) = ((min + max) / 2.0, flat ? double.PositiveInfinity : (max - min) * 0.15);

        var edges = new List<double>();
        bool high = v[0] > mid, first = high;
        double cross = 0, lowSum = 0, highSum = 0;
        int lows = 0, highs = 0;
        for (var i = 0; i < n; i++)
        {
            double x = v[i];
            if (i > 0)
            {
                double p = v[i - 1];
                if ((p - mid) * (x - mid) <= 0 && p != x)
                    cross = i - 1 + (mid - p) / (x - p);
            }
            if (high ? x < mid - hysteresis : x > mid + hysteresis)
            {
                high = !high;
                if (edges.Count == 0)
                    first = high;
                edges.Add(cross);
            }
            if (x > mid) { highs++; highSum += x; }
            else { lows++; lowSum += x; }
        }
        var low = lows > 0 ? lowSum / lows : highSum / highs;
        var top = highs > 0 ? highSum / highs : low;
        var from = edges.Count > 0 ? edges[0] : 0;
        var one = edges.Count == 0 && flat; // a line that never changed has one level, whichever side of the threshold it is on
        return new Pulses
        {
            First = edges.Count > 0 ? first : high,
            Times = [.. edges.Select(at => (at - from) / rate)],
            Seconds = (n - from) / rate,
            Sample = 1 / rate,
            Low = one ? (lowSum + highSum) / n : low,
            High = one ? (lowSum + highSum) / n : top,
            Quiet = from >= rate * QuietS,
        };
    }

    double Lasts(int i) => (i + 1 < Times.Length ? Times[i + 1] : Seconds) - Times[i];

    static string Time(double s) => Units.Si(s, "s", 2);

    static string Some(Pulses s, int from, int to)
    {
        var n = to - from;
        var shown = string.Join(", ", Enumerable.Range(from, Math.Min(4, n)).Select(i => Time(s.Lasts(i))));
        return n > 4 ? $"{shown} ... ( {n} )" : shown.Length > 0 ? shown : "-";
    }

    /// <summary>What a record holds, in words.</summary>
    public override string ToString() => Times.Length > 0
        ? $"{Times.Length} edges over {Time(Seconds)}, {Units.Fixed(Low, 2)} .. {Units.Fixed(High, 2)} V"
        : $"no edges: a level of {Units.Fixed(High, 2)} V";

    /// <summary>A place where the two differ: runs [RefFrom, RefTo) of the reference stand where [LiveFrom, LiveTo)
    /// stand here.</summary>
    sealed class Region
    {
        public int RefFrom, RefTo, LiveFrom, LiveTo;
    }

    const int Band = 250;       // runs one record may be ahead of the other
    const int MaxRuns = 40000;

    /// <summary>The record of the board in question against the one of the good board. tolerance: the share a pulse width
    /// may differ by. Pass: nothing differs; Detail: what differs, a line each, at most `most` of them.</summary>
    public static Comparison Compare(Pulses reference, Pulses live, double tolerance = 0.1, int most = 40)
    {
        var (good, here) = (reference, live);
        int m = Math.Min(MaxRuns, good.Times.Length), n = Math.Min(MaxRuns, here.Times.Length);
        var swing = Math.Max(good.High - good.Low, MinSwing);
        var near = Math.Max(0.25, swing * 0.1);
        bool low = Math.Abs(here.Low - good.Low) > near, top = Math.Abs(here.High - good.High) > near;
        var freeStart = !(good.Quiet && here.Quiet); // a line that runs all the time is met anywhere in its round

        static double Width(Pulses s, int i) => s.Times[i + 1] - s.Times[i];
        var jitter = 2 * Math.Max(good.Sample, here.Sample); // where an edge is, is not known closer
        bool Fits(double a, double b) => Math.Abs(a - b) <= b * tolerance + jitter;
        // 0: the same run, 1: another width, Far: another level
        const int Far = 1_000_000_000;
        int Cost(int i, int j)
        {
            if ((here.First != ((i & 1) != 0)) != (good.First != ((j & 1) != 0))) return Far;
            if (i == n - 1 || j == m - 1) return 0; // an open run: only its level is known
            return Fits(Width(here, i), Width(good, j)) ? 0 : 1;
        }

        // edit distance in a band around the diagonal; i runs here, j runs of the reference, k = j - i + Band
        const int W = 2 * Band + 1;
        int[] before = new int[W], now = new int[W];
        Array.Fill(before, Far);
        var back = new byte[(long)(n + 1) * W]; // 1: both, 2: only here, 3: only in the reference, 4: the start
        for (var k = 0; k <= Math.Min(m, Band); k++)
        {
            before[k + Band] = freeStart ? 0 : k;
            back[k + Band] = (byte)(freeStart || k == 0 ? 4 : 3);
        }
        int best = Far, bestI = 0, bestJ = 0;
        void End(int value, int i, int j)
        {
            if (value < best || value == best && i + j > bestI + bestJ)
                (best, bestI, bestJ) = (value, i, j);
        }
        if (m <= Band) End((freeStart ? 0 : m) + (n > 0 ? 1 : 0), 0, m);
        if (n == 0) End(m > 0 ? 1 : 0, 0, 0);
        for (var i = 1; i <= n; i++)
        {
            Array.Fill(now, Far);
            int from = Math.Max(0, i - Band), to = Math.Min(m, i + Band);
            for (var j = from; j <= to; j++)
            {
                var k = j - i + Band;
                int value = Far, way = 0;
                if (j > 0) { var c = (long)before[k] + Cost(i - 1, j - 1); if (c < value) (value, way) = ((int)c, 1); }
                if (k + 1 < W && before[k + 1] + 1 < value) (value, way) = (before[k + 1] + 1, 2);
                if (k > 0 && now[k - 1] + 1 < value) (value, way) = (now[k - 1] + 1, 3);
                now[k] = value;
                back[(long)i * W + k] = (byte)way;
                if (i == n) End(value + (j < m ? 1 : 0), i, j);
                else if (j == m) End(value + 1, i, j);
            }
            (before, now) = (now, before);
        }

        // back from the best end: the places that differ, joined when a single run lies between them
        var regions = new List<Region>();
        var ratios = new List<double>();
        int at = bestI, of = bestJ, agreed = 0;
        Region? open = null;
        double? drift = null; // how much later here, at the last run that agrees
        while (at > 0 || of > 0)
        {
            var way = back[(long)at * W + of - at + Band];
            if (way is 4 or 0) break;
            int pi = way == 3 ? at : at - 1, pj = way == 2 ? of : of - 1;
            var differs = way != 1 || Cost(pi, pj) != 0;
            if (differs)
            {
                if (open != null && agreed <= 1) (open.RefFrom, open.LiveFrom) = (pj, pi);
                else regions.Add(open = new Region { RefFrom = pj, RefTo = of, LiveFrom = pi, LiveTo = at });
                agreed = 0;
            }
            else
            {
                agreed++;
                drift ??= here.Times[pi] - good.Times[pj];
                if (pi < n - 1 && pj < m - 1 && Width(good, pj) > 10 * jitter) ratios.Add(Width(here, pi) / Width(good, pj));
            }
            (at, of) = (pi, pj);
        }
        regions.Reverse();

        // What one record has beyond the other counts only if the other had the time to show it: the two drift apart, and
        // the record's end cuts one of them a pulse earlier
        var slack = 4 * jitter + (m > 1 ? Width(good, m - 2) : 0);
        var later = drift ?? 0;
        bool Shown(Pulses s, int run, double shift, Pulses other) => s.Times[run] + shift < other.Seconds - slack;
        while (regions.Count > 0)
        {
            var r = regions[^1];
            if (r.RefTo < bestJ && r.LiveTo < bestI) break;
            if (r.RefFrom < r.RefTo && Shown(good, r.RefFrom, later, here) || r.LiveFrom < r.LiveTo && Shown(here, r.LiveFrom, -later, good)) break;
            regions.RemoveAt(regions.Count - 1);
        }
        var tailRef = bestJ < m && Shown(good, bestJ, later, here) ? m - bestJ : 0;
        var tailLive = bestI < n && Shown(here, bestI, -later, good) ? n - bestI : 0;
        ratios.Sort();
        var speed = ratios.Count >= 8 ? ratios[ratios.Count >> 1] - 1 : 0;
        var same = regions.Count == 0 && tailRef == 0 && tailLive == 0 && !low && !top;

        var items = new List<string>();
        if (low) items.Add($"the level of a zero: {Units.Fixed(here.Low, 2)} V instead of {Units.Fixed(good.Low, 2)} V");
        if (top) items.Add($"the level of a one: {Units.Fixed(here.High, 2)} V instead of {Units.Fixed(good.High, 2)} V");
        if (m == 0 && here.Times.Length > 0) items.Add("the reference does not change, this one does");
        else if (m > 0 && here.Times.Length == 0) items.Add("no pulses here at all");
        else
            foreach (var r in regions)
                items.Add($"at {Time(r.RefFrom < good.Times.Length ? good.Times[r.RefFrom] : here.Times[r.LiveFrom])}: known good {Some(good, r.RefFrom, r.RefTo)} -> here {Some(here, r.LiveFrom, r.LiveTo)}");
        if (tailRef > 0 && here.Times.Length > 0)
            items.Add($"after {Time(good.Times[Math.Min(bestJ, m - 1)])} this one is silent, the reference has more edges: {tailRef}");
        if (tailLive > 0 && m > 0)
            items.Add($"after {Time(here.Times[Math.Min(bestI, n - 1)])} this one goes on, the reference does not, edges: {tailLive}");
        var found = items.Count;
        if (Math.Abs(speed) > 0.02)
            items.Add($"the pulses are {(speed > 0 ? "longer" : "shorter")} by {Units.Fixed(Math.Abs(speed * 100), 1)} %");
        var text = same
            ? "no differences: " + (m > 0 ? $"{m} edges" : $"a level of {Units.Fixed(here.High, 2)} V") + string.Concat(items.Select(i => "\n  " + i))
            : $"{found} differences ( times from the first edge; widths may differ by {Units.Fixed(tolerance * 100, 0)} % )" +
              string.Concat(items.Take(most).Select((i, k) => $"\n  {k + 1}  {i}")) + (items.Count > most ? $"\n  ... {items.Count - most} more" : "");
        return new Comparison(same, text);
    }
}

/// <summary>Takes a record off the sample stream: waits until it has seen the line quiet, then for the first change, and
/// keeps what follows. A line that is never quiet is taken at once.</summary>
internal sealed class FromFirstChange
{
    public enum Phase { Settling, Armed, Recording, Done }
    public Phase State { get; private set; } = Phase.Settling;
    readonly float[] samples;
    int length;
    public bool Lost { get; private set; }
    int restarts;
    float idle;
    readonly int lead;          // samples of the quiet kept before the first change
    readonly int settle;
    readonly float floor;       // volts a change has to leave the quiet level by

    public FromFirstChange(double rate, double seconds, float floor)
    {
        lead = Math.Max(1, (int)Math.Round(rate * 0.01));
        settle = Math.Max(lead, (int)Math.Round(rate * 0.1));
        this.floor = floor;
        samples = new float[Math.Max(2 * lead + 1 > settle ? 2 * lead + 1 : settle, lead + (int)Math.Round(rate * seconds))];
    }

    /// <summary>What was taken: after Done, or whenever no more is wanted.</summary>
    public float[] Taken => samples.AsSpan(0, length).ToArray();
    /// <summary>The level the line rests at, while it is waited on.</summary>
    public float Rest => idle;

    public void Feed(ReadOnlySpan<float> piece)
    {
        for (var i = 0; i < piece.Length && State != Phase.Done; i++)
        {
            var v = piece[i];
            if (State == Phase.Armed)
            {
                if (Math.Abs(v - idle) > floor)
                {
                    State = Phase.Recording;
                    KeepLead();
                }
                else
                {
                    idle += (v - idle) / 256;
                    if (length >= 2 * lead)
                        KeepLead();
                }
            }
            samples[length++] = v;
            if (State == Phase.Settling && length == settle)
                Decide();
            else if (State == Phase.Recording && length == samples.Length)
                State = Phase.Done;
        }
    }

    /// <summary>Samples did not arrive: the last one stands in their place, so that what follows keeps its time.</summary>
    public void Hole(long count)
    {
        // a busy line is taken from the settling on: after a hole there it is taken anew, so that it has no seam
        if (State == Phase.Settling && ++restarts <= 8)
            length = 0;
        else if (State == Phase.Settling)
            Lost = true;
        if (State != Phase.Recording)
            return; // a quiet line loses nothing
        Lost = true;
        var to = (int)Math.Min(samples.Length, length + count);
        Array.Fill(samples, samples[Math.Max(0, length - 1)], length, to - length);
        length = to;
        if (to == samples.Length)
            State = Phase.Done;
    }

    void Decide()
    {
        float min = float.PositiveInfinity, max = float.NegativeInfinity;
        double sum = 0;
        for (var i = 0; i < length; i++)
        {
            var v = samples[i];
            if (v < min) min = v;
            if (v > max) max = v;
            sum += v;
        }
        if (max - min > floor)
        {
            State = Phase.Recording;
            return;
        }
        idle = (float)(sum / length);
        State = Phase.Armed;
        KeepLead();
    }

    // of the quiet only its end stays
    void KeepLead()
    {
        var keep = Math.Min(lead, length);
        Array.Copy(samples, length - keep, samples, 0, keep);
        length = keep;
    }
}
