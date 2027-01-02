// Which protocol is on a line, for the links whose check sums prove it: each source, and ch1-ch2 as a differential
// pair, is tried with the decoders, and only frames with a right CRC or check sum count. So an answer is no guess.

namespace AdHocScope;

/// <summary>A protocol found on a source, what proves it and the command that reads it. Checked: check sums or CRCs are
/// right; else the frames are only read whole.</summary>
public sealed record Protocol(string Source, string Name, string Proof, string Command, bool Checked = true);

public static class Probe
{
    // the first of these that proves itself names the line
    static readonly (string Name, Func<Capture, string, (string Proof, string Command)?> Try)[] Tries =
    [
        ("CAN", (c, s) =>
        {
            var read = Bus.CanFrames(c, s);
            var good = read.Frames.Count(f => f.Fault == null || f.Fault.StartsWith("no ack"));
            return good > 0 && good * 3 >= read.Frames.Length * 2
                ? ($"{Units.Si(read.Rate, "bit/s")}{(read.DataRate > 0 ? $" / {Units.Si(read.DataRate, "bit/s")} FD" : "")}, {good} frames with a right CRC",
                    string.Create(Invariant, $"ca {s} bitrate={read.Rate:0}") + (read.DataRate > 0 ? string.Create(Invariant, $" dbitrate={read.DataRate:0}") : "")) : null;
        }),
        ("FlexRay", (c, s) =>
        {
            if (!s.Contains('-') || c.Rate < 60e6)
                return null;
            var (rate, frames) = Bus.FlexRay(c, s);
            var good = frames.Count(f => f.Fault == null);
            return good > 0 ? ($"{Units.Si(rate, "bit/s")}, {good} frames with a right CRC", $"fx {s}") : null;
        }),
        ("LIN", (c, s) =>
        {
            var (baud, frames) = Bus.Lin(c, s);
            if (baud > 25_000)
                return null; // LIN ends at 20 kBd: a fast clock reads like frames now and then
            var good = frames.Count(f => f.Fault is null or "no slave answered");
            return good > 0 && frames.Any(f => f.Fault == null) && good * 2 >= frames.Length ? ($"{Units.Si(baud, "Bd")}, {good} frames with a sync, a right identifier and check sum", $"ln {s}") : null;
        }),
        ("SENT", (c, s) =>
        {
            var read = Bus.Sent(c, s);
            var good = read.Frames.Count(f => f.Good);
            return good >= 4 && good * 5 >= read.Frames.Length * 4 ? ($"tick {Units.Si(read.Tick, "s", 3)}, {good} messages with a right CRC", $"sj {s}") : null;
        }),
        ("J1850", (c, s) =>
        {
            var (pwm, frames) = Bus.J1850(c, s);
            var good = frames.Count(f => f.Fault == null);
            return good > 0 && good * 3 >= frames.Length * 2 ? ($"{(pwm ? "PWM" : "VPW")}, {good} frames with a right CRC", $"j8 {s}") : null;
        }),
        ("USB PD", (c, s) =>
        {
            var (messages, _) = Bus.UsbPd(c, s);
            var good = messages.Count(m => m.Fault == null);
            return good > 0 ? ($"{good} packets with a right CRC32", $"pd {s}") : null;
        }),
        ("K-line", (c, s) =>
        {
            var read = Bus.KLineRead(c, s);
            var good = read.Frames.Count(f => f.Fault == null && f.Bytes!.Length >= 5);
            return good >= 2 && good * 3 >= read.Frames.Length * 2 ? ($"{Units.Si(read.Baud, "Bd")}, {good} frames with a right check sum", string.Create(Invariant, $"kl {s} baud={read.Baud:0}")) : null;
        }),
        ("HDMI CEC", (c, s) =>
        {
            var got = Bus.Cec(c, s);
            return got.Count(m => m.Fault == null) > 0 ? ($"{got.Length} messages", $"hd {s}") : null;
        }),
        ("DHT sensor", (c, s) =>
        {
            c = Head(c);
            var got = Bus.Dht(c, s);
            var good = got.Count(m => m.Fault == null);
            return good > 0 ? ($"{good} readings with a right check sum", $"dh {s}") : null;
        }),
        ("10BASE-T", (c, s) =>
        {
            var good = c.Rate >= 40e6 ? Bus.Ethernet(Head(c), s).Count(f => f.Fault == null) : 0;
            return good > 0 ? ($"{good} frames with a right FCS", $"et {s}") : null;
        }),
        ("serial", Serial),
    ];

    static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;

    // these carry no check sum: their frames read whole is all there is
    static bool Unsummed(string name, string proof) => name == "HDMI CEC" ||
        name == "serial" && (proof.StartsWith("DMX", StringComparison.Ordinal) || proof.StartsWith("SBUS", StringComparison.Ordinal) || proof.StartsWith("MIDI", StringComparison.Ordinal));

    // some frames prove a link as well as all of them: of a long record the start is enough for the costly tries
    static Capture Head(Capture c) => c.Count > 2_000_000 ? c.Slice(0, 2_000_000) : c;

