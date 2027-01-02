// A capture as a script sees it: volts and logic lines with their time, and everything that can be read off them.
// ToString() is the short summary: print a capture, never its samples.

using System.Text;

namespace AdHocScope;

/// <summary>One analog input of a capture. Low and High: the volts of the ends of the converter's scale.</summary>
public sealed record Channel(string Name, float[] Volts, double Low, double High)
{
    /// <summary>Low and High are a window the input was set to, not the rails of a converter a logic signal sits on: a
    /// sample at either end means the signal leaves the window there and is cut.</summary>
    public bool Ranged { get; init; }
    /// <summary>What the values are in: "V", or what the math that made them gives ( "Hz", "V/s" ).</summary>
    public string Unit { get; init; } = "V";
}

public sealed class Capture
{
    /// <summary>Samples of one channel in a second.</summary>
    public double Rate;
    /// <summary>The sample of the trigger point.</summary>
    public int TriggerIndex;
    public bool Triggered;
    /// <summary>A stream recording: the samples that did not come; null: a capture.</summary>
    public long? Lost;
    /// <summary>Where they are missing: the values there are the last ones that came, held - not the signal.</summary>
    public List<(int From, int Count)> Gaps = [];
    /// <summary>What was asked of the instrument, for the text only: "one", "both acq=avg".</summary>
    public string Mode = "";
    public List<Channel> Channels = [];
    /// <summary>One word a sample, a line in a bit; null: no logic inputs in this capture.</summary>
    public ushort[]? Logic;
    public int LogicLines = 8;
    /// <summary>The pack of the instrument it came in, to store it as it was; null: made on the computer.</summary>
    public object? Raw;
    /// <summary>Peak detection: each instant holds two samples, the lowest and the highest.</summary>
    public bool Pairs;
    /// <summary>Of peak detection which of the two samples of an instant came first is not known. Called once where such a
    /// capture is made: they are put so that each goes on from the one before. Then the samples read as a signal does - an
    /// edge is one edge, not a 1 sample glitch before it - and a pulse inside an instant is still there.</summary>
    internal void Chain()
    {
        if (!Pairs)
            return;
        foreach (var channel in Channels)
        {
            var v = channel.Volts;
            if (v.Length < 2)
                continue;
            var last = v[0];
            for (var i = 0; i + 1 < v.Length; i += 2)
            {
                if (Math.Abs(v[i + 1] - last) < Math.Abs(v[i] - last))
                    (v[i], v[i + 1]) = (v[i + 1], v[i]);
                last = v[i + 1];
            }
        }
    }

    /// <summary>Seconds between two samples that may tell something of their own: of pairs those of two instants.</summary>
    public double Resolution => (Pairs ? 2 : 1) / Rate;

    /// <summary>Of peak detection: the signal swings through most of its range within one instant, over half of the
    /// time. It is faster than the points follow: its beat, duty, widths and shape are not in this capture ( its lowest
    /// and highest are ).</summary>
    public bool Faster(float[] v)
    {
        if (!Pairs || v.Length < 32)
            return false;
        var (min, max) = AdHocScope.Measure.Range(v);
        double pp = max - min;
        // noise, and the ripple of a rail that is far from zero, are not a signal that is lost
        if (pp < Math.Max(0.15, 8 * AdHocScope.Measure.CodeStep(v)) || pp < 0.1 * Math.Abs(min + max))
            return false;
        var wide = 0;
        for (var i = 0; i + 1 < v.Length; i += 2)
            if (Math.Abs(v[i + 1] - v[i]) > 0.6 * pp)
                wide++;
        return wide > v.Length / 4;
    }

    /// <summary>The reading of a frequency counter of the instrument set against what this capture shows of the same
    /// source: which of the two is to be believed. how: what the reading was made of; triggering: the instrument
    /// triggers on that source, so the counter counts it as it should.</summary>
    public string Counted(string source, double hz, string how = "", bool triggering = false)
    {
        var seen = Faster(this[source]) ? null : Measure(source).Freq;
        var counter = $"{source}: {Units.Si(hz, "Hz", 7)} ( the counter of the instrument{how}";
        if (seen is not { } f)
        {
            // the edges give nothing: the strongest line of the spectrum still says whether the count can be right
            var v = this[source];
            if (!Faster(v) && global::AdHocScope.Measure.Spectrum(v, Rate) is { F0: { } line, Short: false } && Math.Abs(line.Hz - hz) > 0.05 * line.Hz)
                return $"{source}: {Units.Si(hz, "Hz", 5)} by the counter of the instrument{how} - not to be believed: the strongest line of a capture is " +
                       $"{Units.Si(line.Hz, "Hz", 5)} ( f {source} ); tg level=mid and a time base with several periods, then co";
            return counter + "; not confirmed, this capture shows no frequency to compare with )";
        }
        if (Math.Abs(f - hz) <= 0.02 * f)
            return counter + $"; a capture agrees: {Units.Si(f, "Hz", 5)} )";
        var why = !triggering ? $"it counts only the input the trigger fires on: tg src={source}, then co"
            : !Triggered ? "the trigger does not fire on this input: tg level=mid, then co"
            : hz < f ? $"its gate takes in gaps and missing pulses ( a toothed wheel ): vk {source}, ji {source}"
            : $"it counts extra edges ( noise, ringing ): ji {source}";
        return $"{source}: {Units.Si(f, "Hz", 5)} on a capture; the counter's {Units.Si(hz, "Hz", 5)}{how} do not agree: {why}";
    }

