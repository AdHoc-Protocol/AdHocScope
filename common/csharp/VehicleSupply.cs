// Car electronics, the battery and the sensors: the ripple of the alternator ( va ), the battery while the engine is
// cranked and the compression it shows ( vb ), a sensor moved through its travel ( vs ) and the oxygen sensor ( vo ).
// Thresholds are found from the record; the answer is numbers and a verdict with its reason. Pure.

namespace AdHocScope;

public sealed class AlternatorResult : Finding
{
    public double Volts, RipplePp, RippleRms, RippleHz;
    /// <summary>The depth of the deepest of the pulses of a pattern over that of the shallowest: 1 - all alike.</summary>
    public double Uneven;
    public int Every;
}

public sealed record Compression(int Cylinder, double Depth, double Percent);

public sealed class CrankingResult : Finding
{
    public double Resting, Inrush, Cranking, Rpm;
    public List<Compression> Cylinders = [];
}

public sealed record Dropout(double From, double To, double Was, double Extreme);

public sealed class SensorResult : Finding
{
    public double Low, High, Noise;
    public int Sweeps;
    public List<Dropout> Dropouts = [];
}

public sealed class LambdaResult : Finding
{
    public double Low, High, Mean, Hz, RichShare, RiseTime, FallTime;
}

public static class VehicleSupply
{
    static readonly HashSet<string> Names = ["alternator", "battery", "sensor", "lambda"];

    internal static bool Is(string command) => Names.Contains(command);
    internal static IEnumerable<string> Commands => Names;

