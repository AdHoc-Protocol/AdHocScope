// How what a decoder found is told: counts, faults and timing by default, the units themselves when they are few or
// asked for, narrowed by grep=, since=, until= and errors=on. An assistant pays for every line: a capture of a car bus
// holds thousands of messages, and what matters fits on one screen. Pure.

using System.Globalization;
using System.Text;

namespace AdHocScope;

/// <summary>Which units to tell. All of them are counted; these narrow what is counted and listed.</summary>
public sealed record Filters(string? Grep, double? Since, double? Until, bool Errors, int? Limit, bool List)
{
    /// <summary>grep= since= until= errors=on limit= list=on of a command line.</summary>
    public static Filters Read(Func<string, string?> take)
    {
        double? Time(string key) => take(key) is { } t ? Units.Parse(t, 's', key) : null;
        var grep = take("grep");
        var since = Time("since");
        var until = Time("until");
        var errors = take("errors") is "on" or "1";
        int? limit = take("limit") is { } n ? (int)Units.Parse(n, 'n', "limit") : null;
        var list = take("list") is "on" or "1";
        return new Filters(grep, since, until, errors, limit, list);
    }

    public bool Any => Grep != null || Since != null || Until != null || Errors;

    public bool Takes(Capture c, double from, string text, string? fault) =>
        (Since == null || c.Time(from) >= Since) && (Until == null || c.Time(from) <= Until) && (!Errors || fault != null) &&
        (Grep == null || text.Contains(Grep, StringComparison.OrdinalIgnoreCase) || fault?.Contains(Grep, StringComparison.OrdinalIgnoreCase) == true);

    public string Told => Any ? " of those asked for ( " + string.Join(' ', new[]
    {
        Grep == null ? null : "grep=" + Grep, Since == null ? null : "since=" + Units.Si(Since.Value, "s", 4),
        Until == null ? null : "until=" + Units.Si(Until.Value, "s", 4), Errors ? "errors=on" : null,
    }.Where(x => x != null)) + " )" : "";
}

public static partial class Bus
{
    /// <summary>The bytes of a serial line as messages, split at a pause of so many character times; a message with a
    /// byte whose stop bit or parity is wrong carries that as its fault.</summary>
    public static Decoded[] UartMessages(Capture c, Uart u, double pause = 2)
    {
        var bad = u.Bad.Select(i => (At: u.Starts[i], Number: i)).ToList();
        return [.. Frames(u, c.Rate, pause).Select((f, i) =>
        {
            var text = new string([.. f.Bytes.Select(b => b is >= 32 and < 127 ? (char)b : '.')]);
            var broken = bad.Where(x => x.At >= f.From && x.At < f.To).ToList();
            var fault = broken.Count > 0 ? $"framing or parity error in {broken.Count} of its bytes" :
                i == 0 && u.Doubtful > 0 ? "the record began inside it" : null;
            return new Decoded(f.From, f.To, $"{Convert.ToHexString(f.Bytes, 0, Math.Min(f.Bytes.Length, 32))}{(f.Bytes.Length > 32 ? "..." : "")}  \"{(text.Length > 48 ? text[..48] + "..." : text)}\"", fault, f.Bytes);
        })];
    }

    /// <summary>"every 10.00ms ( 9.98..10.02 )" of the moments given in samples; "" - under two.</summary>
    internal static string Pace(Capture c, IReadOnlyList<double> at)
    {
        if (at.Count < 2)
            return "";
        var step = new double[at.Count - 1];
        for (var i = 1; i < at.Count; i++)
            step[i - 1] = (at[i] - at[i - 1]) / c.Rate;
        Array.Sort(step);
        var middle = step[step.Length / 2];
        var (min, max) = (step[0], step[^1]);
        return max - min < middle * 0.02 ? $"every {Units.Si(middle, "s", 4)}" : $"every {Units.Si(middle, "s", 4)} ( {Units.Si(min, "s", 3)}..{Units.Si(max, "s", 3)} )";
    }

