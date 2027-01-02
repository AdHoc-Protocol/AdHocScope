// `id` - what is on the inputs - against signals with known answers, as the program answers a person or an AI, and the
// speed of a serial line over many speeds, contents and sample rates. Noise and what is no protocol must not be named.
//   dotnet run --project common/tool/check-identify -c Release [-- word]      ( word: the cases with it only )

using System.Diagnostics;
using System.Globalization;
using System.Text;
using AdHocScope;

var only = args.Length > 0 ? args[0] : "";
var folder = Path.Combine(Path.GetTempPath(), $"adhocscope-identify-{Environment.ProcessId}");
Directory.CreateDirectory(folder);
var checks = 0;
var failed = new List<string>();
void Ok(bool ok, string what)
{
    checks++;
    if (!ok)
        failed.Add(what);
}

var random = new Random(5); // the same signals on every run
double Gauss() => Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
float[] Of(double rate, double seconds, Func<double, double> f, double noise = 0)
{
    var v = new float[(int)Math.Round(rate * seconds)];
    for (var i = 0; i < v.Length; i++)
        v[i] = (float)(f(i / rate) + noise * Gauss());
    return v;
}
var real = new Real { Noise = 0.03, Slew = 20e-9 };

// ------------------------------------------------------------------------------------------- the command

string Said(Capture c, params string[] words)
{
    var csv = Path.Combine(folder, "case.csv");
    var names = c.Channels.Select(x => x.Name).ToList();
    if (c.Logic != null)
        names.AddRange(Enumerable.Range(0, c.LogicLines).Select(line => $"d{line}"));
    var text = new StringBuilder("t," + string.Join(',', names) + "\n");
    for (var i = 0; i < c.Count; i++)
    {
        text.Append((i / c.Rate).ToString("G10", CultureInfo.InvariantCulture));
        foreach (var x in c.Channels)
            text.Append(',').Append(x.Volts[i].ToString("G6", CultureInfo.InvariantCulture));
        if (c.Logic != null)
            for (var line = 0; line < c.LogicLines; line++)
                text.Append(',').Append(c.Logic[i] >> line & 1);
        text.Append('\n');
    }
    File.WriteAllText(csv, text.ToString());
    var start = new ProcessStartInfo("dotnet") { WorkingDirectory = folder, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
    start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "adhocscope.dll"));
    foreach (var w in words.Length > 0 ? words : ["id"])
        start.ArgumentList.Add(w);
    start.ArgumentList.Add("file=" + csv);
    using var process = Process.Start(start)!;
    var said = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return said;
}

// holds: what the answer must hold; after "!" what it must not
void Case(string name, Func<Capture> signal, params string[] holds)
{
    if (!name.Contains(only, StringComparison.OrdinalIgnoreCase))
        return;
    var c = signal();
    var said = Said(c);
    var bad = holds.Where(h => h.StartsWith('!') ? said.Contains(h[1..]) : !said.Contains(h)).ToArray();
    Ok(bad.Length == 0, $"{name}: {string.Join(" | ", bad)} in:\n{said[..Math.Min(said.Length, 900)]}");
}

// no link is named: neither by check sums, nor by a decoder, nor as a guess
string[] NoProtocol = ["!UART ", "!CAN -", "!LIN -", "!I2C", "!SPI", "![proven]", "!Modbus", "!NMEA", "!SENT", "!K-line", "!J1850", "!CEC", "!MIDI", "!DMX", "!1-wire"];

Capture Lines(double rate, params Wire[] wires) => Make.Of(rate, [.. wires.Select(w => real.Render(w, rate))]);

Wire Serial(byte[] bytes, double baud, double high = 3.3, double low = 0, int parity = 0, double gap = 0, bool inverted = false)
{
    var (one, zero) = inverted ? (low, high) : (high, low);
    var w = new Wire().Hold(one, 20 / baud);
    Make.Uart(w, bytes, baud, one, zero, parity, gap);
    return w.Hold(one, 20 / baud);
}

// ------------------------------------------------------------------------------------------- shapes

Case("square 1k", () => Make.Of(1e6, Of(1e6, 0.01, t => t * 1000 % 1 < 0.5 ? 3.3 : 0, 0.02)),
    ["square wave 1kHz", "duty 50.0 %", "3.3V logic", "[shape]", "!'U'", .. NoProtocol]);
