// Test signals for the decoders: encoders written here from the standards ( nothing is shared with the decoders they
// test ) and an analog model of a line - slew, ringing, noise, ground offset, a second wire of a differential pair.

using AdHocScope;

/// <summary>A line as a list of levels held for some time, seconds.</summary>
sealed class Wire
{
    public readonly List<(double For, double Level)> Parts = [];
    public double Time;

    public Wire Hold(double level, double seconds)
    {
        if (seconds > 0)
        {
            Parts.Add((seconds, level));
            Time += seconds;
        }
        return this;
    }

    public Wire Bits(IEnumerable<int> bits, double bit, double zero, double one)
    {
        foreach (var b in bits)
            Hold(b != 0 ? one : zero, bit);
        return this;
    }
}

/// <summary>What a real line does to the levels. All volts and seconds.</summary>
sealed class Real
{
    public double Noise, Ring, RingPeriod = 100e-9, RingDecay = 150e-9, Slew, Offset, Gain = 1;
    public int Seed = 1;
    /// <summary>Spikes of one sample, their height and how many per million samples.</summary>
    public double Spike, SpikesPerMillion;

    public float[] Render(Wire w, double rate)
    {
        var n = (int)(w.Time * rate);
        var v = new float[n];
        var random = new Random(Seed);
        var i = 0;
        double end = 0, level = w.Parts.Count > 0 ? w.Parts[0].Level : 0, shown = level;
        var alpha = Slew > 0 ? 1 - Math.Exp(-1 / rate / Slew) : 1;
        double edgeAt = -1, step = 0;
        foreach (var (duration, next) in w.Parts)
        {
            if (next != level)
                (edgeAt, step) = (end, next - level);
            level = next;
            end += duration;
            for (; i < n && i / rate < end; i++)
            {
                shown += (level - shown) * alpha;
                var x = shown;
                if (Ring > 0 && edgeAt >= 0)
                {
                    var t = i / rate - edgeAt;
                    if (t < 8 * RingDecay)
                        x += Ring * step * Math.Exp(-t / RingDecay) * Math.Sin(2 * Math.PI * t / RingPeriod);
                }
                if (Noise > 0)
                    x += Noise * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
                if (SpikesPerMillion > 0 && random.NextDouble() < SpikesPerMillion * 1e-6)
                    x += random.Next(2) == 0 ? Spike : -Spike;
                v[i] = (float)(x * Gain + Offset);
            }
        }
        return v;
    }
}

static class Make
{
    public static Capture Of(double rate, params float[][] channels)
    {
        var c = new Capture { Rate = rate, Triggered = true, Name = "generated" };
        for (var i = 0; i < channels.Length; i++)
            c.Channels.Add(new Channel($"ch{i + 1}", channels[i], -1e3, 1e3));
        return c;
    }

    /// <summary>The samples from .. to ( fractions of the whole ) - frames cut at both ends.</summary>
    public static float[] Cut(float[] v, double from, double to) => v[(int)(v.Length * from)..(int)(v.Length * to)];

    // --------------------------------------------------------------------------------------------- UART

    /// <summary>parity: 0 none, 1 even, 2 odd. gap: idle after a byte, in bits.</summary>
    public static Wire Uart(Wire w, IEnumerable<byte> bytes, double baud, double high, double low, int parity = 0, double gap = 0)
    {
        var bit = 1 / baud;
        foreach (var b in bytes)
        {
            w.Hold(low, bit);
            var ones = 0;
            for (var i = 0; i < 8; i++)
            {
                var one = (b >> i & 1) != 0;
                ones += one ? 1 : 0;
                w.Hold(one ? high : low, bit);
            }
            if (parity != 0)
                w.Hold(((ones & 1) ^ (parity == 2 ? 1 : 0)) != 0 ? high : low, bit);
            w.Hold(high, bit * (1 + gap));
        }
        return w;
    }

