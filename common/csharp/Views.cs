// What a person sees on the screen of the web page and a model can not: the cursors, the XY view and the picture of the
// screen - as commands, over any capture.

using System.IO.Compression;
using System.Text;

namespace AdHocScope;

internal static class Views
{
    /// <summary>divisions: of the screen of the instrument, across and up. window: of an input, its lowest line and division
    /// ( Scope.ScreenOf ); null: the inputs have no windows, or there is no instrument.</summary>
    public static string Run(string command, IReadOnlyList<string> words, Func<string, string?> take, Func<Capture> of, (int Across, int Up) divisions,
        Func<Channel, (double Bottom, double Step)?>? window) => command switch
    {
        "cursor" => Cursor(words, of()),
        "xy" => Xy(words, take, of()),
        _ => Screenshot(words, take, of, divisions, window),
    };

    // ------------------------------------------------------------------------------------------- the cursors

    /// <summary>A place of a capture: a time from the trigger ( 1.2ms, 0 ) or a sample number ( #250; a number other than
    /// 0 without a unit too ). null: not a place.</summary>
    static int? Place(Capture c, string text)
    {
        var numbered = text.StartsWith('#');
        if (numbered)
            text = text[1..];
        else if (text.EndsWith('s') || double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var zero) && zero == 0)
        {
            var at = (int)Math.Round(c.Sample(Units.Parse(text, 's', "a time")));
            if (at < 0 || at >= c.Count)
                throw new ScopeException($"t={(text.EndsWith('s') ? text : "0")} is not in the capture", Span(c));
            return at;
        }

