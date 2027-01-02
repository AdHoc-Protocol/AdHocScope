// A recording as a workbook of its own, ready to read: an overview ( what was recorded and when, the inputs, the signal
// drawn, the settings of the instrument ), the parts of the time, and every sample. Nothing is left to the reader to set
// up, and no spreadsheet program takes part in making it.

using System.Globalization;
using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope.Files;

internal static partial class Excel
{
    /// <summary>Note.by of the lines that say how the instrument was set when its recording began.</summary>
    public const string SettingsNote = "settings";

    const uint Night = 0x0F172A, Ink = 0x1F2937, Grey = 0x6B7280, Pale = 0xF1F5F9, Accent = 0x2563EB, White = 0xFFFFFF, Red = 0xDC2626;
    static readonly uint[] Pens = [0xFFD21F, 0x3DE0E8, 0xFF7AD9, 0x6EE76E, 0xFF9D2E, 0x8FA8FF, 0xFF6B6B, 0xE3E7EE];
    const int Shown = 3000; // points of a line of the chart of the signal

    /// <summary>What is known of one input, over the whole recording.</summary>
    sealed class Stats
    {
        public double Min = double.PositiveInfinity, Max = double.NegativeInfinity, Sum, Squares;
        public long Seen, High, Between;
        public double Periods; // seconds between the first and the last rising crossing of the parts
        public long Cycles, Changes;
        public double Mean => Sum / Seen;
        public double Rms => Math.Sqrt(Squares / Seen);
        public double? Hz => Cycles > 0 ? Cycles / Periods : null;
        public double? Duty => Between > 0 ? (double)High / Between : null;
    }

    /// <summary>The rising crossings of one part: from below `low` to above `high`.</summary>
    struct Edges
    {
        bool? up;
        int first, last, count, highs, highsAtLast;

        public void See(int i, double v, double low, double high, Stats to)
        {
            if (v > high && up != true)
            {
                if (up == false)
                {
                    if (count++ == 0)
                        (first, highs) = (i, 0);
                    (last, highsAtLast) = (i, highs);
                }

                up = true;
            }
            else if (v < low && up != false)
                up = false;

            if (up == true)
                highs++;
        }

        public readonly void Close(double rate, Stats to)
        {
            if (count < 2)
                return;
            to.Cycles += count - 1;
            to.Periods += (last - first) / rate;
            to.High += highsAtLast;
            to.Between += last - first;
        }

        public readonly int Period => count < 2 ? 0 : (last - first) / (count - 1);
    }

    static (Stats[] Inputs, Stats[] Lines, long Samples, long Lost) Measure(Line line)
    {
        var inputs = line.Inputs.Select(_ => new Stats()).ToArray();
        var lines = Enumerable.Range(0, line.Lines).Select(_ => new Stats()).ToArray();
        long samples = 0, lost = 0;
        foreach (var part in line.Parts)
        {
            var c = part.C;
            var volts = line.Inputs.Select(name => c.Channels.Find(ch => ch.Name == name)?.Volts).ToArray();
            foreach (var (i, _) in Window(part, double.NegativeInfinity, double.PositiveInfinity))
            {
                samples++;
                for (var n = 0; n < volts.Length; n++)
                {
                    if (volts[n] is not { } v)
                        continue;
                    var s = inputs[n];
                    double value = v[i];
                    s.Min = Math.Min(s.Min, value);
                    s.Max = Math.Max(s.Max, value);
                    s.Sum += value;
                    s.Squares += value * value;
                    s.Seen++;
                }
            }

            foreach (var (_, count) in c.Gaps)
                lost += count;
        }

        // the crossings need the range first: of the whole recording, so the parts agree
        foreach (var part in line.Parts)
        {
            var c = part.C;
            var edges = new Edges[inputs.Length];
            var logic = new Edges[lines.Length];
            var volts = line.Inputs.Select(name => c.Channels.Find(ch => ch.Name == name)?.Volts).ToArray();
            int previous = -1;
            foreach (var (i, _) in Window(part, double.NegativeInfinity, double.PositiveInfinity))
            {
                for (var n = 0; n < volts.Length; n++)
                {
                    var s = inputs[n];
                    var swing = s.Max - s.Min;
                    if (volts[n] is { } v && swing > 0.05) // below that it is the noise of a steady voltage
                        edges[n].See(i, v[i], s.Min + 0.4 * swing, s.Min + 0.6 * swing, s);
                }

                if (c.Logic is not { } words)
                    continue;
                for (var n = 0; n < lines.Length; n++)
                {
                    var bit = words[i] >> n & 1;
                    logic[n].See(i, bit, 0.25, 0.75, lines[n]);
                    lines[n].Sum += bit;
                    lines[n].Seen++;
                    if (previous >= 0 && (previous >> n & 1) != bit)
                        lines[n].Changes++;
                }

                previous = words[i];
            }

            for (var n = 0; n < inputs.Length; n++)
                edges[n].Close(c.Rate, inputs[n]);
            for (var n = 0; n < lines.Length; n++)
                logic[n].Close(c.Rate, lines[n]);
        }

        return (inputs, lines, samples, lost);
    }