    // --------------------------------------------------------------------------------------------- CAN

    static void Push(List<int> bits, uint value, int count)
    {
        for (var i = count - 1; i >= 0; i--)
            bits.Add((int)(value >> i & 1));
    }

    static uint Crc(List<int> bits, uint poly, int width, uint init)
    {
        var crc = init;
        var mask = (1u << width) - 1;
        foreach (var b in bits)
        {
            var feed = b ^ (int)(crc >> (width - 1) & 1);
            crc = crc << 1 & mask;
            if (feed != 0)
                crc ^= poly;
        }
        return crc;
    }

    static List<int> Stuffed(List<int> bits)
    {
        var o = new List<int>();
        var run = 0;
        var last = -1;
        foreach (var b in bits)
        {
            if (run == 5)
            {
                o.Add(1 - last);
                last = 1 - last;
                run = 1;
            }
            o.Add(b);
            run = b == last ? run + 1 : 1;
            last = b;
        }
        return o;
    }

    /// <summary>A classic data frame as the bits on the bus, 1 recessive, the acknowledge given by a receiver.</summary>
    public static List<int> CanBits(uint id, byte[] data, bool extended = false, bool remote = false, bool ack = true, bool badCrc = false)
    {
        var bits = new List<int> { 0 };
        if (extended)
        {
            Push(bits, id >> 18, 11);
            bits.Add(1); // SRR
            bits.Add(1); // IDE
            Push(bits, id & 0x3FFFF, 18);
            bits.Add(remote ? 1 : 0);
            Push(bits, 0, 2);
        }
        else
        {
            Push(bits, id, 11);
            bits.Add(remote ? 1 : 0);
            Push(bits, 0, 2);
        }
        Push(bits, (uint)data.Length, 4);
        if (!remote)
            foreach (var b in data)
                Push(bits, b, 8);
        var crc = Crc(bits, 0x4599, 15, 0) ^ (badCrc ? 0x10u : 0);
        Push(bits, crc, 15);
        var o = Stuffed(bits);
        // a stuff bit is due after the last five alike of the check sum too
        if (o.Count >= 5 && o.Skip(o.Count - 5).Distinct().Count() == 1)
            o.Add(1 - o[^1]);
        o.Add(1); // CRC delimiter
        o.Add(ack ? 0 : 1);
        o.Add(1);
        for (var i = 0; i < 7; i++)
            o.Add(1);
        return o;
    }

    public static readonly int[] FdLength = [0, 1, 2, 3, 4, 5, 6, 7, 8, 12, 16, 20, 24, 32, 48, 64];

