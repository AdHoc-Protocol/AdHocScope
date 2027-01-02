// The links of boards and models, read off any source: SWD, I2S, DShot, SBUS, CRSF, DHT11 / DHT22, servo pulses,
// Wiegand, PS/2, MDIO, MIDI, JTAG, USB at low speed, RC5 and a parallel bus. Each gives what it found, one unit a message with what is wrong with it; the commands of the
// same names and `packets` tell them. Pure.

namespace AdHocScope;

/// <summary>What an I2S line carried: the words of both channels as signed numbers of Bits bits, a frame an index, and
/// the frames as units with their places. FrameRate - frames a second ( the sample rate of the sound ).</summary>
public sealed record I2sAudio(double FrameRate, int Bits, int[] Left, int[] Right, Decoded[] Frames)
{
    public override string ToString() => $"i2s {Units.Si(FrameRate, "Hz")}, {Bits} bits: {Left.Length} frames\nleft {Level(Left, Bits)}\nright {Level(Right, Bits)}";

    internal static string Level(int[] v, int bits)
    {
        if (v.Length == 0)
            return "-";
        double square = 0;
        var (min, max) = (v[0], v[0]);
        foreach (var x in v)
        {
            square += (double)x * x;
            min = Math.Min(min, x);
            max = Math.Max(max, x);
        }
        var full = Math.Pow(2, bits - 1);
        string Db(double a) => a <= 0 ? "-inf dBFS" : Units.Fixed(20 * Math.Log10(a / full), 1) + " dBFS";
        return $"{min}..{max}, peak {Db(Math.Max(-(double)min, max))}, rms {Db(Math.Sqrt(square / v.Length))}";
    }
}

public static partial class Bus
{
    /// <summary>The commands of this file.</summary>
    internal static readonly string[] Wired = ["swd", "i2s", "dshot", "sbus", "crsf", "dht", "servo", "wiegand", "ps2", "mdio", "midi", "jtag", "usb", "rc5", "parallel"];

    // a line that may rest through the whole capture: then it has no edges
    static Digital Rest(Capture c, string source)
    {
        var v = c[source];
        if (Digital.Moves(v))
            return Digital.Of(v);
        var high = v.Length > 0 && v[0] > 1.4f;
        return new Digital { First = high, Length = v.Length, Low = high ? 0 : v.Length > 0 ? v[0] : 0, High = high ? v[0] : 3.3f, Mid = 1.4f };
    }

    // the edges of a clock that go to this level
    static List<double> EdgesTo(Digital d, bool high) => [.. d.Edges.Where(e => d.At(e + 0.001) == high)];

