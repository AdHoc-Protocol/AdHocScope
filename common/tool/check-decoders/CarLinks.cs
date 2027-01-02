// K-line, J1850, SENT, PSI5, PWM, the diagnostics over them, and the summaries.

using AdHocScope;

static partial class Tests
{
    static readonly (string Name, Real Real)[] Auto =
    [
        ("clean", new Real()),
        ("noisy", new Real { Noise = 0.25, Ring = 0.25, RingPeriod = 3e-6, RingDecay = 4e-6, Slew = 0.6e-6 }),
        ("spikes offset", new Real { Noise = 0.1, Spike = 8, SpikesPerMillion = 60, Offset = 0.8 }),
    ];

    internal static Wire KSession()
    {
        var w = new Wire().Hold(12, 0.3);
        // fast init, start communication, then OBD-II over KWP: rpm, coolant, stored codes, a refusal, a request left alone
        w.Hold(0, 0.025).Hold(12, 0.025);
        foreach (var (frame, pause) in new (byte[], double)[]
                 {
                     (Make.Kwp(0x33, 0xF1, 0x81), 0.03), (Make.Kwp(0xF1, 0x10, 0xC1, 0xE9, 0x8F), 0.06),
                     (Make.Kwp(0x33, 0xF1, 0x01, 0x0C), 0.03), (Make.Kwp(0xF1, 0x10, 0x41, 0x0C, 0x0C, 0x80), 0.06),
                     (Make.Kwp(0x33, 0xF1, 0x01, 0x05), 0.03), (Make.Kwp(0xF1, 0x10, 0x41, 0x05, 0x7B), 0.06),
                     (Make.Kwp(0x33, 0xF1, 0x03), 0.03), (Make.Kwp(0xF1, 0x10, 0x43, 0x03, 0x35, 0x01, 0x71, 0x00, 0x00), 0.06),
                     (Make.Kwp(0x33, 0xF1, 0x27, 0x01), 0.03), (Make.Kwp(0xF1, 0x10, 0x7F, 0x27, 0x33), 0.06),
                     (Make.Kwp(0x33, 0xF1, 0x01, 0x0D), 0.1),
                 })
        {
            Make.KLine(w, frame);
            w.Hold(12, pause);
        }
        return w;
    }

    static void KLine()
    {
        var w = KSession();
        foreach (var (name, real) in Auto)
            T.Try($"kline {name}", () =>
            {
                var read = Bus.KLineRead(Make.Of(250e3, real.Render(w, 250e3)), "ch1");
                T.Ok(read.Frames.Length == 11 && read.Frames.All(f => f.Fault == null) && read.Messages.Length == 11 && Math.Abs(read.Baud - 10400) < 1 && read.Init.Count == 1,
                    $"kline {name}: {read.Baud} {read.Frames.Length} frames, init {read.Init.Count}; {string.Join(" | ", read.Frames.Where(f => f.Fault != null).Select(f => f.Text + " " + f.Fault))}");
                var report = Bus.Diagnostics(Make.Of(250e3, real.Render(w, 250e3)), "k", read.Messages, new Filters(null, null, null, false, null, false)).ToString();
                foreach (var word in new[] { "P0335", "crankshaft", "P0171", "engine speed: 800 rpm", "coolant temperature: 83 C", "security access denied", "no answer" })
                    T.Ok(report.Contains(word), $"kline {name}: no '{word}' in\n{report}");
            });
        T.Try("kline iso9141 slow init", () =>
        {
            var s = new Wire().Hold(12, 0.5);
            // 5 baud: start, 0x33 low bit first, parity, stop
            foreach (var b in new[] { 0, 1, 1, 0, 0, 1, 1, 0, 0, 1 })
                s.Hold(b * 12, 0.2);
            s.Hold(12, 0.2);
            Make.KLine(s, [0x55]).Hold(12, 0.01);
            Make.KLine(s, [0x08, 0x08], gap: 0.008).Hold(12, 0.03);
            Make.KLine(s, [0xF7]).Hold(12, 0.03);
            Make.KLine(s, [0xCC]).Hold(12, 0.1);
            Make.KLine(s, Make.Iso9141(false, 0x01, 0x0C), gap: 0.006).Hold(12, 0.05);
            Make.KLine(s, Make.Iso9141(true, 0x41, 0x0C, 0x1A, 0xF8), gap: 0.001).Hold(12, 0.1);
            var read = Bus.KLineRead(Make.Of(100e3, new Real { Noise = 0.2 }.Render(s, 100e3)), "ch1");
            T.Ok(read.Init.Any(i => i.Contains("address 33")) && read.Init.Any(i => i.Contains("ISO 9141")) && read.Messages.Length == 2 && read.Frames.All(f => f.Fault == null) &&
                 read.Frames[1].Text.Contains("engine speed 1726"),
                $"kline slow init: {string.Join("; ", read.Init)} | {string.Join(" | ", read.Frames.Select(f => f.Text + " " + f.Fault))}");
        });
        T.Try("kline bad sum", () =>
        {
            var s = new Wire().Hold(12, 0.05);
            var bad = Make.Kwp(0x33, 0xF1, 0x01, 0x0C);
            bad[^1] ^= 1;
            Make.KLine(s, bad).Hold(12, 0.05);
            Make.KLine(s, Make.Kwp(0x33, 0xF1, 0x01, 0x0D)).Hold(12, 0.05);
            var read = Bus.KLineRead(Make.Of(200e3, new Real().Render(s, 200e3)), "ch1");
            T.Ok(read.Frames.Length == 2 && read.Frames[0].Fault == "checksum wrong" && read.Frames[1].Fault == null, $"kline bad sum: {string.Join(" | ", read.Frames.Select(f => f.Text + " " + f.Fault))}");
        });
    }

