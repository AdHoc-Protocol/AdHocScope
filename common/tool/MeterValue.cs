// A reading of the multimeter, whichever instrument it comes from, and what is said of a run of them.

using System.Globalization;
using System.Text;

namespace AdHocScope;

/// <summary>
/// A reading and when it came, seconds from the first request. Value: in the SI unit of Quantity, null - no number
/// ( open, overload ). Shown and Unit: as the screen of the instrument has it. Words: all of it in a line. Pack: the
/// reading as the instrument sent it.
/// </summary>
public sealed record MeterValue(double Time, string Function, string Quantity, double? Value, string Shown, string Unit, string Status,
    string Words, object Pack)
{
    public override string ToString() => Words;

    /// <summary>The count, the last one, and for each quantity the lowest, highest, mean and deviation.</summary>
    internal static string Spread(IReadOnlyList<MeterValue> got)
    {
        var text = new StringBuilder($"{got.Count} reading{(got.Count > 1 ? $"s in {Units.Fixed(got[^1].Time, 1)}s; the last" : "")}: {got[^1]}");
        foreach (var group in got.Where(r => r.Value != null).GroupBy(r => r.Quantity))
        {
            var values = group.Select(r => r.Value!.Value).ToArray();
            if (values.Length < 2)
                continue;
            var mean = values.Average();
            var sigma = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Length);
            text.Append(CultureInfo.InvariantCulture, $"\n{group.Key} of {values.Length}: min={values.Min():G7} max={values.Max():G7} mean={mean:G7} sd={sigma:G3}");
        }
        var open = got.Count(r => r.Value == null);
        if (open > 0)
            text.Append($"\n{open} without a number ( open, overload )");
        return text.ToString();
    }

    internal static void Table(string path, IReadOnlyList<MeterValue> got)
    {
        var text = new StringBuilder("time_s,function,value,shown,unit,status\n");
        foreach (var r in got)
            text.Append(CultureInfo.InvariantCulture, $"{r.Time:F3},{r.Function},{r.Value?.ToString("R", CultureInfo.InvariantCulture)},{r.Shown},{r.Unit},{r.Status}\n");
        File.WriteAllText(path, text.ToString());
    }
}
