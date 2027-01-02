// What the one under test is compared by. Features, not samples: two boards never match sample by sample. The spread of
// the good takes and a floor of each feature are the tolerance. Three answers: DIFFERS ( something is beyond it ), SAME
// ( all that can be compared is within it, and it is told what was ), INCONCLUSIVE ( the takes can not tell: why, and
// what would ). A signal that goes on is compared by its properties ( Steady ), a start moment by moment ( FromStart ),
// an engine or a wheel in angle of its cycle ( Cycles ), a bus by what it says ( Talk ).

using System.Globalization;

namespace AdHocScope;

internal static partial class Golden
{
    /// <summary>One difference. Rank: how much it matters ( the higher the more ). Strength: how far beyond the
    /// tolerance it is. At: seconds from the start of the take, where that tells something.</summary>
    internal sealed record Difference(int Rank, double Strength, string Text, double? At = null)
    {
        public string Sure => Strength >= 3 ? "sure" : Strength >= 1.5 ? "likely" : "weak";
    }

    /// <summary>A moment of a start: the good one and here; null: it never came.</summary>
    internal sealed record Moment(string What, double? Good, double? Here);

    /// <summary>Why the takes can not give a verdict, and what would. Untrusted: what was found may be the probe's doing,
    /// not the board's.</summary>
    internal sealed record Doubt(string Why, string Fix, bool Untrusted = false);

    /// <summary>The floors of the tolerances: levels and ripple, frequency; the speed is not the board's; the factor of
    /// ten is known.</summary>
    internal sealed record Terms(double Tol = 0.03, double Ftol = 0.025, bool AnySpeed = false, bool SwitchOk = false);

    internal sealed class Judged
    {
        public List<Difference> Found = [];
        /// <summary>"name good|here tolerance", of what is within it.</summary>
        public List<string> Compared = [];
        public List<string> NotJudged = [];
        public List<Doubt> Doubts = [];
        public List<Moment> Moments = [];

        public string Verdict => Doubts.Any(d => d.Untrusted) ? "INCONCLUSIVE" : Found.Count > 0 ? "DIFFERS" : Doubts.Count > 0 ? "INCONCLUSIVE" : "SAME";
    }

    // ------------------------------------------------------------------------------------------- what a signal is

    /// <summary>The features of one channel over a stretch of one take.</summary>
    internal sealed class Shape
    {
        public double Level, Low, High, Min, Max, Code, Rate, Seconds, Rms;
        /// <summary>It rests on two levels, Bottom and Top, and goes between them.</summary>
        public bool Logic;
        public double Bottom, Top;
        public double? Freq, Duty, Rise, Fall;
        /// <summary>Edges of a two level signal; the longest time without one and where it begins; the usual time between
        /// two; the shortest and where it begins.</summary>
        public int Edges;
        public double Quiet, QuietAt, Usual, Pulse, PulseAt;
        public List<double> EdgeTimes = [];
        public double Swing => High - Low;
        public bool Cut;
        public float[] V = [];
        public int From;

        public static Shape Of(Capture c, string channel, int from, int to)
        {
            var all = c[channel];
            (from, to) = (Math.Clamp(from, 0, all.Length), Math.Clamp(to, 0, all.Length));
            var v = all[from..Math.Max(from, to)];
            if (v.Length < 8)
                throw new ScopeException($"gc: {channel}: {v.Length} samples are too few", "a longer len=");
            var held = c.Channels.Find(x => x.Name.Equals(channel, StringComparison.OrdinalIgnoreCase));
            var code = held is { Ranged: true } ? (held.High - held.Low) / 256 : Measure.CodeStep(v);
            code = Math.Max(code, 0.001);
            var (min, max) = Measure.Range(v);
            var q = Dsp.Quantiles(v, 0.005, 0.5, 0.995);
            var (sum, squares) = (0.0, 0.0);
            foreach (var x in v)
                (sum, squares) = (sum + x, squares + (double)x * x);
            var mean = sum / v.Length;
            var s = new Shape
            {
                Low = q[0], Level = q[1], High = q[2], Min = min, Max = max, Code = code, Rate = c.Rate, Seconds = v.Length / c.Rate,
                Cut = held is { Ranged: true } && (max >= held.High - code || min <= held.Low + code),
                Rms = Math.Sqrt(Math.Max(0, squares / v.Length - mean * mean)), V = v, From = from,
            };
            var (bottom, top, share) = Dsp.TwoLevels(v);
            s.Logic = top - bottom > Math.Max(10 * code, 0.4) && share >= 0.75;
            (s.Bottom, s.Top) = s.Logic ? (bottom, top) : (q[0], q[2]);
            // a pulse train of a tiny duty leaves the percentiles alone: a two level signal is read by its levels
            if (!s.Logic && s.Swing <= Math.Max(5 * code, 0.015))
                return s;
            var m = Measure.Of(v, c.Rate);
            s.Freq = m.Freq;
            if (s.Logic)
            {
                (s.Duty, s.Rise, s.Fall) = (m.Duty, m.Rise, m.Fall);
                var edges = Dsp.Edges(v, bottom + 0.3 * (top - bottom), bottom + 0.7 * (top - bottom));
                s.Edges = edges.Count;
                s.EdgeTimes = [.. edges.Select(e => (from + e.At) / c.Rate)];
                if (edges.Count >= 2)
                {
                    var between = new List<double>();
                    var (quiet, at) = (edges[0].At, 0.0);
                    var (pulse, pulseAt) = (double.MaxValue, 0.0);
                    for (var i = 1; i < edges.Count; i++)
                    {
                        var gap = edges[i].At - edges[i - 1].At;
                        between.Add(gap);
                        if (gap > quiet)
                            (quiet, at) = (gap, edges[i - 1].At);
                        if (gap < pulse)
                            (pulse, pulseAt) = (gap, edges[i - 1].At);
                    }
                    if (v.Length - edges[^1].At > quiet)
                        (quiet, at) = (v.Length - edges[^1].At, edges[^1].At);
                    (s.Quiet, s.QuietAt, s.Usual) = (quiet / c.Rate, (from + at) / c.Rate, Dsp.Median(between) / c.Rate);
                    (s.Pulse, s.PulseAt) = (pulse / c.Rate, (from + pulseAt) / c.Rate);
                }
            }
            else if (s.Freq == null && v.Length >= 64)
            {
                var spectrum = c.Pairs ? null : Measure.Spectrum(v, c.Rate);
                if (spectrum?.F0 is { } f0 && 2 * f0.Volts > 0.4 * s.Swing && !spectrum.Short)
                    s.Freq = f0.Hz;
            }
            return s;
        }

        /// <summary>As one line of a sample: what a person would say of it.</summary>
        public override string ToString()
        {
            if (Logic && Edges >= 2)
                return $"switches {Units.Volts(Bottom)}..{Units.Volts(Top)}" + (Freq is { } f ? $" at {Units.Si(f, "Hz", 4)}" : $", {Edges} edges");
            var ripple = Swing > Math.Max(4 * Code, 0.02) ? $", {(Freq is { } r ? $"ripple {Units.Volts(Swing)}pp at {Units.Si(r, "Hz", 3)}" : $"ripple {Units.Volts(Swing)}pp")}" : "";
            return Units.Volts(Level) + ripple;
        }
    }

    static double Beyond(double value, IEnumerable<double> good, double floor)
    {
        var (low, high) = (good.Min(), good.Max());
        return value > high + floor ? (value - high) / floor : value < low - floor ? (low - value) / floor : 0;
    }

    static string Span(IEnumerable<double> values, Func<double, string> told)
    {
        var (low, high) = (told(values.Min()), told(values.Max()));
        return low == high ? low : $"{low}..{high}";
    }

    static string Hertz(double f) => Units.Si(f, "Hz", 4);
    static string Time(double t) => Math.Abs(t) < 1e-7 ? "0s" : Units.Si(t, "s", 3);
    static string Percent(double share) => Units.Fixed(100 * share, 0) + "%";

    // ------------------------------------------------------------------------------------------- a signal that goes on

