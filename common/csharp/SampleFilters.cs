// The filters that cost more than a line, the helpers the analyses share, and the capture made of expressions ( mx ):
// what a filter or a sum makes is kept as a capture, so that every other command reads it. Pure, but for nothing.
// Records of 10M samples are the measure here: one pass where one does, no sort of a whole record.

namespace AdHocScope;

public static class SampleFilters
{
    /// <summary>Running median of 2 * half + 1 samples, the ends repeated: a sorted window that one sample leaves and
    /// one enters, so a step costs a search and a short move, not a sort.</summary>
    public static float[] Median(float[] v, int half)
    {
        var n = v.Length;
        var o = new float[n];
        if (n == 0)
            return o;
        var w = 2 * half + 1;
        var window = new float[w];
        for (var k = 0; k < w; k++)
            window[k] = v[Math.Clamp(k - half, 0, n - 1)];
        Array.Sort(window);
        for (var i = 0; i < n; i++)
        {
            o[i] = window[half];
            float gone = v[Math.Max(0, i - half)], come = v[Math.Min(n - 1, i + half + 1)];
            if (gone == come)
                continue;
            var at = Array.BinarySearch(window, gone);
            var to = Array.BinarySearch(window, come);
            if (to < 0)
                to = ~to;
            if (to > at)
            {
                Array.Copy(window, at + 1, window, at, to - at - 1);
                window[to - 1] = come;
            }
            else
            {
                Array.Copy(window, to, window, to + 1, at - to);
                window[to] = come;
            }
        }
        return o;
    }

    /// <summary>The highest ( or lowest ) sample within a window of `width` around each: an upper or lower envelope.</summary>
    public static float[] Extreme(float[] v, int width, bool highest)
    {
        var n = v.Length;
        var o = new float[n];
        var left = width / 2;
        var right = width - 1 - left;
        var ring = new int[width + 1]; // indices whose values only fall ( highest ) from the front to the back
        int head = 0, size = 0, next = 0;
        for (var i = 0; i < n; i++)
        {
            for (; next < n && next <= i + right; next++)
            {
                var x = v[next];
                while (size > 0 && (highest ? v[ring[(head + size - 1) % ring.Length]] <= x : v[ring[(head + size - 1) % ring.Length]] >= x))
                    size--;
                ring[(head + size) % ring.Length] = next;
                size++;
            }
            while (ring[head] < i - left)
            {
                head = (head + 1) % ring.Length;
                size--;
            }
            o[i] = v[ring[head]];
        }
        return o;
    }

    /// <summary>The samples at another rate: fewer - each the mean of its interval ( no aliasing from spikes left out ),
    /// more - on the straight line between two.</summary>
    public static float[] Resample(float[] v, double rate, double to)
    {
        var step = rate / to;
        var n = Math.Max(1, (int)Math.Floor(v.Length / step + 1e-9));
        var o = new float[n];
        if (step > 1)
        {
            var from = 0;
            for (var i = 0; i < n; i++)
            {
                var until = Math.Clamp((int)Math.Round((i + 1) * step), from + 1, v.Length);
                double sum = 0;
                for (var k = from; k < until; k++)
                    sum += v[k];
                o[i] = (float)(sum / (until - from));
                from = Math.Min(until, v.Length - 1);
            }
            return o;
        }
        for (var i = 0; i < n; i++)
        {
            var at = i * step;
            var a = Math.Min((int)at, v.Length - 1);
            var b = Math.Min(a + 1, v.Length - 1);
            o[i] = (float)(v[a] + (v[b] - v[a]) * (at - a));
        }
        return o;
    }

