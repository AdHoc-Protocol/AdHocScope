// The decoders that were there, on spoiled signals.

using AdHocScope;

static partial class Tests
{
    static readonly byte[] Text = "Hello, scope 0123456789 !?\r\n"u8.ToArray();

    static void Uart()
    {
        foreach (var (baud, rate) in new[] { (9600.0, 1e6), (115200.0, 2e6), (38400.0, 500e3), (250000.0, 4e6) })
            foreach (var (name, high, low, real, parity) in new (string, double, double, Real, int)[]
                     {
                         ("clean", 3.3, 0, new Real(), 0),
                         ("noisy", 3.3, 0, new Real { Noise = 0.2 }, 0),
                         ("ringing", 3.3, 0, new Real { Ring = 0.45, RingPeriod = 2 / rate * 4, RingDecay = 3 / rate * 4, Noise = 0.05 }, 1),
                         ("slow edges", 3.3, 0, new Real { Slew = 0.15 / baud, Noise = 0.05 }, 0),
                         ("rs232", -6.0, 6.0, new Real { Noise = 0.3 }, 0),
                         ("inverted", 0.0, 3.3, new Real { Noise = 0.1 }, 2),
                         ("spikes", 3.3, 0, new Real { Noise = 0.05, Spike = 3.3, SpikesPerMillion = 200 }, 0),
                         ("1v8 offset", 1.8, 0, new Real { Noise = 0.08, Offset = 0.4 }, 0),
                     })
                T.Try($"uart {baud} {name}", () =>
                {
                    var w = new Wire().Hold(high, 20 / baud);
                    Make.Uart(w, Text, baud, high, low, parity, 0.3);
                    w.Hold(high, 20 / baud);
                    var u = Decoders.Uart(real.Render(w, rate), rate);
                    T.Ok(u.Bytes.SequenceEqual(Text) && u.Errors == 0, $"uart {baud} {name}: {u.Baud} {u.Format} inv={u.Invert} errors {u.Errors} got {u.Bytes.Length} \"{u.Text}\"");
                });
    }

    static void CanClassic()
    {
        var frames = new (uint Id, byte[] Data, bool Ext)[]
        {
            (0x0C9, [0x00, 0x1A, 0xF8, 0, 0, 0, 0, 0x05], false), (0x3E9, [1, 2, 3], false), (0x18DAF110, [0x10, 0x14, 0x49, 0x02, 0x01, 0x57, 0x44, 0x42], true),
            (0x000, [0, 0, 0, 0, 0, 0, 0, 0], false), (0x7FF, [0xFF, 0xFF, 0xFF, 0xFF], false), (0x123, [], false),
        };
        foreach (var bitrate in new[] { 500_000.0, 125_000, 250_000, 1_000_000, 33_333, 83_333, 47_619 })
        {
            var rate = bitrate < 100_000 ? 1e6 : 20e6;
            var bus = new Wire().Hold(1, 20 / bitrate);
            for (var n = 0; n < 4; n++)
                foreach (var f in frames)
                    Make.Can(bus, Make.CanBits(f.Id, f.Data, f.Ext), 1 / bitrate).Hold(1, (3 + n * 4) / bitrate);
            bus.Hold(1, 20 / bitrate);
            var expected = Enumerable.Range(0, 4).SelectMany(_ => frames).ToList();
            foreach (var (name, real, common, kind) in new (string, Real, double, string)[]
                     {
                         ("diff clean", new Real(), 0, "diff"),
                         ("diff common noise ringing", new Real { Noise = 0.03, Ring = 0.3, RingPeriod = 0.2 / bitrate, RingDecay = 0.2 / bitrate, Slew = 0.02 / bitrate }, 1.5, "diff"),
                         ("canh noisy", new Real { Noise = 0.04, Ring = 0.2, RingPeriod = 0.2 / bitrate, RingDecay = 0.1 / bitrate }, 0.2, "h"),
                         ("canl noisy", new Real { Noise = 0.04 }, 0.2, "l"),
                         ("rxd", new Real { Noise = 0.15, Gain = 3.3, Spike = 1, SpikesPerMillion = 100 }, 0, "rxd"),
                     })
            {
                var what = $"can {bitrate} {name}";
                T.Try(what, () =>
                {
                    Capture c;
                    var source = "ch1";
                    if (kind == "rxd")
                        c = Make.Of(rate, real.Render(bus, rate));
                    else
                    {
                        var (h, l) = Make.Pair(bus, rate, real, common);
                        c = kind == "diff" ? Make.Of(rate, h, l) : Make.Of(rate, kind == "h" ? h : l);
                        source = kind == "diff" ? "ch1-ch2" : "ch1";
                    }
                    var (speed, got) = Bus.Can(c, source);
                    var good = got.Where(g => g.Fault == null).ToList();
                    T.Ok(Math.Abs(speed / bitrate - 1) < 0.01 && good.Count == expected.Count && got.Length == expected.Count &&
                         good.Zip(expected).All(p => p.First.Bytes!.SequenceEqual(p.Second.Data)),
                        $"{what}: {speed:0} bit/s, {good.Count}/{got.Length} good of {expected.Count}; {got.FirstOrDefault(g => g.Fault != null)?.Fault}");
                });
            }
            // cut at both ends
            T.Try($"can {bitrate} cut", () =>
            {
                var (h, l) = Make.Pair(bus, rate, new Real { Noise = 0.02 });
                var c = Make.Of(rate, Make.Cut(h, 0.07, 0.93), Make.Cut(l, 0.07, 0.93));
                var (_, got) = Bus.Can(c, "ch1-ch2");
                T.Ok(got.Length >= 16 && got.All(g => g.Fault == null), $"can {bitrate} cut: {got.Count(g => g.Fault == null)}/{got.Length}; {got.FirstOrDefault(g => g.Fault != null)?.Fault}");
            });
        }
    }

