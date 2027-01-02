// Serial buses read off samples: UART from a trace in volts ( speed, format and polarity are found ), I2C and SPI
// from logic lines, one word a sample with a line in each bit. Pure.

using System.Text;

namespace AdHocScope;

public sealed record Uart
{
    public double Baud;
    /// <summary>The speed the pulses show; Baud is the standard one next to it, or the one given.</summary>
    public double Measured;
    public string Format = "8N1";
    public bool Invert;
    public byte[] Bytes = [];
    /// <summary>Sample where each byte began.</summary>
    public int[] Starts = [];
    /// <summary>Bytes with no stop bit or a wrong parity.</summary>
    public int Errors;
    /// <summary>Which bytes those are, their places in Bytes, and when each began, seconds from the trigger.</summary>
    public List<int> Bad = [];
    public double[] BadTimes = [];
    /// <summary>With 9 data bits the whole words; Bytes holds their low 8 bits.</summary>
    public int[]? Words;
    /// <summary>Another format that reads the same line, when the one told leaves it open: "7E1".</summary>
    public string? Also;
    /// <summary>Bit times of one character, start and stop bits included.</summary>
    public double FrameBits => 1 + (Format[0] - '0') + (Format[1] == 'N' ? 0 : 1) + double.Parse(Format[2..], System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>Levels of the line, volts.</summary>
    public double Low, High;
    /// <summary>Samples one bit takes: under 5 the reading is doubtful.</summary>
    public double SamplesPerBit;
    /// <summary>The record began inside the stream: the first so many bytes may be cut wrong. Past a pause they are sure.</summary>
    public int Doubtful;
    /// <summary>Bytes after which the line paused.</summary>
    public HashSet<int> Pauses = [];
    /// <summary>The bytes as text, not printable ones as dots.</summary>
    public string Text => string.Create(Bytes.Length, Bytes, static (to, from) =>
    {
        for (var i = 0; i < to.Length; i++)
            to[i] = from[i] is >= 32 and < 127 or 10 or 13 or 9 ? (char)from[i] : '.';
    });

    public override string ToString() => Told();

    /// <summary>limit: characters of the data shown.</summary>
    public string Told(bool hex = false, int limit = 400) =>
        $"uart {Units.Si(Baud, "Bd")}{(Measured > 0 && Math.Abs(Measured / Baud - 1) > 0.02 ? $" ( the line runs at {Units.Si(Measured, "Bd")}, {Units.Fixed((Measured / Baud - 1) * 100, 1)}% off )" : "")} {Format}{(Invert ? " inverted" : "")}: {Bytes.Length} bytes, {Errors} {(Errors == 1 ? "error" : "errors")}, " +
        $"levels {Units.Volts(Low)}..{Units.Volts(High)}{(SamplesPerBit < 5 ? " WARNING: few samples per bit, raise the rate" : "")}" +
        (Doubtful == 0 ? "" : Doubtful < Bytes.Length ? $"\nthe record began inside the stream: the first {Doubtful} bytes may be wrong" :
            "\nno pause on the line: where a byte begins is a guess, check against the text") +
        $"\n{(Words != null ? Nine(limit) : Show.Bytes(Bytes, hex, limit, Pauses))}" +
        (Bad.Count == 0 ? "" : "\nbad: " + string.Join(", ", Bad.Take(6).Select((n, i) => $"byte {n + 1} ( {Bytes[n]:X2} ){(i < BadTimes.Length ? " at " + Units.Si(BadTimes[i], "s", 5) : "")}")) + (Bad.Count > 6 ? $" and {Bad.Count - 6} more" : "")) +
        (Also == null ? "" : $"\nalso fits {Also}: {AlsoRead()}");

    /// <summary>The data as the other format reads it: seven bits without the parity, or nine with the parity bit on top.</summary>
    internal string AlsoRead()
    {
        if (Also != "9N1")
            return Show.Bytes([.. Bytes.Select(x => (byte)(x & 0x7F))], false, 200, Pauses);
        var odd = Format[1] == 'O' ? 1 : 0;
        return string.Join(' ', Bytes.Select(x => (x | ((int.PopCount(x) ^ odd) & 1) << 8).ToString("X3")));
    }

    // with few bytes a right parity proves little: a ninth data bit reads the same frames
    internal static string? NinthBit((int Data, char Parity, double Stop) format, int words, int errors) =>
        format.Data == 8 && format.Parity is 'E' or 'O' && errors == 0 && words is > 0 and < 20 ? "9N1" : null;

    string Nine(int limit) => string.Join(' ', Words!.Take(limit / 4).Select(w => w.ToString("X3"))) + (Words!.Length > limit / 4 ? $" +{Words.Length - limit / 4} more words ( limit= shows more )" : "");
}

public sealed record I2cMessage(int At, int Address, bool Read, byte[] Data, bool[] Nak, bool Restart, bool Stopped)
{
    /// <summary>Seconds from the trigger.</summary>
    public double Time { get; init; }