    internal static (Report Report, Capture Capture) Run(string command, List<string> words, Func<string, string?> take, Func<Capture> capture)
    {
        double? Number(string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;
        var named = words.Count == 0 ? take("src") : null;
        var c = capture();
        var source = (words.Count > 0 ? words[0] : named ?? c.Source).ToLowerInvariant();
        Finding found = command switch
        {
            "alternator" => c.Alternator(source),
            "battery" => c.Cranking(source, (int)(Number("cyls", 'n') ?? 4), take("sync")?.ToLowerInvariant(), take("order"), take("current") is "on" or "1"),
            "sensor" => c.SensorSweep(source, Number("thr", 'v'), Number("min", 'v'), Number("max", 'v'), (int)(Number("limit", 'n') ?? 10)),
            _ => c.Lambda(source),
        };
        return (found.Report, c);
    }

    // turns of a wave: a high and a low in turn, each counted once the wave has come back by the hysteresis
    static List<(int At, double Value, bool Top)> Turns(float[] v, double hysteresis)
    {
        var turns = new List<(int, double, bool)>();
        if (v.Length == 0)
            return turns;
        int high = 0, low = 0;
        var rising = 0; // 0: not known yet
        for (var i = 1; i < v.Length; i++)
        {
            if (v[i] > v[high])
                high = i;
            if (v[i] < v[low])
                low = i;
            if (rising >= 0 && v[i] < v[high] - hysteresis)
            {
                if (rising > 0)
                    turns.Add((high, v[high], true));
                (rising, low) = (-1, i);
            }
            else if (rising <= 0 && v[i] > v[low] + hysteresis)
            {
                if (rising < 0)
                    turns.Add((low, v[low], false));
                (rising, high) = (1, i);
            }
        }
        return turns;
    }

    static float[] Less(float[] v, float[] trend)
    {
        var o = new float[v.Length];
        for (var i = 0; i < o.Length; i++)
            o[i] = v[i] - trend[i];
        return o;
    }

    // a long record thinned to about `rate` samples a second, each the mean of its interval
    static (float[] V, double Rate) Slow(Dsp.Wave w, double rate) =>
        w.Rate > 1.5 * rate ? (SampleFilters.Resample(w.V, w.Rate, rate), rate) : (w.V, w.Rate);

    // the lowest ( or highest ) of a peak-detect record over each step of a thinned one: the envelope is not averaged away
    static float[] Envelope(float[] v, double from, double to, int n, bool highest)
    {
        var o = new float[n];
        for (var i = 0; i < n; i++)
        {
            var a = Math.Min(v.Length - 1, (int)(i * from / to));
            var b = Math.Clamp((int)((i + 1) * from / to), a + 1, v.Length);
            var x = v[a];
            for (var k = a + 1; k < b; k++)
                x = highest ? Math.Max(x, v[k]) : Math.Min(x, v[k]);
            o[i] = x;
        }
        return o;
    }

    // the mean over a window that slides, the ends over what there is
    static float[] Average(float[] v, int width)
    {
        var o = new float[v.Length];
        var half = Math.Max(1, width / 2);
        double sum = 0;
        int from = 0, to = 0;
        for (var i = 0; i < v.Length; i++)
        {
            for (; to < v.Length && to <= i + half; to++)
                sum += v[to];
            for (; from < i - half; from++)
                sum -= v[from];
            o[i] = (float)(sum / (to - from));
        }
        return o;
    }

    // ------------------------------------------------------------------------------------------- the alternator

    /// <summary>The charging voltage and its ripple, and whether one of the pulses of the rectifier is unlike the others.
    /// Of a peak-detect record the ripple is taken from the lowest and highest of each column, never from their middle,
    /// so that the answer does not change with the time base. A record that cannot carry a verdict gets none.</summary>
    public static AlternatorResult Alternator(this Capture c, string? source = null)
    {
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 500);
        // thinned to about 100 kS/s: the middle, the lowest and the highest of each step
        var step = Math.Max(1, (int)(w.Rate / 100_000));
        var count = w.N / step;
        float[] v = new float[count], lo = new float[count], hi = new float[count];
        for (var i = 0; i < count; i++)
        {
            float low = float.MaxValue, high = float.MinValue;
            double total = 0;
            for (var k = i * step; k < (i + 1) * step; k++)
                (low, high, total) = (Math.Min(low, w.Low[k]), Math.Max(high, w.High[k]), total + w.V[k]);
            v[i] = (float)(total / step);
            (lo[i], hi[i]) = w.C.Pairs ? (low, high) : (v[i], v[i]);
        }
        var rate = w.Rate / step;
        // the spikes of the ignition are taken away, and counted by what they took; a coarse record keeps everything
        var half = (int)(0.00005 * rate);
        float[] Calm(float[] x) => half >= 1 ? SampleFilters.Median(x, half) : x;
        var clean = Calm(v);
        var (cleanLo, cleanHi) = w.C.Pairs ? (Calm(lo), Calm(hi)) : (clean, clean);
        var spikes = 0.0;
        for (var i = 0; i < v.Length; i++)
            spikes = Math.Max(spikes, Math.Abs(v[i] - clean[i]));
        double sum = 0;
        foreach (var x in clean)
            sum += x;
        var result = new AlternatorResult { Volts = sum / clean.Length };
        var report = result.Report;

        // without what moves slowly ( under 100 Hz: a load switching, the regulator )
        var trend = Average(clean, (int)(0.01 * rate));
        var width = Math.Max(1, (int)(0.00005 * rate));
        var smooth = Average(Less(clean, trend), width);
        var margin = (int)Math.Min(smooth.Length / 8, 0.005 * rate);
        var inner = smooth[margin..^margin];
        var (under, over) = w.C.Pairs ? (Less(cleanLo, trend)[margin..^margin], Less(cleanHi, trend)[margin..^margin]) : (inner, inner);
        result.RipplePp = Dsp.Quantiles(over, 0.998)[0] - Dsp.Quantiles(under, 0.002)[0];
        double square = 0;
        for (var i = 0; i < inner.Length; i++)
            square += ((double)under[i] * under[i] + (double)over[i] * over[i]) / 2;
        result.RippleRms = Math.Sqrt(square / inner.Length);

        // the pulses need some columns each: 2 kHz at the most on a car's alternator
        var fine = 1 / w.Rate <= 0.0001;
        var noise = Vehicle.Grain(inner);
        var turns = fine ? Turns(inner, Math.Max(5 * noise, 0.05 * result.RipplePp)) : [];
        var pulses = new List<(int At, double Depth)>(); // each valley and how far under the tops beside it
        for (var i = 1; i + 1 < turns.Count; i++)
            if (!turns[i].Top)
                pulses.Add((turns[i].At, (turns[i - 1].Value + turns[i + 1].Value) / 2 - turns[i].Value));
        if (pulses.Count > 2)
        {
            // the usual distance: a failed pulse makes some longer ones, which must not pull the frequency down
            var apart = pulses.Zip(pulses.Skip(1), (a, b) => (double)(b.At - a.At)).Order().ToList();
            var usual = apart[apart.Count * 3 / 10];
            result.RippleHz = rate / apart.Where(d => Math.Abs(d - usual) <= 0.25 * usual).Average();
        }

        // a bad diode or phase repeats: every 2nd, 3rd or 6th pulse is deeper
        foreach (var every in new[] { 2, 3, 6 })
        {
            if (pulses.Count < 3 * every)
                continue;
            var means = Enumerable.Range(0, every).Select(k => Dsp.Median([.. pulses.Where((_, i) => i % every == k).Select(p => p.Depth)])).ToList();
            var uneven = means.Max() / Math.Max(1e-6, means.Min());
            if (uneven > Math.Max(1.6, result.Uneven * 1.2))
                (result.Uneven, result.Every) = (uneven, every);
        }
        if (result.Uneven == 0)
            result.Uneven = 1;
        var notch = fine ? Notches(inner, rate) : null;

        // an input coupled to AC shows the ripple and not the voltage; alternator pulses tell a running engine
        var coupled = Math.Abs(result.Volts) < 1;
        // With the voltage not seen, only a ripple that stands well out of the noise tells that it: noise and the
        // converter's steps give "pulses" too
        var band = !coupled ? 0 : w.C.Pairs ? Dsp.Median([.. lo.Zip(hi, (a, b) => (double)(b - a))]) : 6 * Vehicle.Grain(v);
        var running = notch != null || result.RippleHz is > 100 and < 5000 && result.RipplePp > Math.Max(0.03, 2.5 * band);
        string Volts(double x) => Units.Fixed(Math.Abs(x) < 0.005 ? 0 : x, 2);
        report.Line($"{w.Name}: {Volts(result.Volts)} V, ripple {Dsp.V(result.RipplePp)} pp, {Dsp.V(result.RippleRms)} rms" +
                    (result.RippleHz > 0 ? $", {Units.Si(result.RippleHz, "Hz", 3)} ( {pulses.Count} pulses )" : fine ? ", no steady pulses" : $", one column every {w.T(1)}: its pulses are not seen") +
                    (spikes > 1 ? $", spikes up to {Dsp.V(spikes)} removed" : ""));

        // ---- the voltage
        if (coupled)
            report.Line($"the mean is about 0 V: the input is coupled to AC ( or not on the battery ), so the charging voltage is not judged here: ch {w.Name} coupling=dc");
        else if (result.Volts is > 1 and < 11)
            report.Inconclusive($"{Volts(result.Volts)} V is a battery being cranked or deeply discharged, not an alternator at work: vb {w.Name} judges cranking; measure again with the engine running");
        else if (result.Volts is >= 11 and < 13)
        {
            if (running)
                report.Problem($"{Volts(result.Volts)} V is no charging voltage ( 13.5..14.8 V with the engine running ), though the alternator turns: its regulator, a diode, the belt or the charge cable");
            else
                report.Inconclusive($"{Volts(result.Volts)} V and no alternator pulses: the engine seems to be off ( then this is the battery alone ) - if it runs, it does not charge: belt, alternator, excitation");
        }
        else if (result.Volts is > 15.1 and < 22 || result.Volts > 30)
            report.Problem($"{Volts(result.Volts)} V overcharges: the regulator ( or its sense wire ) is faulty");
        else if (result.Volts is >= 22 and <= 30)
            report.Line($"{Volts(result.Volts)} V: a 24 V system ( 27..29 V charging )" + (result.Volts < 26.5 ? ": not charging, if the engine runs" : ""));
        else
            report.Ok($"the charging voltage, {Volts(result.Volts)} V, is in range" + (result.Volts < 13.5 ? " ( on the low side )" : "") + " - the rectifier is judged next");

        // ---- the ripple and its pattern: faults are told on any record, "sound" only on one that could show them
        var deep = pulses.Count > 0 ? pulses.MaxBy(p => p.Depth).At + margin : Dsp.Quantiles(inner, 0.002) is var bottom ? Math.Max(0, Array.FindIndex(inner, x => x <= bottom[0])) + margin : 0;
        var centre = deep * (double)step;
        var place = new Place(w.Time(Math.Max(0, centre - 0.002 * w.Rate)), w.Time(Math.Min(w.N - 1, centre + 0.002 * w.Rate)), Text: "deepest pulse");
        var enough = fine && w.Seconds >= 0.03;
        if (notch is { } n)
        {
            result.Uneven = Math.Max(result.Uneven, n.Depth / Math.Max(0.01, n.Floor));
            report.Problem($"a notch {Dsp.V(n.Depth)} deep every {Dsp.S(1 / n.Hz, 3)} ( {Units.Si(n.Hz, "Hz", 3)} ), between the notches the ripple is only {Dsp.V(n.Floor)}: an open or shorted rectifier diode or one dead stator phase", place);
        }
        else if (result.Every > 0 && result.RipplePp > 0.15)
            report.Problem($"every {result.Every}{(result.Every == 2 ? "nd" : result.Every == 3 ? "rd" : "th")} pulse is {Units.Fixed(result.Uneven, 1)} times deeper than the shallowest: an open or shorted rectifier diode or one dead stator phase", place);
        else if (result.RipplePp > 0.8)
            report.Problem($"ripple of {Dsp.V(result.RipplePp)} pp ( under 0.5 V with a healthy rectifier ): a bad diode or stator phase, or a battery that no longer smooths it", place);
        else if (result.RipplePp > 0.5)
            report.Warning($"ripple of {Dsp.V(result.RipplePp)} pp is high: compare with a load switched on ( lights, fan )", place);
        else if (!enough)
            report.Inconclusive($"{(fine ? $"{Dsp.S(w.Seconds, 2)} of record is too short" : $"one column every {w.T(1)} is too coarse")} to say that rectifier and stator are whole: va {w.Name} take ( sets the input, takes 0.2 s, judges )");
        else if (!coupled && result.Volts is > 1 and < 11)
        {
            // said above: no alternator at work, or a probe scale that is wrong; its ripple can not be called whole
        }
        else if (!running)
            report.Inconclusive(coupled ? $"AC coupled and {Dsp.V(result.RipplePp)} of ripple that does not stand out of the noise: an engine that is off looks the same, so the rectifier is not judged: va {w.Name} take with the engine running"
                                        : "no alternator pulses in this record ( engine off, or the input not on the battery ): the rectifier is not judged");
        else
            report.Ok("ripple and its pulses are even: rectifier and stator are whole");
        report.Line($"next: again with lights and fan on ( va {w.Name} take ); f {w.Name}/dc shows the ripple's lines");
        return result;
    }

