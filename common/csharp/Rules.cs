// A specification as rules, one a line, checked against a capture: PASS, or what broke, how far and where. Whoever
// reads the data sheet or the standard writes the lines; the capture answers. Pure.

namespace AdHocScope;

public static class Rules
{
    public const string Grammar = """
        # one rule a line; "name:" in front names it; '#' starts a comment. SRC: ch1 d0 ch1-ch2 ch1/med:5 ...
        # RANGE: a..b   <=a   >=a   a+-5%   a+-b        values with units: 10us 3.3V 9600 5%
        range     SRC RANGE                 every sample inside ( volts )
        mean      SRC RANGE                 the average ( volts ): a supply rail
        min       SRC RANGE                 the lowest sample
        max       SRC RANGE                 the highest sample
        ripple    SRC RANGE                 peak to peak ( volts ): ripple and noise of a rail
        low       SRC RANGE                 the settled low level ( volts )
        high      SRC RANGE                 the settled high level
        rise      SRC RANGE                 10..90 % time of the rising edges
        fall      SRC RANGE
        overshoot SRC RANGE                 per cent of the swing above the high level
        undershoot SRC RANGE
        pulse     SRC high|low|any RANGE    the width of every whole pulse ( time )
        period    SRC RANGE                 every period, rise to rise ( time )
        freq      SRC RANGE                 the same as a frequency
        duty      SRC RANGE                 every period, per cent high
        setup     DATA CLOCK rise|fall RANGE    time the data stands still before that clock edge
        hold      DATA CLOCK rise|fall RANGE    time it stands still after it
        delay     A rise|fall B rise|fall RANGE after every such edge of A comes one of B within the time
        count     SRC rise|fall|edge RANGE  how many in the capture, a bare number: exactly that many
        ua        SRC BAUD [8N1]            no framing or parity errors, the speed within 2.5 %
        frame     SRC BAUD [8N1] = 01 03 ?? * [crc16-modbus [low]] [pause=2|400us]
                  every frame is of this shape; frames are cut at pauses as pa cuts them ( 2 characters, of Modbus its
                  3.5 ), and one with a framing or parity error fails
        i2        SCL SDA ack               every address and written byte acknowledged
        i2        SCL SDA only 3C 68        no other address than these
        i2        SCL SDA speed RANGE       the clock ( frequency )
        pa        BUS [SRC] [key=value]     every message is read without a fault: pa spiflash clk=d1 miso=d3 cs=d0
        # a time or frequency off by less than one sample is INCONCLUSIVE, not a failure: raise rate= to judge it
        # where one source is taken, it may be left out: it is ch1 then ( in the points of a diagnosis )
        """;

    // Unsure: all that broke is off by less than a sample of the record can tell
    sealed record Outcome(int Total, int Broken, string Worst, Place? Where, bool Unsure = false);

    internal static (double Low, double High) Range(string text, char kind)
    {
        double V(string s) => Units.Parse(s, kind, "value");
        if (text.StartsWith("<="))
            return (double.NegativeInfinity, V(text[2..]));
        if (text.StartsWith(">="))
            return (V(text[2..]), double.PositiveInfinity);
        if (text.StartsWith('<'))
            return (double.NegativeInfinity, V(text[1..]));
        if (text.StartsWith('>'))
            return (V(text[1..]), double.PositiveInfinity);
        var dots = text.IndexOf("..", StringComparison.Ordinal);
        if (dots > 0)
        {
            // "19.8..20.2ms": the unit of the end is the unit of the start too
            string low = text[..dots], high = text[(dots + 2)..];
            var unit = high.Length;
            while (unit > 0 && char.IsLetter(high[unit - 1]))
                unit--;
            return (V(char.IsLetter(low[^1]) ? low : low + high[unit..]), V(high));
        }
        var about = text.Replace("±", "+-").Split("+-");
        if (about.Length == 2)
        {
            var middle = V(about[0]);
            var by = about[1].EndsWith('%') ? Math.Abs(middle) * Units.Parse(about[1], '%', "value") / 100 : V(about[1]);
            return (middle - by, middle + by);
        }
        throw new ScopeException($"bad range {text}", "a..b, <=a, >=a or a+-5%");
    }

