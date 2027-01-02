// A recording on one time line: its captures one after another at the clock of the recording, or its stream as one. The
// commands with rec=, trend, packets and history work on it; a script gets it from scope.LoadHistory("name"). Pure.

using System.Globalization;

namespace AdHocScope;

/// <summary>A capture at its place in a recording: At - seconds from the start of the recording.</summary>
public sealed record Moment(double At, Capture Capture)
{
    public double End => At + Capture.Seconds;
}

/// <summary>What a part of the time of one source amounts to.</summary>
public sealed record Bin(double From, double To, double Min, double Max, double Mean, double Rms, long Samples, long Lost)
{
    public override string ToString() => $"{Units.Si(From, "s", 5)}..{Units.Si(To, "s", 5)}: " +
        (Samples > 0 ? $"mean {Units.Volts(Mean)} min {Units.Volts(Min)} max {Units.Volts(Max)}" : "nothing recorded") + (Lost > 0 ? $", {Lost} did not come" : "");
}

/// <summary>A stretch of a source outside its limits: from .. to ( seconds of the recording ), how far.</summary>
public sealed record Excursion(double From, double To, double Worst, bool Below)
{
    public override string ToString() => $"{Units.Si(From, "s", 6)}: {(Below ? "down" : "up")} to {Units.Volts(Worst)} for {Units.Si(To - From, "s", 3)}";
}

public sealed class History
{
    public required string Name;
    /// <summary>The clock at second 0, ms of Unix time; 0 - unknown.</summary>
    public ulong StartMs;
    public List<Moment> Parts = [];
    /// <summary>Captures that overlapped the one before them and were joined to it ( see <see cref="OnClock"/> ).</summary>
    public int Overlapping;

    /// <summary>The parts one after another, for a command that reads them all: it can be cancelled on the way and says
    /// how far it is.</summary>
    internal IEnumerable<Moment> Walk()
    {
        for (var i = 0; i < Parts.Count; i++)
        {
            Busy.Halt();
            Busy.Done((double)i / Parts.Count);
            yield return Parts[i];
        }
    }

    public double Seconds => Parts.Count > 0 ? Parts[^1].End : 0;
    /// <summary>Of the signal, without the pauses between the captures.</summary>
    public double Recorded => Parts.Sum(p => p.Capture.Seconds);
    public string[] Inputs => [.. Parts.SelectMany(p => p.Capture.Channels.Select(c => c.Name)).Distinct()];
    public int LogicLines => Parts.Max(p => p.Capture.Logic != null ? p.Capture.LogicLines : 0);

    public static History Of(Capture c) => new() { Name = c.Name, Parts = [new(0, c.Placed(0))] };

    /// <summary>The next capture of the recording. at: seconds from its start; null or earlier - right after the last.</summary>
    public History Add(Capture c, double? at = null)
    {
        var start = Math.Max(at ?? Seconds, Seconds);
        Parts.Add(new(start, c.Placed(start)));
        return this;
    }

    /// <summary>The next captures of the recording at the clock they were taken, at: seconds from its start. A capture that
    /// overlaps the one before - the screens of a slow time base come again with a little more at the end - adds only what
    /// is new in it, joined to what was there: no time is counted twice, and every command sees the signal in one piece.
    /// </summary>
    public History OnClock(IEnumerable<(double At, Capture Capture)> captures)
    {
        var run = new List<(Capture Capture, int Skip)>();
        double start = 0, end = Seconds, last = 0;
        foreach (var (at, c) in captures)
        {
            Busy.Halt();
            if (run.Count > 0 && at > last && at < end - Jitter && Alike(run[0].Capture, c))
            {
                last = at;
                Overlapping++;
                var skip = Covered(run[^1].Capture, c, (end - at) * c.Rate);
                if (skip >= c.Count)
                    continue; // nothing new in it
                run.Add((c, skip));
                end += (c.Count - skip) / c.Rate;
                continue;
            }

            Close();
            (start, last) = (Math.Max(at, Seconds), at);
            end = start + c.Seconds;
            run.Add((c, 0));
        }

        Close();
        return this;

        void Close()
        {
            if (run.Count == 0)
                return;
            var c = Joined(run);
            Parts.Add(new(start, c.Placed(start)));
            run.Clear();
        }
    }

    /// <summary>s: by that much the clock of two captures may be off without their overlapping.</summary>
    internal const double Jitter = 0.05;

    /// <summary>Two captures of the same series: one may go on where the other ends.</summary>
    internal static bool Alike(Capture a, Capture b) => Math.Abs(a.Rate - b.Rate) <= 1e-9 * a.Rate && a.Pairs == b.Pairs && (a.Logic == null) == (b.Logic == null) &&
        a.LogicLines == b.LogicLines && a.Channels.Select(c => c.Name).SequenceEqual(b.Channels.Select(c => c.Name));