Case("square 1.8V", () => Make.Of(2e6, Of(2e6, 0.01, t => t * 3000 % 1 < 0.5 ? 1.8 : 0, 0.01)), "square wave 2.999kHz", "1.8V logic");
Case("pwm", () => Make.Of(2e6, Of(2e6, 0.01, t => t * 20e3 % 1 < 0.3 ? 5 : 0, 0.01)), ["PWM 20kHz", "duty 30", "5V logic", "[shape]", .. NoProtocol]);
Case("servo", () => Make.Of(200e3, Of(200e3, 0.1, t => t % 0.02 < 0.0015 ? 5 : 0, 0.05)), ["servo pulses 1.5ms at 50Hz", "sv ch1", .. NoProtocol]);
Case("sine 1k", () => Make.Of(1e6, Of(1e6, 0.01, t => 2 * Math.Sin(2 * Math.PI * 1000 * t), 0.01)), ["a sine 1kHz", "[shape]", "!mains", .. NoProtocol]);
Case("sine 50 clean", () => Make.Of(100e3, Of(100e3, 0.1, t => 3 * Math.Sin(2 * Math.PI * 50 * t), 0.01)), "a sine 50", "the mains frequency", "!mains hum");
Case("triangle", () => Make.Of(1e6, Of(1e6, 0.01, t => Math.Abs(t * 1000 % 1 - 0.5) * 4 - 1, 0.01)), ["triangle 1", .. NoProtocol]);
Case("sawtooth", () => Make.Of(1e6, Of(1e6, 0.01, t => 2 * (t * 1000 % 1) - 1, 0.005)), "sawtooth");
Case("square 50", () => Make.Of(100e3, Of(100e3, 0.1, t => t * 50 % 1 < 0.5 ? 3.3 : 0, 0.02)), "square wave 50Hz", "!mains hum");

// ------------------------------------------------------------------------------------------- mains

double Hum(double t, double hz, double a, double third, double fifth) =>
    a * Math.Sin(2 * Math.PI * hz * t) + third * Math.Sin(2 * Math.PI * 3 * hz * t + 1) + fifth * Math.Sin(2 * Math.PI * 5 * hz * t);
Case("hum 50", () => Make.Of(100e3, Of(100e3, 0.1, t => Hum(t, 50, 0.4, 0.08, 0), 0.02)), ["mains hum: 50Hz", "probe open", "[shape]", "!square", .. NoProtocol]);
Case("hum 60 noisy", () => Make.Of(100e3, Of(100e3, 0.1, t => Hum(t, 60, 0.4, 0.05, 0.02), 0.12)), ["mains hum: 60Hz", .. NoProtocol]);
Case("hum distorted", () => Make.Of(100e3, Of(100e3, 0.1, t => Hum(t, 50, 0.4, 0.2, 0.1), 0.05)), ["mains hum: 50Hz", .. NoProtocol]);
Case("hum 49.9 long", () => Make.Of(20e3, Of(20e3, 1, t => Hum(t, 49.9, 1, 0.3, 0.1), 0.05)), "mains hum: 50Hz");
Case("hum flat top", () => Make.Of(100e3, Of(100e3, 0.1, t => Math.Clamp(Hum(t, 50, 1, 0, 0), -0.6, 0.6), 0.01)), "mains hum: 50Hz", "!square");
Case("mains voltage", () => Make.Of(100e3, Of(100e3, 0.1, t => Hum(t, 50, 325, 8, 0), 1)), "mains voltage itself", "protective earth");
Case("ripple 100", () => Make.Of(100e3, Of(100e3, 0.1, t => 12 + 0.5 * (t * 100 % 1), 0.02)), ["steady level 12", "ripple at 100Hz", .. NoProtocol]);
Case("ripple 120", () => Make.Of(100e3, Of(100e3, 0.1, t => 5 + 0.2 * Math.Abs(Math.Sin(2 * Math.PI * 60 * t)), 0.005)), "ripple at 120Hz");

// ------------------------------------------------------------------------------------------- nothing, dc, noise

Case("dc", () => Make.Of(1e6, Of(1e6, 0.01, _ => 5, 0.01)), ["steady level 5.00V", "!ripple at", .. NoProtocol]);
Case("flat", () => Make.Of(1e6, Of(1e6, 0.01, _ => 0, 0.005)), ["nothing: flat", .. NoProtocol]);
Case("noise", () => Make.Of(1e6, Of(1e6, 0.01, _ => 0, 0.3)), ["noise:", .. NoProtocol]);
// an input with nothing on it at 1 V a division: it flickers between three codes of 40 mV, each held a while
var dice = new Random(1);
var held = Enumerable.Range(0, 64).Select(_ => 0.04 * (dice.Next(3) - 1)).ToArray();
Case("flicker of the converter", () => Make.Of(1e6, Of(1e6, 0.01, t => held[(int)(t * 3000) % held.Length], 0)), ["noise:", .. NoProtocol]);
foreach (var (rate, seconds) in new[] { (100e3, 0.5), (1e6, 0.2), (20e6, 0.01), (100e6, 0.002), (500e6, 0.0001) })
    foreach (var (volts, level) in new[] { (0.05, 0.0), (0.8, 1.5), (3.0, 0.0) })
        Case($"noise two {rate:0} {volts}", () => Make.Of(rate, Of(rate, seconds, _ => level, volts), Of(rate, seconds, _ => level, volts)), NoProtocol);
Case("noise uniform", () => Make.Of(2e6, Of(2e6, 0.05, _ => 3.3 * random.NextDouble())), NoProtocol);
Case("noise bursts", () => Make.Of(1e6, Of(1e6, 0.1, t => t * 130 % 1 < 0.1 ? 2 * Gauss() : 0, 0.02)), NoProtocol);
Case("noise two level", () => Make.Of(1e6, Of(1e6, 0.05, _ => random.Next(2) * 3.3, 0.02)), NoProtocol);
Case("spikes", () => Make.Of(1e6, Of(1e6, 0.05, _ => random.Next(2000) == 0 ? 3 : 0, 0.02)), NoProtocol);