    // the middle of the sorted values
    static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
    }

    // ------------------------------------------------------------------------------------------- SWD

    /// <summary>ARM serial wire debug: every request with its acknowledge and data, line resets and the switch from
    /// JTAG. Data is taken before each rising edge of the clock. turn: clocks of the turnaround ( 1 unless set in the
    /// target ). Bytes of a unit: the request, then the word, the low byte first.</summary>
    public static Decoded[] Swd(Capture c, string clk, string dio, int turn = 1)
    {
        if (turn is < 1 or > 4)
            throw new ScopeException("swd: turn= is 1..4 clocks");
        var at = EdgesTo(Digital.Of(c[clk]), true);
        var line = Rest(c, dio);
        var n = at.Count;
        var bit = new byte[n];
        for (var i = 0; i < n; i++)
            bit[i] = (byte)(line.At(at[i] - 0.5) ? 1 : 0);

        uint Word(int from, int count)
        {
            uint v = 0;
            for (var k = 0; k < count; k++)
                v |= (uint)bit[from + k] << k;
            return v;
        }

        var found = new List<Decoded>();
        uint select = 0;
        for (var i = 0; i < n;)
        {
            var ones = i;
            while (ones < n && bit[ones] == 1)
                ones++;
            if (ones - i >= 50)
            {
                found.Add(new Decoded(at[i], at[ones - 1], $"line reset ( {ones - i} clocks )"));
                i = ones;
                continue;
            }
            if (i + 16 <= n && Word(i, 16) is 0xE79E or 0xE73C)
            {
                found.Add(new Decoded(at[i], at[i + 15], Word(i, 16) == 0xE79E ? "switch JTAG to SWD ( E79E )" : "switch SWD to JTAG ( E73C )"));
                i += 16;
                continue;
            }
            // a request: start, APnDP, RnW, two bits of the address, their parity, stop 0, park 1
            if (bit[i] == 0 || i + 11 + turn > n || bit[i + 6] != 0 || bit[i + 7] != 1 || ((bit[i + 1] + bit[i + 2] + bit[i + 3] + bit[i + 4]) & 1) != bit[i + 5])
            {
                i++;
                continue;
            }
            bool ap = bit[i + 1] == 1, read = bit[i + 2] == 1;
            var address = (int)(Word(i + 3, 2) << 2);
            var request = (byte)Word(i, 8);
            var ack = Word(i + 8 + turn, 3);
            var targetSelect = !ap && !read && address == 0xC; // no target answers it, the data follows as if one did
            if (ack is not (1 or 2 or 4 or 7) && !targetSelect)
            {
                i++;
                continue;
            }
            var register = ap ? (int)(select & 0xF0) + address : address;
            var name = !ap
                ? address switch { 0 => read ? "IDCODE" : "ABORT", 4 => "CTRL/STAT", 8 => read ? "RESEND" : "SELECT", _ => read ? "RDBUFF" : "TARGETSEL" }
                : register switch { 0x00 => "CSW", 0x04 => "TAR", 0x0C => "DRW", >= 0x10 and <= 0x1C => "BD" + (register - 0x10) / 4, 0xF4 => "CFG", 0xF8 => "BASE", 0xFC => "IDR", _ => "" };
            var what = !ap ? $"DP {name} {(read ? "read" : "write")}"
                : $"{(select >> 24 != 0 ? $"AP{select >> 24}" : "AP")} {address:X} {(read ? "read" : "write")}{(name.Length > 0 ? $" ( {name} )" : register != address ? $" ( reg {register:X2} )" : "")}";
            if (ack != 1 && !targetSelect)
            {
                var end = i + 10 + turn;
                found.Add(new Decoded(at[i], at[end], $"{what} {(ack == 2 ? "WAIT" : ack == 4 ? "FAULT" : "no answer")}",
                    ack == 2 ? null : ack == 4 ? "the target answered FAULT: a sticky error is set, clear it by writing ABORT"
                    : "no acknowledge: the target does not listen - line reset first, power, wiring, or it sleeps", [request]));
                i += 8 + turn + 3 + (ack == 7 ? 0 : turn);
                continue;
            }
            var data = i + 8 + turn + 3 + (read ? 0 : turn);
            if (data + 33 > n)
                break; // cut by the end of the record
            var value = Word(data, 32);
            var odd = System.Numerics.BitOperations.PopCount(value) & 1;
            var wrong = odd != bit[data + 32];
            found.Add(new Decoded(at[i], at[data + 32], $"{what} {(targetSelect ? "" : "OK ")}{value:X8}{(wrong ? " parity!" : "")}",
                wrong ? "parity of the data wrong" : null, [request, (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)]));
            if (!ap && !read && address == 8)
                select = value;
            i = data + 33 + (read ? turn : 0);
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- I2S

    /// <summary>I2S and its relatives: data is taken before each rising edge of the bit clock. format: "i2s" ( the high
    /// bit one clock after the word select turns, low - left ), "left" ( left justified, high - left ), "right" ( right
    /// justified, the last bits= clocks, high - left ). bits 0: the clocks of a half frame, 32 at most.</summary>
    public static I2sAudio I2s(Capture c, string clk, string ws, string data, string format = "i2s", int bits = 0)
    {
        format = format.ToLowerInvariant();
        if (format is not ("i2s" or "left" or "right"))
            throw new ScopeException($"i2s: unknown fmt={format}", "fmt=i2s|left|right");
        var at = EdgesTo(Digital.Of(c[clk]), true);
        var word = Digital.Of(c[ws]);
        var line = Rest(c, data);
        var turns = new List<int>(); // the clocks at which the word select is new
        for (var i = 1; i < at.Count; i++)
            if (word.At(at[i] - 0.5) != word.At(at[i - 1] - 0.5))
                turns.Add(i);
        if (turns.Count < 3)
            throw new ScopeException("i2s: under one whole frame ( the word select turns less than three times )", "a longer capture; check clk= ws= data=");
        var usual = (int)Middle(Enumerable.Range(0, turns.Count - 1).Select(j => (double)(turns[j + 1] - turns[j])));
        if (usual < 8)
            throw new ScopeException($"i2s: the word select turns every {usual} clocks, a half frame has 8 at least", "check which line is clk=, ws= and data=");
        var width = Math.Clamp(bits > 0 ? bits : usual, 2, 32);

        var found = new List<Decoded>();
        var left = new List<int>();
        var right = new List<int>();
        var starts = new List<double>();
        (int Value, double From, string? Fault)? half = null;
        for (var j = 0; j + 1 < turns.Count; j++)
        {
            var clocks = turns[j + 1] - turns[j];
            var from = format == "i2s" ? turns[j] + 1 : format == "right" ? turns[j + 1] - width : turns[j];
            var take = Math.Min(clocks, width);
            if (from < 0 || from + take > at.Count)
                continue;
            long value = 0;
            for (var k = 0; k < take; k++)
                value = value << 1 | (line.At(at[from + k] - 0.5) ? 1L : 0);
            value <<= width - take; // a slot shorter than the word: what there is are its high bits
            if ((value & 1L << (width - 1)) != 0)
                value -= 1L << width;
            var fault = Math.Abs(clocks - usual) > 0 ? $"{clocks} clocks in a half frame, {usual} usual" : null;
            var isLeft = word.At(at[turns[j]] - 0.5) == (format != "i2s");
            if (isLeft)
                half = ((int)value, at[from], fault);
            else if (half is { } l)
            {
                left.Add(l.Value);
                right.Add((int)value);
                starts.Add(l.From);
                found.Add(new Decoded(l.From, at[from + take - 1], $"L {l.Value} R {(int)value}", l.Fault ?? fault));
                half = null;
            }
        }
        var frame = Middle(starts.Zip(starts.Skip(1), (a, b) => b - a));
        return new I2sAudio(frame > 0 ? c.Rate / frame : 0, width, [.. left], [.. right], [.. found]);
    }

    // ------------------------------------------------------------------------------------------- DShot

    /// <summary>DShot 150 .. 1200 on the signal wire of a motor controller: throttle or command, telemetry request and
    /// check sum of every frame. A line that rests high is bidirectional DShot, with an inverted check sum; the answers
    /// of the controller are found, not decoded. Bytes: the 16 bits of a frame, the high byte first.</summary>
    public static (double BitRate, Decoded[] Frames) Dshot(Capture c, string source)
    {
        var d = Digital.Of(c[source]);
        var idle = d.Idle;
        var pulses = d.Pulses().Where(p => p.High != idle).ToArray();
        if (pulses.Length < 16)
            throw new ScopeException($"dshot: {pulses.Length} pulses, a frame has 16", "a longer capture, or this is another signal: pulses " + source);
        var steps = pulses.Zip(pulses.Skip(1), (a, b) => b.From - a.From).ToArray();
        var middle = Middle(steps);
        var period = steps.Where(s => Math.Abs(s - middle) < middle * 0.15).Average();
        if (period < 5)
            throw new ScopeException($"dshot: {Units.Fixed(period, 1)} samples in a bit are too few", "10 samples a bit: DShot600 needs 6 MS/s");

        var found = new List<Decoded>();
        var frameEnd = double.NegativeInfinity;
        var answered = true;
        for (var start = 0; start < pulses.Length;)
        {
            var end = start;
            while (end + 1 < pulses.Length && pulses[end + 1].From - pulses[end].From < period * 1.6)
                end++;
            var count = end - start + 1;
            double from = pulses[start].From, to = pulses[end].From + period;
            if (count == 16)
            {
                var word = 0;
                for (var i = start; i <= end; i++)
                    word = word << 1 | (pulses[i].Width > period * 0.55 ? 1 : 0);
                int value = word >> 4, crc = word & 0xF;
                var sum = (value ^ value >> 4 ^ value >> 8) & 0xF;
                if (idle)
                    sum ^= 0xF;
                var throttle = value >> 1;
                var text = throttle == 0 ? "0 ( stop )" : throttle < 48 ? $"{throttle} ( command )" : throttle.ToString();
                found.Add(new Decoded(from, to, text + ((value & 1) != 0 ? " telemetry" : "") + (crc != sum ? " CRC error" : ""),
                    crc != sum ? $"check sum wrong: {crc:X} sent, {sum:X} computed" : null, [(byte)(word >> 8), (byte)word]));
                (frameEnd, answered) = (to, false);
            }
            else if (idle && from - frameEnd < 100e-6 * c.Rate)
            {
                if (!answered)
                    found.Add(new Decoded(from, to, "answer of the motor controller ( eRPM telemetry, not decoded )"));
                answered = true;
            }
            else if (from > period * 2 && to < d.Length - period * 2)
                found.Add(new Decoded(from, to, $"{count} pulses", "a frame has 16 pulses: one is lost or added, noise, or another signal"));
            start = end + 1;
        }
        if (found.TrueForAll(u => u.Bytes == null))
            throw new ScopeException("dshot: no burst of 16 pulses", "another signal ( identify tells which ), or the capture is too short");
        return (c.Rate / period, [.. found]);
    }

    // ------------------------------------------------------------------------------------------- radio control links

    /// <summary>The 16 channels of 11 bits packed low bit first, as SBUS ( bytes 1..22 of a frame ) and CRSF ( the
    /// payload of type 16 ) send them. raw 992 is the middle: microseconds = 1500 + ( raw - 992 ) * 0.625.</summary>
    public static int[] Channels11(ReadOnlySpan<byte> packed)
    {
        var channels = new int[packed.Length * 8 / 11];
        for (var i = 0; i < channels.Length * 11; i++)
            if ((packed[i / 8] >> (i % 8) & 1) != 0)
                channels[i / 11] |= 1 << (i % 11);
        return channels;
    }

    /// <summary>SBUS: 100000 Bd 8E2, inverted as a rule ( told by the level the line rests at ), frames of 25 bytes.</summary>
    public static (Uart Line, Decoded[] Frames) Sbus(Capture c, string source, bool? invert = null)
    {
        var u = c.Uart(source, 100_000, "8E1", invert ?? !Digital.Of(c[source]).Idle);
        var character = u.SamplesPerBit * 12;
        var found = new List<Decoded>();
        var groups = Frames(u, c.Rate, 2);
        for (var g = 0; g < groups.Count; g++)
        {
            var (from, to, b) = groups[g];
            if (b.Length % 25 != 0 || b[0] != 0x0F)
            {
                var cut = b.Length < 25 && (g == 0 && from < character * 25 || g == groups.Count - 1 && to > c.Count - character * 3);
                if (!cut)
                    found.Add(new Decoded(from, to, $"{b.Length} bytes {Hex(b, 8)}", "no frame: 25 bytes starting with 0F are one", b));
                continue;
            }
            for (var at = 0; at < b.Length; at += 25)
            {
                var frame = b[at..(at + 25)];
                var flags = frame[23];
                var fault = (flags & 8) != 0 ? "the receiver has no link, these are its fallback values"
                    : (flags & 4) != 0 ? "the receiver missed a frame from the transmitter"
                    : frame[24] != 0 && (frame[24] & 0x0F) != 0x04 ? $"the end byte is {frame[24]:X2}, not 00" : null;
                var start = from + at * character;
                found.Add(new Decoded(start, start + 25 * character,
                    Numbered(Channels11(frame.AsSpan(1, 22))) + ((flags & 8) != 0 ? " failsafe" : (flags & 4) != 0 ? " frame lost" : $" flags {flags:X2}"), fault, frame));
            }
        }
        return (u, [.. found]);
    }

    static readonly double[] CrsfRates = [115_200, 400_000, 416_666, 420_000, 921_600, 1_870_000, 3_750_000];

    /// <summary>Crossfire / ExpressLRS between a receiver or a radio module and its host: frames with a CRC-8 ( D5 );
    /// channels, link statistics, battery, GPS, attitude, flight mode and vario are read. 420000 Bd as a rule; the speed
    /// is told by the line when not given. A frame with a wrong sum is told where its kind and length are right.</summary>
    public static (Uart Line, Decoded[] Frames) Crsf(Capture c, string source, double? baud = null, bool? invert = null)
    {
        var v = c[source];
        if (baud == null)
        {
            var (low, high) = Measure.Range(v);
            var width = high - low < 0.3f ? 0 : Decoders.BitWidth(Decoders.Levels(v, low, high).Edges);
            var seen = width > 0 ? c.Rate / width : 420_000;
            var near = CrsfRates.MinBy(r => Math.Abs(seen - r));
            baud = Math.Abs(near / seen - 1) < 0.04 ? near : seen;
        }
        var u = c.Uart(source, baud, "8N1", invert);
        var b = u.Bytes;
        var character = u.SamplesPerBit * 10;
        var found = new List<Decoded>();
        var lost = -1; // where bytes that fit no frame began
        void Flush(int to)
        {
            // at the start of the record they are the end of a frame that was cut
            if (lost > 0 || lost == 0 && u.Starts[0] > character * 4)
                found.Add(new Decoded(u.Starts[lost], u.Starts[to - 1] + character, $"{to - lost} bytes {Hex(b[lost..to], 8)}", "no frame: the address, the length or the check sum does not fit", b[lost..to]));
            lost = -1;
        }
        for (var i = 0; i < b.Length;)
        {
            var length = i + 1 < b.Length ? b[i + 1] : 0;
            var begins = b[i] is 0xC8 or 0xEA or 0xEC or 0xEE && length is >= 2 and <= 62;
            var whole = begins && i + length + 2 <= b.Length;
            if (whole)
            {
                var sum = (byte)Crc(b.AsSpan(i + 2, length - 1), 8, 0xD5, 0, false, 0);
                var good = sum == b[i + length + 1];
                if (good || CrsfLength(b[i + 2]) == length - 2)
                {
                    Flush(i);
                    var frame = b[i..(i + length + 2)];
                    found.Add(new Decoded(u.Starts[i], u.Starts[i + length + 1] + character, CrsfText(frame) + (good ? ", CRC ok" : ", CRC error"),
                        good ? null : $"the check sum is {frame[^1]:X2}, {sum:X2} computed", frame));
                    i += length + 2;
                    continue;
                }
            }
            if (begins && !whole && (i == 0 || u.Starts[i] - u.Starts[i - 1] > character * 3))
                break; // cut by the end of the record
            if (lost < 0)
                lost = i;
            i++;
        }
        if (lost >= 0 && u.Starts[^1] + character * 4 < c.Count)
            Flush(b.Length);
        return (u, [.. found]);
    }

    // the length of the data of the kinds that have one
    static int CrsfLength(int type) => type switch { 0x02 => 15, 0x07 => 2, 0x08 => 8, 0x14 => 10, 0x16 => 22, 0x1E => 6, _ => -1 };

    static readonly int[] CrsfPower = [0, 10, 25, 100, 500, 1000, 2000, 250, 50]; // mW

    static string CrsfText(byte[] f)
    {
        var p = f.AsSpan(3, f.Length - 4).ToArray();
        int U16(int at) => p[at] << 8 | p[at + 1];
        int S16(int at) => (short)U16(at);
        int S32(int at) => p[at] << 24 | p[at + 1] << 16 | p[at + 2] << 8 | p[at + 3];
        string F(double x, int digits) => Units.Fixed(x, digits);
        var type = f[2];
        var name = type switch
        {
            0x02 => "GPS", 0x07 => "vario", 0x08 => "battery", 0x14 => "link", 0x16 => "channels", 0x1E => "attitude", 0x21 => "flight mode",
            _ => $"type {type:X2}",
        };
        if (CrsfLength(type) >= 0 && CrsfLength(type) != p.Length)
            return $"{name} {p.Length} bytes";
        switch (type)
        {
            case 0x16:
                return "channels " + Numbered(Channels11(p));
            case 0x14:
                var power = p[6] < CrsfPower.Length ? CrsfPower[p[6]].ToString() : "?";
                return $"link RSSI {-p[0]} / {-p[1]} dBm, LQ {p[2]} % SNR {(sbyte)p[3]} dB, antenna {p[4] + 1} mode {p[5]} {power} mW, down RSSI {-p[7]} dBm LQ {p[8]} % SNR {(sbyte)p[9]} dB";
            case 0x08:
                return $"battery {F(U16(0) / 10.0, 1)} V, {F(U16(2) / 10.0, 1)} A, {p[4] << 16 | p[5] << 8 | p[6]} mAh, {p[7]} %";
            case 0x02:
                return $"GPS lat {F(S32(0) / 1e7, 7)}°, lon {F(S32(4) / 1e7, 7)}°, {F(U16(8) / 10.0, 1)} km/h, heading {F(U16(10) / 100.0, 2)}°, alt {U16(12) - 1000} m, {p[14]} satellites";
            case 0x1E: // radians * 10000
                string Degrees(int at) => F(S16(at) / 10000.0 * 180 / Math.PI, 1);
                return $"attitude pitch {Degrees(0)}°, roll {Degrees(2)}°, yaw {Degrees(4)}°";
            case 0x07:
                return $"vario {F(S16(0) / 100.0, 2)} m/s";
            case 0x21:
                var end = Array.IndexOf(p, (byte)0);
                return "flight mode " + System.Text.Encoding.Latin1.GetString(p, 0, end < 0 ? p.Length : end);
            default:
                return p.Length > 0 ? $"{name} {Hex(p, 16)}" : name;
        }
    }

    // "ch1 992 ch2 172 ..."
    static string Numbered(int[] channels) => string.Join(' ', channels.Select((v, i) => $"ch{i + 1} {v}"));

    static string Hex(byte[] bytes, int limit) => Hex((IEnumerable<byte>)bytes, limit);

    /// <summary>RC servo pulses: each with its width and the rate to the next one. A line of several channels in one
    /// ( PPM: many pulses, then a pause over 3 ms ) is told frame by frame.</summary>
    public static Decoded[] Servo(Capture c, string source)
    {
        var d = Digitize(c[source], glitch: Math.Max(1.6, c.Rate * 5e-6)); // no servo pulse is that short
        var idle = d.Idle;
        var pulses = d.Pulses().Where(p => p.High != idle).ToArray();
        if (pulses.Length == 0)
            throw new ScopeException("servo: no whole pulse", "a longer capture: servo pulses come every 20 ms");
        var us = c.Rate / 1e6;
        var steps = pulses.Zip(pulses.Skip(1), (a, b) => (b.From - a.From) / us).ToArray();
        var usual = Middle(steps);
        var found = new List<Decoded>();
        if (steps.Length > 4 && usual < 2600 && steps.Count(s => s > 3000) >= 2 && pulses.All(p => p.Width < 700 * us))
        {
            var channels = new List<int>();
            var from = pulses[0].From > 3000 * us ? pulses[0].From : -1.0; // a pause before the first pulse: a frame begins there
            var count = 0; // channels of the usual frame
            void Frame(double to)
            {
                if (from < 0 || channels.Count == 0)
                    return;
                if (count == 0)
                    count = channels.Count;
                found.Add(new Decoded(from, to, $"PPM {channels.Count} channels: {string.Join(' ', channels.Select((v, k) => $"ch{k + 1} {v} µs"))}",
                    channels.Count != count ? $"{channels.Count} channels, the first frame had {count}: a pulse is lost or added"
                    : channels.Any(x => x is < 700 or > 2300) ? "a channel out of range 700..2300 µs" : null));
            }
            for (var i = 0; i < steps.Length; i++)
                if (steps[i] > 3000)
                {
                    Frame(pulses[i].From);
                    channels.Clear();
                    from = pulses[i + 1].From;
                }
                else if (from >= 0)
                    channels.Add((int)Math.Round(steps[i]));
            if (d.Length - pulses[^1].To > 3000 * us) // quiet after the last one: the last frame is whole
                Frame(pulses[^1].From);
            return [.. found];
        }
        for (var i = 0; i < pulses.Length; i++)
        {
            var width = (int)Math.Round(pulses[i].Width / us);
            var good = width is >= 500 and <= 2500;
            var missing = i > 0 && usual > 0 && steps[i - 1] > usual * 1.5;
            var hz = i < steps.Length ? $" {Math.Round(1e6 / steps[i])} Hz" : "";
            found.Add(new Decoded(pulses[i].From, pulses[i].To, $"{width} µs{hz}{(good ? "" : " out of range")}",
                !good ? "outside 500..2500 µs: a servo takes no such pulse"
                : missing ? $"{Units.Si(steps[i - 1] / 1e6, "s", 3)} after the one before, {Units.Si(usual / 1e6, "s", 3)} usual: a pulse is missing" : null));
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- DHT11 / DHT22

    /// <summary>The single wire of a DHT11 or DHT22 ( AM2302 ) sensor: humidity, temperature, check sum. type: 11 or 22,
    /// 0 - told by the bytes.</summary>
    public static Decoded[] Dht(Capture c, string source, int type = 0)
    {
        if (type is not (0 or 11 or 22))
            throw new ScopeException($"dht: type={type}", "type=11 or 22");
        var us = c.Rate / 1e6;
        if (us < 0.15)
            throw new ScopeException("dht: the rate is too low", "rate=500k or more");
        var p = Digitize(c[source], glitch: Math.Max(1.6, c.Rate * 4e-6)).Pulses(true).ToArray();
        bool Is(int i, bool high, double least, double most) => p[i].High == high && p[i].Width >= least * us && p[i].Width <= most * us;
        var found = new List<Decoded>();
        for (var i = 1; i < p.Length; i++)
        {
            // the request of the host: the line held low, 1 ms at the least
            if (!p[i].High && p[i].Width > 700 * us && i + 1 < p.Length)
            {
                var answered = false;
                for (var k = i + 1; k + 1 < p.Length && p[k].From - p[i].To < 500 * us && !answered; k++)
                    answered = Is(k, false, 65, 100) && Is(k + 1, true, 65, 100);
                if (!answered && (p[^1].From - p[i].To > 500 * us || p[i + 1].Width > 1000 * us))
                    found.Add(new Decoded(p[i].From, p[i].To, "no answer", "the sensor does not answer the request: power, wiring, the pull-up, or asked again too soon ( 1..2 s apart )"));
                continue;
            }
            if (i + 1 >= p.Length || !Is(i, false, 65, 100) || !Is(i + 1, true, 65, 100))
                continue;
            var b = new byte[5];
            var bits = 0;
            var at = i + 2;
            for (; bits < 40 && at + 1 < p.Length && Is(at, false, 30, 80) && p[at + 1].High && p[at + 1].Width < 110 * us; at += 2, bits++)
                if (p[at + 1].Width > 45 * us)
                    b[bits / 8] |= (byte)(0x80 >> (bits % 8));
            var to = p[Math.Min(at, p.Length - 1)].From;
            if (bits < 40)
            {
                found.Add(new Decoded(p[i].From, to, $"{bits} of 40 bits", "cut: the answer stops early"));
                i = at - 1;
                continue;
            }
            // DHT22 counts tenths in two bytes: its humidity is never above 0x03E8; DHT11 puts whole numbers first
            var model = type != 0 ? type : b[0] <= 3 ? 22 : 11;
            var humidity = model == 22 ? (b[0] << 8 | b[1]) / 10.0 : b[0] + b[1] / 10.0;
            var degrees = model == 22 ? ((b[2] & 0x7F) << 8 | b[3]) / 10.0 : b[2] + (b[3] & 0x7F) / 10.0;
            if ((model == 22 ? b[2] : b[3]) >= 0x80)
                degrees = -degrees;
            var sum = (byte)(b[0] + b[1] + b[2] + b[3]);
            string N(double x) => x.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
            found.Add(new Decoded(p[i].From, to, sum == b[4] ? $"{N(humidity)} %RH {N(degrees)} °C" : "checksum error",
                sum != b[4] ? $"{b[4]:X2} sent, {sum:X2} computed; the bytes say {N(humidity)} %RH {N(degrees)} °C" : null, b));
            i = at - 1;
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- Wiegand

    static readonly string[] Keys = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "*", "#", "A", "B", "C", "D"];

    /// <summary>A card reader on two wires: a short low on d0 is a 0, on d1 a 1; a frame ends at 25 ms of silence. 26 and
    /// 34 bits are read with facility, card and parity, 4 and 8 bits as a key of a keypad.</summary>
    public static Decoded[] Wiegand(Capture c, string d0, string d1)
    {
        var pulses = new List<(double From, double To, int Bit)>();
        foreach (var (source, value) in new[] { (d0, 0), (d1, 1) })
        {
            var line = Rest(c, source);
            if (line.Edges.Count == 0)
                continue;
            var idle = line.Idle;
            pulses.AddRange(line.Pulses().Where(p => p.High != idle).Select(p => (p.From, p.To, value)));
        }
        if (pulses.Count == 0)
            throw new ScopeException("wiegand: no pulse on d0 or d1", "present a card while capturing: trigger on the fall of d0");
        pulses.Sort((a, b) => a.From.CompareTo(b.From));

        var found = new List<Decoded>();
        var frame = new List<(double From, double To, int Bit)>();
        var broken = false;
        void Close()
        {
            var n = frame.Count;
            if (n == 0)
                return;
            long Value(int from, int count)
            {
                long v = 0;
                for (var i = from; i < from + count && i < n; i++)
                    v = v << 1 | (long)frame[i].Bit;
                return v;
            }
            int Ones(int from, int count) => System.Numerics.BitOperations.PopCount((ulong)Value(from, count));
            string text;
            string? fault = null;
            if (broken)
                (text, fault) = ("both lines low", "d0 and d1 pulse at once: they are shorted, or the reader is faulty");
            else if (n is 26 or 34)
            {
                var facility = n == 26 ? 8 : 16;
                var good = Ones(0, n / 2) % 2 == 0 && Ones(n / 2, n / 2) % 2 == 1;
                text = $"{n} bits, facility {Value(1, facility)}, card {Value(1 + facility, 16)}, parity {(good ? "ok" : "error")}";
                fault = good ? null : "a bit is lost or changed";
            }
            else if (n == 4 || n == 8 && Value(0, 4) == 15 - Value(4, 4))
                text = $"key {Keys[Value(n - 4, 4)]}";
            else
            {
                var digits = "";
                for (var i = n; i > 0; i -= 4)
                    digits = Value(Math.Max(0, i - 4), Math.Min(4, i)).ToString("X") + digits;
                text = $"{n} bits {digits}";
            }
            found.Add(new Decoded(frame[0].From, frame[^1].To, text, fault, Pack([.. frame.Select(p => (byte)p.Bit)])));
            frame.Clear();
            broken = false;
        }
        foreach (var p in pulses)
        {
            if (p.To - p.From > c.Rate * 1e-3)
            {
                Close();
                found.Add(new Decoded(p.From, p.To, "pulse too long", $"{Units.Si((p.To - p.From) / c.Rate, "s", 3)} low on d{p.Bit}: a Wiegand pulse is 20..200 us"));
                continue;
            }
            if (frame.Count > 0 && p.From - frame[^1].To > c.Rate * 25e-3)
                Close();
            else if (frame.Count > 0 && p.From < frame[^1].To)
                broken = true;
            frame.Add(p);
        }
        Close();
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- PS/2

    /// <summary>A PS/2 keyboard or mouse: bytes from the device ( taken as the clock falls ) and commands of the host
    /// ( after it held the clock low, taken as it rises ), odd parity. Bytes of a unit: the byte.</summary>
    public static Decoded[] Ps2(Capture c, string clk, string data)
    {
        var clock = Digital.Of(c[clk]);
        var line = Rest(c, data);
        var us = c.Rate / 1e6;
        var edges = clock.Edges;
        bool Falls(int i) => !clock.At(edges[i] + 0.001);
        var found = new List<Decoded>();
        for (var i = 0; i < edges.Count; i++)
        {
            if (!Falls(i))
                continue;
            var released = i + 1 < edges.Count ? edges[i + 1] : clock.Length;
            var host = released - edges[i] > 80 * us; // the clock held low: no bit is that long
            if (host)
            {
                if (i + 1 >= edges.Count || line.At(released + 2 * us))
                    continue; // the host only held the bus
                var rises = new List<double>();
                for (var k = i + 2; k < edges.Count && rises.Count < 11; k++)
                {
                    if (edges[k] - edges[k - 1] > (rises.Count == 0 ? 20_000 : 200) * us)
                        break;
                    if (!Falls(k))
                        rises.Add(edges[k]);
                }
                if (rises.Count < 11)
                {
                    found.Add(new Decoded(edges[i], edges[Math.Min(edges.Count - 1, i + 1 + 2 * rises.Count)], $"host: {rises.Count} of 11 clocks", "the device did not clock the command in"));
                    i += 1 + 2 * rises.Count;
                    continue;
                }
                var value = 0;
                for (var k = 0; k < 8; k++)
                    value |= (line.At(rises[k] - 0.5) ? 1 : 0) << k;
                var parity = (System.Numerics.BitOperations.PopCount((uint)value) + (line.At(rises[8] - 0.5) ? 1 : 0)) % 2 == 1;
                var acknowledged = !line.At(rises[10] - 0.5);
                var fault = !parity ? "parity wrong" : !line.At(rises[9] - 0.5) ? "no stop bit" : !acknowledged ? "not acknowledged by the device" : null;
                found.Add(new Decoded(edges[i], rises[10], $"host {value:X2}{(parity ? "" : " error")}{HostWord(value)}", fault, [(byte)value]));
                while (i + 1 < edges.Count && edges[i + 1] <= rises[10])
                    i++;
                continue;
            }
            // from the device: start, 8 bits, parity, stop at eleven falls of the clock
            var falls = new List<double> { edges[i] };
            for (var k = i + 1; k < edges.Count && falls.Count < 11; k++)
            {
                if (edges[k] - edges[k - 1] > 150 * us)
                    break;
                if (Falls(k))
                    falls.Add(edges[k]);
            }
            if (line.At(falls[0]))
                continue; // no start bit: not the first clock of a byte
            var last = falls[^1];
            if (falls.Count < 11)
            {
                if (i + 2 * falls.Count < edges.Count && edges[0] < falls[0])
                    found.Add(new Decoded(falls[0], last, $"{falls.Count} of 11 bits", "cut: the clock stopped within a byte ( or the host broke it off )"));
            }
            else
            {
                var value = 0;
                for (var k = 0; k < 8; k++)
                    value |= (line.At(falls[1 + k]) ? 1 : 0) << k;
                var parity = (System.Numerics.BitOperations.PopCount((uint)value) + (line.At(falls[9]) ? 1 : 0)) % 2 == 1;
                var fault = !parity ? "parity wrong" : !line.At(falls[10]) ? "no stop bit" : null;
                found.Add(new Decoded(falls[0], last, $"{value:X2}{(fault != null ? " error" : DeviceWord(value))}", fault, [(byte)value]));
            }
            while (i + 1 < edges.Count && edges[i + 1] <= last)
                i++;
        }
        return [.. found];

        static string HostWord(int b) => b switch
        {
            0xED => " ( set LEDs )", 0xEE => " ( echo )", 0xF0 => " ( scan code set )", 0xF2 => " ( read ID )", 0xF3 => " ( typematic rate )",
            0xF4 => " ( enable )", 0xF5 => " ( disable )", 0xF6 => " ( defaults )", 0xFE => " ( resend )", 0xFF => " ( reset )", _ => "",
        };
        // what a keyboard says; the names are of scan code set 2
        static string DeviceWord(int b) => b switch
        {
            0xAA => " ( self test passed )", 0xFA => " ( ack )", 0xFE => " ( resend )", 0xEE => " ( echo )", 0xFC => " ( self test failed )",
            0xF0 => " ( break )", 0xE0 => " ( extended )", 0x1C => " A", 0x32 => " B", 0x21 => " C", 0x23 => " D", 0x24 => " E", 0x2B => " F",
            0x34 => " G", 0x33 => " H", 0x43 => " I", 0x3B => " J", 0x42 => " K", 0x4B => " L", 0x3A => " M", 0x31 => " N", 0x44 => " O", 0x4D => " P",
            0x15 => " Q", 0x2D => " R", 0x1B => " S", 0x2C => " T", 0x3C => " U", 0x2A => " V", 0x1D => " W", 0x22 => " X", 0x35 => " Y", 0x1A => " Z",
            0x45 => " 0", 0x16 => " 1", 0x1E => " 2", 0x26 => " 3", 0x25 => " 4", 0x2E => " 5", 0x36 => " 6", 0x3D => " 7", 0x3E => " 8", 0x46 => " 9",
            0x5A => " Enter", 0x29 => " Space", 0x76 => " Esc", 0x66 => " Backspace", 0x0D => " Tab", 0x12 => " LShift", 0x59 => " RShift", 0x14 => " Ctrl", 0x11 => " Alt", _ => "",
        };
    }

    // ------------------------------------------------------------------------------------------- MDIO

    /// <summary>The management bus of Ethernet PHYs: clause 22 and clause 45 frames, taken before each rising edge of
    /// MDC. Bytes of a unit: PHY, register or device, the word high byte first.</summary>
    public static Decoded[] Mdio(Capture c, string mdc, string mdio)
    {
        var at = EdgesTo(Digital.Of(c[mdc]), true);
        var line = Rest(c, mdio);
        var n = at.Count;
        var bit = new byte[n];
        for (var i = 0; i < n; i++)
            bit[i] = (byte)(line.At(at[i] - 0.5) ? 1 : 0);
        int Word(int from, int count)
        {
            var v = 0;
            for (var k = 0; k < count; k++)
                v = v << 1 | bit[from + k];
            return v;
        }
        var found = new List<Decoded>();
        for (int i = 0, ones = 0, end = -1; i + 32 <= n; i++)
        {
            if (bit[i] == 1)
            {
                ones++;
                continue;
            }
            var preamble = ones;
            ones = 0;
            // a whole preamble; a shorter one only where the record or the frame before ends at it
            if (!(preamble >= 32 || preamble > 0 && (preamble == i || end >= 0 && preamble == i - end)))
                continue;
            var wide = bit[i + 1] == 0; // clause 45: start 00; clause 22: start 01
            var op = Word(i + 2, 2);
            if (!wide && op is not (1 or 2))
                continue;
            var read = wide ? op >= 2 : op == 2;
            int phy = Word(i + 4, 5), register = Word(i + 9, 5), value = Word(i + 16, 16);
            var ok = bit[i + 15] == 0 && (read || bit[i + 14] == 1);
            var verb = !wide ? read ? "read" : "write" : op switch { 0 => "C45 address", 1 => "C45 write", 2 => "C45 read+", _ => "C45 read" };
            var name = wide ? $"dev {register}" : $"reg {register}{PhyRegister(register)}";
            var said = ok ? $"0x{value:X4}{(wide ? "" : PhyMeaning(register, value))}" : read ? "no answer" : $"0x{value:X4} turnaround error";
            found.Add(new Decoded(at[i], at[i + 31], $"{verb}, PHY {phy}, {name}, {said}",
                ok ? null : read ? "no PHY drove the turnaround low: the address, the reset, the power" : "the turnaround of a write is not 10",
                [(byte)phy, (byte)register, (byte)(value >> 8), (byte)value]));
            end = i + 32;
            i += 31;
        }
        return [.. found];

        static string PhyRegister(int r) => r switch
        {
            0 => " BMCR", 1 => " BMSR", 2 => " PHYID1", 3 => " PHYID2", 4 => " ANAR", 5 => " ANLPAR", 6 => " ANER", 9 => " GBCR", 10 => " GBSR", _ => "",
        };
        static string PhyMeaning(int r, int v) => r switch
        {
            1 when v is not (0 or 0xFFFF) => $" ( link {((v & 4) != 0 ? "up" : "down")}, negotiation {((v & 0x20) != 0 ? "done" : "not done")} )",
            0 when (v & 0x8000) != 0 => " ( reset )",
            _ => "",
        };
    }

    // ------------------------------------------------------------------------------------------- lines as the viewer takes them

    // MIDI, JTAG, USB, RC5 and the parallel bus read their lines as two states, the way the web viewer makes them
    // ( viewer/page/decoder.ts ): the readers are those of viewer/page/protocols.ts, a change there is a change here

    /// <summary>A trace as two states: a hysteresis at 40 and 60 % of its swing; with under 0.3 V of swing it rests,
    /// high above 1.5 V.</summary>
    internal static bool[] AsLine(float[] v)
    {
        var x = new bool[v.Length];
        if (v.Length == 0)
            return x;
        var (min, max) = Measure.Range(v);
        double lo = min, hi = max;
        if (!(hi - lo >= 0.3))
        {
            Array.Fill(x, v[0] > 1.5);
            return x;
        }
        double up = lo + (hi - lo) * 0.6, down = lo + (hi - lo) * 0.4;
        var high = v[0] > (lo + hi) / 2;
        x[0] = high;
        for (var i = 1; i < v.Length; i++)
        {
            if (high ? v[i] < down : v[i] > up)
                high = !high;
            x[i] = high;
        }
        return x;
    }

    static bool[] LineOf(Capture c, string source) => AsLine(c[source]);

    /// <summary>The samples where a line turns to this level.</summary>
    internal static int[] Turns(bool[] x, bool level)
    {
        var at = new List<int>();
        for (var i = 1; i < x.Length; i++)
            if (x[i] == level && x[i - 1] != level)
                at.Add(i);
        return [.. at];
    }

    // the samples where a line changes
    static int[] Changes(bool[] x)
    {
        var at = new List<int>();
        for (var i = 1; i < x.Length; i++)
            if (x[i] != x[i - 1])
                at.Add(i);
        return [.. at];
    }

    // the nearest sample, a half upwards
    static int Near(double x) => (int)Math.Floor(x + 0.5);

    // ------------------------------------------------------------------------------------------- MIDI

    // the bytes of a serial line at a speed that is given, 8N1: where each began and its value
    static List<(int Start, byte Value)> SerialBytes(bool[] x, double bit)
    {
        var found = new List<(int, byte)>();
        var edges = Changes(x);
        if (bit < 3 || edges.Length == 0)
            return found;
        const int frame = 10;
        var falls = edges.Where(e => !x[e]).ToArray();
        var rises = edges.Where(e => x[e]).ToArray();
        // the frames read with the fall `first` taken for a start bit; Idle: the shortest high before a start bit
        (List<(int, byte)> Words, int Bad, int Broken, double Idle) Frames(int first)
        {
            var words = new List<(int, byte)>();
            double free = 0, idle = double.PositiveInfinity;
            int bad = 0, rose = -1, r = 0;
            for (var f = first; f < falls.Length; f++)
            {
                var start = falls[f];
                if (start < free)
                    continue;
                if (start + bit * (frame - 0.4) >= x.Length)
                    break;
                if (x[(int)(start + bit * 0.5)])
                    continue; // a glitch
                while (r < rises.Length && rises[r] < start)
                    rose = rises[r++];
                if (words.Count > 0 && rose >= 0)
                    idle = Math.Min(idle, start - rose);
                var value = 0;
                for (var i = 0; i < 8; i++)
                    if (x[(int)(start + bit * (1.5 + i))])
                        value |= 1 << i;
                if (!x[(int)(start + bit * (frame - 0.5))])
                    bad++; // no stop bit
                words.Add((start, (byte)value));
                free = start + bit * (frame - 0.5);
            }
            return (words, bad, bad, words.Count >= 8 ? idle : 0);
        }
        var firstFall = Frames(0);
        var best = firstFall;
        // where no pause tells where a byte begins: of the falls of two frames the one that reads with the fewest errors
        if (firstFall.Broken > 0 || firstFall.Bad != 1)
            for (var f = 1; f < falls.Length && falls[f] < falls[0] + bit * frame * 2; f++)
            {
                var other = Frames(f);
                if (other.Words.Count == 0 || other.Words.Count < firstFall.Words.Count - 2)
                    continue;
                var longer = other.Idle - best.Idle;
                if (other.Bad < best.Bad || other.Bad == best.Bad && (longer > bit * 0.25 || longer >= -bit * 0.25 && other.Words.Count > best.Words.Count))
                    best = other;
            }
        return best.Words;
    }

    static readonly string[] MidiKinds = ["note off", "note on", "key pressure", "control", "program", "channel pressure", "pitch bend"];

    /// <summary>MIDI at 31250 Bd 8N1: channel messages ( running status too ), pitch bend from the middle, clock and the
    /// other system bytes. Bytes of a unit: the status and the data of its message.</summary>
    public static Decoded[] Midi(Capture c, string source)
    {
        var bit = 1 / (31_250 * (1 / c.Rate)); // the viewer's rounding: at a whole number of samples it decides which fall is next
        var found = new List<Decoded>();
        var data = new List<byte>();
        var status = 0;
        double from = 0;
        var exclusive = new List<byte>(); // a system exclusive message is told whole, F0 and F7 left out
        double since = -1, until = 0;
        void Exclusive(double to, string? fault)
        {
            if (since < 0)
                return;
            found.Add(new Decoded(since, to, $"sysex {string.Join(' ', exclusive.Take(24).Select(x => x.ToString("X2")))}{(exclusive.Count > 24 ? $" ... {exclusive.Count} bytes" : "")}", fault, [0xF0, .. exclusive]));
            (since, status) = (-1, 0);
        }
        foreach (var (start, value) in SerialBytes(LineOf(c, source), bit))
        {
            double to = start + bit * 10;
            var b = (int)value;
            if (b >= 0xF8)
            {
                found.Add(new Decoded(start, to, b == 0xF8 ? "clock" : $"real time {b:X2}", Bytes: [value]));
                continue;
            }
            if (b >= 0x80)
            {
                if (b == 0xF7 && since >= 0)
                {
                    Exclusive(to, null);
                    continue;
                }
                Exclusive(until, "no F7 at its end");
                status = b;
                data.Clear();
                from = start;
                if (b == 0xF0)
                {
                    exclusive.Clear();
                    (since, until) = (start, to);
                }
                else if (b > 0xF0)
                    found.Add(new Decoded(start, to, b == 0xF7 ? "end of exclusive without a start" : $"system {b:X2}", Bytes: [value]));
                continue;
            }
            if (since >= 0)
            {
                exclusive.Add(value);
                until = to;
                continue;
            }
            if (status == 0 || status >= 0xF0)
            {
                found.Add(new Decoded(start, to, $"{b:X2}", Bytes: [value]));
                continue;
            }
            if (data.Count == 0 && from < 0)
                from = start;
            data.Add(value);
            var kind = (status >> 4) - 8;
            if (data.Count < (kind is 4 or 5 ? 1 : 2))
                continue;
            var said = kind == 6 ? $"{(data[0] | data[1] << 7) - 8192}" : string.Join(' ', data);
            found.Add(new Decoded(from, to, $"ch{(status & 0xF) + 1} {MidiKinds[kind]} {said}", Bytes: [(byte)status, .. data]));
            data.Clear();
            from = -1; // the status byte runs on
        }
        Exclusive(until, "the capture ends inside it");
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- JTAG

    // state: [ TMS 0, TMS 1 ]; 0 reset, 1 idle, 2.. DR, 9.. IR
    internal static readonly int[][] Tap =
        [[1, 0], [1, 2], [3, 9], [4, 5], [4, 5], [6, 8], [6, 7], [4, 8], [1, 2], [10, 0], [11, 12], [11, 12], [13, 15], [13, 14], [11, 15], [1, 2]];

    // bits, the first one the lowest, as hexadecimal
    static string LsbHex(List<int> bits)
    {
        var digits = new char[(bits.Count + 3) / 4];
        for (var i = 0; i < bits.Count; i += 4)
        {
            var v = 0;
            for (var k = 0; k < 4 && i + k < bits.Count; k++)
                v |= bits[i + k] << k;
            digits[digits.Length - 1 - i / 4] = "0123456789ABCDEF"[v];
        }
        return new string(digits);
    }

    /// <summary>JTAG: the TAP is followed from run-test/idle; every shift of IR or DR with its length, what went in on
    /// TDI and what came out on TDO ( hex, the first bit the lowest ), and test-logic reset. Lines are taken at the rising
    /// edge of TCK.</summary>
    public static Decoded[] Jtag(Capture c, string tck, string tms, string tdi, string? tdo = null)
    {
        var at = Turns(LineOf(c, tck), true);
        bool[] mode = LineOf(c, tms), into = LineOf(c, tdi);
        var back = tdo != null ? LineOf(c, tdo) : null;
        var found = new List<Decoded>();
        var (state, ones, from) = (1, 0, 0);
        List<int> sent = [], got = [];
        foreach (var i in at)
        {
            var m = mode[i - 1] ? 1 : 0;
            if (state is 4 or 11) // Shift-DR, Shift-IR: the bit moves on this edge
            {
                if (sent.Count == 0)
                    from = i;
                sent.Add(into[i - 1] ? 1 : 0);
                if (back != null)
                    got.Add(back[i - 1] ? 1 : 0);
                if (m == 1)
                {
                    found.Add(new Decoded(from, i, $"{(state == 4 ? "DR" : "IR")}[{sent.Count}] {LsbHex(sent)}{(back != null ? " / " + LsbHex(got) : "")}"));
                    sent.Clear();
                    got.Clear();
                }
            }
            ones = m == 1 ? ones + 1 : 0;
            if (ones == 5)
            {
                found.Add(new Decoded(i, i, "test-logic reset"));
                state = 0;
                sent.Clear();
                got.Clear();
            }
            else
                state = Tap[state][m];
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- USB at low speed

    static uint UsbCrc5(int value, int bits)
    {
        uint crc = 0x1F;
        for (var i = 0; i < bits; i++)
        {
            var top = (crc ^ (uint)(value >> i)) & 1;
            crc >>= 1;
            if (top != 0)
                crc ^= 0x14;
        }
        return crc ^ 0x1F;
    }

    /// <summary>USB at low speed ( 1.5 Mbit/s ), both wires, idle D- high: tokens ( OUT IN SOF SETUP with address and
    /// endpoint ), DATA0 / DATA1 with their bytes, handshakes, CRC5 and CRC16. 6 samples a bit or more read it well, under
    /// 3 nothing. Bytes of a unit: the PID byte and what follows it.</summary>
    public static Decoded[] Usb(Capture c, string dp, string dm) => UsbPackets(LineOf(c, dp), LineOf(c, dm), c.Rate);

    internal static Decoded[] UsbPackets(bool[] dp, bool[] dm, double rate)
    {
        var size = rate / 1_500_000;
        var found = new List<Decoded>();
        if (size < 3)
            return [];
        var n = dp.Length;
        int State(int i) => (dp[i] ? 2 : 0) | (dm[i] ? 1 : 0); // 1: J, 2: K, 0: end of packet
        for (var i = 1; i < n; i++)
        {
            if (!(State(i) == 2 && State(i - 1) == 1))
                continue;
            var from = i;
            var bits = new List<int>();
            double at = i + size * 0.5;
            int was = 1, ones = 0, edge = i;
            while (true)
            {
                var k = Near(at);
                if (k >= n)
                {
                    bits.Clear();
                    break;
                }
                var s = State(k);
                if (s is 0 or 3)
                    break;
                var b = s == was ? 1 : 0;
                if (ones == 6)
                    ones = 0; // the bit that only keeps the time
                else
                {
                    bits.Add(b);
                    ones = b == 1 ? ones + 1 : 0;
                }
                was = s;
                at += size;
                // the next change keeps the time
                for (var j = Math.Max(edge + 1, Near(at - size)); j <= Near(at) && j < n; j++)
                    if (State(j) != State(j - 1) && State(j) != 0)
                    {
                        edge = j;
                        at = j + size * 0.5;
                        break;
                    }
            }
            var end = Near(at);
            i = Math.Min(n - 1, end + Near(size * 2));
            if (bits.Count < 16)
                continue;
            var bytes = new List<byte>();
            for (var k = 8; k + 8 <= bits.Count; k += 8)
            {
                var v = 0;
                for (var j = 0; j < 8; j++)
                    v |= bits[k + j] << j;
                bytes.Add((byte)v);
            }
            var pid = bytes[0] & 0xF;
            var name = pid switch { 1 => "OUT", 9 => "IN", 5 => "SOF", 13 => "SETUP", 3 => "DATA0", 11 => "DATA1", 2 => "ACK", 10 => "NAK", 14 => "STALL", _ => null };
            byte[] all = [.. bytes];
            if ((bytes[0] >> 4 ^ pid) != 0xF || name == null)
            {
                found.Add(new Decoded(from, end, "bad packet", "the PID does not check", all));
                continue;
            }
            var rest = all[1..];
            if (pid is 3 or 11)
            {
                var data = rest.Length > 2 ? rest[..^2] : [];
                var good = rest.Length >= 2 && (Crc(data, 16, 0x8005, 0xFFFF, true, 0) ^ 0xFFFF) == (uint)(rest[^2] | rest[^1] << 8);
                found.Add(new Decoded(from, end, string.Join(' ', data.Select(v => v.ToString("X2")).Prepend(name)) + (good ? "" : " CRC error"), good ? null : "CRC16 of the data wrong", all));
            }
            else if (rest.Length == 2)
            {
                var v = rest[0] | rest[1] << 8;
                var good = UsbCrc5(v, 11) == v >> 11;
                var what = pid == 5 ? $"{v & 0x7FF}" : $"{v & 0x7F:X2}.{v >> 7 & 0xF}";
                found.Add(new Decoded(from, end, $"{name} {what}{(good ? "" : " CRC error")}", good ? null : "CRC5 of the token wrong", all));
            }
            else
                found.Add(new Decoded(from, end, name, Bytes: all));
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- infrared ( RC5 )

    /// <summary>RC5: fourteen bits of 1.778 ms, each told by the way the line turns in its middle; a receiver idles high.
    /// Address, command ( 7 bits with the field bit ), T - the toggle bit.</summary>
    public static Decoded[] Rc5(Capture c, string source)
    {
        var x = LineOf(c, source);
        var size = c.Rate * 1.778e-3;
        var at = Changes(x);
        var idle = x.Length > 0 && x[0];
        var found = new List<Decoded>();
        double free = 0;
        for (var e = 0; e < at.Length; e++)
        {
            var start = at[e];
            if (start < free || x[start] == idle || start - (e > 0 ? at[e - 1] : 0) < size * 1.5)
                continue;
            double mid = start;
            int v = 1, n = 1, next = e;
            for (; n < 14; n++)
            {
                mid += size;
                while (next < at.Length && at[next] < mid - size * 0.25)
                    next++;
                if (next >= at.Length || at[next] > mid + size * 0.25)
                    break; // no turn in the middle of a bit
                mid = at[next];
                v = v * 2 + (x[at[next]] != idle ? 1 : 0);
            }
            if (n < 14)
                continue;
            int address = v >> 6 & 0x1F, command = v & 0x3F | ((v & 0x1000) != 0 ? 0 : 0x40);
            found.Add(new Decoded(Math.Max(0, Near(start - size / 2)), Near(mid + size / 2), $"addr {address} cmd {command}{((v & 0x800) != 0 ? " toggle=1" : " toggle=0")}",
                Bytes: [(byte)address, (byte)command]));
            free = mid + size;
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- parallel bus

    /// <summary>A clock and whatever stands on the other lines as it rises: the first eight sources of the capture ( d0..,
    /// then the inputs ), a bit each, the first the lowest; the place of the clock among them reads 0.</summary>
    public static Decoded[] Parallel(Capture c, string clk)
    {
        var names = Detect.Sources(c);
        var clock = Array.FindIndex(names, n => n.Equals(clk, StringComparison.OrdinalIgnoreCase));
        // the first eight lines that are not the clock, the first the lowest bit
        var data = Enumerable.Range(0, names.Length).Where(k => k != clock).Take(8).Select((k, bit) => (Bit: bit, Line: LineOf(c, names[k]))).ToArray();
        var at = Turns(LineOf(c, clk), true);
        var found = new Decoded[at.Length];
        for (var k = 0; k < at.Length; k++)
        {
            var i = at[k];
            var v = 0;
            foreach (var (bit, line) in data)
                if (line[i])
                    v |= 1 << bit;
            found[k] = new Decoded(i, k + 1 < at.Length ? at[k + 1] : i, v.ToString("X2"), Bytes: [(byte)v]);
        }
        return found;
    }

    // ------------------------------------------------------------------------------------------- for the commands and packets

    /// <summary>What a unit of a bus is counted by: its first words.</summary>
    internal static string Kind(string bus, string text) =>
        text.StartsWith("flight mode", StringComparison.Ordinal) ? "flight mode" : bus switch
        {
            "i2s" => "frames", "sbus" => "frames", "jtag" => text.StartsWith("test", StringComparison.Ordinal) ? "test-logic reset" : text.Split('[')[0],
            "usb" => text.StartsWith("bad", StringComparison.Ordinal) ? "bad packet" : text.Split(' ')[0], "parallel" => "words", "servo" => text.StartsWith("PPM", StringComparison.Ordinal) ? "PPM" : "pulses", "dht" => "readings",
            _ => string.Join(' ', text.Split(' ').Take(bus switch { "swd" => 4, "mdio" => 6, "rc5" => 4, "midi" => 3, "crsf" => 1, _ => 2 })).TrimEnd(','),
        };

    /// <summary>One of the commands of this file: its keys are taken, the head tells the whole, then the units.</summary>
    internal static (string Head, Decoded[] Units) Read(Capture c, string bus, Func<string> source, Func<string, string?> take)
    {
        string Need(string key) => take(key)?.ToLowerInvariant() ?? throw new ScopeException($"{bus}: give {key}=", "a source: d0, ch1 ...");
        double? Number(string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;
        bool? Flag(string key) => take(key) is { } t ? t is "on" or "1" : null;
        string Hz(double x) => Units.Si(x, "Hz", 4);

        switch (bus)
        {
            case "swd":
            {
                string clk = Need("clk"), dio = Need("dio");
                var units = Swd(c, clk, dio, (int)(Number("turn", 'n') ?? 1));
                return ($"SWD clk={clk} dio={dio}{(units.Length == 0 ? " ( nothing fits: clk= and dio= swapped, or turn= )" : "")}", units);
            }
            case "i2s":
            {
                string clk = Need("clk"), ws = Need("ws"), data = Need("data");
                var audio = I2s(c, clk, ws, data, take("fmt") ?? "i2s", (int)(Number("bits", 'n') ?? 0));
                return ($"I2S {Hz(audio.FrameRate)}, {audio.Bits} bits\nleft  {I2sAudio.Level(audio.Left, audio.Bits)}\nright {I2sAudio.Level(audio.Right, audio.Bits)}\nframes", audio.Frames);
            }
            case "dshot":
            {
                var src = source();
                var (rate, units) = Dshot(c, src);
                var kind = new[] { 150, 300, 600, 1200 }.FirstOrDefault(k => Math.Abs(rate / (k * 1000.0) - 1) < 0.1);
                var bidirectional = Digital.Of(c[src]).Idle;
                return ($"{src} DShot{(kind > 0 ? kind : "?")} ( bit {Units.Si(1 / rate, "s", 3)} ){(bidirectional ? " bidirectional ( inverted )" : "")}, throttle 48..2047, below: stop and commands", units);
            }
            case "sbus":
            {
                var src = source();
                var (u, units) = Sbus(c, src, Flag("inv"));
                return ($"{src} SBUS 100kBd 8E2{(u.Invert ? " inverted" : " not inverted")}, raw 992 = 1500 us, a step 0.625 us" +
                        (u.Errors > 0 ? $"\n{u.Errors} bytes with a wrong parity or no stop bit" : ""), units);
            }
            case "crsf":
            {
                var src = source();
                var (u, units) = Crsf(c, src, Number("baud", 'f'), Flag("inv"));
                var kinds = units.Where(x => x.Fault == null).GroupBy(x => Kind(bus, x.Text)).Select(g => $"{g.Key} x{g.Count()}");
                return ($"{src} CRSF {Units.Si(u.Baud, "Bd")}{(u.Invert ? " inverted" : "")}{(kinds.Any() ? "\n" + string.Join(", ", kinds) : "")}", units);
            }
            case "dht":
            {
                var src = source();
                return ($"{src} DHT", Dht(c, src, (int)(Number("type", 'n') ?? 0)));
            }
            case "servo":
            {
                var src = source();
                var units = Servo(c, src);
                var widths = units.Where(u => !u.Text.StartsWith("PPM", StringComparison.Ordinal)).Select(u => (u.To - u.From) / c.Rate * 1e6).ToArray();
                var told = "";
                if (widths.Length > 0)
                {
                    var mean = widths.Average();
                    var rms = Math.Sqrt(widths.Sum(w => (w - mean) * (w - mean)) / widths.Length);
                    told = $": widths {Units.Fixed(widths.Min(), 1)}..{Units.Fixed(widths.Max(), 1)} us, mean {Units.Fixed(mean, 1)}, rms spread {Units.Fixed(rms, 2)} us" +
                           $" ( a sample is {Units.Si(1 / c.Rate, "s", 3)} )";
                }
                return ($"{src} servo{told}", units); // the pace is told with the count
            }
            case "wiegand":
            {
                string d0 = Need("d0"), d1 = Need("d1");
                return ($"Wiegand d0={d0} d1={d1}", Wiegand(c, d0, d1));
            }
            case "ps2":
            {
                string clk = Need("clk"), data = Need("data");
                return ($"PS/2 clk={clk} data={data}", Ps2(c, clk, data));
            }
            case "mdio":
            {
                string mdc = Need("mdc"), mdio = Need("mdio");
                return ($"MDIO mdc={mdc} mdio={mdio}", Mdio(c, mdc, mdio));
            }
            case "midi":
            {
                var src = source();
                return ($"{src} MIDI 31250 Bd{(c.Rate / 31_250 < 4 ? " WARNING: under 4 samples a bit, raise rate=" : "")}", Midi(c, src));
            }
            case "jtag":
            {
                string tck = Need("tck"), tms = Need("tms"), tdi = Need("tdi");
                var tdo = take("tdo")?.ToLowerInvariant();
                return ($"JTAG tck={tck} tms={tms} tdi={tdi}{(tdo != null ? " tdo=" + tdo : "")}", Jtag(c, tck, tms, tdi, tdo));
            }
            case "usb":
            {
                string dp = Need("dp"), dm = Need("dm");
                var samples = c.Rate / 1_500_000;
                return ($"USB low speed dp={dp} dm={dm}{(samples < 3 ? $" WARNING: {Hz(c.Rate)} is under 3 samples a bit, nothing is read: 6 MS/s or more" : samples < 4 ? " WARNING: under 4 samples a bit, raise rate=" : "")}", Usb(c, dp, dm));
            }
            case "rc5":
            {
                var src = source();
                return ($"{src} IR RC5", Rc5(c, src));
            }
            case "parallel":
            {
                var clk = Need("clk");
                var names = Detect.Sources(c);
                return ($"parallel clk={clk}, bit 0 first: {string.Join(' ', names.Where(n => !n.Equals(clk, StringComparison.OrdinalIgnoreCase)).Take(8))}", Parallel(c, clk));
            }
            default:
                throw new ScopeException($"unknown bus {bus}", "see h analysis");
        }
    }
}
