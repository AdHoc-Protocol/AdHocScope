// What `ca` answers: the bus as a whole - speed, load, a line for every identifier with its pace, its last data and
// which bytes move - and the frames themselves only when asked for. With dbc= the signals of a database are read out
// of the data. Pure.

using System.Globalization;
using System.Text;

namespace AdHocScope;

/// <summary>One signal of a CAN database ( .dbc ).</summary>
public sealed record DbcSignal(string Name, int Start, int Length, bool Intel, bool Signed, double Factor, double Offset, string Unit, int? Multiplex, bool Selector)
{
    /// <summary>What raw values mean, as the database's value table ( VAL_ ) names them.</summary>
    public Dictionary<long, string> Names { get; } = [];

    /// <summary>The raw value of the signal in the data; false: the data is too short for it.</summary>
    public bool Raw(byte[] data, out long value)
    {
        value = 0;
        ulong raw = 0;
        if (Intel)
            for (var i = Length - 1; i >= 0; i--)
            {
                var at = Start + i;
                if (at / 8 >= data.Length)
                    return false;
                raw = raw << 1 | (uint)(data[at / 8] >> (at % 8) & 1);
            }
        else
        {
            var at = Start; // the highest bit; the next one is below it, then in the next byte
            for (var i = 0; i < Length; i++)
            {
                if (at / 8 >= data.Length)
                    return false;
                raw = raw << 1 | (uint)(data[at / 8] >> (at % 8) & 1);
                at = at % 8 == 0 ? at + 15 : at - 1;
            }
        }
        value = Signed && Length < 64 && (raw >> (Length - 1) & 1) != 0 ? (long)(raw | ~0UL << Length) : (long)raw;
        return true;
    }
}

public sealed record DbcMessage(uint Id, bool Extended, string Name, List<DbcSignal> Signals);

public static class Dbc
{
    /// <summary>The messages and signals of a .dbc file: the BO_, SG_ and VAL_ lines.</summary>
    public static Dictionary<(uint Id, bool Extended), DbcMessage> Read(string path)
    {
        if (!File.Exists(Scope.Local(path)))
            throw new ScopeException($"no file {path}", "dbc= the path of a CAN database ( .dbc ) of this car");
        var found = new Dictionary<(uint, bool), DbcMessage>();
        DbcMessage? message = null;
        foreach (var line in File.ReadLines(path, Encoding.Latin1))
        {
            var t = line.Trim();
            var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length >= 3 && words[0] == "BO_" && uint.TryParse(words[1], out var id))
            {
                var extended = (id & 0x80000000) != 0;
                message = new DbcMessage(id & 0x1FFFFFFF, extended, words[2].TrimEnd(':'), []);
                found[(message.Id, extended)] = message;
            }
            else if (words.Length >= 5 && words[0] == "VAL_" && uint.TryParse(words[1], out var of) && found.TryGetValue((of & 0x1FFFFFFF, (of & 0x80000000) != 0), out var named)
                     && named.Signals.Find(s => s.Name == words[2]) is { } signal)
            {
                var quoted = t.Split('"'); // VAL_ id signal 1 "Reverse" 3 "Drive" ;
                for (var i = 1; i < quoted.Length; i += 2)
                    if (long.TryParse(quoted[i - 1].Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault(), out var value))
                        signal.Names[value] = quoted[i];
            }
            else if (words.Length >= 4 && words[0] == "SG_" && message != null)
            {
                var colon = t.IndexOf(':');
                if (colon < 0)
                    continue;
                var head = t[3..colon].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var rest = t[(colon + 1)..].Trim();
                var space = rest.IndexOf(' ');
                var layout = (space < 0 ? rest : rest[..space]).Split('|', '@'); // 8|16@1+
                if (layout.Length != 3)
                    continue;
                var scale = Between(rest, '(', ')').Split(',');
                var unit = rest.Split('"') is { Length: > 2 } q ? q[1] : "";
                var mux = head.Length > 1 ? head[1] : "";
                message.Signals.Add(new DbcSignal(head[0], int.Parse(layout[0]), int.Parse(layout[1]), layout[2].StartsWith('1'), layout[2].EndsWith('-'),
                    double.Parse(scale[0], CultureInfo.InvariantCulture), double.Parse(scale[1], CultureInfo.InvariantCulture), unit,
                    mux.StartsWith('m') && int.TryParse(mux.AsSpan(1).TrimEnd('M'), out var m) ? m : null, mux.EndsWith('M')));
            }
        }
        return found.Count > 0 ? found : throw new ScopeException($"{path}: no message in it", "a .dbc file has BO_ and SG_ lines");