    /// <summary>Every rule of the text against the capture.</summary>
    public static Report Check(Capture c, string rules)
    {
        var report = new Report();
        int passed = 0, failed = 0, number = 0;
        foreach (var raw in rules.Replace("\r", "").Split('\n'))
        {
            number++;
            var line = raw;
            for (var i = 0; i < line.Length; i++)
                if (line[i] == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
                    line = line[..i];
            line = line.Trim();
            if (line.Length == 0)
                continue;
            var label = $"line {number}";
            var colon = line.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0 && !line[..colon].Contains('='))
                (label, line) = (line[..colon], line[(colon + 2)..].Trim());
            try
            {
                var outcome = One(c, line.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (outcome.Total == 0)
                {
                    report.Line($"NOT TESTED {label}: {line} - nothing in this capture to judge it by");
                    continue;
                }
                if (outcome.Unsure)
                {
                    report.Inconclusive($"{label}: {line} - {outcome.Worst}: within one sample of the limit, a higher rate= would tell", outcome.Where);
                    continue;
                }
                if (outcome.Broken == 0)
                {
                    passed++;
                    report.Line($"PASS {label}: {line} ( {outcome.Total} checked{(outcome.Worst.Length > 0 ? ", " + outcome.Worst : "")} )");
                }
                else
                {
                    failed++;
                    report.Failed($"FAIL {label}: {line} - {(outcome.Total > 1 ? $"{outcome.Broken} of {outcome.Total} broke, " : "")}{outcome.Worst}", outcome.Where);
                }
            }
            catch (ScopeException e)
            {
                failed++;
                // a signal that does not move where the rule wants one that does is a failure of the signal, not of the rule
                report.Failed($"{(e.Message.StartsWith(Digital.Still) ? "FAIL" : "ERROR")} {label}: {line} - {e.Message.ReplaceLineEndings(" ")}");
            }
        }
        return report.Line($"{passed} passed, {failed} failed{(report.Unjudged > 0 ? $", {report.Unjudged} inconclusive" : "")} ( in {c.Name}, {Units.Si(c.Seconds, "s", 3)} )");
    }

    // "mean 3.2..3.4" means "mean ch1 3.2..3.4": a rule about one source may leave it out
    static string[] WithSource(string[] w)
    {
        if (w.Length < 2)
            return w;
        var kind = w[0].ToLowerInvariant();
        var next = w[1].ToLowerInvariant();
        var bare = kind switch
        {
            "pulse" => next is "high" or "low" or "any",
            "count" => next is "rise" or "fall" or "edge",
            "range" or "mean" or "min" or "max" or "ripple" or "low" or "high" or "rise" or "fall" or "overshoot" or "undershoot" or "period" or "freq" or "duty" or "uart" or "frame"
                => char.IsDigit(next[0]) || next[0] is '<' or '>' or '-' or '+',
            _ => false,
        };
        return bare ? [w[0], "ch1", .. w[1..]] : w;
    }

    static Outcome One(Capture c, string[] w)
    {
        // a rule that bears the name of a command may be written with its code: pa, ua, i2
        if (w[0].ToLowerInvariant() is "pa" or "ua" or "i2")
            w = [Codes.Name(w[0])!, .. w[1..]];
        w = WithSource(w);
        string Word(int i) => i < w.Length ? w[i] : throw new ScopeException($"{Codes.Of(w[0])}: a word is missing", "see vf without a file for the grammar");
        var kind = w[0].ToLowerInvariant();
        double Seconds(double sample) => c.Time(sample);
        string T(double seconds) => Units.Si(seconds, "s", 4);

        // of the values of the things found: how many are outside, and the one furthest out
        Outcome Judge(IEnumerable<(double Value, double From, double To)> found, (double Low, double High) range, Func<double, string> show,
            Func<double, double>? sample = null)
        {
            int total = 0, broken = 0, beyond = 0;
            double worst = 0, sum = 0, least = double.MaxValue, most = double.MinValue;
            Place? where = null;
            var word = "";
            foreach (var (value, from, to) in found)
            {
                total++;
                sum += value;
                (least, most) = (Math.Min(least, value), Math.Max(most, value));
                var off = value < range.Low ? range.Low - value : value > range.High ? value - range.High : 0;
                if (off <= 0)
                    continue;
                broken++;
                if (sample == null || off > sample(value) * 1.01)
                    beyond++;
                if (off > worst)
                {
                    worst = off;
                    word = $"worst {show(value)} at t={T(Seconds(from))}";
                    where = new Place(Seconds(from), Seconds(Math.Max(to, from + 1)), Text: show(value));
                }
            }
            if (broken == 0 && total > 0)
                word = total == 1 ? show(least) : $"{show(least)} .. {show(most)}";
            else if (broken > 0 && total > 1)
                word += $", mean {show(sum / total)}";
            return new Outcome(total, broken, word, where, broken > 0 && beyond == 0);
        }
        double OneTime(double value) => 1 / c.Rate;
        double OneOfFrequency(double value) => value * value / c.Rate; // a period one sample longer or shorter

        // edges and times of a signal faster than the points are not in the capture: such a rule has no verdict
        var timed = kind switch
        {
            "delay" => new[] { 1, 3 },
            "setup" or "hold" => [1, 2],
            "rise" or "fall" or "overshoot" or "undershoot" or "pulse" or "period" or "freq" or "duty" or "count" => [1],
            _ => [],
        };
        foreach (var i in timed)
            if (c.Faster(c[Word(i)]))
                throw new ScopeException($"cannot be judged: {w[i]} is {c.FasterText}");

        switch (kind)
        {
            case "mean" or "min" or "max" or "ripple":
            {
                var m = c.Measure(Word(1));
                var value = kind == "mean" ? m.Mean : kind == "min" ? m.Min : kind == "max" ? m.Max : m.Pp;
                var range = Range(Word(2), 'v');
                var bad = value < range.Low || value > range.High;
                return new Outcome(1, bad ? 1 : 0, $"{kind} is {Units.Volts(value)}", bad ? new Place(Low: value, High: value, Text: $"{kind} {Units.Volts(value)}") : null);
            }
            case "range":
            {
                var v = c[Word(1)];
                var (low, high) = Range(Word(2), 'v');
                int broken = 0, first = -1;
                double worst = 0;
                for (var i = 0; i < v.Length; i++)
                {
                    var off = v[i] < low ? low - v[i] : v[i] > high ? v[i] - high : 0;
                    if (off <= 0)
                        continue;
                    broken++;
                    if (off > worst)
                        (worst, first) = (off, i);
                }
                var (min, max) = Measure.Range(v);
                return new Outcome(v.Length, broken, broken == 0 ? $"{Units.Volts(min)} .. {Units.Volts(max)}" : $"worst {Units.Volts(v[first])} at t={T(Seconds(first))}",
                    broken == 0 ? null : new Place(Seconds(first), Low: v[first], High: v[first], Text: "out of range"));
            }
            case "low" or "high":
            {
                var m = Measure.Of(c[Word(1)], c.Rate);
                var level = kind == "low" ? m.Base : m.Top;
                var range = Range(Word(2), 'v');
                var bad = level < range.Low || level > range.High;
                return new Outcome(1, bad ? 1 : 0, $"the level is {Units.Volts(level)}", bad ? new Place(Low: level, High: level, Text: $"{kind} level {Units.Volts(level)}") : null);
            }
            case "rise" or "fall":
            {
                var v = c[Word(1)];
                var d = Digital.Of(v);
                var up = kind == "rise";
                double lo = d.Low + (d.High - d.Low) * 0.1, hi = d.Low + (d.High - d.Low) * 0.9;
                var found = new List<(double, double, double)>();
                foreach (var edge in d.Edges)
                {
                    if (d.At(edge + 0.01) != up)
                        continue;
                    int a = Math.Clamp((int)edge, 0, v.Length - 2), b = a + 1;
                    while (a > 0 && (up ? v[a] > lo : v[a] < hi)) a--;
                    while (b < v.Length - 1 && (up ? v[b] < hi : v[b] > lo)) b++;
                    double from = up ? lo : hi, to = up ? hi : lo;
                    double start = a + (v[a + 1] == v[a] ? 0 : Math.Clamp((from - v[a]) / (v[a + 1] - v[a]), 0, 1));
                    double end = b - 1 + (v[b] == v[b - 1] ? 1 : Math.Clamp((to - v[b - 1]) / (v[b] - v[b - 1]), 0, 1));
                    found.Add((Math.Max(0, end - start) / c.Rate, start, end));
                }
                return Judge(found, Range(Word(2), 's'), T, OneTime);
            }
            case "overshoot" or "undershoot":
            {
                var v = c[Word(1)];
                var m = Measure.Of(v, c.Rate);
                var (min, max) = Measure.Range(v);
                var value = m.Ampl > 0.1 ? 100 * (kind == "overshoot" ? max - m.Top : m.Base - min) / m.Ampl : 0;
                var peak = Array.IndexOf(v, kind == "overshoot" ? max : min);
                return Judge([(value, peak, peak + 1)], Range(Word(2), '%'), x => Units.Fixed(x, 1) + "%");
            }
            case "pulse":
            {
                var d = Digital.Of(c[Word(1)]);
                var which = Word(2).ToLowerInvariant();
                return Judge(d.Pulses().Where(p => which == "any" || p.High == (which == "high")).Select(p => (p.Width / c.Rate, p.From, p.To)), Range(Word(3), 's'), T, OneTime);
            }
            case "period" or "freq" or "duty":
            {
                var d = Digital.Of(c[Word(1)]);
                var pulses = d.Pulses().ToArray();
                var found = new List<(double, double, double)>();
                for (var i = 0; i + 1 < pulses.Length; i++)
                {
                    if (!pulses[i].High)
                        continue;
                    var period = pulses[i].Width + pulses[i + 1].Width;
                    found.Add((kind == "period" ? period / c.Rate : kind == "freq" ? c.Rate / period : 100 * pulses[i].Width / period, pulses[i].From, pulses[i + 1].To));
                }
                return Judge(found, Range(Word(2), kind == "period" ? 's' : kind == "freq" ? 'f' : '%'),
                    x => kind == "period" ? T(x) : kind == "freq" ? Units.Si(x, "Hz") : Units.Fixed(x, 1) + "%",
                    kind == "period" ? OneTime : kind == "freq" ? OneOfFrequency : null);
            }
            case "setup" or "hold":
            {
                var data = Digital.Of(c[Word(1)]);
                var clock = Digital.Of(c[Word(2)]);
                var up = Word(3).ToLowerInvariant() == "rise";
                var found = new List<(double, double, double)>();
                foreach (var edge in clock.Edges)
                {
                    if (clock.At(edge + 0.01) != up)
                        continue;
                    var k = data.Edges.BinarySearch(edge);
                    if (k < 0)
                        k = ~k;
                    if (kind == "setup" && k > 0)
                        found.Add(((edge - data.Edges[k - 1]) / c.Rate, data.Edges[k - 1], edge));
                    if (kind == "hold" && k < data.Edges.Count)
                        found.Add(((data.Edges[k] - edge) / c.Rate, edge, data.Edges[k]));
                }
                return Judge(found, Range(Word(4), 's'), T, OneTime);
            }
            case "packets":
            {
                // packets BUS [source] [key=value ...] : every message of the bus is read without a fault
                var keys = w.Skip(2).Where(x => x.Contains('=')).ToDictionary(x => x[..x.IndexOf('=')].ToLowerInvariant(), x => x[(x.IndexOf('=') + 1)..]);
                var source = w.Skip(2).FirstOrDefault(x => !x.Contains('=')) ?? c.Source;
                var messages = Across.Decode(c, Codes.Name(Word(1)) ?? Word(1).ToLowerInvariant(), source, k => keys.GetValueOrDefault(k)).ToList();
                var faulty = messages.Where(m => m.Fault != null).ToList();
                return new Outcome(messages.Count, faulty.Count, faulty.Count > 0 ? faulty[0].Fault! : "",
                    faulty.Count > 0 ? new Place(Seconds(faulty[0].At * c.Rate), Text: faulty[0].Fault) : null);
            }
            case "delay":
            {
                bool upA = Word(2).ToLowerInvariant() == "rise", upB = Word(4).ToLowerInvariant() == "rise";
                var range = Range(Word(5), 's');
                var from = c[Word(1)];
                var to = c[Word(3)];
                var a = Digital.Moves(from) ? Digital.Of(from) : null; // nothing started: nothing to judge
                var b = Digital.Moves(to) ? Digital.Of(to) : null;
                var targets = b?.Edges.Where(e => b.At(e + 0.01) == upB).ToArray() ?? [];
                var found = new List<(double, double, double)>();
                foreach (var edge in a?.Edges ?? [])
                {
                    if (a.At(edge + 0.01) != upA)
                        continue;
                    var k = Array.FindIndex(targets, t => t >= edge);
                    if (k >= 0)
                        found.Add(((targets[k] - edge) / c.Rate, edge, targets[k]));
                    else if (double.IsFinite(range.High) && (c.Count - edge) / c.Rate > range.High)
                        found.Add(((c.Count - edge) / c.Rate, edge, c.Count)); // never came
                }
                return Judge(found, range, T, OneTime);
            }
            case "count":
            {
                var d = Digital.Of(c[Word(1)]);
                var which = Word(2).ToLowerInvariant();
                var n = d.Edges.Count(e => which == "edge" || d.At(e + 0.01) == (which == "rise"));
                var text = Word(3);
                (double Low, double High) range = text.StartsWith('<') || text.StartsWith('>') || text.Contains("..") || text.Contains("+-") || text.Contains('±') ? Range(text, 'n')
                    : (Units.Parse(text, 'n', "count"), Units.Parse(text, 'n', "count"));
                return new Outcome(1, n < range.Low || n > range.High ? 1 : 0, $"{n} counted", null);
            }
            case "uart":
            {
                var baud = Units.Parse(Word(2), 'f', "baud");
                var u = c.Uart(Word(1), baud, w.Length > 3 ? w[3] : "8N1");
                var v = c[Word(1)];
                var d = Digital.Of(v);
                var (_, edges) = Decoders.Levels(v, d.Low, d.High);
                var measured = c.Rate / Decoders.BitWidth(edges);
                var off = (measured / baud - 1) * 100;
                var bad = Math.Min(u.Errors + (Math.Abs(off) > 2.5 ? 1 : 0), Math.Max(1, u.Bytes.Length));
                return new Outcome(u.Bytes.Length, bad, $"{u.Errors} broken bytes, speed off by {Units.Fixed(off, 1)}%", bad > 0 ? new Place(Seconds(u.Starts[0]), Text: "uart") : null);
            }
            case "frame":
            {
                var equals = Array.IndexOf(w, "=");
                if (equals < 3 || equals == w.Length - 1)
                    throw new ScopeException("frame: SRC BAUD [8N1] = bytes", "for example frame d0 9600 = 01 03 * crc16-modbus low");
                var gap = w.FirstOrDefault(x => x.StartsWith("pause=", StringComparison.OrdinalIgnoreCase))?[6..];
                var u = c.Uart(w[1], Units.Parse(w[2], 'f', "baud"), w.Take(equals).Skip(3).FirstOrDefault(x => !x.Contains('=')) ?? "8N1");
                var shape = w.Skip(equals + 1).Where(x => !x.StartsWith("pause=", StringComparison.OrdinalIgnoreCase)).ToList();
                var check = shape.Find(x => x.StartsWith("crc") || x.StartsWith("sum") || x.StartsWith("xor") || x.StartsWith("fletcher"));
                var lowFirst = shape.Contains("low");
                shape.RemoveAll(x => x == check || x == "low" || x == "high");
                var size = check == null ? 0 : Bus.CheckSize(check);
                if (check != null && size == 0)
                    throw new ScopeException($"frame: unknown check sum {check}", "see cc for the names");
                // as pa cuts: 2 characters; Modbus frames at their silence of 3.5 characters, 1.75 ms over 19200 Bd
                var pause = gap != null && char.IsLetter(gap[^1]) ? Units.Parse(gap, 's', "pause") * u.Baud / u.FrameBits
                    : gap != null ? Units.Parse(gap, 'n', "pause")
                    : check == "crc16-modbus" ? Math.Max(1.5, u.Baud > 19200 ? 1.4e-3 * u.Baud / 11 : 2.8) : 2;
                var star = shape.IndexOf("*");
                var frames = Bus.Frames(u, c.Rate, pause);
                int broken = 0;
                Place? where = null;
                var word = "";
                var at0 = 0;
                foreach (var (from, to, bytes) in frames)
                {
                    var first = at0;
                    at0 += bytes.Length;
                    var damaged = u.Bad.Any(k => k >= first && k < first + bytes.Length);
                    var body = bytes.AsSpan(0, Math.Max(0, bytes.Length - size));
                    var fits = star < 0 ? body.Length == shape.Count : body.Length >= shape.Count - 1;
                    for (var i = 0; fits && i < shape.Count; i++)
                    {
                        if (shape[i] is "??" or "*")
                            continue;
                        var at = star >= 0 && i > star ? body.Length - (shape.Count - i) : i;
                        fits = at >= 0 && at < body.Length && body[at] == Convert.ToByte(shape[i], 16);
                    }
                    var why = damaged ? "framing or parity error" : fits ? null : "shape differs";
                    if (why == null && check != null)
                    {
                        uint sent = 0;
                        for (var i = 0; i < size; i++)
                            sent |= (uint)bytes[bytes.Length - size + i] << 8 * (lowFirst ? i : size - 1 - i);
                        if (bytes.Length <= size || Bus.CheckOf(check, body) != sent)
                            why = check + " wrong";
                    }
                    if (why == null)
                        continue;
                    broken++;
                    if (where == null)
                    {
                        word = $"first: {Convert.ToHexString(bytes, 0, Math.Min(bytes.Length, 24))} ( {why} ) at t={T(Seconds(from))}";
                        where = new Place(Seconds(from), Seconds(to), Text: why);
                    }
                }
                return new Outcome(frames.Count, broken, word, where);
            }
            case "i2c":
            {
                var messages = c.I2c(Word(1), Word(2));
                var what = Word(3).ToLowerInvariant();
                if (what == "speed")
                {
                    var d = Digital.Of(c[Word(1)]);
                    var pulses = d.Pulses().ToArray();
                    var periods = new List<(double, double, double)>();
                    for (var i = 0; i + 1 < pulses.Length; i++)
                        if (pulses[i].High && pulses[i].Width + pulses[i + 1].Width < 4 * d.Shortest * 2 + 8)
                            periods.Add((c.Rate / (pulses[i].Width + pulses[i + 1].Width), pulses[i].From, pulses[i + 1].To));
                    return Judge(periods, Range(Word(4), 'f'), x => Units.Si(x, "Hz"), OneOfFrequency);
                }
                var allowed = what == "only" ? w.Skip(4).Select(x => Convert.ToInt32(x, 16)).ToHashSet() : null;
                var bad = what switch
                {
                    "ack" => messages.Where(m => m.Nak[0] || !m.Read && m.Nak.Skip(1).Any(n => n)).ToArray(),
                    "only" => messages.Where(m => !allowed!.Contains(m.Address)).ToArray(),
                    _ => throw new ScopeException($"i2: unknown test {what}", "ack, only, speed"),
                };
                return new Outcome(messages.Length, bad.Length, bad.Length > 0 ? $"first: {bad[0]} at t={T(bad[0].Time)}" : "",
                    bad.Length > 0 ? new Place(bad[0].Time, Text: what == "ack" ? "no ACK" : "foreign address") : null);
            }
            default:
                throw new ScopeException($"unknown rule {kind}", "see vf without a file for the grammar");
        }
    }
}