    /// <summary>"3C W 00 AF"; "!" marks a byte that was not acknowledged, the address one included.</summary>
    public override string ToString()
    {
        var s = new StringBuilder($"{Address:X2}{(Nak[0] ? "!" : "")} {(Read ? "R" : "W")}");
        for (var i = 0; i < Data.Length; i++)
            s.Append($" {Data[i]:X2}").Append(Nak[i + 1] && !(Read && i == Data.Length - 1) ? "!" : "");
        return s.Append(Stopped ? "" : " (no stop)").ToString();
    }
}

public sealed record SpiTransfer(int At, byte[] Mosi, byte[] Miso)
{
    public double Time { get; init; }

    public override string ToString() => string.Join(" | ", new[]
    {
        Mosi.Length > 0 ? "mosi " + Convert.ToHexString(Mosi) : "",
        Miso.Length > 0 ? "miso " + Convert.ToHexString(Miso) : "",
    }.Where(x => x.Length > 0));
}

/// <summary>What a logic line does: a level, or edges, the shortest pulse and the beat.</summary>
public sealed record LogicLine(int Line, int? Level, int Edges, double? MinPulse, double? Freq, double? Duty)
{
    /// <summary>Pulses of one or two samples: the line may be faster than what was taken.</summary>
    public bool Coarse { get; init; }

    public override string ToString() => Level is { } level ? $"d{Line}={level}" :
        $"d{Line} edges={Edges}{(Freq is { } f ? $" f={Units.Si(f, "Hz")} duty={Units.Fixed(Duty!.Value * 100, 1)}%" : "")}" +
        (MinPulse is { } p ? $" min_pulse={Units.Si(p, "s", 3)}" : "") + (Coarse ? " COARSE(pulses of 1-2 samples: raise rate)" : "");
}

public static class Decoders
{
    internal static readonly double[] Bauds = [300, 600, 1200, 2400, 4800, 9600, 10400, 14400, 19200, 28800, 31250, 38400, 57600, 74880, 76800, 100000, 115200, 230400, 250000, 420000, 460800, 500000, 921600, 1_000_000, 1_500_000, 2_000_000, 3_000_000];

    // ------------------------------------------------------------------------------------------- UART

    /// <summary>The level changes of a trace, with a hysteresis around the middle of its swing.</summary>
    internal static (bool First, List<int> Edges) Levels(ReadOnlySpan<float> v, float lo, float hi)
    {
        float up = lo + (hi - lo) * 0.6f, down = lo + (hi - lo) * 0.4f;
        var high = v[0] > (lo + hi) / 2;
        var first = high;
        var edges = new List<int>();
        for (var i = 1; i < v.Length; i++)
            if (high ? v[i] < down : v[i] > up)
            {
                high = !high;
                edges.Add(i);
            }
        return (first, edges);
    }