    /// <summary>A CAN FD frame ( ISO 11898-1:2015 ) as ( bit, is in the fast data phase ).</summary>
    public static List<(int Bit, bool Fast)> CanFdBits(uint id, byte[] data, bool extended = false, bool brs = true, bool ack = true, bool badCrc = false)
    {
        var dlc = Array.FindIndex(FdLength, n => n >= data.Length);
        var padded = new byte[FdLength[dlc]];
        data.CopyTo(padded, 0);
        var bits = new List<int> { 0 };
        if (extended)
        {
            Push(bits, id >> 18, 11);
            bits.Add(1); // SRR
            bits.Add(1); // IDE
            Push(bits, id & 0x3FFFF, 18);
            bits.Add(0); // RRS
        }
        else
        {
            Push(bits, id, 11);
            bits.Add(0); // RRS
            bits.Add(0); // IDE
        }
        bits.Add(1); // FDF
        bits.Add(0); // res
        bits.Add(brs ? 1 : 0);
        var brsAt = bits.Count - 1;
        bits.Add(0); // ESI
        Push(bits, (uint)dlc, 4);
        foreach (var b in padded)
            Push(bits, b, 8);

        // dynamic stuffing up to the end of the data; a stuff bit due right after it is replaced by the fixed one
        var o = new List<int>();
        var fast = new List<bool>();
        int run = 0, last = -1, stuffed = 0;
        for (var i = 0; i < bits.Count; i++)
        {
            if (run == 5)
            {
                o.Add(1 - last);
                fast.Add(brs && i > brsAt);
                last = 1 - last;
                run = 1;
                stuffed++;
            }
            o.Add(bits[i]);
            fast.Add(brs && i > brsAt);
            run = bits[i] == last ? run + 1 : 1;
            last = bits[i];
        }
        var gray = (stuffed % 8) ^ (stuffed % 8 >> 1);
        var count = new List<int>();
        Push(count, (uint)gray, 3);
        count.Add((count[0] + count[1] + count[2]) & 1);

        var width = padded.Length > 16 ? 21 : 17;
        var covered = new List<int>(o);
        covered.AddRange(count);
        var crc = Crc(covered, width == 17 ? 0x1685Bu : 0x102899u, width, 1u << (width - 1)) ^ (badCrc ? 0x10u : 0);
        var field = new List<int>(count);
        Push(field, crc, width);
        for (var i = 0; i < field.Count; i++)
        {
            if (i % 4 == 0)
            {
                o.Add(1 - o[^1]);
                fast.Add(brs);
            }
            o.Add(field[i]);
            fast.Add(brs);
        }
        o.Add(1); // CRC delimiter
        fast.Add(brs);
        o.Add(ack ? 0 : 1);
        fast.Add(false);
        for (var i = 0; i < 8; i++)
        {
            o.Add(1);
            fast.Add(false);
        }
        return [.. o.Select((b, i) => (b, fast[i]))];
    }