    // what runs over a serial line and proves itself: by the speed the line shows
    static (string Proof, string Command)? Serial(Capture c, string s)
    {
        c = Head(c);
        var u = c.Uart(s);
        if (u.Bytes.Length < 4)
            return null;
        static int Sound(Decoded[] units) => units.Count(f => f.Fault == null);
        bool Near(double baud) => Math.Abs(u.Baud / baud - 1) < 0.03;
        if (Near(420_000) || Near(416_666))
            return Sound(Bus.Crsf(c, s).Frames) is var frames and >= 2 ? ($"CRSF, {frames} frames with a right CRC", $"cf {s}") : null;
        if (Near(250_000) && u.Errors > 0 && Bus.Dmx(c, s) is { Length: > 0 } dmx && dmx[0].Bytes is [0, ..] first && first.Length > 24)
            return ($"DMX512, {dmx.Length} packets of {first.Length - 1} channels", $"dx {s}");
        if (Near(100_000) && u.Invert)
            return Sound(Bus.Sbus(c, s).Frames) is var frames and >= 2 ? ($"SBUS, {frames} frames", $"sb {s}") : null;
        // MIDI has no check sum: its speed and every byte in a whole message prove it
        if (Near(31_250) && u is { Errors: 0, Invert: false } && Bus.Midi(c, s) is { Length: >= 4 } midi && midi.All(m => m.Fault == null))
            return ($"MIDI, {midi.Length} messages", $"mi {s}");
        if (u.Errors * 20 > u.Bytes.Length)
            return null;
        if (u.Bytes.AsSpan().Contains((byte)'$') && Sound(Bus.Nmea(c, s).Sentences) is var sentences and > 0)
            return ($"NMEA at {Units.Si(u.Baud, "Bd")}, {sentences} sentences with a right check sum", string.Create(Invariant, $"nm {s} baud={u.Baud:0}"));
        var modbus = Bus.Modbus(c, s).Frames;
        var good = Sound(modbus);
        return good >= 2 && good * 3 >= modbus.Length * 2 ? ($"Modbus RTU at {Units.Si(u.Baud, "Bd")} {u.Format}, {good} frames with a right CRC", string.Create(Invariant, $"mb {s} baud={u.Baud:0} fmt={u.Format}")) : null;
    }

    /// <summary>sources: none - every input, ch1-ch2 where there are two, the logic lines that move.</summary>
    public static List<Protocol> Protocols(Capture c, params string[] sources)
    {
        var list = sources.Length > 0 ? [.. sources] : new List<string>();
        if (list.Count == 0)
        {
            if (c.Channels.Count >= 2)
                list.Add("ch1-ch2");
            list.AddRange(c.Channels.Select(x => x.Name));
            if (c.Logic != null)
                list.AddRange(Enumerable.Range(0, Math.Min(c.LogicLines, 8)).Select(i => $"d{i}"));
        }
        // two inputs that both move may be the two wires of one bus
        if (list.Contains("ch1") && list.Contains("ch2") && !list.Contains("ch1-ch2"))
            list.Insert(0, "ch1-ch2");
        if (list.Contains("ch1-ch2") && !(Moves(c, "ch1") && Moves(c, "ch2")))
            list.Remove("ch1-ch2");
        var found = new List<Protocol>();
        var mirrored = list.Contains("ch1-ch2") && Mirrored(c);
        foreach (var source in list.Where(s => !OneBeat(c, s)))
            foreach (var (name, probe) in Tries)
            {
                try
                {
                    if (probe(c, source) is not { } hit)
                        continue;
                    // a wire of the pair that spoke the same language adds nothing. Two wires that do not mirror each
                    // other are no pair: the one that speaks alone is the bus, the difference only carried it along
                    var pair = source is "ch1" or "ch2" && sources.Length == 0 ? found.Find(p => p.Source == "ch1-ch2" && p.Name == name) : null;
                    if (pair != null && !mirrored)
                        found.Remove(pair);
                    if (pair == null || !mirrored)
                        found.Add(new Protocol(source, name, hit.Proof, hit.Command, !Unsummed(name, hit.Proof)));
                    break;
                }
                catch (ScopeException)
                {
                    // not this one: a still line, a rate too low, no frame
                }
            }
        return found;
    }

    // pulses all of one width that all come at one distance are a clock, a PWM of one duty: bytes with a right check sum
    // read from it by chance now and then are no link
    static bool OneBeat(Capture c, string source)
    {
        try
        {
            // every pulse counts here: a duty near an end leaves pulses of two samples
            var pulses = Bus.Digitize(c[source], glitch: 0).Pulses(true).Where(p => p.High && p.From > 0).ToArray();
            if (pulses.Length < 8)
                return false;
            static bool Alike(double[] values, double within)
            {
                Array.Sort(values);
                var usual = values[values.Length / 2];
                return values.Count(v => Math.Abs(v - usual) <= Math.Max(within, 0.03 * usual)) >= values.Length * 0.95;
            }
            return Alike([.. pulses.Skip(1).Select((p, i) => (double)(p.From - pulses[i].From))], 2) && Alike([.. pulses.Select(p => (double)p.Width)], 2);
        }
        catch (ScopeException)
        {
            return false;
        }
    }

