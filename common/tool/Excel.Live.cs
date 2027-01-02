// The instrument now, for a spreadsheet: the tables of it ( Live.cs gathers what they are made of ), their bytes, the
// query of Power Query that loads them, and the workbook with that query inside. A table says by itself what its columns
// are called and what they hold, so one query reads them all, whatever the instrument.
//
// The bytes: u8 columns; of each u8 kind ( 0 number, 1 date, 2 text ), u8 length and the name in UTF-8; then row after
// row: a number or a date is a float64 little endian ( NaN - none, date 0 - none ), a text is u16 length and UTF-8.

using System.Text;
using AdHocScope;

namespace AdHocScope.Files;

internal static partial class Excel
{
    internal enum Holds : byte { Number, Date, Text }

    /// <summary>A column of a table. Width and Format are the workbook's, the rest goes to the query.</summary>
    internal sealed class Field
    {
        public required string Name;
        public Holds Holds;
        public double[] Numbers = [];
        public string[] Texts = [];
        public string Format = "General";
        public double Width = 17;
        public int Count => Holds == Holds.Text ? Texts.Length : Numbers.Length;
    }

    static Field Numbers(string name, double[] values, string format = "0.000", double width = 17) =>
        new() { Name = name, Numbers = values, Format = format, Width = width };

    static Field Dates(string name, double[] days) => new() { Name = name, Holds = Holds.Date, Numbers = days, Format = "date" };
    static Field Texts(string name, params string[] texts) => new() { Name = name, Holds = Holds.Text, Texts = texts };

    // ------------------------------------------------------------------------------------------- what an input is

    /// <summary>What every input of a capture was, the samples that did not come left out.</summary>
    public static Gauge[] Gauges(Capture c)
    {
        var made = new Gauge[c.Channels.Count];
        var runs = new List<(int From, int To)>();
        var at = 0;
        foreach (var (gap, count) in c.Gaps.OrderBy(g => g.From))
        {
            if (gap > at)
                runs.Add((at, gap));
            at = Math.Max(at, gap + count);
        }

        if (at < c.Count)
            runs.Add((at, c.Count));

        for (var n = 0; n < made.Length; n++)
        {
            var v = c.Channels[n].Volts;
            var s = new Stats();
            foreach (var (from, to) in runs)
                for (var i = from; i < to; i++)
                {
                    double value = v[i];
                    if (!double.IsFinite(value))
                        continue;
                    s.Min = Math.Min(s.Min, value);
                    s.Max = Math.Max(s.Max, value);
                    s.Sum += value;
                    s.Squares += value * value;
                    s.Seen++;
                }

            var swing = s.Max - s.Min;
            if (swing > 0.05) // below that it is the noise of a steady voltage
                foreach (var (from, to) in runs)
                {
                    var edges = new Edges();
                    var (low, high) = (s.Min + 0.4 * swing, s.Min + 0.6 * swing);
                    if (c.Pairs) // the lowest and the highest of an instant: an edge in one pair would count twice
                        for (var i = from / 2; i < to / 2; i++)
                            edges.See(i, (v[2 * i] + v[2 * i + 1]) / 2, low, high, s);
                    else
                        for (var i = from; i < to; i++)
                            edges.See(i, v[i], low, high, s);
                    edges.Close(c.Pairs ? c.Rate / 2 : c.Rate, s);
                }

            made[n] = s.Seen == 0 ? new(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN)
                : new(s.Min, s.Max, s.Mean, s.Rms, s.Hz ?? double.NaN, s.Duty ?? double.NaN);
        }

        return made;
    }

    // ------------------------------------------------------------------------------------------- the tables

    /// <summary>The unit of the time of a capture that long: as the query names it, and how many make a second.</summary>
    static (string Said, string Shown, double Scale) TimeUnit(string? said, double span) =>
        (said ?? (span < 2e-6 ? "ns" : span < 2e-3 ? "us" : span < 2 ? "ms" : "s")) switch
        {
            "ns" => ("ns", "ns", 1e9),
            "us" => ("us", "µs", 1e6),
            "ms" => ("ms", "ms", 1e3),
            _ => ("s", "s", 1),
        };

