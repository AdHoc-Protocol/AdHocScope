// Makes the recordings of the scenarios of README.md: signals of a board with a known fault in each, so every command of
// the walk-throughs can be run without the board and without an instrument.
//     dotnet run make.cs [folder]          ( folder: where the .adh files go, ./captures without it )
// A recording made here is the same file the recorder writes: the viewer plays it, Excel reads it through the gateway.
#:project ../tool/AdHocScope.csproj
#:property RestoreAdditionalProjectSources=../csharp/obj/adhoc-crypto

using AdHocScope;
using AdHocScope.Files;

System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
var folder = args.Length > 0 ? args[0] : "captures";
var noon = new DateTimeOffset(2026, 3, 14, 12, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 3, 14)));
var random = new Random(7); // the same signals on every run

void Keep(string name, History history)
{
    history.Name = name;
    Recordings.Write(Path.Combine(folder, name + ".adh"), history, noon, "STM32G431");
    Console.WriteLine($"{name}.adh: {history.Parts.Count} {(history.Parts.Count == 1 ? "capture" : "captures")}, {history.Seconds:0.###} s");
}

void One(string name, double rate, params (string Name, float[] Volts)[] channels) =>
    Keep(name, History.Of(Analog(rate, channels)));

Capture Analog(double rate, params (string Name, float[] Volts)[] channels) => new()
{
    Rate = rate, Triggered = true,
    Channels = [.. channels.Select(c => new Channel(c.Name, c.Volts, -30, 30))],
};

float Noise(double volts) => (float)((random.NextDouble() - 0.5) * volts);

float[] Trace(int samples, double rate, Func<double, double> volts, double noise = 0.02)
{
    var v = new float[samples];
    for (var i = 0; i < samples; i++)
        v[i] = (float)volts(i / rate) + Noise(noise);
    return v;
}

// the bytes of a serial line, 8N1, idle high: from each moment the message is sent
float[] Serial(int samples, double rate, double baud, IEnumerable<(double At, string Text)> messages, float high = 3.3f)
{
    var v = Trace(samples, rate, _ => high, 0.05);
    foreach (var (at, text) in messages)
    {
        var start = at;
        foreach (var letter in text)
        {
            var bits = (letter << 1) | 0x200; // the start bit, eight data bits, the stop bit
            for (var bit = 0; bit < 10; bit++)
            {
                var from = (int)Math.Round((start + bit / baud) * rate);
                var to = (int)Math.Round((start + (bit + 1) / baud) * rate);
                if ((bits >> bit & 1) == 0)
                    for (var i = from; i < Math.Min(to, samples); i++)
                        v[i] = 0.1f + Noise(0.05);
            }
            start += 10 / baud;
        }
    }
    return v;
}

// ------------------------------------------------------------------ 1. a motherboard that does not start: probe by probe

// the standby rail, then the button, the rails, the clock, the BIOS memory
One("board-STANDBY", 1e6, ("ch1", Trace(20_000, 1e6, t => 5.03 + 0.012 * Math.Sin(2 * Math.PI * 65e3 * t), 0.02)));
One("board-BUTTON", 1e4, ("ch1", Trace(20_000, 1e4, t => t is > 0.6 and < 0.82 ? 0.05 : 3.31)));
One("board-PS_ON", 1e4, ("ch1", Trace(20_000, 1e4, t => t < 0.63 ? 4.9 : 0.12)));
One("board-RAIL_3V3", 2e6, ("ch1", Trace(20_000, 2e6, t => 3.31 + 0.02 * Math.Sin(2 * Math.PI * 300e3 * t), 0.02)));
One("board-PWR_OK", 1e4, ("ch1", Trace(20_000, 1e4, t => t < 0.3 ? 0.02 : 4.85)));
One("board-RTC", 2e6, ("ch1", Trace(40_000, 2e6, t => 0.6 + 0.35 * Math.Sin(2 * Math.PI * 32768.2 * t), 0.02)));

// d0 CS#, d1 CLK, d2 MOSI, d3 MISO: the chipset asks, the memory does not answer - MISO stays high
{
    const double rate = 20e6;
    var lines = new ushort[60_000];
    Array.Fill(lines, (ushort)0b1001); // CS# high, CLK low, MOSI low, MISO pulled up
    var at = 2_000;
    void Transfer(params byte[] mosi)
    {
        void Set(int samples, int cs, int clk, int bit)
        {
            for (var i = 0; i < samples; i++)
                lines[at++] = (ushort)(cs | clk << 1 | bit << 2 | 1 << 3);
        }
        Set(20, 0, 0, 0);
        foreach (var b in mosi)
            for (var i = 7; i >= 0; i--)
            {
                Set(10, 0, 0, b >> i & 1);
                Set(10, 0, 1, b >> i & 1);
            }
        Set(20, 0, 0, 0);
        at += 3_000; // CS# high again
    }
    for (var attempt = 0; attempt < 3; attempt++)
    {
        Transfer(0xAB, 0, 0, 0, 0);
        Transfer(0x9F, 0, 0, 0);
        Transfer(0x03, 0x00, 0x00, 0x00, 0, 0, 0, 0);
    }
    Keep("board-BIOS", History.Of(new Capture { Rate = rate, Triggered = true, Logic = lines, LogicLines = 4 }));
}

