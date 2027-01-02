// The recorder: a viewer that writes what the instrument sends into data files, on an order from any other viewer, also
// while the one who ordered it is gone ( a night, the hours before a rare fault ). An instrument says how its orders
// travel ( IRecorder ); the command `tape` is here, the same for every instrument.

using System.Globalization;

namespace AdHocScope;

/// <summary>A row of a recording looked at: the captures First .. Last ( numbers from 0 ) and what they show; Low and
/// High the lowest and highest beat of them.</summary>
public sealed record TapeRow(int First, int Last, ulong Ms, bool Trig, double Span, double Min, double Max, double? Low, double? High)
{
    /// <summary>Captures that are alike one after another as one row: the levels within a tenth of the swing of the first,
    /// the beat within 1 %.</summary>
    public static List<TapeRow> Fold(IEnumerable<TapeRow> captures)
    {
        var rows = new List<TapeRow>();
        foreach (var x in captures)
            if (rows.Count > 0 && rows[^1] is var row && row.Last == x.First - 1 && row.Trig == x.Trig && Math.Abs(row.Span - x.Span) <= 0.01 * row.Span &&
                Math.Max(Math.Abs(x.Min - row.Min), Math.Abs(x.Max - row.Max)) <= Math.Max(0.05, 0.1 * (row.Max - row.Min)) &&
                (x.Low == null) == (row.Low == null) && (x.Low == null || x.Low >= row.Low * 0.99 && x.High <= row.High * 1.01))
                rows[^1] = row with
                {
                    Last = x.Last, Min = Math.Min(row.Min, x.Min), Max = Math.Max(row.Max, x.Max),
                    Low = x.Low is { } low ? Math.Min(row.Low!.Value, low) : null, High = x.High is { } high ? Math.Max(row.High!.Value, high) : null,
                };
            else
                rows.Add(x);
        return rows;
    }
}

/// <summary>A recording the recorder keeps.</summary>
public sealed record TapeEntry(string Name, ulong Bytes, DateTimeOffset Written);

/// <summary>The recording the recorder makes now.</summary>
public sealed record TapeNow(string Name, double Seconds, ulong Bytes)
{
    public override string ToString() => $"{Name}, {Units.Si(Seconds, "s")}, {Bytes} bytes";
}

/// <summary>
/// An instrument behind a gateway with a recorder. Every method throws a ScopeException when no recorder answers, or
/// the recorder refuses.
/// </summary>
public interface IRecorder
{
    /// <summary>What is being recorded now; null: nothing.</summary>
    TapeNow? TapeNow();

    /// <summary>The recorder writes from now on, also after this program ends. No name: the date and the time.
    /// seconds: it stops by itself after them.</summary>
    TapeNow TapeStart(string? name = null, double? seconds = null);

    /// <summary>Ends the recording that runs; what it held, or null when none ran.</summary>
    TapeNow? TapeStop();

    /// <summary>The recordings kept, the newest first.</summary>
    TapeEntry[] Tapes();

    /// <summary>Copies a recording into the folder of captures under `save`; the path. Then it is a kept capture like any
    /// other.</summary>
    string TapeGet(string name, string save = "tape");

    /// <summary>A recording looked at: of captures - a row each; of a stream - its summary and shape. from, to: times from
    /// its start; cols: of the shape. It is kept as "tape" on the way.</summary>
    string TapeView(string name, double? from = null, double? to = null, int cols = 64, bool list = false);

    /// <summary>A recording as a workbook of Excel, ready to read, saved under `save`; the path. No name: the newest.</summary>
    string TapeXlsx(string? name = null, string? save = null, double? from = null, double? to = null);

    /// <summary>The query of Excel's Power Query that loads a recording as a binary table: of equal parts of its time, or
    /// its samples. No name: of the newest recording, whichever it is when Excel asks.</summary>
    string TapeExcel(string? name = null, bool samples = false, double? from = null, double? to = null, int rows = 1000);
}

public static class Tapes
{
    public const string Usage = "tp | ts [name | name=] [seconds=] [rate=] | tx | tv <name> [from= to= cols= list=on] | tt <name> [save=] | tw [name] [save=] [from= to=] | tq [name] [samples] [from= to= rows= save=]";