    /// <summary>
    /// A capture whose channels are expressions over another one ( "ch1/notch:50", "ch1-ch2" ), ch1, ch2 ... in the order
    /// given, a piece of it and at another rate when asked. Kept under a name, or as `last`, it is what every other command
    /// reads. units: of the channels that are not volts.
    /// </summary>
    public static Capture Derive(this Capture c, IReadOnlyList<string> expressions, out List<string> units, double? rate = null, int from = 0, int to = int.MaxValue)
    {
        from = Math.Clamp(from, 0, c.Count);
        to = Math.Clamp(to, from, c.Count);
        if (to - from < 2)
            throw new ScopeException("mx: nothing between from and to", $"the capture is t={Report.At(c.Time(0))}..{Report.At(c.Time(c.Count))}");
        if (rate is { } r && !(r > 0 && r <= c.Rate * 100))
            throw new ScopeException($"mx: rate={Units.Si(r, "Hz")} is out of reach", $"the capture has {Units.Si(c.Rate, "Hz")}; lower makes means, up to 100 times higher draws lines");
        if (rate != null && c.Pairs)
            throw new ScopeException("mx: a peak-detect record holds pairs, it is not resampled", "leave rate= out, or capture with acq=sample");
        units = [];
        var channels = new List<Channel>();
        foreach (var expression in expressions.Count > 0 ? expressions : [.. c.Channels.Select(x => x.Name)])
        {
            var (values, unit) = Signal.Of(c, expression.ToLowerInvariant());
            var v = from == 0 && to >= values.Length ? values : values[from..Math.Min(to, values.Length)];
            if (rate is { } wanted)
                v = Resample(v, c.Rate, wanted);
            // an input as it was keeps its window, so that a cut signal is still told
            var same = c.Channels.Find(x => x.Name.Equals(expression, StringComparison.OrdinalIgnoreCase));
            channels.Add(new Channel($"ch{channels.Count + 1}", v, same?.Low ?? -1e9, same?.High ?? 1e9) { Ranged = same?.Ranged ?? false, Unit = unit });
            units.Add(unit);
        }
        ushort[]? logic = null;
        if (c.Logic != null)
        {
            var piece = from == 0 && to >= c.Logic.Length ? c.Logic : c.Logic[from..Math.Min(to, c.Logic.Length)];
            if (rate is { } wanted)
            {
                logic = new ushort[channels.Count > 0 ? channels[0].Volts.Length : Math.Max(1, (int)(piece.Length / (c.Rate / wanted)))];
                for (var i = 0; i < logic.Length; i++)
                    logic[i] = piece[Math.Min(piece.Length - 1, (int)(i * c.Rate / wanted))];
            }
            else
                logic = piece;
        }
        var scale = rate is { } to2 ? to2 / c.Rate : 1;
        return new Capture
        {
            Rate = rate ?? c.Rate, TriggerIndex = (int)Math.Round((c.TriggerIndex - from) * scale), Triggered = c.Triggered, Offset = c.Offset,
            Pairs = c.Pairs && from % 2 == 0, LogicLines = c.LogicLines, Logic = logic, Channels = channels, Mode = "derived",
            Gaps = rate != null || from != 0 || to < c.Count ? [] : c.Gaps,
        };
    }
}

/// <summary>What the analyses of this computer share: a source as samples, levels without sorting a whole record.</summary>
static class Dsp
{
    /// <summary>One source. V: the samples; of a peak-detect record the middles, with Low and High the lowest and the
    /// highest of each instant ( else they are V itself ).</summary>
    public sealed class Wave
    {
        public required Capture C;
        public required string Name;
        public required float[] V, Low, High;
        public double Rate;
        public int Scale = 1;

        /// <summary>The signal swings through within one instant of this peak-detect record: see Capture.Faster.</summary>
        public bool Fast => C.Faster(C[Name]);
        public int N => V.Length;
        public double Seconds => N / Rate;
        public double Time(double i) => C.Time(i * Scale);
        public string T(double samples) => Units.Si(samples / Rate, "s", 4);
        public Place Place(double from, double to, string text) => new(Time(from), Time(Math.Max(to, from + 1)), Text: text);
    }

    public static Wave Read(Capture c, string source, int least = 16)
    {
        var f = c[source];
        Wave w;
        if (c.Pairs)
        {
            var n = f.Length / 2;
            float[] v = new float[n], lo = new float[n], hi = new float[n];
            for (var i = 0; i < n; i++)
            {
                float a = f[2 * i], b = f[2 * i + 1];
                (lo[i], hi[i], v[i]) = (Math.Min(a, b), Math.Max(a, b), (a + b) / 2);
            }
            w = new Wave { C = c, Name = source, V = v, Low = lo, High = hi, Rate = c.Rate / 2, Scale = 2 };
        }
        else
            w = new Wave { C = c, Name = source, V = f, Low = f, High = f, Rate = c.Rate };
        return w.N >= least ? w : throw new ScopeException($"{source}: {w.N} samples are too few", "a longer record");
    }

    /// <summary>The values below which the shares of the samples lie; of a long record by evenly taken samples.</summary>
    public static double[] Quantiles(ReadOnlySpan<float> v, params double[] shares)
    {
        var step = Math.Max(1, v.Length / 100_000);
        var sample = new float[(v.Length + step - 1) / step];
        for (var i = 0; i < sample.Length; i++)
            sample[i] = v[i * step];
        Array.Sort(sample);
        return [.. shares.Select(p => (double)sample[(int)Math.Round(p * (sample.Length - 1))])];
    }

    public static double Median(IReadOnlyList<double> x)
    {
        if (x.Count == 0)
            return 0;
        var s = x.ToArray();
        Array.Sort(s);
        return s.Length % 2 == 1 ? s[s.Length / 2] : (s[s.Length / 2 - 1] + s[s.Length / 2]) / 2;
    }