    /// <summary>What to say and do where <see cref="Faster"/> holds.</summary>
    public string FasterText => $"faster than this time base shows ( a point every {Units.Si(Resolution, "s", 2)}, and the signal swings through within one ): " +
                                $"a shorter time base, c span={Units.Si(Seconds / 20, "s", 1)}";

    /// <summary>Its Raw pack holds only a part of these samples: the whole is kept beside its data file.</summary>
    public bool Longer;
    public string Name = "capture";

    public int Count => Channels.Count > 0 ? Channels[0].Volts.Length : Logic?.Length ?? 0;
    public double Seconds => Count / Rate;
    /// <summary>Seconds of the time line at the trigger sample: 0 for a capture by itself; in a recording it places the
    /// capture, so every time told is a time of the recording.</summary>
    public double Offset;
    /// <summary>Seconds of sample i: from the trigger, or from the start of the recording it is a part of.</summary>
    public double Time(double i) => Offset + (i - TriggerIndex) / Rate;
    /// <summary>The sample at a time, the other way round.</summary>
    public double Sample(double seconds) => (seconds - Offset) * Rate + TriggerIndex;
    /// <summary>The same samples with sample 0 at this time of a recording.</summary>
    public Capture Placed(double at)
    {
        var c = (Capture)MemberwiseClone();
        c.Offset = at + TriggerIndex / Rate;
        return c;
    }
    public float[] Ch1 => this["ch1"];
    public float[] Ch2 => this["ch2"];
    /// <summary>The source taken where none is named: the first analog input, else d0.</summary>
    public string Source => Channels.Count > 0 ? Channels[0].Name : "d0";

    /// <summary>
    /// Volts of "ch1", "ch2" ... or of a logic line "d0" ... ( 0 and 3.3 ), or of an expression over them:
    /// "ch1-ch2", "ch1/lp:10k/med:5" ( see <see cref="Signal"/> ).
    /// </summary>
    public float[] this[string source] => source.AsSpan().IndexOfAny("/-+*") < 0 ? Line(source) : Signal.Of(this, source).Values;

    /// <summary>One input as it was taken.</summary>
    public float[] Line(string source)
    {
        if (source.Length > 1 && source[0] is 'd' or 'D' && int.TryParse(source.AsSpan(1), out var line))
        {
            if (Logic == null || line < 0 || line >= LogicLines)
                throw new ScopeException($"no line {source} in this capture", $"{Inputs}; on the instrument logic lines come with mode=logic, or logic=on");
            var v = new float[Logic.Length];
            for (var i = 0; i < v.Length; i++)
                v[i] = (Logic[i] >> line & 1) * 3.3f;
            return v;
        }
        return Channels.Find(c => c.Name.Equals(source, StringComparison.OrdinalIgnoreCase))?.Volts ?? Numbered(source) ??
               throw new ScopeException($"no {source} in this capture",
                   Inputs + (source.ToLowerInvariant() is "ch1" or "ch2" or "ch3" or "ch4" ? $"; an input that is off: ch {source.ToLowerInvariant()} on" : ""));
    }

    // channels may carry other names ( pins ): then ch1, ch2 ... are the first, the second ... Not where all are
    // already named chN: a table with ch2 alone has no ch1
    float[]? Numbered(string source) =>
        !Channels.All(c => c.Name.StartsWith("ch", StringComparison.OrdinalIgnoreCase) && int.TryParse(c.Name.AsSpan(2), out _)) &&
        source.StartsWith("ch", StringComparison.OrdinalIgnoreCase) && int.TryParse(source.AsSpan(2), out var n) && n >= 1 && n <= Channels.Count
            ? Channels[n - 1].Volts : null;

    string Inputs => "it has: " + string.Join(' ', Channels.Select(c => c.Name)) + (Logic != null ? $" d0..d{LogicLines - 1}" : "");

    /// <summary>The measurements of a source. With gaps: levels of the whole, time measurements of the longest stretch without one.</summary>
    public Meas Measure(string? source = null) => Whole(this[source ?? Source]);

    Meas Whole(float[] v)
    {
        if (Gaps.Count == 0)
            return Of(v);
        var (from, to, at) = (0, 0, 0);
        foreach (var (gap, count) in Gaps.Append((From: v.Length, Count: 0)))
        {
            if (gap - at > to - from)
                (from, to) = (at, gap);
            at = gap + count;
        }

        var m = Of(v[from..to]);
        var (min, max) = AdHocScope.Measure.Range(v);
        return m with { Min = min, Max = max, Pp = max - min, Rises = [.. m.Rises.Select(x => x + from)] };
    }

    /// <summary>A gap lies between these samples.</summary>
    bool Broken(double from, double to) => Gaps.Exists(g => from < g.From + g.Count && to > g.From - 1);

    /// <summary>The samples that did not come, and where; "" - all are here.</summary>
    public string GapsText()
    {
        if (Gaps.Count == 0)
            return "";
        var where = string.Join(", ", Gaps.Take(4).Select(g => $"t={Units.Si(Time(g.From), "s", 4)} ( {Units.Si(g.Count / Rate, "s", 3)} )"));
        return $"GAPS: {Gaps.Sum(g => (long)g.Count)} samples did not come, in {Gaps.Count} places: {where}{(Gaps.Count > 4 ? " ..." : "")}. " +
               "What the signal did there is unknown; the flat stretches are not signal";
    }