    static void LinOld()
    {
        foreach (var baud in new[] { 19200.0, 9600, 10417, 2400 })
            foreach (var (name, real) in new (string, Real)[]
                     {
                         ("clean", new Real()), ("noisy", new Real { Noise = 0.6, Ring = 0.2, RingPeriod = 8e-6, RingDecay = 10e-6, Slew = 4e-6 }),
                         ("spikes", new Real { Noise = 0.2, Spike = 12, SpikesPerMillion = 100 }),
                     })
                T.Try($"lin {baud} {name}", () =>
                {
                    var w = new Wire().Hold(12, 0.003);
                    Make.Lin(w, baud, 0x10, [1, 2, 3, 4]).Hold(12, 0.002);
                    Make.Lin(w, baud, 0x23, [0x55, 0x00, 0xFF, 7, 8, 9, 10, 11], enhanced: false).Hold(12, 0.002);
                    Make.Lin(w, baud, 0x31, null).Hold(12, 0.004);
                    Make.Lin(w, baud, 0x3C, [0x22, 0x06, 0xB2, 0, 0, 0, 0, 0], false).Hold(12, 0.003);
                    var (speed, got) = Bus.Lin(Make.Of(500e3, real.Render(w, 500e3)), "ch1");
                    T.Ok(got.Length == 4 && got[0].Fault == null && got[1].Fault == null && got[2].Fault == "no slave answered" && got[3].Fault == null &&
                         got[0].Text.Contains("01 02 03 04") && got[1].Text.Contains("classic") && Math.Abs(speed / baud - 1) < 0.02,
                        $"lin {baud} {name}: {speed:0} Bd, {got.Length}: {string.Join(" | ", got.Select(g => $"{g.Text} {g.Fault}"))}");
                });
    }

    public static IEnumerable<(string, Action)> All() =>
    [
        ("uart", Uart), ("can classic", CanClassic), ("can fd", CanFd), ("lin", LinOld), ("kline", KLine), ("j1850", J1850), ("sent", SentLink), ("psi5", Psi5Link), ("pwm", PwmLine), ("car reports", CarReports),
        ("two wire", TwoWire), ("one line", OneLine), ("harder", Harder), ("smbus", SmBusLines), ("usbpd", UsbPd), ("cec", CecWire), ("flexray", FlexRayBus),
        ("complaints", Complaints),
    ];
}