    /// <summary>timing: frequency, duty, pauses; shape: edges and short pulses; ripple: from this record.</summary>
    static void Steady(Judged j, List<Shape> good, Shape here, Terms t, bool timing = true, bool shape = true, bool ripple = true)
    {
        var code = Math.Max(here.Code, good.Max(g => g.Code));
        var usual = good[0];
        var volts = good.Max(g => Math.Max(Math.Abs(g.Low), Math.Abs(g.High)));
        var swing = good.Max(g => g.Swing);
        var cut = here.Cut ? " ( cut off at the end of the window )" : "";
        var before = j.Found.Count;

        // nothing where the good one has a voltage
        if (volts > 0.3 && Math.Max(Math.Abs(here.Low), Math.Abs(here.High)) < Math.Max(3 * code, 0.1 * volts) && !(here.Logic && here.Edges > 0))
        {
            j.Found.Add(new(100, 10, $"no voltage: good {usual}, here {Units.Volts(here.Level)} ( a dead point, or the tip is not on it )"));
            return;
        }
        // a signal that switches, and here stands still
        if (good.All(g => g.Logic && g.Edges >= 4) && (here.Edges < 2 || here.Swing < 0.3 * good.Min(g => g.Top - g.Bottom) && here.Edges < 4))
        {
            j.Found.Add(new(95, 10, $"no signal: good {usual}, here stands at {Units.Volts(here.Level)}" + (here.Swing > 5 * code ? $", {Units.Volts(here.Swing)}pp of noise" : "") + cut));
            return;
        }
        // and the other way round
        if (here.Logic && here.Edges >= 4 && good.All(g => g.Edges < 2 && g.Swing < 0.3 * (here.Top - here.Bottom)))
        {
            j.Found.Add(new(88, 8, $"switches where the good one is still: here {here}, good {usual}{cut}"));
            return;
        }

        // a coil switched to ground ( injector, ignition ): its levels and ripple say nothing, its pulses do
        if (good.Select(Switched).ToList() is var loads && loads.All(x => x != null) && Switched(here) is var mine_)
        {
            Pulsed(j, [.. loads.Select(x => x!)], mine_, here, t, timing);
            return;
        }

        bool Level(int rank, string name, List<double> theirs, double mine, double floor, bool percent)
        {
            var off = Beyond(mine, theirs, floor);
            if (off <= 1)
            {
                j.Compared.Add($"{name} {Span(theirs, Units.Volts)}|{Units.Volts(mine)} ±{Units.Volts(floor)}");
                return false;
            }
            var was = theirs.Average();
            j.Found.Add(new(rank, off, $"{name}{(name == "level" ? "" : " level")}: good {Span(theirs, Units.Volts)}, here {Units.Volts(mine)}" +
                                       (percent && Math.Abs(was) > 0.2 ? " (" + ((mine - was) / Math.Abs(was)).ToString("+0.#%;-0.#%", Plain) + ")" : "") + cut));
            return true;
        }

        var logic = here.Logic && good.All(g => g.Logic);
        if (logic)
        {
            var floor = Math.Max(Math.Max(2 * t.Tol * swing, 3 * code), 0.08);
            Level(90, "high", [.. good.Select(g => g.Top)], here.Top, floor, true);
            Level(84, "low", [.. good.Select(g => g.Bottom)], here.Bottom, floor, false);
        }
        else
        {
            var floor = Math.Max(Math.Max(t.Tol * good.Max(g => Math.Abs(g.Level)), 3 * code), 0.03);
            // the middle of a swing moves with its ripple
            floor = Math.Max(floor, 0.15 * swing);
            Level(90, "level", [.. good.Select(g => g.Level)], here.Level, floor, true);
            var (more, less) = (Math.Max(3 * code, 0.02), Math.Max(3 * code, 0.03));
            var (most, least) = (good.Max(g => g.Swing), good.Min(g => g.Swing));
            if (!ripple)
            {
            }
            // the rms tells a ripple under the noise of single samples better than the peaks do
            else if (here.Swing > 1.5 * most + more || here.Swing > 1.3 * most && here.Rms > 1.5 * good.Max(g => g.Rms) + Math.Max(0.7 * code, 0.002 * Math.Abs(here.Level)))
            {
                var oscillates = here.Freq != null && here.Swing > 0.1 * Math.Max(0.5, Math.Abs(here.Level));
                j.Found.Add(new(oscillates ? 86 : 70, (here.Swing - most) / (0.5 * most + more),
                    $"{(oscillates ? "oscillation" : "ripple")}: good {Span(good.Select(g => g.Swing), Units.Volts)}pp{(usual.Freq is { } g0 ? $" at {Hertz(g0)}" : "")}, " +
                    $"here {Units.Volts(here.Swing)}pp{(here.Freq is { } h ? $" at {Hertz(h)}" : "")}{cut}"));
            }
            else if (least > 2 * less && here.Swing < 0.5 * least)
                j.Found.Add(new(66, (least - here.Swing) / (0.25 * least + less), $"amplitude: good {Span(good.Select(g => g.Swing), Units.Volts)}pp, here {Units.Volts(here.Swing)}pp"));
            else
                j.Compared.Add($"ripple {Span(good.Select(g => g.Swing), Units.Volts)}pp|{Units.Volts(here.Swing)}pp under {Units.Volts(1.5 * most + more)}pp");
        }

        // data: the good takes themselves do not agree on the beat or the duty, so neither is the board's property
        var varies = good.All(g => g.Freq != null) && good.Max(g => g.Freq!.Value) > 1.1 * good.Min(g => g.Freq!.Value) ||
                     logic && good.All(g => g.Duty != null) && good.Max(g => g.Duty!.Value) - good.Min(g => g.Duty!.Value) > 0.08;
        if (timing && varies)
        {
            j.NotJudged.Add("frequency, duty, pulses ( they vary between the good takes: data? bus= reads it )");
            timing = false;
        }
        if (timing)
        {
            var steady = good.All(g => g.Freq != null);
            var clear = logic || good.All(g => g.Swing > 10 * code);
            if (steady && clear && here.Swing > 0.3 * swing)
            {
                var mean = good.Average(g => g.Freq!.Value);
                var theirs = good.Select(g => g.Freq!.Value).ToList();
                if (here.Freq is not { } f)
                {
                    if (logic && here.Edges >= 4)
                        j.Found.Add(new(60, 3, $"irregular: good steady {Span(theirs, Hertz)}, here no steady frequency ( {here.Edges} edges, good {Span(good.Select(g => (double)g.Edges), x => Units.Fixed(x, 0))} )"));
                }
                else if (t.AnySpeed)
                    j.NotJudged.Add($"frequency {Span(theirs, Hertz)}|{Hertz(f)} ( speed=any )");
                else
                {
                    var floor = Math.Max(t.Ftol * mean, 2 / here.Seconds);
                    var far = Beyond(f, theirs, floor);
                    if (far > 1)
                        j.Found.Add(new(78, far, $"frequency: good {Span(theirs, Hertz)}, here {Hertz(f)}"));
                    else
                        j.Compared.Add($"frequency {Span(theirs, Hertz)}|{Hertz(f)} ±{Hertz(floor)}");
                }
            }
        }
        if (logic && timing && !t.AnySpeed)
        {
            if (here.Duty is { } duty && good.All(g => g.Duty != null))
            {
                var theirs = good.Select(g => g.Duty!.Value).ToList();
                if (Beyond(duty, theirs, 0.04) is > 1 and var off)
                    j.Found.Add(new(56, off, $"duty: good {Span(theirs, Percent)}, here {Percent(duty)}"));
                else
                    j.Compared.Add($"duty {Span(theirs, Percent)}|{Percent(duty)} ±4%");
            }
            // missing pulses: a silence longer than the good one ever has
            var (quiet, shortest) = (good.Max(g => g.Quiet), good.Min(g => g.Quiet));
            var usually = good.Max(g => g.Usual);
            var paused = false;
            if (quiet > 0 && good.All(g => g.Edges >= 4) && shortest > 0.5 * quiet)
            {
                var longer = 1.5 * quiet + 0.5 * usually;
                if (here.Quiet > longer)
                {
                    var times = 0;
                    double? first = null;
                    for (var i = 1; i < here.EdgeTimes.Count; i++)
                        if (here.EdgeTimes[i] - here.EdgeTimes[i - 1] > longer)
                        {
                            times++;
                            first ??= here.EdgeTimes[i - 1];
                        }
                    paused = true;
                    var at = first ?? here.QuietAt;
                    j.Found.Add(new(82, here.Quiet / longer + 1, $"missing pulses: silence of {Time(here.Quiet)} ( good never over {Time(quiet)} )" +
                                                                 (times > 1 ? $", {times} times in {Time(here.Seconds)}" : "") + $", first at {Time(at)} of the take", at));
                }
                else
                    j.Compared.Add($"pauses {Time(quiet)}|{Time(here.Quiet)} under {Time(longer)}");
            }
            else if (quiet > 0 && shortest <= 0.5 * quiet)
                j.NotJudged.Add("pauses ( they vary between the good takes )");
            if (!paused && !j.Found.Skip(before).Any(d => d.Rank is 78 or 60) && good.All(g => g.Edges >= 4))
            {
                var rates = good.Select(g => g.Edges / g.Seconds).ToList();
                if (Beyond(here.Edges / here.Seconds, rates, Math.Max(0.3 * rates.Average(), 3 / here.Seconds)) is > 1 and var busy)
                    j.Found.Add(new(64, busy, $"activity: good {Span(rates, x => Units.Si(x, "", 3))} edges/s, here {Units.Si(here.Edges / here.Seconds, "", 3)}"));
            }
        }
        if (logic && shape)
        {
            // a pulse shorter than the good one ever makes: a glitch, a runt, a bounce
            if (good.All(g => g.Edges >= 4) && here.Edges >= 3)
            {
                var theirs = good.Min(g => g.Pulse);
                var allowed = 0.5 * theirs - 2 / here.Rate;
                if (allowed > 0 && here.Pulse < allowed)
                    j.Found.Add(new(74, theirs / Math.Max(here.Pulse, 1 / here.Rate), $"a pulse of only {Time(here.Pulse)} at {Time(here.PulseAt)} of the take ( good never under {Time(theirs)} ): a glitch or a bounce", here.PulseAt));
                else if (allowed > 0)
                    j.Compared.Add($"glitches none ( no pulse under {Time(allowed)} )");
                else
                    j.NotJudged.Add($"glitches ( pulses of the good one are at the resolution {Time(1 / here.Rate)} )");
            }
            foreach (var (name, mine, theirs) in new[] { ("rise", here.Rise, good.Select(g => g.Rise).ToList()), ("fall", here.Fall, good.Select(g => g.Fall).ToList()) })
                if (mine is { } edge && theirs.All(x => x != null))
                {
                    var allowed = 1.6 * theirs.Max(x => x!.Value) + 3 / here.Rate;
                    var was = Span(theirs.Select(x => x!.Value), x => x > 0 ? Time(x) : "under " + Time(2 / here.Rate));
                    if (edge > allowed)
                        j.Found.Add(new(40, edge / allowed + 0.5, $"slow {name} edges: good {was}, here {Time(edge)}"));
                    else
                        j.Compared.Add($"{name} {was}|{Time(edge)} under {Time(allowed)}");
                }
        }
        // spikes beyond anything the good one does, where the level itself is the same
        if (!j.Found.Skip(before).Any(d => d.Rank >= 66))
        {
            var margin = Math.Max(Math.Max(0.3 * swing, 6 * code), 0.25);
            var (top, bottom) = (good.Max(g => g.Max), good.Min(g => g.Min));
            double At(Func<float, bool> beyond) => (here.From + Array.FindIndex(here.V, x => beyond(x))) / here.Rate;
            var spiked = false;
            if (here.Max > top + margin)
            {
                var at = At(x => x > top + margin);
                j.Found.Add(new(45, (here.Max - top) / margin, $"spikes up to {Units.Volts(here.Max)} ( good never above {Units.Volts(top)} ), first at {Time(at)} of the take{cut}", at));
                spiked = true;
            }
            if (here.Min < bottom - margin)
            {
                var at = At(x => x < bottom - margin);
                j.Found.Add(new(45, (bottom - here.Min) / margin, $"dips down to {Units.Volts(here.Min)} ( good never below {Units.Volts(bottom)} ), first at {Time(at)} of the take{cut}", at));
                spiked = true;
            }
            if (!spiked)
                j.Compared.Add($"spikes none ( within {Units.Volts(bottom - margin)}..{Units.Volts(top + margin)} )");
        }
    }