    // with pairs the beat is measured on their middles: an edge in one pair would count twice. The levels, the mean and
    // the rms are those of the lowest and highest values: the middle of a pair that holds an edge is no level
    Meas Of(float[] v)
    {
        if (!Pairs)
            return AdHocScope.Measure.Of(v, Rate);
        var middle = new float[v.Length / 2];
        for (var i = 0; i < middle.Length; i++)
            middle[i] = (v[2 * i] + v[2 * i + 1]) / 2;
        var m = AdHocScope.Measure.Of(middle, Rate / 2);
        var (min, max) = AdHocScope.Measure.Range(v);
        var raw = AdHocScope.Measure.Of(v, Rate);
        var faster = Faster(v);
        int from = 0, to = middle.Length;
        if (!faster && m.Rises.Length > 1)
            (from, to) = ((int)Math.Ceiling(m.Rises[0]), (int)Math.Ceiling(m.Rises[^1]));
        double sum = 0, square = 0;
        for (var i = 2 * from; i < 2 * to; i++)
        {
            sum += v[i];
            square += (double)v[i] * v[i];
        }
        var (mean, rms) = (sum / (2 * (to - from)), Math.Sqrt(square / (2 * (to - from))));
        if (faster) // no beat: what it shows would be that of the points, not of the signal
            return new Meas { Min = min, Max = max, Pp = max - min, Mean = mean, Rms = rms, Top = raw.Top, Base = raw.Base };
        double? duty = null;
        if (m.Freq != null)
        {
            double mid = (min + (double)max) / 2, half = (max - (double)min) / 2, high = 0;
            for (var i = from; i < to; i++)
            {
                float low = Math.Min(v[2 * i], v[2 * i + 1]), top = Math.Max(v[2 * i], v[2 * i + 1]);
                // an instant that holds an edge is half high, half low
                high += low >= mid ? 1 : top < mid ? 0 : top - low > half ? 0.5 : middle[i] >= mid ? 1 : 0;
            }
            duty = high / (to - from);
        }
        return m with { Min = min, Max = max, Pp = max - min, Mean = mean, Rms = rms, Top = raw.Top, Base = raw.Base, Duty = duty, Rises = [.. m.Rises.Select(x => x * 2)] };
    }
    public Spectrum Spectrum(string? source = null)
    {
        var v = this[source ?? Source];
        if (!Pairs)
            return AdHocScope.Measure.Spectrum(v, Rate);
        if (Faster(v))
            return new Spectrum { Note = $"no spectrum: {source ?? Source} is {FasterText}", Resolution = Rate / v.Length };
        // the lines are those of the middles: the two of a pair in turn would add a line of their own
        var middle = new float[v.Length / 2];
        for (var i = 0; i < middle.Length; i++)
            middle[i] = (v[2 * i] + v[2 * i + 1]) / 2;
        return AdHocScope.Measure.Spectrum(middle, Rate / 2);
    }

    public Uart Uart(string? source = null, double? baud = null, string? format = null, bool? invert = null)
    {
        var u = Decoders.Uart(this[source ?? Source], Rate, baud, format, invert);
        u.BadTimes = [.. u.Bad.Select(i => Time(u.Starts[i]))];
        return u;
    }

    /// <summary>Which buses run on several lines, and on which wires ( <see cref="Detect"/> ); no sources: all of them.</summary>
    public BusFound[] DetectBuses(params string[] sources) => Detect.Buses(this, sources);

    ushort[] Bits => Logic ?? throw new ScopeException("no logic inputs in this capture", "capture with mode=logic, or logic=on");

    public I2cMessage[] I2c(int scl, int sda) => [.. Decoders.I2c(Bits, scl, sda).Select(m => m with { Time = Time(m.At) })];

    public SpiTransfer[] Spi(int clk, int? mosi = null, int? miso = null, int? cs = null, int? mode = null, bool lsbFirst = false) =>
        [.. Decoders.Spi(Bits, clk, mosi, miso, cs, mode, lsbFirst).Transfers.Select(t => t with { Time = Time(t.At) })];

    public LogicLine[] Lines() => Decoders.Lines(Bits, LogicLines, Rate);

    /// <summary>I2C from any two sources: logic lines, analog inputs or expressions.</summary>
    public I2cMessage[] I2c(string scl, string sda)
    {
        var words = Bus.Words(this, out var bit, scl, sda);
        return [.. Decoders.I2c(words, bit[0], bit[1]).Select(m => m with { Time = Time(m.At) })];
    }

    /// <summary>SPI from any sources.</summary>
    public SpiTransfer[] Spi(string clk, string? mosi = null, string? miso = null, string? cs = null, int? mode = null, bool lsbFirst = false)
    {
        var words = Bus.Words(this, out var bit, clk, mosi, miso, cs);
        return [.. Decoders.Spi(words, bit[0], mosi != null ? bit[1] : null, miso != null ? bit[2] : null, cs != null ? bit[3] : null, mode, lsbFirst).Transfers.Select(t => t with { Time = Time(t.At) })];
    }

