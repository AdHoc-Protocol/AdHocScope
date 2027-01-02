// The multimeter of the 2C53T: one reading, a recording of the lowest, the mean and the highest value of each interval,
// and the files of both. A file holds them in the base units of the common format ( Viewer.LogPoints, MeterReading ).

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C53T_;
using L = org.unirail.AdHocScope.FNIRSI2C53TLink;
using On = org.unirail.AdHocScope.FNIRSI2C53TLink.Actor0.Start.OnReceiveD;
using DataFile = org.unirail.AdHocScope.DataFile;

namespace AdHocScope;

public sealed partial class F2c53t
{
    /// <summary>A reading of the multimeter as its screen shows it.</summary>
    public sealed record Reading(F.MeterMode Mode, F.MeterReading.Result Result, F.Unit Unit, float? Value, int Decimals,
        float? Reference, bool Ac, bool AutoRange, bool Hold)
    {
        string Number(float x) => x.ToString("F" + Decimals, CultureInfo.InvariantCulture);

        public override string ToString()
        {
            var unit = UnitName(Unit);
            var text = $"{ModeName(Mode)} " + (Value is { } v ? $"{Number(v)} {unit}" : "no value");
            if (Result is not (F.MeterReading.Result.Normal or F.MeterReading.Result.None))
                text += $" {Result.ToString().ToUpperInvariant()}";
            if (Reference is { } r)
                text += $" relative: {(Value is { } x ? Number(x - r) : "?")} {unit} from {Number(r)}";
            return text + (Ac ? " ac" : "") + (AutoRange ? " auto-range" : "") + (Hold ? " HOLD" : "");
        }
    }

    /// <summary>A recording of the multimeter: the lowest, the mean and the highest value of each interval in the base
    /// unit; NaN - none.</summary>
    public sealed record MeterLog(Packs.Unit Unit, DateTimeOffset Start, double Interval, float[] Min, float[] Avg, float[] Max)
    {
        public override string ToString()
        {
            var seen = Avg.Where(float.IsFinite).ToArray();
            var head = $"{Avg.Length} intervals of {Units.Si(Interval, "s", 3)} from {Start.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
            if (seen.Length == 0)
                return head + ": no value was seen";
            var text = head + $": min {Value(Min.Where(float.IsFinite).Min())} mean {Value(seen.Average(x => (double)x))} max {Value(Max.Where(float.IsFinite).Max())}";
            if (seen.Length < Avg.Length)
                text += $"; {Avg.Length - seen.Length} intervals with no value";
            // the course of the means, at most twelve of them
            var step = Math.Max(1, (int)Math.Ceiling(Avg.Length / 12.0));
            return text + "\nmeans: " + string.Join(' ', Avg.Where((_, i) => i % step == 0).Select(x => float.IsFinite(x) ? Value(x) : "-")) +
                   (step > 1 ? $" ( every {step}th )" : "");
        }

        string Value(double x) => Unit switch
        {
            Packs.Unit.Volt => Units.Si(x, "V", 5),
            Packs.Unit.Ampere => Units.Si(x, "A", 5),
            Packs.Unit.Ohm => Units.Si(x, "Ohm", 5),
            Packs.Unit.Farad => Units.Si(x, "F", 5),
            Packs.Unit.Hertz => Units.Si(x, "Hz", 5),
            Packs.Unit.Celsius => x.ToString("0.#", CultureInfo.InvariantCulture) + "degC",
            Packs.Unit.Fahrenheit => x.ToString("0.#", CultureInfo.InvariantCulture) + "degF",
            _ => x.ToString("0.#####", CultureInfo.InvariantCulture),
        };
    }