// ------------------------------------------------------------------------------------------- serial lines

var text = "Hello, world! 1234\r\n"u8.ToArray();
Case("uart 115200", () => Lines(1.8432e6, Serial(text, 115200)), "UART 115.2kBd 8N1: 20 bytes, 0 errors", "Hello, world!", "3.3V logic", "[decoded]", "ua ch1 baud=115200 fmt=8N1", "ey ch1 baud=115200", "!PWM");
Case("uart 115200 gaps", () => Lines(1.8432e6, Serial(text, 115200, gap: 0.3)), "UART 115.2kBd 8N1", "[decoded]");
Case("uart 9600 8E1", () => Lines(96e3, Serial(text, 9600, parity: 1, gap: 0.3)), "UART 9.6kBd 8E1", "ua ch1 baud=9600 fmt=8E1");
Case("uart 57600 gaps", () => Lines(921600, Serial(text, 57600, gap: 2.5)), "UART 57.6kBd 8N1", "Hello, world!");
Case("uart inverted", () => Lines(400e3, Serial("Inverted line 42\r\n"u8.ToArray(), 19200, 5, 0, inverted: true)), "UART 19.2kBd 8N1 inverted", "inv=on", "5V logic");
Case("uart rs232", () => Lines(400e3, Serial(text, 19200, 9, -9, inverted: true, gap: 1)), "UART 19.2kBd 8N1 inverted", "RS-232 levels", "inv=on");
var binary = new byte[60];
new Random(3).NextBytes(binary);
Case("uart binary", () => Lines(2e6, Serial(binary, 115200)), "UART 115.2kBd 8N1: 60 bytes, 0 errors", "[decoded]");
Case("uart 100000", () => Lines(1.6e6, Serial(text, 100000, gap: 0.5)), "UART 100kBd 8N1", "Hello");
Case("uart few", () => Lines(1.8432e6, Serial([0x41, 0x0D], 115200, gap: 1)), "!PWM 1", "![proven]");
Case("uart U", () => Lines(2e6, Serial([.. Enumerable.Repeat((byte)0x55, 40)], 115200)), "square wave", "'U' at 115.2kBd looks the same", "!UART ");

// ------------------------------------------------------------------------------------------- links with check sums

Wire CanBus(double bit)
{
    var bus = new Wire().Hold(1, 50 * bit);
    for (var i = 0; i < 4; i++)
    {
        Make.Can(bus, Make.CanBits(0x123 + (uint)i, [1, 2, 3, 4, 5, 6, 7, (byte)i]), bit);
        bus.Hold(1, 30 * bit);
    }
    return bus;
}
Case("can pair", () => { var (h, l) = Make.Pair(CanBus(2e-6), 10e6, real); return Make.Of(10e6, h, l); },
    "a wire of the pair ch1-ch2: CAN - 500kbit/s, 4 frames with a right CRC [proven]", "ca ch1-ch2 bitrate=500000", "!UART ");
Case("can one wire", () => { var (h, _) = Make.Pair(CanBus(2e-6), 10e6, real); return Make.Of(10e6, h); }, "CAN - 500kbit/s", "[proven]", "ca ch1 bitrate=500000");
Case("can rx", () => Make.Of(10e6, [.. real.Render(CanBus(4e-6), 10e6).Select(x => x * 3.3f)]), "CAN - 250kbit/s", "ca ch1 bitrate=250000");
Case("lin", () =>
{
    var w = new Wire().Hold(12, 0.002);
    for (var i = 0; i < 3; i++)
    {
        Make.Lin(w, 19200, 0x10 + i, [1, 2, 3, 4]);
        w.Hold(12, 0.004);
    }
    return Make.Of(500e3, new Real { Noise = 0.1, Slew = 3e-6 }.Render(w, 500e3));
}, "LIN - 19.24kBd, 3 frames", "[proven]", "ln ch1", "!UART ");
// the difference of a single-wire bus and a line that has nothing to do with it still carries the bus: no pair
Case("lin beside another line", () =>
{
    var w = new Wire().Hold(12, 0.002);
    for (var i = 0; i < 3; i++)
    {
        Make.Lin(w, 19200, 0x10 + i, [1, 2, 3, 4]);
        w.Hold(12, 0.004);
    }
    var lin = new Real { Noise = 0.1, Slew = 3e-6 }.Render(w, 500e3);
    var other = Of(500e3, lin.Length / 500e3, t => t * 1000 % 1 < 0.5 ? 2.5 : 1.5, 0.02);
    return Make.Of(500e3, lin, other);
}, "LIN - 19.24kBd, 3 frames", "ln ch1", "!ln ch1-ch2", "!wire of the pair", "!same bus", "ch2: ", "square");
// min/max pairs, as a slow time base gives them: in a burst faster than the points follow the middle of a pair is no level
// of the signal; an edge of a slow square opens one pair alone and changes nothing
foreach (var (name, high, want) in new (string, Func<int, (float, float)>, string)[]
{
    ("bursts in pairs", i => i % 500 < 300 ? (0.05f, 3.3f) : (0.05f, 0.05f), "bursts of a signal faster than this time base shows"),
    ("square in pairs", i => i % 100 < 50 ? (3.3f, 3.3f) : i % 100 == 50 ? (0.05f, 3.3f) : (0.05f, 0.05f), "a square wave"),
})
{
    if (!name.Contains(only, StringComparison.OrdinalIgnoreCase))
        continue;
    var v = new float[8000];
    for (var i = 0; i < v.Length / 2; i++)
        (v[2 * i], v[2 * i + 1]) = high(i);
    var c = new Capture { Rate = 1e6, Triggered = true, Name = name, Pairs = true };
    c.Channels.Add(new Channel("ch1", v, -5.12, 5.08));
    var said = c.Identify("ch1").Report.ToString();
    Ok(said.Contains(want) && !said.Contains("1.8V"), $"{name}: {want} in:\n{said}");
}
Case("kline", () =>
{
    var w = new Wire().Hold(12, 0.01);
    for (var i = 0; i < 3; i++)
    {
        Make.KLine(w, Make.Kwp(0x10, 0xF1, 0x21, (byte)i));
        w.Hold(12, 0.03);
    }
    return Make.Of(200e3, new Real { Noise = 0.1, Slew = 3e-6 }.Render(w, 200e3));
}, "K-line - 10.4kBd", "[proven]", "kl ch1 baud=10400");
Case("sent", () =>
{
    var w = new Wire().Hold(5, 100e-6);
    for (var i = 0; i < 8; i++)
        Make.Sent(w, 3e-6, i % 4, [1, 2, 3, 4, 5, (byte)i]);
    return Lines(2e6, w);
}, "SENT - tick 3us", "[proven]", "sj ch1");
Case("nmea", () => Lines(76800, Serial("$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*47\r\n$GPGGA,123520,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*4D\r\n"u8.ToArray(), 4800)),
    "NMEA at 4.8kBd", "[proven]", "nm ch1 baud=4800");

