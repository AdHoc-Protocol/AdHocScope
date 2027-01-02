// The links of a car beside CAN: LIN, the K-line ( ISO 9141-2, KWP2000 ), J1850 ( VPW and PWM ), the SENT and PSI5
// sensor links and plain PWM of sensors and actuators. Speeds, polarity and formats are found. Pure.

namespace AdHocScope;

/// <summary>One LIN frame: Id 0..3F, -1 when nothing followed the sync; Sum: "enhanced", "classic" or "".</summary>
public sealed record LinFrame(double From, double To, int Id, byte[] Data, string Sum, string? Fault)
{
    public string Text => Id < 0 ? "break, sync" : $"id {Id:X2} [{Data.Length}] {Bus.Hex(Data)}{(Sum.Length > 0 ? $" checksum {Sum}" : "")}";
    public Decoded Unit => new(From, To, Text, Fault, Data);
}

/// <summary>What a K-line carried: the speed, the wake up patterns seen, the frames ( Source - "tester" or "ecu 10" ).</summary>
public sealed record KLine(double Baud, List<string> Init, DiagMessage[] Messages, Decoded[] Frames);

/// <summary>One SENT fast message: the tick in seconds, the status nibble, the data nibbles, whether the CRC fits.</summary>
public sealed record SentFrame(double From, double To, double Tick, int Status, byte[] Data, bool Good);

public sealed record SentRead(double Tick, int Nibbles, bool Pause, bool Legacy, SentFrame[] Frames, List<string> Slow);

/// <summary>One state of a PWM line that held for some periods.</summary>
public sealed record PwmState(double From, double To, int Periods, double Frequency, double Duty, string? Note);

public static partial class Bus
{
    // ------------------------------------------------------------------------------------------- LIN

    /// <summary>LIN frames: the speed from the sync byte of each, both kinds of check sum, the parity of the identifier.</summary>
    public static (double Baud, Decoded[] Frames) Lin(Capture c, string source)
    {
        var read = LinFrames(c, source);
        return (read.Baud, [.. read.Frames.Select(f => f.Unit)]);
    }

    public static (double Baud, LinFrame[] Frames) LinFrames(Capture c, string source)
    {
        var line = Digitize(c[source], glitch: 2.5);
        var bit = 0.0;
        var syncs = LinSyncs(line, out var rest);
        if (syncs.Count > 0)
        {
            bit = syncs.Select(s => s.Bit).Order().ElementAt(syncs.Count / 2);
            // noise around the edges: nothing under a third of a bit counts
            line = Deglitch(line, bit * 0.35);
            syncs = LinSyncs(line, out rest);
        }
        var found = new List<LinFrame>();
        for (var k = 0; k < syncs.Count; k++)
        {
            var (brk, first, unit) = syncs[k];
            var end = k + 1 < syncs.Count ? syncs[k + 1].Break : line.Length;
            var bytes = new List<Octet>();
            foreach (var o in Octets(line, first + unit * 9.5, end - unit, unit, rest))
            {
                if (bytes.Count > 0 && o.From - bytes[^1].To > unit * (bytes.Count == 1 ? 60 : 24) || bytes.Count == 10)
                    break;
                bytes.Add(o);
            }
            if (bytes.Count == 0)
            {
                if (first + unit * 30 < line.Length)
                    found.Add(new LinFrame(brk, first + unit * 10, -1, [], "", "no identifier after it"));
                continue;
            }
            var pid = bytes[0].Value;
            int B(int n) => pid >> n & 1;
            var id = pid & 0x3F;
            var parity = (B(0) ^ B(1) ^ B(2) ^ B(4)) == B(6) && (1 ^ B(1) ^ B(3) ^ B(4) ^ B(5)) == B(7);
            var to = bytes[^1].To;
            // a record that ends within a response says nothing about it
            var cut = k == syncs.Count - 1 && line.Length - to < unit * (bytes.Count == 1 ? 60 : 16);
            var data = bytes.Count > 2 ? bytes.Skip(1).Take(bytes.Count - 2).Select(o => o.Value).ToArray() : [];
            byte Sum(int start)
            {
                var s = start;
                foreach (var x in data)
                {
                    s += x;
                    if (s > 255)
                        s -= 255;
                }
                return (byte)~s;
            }
            var check = bytes.Count < 3 ? "" : bytes[^1].Value == Sum(pid) && id < 0x3C ? "enhanced" : bytes[^1].Value == Sum(0) ? "classic" : bytes[^1].Value == Sum(pid) ? "enhanced" : "";
            var fault = !parity ? "parity of the identifier wrong" : bytes.Count == 1 ? "no slave answered" : bytes.Count == 2 ? "one byte after the identifier: a response is cut" :
                check.Length == 0 ? "checksum wrong" : bytes.Any(o => !o.Stop) ? "a byte without its stop bit" : null;
            if (cut && fault != null)
                continue;
            found.Add(new LinFrame(brk, to, id, data, check, fault));
        }
        return (bit > 0 ? c.Rate / Median([.. syncs.Select(s => s.Bit)]) : 0, [.. found]);
    }