    /// <summary>How many samples at the start of next are the end of before. Where the values say it ( the same samples
    /// again ) they are right and the clock is not: it is asked only how near to look, and alone where the values differ.
    /// </summary>
    internal static int Covered(Capture before, Capture next, double byClock)
    {
        var step = next.Pairs ? 2 : 1; // of peak detection an instant is two samples
        var expected = (int)Math.Round(byClock / step) * step;
        var near = Math.Max(step, (int)Math.Min(next.Count, 0.25 * next.Rate));
        for (var off = 0; off <= near; off += step)
            for (var k = expected - off; k <= expected + off; k += Math.Max(2 * off, 1))
                if (k >= 16 && k <= Math.Min(before.Count, next.Count) && Same(before, next, k))
                    return k;
        return Math.Clamp(expected, 0, next.Count);
    }

    static bool Same(Capture before, Capture next, int k)
    {
        var at = before.Count - k;
        for (var ch = 0; ch < next.Channels.Count; ch++)
        {
            var (a, b) = (before.Channels[ch].Volts, next.Channels[ch].Volts);
            if (next.Pairs)
            {
                // which of the two came first is not known and may be put differently in two captures
                for (var i = 0; i + 1 < k; i += 2)
                    if (Math.Min(a[at + i], a[at + i + 1]) != Math.Min(b[i], b[i + 1]) || Math.Max(a[at + i], a[at + i + 1]) != Math.Max(b[i], b[i + 1]))
                        return false;
            }
            else if (!a.AsSpan(at, k).SequenceEqual(b.AsSpan(0, k)))
                return false;
        }
        return next.Logic == null || before.Logic.AsSpan(at, k).SequenceEqual(next.Logic.AsSpan(0, k));
    }

    static Capture Joined(List<(Capture Capture, int Skip)> run)
    {
        var first = run[0].Capture;
        if (run.Count == 1)
            return first;
        T[] Glue<T>(Func<Capture, T[]> of)
        {
            var all = new T[run.Sum(p => p.Capture.Count - p.Skip)];
            var to = 0;
            foreach (var (c, skip) in run)
            {
                Array.Copy(of(c), skip, all, to, c.Count - skip);
                to += c.Count - skip;
            }
            return all;
        }

        var gaps = new List<(int From, int Count)>();
        var before = 0;
        foreach (var (c, skip) in run)
        {
            gaps.AddRange(c.Gaps.Where(g => g.From + g.Count > skip)
                .Select(g => (before + Math.Max(g.From - skip, 0), g.From + g.Count - Math.Max(g.From, skip))));
            before += c.Count - skip;
        }

        return new Capture
        {
            Rate = first.Rate, Triggered = run.TrueForAll(p => p.Capture.Triggered), Mode = first.Mode, Name = first.Name, Pairs = first.Pairs,
            LogicLines = first.LogicLines, Logic = first.Logic == null ? null : Glue(c => c.Logic!), Gaps = gaps,
            Channels = [.. first.Channels.Select((ch, k) => ch with { Volts = Glue(c => c.Channels[k].Volts) })],
        };
    }

