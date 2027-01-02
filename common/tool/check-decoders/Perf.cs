// Not a check: CSV files to try the command line with ( -- csv <folder> ) and the time the decoders take on records of
// 10M samples ( -- perf ).

using System.Diagnostics;
using System.Globalization;
using System.Text;
using AdHocScope;

static class Extra
{
    static void Csv(string path, double rate, params float[][] channels)
    {
        var text = new StringBuilder("time," + string.Join(',', channels.Select((_, i) => $"ch{i + 1}")) + "\n");
        for (var i = 0; i < channels[0].Length; i++)
        {
            text.Append((i / rate).ToString("R", CultureInfo.InvariantCulture));
            foreach (var channel in channels)
                text.Append(',').Append(channel[i].ToString("0.###", CultureInfo.InvariantCulture));
            text.Append('\n');
        }
        File.WriteAllText(path, text.ToString());
    }

    public static void Files(string folder)
    {
        Directory.CreateDirectory(folder);
        var (h, l) = Make.Pair(Tests.CarBus(), 5e6, new Real { Noise = 0.02 });
        Csv(Path.Combine(folder, "can.csv"), 5e6, h, l);
        Csv(Path.Combine(folder, "kline.csv"), 200e3, new Real { Noise = 0.1 }.Render(Tests.KSession(), 200e3));
        var lin = new Wire().Hold(12, 2e-3);
        for (var i = 0; i < 12; i++)
            Make.Lin(lin, 19200, i % 3 == 0 ? 0x10 : i % 3 == 1 ? 0x22 : 0x05, i % 3 == 2 ? null : [(byte)i, 0x40, 0xFF], volts: 12).Hold(12, 3e-3);
        Csv(Path.Combine(folder, "lin.csv"), 500e3, new Real { Noise = 0.15, Slew = 3e-6 }.Render(lin, 500e3));
    }

    public static void Speed()
    {
        const int n = 10_000_000;
        static float[] Fill(float[] one)
        {
            var v = new float[n];
            for (var i = 0; i < n; i += one.Length)
                one.AsSpan(0, Math.Min(one.Length, n - i)).CopyTo(v.AsSpan(i));
            return v;
        }
        void Time(string what, Capture c, Func<string> run)
        {
            var watch = Stopwatch.StartNew();
            var text = run();
            Console.WriteLine($"{what}: {watch.ElapsedMilliseconds} ms, {text.Length} chars: {text.Split('\n')[0]}");
        }
        string Run(Capture c, string command, params (string, string)[] keys) =>
            Decode.Run(c, command, () => c.Channels.Count > 1 ? "ch1-ch2" : "ch1", k => keys.FirstOrDefault(p => p.Item1 == k).Item2).ToString()!;

        var (h, l) = Make.Pair(Tests.CarBus(), 20e6, new Real { Noise = 0.03 });
        var can = Make.Of(20e6, Fill(h), Fill(l));
        Time("ca 10M", can, () => Run(can, "can"));
        Time("ob 10M", can, () => Run(can, "obd"));
        Time("de 10M ( CAN )", can, () => string.Join("; ", Probe.Protocols(can, "ch1", "ch2").Select(p => p.Command)));

        var lin = new Wire().Hold(12, 2e-3);
        for (var i = 0; i < 20; i++)
            Make.Lin(lin, 19200, i % 4, [(byte)i, 0x40, 0xFF], volts: 12).Hold(12, 3e-3);
        var one = Make.Of(2e6, Fill(new Real { Noise = 0.15 }.Render(lin, 2e6)));
        Time("ln 10M", one, () => Run(one, "lin"));
        Time("de 10M ( LIN )", one, () => string.Join("; ", Probe.Protocols(one, "ch1").Select(p => p.Command)));

        var serial = new Wire().Hold(3.3, 1e-3);
        for (var i = 0; i < 200; i++)
            Make.Uart(serial, [(byte)i, 0x55, 0x31], 115200, 3.3, 0, gap: 3);
        var uart = Make.Of(5e6, Fill(new Real { Noise = 0.05 }.Render(serial, 5e6)));
        Time("uart 10M", uart, () => { var u = uart.Uart("ch1", null, null); return $"{u.Bytes.Length} bytes at {u.Baud:0}"; });
        Time("de 10M ( UART )", uart, () => string.Join("; ", Probe.Protocols(uart, "ch1").Select(p => p.Command)));

        var noise = new Random(1);
        var v = new float[n];
        for (var i = 0; i < n; i++)
            v[i] = (float)(noise.NextDouble() * 3.3);
        var junk = Make.Of(100e6, v);
        Time("de 10M ( noise )", junk, () => string.Join("; ", Probe.Protocols(junk, "ch1").Select(p => p.Command)));
    }
}