    /// <summary>What an SPI read is as a whole, told before its rows: the clock while it runs, how long the transfers
    /// are, what the data lines carried.</summary>
    public string SpiSummary(string clk, SpiTransfer[] transfers, bool mosi, bool miso)
    {
        var words = Bus.Words(this, out var bit, clk);
        var rises = new List<double>();
        for (var i = 1; i < words.Length; i++)
            if ((words[i] >> bit[0] & 1) != 0 && (words[i - 1] >> bit[0] & 1) == 0)
                rises.Add(Time(i));
        var told = new List<string>();
        if (rises.Count > 1)
        {
            var periods = rises.Zip(rises.Skip(1), (x, y) => y - x).Order().ToList();
            var period = periods[periods.Count / 2];
            // the mean of the periods inside the bursts: the median alone moves in steps of a sample
            var run = periods.Where(p => p < 1.5 * period).Average();
            told.Add($"clock {Units.Si(1 / run, "Hz", 3)} while it runs");
            var (clocks, odd) = (1, 0);
            for (var i = 1; i <= rises.Count; i++)
                if (i < rises.Count && rises[i] - rises[i - 1] < 4 * period)
                    clocks++;
                else
                {
                    odd += clocks % 8 != 0 ? 1 : 0;
                    clocks = 1;
                }
            if (odd > 0)
                told.Add($"{odd} burst{(odd == 1 ? "" : "s")} of clocks not a multiple of 8");
        }
        if (transfers.Length == 0)
            return string.Join(", ", told);
        int least = transfers.Min(t => Math.Max(t.Mosi.Length, t.Miso.Length)), most = transfers.Max(t => Math.Max(t.Mosi.Length, t.Miso.Length));
        told.Add($"{transfers.Sum(t => Math.Max(t.Mosi.Length, t.Miso.Length))} bytes, {(least == most ? $"{least}" : $"{least}..{most}")} a transfer");
        var lines = new List<string> { string.Join(", ", told) };
        foreach (var (name, on, bytes) in new[] { ("mosi", mosi, transfers.Select(t => t.Mosi)), ("miso", miso, transfers.Select(t => t.Miso)) })
        {
            if (!on)
                continue;
            var all = bytes.SelectMany(b => b).ToList();
            if (all.Count == 0)
                continue;
            if (all.Distinct().Count() == 1)
                lines.Add($"{name}: all {all[0]:X2}" + (all[0] is 0 or 0xFF && all.Count > 2 ? " - nothing drives it, or it is stuck" : ""));
            else
                lines.Add($"{name} first byte of a transfer: " + string.Join(' ', bytes.Where(b => b.Length > 0).GroupBy(b => b[0]).OrderByDescending(g => g.Count()).Take(5)
                    .Select(g => $"{g.Key:X2}x{g.Count()}")) + $", {all.Distinct().Count()} different bytes");
        }
        return string.Join('\n', lines);
    }

    /// <summary>Samples in the shortest pulse of a line that lies between two edges; 0: there is none. Under three of
    /// them a clock is not followed and what is read by it is not to be trusted.</summary>
    public int ShortestPulse(string source)
    {
        var words = Bus.Words(this, out var bit, source);
        int least = 0, since = -1;
        for (var i = 1; i < words.Length; i++)
            if (((words[i] ^ words[i - 1]) >> bit[0] & 1) != 0)
            {
                if (since >= 0 && (least == 0 || i - since < least))
                    least = i - since;
                since = i;
            }
        return least;
    }

    /// <summary>The SPI mode the lines show, and whether they show it at all ( else mode 0 or 2 is assumed ).</summary>
    public (int Mode, bool Seen) SpiMode(string clk, string? mosi = null, string? miso = null, string? cs = null)
    {
        var words = Bus.Words(this, out var bit, clk, mosi, miso, cs);
        return Decoders.SpiMode(words, bit[0], mosi != null ? bit[1] : null, miso != null ? bit[2] : null, cs != null ? bit[3] : null);
    }

    /// <summary>Samples from .. to as a capture of its own.</summary>
    public Capture Slice(int from, int to)
    {
        from = Math.Clamp(from, 0, Count);
        to = Math.Clamp(to, from, Count);
        return new Capture
        {
            Rate = Rate, Offset = Offset, TriggerIndex = TriggerIndex - from, Triggered = Triggered, Mode = Mode, Name = Name, LogicLines = LogicLines, Pairs = Pairs && from % 2 == 0 && to % 2 == 0,
            Channels = [.. Channels.Select(c => c with { Volts = c.Volts[from..to] })],
            Logic = Logic?[from..to],
            Gaps = [.. Gaps.Where(g => g.From < to && g.From + g.Count > from).Select(g => (From: Math.Max(g.From - from, 0), Count: Math.Min(g.From + g.Count, to) - Math.Max(g.From, from)))],
        };
    }

    /// <summary>Filtered on the computer, level 1 .. 4, without ringing: a new capture.</summary>
    public Capture Smoothed(int level) => new()
    {
        Rate = Rate, Offset = Offset, TriggerIndex = TriggerIndex, Triggered = Triggered, Mode = level > 0 ? $"{Mode} smooth={level}".TrimStart() : Mode,
        Name = Name, Logic = Logic, LogicLines = LogicLines, Lost = Lost, Gaps = Gaps, Pairs = Pairs,
        Channels = [.. Channels.Select(c => c with { Volts = Pairs ? SmoothedPairs(c.Volts, level) : AdHocScope.Measure.Smooth(c.Volts, level) })],
    };

