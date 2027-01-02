// What happens once in a long record: the hunt for glitches, dropouts and intermittent faults ( gl ), on any signal -
// a logic line, a beat of an analog wave, a level - and the power of a load from its voltage and current ( pf ). The
// signal tells what it is; the thresholds come from it. Pure.

namespace AdHocScope;

/// <summary>One thing out of the ordinary: seconds, what, and how far ( for the order of the list ).</summary>
public sealed record Fault(double At, double Seconds, string Kind, string What, double Weight);

public sealed class GlitchResult : Finding
{
    /// <summary>"logic", "periodic" or "level".</summary>
    public string Signal = "";
    public List<Fault> Faults = [];
}

public sealed class PowerResult : Finding
{
    public double Vrms, Irms, Mean, Apparent, Factor, Energy, PeakPower, PeakCurrent, Vdc, Idc, Hz;
}

public static class Hunt
{
    static readonly HashSet<string> Names = ["glitches", "power"];

    internal static bool Is(string command) => Names.Contains(command);
    internal static IEnumerable<string> Commands => Names;

    internal static (Report Report, Capture Capture) Run(string command, List<string> words, Func<string, string?> take, Func<Capture> capture)
    {
        double? Number(string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;
        if (command == "power")
        {
            var v = take("v")?.ToLowerInvariant();
            var i = take("i")?.ToLowerInvariant();
            var scale = Number("scale", 'n');
            var shunt = Number("shunt", 'n');
            var on = capture();
            var found = on.Power(v ?? (words.Count > 0 ? words[0].ToLowerInvariant() : "ch1"), i ?? (words.Count > 1 ? words[1].ToLowerInvariant() : "ch2"),
                shunt is > 0 ? 1 / shunt : scale);
            return (found.Report, on);
        }
        var named = words.Count == 0 ? take("src") : null;
        var thr = Number("thr", 'v');
        var limit = (int)(Number("limit", 'n') ?? 12);
        var c = capture();
        return (c.Glitches((words.Count > 0 ? words[0] : named ?? c.Source).ToLowerInvariant(), thr, limit).Report, c);
    }

    // ------------------------------------------------------------------------------------------- glitches and dropouts

    /// <summary>Everything that happens rarely in a source: spikes, short pulses, runts, pulses or cycles missing, weak
    /// cycles, silences and jumps. thr: volts a spike must stand off its surroundings.</summary>
    public static GlitchResult Glitches(this Capture c, string? source = null, double? threshold = null, int limit = 12)
    {
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 64);
        var v = w.V;
        var result = new GlitchResult();
        var report = result.Report;
        var faults = result.Faults;
        // the middles of a signal that is faster than the points are no signal: nothing can be searched in them
        if (w.Fast)
        {
            result.Signal = "unreadable";
            report.Line($"{w.Name}: {Dsp.V(Measure.Range(w.Low).Min)}..{Dsp.V(Measure.Range(w.High).Max)}, {Dsp.S(w.Seconds, 3)}");
            report.Warning($"faults cannot be searched: {w.Name} is {c.FasterText}; or the record memory, me, then gl {w.Name}");
            return result;
        }
        var two = Dsp.TwoLevels(v);
        var swing = two.High - two.Low;
        var noise = Dsp.Noise(v);
        var (min, max) = Measure.Range(v);
        void Add(double from, double to, string kind, string what, double weight) => faults.Add(new Fault(w.Time(from), (to - from) / w.Rate, kind, what, weight));

        var moving = max - min > Math.Max(0.05, 12 * noise);
        var logic = two.Share >= 0.8 && swing > 0.5 && swing > 8 * noise;
        List<Dsp.Edge> edges = [];
        if (moving && logic)
            edges = Dsp.Edges(v, two.Low + 0.3 * swing, two.Low + 0.7 * swing);
        if (edges.Count < 6) // a level with one dip also dwells at two values: that is not a logic signal
        {
            logic = false;
            if (moving)
                edges = Dsp.Edges(v, (min + max) / 2 - 0.15 * (max - min), (min + max) / 2 + 0.15 * (max - min));
        }
        List<double> rises = [], periods = [];
        double period = 0;
        var steady = false;
        void Beat(List<Dsp.Edge> of)
        {
            rises = [.. of.Where(e => e.Rise).Select(e => e.At)];
            periods = [.. rises.Zip(rises.Skip(1), (a, b) => b - a)];
            period = Dsp.Median(periods);
            steady = periods.Count >= 6 && periods.Count(p => Math.Abs(p - period) <= 0.12 * period) >= 0.75 * periods.Count;
        }
        Beat(edges);
        // the ends of the record are its very faults: a few spikes put the middle where the wave never goes
        var typical = Dsp.Quantiles(v, 0.005, 0.995);
        var span = typical[1] - typical[0];
        if (!logic && !steady && moving && span >= 0.35 * (max - min) && span > 12 * noise)
        {
            var again = Dsp.Edges(v, (typical[0] + typical[1]) / 2 - 0.15 * span, (typical[0] + typical[1]) / 2 + 0.15 * span);
            var (keptRises, keptPeriods, keptPeriod) = (rises, periods, period);
            Beat(again);
            if (steady)
                edges = again;
            else
                (rises, periods, period) = (keptRises, keptPeriods, keptPeriod);
        }
        Vehicle.Toothed? toothed = null;

        if (logic)
        {
            result.Signal = "logic";
            var widths = new List<(double From, double To, bool High)>();
            for (var i = 0; i + 1 < edges.Count; i++)
                widths.Add((edges[i].At, edges[i + 1].At, edges[i].Rise));
            foreach (var high in new[] { true, false })
            {
                var mine = widths.Where(p => p.High == high).Select(p => p.To - p.From).Order().ToList();
                if (mine.Count < 4)
                    continue;
                var usual = mine[mine.Count / 2];
                // widths that keep to one value make any other one a fault; of a modulated signal only the very short are
                var even = mine.Count >= 8 && mine.Count(x => Math.Abs(x - usual) <= 0.1 * usual) >= 0.9 * mine.Count;
                foreach (var p in widths.Where(p => p.High == high))
                {
                    var width = p.To - p.From;
                    string Said() => $"{(high ? "high" : "low")} for {w.T(width)} where {w.T(usual)} is usual";
                    if (width < 0.25 * usual && usual > 8)
                        Add(p.From, p.To, "glitch", Said(), 1 - width / usual);
                    else if (even && steady && width > 1.35 * usual && width < 0.9 * period)
                        Add(p.From, p.To, "long", Said(), width / usual);
                    else if (even && steady && width < 0.65 * usual && usual > 8)
                        Add(p.From, p.To, "short", Said(), usual / width);
                }
            }
            foreach (var (from, to, what) in Search.Found(c, v, "runt", null))
                Add(from / w.Scale, to / w.Scale, "runt", $"a pulse that {what}", 1);
        }

        if (steady)
        {
            if (!logic)
                result.Signal = "periodic";
            // cycles lost, added, and of another height
            var heights = new List<double>();
            for (var k = 0; k + 1 < rises.Count; k++)
            {
                var (lo, hi) = Measure.Range(v.AsSpan((int)rises[k], Math.Max(1, (int)rises[k + 1] - (int)rises[k])));
                heights.Add(hi - lo);
            }
            var height = Dsp.Median(heights);
            // a crankshaft wheel leaves teeth out on purpose: its gap, once a turn, is no missing cycle
            if (periods.Any(p => p > 1.6 * period))
                toothed = Vehicle.Wheeled(c, w.Name);
            for (var k = 0; k < periods.Count; k++)
            {
                if (toothed != null && toothed.Within(rises[k] * w.Scale, rises[k + 1] * w.Scale))
                    continue;
                if (periods[k] > 1.6 * period)
                    Add(rises[k], rises[k + 1], "missing", $"{Math.Max(1, (int)Math.Round(periods[k] / period) - 1)} cycles missing ( {w.T(periods[k])} instead of {w.T(period)} )", periods[k] / period);
                else if (periods[k] < 0.6 * period)
                    Add(rises[k], rises[k + 1], "extra", $"a cycle of {w.T(periods[k])} where {w.T(period)} is usual", period / periods[k]);
                else if (heights[k] < 0.7 * height)
                    Add(rises[k], rises[k + 1], "weak", $"a cycle of {Dsp.V(heights[k])} pp where {Dsp.V(height)} is usual", height / Math.Max(1e-3, heights[k]));
                else if (heights[k] > 1.35 * height)
                    Add(rises[k], rises[k + 1], "big", $"a cycle of {Dsp.V(heights[k])} pp where {Dsp.V(height)} is usual", heights[k] / height);
            }
        }
        // silences: nothing for long in a signal that otherwise moves
        if (edges.Count >= 8)
        {
            var gaps = edges.Zip(edges.Skip(1), (a, b) => b.At - a.At).Order().ToList();
            var long_ = gaps[(int)(0.9 * (gaps.Count - 1))];
            for (var i = 0; i <= edges.Count; i++)
            {
                double from = i == 0 ? 0 : edges[i - 1].At, to = i == edges.Count ? w.N : edges[i].At;
                if (to - from > Math.Max(8 * long_, 0.02 * w.N) && toothed?.Within(from * w.Scale, to * w.Scale) != true && !faults.Any(f => f.Kind == "missing" && Math.Abs(f.At - w.Time(from)) < (to - from) / w.Rate))
                    Add(from, to, "silence", $"no change for {w.T(to - from)}", (to - from) / long_);
            }
        }

        // spikes: what a median of a short window does not have. The window follows the beat; of a level it is a 200th of
        // the record, so that a dip of some milliseconds is still shorter than half of it
        var half = (int)Math.Clamp(steady ? period / 20 : logic ? 10 : w.N / 400, 2, 200);
        var usualLine = SampleFilters.Median(v, half);
        // what an honest wave already differs from its median by is not a spike
        var residue = new float[v.Length];
        for (var i = 0; i < v.Length; i++)
            residue[i] = Math.Abs(v[i] - usualLine[i]);
        // what is ordinary is the most a usual stretch of the record shows, the median of many stretches: the faults
        // looked for are in few of them and do not lift the bar they have to pass
        var stretch = Math.Max(4 * half + 1, v.Length / 200);
        var most = new List<double>();
        for (var from = 0; from + stretch <= v.Length; from += stretch)
            most.Add(Measure.Range(residue.AsSpan(from, stretch)).Max);
        var ordinary = most.Count > 0 ? Dsp.Median(most) : Dsp.Quantiles(residue, 0.99)[0];
        var floor = Math.Max(0.02 * (max - min), Math.Min(0.08 * (max - min), 0.25 * span));
        var bound = threshold ?? Math.Max(Math.Max(8 * noise, 2 * ordinary), floor);
        for (var i = 0; i < v.Length; i++)
        {
            var d = w.High[i] - usualLine[i];
            var e = usualLine[i] - w.Low[i];
            if (d <= bound && e <= bound)
                continue;
            var from = i;
            double worst = 0, peak = v[i];
            for (; i < v.Length && (w.High[i] - usualLine[i] > bound || usualLine[i] - w.Low[i] > bound); i++)
            {
                var up = w.High[i] - usualLine[i] >= usualLine[i] - w.Low[i];
                var off = up ? w.High[i] - usualLine[i] : usualLine[i] - w.Low[i];
                if (off > worst)
                    (worst, peak) = (off, up ? w.High[i] : w.Low[i]);
            }
            // what stands off at an end of the record is not known to come back: an edge there is no spike
            if (from > 0 && i < v.Length && i - from <= 2 * half && (!logic || !edges.Any(x => Math.Abs(x.At - from) <= half)))
                Add(from, i, "spike", $"a {(peak < usualLine[from] ? "dip" : "spike")} to {Dsp.V(peak)} for {w.T(i - from)}", worst / bound);
        }

        // a cycle made taller or cut in two by a spike is told once, as the spike
        faults.RemoveAll(f => f.Kind is "big" or "extra" && faults.Any(x => x.Kind == "spike" && x.At >= f.At && x.At <= f.At + f.Seconds));

        // jumps and flat stretches of a level without a beat
        if (!logic && !steady)
        {
            result.Signal = "level";
            var width = Math.Max(2, w.N / 2000);
            var means = SampleFilters.Resample(v, w.Rate, w.Rate / width);
            var steps = means.Zip(means.Skip(1), (a, b) => (double)Math.Abs(b - a)).ToList();
            var usualStep = Dsp.Median(steps);
            var jump = threshold ?? Math.Max(Math.Max(10 * usualStep, 0.2 * (max - min)), 0.1);
            for (var i = 0; i < steps.Count; i++)
                if (steps[i] > jump && !faults.Any(f => f.Kind == "spike" && Math.Abs(f.At - w.Time((double)i * width)) <= f.Seconds + 3 * width / w.Rate))
                {
                    Add((double)i * width, (i + 2.0) * width, "jump", $"from {Dsp.V(means[i])} to {Dsp.V(means[i + 1])} within {w.T(2 * width)}", steps[i] / jump);
                    i += 2;
                }
            // the level itself held exactly still while it otherwise lives: the converter is cut or the line is stuck
            if (noise > 0)
            {
                var run = 1;
                for (var i = 1; i <= v.Length; i++)
                    if (i < v.Length && v[i] == v[i - 1])
                        run++;
                    else
                    {
                        if (run > Math.Max(200, v.Length / 100))
                            Add(i - run, i, "flat", $"held at {Dsp.V(v[i - 1])} without noise for {w.T(run)}", run / 200.0);
                        run = 1;
                    }
            }
        }
        if (result.Signal == "")
            result.Signal = steady ? "periodic" : "level";

        faults.Sort((a, b) => a.At.CompareTo(b.At));
        report.Line($"{w.Name}: a {(result.Signal == "logic" ? "logic signal" : result.Signal == "periodic" ? "repeating wave" : "level")}, {Dsp.V(min)}..{Dsp.V(max)}" +
                    (steady ? $", a beat of {Units.Si(w.Rate / period, "Hz", 4)}" : "") + $", {Dsp.S(w.Seconds, 3)} looked through ( spikes beyond {Dsp.V(bound)} )");
        if (c.Gaps.Count > 0)
            report.Warning(c.GapsText());
        if (toothed != null)
            report.Line(toothed.Told(w.Name));
        if (!moving && faults.Count == 0)
        {
            report.Ok($"it stays at {Dsp.V((min + max) / 2)} and nothing stands out of the noise");
            return result;
        }
        if (faults.Count == 0)
        {
            report.Ok("no spike, short pulse, missing or odd cycle: nothing happens that the rest does not do");
            report.Line("a rarer fault: a longer record, or wait for it ( w 60 'pulse<..' 'vmax>..' )");
            return result;
        }
        var kinds = faults.GroupBy(f => f.Kind).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}");
        report.Problem($"{faults.Count} faults: {string.Join(", ", kinds)}");
        // the same fault again and again is one line
        var alike = faults.GroupBy(f => (f.Kind, What: f.What.Split(" ( ")[0])).OrderByDescending(g => g.Max(f => f.Weight)).ToList();
        var told = 0;
        foreach (var group in alike.Take(limit).OrderBy(g => g.Min(f => f.At)))
        {
            var list = group.ToList();
            told += list.Count;
            report.Line(list.Count < 3
                ? string.Join('\n', list.Select(f => $"  t={Report.At(f.At)} {f.What}"))
                : $"  {list.Count} times {list[0].What}, at t={string.Join(", ", list.Take(4).Select(f => Report.At(f.At)))}{(list.Count > 4 ? $" ... {Report.At(list[^1].At)}" : "")}");
            foreach (var f in list)
                if (report.Places.Count < 16)
                    report.Places.Add(new Place(f.At, f.At + Math.Max(f.Seconds, 1 / w.Rate), Text: f.Kind));
        }
        if (faults.Count > told)
            report.Line($"  ... {faults.Count - told} more ( limit= )");
        // faults that keep a time of their own name a cause
        if (faults.Count >= 5)
        {
            var apart = faults.Zip(faults.Skip(1), (a, b) => b.At - a.At).Where(d => d > 2 / w.Rate).ToList();
            var usual = Dsp.Median(apart);
            if (usual > 0 && apart.Count(d => Math.Abs(d - usual) < 0.05 * usual) > 0.7 * apart.Count)
                report.Line($"they come every {Dsp.S(usual, 4)} ( {Units.Si(1 / usual, "Hz", 3)} ): look for what has that beat - a switching supply, ignition, a PWM load");
        }
        if (faults.Count > 0)
            report.Line("next: a second input on the suspected cause, then tm");
        return result;
    }

    // ------------------------------------------------------------------------------------------- power

    /// <summary>Power of a load from its voltage and its current, the current as volts of a shunt or a clamp: aPerV amps a
    /// volt ( 1 / shunt ohms ). Over whole periods where the voltage keeps a beat.</summary>
    public static PowerResult Power(this Capture c, string voltage = "ch1", string current = "ch2", double? aPerV = null)
    {
        if (aPerV is not { } k || k == 0)
            throw new ScopeException("pf: how many amps is a volt of the current input?", "shunt=0.1 ( ohms of the resistor ) or scale=10 ( A per V of the clamp: 100 mV/A is scale=10 )");
        var v = Dsp.Read(c, voltage);
        var i = Dsp.Read(c, current);
        foreach (var x in new[] { v, i })
            if (x.Fast)
                throw new ScopeException($"pf: {x.Name} is {c.FasterText}", "or the record memory, me, then pf");
        var n = Math.Min(v.N, i.N);
        var m = Measure.Of(v.V.AsSpan(0, n), v.Rate);
        var result = new PowerResult { Hz = m.Freq ?? 0 };
        var report = result.Report;
        var (from, to) = m.Rises.Length > 1 ? ((int)Math.Ceiling(m.Rises[0]), (int)Math.Ceiling(m.Rises[^1])) : (0, n);

        double sv = 0, si = 0, svv = 0, sii = 0, sp = 0, peak = 0, amps = 0;
        for (var x = from; x < to; x++)
        {
            double u = v.V[x], a = i.V[x] * k, p = u * a;
            sv += u;
            si += a;
            svv += u * u;
            sii += a * a;
            sp += p;
            peak = Math.Max(peak, Math.Abs(p));
        }
        for (var x = 0; x < n; x++)
            amps = Math.Max(amps, Math.Abs(i.V[x] * k));
        var count = Math.Max(1, to - from);
        (result.Vdc, result.Idc) = (sv / count, si / count);
        (result.Vrms, result.Irms) = (Math.Sqrt(svv / count), Math.Sqrt(sii / count));
        result.Mean = sp / count;
        result.Apparent = result.Vrms * result.Irms;
        result.Factor = result.Apparent > 0 ? result.Mean / result.Apparent : 0;
        result.Energy = result.Mean * n / v.Rate;
        (result.PeakPower, result.PeakCurrent) = (peak, amps);

        string Amps(double x) => Units.Si(x, "A", 3);
        report.Line($"{voltage} x {current} * {Units.Fixed(k, 3)} A/V" + (m.Rises.Length > 1 ? $", over {m.Rises.Length - 1} whole periods of {Units.Si(result.Hz, "Hz", 4)}" : ", over the whole record"));
        report.Line($"voltage {Units.Fixed(result.Vrms, 2)} V rms ( mean {Units.Fixed(result.Vdc, 2)} V ), current {Amps(result.Irms)} rms ( mean {Amps(result.Idc)}, peak {Amps(amps)} )");
        report.Line($"power {Units.Si(result.Mean, "W", 4)}, apparent {Units.Si(result.Apparent, "VA", 4)}, factor {Units.Fixed(result.Factor, 3)}, " +
                    $"peak {Units.Si(peak, "W", 3)}, energy of the record {Units.Si(result.Energy, "J", 3)}");
        if (result.Mean < 0)
            report.Warning("the power is negative: the current probe or the shunt is the other way round ( i=ch2/inv ), or the load returns energy");
        // the first push of a load against what it draws later
        if (n > 100)
        {
            double head = 0, later = 0;
            for (var x = 0; x < n / 10; x++)
                head = Math.Max(head, Math.Abs(i.V[x] * k));
            for (var x = n / 2; x < n; x++)
                later = Math.Max(later, Math.Abs(i.V[x] * k));
            if (later > 0 && head > 2 * later)
                report.Line($"inrush: {Amps(head)} at the start against {Amps(later)} later");
        }
        return result;
    }
}
