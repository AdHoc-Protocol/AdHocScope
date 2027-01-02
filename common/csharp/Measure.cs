// Measurements of one trace in volts. The definitions, the trigger hysteresis, the smoothing filters and the spectrum
// are those of the DSO-510 firmware, taken to volts on the computer. Pure: samples in, numbers out.

namespace AdHocScope;

/// <summary>
/// What a trace measures. Volts and seconds. Freq, Period and Duty exist only for a signal that keeps its beat.
/// </summary>
public sealed record Meas
{
    public double Min, Max, Pp, Mean, Rms;
    /// <summary>The levels the signal stays on: the most frequent value above and below the middle.</summary>
    public double Top, Base;
    public double Ampl => Top - Base;
    public double? Freq, Period, Duty;
    /// <summary>The share of a period below the middle, and the seconds of it above and below: the Duty -, Width + and
    /// Width - of the viewer ( its Duty + is Duty ).</summary>
    public double? DutyMinus => 1 - Duty;
    public double? WidthPlus => Period * Duty;
    public double? WidthMinus => Period * (1 - Duty);
    /// <summary>Whole periods in the record.</summary>
    public int Periods;
    /// <summary>10 to 90 %, the median of the edges; null: shorter than the samples tell, or no edge.</summary>
    public double? Rise, Fall;
    /// <summary>Sample positions ( fractional ) of the rising crossings of the middle.</summary>
    public double[] Rises = [];

    public override string ToString() =>
        $"min={Units.Volts(Min)} max={Units.Volts(Max)} pp={Units.Volts(Pp)} avg={Units.Volts(Mean)} rms={Units.Volts(Rms)}" +
        (Freq is { } f ? $" f={Units.Si(f, "Hz")} T={Units.Si(Period!.Value, "s", 4)} duty={Units.Fixed(Duty!.Value * 100, 1)}% high={Units.Si(WidthPlus!.Value, "s", 4)} periods={Periods}" : " no steady period") +
        (Rise is { } rise ? $" tr={Units.Si(rise, "s", 3)}" : "") + (Fall is { } fall ? $" tf={Units.Si(fall, "s", 3)}" : "");
}

public readonly record struct Peak(double Hz, double Volts, double Db);

public sealed class Spectrum
{
    /// <summary>Hz between two bins.</summary>
    public double Resolution;
    /// <summary>The strongest line; Volts is the amplitude, half of peak to peak.</summary>
    public Peak? F0;
    /// <summary>Harmonics 2, 3, ...: Db against F0.</summary>
    public readonly List<Peak> Harmonics = [];
    /// <summary>Harmonics from 10 to 40 that stand out of the noise: counted in the THD with those of Harmonics.</summary>
    public readonly List<(int Order, Peak Line)> Higher = [];
    public double? ThdPercent;
    /// <summary>Strong lines that are not harmonics.</summary>
    public readonly List<Peak> Others = [];
    /// <summary>Why there is no spectrum of this source; null: there is one.</summary>
    public string? Note;
    /// <summary>Periods of F0 in the record. Short: too few to tell its harmonics apart, none are given.</summary>
    public double Cycles;
    public bool Short;
    /// <summary>Seconds of the record.</summary>
    public double Seconds;
    /// <summary>The frequency the crossings of the middle repeat at; null: no steady one.</summary>
    public double? Beat;

    public override string ToString()
    {
        if (Note != null)
            return Note;
        if (F0 is not { } f0)
            return "spectrum: no line stands out";
        if (Short)
        {
            var span = Beat is { } hz && hz > 0 ? 10 / hz : 10 * Seconds;
            return $"f0 {Units.Si(f0.Hz, "Hz", 5)} {Units.Volts(f0.Volts)} amplitude ( resolution {Units.Si(Resolution, "Hz", 2)} )\n" +
                   $"NOTE: only {Units.Fixed(Cycles, 1)} periods of it in the {Units.Si(Seconds, "s", 3)} record: it may be a part of a slower signal, " +
                   $"harmonics and THD are not told; take 10 periods or more, c span={Units.Si(span, "s", 2)}";
        }
        var s = new System.Text.StringBuilder($"f0 {Units.Si(f0.Hz, "Hz", 5)} {Units.Volts(f0.Volts)} amplitude ( resolution {Units.Si(Resolution, "Hz", 2)} )");
        if (ThdPercent is { } thd)
        {
            // what weighs: a harmonic 50 dB under the sine adds 0.3 % to it
            var all = Harmonics.Select((h, i) => (Order: i + 2, h.Db))
                .Concat(Higher.OrderByDescending(h => h.Line.Db).Take(6).OrderBy(h => h.Order).Select(h => (h.Order, h.Line.Db))).ToList();
            var told = all.Where(h => h.Db > -50).Select(h => $"h{h.Order}={Units.Fixed(h.Db, 0)}dB").ToList();
            s.Append($"\nTHD {Units.Fixed(thd, thd < 1 ? 2 : 1)}% ( h2..h40 ): " + string.Join(' ', told) +
                     (told.Count < all.Count ? $"{(told.Count > 0 ? ", " : "")}the others under -50dB" : ""));
        }
        if (Others.Count > 0)
            s.Append("\nother lines: " + string.Join(", ", Others.Take(6).Select(p => $"{Units.Si(p.Hz, "Hz")} {Units.Fixed(p.Db, 0)}dB")));
        return s.ToString();
    }
}