    // one diode gone leaves a deep, short and regular hole in an otherwise small ripple
    static (double Depth, double Floor, double Hz)? Notches(float[] v, double rate)
    {
        var q = Dsp.Quantiles(v, 0.005, 0.5, 0.995);
        double depth = q[1] - q[0], up = q[2] - q[1];
        if (depth <= Math.Max(0.3, 3 * up))
            return null;
        var level = q[1] - 0.5 * depth;
        var starts = new List<int>();
        int under = 0, last = int.MinValue / 2;
        var join = (int)(0.0003 * rate);
        for (var i = 0; i < v.Length; i++)
        {
            if (v[i] >= level)
                continue;
            under++;
            if (i - last > join)
                starts.Add(i);
            last = i;
        }
        if (starts.Count < 3 || under > 0.35 * v.Length)
            return null;
        var apart = starts.Zip(starts.Skip(1), (a, b) => (double)(b - a)).ToList();
        var usual = Dsp.Median(apart);
        if (apart.Count(d => Math.Abs(d - usual) <= 0.2 * usual) < 0.7 * apart.Count)
            return null;
        return (depth, up * 2, rate / usual);
    }

    // ------------------------------------------------------------------------------------------- cranking

    // the humps of the compressions: a regular ripple at 4..40 Hz of a tenth of a volt and more
    static bool Compressing(float[] v, double rate)
    {
        if (v.Length < 0.7 * rate)
            return false;
        var ripple = Less(v, Average(v, (int)(0.5 * rate)));
        var q = Dsp.Quantiles(ripple, 0.02, 0.98);
        if (q[1] - q[0] < 0.15)
            return false;
        var lows = Turns(ripple, Math.Max(4 * Dsp.Noise(ripple), 0.4 * (q[1] - q[0]))).Where(t => !t.Top).Select(t => t.At / rate).ToList();
        if (lows.Count < 4)
            return false;
        var apart = lows.Zip(lows.Skip(1), (a, b) => b - a).ToList();
        var usual = Dsp.Median(apart);
        return usual is > 0.025 and < 0.25 && apart.Count(d => Math.Abs(d - usual) <= 0.2 * usual) >= 0.7 * apart.Count;
    }