    /// <summary>The faults by their kind, the most frequent first, each with where it came first.</summary>
    internal static void Faults(Report report, Capture c, IReadOnlyList<Decoded> units, int kinds = 6)
    {
        if (units.Any(u => u.Fault != null))
            report.Faulty();
        foreach (var group in units.Where(u => u.Fault != null).GroupBy(u => u.Fault!.Split(':', ';')[0]).OrderByDescending(g => g.Count()).Take(kinds))
        {
            var first = group.First();
            var more = string.Join(' ', group.Skip(1).Take(4).Select(u => Report.At(c.Time(u.From))));
            report.Line($"!! {group.Count()} x {(group.Count() == 1 ? first.Fault : group.Key)}, at t={Report.At(c.Time(first.From))}{(more.Length > 0 ? $" {more}{(group.Count() > 5 ? " ..." : "")}" : "")}: {Cut(first.Text, 80)}");
            report.Places.Add(new Place(c.Time(first.From), c.Time(first.To), Text: group.Key, Bad: true));
        }
    }

    // every unit faulty: rather a wrong choice than a broken bus
    static string NothingWhole(string head) =>
        $"not one unit is whole: another kind of link, source or speed, or a broken line - de {(head.Split(' ')[0] is var w && (w.StartsWith("ch") || w is ['d', >= '0' and <= '9', ..]) ? w : "ch1")} tells what is on it";