        if (!int.TryParse(text, out var n))
            return numbered ? throw new ScopeException($"not a sample number: #{text}", "#250") : null;
        return n >= 0 && n < c.Count ? n : throw new ScopeException($"no sample {n}", Span(c));
    }

    static string Span(Capture c) => $"it is t={Units.Si(c.Time(0), "s", 4)}..{Units.Si(c.Time(c.Count - 1), "s", 4)}, {c.Count} samples";

    static List<string> All(Capture c) =>
        [.. c.Channels.Select(ch => ch.Name), .. Enumerable.Range(0, c.Logic != null ? c.LogicLines : 0).Select(n => "d" + n)];

    static string Cursor(IReadOnlyList<string> words, Capture c)
    {
        var places = new List<int>();
        var sources = new List<string>();
        foreach (var word in words)
            if (sources.Count == 0 && places.Count < 2 && Place(c, word) is { } at)
                places.Add(at);
            else
                sources.Add(word.ToLowerInvariant());
        if (places.Count == 0)
            throw new ScopeException("cu: give a place or two", "cu 0 1.5ms ch1 ( times from the trigger, 0 is the trigger; #250 is sample 250 ); " + Span(c));
        if (sources.Count == 0)
            sources = All(c);

        var (a, b) = (places[0], places[^1]);
        var text = new StringBuilder($"cursor: t1={Units.Si(c.Time(a), "s", 5)}");
        if (places.Count == 2)
        {
            var span = c.Time(b) - c.Time(a);
            text.Append($"  t2={Units.Si(c.Time(b), "s", 5)}  dt={Units.Si(span, "s", 5)}");
            if (span != 0)
                text.Append($"  1/dt={Units.Si(1 / Math.Abs(span), "Hz", 5)}");
        }

        foreach (var source in sources)
        {
            var v = c[source];
            text.Append($"\n{source}: at t1 {Units.Volts(v[a])}");
            if (places.Count == 2)
            {
                var (from, to) = (Math.Min(a, b), Math.Max(a, b) + 1);
                double min = double.MaxValue, max = double.MinValue, sum = 0;
                for (var i = from; i < to; i++)
                {
                    min = Math.Min(min, v[i]);
                    max = Math.Max(max, v[i]);
                    sum += v[i];
                }

                text.Append($", at t2 {Units.Volts(v[b])}, delta {Units.Volts(v[b] - v[a])}; between them min {Units.Volts(min)} max {Units.Volts(max)} avg {Units.Volts(sum / (to - from))}");
            }
        }

        return text.Append(c.Gaps.Count > 0 ? "\n" + c.GapsText() : "").ToString();
    }

    // ------------------------------------------------------------------------------------------- XY

    static string Xy(IReadOnlyList<string> words, Func<string, string?> take, Capture c)
    {
        var x = words.Count > 0 ? words[0].ToLowerInvariant() : c.Channels.Count > 0 ? c.Channels[0].Name : "d0";
        var y = words.Count > 1 ? words[1].ToLowerInvariant() : c.Channels.Count > 1 ? c.Channels[1].Name :
            throw new ScopeException("xy: give two sources", "xy ch1 ch2: ch2 against ch1");
        var points = Math.Clamp((int)(take("points") is { } t ? Units.Parse(t, 'n', "points") : 20), 2, 200);
        float[] vx = c[x], vy = c[y];
        var n = Math.Min(vx.Length, vy.Length);
        if (n < 2)
            throw new ScopeException("xy: nothing in this capture", "take a capture");

        double min = double.MaxValue, max = double.MinValue, sx = 0, sy = 0, sxx = 0, sxy = 0, syy = 0;
        for (var i = 0; i < n; i++)
        {
            (double a, double b) = (vx[i], vy[i]);
            min = Math.Min(min, a);
            max = Math.Max(max, a);
            (sx, sy, sxx, sxy, syy) = (sx + a, sy + b, sxx + a * a, sxy + a * b, syy + b * b);
        }

        var text = new StringBuilder($"xy: y={y} against x={x}, {n} samples");
        var (dx, dy) = (sxx - sx * sx / n, syy - sy * sy / n);
        if (dx > 0 && dy > 0)
        {
            var cross = sxy - sx * sy / n;
            var slope = cross / dx;
            text.Append($"\nstraight line through them: y = {Units.Fixed(slope, 4)}*x {((sy - slope * sx) / n < 0 ? "-" : "+")} {Units.Fixed(Math.Abs((sy - slope * sx) / n), 4)}, r2={Units.Fixed(cross * cross / (dx * dy), 4)}");
        }

        if (max <= min)
            return text.Append($"\nx does not change: {Units.Volts(min)}").ToString();

        // x in equal parts; of each what y was while x went up and while it went down: where they differ, the loop is open
        var width = (max - min) / points;
        var count = new int[points];
        var sum = new double[points];
        var low = Enumerable.Repeat(double.MaxValue, points).ToArray();
        var high = Enumerable.Repeat(double.MinValue, points).ToArray();
        var ways = new double[points, 2];
        var seen = new int[points, 2];
        var way = -1;
        var turned = vx[0]; // x has to move a hundredth of its range back before the way is taken to have changed
        for (var i = 0; i < n; i++)
        {
            var back = (max - min) / 100;
            if (vx[i] > turned + back) (way, turned) = (0, vx[i]);
            else if (vx[i] < turned - back) (way, turned) = (1, vx[i]);
            else if (way == 0) turned = Math.Max(turned, vx[i]);
            else if (way == 1) turned = Math.Min(turned, vx[i]);
            var k = Math.Min(points - 1, (int)((vx[i] - min) / width));
            count[k]++;
            sum[k] += vy[i];
            low[k] = Math.Min(low[k], vy[i]);
            high[k] = Math.Max(high[k], vy[i]);
            if (way >= 0)
            {
                ways[k, way] += vy[i];
                seen[k, way]++;
            }
        }

        text.Append("\nx | y mean min max | y while x rises, falls | samples");
        double open = 0, where = 0;
        for (var k = 0; k < points; k++)
        {
            if (count[k] == 0)
                continue;
            var at = min + (k + 0.5) * width;
            var up = seen[k, 0] > 0 ? ways[k, 0] / seen[k, 0] : double.NaN;
            var down = seen[k, 1] > 0 ? ways[k, 1] / seen[k, 1] : double.NaN;
            text.Append($"\n{Units.Volts(at)} | {Units.Volts(sum[k] / count[k])} {Units.Volts(low[k])} {Units.Volts(high[k])} | " +
                        $"{(double.IsNaN(up) ? "-" : Units.Volts(up))}, {(double.IsNaN(down) ? "-" : Units.Volts(down))} | {count[k]}");
            if (Math.Abs(up - down) > open)
                (open, where) = (Math.Abs(up - down), at);
        }

        if (open > 0)
            text.Append($"\nrising and falling differ most by {Units.Volts(open)} at x={Units.Volts(where)}");
        return text.ToString();
    }

    // ------------------------------------------------------------------------------------------- the picture

    // the picture, and within it the screen: beside it the volts of the grid, under it the times
    const int Width = 960, Height = 540, Margin = 76, Top = 10, PlotWidth = Width - 2 * Margin, PlotHeight = Height - Top - 30;

    static readonly (uint Color, string Name)[] Pens =
        [(0xFFD21F, "yellow"), (0x3DE0E8, "cyan"), (0xFF7AD9, "magenta"), (0x6EE76E, "green"), (0xFF9D2E, "orange"), (0x8FA8FF, "blue"), (0xFF6B6B, "red"), (0xE3E7EE, "white")];

    static uint Dim(uint color) => (color >> 2 & 0x3F3F3F) + 0x101828;

    /// <summary>The volts of the lowest line of the grid and of one division, in steps of 1, 2, 5.</summary>
    static (double Bottom, double Step) Scale(double min, double max, int rows)
    {
        if (!(max > min))
            (min, max) = (min - 1, min + 1);
        var rough = (max - min) / rows;
        var ten = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        for (var scale = ten; ; scale *= 10)
            foreach (var factor in (ReadOnlySpan<double>)[1, 2, 5])
            {
                var step = factor * scale;
                var bottom = Math.Floor(min / step) * step;
                if (step >= rough && bottom + rows * step >= max)
                    return (bottom, step);
            }
    }

    static string Screenshot(IReadOnlyList<string> words, Func<string, string?> take, Func<Capture> of, (int Across, int Up) divisions,
        Func<Channel, (double Bottom, double Step)?>? window)
    {
        var name = take("save") ?? "picture";
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ScopeException($"not a name of a file: {name}", "a name without folders");
        var reference = take("ref");
        var (from, to) = (take("from"), take("to"));
        var stack = take("stack")?.ToLowerInvariant() is { } lanes ? lanes is "on" or "1" ? true : lanes is "off" or "0" ? false : throw new ScopeException($"pc: stack={lanes}", "stack=on|off") : (bool?)null;
        var c = of();
        if (c.Count < 2)
            throw new ScopeException("pc: nothing in this capture", "take a capture");
        var kept = reference != null ? Tool.Kept(reference) : null;
        if (from != null || to != null)
        {
            int At(string? text, int otherwise) => text == null ? otherwise :
                Place(c, text) ?? throw new ScopeException($"pc: not a place: {text}", "from=-1ms to=500us, or #sample");
            var (a, b) = (At(from, 0), At(to, c.Count - 1));
            if (b <= a)
                throw new ScopeException("pc: from= is not before to=", Span(c));
            if (kept != null) // the same stretch of time of the kept one
                kept = kept.Slice((int)Math.Round(kept.Sample(c.Time(a))), (int)Math.Round(kept.Sample(c.Time(b))) + 1);
            c = c.Slice(a, b + 1);
        }

        var xy = words.Count > 0 && words[0].Equals("xy", StringComparison.OrdinalIgnoreCase);
        var sources = words.Skip(xy ? 1 : 0).Select(w => w.ToLowerInvariant()).ToList();
        if (sources.Count == 0)
            sources = xy ? [.. c.Channels.Take(2).Select(ch => ch.Name)] : All(c);
        if (xy && sources.Count != 2)
            throw new ScopeException("pc xy: give two sources", "pc xy ch1 ch2");

        var image = new Picture(xy ? Height : Width, Height);
        for (var i = 0; i < image.Width * image.Height; i++)
            image.Dot(i % image.Width, i / image.Width, 0x0F172A);
        var told = new StringBuilder();
        if (xy)
            Plane(image, c, sources[0], sources[1], told);
        else
            Screen(image, c, sources, kept, divisions, window, stack, told);

        Directory.CreateDirectory(Scope.Folder);
        var path = Scope.Local(Path.Combine(Scope.Folder, name + ".png"));
        Png(path, image);
        return $"picture: {Path.GetFullPath(path).Replace('\\', '/')} ( {image.Width}x{image.Height} )\n{told.ToString().Trim()}";
    }

    /// <summary>Lines of a grid over the rectangle.</summary>
    static void Grid(Picture image, int left, int top, int width, int height, int columns, int rows)
    {
        for (var i = 0; i <= columns; i++)
        {
            var x = left + i * (width - 1) / columns;
            for (var y = top; y < top + height; y += i == 0 || i == columns || 2 * i == columns ? 1 : 3)
                image.Dot(x, y, 0x334155);
        }

        for (var i = 0; rows > 0 && i <= rows; i++)
        {
            var y = top + i * (height - 1) / rows;
            for (var x = left; x < left + width; x += i == 0 || i == rows ? 1 : 3)
                image.Dot(x, y, 0x334155);
        }
    }

    /// <summary>One trace up the screen: its own scale.</summary>
    sealed record Trace(string Name, float[] Volts, double Bottom, double Step, bool Window);

    // each input over the whole height in its window ( range= and zero= ), as the screen of the instrument shows it; what
    // has no window ( math, a table of numbers ) on one scale fitted to it
    static void Screen(Picture image, Capture c, List<string> sources, Capture? kept, (int Across, int Up) divisions,
        Func<Channel, (double Bottom, double Step)?>? window, bool? stack, StringBuilder told)
    {
        var (across, up) = divisions;
        var lines = sources.Where(s => s.Length > 1 && s[0] == 'd' && int.TryParse(s.AsSpan(1), out _)).ToList();
        var analog = sources.Except(lines).ToList();
        var stripe = lines.Count == 0 ? 0 : Math.Min(40, (analog.Count == 0 ? PlotHeight : PlotHeight * 2 / 5) / lines.Count);
        var area = analog.Count == 0 ? 0 : PlotHeight - stripe * lines.Count;

        var screen = analog.ToDictionary(s => s, s => c.Channels.Find(ch => ch.Name.Equals(s, StringComparison.OrdinalIgnoreCase)) is { } ch
            ? window?.Invoke(ch) : null);
        double min = double.MaxValue, max = double.MinValue;
        foreach (var source in analog.Where(s => screen[s] == null))
            foreach (var value in c[source])
                if (float.IsFinite(value))
                    (min, max) = (Math.Min(min, value), Math.Max(max, value));
        var fitted = min <= max ? Scale(min, max, up) : (0, 1);
        var traces = analog.Select(s => screen[s] is { } of
            ? new Trace(s, c[s], of.Bottom, of.Step, true)
            : new Trace(s, c[s], fitted.Item1, fitted.Item2, false)).ToList();

        // traces that would lie on one another ( two wires of one signal, equal windows ) get a lane each, the scale of each
        // its own and true
        var stacked = traces.Count > 1 && (stack ?? Covering(traces, up, area));
        var lane = stacked ? (area - 4 * (traces.Count - 1)) / traces.Count : area;
        int Lane(Trace t) => Top + (stacked ? traces.IndexOf(t) * (lane + 4) : 0);
        Grid(image, Margin, Top, PlotWidth, PlotHeight, across, 0);
        for (var n = 0; area > 0 && n < (stacked ? traces.Count : 1); n++)
            Grid(image, Margin, Top + n * (lane + 4), PlotWidth, lane, across, up);
        int Y(Trace t, double volts) => Lane(t) + (int)Math.Clamp(lane - 1 - (volts - t.Bottom) / (t.Step * up) * (lane - 1), 0, lane - 1);
        if (c.TriggerIndex >= 0 && c.TriggerIndex < c.Count)
        {
            var x = Margin + (int)((long)c.TriggerIndex * PlotWidth / c.Count);
            for (var y = Top; y < Top + PlotHeight; y++)
                if (y % 8 < 4)
                    image.Dot(x, y, 0x94A3B8);
        }

        // a column of the image is a stretch of the samples: from its lowest to its highest, joined to the one before
        void Draw(float[] v, Func<double, int> y, uint color)
        {
            var before = -1;
            for (var x = 0; x < PlotWidth; x++)
            {
                var a = (int)((long)x * v.Length / PlotWidth);
                var b = Math.Max(a + 1, (int)((long)(x + 1) * v.Length / PlotWidth));
                float low = float.MaxValue, high = float.MinValue;
                for (var i = a; i < b && i < v.Length; i++)
                    (low, high) = (Math.Min(low, v[i]), Math.Max(high, v[i]));
                if (low > high)
                    continue;
                var (top, under) = (y(high), y(low));
                if (before >= 0)
                    (top, under) = (Math.Min(top, before), Math.Max(under, before));
                image.Line(Margin + x, top, Margin + x, under, 1, color);
                before = y(v[Math.Min(b, v.Length) - 1]);
            }
        }

        var pen = 0;
        for (var n = 0; n < traces.Count; n++)
        {
            var t = traces[n];
            var (color, colored) = Pens[pen++ % Pens.Length];
            var mark = t.Name.StartsWith("ch") && t.Name.Length == 3 ? t.Name[2..] : (n + 1).ToString();
            var zero = -t.Bottom / t.Step; // divisions of 0 V above the lowest line
            var beyond = zero < -0.001 ? "below" : zero > up + 0.001 ? "above" : null;
            for (var x = 0; beyond == null && x < PlotWidth; x += 2)
                image.Dot(Margin + x, Y(t, 0), Dim(color));
            if (kept != null)
                Draw(kept[t.Name], v => Y(t, v), Dim(color)); // drawn first: the capture lies over it
            Draw(t.Volts, v => Y(t, v), color);

            // the volts of the grid lines: of the first trace at the left, of the second at the right; in lanes all at the left
            if (n < 2 || stacked)
            {
                var x = n == 0 || stacked ? 2 : Width - Margin + 2;
                for (var i = 0; i <= up; i += lane / up < 16 ? 2 : 1)
                    image.Text(x, Math.Clamp(Lane(t) + lane - 1 - i * (lane - 1) / up - 3, 0, Height - 8), Units.Si(Math.Abs(t.Bottom + i * t.Step) < t.Step / 1000 ? 0 : t.Bottom + i * t.Step, "V", 3), 1, color);
            }

            image.Label(n == 1 && !stacked ? Width - Margin - 30 : Margin + 2 + (stacked ? 0 : 26 * (n / 2)), Y(t, 0), $"{mark}>", color, 0x000000);
            told.Append($"\n{t.Name} {colored}: {Units.Volts(t.Step)}/div, {Units.Volts(t.Bottom)} .. {Units.Volts(t.Bottom + up * t.Step)}{(t.Window ? "" : " ( fitted )")}");
            told.Append(beyond == null ? $", 0 V {Units.Fixed(Math.Abs(zero), 1)} div up" : $", 0 V {beyond} the screen");
            if (stacked)
                told.Append($", lane {n + 1} of {traces.Count} from the top");
            else if (n < 2)
                told.Append(n == 0 ? ", volts at the left" : ", volts at the right");
        }

        for (var n = 0; n < lines.Count; n++)
        {
            var v = c[lines[n]];
            var (color, colored) = Pens[pen++ % Pens.Length];
            var top = Top + area + n * stripe;
            int At(double volts) => top + (volts > 1.65 ? stripe / 6 : stripe - stripe / 6);
            if (kept != null)
                Draw(kept[lines[n]], At, Dim(color));
            Draw(v, At, color);
            image.Text(Margin - 24, top + stripe / 2 - 3, lines[n], 1, color);
            told.Append($"\n{lines[n]} {colored}: a stripe at the bottom");
        }

        var every = Math.Max(1, across / 10);
        for (var i = 0; i <= across; i += every)
        {
            var text = Units.Si(c.Time(c.Count * (double)i / across), "s", 3);
            var x = Margin + i * (PlotWidth - 1) / across - Picture.TextWidth(text, 1) / 2;
            image.Text(Math.Clamp(x, 0, Width - Picture.TextWidth(text, 1)), Height - 16, text, 1, 0x94A3B8);
        }

        told.Append($"\nacross: {across} divisions of {Units.Si(c.Seconds / across, "s", 4)}, {Units.Si(c.Time(0), "s", 4)} .. {Units.Si(c.Time(c.Count), "s", 4)}; dashed: the trigger; dotted: 0 V of each, marked n>");
        if (stacked)
            told.Append("\nin lanes: they would cover each other ( stack=off: one field )");
        if (kept != null)
            told.Append("\ndim: the kept capture of ref=");
        if (c.Gaps.Count > 0)
            told.Append('\n').Append(c.GapsText());
    }

    // whether two traces would hide each other over a fifth of the picture, drawn in one field of that many pixels
    static bool Covering(List<Trace> traces, int up, int area)
    {
        var spans = traces.Select(t =>
        {
            var found = new (double Low, double High)[PlotWidth];
            for (var x = 0; x < PlotWidth; x++)
            {
                var a = (int)((long)x * t.Volts.Length / PlotWidth);
                var (low, high) = (double.MaxValue, double.MinValue);
                for (var i = a; i < Math.Max(a + 1, (int)((long)(x + 1) * t.Volts.Length / PlotWidth)) && i < t.Volts.Length; i++)
                    (low, high) = (Math.Min(low, t.Volts[i]), Math.Max(high, t.Volts[i]));
                double Pixel(double v) => (v - t.Bottom) / (t.Step * up) * area;
                found[x] = low > high ? (double.NaN, double.NaN) : (Pixel(low), Pixel(high));
            }
            return found;
        }).ToList();
        for (var i = 0; i < spans.Count; i++)
            for (var j = i + 1; j < spans.Count; j++)
                if (Enumerable.Range(0, PlotWidth).Count(x => spans[i][x].Low - 2 <= spans[j][x].High && spans[j][x].Low - 2 <= spans[i][x].High) > PlotWidth / 5)
                    return true;
        return false;
    }

    static void Plane(Picture image, Capture c, string x, string y, StringBuilder told)
    {
        const int Divisions = 8;
        float[] vx = c[x], vy = c[y];
        var across = Scale(vx.Min(), vx.Max(), Divisions);
        var up = Scale(vy.Min(), vy.Max(), Divisions);
        Grid(image, 0, 0, image.Width, image.Height, Divisions, Divisions);
        int X(double v) => (int)Math.Clamp((v - across.Bottom) / (across.Step * Divisions) * (image.Width - 1), 0, image.Width - 1);
        int Y(double v) => (int)Math.Clamp(image.Height - 1 - (v - up.Bottom) / (up.Step * Divisions) * (image.Height - 1), 0, image.Height - 1);
        var n = Math.Min(vx.Length, vy.Length);
        for (var i = 1; i < n; i++)
            image.Line(X(vx[i - 1]), Y(vy[i - 1]), X(vx[i]), Y(vy[i]), 1, Pens[0].Color);
        told.Append($"across: {x}, {Divisions} divisions of {Units.Volts(across.Step)} from {Units.Volts(across.Bottom)}\n" +
                    $"up: {y}, {Divisions} divisions of {Units.Volts(up.Step)} from {Units.Volts(up.Bottom)}");
    }

    internal static void Png(string path, Picture image)
    {
        var rows = new MemoryStream();
        using (var zlib = new ZLibStream(rows, CompressionLevel.Optimal, leaveOpen: true))
            for (var y = 0; y < image.Height; y++)
            {
                zlib.WriteByte(0); // the filter of the row: none
                zlib.Write(image.Pixels, y * image.Width * 3, image.Width * 3);
            }

        using var file = File.Create(path);
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        Chunk(file, "IHDR", [.. Big((uint)image.Width), .. Big((uint)image.Height), 8, 2, 0, 0, 0]);
        Chunk(file, "IDAT", rows.ToArray());
        Chunk(file, "IEND", []);
    }

    static byte[] Big(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    static void Chunk(Stream file, string type, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
        var crc = 0xFFFFFFFFu;
        foreach (var b in body)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = crc >> 1 ^ (0xEDB88320u & (uint)-(int)(crc & 1));
        }

        file.Write(Big((uint)data.Length));
        file.Write(body);
        file.Write(Big(~crc));
    }
}