    // ------------------------------------------------------------------------------------------- numbers and their units

    /// <summary>A value and the number format that writes it with its unit. The cell holds the value in the unit itself
    /// ( V, Hz, s ), so that a column can be calculated with; only the format shows thousands as k, M, G. Below one, the
    /// unit stays and more decimals are shown.</summary>
    static (double Value, string Format) Scaled(double value, string unit)
    {
        if (!double.IsFinite(value))
            return (value, "General");
        var size = Math.Abs(value);
        var (commas, by, prefix) = size >= 1e9 ? (",,,", 1e-9, "G") : size >= 1e6 ? (",,", 1e-6, "M") : size >= 1e3 ? (",", 1e-3, "k") : ("", 1, "");
        if (size > 0 && size < 1e-3)
            return (value, $"0.00E+00\" {unit}\"");
        // decimals: as many as give three significant digits, at most what is there
        var made = Math.Round(size * by, size * by >= 1 || size == 0 ? 3 : 2 - (int)Math.Floor(Math.Log10(size * by)));
        var places = 0;
        while (places < 6 && Math.Abs(made - Math.Round(made, places)) > 1e-9)
            places++;
        return (value, $"#,##0{(places > 0 ? "." + new string('0', places) : "")}{commas}\" {prefix}{unit}\"");
    }

    /// <summary>How days and times of day are written: as the viewer that asks does, else as this computer does.</summary>
    static (string Date, string Time) Clock(string? date, string? hours)
    {
        var here = CultureInfo.CurrentCulture.DateTimeFormat;
        var computer = here.ShortDatePattern.ToLowerInvariant();
        var day = date switch
        {
            "ymd" => "yyyy-mm-dd",
            "dmy." => "dd.mm.yyyy",
            "dmy/" => "dd\\/mm\\/yyyy",
            "mdy/" => "mm\\/dd\\/yyyy",
            _ => computer.All(c => "dmy./- ".Contains(c)) ? computer : "yyyy-mm-dd",
        };
        var twelve = hours == "12" || hours != "24" && !here.LongTimePattern.Contains('H');
        return (day, twelve ? "h:mm:ss.000 AM/PM" : "hh:mm:ss.000");
    }

    /// <summary>A value with its unit for a title, the numbers written as this computer does.</summary>
    static string Told(double value, string unit)
    {
        if (!double.IsFinite(value))
            return value.ToString(CultureInfo.CurrentCulture);
        var size = Math.Abs(value);
        var (by, prefix) = size >= 1e9 ? (1e-9, "G") : size >= 1e6 ? (1e-6, "M") : size >= 1e3 ? (1e-3, "k") : size >= 1 || size == 0 ? (1, "")
            : size >= 1e-3 ? (1e3, "m") : size >= 1e-6 ? (1e6, "µ") : (1e9, "n");
        return (value * by).ToString("0.##", CultureInfo.CurrentCulture) + " " + prefix + unit;
    }

    /// <summary>A round distance between the marks of an axis of that length.</summary>
    static double Step(double span)
    {
        var rough = span / 8;
        var power = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var times = rough / power;
        return (times <= 1 ? 1 : times <= 2 ? 2 : times <= 5 ? 5 : 10) * power;
    }

