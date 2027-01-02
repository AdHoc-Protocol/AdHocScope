// Numbers to short text and back, and the one error of the tool: what happened and what to do next.

using System.Globalization;

namespace AdHocScope;

/// <summary>What happened, and what to do next.</summary>
public sealed class ScopeException(string message, string? hint = null) : Exception(hint == null ? message : message + "\n  -> " + hint)
{
    /// <summary>The command did what it was asked to the settings and only its outcome is missing ( no trigger came ):
    /// they are not set back.</summary>
    public bool KeepsSettings { get; init; }
}

public static class Units
{
    static readonly (double Factor, string Prefix)[] Prefixes = [(1e6, "M"), (1e3, "k"), (1, ""), (1e-3, "m"), (1e-6, "u"), (1e-9, "n")];

    static string Digits(double x, int digits)
    {
        if (x == 0)
            return "0";
        var scale = Math.Pow(10, Math.Floor(Math.Log10(Math.Abs(x))) + 1 - digits);
        return (Math.Round(x / scale) * scale).ToString("0.#########", CultureInfo.InvariantCulture);
    }

    /// <summary>1000, "Hz" gives "1kHz"; 0.00012, "s" gives "120us".</summary>
    public static string Si(double x, string unit, int digits = 4)
    {
        if (!double.IsFinite(x))
            return "?";
        if (x == 0)
            return "0" + unit;
        var a = Math.Abs(x);
        var p = 0;
        while (p < Prefixes.Length - 1 && a < Prefixes[p].Factor * 0.9999999)
            p++;
        if (p > 0 && Math.Abs(double.Parse(Digits(x / Prefixes[p].Factor, digits), CultureInfo.InvariantCulture)) >= 1000)
            p--;
        return Digits(x / Prefixes[p].Factor, digits) + Prefixes[p].Prefix + unit;
    }

    public static string Volts(double x) =>
        !double.IsFinite(x) ? "?" :
        Math.Abs(x) < 0.0995 ? Math.Round(x * 1000).ToString(CultureInfo.InvariantCulture) + "mV" :
        x.ToString("0.00", CultureInfo.InvariantCulture) + "V";

    public static string Fixed(double x, int digits) => x.ToString("F" + digits, CultureInfo.InvariantCulture);

    static readonly Dictionary<char, Dictionary<string, double>> Suffix = new()
    {
        ['f'] = new() { [""] = 1, ["hz"] = 1, ["k"] = 1e3, ["khz"] = 1e3, ["m"] = 1e6, ["mhz"] = 1e6, ["meg"] = 1e6, ["g"] = 1e9, ["ghz"] = 1e9 },
        ['s'] = new() { [""] = 1, ["s"] = 1, ["ms"] = 1e-3, ["us"] = 1e-6, ["ns"] = 1e-9 },
        ['v'] = new() { [""] = 1, ["v"] = 1, ["mv"] = 1e-3 },
        ['%'] = new() { [""] = 1, ["%"] = 1 },
        ['n'] = new() { [""] = 1, ["k"] = 1e3, ["m"] = 1e6 },
    };

    /// <summary>A value typed on the command line, "2.5k" gives 2500. Kind: f frequency, s time, v volts, % per cent, n number.</summary>
    public static double Parse(string text, char kind, string name)
    {
        var t = text.Trim();
        var end = t.Length;
        while (end > 0 && (char.IsLetter(t[end - 1]) || t[end - 1] == '%'))
            end--;
        if (Suffix[kind].TryGetValue(t[end..].ToLowerInvariant(), out var scale) &&
            double.TryParse(t.AsSpan(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            return number * scale;
        var units = Suffix[kind].Keys.Where(k => k.Length > 0).ToList();
        throw new ScopeException($"bad value {name}={text}", "expected a number" + (units.Count > 0 ? $", bare or ending in one of: {string.Join(' ', units)}" : ""));
    }
}
