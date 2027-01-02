// The two inputs of an instrument that has no logic inputs of its own ( d0 is CH1, d1 is CH2 ): each one that is on is
// taken as analog, as a logic line through a threshold, or both. The instrument knows only on and off: the rest is the
// computer's to know, kept beside the captures.

using System.Globalization;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

internal sealed class InputLines
{
    /// <summary>The threshold of a flat line: that of 3.3 V logic, volts.</summary>
    const double Logic = 1.65;
    const int Hysteresis = 2; // codes

    public readonly bool[] AsLine = new bool[2], AlsoAnalog = new bool[2];
    /// <summary>Volts at the probe tip; null: half way up the swing.</summary>
    public readonly double?[] Threshold = new double?[2];
    readonly double?[] middle = new double?[2]; // the threshold taken from the last capture
    readonly string file;

    public InputLines(string file)
    {
        this.file = file;
        if (!File.Exists(file))
            return;
        var words = File.ReadAllText(file).Split(' ');
        for (var i = 0; i < 2 && words.Length == 6; i++)
        {
            AsLine[i] = words[i * 3] == "1";
            AlsoAnalog[i] = words[i * 3 + 1] == "1";
            Threshold[i] = double.TryParse(words[i * 3 + 2], CultureInfo.InvariantCulture, out var v) ? v : null;
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file, string.Join(' ', Enumerable.Range(0, 2).Select(i =>
            $"{(AsLine[i] ? 1 : 0)} {(AlsoAnalog[i] ? 1 : 0)} {(Threshold[i] is { } t ? t.ToString("R", CultureInfo.InvariantCulture) : "mid")}")));
    }

    /// <summary>The lines of a capture: mask says which of d0 d1 are there, their bits in states.</summary>
    public static Packs.Lines Of(int mask, ushort[] states, uint tickHz, uint period, long start)
    {
        List<int> pins = mask switch { 1 => [0], 2 => [1], _ => [0, 1] };
        return new Packs.Lines
        {
            tick_hz = tickHz, period = period, start = start, lines = (uint)mask, width = (byte)pins.Count, samples = (uint)states.Length,
            _bits = Format.PackLines(states, pins, pins.Count),
        };
    }

    /// <summary>The threshold a line is cut at.</summary>
    public double At(int input) => Threshold[input] ?? middle[input] ?? Logic;

    public static int InputOf(string source) => source.ToLowerInvariant() switch
    {
        "ch1" or "d0" => 0,
        "ch2" or "d1" => 1,
        _ => throw new ScopeException($"bad value src={source}", "src is ch1|ch2|d0|d1: d0 is CH1 as a logic line, d1 is CH2"),
    };

    /// <summary>Which inputs a setup asks for as analog and as lines, starting from how they are now; From: the input of
    /// src=, Digital: named as a line.</summary>
    public static (bool[] Analog, bool[] Line, int? From, bool Digital) Asked(Setup s, bool[] analog, bool[] line)
    {
        switch (s.Mode?.ToLowerInvariant())
        {
            case null: break;
            case "one": (analog[0], analog[1], line[0], line[1]) = (true, false, false, false); break;
            case "ch2": (analog[0], analog[1], line[0], line[1]) = (false, true, false, false); break;
            case "both": (analog[0], analog[1], line[0], line[1]) = (true, true, false, false); break;
            case "logic": (analog[0], analog[1], line[0], line[1]) = (false, false, true, true); break;
            default: throw new ScopeException($"bad value mode={s.Mode}", "mode is one|ch2|both|logic");
        }
        if (s.Logic == true)
            (line[0], line[1]) = (line[0] || analog[0], line[1] || analog[1]);
        else if (s.Logic == false)
            for (var i = 0; i < 2; i++)
                (analog[i], line[i]) = (analog[i] || line[i], false);

        int? from = s.Source == null ? null : InputOf(s.Source);
        var digital = s.Source is ['d' or 'D', ..];
        if (from is { } f)
        {
            if (s.Mode != null && s.Logic != true && !(digital ? line[f] : analog[f]))
                throw new ScopeException($"src={s.Source} is not taken in mode={s.Mode}", "d0 is CH1 as a line, d1 is CH2: mode=logic, or logic=on");
            if (digital)
                line[f] = true;
            else
                analog[f] = true;
        }
        return (analog, line, from, digital);
    }

    /// <summary>
    /// Sets the bit of the input in states where its line is high. A code is (code - zeroCode) * voltsPerCode volts at the
    /// probe tip; a swing under flatVolts is a flat line, told by the threshold of 3.3 V logic.
    /// </summary>
    public void Cut(int input, ReadOnlySpan<byte> codes, bool signed, double zeroCode, double voltsPerCode, double flatVolts, ushort[] states)
    {
        if (codes.Length == 0)
            return;
        int min = int.MaxValue, max = int.MinValue;
        foreach (var x in codes)
        {
            var v = signed ? (sbyte)x : (int)x;
            (min, max) = (Math.Min(min, v), Math.Max(max, v));
        }
        var volts = Threshold[input] ?? ((max - min) * voltsPerCode < flatVolts ? Logic : ((min + max) / 2.0 - zeroCode) * voltsPerCode);
        middle[input] = volts;
        var threshold = zeroCode + volts / voltsPerCode;
        double up = threshold + Hysteresis, down = threshold - Hysteresis;
        var bit = (ushort)(1 << input);
        var high = (signed ? (sbyte)codes[0] : (int)codes[0]) > threshold;
        for (var k = 0; k < codes.Length; k++)
        {
            var x = signed ? (sbyte)codes[k] : (int)codes[k];
            if (high ? x < down : x > up)
                high = !high;
            if (high)
                states[k] |= bit;
        }
    }
}