    // the two wires of a differential bus move against each other
    static bool Mirrored(Capture c)
    {
        var (a, b) = (c["ch1"], c["ch2"]);
        var n = Math.Min(a.Length, b.Length);
        double meanA = 0, meanB = 0, both = 0, squareA = 0, squareB = 0;
        for (var i = 0; i < n; i++)
            (meanA, meanB) = (meanA + a[i], meanB + b[i]);
        (meanA, meanB) = (meanA / n, meanB / n);
        for (var i = 0; i < n; i++)
        {
            double x = a[i] - meanA, y = b[i] - meanB;
            (both, squareA, squareB) = (both + x * y, squareA + x * x, squareB + y * y);
        }
        return both < -0.3 * Math.Sqrt(squareA * squareB);
    }

    static bool Moves(Capture c, string source)
    {
        try
        {
            return Bus.Digitize(c[source]).Edges.Count > 2;
        }
        catch (ScopeException)
        {
            return false;
        }
    }

    /// <summary>What is certain about the lines of a capture, to tell instead of a guess from the shape: the wires of a
    /// bus of several lines, the links their check sums prove. source: only this line, null: all.</summary>
    internal static Dictionary<string, string> Known(Capture c, string? source)
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var buses = Detect.Buses(c);
        foreach (var bus in buses)
        {
            var read = Read(c, bus);
            foreach (var wire in bus.Wires)
                known.TryAdd(wire.Source.ToLowerInvariant(), $"{wire.Name} of {bus}{read} [decoded]\n  next: {Codes.Line(bus.Command)}");
        }
        string[] ask = source == null ? [] : [source];
        foreach (var p in Protocols(c, ask))
        {
            var sure = p.Checked ? "proven" : "decoded";
            if (p.Source == "ch1-ch2")
                foreach (var name in new[] { "ch1", "ch2" })
                    known.TryAdd(name, $"a wire of the pair ch1-ch2: {p.Name} - {p.Proof} [{sure}]\n  next: {p.Command}");
            else
                known.TryAdd(p.Source, $"{p.Name} - {p.Proof} [{sure}]\n  next: {p.Command}");
        }
        // a clock and what goes by it, of no protocol that is known: neither wire is a serial line of its own
        foreach (var (clock, data) in Detect.Pairs(c, null, buses))
        {
            if (known.ContainsKey(clock) || known.ContainsKey(data) || Periodic(c, data))
                continue;
            known.Add(clock, $"a clock, {data} changes in step with it; the protocol is not recognized [unknown]\n  next: {Codes.Of("spi")} clk={clock} mosi={data}; {Codes.Of("parallel")} clk={clock}");
            known.Add(data, $"data in step with the clock on {clock}; the protocol is not recognized [unknown]");
        }
        return known;
    }

    // what the bus carries, read by its decoder
    static string Read(Capture c, BusFound bus)
    {
        string Wire(string key) => bus.Wires.FirstOrDefault(w => w.Key == key)?.Source ?? "";
        try
        {
            if (bus.Id == "i2c")
            {
                var messages = c.I2c(Wire("scl"), Wire("sda"));
                return messages.Length == 0 ? "" : $", {messages.Length} messages, addresses {string.Join(' ', messages.Select(m => $"0x{m.Address:X2}").Distinct().Take(8))}";
            }
            if (bus.Id == "spi")
            {
                var transfers = c.Spi(Wire("clk"), Wire("mosi"), Wire("miso") is { Length: > 0 } i ? i : null, Wire("cs") is { Length: > 0 } s ? s : null, bus.Mode);
                return transfers.Length == 0 ? "" : $", {transfers.Length} transfers of {transfers.Sum(t => t.Mosi.Length)} bytes, mode {bus.Mode}";
            }
        }
        catch (ScopeException)
        {
        }
        return "";
    }

    // a line whose rises come at even distances carries no data: a divider of the clock, the other side of a half bridge
    static bool Periodic(Capture c, string source)
    {
        var bits = Bus.AsLine(c[source]);
        var rises = new List<int>();
        for (var i = 1; i < bits.Length; i++)
            if (bits[i] && !bits[i - 1])
                rises.Add(i);
        if (rises.Count < 4)
            return false;
        var periods = rises.Skip(1).Select((x, i) => x - rises[i]).Order().ToArray();
        var usual = periods[periods.Length / 2];
        return periods.Count(p => Math.Abs(p - usual) <= Math.Max(2, usual / 20)) >= periods.Length * 0.9;
    }

    internal static void Add(Report report, List<Protocol> proven)
    {
        foreach (var p in proven)
            report.Line($"{p.Source}: {p.Name} - {p.Proof} -> {p.Command}");
    }
}