    /// <summary>The battery while the engine is cranked: at rest, the first dip, the voltage of cranking, the speed, and
    /// the compression of the cylinders against one another by how deep each pulls the voltage. current: the source is the
    /// starter current ( a clamp ), its humps are the compressions. sync: a signal of cylinder 1, once in two turns.</summary>
    public static CrankingResult Cranking(this Capture c, string? source = null, int cylinders = 4, string? sync = null, string? order = null, bool current = false)
    {
        if (cylinders is < 2 or > 16)
            throw new ScopeException($"vb: cyls={cylinders}", "2 .. 16");
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 500);
        if (w.Seconds < 1)
        {
            var unfit = new CrankingResult();
            unfit.Report.Line($"{w.Name}: {Dsp.V(Dsp.Quantiles(w.V, 0.5)[0])} ( median )");
            unfit.Report.Warning($"cranking cannot be judged on {Dsp.S(w.Seconds, 2)}: record 3..10 s ( c span=10s ) and crank meanwhile");
            return unfit;
        }
        var (v, rate) = Slow(w, 5000);
        var smooth = Average(SampleFilters.Median(v, Math.Max(1, (int)(0.0005 * rate))), Math.Max(1, (int)(0.004 * rate)));
        var result = new CrankingResult();
        var report = result.Report;
        var n = smooth.Length;
        double Time(int i) => w.Time(i * w.Rate / rate);

        var top = Dsp.Quantiles(smooth, 0.98)[0];
        var start = 0;
        // never a resting voltage, and the humps of the compressions: the record was taken wholly while cranking
        var through = !current && top < 11.8 && Compressing(smooth, rate);
        if (!current && !through)
        {
            while (start < n && smooth[start] > top - 1)
                start++;
            if (start == n)
            {
                var level = Dsp.Quantiles(smooth, 0.5)[0];
                report.Line($"{w.Name}: {Units.Fixed(level, 2)} V all through");
                report.Inconclusive(level >= 11.8
                    ? $"the voltage never drops by 1 V: no cranking in this record of {Dsp.S(w.Seconds, 2)}. vb {w.Name} take waits for the crank; if you did crank during it, nothing draws current: solenoid, starter, its cable"
                    : "a low voltage with no compression humps: a discharged battery at rest, or cranking that does not turn the engine - measure at rest, then crank");
                return result;
            }
            var quiet = start > 0.05 * rate;
            result.Resting = quiet ? Dsp.Quantiles(smooth.AsSpan(0, (int)(start - 0.02 * rate)), 0.5)[0] : 0;
            var window = smooth.AsSpan(start, Math.Min(n - start, (int)(0.4 * rate)));
            result.Inrush = Measure.Range(window).Min;
        }

