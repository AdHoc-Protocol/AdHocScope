// CAN FD, and what a car gives on top of CAN.

using AdHocScope;

static partial class Tests
{
    static void CanFd()
    {
        var frames = new (uint Id, byte[] Data, bool Ext, bool Brs)[]
        {
            (0x123, [.. Enumerable.Range(0, 64).Select(i => (byte)(i * 5))], false, true),
            (0x456, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12], false, true),
            (0x18DB33F1, [2, 1, 0x0C], true, true),
            (0x7E0, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], false, false),
            (0x1FF, [0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF], false, true),
            (0x001, [], false, true),
        };
        foreach (var (nominal, data, rate) in new[] { (500_000.0, 2_000_000.0, 40e6), (500_000.0, 5_000_000.0, 100e6), (250_000.0, 1_000_000.0, 20e6), (1_000_000.0, 8_000_000.0, 100e6), (500_000.0, 500_000.0, 10e6) })
        {
            var bus = new Wire().Hold(1, 20 / nominal);
            for (var n = 0; n < 3; n++)
            {
                foreach (var f in frames)
                    Make.Can(bus, Make.CanFdBits(f.Id, f.Data, f.Ext, f.Brs), 1 / nominal, 1 / data, n == 1 ? 0.8 : 0.7).Hold(1, 5 / nominal);
                Make.Can(bus, Make.CanBits(0x321, [9, 9, 9]), 1 / nominal).Hold(1, 8 / nominal);
            }
            bus.Hold(1, 20 / nominal);
            foreach (var (name, real) in new (string, Real)[]
                     {
                         ("clean", new Real()),
                         ("noisy ringing", new Real { Noise = 0.03, Ring = 0.2, RingPeriod = 0.25 / data, RingDecay = 0.15 / data, Slew = 0.04 / data }),
                     })
            {
                var what = $"canfd {nominal}/{data} {name}";
                T.Try(what, () =>
                {
                    var (h, l) = Make.Pair(bus, rate, real, 0.3);
                    var read = Bus.CanFrames(Make.Of(rate, h, l), "ch1-ch2");
                    var good = read.Frames.Count(f => f.Fault == null);
                    var right = read.Frames.Count(f => f.Fault == null && frames.Any(x => x.Id == f.Id && f.Data.AsSpan(0, x.Data.Length).SequenceEqual(x.Data)));
                    T.Ok(Math.Abs(read.Rate / nominal - 1) < 0.01 && good == 21 && read.Frames.Length == 21 && right == 18,
                        $"{what}: {read.Rate:0}/{read.DataRate:0}, {good}/{read.Frames.Length} good, {right} right of 18; {read.Frames.FirstOrDefault(f => f.Fault != null)?.Text} {read.Frames.FirstOrDefault(f => f.Fault != null)?.Fault}");
                });
            }
        }
        T.Try("canfd faults", () =>
        {
            var bus = new Wire().Hold(1, 40e-6);
            Make.Can(bus, Make.CanFdBits(0x100, [1, 2, 3, 4], badCrc: true), 2e-6, 0.5e-6).Hold(1, 40e-6);
            Make.Can(bus, Make.CanFdBits(0x101, [1, 2, 3, 4], ack: false), 2e-6, 0.5e-6).Hold(1, 40e-6);
            Make.Can(bus, Make.CanBits(0x102, [1], badCrc: true), 2e-6).Hold(1, 40e-6);
            Make.Can(bus, Make.CanBits(0x103, [1], ack: false), 2e-6).Hold(1, 40e-6);
            Make.Can(bus, Make.CanBits(0x104, [1, 2]), 2e-6).Hold(1, 40e-6);
            var (h, l) = Make.Pair(bus, 20e6, new Real());
            var got = Bus.CanFrames(Make.Of(20e6, h, l), "ch1-ch2").Frames;
            T.Ok(got.Length == 5 && got[0].Fault!.StartsWith("CRC") && got[1].Fault!.StartsWith("no ack") && got[2].Fault!.StartsWith("CRC") && got[3].Fault!.StartsWith("no ack") && got[4].Fault == null,
                $"canfd faults: {string.Join(" | ", got.Select(g => $"{g.Text}: {g.Fault}"))}");
        });
    }
}