Case("modbus", () =>
{
    byte[] ask = [1, 3, 0, 0, 0, 2, 0xC4, 0x0B];
    var m = new Wire().Hold(3.3, 5e-3);
    Make.Uart(m, ask, 19200, 3.3, 0).Hold(3.3, 5e-3);
    Make.Uart(m, ask, 19200, 3.3, 0).Hold(3.3, 5e-3);
    return Lines(500e3, m);
}, "Modbus RTU at 19.2kBd 8N1", "[proven]", "mb ch1 baud=19200 fmt=8N1");
Case("can fd", () =>
{
    var bus = new Wire().Hold(1, 100e-6);
    for (var i = 0; i < 4; i++)
        Make.Can(bus, Make.CanFdBits(0x200 + (uint)i, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]), 1e-6, 200e-9).Hold(1, 60e-6);
    var (h, l) = Make.Pair(bus, 50e6, real);
    return Make.Of(50e6, h, l);
}, "CAN - 1Mbit/s / 5Mbit/s FD", "ca ch1-ch2 bitrate=1000000 dbitrate=5000000");
foreach (var pwm in new[] { false, true })
    Case(pwm ? "j1850 pwm" : "j1850 vpw", () =>
    {
        var w = new Wire().Hold(0, 500e-6);
        foreach (byte[] f in new byte[][] { [0x68, 0x6A, 0xF1, 0x01, 0x0C], [0x48, 0x6B, 0x10, 0x41, 0x0C, 0x1A, 0xF8], [0x68, 0x6A, 0xF1, 0x03] })
        {
            _ = pwm ? Make.J1850Pwm(w, f) : Make.J1850Vpw(w, f);
            w.Hold(0, 2e-3);
        }
        return Lines(2e6, w);
    }, $"J1850 - {(pwm ? "PWM" : "VPW")}", "[proven]", "j8 ch1");
Case("onewire", () =>
{
    var w = new Wire().Hold(3.3, 100e-6).Hold(0, 480e-6).Hold(3.3, 30e-6).Hold(0, 120e-6).Hold(3.3, 300e-6);
    foreach (var b in new byte[] { 0xCC, 0x44 })
        for (var i = 0; i < 8; i++)
        {
            var one = (b >> i & 1) != 0;
            w.Hold(0, one ? 6e-6 : 60e-6).Hold(3.3, one ? 64e-6 : 10e-6);
        }
    return Lines(2e6, w.Hold(3.3, 200e-6));
}, "1-wire", "[decoded]", "ow ch1");
Case("nec", () =>
{
    var n = new Wire().Hold(3.3, 5e-3).Hold(0, 9e-3).Hold(3.3, 4.5e-3);
    foreach (var b in new byte[] { 0x04, 0xFB, 0x08, 0xF7 })
        for (var i = 0; i < 8; i++)
            n.Hold(0, 560e-6).Hold(3.3, (b >> i & 1) != 0 ? 1690e-6 : 560e-6);
    return Lines(200e3, n.Hold(0, 560e-6).Hold(3.3, 20e-3));
}, "infrared, NEC", "[proven]", "ir ch1");
Case("midi", () => Lines(500e3, Serial([0x90, 60, 100, 0x80, 60, 0, 0x90, 64, 100, 0x80, 64, 0, 0x90, 67, 100], 31250, 5, 0, gap: 3)),
    "MIDI", "mi ch1", "!UART ");