    // the lowest and the highest values are smoothed each by themselves: mixed, the smoothing would draw them together
    static float[] SmoothedPairs(float[] v, int level)
    {
        var low = new float[v.Length / 2];
        var high = new float[v.Length / 2];
        for (var i = 0; i < low.Length; i++)
            (low[i], high[i]) = (Math.Min(v[2 * i], v[2 * i + 1]), Math.Max(v[2 * i], v[2 * i + 1]));
        low = AdHocScope.Measure.Smooth(low, level);
        high = AdHocScope.Measure.Smooth(high, level);
        var o = (float[])v.Clone();
        for (var i = 0; i < low.Length; i++)
            (o[2 * i], o[2 * i + 1]) = v[2 * i] <= v[2 * i + 1] ? (low[i], high[i]) : (high[i], low[i]);
        return o;
    }

    // ------------------------------------------------------------------------------------------- text

    /// <summary>What kind of signal a trace is, for the eye of the reader.</summary>
    static string Kind(float[] v, Meas m)
    {
        // a logic signal stays on its two levels nearly all the time
        int on = 0;
        var near = m.Ampl * 0.12;
        foreach (var x in v)
            if (Math.Abs(x - m.Top) <= near || Math.Abs(x - m.Base) <= near)
                on++;
        if (m.Ampl > 0.5 && on > v.Length * 0.9)
            return m.Freq == null ? "digital" : Math.Abs(m.Duty!.Value - 0.5) < 0.05 ? "square" : "pwm";
        if (m.Freq == null)
            return "irregular";
        if (m.Rise is { } r && m.Fall is { } f && (r > 3 * f || f > 3 * r))
            return "sawtooth";
        // by where the values lie, not by the peaks, which noise moves: how much wider the middle 80 % of them spread than
        // the middle 50 % ( sine 1.345, triangle 1.6 ), and their rms against the former ( sine 0.372, triangle 0.361 )
        var q = Dsp.Quantiles(v, 0.1, 0.25, 0.75, 0.9);
        double wide = q[3] - q[0], narrow = q[2] - q[1];
        if (!(narrow > 0))
            return "wave";
        double spread = wide / narrow, form = Math.Sqrt(Math.Max(0, m.Rms * m.Rms - m.Mean * m.Mean)) / wide;
        return spread is > 1.25 and < 1.45 && Math.Abs(form - 0.372) < 0.02 ? "sine" : spread is > 1.5 and < 1.7 && Math.Abs(form - 0.361) < 0.02 ? "triangle" : "wave";
    }

    /// <summary>Of a two level signal without a steady beat: its pulse widths, and the beat it mostly keeps.</summary>
    string Pulses(float[] v, Meas m)
    {
        var mid = (m.Top + m.Base) / 2;
        var two = Digital.Of(v, mid);
        var ups = two.Edges.Where(e => two.At(e + 0.001)).ToList();
        var downs = two.Edges.Where(e => !two.At(e + 0.001)).ToList();
        if (ups.Count < 4 || downs.Count < 4)
            return "";
        List<double> high = [], low = [];
        var d = 0;
        for (var u = 0; u < ups.Count; u++)
        {
            while (d < downs.Count && downs[d] <= ups[u]) d++;
            if (d >= downs.Count) break;
            if (!Broken(ups[u], downs[d])) high.Add((downs[d] - ups[u]) / Rate);
            if (u + 1 < ups.Count && !Broken(downs[d], ups[u + 1])) low.Add((ups[u + 1] - downs[d]) / Rate);
        }
        if (high.Count == 0 || low.Count == 0)
            return "";
        var text = $"\n  pulses: high {Units.Si(high.Min(), "s", 3)}..{Units.Si(high.Max(), "s", 3)}, low {Units.Si(low.Min(), "s", 3)}..{Units.Si(low.Max(), "s", 3)}";
        var periods = new List<double>(ups.Count);
        var starts = new List<double>(ups.Count);
        for (var i = 1; i < ups.Count; i++)
            if (!Broken(ups[i - 1], ups[i]))
            {
                periods.Add((ups[i] - ups[i - 1]) / Rate);
                starts.Add(ups[i - 1]);
            }

        if (periods.Count == 0)
            return text;
        var sorted = periods.Order().ToArray();
        var usual = sorted[sorted.Length / 2];
        var odd = periods.Count(p => Math.Abs(p - usual) > usual * 0.05 + 1.5 / Rate);
        if (odd < periods.Count / 10)
        {
            var first = periods.FindIndex(p => Math.Abs(p - usual) > usual * 0.05 + 1.5 / Rate);
            text += $"; mostly f={Units.Si(1 / usual, "Hz")}, {odd} odd periods" +
                    (first < 0 ? "" : $", the first at t={Units.Si(Time((int)starts[first]), "s", 3)} ( look: wv from= to= )");
        }
        return text;
    }

    /// <summary>The input was AC coupled when this was taken ( the driver wrote it into the mode ).</summary>
    public bool AcCoupled(string source) => $" {Mode} ".Contains($" ac={source} ", StringComparison.OrdinalIgnoreCase);

    /// <summary>One step of the converter on an input: what the data shows of it, where the window is not known.</summary>
    double StepOf(string source, float[] v) => Channels.Find(c => c.Name == source) is { Ranged: true } held
        ? (held.High - held.Low) / 256 : AdHocScope.Measure.CodeStep(v);