    /// <summary>The diagnostic messages of the frames 3C ( to the slaves ) and 3D ( their answers ): node address, the
    /// transport byte, the service; longer ones joined.</summary>
    public static List<DiagMessage> LinDiagnostics(IReadOnlyList<LinFrame> frames)
    {
        var found = new List<DiagMessage>();
        var open = new Dictionary<int, (double From, byte[] Data, int Got)>();
        foreach (var f in frames.Where(f => f.Id is 0x3C or 0x3D && f.Fault == null && f.Data.Length == 8))
        {
            var d = f.Data;
            var source = f.Id == 0x3C ? $"master to node {d[0]:X2}" : $"node {d[0]:X2}";
            var type = d[1] >> 4;
            if (type == 0 && (d[1] & 15) is > 0 and <= 6)
                found.Add(new DiagMessage(f.From, f.To, source, d[2..(2 + (d[1] & 15))]));
            else if (type == 1)
            {
                var data = new byte[(d[1] & 15) << 8 | d[2]];
                d.AsSpan(3, Math.Min(5, data.Length)).CopyTo(data);
                open[f.Id] = (f.From, data, 5);
            }
            else if (type == 2 && open.TryGetValue(f.Id, out var m))
            {
                d.AsSpan(2, Math.Clamp(m.Data.Length - m.Got, 0, 6)).CopyTo(m.Data.AsSpan(Math.Min(m.Got, m.Data.Length)));
                open[f.Id] = m = (m.From, m.Data, m.Got + 6);
                if (m.Got >= m.Data.Length)
                {
                    found.Add(new DiagMessage(m.From, f.To, source, m.Data));
                    open.Remove(f.Id);
                }
            }
        }
        return found;
    }

    static double Median(List<double> values)
    {
        if (values.Count == 0)
            return 0;
        values.Sort();
        return values[values.Count / 2];
    }

    // a break ( a long dominant ) followed by the five evenly spaced falls of the sync byte 0x55
    static List<(double Break, double First, double Bit)> LinSyncs(Digital d, out bool rest)
    {
        // the bus rests high; an inverted line is taken when only that way has breaks ( a break may be the longest
        // stretch of a record, so the longest is no proof of the rest level )
        var found = LinSyncs(d, true);
        rest = true;
        var inverted = LinSyncs(d, false);
        if (inverted.Count > found.Count)
            (found, rest) = (inverted, false);
        return found;
    }

    static List<(double Break, double First, double Bit)> LinSyncs(Digital d, bool recessive)
    {
        var found = new List<(double, double, double)>();
        var edges = d.Edges;
        bool Falls(int i) => (d.First ^ (i & 1) == 0) != recessive; // after edge i the line is dominant
        for (var i = 0; i + 1 < edges.Count; i++)
        {
            if (!Falls(i))
                continue;
            var low = edges[i + 1] - edges[i];
            var f = i + 2;
            if (f + 8 >= edges.Count)
                break;
            var bit = (edges[f + 8] - edges[f]) / 8;
            // ten bits and more are a break at the speed of its sync
            if (low < bit * 10.5 || low > bit * 40)
                continue;
            var even = true;
            for (var k = 1; k <= 4 && even; k++)
                even = Math.Abs(edges[f + 2 * k] - edges[f + 2 * k - 2] - 2 * bit) < bit * 0.45;
            if (even && edges[f] - edges[i + 1] < bit * 20)
                found.Add((edges[i], edges[f], bit));
        }
        return found;
    }

    // ------------------------------------------------------------------------------------------- K-line

