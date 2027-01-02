// A long record made on the computer of an instrument whose own memory is short: for each interval the lowest, the mean
// and the highest volts, in LogPoints packs of a data file, as the web page writes them. Also the captures a data file
// holds, one after another.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

/// <summary>For each interval the lowest, mean and highest volts at the probe tip; NaN - nothing was seen.</summary>
public sealed class LongRecord
{
    /// <summary>Intervals of one record at most.</summary>
    public const int Most = 1 << 22;

    public readonly DateTimeOffset Start;
    public readonly double Interval;
    public readonly float[] Min, Avg, Max;
    /// <summary>The input it is of: the number of its channel, 0 is the first.</summary>
    public byte Channel { get; internal set; }
    /// <summary>Intervals that are over.</summary>
    public int Count { get; internal set; }

    double low = double.PositiveInfinity, high = double.NegativeInfinity, sum;
    long seen;

    internal LongRecord(double interval, int intervals, DateTimeOffset start)
    {
        (Interval, Start) = (interval, start);
        (Min, Avg, Max) = (new float[intervals], new float[intervals], new float[intervals]);
    }

    /// <summary>Samples of the interval that runs.</summary>
    internal void Add(ReadOnlySpan<float> volts)
    {
        foreach (var x in volts)
        {
            if (x < low)
                low = x;
            if (x > high)
                high = x;
            sum += x;
        }
        seen += volts.Length;
    }

    /// <summary>The interval that runs is over.</summary>
    internal void Close()
    {
        (Min[Count], Avg[Count], Max[Count]) = seen == 0 ? (float.NaN, float.NaN, float.NaN) : ((float)low, (float)(sum / seen), (float)high);
        Count++;
        (low, high, sum, seen) = (double.PositiveInfinity, double.NegativeInfinity, 0, 0);
    }

    /// <summary>The record so far as a data file of the instrument.</summary>
    internal void Write(Stream to, Packs.Signature signature, Packs.Passport passport)
    {
        var writer = new DataWriter(to).Put(signature).Put(passport);
        for (var first = 0; first < Count; first += Packs.@const.MAX_POINTS)
        {
            var n = Math.Min(Packs.@const.MAX_POINTS, Count - first);
            var p = new Packs.LogPoints
            {
                channel = Channel, unit = Packs.Unit.Volt, start_ms = (ulong)Start.ToUnixTimeMilliseconds(),
                interval_ms = (uint)Math.Round(Interval * 1000), first = (uint)first,
            };
            Fill(p.min_new(n)!, Min.AsSpan(first, n));
            Fill(p.avg_new(n)!, Avg.AsSpan(first, n));
            Fill(p.max_new(n)!, Max.AsSpan(first, n));
            writer.Put(p);
        }

        static void Fill(List<float> list, ReadOnlySpan<float> from)
        {
            CollectionsMarshal.SetCount(list, from.Length);
            from.CopyTo(CollectionsMarshal.AsSpan(list));
        }
    }

    /// <summary>The record of a data file; null: it has none.</summary>
    internal static LongRecord? Of(IReadOnlyList<Packs.LogPoints> packs)
    {
        if (packs.Count == 0)
            return null;
        var length = 0L;
        foreach (var p in packs)
            length = Math.Max(length, p.first + (long)(p._avg?.Count ?? 0));
        if (length is 0 or > Most)
            throw new ScopeException("the long record of this file is damaged");
        var last = packs[^1];
        var record = new LongRecord(last.interval_ms / 1000.0, (int)length, DateTimeOffset.FromUnixTimeMilliseconds((long)last.start_ms)) { Count = (int)length, Channel = last.channel };
        Array.Fill(record.Min, float.NaN);
        Array.Fill(record.Avg, float.NaN);
        Array.Fill(record.Max, float.NaN);
        foreach (var p in packs)
        {
            var n = p._avg?.Count ?? 0;
            Take(p._min, record.Min);
            Take(p._avg, record.Avg);
            Take(p._max, record.Max);

            void Take(List<float>? from, float[] to)
            {
                if (from != null)
                    CollectionsMarshal.AsSpan(from)[..Math.Min(from.Count, n)].CopyTo(to.AsSpan((int)p.first));
            }
        }
        return record;
    }

