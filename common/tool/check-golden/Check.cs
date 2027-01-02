#:property PublishAot=false
#:project ../AdHocScope.csproj
// The comparison with a known good sample ( gr gc gb gp, ../../csharp/Golden*.cs ) against signals with known answers:
// many good specimens with noise, tolerances and jitter must all be SAME, each kind of fault must be found, named and
// placed in time. No instrument and no gateway: dotnet run common/tool/check-golden/Check.cs
// With the bench of a repair ( a folder with sim.py ) as BENCH=<folder>, the same through a gateway and a virtual
// VDS3102 too, on the ports 8790..8792: the faults of its board and car against its sound specimens.

using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using AdHocScope;

var failed = new List<string>();
var passed = 0;
void Check(bool ok, string what)
{
    if (ok)
        passed++;
    else
        failed.Add(what);
}

var folder = Path.Combine(Path.GetTempPath(), "check-golden-" + Environment.ProcessId);
Directory.CreateDirectory(folder);
Environment.SetEnvironmentVariable("SCOPE_DATA", Path.Combine(folder, "captures"));
Environment.SetEnvironmentVariable("SCOPE_GOLDEN", null);

var none = typeof(Gated).Assembly.GetType("AdHocScope.NoInstrument") ?? throw new Exception("no NoInstrument");
Scope Offline() => (Scope)Activator.CreateInstance(none, new ScopeException("the check has no instrument"))!;

(int Code, string Text) Run(params string[] words)
{
    var console = Console.Out;
    var said = new StringWriter();
    Console.SetOut(said);
    try
    {
        return (Tool.Run(words, _ => Offline()), said.ToString().ReplaceLineEndings("\n"));
    }
    finally
    {
        Console.SetOut(console);
    }
}

// SEED=n draws other specimens: a threshold that holds by luck of the draw shows itself among a few dozen seeds
var seed = int.TryParse(Environment.GetEnvironmentVariable("SEED"), out var asked) ? asked : 5;
var random = new Random(seed);
var noisy = 0.8; // codes of noise a sample
double Jitter(double by) => (2 * random.NextDouble() - 1) * by;

// an 8 bit converter over a window, with a code or so of noise
float[] Taken(Func<double, double> signal, double rate, double seconds, double low, double high)
{
    var code = (high - low) / 256;
    var v = new float[(int)Math.Round(rate * seconds)];
    for (var i = 0; i < v.Length; i++)
        v[i] = (float)(Math.Clamp(Math.Round((signal(i / rate) - low) / code + Jitter(noisy)), 0, 255) * code + low);
    return v;
}

Capture Make(double rate, double seconds, params (Func<double, double> Signal, double Low, double High)[] inputs) => new()
{
    Rate = rate, Triggered = true,
    Channels = [.. inputs.Select((s, k) => new Channel($"ch{k + 1}", Taken(s.Signal, rate, seconds, s.Low, s.High), s.Low, s.High) { Ranged = true })],
};

var kept = 0;
string Kept(Capture c)
{
    var name = $"c{++kept}";
    using var scope = Offline();
    scope.Save(name, c);
    return name;
}

// ------------------------------------------------------------------------------------------- the signals

static double Square(double t, double hz, double duty, double high, double phase, double edge = 0)
{
    var f = (t * hz + phase) % 1.0;
    if (edge <= 0)
        return f < duty ? high : 0;
    var rise = edge * hz;
    return f < rise ? high * f / rise : f < duty ? high : f < duty + rise ? high * (1 - (f - duty) / rise) : 0;
}

// a good specimen: its level and beat a little off, it starts anywhere in its period
Capture Rail(double volts, Func<double, double>? added = null) =>
    Make(5e6, 0.02, (t => volts + (added?.Invoke(t) ?? 0), -0.5, 4.5));
Capture Clock(double hz, double duty, double high, double phase, double edge = 0, Func<double, bool>? silent = null) =>
    Make(5e6, 0.02, (t => silent?.Invoke(t) == true ? 0 : Square(t, hz, duty, high, phase, edge), -0.5, 4.5));

void Sample(string point, Func<Capture> good, int takes, params string[] more)
{
    for (var i = 0; i < takes; i++)
    {
        var (code, text) = Run(["gr", point, $"name={Kept(good())}", .. more]);
        Check(code == 0 && text.Contains($"recorded {point}"), $"gr {point}: {text}");
    }
}

string Compared(string point, Capture here)
{
    var (code, text) = Run("gc", point, $"name={Kept(here)}");
    Check(code is 0 or 2, $"gc {point}: {text}");
    Check((code == 0) == text.StartsWith("SAME", StringComparison.Ordinal), $"gc {point}: the exit code {code} and the verdict do not agree: {text}");
    return text;
}

void Same(string point, Func<Capture> specimen, int times)
{
    var wrong = 0;
    var told = "";
    for (var i = 0; i < times; i++)
    {
        var text = Compared(point, specimen());
        if (!text.StartsWith("SAME", StringComparison.Ordinal))
        {
            wrong++;
            told = text;
        }
    }
    Check(wrong == 0, $"{point}: {wrong} of {times} good specimens told as different, one: {told}");
}

void Found(string point, string fault, Capture here, params string[] words)
{
    var text = Compared(point, here);
    Check(text.StartsWith("DIFFERS", StringComparison.Ordinal) && words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)),
        $"{point}, {fault}: expected {string.Join(" + ", words)} in: {text}");
}

// ------------------------------------------------------------------------------------------- what goes on

