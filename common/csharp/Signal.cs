// A source is a name or an expression over one: "ch1-ch2/lp:10k/med:5". Every command and every script that takes a
// source takes such an expression, so filters and math need no commands of their own. Pure.

using System.Globalization;

namespace AdHocScope;

public static class Signal
{
    public const string Stages =
        "lp:<f> hp:<f> bp:<f1>:<f2> notch:<f>[:q] ma:<n|time> med:<n|time> sg:<n|time> smooth:<1..4> wden[:k] dc abs inv x:<gain> add:<volts> " +
        "clip:<lo>:<hi> sch:<lo>:<hi> diff int env:<time> rms:<time> shift:<time> freq period duty " +
        "bs:<f1>:<f2> mains:<50|60>[:harmonics] hi:<time> lo:<time> minus:<src> plus:<src> times:<src> over:<src>";

    /// <summary>The samples of an expression and the unit they are in.</summary>
    public static (float[] Values, string Unit) Of(Capture c, string expression)
    {
        var parts = expression.Trim().Split('/');
        var head = parts[0];
        var op = head.IndexOfAny(['-', '+', '*'], Math.Min(1, head.Length));
        float[] v;
        if (op < 0)
            v = c.Line(head);
        else
        {
            var a = c.Line(head[..op]);
            var b = c.Line(head[(op + 1)..]);
            v = new float[Math.Min(a.Length, b.Length)];
            for (var i = 0; i < v.Length; i++)
                v[i] = head[op] == '-' ? a[i] - b[i] : head[op] == '+' ? a[i] + b[i] : a[i] * b[i];
        }
        // a channel that math made keeps its unit
        var unit = c.Channels.Find(x => x.Name.Equals(op < 0 ? head : head[..op], StringComparison.OrdinalIgnoreCase))?.Unit ?? "V";
        for (var i = 1; i < parts.Length; i++)
            (v, unit) = With(c, v, unit, parts[i]) ?? Stage(v, unit, parts[i], c.Rate);
        return (v, unit);
    }

    // a stage that takes a second source: ch1/lp:1k/minus:ch2. A source of its own, not an expression: ':' and '/' part those
    static (float[], string)? With(Capture c, float[] a, string unit, string stage)
    {
        var p = stage.Split(':');
        var name = p[0].ToLowerInvariant();
        if (name is not ("minus" or "plus" or "times" or "over"))
            return null;
        var b = c.Line(p.Length == 2 ? p[1] : throw new ScopeException($"{name}: give the other source", $"ch1/{name}:ch2"));
        var o = new float[Math.Min(a.Length, b.Length)];
        for (var i = 0; i < o.Length; i++)
            o[i] = name switch
            {
                "minus" => a[i] - b[i],
                "plus" => a[i] + b[i],
                "times" => a[i] * b[i],
                _ => Math.Abs(b[i]) < 1e-6f ? 0 : a[i] / b[i], // no number where there is nothing to divide by
            };
        return (o, name switch { "times" => unit + "*V", "over" => "x", _ => unit });
    }