    /// <summary>Noise from sample to sample, rms: the median step between neighbours, as of a normal spread. An edge or
    /// a slow wave does not raise it.</summary>
    public static double Noise(ReadOnlySpan<float> v)
    {
        var n = Math.Min(v.Length - 1, 100_000);
        if (n < 2)
            return 0;
        var step = (v.Length - 1) / n;
        var d = new float[n];
        for (var i = 0; i < n; i++)
            d[i] = Math.Abs(v[i * step + 1] - v[i * step]);
        Array.Sort(d);
        return d[n / 2] * 1.0483; // 1 / ( 0.6745 * sqrt 2 )
    }

    /// <summary>A change between two levels: At - fractional sample of the middle, Rise.</summary>
    public readonly record struct Edge(double At, bool Rise);

    /// <summary>The changes of a signal with a dead band low .. high: a rise counts where it reaches high, a fall where
    /// it reaches low; At is where the middle of the band was crossed.</summary>
    public static List<Edge> Edges(float[] v, double low, double high)
    {
        var edges = new List<Edge>();
        double mid = (low + high) / 2;
        if (v.Length < 2)
            return edges;
        var on = v[0] > mid;
        var last = 0;
        for (var i = 1; i < v.Length; i++)
            if (on ? v[i] <= low : v[i] >= high)
            {
                on = !on;
                var k = i;
                while (k > last + 1 && (on ? v[k - 1] >= mid : v[k - 1] <= mid))
                    k--;
                double a = v[k - 1], b = v[k];
                edges.Add(new Edge(a == b ? k : k - 1 + Math.Clamp((mid - a) / (b - a), 0, 1), on));
                last = i;
            }
        return edges;
    }

    /// <summary>The signal holds two levels for most of the time: the levels and the share of the samples near them.</summary>
    public static (double Low, double High, double Share) TwoLevels(float[] v)
    {
        var q = Quantiles(v, 0.005, 0.995);
        double lo = q[0], hi = q[1];
        var step = Math.Max(1, v.Length / 100_000);
        // a signal nearly always at one level ( a short pulse on an idle line ): the percentiles miss it
        float min = float.MaxValue, max = float.MinValue;
        foreach (var x in v)
        {
            if (x < min) min = x;
            if (x > max) max = x;
        }
        if (hi - lo < (max - min) / 2.0)
            (lo, hi) = (min, max);
        var near = 0.15 * (hi - lo);
        int on = 0, all = 0;
        for (var i = 0; i < v.Length; i += step, all++)
            if (Math.Abs(v[i] - lo) <= near || Math.Abs(v[i] - hi) <= near)
                on++;
        return (lo, hi, (double)on / all);
    }

    /// <summary>The two levels a switched signal rests on, whatever short kicks go beyond them: the fullest level, and the
    /// one that is both full and far from it. TwoLevels takes the ends, a flyback of a coil would be one of them.</summary>
    public static (double Low, double High) Rails(float[] v)
    {
        const int Bins = 256;
        var (min, max) = Measure.Range(v);
        if (!(max > min))
            return (min, max);
        var count = new int[Bins];
        var sum = new double[Bins];
        var step = Math.Max(1, v.Length / 1_000_000);
        var all = 0;
        for (var i = 0; i < v.Length; i += step, all++)
        {
            var bin = (int)((v[i] - min) / (max - min) * (Bins - 1));
            count[bin]++;
            sum[bin] += v[i];
        }
        int Around(int b) => (b > 0 ? count[b - 1] : 0) + count[b] + (b < Bins - 1 ? count[b + 1] : 0);
        double Level(int b)
        {
            int from = Math.Max(0, b - 2), to = Math.Min(Bins - 1, b + 2), n = 0;
            var s = 0.0;
            for (var k = from; k <= to; k++)
                (n, s) = (n + count[k], s + sum[k]);
            return n > 0 ? s / n : min + (max - min) * b / (Bins - 1);
        }
        var first = 0;
        for (var b = 1; b < Bins; b++)
            if (Around(b) > Around(first))
                first = b;
        var second = first;
        var best = 0.0;
        for (var b = 0; b < Bins; b++)
            if (Math.Abs(b - first) > 4 && Around(b) > all / 200 && (double)Around(b) * Math.Abs(b - first) > best)
                (best, second) = ((double)Around(b) * Math.Abs(b - first), b);
        var (a, c) = (Level(first), Level(second));
        return a < c ? (a, c) : (c, a);
    }

    public static string S(double seconds, int digits = 4) => Units.Si(seconds, "s", digits);
    public static string V(double volts) => Math.Abs(volts) < 0.0005 ? "0mV" : Units.Volts(volts);
    public static string F(double x, int digits = 1) => Units.Fixed(x, digits);
}