Check(Run("gb", "BOARD-1").Code == 0, "gb BOARD-1");

Capture GoodRail() => Rail(3.31 + Jitter(0.02), t => 0.01 * Math.Sin(2 * Math.PI * 300e3 * t + Jitter(0.1)));
Sample("3V3", GoodRail, 3);
Same("3V3", GoodRail, 60);
Found("3V3", "level", Rail(2.4), "level", "good 3.", "here 2.");
Found("3V3", "dead", Rail(0.01), "no voltage");
Found("3V3", "oscillation", Rail(2.4, t => { var f = t * 17300 % 1; return 1.2 * (f < 0.7 ? f / 0.7 : (1 - f) / 0.3) - 0.6; }), "oscillation", "17.3");
Found("3V3", "ripple", Rail(3.31, t => 0.2 * Math.Sin(2 * Math.PI * 1e5 * t)), "0.4", "100kHz");
Found("3V3", "too high", Rail(5.0), "level", "here 4.4", "cut off");

Capture GoodClock() => Clock(25e3 * (1 + Jitter(0.003)), 0.5 + Jitter(0.005), 3.3 + Jitter(0.03), random.NextDouble());
Sample("CLK", GoodClock, 3);
Same("CLK", GoodClock, 60);
Found("CLK", "frequency", Clock(22e3, 0.5, 3.3, 0.2), "frequency", "22kHz");
Found("CLK", "duty", Clock(25e3, 0.3, 3.3, 0.4), "duty", "30%");
Found("CLK", "stopped", Rail(0.02), "no voltage");
Found("CLK", "stuck high", Rail(3.3), "no signal", "stands at 3.3");
Found("CLK", "weak", Clock(25e3, 0.5, 2.1, 0.1), "high level", "here 2.1");
Found("CLK", "missing pulses", Clock(25e3, 0.5, 3.3, 0.3, silent: t => t % 0.007 is > 0.003 and < 0.0034), "missing pulses", "first at");
Found("CLK", "slow edges", Clock(25e3, 0.5, 3.3, 0.6, edge: 4e-6), "slow rise");

// ------------------------------------------------------------------------------------------- a start

// ch2: the supply comes on; ch1: what follows it
Capture Start(double after, double volts = 3.3, double resetAfter = -1, bool never = false, double supply = 5.0)
{
    var begin = 0.02 + Jitter(0.004);
    double Ramp(double t, double from, double to) => t <= from ? 0 : Math.Min(1, (t - from) / 0.002) * to;
    return Make(100e3, 0.2, (t => never || resetAfter >= 0 && t > begin + resetAfter && t < begin + resetAfter + 0.004 ? 0 : Ramp(t, begin + after, volts), -0.5, 4.5),
        (t => Ramp(t, begin, supply), -1, 7));
}

Capture GoodStart() => Start(0.03 + Jitter(0.0008), 3.3 + Jitter(0.02));
Sample("VIO", GoodStart, 2, "start=ch2", "level=2");
Same("VIO", GoodStart, 40);
Found("VIO", "late", Start(0.09), "late", "goes high at 9", "parts from the good one at 3");
Found("VIO", "never", Start(0, never: true), "never goes high", "at 3");
Found("VIO", "restarts", Start(0.03, resetAfter: 0.09), "extra pulses", "at 89");
Found("VIO", "low", Start(0.03, 2.2), "here 2.2");
Found("VIO", "no supply", Start(0.03, supply: 0.0), "start never came");

// ------------------------------------------------------------------------------------------- a bus

// the bits of a classic CAN frame on a logic line, 1 recessive
static List<int> Frame(int id, byte[] data)
{
    static IEnumerable<int> Bits(int value, int count) => Enumerable.Range(0, count).Select(i => value >> (count - 1 - i) & 1);
    List<int> body = [0, .. Bits(id, 11), 0, 0, 0, .. Bits(data.Length, 4), .. data.SelectMany(b => Bits(b, 8))];
    var crc = 0;
    foreach (var b in body)
    {
        var top = b ^ (crc >> 14 & 1);
        crc = crc << 1 & 0x7FFF;
        if (top != 0)
            crc ^= 0x4599;
    }
    body.AddRange(Bits(crc, 15));
    var (stuffed, run, last) = (new List<int>(), 0, -1);
    foreach (var b in body)
    {
        stuffed.Add(b);
        run = b == last ? run + 1 : 1;
        last = b;
        if (run == 5)
        {
            stuffed.Add(1 - b);
            (last, run) = (1 - b, 1);
        }
    }
    return [.. stuffed, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1];
}

Capture Can(int second = 0x3A0, byte third = 0x3C, double pace = 0.002, double stops = 1)
{
    var sent = 0;
    var line = new List<(double At, List<int> Bits)>();
    for (var at = 0.0003 + Jitter(0.0002); at < 0.04; at += pace)
    {
        line.Add((at, sent % 2 == 0 ? Frame(0x0C0, [0x1A, 0xF8, third, (byte)random.Next(256)]) : Frame(second, [0x55, 0x00, 0x7B, 0x10])));
        sent++;
    }
    return Make(5e6, 0.04, (t =>
    {
        if (t >= stops * 0.04)
            return 3.3;
        foreach (var (at, bits) in line)
            if (t >= at && t < at + bits.Count / 500e3)
                return 3.3 * bits[(int)((t - at) * 500e3)];
        return 3.3;
    }, -0.5, 4.5));
}

