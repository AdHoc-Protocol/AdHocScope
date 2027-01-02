// What the component tester says about a part: its name, which probe is which pin, its values and remarks.
// ToString() is the text of the command line; the values are numbers for scripts.

using System.Globalization;
using System.Text;

namespace G474;

/// <summary>One value of a part. Value is in the unit without a prefix; Text is how it reads.</summary>
public sealed record Item(string Name, double Value, string Unit, string Text);

/// <summary>Probe 0..2 = TP1..TP3 and what the part has there.</summary>
public sealed record Pin(int Probe, string Role)
{
    public override string ToString() => $"{Role}: TP{Probe + 1}";
}

/// <summary>Kind: none capacitor resistor inductor potentiometer resistors diode bjt mosfet jfet thyristor triac.</summary>
public sealed record Found(string Kind, string Title, List<Pin> Pins, List<Item> Items, List<string> Notes)
{
    public override string ToString()
    {
        var s = new StringBuilder(Title);
        if (Pins.Count > 0)
            s.Append("\n  ").Append(string.Join(", ", Pins));
        foreach (var item in Items)
            s.Append("\n  ").Append(((item.Name.Length > 0 ? item.Name + ": " : "")).PadRight(28)).Append(item.Text);
        foreach (var note in Notes)
            s.Append("\n  ").Append(note);
        return s.ToString();
    }
}

/// <summary>Numbers with their units, rounded as the web page of the tester rounds them.</summary>
public static class Quantity
{
    static readonly (double Scale, string Prefix)[] Prefixes = [(1e9, "G"), (1e6, "M"), (1e3, "k"), (1, ""), (1e-3, "m"), (1e-6, "u"), (1e-9, "n"), (1e-12, "p")];

    /// <summary>1234.5, "ohm" gives "1.23 kohm". digits: the significant ones.</summary>
    public static string Of(double x, string unit, int digits = 3)
    {
        if (unit.Length == 0)
            return Math.Round(x).ToString(CultureInfo.InvariantCulture);
        if (!double.IsFinite(x))
            return "-";
        var a = Math.Abs(x);
        if (a < 1e-13)
            return "0 " + unit;
        var (scale, prefix) = Prefixes[^1];
        foreach (var p in Prefixes)
            if (a >= p.Scale * 0.9995)
            {
                (scale, prefix) = p;
                break;
            }
        var y = x / scale;
        var whole = Math.Max(1, (int)Math.Floor(Math.Log10(Math.Abs(y))) + 1);
        return y.ToString("F" + Math.Max(0, digits - whole), CultureInfo.InvariantCulture) + " " + prefix + unit;
    }

    internal static Item Item(string name, double x, string unit, int digits = 3) => new(name, x, unit, Of(x, unit, digits));
}