Case("ws2812", () =>
{
    var w = new Wire().Hold(0, 60e-6);
    foreach (var b in new byte[] { 0xFF, 0x00, 0x55, 0x12, 0x34, 0x56 })
        for (var i = 7; i >= 0; i--)
        {
            var one = (b >> i & 1) != 0;
            w.Hold(5, one ? 0.8e-6 : 0.4e-6).Hold(0, one ? 0.45e-6 : 0.85e-6);
        }
    return Lines(20e6, w.Hold(0, 60e-6));
}, "WS2812", "[decoded]", "ws ch1");
Case("dmx", () =>
{
    var w = new Wire().Hold(3.3, 200e-6);
    for (var n = 0; n < 3; n++)
    {
        w.Hold(0, 120e-6).Hold(3.3, 12e-6);
        Make.Uart(w, [0, .. Enumerable.Range(1, 32).Select(i => (byte)(i * 7))], 250000, 3.3, 0, 0, 1).Hold(3.3, 300e-6);
    }
    return Lines(4e6, w);
}, "DMX512", "[decoded]", "dx ch1");
Case("sbus", () =>
{
    // rests low: every level of a UART turned over; 100000 Bd, even parity, two stop bits
    var w = new Wire().Hold(0, 2e-3);
    for (var n = 0; n < 4; n++)
    {
        Make.Uart(w, [0x0F, .. Enumerable.Range(0, 22).Select(i => (byte)(i * 37 + 3)), 0x00, 0x00], 100000, 0, 3.3, 1, 1);
        w.Hold(0, 4e-3);
    }
    return Lines(2e6, w);
}, "SBUS", "[decoded]", "sb ch1");
Case("crsf", () =>
{
    static byte Crc(byte[] d)
    {
        byte crc = 0;
        foreach (var b in d)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
                crc = (byte)((crc & 0x80) != 0 ? crc << 1 ^ 0xD5 : crc << 1);
        }
        return crc;
    }
    var w = new Wire().Hold(3.3, 200e-6);
    for (var n = 0; n < 4; n++)
    {
        byte[] body = [0x16, .. Enumerable.Range(0, 22).Select(i => (byte)(i * 11 + n))];
        Make.Uart(w, [0xC8, (byte)(body.Length + 1), .. body, Crc(body)], 420000, 3.3, 0).Hold(3.3, 500e-6);
    }
    return Lines(8e6, w);
}, "CRSF", "[proven]", "cf ch1");
Case("flexray", () =>
{
    var w = new Wire().Hold(0, 5e-6);
    for (var cycle = 0; cycle < 4; cycle++)
    {
        Make.FlexRay(w, 1, cycle, [1, 2, 3, 4, 5, 6, 7, 8], startup: true);
        Make.FlexRay(w, 37, cycle, [0xFF, 0x00, 0xAA, 0x55]);
    }
    // told from the difference of the two wires alone
    var bus = real.Render(w, 250e6);
    return Make.Of(250e6, [.. bus.Select(x => 2.5f + x / 2)], [.. bus.Select(x => 2.5f - x / 2)]);
}, "a wire of the pair ch1-ch2: FlexRay", "[proven]", "fx ch1-ch2");
Case("usbpd", () =>
{
    static uint Fixed(double volts, double amps) => (uint)(volts / 0.05) << 10 | (uint)(amps / 0.01);
    static ushort Header(int type, int objects, bool source, int id) => (ushort)(type | 2 << 6 | (source ? 0x100 : 0) | id << 9 | objects << 12);
    var w = new Wire().Hold(0, 300e-6);
    Make.UsbPd(w, Header(1, 3, true, 0), [Fixed(5, 3), Fixed(9, 3), Fixed(20, 3.25)]);
    Make.UsbPd(w, Header(1, 0, false, 0), []);
    Make.UsbPd(w, Header(3, 0, true, 1), []);
    return Lines(10e6, w);
}, "USB PD", "[proven]");
Case("cec", () =>
{
    var w = new Wire().Hold(3.3, 5e-3);
    Make.Cec(w, [0x40, 0x04]);
    Make.Cec(w, [0x4F, 0x82, 0x10, 0x00]);
    return Lines(100e3, w);
}, "HDMI CEC", "[decoded]", "hd ch1");
Case("dht", () =>
{
    var w = new Wire().Hold(3.3, 2e-3);
    for (var n = 0; n < 2; n++)
    {
        w.Hold(0, 1.2e-3).Hold(3.3, 30e-6).Hold(0, 80e-6).Hold(3.3, 80e-6);
        byte[] data = [0x02, 0x8C, 0x01, 0x5F];
        foreach (var b in data.Append((byte)data.Sum(x => x)))
            for (var i = 7; i >= 0; i--)
                w.Hold(0, 50e-6).Hold(3.3, (b >> i & 1) != 0 ? 70e-6 : 27e-6);
        w.Hold(0, 50e-6).Hold(3.3, 20e-3);
    }
    return Lines(500e3, w);
}, "DHT sensor", "[proven]", "dh ch1");
Case("rc5", () =>
{
    // a demodulated receiver: rests high, a burst of carrier pulls it low; a one is space then mark
    const double Half = 889e-6;
    var w = new Wire().Hold(3.3, 5e-3);
    foreach (var code in new[] { 0x3001 + (5 << 6), 0x3801 + (5 << 6), 0x3010 + (5 << 6) })
    {
        for (var i = 13; i >= 0; i--)
        {
            var one = (code >> i & 1) != 0;
            w.Hold(one ? 3.3 : 0, Half).Hold(one ? 0 : 3.3, Half);
        }
        w.Hold(3.3, 60e-3);
    }
    return Lines(100e3, w);
}, "infrared, RC5", "[decoded]", "r5 ch1");
Case("dshot", () =>
{
    var w = new Wire().Hold(0, 20e-6);
    foreach (var throttle in new[] { 1046, 1047, 1100, 500 })
    {
        var value = throttle << 1;
        var frame = value << 4 | ((value ^ value >> 4 ^ value >> 8) & 0xF);
        for (var i = 15; i >= 0; i--)
        {
            var one = (frame >> i & 1) != 0;
            w.Hold(5, one ? 2.5e-6 : 1.25e-6).Hold(0, one ? 0.83e-6 : 2.08e-6);
        }
        w.Hold(0, 40e-6);
    }
    return Lines(20e6, w);
}, "DShot", "[proven]", "ds ch1");