Sample("CANRX", () => Can(), 3, "bus=ca", "baud=500k");
Same("CANRX", () => Can(), 15);
Found("CANRX", "a message missing", Can(second: 0x3A1), "id=3A0 missing", "3A1");
Found("CANRX", "a byte changed", Can(third: 0x00), "byte 3", "good always 3C, here 00");
Found("CANRX", "silent", Rail(3.3), "no signal");

// ------------------------------------------------------------------------------------------- the set, the picture

{
    Compared("3V3", Rail(2.4));
    Compared("VIO", Start(0.09));
    var (code, text) = Run("gb");
    Check(code == 2 && text.StartsWith("DIFFERS: set BOARD-1") && text.Contains("DIFFERS 3V3") && text.Contains("first divergence") && text.Contains("order after the start"), "gb: " + text);
    var (one, detail) = Run("gb", "3V3");
    Check(one == 2 && detail.Contains("good: 3.") && detail.Contains("DIFFERS"), "gb 3V3: " + detail);
    var (drawn, picture) = Run("gp", "3V3");
    var png = Path.Combine(folder, "captures", "gp-3V3.png");
    Check(drawn == 0 && File.Exists(png) && new FileInfo(png).Length > 1000, "gp: " + picture);
    var (unit, another) = Run("gb", "unit=pc2");
    Check(unit == 2 && another.Contains("NOT DONE") && another.Contains("not compared: ") && another.Contains("next: gc "), "gb unit=: " + another);
    var (refused, why) = Run("gc", "NOWHERE", $"name={Kept(GoodRail())}");
    Check(refused == 1 && why.Contains("no sample of NOWHERE") && why.Contains("3V3"), "gc of an unknown point: " + why);
    // a new record of a point moves the old one aside, deletes nothing
    var before = Directory.GetFiles(Path.Combine(folder, "captures", "golden", "BOARD-1"), "take*.smp", SearchOption.AllDirectories).Length;
    Sample("3V3", GoodRail, 1, "new=yes");
    Check(Directory.GetFiles(Path.Combine(folder, "captures", "golden", "BOARD-1"), "take*.smp", SearchOption.AllDirectories).Length == before + 1, "gr new=yes kept the old takes");
}

// ------------------------------------------------------------------------------------------- against itself and against subtle faults

// a verdict and what it was told with
string Verdict(string point, Capture here) => Compared(point, here);

var tried = 0;
var alarms = new List<string>();
void Good(string point, Func<Capture> specimen, int times)
{
    for (var i = 0; i < times; i++)
    {
        noisy = 0.5 + random.NextDouble();
        var text = Verdict(point, specimen());
        tried++;
        if (!text.StartsWith("SAME", StringComparison.Ordinal))
            alarms.Add(text);
    }
    noisy = 0.8;
}

var subtle = 0;
var caught = 0;
void Subtle(string point, string fault, Func<Capture> here, params string[] words)
{
    // several specimens of the same fault: each must be caught
    for (var i = 0; i < 5; i++)
    {
        var text = Verdict(point, here());
        subtle++;
        var ok = text.StartsWith("DIFFERS", StringComparison.Ordinal) && words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (ok)
            caught++;
        Check(ok, $"{point}, {fault}: expected {string.Join(" + ", words)} in: {text}");
        if (!ok)
            break;
    }
}

Check(Run("gb", "BOARD-2").Code == 0, "gb BOARD-2");

// a rail with the ripple of its converter
Capture Buck(double volts, double ripple = 0.03, double hz = 300e3) =>
    Make(50e6, 0.002, (t => volts + ripple / 2 * Math.Sin(2 * Math.PI * hz * t + 1), -0.5, 4.5));
Capture GoodBuck() => Buck(3.30 * (1 + Jitter(0.01)), 0.03 + Jitter(0.006), 300e3 * (1 + Jitter(0.02)));
Sample("VCORE", GoodBuck, 4);
Good("VCORE", GoodBuck, 100);
Subtle("VCORE", "4.5% low", () => Buck(3.30 * 0.955), "level", "here 3.1");
Subtle("VCORE", "100mV more ripple", () => Buck(3.30, 0.13), "ripple");

// a clock as the instrument takes it: many samples of an edge
Capture Edged(double edge = 1e-6, Func<double, bool>? silent = null, Func<double, bool>? flipped = null) =>
    Make(20e6, 0.01, (t =>
    {
        var v = silent?.Invoke(t) == true ? 0 : Square(t, 25e3, 0.5, 3.3, 0.13, edge);
        return flipped?.Invoke(t) == true ? 3.3 - v : v;
    }, -0.5, 4.5));
Sample("CLK2", () => Make(20e6, 0.01, (t => Square(t, 25e3 * (1 + Jitter(0.000001)), 0.5, 3.3, 0.4, 1e-6), -0.5, 4.5)), 3);
Good("CLK2", () => { var (hz, duty, high, phase, edge) = (25e3 * (1 + Jitter(0.003)), 0.5 + Jitter(0.005), 3.3 + Jitter(0.03), random.NextDouble(), 1e-6 * (1 + Jitter(0.15)));
    return Make(20e6, 0.01, (t => Square(t, hz, duty, high, phase, edge), -0.5, 4.5)); }, 100);
// one pulse of 250 is not there
Subtle("CLK2", "one missing pulse", () => { var at = 0.002 + 0.006 * random.NextDouble(); var period = Math.Floor(at * 25e3 + 0.13);
    return Edged(silent: t => Math.Floor(t * 25e3 + 0.13) == period); }, "missing pulses", "first at");