    /// <summary>The samples of a capture that are shown: all of them; of a stream the last 20 ms, or `rows` of them if
    /// that is longer.</summary>
    static int Kept(Capture c, int rows) => c.Lost == null ? c.Count : (int)Math.Min(c.Count, Math.Max(rows, c.Rate / 50));

    /// <summary>The capture in at most `rows` rows: of more samples the lowest and the highest of each group. The time is
    /// from the trigger; of a stream, from the end.</summary>
    public static List<Field> SignalTable(Capture c, int rows, string? unit, string[] inputs, int lines)
    {
        var stream = c.Lost != null;
        var window = Kept(c, rows);
        var begin = c.Count - window;
        var zero = stream ? c.Count - 1 : c.TriggerIndex;
        var (_, shown, scale) = TimeUnit(unit, window / c.Rate);
        var group = window <= rows ? 1 : (int)((window * 2L + rows - 1) / rows);
        var points = 0;
        for (var a = 0; a < window; a += group)
            points += Math.Min(group, window - a) > 1 && group > 1 ? 2 : 1;

        var time = new double[points];
        var volts = inputs.Select(_ => new double[points]).ToArray();
        var drawn = inputs.Select(name => c.Channels.Find(ch => ch.Name == name)?.Volts).ToArray();
        var bits = Enumerable.Range(0, lines).Select(_ => new double[points]).ToArray();
        var at = 0;
        for (var a = begin; a < c.Count; a += group)
        {
            var b = Math.Min(c.Count, a + group);
            var halves = b - a > 1 && group > 1 ? 2 : 1;
            for (var half = 0; half < halves; half++, at++)
            {
                time[at] = Math.Round(((half == 0 ? a : (a + b) / 2) - zero) / c.Rate * scale, 9);
                for (var n = 0; n < drawn.Length; n++)
                {
                    var value = float.NaN;
                    if (drawn[n] is { } v)
                        for (var i = a; i < b; i++)
                            value = float.IsNaN(value) ? v[i] : half == 0 ? Math.Min(value, v[i]) : Math.Max(value, v[i]);
                    volts[n][at] = Math.Round((double)value, 6);
                }

                if (lines == 0)
                    continue;
                int all = 0xFFFF, any = 0;
                if (c.Logic is { } logic)
                    for (var i = a; i < b; i++)
                    {
                        all &= logic[i];
                        any |= logic[i];
                    }

                for (var n = 0; n < lines; n++)
                    bits[n][at] = c.Logic == null ? double.NaN : (half == 0 && halves == 2 ? all : any) >> n & 1;
            }
        }

        return
        [
            Numbers("time " + shown, time, "0.000"),
            .. inputs.Select((name, n) => Numbers(name + " V", volts[n])),
            .. Enumerable.Range(0, lines).Select(n => Numbers("d" + n, bits[n], "0", 7)),
            // the lines one above another, for their chart
            .. Enumerable.Range(0, lines).Select(n => Numbers("line d" + n, [.. bits[n].Select(v => (lines - 1 - n) * 1.5 + v)], "0.0", 9)),
        ];
    }

    static int Input(Shot shot, string name) => Array.IndexOf(shot.Inputs, name);

    /// <summary>The history in at most `rows` rows: of more seconds, each row is of several of them.</summary>
    public static List<Field> TrendTable(Shot shot, int rows, string[] inputs)
    {
        var history = shot.History;
        var group = Math.Max(1, (history.Length + rows - 1) / Math.Max(1, rows));
        var count = (history.Length + group - 1) / group;
        var time = new double[count];
        var values = inputs.Select(_ => Enumerable.Range(0, 5).Select(_ => new double[count]).ToArray()).ToArray();
        for (var row = 0; row < count; row++)
        {
            var from = row * group;
            var length = Math.Min(group, history.Length - from);
            time[row] = history[from].Day;
            for (var n = 0; n < inputs.Length; n++)
            {
                var g = Over(new ArraySegment<Second>(history, from, length), Input(shot, inputs[n]));
                (values[n][0][row], values[n][1][row], values[n][2][row], values[n][3][row], values[n][4][row]) =
                    (Math.Round(g.Min, 6), Math.Round(g.Max, 6), Math.Round(g.Mean, 6), Math.Round(g.Rms, 6), Math.Round(g.Hz, 3));
            }
        }

        return
        [
            Dates("time", time),
            .. inputs.SelectMany((name, n) => new[]
            {
                Numbers(name + " lowest V", values[n][0]), Numbers(name + " highest V", values[n][1]), Numbers(name + " mean V", values[n][2]),
                Numbers(name + " RMS V", values[n][3]), Numbers(name + " Hz", values[n][4], "#,##0.###"),
            }),
        ];
    }