    /// <summary>The command `tape`.</summary>
    internal static void Run(IRecorder recorder, Scope scope, IReadOnlyList<string> words, Func<string, string?> take)
    {
        var verb = words.Count > 0 ? words[0].ToLowerInvariant() : "list";
        var name = take("name") ?? (words.Count > 1 ? string.Join(' ', words.Skip(1)) : null);
        switch (verb)
        {
            case "list":
            {
                var kept = recorder.Tapes();
                var now = recorder.TapeNow();
                Console.WriteLine(now != null ? $"recording now: {now.Name}, {Units.Si(now.Seconds, "s")}, {now.Bytes} bytes" : "no recording runs");
                foreach (var t in kept)
                    Console.WriteLine($"  {t.Name}  {t.Bytes} bytes, last written {t.Written.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
                if (kept.Length == 0)
                    Console.WriteLine("no recordings are kept");
                return;
            }
            case "start":
            {
                var seconds = take("seconds") is { } s ? Units.Parse(s, 's', "seconds") : (double?)null;
                // the whole signal: the stream is started first, the recorder takes what runs
                if (take("rate") is { } rate && !scope.Command("stream", [rate], new Dictionary<string, string>()))
                    throw new ScopeException("this instrument has no stream", "ts records its captures");
                var made = recorder.TapeStart(name, seconds);
                Console.WriteLine($"recording: {made.Name}" + (seconds is { } n ? $", it stops after {Units.Si(Math.Ceiling(n), "s")}" : "") +
                                  ". The recorder goes on after this program ends; tx ends it");
                return;
            }
            case "stop":
            {
                if (recorder.TapeStop() is not { } ended)
                    Console.WriteLine("no recording runs");
                else
                    Console.WriteLine($"ended: {ended.Name}, {Units.Si(ended.Seconds, "s")}, {ended.Bytes} bytes; tt {Quoted(ended.Name)}");
                return;
            }
            case "view":
            {
                var wanted = name ?? (recorder.Tapes() is [var newest, ..] ? newest.Name : throw new ScopeException("no recordings are kept", "ts"));
                double? Time(string key) => take(key) is { } t ? Units.Parse(t, 's', key) : null;
                var cols = take("cols") is { } n ? (int)Units.Parse(n, 'n', "cols") : 64;
                Console.WriteLine(recorder.TapeView(wanted, Time("from"), Time("to"), cols, take("list") is "on" or "1"));
                return;
            }
            case "get":
            {
                var wanted = name ?? (recorder.Tapes() is [var newest, ..] ? newest.Name : throw new ScopeException("no recordings are kept", "ts"));
                var save = take("save") ?? "tape";
                var path = recorder.TapeGet(wanted, save);
                var whole = scope.LoadHistory(save);
                Console.WriteLine($"kept: {save} ( {path} ); rec={save} reads all of it: m, wv, f, ua, vb, ck, tr, hi" +
                                  (whole.Parts.Count > 1 || whole.Overlapping > 0 ? $"; name={save} reads its last capture alone" : ""));
                Console.WriteLine(whole);
                return;
            }
            case "xlsx":
            {
                double? Time(string key) => take(key) is { } t ? Units.Parse(t, 's', key) : null;
                Console.WriteLine($"kept: {recorder.TapeXlsx(name, take("save"), Time("from"), Time("to"))}");
                return;
            }
            case "excel":
            {
                var samples = words.Count > 1 && words[^1].Equals("samples", StringComparison.OrdinalIgnoreCase);
                var wanted = string.Join(' ', words.Skip(1).Take(words.Count - 1 - (samples ? 1 : 0)));
                double? Time(string key) => take(key) is { } t ? Units.Parse(t, 's', key) : null;
                var rows = take("rows") is { } n ? (int)Units.Parse(n, 'n', "rows") : 1000;
                var query = recorder.TapeExcel(wanted.Length > 0 ? wanted : null, samples, Time("from"), Time("to"), rows);
                // the query is for the person's Excel: it goes to a file, not through the one who asks
                var file = Path.GetFullPath(take("save") ?? Path.Combine(Scope.Folder, (wanted.Length > 0 ? wanted : "recording") + ".pq"));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, query);
                Console.WriteLine($"Excel query: {file} ( the person's steps: h excel )");
                return;
            }
            default:
                throw new ScopeException($"tp {verb}: no such thing", Usage);
        }
    }

    static string Quoted(string name) => name.Contains(' ') ? $"\"{name}\"" : name;
}