Subtle("CLK2", "one glitch", () => { var at = (50 + random.Next(150) - 0.13 + 0.72) / 25e3; return Edged(flipped: t => t > at && t < at + 0.4e-6); }, "a pulse of only");
Subtle("CLK2", "2x slower edges", () => Edged(2e-6), "slow rise");

// an enable that comes late, after its supply
Capture Enable(double after, double volts = 3.3)
{
    var begin = 0.02 + Jitter(0.004);
    double Ramp(double t, double from, double to) => t <= from ? 0 : Math.Min(1, (t - from) / 0.0005) * to;
    return Make(200e3, 0.1, (t => Ramp(t, begin + after, volts), -0.5, 4.5), (t => Ramp(t, begin, 5), -1, 7));
}
Sample("EN", () => Enable(0.012 + Jitter(0.0006), 3.3 + Jitter(0.02)), 3, "start=ch2", "level=2");
Good("EN", () => Enable(0.012 + Jitter(0.0006), 3.3 + Jitter(0.025)), 100);
Subtle("EN", "enable 4ms late", () => Enable(0.016), "late", "goes high at 16");

// a bus with messages whose bytes are constant, but once
Capture Bus2(int wrongAt = -1)
{
    var sent = 0;
    var line = new List<(double At, List<int> Bits)>();
    for (var at = 0.0003 + Jitter(0.0002); at < 0.04; at += 0.002)
    {
        line.Add((at, sent % 2 == 0 ? Frame(0x0C0, [0x1A, 0xF8, sent == wrongAt ? (byte)0x3D : (byte)0x3C, (byte)random.Next(256)]) : Frame(0x3A0, [0x55, 0x00, 0x7B, 0x10])));
        sent++;
    }
    return Make(5e6, 0.04, (t =>
    {
        foreach (var (at, bits) in line)
            if (t >= at && t < at + bits.Count / 500e3)
                return 3.3 * bits[(int)((t - at) * 500e3)];
        return 3.3;
    }, -0.5, 4.5));
}
Sample("CAN2", () => Bus2(), 3, "bus=ca", "baud=500k");
Good("CAN2", () => Bus2(), 20);
Subtle("CAN2", "one wrong byte, once", () => Bus2(2 * random.Next(1, 9)), "byte 3", "once", "3D");

// a toothed wheel, 60 less 2, at the speeds of an idle: compared in angle
Capture Wheel(double rpm, int without = -1, double phase = -1)
{
    var from = phase < 0 ? random.NextDouble() : phase;
    return Make(500e3, 0.3, (t =>
    {
        var turn = t * rpm / 60 + from;
        var tooth = turn % 1 * 60;
        var n = (int)tooth;
        return n >= 58 || n == without ? 0 : tooth - n < 0.5 ? 5 : 0;
    }, -1, 7));
}
Sample("CKP", () => Wheel(850 * (1 + Jitter(0.01))), 3);
Good("CKP", () => Wheel(780 + 150 * random.NextDouble()), 40);
Subtle("CKP", "one tooth gone", () => Wheel(850, without: 17), "pulses missing at", "°");
Subtle("CKP", "drops out", () => { var c = Wheel(850); var v = c.Channels[0].Volts.ToArray(); for (var k = 0; k < 2; k++) { var at = (int)(v.Length * (0.2 + 0.35 * k + 0.1 * random.NextDouble())); Array.Fill(v, 0f, at, v.Length / 40); }
    c.Channels = [c.Channels[0] with { Volts = v }]; return c; }, "pulses missing at", "of the cycle");

// a wire that breaks while the harness is moved: silences of 15..75ms, up to a whole turn each, several in the take
Capture Broken(double rpm)
{
    var from = random.NextDouble();
    var lost = Enumerable.Range(0, 5).Select(k => (At: 0.4 * k + 0.3 * random.NextDouble(), Long: 0.015 + 0.06 * random.NextDouble())).ToArray();
    return Make(500e3, 2, (t =>
    {
        var tooth = (t * rpm / 60 + from) % 1 * 60;
        return lost.Any(x => t >= x.At && t < x.At + x.Long) || tooth >= 58 || tooth - (int)tooth < 0.5 ? 5 : 0;
    }, -1, 7));
}
Capture Turning(double rpm)
{
    var from = random.NextDouble();
    return Make(500e3, 2, (t => (t * rpm / 60 + from) % 1 * 60 is var tooth && (tooth >= 58 || tooth - (int)tooth < 0.5) ? 5 : 0, -1, 7));
}
Sample("CRANK", () => Turning(830 * (1 + Jitter(0.01))), 3);
Good("CRANK", () => Turning(750 + 500 * random.NextDouble()), 20);
foreach (var rpm in new[] { 830, 1200 })
    for (var i = 0; i < 20; i++)
    {
        var (code, text) = Run("gc", "CRANK", "name=" + Kept(Broken(rpm)));
        var speed = text.Split('\n').FirstOrDefault(x => x.StartsWith("speed ", StringComparison.Ordinal))?.Split(' ')[1].Split('|')[1];
        Check(code == 2 && text.Contains("DIFFERS CRANK") && text.Contains("pulses missing at") && int.TryParse(speed, out var told) && Math.Abs(told - rpm) <= 0.03 * rpm,
            $"CRANK, a wire that breaks at {rpm}: exit {code}\n{text}");
    }
