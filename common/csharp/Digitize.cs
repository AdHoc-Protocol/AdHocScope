// A trace into a two level line for the decoders: levels that noise, ringing and spikes do not move, a wide
// hysteresis, and no pulses too short to be data. Digital.Of ( Search.cs ) keeps every pulse - the searches for glitches
// need it; a decoder reads through them. Pure.

namespace AdHocScope;

public static partial class Bus
{
    /// <summary>The two levels a trace dwells at: two clusters of its histogram, the median of each. Spikes and the
    /// overshoot of an edge do not move them, and a line that is nearly always at one of them ( a sparse bus ) keeps both.</summary>
    public static (float Low, float High) RobustLevels(ReadOnlySpan<float> v)
    {
        if (v.Length == 0)
            return (0, 0);
        float min = v[0], max = v[0];
        foreach (var x in v)
        {
            if (x < min) min = x;
            if (x > max) max = x;
        }
        if (!(max - min > 1e-6f))
            return (min, min);
        const int Bins = 1024;
        var scale = (Bins - 1) / (max - min);
        var count = new int[Bins];
        foreach (var x in v)
            count[(int)((x - min) * scale)]++;

        // the ends without the rare spikes: so many samples have to be there
        int Rank(long rank, bool top)
        {
            long sum = 0;
            for (var k = 0; k < Bins; k++)
            {
                var i = top ? Bins - 1 - k : k;
                sum += count[i];
                if (sum > rank)
                    return i;
            }
            return top ? 0 : Bins - 1;
        }

        long spikes = Math.Max(2, v.Length / 50_000);
        int a = Rank(spikes, false), b = Rank(spikes, true);
        int lower = Rank(v.Length / 100, false), upper = Rank(v.Length / 100, true);
        // nearly always at one level: the percentiles see that one only
        double lo = lower, hi = upper;
        if (upper - lower < (b - a) / 2)
            (lo, hi) = (a, b);
        for (var pass = 0; pass < 16; pass++)
        {
            var half = (lo + hi) / 2;
            double s0 = 0, n0 = 0, s1 = 0, n1 = 0;
            for (var i = 0; i < Bins; i++)
                if (i < half) { s0 += (double)i * count[i]; n0 += count[i]; }
                else { s1 += (double)i * count[i]; n1 += count[i]; }
            var next = (n0 > 0 ? s0 / n0 : lo, n1 > 0 ? s1 / n1 : hi);
            if (Math.Abs(next.Item1 - lo) < 0.01 && Math.Abs(next.Item2 - hi) < 0.01)
                break;
            (lo, hi) = next;
        }
        // the median of each cluster: ringing around a level does not pull it
        var middle = (int)Math.Ceiling((lo + hi) / 2);
        float Median(int from, int to)
        {
            long total = 0, sum = 0;
            for (var i = from; i < to; i++)
                total += count[i];
            for (var i = from; i < to; i++)
                if ((sum += count[i]) * 2 >= total)
                    return min + (i + 0.5f) / scale;
            return min + (from + 0.5f) / scale;
        }

        return (Median(0, Math.Clamp(middle, 1, Bins - 1)), Median(Math.Clamp(middle, 1, Bins - 1), Bins));
    }

    /// <summary>
    /// The level changes of a trace for a decoder: between the two levels with 30 % of hysteresis, and without pulses
    /// shorter than glitch samples ( a spike of one sample by default ). level: the threshold, else the middle.
    /// minSwing: a smaller difference of the levels is a line that does not move.
    /// </summary>
    public static Digital Digitize(ReadOnlySpan<float> v, double? level = null, double glitch = 1.6, double minSwing = 0.2)
    {
        var (low, high) = RobustLevels(v);
        if (high - low < minSwing)
            throw new ScopeException(Digital.Still, $"it stays at {Units.Volts(low)}: check the source, the probe, the ground, and that something is being sent");
        var mid = (float)(level ?? (low + high) / 2);
        var band = (high - low) * 0.15f;
        float up = mid + band, down = mid - band;
        var d = new Digital { Low = low, High = high, Mid = mid, Length = v.Length, First = v[0] > mid };
        var on = d.First;
        var last = 0;
        for (var i = 1; i < v.Length; i++)
            if (on ? v[i] < down : v[i] > up)
            {
                on = !on;
                var k = i;
                while (k > last + 1 && (on ? v[k - 1] > mid : v[k - 1] < mid))
                    k--;
                double a = v[k - 1], b = v[k];
                var at = b == a ? k : k - 1 + Math.Clamp((mid - a) / (b - a), 0, 1);
                if (d.Edges.Count > 0 && at <= d.Edges[^1])
                    at = d.Edges[^1] + 0.001;
                d.Edges.Add(at);
                last = i;
            }
        return glitch > 0 ? Deglitch(d, glitch) : d;
    }