    /// <summary>Why the numbers of an input would be numbers of nothing: noise around zero, or what another input puts
    /// on it; null: it has a signal of its own.</summary>
    string? Nothing(string source)
    {
        var channel = Channels.Find(c => c.Name == source);
        if (channel == null || channel.Unit != "V" || AcCoupled(source) || Mode.Contains("derived"))
            return null;
        var (min, max) = AdHocScope.Measure.Range(channel.Volts);
        double pp = max - min, mean = 0;
        foreach (var x in channel.Volts)
            mean += x;
        mean /= Math.Max(1, channel.Volts.Length);
        if (pp < 0.06 || Math.Abs(mean) > 0.25 * pp)
            return null;
        var step = StepOf(source, channel.Volts);
        foreach (var other in Channels.Where(c => c != channel && c.Unit == "V"))
        {
            var (low, high) = AdHocScope.Measure.Range(other.Volts);
            if (pp < 1 && high - low > 15 * pp)
                return $"no signal of its own: {Units.Volts((float)pp)} pp around {Units.Volts((float)mean)}, {(high - low) / pp:0} times smaller than {other.Name}: " +
                       "pickup from it - no voltage there, or the tip touches nothing";
        }
        // only where the step is known from the window of the input: a two level wave of a file has "steps" as large as itself
        return channel.Ranged && pp <= 4.5 * step
            ? $"no signal: {Units.Volts((float)pp)} pp around {Units.Volts((float)mean)} is the noise of this range ( a step is {Units.Volts((float)step)} ): no voltage there, or the tip touches nothing"
            : null;
    }

    // short bursts of fast switching with quiet between, again and again: told as that, not as a wave
    string? Bursts(float[] v)
    {
        if (!Pairs || v.Length < 64)
            return null;
        var (min, max) = AdHocScope.Measure.Range(v);
        double pp = max - min;
        if (pp < 1)
            return null;
        var starts = new List<int>();
        var (busy, last, length) = (0, -100, 0);
        for (var i = 0; i + 1 < v.Length; i += 2)
        {
            if (Math.Abs(v[i + 1] - v[i]) <= 0.6 * pp)
                continue;
            busy++;
            var column = i / 2;
            if (column - last > 8)
                starts.Add(column);
            else if (starts.Count == 1)
                length = column - starts[0] + 1;
            last = column;
        }
        if (starts.Count < 3 || busy > v.Length / 10)
            return null;
        var between = starts.Zip(starts.Skip(1), (a, b) => b - a).Order().ToList();
        var usual = between[between.Count / 2];
        if (between[^1] > 1.2 * usual || between[0] < 0.8 * usual)
            return null;
        var every = usual * 2 / Rate;
        return every < 0.05 ? null : $"bursts of fast switching, {starts.Count} of them, one every {Units.Si(every, "s", 3)}, quiet between: the same again and again " +
                                     "( if it is a signal of a board starting up: it starts over every time, a restart loop )";
    }