    public string Clock(double at) => StartMs == 0 ? "" :
        DateTimeOffset.FromUnixTimeMilliseconds((long)(StartMs + at * 1000)).ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);

    /// <summary>A moment as it is told: seconds from the start, and the clock.</summary>
    public string Stamp(double at) => Units.Si(at, "s", 6) + (StartMs == 0 ? "" : $" ({Clock(at)})");

    /// <summary>The part that holds the moment, else the next one.</summary>
    public Moment At(double seconds) => Parts.Find(p => p.End > seconds + 1e-6) ?? Parts[^1];

    /// <summary>The samples since .. until, the captures cut at the ends.</summary>
    public History Window(double? since, double? until)
    {
        if (since == null && until == null)
            return this;
        var (from, to) = (since ?? 0, until ?? Seconds);
        var cut = new History { Name = Name, StartMs = StartMs };
        foreach (var (at, c) in Walk())
        {
            var first = (int)Math.Clamp(Math.Ceiling((from - at) * c.Rate - 1e-6), 0, c.Count);
            var last = (int)Math.Clamp(Math.Ceiling((to - at) * c.Rate - 1e-6), 0, c.Count);
            if (last <= first)
                continue;
            var part = first == 0 && last == c.Count ? c : c.Slice(first, last);
            part.Name = Name;
            cut.Parts.Add(new(at + first / c.Rate, part));
        }

        return cut.Parts.Count > 0 ? cut : throw new ScopeException("nothing between since and until", $"the recording is {Units.Si(Seconds, "s", 3)} long");
    }

    /// <summary>The volts of a source in a part, and which of them came ( not held over a gap ). A source may be an
    /// expression: filters run over each part.</summary>
    static IEnumerable<(int Index, float Value)> Samples(Capture c, string source)
    {
        var v = c[source];
        var gap = 0;
        for (var i = 0; i < v.Length; i++)
        {
            while (gap < c.Gaps.Count && c.Gaps[gap].From + c.Gaps[gap].Count <= i)
                gap++;
            if (gap < c.Gaps.Count && c.Gaps[gap].From <= i)
                continue;
            yield return (i, v[i]);
        }
    }

    /// <summary>count equal parts of the time from .. to; a part with nothing in it is left out.</summary>
    public List<Bin> Bins(string source, int count, double from, double to)
    {
        var width = (to - from) / count;
        var min = new double[count];
        var max = new double[count];
        var sum = new double[count];
        var squares = new double[count];
        var samples = new long[count];
        var lost = new long[count];
        Array.Fill(min, double.PositiveInfinity);
        Array.Fill(max, double.NegativeInfinity);
        int Row(double time) => Math.Clamp((int)((time - from) / width), 0, count - 1);

        foreach (var (at, c) in Walk())
        {
            if (at + c.Seconds <= from || at >= to)
                continue;
            foreach (var (i, v) in Samples(c, source))
            {
                var time = at + i / c.Rate;
                if (time < from || time >= to)
                    continue;
                var row = Row(time);
                min[row] = Math.Min(min[row], v);
                max[row] = Math.Max(max[row], v);
                sum[row] += v;
                squares[row] += (double)v * v;
                samples[row]++;
            }

            foreach (var (first, n) in c.Gaps)
                if (at + first / c.Rate is var t && t >= from && t < to)
                    lost[Row(t)] += n;
        }

        var bins = new List<Bin>(count);
        for (var row = 0; row < count; row++)
            if (samples[row] > 0 || lost[row] > 0)
            {
                var has = samples[row] > 0;
                bins.Add(new Bin(from + row * width, from + (row + 1) * width, has ? min[row] : double.NaN, has ? max[row] : double.NaN,
                    has ? sum[row] / samples[row] : double.NaN, has ? Math.Sqrt(squares[row] / samples[row]) : double.NaN, samples[row], lost[row]));
            }

        return bins;
    }

    /// <summary>Every stretch of the source outside low .. high. Samples closer together than join seconds ( without it: 100 samples ) are one
    /// stretch.</summary>
    public List<Excursion> Outside(string source, double low, double high, double? join = null)
    {
        var found = new List<Excursion>();
        foreach (var (at, c) in Walk())
            foreach (var (i, v) in Samples(c, source))
            {
                if (v >= low && v <= high)
                    continue;
                var (time, below) = (at + i / c.Rate, v < low);
                var near = Math.Max(join ?? 100 / c.Rate, 1.5 / c.Rate);
                if (found.Count > 0 && found[^1] is var last && last.Below == below && time - last.To <= near)
                    found[^1] = last with { To = time + 1 / c.Rate, Worst = below ? Math.Min(last.Worst, v) : Math.Max(last.Worst, v) };
                else
                    found.Add(new Excursion(time, time + 1 / c.Rate, v, below));
            }

        return found;
    }

    public override string ToString()
    {
        var from = Parts[0].At; // a window of a recording begins where it was cut
        var joined = Overlapping > 0 ? $" ( {Overlapping} more overlapped and are joined to them: only what was new in each is counted )" : "";
        var s = new System.Text.StringBuilder($"{Name}: {Parts.Count} {(Parts.Count == 1 ? "capture" : "captures")}{joined}, {Units.Si(Seconds - from, "s", 4)} {(from > 0 ? $"from {Units.Si(from, "s", 4)}" : "long")}");
        if (Seconds - from - Recorded > 0.01 * (Seconds - from))
            s.Append($", {Units.Si(Recorded, "s", 4)} of it recorded");
        if (StartMs != 0)
            s.Append($", {Clock(from)} .. {Clock(Seconds)}");
        foreach (var name in Inputs)
        {
            var bins = Bins(name, 1, 0, Seconds + 1e-9);
            if (bins.Count == 0)
                continue;
            var b = bins[0];
            s.Append($"\n{name}: {Units.Volts(b.Min)} .. {Units.Volts(b.Max)}, mean {Units.Volts(b.Mean)}, {b.Samples} samples{(b.Lost > 0 ? $", {b.Lost} did not come" : "")}");
        }
        if (LogicLines > 0)
            s.Append($"\nlogic lines d0..d{LogicLines - 1}");
        s.Append($"\nsample rate {string.Join(", ", Parts.Select(p => Units.Si(p.Capture.Rate, "Hz")).Distinct().Take(4))}");
        return s.ToString();
    }
}