    /// <summary>The line without the pulses shorter than so many samples: both their edges go.</summary>
    public static Digital Deglitch(Digital d, double shortest)
    {
        var clean = new Digital { Low = d.Low, High = d.High, Mid = d.Mid, Length = d.Length, First = d.First };
        var o = clean.Edges;
        o.Capacity = d.Edges.Count;
        foreach (var e in d.Edges)
            if (o.Count > 0 && e - o[^1] < shortest)
                o.RemoveAt(o.Count - 1);
            else
                o.Add(e);
        return clean;
    }

    /// <summary>Lines of any sources as logic words, a bit a line, for I2C and SPI: an analog one without the spikes
    /// of a sample ( where the line is slow enough for a sample to be no data ). bit: the bit of each source.</summary>
    internal static ushort[] Words(Capture c, out int[] bit, params string?[] sources)
    {
        var words = new ushort[c.Count];
        bit = new int[sources.Length];
        var used = 0;
        for (var k = 0; k < sources.Length; k++)
        {
            if (sources[k] is not { } name)
                continue;
            bit[k] = used;
            var mask = (ushort)(1 << used++);
            var v = c[name];
            var (low, high) = RobustLevels(v);
            if (high - low < 0.2f)
            {
                if (low > 1.4f)
                    for (var i = 0; i < words.Length; i++)
                        words[i] |= mask;
                continue;
            }
            var line = Digitize(v, glitch: 0);
            var widths = line.Pulses().Select(p => p.Width).Order().ToArray();
            if (widths.Length > 0 && widths[widths.Length / 2] > 5)
                line = Deglitch(line, 1.6);
            var on = line.First;
            var from = 0;
            foreach (var at in line.Edges.Append(line.Length))
            {
                var to = Math.Min(words.Length, (int)Math.Ceiling(at));
                if (on)
                    for (var i = from; i < to; i++)
                        words[i] |= mask;
                (from, on) = (to, !on);
            }
        }
        return words;
    }

    /// <summary>One byte of an asynchronous line, 8 data bits, the low one first: From - the start edge, Value, Stop -
    /// the stop bit was right, Parity - the ninth bit when there is one.</summary>
    internal readonly record struct Octet(double From, double To, byte Value, bool Stop, int Parity);

    /// <summary>
    /// The bytes of a line from a place on: a start bit is a change from the rest level. rest: the level of the idle
    /// line. parity: a ninth bit is taken. The reading ends at `to` or when the record ends within a byte.
    /// </summary>
    internal static IEnumerable<Octet> Octets(Digital d, double from, double to, double bit, bool rest = true, bool parity = false)
    {
        var edges = d.Edges;
        var i = edges.BinarySearch(from);
        i = i < 0 ? ~i : i;
        var free = from;
        var frame = parity ? 11 : 10;
        for (; i < edges.Count; i++)
        {
            var start = edges[i];
            if (start >= to)
                yield break;
            // the level after edge i: a start bit leaves the rest level
            var after = d.First ^ (i & 1) == 0;
            if (start < free || after == rest)
                continue;
            if (start + bit * (frame - 0.5) >= d.Length)
                yield break;
            if (d.At(start + bit * 0.5) == rest)
                continue; // a glitch
            var value = 0;
            for (var k = 0; k < 8; k++)
                if (d.At(start + bit * (1.5 + k)) == rest)
                    value |= 1 << k;
            var ninth = parity ? d.At(start + bit * 9.5) == rest ? 1 : 0 : 0;
            var stop = d.At(start + bit * (frame - 0.5)) == rest;
            yield return new Octet(start, start + bit * frame, (byte)value, stop, ninth);
            free = start + bit * (frame - 0.6);
        }
    }
}
