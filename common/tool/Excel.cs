// A recording for a spreadsheet, without text between: Excel's Power Query loads a table of float64 as it is, so there
// is no decimal point to agree on and no column to guess. The recorder gives the query itself ( /q/<name> ):
// in Excel choose Data, Get Data, Blank Query, Advanced Editor and paste it; Refresh loads the data again.
//   summary   equal parts of the time: what each input was in them ( a long recording in one sheet )
//   samples   every sample of a window of time, as many as a sheet takes

using System.Globalization;
using System.Text;
using AdHocScope;

namespace AdHocScope.Files;

internal static partial class Excel
{
    public const int Sheet = 1_048_575; // the rows of a sheet under the heading

    /// <summary>A recording on one time line: its captures one after another at the clock of their marks, or its
    /// stream.</summary>
    sealed class Line
    {
        public List<(double At, Capture C)> Parts = [];
        public ulong StartMs; // the clock at second 0; 0 - the file says none
        public string[] Inputs = [];
        public int Lines;
        public double Seconds;
    }

    static Line Read(string path)
    {
        var history = Recordings.Read(path);
        return new Line
        {
            Parts = [.. history.Parts.Select(p => (p.At, p.Capture))],
            StartMs = history.StartMs, Inputs = history.Inputs, Lines = history.LogicLines, Seconds = history.Seconds,
        };
    }

    /// <summary>The samples of a part that are in the window and came ( not held over a gap of a stream ).</summary>
    static IEnumerable<(int Index, double Time)> Window((double At, Capture C) part, double from, double to)
    {
        var (at, c) = part;
        var first = (int)Math.Clamp(Math.Ceiling((from - at) * c.Rate - 1e-6), 0, c.Count);
        var last = (int)Math.Clamp(Math.Ceiling((to - at) * c.Rate - 1e-6), 0, c.Count);
        var gap = 0;
        for (var i = first; i < last; i++)
        {
            while (c.Gaps is { } gaps && gap < gaps.Count && gaps[gap].From + gaps[gap].Count <= i)
                gap++;
            if (c.Gaps is { } held && gap < held.Count && held[gap].From <= i)
                continue;
            yield return (i, at + i / c.Rate);
        }
    }

    static (double From, double To) Ends(Line line, double? from, double? to)
    {
        var f = Math.Max(0, from ?? 0);
        var t = Math.Min(line.Seconds, to ?? line.Seconds);
        if (t <= f)
            throw new ScopeException("nothing between from and to", $"the recording is {Units.Si(line.Seconds, "s", 3)} long");
        return (f, t);
    }

    static string[] SampleColumns(Line line) =>
        ["seconds", .. line.Inputs.Select(n => n + " V"), .. Enumerable.Range(0, line.Lines).Select(n => "d" + n)];

    static string[] SummaryColumns(Line line) =>
        ["date", "seconds", .. line.Inputs.SelectMany(n => new[] { n + " min", n + " max", n + " mean", n + " rms" }),
         .. Enumerable.Range(0, line.Lines).Select(n => $"d{n} high"), "samples", "lost"];

    /// <summary>seconds, the volts of the inputs, the lines: 8 bytes a number.</summary>
    public static byte[] Samples(string path, double? from, double? to)
    {
        var line = Read(path);
        var (f, t) = Ends(line, from, to);
        var bytes = new MemoryStream();
        var output = new BinaryWriter(bytes); // little endian, as the query reads
        var rows = 0;
        foreach (var part in line.Parts)
        {
            var volts = line.Inputs.Select(name => part.C.Channels.Find(ch => ch.Name == name)?.Volts).ToArray();
            foreach (var (i, time) in Window(part, f, t))
            {
                if (rows++ == Sheet)
                    return bytes.ToArray();
                output.Write(time);
                foreach (var v in volts)
                    output.Write(v == null ? double.NaN : v[i]);
                for (var n = 0; n < line.Lines; n++)
                    output.Write(part.C.Logic == null ? double.NaN : part.C.Logic[i] >> n & 1);
            }
        }

        return bytes.ToArray();
    }

