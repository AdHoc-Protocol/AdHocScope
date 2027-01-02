// Buses and codes beyond UART, I2C and SPI, read off any source: a logic line, an analog input or an expression
// ( ch1-ch2 for a differential pair ). CAN is in CanBus.cs, the car links in Car.cs. Pure.

using System.Text;

namespace AdHocScope;

/// <summary>One decoded unit: where it began and ended in samples, what it says, and what is wrong with it.</summary>
public sealed record Decoded(double From, double To, string Text, string? Fault = null, byte[]? Bytes = null);

public static partial class Bus
{
    internal static string Hex(IEnumerable<byte> bytes, int limit = 32)
    {
        var all = bytes as IReadOnlyList<byte> ?? bytes.ToArray();
        return string.Join(' ', all.Take(limit).Select(b => b.ToString("X2"))) + (all.Count > limit ? $" +{all.Count - limit}" : "");
    }

    /// <summary>The decoded units as text, their times, and the faults as places to show.</summary>
    public static Report Told(Capture c, string head, IReadOnlyList<Decoded> units, int limit = 40)
    {
        var faults = units.Count(u => u.Fault != null);
        var report = new Report().Line($"{head}: {units.Count} found, {faults} with faults" + (units.Count > limit ? $", the first {limit} shown ( limit= )" : ""));
        var shown = 0;
        foreach (var u in units)
        {
            var from = c.Time(u.From);
            var place = new Place(from, c.Time(u.To), Text: u.Fault ?? u.Text);
            if (shown++ < limit)
                report.Line($"{Report.At(from)} {u.Text}{(u.Fault != null ? "  !! " + u.Fault : "")}");
            if (u.Fault != null && report.Places.Count < 16)
                report.Places.Add(place);
        }
        return report;
    }

    // ------------------------------------------------------------------------------------------- 1-Wire

    public static Decoded[] OneWire(Capture c, string source)
    {
        var d = Digitize(c[source], glitch: Math.Max(1.6, c.Rate * 0.4e-6)); // a slot is 1 us at least
        var us = c.Rate / 1e6;
        if (us < 0.3)
            throw new ScopeException("1-wire: the rate is too low", "rate=1m or more");
        var found = new List<Decoded>();
        var bytes = new List<byte>();
        double from = -1, to = 0, resetEnd = -1;
        var present = false;
        int value = 0, bits = 0;

        void Close()
        {
            if (from < 0)
                return;
            found.Add(Transaction(from, to, present, bytes));
            bytes.Clear();
            value = bits = 0;
            from = -1;
            present = false;
        }

        foreach (var p in d.Pulses().Where(p => !p.High))
        {
            var width = p.Width / us;
            if (width >= 400)
            {
                Close();
                (from, to, resetEnd) = (p.From, p.To, p.To);
                continue;
            }
            if (from < 0)
                continue;
            if (resetEnd >= 0)
            {
                var after = (p.From - resetEnd) / us;
                resetEnd = -1;
                if (after < 80 && width is > 50 and < 300)
                {
                    present = true;
                    to = p.To;
                    continue;
                }
            }
            to = p.To;
            if (width > 130)
                continue;
            value |= (width < 15 ? 1 : 0) << bits;
            if (++bits == 8)
            {
                bytes.Add((byte)value);
                value = bits = 0;
            }
        }
        Close();
        return [.. found];
    }

    static Decoded Transaction(double from, double to, bool present, List<byte> b)
    {
        var text = new StringBuilder($"reset {(present ? "presence" : "NO PRESENCE")} {Hex(b)}");
        string? fault = present ? null : "no device answered the reset: wiring, power, pull-up of 4.7k";
        var at = 0;
        void Rom(int start)
        {
            var rom = b.Skip(start).Take(8).ToArray();
            text.Append($" ( rom family {rom[0]:X2} )");
            if (Crc(rom.AsSpan(0, 7), 8, 0x31, 0, true, 0) != rom[7])
                fault ??= "CRC of the ROM code wrong";
        }
        if (b.Count > 0)
        {
            switch (b[0])
            {
                case 0x33:
                    text.Append(" read-rom");
                    if (b.Count >= 9) Rom(1);
                    at = 9;
                    break;
                case 0x55:
                    text.Append(" match-rom");
                    if (b.Count >= 9) Rom(1);
                    at = 9;
                    break;
                case 0xCC: text.Append(" skip-rom"); at = 1; break;
                case 0xF0: text.Append(" search-rom"); at = b.Count; break;
                case 0xEC: text.Append(" alarm-search"); at = b.Count; break;
            }
            if (at > 0 && at < b.Count)
            {
                text.Append(b[at] switch { 0x44 => " convert-t", 0xBE => " read-scratchpad", 0x4E => " write-scratchpad", 0x48 => " copy-scratchpad", 0xB4 => " read-power", _ => "" });
                if (b[at] == 0xBE && b.Count >= at + 10)
                {
                    var pad = b.Skip(at + 1).Take(9).ToArray();
                    if (Crc(pad.AsSpan(0, 8), 8, 0x31, 0, true, 0) != pad[8])
                        fault ??= "CRC of the scratchpad wrong";
                    else
                    {
                        var degrees = (short)(pad[0] | pad[1] << 8) / 16.0;
                        text.Append($" = {Units.Fixed(degrees, 2)}C ( as DS18B20 )");
                        if (degrees == 85)
                            fault ??= "85C is the value after power-on: no conversion was run, or the supply dropped during it";
                    }
                }
            }
        }
        return new Decoded(from, to, text.ToString(), fault, [.. b]);
    }