    static readonly double[] KRates = [10_400, 9_600, 4_800, 15_625, 19_200, 38_400, 57_600, 115_200];

    /// <summary>The K-line of ISO 9141-2 and ISO 14230 ( KWP2000 ): the wake up, the bytes, the frames with their check
    /// sum. 10400 baud as a rule; another speed is found by the framing.</summary>
    public static KLine KLineRead(Capture c, string source, double? baud = null)
    {
        var line = Digitize(c[source], glitch: 2.5, minSwing: 1.0);
        // high at rest; a low longer than that is a wake up pattern or a break
        var rest = line.Pulses(true).Where(p => p.High).Sum(p => p.Width) >= line.Length * 0.4;
        var init = new List<string>();
        var ms = c.Rate / 1000;
        var skip = 0.0; // where the wake up ends
        var pulses = line.Pulses().ToArray();
        for (var i = 0; i + 1 < pulses.Length; i++)
        {
            var p = pulses[i];
            if (p.High == rest)
                continue;
            if (p.Width is var w && w > 22 * ms && w < 28 * ms && pulses[i + 1].Width > 20 * ms)
            {
                init.Add($"fast init ( 25 ms low, 25 ms high ) at t={Report.At(c.Time(p.From))}");
                skip = Math.Max(skip, p.To + 20 * ms);
            }
            else if (p.Width > 150 * ms)
            {
                // five baud: a start bit, the address low bit first, parity, stop; 200 ms a bit
                var bit5 = 200 * ms;
                var address = 0;
                for (var k = 0; k < 8; k++)
                    if (line.At(p.From + bit5 * (1.5 + k)) == rest)
                        address |= 1 << k;
                init.Add($"5 baud init with address {address & 0x7F:X2} at t={Report.At(c.Time(p.From))}");
                skip = Math.Max(skip, p.From + bit5 * 10);
                while (i + 1 < pulses.Length && pulses[i + 1].From < skip)
                    i++;
            }
        }

        // the speed: the one whose framing reads the most bytes with stop bits
        var rates = baud is { } given ? [given] : KRates;
        double speed = 0;
        var bytes = new List<Octet>();
        var best = double.NegativeInfinity;
        var measured = Deglitch(line, 4).Unit(9) is > 0 and var unit ? c.Rate / unit : 0;
        foreach (var rate in rates)
        {
            var bit = c.Rate / rate;
            if (bit < 4)
                continue;
            var clean = Deglitch(line, bit * 0.35);
            var trial = Octets(clean, skip, clean.Length, bit, rest).Take(400).ToList();
            var score = (double)trial.Sum(o => o.Stop ? 1 : -4) - (measured > 0 ? Math.Abs(Math.Log(rate / measured)) * 3 : 0);
            // a slower reading of the same pulses finds fewer bytes, a faster one breaks the framing
            if (score > best)
                (best, speed, bytes) = (score, rate, Octets(clean, skip, clean.Length, bit, rest).ToList());
        }
        if (speed == 0)
            throw new ScopeException("kl: the sample rate is too low for the K-line", "50 kS/s or more: 10400 baud needs 4 samples a bit at least, 10 are better");
        if (bytes.Count == 0 && init.Count == 0)
            throw new ScopeException("kl: no byte and no wake up", "capture while the tool talks: trigger on the falling edge of the K-line, or record( ) over the connect");

        var frames = new List<Decoded>();
        var messages = new List<DiagMessage>();
        var values = bytes.Select(o => o.Value).ToArray();
        // the echo of a wake up: 55 and two key bytes of the slow init
        for (var i = 0; i < bytes.Count;)
        {
            if (values[i] == 0x55 && i + 2 < bytes.Count && init.Count > 0 && messages.Count == 0)
            {
                init.Add($"sync 55, key bytes {values[i + 1]:X2} {values[i + 2]:X2} ( {(values[i + 1] == 0x08 || values[i + 1] == 0x94 ? "ISO 9141-2" : "KWP2000")} )");
                i += 3;
                // the tester answers the second key byte inverted, the ECU the address inverted
                while (i < bytes.Count && (values[i] == (byte)~values[i - 1] || values[i] == 0xCC))
                    i++;
                continue;
            }
            var (length, header) = KFrame(values, i);
            var broken = false;
            if (length == 0 || Enumerable.Range(i, Math.Max(0, length - 1)).Sum(k => values[k]) % 256 != values[i + length - 1])
            {
                // no header fits: the bytes up to the next pause
                length = 1;
                while (i + length < bytes.Count && bytes[i + length].From - bytes[i + length - 1].To < 5 * ms)
                    length++;
                broken = true;
                header = length > 4 && values[i] is 0x68 or 0x48 ? 3 : 0;
            }
            var frame = values[i..(i + length)];
            var from = bytes[i].From;
            var to = bytes[i + length - 1].To;
            var fault = broken ? length < 3 ? "too short for a frame" : "checksum wrong" : bytes.Skip(i).Take(length).Any(o => !o.Stop) ? "a byte without its stop bit" : null;
            var payload = !broken && header > 0 && length > header + 1 ? frame[header..^1] : [];
            var who = frame.Length > 2 && payload.Length > 0 ? frame[0] == 0x68 || header >= 3 && frame[2] == 0xF1 ? "tester" : header >= 3 ? $"ecu {frame[2]:X2}" : payload.Length > 0 && IsAnswer(payload) ? "ecu" : "tester" : "";
            if (payload.Length > 0 && header == 1)
                who = IsAnswer(payload) ? "ecu" : "tester";
            frames.Add(new Decoded(from, to, $"{Hex(frame, 24)}{(payload.Length > 0 ? $"  {who}: {Meaning(payload)}" : "")}", fault, frame));
            if (payload.Length > 0)
                messages.Add(new DiagMessage(from, to, who, payload, fault));
            i += length;
        }
        return new KLine(speed, init, [.. messages], [.. frames]);
    }