    static (float[], string) Stage(float[] v, string unit, string stage, double rate)
    {
        var p = stage.Split(':');
        var name = p[0].ToLowerInvariant();

        double Arg(int i, char kind, double? fallback = null) =>
            i < p.Length ? Units.Parse(p[i], kind, name) : fallback ?? throw new ScopeException($"{name}: a value is missing", "stages: " + Stages);

        // a width: samples, or a time
        int Width(int i, int fallback = 0)
        {
            if (i >= p.Length)
                return fallback > 0 ? fallback : throw new ScopeException($"{name}: give a width", "samples ( 5 ) or a time ( 10us )");
            var samples = p[i].EndsWith('s') ? Units.Parse(p[i], 's', name) * rate : Units.Parse(p[i], 'n', name);
            return (int)Math.Clamp(Math.Round(samples), 1, Math.Max(1, v.Length));
        }

        double Cut(int i)
        {
            var f = Arg(i, 'f');
            return f > 0 && f < rate / 2 ? f : throw new ScopeException($"{name}: {Units.Si(f, "Hz")} is out of reach", $"between 0 and half the sample rate, {Units.Si(rate / 2, "Hz")}");
        }

        switch (name)
        {
            case "lp": return (Biquad(v, rate, Cut(1), 0.7071, 0), unit);
            case "hp": return (Biquad(v, rate, Cut(1), 0.7071, 1), unit);
            case "bp": return (Biquad(Biquad(v, rate, Cut(1), 0.7071, 1), rate, Cut(2), 0.7071, 0), unit);
            case "notch": return (Biquad(v, rate, Cut(1), Arg(2, 'n', 10), 2), unit);
            case "bs":
            {
                double low = Cut(1), high = Cut(2), middle = Math.Sqrt(low * high);
                return (Biquad(v, rate, middle, middle / Math.Max(high - low, middle / 1000), 2), unit);
            }
            case "mains": // the hum of the mains and its harmonics, a notch 1 Hz .. 5 Hz wide at each
            {
                var f = Cut(1);
                var harmonics = (int)Arg(2, 'n', 3);
                var o = v;
                for (var h = 1; h <= harmonics && f * h < rate / 2; h++)
                    o = Biquad(o, rate, f * h, 10 * h, 2);
                return (o, unit);
            }
            case "hi": return (SampleFilters.Extreme(v, Width(1), true), unit);
            case "lo": return (SampleFilters.Extreme(v, Width(1), false), unit);
            case "ma": return (Average(v, Width(1)), unit);
            case "med":
            {
                var width = Width(1);
                if (width > 10001)
                    throw new ScopeException("med: the window is too wide", "10001 samples at most; a wide one is ma or lp");
                return (SampleFilters.Median(v, Math.Max(1, width / 2)), unit);
            }
            case "smooth": return (Measure.Smooth(v, (int)Arg(1, 'n', 2)), unit);
            case "wden": return (Denoise(v, Arg(1, 'n', 3)), unit);
            case "sg": return (SavitzkyGolay(v, Width(1)), unit);
            case "dc":
            {
                var mean = Mean(v);
                return (Map(v, x => (float)(x - mean)), unit);
            }
            case "abs": return (Map(v, Math.Abs), unit);
            case "inv": return (Map(v, x => -x), unit);
            case "x":
            {
                var k = (float)Arg(1, 'n');
                return (Map(v, x => x * k), unit);
            }
            case "add":
            {
                var k = (float)Arg(1, 'v');
                return (Map(v, x => x + k), unit);
            }
            case "clip":
            {
                float lo = (float)Arg(1, 'v'), hi = (float)Arg(2, 'v');
                return (Map(v, x => Math.Clamp(x, Math.Min(lo, hi), Math.Max(lo, hi))), unit);
            }
            case "sch":
            {
                float lo = (float)Arg(1, 'v'), hi = (float)Arg(2, 'v');
                var on = v.Length > 0 && v[0] > (lo + hi) / 2;
                var o = new float[v.Length];
                for (var i = 0; i < v.Length; i++)
                {
                    on = on ? v[i] > lo : v[i] >= hi;
                    o[i] = on ? 3.3f : 0;
                }
                return (o, "V");
            }
            case "diff":
            {
                var o = new float[v.Length];
                for (var i = 0; i < v.Length; i++)
                {
                    int a = Math.Max(0, i - 1), b = Math.Min(v.Length - 1, i + 1);
                    o[i] = b == a ? 0 : (float)((v[b] - v[a]) * rate / (b - a));
                }
                return (o, unit + "/s");
            }
            case "int":
            {
                var o = new float[v.Length];
                double sum = 0;
                for (var i = 0; i < v.Length; i++)
                    o[i] = (float)(sum += v[i] / rate);
                return (o, unit + "s");
            }
            case "env":
            {
                var mean = Mean(v);
                var keep = Math.Exp(-1 / Math.Max(1, Arg(1, 's') * rate));
                var o = new float[v.Length];
                double held = 0;
                for (var i = 0; i < v.Length; i++) // forward and back, so that the envelope does not lag
                    o[i] = (float)(held = Math.Max(Math.Abs(v[i] - mean), held * keep));
                held = 0;
                for (var i = v.Length - 1; i >= 0; i--)
                {
                    held = Math.Max(Math.Abs(v[i] - mean), held * keep);
                    o[i] = Math.Max(o[i], (float)held);
                }
                return (o, unit);
            }
            case "rms":
            {
                var mean = Mean(v);
                var square = Map(v, x => (float)((x - mean) * (x - mean)));
                return (Map(Average(square, Width(1)), x => (float)Math.Sqrt(Math.Max(0, x))), unit);
            }
            case "shift":
            {
                var by = (int)Math.Round(Arg(1, 's') * rate);
                var o = new float[v.Length];
                for (var i = 0; i < v.Length; i++)
                    o[i] = v[Math.Clamp(i - by, 0, v.Length - 1)];
                return (o, unit);
            }
            case "freq":
            case "period":
            case "duty":
                return (PerCycle(v, rate, name), name == "freq" ? "Hz" : name == "period" ? "s" : "%");
            default:
                throw new ScopeException($"unknown stage {name}", "stages: " + Stages);
        }
    }