        // cranking: from the inrush to the voltage coming back
        var from = Math.Min(n - 1, start + (current || through ? 0 : (int)(0.3 * rate)));
        var end = from;
        var back = current || through ? double.MaxValue : (result.Resting > 0 ? result.Resting : top) - 0.6;
        var held = 0;
        for (; end < n; end++)
        {
            held = smooth[end] > back ? held + 1 : 0;
            if (held > 0.1 * rate)
            {
                end -= held;
                break;
            }
        }
        end = Math.Min(end, n);
        if (end - from < 0.3 * rate)
        {
            report.Line($"{w.Name}: at rest {Dsp.V(result.Resting)}, first dip to {Dsp.V(result.Inrush)}");
            report.Inconclusive($"only {Dsp.S(Math.Max(0, end - from) / rate, 2)} of cranking is in the record, too little to judge: vb {w.Name} take, and crank for 3 s or more");
            return result;
        }

        var part = smooth[from..end];
        double sum = 0;
        foreach (var x in part)
            sum += x;
        result.Cranking = sum / part.Length;
        if (current)
            for (var i = 0; i < part.Length; i++)
                part[i] = -part[i]; // more current where the voltage would be less
        var ripple = Less(part, Average(part, (int)(0.5 * rate)));
        var q = Dsp.Quantiles(ripple, 0.02, 0.98);
        var turns = Turns(ripple, Math.Max(4 * Dsp.Noise(ripple), 0.3 * (q[1] - q[0])));
        var dips = new List<(int At, double Depth)>();
        for (var i = 1; i + 1 < turns.Count; i++)
            if (!turns[i].Top)
                dips.Add((turns[i].At + from, (turns[i - 1].Value + turns[i + 1].Value) / 2 - turns[i].Value));
        if (dips.Count >= 3)
        {
            var apart = Dsp.Median([.. dips.Zip(dips.Skip(1), (a, b) => (double)(b.At - a.At))]) / rate;
            result.Rpm = 120 / apart / cylinders;
        }

        var rested = through ? Facts.Get("battery at rest") : null;
        report.Line($"{w.Name}: " + (current ? $"{Dsp.V(result.Cranking)} of the clamp while cranking"
            : through ? $"cranking all through ( the rest and the first dip are not in this record{(rested != null ? $"; at rest it was {rested.Value}, {rested.Source}" : "")} ), {Dsp.V(result.Cranking)}"
            : $"at rest {(result.Resting > 0 ? Dsp.V(result.Resting) : "not seen ( record begins while cranking )")}, first dip {Dsp.V(result.Inrush)}, cranking {Dsp.V(result.Cranking)}") +
                    $" for {Dsp.S((end - from) / rate, 2)}" + (result.Rpm > 0 ? $", {Dsp.F(result.Rpm, 0)} rpm ( {dips.Count} compressions, {cylinders} cylinders )" : ""));