    // the length of the frame that begins at i by its header, the check sum included, and the length of the header
    static (int Length, int Header) KFrame(byte[] b, int i)
    {
        var format = b[i];
        var left = b.Length - i;
        // ISO 9141-2: 68 6A F1 asks, 48 6B xx answers; the length is told by the check sum alone
        if (left >= 5 && (format == 0x68 && b[i + 1] == 0x6A || format == 0x48 && b[i + 1] == 0x6B))
        {
            var sum = b[i] + b[i + 1] + b[i + 2] + b[i + 3];
            for (var n = 5; n <= Math.Min(left, 11); n++, sum += b[i + n - 2])
                if ((byte)sum == b[i + n - 1] && (i + n == b.Length || n == 11 || b[i + n] is 0x48 or 0x68 || (format & 0xC0) != 0))
                    return (n, 3);
            return (0, 3);
        }
        var length = format & 0x3F;
        var header = (format & 0xC0) == 0 ? 1 : 3;
        if (length == 0)
        {
            if (left <= header)
                return (0, header);
            length = b[i + header];
            header++;
        }
        var total = header + length + 1;
        return total <= left && length > 0 ? (total, header) : (0, header);
    }

    // ------------------------------------------------------------------------------------------- J1850

    /// <summary>SAE J1850: variable pulse width of 10.4 kbit/s ( GM, Chrysler ) or pulse width modulation of 41.6 kbit/s
    /// ( Ford ), told by the widths. Each frame: three header bytes, the data, a CRC.</summary>
    public static (bool Pwm, Decoded[] Frames) J1850(Capture c, string source, string? mode = null)
    {
        var line = Digitize(c[source], glitch: 2.5, minSwing: 1.0);
        line = Deglitch(line, c.Rate * 3e-6);
        var us = c.Rate / 1e6;
        if (us < 0.495)
            throw new ScopeException($"j8: the rate is too low ( {Units.Si(c.Rate, "S/s", 3)} )", "500 kS/s or more for VPW, 1 MS/s for PWM");
        // passive is the lower level; only a rest longer than any symbol says the line is inverted
        var longest = line.Pulses(true).MaxBy(p => p.Width);
        var passive = longest.Width > 320 * us && longest.High;
        var pulses = line.Pulses(true).ToArray();
        var widths = pulses.Skip(1).SkipLast(1).Select(p => p.Width / us).Where(w => w < 300).Order().ToArray();
        var pwm = mode != null ? mode.StartsWith('p') : widths.Length > 0 && widths[widths.Length / 4] < 30;
        var found = new List<Decoded>();
        for (var i = 1; i < pulses.Length; i++)
        {
            var p = pulses[i];
            var w = p.Width / us;
            if (p.High == passive || (pwm ? w is < 27 or > 40 : w is < 163 or > 260))
                continue;
            var bits = new List<int>();
            var to = p.To;
            var k = i + 1;
            var cut = false;
            if (pwm)
            {
                // after the start of frame 16 us passive; then a bit every 24 us: active 8 us is a one, 16 us a zero
                for (k = i + 2; k < pulses.Length; k += 2)
                {
                    var active = pulses[k].Width / us;
                    if (pulses[k].High == passive || active > 22)
                        break;
                    bits.Add(active < 12 ? 1 : 0);
                    to = pulses[k].To;
                    if (k + 1 >= pulses.Length || pulses[k + 1].Width / us > 30)
                        break;
                }
            }
            else
            {
                for (; k < pulses.Length; k++)
                {
                    var width = pulses[k].Width / us;
                    var isPassive = pulses[k].High == passive;
                    if (width > 163 || width < 34)
                        break;
                    var longer = width > 96;
                    bits.Add(isPassive ? longer ? 1 : 0 : longer ? 0 : 1);
                    to = pulses[k].To;
                }
            }
            cut = to >= line.Length - 1;
            i = Math.Max(i, k - 1);
            var bytes = new byte[bits.Count / 8];
            for (var b = 0; b < bytes.Length * 8; b++)
                bytes[b / 8] = (byte)(bytes[b / 8] << 1 | bits[b]);
            if (cut || bytes.Length == 0)
                continue;
            var fault = bytes.Length < 2 ? "too short for a frame" : Crc(bytes.AsSpan(0, bytes.Length - 1), 8, 0x1D, 0xFF, false, 0xFF) != bytes[^1] ? "CRC wrong" :
                bits.Count % 8 != 0 ? $"{bits.Count} bits are not whole bytes" : null;
            var payload = fault == null && bytes.Length > 4 ? bytes[3..^1] : [];
            var meaning = payload.Length > 0 && bytes[0] is 0x68 or 0x48 or 0xC4 or 0x61 or 0x41 ? $"  {(IsAnswer(payload) ? $"ecu {bytes[2]:X2}" : "tester")}: {Meaning(payload)}" : "";
            found.Add(new Decoded(p.From, to, $"{Hex(bytes.Take(Math.Min(3, bytes.Length)))} | {(bytes.Length > 4 ? Hex(bytes[3..^1]) : "")}{meaning}", fault, bytes));
        }
        return (pwm, [.. found]);
    }