public static class Measure
{
    /// <summary>The line of one known frequency in a trace: its amplitude, volts, and phase, degrees. Other lines and noise stay out.</summary>
    public static (double Volts, double Degrees) Tone(ReadOnlySpan<float> v, double rate, double hz)
    {
        double mean = 0;
        foreach (var x in v)
            mean += x;
        mean /= v.Length;
        double re = 0, im = 0, weight = 0;
        for (var i = 0; i < v.Length; i++)
        {
            var w = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i + 0.5) / v.Length); // Hann
            var (sin, cos) = Math.SinCos(2 * Math.PI * hz * i / rate);
            re += w * (v[i] - mean) * cos;
            im -= w * (v[i] - mean) * sin;
            weight += w;
        }
        return (2 * Math.Sqrt(re * re + im * im) / weight, Math.Atan2(im, re) * 180 / Math.PI);
    }

    /// <summary>A swing under this is noise or pickup: no periods are looked for.</summary>
    public const double Quiet = 0.05;
    /// <summary>Volts of one step the histogram of levels counts in: one code of a 12-bit converter over 3.3 V.</summary>
    const double Step = 3.3 / 4095;

    public static double Hysteresis(double pp) => Math.Max(pp / 8, Math.Min(4 * Step, Math.Max(Step, pp / 4)));

    /// <summary>One code of the converter as the data shows it: the smallest step between neighbours.</summary>
    public static double CodeStep(ReadOnlySpan<float> v)
    {
        var step = double.PositiveInfinity;
        for (var i = 1; i < v.Length; i++)
        {
            double d = Math.Abs(v[i] - v[i - 1]);
            if (d > 1e-6 && d < step)
                step = d;
        }
        return double.IsFinite(step) ? step : 0;
    }

    /// <summary>Rising ( dir 1 ) or falling ( dir -1 ) crossings of a level, armed hyst beyond it, interpolated.</summary>
    public static List<double> Crossings(ReadOnlySpan<float> v, double level, double hyst, int dir = 1)
    {
        var found = new List<double>();
        var armed = false;
        for (var i = 0; i < v.Length; i++)
        {
            var x = (v[i] - level) * dir;
            if (x <= -hyst)
                armed = true;
            else if (armed && x >= 0)
            {
                armed = false;
                var before = i > 0 ? (v[i - 1] - level) * dir : x;
                found.Add(i > 0 && x != before ? i - 1 - before / (x - before) : i);
            }
        }
        return found;
    }

    public static (float Min, float Max) Range(ReadOnlySpan<float> v)
    {
        float min = float.MaxValue, max = float.MinValue;
        foreach (var x in v)
        {
            if (x < min) min = x;
            if (x > max) max = x;
        }
        return (min, max);
    }

    public static Meas Of(ReadOnlySpan<float> v, double rate)
    {
        var (min, max) = Range(v);
        double pp = max - min, mid = (min + max) / 2.0;
        var m = new Meas { Min = min, Max = max, Pp = pp };
        // of a coarse converter ( 8 bits ) a code or two of noise is larger than the floors made for 12 bits
        var code = CodeStep(v);
        var hysteresis = Math.Max(Hysteresis(pp), Math.Min(3 * code, pp / 4));
        var quiet = Math.Max(Quiet, Math.Min(2.5 * code, 0.2));
        int from = 0, to = v.Length;
        if (pp >= quiet)
        {
            var rises = Crossings(v, mid, hysteresis);
            m.Rises = [.. rises];
            if (rises.Count > 1)
            {
                double first = rises[0], last = rises[^1], mean = (last - first) / (rises.Count - 1);
                m.Periods = rises.Count - 1;
                // statistics over whole periods
                from = (int)Math.Ceiling(first);
                to = (int)Math.Ceiling(last);
                var regular = true;
                for (var i = 1; i < rises.Count; i++)
                    if (Math.Abs(rises[i] - rises[i - 1] - mean) > Math.Max(2, mean * 0.1))
                        regular = false;
                if (regular)
                {
                    var high = 0;
                    for (var i = from; i < to; i++)
                        if (v[i] >= mid)
                            high++;
                    m.Freq = rate / mean;
                    m.Period = mean / rate;
                    m.Duty = (double)high / (to - from);
                }
            }
        }

        double sum = 0, square = 0;
        for (var i = from; i < to; i++)
        {
            sum += v[i];
            square += (double)v[i] * v[i];
        }
        m.Mean = sum / (to - from);
        m.Rms = Math.Sqrt(square / (to - from));

        if (pp < 8 * Step)
            m.Top = m.Base = m.Mean;
        else
        {
            var least = (int)Math.Round(min / Step);
            var met = new int[(int)Math.Round(max / Step) - least + 1];
            for (var i = from; i < to; i++)
                met[(int)Math.Round(v[i] / Step) - least]++;
            int bestHi = 0, bestLo = 0;
            for (var i = 0; i < met.Length; i++)
            {
                var at = (i + least) * Step;
                if (at >= mid)
                {
                    if (met[i] > bestHi) { bestHi = met[i]; m.Top = at; }
                }
                else if (met[i] > bestLo) { bestLo = met[i]; m.Base = at; }
            }
        }

        if (pp >= quiet)
        {
            m.Rise = EdgeTime(v, m.Rises, m.Base, m.Top, 1, rate);
            m.Fall = EdgeTime(v, [.. Crossings(v, mid, hysteresis, -1)], m.Base, m.Top, -1, rate);
        }
        return m;
    }


    // 10 to 90 percent of the swing around each crossing of the middle: null - no whole edge, 0 - faster than the rate
    static double? EdgeTime(ReadOnlySpan<float> v, ReadOnlySpan<double> at, double low, double top, int dir, double rate)
    {
        double lo = low + (top - low) * 0.1, hi = low + (top - low) * 0.9;
        double from = dir > 0 ? lo : hi, to = dir > 0 ? hi : lo;
        var times = new List<double>();
        foreach (var c in at.Length > 64 ? at[..64] : at)
        {
            int a = (int)c, b = a + 1;
            while (a > 0 && (v[a] - from) * dir > 0) a--;
            while (b < v.Length - 1 && (v[b] - to) * dir < 0) b++;
            if (b >= v.Length || (v[a] - from) * dir > 0 || (v[b] - to) * dir < 0)
                continue;
            times.Add((Cross(v, b - 1, to) - Cross(v, a, from)) / rate);
        }
        if (times.Count == 0)
            return null;
        times.Sort();
        var median = times[times.Count / 2];
        return median > 1.5 / rate ? median : 0;

        static double Cross(ReadOnlySpan<float> v, int i, double level) => v[i + 1] == v[i] ? i : i + (level - v[i]) / (v[i + 1] - v[i]);
    }

    /// <summary>The mean period, seconds, and the share of it at or above the middle, however uneven the periods are:
    /// as the web viewer measures ( viewer/core/dsp.ts ). code: a 256th of the scale. null: no two rising edges.</summary>
    public static (double Period, double Duty)? Averaged(ReadOnlySpan<float> v, double rate, double code)
    {
        var (min, max) = Range(v);
        double span = (double)max - min, level = ((double)min + max) / 2;
        if (v.Length == 0 || span < 8 * code)
            return null;
        var hysteresis = Math.Max(span / 8, 4 * code);
        int first = -1, last = -1, periods = -1;
        var armed = false;
        for (var i = 0; i < v.Length; i++)
            if (v[i] <= level - hysteresis)
                armed = true;
            else if (armed && v[i] >= level)
            {
                armed = false;
                if (first < 0)
                    first = i;
                last = i;
                periods++;
            }
        if (periods < 1)
            return null;
        var high = 0;
        for (var i = first; i < last; i++)
            if (v[i] >= level)
                high++;
        return ((last - first) / (double)periods / rate, (double)high / (last - first));
    }

    /// <summary>Phase of b against a in degrees -180 .. 180, positive: b is later; null - not the same beat.</summary>
    public static double? Phase(Meas a, Meas b)
    {
        if (a.Freq is not { } fa || b.Freq is not { } fb || Math.Abs(fb / fa - 1) > 0.02)
            return null;
        var period = a.Rises[1] - a.Rises[0];
        double sum = 0, first = double.NaN;
        var count = 0;
        foreach (var at in a.Rises)
        {
            var next = Array.FindIndex(b.Rises, x => x >= at - period / 2);
            if (next < 0)
                break;
            var d = (b.Rises[next] - at) / period;
            d -= Math.Round(d);
            if (double.IsNaN(first))
                first = d;
            d += Math.Round(first - d); // around the ends of the circle
            sum += d;
            count++;
        }
        if (count == 0)
            return null;
        var degrees = sum / count * 360;
        return degrees - 360 * Math.Round(degrees / 360);
    }

    // ------------------------------------------------------------------------------------------- smoothing

    static readonly float[][] Kernels =
        [[2, 1], [6, 4, 1], [46, 42, 31, 19, 9, 4], [90, 89, 83, 73, 61, 49, 38, 27, 19, 12, 8, 5, 3]];

    /// <summary>Linear-phase smoothing without ringing, level 1 .. 4; the ends repeat their last value.</summary>
    public static float[] Smooth(float[] v, int level)
    {
        if (level < 1 || level > Kernels.Length)
            return v;
        var w = Kernels[level - 1];
        var total = -w[0];
        foreach (var x in w)
            total += 2 * x;
        var output = new float[v.Length];
        for (var i = 0; i < v.Length; i++)
        {
            var acc = w[0] * v[i];
            for (var k = 1; k < w.Length; k++)
                acc += w[k] * (v[Math.Max(0, i - k)] + v[Math.Min(v.Length - 1, i + k)]);
            output[i] = acc / total;
        }
        return output;
    }

    // ------------------------------------------------------------------------------------------- spectrum

    internal static void Fft(double[] re, double[] im)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j |= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }
        for (var len = 2; len <= n; len *= 2)
        {
            var angle = -2 * Math.PI / len;
            double c = Math.Cos(angle), s = Math.Sin(angle);
            for (var start = 0; start < n; start += len)
            {
                double wr = 1, wi = 0;
                for (var k = 0; k < len / 2; k++)
                {
                    int a = start + k, b = a + len / 2;
                    double tr = wr * re[b] - wi * im[b], ti = wr * im[b] + wi * re[b];
                    re[b] = re[a] - tr;
                    im[b] = im[a] - ti;
                    re[a] += tr;
                    im[a] += ti;
                    (wr, wi) = (wr * c - wi * s, wi * c + wr * s);
                }
            }
        }
    }

    /// <summary>The most samples one transform takes: a longer record is brought to this by means of its pieces.</summary>
    const int Longest = 1 << 19;

    /// <summary>Mean removed, Hann window: a sine of amplitude a gives a line of a volts. The whole record is taken: a
    /// long one as means of `by` samples ( the loss of the means is made good ), with a look at its beginning at the full
    /// rate for what is too fast for that.</summary>
    public static Spectrum Spectrum(ReadOnlySpan<float> v, double rate, int harmonics = 8)
    {
        var result = Strongest(v, rate, harmonics);
        result.Seconds = v.Length / rate;
        if (result.F0 is { } f0)
        {
            result.Cycles = f0.Hz * result.Seconds;
            result.Beat = result.Cycles < 8 ? Of(v, rate).Freq : null;
            // under some periods a line is not apart from its neighbours and from the level: only a beat that says the
            // same makes it certain
            result.Short = result.Cycles < 3.5 || result.Cycles < 8 && !(result.Beat is { } beat && Math.Abs(beat / f0.Hz - 1) <= 0.05);
            if (result.Short)
            {
                result.Harmonics.Clear();
                result.Higher.Clear();
                result.Others.Clear();
                result.ThdPercent = null;
            }
        }
        return result;
    }

    static Spectrum Strongest(ReadOnlySpan<float> v, double rate, int harmonics)
    {
        var by = (v.Length + Longest - 1) / Longest;
        if (by <= 1)
            return Lines(v, rate, harmonics, 1);
        var slow = new float[v.Length / by];
        for (var i = 0; i < slow.Length; i++)
        {
            double sum = 0;
            foreach (var x in v.Slice(i * by, by))
                sum += x;
            slow[i] = (float)(sum / by);
        }
        var whole = Lines(slow, rate / by, harmonics, by);
        var head = Lines(v[..Math.Min(v.Length, 1 << 16)], rate, harmonics, 1);
        return head.F0 is { } fast && fast.Hz > 0.4 * rate / by && !(whole.F0 is { } f && f.Volts * 1.2 >= fast.Volts) ? head : whole;
    }

    // by: the samples of v are means of that many of the record
    static Spectrum Lines(ReadOnlySpan<float> v, double rate, int harmonics, int by)
    {
        var n = v.Length;
        var size = 256;
        while (size < 4 * n)
            size *= 2;
        double[] re = new double[size], im = new double[size];
        double mean = 0;
        for (var i = 0; i < n; i++)
            mean += v[i];
        mean /= n;
        for (var i = 0; i < n; i++)
            re[i] = (v[i] - mean) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n));
        Fft(re, im);
        var bins = size / 2;
        var amp = new double[bins];
        for (var k = 1; k < bins; k++)
        {
            amp[k] = Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * 4 / n;
            if (by > 1) // what a mean of `by` samples takes off a line of this frequency
            {
                var x = Math.PI * k / size / by;
                amp[k] /= Math.Max(0.3, Math.Abs(Math.Sin(x * by) / (by * Math.Sin(x))));
            }
        }
        var step = rate / size;
        var lobe = (int)Math.Ceiling(2.0 * size / n); // bins from the top of a line to the foot of its main lobe

        (double K, double V) Line(int at)
        {
            double a = Math.Log(amp[at - 1] + 1e-12), b = Math.Log(amp[at] + 1e-12), c = Math.Log(amp[at + 1] + 1e-12), bend = a - 2 * b + c;
            var d = bend < 0 ? Math.Clamp((a - c) / 2 / bend, -0.5, 0.5) : 0;
            return (at + d, Math.Exp(b - (a - c) * d / 4));
        }
        bool IsTop(int k) => amp[k] >= amp[k - 1] && amp[k] > amp[k + 1];

        // from 1.5 periods a record on: two periods of a square must give its fundamental, not the third harmonic
        var at0 = 0;
        for (var k = Math.Max(2, (int)(1.5 * size / n)); k < bins - 1; k++)
            if (IsTop(k) && amp[k] > (at0 > 0 ? amp[at0] : 1e-3))
                at0 = k;
        var result = new Spectrum { Resolution = rate / n };
        if (at0 == 0)
            return result;
        var f = Line(at0);
        Peak At((double K, double V) l) => new(l.K * step, l.V, 20 * Math.Log10(l.V / f.V));
        result.F0 = At(f);
        var taken = new List<int> { at0 };
        double squares = 0;
        // above the harmonics that are listed only lines that stand out of the noise count: 39 bins of noise would add up
        var floor = 0.0;
        if (f.K * (2 + harmonics) < bins - lobe)
        {
            var sorted = amp[lobe..];
            Array.Sort(sorted);
            floor = sorted[sorted.Length / 2];
        }
        for (var h = 2; h <= 40 && f.K * h < bins - lobe; h++)
        {
            var near = (int)Math.Round(f.K * h);
            var reach = (lobe + 1) / 2;
            var best = near;
            for (var k = near - reach; k <= near + reach; k++)
                if (k > 1 && k < bins - 1 && amp[k] > amp[best])
                    best = k;
            var p = Line(best);
            if (h >= 2 + harmonics && !(IsTop(best) && p.V > 6 * floor && p.V > 1e-3 * f.V))
                continue;
            taken.Add(best);
            squares += p.V * p.V;
            if (h < 2 + harmonics)
                result.Harmonics.Add(At(p));
            else
                result.Higher.Add((h, At(p)));
        }
        if (result.Harmonics.Count > 0)
            result.ThdPercent = Math.Sqrt(squares) / f.V * 100;
        // above the side lobes of the Hann window
        var others = new List<int>();
        for (var k = lobe; k < bins - 1; k++)
            if (amp[k] > amp[at0] * 0.0316 && IsTop(k) && taken.TrueForAll(t => Math.Abs(t - k) > 2 * lobe) && Math.Abs(k - Math.Round(k / f.K) * f.K) > lobe)
                others.Add(k);
        others.Sort((x, y) => amp[y].CompareTo(amp[x]));
        foreach (var k in others.Take(3))
            result.Others.Add(At(Line(k)));
        return result;
    }
}