    /// <summary>Frames on a bus: the wire is 1 for recessive, 0 for dominant. point: the sample point of the node.</summary>
    public static Wire Can(Wire w, IEnumerable<(int Bit, bool Fast)> frame, double bit, double fastBit, double point = 0.75)
    {
        var list = frame.ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var (b, fast) = list[i];
            var time = fast ? fastBit : bit;
            // the rate switches at the sample point of BRS and of the CRC delimiter
            if (i + 1 < list.Count && !fast && list[i + 1].Fast)
                time = bit * point + fastBit * (1 - point);
            else if (fast && i + 1 < list.Count && !list[i + 1].Fast)
                time = fastBit * point + bit * (1 - point);
            w.Hold(b, time);
        }
        return w;
    }

    public static Wire Can(Wire w, List<int> bits, double bit) => Can(w, bits.Select(b => (b, false)), bit, bit);

    /// <summary>A bus wire ( 1 recessive ) as CAN_H and CAN_L with a common disturbance.</summary>
    public static (float[] High, float[] Low) Pair(Wire bus, double rate, Real real, double common = 0)
    {
        var one = real.Render(bus, rate);
        var h = new float[one.Length];
        var l = new float[one.Length];
        var random = new Random(real.Seed + 7);
        for (var i = 0; i < one.Length; i++)
        {
            var dominant = 1 - one[i];
            var shared = common * Math.Sin(i / rate * 2 * Math.PI * 70_000) + (common > 0 ? (random.NextDouble() - 0.5) * common : 0);
            h[i] = (float)(2.5 + dominant * 1.0 + shared);
            l[i] = (float)(2.5 - dominant * 1.0 + shared);
        }
        return (h, l);
    }

    // --------------------------------------------------------------------------------------------- LIN

    /// <summary>A LIN frame on a 12 V bus. data null: the header alone, no slave answers.</summary>
    public static Wire Lin(Wire w, double baud, int id, byte[]? data, bool enhanced = true, double volts = 12, bool badSum = false)
    {
        var bit = 1 / baud;
        int B(int n) => id >> n & 1;
        var pid = (byte)(id | (B(0) ^ B(1) ^ B(2) ^ B(4)) << 6 | (1 ^ B(1) ^ B(3) ^ B(4) ^ B(5)) << 7);
        w.Hold(0, 13.4 * bit).Hold(volts, 1.3 * bit);
        Uart(w, [0x55], baud, volts, 0, 0, 0.5);
        Uart(w, [pid], baud, volts, 0, 0, 1);
        if (data != null)
        {
            var sum = enhanced ? pid : 0;
            foreach (var d in data)
            {
                sum += d;
                if (sum > 255)
                    sum -= 255;
            }
            Uart(w, [.. data, (byte)(~sum ^ (badSum ? 1 : 0))], baud, volts, 0, 0, 0.2);
        }
        return w;
    }

    // --------------------------------------------------------------------------------------------- K-line, J1850

    /// <summary>A KWP2000 frame with addresses, or an ISO 9141-2 one, the check sum added.</summary>
    public static byte[] Kwp(byte target, byte sender, params byte[] data)
    {
        byte[] frame = [(byte)(0x80 | data.Length), target, sender, .. data];
        return [.. frame, (byte)frame.Sum(b => b)];
    }

    public static byte[] Iso9141(bool answer, params byte[] data)
    {
        byte[] frame = [(byte)(answer ? 0x48 : 0x68), (byte)(answer ? 0x6B : 0x6A), (byte)(answer ? 0x10 : 0xF1), .. data];
        return [.. frame, (byte)frame.Sum(b => b)];
    }

    public static Wire KLine(Wire w, byte[] frame, double baud = 10400, double gap = 0.001, double volts = 12)
    {
        Uart(w, frame, baud, volts, 0, 0, gap * baud);
        return w;
    }

    static byte J1850Crc(byte[] d)
    {
        var crc = 0xFF;
        foreach (var x in d)
        {
            crc ^= x;
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x80) != 0 ? (crc << 1 ^ 0x1D) & 0xFF : crc << 1 & 0xFF;
        }
        return (byte)(crc ^ 0xFF);
    }

    public static Wire J1850Vpw(Wire w, byte[] data, double volts = 7)
    {
        byte[] frame = [.. data, J1850Crc(data)];
        w.Hold(volts, 200e-6);
        var active = false;
        foreach (var b in frame)
            for (var i = 7; i >= 0; i--)
            {
                var one = (b >> i & 1) != 0;
                w.Hold(active ? volts : 0, (active ? !one : one) ? 128e-6 : 64e-6);
                active = !active;
            }
        if (active)
            w.Hold(volts, 64e-6); // nothing: the line goes passive for the end of data
        return w.Hold(0, 300e-6);
    }

    public static Wire J1850Pwm(Wire w, byte[] data, double volts = 5)
    {
        byte[] frame = [.. data, J1850Crc(data)];
        w.Hold(volts, 31e-6).Hold(0, 17e-6);
        foreach (var b in frame)
            for (var i = 7; i >= 0; i--)
            {
                var one = (b >> i & 1) != 0;
                w.Hold(volts, one ? 8e-6 : 16e-6).Hold(0, one ? 16e-6 : 8e-6);
            }
        return w.Hold(0, 120e-6);
    }

    // --------------------------------------------------------------------------------------------- SENT, PSI5

    /// <summary>One SENT message: falling edge to falling edge a nibble of 12..27 ticks; low for 5 ticks each.</summary>
    public static Wire Sent(Wire w, double tick, int status, byte[] data, bool pause = false, bool badCrc = false, double volts = 5)
    {
        int[] table = [0, 13, 7, 10, 14, 3, 9, 4, 1, 12, 6, 11, 15, 2, 8, 5];
        var crc = 5;
        foreach (var n in data)
            crc = table[crc] ^ n;
        crc = table[crc] ^ (badCrc ? 3 : 0);
        var ticks = new List<int> { 56, 12 + status };
        ticks.AddRange(data.Select(n => 12 + n));
        ticks.Add(12 + crc);
        if (pause)
            ticks.Add(Math.Max(12, 290 - ticks.Sum()));
        foreach (var t in ticks)
            w.Hold(0, 5 * tick).Hold(volts, (t - 5) * tick);
        return w;
    }

    /// <summary>A PSI5 frame as the volts across a shunt: Manchester, 0 rises in the middle of its bit.</summary>
    public static Wire Psi5(Wire w, double baud, uint value, int bits, bool crc = false, double low = 0.05, double high = 0.11)
    {
        var all = new List<int> { 0, 0 };
        for (var i = 0; i < bits; i++)
            all.Add((int)(value >> i & 1));
        if (crc)
        {
            var r = 7;
            foreach (var x in all.Skip(2).Concat([0, 0, 0]))
            {
                r = r << 1 | x;
                if ((r & 8) != 0)
                    r ^= 0xB;
            }
            all.AddRange([r >> 2 & 1, r >> 1 & 1, r & 1]);
        }
        else
            all.Add(all.Sum() & 1);
        var half = 0.5 / baud;
        foreach (var b in all)
            w.Hold(b != 0 ? high : low, half).Hold(b != 0 ? low : high, half);
        return w.Hold(low, 6 / baud);
    }

    // --------------------------------------------------------------------------------------------- I2C

    /// <summary>I2C messages on two wires. Each message: address, read, data; restart: without a stop before it.</summary>
    public static (Wire Scl, Wire Sda) I2c(IEnumerable<(int Address, bool Read, byte[] Data, bool Restart, bool Nak)> messages, double bit, double volts = 3.3)
    {
        var scl = new Wire();
        var sda = new Wire();
        int c = 1, d = 1;
        void Step(int clock, int data, double units = 0.25)
        {
            scl.Hold(clock * volts, bit * units);
            sda.Hold(data * volts, bit * units);
            (c, d) = (clock, data);
        }
        Step(1, 1, 4);
        var list = messages.ToList();
        for (var m = 0; m < list.Count; m++)
        {
            var (address, read, data, restart, nak) = list[m];
            if (restart)
            {
                Step(0, 1);
                Step(1, 1);
            }
            Step(1, 0);
            Step(0, 0);
            var bytes = new List<byte> { (byte)(address << 1 | (read ? 1 : 0)) };
            bytes.AddRange(data);
            for (var i = 0; i < bytes.Count; i++)
            {
                var acknowledge = i == 0 ? nak ? 1 : 0 : read && i == bytes.Count - 1 ? 1 : 0;
                for (var k = 8; k >= 0; k--)
                {
                    var level = k == 0 ? acknowledge : bytes[i] >> (k - 1) & 1;
                    Step(0, level);
                    Step(1, level, 0.5);
                    Step(0, level);
                }
                if (nak)
                    break;
            }
            if (m + 1 < list.Count && list[m + 1].Restart)
                continue;
            Step(0, 0);
            Step(1, 0);
            Step(1, 1, 2);
        }
        Step(1, 1, 4);
        return (scl, sda);
    }

    public static byte Pec(params byte[] d)
    {
        var crc = 0;
        foreach (var x in d)
        {
            crc ^= x;
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x80) != 0 ? (crc << 1 ^ 0x07) & 0xFF : crc << 1 & 0xFF;
        }
        return (byte)crc;
    }

    // --------------------------------------------------------------------------------------------- USB PD, CEC, FlexRay

    static uint Crc32(byte[] d)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var x in d)
        {
            crc ^= x;
            for (var i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }

    public static Wire UsbPd(Wire w, ushort header, uint[] objects, bool badCrc = false, double unit = 1 / 300e3)
    {
        int[] symbols = [0x1E, 0x09, 0x14, 0x15, 0x0A, 0x0B, 0x0E, 0x0F, 0x12, 0x13, 0x16, 0x17, 0x1A, 0x1B, 0x1C, 0x1D];
        var bytes = new List<byte> { (byte)header, (byte)(header >> 8) };
        foreach (var o in objects)
            bytes.AddRange(BitConverter.GetBytes(o));
        bytes.AddRange(BitConverter.GetBytes(Crc32([.. bytes]) ^ (badCrc ? 4u : 0)));
        var bits = new List<int>();
        for (var i = 0; i < 64; i++)
            bits.Add(i & 1);
        void Symbol(int s)
        {
            for (var i = 0; i < 5; i++)
                bits.Add(s >> i & 1);
        }
        foreach (var k in new[] { 0x18, 0x18, 0x18, 0x11 })
            Symbol(k);
        foreach (var b in bytes)
        {
            Symbol(symbols[b & 15]);
            Symbol(symbols[b >> 4]);
        }
        Symbol(0x0D);
        var level = 0;
        foreach (var b in bits)
        {
            level = 1 - level;
            if (b != 0)
            {
                w.Hold(level * 1.1, unit / 2);
                level = 1 - level;
                w.Hold(level * 1.1, unit / 2);
            }
            else
                w.Hold(level * 1.1, unit);
        }
        w.Hold((1 - level) * 1.1, unit);
        return w.Hold(0, 100e-6);
    }

    public static Wire Cec(Wire w, byte[] bytes, bool ack = true, double volts = 3.3)
    {
        w.Hold(0, 3.7e-3).Hold(volts, 0.8e-3);
        for (var n = 0; n < bytes.Length; n++)
        {
            void Bit(int one) => w.Hold(0, one != 0 ? 0.6e-3 : 1.5e-3).Hold(volts, one != 0 ? 1.8e-3 : 0.9e-3);
            for (var i = 7; i >= 0; i--)
                Bit(bytes[n] >> i & 1);
            Bit(n == bytes.Length - 1 ? 1 : 0);
            var broadcast = (bytes[0] & 15) == 15;
            Bit(broadcast ? ack ? 1 : 0 : ack ? 0 : 1);
        }
        return w.Hold(volts, 8e-3);
    }

    /// <summary>A FlexRay static frame: the difference BP - BM, +1 data one, -1 data zero, 0 idle.</summary>
    public static Wire FlexRay(Wire w, int id, int cycle, byte[] data, bool startup = false, double bit = 100e-9, bool badCrc = false)
    {
        static uint Crc(List<int> bits, uint poly, int width, uint init)
        {
            var crc = init;
            foreach (var b in bits)
            {
                var feed = (uint)b ^ (crc >> (width - 1) & 1);
                crc = crc << 1 & ((1u << width) - 1);
                if (feed != 0)
                    crc ^= poly;
            }
            return crc;
        }
        var words = data.Length / 2;
        var head = new List<int> { startup ? 1 : 0, startup ? 1 : 0 };
        Push(head, (uint)id, 11);
        Push(head, (uint)words, 7);
        var headerCrc = Crc(head, 0x385, 11, 0x1A);
        var bits = new List<int> { 0, 0, 1, startup ? 1 : 0, startup ? 1 : 0 };
        Push(bits, (uint)id, 11);
        Push(bits, (uint)words, 7);
        Push(bits, headerCrc, 11);
        Push(bits, (uint)cycle, 6);
        foreach (var b in data)
            Push(bits, b, 8);
        Push(bits, Crc(bits, 0x5D6DCB, 24, 0xFEDCBA) ^ (badCrc ? 8u : 0), 24);
        w.Hold(-1, 8 * bit).Hold(1, bit);
        for (var i = 0; i < bits.Count; i += 8)
        {
            w.Hold(1, bit).Hold(-1, bit);
            for (var k = 0; k < 8; k++)
                w.Hold(bits[i + k] != 0 ? 1 : -1, bit);
        }
        w.Hold(-1, bit).Hold(1, bit);
        return w.Hold(0, 30 * bit);
    }
}