    /// <summary>The diagnostic messages among J1850 frames ( header 68 6A / 48 6B / C4 .. ).</summary>
    public static List<DiagMessage> J1850Messages(IReadOnlyList<Decoded> frames) =>
        [.. frames.Where(f => f.Fault == null && f.Bytes is { Length: > 4 } b && b[0] is 0x68 or 0x48 or 0xC4 or 0x61 or 0x41)
            .Select(f => { var payload = f.Bytes![3..^1]; return new DiagMessage(f.From, f.To, IsAnswer(payload) ? $"ecu {f.Bytes![2]:X2}" : "tester", payload); })];

    // ------------------------------------------------------------------------------------------- SENT

    static readonly int[] SentTable = [0, 13, 7, 10, 14, 3, 9, 4, 1, 12, 6, 11, 15, 2, 8, 5];

    static int SentCrc(ReadOnlySpan<byte> nibbles, bool legacy)
    {
        var crc = 5;
        foreach (var n in nibbles)
            crc = SentTable[crc] ^ n;
        return legacy ? crc : SentTable[crc];
    }

    /// <summary>SENT ( SAE J2716 ): a calibration pulse of 56 ticks, a status nibble, the data nibbles, a CRC, each
    /// nibble 12..27 ticks from falling edge to falling edge. The tick, the number of nibbles and a pause pulse are
    /// found; the slow channel of the status bits is read too.</summary>
    public static SentRead Sent(Capture c, string source, double? tick = null)
    {
        var line = Deglitch(Digitize(c[source], glitch: 2.5, minSwing: 0.5), c.Rate * 0.6e-6);
        var falls = new List<double>(line.Edges.Count / 2 + 1);
        for (var i = 0; i < line.Edges.Count; i++)
            if ((line.First ^ (i & 1) == 0) == false)
                falls.Add(line.Edges[i]);
        if (falls.Count < 10)
            throw new ScopeException($"sj: {falls.Count} falling edges, a SENT message has ten", "take a longer record: 2 ms and more; the line of the sensor, not its supply");
        var gap = new double[falls.Count - 1];
        for (var i = 0; i < gap.Length; i++)
            gap[i] = falls[i + 1] - falls[i];

        // the intervals that look like a calibration pulse: what follows are nibbles of its tick
        var us = c.Rate / 1e6;
        var cals = new List<int>();
        for (var i = 0; i < gap.Length; i++)
        {
            var t = gap[i] / 56;
            if (t < 0.5 * us || t > 100 * us || tick is { } want && Math.Abs(t / (want * c.Rate) - 1) > 0.25)
                continue;
            var n = 0;
            while (n < 6 && i + 1 + n < gap.Length && gap[i + 1 + n] > t * 11.4 && gap[i + 1 + n] < t * 27.6)
                n++;
            if (n >= 5 || n >= 3 && i + 1 + n == gap.Length)
                cals.Add(i);
        }
        // of the calibration pulses the common length: a pause pulse of the same length would break it
        if (cals.Count == 0)
            throw new ScopeException("sj: no calibration pulse of 56 ticks with nibbles after it", "not SENT, or the rate is too low ( 10 samples a tick: 4 MS/s for a 3 us tick ), or give tick=");
        var common = cals.Select(i => gap[i]).Order().ElementAt(cals.Count / 2);
        cals.RemoveAll(i => Math.Abs(gap[i] / common - 1) > 0.22);
        var steps = cals.Zip(cals.Skip(1), (a, b) => b - a).Where(s => s is >= 5 and <= 12).GroupBy(s => s).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(9);

        // nibbles: status, data, CRC; one more interval between calibrations is the pause pulse. The CRC decides
        (int Nibbles, bool Pause, bool Legacy, int Good) pick = (6, false, false, -1);
        foreach (var pause in new[] { false, true })
        {
            var n = steps - 3 - (pause ? 1 : 0);
            if (n < 1 || n > 8)
                continue;
            foreach (var legacy in new[] { false, true })
            {
                var good = 0;
                foreach (var i in cals.Take(64))
                    if (Nibbles(i, n) is { } m && SentCrc(m.AsSpan(1, n), legacy) == m[n + 1])
                        good++;
                // the standard data of six nibbles first where the sums say the same
                if (good > pick.Good || good == pick.Good && n == 6)
                    pick = (n, pause, legacy, good);
            }
        }

        byte[]? Nibbles(int cal, int data)
        {
            var t = gap[cal] / 56;
            if (cal + data + 2 >= gap.Length)
                return null;
            var o = new byte[data + 2];
            for (var k = 0; k < o.Length; k++)
            {
                var v = (int)Math.Round(gap[cal + 1 + k] / t) - 12;
                if (v is < 0 or > 15)
                    return null;
                o[k] = (byte)v;
            }
            return o;
        }

        var frames = new List<SentFrame>();
        foreach (var i in cals)
        {
            if (i + pick.Nibbles + 2 >= gap.Length)
                break;
            var from = falls[i];
            var to = falls[i + pick.Nibbles + 3];
            if (Nibbles(i, pick.Nibbles) is not { } m)
            {
                frames.Add(new SentFrame(from, to, gap[i] / 56 / c.Rate, 0, [], false));
                continue;
            }
            frames.Add(new SentFrame(from, to, gap[i] / 56 / c.Rate, m[0], m[1..^1], SentCrc(m.AsSpan(1, pick.Nibbles), pick.Legacy) == m[^1]));
        }
        return new SentRead(common / 56 / c.Rate, pick.Nibbles, pick.Pause, pick.Legacy, [.. frames], SentSlow(frames));
    }