        // ---- compression of the cylinders against one another
        if (dips.Count >= 2 * cylinders)
        {
            // which of the firing order each dip is: counted from the first, or from the signal of cylinder 1
            var labels = Enumerable.Range(1, cylinders).ToArray();
            var shift = 0;
            var known = false;
            if (order != null)
            {
                labels = [.. order.Where(char.IsDigit).Select(x => x - '0')];
                if (labels.Length != cylinders || labels.Distinct().Count() != cylinders)
                    throw new ScopeException($"vb: order={order} does not name {cylinders} cylinders", "order=1342");
            }
            if (sync != null)
            {
                var s = Dsp.Read(c, sync);
                var two = Dsp.TwoLevels(s.V);
                var pulses = Dsp.Edges(s.V, two.Low + 0.3 * (two.High - two.Low), two.Low + 0.7 * (two.High - two.Low)).Where(e => e.Rise).Select(e => e.At * s.Scale / c.Rate * rate).ToList();
                var first = pulses.Find(p => p >= dips[0].At - 0.5 * (dips[1].At - dips[0].At));
                if (first <= 0)
                    throw new ScopeException($"vb: no pulse of cylinder 1 on {sync} while cranking", "sync= a signal once in two turns: injector or coil of cylinder 1");
                shift = Enumerable.Range(0, dips.Count).MinBy(i => Math.Abs(dips[i].At - first));
                known = true;
            }
            var groups = Enumerable.Range(0, cylinders).Select(k => dips.Where((_, i) => ((i - shift) % cylinders + cylinders) % cylinders == k).Select(d => d.Depth).ToList()).ToList();
            var depths = groups.Select(Dsp.Median).ToList();
            var most = depths.Max();
            result.Cylinders = [.. depths.Select((d, k) => new Compression(labels[k], d, 100 * d / most))];
            report.Line("compression against the strongest ( by the depth of its dip ): " +
                        string.Join(", ", result.Cylinders.Select(x => $"{(known ? "cyl " : "place ")}{x.Cylinder} {Dsp.F(x.Percent, 0)} %")));
            if (!known)
                report.Line("places count in the firing order from the first compression seen; sync=ch2 ( injector or coil of cylinder 1 ) order=1342 names the cylinders");
            var scatter = Enumerable.Range(0, cylinders).Average(k => Dsp.Median([.. groups[k].Select(d => Math.Abs(d - depths[k]))])) / Math.Max(1e-9, most);
            var weakest = result.Cylinders.MinBy(x => x.Percent)!;
            var place = new Place(Time(dips[0].At), Time(dips[Math.Min(dips.Count - 1, cylinders)].At), Text: "one cycle of compressions");
            report.Places.Add(place);
            if (scatter > 0.15)
                report.Warning($"the depths of one cylinder scatter by {Dsp.F(100 * scatter, 0)} %: the figures are rough - a longer cranking, battery charged, or a current clamp ( current=on )", place);
            if (weakest.Percent < 80)
                report.Problem($"{(known ? "cylinder " : "place ")}{weakest.Cylinder} pulls {Dsp.F(100 - weakest.Percent, 0)} % less than the strongest: low compression there ( valve, rings, gasket ) - confirm with a gauge", place);
            else if (weakest.Percent < 90)
                report.Warning($"{(known ? "cylinder " : "place ")}{weakest.Cylinder} is {Dsp.F(100 - weakest.Percent, 0)} % under the strongest: a gauge or a leak-down test tells", place);
            else
                report.Ok($"the {cylinders} compressions are alike within {Dsp.F(100 - weakest.Percent, 0)} %");
        }
        else
            report.Warning($"{dips.Count} compressions seen, {2 * cylinders} needed to compare cylinders: crank longer ( injectors off so that it does not start )");