        static string Between(string s, char from, char to)
        {
            int a = s.IndexOf(from), b = s.IndexOf(to, a + 1);
            return a >= 0 && b > a ? s[(a + 1)..b] : "1,0";
        }
    }
}

public static partial class Bus
{
    /// <summary>The share of the time the bus carried frames, percent.</summary>
    static double Load(Capture c, IReadOnlyList<CanFrame> frames, double rate) =>
        frames.Count == 0 ? 0 : 100 * Math.Min(1, frames.Sum(f => f.To - f.From + 3 * c.Rate / rate) / c.Count);

    // the identifiers a scan tool and its answers use
    static bool Scanned(uint id, bool extended) => extended ? DiagId(id, true) : id is 0x7DF or >= 0x7E0 and <= 0x7EF;

    // what a byte of a message does over the messages: nothing, a counter, or the values it takes
    internal static string Moving(IReadOnlyList<byte[]> data)
    {
        if (data.Count < 2)
            return "";
        var length = data.Min(d => d.Length);
        var o = new List<string>();
        for (var i = 0; i < length && o.Count < 8; i++)
        {
            int min = 255, max = 0, steps = 0, nibble = 0;
            for (var k = 0; k < data.Count; k++)
            {
                var x = data[k][i];
                min = Math.Min(min, x);
                max = Math.Max(max, x);
                if (k == 0)
                    continue;
                var was = data[k - 1][i];
                if ((byte)(x - was) == 1) steps++;
                if (((x - was) & 15) == 1 || (((x >> 4) - (was >> 4)) & 15) == 1) nibble++;
            }
            if (min != max)
                o.Add(steps >= (data.Count - 1) * 0.9 ? $"b{i} counter" : data.Count > 4 && nibble >= (data.Count - 1) * 0.9 ? $"b{i} 4-bit counter" : $"b{i} {min:X2}..{max:X2}");
        }
        return string.Join(", ", o);
    }

    static string Signals(DbcMessage message, IReadOnlyList<CanFrame> frames)
    {
        var o = new List<string>();
        var selector = message.Signals.Find(s => s.Selector);
        foreach (var s in message.Signals)
        {
            double min = double.MaxValue, max = double.MinValue, last = double.NaN;
            long lastRaw = 0;
            foreach (var f in frames)
            {
                if (s.Multiplex is { } m && (selector == null || !selector.Raw(f.Data, out var chosen) || chosen != m))
                    continue;
                if (!s.Raw(f.Data, out var raw))
                    continue;
                last = raw * s.Factor + s.Offset;
                lastRaw = raw;
                min = Math.Min(min, last);
                max = Math.Max(max, last);
            }
            if (double.IsNaN(last))
                continue;
            string N(double x) => x.ToString("0.###", CultureInfo.InvariantCulture);
            o.Add($"{s.Name} {N(last)}{(s.Unit.Length > 0 ? " " + s.Unit : "")}{(s.Names.TryGetValue(lastRaw, out var called) ? " " + called : "")}{(min != max ? $" ( {N(min)}..{N(max)} )" : "")}");
        }
        return string.Join(", ", o);
    }