// data on a line with no decoder named: what it says differs every time, the board is the same
Capture Data()
{
    var bytes = Enumerable.Range(0, 400).Select(_ => random.Next(256)).ToArray();
    var from = random.NextDouble() / 1000;
    return Make(2e6, 0.02, (t =>
    {
        var bit = (int)((t + from) * 115200);
        var (at, n) = (bit / 10, bit % 10);
        return 3.3 * (n == 0 ? 0 : n == 9 ? 1 : bytes[at % 400] >> (n - 1) & 1);
    }, -0.5, 4.5));
}
Sample("TXD", Data, 4);
Good("TXD", Data, 60);
Subtle("TXD", "a weak driver", () => { var c = Data(); c.Channels = [c.Channels[0] with { Volts = [.. c.Channels[0].Volts.Select(x => x * 0.6f)] }]; return c; }, "level");

// a cam against its crank: two revolutions make its pattern, at any speed
Capture Cam(double rpm, double shift = 0, bool lost = false)
{
    var from = 2 * random.NextDouble();
    bool Lobe(double t)
    {
        var turn = t * rpm / 60 + from - shift / 360;
        var (rev, at) = ((int)turn % 2, turn % 1);
        return rev == 0 ? at is > 0.10 and < 0.20 || !lost && at is > 0.55 and < 0.60 : at is > 0.30 and < 0.40;
    }
    return Make(200e3, 0.6, (t => Lobe(t) ? 5 : 0, -1, 7), (t =>
    {
        var tooth = (t * rpm / 60 + from) % 1 * 60;
        return (int)tooth >= 58 ? 0 : tooth - (int)tooth < 0.5 ? 5 : 0;
    }, -1, 7));
}
Sample("CMP", () => Cam(850), 3, "sync=ch2");
Good("CMP", () => Cam(780 + 150 * random.NextDouble()), 40);
Subtle("CMP", "cam belt a tooth late", () => Cam(850, shift: 20), "later than their place");
Subtle("CMP", "a lobe gone", () => Cam(850, lost: true), "pulses missing at", "cycles");
Subtle("CMP", "5 degrees late", () => Cam(850, shift: 5), "later than their place");

// an inductive sensor: its amplitude follows the speed; one bent tooth is weak
Capture Vr(double rpm, int weak = -1)
{
    var from = random.NextDouble();
    return Make(200e3, 0.4, (t =>
    {
        var tooth = (t * rpm / 60 + from) % 1 * 60;
        var n = (int)tooth;
        return n >= 58 ? 0 : (n == weak ? 0.3 : 1) * rpm / 200 * Math.Sin(2 * Math.PI * (tooth - n));
    }, -10, 10));
}
Sample("VR", () => Vr(850), 3);
Good("VR", () => Vr(700 + 500 * random.NextDouble()), 30);
Subtle("VR", "a weak tooth", () => Vr(850, weak: 25), "of the cycle");

Check(alarms.Count == 0, $"{alarms.Count} false differences of {tried} good specimens, one: {alarms.FirstOrDefault()}");
Console.WriteLine($"good against good: {tried} specimens, {alarms.Count} told as different or inconclusive; subtle faults: {caught} of {subtle} found and named");

// ------------------------------------------------------------------------------------------- what the takes can not tell

void Unsure(string point, string why, Capture here, params string[] words)
{
    var text = Compared(point, here);
    Check(text.StartsWith("INCONCLUSIVE", StringComparison.Ordinal) && words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)),
        $"{point}, {why}: expected INCONCLUSIVE with {string.Join(" + ", words)} in: {text}");
}
Unsure("VCORE", "the probe at x10", Make(50e6, 0.002, (t => 0.33, -0.5, 4.5)), "x1/x10", "switch=ok");
Unsure("VCORE", "mains hum", Make(50e6, 0.02, (t => 1.2 * Math.Sin(2 * Math.PI * 50 * t), -2, 4.5)), "mains hum", "ground");
Sample("ONE", GoodBuck, 1);
Unsure("ONE", "one take", GoodBuck(), "one good take", "gr ONE");
Sample("NONE", () => Rail(0.01), 3);
Unsure("NONE", "nothing on either", Rail(0.01), "nothing");
Sample("COARSE", () => Make(5e6, 0.02, (t => 0.9 + Jitter(0.003), -20, 20)), 3);
Unsure("COARSE", "a window too wide for it", Make(5e6, 0.02, (t => 0.9, -20, 20)), "too coarse", "v=");
Sample("CUT", () => Rail(5.0), 3);
Unsure("CUT", "cut off in the sample", Rail(5.0), "cut off");
Sample("SLOW", () => Make(100e3, 0.02, (t => Square(t, 80, 0.5, 3.3, 0.1), -0.5, 4.5)), 3);
Unsure("SLOW", "two edges in the record", Make(100e3, 0.02, (t => Square(t, 80, 0.5, 3.3, 0.1), -0.5, 4.5)), "too short", "len=");

// ------------------------------------------------------------------------------------------- an instrument, the two inputs, the library