    /// <summary>One line about one analog or logic source.</summary>
    public string Describe(string? source = null)
    {
        source ??= Source;
        var (v, unit) = Signal.Of(this, source);
        var m = Whole(v);
        var channel = Channels.Find(c => c.Name == source);
        var s = new StringBuilder(source);
        if (unit != "V") // a frequency, a slope or the like: only its numbers mean something
        {
            string U(double x) => Units.Si(x, unit);
            return s.Append($" min={U(m.Min)} max={U(m.Max)} avg={U(m.Mean)} rms={U(m.Rms)}").ToString();
        }
        var step = unit == "V" && source[0] is not ('d' or 'D') ? StepOf(source, v) : 0;
        var floor = step > 0 && Channels.Find(c => c.Name == source) is { Ranged: true } && m.Pp <= 4.5 * step ? $" ( the floor of this range, a step is {Units.Volts((float)step)}: a ripple under it is not seen; coupling=ac and a finer range show it )" : "";
        if (m.Pp < 0.06)
            s.Append($" flat {Units.Volts(m.Mean)} (noise pp {Units.Volts(m.Pp)})");
        else if (Nothing(source) is { } nothing)
            s.Append($" {nothing}");
        else if (Faster(v))
            s.Append($" lo={Units.Volts(m.Min)} hi={Units.Volts(m.Max)} pp={Units.Volts(m.Pp)} avg={Units.Volts(m.Mean)} rms={Units.Volts(m.Rms)}" +
                     $"\n  NOTE: {source} is {FasterText}; f, duty and shape are not told ( co: the frequency counter )");
        else if ((m.Freq == null || floor.Length > 0) && m.Pp < Math.Max(0.1 * Math.Abs(m.Mean), floor.Length > 0 ? 5 * step : 0) && Math.Abs(m.Mean) > 0.3)
            s.Append($" DC {Units.Volts(m.Mean)}, noise and ripple {Units.Volts(m.Pp)} pp ( lo={Units.Volts(m.Min)} hi={Units.Volts(m.Max)} ){floor}");
        else
        {
            var kind = Kind(v, m);
            s.Append(' ').Append(kind);
            // one pair of crossings in a record that could hold many is a wiggle of noise or ripple, not a period
            var once = m.Freq != null && m.Periods < 2 && m.Period < Seconds / 4;
            if (once)
                s.Append($" f not told ( one short stretch of {Units.Si(m.Period!.Value, "s", 3)} that nothing repeats: f {source} takes the spectrum, or c span=shorter )");
            else if (m.Freq is { } f)
                s.Append($" f={Units.Si(f, "Hz")} T={Units.Si(m.Period!.Value, "s", 4)} duty={Units.Fixed(m.Duty!.Value * 100, 1)}% high={Units.Si(m.WidthPlus!.Value, "s", 4)}");
            s.Append($" lo={Units.Volts(m.Min)} hi={Units.Volts(m.Max)} pp={Units.Volts(m.Pp)} avg={Units.Volts(m.Mean)} rms={Units.Volts(m.Rms)}");
            // the distance between the two levels a switched signal rests on; of another shape there are no such levels
            if (unit == "V" && source[0] is not ('d' or 'D') && kind is "square" or "pwm" or "digital")
                s.Append($" top-base={Units.Volts(m.Ampl)}");
            if (kind is "square" or "pwm" or "digital")
            {
                // under three samples ( of pairs: three instants ) the capture can not tell how fast an edge is
                string Edge(double t) => t >= 3 * Resolution ? Units.Si(t, "s", 3) : "<" + Units.Si(3 * Resolution, "s", 2);
                if (m.Rise is { } rise) s.Append($" tr={Edge(rise)}");
                if (m.Fall is { } fall) s.Append($" tf={Edge(fall)}");
            }
            s.Append(m.Freq != null ? $" periods={m.Periods}" : m.Rises.Length > 0 ? $" rises={m.Rises.Length} (no steady period)" : " no edges");
            // periods that are not even: the viewer tells their average, it is told here too
            if (m.Freq == null && m.Rises.Length > 1 && !Pairs && Gaps.Count == 0)
            {
                // the code of the viewer: a 256th of the scale of the input ( of a table: of its swing )
                var code = channel != null && channel.High - channel.Low < 1e6 ? (channel.High - channel.Low) / 256 : source[0] is 'd' or 'D' ? 3.3 / 256 : m.Pp / 256;
                if (AdHocScope.Measure.Averaged(v, Rate, code) is var (period, duty))
                    s.Append($"\n  uneven periods, on average: f={Units.Si(1 / period, "Hz")} T={Units.Si(period, "s", 4)} duty={Units.Fixed(duty * 100, 1)}% high={Units.Si(period * duty, "s", 4)}");
            }
            if (m.Freq == null && kind == "digital" && m.Rises.Length > 4)
                s.Append(Pulses(v, m));
            if (m.Period is { } p && p * Rate < 8 && !once) s.Append($" COARSE({Units.Fixed(p * Rate, 1)} samples/period)");
            if (m.Freq != null && m.Periods < 2 && !once) s.Append(" SHORT(<2 periods: raise span)");
            // AC coupled a small swing around zero is what a ripple looks like
            if (m.Pp < 0.25 && Math.Abs(m.Mean) < 0.3)
                s.Append(AcCoupled(source) ? floor.Length > 0 ? floor : " ( AC coupled: the ripple )" : " SMALL(pickup? probe connected?)");
            if (Bursts(v) is { } bursts) s.Append($"\n  NOTE: {source} shows {bursts}");
        }
        if (channel != null)
        {
            var one = (channel.High - channel.Low) / 2000;
            if (channel.Ranged)
            {
                // of an input with a window the ends are never signal: every number of a cut wave is of the cut, so it is
                // said in words - a reader of numbers takes them for the signal otherwise
                var (top, bottom) = (m.Max >= channel.High - one, m.Min <= channel.Low + one);
                if (top || bottom)
                    s.Append($"\n  NOTE: {source} leaves its window {Units.Volts(channel.Low)}..{Units.Volts(channel.High)} at the " +
                             $"{(top && bottom ? "top and the bottom" : top ? "top" : "bottom")} and is cut there: the numbers above are of the cut signal. " +
                             $"Widen {(source.Equals("ch2", StringComparison.OrdinalIgnoreCase) ? "range2=" : "range1=")} or move the zero, then capture again");
            }
            else if (!Mode.Contains("derived")) // a computed wave has no input range to be cut by
            {
                // a logic signal sits on the ends of the input by right; a wave that touches one is cut
                var wave = m.Pp < 0.06 || Kind(v, m) is not ("square" or "pwm" or "digital");
                if (wave && m.Max >= channel.High - one) s.Append($" AT TOP {Units.Volts(channel.High)} (clipped?)");
                if (wave && m.Pp >= 0.06 && m.Min <= channel.Low + one && channel.Low < -0.05) s.Append($" AT BOTTOM {Units.Volts(channel.Low)} (clipped?)");
            }
        }
        return s.ToString();
    }

    public override string ToString()
    {
        var s = new StringBuilder($"{Name}: n={Count} fs={Units.Si(Rate, "Hz")} span={Units.Si(Seconds, "s", 3)}{(Mode.Length > 0 ? " mode=" + Mode : "")} ");
        s.Append(Lost is { } lost ? (Mode.Contains("stream") ? $"lost={lost}" : $"stream lost={lost}") : Triggered ? "trig=yes" : "trig=no(auto)");
        if (Logic != null)
        {
            var still = new List<string>();
            foreach (var line in Lines())
                if (line.Level != null) still.Add(line.ToString());
                else s.Append('\n').Append(line);
            if (still.Count > 0) s.Append("\nstill: ").Append(string.Join(' ', still));
        }
        Meas? first = null;
        foreach (var c in Channels)
        {
            s.Append('\n').Append(Describe(c.Name));
            var m = Whole(c.Volts);
            if (first == null)
                first = m;
            else if (Nothing(c.Name) == null && Nothing(Channels[0].Name) == null && AdHocScope.Measure.Phase(first, m) is { } phase)
                s.Append($"\n{c.Name} vs {Channels[0].Name}: phase={(phase > 0 ? "+" : "")}{Units.Fixed(phase, 1)}deg (delay {Units.Si(phase / 360 / first.Freq!.Value, "s", 3)}) gain={Units.Fixed(m.Pp / first.Pp, 3)}");
        }
        if (Gaps.Count > 0)
            s.Append('\n').Append(GapsText());
        return s.ToString();
    }