    /// <summary>A coil switched to ground: rests at the supply, pulled down for its on time, kicks above the supply when
    /// released.</summary>
    internal sealed record Load(double Supply, int Pulses, double OnTime, double OnVolts, double Kick, double? Period, List<double> At);

    internal static Load? Switched(Shape s)
    {
        var v = s.V;
        var supply = Dsp.Quantiles(v, 0.5)[0];
        if (supply < 4 || s.Max < supply + Math.Max(3, 0.3 * supply))
            return null;
        var on = new List<(int From, int To)>();
        var merge = (int)(0.0004 * s.Rate); // a current chopped to hold the needle is one pulse
        for (var i = 1; i < v.Length; i++)
        {
            if (v[i] >= 0.3 * supply || v[i - 1] < 0.3 * supply)
                continue;
            var to = i;
            while (to < v.Length && v[to] < 0.6 * supply)
                to++;
            if (to >= v.Length)
                break; // cut by the end of the record
            if (on.Count > 0 && i - on[^1].To < merge)
                on[^1] = (on[^1].From, to);
            else
                on.Add((i, to));
            i = to;
        }
        on = [.. on.Where(p => p.To - p.From > 0.0002 * s.Rate)];
        if (on.Count == 0 || on.Sum(p => (double)(p.To - p.From)) > 0.3 * v.Length)
            return null;
        var kicks = new List<double>();
        var low = new List<double>();
        foreach (var (from, to) in on)
        {
            var peak = supply;
            for (var k = to; k < Math.Min(v.Length, to + (int)(0.0015 * s.Rate) + 1); k++)
                peak = Math.Max(peak, v[k]);
            kicks.Add(peak);
            var inside = new List<double>();
            int a = from + (to - from) * 15 / 100, b = to - (to - from) * 15 / 100;
            for (var i = a; i < b; i += Math.Max(1, (b - a) / 50))
                inside.Add(v[i]);
            if (inside.Count > 0)
                low.Add(Dsp.Median(inside));
        }
        var kick = Dsp.Median(kicks);
        if (kick < supply + Math.Max(3, 0.3 * supply) || low.Count == 0)
            return null;
        var between = on.Zip(on.Skip(1), (a, b) => (b.From - a.From) / s.Rate).ToList();
        return new(supply, on.Count, Dsp.Median([.. on.Select(p => (p.To - p.From) / s.Rate)]), Dsp.Median(low), kick,
            between.Count > 0 ? Dsp.Median(between) : null, [.. on.Select(p => (s.From + p.From) / s.Rate)]);
    }

    static void Pulsed(Judged j, List<Load> good, Load? here, Shape shape, Terms t, bool timing)
    {
        var period = good.Where(x => x.Period != null).Select(x => x.Period!.Value).ToList();
        var every = period.Count > 0 ? $" every {Time(Dsp.Median(period))}" : "";
        if (here == null)
        {
            j.Found.Add(new(95, 10, $"no pulses: good switches{every} for {Time(good.Average(x => x.OnTime))}, here it is not switched ( {shape.Seconds:0.##} s seen, stays {Units.Volts(shape.Low)}..{Units.Volts(shape.High)} )"));
            return;
        }
        void Figure(int rank, string name, List<double> theirs, double mine, double floor, Func<double, string> told)
        {
            if (Beyond(mine, theirs, floor) is > 1 and var off)
                j.Found.Add(new(rank, off, $"{name}: good {Span(theirs, told)}, here {told(mine)}"));
            else
                j.Compared.Add($"{name.Replace(' ', '-')} {Span(theirs, told)}|{told(mine)} ±{told(floor)}");
        }
        Figure(90, "supply", [.. good.Select(x => x.Supply)], here.Supply, 0.06 * good[0].Supply, Units.Volts);
        Figure(85, "on time", [.. good.Select(x => x.OnTime)], here.OnTime, Math.Max(0.1 * good.Average(x => x.OnTime), 5 / shape.Rate), Time);
        Figure(84, "voltage while on", [.. good.Select(x => x.OnVolts)], here.OnVolts, Math.Max(0.3, 4 * shape.Code), Units.Volts);
        Figure(80, "kick", [.. good.Select(x => x.Kick)], here.Kick, 0.15 * Math.Max(1, good.Average(x => x.Kick - x.Supply)), Units.Volts);
        if (period.Count == 0 || here.Period == null)
            j.NotJudged.Add($"how often it pulses ( {here.Pulses} pulse{(here.Pulses > 1 ? "s" : "")} here: a longer len= )");
        else if (timing && !t.AnySpeed)
        {
            Figure(78, "period", period, here.Period.Value, 0.05 * period.Average(), Time);
            var longer = 1.6 * period.Max();
            var gap = here.At.Zip(here.At.Skip(1), (a, b) => (At: a, Gap: b - a)).Where(x => x.Gap > longer).ToList();
            if (gap.Count > 0)
                j.Found.Add(new(82, gap.Max(x => x.Gap) / longer + 1, $"missing pulses: {gap.Count} gap{(gap.Count > 1 ? "s" : "")} of up to {Time(gap.Max(x => x.Gap))} ( every {Time(period.Average())} else ), first at {Time(gap[0].At)} of the take", gap[0].At));
        }
        else
            j.NotJudged.Add($"speed: every {Time(period.Average())}|{Time(here.Period.Value)} ( it follows the engine )");
    }

    /// <summary>The ripple of a rail by its AC coupled takes: all the steps of the converter are on it.</summary>
    static void Ripple(Judged j, List<Shape> good, Shape here, double level)
    {
        var code = Math.Max(here.Code, good.Max(g => g.Code));
        var (most, rms) = (good.Max(g => g.Swing), good.Max(g => g.Rms));
        var floor = Math.Max(Math.Max(3 * code, 0.012), 0.004 * Math.Abs(level));
        var fine = Math.Max(0.7 * code, 0.002 * Math.Abs(level));
        var (limit, rmsLimit) = (1.5 * most + floor, 1.5 * rms + fine);
        var (pp, was) = (Units.Volts(here.Swing), Span(good.Select(g => g.Swing), Units.Volts));
        if (here.Swing > limit || here.Rms > rmsLimit)
        {
            var strength = Math.Max((here.Swing - most) / (0.5 * most + floor), (here.Rms - rms) / (0.5 * rms + fine));
            var large = here.Swing > 0.05 * Math.Max(0.5, Math.Abs(level));
            var oscillates = here.Freq != null && here.Swing > 0.1 * Math.Max(0.5, Math.Abs(level));
            j.Found.Add(new(large ? 86 : 70, strength,
                $"{(oscillates ? "oscillation" : "ripple")}: good {was}pp, here {pp}pp{(here.Freq is { } f ? $" at {Hertz(f)}" : "")} ( rms {Units.Volts(here.Rms)}, good {Units.Volts(rms)} ){(here.Cut ? " ( larger than the window )" : "")}"));
            return;
        }
        j.Compared.Add($"ripple {was}pp|{pp}pp under {Units.Volts(limit)}pp ( AC coupled )");
        var spike = good.Max(g => Math.Max(Math.Abs(g.Min), Math.Abs(g.Max)));
        var reach = Math.Max(Math.Abs(here.Min), Math.Abs(here.Max));
        var allowed = 1.6 * spike + Math.Max(6 * code, 0.04);
        if (reach > allowed)
        {
            var at = (here.From + Array.FindIndex(here.V, x => Math.Abs(x) > allowed)) / here.Rate;
            j.Found.Add(new(46, reach / allowed + 0.5, $"spikes of {Units.Volts(reach)} on it ( good never over {Units.Volts(spike)} ), first at {Time(at)} of the take ( a long ground lead picks up such: clip it next to the point )", at));
        }
    }

    // ------------------------------------------------------------------------------------------- a ground