    /// <summary>
    /// The bit width the pulses speak: the width that makes all of them whole numbers of bits. Lone glitches and the
    /// jitter of a few samples a bit do not move it.
    /// </summary>
    internal static double BitWidth(List<int> edges)
    {
        var alone = new List<int>(edges.Count);
        for (var i = 1; i < edges.Count; i++)
            if (edges[i] - edges[i - 1] >= 3) // one or two samples are a glitch, not a bit
                alone.Add(edges[i] - edges[i - 1]);
        if (alone.Count == 0)
            return 0;
        alone.Sort();
        // the shortest interval that is not a lone one: so many of them lie within a fifth of it
        var need = Math.Max(2, alone.Count / 50);
        double shortest = alone[0];
        for (int i = 0, j = 0; i < alone.Count; i++)
        {
            while (j < alone.Count && alone[j] <= alone[i] * 1.2 + 1)
                j++;
            if (j - i >= need)
            {
                shortest = alone[(i + j - 1) / 2];
                break;
            }
        }

        // intervals between neighbours, and between edges of one direction ( a threshold off the middle does not move these )
        var widths = new List<int>();
        var step = Math.Max(1, edges.Count / 3000);
        for (var i = 2; i < edges.Count; i += step)
        {
            if (edges[i] - edges[i - 1] <= shortest * 14)
                widths.Add(edges[i] - edges[i - 1]);
            if (edges[i] - edges[i - 2] <= shortest * 14)
                widths.Add(edges[i] - edges[i - 2]);
        }
        if (widths.Count == 0)
            return shortest;

        var tried = new List<(double Bit, double Off)>();
        for (var bit = Math.Max(2.5, shortest / 2.6); bit <= shortest * 1.35; bit *= 1.003)
        {
            double sum = 0;
            foreach (var w in widths)
            {
                var n = Math.Round(w / bit);
                var d = n == 0 ? 0.5 : Math.Abs(w / bit - n);
                sum += d * d;
            }
            tried.Add((bit, sum / widths.Count));
        }
        if (tried.Count == 0)
            return shortest;
        // half a bit explains everything a bit does: of the widths that fit about as well, the widest
        var best = tried.Min(t => t.Off);
        var found = tried.Last(t => t.Off <= best * 1.35 + 0.002).Bit;
        // to the bottom of that dip
        var at = tried.FindIndex(t => t.Bit == found);
        while (at > 0 && tried[at - 1].Off < tried[at].Off)
            at--;
        found = tried[at].Bit;

        double width = 0, bits = 0;
        for (var i = 2; i < edges.Count; i++)
        {
            var w = edges[i] - edges[i - 2];
            var k = Math.Round(w / found);
            if (k is >= 1 and <= 14 && Math.Abs(w / found - k) < 0.3) { width += w; bits += k; }
        }
        return bits >= 6 ? width / bits : found;
    }

    /// <summary>The standard speed next to a measured one, if it is near; else the measured one.</summary>
    internal static double Snap(double measured)
    {
        var nearest = Bauds.MinBy(b => Math.Abs(Math.Log(b / measured)));
        return Math.Abs(nearest / measured - 1) < 0.04 ? nearest : Math.Round(measured);
    }

    /// <summary>fmt= of a command: data bits 5..9, parity N E O M S, stop bits 1, 1.5 or 2.</summary>
    internal static (int Data, char Parity, double Stop) Format(string format)
    {
        var f = format.Trim().ToUpperInvariant();
        if (f.Length >= 3 && f[0] is >= '5' and <= '9' && "NEOMS".Contains(f[1]) && f[2..] is "1" or "1.5" or "2")
            return (f[0] - '0', f[1], double.Parse(f[2..], System.Globalization.CultureInfo.InvariantCulture));
        throw new ScopeException($"fmt={format}: not a format of a serial line", "data bits 5..9, parity N E O M S, stop bits 1, 1.5 or 2: fmt=8N1, 7E1, 9N1");
    }

    sealed class Reading
    {
        public readonly List<int> Words = [];
        public readonly List<int> Starts = [];
        public readonly List<int> Bad = [];
        public double Share => Words.Count > 0 ? (double)Bad.Count / Words.Count : 2;
    }