    /// <summary>The waveform as two rows of digits 0 .. 9, the highest and the lowest sample of each column.</summary>
    public string Wave(string? source = null, int columns = 64, int from = 0, int to = int.MaxValue)
    {
        source ??= Source;
        var (v, unit) = Signal.Of(this, source);
        from = Math.Clamp(from, 0, v.Length - 1);
        to = Math.Clamp(to, from + 1, v.Length);
        var logic = source[0] is 'd' && source.AsSpan().IndexOfAny("/-+*") < 0;
        var (lo, hi) = AdHocScope.Measure.Range(v.AsSpan(from, to - from));
        if (logic) (lo, hi) = (0, 3.3f);
        else if (unit == "V" && hi - lo < 0.1f) (lo, hi) = ((lo + hi) / 2 - 0.05f, (lo + hi) / 2 + 0.05f); // noise is not to fill the scale
        columns = Math.Min(columns, to - from);
        char Digit(float x) => (char)('0' + Math.Clamp((int)Math.Round((x - lo) / (hi - lo == 0 ? 1 : hi - lo) * 9), 0, 9));
        var max = new char[columns];
        var min = new char[columns];
        for (var c = 0; c < columns; c++)
        {
            int a = from + (int)((long)(to - from) * c / columns), b = from + (int)((long)(to - from) * (c + 1) / columns);
            var (bottom, top) = AdHocScope.Measure.Range(v.AsSpan(a, Math.Max(b - a, 1)));
            var lost = Gaps.Exists(g => a >= g.From && Math.Max(b, a + 1) <= g.From + g.Count);
            max[c] = lost ? '.' : Digit(top);
            min[c] = lost ? '.' : Digit(bottom);
        }
        var head = $"{source} {Units.Si((double)(to - from) / columns / Rate, "s", 3)}/col from t={Units.Si(Time(from), "s", 3)}" + (logic ? "" : unit == "V" ? $" 0={Units.Volts(lo)} 9={Units.Volts(hi)}" : $" 0={Units.Si(lo, unit)} 9={Units.Si(hi, unit)}") + (max.Contains('.') ? " .=not received" : "");
        var top1 = new string(max);
        var low1 = new string(min);
        // a gap narrower than a column does not show in the digits: it is told
        var told = Gaps.Exists(g => g.From < to && g.From + g.Count > from) ? "\n" + GapsText() : "";
        return (top1 == low1 ? $"{head}\n{top1}" : $"{head}\nmax {top1}\nmin {low1}") + told;
    }
}

/// <summary>Values as few characters as say them.</summary>
public static class Show
{
    static string Escape(byte b) => b switch
    {
        10 => "\\n", 13 => "\\r", 9 => "\\t", 34 => "\\\"", 92 => "\\\\",
        >= 32 and < 127 => ((char)b).ToString(),
        _ => $"\\x{b:x2}",
    };

    /// <summary>Bytes as text where nearly all print, else as hex; lines that repeat are told once with their count.</summary>
    public static string Bytes(ReadOnlySpan<byte> bytes, bool hex = false, int limit = 400, IReadOnlySet<int>? pauses = null)
    {
        var printable = 0;
        foreach (var b in bytes)
            if (b is >= 32 and < 127 or 10 or 13 or 9)
                printable++;
        if (hex || printable < bytes.Length * 0.9)
        {
            var items = new List<string>();
            var told = 0;
            while (told < bytes.Length && items.Count < limit / 3)
            {
                var n = 1;
                while (told + n < bytes.Length && bytes[told + n] == bytes[told]) n++;
                if (n >= 4) items.Add($"{bytes[told]:X2}*{n}");
                else for (var k = 0; k < n; k++) items.Add(bytes[told].ToString("X2"));
                told += n;
            }
            return string.Join(' ', items) + (told < bytes.Length ? $" +{bytes.Length - told} more" : "");
        }
        var rows = new List<(string Text, int Count, int Size)>();
        var text = new StringBuilder();
        var size = 0;
        void End()
        {
            if (size == 0) return;
            var t = text.ToString();
            if (rows.Count > 0 && rows[^1].Text == t) rows[^1] = (t, rows[^1].Count + 1, rows[^1].Size);
            else rows.Add((t, 1, size));
            text.Clear();
            size = 0;
        }
        for (var i = 0; i < bytes.Length; i++)
        {
            text.Append(Escape(bytes[i]));
            size++;
            if (bytes[i] == 10 || pauses?.Contains(i) == true) End();
        }
        End();
        var output = new StringBuilder();
        var shown = 0;
        foreach (var (row, count, length) in rows)
        {
            var line = $"\"{(row.Length > limit ? row[..limit] + "..." : row)}\"" + (count > 1 ? $" x{count}" : "");
            if (output.Length + line.Length > limit && output.Length > 0) break;
            if (output.Length > 0) output.Append('\n');
            output.Append(line);
            // of a row that is cut only its shown characters count
            shown += row.Length > limit ? Math.Min(limit, length) : count * length;
        }
        if (shown < bytes.Length) output.Append($"\n+{bytes.Length - shown} more bytes ( limit= shows more; grep= since= until= narrow )");
        return output.ToString();
    }
}