    static readonly string[] ModeNames = ["dcv", "acv", "dcma", "dca", "acma", "aca", "res", "cont", "diode", "cap", "temp"]; // of MeterMode
    static readonly string[] UnitNames = ["", "V", "mV", "A", "mA", "Ohm", "kOhm", "MOhm", "Hz", "kHz", "MHz", "nF", "uF", "degC", "degF"]; // of Unit
    static readonly Packs.MeterFunction[] Functions =
    [
        Packs.MeterFunction.VoltsDC, Packs.MeterFunction.VoltsAC, Packs.MeterFunction.MilliAmperesDC, Packs.MeterFunction.AmperesDC,
        Packs.MeterFunction.MilliAmperesAC, Packs.MeterFunction.AmperesAC, Packs.MeterFunction.Resistance, Packs.MeterFunction.Continuity,
        Packs.MeterFunction.Diode, Packs.MeterFunction.Capacitance, Packs.MeterFunction.TemperatureC,
    ]; // of MeterMode

    static string ModeName(F.MeterMode mode) => (int)mode < ModeNames.Length ? ModeNames[(int)mode] : mode.ToString();
    static string UnitName(F.Unit unit) => (int)unit < UnitNames.Length ? UnitNames[(int)unit] : unit.ToString();

    public static F.MeterMode ModeOf(string name)
    {
        var at = Array.IndexOf(ModeNames, name.ToLowerInvariant());
        return at >= 0 ? (F.MeterMode)at : throw new ScopeException($"bad value mode={name}", "mode is one of " + string.Join('|', ModeNames));
    }

    // the unit of the common format and what one of the instrument's is in it
    static (Packs.Unit Unit, double Times) BaseOf(F.Unit unit) => unit switch
    {
        F.Unit.V => (Packs.Unit.Volt, 1), F.Unit.mV => (Packs.Unit.Volt, 1e-3),
        F.Unit.A => (Packs.Unit.Ampere, 1), F.Unit.mA => (Packs.Unit.Ampere, 1e-3),
        F.Unit.Ohm => (Packs.Unit.Ohm, 1), F.Unit.kOhm => (Packs.Unit.Ohm, 1e3), F.Unit.MOhm => (Packs.Unit.Ohm, 1e6),
        F.Unit.Hz => (Packs.Unit.Hertz, 1), F.Unit.kHz => (Packs.Unit.Hertz, 1e3), F.Unit.MHz => (Packs.Unit.Hertz, 1e6),
        F.Unit.nF => (Packs.Unit.Farad, 1e-9), F.Unit.uF => (Packs.Unit.Farad, 1e-6),
        F.Unit.degC => (Packs.Unit.Celsius, 1), F.Unit.degF => (Packs.Unit.Fahrenheit, 1),
        _ => (Packs.Unit.None, 1),
    };

    static bool Over(F.MeterReading.Result result) => result is F.MeterReading.Result.Overload or F.MeterReading.Result.Overrange;

    static Reading Of(F.MeterReading p) => new(p.mode, p.result, p.unit, p.value_hasValue ? p.value : null, p.decimals,
        p.reference_hasValue ? p.reference : null, p.ac, p.auto_range, p.hold);

    static Packs.MeterReading CommonOf(F.MeterReading p)
    {
        var (unit, times) = BaseOf(p.unit);
        var r = new Packs.MeterReading
        {
            measures = p.unit == F.Unit.degF ? Packs.MeterFunction.TemperatureF : (int)p.mode < Functions.Length ? Functions[(int)p.mode] : Packs.MeterFunction.Auto,
            unit = unit, overload = Over(p.result), hold = p.hold,
        };
        if (p.value_hasValue && !r.overload)
            r.value = (float)(p.value * times);
        if (p.reference_hasValue)
            r.relative = (float)(p.reference * times);
        return r;
    }

    // ------------------------------------------------------------------------------------------- readings

    readonly Queue<F.MeterReading> readings = new();
    Action<F.MeterReading>? metered; // every reading; on the thread of the link, under gate