    // the frames of a line read with the fall number `first` taken for the first start bit
    static Reading Frames(List<int> edges, bool startHigh, bool invert, double bit, (int Data, char Parity, double Stop) format, int first, int length)
    {
        var reading = new Reading();
        var (data, parity, stops) = format;
        var checkedAt = 1 + data + (parity == 'N' ? 0 : 1); // the first stop bit
        var next = 0;
        var level = startHigh != invert;
        bool At(double sample)
        {
            while (next < edges.Count && edges[next] <= sample)
            {
                next++;
                level = !level;
            }
            return level;
        }
        double free = 0;
        var falls = 0;
        for (var e = 0; e < edges.Count; e++)
        {
            var rises = ((e & 1) == 0 ? !startHigh : startHigh) != invert; // the level after edge e
            if (rises || falls++ < first)
                continue;
            var start = edges[e];
            if (start < free)
                continue;
            if (start + bit * (checkedAt + 0.6) >= length)
                break;
            if (At(start + bit * 0.5))
                continue; // a glitch
            int value = 0, ones = 0;
            for (var i = 0; i < data; i++)
                if (At(start + bit * (1.5 + i)))
                {
                    value |= 1 << i;
                    ones++;
                }
            var wrong = false;
            if (parity != 'N')
            {
                var p = At(start + bit * (1.5 + data)) ? 1 : 0;
                wrong = parity switch { 'E' => ((ones + p) & 1) != 0, 'O' => ((ones + p) & 1) != 1, 'M' => p != 1, _ => p != 0 };
            }
            var stop = At(start + bit * (checkedAt + 0.5)) && (stops < 2 || start + bit * (checkedAt + 1.6) >= length || At(start + bit * (checkedAt + 1.5)));
            if (wrong || !stop)
                reading.Bad.Add(reading.Words.Count);
            reading.Words.Add(value);
            reading.Starts.Add(start);
            free = start + bit * (checkedAt + 0.5);
        }
        return reading;
    }

    // a capture may begin within a byte: of the falls of the first two frames the one that reads with the fewest errors
    static Reading Best(List<int> edges, bool startHigh, bool invert, double bit, (int Data, char Parity, double Stop) format, int length)
    {
        var best = Frames(edges, startHigh, invert, bit, format, 0, length);
        // a whole frame of rest before the first start bit: it is a start bit, nothing to guess
        var fall = edges.Count > 0 && startHigh != invert ? edges[0] : edges.Count > 1 ? edges[1] : 0;
        if (startHigh != invert && fall >= bit * (2.5 + format.Data + (format.Parity == 'N' ? 0 : 1)))
            return best;
        for (var f = 1; best.Bad.Count > 0 && f < 12; f++)
        {
            var other = Frames(edges, startHigh, invert, bit, format, f, length);
            if (other.Words.Count > 0 && other.Words.Count >= best.Words.Count - 2 && other.Share < best.Share)
                best = other;
        }
        return best;
    }

    // every byte of 8N1 with a right parity in its high bit and text below it: a 7 bit line with parity reads so too
    static string? SevenBit(List<int> words)
    {
        if (words.Count < 4 || !words.Any(w => w > 0x7F))
            return null;
        var (even, odd) = (true, true);
        foreach (var w in words)
        {
            var p = int.PopCount(w) & 1;
            even &= p == 0;
            odd &= p == 1;
            if ((w & 0x7F) is not (>= 32 and < 127 or 10 or 13 or 9))
                return null;
        }
        return even ? "7E1" : odd ? "7O1" : null;
    }