    // flat by nature: what tells a bad one is a voltage across its path to the clip while current flows, and noise on it
    static void GroundPoint(Judged j, List<Shape> good, Shape here)
    {
        var code = Math.Max(here.Code, good.Max(g => g.Code));
        var was = good.Average(g => g.Level);
        var floor = Math.Max(3 * code, 0.05);
        if (Math.Abs(here.Level - was) > floor)
            j.Found.Add(new(90, Math.Abs(here.Level - was) / floor, $"ground offset: good {Units.Volts(was)}, here {Units.Volts(here.Level)}: resistance in this ground's path ( lug, strap, connector )"));
        else
            j.Compared.Add($"offset {Units.Volts(was)}|{Units.Volts(here.Level)} ±{Units.Volts(floor)}");
        var most = good.Max(g => g.Swing);
        var allowed = 2 * most + Math.Max(3 * code, 0.05);
        if (here.Swing > allowed)
            j.Found.Add(new(70, here.Swing / allowed, $"noise on the ground: good {Units.Volts(most)}pp, here {Units.Volts(here.Swing)}pp: a poor ground, or the tip touches nothing"));
        else
            j.Compared.Add($"noise {Units.Volts(most)}pp|{Units.Volts(here.Swing)}pp under {Units.Volts(allowed)}pp");
        j.NotJudged.Add("touch ( a tip on nothing can read zero as a good ground does: it was held on the point? ) and a ground without the current it carries in use");
    }

    // ------------------------------------------------------------------------------------------- a start

    /// <summary>Seconds from the first sample to the event every take begins at; null: it did not come.</summary>
    static double? Began(Capture c, string start)
    {
        var word = start.Split(' ');
        var level = double.Parse(word[2], Plain);
        var crossings = Measure.Crossings(c[word[0]], level, 0.1, word[1] == "rise" ? 1 : -1);
        return crossings.Count > 0 ? crossings[0] / c.Rate : null;
    }

    /// <summary>The crossings of a level from a moment on: seconds from the start, up or not.</summary>
    static List<(double At, bool Up)> Crosses(Capture c, string channel, double began, double level, double hysteresis)
    {
        var v = c[channel];
        return [.. Measure.Crossings(v, level, hysteresis, 1).Select(i => (i / c.Rate - began, true))
            .Concat(Measure.Crossings(v, level, hysteresis, -1).Select(i => (i / c.Rate - began, false)))
            .OrderBy(x => x.Item1)];
    }

    /// <summary>Lowest and highest of each of so many bins over from .. to seconds from the start.</summary>
    internal static (float[] Low, float[] High) Envelope(Capture c, string channel, double began, double from, double to, int bins)
    {
        var v = c[channel];
        var (low, high) = (new float[bins], new float[bins]);
        for (var b = 0; b < bins; b++)
        {
            var a = (int)Math.Clamp((began + from + (to - from) * b / bins) * c.Rate, 0, v.Length - 1);
            var z = (int)Math.Clamp((began + from + (to - from) * (b + 1) / bins) * c.Rate, a + 1, v.Length);
            (low[b], high[b]) = Measure.Range(v.AsSpan(a, z - a));
        }
        return (low, high);
    }

    /// <summary>Where the take here leaves what the good takes do, bin by bin: the good ones widened by some bins of
    /// time and by a tolerance in volts.</summary>
    internal static bool[] Apart(List<(float[] Low, float[] High)> good, (float[] Low, float[] High) here, double tolerance, int widen)
    {
        var bins = here.Low.Length;
        var apart = new bool[bins];
        for (var b = 0; b < bins; b++)
        {
            float lowMin = float.MaxValue, lowMax = float.MinValue, highMin = float.MaxValue, highMax = float.MinValue;
            foreach (var (low, high) in good)
                for (var i = Math.Max(0, b - widen); i <= Math.Min(bins - 1, b + widen); i++)
                {
                    lowMin = Math.Min(lowMin, low[i]);
                    lowMax = Math.Max(lowMax, low[i]);
                    highMin = Math.Min(highMin, high[i]);
                    highMax = Math.Max(highMax, high[i]);
                }
            apart[b] = here.Low[b] < lowMin - tolerance || here.Low[b] > lowMax + tolerance ||
                       here.High[b] < highMin - tolerance || here.High[b] > highMax + tolerance;
        }
        return apart;
    }

    static void FromStart(Judged j, Sample s, List<Capture> good, Capture here, Terms t)
    {
        var began = good.Select(c => Began(c, s.Start) ?? throw new ScopeException($"gc: a sample of {s.Name} has no start event", $"gr {s.Name} start=.. new=yes")).ToList();
        if (Began(here, s.Start) is not { } now)
        {
            var reference = s.Start.Split(' ')[0];
            var (low, high) = Measure.Range(here[reference]);
            j.Found.Add(new(100, 10, $"the start never came: good {s.Start}, here {reference} stays {Units.Volts(low)}..{Units.Volts(high)}"));
            return;
        }

        // before the start: what the good takes hold; the take here may hold less of it ( its start came early )
        var pre = began.Min();
        var post = Math.Min(good.Select((c, i) => c.Seconds - began[i]).Min(), here.Seconds - now);
        var channel = s.Channel;

        // the start signal is a signal of the board too: where it is not as in the good one, the takes did not begin at
        // the same moment
        {
            var word = s.Start.Split(' ');
            var level = double.Parse(word[2], Plain);
            int Crossed(Capture c) => Measure.Crossings(c[word[0]], level, 0.1, 1).Count + Measure.Crossings(c[word[0]], level, 0.1, -1).Count;
            var (usual, own) = (good.Max(Crossed), Crossed(here));
            if (own > 2 * usual + 4)
                j.Found.Add(new(101, own / (2.0 * usual + 4), $"the start signal {word[0]}{(s.Reference.Length > 0 && !word[0].Equals(channel, StringComparison.Ordinal) ? $" ( {s.Reference} )" : "")} " +
                    $"toggles by itself here: it passes {Units.Volts(level)} {own} times, good {usual} - a fault of its own; the takes do not begin at the same moment, " +
                    "so the times below are not to be trusted ( record with a start signal that is sound )"));
        }
        var goodShapes = good.Select((c, i) => Shape.Of(c, channel, (int)((began[i] - pre) * c.Rate), (int)((began[i] + post) * c.Rate))).ToList();
        var mine = Shape.Of(here, channel, (int)(Math.Max(0, now - pre) * here.Rate), (int)((now + post) * here.Rate));
        var code = Math.Max(mine.Code, goodShapes.Max(g => g.Code));
        // the ends, not the percentiles: a short pulse, a level held for a moment before the start, count here
        var bottom = goodShapes.Average(g => g.Min);
        var top = goodShapes.Average(g => g.Max);
        var swing = top - bottom;
        var moving = swing > Math.Max(10 * code, 0.3);

        if (moving)
        {
            var (threshold, hysteresis) = ((top + bottom) / 2, Math.Max(0.15 * swing, 3 * code));
            var theirs = good.Select((c, i) => Crosses(c, channel, began[i], threshold, hysteresis)).ToList();
            var ours = Crosses(here, channel, now, threshold, hysteresis);
            // of the times of a moment: what the good takes spread and a share of the record
            double Allowed(List<double> at) => Math.Max(Math.Max(at.Max() - at.Min(), 0.01 * post), Math.Max(0.002, 0.03 * Math.Abs(at.Average())));
            void Timed(string what, string never, List<double> at, double? when, int rank)
            {
                var usual = at.Average();
                j.Moments.Add(new($"{s.Name} {what}", usual, when));
                if (when is not { } w)
                    j.Found.Add(new(rank, 10, $"{never}: good {what} at {Time(usual)} after the start", usual));
                else if (Beyond(w, at, Allowed(at)) is > 1 and var off)
                    j.Found.Add(new(rank - 30, off, $"{(w > usual ? "late" : "early")}: {what} at {Time(w)}, good {Span(at, Time)} after the start", Math.Min(w, usual)));
                else
                    j.Compared.Add($"{what.Replace(' ', '-')} {Span(at, Time)}|{Time(w)} ±{Time(Allowed(at))}");
            }

            if (theirs.All(x => x.Count is > 0 and <= 8))
            {
                foreach (var up in new[] { true, false })
                {
                    var at = theirs.Where(x => x.Any(c => c.Up == up)).Select(x => x.First(c => c.Up == up).At).ToList();
                    if (at.Count < theirs.Count)
                        continue;
                    Timed(up ? "goes high" : "goes low", up ? "never goes high" : "never goes low", at, ours.Where(c => c.Up == up).Select(c => (double?)c.At).FirstOrDefault(), 92);
                }
                var most = theirs.Max(x => x.Count);
                if (ours.Count > most)
                    j.Found.Add(new(68, ours.Count - most + 1, $"extra pulses: {ours.Count} changes of level, good {most}; the first extra one at {Time(ours[most].At)}", ours[most].At));
            }
            else if (theirs.All(x => x.Count > 8))
            {
                Timed("starts its activity", "no activity", [.. theirs.Select(x => x[0].At)], ours.Count > 0 ? ours[0].At : null, 92);
                var counts = theirs.Select(x => (double)x.Count).ToList();
                if (ours.Count > 0 && Beyond(ours.Count, counts, Math.Max(0.2 * counts.Average(), 4)) is > 1 and var off)
                    j.Found.Add(new(72, off, $"{(ours.Count < counts.Average() ? "fewer" : "more")} changes of level: good {Span(counts, x => Units.Fixed(x, 0))}, here {ours.Count}; " +
                                             $"the last at {Time(ours[^1].At)} ( good {Span(theirs.Select(x => x[^1].At), Time)} )", ours[^1].At));
                else if (ours.Count > 0)
                    j.Compared.Add($"changes-of-level {Span(counts, x => Units.Fixed(x, 0))}|{ours.Count}");
            }
            else if (theirs.All(x => x.Count == 0) && ours.Count > 0)
                j.Found.Add(new(68, 5, $"changes level where the good one does not: at {Time(ours[0].At)}", ours[0].At));
        }
        else if (mine.Swing > Math.Max(Math.Max(3 * swing, 10 * code), 0.3))
            j.Found.Add(new(80, 5, $"moves where the good one does not: here {Units.Volts(mine.Low)}..{Units.Volts(mine.High)}"));

        // how it is after the start: the last part of the record, as a signal that goes on
        var after = new Judged();
        Steady(after, [.. good.Select((c, i) => Shape.Of(c, channel, (int)((began[i] + 0.6 * post) * c.Rate), (int)((began[i] + post) * c.Rate)))],
            Shape.Of(here, channel, (int)((now + 0.6 * post) * here.Rate), (int)((now + post) * here.Rate)), t, timing: s.Bus.Length == 0);
        j.Found.AddRange(after.Found.Select(d => d with { Text = "after the start, " + d.Text, At = d.At is { } a ? a - now : null }));
        j.Compared.AddRange(after.Compared);
        j.NotJudged.AddRange(after.NotJudged);

        // the first moment the two part: it points at the cause
        const int Bins = 1000;
        var tolerance = Math.Max(Math.Max(0.12 * swing, 4 * code), 0.08) + goodShapes.Max(g => g.Swing) * (moving ? 0 : 0.5);
        var envelopes = good.Select((c, i) => Envelope(c, channel, began[i], -pre, post, Bins)).ToList();
        var ourEnvelope = Envelope(here, channel, now, -pre, post, Bins);
        // as much in time as a moment may be off without being late; a beat of the signal itself is as much
        var slack = Math.Max(0.015 * post, 0.002);
        if (goodShapes.All(g => g.Freq is > 0))
            slack = Math.Max(slack, Math.Min(1.2 / goodShapes.Min(g => g.Freq!.Value), 0.05 * post));
        var widen = (int)Math.Ceiling(slack * Bins / (post + pre));
        var apart = Apart(envelopes, ourEnvelope, tolerance, widen);
        var far = Apart(envelopes, ourEnvelope, 3 * tolerance, widen);
        var diverged = false;
        for (var b = 0; b + 2 < Bins; b++)
            if ((far[b] || apart[b] && apart[b + 1] && apart[b + 2]) && -pre + (post + pre) * b / Bins >= -now)
            {
                var at = -pre + (post + pre) * b / Bins;
                var (p, q) = far[b] ? (b, b) : (b + 1, b + 2);
                var theirLow = envelopes.Min(e => Math.Min(e.Low[p], e.Low[q]));
                var theirHigh = envelopes.Max(e => Math.Max(e.High[p], e.High[q]));
                var told = $"parts from the good one at {Time(at)}: good {Units.Volts(theirLow)}..{Units.Volts(theirHigh)}, " +
                           $"here {Units.Volts(Math.Min(ourEnvelope.Low[p], ourEnvelope.Low[q]))}..{Units.Volts(Math.Max(ourEnvelope.High[p], ourEnvelope.High[q]))}";
                diverged = true;
                // with the difference that matters most, or a line of its own where the features show none
                if (j.Found.Count == 0)
                    j.Found.Add(new(30, far[b] ? 3 : 1.5, "first " + told, at));
                else
                {
                    var most = j.Found.MaxBy(d => d.Rank)!;
                    j.Found[j.Found.IndexOf(most)] = most with { Text = $"{most.Text}; first {told}", At = at };
                }
                break;
            }
        if (!diverged)
            j.Compared.Add($"course {Time(-pre)}..{Time(post)} within ±{Units.Volts(tolerance)} and ±{Time(slack)}");
    }