    // ------------------------------------------------------------------------------------------- infrared ( NEC )

    /// <summary>The output of an IR receiver: marks are low, as it rests high; an inverted one is read the same. The mark is
    /// told by the space that follows its leader, not by the level the line rests at: a record with little quiet around
    /// a frame holds the leader itself longest.</summary>
    public static Decoded[] Nec(Capture c, string source)
    {
        var d = Digitize(c[source], glitch: Math.Max(1.6, c.Rate * 100e-6)); // no mark or space is under 500 us
        var ms = c.Rate / 1000;
        var p = d.Pulses().ToArray();
        var found = new List<Decoded>();
        for (var i = 0; i + 1 < p.Length; i++)
        {
            if (p[i].Width < 7 * ms || p[i].Width > 11 * ms)
                continue;
            var space = p[i + 1].Width / ms;
            if (space is > 1.7 and < 2.8)
            {
                found.Add(new Decoded(p[i].From, p[i + 1].To, "repeat"));
                continue;
            }
            if (space is < 3.5 or > 5.5)
                continue;
            uint word = 0;
            var bits = 0;
            var at = i + 2;
            for (; bits < 32 && at + 1 < p.Length && p[at].Width < 1.0 * ms; at += 2, bits++)
                word |= (p[at + 1].Width > 1.1 * ms ? 1u : 0u) << bits;
            var b = new[] { (byte)word, (byte)(word >> 8), (byte)(word >> 16), (byte)(word >> 24) };
            var plain = (b[0] ^ b[1]) == 0xFF;
            found.Add(new Decoded(p[i].From, p[Math.Min(at, p.Length - 1)].To,
                bits < 32 ? $"{bits} bits {Hex(b)}" : $"address {(plain ? b[0].ToString("X2") : $"{b[1]:X2}{b[0]:X2}")} command {b[2]:X2}",
                bits < 32 ? "cut short" : (b[2] ^ b[3]) != 0xFF ? "the command and its inverse do not match" : null, b));
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- addressable LEDs

    public static Decoded[] Ws2812(Capture c, string source)
    {
        var us = c.Rate / 1e6;
        if (us < 5)
            throw new ScopeException($"ws2812: {Units.Si(c.Rate, "Hz")} cannot tell its pulses of 0.4 and 0.8 us apart", "rate=8m or more");
        var d = Digitize(c[source], glitch: 1.4);
        var found = new List<Decoded>();
        var bytes = new List<byte>();
        double from = -1, to = 0;
        int value = 0, bits = 0, odd = 0;
        void Close()
        {
            if (bytes.Count > 0)
            {
                var colors = Enumerable.Range(0, bytes.Count / 3).Select(i => $"#{bytes[3 * i + 1]:X2}{bytes[3 * i]:X2}{bytes[3 * i + 2]:X2}").ToArray();
                found.Add(new Decoded(from, to, $"{colors.Length} leds: {string.Join(' ', colors.Take(16))}{(colors.Length > 16 ? " ..." : "")}",
                    bytes.Count % 3 != 0 || bits != 0 ? $"{bytes.Count * 8 + bits} bits are not whole leds of 24" : odd > 0 ? $"{odd} pulses out of the timing" : null, [.. bytes]));
            }
            bytes.Clear();
            value = bits = odd = 0;
            from = -1;
        }
        foreach (var p in d.Pulses(true))
        {
            if (!p.High)
            {
                if (p.Width > 40 * us)
                    Close();
                continue;
            }
            var width = p.Width / us;
            if (from < 0)
                from = p.From;
            to = p.To;
            if (width is < 0.2 or > 1.2)
                odd++;
            value = value << 1 | (width > 0.6 ? 1 : 0);
            if (++bits == 8)
            {
                bytes.Add((byte)value);
                value = bits = 0;
            }
        }
        Close();
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- line codes

    public const string Codes = "nrz nrzi man ( IEEE: rising is 1 ) man-thomas diffman pwm";

    /// <summary>The bits of a line code, a burst an entry. The rate of the bits is found when not given.</summary>
    public static (double BitRate, List<(double From, double To, List<byte> Bits)> Bursts) Bits(Capture c, string source, string code, double? rate = null, double? level = null)
    {
        var d = Digital.Of(c[source], level);
        if (d.Edges.Count < 2)
            throw new ScopeException("bi: under two edges", "a longer record");
        var biphase = code is "man" or "man-ieee" or "man-thomas" or "diffman";
        var unit = d.Shortest;
        if (rate is { } given)
            unit = c.Rate / given / (biphase ? 2 : 1);
        else if (code != "pwm")
        {
            // the mean of the widths that are near the shortest, then of all that are a whole number of it
            var widths = d.Pulses().Select(p => p.Width).ToArray();
            var near = widths.Where(w => w < unit * 1.4).ToArray();
            if (near.Length > 0)
                unit = near.Average();
            var whole = widths.Where(w => w < unit * 6 && Math.Abs(w / unit - Math.Round(w / unit)) < 0.25).ToArray();
            if (whole.Length > 0)
                unit = whole.Sum() / whole.Sum(w => Math.Round(w / unit));
        }
        if (unit < 2)
            throw new ScopeException($"bi: {Units.Fixed(unit, 1)} samples in the shortest width", "raise rate=");

        var periods = d.Edges.Count > 3 ? d.Edges.Skip(2).Select((e, i) => e - d.Edges[i]).Order().ElementAt((d.Edges.Count - 2) / 2) : unit * 2;
        var silence = code == "pwm" ? periods * 2.5 : biphase ? unit * 3.5 : unit * 12;
        var bursts = new List<(double, double, List<byte>)>();
        var idle = d.Idle;
        for (var start = 0; start < d.Edges.Count;)
        {
            var end = start;
            while (end + 1 < d.Edges.Count && d.Edges[end + 1] - d.Edges[end] < silence)
                end++;
            var bits = new List<byte>();
            if (code == "pwm")
            {
                var active = !idle;
                for (var i = start; i <= end; i++)
                    if (d.At(d.Edges[i] + 0.01) == active && i + 1 < d.Edges.Count)
                    {
                        var on = d.Edges[i + 1] - d.Edges[i];
                        var period = i + 2 <= end ? d.Edges[i + 2] - d.Edges[i] : periods;
                        bits.Add((byte)(on > period / 2 ? 1 : 0));
                    }
            }
            else
            {
                var levels = new List<byte>();
                for (var i = start; i < end; i++)
                {
                    var k = Math.Max(1, (int)Math.Round((d.Edges[i + 1] - d.Edges[i]) / unit));
                    var high = (byte)(d.At(d.Edges[i] + 0.01) ? 1 : 0);
                    for (var j = 0; j < Math.Min(k, 64); j++)
                        levels.Add(high);
                }
                levels.Add((byte)(d.At(d.Edges[end] + 0.01) ? 1 : 0)); // what follows the last edge: one unit of it is sure
                if (biphase)
                {
                    // where the pairs begin: the way of pairing that breaks the rule least
                    var shifted = new List<byte>(levels.Count + 1) { (byte)(1 - levels[0]) };
                    shifted.AddRange(levels);
                    int Broken(List<byte> l) => Enumerable.Range(0, l.Count / 2).Count(i => l[2 * i] == l[2 * i + 1]);
                    var pairs = Broken(levels) <= Broken(shifted) ? levels : shifted;
                    if (pairs.Count % 2 != 0)
                        pairs.Add((byte)(1 - pairs[^1]));
                    for (var i = 0; i + 1 < pairs.Count; i += 2)
                        bits.Add(code switch
                        {
                            "diffman" => (byte)(pairs[i] != (i > 0 ? pairs[i - 1] : idle ? 1 : 0) ? 0 : 1),
                            "man-thomas" => pairs[i],
                            _ => pairs[i + 1],
                        });
                }
                else if (code == "nrzi")
                    for (var i = 0; i < levels.Count; i++)
                        bits.Add((byte)(levels[i] == (i > 0 ? levels[i - 1] : idle ? 1 : 0) ? 1 : 0));
                else if (code == "nrz")
                    bits.AddRange(levels);
                else
                    throw new ScopeException($"bi: unknown code {code}", "code=" + Codes);
            }
            bursts.Add((d.Edges[start], d.Edges[end] + unit, bits));
            start = end + 1;
        }
        return (c.Rate / (code == "pwm" ? periods : unit * (biphase ? 2 : 1)), bursts);
    }

    public static byte[] Pack(IReadOnlyList<byte> bits, bool lsbFirst = false)
    {
        var o = new byte[bits.Count / 8];
        for (var i = 0; i < o.Length * 8; i++)
            if (bits[i] != 0)
                o[i / 8] |= (byte)(1 << (lsbFirst ? i % 8 : 7 - i % 8));
        return o;
    }

    public static Decoded[] LineCode(Capture c, string source, string code, out double bitRate, double? rate = null, bool lsbFirst = false, double? level = null)
    {
        var (found, bursts) = Bits(c, source, code, rate, level);
        bitRate = found;
        return [.. bursts.Select(b => new Decoded(b.From, b.To,
            $"{b.Bits.Count} bits {string.Concat(b.Bits.Take(64))}{(b.Bits.Count > 64 ? "..." : "")}" +
            (b.Bits.Count >= 8 ? $" = {Hex(Pack(b.Bits, lsbFirst))} ( {(lsbFirst ? "lsb" : "msb")} first )" : ""), Bytes: Pack(b.Bits, lsbFirst)))];
    }

    // ------------------------------------------------------------------------------------------- Ethernet

    /// <summary>10BASE-T frames: Manchester, preamble, addresses, type, check sum. Needs 40 MS/s or more.</summary>
    public static Decoded[] Ethernet(Capture c, string source)
    {
        if (c.Rate < 40e6)
            throw new ScopeException($"eth: {Units.Si(c.Rate, "Hz")} is too slow for 10BASE-T ( 20 MBd )", "40 MS/s or more; a capture of another device: file=x.csv");
        var (_, bursts) = Bits(c, source, "man", 10e6);
        var found = new List<Decoded>();
        foreach (var (from, to, bits) in bursts)
        {
            var start = -1;
            for (var i = 0; i + 8 <= bits.Count && start < 0; i++)
                if (bits[i] == 1 && bits[i + 1] == 0 && bits[i + 2] == 1 && bits[i + 3] == 0 && bits[i + 4] == 1 && bits[i + 5] == 0 && bits[i + 6] == 1 && bits[i + 7] == 1)
                    start = i + 8;
            if (start < 0)
            {
                if (bits.Count > 4) // a link pulse is shorter
                    found.Add(new Decoded(from, to, $"{bits.Count} bits", "no start of frame delimiter"));
                continue;
            }
            var b = Pack([.. bits.Skip(start)], lsbFirst: true);
            if (b.Length < 18)
            {
                found.Add(new Decoded(from, to, $"{b.Length} bytes {Hex(b)}", "too short for a frame", b));
                continue;
            }
            // what the burst ends with may run a few bytes past the frame: the check sum says where it ends
            var length = b.Length;
            var good = false;
            for (var n = b.Length; n >= Math.Max(18, b.Length - 3) && !good; n--)
                if (Crc(b.AsSpan(0, n - 4), 32, 0x04C11DB7, 0xFFFFFFFF, true, 0xFFFFFFFF) == (uint)(b[n - 4] | b[n - 3] << 8 | b[n - 2] << 16 | b[n - 1] << 24))
                    (length, good) = (n, true);
            string Mac(int at) => string.Join(':', b.Skip(at).Take(6).Select(x => x.ToString("X2")));
            var type = b[12] << 8 | b[13];
            var what = $"{Mac(6)} > {Mac(0)} type {type:X4} len {length}";
            var (data, end) = (14, length - 4); // what is shown of it: of IPv4 what UDP or TCP carry
            if (type == 0x0800 && length >= 38)
            {
                var protocol = b[23];
                var next = 14 + (b[14] & 15) * 4;
                what += $" IPv4 {b[26]}.{b[27]}.{b[28]}.{b[29]} > {b[30]}.{b[31]}.{b[32]}.{b[33]} {(protocol == 6 ? "tcp" : protocol == 17 ? "udp" : protocol == 1 ? "icmp" : $"proto {protocol}")}";
                end = Math.Min(end, 14 + (b[16] << 8 | b[17])); // a short packet is padded out to the frame
                data = next;
                if (protocol is 6 or 17 && next + 8 <= end)
                {
                    what += $" ports {b[next] << 8 | b[next + 1]} > {b[next + 2] << 8 | b[next + 3]}";
                    data = next + (protocol == 17 ? 8 : next + 13 <= end ? (b[next + 12] >> 4) * 4 : 20);
                }
                data = Math.Min(data, end);
            }
            else if (type == 0x0806 && length >= 46)
            {
                what += $" ARP {(b[21] == 1 ? "who-has" : "is-at")} {b[38]}.{b[39]}.{b[40]}.{b[41]} tell {b[28]}.{b[29]}.{b[30]}.{b[31]}";
                end = data; // all of it is told
            }
            var carried = b.AsSpan(data, Math.Max(0, end - data)).ToArray();
            var readable = carried.Length > 3 && carried.Count(x => x is >= 32 and < 127 or 10 or 13) >= carried.Length * 9 / 10;
            found.Add(new Decoded(from, to, what + (carried.Length == 0 ? "" : $" data {carried.Length} bytes {(readable ? $"\"{new string([.. carried.Take(64).Select(x => x is >= 32 and < 127 ? (char)x : '.')])}{(carried.Length > 64 ? "..." : "")}\"" : Hex(carried, 24))}"),
                good ? null : "frame check sum ( FCS ) wrong", b[..length]));
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- over UART

    /// <summary>The bytes of a UART line cut at the pauses of at least so many character times.</summary>
    public static List<(int From, int To, byte[] Bytes)> Frames(Uart u, double rate, double pause)
    {
        var character = u.SamplesPerBit * u.FrameBits;
        var frames = new List<(int, int, byte[])>();
        var first = 0;
        for (var i = 1; i <= u.Bytes.Length; i++)
            if (i == u.Bytes.Length || u.Starts[i] - u.Starts[i - 1] - character > pause * character)
            {
                frames.Add((u.Starts[first], (int)(u.Starts[i - 1] + character), u.Bytes[first..i]));
                first = i;
            }
        return frames;
    }

    public static (Uart Line, Decoded[] Frames) Modbus(Capture c, string source, double? baud = null, string? format = null)
    {
        var u = c.Uart(source, baud, format);
        // 3.5 characters; over 19200 Bd the silence is fixed at 1.75 ms
        var pause = u.Baud > 19200 ? 1.75e-3 * u.Baud / 11 : 3.5;
        return (u, ModbusSaid(c, [.. Frames(u, c.Rate, Math.Max(1.5, pause * 0.8))]));
    }

    internal const string NotJudged = "answer not judged";

    // what every frame says: request and response told apart, the data of an answer named by the addresses of its request
    static Decoded[] ModbusSaid(Capture c, List<(int From, int To, byte[] Bytes)> frames)
    {
        var said = new Decoded[frames.Count];
        (int Slave, int Function, int Address, int Count, byte[] Data, int Index)? asked = null;
        var unanswered = new List<int>();
        var answers = 0;
        var slowest = 0.0; // the longest a slave took to begin its answer
        static int Word(ReadOnlySpan<byte> d, int at) => d[at] << 8 | d[at + 1];
        static string Words(ReadOnlySpan<byte> d, int? from)
        {
            var told = new List<string>();
            for (var i = 0; i + 1 < d.Length && told.Count < 16; i += 2)
                told.Add(from is { } a ? $"0x{a + i / 2:X4}={Word(d, i):X4}" : $"{Word(d, i):X4}");
            return string.Join(' ', told) + (d.Length / 2 > 16 ? " ..." : "");
        }
        for (var i = 0; i < frames.Count; i++)
        {
            var f = frames[i];
            var b = f.Bytes;
            if (b.Length < 4)
            {
                said[i] = new Decoded(f.From, f.To, Hex(b), "too short for a Modbus RTU frame", b);
                continue;
            }
            var computed = Crc(b.AsSpan(0, b.Length - 2), 16, 0x8005, 0xFFFF, true, 0);
            var sent = (uint)(b[^2] | b[^1] << 8);
            int slave = b[0], function = b[1] & 0x7F;
            var name = function switch
            {
                1 => "read coils", 2 => "read discrete inputs", 3 => "read holding registers", 4 => "read input registers",
                5 => "write coil", 6 => "write register", 15 => "write coils", 16 => "write registers", _ => $"function {function:X2}",
            };
            var data = b.AsSpan(2, b.Length - 4).ToArray();
            var text = $"slave {slave} {name}";
            string? fault = computed == sent ? null : $"CRC wrong: {sent:X4} sent, {computed:X4} computed";
            var pending = asked is { } p && p.Slave == slave && p.Function == function ? asked : null;
            void Request(int address, int count)
            {
                if (fault != null)
                    return;
                if (asked is { Slave: not 0 } old)
                    unanswered.Add(old.Index);
                asked = (slave, function, address, count, data, i);
            }
            void Response()
            {
                if (fault != null)
                    return;
                answers++;
                if (pending is { } heard)
                {
                    slowest = Math.Max(slowest, (f.From - frames[heard.Index].To) / c.Rate);
                    asked = null;
                }
            }
            if ((b[1] & 0x80) != 0 && data.Length >= 1)
            {
                text += $" EXCEPTION {data[0]} ( {data[0] switch { 1 => "illegal function", 2 => "illegal data address", 3 => "illegal data value", 4 => "device failure", 6 => "busy", _ => "?" }} )";
                Response();
                fault ??= "the slave answered with an exception";
            }
            else if (function is >= 1 and <= 4 && data.Length >= 2 && data[0] == data.Length - 1 &&
                     (data.Length != 4 || pending is { } q && data[0] == (function <= 2 ? (q.Count + 7) / 8 : 2 * q.Count)))
            {
                var values = data.AsSpan(1);
                if (function >= 3)
                    text += $" response: regs {Words(values, pending?.Address)}{(pending == null ? " ( no request seen: addresses unknown )" : "")}";
                else if (pending is { } ask)
                {
                    var on = Enumerable.Range(0, Math.Min(ask.Count, values.Length * 8)).Where(k => (data[1 + k / 8] >> k % 8 & 1) != 0).Select(k => ask.Address + k).ToArray();
                    text += $" response: from {ask.Address} count {ask.Count}, on: {(on.Length == 0 ? "none" : string.Join(' ', on.Take(24)) + (on.Length > 24 ? " ..." : ""))}";
                }
                else
                    text += $" response: bits {Hex(data.AsSpan(1).ToArray())} ( no request seen )";
                Response();
            }
            else if (function is >= 1 and <= 4 && data.Length == 4)
            {
                text += $" request: from {Word(data, 0)} count {Word(data, 2)} ( 0x{Word(data, 0):X4} )";
                Request(Word(data, 0), Word(data, 2));
            }
            else if (function is 5 or 6 && data.Length == 4)
            {
                var value = function == 5 ? Word(data, 2) == 0xFF00 ? "on" : Word(data, 2) == 0 ? "off" : $"{Word(data, 2):X4}" : $"{Word(data, 2)}";
                var echo = pending is { } w && w.Data.AsSpan().SequenceEqual(data);
                text += $" {Word(data, 0)} = {value} {(echo ? "( done )" : "( request )")}";
                if (echo)
                    Response();
                else
                    Request(Word(data, 0), 1);
            }
            else if (function is 15 or 16 && data.Length >= 6 && data[4] == data.Length - 5)
            {
                var values = data.AsSpan(5);
                text += $" request: from {Word(data, 0)} count {Word(data, 2)} = {(function == 16 ? Words(values, null) : Hex(values.ToArray()))}";
                Request(Word(data, 0), Word(data, 2));
            }
            else if (function is 15 or 16 && data.Length == 4)
            {
                text += $" response: {Word(data, 2)} written from {Word(data, 0)}";
                Response();
            }
            else
                text += $" data {Hex(data)}";
            // a damaged answer is an answer: the request before it was heard
            if (computed != sent && pending != null)
                asked = null;
            said[i] = new Decoded(f.From, f.To, text, fault, b);
        }
        if (answers > 0) // with one direction of the line only, nothing is ever answered
        {
            foreach (var i in unanswered)
                said[i] = said[i] with { Fault = $"no answer from slave {frames[i].Bytes[0]}" };
            if (asked is { Slave: not 0 } last)
            {
                // silence far longer than any answer took is no answer; less proves nothing: the capture ended first
                var left = (c.Count - said[last.Index].To) / c.Rate;
                said[last.Index] = left > Math.Max(0.2, 5 * slowest)
                    ? said[last.Index] with { Fault = $"no answer from slave {frames[last.Index].Bytes[0]} ( {Units.Si(left, "s", 2)} of silence )" }
                    : said[last.Index] with { Text = said[last.Index].Text + $" ( {NotJudged}: the capture ends {Units.Si(left, "s", 2)} after it{(slowest > 0 ? $", answers here began within {Units.Si(slowest, "s", 2)}" : "")} )" };
            }
        }
        return said;
    }

    // the fields of a sentence that say something; a place, in degrees and minutes as receivers write it, in degrees too
    static string Fields(string sentence)
    {
        var fields = sentence.Split(',');
        var told = new List<string>();
        for (var f = 0; f < fields.Length; f++)
        {
            var value = fields[f];
            if (value.Length == 0)
                continue;
            var side = f + 1 < fields.Length ? fields[f + 1] : "";
            var dot = value.IndexOf('.');
            if (f > 0 && side is "N" or "S" or "E" or "W" && dot is 4 or 5 && value.All(x => x == '.' || char.IsAsciiDigit(x)) &&
                double.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out var both))
            {
                var whole = Math.Floor(both / 100);
                var degrees = (whole + (both - whole * 100) / 60) * (side is "S" or "W" ? -1 : 1);
                told.Add($"{value} {side} = {Units.Fixed(degrees, 6)}°");
                f++;
            }
            else
                told.Add(value);
        }
        return string.Join(", ", told);
    }

    public static (Uart Line, Decoded[] Sentences) Nmea(Capture c, string source, double? baud = null)
    {
        var u = c.Uart(source, baud);
        var found = new List<Decoded>();
        for (var i = 0; i < u.Bytes.Length; i++)
        {
            if (u.Bytes[i] is not ((byte)'$' or (byte)'!'))
                continue;
            var end = i + 1;
            while (end < u.Bytes.Length && u.Bytes[end] is not (13 or 10))
                end++;
            if (end == u.Bytes.Length)
                break;
            var line = Encoding.ASCII.GetString(u.Bytes, i, end - i);
            var star = line.LastIndexOf('*');
            var sum = 0;
            for (var k = 1; k < (star < 0 ? line.Length : star); k++)
                sum ^= line[k];
            var good = star >= 0 && line[(star + 1)..].Equals(sum.ToString("X2"), StringComparison.OrdinalIgnoreCase);
            var check = star < 0 ? "no checksum" : good ? "checksum ok" : $"checksum error, {sum:X2} computed";
            found.Add(new Decoded(u.Starts[i], u.Starts[end - 1] + u.SamplesPerBit * 10, $"{Fields(star < 0 ? line : line[..star])}, {check}",
                good ? null : star < 0 ? "nothing to check it by" : "the sentence is damaged"));
            i = end;
        }
        return (u, [.. found]);
    }

    public static Decoded[] Dmx(Capture c, string source)
    {
        var v = c[source];
        var d = Digitize(v, glitch: Math.Max(1.6, c.Rate * 1.5e-6)); // a bit is 4 us
        var us = c.Rate / 1e6;
        var breaks = d.Pulses().Where(p => !p.High && p.Width > 80 * us).ToArray();
        var found = new List<Decoded>();
        for (var i = 0; i < breaks.Length; i++)
        {
            var from = (int)breaks[i].To;
            var to = i + 1 < breaks.Length ? (int)breaks[i + 1].From : v.Length;
            var lead = (int)(48 * us);
            var piece = new float[lead + to - from];
            Array.Fill(piece, d.High, 0, lead);
            Array.Copy(v, from, piece, lead, to - from);
            var b = Decoders.Uart(piece, c.Rate, 250_000, "8N1", false).Bytes;
            if (b.Length == 0)
                continue;
            var used = Enumerable.Range(1, b.Length - 1).Where(k => b[k] != 0).Select(k => $"{k}={b[k]}").ToArray();
            found.Add(new Decoded(breaks[i].From, to, $"start code {b[0]:X2}, {b.Length - 1} channels, not zero: {string.Join(' ', used.Take(16))}{(used.Length > 16 ? " ..." : "")}", Bytes: b));
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- check sums

    /// <summary>A CRC of any width to 32; reflected: both the input and the result, as in Modbus.</summary>
    public static uint Crc(ReadOnlySpan<byte> data, int width, uint poly, uint init, bool reflected, uint xorOut)
    {
        static uint Mirror(uint x, int bits)
        {
            uint r = 0;
            for (var i = 0; i < bits; i++)
                r |= (x >> i & 1) << (bits - 1 - i);
            return r;
        }
        var top = 1u << (width - 1);
        var mask = width == 32 ? 0xFFFFFFFF : (1u << width) - 1;
        var crc = init;
        foreach (var one in data)
        {
            var x = reflected ? Mirror(one, 8) : one;
            for (var i = 7; i >= 0; i--)
            {
                var feed = ((crc & top) != 0 ? 1u : 0u) ^ (x >> i & 1);
                crc = (crc << 1) & mask;
                if (feed != 0)
                    crc ^= poly;
            }
        }
        return ((reflected ? Mirror(crc, width) : crc) ^ xorOut) & mask;
    }

    static uint Sum(ReadOnlySpan<byte> d)
    {
        uint s = 0;
        foreach (var x in d)
            s += x;
        return s;
    }

    delegate uint Check(ReadOnlySpan<byte> data);

    static readonly (string Name, int Size, Check Of)[] Sums =
    [
        ("sum8", 1, d => Sum(d) & 0xFF),
        ("sum8 two's complement", 1, d => (0u - Sum(d)) & 0xFF),
        ("sum8 inverted", 1, d => ~Sum(d) & 0xFF),
        ("xor8", 1, d => { uint s = 0; foreach (var x in d) s ^= x; return s; }),
        ("crc8 ( poly 07 )", 1, d => Crc(d, 8, 0x07, 0, false, 0)),
        ("crc8-itu", 1, d => Crc(d, 8, 0x07, 0, false, 0x55)),
        ("crc8-maxim", 1, d => Crc(d, 8, 0x31, 0, true, 0)),
        ("crc8-j1850", 1, d => Crc(d, 8, 0x1D, 0xFF, false, 0xFF)),
        ("crc8-autosar", 1, d => Crc(d, 8, 0x2F, 0xFF, false, 0xFF)),
        ("crc8-dvbs2 ( CRSF )", 1, d => Crc(d, 8, 0xD5, 0, false, 0)),
        ("sum16", 2, d => Sum(d) & 0xFFFF),
        ("fletcher16", 2, d => { uint a = 0, b = 0; foreach (var x in d) { a = (a + x) % 255; b = (b + a) % 255; } return b << 8 | a; }),
        ("crc16-modbus", 2, d => Crc(d, 16, 0x8005, 0xFFFF, true, 0)),
        ("crc16-arc", 2, d => Crc(d, 16, 0x8005, 0, true, 0)),
        ("crc16-ccitt-false", 2, d => Crc(d, 16, 0x1021, 0xFFFF, false, 0)),
        ("crc16-xmodem", 2, d => Crc(d, 16, 0x1021, 0, false, 0)),
        ("crc16-kermit", 2, d => Crc(d, 16, 0x1021, 0, true, 0)),
        ("crc16-x25", 2, d => Crc(d, 16, 0x1021, 0xFFFF, true, 0xFFFF)),
        ("crc32", 4, d => Crc(d, 32, 0x04C11DB7, 0xFFFFFFFF, true, 0xFFFFFFFF)),
        ("crc32c", 4, d => Crc(d, 32, 0x1EDC6F41, 0xFFFFFFFF, true, 0xFFFFFFFF)),
    ];

    public static uint? CheckOf(string name, ReadOnlySpan<byte> data) => Array.Find(Sums, s => s.Name.Split(' ')[0] == name) is { Of: { } of } ? of(data) : null;
    public static int CheckSize(string name) => Array.Find(Sums, s => s.Name.Split(' ')[0] == name).Size;

    /// <summary>Which check sum the last bytes of every frame are: tried over the common ones.</summary>
    public static Report FindCrc(IReadOnlyList<byte[]> frames)
    {
        var usable = frames.Where(f => f.Length >= 3).ToArray();
        var report = new Report();
        if (usable.Length == 0)
            return report.Line("crc: no frame of three bytes or more");
        report.Line($"crc: {usable.Length} frames");
        var found = 0;
        foreach (var (name, size, of) in Sums)
            for (var skip = 0; skip <= 3; skip++) // an address, a length, a start mark that the sum leaves out
                foreach (var low in size == 1 ? new[] { false } : new[] { false, true })
                {
                    int met = 0, long_ = 0;
                    foreach (var f in usable)
                    {
                        if (f.Length < skip + size + 1)
                            continue;
                        long_++;
                        uint sent = 0;
                        for (var i = 0; i < size; i++)
                            sent |= (uint)f[f.Length - size + i] << 8 * (low ? i : size - 1 - i);
                        if (of(f.AsSpan(skip, f.Length - size - skip)) == sent)
                            met++;
                    }
                    // all of them, or most: a damaged frame among them is what one looks for
                    if (met > 0 && (met == long_ || met >= 2 && met >= long_ * 0.6))
                    {
                        found++;
                        report.Line($"  match: {name}{(size > 1 ? low ? ", low byte first" : ", high byte first" : "")}{(skip > 0 ? $", the first {skip} bytes not covered" : "")}" +
                                    (met < long_ ? $" - in {met} of {long_} frames, the others are damaged or of another kind" : ""));
                    }
                }
        if (found == 0)
            report.Line($"no common check sum fits ( tried, over all bytes and without the first 1..3: {string.Join(", ", Sums.Select(s => s.Name.Split(' ')[0]).Distinct())} ): it may cover other bytes, or be a length or a counter");
        else if (usable.Length < 3)
            report.Line("few frames: a match may be by chance, check on more of them");
        return report;
    }
}