    static void J1850()
    {
        var frames = new byte[][] { [0x68, 0x6A, 0xF1, 0x01, 0x0C], [0x48, 0x6B, 0x10, 0x41, 0x0C, 0x1A, 0xF8], [0x68, 0x6A, 0xF1, 0x03], [0x48, 0x6B, 0x10, 0x43, 0x03, 0x35, 0, 0, 0, 0] };
        foreach (var pwm in new[] { false, true })
        {
            var w = new Wire().Hold(0, 500e-6);
            foreach (var f in frames)
            {
                _ = pwm ? Make.J1850Pwm(w, f) : Make.J1850Vpw(w, f);
                w.Hold(0, 2e-3);
            }
            foreach (var (name, real) in new (string, Real)[] { ("clean", new Real()), ("noisy", new Real { Noise = 0.3, Slew = 1e-6, Ring = 0.15, RingPeriod = 2e-6, RingDecay = 2e-6 }) })
                T.Try($"j1850 {pwm} {name}", () =>
                {
                    var (isPwm, got) = Bus.J1850(Make.Of(2e6, real.Render(w, 2e6)), "ch1");
                    T.Ok(isPwm == pwm && got.Length == 4 && got.All(g => g.Fault == null) && got[1].Text.Contains("engine speed 1726") && got[3].Text.Contains("P0335"),
                        $"j1850 pwm={pwm} {name}: {isPwm} {got.Length}: {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
                });
        }
    }

    static void SentLink()
    {
        foreach (var (tick, pause, rate) in new[] { (3e-6, false, 4e6), (3e-6, true, 10e6), (12e-6, true, 1e6) })
        {
            var w = new Wire().Hold(5, 100e-6);
            var random = new Random(5);
            var sent = new List<byte[]>();
            // a slow channel message ( id 3, value 0xA5 ) in the status bits of sixteen frames
            int[] table = [0, 13, 7, 10, 14, 3, 9, 4, 1, 12, 6, 11, 15, 2, 8, 5];
            var crc = 5;
            foreach (var n in new[] { 3, 0xA, 5 })
                crc = table[crc] ^ n;
            var word = 3 << 12 | 0xA5 << 4 | table[crc];
            for (var i = 0; i < 48; i++)
            {
                byte[] data = [(byte)random.Next(16), (byte)random.Next(16), (byte)random.Next(16), (byte)random.Next(16), (byte)random.Next(16), (byte)random.Next(16)];
                sent.Add(data);
                var status = (i % 16 == 0 ? 8 : 0) | (word >> (15 - i % 16) & 1) << 2;
                Make.Sent(w, tick * (1 + (i % 5 - 2) * 0.01), status, data, pause, badCrc: i == 20);
            }
            w.Hold(0, 5 * tick).Hold(5, 200 * tick);
            foreach (var (name, real) in new (string, Real)[] { ("clean", new Real()), ("noisy", new Real { Noise = 0.15, Slew = tick * 0.2, Ring = 0.1, RingPeriod = tick * 0.7, RingDecay = tick }) })
                T.Try($"sent {tick} {name}", () =>
                {
                    var read = Bus.Sent(Make.Of(rate, real.Render(w, rate)), "ch1");
                    var right = read.Frames.Count(f => f.Good && sent.Any(d => d.SequenceEqual(f.Data)));
                    T.Ok(Math.Abs(read.Tick / tick - 1) < 0.03 && read.Nibbles == 6 && read.Pause == pause && read.Frames.Length == 48 && right == 47 && !read.Frames[20].Good &&
                         read.Slow.Contains("id 3 = 165"),
                        $"sent {tick} {name}: tick {read.Tick:e2} {read.Nibbles} pause {read.Pause} frames {read.Frames.Length} right {right} slow {string.Join(',', read.Slow)}");
                });
            T.Try($"sent {tick} cut", () =>
            {
                var read = Bus.Sent(Make.Of(rate, Make.Cut(new Real().Render(w, rate), 0.11, 0.9)), "ch1");
                T.Ok(read.Nibbles == 6 && read.Frames.Length > 30 && read.Frames.Count(f => !f.Good) <= 1, $"sent cut: {read.Nibbles} {read.Frames.Length} bad {read.Frames.Count(f => !f.Good)}");
            });
        }
    }

    static void Psi5Link()
    {
        foreach (var (baud, bits, crc) in new[] { (125_000.0, 10, false), (189_000.0, 16, true) })
        {
            var w = new Wire().Hold(0.05, 100e-6);
            var values = new uint[] { 0x3, 0x1FF, 0x200, 0x155, 0x2AA, 0, 0x3FF, 0x123 };
            foreach (var v in values)
                Make.Psi5(w, baud, v, bits, crc).Hold(0.05, 150e-6);
            foreach (var (name, real) in new (string, Real)[] { ("clean", new Real()), ("noisy", new Real { Noise = 0.006, Slew = 0.3e-6 }) })
                T.Try($"psi5 {baud} {name}", () =>
                {
                    var (rate, n, useCrc, frames) = Bus.Psi5(Make.Of(10e6, real.Render(w, 10e6)), "ch1");
                    T.Ok(Math.Abs(rate / baud - 1) < 0.02 && n == bits && useCrc == crc && frames.Length == 8 && frames.All(f => f.Fault == null) &&
                         frames.Zip(values).All(p => p.First.Text.StartsWith($"data {p.Second} ")),
                        $"psi5 {baud} {name}: {rate} bits {n} crc {useCrc}: {string.Join(" | ", frames.Select(f => f.Text + " " + f.Fault))}");
                });
        }
    }

    static void PwmLine()
    {
        var w = new Wire().Hold(0, 1e-3);
        void Run(double duty, int periods, double f = 200)
        {
            for (var i = 0; i < periods; i++)
                w.Hold(12, duty / f).Hold(0, (1 - duty) / f);
        }
        Run(0.1, 20);
        Run(0.5, 20);
        w.Hold(0, 0.005); // a missing pulse
        Run(0.5, 10);
        Run(0.9, 20);
        T.Try("pwm", () =>
        {
            var (states, duty, frequency) = Bus.Pwm(Make.Of(200e3, new Real { Noise = 0.3, Ring = 0.2, RingPeriod = 40e-6, RingDecay = 40e-6, Spike = 12, SpikesPerMillion = 100 }.Render(w, 200e3)), "ch1");
            var told = string.Join(" | ", states.Select(s => $"{s.Frequency:0} {s.Duty:0} x{s.Periods} {s.Note}"));
            T.Ok(states.Length == 5 && Math.Abs(states[0].Duty - 10) < 1 && Math.Abs(states[1].Duty - 50) < 1 && states[2].Note == "a pulse is missing" && Math.Abs(states[^1].Duty - 90) < 1,
                $"pwm: {told}");
        });
    }

    /// <summary>Periodic identifiers with a counter and an OBD exchange with a long answer, at 500 kbit/s.</summary>
    internal static Wire CarBus()
    {
        var bus = new Wire().Hold(1, 100e-6);
        void Send(uint id, params byte[] data) => Make.Can(bus, Make.CanBits(id, data, id > 0x7FF), 2e-6).Hold(1, 60e-6);
        for (var i = 0; i < 40; i++)
        {
            Send(0x0C9, 0, (byte)(16 + i % 8), 0xF8, 0, 0, 0, 0, (byte)i);
            Send(0x3E9, 1, 2, 3);
            if (i == 3) Send(0x7DF, 2, 0x01, 0x0C, 0, 0, 0, 0, 0);
            if (i == 4) Send(0x7E8, 4, 0x41, 0x0C, 0x1A, 0xF8, 0, 0, 0);
            if (i == 10) Send(0x7E0, 2, 0x09, 0x02, 0, 0, 0, 0, 0);
            if (i == 11) Send(0x7E8, 0x10, 0x14, 0x49, 0x02, 0x01, (byte)'W', (byte)'V', (byte)'W');
            if (i == 12) Send(0x7E0, 0x30, 0, 0, 0, 0, 0, 0, 0);
            if (i == 13) Send(0x7E8, 0x21, (byte)'Z', (byte)'Z', (byte)'Z', (byte)'1', (byte)'K', (byte)'Z', (byte)'A');
            if (i == 14) Send(0x7E8, 0x22, (byte)'W', (byte)'1', (byte)'2', (byte)'3', (byte)'4', (byte)'5', (byte)'6');
            if (i == 20) Send(0x7E0, 3, 0x22, 0xF1, 0x90, 0, 0, 0, 0);
            if (i == 21) Send(0x7E8, 3, 0x7F, 0x22, 0x31, 0, 0, 0, 0);
            if (i == 30) Send(0x7DF, 1, 0x03, 0, 0, 0, 0, 0, 0);
            if (i == 31) Send(0x7E8, 6, 0x43, 2, 0x03, 0x35, 0x01, 0x00, 0);
        }
        return bus;
    }

    static void CarReports()
    {
        // a CAN bus of a car: periodic ids with a counter, an OBD exchange with a long answer in ISO-TP frames
        var bus = CarBus();
        var (h, l) = Make.Pair(bus, 10e6, new Real { Noise = 0.02 });
        var c = Make.Of(10e6, h, l);
        var dbcFile = Path.Combine(Path.GetTempPath(), "check-decoders.dbc");
        File.WriteAllText(dbcFile, "BO_ 201 ENGINE: 8 ECM\n SG_ Speed : 15|16@0+ (0.25,0) [0|16000] \"rpm\" X\n SG_ Count : 56|8@1+ (1,0) [0|255] \"\" X\n");
        T.Try("can report", () =>
        {
            var read = Bus.CanFrames(c, "ch1-ch2");
            var text = Bus.CanReport(c, "ch1-ch2", read, new Filters(null, null, null, false, null, false), null, Dbc.Read(dbcFile)).ToString();
            foreach (var word in new[] { "500kbit/s", "0C9", "b7 counter", "3E9", "[constant]", "Speed", "1086", "Count 39", "ob ch1-ch2" })
                T.Ok(text.Contains(word), $"can report: no '{word}' in\n{text}");
            var listed = Bus.CanReport(c, "ch1-ch2", read, new Filters(null, null, null, false, null, false), [0x7E8]).ToString();
            T.Ok(listed.Contains("of the ids asked"), "can report id=: \n" + listed);
        });
        T.Try("obd", () =>
        {
            var read = Bus.CanFrames(c, "ch1-ch2");
            var messages = Bus.IsoTp(read.Frames);
            var text = Bus.Diagnostics(c, "ob", messages, new Filters(null, null, null, false, null, false)).ToString();
            foreach (var word in new[] { "4 requests, 4 answered", "WVWZZZ1KZAW123456", "engine speed: 1726 rpm", "P0335", "P0100", "request out of range" })
                T.Ok(text.Contains(word), $"obd: no '{word}' in\n{text}");
        });
        T.Try("j1939", () =>
        {
            var j = new Wire().Hold(1, 100e-6);
            void Send2(uint id, params byte[] data) => Make.Can(j, Make.CanBits(id, data, true), 4e-6).Hold(1, 100e-6);
            for (var i = 0; i < 10; i++)
            {
                Send2(0x0CF00400, 0xF0, 0xFF, 0x91, 0x00, 0x32, 0xFF, 0xFF, 0xFF);
                Send2(0x18FEEE00, 0x7B, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF);
            }
            // DM1 of two faults over the transport protocol: SPN 110 FMI 3, SPN 190 FMI 2
            Send2(0x18ECFF00, 32, 10, 0, 2, 0xFF, 0xCA, 0xFE, 0x00);
            Send2(0x18EBFF00, 1, 0x40, 0xFF, 110, 0, 3, 1, 190);
            Send2(0x18EBFF00, 2, 0, 2, 5, 0xFF, 0xFF, 0xFF, 0xFF);
            var (h2, l2) = Make.Pair(j, 10e6, new Real());
            var c2 = Make.Of(10e6, h2, l2);
            var read = Bus.CanFrames(c2, "ch1-ch2");
            var text = Bus.J1939(c2, "j", read.Frames, new Filters(null, null, null, false, null, false)).ToString();
            foreach (var word in new[] { "EEC1", "engine speed 1600 rpm", "coolant 83 C", "SPN 110 engine coolant temperature FMI 3", "SPN 190 engine speed FMI 2", "malfunction ON" })
                T.Ok(text.Contains(word), $"j1939: no '{word}' in\n{text}");
        });
    }
}
