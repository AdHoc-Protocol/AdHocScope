// A capture from a table of numbers: another scope, a logic analyzer, a simulation. Every analysis command takes it.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace AdHocScope;

public static class Csv
{
    /// <summary>A capture as the table Read takes: t in seconds from the trigger, the inputs in volts, then the logic lines.</summary>
    public static void Write(string path, Capture c)
    {
        using var writing = c.Count > 100_000 ? Busy.Step($"writing {c.Count} rows") : null;
        Busy.Writing(path, () =>
        {
        using var file = new StreamWriter(path);
        file.WriteLine(string.Join(',', new[] { "t" }.Concat(c.Channels.Select(ch => ch.Name)).Concat(c.Logic != null ? Enumerable.Range(0, c.LogicLines).Select(n => "d" + n) : [])));
        var row = new StringBuilder();
        for (var i = 0; i < c.Count; i++)
        {
            row.Clear().Append(c.Time(i).ToString("G10", CultureInfo.InvariantCulture));
            foreach (var channel in c.Channels)
                row.Append(',').Append(channel.Volts[i].ToString("G6", CultureInfo.InvariantCulture));
            for (var line = 0; c.Logic != null && line < c.LogicLines; line++)
                row.Append(',').Append(c.Logic[i] >> line & 1);
            file.WriteLine(row);
            if ((i & 4095) == 0 && i > 0)
            {
                Busy.Halt();
                if (writing != null)
                    Busy.Done((double)i / c.Count);
            }
        }
        });
    }

    static readonly ConditionalWeakTable<Capture, string> said = [];

    /// <summary>What reading a table found that its user has to know: columns that got other names, rows that were not
    /// read, a time column that is not even. null: nothing, or the capture is not of a table.</summary>
    public static string? About(Capture c) => said.TryGetValue(c, out var text) ? text : null;

    /// <summary>
    /// A header line with the names, then a row a sample. A column t / time / seconds gives the rate and the trigger
    /// ( t = 0 ); without it give fs=, samples a second. Columns d0 .. d15 are logic lines, the others inputs in volts:
    /// a column ch1 ( ch2 ... ) is that input, any other gets the lowest number that is free ( <see cref="About"/> names them ).
    /// The parsed samples of a large file are kept in the temporary folder: it is read as text once.
    /// </summary>
    public static Capture Read(string path, double? rate = null)
    {
        var file = Scope.Local(path);
        if (!File.Exists(file))
            throw new ScopeException($"no file {path}");
        var kept = Kept(new FileInfo(file), rate);
        if (kept != null && Recall(kept, out var note) is { } before)
            before.Name = Path.GetFileName(path);
        else
        {
            before = Parse(path, file, rate, out note);
            if (kept != null)
                Remember(kept, before, note);
        }
        if (note != null)
            said.AddOrUpdate(before, $"{Path.GetFileName(path)}: {note}");
        return before;
    }