    /// <summary>A chart between round marks that take in all it draws.</summary>
    static Chart Round(Chart chart)
    {
        double from = chart.XMin!.Value, to = chart.XMax!.Value, step = Step(to - from);
        return chart with { XMin = Math.Round(Math.Floor(from / step + 0.01) * step, 9), XMax = Math.Round(Math.Ceiling(to / step - 0.01) * step, 9), XStep = step };
    }

    static double Day(ulong ms) => DateTimeOffset.FromUnixTimeMilliseconds((long)ms).LocalDateTime.ToOADate();

    // ------------------------------------------------------------------------------------------- the settings

    static readonly Dictionary<string, string> Names = new()
    {
        ["mode"] = "Mode", ["acq"] = "Acquisition", ["rate"] = "Sample rate", ["len"] = "Record length", ["span"] = "Time span of a record",
        ["pre"] = "Before the trigger", ["trig"] = "Trigger", ["src"] = "Trigger source", ["edge"] = "Trigger edge",
        ["level"] = "Trigger level", ["hyst"] = "Trigger hysteresis", ["inputs"] = "Inputs", ["logic"] = "Logic lines",
        ["gain"] = "Gain", ["wires"] = "Wired pins", ["coupling"] = "Coupling", ["gen"] = "Generator", ["wave"] = "Wave generator",
        ["duty"] = "Generator duty", ["position"] = "Vertical position", ["ampl"] = "Generator amplitude", ["offset"] = "Generator offset", ["tdiv"] = "Time per division",
    };

    /// <summary>A setting of one input carries its number: range1 is the range of input 1.</summary>
    static string Friendly(string key)
    {
        var word = key.TrimEnd("0123456789".ToCharArray());
        var name = word switch { "range" => "Range", "coupling" => "Coupling", "probe" => "Probe", _ => null };
        return name != null && word.Length < key.Length ? $"{name}, input {key[word.Length..]}" : Names.GetValueOrDefault(key, key);
    }

    /// <summary>The settings as the instrument says them ( "acq=normal rate=1 MHz ...; gen off" ) as pairs.</summary>
    static List<(string Name, string Value)> Pairs(IEnumerable<string> lines)
    {
        var made = new List<(string, string)>();
        foreach (var part in lines.SelectMany(l => l.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries)))
        {
            string? key = null;
            var value = new System.Text.StringBuilder();
            var inside = 0; // of brackets: what is there belongs to the value
            void Done()
            {
                if (key != null)
                    if (value.Length > 0) // a word that only heads a group says nothing by itself
                    made.Add((Friendly(key.TrimEnd(':')), value.ToString()));
                value.Clear();
            }

            foreach (var word in part.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = word.IndexOf('=');
                if (at > 0 && inside == 0)
                {
                    Done();
                    key = word[..at];
                    value.Append(word[(at + 1)..]);
                }
                else if (key == null)
                    key = word;
                else
                    value.Append(value.Length > 0 ? " " : "").Append(word);
                inside += word.Count(c => c == '(') - word.Count(c => c == ')');
            }

            Done();
        }