    /// <summary>Seconds from the start, the three values.</summary>
    public void Csv(string path)
    {
        using var file = File.CreateText(Scope.Local(path));
        file.WriteLine("t_s,min_V,avg_V,max_V");
        for (var i = 0; i < Count; i++)
            file.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{i * Interval},{Min[i]},{Avg[i]},{Max[i]}"));
    }

    /// <summary>The summary and a table of at most that many rows, each of so many intervals.</summary>
    public string Told(int rows)
    {
        var (lo, hi, total, seenAt) = (float.PositiveInfinity, float.NegativeInfinity, 0.0, 0);
        var (bottom, top) = (0, 0);
        for (var i = 0; i < Count; i++)
        {
            if (float.IsNaN(Avg[i]))
                continue;
            if (Min[i] < lo)
                (lo, bottom) = (Min[i], i);
            if (Max[i] > hi)
                (hi, top) = (Max[i], i);
            total += Avg[i];
            seenAt++;
        }
        var text = new StringBuilder($"long record: {Count} intervals of {Units.Si(Interval, "s", 3)} from " +
                                     Start.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                                     (Channel > 0 ? $", of ch{Channel + 1}" : ""));
        if (seenAt == 0)
            return text.Append(", nothing seen").ToString();
        if (seenAt < Count)
            text.Append($", {Count - seenAt} without samples");
        text.Append($"\nlowest {Units.Volts(lo)} at {Units.Si(bottom * Interval, "s", 3)}, mean {Units.Volts(total / seenAt)}, highest {Units.Volts(hi)} at {Units.Si(top * Interval, "s", 3)}");
        var per = Math.Max(1, (Count + Math.Max(1, rows) - 1) / Math.Max(1, rows));
        for (var from = 0; rows > 0 && from < Count; from += per)
        {
            var (a, b, c, n) = (float.PositiveInfinity, float.NegativeInfinity, 0.0, 0);
            for (var i = from; i < Math.Min(Count, from + per); i++)
                if (!float.IsNaN(Avg[i]))
                    (a, b, c, n) = (Math.Min(a, Min[i]), Math.Max(b, Max[i]), c + Avg[i], n + 1);
            text.Append($"\n{Units.Si(from * Interval, "s", 4),-10}").Append(n == 0 ? "-" : $"min {Units.Volts(a)}  avg {Units.Volts(c / n)}  max {Units.Volts(b)}");
        }
        return text.ToString();
    }

    /// <summary>The words of `log show`: a kept record.</summary>
    internal static string Show(string name, int rows) => Kept(name).Told(rows);

    /// <summary>The long record of a file: a name in the folder of captures, or the path of an .adh ( one the web page
    /// saved ).</summary>
    public static LongRecord Kept(string name)
    {
        var path = name.EndsWith(".adh", StringComparison.OrdinalIgnoreCase) ? Scope.Local(name) : Scope.PathOf(name);
        if (!File.Exists(path))
            throw new ScopeException($"no long record {name}", "lr <seconds> makes one; fi lists what is kept");
        using var file = File.OpenRead(path);
        return Of(CommonFile.Parse(file).Log) ?? throw new ScopeException($"{name} holds captures, not a long record", "load " + name);
    }

    /// <summary>The words of `captures name [n=]`: every capture of a file; n: that one becomes the last.</summary>
    internal static void Captures(Scope scope, string name, int? n)
    {
        var path = Scope.PathOf(name);
        if (!File.Exists(path))
            throw new ScopeException($"no capture {name}", "see: fi");
        CommonFile parsed;
        using (var file = File.OpenRead(path))
            parsed = CommonFile.Parse(file);
        var all = parsed.Captures;
        if (all.Count == 0)
            throw new ScopeException($"{name} holds no single captures", parsed.Log.Count > 0 ? "lw " + name : "ld " + name);
        if (n is { } one)
        {
            if (one < 1 || one > all.Count)
                throw new ScopeException($"n={one}: the file holds {all.Count}", "");
            var c = CommonFile.Of(all[one - 1]);
            scope.Save("last", c);
            Console.WriteLine(c);
            return;
        }
        for (var i = 0; i < all.Count; i++)
        {
            var c = CommonFile.Of(all[i]);
            Console.WriteLine($"{i + 1}: n={c.Count} fs={Units.Si(c.Rate, "Hz")} {(c.Channels.Count > 0 ? c.Describe("ch1") : c.Lines()[0].ToString())}");
        }
    }
}