// ------------------------------------------------------------------------------------------- buses of several lines

var (scl, sda) = Make.I2c([(0x50, false, [0x10, 0x20], false, false), (0x50, true, [0xAB, 0xCD], true, false), (0x68, false, [0x3B], false, false)], 10e-6);
Case("i2c", () => Lines(2e6, scl, sda), "SCL of I²C · SCL ch1 · SDA ch2", "SDA of the same bus", "3 messages, addresses 0x50 0x68", "[decoded]", "i2 scl=ch1 sda=ch2", "!UART ");
Case("i2c swapped", () => Lines(2e6, sda, scl), "i2 scl=ch2 sda=ch1", "SDA of I²C · SCL ch2 · SDA ch1");

(Wire Clock, Wire Data) Spi(byte[] bytes)
{
    var (clk, mosi) = (new Wire().Hold(0, 20e-6), new Wire().Hold(0, 20e-6));
    foreach (var b in bytes)
    {
        for (var k = 7; k >= 0; k--)
        {
            mosi.Hold((b >> k & 1) * 3.3, 1e-6);
            clk.Hold(0, 0.5e-6).Hold(3.3, 0.5e-6);
        }
        clk.Hold(0, 4e-6);
        mosi.Hold(0, 4e-6);
    }
    return (clk, mosi);
}
var spi = Spi([0x9F, 0x12, 0x34, 0xA5, 0x0F, 0x81]);
Case("spi", () => Lines(20e6, spi.Clock, spi.Data), "SPI · CLK ch1 · MOSI ch2", "6 transfers of 6 bytes, mode 0", "[decoded]", "sp clk=ch1 mosi=ch2 mode=0", "!UART ");
Case("spi swapped", () => Lines(20e6, spi.Data, spi.Clock), "sp clk=ch2 mosi=ch1", "!UART ");

// the logic inputs: lines, not volts
Capture Logic(double rate, params Wire[] wires)
{
    var volts = wires.Select(w => new Real().Render(w, rate)).ToArray();
    var logic = new ushort[volts.Min(v => v.Length)];
    for (var i = 0; i < logic.Length; i++)
        for (var line = 0; line < volts.Length; line++)
            if (volts[line][i] > 1.5f)
                logic[i] |= (ushort)(1 << line);
    return new Capture { Rate = rate, Triggered = true, Logic = logic, LogicLines = 8 };
}
Case("logic i2c", () => Logic(2e6, scl, sda), "i2 scl=d0 sda=d1", "SDA of the same bus", "[decoded]", "still lines:");
Case("logic serial", () => Logic(1.8432e6, Serial(text, 115200)), "d0: UART 115.2kBd 8N1", "ua d0 baud=115200 fmt=8N1");
Case("logic spi", () =>
{
    var (clk, mosi, cs) = (new Wire(), new Wire(), new Wire());
    void Step(int c, int d, int s, double t) { clk.Hold(c * 3.3, t); mosi.Hold(d * 3.3, t); cs.Hold(s * 3.3, t); }
    Step(0, 0, 1, 5e-6);
    foreach (var word in new byte[][] { [0x9F, 0, 0, 0], [0x03, 0x12, 0x34, 0x56], [0x05, 0x81] })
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
    return Logic(20e6, clk, mosi, cs);
}, "sp clk=d0 mosi=d1 cs=d2 mode=0", "3 transfers of 10 bytes", "[decoded]");

// ------------------------------------------------------------------------------------------- noise, many times over