    /// <summary>
    /// UART from a trace. What is not given is found: the speed from the pulses, the parity and the polarity by the
    /// reading with the fewest errors. A format is data bits 5..9, parity N E O M S, stop 1, 1.5 or 2: "8N1", "7E1".
    /// </summary>
    public static Uart Uart(ReadOnlySpan<float> v, double rate, double? baud = null, string? format = null, bool? invert = null)
    {
        (int Data, char Parity, double Stop)? asked = format is { Length: > 0 } ? Format(format) : null;
        // levels that spikes and ringing do not move; pulses of one sample are no bits
        var (lo, hi) = Bus.RobustLevels(v);
        if (hi - lo < 0.3f)
            throw new ScopeException("no UART traffic seen: the line does not move", "check the source ( ch1, d0 .. d15 )");
        var line = Bus.Digitize(v, minSwing: 0.3);
        var bit = baud is { } given ? rate / given : BitWidth([.. line.Edges.Select(e => (int)Math.Round(e))]);
        // noise at the edges: a pulse under a third of a bit is none
        if (bit > 6)
            line = Bus.Deglitch(line, bit * 0.34);
        var startHigh = line.First;
        var edges = line.Edges.Select(e => (int)Math.Round(e)).ToList();
        if (bit < 2.9)
            throw new ScopeException(bit == 0 ? "no UART traffic seen on this line" : $"too few samples per bit ( {Units.Fixed(bit, 1)} at {Units.Si(rate, "Hz")} )", "take the capture with a higher rate= or a shorter span=");
        var measured = BitWidth(edges) is > 0 and var seen ? rate / seen : 0;
        // a given speed is taken as it is; a found one is named by its standard and read at what the sender really does
        var speed = baud ?? Snap(rate / bit);
        if (baud != null && measured > 0 && Math.Abs(measured / speed - 1) < 0.04)
            bit = rate / measured;
        else if (baud != null)
            bit = rate / speed;

        Reading? best = null;
        (int Data, char Parity, double Stop) chosen = (8, 'N', 1);
        var bestInvert = false;
        var bestScore = double.MaxValue;
        // a line that rested longer than a whole byte has shown its rest level: a low rest is an inverted line
        var rest = line.Pulses(true).Where(p => p.Width > bit * 12.5).OrderByDescending(p => p.Width).Select(p => (bool?)!p.High).FirstOrDefault();
        foreach (var inv in invert is { } i ? [i] : new[] { false, true })
            foreach (var shape in asked is { } a ? [a] : new (int Data, char Parity, double Stop)[] { (8, 'N', 1), (8, 'E', 1), (8, 'O', 1) })
            {
                var r = Best(edges, startHigh, inv, bit, shape, v.Length);
                // inverted is the rare one: where nothing says it, it has to read clearly better; a parity has to earn itself
                var score = r.Share + (invert != null ? 0 : rest is { } low ? low == inv ? 0 : 0.1 : inv ? 0.1 : 0) + (shape.Parity == 'N' ? 0 : 0.001);
                if (r.Words.Count > 0 && score < bestScore)
                    (best, chosen, bestInvert, bestScore) = (r, shape, inv, score);
            }
        if (best == null)
            throw new ScopeException("no whole UART byte in the record", "take a longer record ( span ) or record()");
        // a pause of a whole frame sets the framing right whatever came before it
        var length = bit * (1 + chosen.Data + (chosen.Parity == 'N' ? 0 : 1) + chosen.Stop);
        var pauses = new HashSet<int>();
        var sure = best.Starts.Count > 0 && best.Starts[0] >= length ? 0 : best.Words.Count;
        for (var i = 1; i < best.Starts.Count; i++)
        {
            var idle = best.Starts[i] - best.Starts[i - 1] - length;
            if (idle >= bit)
                pauses.Add(i - 1);
            if (idle >= length * 0.9)
                sure = Math.Min(sure, i);
        }
        return new Uart
        {
            Doubtful = sure,
            Pauses = pauses,
            Baud = speed,
            Measured = measured,
            Format = FormattableString.Invariant($"{chosen.Data}{chosen.Parity}{chosen.Stop}"),
            Invert = bestInvert,
            Bytes = [.. best.Words.Select(w => (byte)w)],
            Words = chosen.Data == 9 ? [.. best.Words] : null,
            Also = asked != null ? null : chosen.Parity == 'N' ? SevenBit(best.Words) : AdHocScope.Uart.NinthBit(chosen, best.Words.Count, best.Bad.Count),
            Starts = [.. best.Starts],
            Errors = best.Bad.Count,
            Bad = best.Bad,
            Low = lo,
            High = hi,
            SamplesPerBit = bit,
        };
    }