    internal static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 3)] + "...";

    /// <summary>The units one a line, a fault after "!!"; up to limit of them.</summary>
    internal static void Lines(Report report, Capture c, IReadOnlyList<Decoded> units, int limit)
    {
        var shown = 0;
        foreach (var u in units.Take(limit))
        {
            var time = c.Time(u.From);
            report.Line($"{Units.Si(time, "s", 5),12}  {u.Text}{(u.Fault == null ? "" : "   !! " + u.Fault)}");
            if (u.Fault != null && shown++ < 20)
                report.Places.Add(new Place(time, c.Time(u.To), Text: u.Fault, Bad: true));
        }
        if (units.Count > limit)
            report.Line($"... {units.Count - limit} more: limit={units.Count} shows all, since= until= grep= errors=on narrow");
    }

    /// <summary>DMX512 packets: what changed between them, and with channels = "1,10,510-512" those channels, packets that
    /// say the same told once.</summary>
    public static Report DmxReport(Capture c, string source, string? channels, Filters ask)
    {
        var all = Dmx(c, source);
        var asked = channels == null ? null : Numbers(channels, 1, 512, "dx: ch=");
        Decoded[] units = [.. all.Where(u => ask.Takes(c, u.From, u.Text, u.Fault))];
        var report = asked == null || units.Length == 0 ? Digest(c, $"{source} DMX", all, ask, t => t.Split(',')[0], 12)
            : new Report().Line($"{source} DMX: {units.Length} packets{ask.Told}{(Pace(c, [.. units.Select(u => u.From)]) is { Length: > 0 } pace ? ", " + pace : "")}");
        if (units.Length == 0)
            return report;
        static int At(Decoded u, int channel) => u.Bytes != null && channel < u.Bytes.Length ? u.Bytes[channel] : -1;
        static string Value(int v) => v < 0 ? "-" : v.ToString();
        if (asked != null)
        {
            var shown = 0;
            var limit = ask.Limit ?? 40;
            for (var i = 0; i < units.Length;)
            {
                string Said(Decoded u) => string.Join(' ', asked.Select(k => $"{k}={Value(At(u, k))}"));
                var said = Said(units[i]);
                var next = i + 1;
                while (next < units.Length && Said(units[next]) == said)
                    next++;
                if (shown++ < limit)
                    report.Line($"  {Units.Si(c.Time(units[i].From), "s", 5),12}  {said}{(next - i > 1 ? $"  ( {next - i} packets )" : "")}");
                i = next;
            }
            if (shown > limit)
                report.Line($"  +{shown - limit} more changes ( limit= )");
        }
        // packets of another start code carry something else: only those of the usual one are compared
        var usual = At(units.GroupBy(u => At(u, 0)).MaxBy(g => g.Count())!.First(), 0);
        var same = units.Where(u => At(u, 0) == usual).ToArray();
        var channelsSeen = same.Max(u => (u.Bytes?.Length ?? 1) - 1);
        var moved = new List<string>();
        foreach (var k in asked ?? [.. Enumerable.Range(1, Math.Max(0, channelsSeen))])
        {
            var values = same.Select(u => At(u, k)).Where(v => v >= 0).ToArray();
            if (values.Length == 0 || values.All(v => v == values[0]))
                continue;
            var turns = values.Where((v, i) => i == 0 || v != values[i - 1]).ToArray();
            moved.Add(turns.Length <= 4 ? $"{k}: {string.Join(" -> ", turns)}" : $"{k}: {values.Min()}..{values.Max()} ( {turns.Length - 1} changes )");
        }
        var of = same.Length < units.Length ? $" of start code {usual:X2}" : "";
        report.Line(same.Length < 2 ? $"one packet{of}: nothing to compare it with"
            : moved.Count == 0 ? $"between the packets{of} nothing changed{(asked == null ? "" : " on the channels asked for")}"
            : $"changed between packets{of}, {moved.Count} channels: {string.Join(", ", moved.Take(24))}{(moved.Count > 24 ? " ..." : "")}");
        if (asked == null)
            report.Line($"values of chosen channels: dx {source} ch=1,10,510-512");
        return report;
    }

    // "1,10,510-512" within lowest..highest
    static int[] Numbers(string text, int lowest, int highest, string who)
    {
        var found = new SortedSet<int>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-');
            if (ends.Length > 2 || !int.TryParse(ends[0], out var from) || !int.TryParse(ends[^1], out var to) || from < lowest || to > highest || to < from)
                throw new ScopeException($"{who} {part}: numbers {lowest}..{highest}", "like ch=1,10,510-512");
            for (var k = from; k <= to && found.Count < 64; k++)
                found.Add(k);
        }
        return found.Count > 0 ? [.. found] : throw new ScopeException($"{who}: no channel given", "like ch=1,10,510-512");
    }

    /// <summary>
    /// The answer of a decoder. head: what was read and how ( speed, format ); kind: what a unit is counted by. Few units
    /// are listed; of many, the kinds with their counts and pace, the faults and the first few.
    /// </summary>
    public static Report Digest(Capture c, string head, IReadOnlyList<Decoded> units, Filters ask, Func<string, string>? kind = null, int few = 24)
    {
        var chosen = ask.Any ? [.. units.Where(u => ask.Takes(c, u.From, u.Text, u.Fault))] : units;
        var faults = chosen.Count(u => u.Fault != null);
        var pace = Pace(c, [.. chosen.Select(u => u.From)]);
        var report = new Report().Line($"{head}: {chosen.Count} found{ask.Told}, {faults} with faults{(pace.Length > 0 ? ", " + pace : "")}");
        if (chosen.Count == 0)
            return report.Line(units.Count > 0 ? $"none fits; {units.Count} without the filters" :
                $"nothing decoded in {Units.Si(c.Seconds, "s", 3)} -> another source or settings, a longer record, or de {(c.Channels.Count > 0 ? c.Channels[0].Name : "d0")}");
        var list = ask.List || ask.Limit != null || ask.Any || chosen.Count <= few;
        if (list)
        {
            if (faults > 0)
                report.Faulty();
            Lines(report, c, chosen, ask.Limit ?? Math.Max(few, 40));
            if (faults == chosen.Count && !ask.Any)
                report.Line(NothingWhole(head));
            return report;
        }

        Faults(report, c, chosen);
        if (faults == chosen.Count && !ask.Any)
            report.Line(NothingWhole(head));
        kind ??= t => string.Join(' ', t.Split(' ').Take(2)).TrimEnd(',', ':');
        var groups = chosen.GroupBy(u => kind(u.Text)).OrderByDescending(g => g.Count()).ToList();
        if (groups.Count > 1 && groups.Count < chosen.Count * 0.6)
        {
            report.Line("kind, how often, the last one:");
            foreach (var g in groups.Take(16))
            {
                var every = Pace(c, [.. g.Select(u => u.From)]);
                var different = g.Select(u => u.Text).Distinct().Count();
                report.Line($"  {g.Count(),5} x {(every.Length > 0 ? every + ", " : "")}{(different > 1 ? $"{different} different, last " : "")}{Cut(g.Last().Text, 100)}");
            }
            if (groups.Count > 16)
                report.Line($"  ... {groups.Count - 16} more kinds");
        }
        else
        {
            report.Line("the first and the last:");
            foreach (var u in chosen.Take(6))
                report.Line($"{Units.Si(c.Time(u.From), "s", 5),12}  {Cut(u.Text, 120)}");
            report.Line("          ...");
            foreach (var u in chosen.Skip(chosen.Count - 3))
                report.Line($"{Units.Si(c.Time(u.From), "s", 5),12}  {Cut(u.Text, 120)}");
        }
        return report.Line("each of them: list=on ( limit= ); narrow with grep= since= until= errors=on");
    }
}