    // ------------------------------------------------------------------------------------------- cycles of an engine

    /// <summary>Rising edges of a signal, in samples: through the middle of its swing, deaf to noise.</summary>
    static List<double> Rising(float[] v)
    {
        var q = Dsp.Quantiles(v, 0.005, 0.995);
        var swing = q[1] - q[0];
        return swing < 0.05 ? [] : Measure.Crossings(v, (q[0] + q[1]) / 2, 0.2 * swing, 1);
    }

    // how much longer than the one before the longest gap between two teeth is: 1 - no gap ( every edge is a cycle )
    static double Gap(List<double> edges)
    {
        if (edges.Count < 8)
            return 1;
        var ratios = new double[edges.Count - 2];
        for (var i = 2; i < edges.Count; i++)
            ratios[i - 2] = (edges[i] - edges[i - 1]) / Math.Max(1e-9, edges[i - 1] - edges[i - 2]);
        Array.Sort(ratios);
        var high = ratios[(int)Math.Round(0.995 * (ratios.Length - 1))];
        return high < 1.6 ? 1 : high;
    }

    /// <summary>Where the cycles begin: at the first tooth after each gap, or at every rising edge where there is none.</summary>
    static List<double> Boundaries(float[] v, double gap, double teeth = 0)
    {
        var edges = Rising(v);
        if (gap <= 1)
            return edges;
        if (teeth > 0)
            return Counted(edges, gap, teeth);
        var threshold = 1 + 0.6 * (gap - 1);
        List<double> gaps = [.. Enumerable.Range(2, Math.Max(0, edges.Count - 2)).Where(i => edges[i] - edges[i - 1] > threshold * (edges[i - 1] - edges[i - 2])).Select(i => edges[i])];
        if (gaps.Count < 3)
            return gaps;
        // a signal that drops out makes gaps of its own and may hide one: a turn takes its time, so a gap is the
        // beginning of one only a turn after the last
        var spans = gaps.Zip(gaps.Skip(1), (a, b) => b - a).Order().ToList();
        var turn = spans[3 * spans.Count / 4];
        var first = gaps.FindIndex(a => gaps.Exists(b => Math.Abs(b - a - turn) < 0.15 * turn));
        if (first < 0)
            return gaps;
        List<double> starts = [gaps[first]];
        while (starts[^1] + 0.8 * turn < edges[^1])
        {
            var wanted = starts[^1] + turn;
            var near = gaps.Where(g => Math.Abs(g - wanted) < 0.3 * turn).OrderBy(g => Math.Abs(g - wanted)).Select(g => (double?)g).FirstOrDefault();
            if (near is { } found)
                turn = found - starts[^1]; // the speed changes
            else if (wanted > edges[^1])
                break;
            starts.Add(near ?? wanted);
        }
        return starts;
    }

    // how long a turn is in periods of its own teeth ( 60 for a 60-2 wheel ), of a record with a sound signal
    static double Teeth(float[] v, List<double> starts)
    {
        var edges = Rising(v);
        if (starts.Count < 2 || edges.Count < 3)
            return 0;
        var tooth = Dsp.Median([.. edges.Zip(edges.Skip(1), (a, b) => b - a)]);
        return Dsp.Median([.. starts.Zip(starts.Skip(1), (a, b) => (b - a) / tooth)]);
    }

    /// <summary>The cycles of a signal that may drop out. The speed is told by the teeth that are there ( most of them
    /// stand a tooth apart however much is lost ), a turn is as many teeth as of the good one, and a gap marks a turn
    /// only if it is as long as the wheel's own: a silence of a lost signal has any length and no place.</summary>
    static List<double> Counted(List<double> edges, double gap, double teeth)
    {
        if (edges.Count < 8)
            return [];
        var apart = edges.Zip(edges.Skip(1), (a, b) => b - a).ToList();
        var turn = teeth * Dsp.Median([.. apart]);
        List<double> own = [];
        for (var i = 1; i < apart.Count; i++)
        {
            var before = Dsp.Median([.. apart.Skip(Math.Max(0, i - 8)).Take(Math.Min(8, i))]);
            if (apart[i] > (1 + 0.6 * (gap - 1)) * before && apart[i] < 1.25 * gap * before)
                own.Add(edges[i + 1]);
        }
        if (own.Count == 0)
            return [];
        int Agreeing(double from) => own.Count(g => Math.Abs((g - from) / turn - Math.Round((g - from) / turn)) < 0.08);
        var anchor = own.MaxBy(Agreeing);
        // from that gap both ways, a turn a step: at a gap of the wheel where one stands, else where it has to be
        List<double> Chain(int way)
        {
            var (at, long_) = (anchor, turn);
            var found = new List<double>();
            while (true)
            {
                var wanted = at + way * long_;
                if (wanted < Math.Max(0, edges[0] - 0.05 * long_) || wanted > edges[^1])
                    return found;
                var near = own.Where(g => Math.Abs(g - wanted) < 0.12 * long_).OrderBy(g => Math.Abs(g - wanted)).Select(g => (double?)g).FirstOrDefault();
                if (near is { } there)
                    long_ = Math.Abs(there - at); // the speed changes
                at = near ?? wanted;
                found.Add(at);
            }
        }
        var back = Chain(-1);
        back.Reverse();
        return [.. back, anchor, .. Chain(1)];
    }

    /// <summary>A toothed wheel with a gap: the same number of teeth between the gaps, so it tells its own angle.</summary>
    internal static bool Toothed(float[] v, double rate)
    {
        var edges = Rising(v);
        var gap = Gap(edges);
        if (edges.Count < 20 || gap <= 1 || gap > 4.5)
            return false;
        var starts = Boundaries(v, gap);
        var teeth = starts.Zip(starts.Skip(1), (a, b) => edges.Count(e => e >= a && e < b)).ToList();
        return teeth.Count >= 2 && teeth[0] >= 10 && teeth.All(x => x == teeth[0]);
    }

    /// <summary>One cycle of the point: the angles, 0..360, of its rising and falling edges, or its envelope. Wide: with
    /// the edges a little over both ends, where the partner of an edge at an end may be.</summary>
    sealed record Turn(double Seconds, double At, List<double> Up, List<double> Down, List<double> WideUp, List<double> WideDown, float[] Low, float[] High);

