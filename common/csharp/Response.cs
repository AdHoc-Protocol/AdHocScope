// A frequency response kept to be the reference of another: the same sweep with the input on the generator itself takes
// out what the generator, the cable and the input do ( the Reference key of the web page, viewer/page/bode.ts ). The file
// is a table name.response.csv in the folder of captures.

using System.Globalization;

namespace AdHocScope;

public static class Responses
{
    static string PathOf(string name)
    {
        if (name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return Scope.Local(name);
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ScopeException($"bad name {name}", "a plain file name");
        return Scope.Local(Path.Combine(Scope.Folder, name + ".response.csv"));
    }

    /// <summary>Keeps a sweep; the path. A name that ends with .csv is a path.</summary>
    public static string Save(string name, IReadOnlyList<SweepPoint> points)
    {
        var path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllLines(path, points.Select(p => FormattableString.Invariant($"{p.Hz},{p.Out},{p.In},{p.GainDb},{p.Phase}"))
            .Prepend("hz,volts,in_volts,gain_db,phase_deg"));
        return path;
    }

    /// <summary>A kept sweep; of a table of two columns ( hz, volts ) the gain is not known: NaN.</summary>
    public static SweepPoint[] Load(string name)
    {
        var path = PathOf(name);
        if (!File.Exists(path))
            throw new ScopeException($"no response {name}", "take one with sw ... save=name");
        static double Number(string[] f, int i) =>
            i < f.Length && double.TryParse(f[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
        var points = File.ReadLines(path).Skip(1).Select(line => line.Split(','))
            .Select(f => new SweepPoint(Number(f, 0), Number(f, 2), Number(f, 1), Number(f, 3), Number(f, 4) is var p && double.IsNaN(p) ? null : p))
            .Where(p => p.Hz > 0).OrderBy(p => p.Hz).ToArray();
        return points.Length > 0 ? points : throw new ScopeException($"{name}: no points of a sweep", "take one with sw ... save=name");
    }

    // a value of the reference at hz, between its two points that are nearest on a logarithmic scale
    static double At(SweepPoint[] r, double hz, Func<SweepPoint, double> of)
    {
        var i = Array.FindIndex(r, p => p.Hz >= hz);
        if (i == 0) return of(r[0]);
        if (i < 0) return of(r[^1]);
        var share = Math.Log(hz / r[i - 1].Hz) / Math.Log(r[i].Hz / r[i - 1].Hz);
        return of(r[i - 1]) + (of(r[i]) - of(r[i - 1])) * share;
    }

    /// <summary>The sweep with the reference taken out: its gain and phase less those of the reference at the same
    /// frequency; where the reference has no gain, its output is what the output is measured against.</summary>
    public static SweepPoint[] Against(IReadOnlyList<SweepPoint> points, SweepPoint[] reference) =>
        [.. points.Select(p =>
        {
            var gain = At(reference, p.Hz, r => r.GainDb);
            gain = double.IsNaN(gain)
                ? 20 * Math.Log10(Math.Max(1e-5, p.Out / At(reference, p.Hz, r => r.Out)))
                : p.GainDb - gain;
            double? phase = null;
            if (p.Phase is { } of && reference.All(r => r.Phase != null))
                phase = ((of - At(reference, p.Hz, r => r.Phase!.Value)) % 360 + 540) % 360 - 180;
            return p with { GainDb = gain, Phase = phase ?? (reference.All(r => r.Phase == null) ? p.Phase : null) };
        })];

    /// <summary>The greatest gain, and where it has fallen by 3 dB from it; "" - under two points.</summary>
    public static string Summary(IReadOnlyList<SweepPoint> points)
    {
        var good = points.Where(p => double.IsFinite(p.GainDb)).ToArray();
        if (good.Length < 2)
            return "";
        var top = good.Max(p => p.GainDb);
        var cut = top - 3;
        var edges = new List<string>();
        for (var i = 1; i < good.Length; i++)
            if ((good[i - 1].GainDb - cut) * (good[i].GainDb - cut) < 0)
            {
                var share = (cut - good[i - 1].GainDb) / (good[i].GainDb - good[i - 1].GainDb);
                edges.Add(Units.Si(good[i - 1].Hz * Math.Pow(good[i].Hz / good[i - 1].Hz, share), "Hz", 3));
            }
        return $"greatest gain {Units.Fixed(top, 1)} dB; -3 dB at {(edges.Count > 0 ? string.Join(", ", edges) : "none within the sweep")}";
    }
}