// ------------------------------------------------------------------ 2. a device that restarts by itself

// ch1 - the 3.3 V of the board, ch2 - the coil drive of its relay; a capture of 100 ms every quarter of a second
{
    const double rate = 100e3;
    double[] switched = [3.53, 9.28, 14.80, 21.03, 27.52]; // when the relay is turned on
    var history = new History { Name = "reboot" };
    for (var i = 0; i < 120; i++)
    {
        var from = i * 0.25 + 0.001 * (i % 5);
        var on = switched.FirstOrDefault(s => s >= from && s < from + 0.25, double.NaN);
        var at = double.IsNaN(on) ? from : on - 0.04; // the capture that sees the switching
        var rail = Trace(10_000, rate, t =>
        {
            var since = at + t - on;
            var dip = since is > 0.0004 and < 0.006 ? 0.75 * Math.Exp(-(since - 0.0004) / 0.002) : 0;
            return 3.30 - dip;
        }, 0.03);
        var coil = Trace(10_000, rate, t => switched.Any(s => at + t >= s && at + t < s + 1.5) ? 3.3 : 0, 0.05);
        history.Add(Analog(rate, ("ch1", rail), ("ch2", coil)), at);
    }
    Keep("reboot", history);
}

// ------------------------------------------------------------------ 3. a console that prints garbage now and then

// the device's clock runs 3.6 % fast: its 115200 Bd are 119350
{
    const double rate = 2e6, baud = 119_350;
    var history = new History { Name = "console" };
    for (var i = 0; i < 60; i++)
    {
        var text = i is 17 or 41 ? "ERR sensor timeout\r\n" : $"t={i,3} temp={21 + i % 4}.{i % 10} ok\r\n";
        history.Add(Analog(rate, ("ch1", Serial(80_000, rate, baud, [(0.004, text)]))), i * 0.5);
    }
    Keep("console", history);
}

// ------------------------------------------------------------------ 4. a temperature sensor that does not answer

// ch1 SCL, ch2 SDA at 100 kHz. The program asks 0x48; the sensor on the board is strapped to 0x49
{
    const double rate = 2e6;
    (float[] Scl, float[] Sda) Bus(params (byte Address, byte[] Data, int Acked)[] messages)
    {
        var scl = new float[40_000];
        var sda = new float[40_000];
        Array.Fill(scl, 3.3f);
        Array.Fill(sda, 3.3f);
        var at = 400;
        void Put(int samples, int c, int d)
        {
            for (var i = 0; i < samples && at < scl.Length; i++, at++)
                (scl[at], sda[at]) = (c * 3.3f, d * 3.3f);
        }
        foreach (var (address, data, acked) in messages)
        {
            Put(10, 1, 0); // start
            Put(10, 0, 0);
            var bytes = new[] { (byte)(address << 1) }.Concat(data).ToArray();
            for (var n = 0; n < bytes.Length; n++)
            {
                for (var i = 7; i >= 0; i--)
                {
                    var bit = bytes[n] >> i & 1;
                    Put(10, 0, bit);
                    Put(10, 1, bit);
                    Put(2, 0, bit);
                }
                var ack = n < acked ? 0 : 1;
                Put(10, 0, ack);
                Put(10, 1, ack);
                Put(2, 0, ack);
                if (ack == 1)
                    break;
            }
            Put(10, 0, 0); // stop
            Put(10, 1, 0);
            Put(10, 1, 1);
            at += 800;
        }
        for (var i = 0; i < scl.Length; i++)
            (scl[i], sda[i]) = (scl[i] + Noise(0.06), sda[i] + Noise(0.06));
        return (scl, sda);
    }

    var history = new History { Name = "sensor" };
    // at power up the program looks who is there, then asks the sensor once a second
    var scan = Bus((0x3C, [], 1), (0x48, [], 0), (0x49, [], 1), (0x50, [], 1));
    history.Add(Analog(rate, ("ch1", scan.Scl), ("ch2", scan.Sda)), 0);
    for (var i = 1; i <= 8; i++)
    {
        var (scl, sda) = Bus((0x48, [0x00], 0), (0x3C, [0x00, 0xAF], 3));
        history.Add(Analog(rate, ("ch1", scl), ("ch2", sda)), i);
    }
    Keep("sensor", history);
}

// ------------------------------------------------------------------ 5. a servo that twitches

// 50 Hz pulses of 1 .. 2 ms move the servo; four of 1400 are wider
{
    const double rate = 500e3;
    var history = new History { Name = "servo" };
    for (var i = 0; i < 140; i++)
    {
        var width = 0.0015 + 0.0004 * Math.Sin(i / 9.0);
        var wild = i is 33 or 34 or 91 or 127 ? 2 : -1; // which of the ten periods of this capture
        var pwm = Trace(100_000, rate, t =>
        {
            var period = (int)(t / 0.02);
            return t - period * 0.02 - 0.001 is var x && x >= 0 && x < (period == wild ? 0.0026 : width) ? 3.3 : 0;
        }, 0.05);
        history.Add(Analog(rate, ("ch1", pwm)), i * 0.2);
    }
    Keep("servo", history);
}