    // the slow channel: bit 2 and bit 3 of the status nibbles of 16 ( short ) or 18 ( enhanced ) messages in a row
    static List<string> SentSlow(List<SentFrame> frames)
    {
        var found = new List<string>();
        var bit2 = frames.Select(f => f.Good ? f.Status >> 2 & 1 : -1).ToArray();
        var bit3 = frames.Select(f => f.Good ? f.Status >> 3 & 1 : -1).ToArray();
        for (var i = 0; i + 16 <= frames.Count; i++)
        {
            int Take(int[] bits, int from, int count)
            {
                var v = 0;
                for (var k = 0; k < count; k++)
                {
                    if (bits[i + from + k] < 0)
                        return -1;
                    v = v << 1 | bits[i + from + k];
                }
                return v;
            }
            if (bit3[i] != 1)
                continue;
            if (Take(bit3, 0, 16) == 0x8000)
            {
                var word = Take(bit2, 0, 16);
                if (word < 0)
                    continue;
                int id = word >> 12, data = word >> 4 & 0xFF, sum = word & 15;
                if (SentCrc([(byte)id, (byte)(data >> 4), (byte)(data & 15)], false) == sum)
                    found.Add($"id {id:X} = {data}");
                i += 15;
            }
            else if (i + 18 <= frames.Count && Take(bit3, 0, 7) == 0x7E && bit3[i + 12] == 0 && bit3[i + 17] == 0)
            {
                var wide = bit3[i + 7] == 1;
                int first = Take(bit3, 8, 4), second = Take(bit3, 13, 4), data = Take(bit2, 6, 12);
                if (first < 0 || second < 0 || data < 0)
                    continue;
                found.Add(wide ? $"id {first:X} = {second << 12 | data} ( enhanced, CRC6 not checked )" : $"id {first << 4 | second:X2} = {data} ( enhanced, CRC6 not checked )");
                i += 17;
            }
        }
        return found;
    }

