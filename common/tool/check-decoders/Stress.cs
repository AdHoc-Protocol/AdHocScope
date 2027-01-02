// Harder lines: two wire buses with ringing and crosstalk, the older one wire decoders, inverted and cut links.

using AdHocScope;

static partial class Tests
{
    static void TwoWire()
    {
        var messages = new (int, bool, byte[], bool, bool)[] { (0x50, false, [0x00, 0x10], false, false), (0x50, true, [1, 2, 3, 0xAA, 0x55], true, false), (0x3C, false, [0, 0xAF], false, false), (0x21, false, [1], false, true) };
        var (scl, sda) = Make.I2c(messages, 10e-6);
        foreach (var (name, real) in new (string, Real)[]
                 {
                     ("clean", new Real()), ("noise", new Real { Noise = 0.2 }),
                     ("ringing", new Real { Noise = 0.1, Ring = 0.45, RingPeriod = 0.5e-6, RingDecay = 0.4e-6 }),
                     ("slow", new Real { Noise = 0.08, Slew = 0.9e-6 }), ("spikes", new Real { Noise = 0.05, Spike = 3.3, SpikesPerMillion = 500 }),
                 })
            T.Try($"i2c {name}", () =>
            {
                var c = Make.Of(5e6, real.Render(scl, 5e6), real.Render(sda, 5e6));
                var got = c.I2c("ch1", "ch2");
                var told = string.Join(" / ", got.Select(m => m.ToString()));
                T.Ok(told == "50 W 00 10 (no stop) / 50 R 01 02 03 AA 55 / 3C W 00 AF / 21! W", $"i2c {name}: {told}");
            });

        // SPI mode 0: clock, data, select
        var (clk, mosi, cs) = (new Wire(), new Wire(), new Wire());
        void Step(int c, int d, int s, double t) { clk.Hold(c * 3.3, t); mosi.Hold(d * 3.3, t); cs.Hold(s * 3.3, t); }
        Step(0, 0, 1, 5e-6);
        foreach (var word in new byte[][] { [0x9F, 0, 0, 0], [0x03, 0x12, 0x34, 0x56] })
        {
            Step(0, 0, 0, 1e-6);
            foreach (var b in word)
                for (var i = 7; i >= 0; i--)
                {
                    Step(0, b >> i & 1, 0, 0.5e-6);
                    Step(1, b >> i & 1, 0, 0.5e-6);
                }
            Step(0, 0, 0, 1e-6);
            Step(0, 0, 1, 3e-6);
        }
        foreach (var (name, real) in new (string, Real)[] { ("clean", new Real()), ("ringing", new Real { Noise = 0.1, Ring = 0.45, RingPeriod = 60e-9, RingDecay = 60e-9 }), ("spikes", new Real { Noise = 0.05, Spike = 3.3, SpikesPerMillion = 200 }) })
            T.Try($"spi {name}", () =>
            {
                var c = Make.Of(100e6, real.Render(clk, 100e6), real.Render(mosi, 100e6), real.Render(cs, 100e6));
                var told = string.Join(" / ", c.Spi("ch1", mosi: "ch2", cs: "ch3").Select(t => Convert.ToHexString(t.Mosi)));
                T.Ok(told == "9F000000 / 03123456", $"spi {name}: {told}");
            });
    }