    static Capture Parse(string path, string file, double? rate, out string? note)
    {
        var inv = CultureInfo.InvariantCulture;
        string[]? names = null;
        var headed = false;
        var separator = ',';
        var time = -1;
        List<double> times = [];
        List<float>[] columns = [];
        double[] row = [];
        int number = 0, dropped = 0, firstDropped = 0, back = 0, firstBack = 0;
        var commas = false;
        double previous = 0, least = double.MaxValue, most = 0;
        foreach (var line in File.ReadLines(file))
        {
            number++;
            if (line.Length == 0 || line[0] == '#')
                continue;
            if (names == null)
            {
                separator = line.Contains('\t') ? '\t' : line.Contains(';') ? ';' : ',';
                var first = line.Split(separator, StringSplitOptions.TrimEntries);
                headed = !first.All(f => double.TryParse(separator == ',' ? f : f.Replace(',', '.'), NumberStyles.Float, inv, out _));
                names = headed ? [.. first.Select(f => f.Trim('"').Trim().ToLowerInvariant())] : [.. first.Select((_, i) => $"ch{i + 1}")];
                time = Array.FindIndex(names, n => n is "t" or "s" || n.StartsWith("time") || n.StartsWith("second"));
                columns = [.. names.Select(_ => new List<float>())];
                row = new double[names.Length];
                if (headed)
                    continue;
            }

            var span = line.AsSpan();
            var cells = 0;
            foreach (var range in span.Split(separator))
            {
                if (cells == names.Length)
                    break;
                var cell = span[range].Trim();
                if (!double.TryParse(cell, NumberStyles.Float, inv, out row[cells]))
                {
                    // 0,5 where ; or a tab separates the columns: a decimal comma
                    if (separator == ',' || cell.IndexOf(',') < 0 || !double.TryParse(cell.ToString().Replace(',', '.'), NumberStyles.Float, inv, out row[cells]))
                        break;
                    commas = true;
                }
                cells++;
            }

            if (cells < names.Length)
            {
                if (dropped++ == 0)
                    firstDropped = number;
                continue;
            }

            if (time >= 0)
            {
                var t = row[time];
                if (times.Count > 0)
                {
                    var step = t - previous;
                    (least, most) = (Math.Min(least, step), Math.Max(most, step));
                    if (step < 0 && back++ == 0)
                        firstBack = number;
                }
                previous = t;
                times.Add(t);
            }
            for (var i = 0; i < columns.Length; i++)
                if (i != time)
                    columns[i].Add((float)row[i]);
        }

        var count = names == null ? 0 : time >= 0 ? times.Count : columns[0].Count;
        if (names == null || count < 2)
            throw new ScopeException($"{path}: no table of numbers" + (dropped > 0 ? $" ( line {firstDropped} is not {names!.Length} numbers separated by '{(separator == '\t' ? "tab" : separator.ToString())}' )" : ""),
                "a header line with the names of the columns, then a row a sample");

        var found = new List<string>();
        if (dropped > 0)
            found.Add($"{dropped} row{(dropped > 1 ? "s" : "")} not read ( {(dropped > 1 ? "the first is " : "")}line {firstDropped}: not {names.Length} numbers ): the samples after {(dropped > 1 ? "them" : "it")} stand earlier than they were");
        if (commas)
            found.Add("decimal commas read as points");

        var trigger = 0;
        if (time >= 0 && rate == null)
        {
            var whole = times[^1] - times[0];
            if (!(whole > 0))
                throw new ScopeException($"{path}: the time column does not grow", "give fs=");
            // the difference of two decimal times is a hair off a round rate
            rate = double.Parse(((count - 1) / whole).ToString("G9", inv), inv);
            trigger = (int)Math.Round(-times[0] * rate.Value);
            if (back > 0)
                found.Add($"TIME GOES BACK at line {firstBack}{(back > 1 ? $" and {back - 1} more" : "")}: the samples are taken in the order of the rows, times and frequencies are not to be trusted");
            else
            {
                // every sample against its place at the mean rate: rounding of the written times moves it by less than a step
                double mean = whole / (count - 1), worst = 0;
                for (var i = 0; i < count; i++)
                    worst = Math.Max(worst, Math.Abs(times[i] - times[0] - i * mean));
                if (worst > 1.5 * mean)
                    found.Add($"UNEVEN time column ( steps {Units.Si(least, "s", 3)} .. {Units.Si(most, "s", 3)} ): the rate taken is the mean, times and frequencies are not to be trusted");
            }
        }

        var c = new Capture
        {
            Rate = rate ?? throw new ScopeException($"{path}: no time column", "give fs=, samples a second"),
            TriggerIndex = trigger, Triggered = true, Name = Path.GetFileName(path),
        };

        // ch1 is ch1 whatever stands before it
        var channel = new int[names.Length]; // 0: not an input
        var lines = 0;
        var taken = new HashSet<int>();
        var others = new List<int>();
        for (var i = 0; i < names.Length; i++)
        {
            if (i == time)
                continue;
            if (Numbered(names[i], "d") is { } bit and < 16)
            {
                c.Logic ??= new ushort[count];
                lines = Math.Max(lines, bit + 1);
                var column = columns[i];
                for (var k = 0; k < count; k++)
                    if (column[k] > 0.5f)
                        c.Logic[k] |= (ushort)(1 << bit);
            }
            else if (Numbered(names[i], "ch") is { } n and >= 1 and <= 64 && taken.Add(n))
                channel[i] = n;
            else
                others.Add(i);
        }

        var named = taken.Count;
        var free = 1;
        foreach (var i in others)
        {
            while (taken.Contains(free))
                free++;
            taken.Add(free);
            channel[i] = free;
        }

        foreach (var i in Enumerable.Range(0, names.Length).Where(i => channel[i] > 0).OrderBy(i => channel[i]))
        {
            c.Channels.Add(new Channel($"ch{channel[i]}", [.. columns[i]], -1e9, 1e9));
            columns[i] = [];
        }
        c.LogicLines = Math.Max(lines, 8);

        // one column of any name beside the time is ch1 without a word; several, or a mix, are told
        if (headed && others.Count > 0 && (named > 0 || others.Count > 1))
            found.Add(string.Join(", ", others.OrderBy(i => channel[i]).Take(8).Select(i => $"ch{channel[i]} = column {names[i]}")));
        if (c.Channels.Count > 0 && !taken.Contains(1))
            found.Add($"no ch1 in this table, its inputs: {string.Join(' ', c.Channels.Select(ch => ch.Name))}");

        note = found.Count > 0 ? string.Join("; ", found) : null;
        return c;
    }

    static int? Numbered(string name, string prefix) =>
        name.Length > prefix.Length && name.StartsWith(prefix, StringComparison.Ordinal) && name.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0 &&
        int.TryParse(name.AsSpan(prefix.Length), out var n) ? n : null;

    // ---- a large table is parsed once: its samples are kept beside no file of the user, in the temporary folder

    const long Large = 2 << 20; // bytes of text: under this it is read in a moment
    const int Held = 6; // files kept

    static string Store => Path.Combine(Path.GetTempPath(), "adhocscope-csv");

    // the key holds the time and size of the file: a file written again is read again
    static string? Kept(FileInfo file, double? rate) => file.Length < Large ? null :
        Path.Combine(Store, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"1|{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{rate?.ToString("R", CultureInfo.InvariantCulture)}")), 0, 16));

    static Capture? Recall(string at, out string? note)
    {
        note = null;
        try
        {
            if (!File.Exists(at + ".smp"))
                return null;
            var c = FullRecord.Load(at + ".smp");
            if (c != null && File.Exists(at + ".txt"))
                note = File.ReadAllText(at + ".txt");
            return c;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            return null; // a broken or half written one: the table is read again
        }
    }

    static void Remember(string at, Capture c, string? note)
    {
        try
        {
            Directory.CreateDirectory(Store);
            if (note != null)
                File.WriteAllText(at + ".txt", note);
            var part = $"{at}.{Environment.ProcessId}.{Environment.CurrentManagedThreadId}.part";
            FullRecord.Write(part, c);
            File.Move(part, at + ".smp", true);
            foreach (var old in new DirectoryInfo(Store).GetFiles("*.smp").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Held))
            {
                File.Delete(Path.ChangeExtension(old.FullName, ".txt"));
                old.Delete();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a cache only: without it the table is parsed again
        }
    }
}