    const int Degrees = 360;

    static List<Turn> Turns(Capture c, string channel, List<double> starts, double bottom, double top)
    {
        var v = c[channel];
        var edges = Dsp.Edges(v, bottom + 0.3 * (top - bottom), bottom + 0.7 * (top - bottom));
        var turns = new List<Turn>();
        for (var i = 0; i + 1 < starts.Count; i++)
        {
            var (a, z) = (starts[i], starts[i + 1]);
            var (low, high) = Envelope(c, channel, a / c.Rate, 0, (z - a) / c.Rate, Degrees);
            List<double> Angles(bool rise, double over) =>
                [.. edges.Where(e => e.Rise == rise && e.At >= a - over && e.At < z + over).Select(e => 360 * (e.At - a) / (z - a))];
            turns.Add(new Turn((z - a) / c.Rate, a / c.Rate, Angles(true, 0), Angles(false, 0), Angles(true, (z - a) / 30), Angles(false, (z - a) / 30), low, high));
        }
        return turns;
    }

    // the edges that have no partner among the others, and how far the farthest of the rest stands from its own
    static (List<double> Lone, double Shift) Partners(List<double> edges, List<double> others, double within)
    {
        var lone = new List<double>();
        var used = new bool[others.Count];
        var shift = 0.0;
        static double Apart(double a, double b) => Math.Abs((a - b + 900) % 360 - 180);
        foreach (var angle in edges)
        {
            var best = -1;
            for (var i = 0; i < others.Count; i++)
                if (!used[i] && (best < 0 || Apart(others[i], angle) < Apart(others[best], angle)))
                    best = i;
            if (best < 0 || Apart(others[best], angle) > within)
                lone.Add(angle);
            else
            {
                used[best] = true;
                shift = Math.Max(shift, Apart(others[best], angle));
            }
        }
        return (lone, shift);
    }

    // of one cycle against another: the edges of the good one that are not here, and those here the good one has not
    static (List<double> Missing, List<double> Extra, double Shift) Matched(Turn good, Turn here, double within)
    {
        var (up, down) = (Partners(good.Up, here.WideUp, within), Partners(good.Down, here.WideDown, within));
        var (extraUp, extraDown) = (Partners(here.Up, good.WideUp, within), Partners(here.Down, good.WideDown, within));
        // a lost pulse is told once: by its rise, by its fall where only that is off
        return (up.Lone.Count > 0 ? up.Lone : down.Lone, extraUp.Lone.Count > 0 ? extraUp.Lone : extraDown.Lone, Math.Max(up.Shift, down.Shift));
    }

    // a course spread a few degrees to both sides: a phase a hair off does not count, a peak that is low does
    static (float[] Low, float[] High) Spread((float[] Low, float[] High) course, int by)
    {
        var (low, high) = (new float[Degrees], new float[Degrees]);
        for (var b = 0; b < Degrees; b++)
        {
            (low[b], high[b]) = (float.MaxValue, float.MinValue);
            for (var i = b - by; i <= b + by; i++)
                (low[b], high[b]) = (Math.Min(low[b], course.Low[(i + Degrees) % Degrees]), Math.Max(high[b], course.High[(i + Degrees) % Degrees]));
        }
        return (low, high);
    }

    static string Angles(IEnumerable<double> angles)
    {
        var list = angles.Select(a => Math.Round(a)).Distinct().Order().ToList();
        return string.Join(' ', list.Take(4).Select(a => Units.Fixed(a % 360, 0))) + "°" + (list.Count > 4 ? $" and {list.Count - 4} more places" : "");
    }

    /// <summary>The point against its cycle: angle for angle, whatever the speed.</summary>
    static void Cycles(Judged j, Sample s, List<Capture> good, Capture here, Terms t)
    {
        var sync = s.Sync == "self" ? s.Channel : s.Sync;
        if (here.Channels.All(c => !c.Name.Equals(sync, StringComparison.OrdinalIgnoreCase)))
        {
            j.Doubts.Add(new($"the take has no {sync}, the signal of the cycle", $"probe on {sync} as when recorded", true));
            return;
        }
        var gap = Gap(Rising(good[0][sync]));
        var starts = good.Select(c => Boundaries(c[sync], gap)).ToList();
        // the one under test may lose its signal: its cycles are found by the teeth of the good one
        var teeth = gap > 1 ? Dsp.Median([.. good.Select((c, i) => Teeth(c[sync], starts[i]))]) : 0;
        var ours = Boundaries(here[sync], gap, teeth);
        if (starts.Any(x => x.Count < 3) || ours.Count < 3)
        {
            if (ours.Count < 3 && starts.All(x => x.Count >= 3))
                j.Found.Add(new(96, 5, $"no cycles: {sync} shows {(Rising(here[sync]).Count == 0 ? "no teeth" : "no gap or under 2 whole cycles")} where the good one turns ( not cranking, or no crank signal )"));
            else
                j.Doubts.Add(new("under 2 whole cycles in a take of the sample", $"gr {s.Name} len=<longer> new=yes"));
            return;
        }

        var whole = good.Select(c => Shape.Of(c, s.Channel, 0, int.MaxValue)).ToList();
        var mine = Shape.Of(here, s.Channel, 0, int.MaxValue);
        var (bottom, top) = (whole.Average(g => g.Bottom), whole.Average(g => g.Top));
        var logic = whole.All(g => g.Logic);
        var takes = good.Select((c, i) => Turns(c, s.Channel, starts[i], bottom, top)).ToList();
        var turns = Turns(here, s.Channel, ours, bottom, top);
        double Speed(IEnumerable<Turn> x) => 60 / Dsp.Median([.. x.Select(y => y.Seconds)]);
        var (was, now) = (Speed(takes.SelectMany(x => x)), Speed(turns));
        j.NotJudged.Add($"speed {Units.Fixed(was, 0)}|{Units.Fixed(now, 0)} cycles/min ( compared in angle )");

        // does the point repeat every cycle, or every 2nd ( a cam against a crank ) .. 4th ?
        bool Alike(Turn a, Turn b) => logic
            ? Matched(a, b, 8) is { Missing.Count: 0, Extra.Count: 0 }
            : Apart([Spread((a.Low, a.High), 3)], Spread((b.Low, b.High), 3), Math.Max(0.2 * (top - bottom), 6 * whole[0].Code), 1).Count(x => x) < 4;
        var period = 1;
        while (period < 4 && !takes.All(x => x.Count <= period || x.Skip(period).Select((turn, i) => Alike(x[i], turn)).All(v => v)))
            period++;
        if (takes.Any(x => x.Count < period))
            period = 1;
        // the takes and the one here begin at any cycle of the period: each is turned to fit the first
        List<Turn>[] Phased(List<Turn> x, int offset) => [.. Enumerable.Range(0, period).Select(p => x.Where((_, i) => (i + offset) % period == p).ToList())];
        int Misfit(List<Turn>[] a, List<Turn>[] b) => Enumerable.Range(0, period).Sum(p => a[p].Count == 0 ? 0 : b[p].Count(turn => !a[p].Any(g => Alike(g, turn))));
        var reference = Phased(takes[0], 0);
        foreach (var other in takes.Skip(1))
        {
            var offset = Enumerable.Range(0, period).MinBy(o => Misfit(reference, Phased(other, o)));
            var fit = Phased(other, offset);
            for (var p = 0; p < period; p++)
                reference[p].AddRange(fit[p]);
        }
        var turned = Enumerable.Range(0, period).MinBy(o => Misfit(reference, Phased(turns, o)));
        var phases = Phased(turns, turned);
        var each = period == 1 ? "a cycle" : $"a cycle ( pattern of {period} cycles )";

        if (logic)
        {
            // where in the angle the good takes put their edges, and how much they wander
            var wander = 0.0;
            foreach (var group in reference.Where(g => g.Count > 1))
                foreach (var turn in group.Skip(1))
                    wander = Math.Max(wander, Matched(group[0], turn, 12).Shift);
            var within = Math.Clamp(2 * wander + 1, 3, 9);
            var (missing, extra) = (new List<double>(), new List<double>());
            var (bad, first) = (0, (double?)null);
            var shifts = new List<double>();
            for (var p = 0; p < period; p++)
                foreach (var turn in phases[p])
                {
                    if (reference[p].Count == 0)
                        continue;
                    var best = reference[p].Select(g => Matched(g, turn, within)).MinBy(x => x.Missing.Count + x.Extra.Count + x.Shift / 1000);
                    if (best.Missing.Count + best.Extra.Count == 0)
                    {
                        shifts.Add(best.Shift);
                        continue;
                    }
                    bad++;
                    first ??= turn.At;
                    missing.AddRange(best.Missing);
                    extra.AddRange(best.Extra);
                }
            var counts = reference.SelectMany(g => g.Select(x => (double)x.Up.Count)).ToList();
            var own = turns.Select(x => (double)x.Up.Count).ToList();
            // every edge that lost its partner has one the same way off: the whole is turned against the cycle
            // ( a few may lack a partner: an edge at the end of the take )
            var turnedBy = extra.Count > 0
                ? missing.Select(m => extra.Select(e => (e - m + 900) % 360 - 180).MinBy(Math.Abs)).Where(d => Math.Abs(d) < 40).Order().ToList()
                : [];
            if (turnedBy.Count >= 0.8 * Math.Max(missing.Count, extra.Count) && turnedBy.Count > 0 && turnedBy[^(1 + turnedBy.Count / 10)] - turnedBy[turnedBy.Count / 10] < 4)
            {
                var by = turnedBy[turnedBy.Count / 2];
                j.Found.Add(new(89, 3 + Math.Abs(by) / within, $"edges {Units.Fixed(Math.Abs(by), 0)}° {(by > 0 ? "later" : "earlier")} than their place in the cycle of {sync}, in {bad} of {turns.Count} cycles: a slipped belt or chain, a moved wheel", first));
            }
            else if (bad > 0)
            {
                var what = missing.Count > 2 * extra.Count ? $"pulses missing at {Angles(missing)} of the cycle"
                    : extra.Count > 2 * missing.Count ? $"extra pulses at {Angles(extra)} of the cycle"
                    : $"pulses at {Angles(extra)} of the cycle instead of {Angles(missing)}";
                j.Found.Add(new(90, 3 + bad, $"{what}: good {Span(counts, x => Units.Fixed(x, 0))} {each}, here {Span(own, x => Units.Fixed(x, 0))}; in {bad} of {turns.Count} cycles, first at {Time(first ?? 0)} of the take", first));
            }
            // all of them a little off their place: a slipped belt or chain
            else if (shifts.Count > 0 && Dsp.Median(shifts) is var drift && drift > Math.Max(2.5, 1.5 * wander + 1))
                j.Found.Add(new(89, drift / Math.Max(2.5, 1.5 * wander + 1), $"edges {Units.Fixed(drift, 1)}° off their place in the cycle of {sync} ( good within {Units.Fixed(wander, 1)}° ): a slipped belt or chain, a moved wheel"));
            else
                j.Compared.Add($"pulses {Span(counts, x => Units.Fixed(x, 0))}|{Span(own, x => Units.Fixed(x, 0))} {each}, angles ±{Units.Fixed(within, 0)}°, {turns.Count} cycles");
            return;
        }

        // an analog signal: its course over the cycle; a sensor that is louder when faster is compared by its shape
        var shapeOnly = Math.Abs(now / was - 1) > 0.1;
        if (shapeOnly)
            j.NotJudged.Add("amplitude ( the speeds differ, a sensor's follows the speed )");
        (float[] Low, float[] High) Scaled(Turn turn)
        {
            if (!shapeOnly)
                return (turn.Low, turn.High);
            var (low, high) = (turn.Low.Min(), turn.High.Max());
            var k = (float)((top - bottom) / Math.Max(high - low, 0.05f));
            return ([.. turn.Low.Select(x => (x - low) * k + (float)bottom)], [.. turn.High.Select(x => (x - low) * k + (float)bottom)]);
        }
        var tolerance = Math.Max(Math.Max(0.15 * (top - bottom), 5 * mine.Code), 0.1);
        var (wrong, worst, from, to, when) = (0, 0, 0, 0, (double?)null);
        for (var p = 0; p < period; p++)
        {
            var theirs = reference[p].Select(x => Spread(Scaled(x), 3)).ToList();
            if (theirs.Count == 0)
                continue;
            foreach (var turn in phases[p])
            {
                var apart = Apart(theirs, Spread(Scaled(turn), 3), tolerance, 1);
                var bins = Enumerable.Range(0, Degrees).Where(b => apart[b]).ToList();
                if (bins.Count < 3)
                    continue;
                wrong++;
                when ??= turn.At;
                if (bins.Count > worst)
                    (worst, from, to) = (bins.Count, bins[0], bins[^1]);
            }
        }
        if (wrong > 0)
            j.Found.Add(new(85, 2 + worst / 10.0, $"the course differs at {from}..{to}° of the cycle ( {worst}° of it ), in {wrong} of {turns.Count} cycles, first at {Time(when ?? 0)} of the take", when));
        else
            j.Compared.Add($"course over the cycle within ±{Units.Volts(tolerance)}, ±3°, {turns.Count} cycles");
    }