    /// <summary>
    /// The answer of `ca`. ids: only these identifiers ( hex ). All frames are decoded and counted; grep=, since=,
    /// until=, errors=on, limit=, list=on turn to the frames themselves.
    /// </summary>
    public static Report CanReport(Capture c, string source, CanRead read, Filters ask, uint[]? ids = null, Dictionary<(uint, bool), DbcMessage>? dbc = null)
    {
        var all = read.Frames;
        CanFrame[] frames = ids == null ? all : [.. all.Where(f => ids.Contains(f.Id))];
        var faulty = frames.Count(f => f.Fault != null);
        var fd = all.Count(f => f.Fd);
        var head = $"{source} CAN{(fd > 0 ? " FD" : "")} {Units.Si(read.Rate, "bit/s")}{(read.DataRate > 0 ? $" / data {Units.Si(read.DataRate, "bit/s")}" : "")}{(read.RateGiven ? "" : all.Any(f => f.Fault == null || f.Fault.StartsWith("no ack")) ? " ( found )" : " ( a guess: nothing reads whole )")}";
        if (!read.RateGiven && all.Count(f => f.Fault == null) >= 3)
            Facts.Keep("CAN bit rate", Units.Si(read.Rate, "bit/s"), $"{source} of {c.Name}");
        if (ask.Any || ask.List || ask.Limit != null)
        {
            var units = frames.Select(f =>
            {
                var text = f.Text;
                if (dbc != null && dbc.TryGetValue((f.Id, f.Extended), out var m))
                    text += $"   {m.Name}: {Signals(m, [f])}";
                return new Decoded(f.From, f.To, text, f.Fault, f.Data);
            }).ToList();
            return Digest(c, head + (ids != null ? " id=" + string.Join(',', ids.Select(i => i.ToString("X"))) : ""), units, ask);
        }

        var report = new Report().Line($"{head}: {frames.Length} frames{(ids != null ? $" of the ids asked ( {all.Length} in all )" : "")} in {Units.Si(c.Seconds, "s", 3)}, {faulty} faulty, " +
                                       $"bus load {Units.Fixed(Load(c, all, read.Rate), 0)}%, levels {Units.Volts(read.Line.Low)}..{Units.Volts(read.Line.High)}");
        if (frames.Length == 0)
            return all.Length == 0
                ? report.Inconclusive($"no frame in this record: nothing is said of the bus. The bit rate ( bitrate= ), the source ( ch1-ch2 for CAN_H and CAN_L ), too short or coarse a record ( ca {source} take ), or not CAN - de {source} finds what it is")
                : report.Line("none with these ids");
        Faults(report, c, [.. frames.Where(f => f.Fault != null).Select(f => f.Unit)]);
        if (all.All(f => f.Fault != null && !f.Fault.StartsWith("no ack")))
            report.Line($"not one frame is whole: not CAN, another source ( ch1-ch2 ) or bitrate=, or a broken bus - de {source} tells what is on the line, ck ca {source} checks the wiring");

        var groups = frames.Where(f => f.Fault == null || f.Fault.StartsWith("no ack")).GroupBy(f => (f.Id, f.Extended)).OrderBy(g => g.Key.Extended).ThenBy(g => g.Key.Id).ToList();
        if (groups.Count > 0)
        {
            var wide = groups.Any(g => g.Key.Extended) ? 8 : 3;
            report.Line($"{"id".PadRight(wide)}  frames len  last data, what moves, pace");
            foreach (var g in groups.Take(48))
            {
                var list = g.ToList();
                var last = list[^1];
                var pace = Pace(c, [.. list.Select(f => f.From)]);
                // the bytes of diagnostic messages are different requests, not signals
                var moving = Scanned(g.Key.Id, g.Key.Extended) ? "diagnostics" : Moving([.. list.Select(f => f.Data)]);
                var name = g.Key.Id.ToString(g.Key.Extended ? "X8" : "X3").PadRight(wide);
                var line = $"{name}  {list.Count,5} {last.Data.Length,3}  {Cut(last.Remote ? "remote" : Hex(last.Data, 16), 50)}" +
                           (moving.Length > 0 ? $"   [{moving}]" : list.Count > 1 ? "   [constant]" : "") + (pace.Length > 0 ? $"   {pace}" : "");
                report.Line(line);
                if (dbc != null && dbc.TryGetValue(g.Key, out var m))
                    report.Line($"{new string(' ', wide)}    {m.Name}: {Signals(m, list)}");
                else if (g.Key.Extended && !DiagId(g.Key.Id, true))
                {
                    var (pgn, node, _) = J1939Id(g.Key.Id);
                    if (!PgnName(pgn).StartsWith("PGN "))
                        report.Line($"{new string(' ', wide)}    J1939 {PgnName(pgn)} from {node:X2}: {PgnValues(pgn, last.Data)}");
                }
            }
            if (groups.Count > 48)
                report.Line($"... {groups.Count - 48} more ids: id=a,b to see them");
        }
        if (dbc != null && groups.Count > 0 && !groups.Any(g => dbc.ContainsKey(g.Key)))
            report.Line("dbc=: none of the ids on the bus is in it - another car or another bus");
        if (frames.Any(f => Scanned(f.Id, f.Extended)))
            report.Line($"diagnostic messages among them: ob {source}");
        return report.Line("frames one by one: list=on; one id: id=7E8; since= until= grep= errors=on");
    }
}