    static void OneLine()
    {
        var spoil = new (string Name, Real Real)[]
        {
            ("clean", new Real()), ("noisy", new Real { Noise = 0.2, Ring = 0.3, RingPeriod = 1e-6, RingDecay = 1e-6 }), ("spikes", new Real { Noise = 0.05, Spike = 3.3, SpikesPerMillion = 300 }),
        };
        // 1-Wire: reset, presence, skip ROM, convert
        var w = new Wire().Hold(3.3, 100e-6).Hold(0, 480e-6).Hold(3.3, 30e-6).Hold(0, 120e-6).Hold(3.3, 300e-6);
        foreach (var b in new byte[] { 0xCC, 0x44 })
            for (var i = 0; i < 8; i++)
            {
                var one = (b >> i & 1) != 0;
                w.Hold(0, one ? 6e-6 : 60e-6).Hold(3.3, one ? 64e-6 : 10e-6);
            }
        w.Hold(3.3, 200e-6);
        // NEC
        var n = new Wire().Hold(3.3, 5e-3).Hold(0, 9e-3).Hold(3.3, 4.5e-3);
        foreach (var b in new byte[] { 0x04, 0xFB, 0x08, 0xF7 })
            for (var i = 0; i < 8; i++)
                n.Hold(0, 560e-6).Hold(3.3, (b >> i & 1) != 0 ? 1690e-6 : 560e-6);
        n.Hold(0, 560e-6).Hold(3.3, 20e-3);
        foreach (var (name, real) in spoil)
        {
            T.Try($"onewire {name}", () =>
            {
                var got = Bus.OneWire(Make.Of(2e6, real.Render(w, 2e6)), "ch1");
                T.Ok(got.Length == 1 && got[0].Fault == null && got[0].Text.Contains("CC 44 skip-rom convert-t"), $"onewire {name}: {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
            });
            T.Try($"nec {name}", () =>
            {
                var got = Bus.Nec(Make.Of(200e3, real.Render(n, 200e3)), "ch1");
                T.Ok(got.Length == 1 && got[0].Fault == null && got[0].Text == "address 04 command 08", $"nec {name}: {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
            });
            T.Try($"modbus {name}", () =>
            {
                byte[] ask = [1, 3, 0, 0, 0, 2, 0xC4, 0x0B];
                var m = new Wire().Hold(3.3, 5e-3);
                Make.Uart(m, ask, 19200, 3.3, 0).Hold(3.3, 5e-3);
                Make.Uart(m, ask, 19200, 3.3, 0).Hold(3.3, 5e-3);
                var (_, got) = Bus.Modbus(Make.Of(1e6, real.Render(m, 1e6)), "ch1");
                T.Ok(got.Length == 2 && got.All(g => g.Fault == null), $"modbus {name}: {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
            });
            T.Try($"dmx {name}", () =>
            {
                var d = new Wire().Hold(3.3, 200e-6).Hold(0, 120e-6).Hold(3.3, 12e-6);
                Make.Uart(d, [0, 255, 0, 128], 250000, 3.3, 0, 0, 1).Hold(3.3, 100e-6);
                var got = Bus.Dmx(Make.Of(4e6, real.Render(d, 4e6)), "ch1");
                T.Ok(got.Length == 1 && got[0].Text.Contains("1=255 3=128"), $"dmx {name}: {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
            });
        }
    }

    static void Harder()
    {
        // CAN read the other way round ( ch2-ch1 ), and at five samples a bit
        var bus = new Wire().Hold(1, 100e-6);
        for (var i = 0; i < 10; i++)
            Make.Can(bus, Make.CanBits(0x100 + (uint)i, [1, 2, 3, 4, 5, 6, 7, 8]), 2e-6).Hold(1, 50e-6);
        var (h, l) = Make.Pair(bus, 20e6, new Real { Noise = 0.02 });
        T.Try("can inverted", () =>
        {
            var read = Bus.CanFrames(Make.Of(20e6, h, l), "ch2-ch1");
            T.Ok(read.Frames.Length == 10 && read.Frames.All(f => f.Fault == null), $"can inverted: {read.Frames.Count(f => f.Fault == null)}/{read.Frames.Length}");
        });
        T.Try("can 5 samples a bit", () =>
        {
            var (h5, l5) = Make.Pair(bus, 2.6e6, new Real { Noise = 0.02 });
            var read = Bus.CanFrames(Make.Of(2.6e6, h5, l5), "ch1-ch2");
            T.Ok(read.Rate == 500_000 && read.Frames.Length == 10 && read.Frames.All(f => f.Fault == null), $"can 5 samples: {read.Rate} {read.Frames.Count(f => f.Fault == null)}/{read.Frames.Length}");
        });
        // LIN: inverted, a speed of its own, cut at both ends
        foreach (var baud in new[] { 20000.0, 13700 })
        {
            var w = new Wire().Hold(12, 1e-3);
            for (var i = 0; i < 6; i++)
                Make.Lin(w, baud, 0x11 + i, [(byte)i, 2, 3, 4]).Hold(12, 2e-3);
            var v = new Real { Noise = 0.3 }.Render(w, 500e3);
            T.Try($"lin {baud} inverted", () =>
            {
                var (b, got) = Bus.Lin(Make.Of(500e3, [.. v.Select(x => 12 - x)]), "ch1");
                T.Ok(got.Length == 6 && got.All(g => g.Fault == null) && Math.Abs(b / baud - 1) < 0.01, $"lin inverted {b}: {got.Length} {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
            });
            T.Try($"lin {baud} cut", () =>
            {
                var (_, got) = Bus.Lin(Make.Of(500e3, Make.Cut(v, 0.06, 0.93)), "ch1");
                T.Ok(got.Length >= 4 && got.All(g => g.Fault == null), $"lin cut: {got.Length} {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
            });
        }
        // K-line cut at both ends
        T.Try("kline cut", () =>
        {
            var v = new Real { Noise = 0.2 }.Render(KSession(), 100e3);
            var read = Bus.KLineRead(Make.Of(100e3, Make.Cut(v, 0.45, 0.83)), "ch1");
            T.Ok(read.Frames.Count(f => f.Fault == null) >= 3 && read.Frames.Count(f => f.Fault != null) <= 2, $"kline cut: {string.Join(" | ", read.Frames.Select(f => f.Text + " " + f.Fault))}");
        });
        // nothing there at all: an error that says what to do, not frames out of noise
        var noise = new Real { Noise = 0.05 }.Render(new Wire().Hold(2.5, 0.05), 1e6);
        foreach (var (name, decode) in new (string, Func<Capture, int>)[]
                 {
                     ("can", c => Bus.Can(c, "ch1").Frames.Length), ("lin", c => Bus.Lin(c, "ch1").Frames.Length), ("kline", c => Bus.KLineRead(c, "ch1").Frames.Length),
                     ("uart", c => Decoders.Uart(c["ch1"], c.Rate).Bytes.Length), ("sent", c => Bus.Sent(c, "ch1").Frames.Length), ("j1850", c => Bus.J1850(c, "ch1").Frames.Length),
                     ("pd", c => Bus.UsbPd(c, "ch1").Messages.Length), ("cec", c => Bus.Cec(c, "ch1").Length),
                 })
            try
            {
                var found = decode(Make.Of(1e6, noise));
                T.Ok(found == 0, $"{name} on noise alone: {found} found");
            }
            catch (ScopeException e)
            {
                T.Ok(e.Message.Contains("->") || e.Message.Length > 30, $"{name} on noise: {e.Message}");
            }
    }
}