    // ------------------------------------------------------------------------------------------- a bus

    static readonly HashSet<string> Addressed = ["can", "lin"];

    static List<Across.Message> Messages(Capture c, string bus, double began)
    {
        var word = bus.Split(' ');
        var keys = word.Skip(1).Select(w => w.Split('=', 2)).ToDictionary(w => w[0], w => w[1]);
        var source = keys.GetValueOrDefault("src") ?? keys.GetValueOrDefault("sda") ?? keys.GetValueOrDefault("mosi") ?? c.Source;
        try
        {
            return [.. Across.Decode(c, word[0], source, k => keys.GetValueOrDefault(k)).Select(m => m with { At = m.At - began })];
        }
        catch (ScopeException e) when (!e.Message.Contains("give ", StringComparison.Ordinal)) // a line that does not move
        {
            return [];
        }
    }

    static string[] Bytes(string text) =>
        text.IndexOf(']') is var at and >= 0 ? [.. text[(at + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeWhile(x => x.Length == 2 && x.All(char.IsAsciiHexDigit))] : [];

    /// <summary>What the messages of the bus say differently.</summary>
    static void Talk(Judged j, Sample s, List<Capture> good, Capture here)
    {
        var bus = s.Bus.Split(' ')[0];
        var code = Codes.Of(bus);
        double Start(Capture c) => s.Start.Length > 0 ? Began(c, s.Start) ?? 0 : 0;
        var theirs = good.Select(c => Messages(c, s.Bus, Start(c))).ToList();
        if (theirs.All(x => x.Count == 0))
        {
            j.NotJudged.Add($"{code}: the sample decodes to nothing, the signal is compared as it is");
            return;
        }
        var ours = Messages(here, s.Bus, Start(here));
        if (ours.Count == 0)
        {
            var sample = theirs.First(x => x.Count > 0);
            j.Found.Add(new(93, 10, $"{code}: no messages at all: good {sample.Count}, the first '{sample[0].Text}'", sample[0].At));
            return;
        }

        var faults = ours.Where(m => m.Fault != null).ToList();
        var usualFaults = theirs.Max(x => x.Count(m => m.Fault != null));
        if (faults.Count > usualFaults)
            j.Found.Add(new(76, faults.Count > usualFaults + 1 ? 1 + faults.Count / 3.0 : 1.5,
                $"{code}: {faults.Count} bad messages of {ours.Count} ( {faults[0].Fault} ), good {usualFaults}; first at {Time(faults[0].At)}", faults[0].At));
        else
            j.Compared.Add($"{code}-errors {usualFaults}|{faults.Count}");

        if (Addressed.Contains(bus))
        {
            var sound = theirs.Select(x => x.Where(m => m.Fault == null).ToList()).ToList();
            var mine = ours.Where(m => m.Fault == null).ToList();
            var always = sound[0].Select(m => m.Kind).Distinct().Where(k => sound.All(x => x.Any(m => m.Kind == k))).ToList();
            double? Every(List<Across.Message> messages, string kind)
            {
                var at = messages.Where(m => m.Kind == kind).Select(m => m.At).ToList();
                return at.Count > 2 ? Dsp.Median([.. at.Skip(1).Zip(at, (b, a) => b - a)]) : null;
            }
            var (present, constant, varying) = (0, 0, 0);
            var before = j.Found.Count;
            foreach (var kind in always)
            {
                var period = Every(sound[0], kind);
                if (mine.All(m => m.Kind != kind))
                {
                    j.Found.Add(new(89, 10, $"{code}: {kind} missing ( good {(period is { } p ? $"every {Time(p)}" : "has it")} )"));
                    continue;
                }
                present++;
                if (period is { } usual && Every(mine, kind) is { } own && Math.Abs(own - usual) > 0.2 * usual)
                    j.Found.Add(new(62, Math.Abs(own - usual) / (0.2 * usual), $"{code}: {kind} every {Time(own)}, good every {Time(usual)}"));
                // bytes that never change in the good one and are other here; counters and readings change there too
                var samples = sound.SelectMany(x => x.Where(m => m.Kind == kind)).Select(m => Bytes(m.Text)).ToList();
                var data = mine.Where(m => m.Kind == kind).ToList();
                var length = samples.Min(b => b.Length);
                for (var i = 0; i < length; i++)
                {
                    var values = samples.Select(b => b[i]).Distinct().ToList();
                    if (values.Count != 1 || samples.Count < 3)
                    {
                        varying++;
                        continue;
                    }
                    constant++;
                    var other = data.Where(m => Bytes(m.Text) is var b && i < b.Length && b[i] != values[0]).ToList();
                    if (other.Count > data.Count / 4)
                        j.Found.Add(new(58, 3, $"{code}: {kind} byte {i + 1}: good always {values[0]}, here {Bytes(other[0].Text)[i]}", other[0].At));
                    else if (other.Count > 0 && samples.Count >= 10)
                        j.Found.Add(new(57, 2, $"{code}: {kind} byte {i + 1}: good always {values[0]}, here once in {data.Count} {Bytes(other[0].Text)[i]} at {Time(other[0].At)}", other[0].At));
                }
                if (data.Count > 0 && Bytes(data[0].Text).Length != length && samples.All(b => b.Length == length))
                    j.Found.Add(new(58, 3, $"{code}: {kind} has {Bytes(data[0].Text).Length} data bytes, good {length}"));
            }
            var known = sound.SelectMany(x => x.Select(m => m.Kind)).ToHashSet();
            foreach (var kind in mine.Select(m => m.Kind).Distinct().Where(k => !known.Contains(k)).Take(4))
                j.Found.Add(new(55, 3, $"{code}: {kind} that the good one does not send, first at {Time(mine.First(m => m.Kind == kind).At)}", mine.First(m => m.Kind == kind).At));
            if (j.Found.Count == before)
                j.Compared.Add($"{code}-messages {present} ids, their periods ±20% and {constant} constant bytes");
            if (varying > 0)
                j.NotJudged.Add($"{code}: {varying} bytes that change in the good one too");
            return;
        }

        // a talk in an order ( a boot log, the accesses of a memory ): where it leaves the good one or stops. A message
        // the good takes themselves do not agree on is data, not the board
        int Longest() => theirs.Max(x => x.Count);
        bool Varies(int i) => theirs.Where(x => i < x.Count).Select(x => x[i].Text).Distinct().Count() > 1;
        var same = 0;
        while (same < ours.Count && same < Longest() && (theirs.Any(x => same < x.Count && x[same].Text == ours[same].Text) || Varies(same)))
            same++;
        var reference = theirs.MaxBy(x => x.Count)!;
        if (same < reference.Count && same < ours.Count && same + 1 < reference.Count)
            j.Found.Add(new(89, 5, $"{code}: the same for {same} messages, then good '{reference[same].Text}', here '{ours[same].Text}' at {Time(ours[same].At)}", ours[same].At));
        else if (same == ours.Count && ours.Count < theirs.Min(x => x.Count) - 1)
            j.Found.Add(new(91, 5, $"{code}: stops after {same} messages ( last '{ours[^1].Text}' at {Time(ours[^1].At)} ); the good one goes on with '{reference[same].Text}'", ours[^1].At));
        else
            j.Compared.Add($"{code}-messages the same {same} in order");
    }

    // ------------------------------------------------------------------------------------------- when nothing can be said

    // how much of a take is one sine of the mains, and how large: a tip in the air, a ground clip that is off
    static (double Share, double Volts, double Hz) Hum(float[] v, double rate)
    {
        var best = (Share: 0.0, Volts: 0.0, Hz: 0.0);
        if (v.Length / rate < 0.012)
            return best;
        var step = Math.Max(1, v.Length / 20_000);
        foreach (var hz in new[] { 50.0, 60.0 })
        {
            // least squares of level + a sin + b cos
            double n = 0, s = 0, c = 0, ss = 0, cc = 0, sc = 0, y = 0, ys = 0, yc = 0, yy = 0;
            for (var i = 0; i < v.Length; i += step)
            {
                var (sin, cos) = Math.SinCos(2 * Math.PI * hz * i / rate);
                double x = v[i];
                (n, s, c, ss, cc, sc) = (n + 1, s + sin, c + cos, ss + sin * sin, cc + cos * cos, sc + sin * cos);
                (y, ys, yc, yy) = (y + x, ys + x * sin, yc + x * cos, yy + x * x);
            }
            var (a11, a22, a12) = (ss - s * s / n, cc - c * c / n, sc - s * c / n);
            var (b1, b2) = (ys - s * y / n, yc - c * y / n);
            var det = a11 * a22 - a12 * a12;
            var total = yy - y * y / n;
            if (det <= 0 || total <= 0)
                continue;
            var (p, q) = ((a22 * b1 - a12 * b2) / det, (a11 * b2 - a12 * b1) / det);
            var share = (p * b1 + q * b2) / total;
            if (share > best.Share)
                best = (share, 2 * Math.Sqrt(p * p + q * q), hz);
        }
        return best;
    }

    static bool TenFold(double good, double here) => Math.Abs(good) > 0.3 && here / good is var r && (Math.Abs(r - 0.1) < 0.008 || Math.Abs(r - 10) < 0.8);

    /// <summary>What keeps the takes from telling: added to the judgement.</summary>
    static void Doubts(Judged j, Sample s, List<Capture> good, Capture here, Terms t)
    {
        var channel = s.Channel;
        var theirs = good.Select(c => Shape.Of(c, channel, 0, int.MaxValue)).ToList();
        var mine = Shape.Of(here, channel, 0, int.MaxValue);
        var code = theirs.Max(x => x.Code);
        var again = s.Start.Length > 0 ? "switch it off, then " : "";

        double Size(Shape x) => x.Logic ? x.Top - x.Bottom : Math.Max(Math.Abs(x.Level), x.Swing);
        var reach = theirs.Max(x => Math.Max(Math.Abs(x.Min), Math.Abs(x.Max)));
        var nothing = reach < Math.Max(3 * code, 0.08);
        if (nothing && Math.Max(Math.Abs(mine.Min), Math.Abs(mine.Max)) < Math.Max(3 * mine.Code, 0.08))
            j.Doubts.Add(new($"nothing on {channel} in either: neither take shows this point working", $"power and the probe checked, {again}gr {s.Name} new=yes ( a ground point: gr {s.Name} new=yes ground=yes )"));
        else if (nothing)
            j.Doubts.Add(new($"the sample shows nothing on {channel}", $"gr {s.Name} new=yes on the good one", true));
        if (!t.SwitchOk && theirs.All(x => TenFold(Size(x), Size(mine))))
            j.Doubts.Add(new($"the values here are {(Size(mine) < Size(theirs[0]) ? "a tenth" : "ten times")} of the good one: the x1/x10 switch of the probe is other than when recorded",
                $"set the switch as then ( or probe{channel[^1]}=10 ), gc {s.Name} again; switch=ok if it is the board", true));
        if (s.Start.Length == 0 && Hum(mine.V, mine.Rate) is { Share: > 0.6 } hum && hum.Volts > Math.Max(10 * mine.Code, 0.05) && Math.Abs(mine.Level) < 1.5 * hum.Volts &&
            !theirs.Any(x => Hum(x.V, x.Rate) is { Share: > 0.3 }))
            j.Doubts.Add(new($"what is here is mains hum ( {Units.Fixed(hum.Hz, 0)}Hz, {Units.Volts(hum.Volts)}pp around {Units.Volts(mine.Level)} ): the tip touches nothing or the ground clip is off",
                $"clip the ground, put the tip on the point, gc {s.Name} again", true));
        var size = theirs.Max(Size);
        if (!nothing && size > 0.05 && 3 * code > 0.1 * size)
            j.Doubts.Add(new($"too coarse: a step of the sample is {Units.Volts(code)}, a change under {Units.Volts(3 * code)} of {Units.Volts(size)} would not be seen",
                $"{WindowWords(s.Name, channel)}<the voltage expected>"));
        if (theirs.Any(x => x.Cut) || mine.Cut && j.Found.Count == 0)
            j.Doubts.Add(new($"cut off at the end of the window {(mine.Cut ? "here" : "in the sample")}: what is beyond it is not seen", $"{WindowWords(s.Name, channel)}<more volts>"));
        // a few edges far apart are a slow signal; close together they are one short event, which is a thing to compare
        if (s.Start.Length == 0 && s.Sync.Length == 0 && s.Bus.Length == 0 && theirs.All(x => x.Logic && x.Edges is > 0 and < 4 && (x.Edges == 1 || x.Pulse > 0.05 * x.Seconds)))
            j.Doubts.Add(new($"too short: {theirs[0].Edges} edges in {Time(theirs[0].Seconds)} tell neither the frequency nor the pulses", $"gr {s.Name} len={Time(10 * theirs[0].Seconds)} new=yes"));
        if (good.Count == 1)
        {
            j.Doubts.Add(new("one good take tells no spread", $"{again}gr {s.Name} adds a take ( best of another good board ), then gc {s.Name}"));
            if (j.Found.Count > 0 && j.Found.All(d => d.Strength < 1.5))
                j.Doubts.Add(new("only weak differences, against a single take: that may be its own spread", $"{again}gr {s.Name}, then gc {s.Name}", true));
        }
    }

    // ------------------------------------------------------------------------------------------- the judgement

    /// <summary>good, ripple: the takes of the sample and their AC coupled twins; here, fine: the same of the one under
    /// test.</summary>
    static Judged Judge(Sample s, List<Capture> good, List<Capture> ripple, Capture here, Capture? fine, Terms t)
    {
        var j = new Judged();
        t = t with { AnySpeed = t.AnySpeed || s.AnySpeed };
        if (s.Ground)
        {
            GroundPoint(j, [.. good.Select(c => Shape.Of(c, s.Channel, 0, int.MaxValue))], Shape.Of(here, s.Channel, 0, int.MaxValue));
            return j;
        }
        if (s.Start.Length > 0)
            FromStart(j, s, good, here, t);
        else
        {
            var theirs = good.Select(c => Shape.Of(c, s.Channel, 0, int.MaxValue)).ToList();
            var mine = Shape.Of(here, s.Channel, 0, int.MaxValue);
            var cycle = s.Sync.Length > 0;
            var ac = ripple.Count > 0 && fine != null;
            Steady(j, theirs, mine, t, timing: !cycle && s.Bus.Length == 0, shape: !cycle, ripple: !ac);
            var dead = j.Found.Any(d => d.Rank == 100);
            if (ac && !dead)
                Ripple(j, [.. ripple.Select(c => Shape.Of(c, s.Channel, 0, int.MaxValue))], Shape.Of(fine!, s.Channel, 0, int.MaxValue), mine.Level);
            else if (!ac && !dead && theirs.All(Rail))
            {
                var code = theirs.Max(x => x.Code);
                if (3 * code > 0.02)
                    j.NotJudged.Add($"ripple under {Units.Volts(1.5 * theirs.Max(x => x.Swing) + 3 * code)}pp ( no AC coupled take of it )");
            }
            if (cycle)
                Cycles(j, s, good, here, t);
        }
        if (s.Bus.Length > 0)
            Talk(j, s, good, here);
        Doubts(j, s, good, here, t);
        j.Found = [.. j.Found.OrderByDescending(d => d.Rank).ThenByDescending(d => d.Strength)];
        return j;
    }
}