// in the process, by the same parts the command asks: no link, no bus, no serial line out of noise of any kind
if ("noise sweep".Contains(only, StringComparison.OrdinalIgnoreCase))
{
    var named = new List<string>();
    var tried = 0;
    for (var seed = 0; seed < 60; seed++)
    {
        var rate = new[] { 100e3, 1e6, 10e6, 100e6 }[seed % 4];
        var n = new[] { 1000, 20000, 200000 }[seed % 3];
        float[] Made() => (seed % 5) switch
        {
            0 => Of(rate, n / rate, _ => 0, 0.5),
            1 => Of(rate, n / rate, _ => 1.65 + (random.NextDouble() - 0.5) * 3.3),
            2 => Of(rate, n / rate, _ => random.Next(2) * 3.3, 0.05),
            3 => Of(rate, n / rate, t => t * (rate / 500) % 1 < 0.2 ? random.NextDouble() * 5 : 0, 0.05),
            _ => Of(rate, n / rate, _ => random.Next(30) == 0 ? 3.3 : 0, 0.1),
        };
        var c = Make.Of(rate, Made(), Made());
        tried++;
        foreach (var p in Probe.Protocols(c))
            named.Add($"seed {seed}: {p.Source} {p.Name} {p.Proof}");
        foreach (var bus in Detect.Buses(c))
            named.Add($"seed {seed}: bus {bus}");
        var told = c.Identify("ch1");
        if (told.Kind is "uart" or "midi" or "i2c" or "eth" or "ir" or "dshot" or "ws2812" or "1-wire" && told.Sure != "guess")
            named.Add($"seed {seed}: {told}");
    }
    foreach (var line in named.Take(20))
        Console.WriteLine("  named out of noise: " + line);
    Ok(named.Count == 0, $"{named.Count} names out of {tried} captures of noise");
}

// and out of what is periodic or random but no link: PWM of one and of changing duty, a clock in bursts, random widths
if ("pulse sweep".Contains(only, StringComparison.OrdinalIgnoreCase))
{
    var named = new List<string>();
    var tried = 0;
    void None(string what, float[] v, double rate)
    {
        tried++;
        var c = Make.Of(rate, v);
        foreach (var p in Probe.Protocols(c))
            named.Add($"{what}: {p.Name} {p.Proof}");
        var told = c.Identify("ch1");
        if (told.Kind is "uart" or "midi" or "i2c" or "eth" or "ir" or "dshot" or "ws2812" or "1-wire" && told.Sure != "guess")
            named.Add($"{what}: {told}");
    }
    foreach (var hz in new[] { 50.0, 400, 1000, 4800, 9600, 20e3, 31250, 115200, 250e3 })
        foreach (var per in new[] { 20.0, 97, 500 })
        {
            var rate = hz * per;
            foreach (var duty in new[] { 0.1, 0.25, 0.3, 0.5, 0.7, 0.9 })
                None($"pwm {hz} x{per} {duty}", Of(rate, 60 / hz, t => t * hz % 1 < duty ? 3.3 : 0, 0.02), rate);
            None($"pwm swept {hz} x{per}", Of(rate, 200 / hz, t => t * hz % 1 < 0.5 + 0.4 * Math.Sin(2 * Math.PI * t * hz / 37) ? 3.3 : 0, 0.02), rate);
            None($"pwm ramp {hz} x{per}", Of(rate, 200 / hz, t => t * hz % 1 < (t * hz / 63 % 1) * 0.8 + 0.1 ? 5 : 0, 0.02), rate);
            None($"clock bursts {hz} x{per}", Of(rate, 200 / hz, t => t * hz % 12 < 8 && t * hz % 1 < 0.5 ? 3.3 : 0, 0.02), rate);
        }
    for (var seed = 0; seed < 120; seed++)
    {
        var w = new Wire().Hold(0, 1e-4);
        var unit = new[] { 1e-6, 8.68e-6, 26e-6, 104e-6 }[seed % 4];
        for (var i = 0; i < 150; i++)
            w.Hold((i & 1) * 3.3, seed % 2 == 0 ? unit * (1 + random.Next(1 + seed % 7)) : unit * (0.5 + random.NextDouble() * 9));
        None($"random widths {seed}", real.Render(w.Hold(0, 1e-3), 16 / unit), 16 / unit);
    }
    foreach (var line in named.Take(20))
        Console.WriteLine("  named out of pulses: " + line);
    Console.WriteLine($"pulses that are no link: {named.Count} names in {tried} captures");
    Ok(named.Count == 0, $"{named.Count} names out of {tried} captures of pulses");
}

// ------------------------------------------------------------------------------------------- what must stay unnamed