    // ------------------------------------------------------------------------------------------- PSI5

    /// <summary>PSI5 of airbag and pressure sensors, read as the voltage of a shunt in the supply wire: Manchester at
    /// 125 or 189 kbit/s, a high current pulse is the upper level; two start bits 00, the data low bit first, then a
    /// parity bit or a CRC of three.</summary>
    public static (double BitRate, int DataBits, bool UseCrc, Decoded[] Frames) Psi5(Capture c, string source, double? baud = null, int? bits = null, string? check = null)
    {
        var line = Digitize(c[source], glitch: 2.5, minSwing: 0.005);
        var half = Deglitch(line, c.Rate * 0.6e-6).Unit(2);
        if (half <= 0)
            throw new ScopeException("p5: no pulse", "the voltage across a shunt of 2..50 ohm in the supply wire of the sensor");
        var measured = c.Rate / (half * 2);
        var rate = baud ?? (Math.Abs(measured / 125_000 - 1) < 0.15 ? 125_000 : Math.Abs(measured / 189_000 - 1) < 0.15 ? 189_000 : measured);
        // the standard has two speeds: anything far from them is another signal, unless the caller knows better
        if (baud == null && rate is not (125_000 or 189_000))
            throw new ScopeException($"p5: the pulses run at {Units.Si(rate, "bit/s", 3)}, PSI5 at 125 or 189 kbit/s", "not PSI5 on this line ( id tells what is on it ), or give baud=");
        var bit = c.Rate / rate;
        line = Deglitch(line, bit * 0.2);
        var rest = line.Idle;
        var edges = line.Edges;
        var raw = new List<(double From, double To, List<int> Bits)>();
        for (var e = 0; e < edges.Count; e++)
        {
            // the first change after a rest: the middle of the first start bit
            if (e > 0 && edges[e] - edges[e - 1] < bit * 1.6 || (line.First ^ (e & 1) == 0) == rest)
                continue;
            var middle = edges[e];
            var found = new List<int>();
            var next = e;
            while (true)
            {
                found.Add(line.At(middle - bit / 4) != rest ? 1 : 0);
                var due = middle + bit;
                var seen = -1;
                while (next + 1 < edges.Count && edges[next + 1] < due + bit * 0.3)
                {
                    next++;
                    if (edges[next] > due - bit * 0.3)
                        seen = next;
                }
                if (seen < 0)
                    break;
                middle = edges[seen];
            }
            raw.Add((edges[e] - bit / 2, middle + bit / 2, found));
            e = next;
        }
        if (raw.Count == 0)
            throw new ScopeException("p5: no frame", "frames come with each sync pulse of the control unit, or by themselves every 228 us and more");
        var length = raw.GroupBy(r => r.Bits.Count).OrderByDescending(g => g.Count()).First().Key;

        static int Parity(List<int> b, int data) => b.Skip(2).Take(data + 1).Sum() & 1;
        static bool CrcFits(List<int> b, int data)
        {
            var crc = 7;
            foreach (var x in b.Skip(2).Take(data).Concat([0, 0, 0]))
            {
                crc = crc << 1 | x;
                if ((crc & 8) != 0)
                    crc ^= 0xB;
            }
            return crc == (b[2 + data] << 2 | b[3 + data] << 1 | b[4 + data]);
        }

        var useCrc = check != null ? check.StartsWith('c') :
            length >= 8 && raw.Count(r => r.Bits.Count == length && CrcFits(r.Bits, length - 5)) > raw.Count(r => r.Bits.Count == length && length >= 4 && Parity(r.Bits, length - 3) == 0);
        var payload = bits ?? Math.Max(1, length - 2 - (useCrc ? 3 : 1));
        var frames = raw.Select(r =>
        {
            var want = payload + 2 + (useCrc ? 3 : 1);
            var fault = r.Bits.Count != want ? $"{r.Bits.Count} bits where {want} are due" : r.Bits[0] != 0 || r.Bits[1] != 0 ? "the start bits are not 00" :
                (useCrc ? CrcFits(r.Bits, payload) : Parity(r.Bits, payload) == 0) ? null : useCrc ? "CRC wrong" : "parity wrong";
            var value = 0L;
            for (var i = Math.Min(payload, r.Bits.Count - 2) - 1; i >= 0; i--)
                value = value << 1 | (uint)r.Bits[2 + i];
            var signed = payload is >= 8 and < 63 && (value >> (payload - 1) & 1) != 0 ? value - (1L << payload) : value;
            return new Decoded(r.From, r.To, $"data {value} ( signed {signed}, 0x{value:X} )", fault);
        }).ToArray();
        return (rate, payload, useCrc, frames);
    }