        return made;
    }

    // ------------------------------------------------------------------------------------------- the workbook

    /// <summary>date: ymd, dmy., dmy/, mdy/; hours: 24, 12; null - as this computer writes them.</summary>
    public static void Book(Stream to, string path, string name, string? date = null, string? hours = null, double? from = null, double? end = null)
    {
        var line = Read(path);
        var (f, t) = Ends(line, from, end);
        CommonFile file;
        using (var source = File.OpenRead(path))
            file = CommonFile.Parse(source);
        var (day, clock) = Clock(date, hours);
        var instrument = file.Signature?.instrument is { Length: > 0 } said ? said : "an instrument";
        var (inputs, lines, samples, lost) = Measure(line);
        if (samples == 0)
            throw new ScopeException("no samples in the recording");
        var book = new Workbook { Title = $"AdHocScope: {name}" };

        // ---------------------------------------------------------------- the looks
        int title = book.Style(new Look(22, true, White, Night, Indent: 1)), band = book.Style(new Look(Fill: Night));
        var subtitle = book.Style(new Look(11, false, 0xCBD5E1, Night, Indent: 1));
        var label = book.Style(new Look(8, true, Grey, Pale, Align: "center"));
        var section = book.Style(new Look(12, true, Night, Under: Accent));
        var head = book.Style(new Look(9, true, White, Night, Align: "center"));
        var headLeft = book.Style(new Look(9, true, White, Night, Indent: 1));
        var key = book.Style(new Look(10, false, Grey, Indent: 1));
        var told = book.Style(new Look(10, false, Ink));
        var note = book.Style(new Look(9, false, Grey, Indent: 1));
        int Card((double Value, string Format) v, uint color = Night) => book.Style(new Look(16, true, color, Pale, v.Format, "center"));
        int Figure((double Value, string Format) v) => book.Style(new Look(10, false, Ink, Format: v.Format, Align: "center"));

        // ---------------------------------------------------------------- the signal to draw
        var first = line.Parts[0];
        var c = first.C;
        var rate = c.Rate;
        var probe = new Edges();
        var period = 0;
        for (var n = 0; n < line.Inputs.Length && period == 0; n++)
        {
            var volts = c.Channels.Find(ch => ch.Name == line.Inputs[n])?.Volts;
            var swing = inputs[n].Max - inputs[n].Min;
            if (volts == null || swing <= 0.05)
                continue;
            probe = new Edges();
            foreach (var (i, _) in Window(first, double.NegativeInfinity, double.PositiveInfinity))
                probe.See(i, volts[i], inputs[n].Min + 0.4 * swing, inputs[n].Min + 0.6 * swing, inputs[n]);
            period = probe.Period;
        }

        for (var n = 0; n < line.Lines && period == 0 && c.Logic != null; n++)
        {
            probe = new Edges();
            foreach (var (i, _) in Window(first, double.NegativeInfinity, double.PositiveInfinity))
                probe.See(i, c.Logic[i] >> n & 1, 0.25, 0.75, lines[n]);
            period = probe.Period;
        }

        // five periods around the trigger where the signal repeats, else the whole capture: a single event is seen
        var window = period > 0 ? Math.Min(c.Count, Math.Max(200, 5 * period)) : c.Count;
        var begin = Math.Clamp(c.TriggerIndex - window / 2, 0, c.Count - window);
        var span = window / rate;
        var (scale, unit) = span < 2e-6 ? (1e9, "ns") : span < 2e-3 ? (1e6, "µs") : span < 2 ? (1e3, "ms") : (1.0, "s");
        double At(int i) => Math.Round((i - c.TriggerIndex) / rate * scale, 6);

        var columns = new List<(string Name, double[] Values)>();
        var group = window <= Shown ? 1 : (window * 2 + Shown - 1) / Shown;
        var shapeTimes = new List<double>();
        var shapes = line.Inputs.Select(_ => new List<double>()).ToArray();
        var drawn = line.Inputs.Select(n => c.Channels.Find(ch => ch.Name == n)?.Volts).ToArray();
        for (var a = begin; a < begin + window; a += group)
        {
            var b = Math.Min(begin + window, a + group);
            for (var half = 0; half < (b - a > 1 ? 2 : 1); half++)
            {
                shapeTimes.Add(At(half == 0 ? a : (a + b) / 2));
                for (var n = 0; n < drawn.Length; n++)
                {
                    var value = double.NaN;
                    if (drawn[n] is { } v)
                        for (var i = a; i < b; i++)
                            value = double.IsNaN(value) ? v[i] : half == 0 ? Math.Min(value, v[i]) : Math.Max(value, v[i]);
                    shapes[n].Add(Math.Round(value, 6));
                }
            }
        }

        columns.Add(($"time {unit}", [.. shapeTimes]));
        columns.AddRange(line.Inputs.Select((n, i) => (n, shapes[i].ToArray())));

        // the logic lines, one above another, as steps: two points at every change
        var drawnLines = c.Logic != null ? Math.Min(line.Lines, 16) : 0;
        var stepColumn = columns.Count;
        var stepsEnd = 0.0;
        if (drawnLines > 0)
        {
            var x = new List<double>();
            var y = Enumerable.Range(0, drawnLines).Select(_ => new List<double>()).ToArray();
            var words = c.Logic!;
            var mask = (1 << drawnLines) - 1;
            void Put(int i, int word)
            {
                x.Add(At(i));
                for (var n = 0; n < drawnLines; n++)
                    y[n].Add((drawnLines - 1 - n) * 1.5 + (word >> n & 1));
            }

            Put(begin, words[begin]);
            var last = begin + window - 1;
            for (var i = begin + 1; i <= last; i++)
                if (((words[i] ^ words[i - 1]) & mask) != 0)
                {
                    Put(i, words[i - 1]);
                    Put(i, words[i]);
                    if (x.Count >= 20_000) // a line that busy is drawn as far as a chart takes it
                        last = i;
                }

            Put(last, words[last]);
            stepsEnd = At(last);
            columns.Add(($"lines {unit}", [.. x]));
            columns.AddRange(y.Select((v, n) => ($"d{n}", v.ToArray())));
        }

        // the whole recording, when the signal above shows only a piece of it
        var parts = Math.Min(600, Math.Max(1, (int)Math.Min(samples, 600)));
        var whole = line.Parts.Count > 1 || window < c.Count * 0.8;
        var envelopeColumn = columns.Count;
        var (longScale, longUnit) = t - f < 2e-3 ? (1e6, "µs") : t - f < 2 ? (1e3, "ms") : (1.0, "s");
        var summary = Summary(path, f, t, parts);
        var width = SummaryColumns(line).Length;
        var rowsOfSummary = summary.Length / 8 / width;
        double Cell(int row, int column) => BitConverter.ToDouble(summary, (row * width + column) * 8);
        if (whole && line.Inputs.Length > 0)
        {
            columns.Add(($"seconds {longUnit}", [.. Enumerable.Range(0, rowsOfSummary).Select(r => Math.Round(Cell(r, 1) * longScale, 6))]));
            for (var n = 0; n < line.Inputs.Length; n++)
            {
                columns.Add(($"{line.Inputs[n]} min", [.. Enumerable.Range(0, rowsOfSummary).Select(r => Cell(r, 2 + n * 4))]));
                columns.Add(($"{line.Inputs[n]} max", [.. Enumerable.Range(0, rowsOfSummary).Select(r => Cell(r, 3 + n * 4))]));
            }
        }

        const string data = "Chart data";
        Trace Drawn(string what, int x, int y, uint color, double wide = 1.25) =>
            new(what, Workbook.Ref(data, x, 2, columns[x].Values.Length + 1), Workbook.Ref(data, y, 2, columns[y].Values.Length + 1), color, wide);

        // ---------------------------------------------------------------- the overview
        var measured = line.Inputs.Length;
        var settings = Pairs(file.Notes.Where(n => n.By == SettingsNote).Select(n => n.Text));
        var others = file.Notes.Where(n => n.By != SettingsNote).ToList();
        var about = new List<(string Name, string Value)> { ("Instrument", instrument) };
        if (file.Signature?.firmware is { Length: > 0 } firmware)
            about.Add(("Firmware", firmware));
        if (file.Passport?.serial is { Length: > 0 } serial)
            about.Add(("Serial number", serial));
        if (line.StartMs != 0)
            about.Add(("Started", DateTimeOffset.FromUnixTimeMilliseconds((long)line.StartMs).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture)));
        about.Add(("File", $"{name}.adh, data format {file.Signature?.format}"));
        if (file.Signature?.viewer is { Length: > 0 } viewer)
            about.Add(("Written by", viewer));
        if (settings.Count == 0)
            about.Add(("Settings", "the file does not say how the instrument was set"));
        var overview = book.Add("Overview");
        overview.Grid = false;
        overview.Tab = Accent;
        overview.Widths.Add((0, 2));
        for (var i = 1; i <= 12; i++)
            overview.Widths.Add((i, 13.5));
        overview.Merged.AddRange(["B2:M2", "B3:M3"]);
        foreach (var letter in new[] { "B", "D", "F", "H", "J", "L" })
        {
            var next = (char)(letter[0] + 1);
            overview.Merged.Add($"{letter}5:{next}5");
            overview.Merged.Add($"{letter}6:{next}6");
        }

        // the rows below the cards: where each block begins ( numbers of rows, from 1 )
        var inputsAt = 8;
        var linesAt = inputsAt + (measured > 0 ? measured + 3 : 0);
        var signalAt = linesAt + (line.Lines > 0 ? line.Lines + 3 : 0);
        var logicAt = signalAt + (measured > 0 ? 23 : 0);
        var logicRows = drawnLines > 0 ? Math.Max(12, 2 * drawnLines + 6) : 0;
        var wholeAt = logicAt + (logicRows > 0 ? logicRows + 1 : 0);
        var settingsAt = wholeAt + (whole && measured > 0 ? 19 : 0);
        var notesAt = settingsAt + (settings.Count > 0 ? settings.Count + 3 : 0);
        var recordingAt = notesAt + (others.Count > 0 ? others.Count + 3 : 0);

        if (measured > 0)
            overview.Charts.Add(Round(new Chart(window < c.Count ? $"Signal: {Told(span, "s")} around the trigger" : $"Signal: the whole {(line.Parts.Count > 1 ? "first " : "")}capture, {Told(span, "s")}", $"time from the trigger, {unit}", "volts",
                [.. line.Inputs.Select((n, i) => Drawn(n, 0, 1 + i, Pens[i % Pens.Length], 1.5))],
                1, signalAt - 1, 13, signalAt + 21, At(begin), At(begin + window - 1))));
        if (drawnLines > 0)
            overview.Charts.Add(Round(new Chart("Logic lines", $"time from the trigger, {unit}", "",
                [.. Enumerable.Range(0, drawnLines).Select(n => Drawn($"d{n}", stepColumn, stepColumn + 1 + n, Pens[n % Pens.Length], 1.5))],
                1, logicAt - 1, 13, logicAt - 1 + logicRows, At(begin), stepsEnd, YLabels: false)));
        if (whole && measured > 0)
        {
            var traces = new List<Trace>();
            for (var n = 0; n < measured; n++)
            {
                traces.Add(Drawn($"{line.Inputs[n]} highest", envelopeColumn, envelopeColumn + 2 + 2 * n, Pens[n % Pens.Length], 1));
                traces.Add(Drawn($"{line.Inputs[n]} lowest", envelopeColumn, envelopeColumn + 1 + 2 * n, Pens[n % Pens.Length], 1));
            }

            overview.Charts.Add(Round(new Chart($"Whole recording: {Told(t - f, "s")}, lowest and highest", $"time of the recording, {longUnit}", "volts",
                traces, 1, wholeAt - 1, 13, wholeAt + 17, Math.Round(f * longScale, 6), Math.Round(t * longScale, 6))));
        }

        overview.Fill = cells =>
        {
            void Band(int row, double height, string text, int style)
            {
                cells.Row(row, height);
                cells.Text(text, style, 1);
                for (var i = 2; i <= 12; i++)
                    cells.Blank(band, i);
            }

            var started = line.StartMs != 0 ? DateTimeOffset.FromUnixTimeMilliseconds((long)line.StartMs).LocalDateTime : (DateTime?)null;
            Band(2, 40, instrument, title);
            Band(3, 22, $"Recording “{name}”" + (started != null ? "" : " · the file has no clock") +
                        $" · {line.Parts.Count} {(line.Parts.Count == 1 ? "capture" : "captures")} · AdHocScope", subtitle);

            var length = Scaled(line.Seconds, "s");
            var frequency = Scaled(rate, "S/s");
            var shown = Scaled(c.Count / rate, "s");
            var cards = new (string Label, double Value, int Style)[]
            {
                ("RECORDED ON", line.StartMs == 0 ? double.NaN : Day(line.StartMs), book.Style(new Look(14, true, Night, Pale, $"{day} {clock.Replace(".000", "")}", "center"))),
                ("DURATION", length.Value, Card(length)),
                ("SAMPLE RATE", frequency.Value, Card(frequency)),
                ("TIME SPAN OF A CAPTURE", shown.Value, Card(shown)),
                ("SAMPLES", samples, Card((samples, "#,##0"))),
                ("LOST SAMPLES", lost, Card((lost, "#,##0"), lost > 0 ? Red : 0x16A34A)),
            };
            cells.Row(5, 18);
            for (var i = 0; i < cards.Length; i++)
            {
                cells.Text(cards[i].Label, label, 1 + 2 * i);
                cells.Blank(label, 2 + 2 * i);
            }

            cells.Row(6, 34);
            for (var i = 0; i < cards.Length; i++)
            {
                cells.Value(cards[i].Value, cards[i].Style, 1 + 2 * i);
                cells.Blank(cards[i].Style, 2 + 2 * i);
            }

            void Header(int row, params string[] names)
            {
                cells.Row(row, 20);
                for (var i = 0; i < names.Length; i++)
                    cells.Text(names[i], i == 0 ? headLeft : head, 1 + i);
            }

            void Section(int row, string text)
            {
                cells.Row(row, 24);
                cells.Text(text, section, 1);
                for (var i = 2; i <= 12; i++)
                    cells.Blank(section, i);
            }

            if (measured > 0)
            {
                Section(inputsAt, "Inputs, over the whole recording");
                Header(inputsAt + 1, "Input", "Lowest", "Highest", "Mean", "RMS", "Peak to peak", "Frequency", "Duty");
                for (var n = 0; n < measured; n++)
                {
                    var s = inputs[n];
                    cells.Row(inputsAt + 2 + n, 19);
                    cells.Text($"● {line.Inputs[n]}", book.Style(new Look(11, true, Pens[n % Pens.Length], Night, Indent: 1)), 1);
                    foreach (var value in new[] { s.Min, s.Max, s.Mean, s.Rms, s.Max - s.Min })
                    {
                        var volts = Scaled(value, "V");
                        cells.Value(volts.Value, Figure(volts));
                    }

                    var hz = s.Hz is { } found ? Scaled(found, "Hz") : (double.NaN, "General");
                    cells.Value(hz.Item1, Figure(hz));
                    cells.Value(s.Duty ?? double.NaN, Figure((0, "0.0%")));
                }
            }

            if (line.Lines > 0)
            {
                Section(linesAt, "Logic lines, over the whole recording");
                Header(linesAt + 1, "Line", "High", "Changes", "Frequency", "Duty");
                for (var n = 0; n < line.Lines; n++)
                {
                    var s = lines[n];
                    cells.Row(linesAt + 2 + n, 19);
                    cells.Text($"● d{n}", book.Style(new Look(11, true, Pens[n % Pens.Length], Night, Indent: 1)), 1);
                    cells.Value(s.Seen > 0 ? s.Mean : double.NaN, Figure((0, "0.0%")));
                    cells.Value(s.Changes, Figure((0, "#,##0")));
                    var hz = s.Hz is { } found ? Scaled(found, "Hz") : (double.NaN, "General");
                    cells.Value(hz.Item1, Figure(hz));
                    cells.Value(s.Duty ?? double.NaN, Figure((0, "0.0%")));
                }
            }

            void Pair(int row, string what, string value)
            {
                cells.Row(row, 18);
                cells.Text(what, key, 1);
                cells.Text(value, told, 3);
            }

            if (settings.Count > 0)
            {
                Section(settingsAt, "Settings of the instrument when the recording began");
                for (var i = 0; i < settings.Count; i++)
                    Pair(settingsAt + 1 + i, settings[i].Name, settings[i].Value);
            }

            if (others.Count > 0)
            {
                Section(notesAt, "Notes");
                for (var i = 0; i < others.Count; i++)
                    Pair(notesAt + 1 + i, others[i].By, others[i].Text);
            }

            Section(recordingAt, "Recording");
            for (var i = 0; i < about.Count; i++)
                Pair(recordingAt + 1 + i, about[i].Name, about[i].Value);
            cells.Row(recordingAt + 2 + about.Count);
            cells.Text("Every sample is on the sheet “Samples”, equal parts of the time on “Summary”.", note, 1);
        };

        // the merged cells of the pairs: the value goes to the right edge
        foreach (var at in Enumerable.Range(settingsAt + 1, settings.Count).Concat(Enumerable.Range(notesAt + 1, others.Count))
                     .Concat(Enumerable.Range(recordingAt + 1, about.Count)))
        {
            overview.Merged.Add($"B{at}:C{at}");
            overview.Merged.Add($"D{at}:M{at}");
        }

        overview.Merged.Add($"B{recordingAt + 2 + about.Count}:M{recordingAt + 2 + about.Count}");

        // ---------------------------------------------------------------- the parts of the time
        var names = SummaryColumns(line);
        var sheet = book.Add("Summary");
        sheet.Frozen = 1;
        sheet.Widths.Add((0, 24));
        for (var i = 1; i < names.Length; i++)
            sheet.Widths.Add((i, 13));
        sheet.Tables.Add(($"A1:{Workbook.Letters(names.Length - 1)}{rowsOfSummary + 1}", names, "TableStyleMedium2"));
        var when = book.Style(new Look(Format: $"{day} {clock}"));
        var seconds = book.Style(new Look(Format: "0.000000"));
        var volt = book.Style(new Look(Format: "0.0000"));
        var share = book.Style(new Look(Format: "0.0%"));
        var count = book.Style(new Look(Format: "#,##0"));
        sheet.Fill = cells =>
        {
            cells.Row(1, 20);
            foreach (var column in names)
                cells.Text(column, headLeft);
            var high = 2 + 4 * line.Inputs.Length;
            for (var row = 0; row < rowsOfSummary; row++)
            {
                cells.Row(row + 2);
                for (var i = 0; i < width; i++)
                {
                    var v = Cell(row, i);
                    cells.Value(i == 0 && v == 0 ? double.NaN : v, i == 0 ? when : i == 1 ? seconds : i < high ? volt : i < high + line.Lines ? share : count);
                }
            }
        };

        // ---------------------------------------------------------------- every sample, over as many sheets as it takes
        var several = line.Parts.Count > 1;
        string[] heads = [.. several ? new[] { "capture" } : [], .. SampleColumns(line)];
        var total = line.Parts.Sum(part => (long)Window(part, f, t).Count());
        const int perSheet = Workbook.Rows - 1;
        var digits = Math.Clamp((int)Math.Ceiling(Math.Log10(line.Parts.Max(p => p.C.Rate))) + 1, 3, 12);
        var stamp = book.Style(new Look(Format: "0." + new string('0', digits)));
        var all = line.Parts.SelectMany((part, k) => Window(part, f, t).Select(s => (Part: part, Capture: k + 1, s.Index, s.Time))).GetEnumerator();
        for (var n = 0; n * (long)perSheet < total; n++)
        {
            var here = (int)Math.Min(perSheet, total - n * (long)perSheet);
            var page = book.Add(n == 0 ? "Samples" : $"Samples {n + 1}");
            page.Frozen = 1;
            for (var i = 0; i < heads.Length; i++)
                page.Widths.Add((i, heads[i] == "seconds" ? 18 : 11));
            page.Tables.Add(($"A1:{Workbook.Letters(heads.Length - 1)}{here + 1}", heads, "TableStyleLight9"));
            page.Fill = cells =>
            {
                cells.Row(1, 20);
                foreach (var column in heads)
                    cells.Text(column, headLeft);
                (double At, Capture C) current = default;
                var volts = new float[]?[line.Inputs.Length];
                for (var row = 0; row < here && all.MoveNext(); row++)
                {
                    var (part, capture, i, time) = all.Current;
                    if (!ReferenceEquals(part.C, current.C))
                    {
                        current = part;
                        for (var k = 0; k < volts.Length; k++)
                            volts[k] = part.C.Channels.Find(ch => ch.Name == line.Inputs[k])?.Volts;
                    }

                    cells.Row(row + 2);
                    if (several)
                        cells.Value((double)capture);
                    cells.Value(Math.Round(time, 12), stamp);
                    foreach (var v in volts)
                        cells.Value(v == null ? float.NaN : v[i], volt);
                    for (var k = 0; k < line.Lines; k++)
                        cells.Value(part.C.Logic == null ? double.NaN : part.C.Logic[i] >> k & 1);
                }
            };
        }

        // ---------------------------------------------------------------- the points of the charts, out of sight
        var points = book.Add(data);
        points.Hidden = true;
        points.Fill = cells =>
        {
            cells.Row(1);
            foreach (var (what, _) in columns)
                cells.Text(what);
            var rows = columns.Max(column => column.Values.Length);
            for (var row = 0; row < rows; row++)
            {
                cells.Row(row + 2);
                foreach (var (_, values) in columns)
                    cells.Value(row < values.Length ? values[row] : double.NaN);
            }
        };

        book.Save(to);
    }
}