    /// <summary>Several seconds as one.</summary>
    static Gauge Over(IReadOnlyList<Second> seconds, int input)
    {
        double min = double.PositiveInfinity, max = double.NegativeInfinity, mean = 0, squares = 0, hz = 0, duty = 0;
        int count = 0, beats = 0;
        for (var i = 0; input >= 0 && i < seconds.Count; i++)
        {
            var g = seconds[i].Inputs[input];
            if (double.IsNaN(g.Min))
                continue;
            count++;
            min = Math.Min(min, g.Min);
            max = Math.Max(max, g.Max);
            mean += g.Mean;
            squares += g.Rms * g.Rms;
            if (double.IsNaN(g.Hz))
                continue;
            beats++;
            hz += g.Hz;
            duty += g.Duty;
        }

        return count == 0 ? new(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN)
            : new(min, max, mean / count, Math.Sqrt(squares / count), beats > 0 ? hz / beats : double.NaN, beats > 0 ? duty / beats : double.NaN);
    }

    /// <summary>A row an input: of the capture, or of the whole history.</summary>
    public static List<Field> InputsTable(Shot shot, bool trend, string[] inputs)
    {
        var now = trend || shot.Capture == null ? [] : Gauges(shot.Capture);
        var gauges = inputs.Select(name =>
        {
            if (trend)
                return Over(shot.History, Input(shot, name));
            var at = shot.Capture?.Channels.FindIndex(ch => ch.Name == name) ?? -1;
            return at >= 0 ? now[at] : new(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN);
        }).ToArray();
        double[] Of(Func<Gauge, double> what, int digits = 4) => [.. gauges.Select(g => Math.Round(what(g), digits))];
        return
        [
            Texts("INPUT", [.. inputs.Select(name => "● " + name)]),
            Numbers("LOWEST V", Of(g => g.Min)), Numbers("HIGHEST V", Of(g => g.Max)), Numbers("MEAN V", Of(g => g.Mean)),
            Numbers("RMS V", Of(g => g.Rms)), Numbers("PEAK TO PEAK V", Of(g => g.Max - g.Min)),
            Numbers("FREQUENCY Hz", Of(g => g.Hz, 3), "#,##0.###"), Numbers("DUTY", Of(g => g.Duty), "0.0%"),
        ];
    }