{
    Environment.SetEnvironmentVariable("SCOPE_DATA", Path.Combine(folder, "twin"));
    var inputs = new[] { "ch1", "ch2" };
    var (one, two) = ((Func<double, double>)(_ => 0), (Func<double, double>)(_ => 0));
    Scope Instrument() => new Twin(() => (one, two), inputs, random);
    (int Code, string Text) On(params string[] words)
    {
        var (console, errors) = (Console.Out, Console.Error);
        var said = new StringWriter();
        Console.SetOut(said);
        Console.SetError(TextWriter.Null);
        try
        {
            return (Tool.Run(words, _ => Instrument()), said.ToString().ReplaceLineEndings("\n"));
        }
        finally
        {
            Console.SetOut(console);
            Console.SetError(errors);
        }
    }
    void Told(string[] words, int code, string[] with, string[]? without = null)
    {
        var (got, text) = On(words);
        Check(got == code && with.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)) && (without == null || without.All(w => !text.Contains(w, StringComparison.OrdinalIgnoreCase))),
            $"{string.Join(' ', words)}: exit {got}, expected {code} with {string.Join(" + ", with)}{(without == null ? "" : " without " + string.Join(" + ", without))}:\n{text}");
    }
    Func<double, double> Regulator(double volts, double ripple) => t => volts + ripple / 2 * Math.Sin(2 * Math.PI * 300e3 * t);

    Told(["gb", "BOARD-3"], 0, ["BOARD-3"]);
    one = Regulator(3.30, 0.03);
    two = Regulator(12.0, 0.08);
    // two probes: nothing is measured before the person was told that their ground clips are one
    Told(["gr", "U1.OUT", "ch2=ATX.12"], 1, ["grounds=ok", "nothing is measured yet", "ground clips", "tell the person"], ["recorded"]);
    Told(["gr", "U1.OUT", "ch2=ATX.12", "grounds=ok"], 0, ["recorded U1.OUT", "recorded ATX.12", "3 takes", "ripple"], ["tell the person"]);
    Check(File.Exists(Path.Combine(folder, "twin", "golden", "BOARD-3", "points", "U1.OUT", "take001.ac.smp")), "gr of a rail takes its ripple AC coupled");
    Told(["gc", "U1.OUT", "ch2=ATX.12"], 0, ["SAME U1.OUT", "SAME ATX.12", "AC coupled"], ["tell the person"]);
    one = Regulator(3.30, 0.14);
    Told(["gc", "U1.OUT", "ch2=ATX.12"], 2, ["DIFFERS U1.OUT", "ripple", "SAME ATX.12"]);

    // a signal the window cuts is no good sample
    one = _ => 10_000;
    Told(["gr", "HIGH", "fit=no"], 1, ["cut off", "nothing is kept"]);
    // a ground point is flat when good: it has a sample too, and a ground that has risen differs
    one = _ => 0.002;
    Told(["gr", "U1.GND"], 0, ["recorded U1.GND"], ["nothing on"]);
    Told(["gc", "U1.GND"], 0, ["SAME U1.GND"]);
    one = _ => 0.4;
    Told(["gc", "U1.GND"], 2, ["DIFFERS U1.GND"]);

    // both boards at once: the good one on ch1
    one = Regulator(3.30, 0.03);
    two = Regulator(3.30, 0.03);
    Told(["gc", "U7", "live"], 1, ["grounds=ok", "tell the person", "ground clips", "mains"]);
    Told(["gc", "U7", "live", "grounds=ok"], 0, ["SAME U7", "kept as the sample of U7", "capture gc-U7", "difference CH2-CH1 within"], ["tell the person"]);
    two = Regulator(3.05, 0.03);
    Told(["gc", "U7", "live", "grounds=ok"], 2, ["DIFFERS U7", "level", "here 3.0", "CH2-CH1 reaches -"]);
    Told(["gc", "U7"], 0, ["SAME U7"]); // the live takes of ch1 serve as its sample, on one probe
    // a dip the other does not have
    two = t => t is > 0.0004 and < 0.00042 ? 1.0 : 3.30;
    Told(["gc", "U7", "live", "grounds=ok", "len=2ms"], 2, ["DIFFERS U7", "CH2-CH1", "400"]);
    Told(["gc", "U8", "live=ch2", "grounds=ok"], 2, ["DIFFERS U8", "vs CH2"]);
    // each board on its own clock: the properties are compared, the difference of the two is not
    one = t => Square(t, 25_000, 0.5, 3.3, 0.1);
    two = t => Square(t, 25_030, 0.5, 3.3, 0.7);
    Told(["gc", "XTAL", "live", "grounds=ok"], 0, ["SAME XTAL", "not in step"]);
    two = t => Square(t, 24_000, 0.5, 3.3, 0.7);
    Told(["gc", "XTAL2", "live", "grounds=ok"], 2, ["DIFFERS XTAL2", "frequency"]);

    // an instrument with one input has no live comparison and no second point
    inputs = ["ch1"];
    Told(["gc", "U7", "live", "grounds=ok"], 1, ["one input", "gr U7"]);
    Told(["gr", "A1", "start=ch2"], 1, ["one input"]);
    Told(["gr", "A1"], 0, ["recorded A1"], ["tell the person"]);
    inputs = ["ch1", "ch2"];

    // the set as a file, on another computer
    var file = Path.Combine(folder, "set.zip");
    Told(["gb", "export=" + file], 0, ["set BOARD-3", "gb import=set.zip"]);
    Environment.SetEnvironmentVariable("SCOPE_DATA", Path.Combine(folder, "other"));
    Told(["gb", "import=" + file], 0, ["set BOARD-3", "points taken in", "U1.OUT"]);
    Told(["gb", "import=" + file], 0, ["0 points taken in", "yours stay"]);
    one = Regulator(3.30, 0.03);
    two = Regulator(12.0, 0.08);
    Told(["gc", "U1.OUT", "ch2=ATX.12", "grounds=ok"], 0, ["SAME U1.OUT", "SAME ATX.12"]);
    Environment.SetEnvironmentVariable("SCOPE_DATA", Path.Combine(folder, "captures"));
}

// ------------------------------------------------------------------------------------------- the bench

if (Environment.GetEnvironmentVariable("BENCH") is { Length: > 0 } bench)
    Bench(bench);