    static void RegisterMeter()
    {
        On.FNIRSI2C53T_MeterReading.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (o.readings.Count == 256)
                o.readings.Dequeue();
            o.readings.Enqueue(p);
            o.metered?.Invoke(p);
        });
        // the packs of a meter file, for the thread that reads one; the files of captures go past them
        DataFile.Actor0.Start.OnReceiveD.LogPoints.handlers += (p, _, _) => meterFile?.Points.Add(p);
        DataFile.Actor0.Start.OnReceiveD.MeterReading.handlers += (p, _, _) => meterFile?.Readings.Add((meterFile.Mark, p));
        DataFile.Actor0.Start.OnReceiveD.TimeMark.handlers += (p, _, _) =>
        {
            if (meterFile is { } f)
                f.Mark = p.unix_ms;
        };
    }

    /// <summary>Changes the meter: only what is given. The instrument goes to its multimeter screen.</summary>
    public void SetMeter(F.MeterMode? mode = null, F.MeterView? view = null, bool? hold = null, bool? relative = null)
    {
        Screen(F.DeviceMode.Meter);
        // the function first: a new function clears hold and relative
        if (mode is { } m && (!Meter.mode_hasValue || Meter.mode != m))
            Change(new F.Meter { mode = m });
        if (view == null && hold == null && relative == null)
            return;
        var p = new F.Meter();
        if (view is { } v)
            p.view = v;
        if (hold is { } h)
            p.hold = h;
        if (relative is { } r)
            p.relative = r;
        Change(p);
    }

    public void Change(F.Meter p) => Ask(F.Meter.__id_, c => L.Actor0.Start.send(p, c));

    /// <summary>The meter finds its function by what is on the probes; the function it has chosen is returned.</summary>
    public F.MeterMode MeterAutoSelect()
    {
        Screen(F.DeviceMode.Meter);
        Act(F.Done.Action.MeterAutoSelect, c => L.Actor0.Start.send_FNIRSI2C53T_MeterAutoSelect(c), 30_000);
        Refresh(); // Meter tells the function it has chosen
        return Meter.mode;
    }

    /// <summary>Takes the readings for that long: each new one is given to take; false from take ends it.</summary>
    void Readings(double seconds, Func<F.MeterReading, bool> take)
    {
        lock (gate)
            readings.Clear();
        var already = Subscription.meter_hasValue && Subscription.meter;
        if (!already)
            Subscribe(new() { meter = true });
        try
        {
            var clock = Stopwatch.StartNew();
            while (true)
            {
                var left = seconds - clock.Elapsed.TotalSeconds;
                if (left <= 0 || !Wait(() => readings.Count > 0, left * 1000))
                    return;
                F.MeterReading r;
                lock (gate)
                    r = readings.Dequeue();
                if (r.mode == Meter.mode && !take(r)) // one of the function before is not of this recording
                    return;
            }
        }
        finally
        {
            if (!already && broken == null)
                Subscribe(new() { meter = false });
        }
    }

    /// <summary>One reading, of the function given or of the one the meter is at.</summary>
    public Reading ReadMeter(F.MeterMode? mode = null, double wait = 5)
    {
        SetMeter(mode);
        F.MeterReading? got = null;
        Readings(wait, r =>
        {
            got = r;
            return r.result is F.MeterReading.Result.None or F.MeterReading.Result.Blank; // wait for a result
        });
        return got != null ? Of(got) : throw new ScopeException($"no reading in {Units.Fixed(wait, 0)}s", "this build of the firmware may not have the multimeter: see in");
    }

    /// <summary>Records the multimeter: the lowest, the mean and the highest value of every interval.</summary>
    public MeterLog LogMeter(double seconds, double every = 1, F.MeterMode? mode = null)
    {
        if (!(seconds > 0 && every > 0 && seconds / every <= 1_000_000))
            throw new ScopeException("bad recording time or interval", "for example ml 60 every=1");
        SetMeter(mode);
        var n = Math.Max(1, (int)Math.Ceiling(seconds / every - 1e-9));
        float[] min = new float[n], avg = new float[n], max = new float[n];
        var sum = new double[n];
        var count = new int[n];
        Array.Fill(min, float.NaN);
        Array.Fill(max, float.NaN);
        var start = DateTimeOffset.UtcNow;
        Packs.Unit? unit = null;
        var clock = Stopwatch.StartNew();
        Readings(seconds, r =>
        {
            if (!r.value_hasValue || Over(r.result) || !float.IsFinite(r.value))
                return true;
            var (of, times) = BaseOf(r.unit);
            unit ??= of;
            if (of != unit) // another quantity has no place on this scale
                return true;
            var v = (float)(r.value * times);
            var i = Math.Min(n - 1, (int)(clock.Elapsed.TotalSeconds / every));
            sum[i] += v;
            count[i]++;
            if (!(v >= min[i])) min[i] = v;
            if (!(v <= max[i])) max[i] = v;
            return true;
        });
        for (var i = 0; i < n; i++)
            avg[i] = count[i] > 0 ? (float)(sum[i] / count[i]) : float.NaN;
        return new MeterLog(unit ?? Packs.Unit.None, start, every, min, avg, max);
    }

    // ------------------------------------------------------------------------------------------- files of the meter

    DataWriter Head(Stream to) => new DataWriter(to).Put(Signature).Put(Passport);

    /// <summary>Keeps a recording as an .adh file of LogPoints packs.</summary>
    public string SaveLog(string name, MeterLog log)
    {
        const int Chunk = 1024; // of one pack
        Directory.CreateDirectory(Folder);
        var path = PathOf(name);
        using var to = File.Create(path);
        var file = Head(to);
        for (var first = 0; first < log.Avg.Length; first += Chunk)
        {
            var n = Math.Min(Chunk, log.Avg.Length - first);
            var p = new Packs.LogPoints
            {
                unit = log.Unit, start_ms = (ulong)log.Start.ToUnixTimeMilliseconds(),
                interval_ms = (uint)Math.Round(log.Interval * 1000), first = (uint)first,
            };
            void Fill(List<float> list, float[] from)
            {
                CollectionsMarshal.SetCount(list, n);
                from.AsSpan(first, n).CopyTo(CollectionsMarshal.AsSpan(list));
            }
            Fill(p.min_new(n)!, log.Min);
            Fill(p.avg_new(n)!, log.Avg);
            Fill(p.max_new(n)!, log.Max);
            file.Put(p);
        }
        return path;
    }

    /// <summary>A reading kept as an .adh file.</summary>
    public string SaveReading(string name, Reading r)
    {
        var (unit, times) = BaseOf(r.Unit);
        var p = new Packs.MeterReading
        {
            measures = r.Unit == F.Unit.degF ? Packs.MeterFunction.TemperatureF : Functions[(int)r.Mode],
            unit = unit, overload = Over(r.Result), hold = r.Hold,
        };
        if (r.Value is { } value && !p.overload)
            p.value = (float)(value * times);
        if (r.Reference is { } reference)
            p.relative = (float)(reference * times);
        Directory.CreateDirectory(Folder);
        var path = PathOf(name);
        using var to = File.Create(path);
        Head(to).Put(new Packs.TimeMark((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())).Put(p);
        return path;
    }

    sealed class MeterFile
    {
        public readonly List<Packs.LogPoints> Points = [];
        public readonly List<(ulong At, Packs.MeterReading Reading)> Readings = [];
        public ulong Mark;
    }

    [ThreadStatic] static MeterFile? meterFile;

    /// <summary>What a kept file of the meter holds: a recording, or the last reading - of a kept reading or of a
    /// recording of the recorder.</summary>
    public string LoadMeter(string name)
    {
        var path = PathOf(name);
        if (!File.Exists(path))
            throw new ScopeException($"no file {name}", "see: fi");
        var parts = new MeterFile();
        using (var from = File.OpenRead(path))
        {
            meterFile = parts;
            try
            {
                CommonFile.Parse(from);
            }
            finally
            {
                meterFile = null;
            }
        }
        if (parts.Points.Count > 0)
            return Joined(parts.Points).ToString();
        if (parts.Readings.Count == 0)
            throw new ScopeException("this file holds no meter values", "a capture: ld <name>");
        var last = parts.Readings[^1].Reading;
        if (parts.Readings.Count > 1 && Recorded(parts.Readings) is { } log)
            return log.ToString();
        var symbol = last.unit switch
        {
            Packs.Unit.Volt => "V", Packs.Unit.Ampere => "A", Packs.Unit.Ohm => "Ohm", Packs.Unit.Farad => "F", Packs.Unit.Hertz => "Hz",
            Packs.Unit.Celsius => "degC", Packs.Unit.Fahrenheit => "degF", _ => "",
        };
        string Number(float x) => x.ToString("0.########", CultureInfo.InvariantCulture);
        return $"{last.measures} {(last.overload ? "OVERLOAD" : last.value_hasValue ? Number(last.value) + " " + symbol : "no value")}" +
               (last.relative_hasValue ? $" relative to {Number(last.relative)}" : "") + (last.hold ? " HOLD" : "");
    }

    static MeterLog Joined(List<Packs.LogPoints> points)
    {
        var length = points.Max(p => (int)p.first + (p._avg?.Count ?? 0));
        float[] min = new float[length], avg = new float[length], max = new float[length];
        Array.Fill(min, float.NaN);
        Array.Fill(avg, float.NaN);
        Array.Fill(max, float.NaN);
        foreach (var p in points)
        {
            CollectionsMarshal.AsSpan(p._min).CopyTo(min.AsSpan((int)p.first));
            CollectionsMarshal.AsSpan(p._avg).CopyTo(avg.AsSpan((int)p.first));
            CollectionsMarshal.AsSpan(p._max).CopyTo(max.AsSpan((int)p.first));
        }
        var last = points[^1];
        return new MeterLog(last.unit, DateTimeOffset.FromUnixTimeMilliseconds((long)last.start_ms), last.interval_ms / 1000.0, min, avg, max);
    }

    // the readings of a recording of the recorder, as a log of the function of the last value; the time marks date them
    static MeterLog? Recorded(List<(ulong At, Packs.MeterReading Reading)> all)
    {
        var last = all.LastOrDefault(r => r.Reading.value_hasValue && float.IsFinite(r.Reading.value)).Reading;
        var first = all.FirstOrDefault(r => r.At != 0).At;
        if (last == null || first == 0)
            return null;
        // a reading before the first mark stands at the start
        double At(ulong mark) => mark == 0 ? 0 : (mark - first) / 1000.0;
        var seconds = At(all[^1].At);
        var every = Math.Max(1, Math.Ceiling(seconds / 3600));
        var n = (int)(seconds / every) + 1;
        float[] min = new float[n], avg = new float[n], max = new float[n];
        var sum = new double[n];
        var count = new int[n];
        Array.Fill(min, float.NaN);
        Array.Fill(max, float.NaN);
        foreach (var (mark, r) in all)
        {
            if (!r.value_hasValue || !float.IsFinite(r.value) || r.measures != last.measures)
                continue;
            var v = r.value;
            var i = Math.Clamp((int)(At(mark) / every), 0, n - 1);
            sum[i] += v;
            count[i]++;
            if (!(v >= min[i])) min[i] = v;
            if (!(v <= max[i])) max[i] = v;
        }
        for (var i = 0; i < n; i++)
            avg[i] = count[i] > 0 ? (float)(sum[i] / count[i]) : float.NaN;
        return new MeterLog(last.unit, DateTimeOffset.FromUnixTimeMilliseconds((long)first), every, min, avg, max);
    }
}