    /// <summary>A row a setting, as the instrument says them.</summary>
    public static List<Field> SettingsTable(Shot shot)
    {
        var pairs = Pairs(shot.Settings.Split(['\n', '·'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (pairs.Count == 0)
            pairs.Add(("Settings", "the instrument does not say them"));
        return [Texts("SETTING", [.. pairs.Select(p => p.Name)]), Texts("VALUE", [.. pairs.Select(p => p.Value)])];
    }

    /// <summary>One row: what gave the data, and when.</summary>
    public static List<Field> AboutTable(Shot shot, bool trend)
    {
        var c = shot.Capture!;
        var source = shot.Stream ? "stream" : c.Triggered ? "triggered" : "not triggered";
        return
        [
            Texts("INSTRUMENT", shot.Instrument),
            Dates("UPDATED", [shot.Day]),
            trend ? Dates("GATHERING SINCE", [shot.History.Length > 0 ? shot.History[0].Day : shot.Day]) : Texts("SOURCE", source),
            Texts("SAMPLE RATE", Units.Si(c.Pairs ? c.Rate / 2 : c.Rate, "S/s", 3)),
            trend ? Numbers("SECONDS KEPT", [shot.History.Length], "#,##0") : Texts("TIME SPAN", Units.Si(c.Seconds, "s", 3)),
            trend ? Texts("SOURCE", source) : Numbers("SAMPLES", [c.Count], "#,##0"),
        ];
    }

    public static byte[] Binary(List<Field> table)
    {
        var bytes = new MemoryStream();
        var output = new BinaryWriter(bytes, Encoding.UTF8); // little endian, as the query reads
        output.Write((byte)table.Count);
        foreach (var field in table)
        {
            output.Write((byte)field.Holds);
            var name = Encoding.UTF8.GetBytes(field.Name);
            output.Write((byte)name.Length);
            output.Write(name);
        }

        var rows = table[0].Count;
        for (var row = 0; row < rows; row++)
            foreach (var field in table)
                if (field.Holds == Holds.Text)
                {
                    var text = Encoding.UTF8.GetBytes(field.Texts[row]);
                    output.Write((ushort)Math.Min(text.Length, ushort.MaxValue));
                    output.Write(text, 0, Math.Min(text.Length, ushort.MaxValue));
                }
                else
                    output.Write(field.Numbers[row]);

        return bytes.ToArray();
    }

    // ------------------------------------------------------------------------------------------- the query

    /// <summary>The query of Power Query that loads a table of those bytes.</summary>
    public static string LiveQuery(string url) =>
        $$"""
          let
              bytes = Binary.Buffer(Web.Contents("{{url}}")),
              short = BinaryFormat.ByteOrder(BinaryFormat.UnsignedInteger16, ByteOrder.LittleEndian),
              number = BinaryFormat.ByteOrder(BinaryFormat.Double, ByteOrder.LittleEndian),
              head = BinaryFormat.Record([
                  columns = BinaryFormat.List(BinaryFormat.Record([kind = BinaryFormat.Byte, name = BinaryFormat.Text(BinaryFormat.Byte, TextEncoding.Utf8)]), BinaryFormat.Byte),
                  rows = BinaryFormat.Binary()
              ])(bytes),
              names = List.Transform(head[columns], each [name]),
              text = BinaryFormat.Choice(short, (length) => BinaryFormat.Text(length, TextEncoding.Utf8)),
              formats = List.Transform(head[columns], each if [kind] = 2 then text else number),
              records = BinaryFormat.List(BinaryFormat.Record(Record.FromList(formats, names)))(head[rows]),
              table = Table.FromRecords(records, names),
              typed = Table.TransformColumns(table, List.Transform(head[columns], (c) =>
                  if c[kind] = 0 then {c[name], each if Number.IsNaN(_) then null else _, type nullable number}
                  else if c[kind] = 1 then {c[name], each if _ = 0 then null else DateTime.From(_), type nullable datetime}
                  else {c[name], each _, type text}))
          in
              typed

          """.ReplaceLineEndings("\n");

    // ------------------------------------------------------------------------------------------- the workbook

    /// <summary>The workbook one opens to see the instrument: what it shows now is in it, and its queries load it again
    /// every `every` minutes and as it opens. address: of the recorder, with the / at its end.</summary>
    public static void LiveBook(Stream to, Shot shot, bool trend, int rows, int every, string address, string? date, string? hours)
    {
        var capture = shot.Capture!;
        var (day, clock) = Clock(date, hours);
        clock = clock.Replace(".000", "");
        var what = trend ? "trend" : "signal";
        var names = shot.Inputs;
        var lines = !trend && capture.Logic != null ? Math.Min(capture.LogicLines, 16) : 0;
        var unit = TimeUnit(null, Kept(capture, rows) / capture.Rate).Said;
        var listed = "inputs=" + string.Join(',', names.Select(Uri.EscapeDataString)) + $"&every={every}";
        var main = trend ? TrendTable(shot, rows, names) : SignalTable(capture, rows, unit, names, lines);
        var about = AboutTable(shot, trend);
        var inputs = InputsTable(shot, trend, names);
        var mainName = trend ? "Trend" : "Signal";

        var book = new Workbook { Title = $"AdHocScope: {shot.Instrument}, live {what}" };
        int title = book.Style(new Look(22, true, White, Night, Indent: 1)), band = book.Style(new Look(Fill: Night));
        var subtitle = book.Style(new Look(10, false, 0xCBD5E1, Night, Indent: 1));
        var hint = book.Style(new Look(9, false, 0xB6C2D6, Night, Indent: 1));
        var cardHead = book.Style(new Look(8, true, Grey, Pale, Align: "center"));
        var section = book.Style(new Look(12, true, Night, Under: Accent));
        var head = book.Style(new Look(9, true, White, Night, Align: "center"));
        string Written(Field f) => f.Format == "date" ? $"{day} {clock}" : f.Format;

        // ---------------------------------------------------------------- the data: the first sheet of the queries to be fetched
        var overview = book.Add("Live");
        var data = book.Add("Data");

        var columns = main.Select(f => f.Name).ToArray();
        var count = Math.Max(1, main[0].Count); // a history with no row yet: one empty
        var styles = main.Select(f => book.Style(new Look(Color: f.Name.StartsWith("line ", StringComparison.Ordinal) ? Grey : Ink, Format: Written(f)))).ToArray();
        data.Frozen = 1;
        data.Tab = 0x64748B;
        for (var i = 0; i < main.Count; i++)
            data.Widths.Add((i, main[i].Holds == Holds.Date ? 22 : main[i].Width));
        data.Queries.Add(new(mainName, LiveQuery($"{address}{(trend ? 't' : 'g')}?rows={rows}&{listed}" + (trend ? "" : $"&unit={unit}&lines={lines}")),
            0, 1, columns, count, "TableStyleMedium2", true, every, [.. main.Select(Written)]));
        data.Fill = cells =>
        {
            cells.Row(1, 20);
            foreach (var column in columns)
                cells.Text(column, head);
            for (var row = 0; row < count; row++)
            {
                cells.Row(row + 2);
                for (var i = 0; i < main.Count; i++)
                    cells.Value(row >= main[i].Count || main[i].Holds == Holds.Date && main[i].Numbers[row] == 0 ? double.NaN : main[i].Numbers[row], styles[i]);
            }
        };

        // ---------------------------------------------------------------- the overview
        const int aboutAt = 6, inputsAt = 10; // the rows of the headings of the two tables
        var chartsAt = inputsAt + Math.Max(1, names.Length) + 2;
        overview.Grid = false;
        overview.Tab = Accent;
        overview.Widths.Add((0, 2));
        overview.Widths.Add((1, 30));
        for (var i = 2; i <= 8; i++)
            overview.Widths.Add((i, i <= 3 ? 26 : 19));
        overview.Merged.AddRange(["B2:I2", "B3:I3", "B4:I4"]);
        overview.Queries.Add(new("About", LiveQuery($"{address}a?what={what}&every={every}"),
            1, aboutAt, [.. about.Select(f => f.Name)], 1, "TableStyleLight1", false, every));
        overview.Queries.Add(new("Inputs", LiveQuery($"{address}u?what={what}&{listed}"),
            1, inputsAt, [.. inputs.Select(f => f.Name)], Math.Max(1, names.Length), "TableStyleLight1", false, every));

        var card = about.Select(f => book.Style(new Look(f.Holds == Holds.Date ? 12 : 14, true, Night, Pale, f.Format == "General" ? null : Written(f), "center"))).ToArray();
        var figure = inputs.Select(f => book.Style(new Look(11, false, Ink, Format: f.Format == "General" ? null : f.Format, Align: "center"))).ToArray();
        var pens = names.Select((_, n) => book.Style(new Look(11, true, Pens[n % Pens.Length], Night, Indent: 1))).ToArray();
        overview.Fill = cells =>
        {
            void Band(int row, double height, string text, int style)
            {
                cells.Row(row, height);
                cells.Text(text, style, 1);
                for (var i = 2; i <= 8; i++)
                    cells.Blank(band, i);
            }

            Band(2, 40, $"{shot.Instrument} — live {what}", title);
            Band(3, 20, $"Excel asks the gateway again every {every} min while this file is open, and as it opens · at once: Data → Refresh All ( Ctrl+Alt+F5 )", subtitle);
            Band(4, 18, "The first time: press “Enable Content” on the yellow bar. The gateway must run on this computer. Excel refreshes not oftener than once a minute.", hint);

            cells.Row(aboutAt, 18);
            for (var i = 0; i < about.Count; i++)
                cells.Text(about[i].Name, cardHead, 1 + i);
            cells.Row(aboutAt + 1, 34);
            for (var i = 0; i < about.Count; i++)
                if (about[i].Holds == Holds.Text)
                    cells.Text(about[i].Texts[0], card[i], 1 + i);
                else
                    cells.Value(about[i].Numbers[0], card[i], 1 + i);

            cells.Row(inputsAt - 1, 24);
            cells.Text(trend ? "Inputs, over the history kept" : "Inputs, in the last capture", section, 1);
            for (var i = 2; i <= 8; i++)
                cells.Blank(section, i);
            cells.Row(inputsAt, 20);
            for (var i = 0; i < inputs.Count; i++)
                cells.Text(inputs[i].Name, head, 1 + i);
            for (var row = 0; row < names.Length; row++)
            {
                cells.Row(inputsAt + 1 + row, 20);
                cells.Text(inputs[0].Texts[row], pens[row], 1);
                for (var i = 1; i < inputs.Count; i++)
                    cells.Value(inputs[i].Numbers[row], figure[i], 1 + i);
            }
        };

        // ---------------------------------------------------------------- the charts, on the columns of the data
        Trace Drawn(string legend, int x, int y, uint color, double wide = 1.25) =>
            new(legend, Workbook.Ref(data.Name, x, 2, count + 1), Workbook.Ref(data.Name, y, 2, count + 1), color, wide,
                $"'{data.Name}'!${Workbook.Letters(y)}$1"); // the legend is the heading of the column

        if (names.Length > 0 && trend)
        {
            var volts = new List<Trace>();
            var beats = new List<Trace>();
            for (var n = 0; n < names.Length; n++)
            {
                var pen = Pens[n % Pens.Length];
                volts.Add(Drawn($"{names[n]} mean", 0, 3 + 5 * n, pen, 2));
                volts.Add(Drawn($"{names[n]} highest", 0, 2 + 5 * n, pen, 0.75));
                volts.Add(Drawn($"{names[n]} lowest", 0, 1 + 5 * n, pen, 0.75));
                beats.Add(Drawn($"{names[n]} Hz", 0, 5 + 5 * n, pen, 1.5));
            }

            overview.Charts.Add(new Chart("Voltage over time: mean, highest and lowest of each second", "time", "volts",
                volts, 1, chartsAt - 1, 9, chartsAt + 21, XFormat: clock));
            overview.Charts.Add(new Chart("Frequency over time", "time", "Hz", beats, 1, chartsAt + 22, 9, chartsAt + 38, XFormat: clock));
        }
        else if (names.Length > 0)
        {
            var shown = TimeUnit(unit, 0).Shown;
            var from = capture.Lost != null ? "from the newest sample" : "from the trigger";
            overview.Charts.Add(new Chart("Signal", $"time {from}, {shown}", "volts",
                [.. names.Select((n, i) => Drawn(n, 0, 1 + i, Pens[i % Pens.Length], 1.5))], 1, chartsAt - 1, 9, chartsAt + 23));
        }

        if (lines > 0)
        {
            var at = names.Length > 0 ? chartsAt + 24 : chartsAt - 1;
            overview.Charts.Add(new Chart("Logic lines", $"time, {TimeUnit(unit, 0).Shown}", "",
                [.. Enumerable.Range(0, lines).Select(n => Drawn($"d{n}", 0, 1 + names.Length + lines + n, Pens[n % Pens.Length], 1.5))],
                1, at, 9, at + Math.Max(12, 2 * lines + 6), YLabels: false));
        }

        // ---------------------------------------------------------------- the settings, a sheet of their own
        var said = SettingsTable(shot);
        var told = said[0].Count;
        var key = book.Style(new Look(10, false, Grey, Indent: 1));
        var value = book.Style(new Look(10, false, Ink, Indent: 1));
        var page = book.Add("Settings");
        page.Grid = false;
        page.Widths.AddRange([(0, 2), (1, 30), (2, 90)]);
        page.Queries.Add(new("Settings", LiveQuery($"{address}k?what={what}&every={every}"),
            1, 2, [.. said.Select(f => f.Name)], told, "TableStyleLight1", false, every));
        page.Fill = cells =>
        {
            cells.Row(1, 8);
            cells.Row(2, 20);
            cells.Text(said[0].Name, head, 1);
            cells.Text(said[1].Name, head, 2);
            for (var row = 0; row < told; row++)
            {
                cells.Row(row + 3, 18);
                cells.Text(said[0].Texts[row], key, 1);
                cells.Text(said[1].Texts[row], value, 2);
            }
        };

        book.Save(to);
    }
}