    static float[] Map(float[] v, Func<float, float> f)
    {
        var o = new float[v.Length];
        for (var i = 0; i < v.Length; i++)
            o[i] = f(v[i]);
        return o;
    }

    static double Mean(float[] v)
    {
        double sum = 0;
        foreach (var x in v)
            sum += x;
        return sum / Math.Max(1, v.Length);
    }

    // second order, run forth and back: no shift in time, twice the steepness. kind: 0 low, 1 high, 2 notch
    static float[] Biquad(float[] v, double rate, double hz, double q, int kind)
    {
        var (sin, cos) = Math.SinCos(2 * Math.PI * hz / rate);
        var alpha = sin / (2 * q);
        var (b0, b1, b2) = kind switch
        {
            0 => ((1 - cos) / 2, 1 - cos, (1 - cos) / 2),
            1 => ((1 + cos) / 2, -(1 + cos), (1 + cos) / 2),
            _ => (1.0, -2 * cos, 1.0),
        };
        double a0 = 1 + alpha, a1 = -2 * cos / a0, a2 = (1 - alpha) / a0;
        (b0, b1, b2) = (b0 / a0, b1 / a0, b2 / a0);

        // the ends are mirrored through their point, so that the filter arrives settled
        var pad = (int)Math.Min(v.Length - 1, Math.Max(12, 3 * Math.Max(1, q) * rate / hz));
        var work = new double[v.Length + 2 * pad];
        for (var i = 0; i < work.Length; i++)
        {
            var k = i - pad;
            work[i] = k < 0 ? 2.0 * v[0] - v[-k] : k >= v.Length ? 2.0 * v[^1] - v[2 * (v.Length - 1) - k] : v[k];
        }
        for (var pass = 0; pass < 2; pass++)
        {
            double x1 = work[0], x2 = work[0];
            var settled = work[0] * (b0 + b1 + b2) / (1 + a1 + a2);
            double y1 = settled, y2 = settled;
            for (var i = 0; i < work.Length; i++)
            {
                var x = work[i];
                var y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                (x2, x1, y2, y1) = (x1, x, y1, y);
                work[i] = y;
            }
            Array.Reverse(work);
        }
        var o = new float[v.Length];
        for (var i = 0; i < v.Length; i++)
            o[i] = (float)work[i + pad];
        return o;
    }

    static float[] Average(float[] v, int width)
    {
        var sum = new double[v.Length + 1];
        for (var i = 0; i < v.Length; i++)
            sum[i + 1] = sum[i] + v[i];
        var o = new float[v.Length];
        for (var i = 0; i < v.Length; i++)
        {
            int a = Math.Max(0, i - width / 2), b = Math.Min(v.Length, i - width / 2 + width);
            o[i] = (float)((sum[b] - sum[a]) / (b - a));
        }
        return o;
    }

