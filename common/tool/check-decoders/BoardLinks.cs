// SMBus / PMBus, USB Power Delivery, CEC, FlexRay.

using AdHocScope;

static partial class Tests
{
    static void SmBusLines()
    {
        byte Pec(params byte[] d) => Make.Pec(d);
        var messages = new (int, bool, byte[], bool, bool)[]
        {
            (0x0B, false, [0x09], false, false), (0x0B, true, [0x2C, 0x30], true, false),
            (0x0B, false, [0x0A], false, false), (0x0B, true, [0x18, 0xFC, Pec(0x16, 0x0A, 0x17, 0x18, 0xFC)], true, false),
            (0x0B, false, [0x0D], false, false), (0x0B, true, [57, 0], true, false),
            (0x0B, false, [0x21], false, false), (0x0B, true, [4, (byte)'B', (byte)'A', (byte)'T', (byte)'1'], true, false),
            (0x40, false, [0x20], false, false), (0x40, true, [0x17], true, false),
            (0x40, false, [0x8B], false, false), (0x40, true, [0x00, 0x02], true, false),
            (0x40, false, [0x8C], false, false), (0x40, true, [0x28, 0xF0], true, false),
            (0x40, false, [0x79], false, false), (0x40, true, [0x10, 0x80], true, false),
            (0x41, false, [0x8B], false, true),
        };
        var (scl, sda) = Make.I2c(messages, 10e-6);
        foreach (var (name, real) in new (string, Real)[] { ("clean", new Real()), ("noisy", new Real { Noise = 0.15, Slew = 0.4e-6, Ring = 0.2, RingPeriod = 0.3e-6, RingDecay = 0.3e-6 }) })
            T.Try($"smbus {name}", () =>
            {
                var c = Make.Of(5e6, real.Render(scl, 5e6), real.Render(sda, 5e6));
                var text = Bus.SmBusReport(c, "ch1", "ch2", null, new Filters(null, null, null, false, null, false)).ToString();
                foreach (var word in new[] { "Voltage = 12332 mV", "Current = -1000 mA ( discharging ) ( PEC ok )", "RelativeStateOfCharge = 57 %", "DeviceName = \"BAT1\"", "exponent -9",
                             "READ_VOUT = 1 V", "READ_IOUT = 10", "STATUS_WORD = 8010: VOUT IOUT_OC", "nobody answers" })
                    T.Ok(text.Contains(word), $"smbus {name}: no '{word}' in\n{text}");
            });
    }

    static void UsbPd()
    {
        static uint Fixed(double volts, double amps) => (uint)(volts / 0.05) << 10 | (uint)(amps / 0.01);
        ushort Header(int type, int objects, bool source, int id) => (ushort)(type | 2 << 6 | (source ? 0x100 : 0) | id << 9 | objects << 12);
        var w = new Wire().Hold(0, 300e-6);
        Make.UsbPd(w, Header(1, 3, true, 0), [Fixed(5, 3), Fixed(9, 3), Fixed(20, 3.25)]);
        Make.UsbPd(w, Header(1, 0, false, 0), []);
        Make.UsbPd(w, Header(2, 1, false, 0), [3u << 28 | 325u << 10 | 325u]);
        Make.UsbPd(w, Header(1, 0, true, 0), []);
        Make.UsbPd(w, Header(3, 0, true, 1), []);
        Make.UsbPd(w, Header(6, 0, true, 2), []);
        foreach (var (name, real) in new (string, Real)[] { ("clean", new Real()), ("noisy", new Real { Noise = 0.08, Slew = 0.2e-6, Offset = 0.1 }) })
            T.Try($"usbpd {name}", () =>
            {
                var c = Make.Of(10e6, real.Render(w, 10e6));
                var (got, _) = Bus.UsbPd(c, "ch1");
                var report = Bus.UsbPdReport(c, "ch1", new Filters(null, null, null, false, null, false)).ToString();
                T.Ok(got.Length == 6 && got.All(g => g.Fault == null), $"usbpd {name}: {got.Length}: {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
                foreach (var word in new[] { "3) 20 V 3.25 A", "Request: offer 3 ( 20 V 3.25 A ), 3.25 A", "contract made" })
                    T.Ok(report.Contains(word), $"usbpd {name}: no '{word}' in\n{report}");
            });
    }

    static void CecWire()
    {
        var w = new Wire().Hold(3.3, 5e-3);
        Make.Cec(w, [0x40, 0x04]);
        Make.Cec(w, [0x4F, 0x82, 0x10, 0x00]);
        Make.Cec(w, [0x05, 0x36], ack: false);
        T.Try("cec", () =>
        {
            var got = Bus.Cec(Make.Of(100e3, new Real { Noise = 0.2, Spike = 3, SpikesPerMillion = 50 }.Render(w, 100e3)), "ch1");
            T.Ok(got.Length == 3 && got[0].Text == "player > TV Image View On" && got[0].Fault == null && got[1].Text.Contains("Active Source 1.0.0.0") && got[1].Fault == null && got[2].Fault!.StartsWith("not ack"),
                $"cec: {string.Join(" | ", got.Select(g => g.Text + " " + g.Fault))}");
        });
    }

    static void FlexRayBus()
    {
        var w = new Wire().Hold(0, 5e-6);
        byte[][] data = [[1, 2, 3, 4, 5, 6, 7, 8], [0xFF, 0x00, 0xAA, 0x55], []];
        for (var cycle = 0; cycle < 4; cycle++)
        {
            Make.FlexRay(w, 1, cycle, data[0], startup: true);
            Make.FlexRay(w, 37, cycle, data[1], badCrc: cycle == 2);
            Make.FlexRay(w, 1023, cycle, data[2]);
        }
        foreach (var (name, real) in new (string, Real)[] { ("clean", new Real()), ("noisy", new Real { Noise = 0.06, Slew = 5e-9, Ring = 0.1, RingPeriod = 25e-9, RingDecay = 25e-9 }), ("half", new Real { Gain = 0.6 }) })
            T.Try($"flexray {name}", () =>
            {
                var (_, got) = Bus.FlexRay(Make.Of(250e6, real.Render(w, 250e6)), "ch1");
                T.Ok(got.Length == 12 && got.Count(f => f.Fault == null) == 11 && got[0].Id == 1 && got[0].Data.SequenceEqual(data[0]) && got[4].Id == 37 && got[11].Cycle == 3 && got[7].Fault == "frame CRC wrong",
                    $"flexray {name}: {got.Length}: {string.Join(" | ", got.Select(g => $"{g.Id}/{g.Cycle} {g.Data.Length} {g.Fault}"))}");
            });
    }
}