    /// <summary>A row a part of the time: date, seconds, min, max, mean, rms of each input, the share of the time each
    /// line was high, samples, lost. A part with nothing in it has no row.</summary>
    public static byte[] Summary(string path, double? from, double? to, int rows)
    {
        var line = Read(path);
        var (f, t) = Ends(line, from, to);
        rows = Math.Clamp(rows, 1, Sheet);
        var width = (t - f) / rows;
        var inputs = line.Inputs.Length;
        var min = new double[rows * inputs];
        var max = new double[rows * inputs];
        var sum = new double[rows * inputs];
        var squares = new double[rows * inputs];
        var seen = new long[rows * inputs];
        var high = new long[rows * line.Lines];
        var states = new long[rows];
        var samples = new long[rows];
        var lost = new double[rows];
        Array.Fill(min, double.PositiveInfinity);
        Array.Fill(max, double.NegativeInfinity);
        int Row(double time) => Math.Clamp((int)((time - f) / width), 0, rows - 1);

        foreach (var part in line.Parts)
        {
            var volts = line.Inputs.Select(name => part.C.Channels.Find(ch => ch.Name == name)?.Volts).ToArray();
            foreach (var (i, time) in Window(part, f, t))
            {
                var row = Row(time);
                samples[row]++;
                for (var n = 0; n < inputs; n++)
                {
                    if (volts[n] is not { } v)
                        continue;
                    var at = row * inputs + n;
                    double value = v[i];
                    min[at] = Math.Min(min[at], value);
                    max[at] = Math.Max(max[at], value);
                    sum[at] += value;
                    squares[at] += value * value;
                    seen[at]++;
                }

                if (part.C.Logic is not { } logic)
                    continue;
                states[row]++;
                for (var n = 0; n < line.Lines; n++)
                    high[row * line.Lines + n] += logic[i] >> n & 1;
            }

            foreach (var (first, count) in part.C.Gaps ?? [])
            {
                var time = part.At + first / part.C.Rate;
                if (time >= f && time < t)
                    lost[Row(time)] += count;
            }
        }

        var bytes = new MemoryStream();
        var output = new BinaryWriter(bytes);
        for (var row = 0; row < rows; row++)
        {
            if (samples[row] == 0 && lost[row] == 0)
                continue;
            var seconds = f + row * width;
            // the date as Excel counts it: days since 1899-12-30, the time of this computer; 0 - the file does not say
            output.Write(line.StartMs == 0 ? 0 : DateTimeOffset.FromUnixTimeMilliseconds((long)(line.StartMs + seconds * 1000)).LocalDateTime.ToOADate());
            output.Write(seconds);
            for (var n = 0; n < inputs; n++)
            {
                var at = row * inputs + n;
                var has = seen[at] > 0;
                output.Write(has ? min[at] : double.NaN);
                output.Write(has ? max[at] : double.NaN);
                output.Write(has ? sum[at] / seen[at] : double.NaN);
                output.Write(has ? Math.Sqrt(squares[at] / seen[at]) : double.NaN);
            }

            for (var n = 0; n < line.Lines; n++)
                output.Write(states[row] > 0 ? (double)high[row * line.Lines + n] / states[row] : double.NaN);
            output.Write((double)samples[row]);
            output.Write(lost[row]);
        }

        return bytes.ToArray();
    }

    /// <summary>The query of Power Query. recorder: its address; of: what goes behind /o or /f - "/name", or nothing for
    /// the newest recording.</summary>
    public static string Query(string path, string recorder, string of, bool samples, double? from, double? to, int rows)
    {
        var line = Read(path);
        var columns = samples ? SampleColumns(line) : SummaryColumns(line);
        var ask = new List<string>();
        if (from is { } f)
            ask.Add("from=" + f.ToString(CultureInfo.InvariantCulture));
        if (to is { } t)
            ask.Add("to=" + t.ToString(CultureInfo.InvariantCulture));
        if (!samples)
            ask.Add("rows=" + Math.Clamp(rows, 1, Sheet));
        var url = $"{recorder}/{(samples ? "f" : "o")}{of}{(ask.Count > 0 ? "?" + string.Join('&', ask) : "")}";

        var types = new StringBuilder();
        foreach (var column in columns)
            types.Append(types.Length > 0 ? ",\n        " : "").Append(column == "date"
                ? """{"date", each if _ = 0 then null else DateTime.From(_), type nullable datetime}"""
                : $$"""{"{{column}}", each if Number.IsNaN(_) then null else _, type nullable number}""");

        return $$"""
                 let
                     bytes = Binary.Buffer(Web.Contents("{{url}}")),
                     number = BinaryFormat.ByteOrder(BinaryFormat.Double, ByteOrder.LittleEndian),
                     records = BinaryFormat.List(BinaryFormat.List(number, {{columns.Length}}))(bytes),
                     table = Table.FromRows(records, {{{string.Join(", ", columns.Select(c => $"\"{c}\""))}}}),
                     typed = Table.TransformColumns(table, {
                         {{types}}
                     })
                 in
                     typed

                 """.ReplaceLineEndings("\n");
    }
}