Case("random pulses", () =>
{
    var w = new Wire().Hold(0, 1e-4);
    for (var i = 0; i < 100; i++)
        w.Hold(3.3, (5 + random.NextDouble() * 200) * 1e-6).Hold(0, (5 + random.NextDouble() * 200) * 1e-6);
    return Lines(1e6, w);
}, ["pulse train", "[unknown]", .. NoProtocol]);
Case("random units", () =>
{
    var w = new Wire().Hold(0, 1e-4);
    for (var i = 0; i < 400; i++)
        w.Hold((i & 1) * 3.3, (1 + random.Next(6)) * 10e-6);
    return Lines(2e6, w);
}, ["[unknown]", .. NoProtocol]);
Case("one width pulses", () =>
{
    var w = new Wire().Hold(3.3, 1e-3);
    for (var i = 0; i < 100; i++)
        w.Hold(0, 100e-6).Hold(3.3, (1 + random.Next(12)) * 100e-6);
    return Lines(200e3, w);
}, ["[unknown]", .. NoProtocol]);
Case("manchester", () =>
{
    var w = new Wire().Hold(0, 1e-3);
    for (var i = 0; i < 300; i++)
    {
        var b = random.Next(2);
        w.Hold(b * 3.3, 50e-6).Hold((1 - b) * 3.3, 50e-6);
    }
    return Lines(1e6, w.Hold(0, 1e-3));
}, NoProtocol);
Case("chirp", () => Make.Of(1e6, Of(1e6, 0.02, t => Math.Sin(2 * Math.PI * (500 + 50000 * t) * t))), ["without a steady period", "[unknown]", .. NoProtocol]);
Case("am", () => Make.Of(1e6, Of(1e6, 0.02, t => (1 + 0.5 * Math.Sin(2 * Math.PI * 200 * t)) * Math.Sin(2 * Math.PI * 10000 * t))), NoProtocol);
Case("rc charge", () => Make.Of(1e6, Of(1e6, 0.02, t => 3.3 * (t * 300 % 1 < 0.5 ? 1 - Math.Exp(-(t * 300 % 1) * 12) : Math.Exp(-(t * 300 % 1 - 0.5) * 12)), 0.01)), NoProtocol);
Case("half bridge", () => Make.Of(10e6, Of(10e6, 0.002, t => t * 100e3 % 1 < 0.3 ? 5 : 0, 0.02), Of(10e6, 0.002, t => t * 100e3 % 1 is > 0.35 and < 0.95 ? 5 : 0, 0.02)),
    ["PWM 100kHz", "!clock", "!MOSI", .. NoProtocol]);
Case("two squares", () => Make.Of(1e6, Of(1e6, 0.02, t => t * 1000 % 1 < 0.5 ? 3.3 : 0, 0.02), Of(1e6, 0.02, t => t * 1370 % 1 < 0.5 ? 3.3 : 0, 0.02)),
    ["square wave 1kHz", "square wave 1.37kHz", "!clock", .. NoProtocol]);
Case("square and dc", () => Make.Of(1e6, Of(1e6, 0.01, t => t * 1000 % 1 < 0.5 ? 3.3 : 0, 0.02), Of(1e6, 0.01, _ => 3.3, 0.02)), "ch1: a square wave 1kHz", "ch2: a supply or a steady level 3.30V");

// ------------------------------------------------------------------------------------------- the speed of a serial line

// every speed, content and count of samples in a bit: a wrong speed must never be told as decoded
if ("baud sweep".Contains(only, StringComparison.OrdinalIgnoreCase))
{
    (string Name, byte[] Bytes)[] contents =
    [
        ("text", text), ("binary", binary[..24]), ("00", Of8(0x00)), ("FF", Of8(0xFF)), ("0F", Of8(0x0F)), ("F0", Of8(0xF0)), ("33", Of8(0x33)),
        ("CC", Of8(0xCC)), ("55", Of8(0x55)), ("AA", Of8(0xAA)), ("01", Of8(0x01)), ("80", Of8(0x80)), ("3 bytes", [0x41, 0x42, 0x43]),
    ];
    static byte[] Of8(byte b) => [.. Enumerable.Repeat(b, 16)];
    var sweep = new Dictionary<string, int[]>(); // right decoded, right guess, wrong speed decoded, wrong speed guess, not a serial line
    var wrong = new List<string>();
    foreach (var baud in new[] { 1200.0, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400, 460800 })
        foreach (var per in new[] { 5.0, 8.3, 16, 50 })
            foreach (var gap in new[] { 0.0, 1.7 })
                foreach (var (name, bytes) in contents)
                {
                    var c = Lines(baud * per, Serial(bytes, baud, gap: gap));
                    var told = c.Identify("ch1");
                    var count = sweep.TryGetValue(name, out var have) ? have : sweep[name] = new int[5];
                    if (told.Kind is not ("uart" or "midi") || told.Baud is not { } got)
                        count[4]++;
                    else if (Math.Abs(got / baud - 1) < 0.04)
                        count[told.Sure == "decoded" ? 0 : 1]++;
                    else
                    {
                        count[told.Sure == "decoded" ? 2 : 3]++;
                        wrong.Add($"{name} {baud} x{per} gap {gap}: {got:0} [{told.Sure}]");
                    }
                }
    Console.WriteLine("speed of a serial line, cases by content: right decoded / right guess / WRONG decoded / wrong guess / not told as serial");
    foreach (var (name, n) in sweep)
        Console.WriteLine($"  {name,-8} {string.Join(" / ", n)}");
    foreach (var line in wrong.Take(40))
        Console.WriteLine("  wrong: " + line);
    // what a real line sends is told at its speed; contents of one repeated byte fit several speeds, and are counted above
    Ok(sweep["text"][0] >= 78 && sweep["binary"][0] >= 74, $"text and binary are not told as they are: {sweep["text"][0]}, {sweep["binary"][0]} of 80");
    Ok(sweep["text"][2] + sweep["binary"][2] == 0, "text or binary is told at a wrong speed as decoded");
}

try
{
    Directory.Delete(folder, true);
}
catch (IOException)
{
}
foreach (var f in failed)
    Console.WriteLine("FAILED: " + f);
Console.WriteLine(failed.Count == 0 ? $"ok: {checks} checks" : $"{failed.Count} of {checks} failed");
return failed.Count == 0 ? 0 : 1;
