// What the program itself sees, under a live capture, of the mistakes people make with a probe, and the one danger that
// is there before any mistake ( the two ground clips are one wire ). A line is told once, not again while it stays; what
// is seen of a signal is all it goes by, so each line says what to ask, not what is so. `h advise` tells the rest.

using System.Globalization;

namespace AdHocScope;

static class Advice
{
    /// <summary>After this time what still stands is said again: another may be asking by then.</summary>
    static readonly TimeSpan Again = TimeSpan.FromMinutes(30);

    /// <summary>The NOTE lines this capture gives and that were not given; null: none.</summary>
    internal static string? Of(Scope scope, Capture c)
    {
        // what math made is not on a probe
        if (c.Mode.Contains("derived", StringComparison.Ordinal))
            return null;
        var inputs = c.Channels.Where(x => x.Unit == "V" && x.Volts.Length > 8 && x.Name.Length == 3 &&
                                           x.Name.StartsWith("ch", StringComparison.OrdinalIgnoreCase) && x.Name[2] is '1' or '2').ToList();
        if (inputs.Count == 0)
            return null;

        var found = new List<(string Key, string Text)>();
        if (scope.Profile.Inputs.Length > 1 && inputs.Count > 1)
            found.Add(("grounds", "tell the person: the ground clips of both channels are one wire, earthed through the computer - both only on " +
                                  "the circuit's ground, never on two points of different voltage"));
        var state = "";
        try
        {
            state = scope.State(); // for the coupling of the inputs, told as `se` words
        }
        catch (ScopeException)
        {
            // the capture stands: what only the state tells stays untold
        }
        foreach (var channel in inputs)
        {
            var name = channel.Name.ToLowerInvariant();
            var n = name[2] - '0';
            foreach (var (key, text) in Seen(channel, c.Rate, scope.Probe(n - 1), state.Contains($"coupling{n}=ac", StringComparison.Ordinal)))
                found.Add(($"{name} {key}", $"{name} {text}"));
        }
        return Fresh(scope, found, [.. inputs.Select(x => x.Name.ToLowerInvariant() + " ")]);
    }

    /// <summary>What one input shows. probe: the factor the volts are told with.</summary>
    internal static IEnumerable<(string Key, string Text)> Seen(Channel channel, double rate, int probe, bool ac)
    {
        var v = channel.Volts;
        var m = Measure.Of(v, rate);
        var low = 0;
        var near = m.Ampl * 0.12;
        foreach (var x in v)
            if (Math.Abs(x - m.Top) <= near || Math.Abs(x - m.Base) <= near)
                low++;
        var twoLevels = m.Freq != null && m.Ampl > 0.1 && low > v.Length * 0.8;

        // 3.3 .. 5 V logic read with a factor ten times off
        if (twoLevels && probe == 1 && m.Ampl is >= 0.28 and <= 0.55 && Math.Abs(m.Base) < 0.1)
            yield return ("x10", $"swings {Units.Volts(m.Ampl)}: if 3.3..5 V logic is expected, the probe switch is at x10 - ask, then se probe{channel.Name[2]}=10");
        else if (twoLevels && probe == 10 && m.Ampl is >= 28 and <= 55 && Math.Abs(m.Base) < 3)
            yield return ("x1", $"swings {Units.Volts(m.Ampl)}: if 3.3..5 V logic is expected, the probe switch is at x1 - ask, then se probe{channel.Name[2]}=1");

        // mains frequency and nothing else
        if (!ac && m.Freq is (>= 47 and <= 53) or (>= 57 and <= 63) && !twoLevels && m.Pp is > 0.05 and < 10 && Math.Abs(m.Mean) < 0.15 * m.Pp)
            yield return ("hum", $"shows {Units.Fixed(m.Freq.Value, 0)} Hz around 0 V: mains pickup of an open input unless that is the signal - " +
                                 "ask whether the tip touches and the ground clip is on");

        if (twoLevels && m.Ampl > 1 && Math.Max(m.Max - m.Top, m.Base - m.Min) > 0.25 * m.Ampl)
            yield return ("ringing", $"edges overshoot {Units.Fixed(100 * Math.Max(m.Max - m.Top, m.Base - m.Min) / m.Ampl, 0)}%: often the long ground wire of the probe - " +
                                     "ask for the short ground spring at the point ( st measures it )");

        var span = channel.High - channel.Low;
        var reach = Math.Max(Math.Abs(m.Min), Math.Abs(m.Max));
        // a range that holds the signal many times over; within a few steps of the converter of 0 there is nothing to fit
        if (channel.Ranged && span < 1e5 && reach < 0.06 * span && reach > 0.016 * span)
            yield return ("coarse", $"uses {Units.Fixed(100 * reach / span, 0)}% of its range, the numbers are coarse: a narrows it");

        if (ac && m.Pp > 0.02 * probe)
            yield return ("ac", "is AC coupled: avg, lo and hi are not the voltages at the point ( coupling=dc for levels )");
    }

    // what was said stays unsaid while it stays seen: a file, because a command line is a process of its own
    static string? Fresh(Scope scope, List<(string Key, string Text)> found, string[] looked)
    {
        var path = Path.Combine(Scope.Folder, $"advised-{string.Concat(scope.Profile.Instrument.Split(Path.GetInvalidFileNameChars())).Replace(' ', '-')}.txt");
        var said = new Dictionary<string, long>();
        var now = DateTime.UtcNow.Ticks;
        try
        {
            if (File.Exists(path))
                foreach (var line in File.ReadAllLines(path))
                    if (line.Split('\t') is [var key, var at] && long.TryParse(at, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) &&
                        now - ticks < Again.Ticks)
                        said[key] = ticks;
            var tell = found.Where(f => !said.ContainsKey(f.Key)).ToList();
            // gone from an input that was looked at: said anew when it comes back
            foreach (var key in said.Keys.Where(k => looked.Any(k.StartsWith) && found.All(f => f.Key != k)).ToList())
                said.Remove(key);
            foreach (var (key, _) in tell)
                said[key] = now;
            Directory.CreateDirectory(Scope.Folder);
            File.WriteAllLines(path, said.Select(s => $"{s.Key}\t{s.Value.ToString(CultureInfo.InvariantCulture)}"));
            return tell.Count == 0 ? null : string.Join('\n', tell.Select(t => "NOTE: " + t.Text));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return found.Count == 0 ? null : string.Join('\n', found.Select(t => "NOTE: " + t.Text));
        }
    }
}