        if (!current)
        {
            if (result.Resting >= 11.8)
                Facts.Keep("battery at rest", $"{Units.Fixed(result.Resting, 2)} V", $"{w.Name} of {c.Name}");
            if (result.Resting is > 0 and < 12.3)
                report.Warning($"at rest {Dsp.V(result.Resting)}: the battery is discharged ( 12.6 V full ); charge it before judging");
            if (!through && result.Inrush < 8)
                report.Problem($"the first dip goes to {Dsp.V(result.Inrush)} ( 9 V and more is healthy ): weak battery, bad cable or ground, or a starter drawing too much");
            if (result.Cranking < 9.6)
                report.Problem($"cranking at {Dsp.V(result.Cranking)}, under 9.6 V: the same causes; electronics may not start");
        }
        if (result.Rpm is > 0 and < 150)
            report.Warning($"cranking at {Dsp.F(result.Rpm, 0)} rpm is slow ( 200..300 usual )");
        return result;
    }

    // ------------------------------------------------------------------------------------------- a sensor moved by hand

    /// <summary>A position or pressure sensor moved slowly through its travel: where it goes, its noise, and every place
    /// where it jumps or drops out - by the voltage it stood at, which is the place on its track.</summary>
    public static SensorResult SensorSweep(this Capture c, string? source = null, double? threshold = null, double? lowest = null, double? highest = null, int limit = 10)
    {
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 100);
        var v = w.V;
        var result = new SensorResult();
        var report = result.Report;

        // the course of the motion: thinned, and the median over 30 ms
        var step = Math.Max(1, (int)(w.Rate / 5000));
        var thin = step > 1 ? SampleFilters.Resample(v, w.Rate, w.Rate / step) : v;
        var rate = w.Rate / step;
        var course = SampleFilters.Median(thin, (int)Math.Clamp(0.015 * rate, 2, 2000));
        var q = Dsp.Quantiles(course, 0.002, 0.998);
        (result.Low, result.High) = (q[0], q[1]);
        var travel = result.High - result.Low;
        // a peak-detect record: a dropout shorter than an instant is in its lowest or highest, not in the middle of them
        var spread = new double[Math.Min(w.N, 4096)];
        for (var i = 0; i < spread.Length; i++)
        {
            var k = (int)((long)i * w.N / spread.Length);
            spread[i] = w.High[k] - w.Low[k];
        }
        result.Noise = Math.Max(Dsp.Noise(v), Dsp.Median(spread) / 4);
        var limitAt = threshold ?? Math.Max(Math.Max(0.08, 8 * result.Noise), 0.05 * travel);

        // off the course, or a jump no hand makes
        var h = Math.Max(1, (int)(0.0005 * w.Rate));
        var apart = (int)(0.004 * w.Rate);
        var events = new List<(int From, int To, double Extreme, double Was)>();
        for (var i = 0; i < v.Length; i++)
        {
            var at = (double)i / step - 0.5 * (step - 1) / step;
            var k = Math.Clamp((int)at, 0, course.Length - 2);
            var usual = course[k] + (course[k + 1] - course[k]) * Math.Clamp(at - k, 0, 1);
            var far = Math.Abs(w.Low[i] - usual) > Math.Abs(w.High[i] - usual) ? w.Low[i] : w.High[i];
            var off = Math.Abs(far - usual) > limitAt;
            var jump = i >= h && i + h < v.Length && Math.Abs(v[i + h] - v[i - h]) > Math.Max(limitAt, 0.1 * travel);
            if (!off && !jump)
                continue;
            var was = course[Math.Clamp((int)((i - apart) / (double)step), 0, course.Length - 1)];
            var extreme = far;
            if (events.Count > 0 && i - events[^1].To <= apart)
                events[^1] = (events[^1].From, i + 1, Math.Abs(extreme - events[^1].Was) > Math.Abs(events[^1].Extreme - events[^1].Was) ? extreme : events[^1].Extreme, events[^1].Was);
            else
                events.Add((i, i + 1, extreme, was));
        }
        result.Dropouts = [.. events.Select(e => new Dropout(w.Time(e.From), w.Time(e.To), e.Was, e.Extreme))];

        // how often the way turns
        var turns = Turns(course, Math.Max(0.15 * travel, 0.1));
        result.Sweeps = travel > 0.3 ? turns.Count + 1 : 0;

        report.Line($"{w.Name}: {Dsp.V(result.Low)}..{Dsp.V(result.High)} ( travel {Dsp.V(travel)} ), {result.Sweeps} strokes in {Dsp.S(w.Seconds, 3)}, noise {Dsp.V(result.Noise)} rms");
        if (events.Count > 0)
        {
            var worst = events.MaxBy(e => Math.Abs(e.Extreme - e.Was));
            report.Problem($"{events.Count} dropouts or jumps ( beyond {Dsp.V(limitAt)} off the course of the motion ), the worst from {Dsp.V(worst.Was)} to {Dsp.V(worst.Extreme)}: a worn track or a broken contact",
                w.Place(worst.From, worst.To, $"to {Dsp.V(worst.Extreme)}"));
            foreach (var e in events.Take(limit))
                report.Line($"  t={Report.At(w.Time(e.From))} at {Dsp.V(e.Was)} goes to {Dsp.V(e.Extreme)} for {w.T(e.To - e.From)}");
            foreach (var e in events.Take(12))
                if (report.Places.Count < 12)
                    report.Places.Add(w.Place(e.From, e.To, $"dropout at {Dsp.V(e.Was)}"));
            // the same place of the track again and again is wear; anywhere is a wire
            var places = events.Select(e => e.Was).Order().ToList();
            var apartOnTrack = places[places.Count * 9 / 10] - places[places.Count / 10];
            if (events.Count >= 3 && travel > 0.3)
                report.Line(apartOnTrack < 0.25 * travel
                    ? $"they lie at about {Dsp.V(Dsp.Median(places))} ( {Dsp.F(100 * (Dsp.Median(places) - result.Low) / travel, 0)} % of the travel ): a worn spot of the track"
                    : $"they come anywhere from {Dsp.V(places[0])} to {Dsp.V(places[^1])}: a connector or wire, or a track worn all over");
        }
        var (min, max) = Measure.Range(course);
        if (lowest is { } lo && min < lo)
            report.Problem($"it goes down to {Dsp.V(min)}, under {Dsp.V(lo)}");
        if (highest is { } hi && max > hi)
            report.Problem($"it goes up to {Dsp.V(max)}, over {Dsp.V(hi)}");
        if (lowest == null && min < 0.15)
            report.Warning($"it reaches {Dsp.V(min)}: a potentiometer keeps 0.2 V and more at its stop - an open supply or a short to ground");
        if (highest == null && max > 4.85 && max < 5.4)
            report.Warning($"it reaches {Dsp.V(max)}: a potentiometer stays under 4.8 V - an open ground or a short to the reference");
        // a sensor that was not moved is not a good sensor
        if (report.Problems == 0 && (w.Seconds < 1 || travel < 0.3))
            report.Inconclusive($"not swept: it moved by {Dsp.V(travel)} in {Dsp.S(w.Seconds, 2)}, so its track was not tried. vs {w.Name} take, and move it slowly from stop to stop meanwhile ( ignition on, engine off )");
        else if (report.Problems == 0)
        {
            report.Ok("no dropout, no jump");
            report.Seen(w.Seconds, $"vs {w.Name} take=60s while the sensor and its plug are worked");
        }
        if (report.Problems > 0)
            report.Line("next: the 5 V reference and the ground of the sensor: ra ch2 nominal=5");
        return result;
    }

    // ------------------------------------------------------------------------------------------- the oxygen sensor

    /// <summary>A narrowband oxygen sensor: its swing, how often it goes rich and lean, how fast.</summary>
    public static LambdaResult Lambda(this Capture c, string? source = null)
    {
        var w = Dsp.Read(c, (source ?? c.Source).ToLowerInvariant(), 200);
        var (v, rate) = Slow(w, 1000);
        v = Average(SampleFilters.Median(v, Math.Max(1, (int)(0.005 * rate))), Math.Max(1, (int)(0.01 * rate)));
        var q = Dsp.Quantiles(v, 0.01, 0.99);
        var result = new LambdaResult { Low = q[0], High = q[1] };
        var report = result.Report;
        double sum = 0;
        var rich = 0;
        foreach (var x in v)
        {
            sum += x;
            if (x > 0.45)
                rich++;
        }
        (result.Mean, result.RichShare) = (sum / v.Length, (double)rich / v.Length);
        var edges = Dsp.Edges(v, 0.35, 0.55);
        var rises = edges.Where(e => e.Rise).Select(e => e.At).ToList();
        result.Hz = rises.Count >= 2 ? (rises.Count - 1) * rate / (rises[^1] - rises[0]) : 0;

        List<double> up = [], down = [];
        foreach (var e in edges)
        {
            var i = (int)e.At;
            int a = i, b = i;
            if (e.Rise)
            {
                while (a > 0 && v[a] > 0.3f) a--;
                while (b < v.Length - 1 && v[b] < 0.6f && v[b] >= 0.3f) b++;
                if (v[a] <= 0.3f && v[b] >= 0.6f)
                    up.Add((b - a) / rate);
            }
            else
            {
                while (a > 0 && v[a] < 0.6f) a--;
                while (b < v.Length - 1 && v[b] > 0.3f && v[b] <= 0.6f) b++;
                if (v[a] >= 0.6f && v[b] <= 0.3f)
                    down.Add((b - a) / rate);
            }
        }
        (result.RiseTime, result.FallTime) = (Dsp.Median(up), Dsp.Median(down));

        report.Line($"{w.Name}: {Dsp.V(result.Low)}..{Dsp.V(result.High)}, mean {Dsp.V(result.Mean)}, rich {Dsp.F(100 * result.RichShare, 0)} % of the time, " +
                    $"{rises.Count} switches in {Dsp.S(w.Seconds, 3)}" + (result.Hz > 0 ? $" ( {Dsp.F(result.Hz, 2)} Hz )" : "") +
                    (up.Count + down.Count > 0 ? $", to rich {Dsp.S(result.RiseTime, 2)}, to lean {Dsp.S(result.FallTime, 2)}" : ""));
        if (result.High > 1.5 || result.Low < -0.3)
        {
            report.Problem("this is not the 0.1..0.9 V of a narrowband zirconia sensor: a wideband ( current, or the ECU's own scale ), a titania sensor, or the heater wire");
            return result;
        }
        // a sensor that switches once a second shows one state in a short record: nothing can be said of it
        if (w.Seconds < 4)
        {
            report.Inconclusive($"{Dsp.S(w.Seconds, 2)} is too short for this sensor, which switches about once a second: vo {w.Name} take ( 12 s ), warm engine at 2000..2500 rpm");
            return result;
        }
        if (result.High - result.Low < 0.1 && Math.Abs(result.Mean - 0.45) < 0.08)
            report.Problem("flat at the bias voltage of the ECU: the sensor is cold, its heater is dead, or its signal wire is open");
        else if (result.High < 0.35)
            report.Problem("stays lean: a vacuum or exhaust leak, low fuel pressure - or a dead sensor ( add fuel: it must rise above 0.8 V at once )");
        else if (result.Low > 0.55)
            report.Problem("stays rich: injector leaking, fuel pressure high, coolant sensor reading cold - or a contaminated sensor ( open a vacuum hose: it must fall )");
        else
        {
            if (result.High < 0.7 || result.Low > 0.25)
                report.Problem($"the swing {Dsp.V(result.Low)}..{Dsp.V(result.High)} is short of 0.2..0.8 V: an aged or contaminated sensor");
            if (result.Hz < 0.5)
                report.Problem($"{Dsp.F(result.Hz, 2)} Hz of switching ( 1..5 Hz at 2500 rpm ): a lazy sensor, or the ECU is in open loop");
            if (result.RiseTime > 0.12 || result.FallTime > 0.12)
                report.Problem($"a switch takes {Dsp.S(Math.Max(result.RiseTime, result.FallTime), 2)} ( under 100 ms for a good sensor ): aged sensor");
        }
        if (report.Problems == 0)
            report.Ok("swings and switches as a good sensor");
        report.Places.Add(new Place(w.Time(0), w.Time(w.N - 1), Low: 0.2, High: 0.8, Text: "0.2..0.8 V"));
        return result;
    }
}