    /// <summary>
    /// Wavelet shrinkage ( à trous, B3 spline ): in each octave what is under k times its noise goes, what is over it
    /// stays, so noise is removed and edges keep their place and steepness.
    /// </summary>
    // a parabola fitted over the window at every sample: noise goes down, peaks and edges keep their height better than
    // with a moving average
    static float[] SavitzkyGolay(float[] v, int width)
    {
        var m = Math.Max(2, width / 2);
        var k = new double[2 * m + 1];
        var scale = (2.0 * m - 1) * (2 * m + 1) * (2 * m + 3);
        for (var i = -m; i <= m; i++)
            k[i + m] = 3 * (3.0 * m * m + 3 * m - 1 - 5.0 * i * i) / scale;
        var o = new float[v.Length];
        for (var n = 0; n < v.Length; n++)
        {
            double sum = 0;
            for (var i = -m; i <= m; i++)
                sum += k[i + m] * v[Math.Clamp(n + i, 0, v.Length - 1)];
            o[n] = (float)sum;
        }
        return o;
    }

    // rms of each detail band of white noise of rms 1 ( the B3 spline transform of one dimension )
    static readonly double[] NoiseGain = [0.7235, 0.2855, 0.1779, 0.1222, 0.0858];

    static float[] Denoise(float[] v, double k)
    {
        var n = v.Length;
        var smooth = Array.ConvertAll(v, x => (double)x);
        var kept = new double[n];
        var next = new double[n];
        var detail = new double[n];
        var sorted = new double[n];
        double white = 0; // rms of the noise of the samples
        for (var level = 0; level < 5 && 4 << level < n; level++)
        {
            var step = 1 << level;
            for (var i = 0; i < n; i++)
            {
                double At(int j) => smooth[j < 0 ? Math.Min(n - 1, -j) : j >= n ? Math.Max(0, 2 * n - 2 - j) : j];
                next[i] = (At(i - 2 * step) + 4 * At(i - step) + 6 * smooth[i] + 4 * At(i + step) + At(i + 2 * step)) / 16;
                detail[i] = smooth[i] - next[i];
                sorted[i] = Math.Abs(detail[i]);
            }
            Array.Sort(sorted);
            // the noise is told by the finest band, where a signal that is taken many times a period hardly is. A coarse
            // band holds less of the noise, by a known factor, and may hold the signal itself: its own median would then
            // call the signal noise and take it away
            var own = sorted[n / 2] / 0.6745;
            if (level == 0)
                white = own / NoiseGain[0];
            var noise = Math.Min(own, white * NoiseGain[level]);
            for (var i = 0; i < n; i++)
                if (Math.Abs(detail[i]) > k * noise)
                    kept[i] += detail[i];
            (smooth, next) = (next, smooth);
        }
        var o = new float[n];
        for (var i = 0; i < n; i++)
            o[i] = (float)(smooth[i] + kept[i]);
        return o;
    }

    // the value of each cycle, held over it: how frequency, period or duty move along the record
    static float[] PerCycle(float[] v, double rate, string what)
    {
        var (min, max) = Measure.Range(v);
        double mid = (min + max) / 2.0, hysteresis = Measure.Hysteresis(max - min);
        var rises = Measure.Crossings(v, mid, hysteresis);
        if (rises.Count < 2)
            throw new ScopeException($"{what}: under two cycles here", "a longer record");
        var o = new float[v.Length];
        for (var r = 1; r < rises.Count; r++)
        {
            double a = rises[r - 1], b = rises[r];
            double value;
            if (what == "freq")
                value = rate / (b - a);
            else if (what == "period")
                value = (b - a) / rate;
            else
            {
                int high = 0, all = 0;
                for (var i = (int)Math.Ceiling(a); i < b; i++, all++)
                    if (v[i] >= mid)
                        high++;
                value = all > 0 ? 100.0 * high / all : 0;
            }
            var from = r == 1 ? 0 : (int)Math.Ceiling(a);
            var to = r == rises.Count - 1 ? v.Length : (int)Math.Ceiling(b);
            for (var i = from; i < to; i++)
                o[i] = (float)value;
        }
        return o;
    }

    /// <summary>Comma separated numbers of a value list, "3.3,5" - for scripts and rules.</summary>
    internal static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}