else
    Console.WriteLine("( the bench is not run: BENCH=<folder with sim.py> runs it )");

Console.WriteLine(failed.Count == 0 ? $"OK: {passed} checks" : $"FAILED {failed.Count} of {failed.Count + passed}:\n" + string.Join('\n', failed));
return failed.Count == 0 ? 0 : 1;

void Bench(string bench)
{
    var tool = typeof(Gated).Assembly.Location;
    var work = Path.Combine(folder, "bench");
    Directory.CreateDirectory(work);
    Process Start(string file, params string[] arguments)
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = work, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments)
            info.ArgumentList.Add(a);
        info.Environment["PYTHONDONTWRITEBYTECODE"] = "1";
        info.Environment.Remove("SCOPE_DATA");
        return Process.Start(info)!;
    }
    void Drained(Process p)
    {
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
    }
    bool Listening(int port)
    {
        for (var i = 0; i < 100; i++, Thread.Sleep(100))
            try
            {
                using var probe = new TcpClient("127.0.0.1", port);
                return true;
            }
            catch (SocketException)
            {
            }
        return false;
    }

    var sim = Start("python", Path.Combine(bench, "sim.py"), "port=8790", "control=8791");
    Drained(sim);
    Process? gateway = null;
    try
    {
        Check(Listening(8791), "the bench did not start");
        gateway = Start("dotnet", tool, "gw", "port=8792", "device=127.0.0.1:8790");
        Drained(gateway);
        Check(Listening(8792), "the gateway did not start");
        Thread.Sleep(1500);

        void Hands(string json)
        {
            using var socket = new TcpClient("127.0.0.1", 8791);
            var stream = socket.GetStream();
            stream.Write(Encoding.UTF8.GetBytes("{" + json.Replace('\'', '"') + "}\n"));
            new StreamReader(stream).ReadLine();
        }
        // press: the button is pressed once the program says the trigger is armed
        (int Code, string Text) Command(string line, Action? press = null)
        {
            var p = Start("dotnet", [tool, .. line.Split(' '), "gateway=127.0.0.1:8792"]);
            var output = p.StandardOutput.ReadToEndAsync();
            var errors = new StringBuilder();
            var pressed = false;
            p.ErrorDataReceived += (_, e) =>
            {
                errors.AppendLine(e.Data);
                if (!pressed && press != null && e.Data?.Contains("armed on") == true)
                {
                    pressed = true;
                    press();
                }
            };
            p.BeginErrorReadLine();
            // the progress is told only of what lasts: where the start is waited for that is soon
            if (!p.WaitForExit(180_000))
            {
                p.Kill(true);
                return (-1, "did not end: " + errors);
            }
            p.WaitForExit();
            return (p.ExitCode, output.Result.ReplaceLineEndings("\n") + errors);
        }
        void Expect(string line, int code, string[] words, Action? press = null)
        {
            var (got, text) = Command(line, press);
            Check(got == code && words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)), $"{line}: exit {got}, expected {code} with {string.Join(" + ", words)}:\n{text}");
        }
        void Board(string unit, string ch1, string ch2, bool on)
        {
            Hands($"'do':'unit','name':'{unit}'");
            Hands("'do':'psu','on':true");
            if (on)
            {
                Hands("'do':'press'"); // a sound board starts, the faulty one does not
                Hands("'do':'jumper','on':true");
            }
            Hands($"'do':'probe','ch1':'{ch1}','ch2':'{ch2}','gnd':'GND1'");
        }

        Expect("gb MB", 0, ["set MB"]);
        // the standby supply: C41 of the faulty one
        Board("ref", "U6.OUT", "ATX.9", on: false);
        Expect("gr U6.OUT ch2=ATX.9 grounds=ok", 0, ["recorded U6.OUT", "recorded ATX.9"]);
        for (var i = 0; i < 4; i++)
            Expect("gc U6.OUT ch2=ATX.9", 0, ["SAME U6.OUT", "SAME ATX.9"]);
        Board("ref2", "U6.OUT", "ATX.9", on: false);
        Expect("gc U6.OUT ch2=ATX.9", 0, ["SAME U6.OUT", "SAME ATX.9"]);
        Board("faulty", "U6.OUT", "ATX.9", on: false);
        Expect("gc U6.OUT ch2=ATX.9 unit=pc grounds=ok", 2, ["DIFFERS U6.OUT", "level", "oscillation", "17.3kHz", "SAME ATX.9"]);
        // the processor's converter, the supply forced on: phase 2 of the faulty one
        Board("ref", "TP2", "L2.sw", on: true);
        Expect("gr TP2 ch2=L2.sw grounds=ok", 0, ["recorded TP2", "recorded L2.sw"]);
        Board("ref2", "TP2", "L2.sw", on: true);
        Expect("gc TP2 ch2=L2.sw", 0, ["SAME TP2", "SAME L2.sw"]);
        Board("faulty", "TP2", "L2.sw", on: true);
        Expect("gc TP2 ch2=L2.sw unit=pc grounds=ok", 2, ["DIFFERS TP2", "ripple", "DIFFERS L2.sw", "no voltage"]);
        // the power button: PS_ON# of the faulty one stays high
        Action Press() => () =>
        {
            Thread.Sleep(500);
            Hands("'do':'press'");
        };
        Board("ref", "ATX.16", "FPANEL.6", on: false);
        Expect("gr ATX.16 ch2=FPANEL.6 start=ch2 len=1s v=5 v2=3.3 grounds=ok", 0, ["recorded ATX.16", "low at 30ms", "one take tells no spread"], Press());
        Board("ref2", "ATX.16", "FPANEL.6", on: false);
        Expect("gc ATX.16 ch2=FPANEL.6", 2, ["INCONCLUSIVE ATX.16", "one good take"], Press());
        Board("ref2", "ATX.16", "FPANEL.6", on: false);
        Expect("gr ATX.16 ch2=FPANEL.6 grounds=ok", 0, ["recorded ATX.16", "2 takes"], Press());
        Board("ref", "ATX.16", "FPANEL.6", on: false);
        Expect("gc ATX.16 ch2=FPANEL.6", 0, ["SAME ATX.16", "SAME FPANEL.6"], Press());
        Board("faulty", "ATX.16", "FPANEL.6", on: false);
        Expect("gc ATX.16 ch2=FPANEL.6 unit=pc grounds=ok", 2, ["DIFFERS ATX.16", "never goes low", "toggles by itself"], Press());
        Expect("gb unit=pc", 2, ["DIFFERS U6.OUT", "DIFFERS TP2", "DIFFERS L2.sw", "DIFFERS ATX.16", "first divergence"]);
        Expect("gp U6.OUT", 0, ["gp-U6.OUT.png"]);
        // two inputs at once, through the driver: the same point on both, then another point as the one under test
        Board("ref", "U6.OUT", "U6.OUT", on: false);
        Expect("gc LIVE live", 1, ["grounds=ok", "tell the person"]);
        Expect("gc LIVE live grounds=ok", 0, ["SAME LIVE", "difference CH2-CH1 within"]);
        Board("ref", "U6.OUT", "ATX.9", on: false);
        Expect("gc LIVE2 live grounds=ok", 2, ["DIFFERS LIVE2", "level"]);

        // the car: the crank wire drops out, a diode of the alternator is open
        void Car(string unit, string ch1, string ch2)
        {
            Hands($"'do':'unit','name':'{unit}'");
            Hands("'do':'engine','state':'idle'");
            Hands($"'do':'probe','ch1':'{ch1}','ch2':'{ch2}','gnd':'BAT-'");
        }
        Expect("gb CAR", 0, ["set CAR"]);
        Car("ref", "ECU.23", "BAT+");
        Expect("gr ECU.23 ch2=BAT+ len=2s grounds=ok", 0, ["recorded ECU.23", "recorded BAT+"]);
        Car("ref2", "ECU.23", "BAT+");
        for (var i = 0; i < 3; i++)
            Expect("gc ECU.23 ch2=BAT+", 0, ["SAME ECU.23", "SAME BAT+"]);
        Car("faulty", "ECU.23", "BAT+");
        Hands("'do':'wiggle','on':true");
        Expect("gc ECU.23 ch2=BAT+ unit=vin grounds=ok", 2, ["DIFFERS ECU.23", "missing", "first at", "DIFFERS BAT+", "ripple"]);
        Expect("gp ECU.23", 0, ["gp-ECU.23.png"]);
    }
    finally
    {
        foreach (var p in new[] { gateway, sim })
            if (p is { HasExited: false })
                p.Kill(true);
    }
}