    // ------------------------------------------------------------------------------------------- I2C, SPI, lines

    static int Bit(ushort word, int line) => word >> line & 1;

    public static List<I2cMessage> I2c(ReadOnlySpan<ushort> logic, int scl, int sda)
    {
        var found = new List<I2cMessage>();
        int c = Bit(logic[0], scl), d = Bit(logic[0], sda), bits = 0, value = 0, at = -1;
        var bytes = new List<byte>();
        var nak = new List<bool>();
        var restart = false;

        void Close(bool stopped)
        {
            if (at >= 0 && bytes.Count > 0)
                found.Add(new I2cMessage(at, bytes[0] >> 1, (bytes[0] & 1) == 1, [.. bytes.Skip(1)], [.. nak], restart, stopped));
            at = -1;
        }

        for (var i = 1; i < logic.Length; i++)
        {
            int cc = Bit(logic[i], scl), dd = Bit(logic[i], sda);
            if (c == 1 && cc == 1 && d != dd) // SDA moves while SCL is high: a start or a stop
            {
                if (dd == 0)
                {
                    var again = at >= 0;
                    Close(false);
                    (at, restart) = (i, again);
                    bytes.Clear();
                    nak.Clear();
                    bits = value = 0;
                }
                else
                    Close(true);
            }
            else if (c == 0 && cc == 1 && at >= 0) // SCL rises: a bit
            {
                if (bits == 8)
                {
                    bytes.Add((byte)value);
                    nak.Add(dd == 1);
                    bits = value = 0;
                }
                else
                {
                    value = value << 1 | dd;
                    bits++;
                }
            }
            (c, d) = (cc, dd);
        }
        Close(false);
        return found;
    }

    /// <summary>
    /// The mode the lines show: CPOL from the level the clock rests at ( while CS is high, if there is one ), CPHA from
    /// the edge the data changes after - the leading one: it is read at the trailing one, CPHA 1. Seen false: the data
    /// changes away from the edges or at both, CPHA 0 assumed.
    /// </summary>
    public static (int Mode, bool Seen) SpiMode(ReadOnlySpan<ushort> logic, int clk, int? mosi = null, int? miso = null, int? cs = null)
    {
        int ones = 0, counted = 0;
        foreach (var w in logic)
            if (cs is not { } s || Bit(w, s) == 1)
            {
                counted++;
                ones += Bit(w, clk);
            }
        if (counted == 0)
            foreach (var w in logic)
            {
                counted++;
                ones += Bit(w, clk);
            }
        var idle = ones > counted / 2 ? 1 : 0;
        var edges = new List<int>();
        for (var i = 1; i < logic.Length; i++)
            if (Bit(logic[i], clk) != Bit(logic[i - 1], clk))
                edges.Add(i);
        if (edges.Count < 8)
            return (idle * 2, false);
        var widths = new int[edges.Count - 1];
        for (var i = 1; i < edges.Count; i++)
            widths[i - 1] = edges[i] - edges[i - 1];
        Array.Sort(widths);
        var half = widths[widths.Length / 4];
        int leading = 0, trailing = 0;
        foreach (var line in new[] { mosi, miso })
        {
            if (line is not { } data)
                continue;
            var k = 0;
            for (var i = 1; i < logic.Length; i++)
            {
                if (Bit(logic[i], data) == Bit(logic[i - 1], data))
                    continue;
                while (k < edges.Count && edges[k] <= i)
                    k++;
                // a change follows the edge that drives it, soon after
                if (k == 0 || i - edges[k - 1] > half * 0.7)
                    continue;
                if (Bit(logic[edges[k - 1]], clk) != idle) leading++;
                else trailing++;
            }
        }
        var seen = leading + trailing > 4 && Math.Max(leading, trailing) > (leading + trailing) * 0.75;
        return (idle * 2 + (seen && leading > trailing ? 1 : 0), seen);
    }