    // ------------------------------------------------------------------------------------------- PWM

    /// <summary>A pulse width modulated line of a sensor or an actuator as the states it went through: each frequency and
    /// duty, from when, for how many periods. The active level is the upper one ( low=true: the lower ).</summary>
    public static (PwmState[] States, double[] Duty, double[] Frequency) Pwm(Capture c, string source, bool low = false, double tolerance = 0.02)
    {
        var line = Deglitch(Digitize(c[source]), 2.5);
        var edges = line.Edges;
        var starts = new List<int>(); // the edges that turn the line active
        for (var i = 0; i < edges.Count; i++)
            if ((line.First ^ (i & 1) == 0) != low)
                starts.Add(i);
        if (starts.Count < 3)
            throw new ScopeException($"du: {edges.Count} edges, under two periods", $"the line stays {(line.First != low ? "active" : "inactive")} most of the {Units.Si(c.Seconds, "s", 3)}: a longer record");
        var duty = new double[starts.Count - 1];
        var frequency = new double[starts.Count - 1];
        for (var k = 0; k < duty.Length; k++)
        {
            var period = edges[starts[k + 1]] - edges[starts[k]];
            duty[k] = 100 * (edges[starts[k] + 1] - edges[starts[k]]) / period;
            frequency[k] = c.Rate / period;
        }
        var usual = frequency.Order().ElementAt(frequency.Length / 2);
        // a sample more or less on an edge is no change
        var jitter = 100 * 2.0 / (c.Rate / usual);
        var states = new List<PwmState>();
        var from = 0;
        double sumDuty = 0, sumF = 0;
        for (var k = 0; k <= duty.Length; k++)
        {
            var n = k - from;
            if (k < duty.Length && (n == 0 || Math.Abs(duty[k] - sumDuty / n) <= Math.Max(tolerance * 100, jitter) && Math.Abs(frequency[k] / (sumF / n) - 1) <= Math.Max(tolerance, jitter / 100)))
            {
                sumDuty += duty[k];
                sumF += frequency[k];
                continue;
            }
            var f = sumF / n;
            states.Add(new PwmState(edges[starts[from]], edges[starts[k]], n, f, sumDuty / n,
                f < usual * 0.66 ? n == 1 && f > usual * 0.4 ? "a pulse is missing" : "slower than usual: a dropout" : f > usual * 1.5 ? "faster than usual: an extra pulse or a spike" : null));
            (from, sumDuty, sumF) = (k, 0, 0);
            if (k < duty.Length)
                k--;
        }
        return ([.. states], duty, frequency);
    }
}