/// <summary>An instrument of two inputs ( or one ) with windows and AC coupling, its signals given from outside.</summary>
sealed class Twin(Func<(Func<double, double> One, Func<double, double> Two)> signals, string[] inputs, Random random) : Scope
{
    double range1 = 10, range2 = 10, span = 0.02;
    bool ac1, ac2;
    public override Limits Limits => new() { MaxRate = 50e6, MaxLength = 200_000 };
    public override Profile Profile => new() { Instrument = "a twin", Inputs = inputs, Couplings = ["dc", "ac"], MaxRate = 50e6, MaxLength = 200_000, Ranges = true, VoltsDivisions = 8 };
    public override IReadOnlyList<string>? Snapshot() => null;
    public override string Info() => "a twin";
    public override string State() => "";
    protected override void Apply(Setup setup)
    {
        range1 = setup.Range1 ?? range1;
        range2 = setup.Range2 ?? range2;
        span = setup.Span ?? span;
        ac1 = setup.Coupling1 is { } a ? a == "ac" : ac1;
        ac2 = setup.Coupling2 is { } b ? b == "ac" : ac2;
    }
    protected override Capture? Take(double waitSeconds) => Force();
    protected override Capture Force()
    {
        var rate = Math.Min(50e6, 200_000 / span);
        var count = (int)Math.Round(rate * span);
        var (one, two) = signals();
        Channel Input(string name, Func<double, double> signal, double range, bool ac)
        {
            var mean = 0.0;
            for (var i = 0; ac && i < count; i++)
                mean += signal(i / rate) / count;
            var (low, code) = (-range / 2, range / 256);
            var v = new float[count];
            for (var i = 0; i < count; i++)
                v[i] = (float)(Math.Clamp(Math.Round((signal(i / rate) - mean - low) / code + (2 * random.NextDouble() - 1) * 0.8), 0, 255) * code + low);
            return new Channel(name, v, low, -low) { Ranged = true };
        }
        var c = new Capture { Rate = rate, Triggered = true };
        c.Channels = inputs.Length > 1 ? [Input("ch1", one, range1, ac1), Input("ch2", two, range2, ac2)] : [Input("ch1", one, range1, ac1)];
        return c;
    }
    protected override void Write(Stream to, Capture capture) => to.WriteByte(1);
    protected override Capture Read(Stream from) => Force();
    public override void Dispose() { }
}