    /// <summary>
    /// Words of 8 bits, the high one first unless lsbFirst. mode = CPOL * 2 + CPHA; not given: what the lines show
    /// ( SpiMode ). A transfer ends when CS rises, or without CS when the clock rests four of its periods.
    /// </summary>
    public static (int Mode, List<SpiTransfer> Transfers) Spi(ReadOnlySpan<ushort> logic, int clk, int? mosi = null, int? miso = null, int? cs = null, int? mode = null, bool lsbFirst = false)
    {
        var m = mode ?? SpiMode(logic, clk, mosi, miso, cs).Mode;
        var sampleTo = (m >> 1 ^ m & 1) != 0 ? 0 : 1; // the level the clock turns to at the sampling edge
        var at = new List<int>();
        for (var i = 1; i < logic.Length; i++)
            if (Bit(logic[i], clk) != Bit(logic[i - 1], clk) && Bit(logic[i], clk) == sampleTo)
                at.Add(i);
        var pause = int.MaxValue;
        if (at.Count > 1)
        {
            var gaps = new int[at.Count - 1];
            for (var i = 1; i < at.Count; i++)
                gaps[i - 1] = at[i] - at[i - 1];
            Array.Sort(gaps);
            pause = gaps[gaps.Length / 2] * 4;
        }
        var transfers = new List<SpiTransfer>();
        List<byte> o = [], n = [];
        int a = 0, b = 0, bits = 0, prev = -1, began = -1;

        void Close()
        {
            if (began >= 0 && (o.Count > 0 || n.Count > 0))
                transfers.Add(new SpiTransfer(began, [.. o], [.. n]));
            o.Clear();
            n.Clear();
            began = -1;
            a = b = bits = 0;
        }

        foreach (var i in at)
        {
            if (cs is { } s && Bit(logic[i], s) == 1)
                continue;
            var fresh = began < 0 || cs == null && i - prev > pause;
            if (!fresh && cs is { } select)
                for (var k = prev; k < i && !fresh; k++)
                    fresh = Bit(logic[k], select) == 1;
            if (fresh)
            {
                Close();
                began = i;
            }
            int x = mosi is { } mo ? Bit(logic[i], mo) : 0, y = miso is { } mi ? Bit(logic[i], mi) : 0;
            if (lsbFirst) { a |= x << bits; b |= y << bits; }
            else { a = a << 1 | x; b = b << 1 | y; }
            if (++bits == 8)
            {
                if (mosi != null) o.Add((byte)a);
                if (miso != null) n.Add((byte)b);
                a = b = bits = 0;
            }
            prev = i;
        }
        Close();
        return (m, transfers);
    }

    public static LogicLine[] Lines(ReadOnlySpan<ushort> logic, int count, double rate)
    {
        var result = new LogicLine[count];
        var periods = new List<int>();
        for (var line = 0; line < count; line++)
        {
            int prev = Bit(logic[0], line), last = -1, edges = 0, min = int.MaxValue, first = -1, lastRise = -1, rises = 0, high = 0, highFirst = 0, highLast = 0;
            periods.Clear();
            for (var i = 1; i < logic.Length; i++)
            {
                var b = Bit(logic[i], line);
                high += b;
                if (b == prev)
                    continue;
                prev = b;
                edges++;
                if (last >= 0)
                    min = Math.Min(min, i - last);
                last = i;
                if (b == 1)
                {
                    if (first < 0) { first = i; highFirst = high; }
                    else periods.Add(i - lastRise);
                    lastRise = i;
                    rises++;
                    highLast = high;
                }
            }
            double? freq = null, duty = null;
            if (rises > 2)
            {
                var mean = (double)(lastRise - first) / (rises - 1);
                if (periods.TrueForAll(p => Math.Abs(p - mean) <= Math.Max(2, mean * 0.05)))
                {
                    freq = rate / mean;
                    duty = (double)(highLast - highFirst) / (lastRise - first);
                }
            }
            result[line] = new LogicLine(line, edges == 0 ? prev : null, edges, min == int.MaxValue ? null : min / rate, freq, duty) { Coarse = min <= 2 };
        }
        return result;
    }
}
