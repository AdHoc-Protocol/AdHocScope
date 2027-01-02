#:property PublishAot=false
#:project ../AdHocScope.csproj
// Signal processing and analysis against signals with known answers: the filters and math of the source expressions,
// mx and long records, the hunt for rare faults, power, and the car analyses ( crank, cam, injector, ignition, actuator,
// alternator, cranking, sensor, oxygen sensor ). No instrument and no gateway: dotnet run common/tool/check-dsp/Check.cs

using System.Diagnostics;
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
void Near(double got, double want, double tolerance, string what) => Check(Math.Abs(got - want) <= tolerance, $"{what}: {got:0.####}, expected {want:0.####} +-{tolerance}");

var random = new Random(11); // the same signals on every run
// what the analyses remember of a job goes to a folder of this run, not to captures/ of wherever this is started
Environment.SetEnvironmentVariable("SCOPE_DATA", Path.Combine(Path.GetTempPath(), "check-dsp-facts-" + Environment.ProcessId));
double Noise(double volts) => (random.NextDouble() - 0.5) * volts;

Capture Make(double rate, double seconds, params Func<double, double>[] channels) => new()
{
    Rate = rate, Triggered = true,
    Channels = [.. channels.Select((f, k) =>
    {
        var v = new float[(int)Math.Round(rate * seconds)];
        for (var i = 0; i < v.Length; i++)
            v[i] = (float)f(i / rate);
        return new Channel($"ch{k + 1}", v, -1e9, 1e9);
    })],
};

// ------------------------------------------------------------------------------------------- filters and math

{
    var noisy = new float[5000];
    for (var i = 0; i < noisy.Length; i++)
        noisy[i] = (float)(random.Next(40) / 10.0);
    foreach (var half in new[] { 1, 4, 25 })
    {
        var fast = SampleFilters.Median(noisy, half);
        var same = Enumerable.Range(0, noisy.Length).All(i =>
        {
            var w = Enumerable.Range(i - half, 2 * half + 1).Select(k => noisy[Math.Clamp(k, 0, noisy.Length - 1)]).Order().ToArray();
            return fast[i] == w[half];
        });
        Check(same, $"running median of half {half} differs from the sorted window");
    }
    foreach (var width in new[] { 1, 2, 7, 100 })
    {
        var high = SampleFilters.Extreme(noisy, width, true);
        var low = SampleFilters.Extreme(noisy, width, false);
        var same = Enumerable.Range(0, noisy.Length).All(i =>
        {
            var w = Enumerable.Range(i - width / 2, width).Where(k => k >= 0 && k < noisy.Length).Select(k => noisy[k]).ToArray();
            return high[i] == w.Max() && low[i] == w.Min();
        });
        Check(same, $"sliding max/min of width {width}");
    }

    double Tone(float[] v, double rate, double hz) => Measure.Tone(v.AsSpan(v.Length / 10, v.Length * 8 / 10), rate, hz).Volts;
    var two = Make(1e6, 0.1, t => Math.Sin(2 * Math.PI * 1000 * t) + Math.Sin(2 * Math.PI * 50_000 * t));
    Near(Tone(two["ch1/lp:5k"], 1e6, 1000), 1, 0.01, "lp keeps 1k");
    Near(Tone(two["ch1/lp:5k"], 1e6, 50_000), 0, 0.01, "lp stops 50k");
    Near(Tone(two["ch1/hp:10k"], 1e6, 50_000), 1, 0.01, "hp keeps 50k");
    Near(Tone(two["ch1/bs:40k:62k"], 1e6, 50_000), 0, 0.05, "bs stops its middle");
    Near(Tone(two["ch1/bs:40k:62k"], 1e6, 1000), 1, 0.01, "bs keeps the rest");
    var hum = Make(10_000, 0.4, t => 2 + Math.Sin(2 * Math.PI * 50 * t) + 0.3 * Math.Sin(2 * Math.PI * 150 * t));
    var clean = hum["ch1/mains:50"];
    Near(clean.Skip(1000).Take(2000).Max() - clean.Skip(1000).Take(2000).Min(), 0, 0.08, "mains notch removes the hum and its third harmonic");
    Near(clean.Average(), 2, 0.02, "mains notch keeps the level");

    var pair = Make(1e5, 0.01, t => 3 + Math.Sin(2 * Math.PI * 1000 * t), t => 2);
    Near(pair["ch1-ch2"].Max(), 2, 0.001, "ch1-ch2");
    Near(pair["ch1*ch2"].Max(), 8, 0.001, "ch1*ch2");
    Near(pair["ch1/minus:ch2"].Max(), 2, 0.001, "stage minus");
    Near(pair["ch1/over:ch2"].Max(), 2, 0.001, "stage over");
    Near(pair["ch1/lp:5k/plus:ch2"].Average(), 5, 0.01, "a filtered source plus another");

    // a sine 1 kHz of 1 V: the derivative peaks at 2 pi f, the integral swings 2 / ( 2 pi f )
    var sine = Make(1e6, 0.01, t => Math.Sin(2 * Math.PI * 1000 * t));
    Near(sine["ch1/diff"].Max(), 2 * Math.PI * 1000, 1, "diff");
    Near(sine["ch1/int"].Max() - sine["ch1/int"].Min(), 2 / (2 * Math.PI * 1000), 1e-6, "int");

    // mx: a capture of expressions, at another rate, a piece of it
    var made = pair.Derive(["ch1-ch2", "ch1/lp:5k"], out _, rate: 1e4, from: 100, to: 900);
    Check(made.Channels.Count == 2 && made.Count == 80 && made.Rate == 1e4, $"mx: {made.Channels.Count} channels, {made.Count} samples at {made.Rate}");
    Near(made.Ch1.Average(), 1, 0.02, "mx ch1-ch2 resampled");
}

// ------------------------------------------------------------------------------------------- long records

{
    // the spectrum takes the whole record, not its first 16384 samples
    var slow = Make(1e6, 1, t => Math.Sin(2 * Math.PI * 50 * t) + 0.1 * Math.Sin(2 * Math.PI * 150 * t));
    var s = slow.Spectrum("ch1");
    Near(s.F0?.Hz ?? 0, 50, 0.3, "spectrum of 1M samples: fundamental");
    Near(s.F0?.Volts ?? 0, 1, 0.03, "spectrum of 1M samples: amplitude");
    Near(s.ThdPercent ?? 0, 10, 1, "spectrum of 1M samples: THD");
    var square = Make(100e6, 0.1, t => Math.Sin(2 * Math.PI * 1000 * t) > 0 ? 3 : 0);
    Near(square.Spectrum("ch1").F0?.Hz ?? 0, 1000, 5, "spectrum of 10M samples");
    var fast = Make(100e6, 0.05, t => Math.Sin(2 * Math.PI * 7e6 * t));
    Near(fast.Spectrum("ch1").F0?.Hz ?? 0, 7e6, 2e4, "spectrum: a line too fast for the means");

    var watch = Stopwatch.StartNew();
    _ = square["ch1/med:101"];
    Check(watch.ElapsedMilliseconds < 8000, $"median of 101 over 10M takes {watch.ElapsedMilliseconds} ms");
}

// ------------------------------------------------------------------------------------------- the crankshaft

// the angle of the crankshaft, degrees, at a time: 1000 rpm with the speed swinging 4 % twice a turn
double Angle(double t, double rpm) => 6 * rpm * t + 4.6 * Math.Sin(2 * Math.PI * 2 * rpm / 60 * t);

// a VR sensor on a wheel of `teeth` places, `missing` left out before tooth 1: a sine a tooth, falling through zero at the
// middle of each tooth; no swing where teeth are missing. damaged: a tooth that comes late by so much of a pitch
double Wheel(double degrees, int teeth, int missing, int damaged = -1, double late = 0)
{
    var pitch = 360.0 / teeth;
    var at = (degrees % 360 + 360) % 360 / pitch; // in teeth
    var tooth = (int)at;
    if (tooth >= teeth - missing)
        return 0;
    var part = at - tooth;
    if (tooth == damaged - 1)
        part -= late * Math.Sin(Math.PI * Math.Clamp(part, 0, 1));
    return Math.Sin(2 * Math.PI * part);
}

{
    var vr = Make(200_000, 0.4, t => 2 * Wheel(Angle(t, 1000), 60, 2) + Noise(0.05));
    var r = vr.Crank("ch1");
    Check(r.Sensor.StartsWith("VR"), $"crank VR: sensor {r.Sensor}");
    Check(r.Teeth == 60 && r.Missing == 2, $"crank VR: wheel {r.Teeth}-{r.Missing}\n{r}");
    Near(r.Rpm, 1000, 10, "crank VR rpm");
    Check(r.Revolutions >= 4 && r.BadRevolutions == 0 && r.Dropouts == 0 && r.ExtraEdges == 0, $"crank VR: clean wheel judged faulty\n{r}");
    Check(r.Report.Problems == 0, $"crank VR: a problem on a good signal\n{r}");

    var hall = Make(100_000, 0.6, t => Wheel(Angle(t, 800), 36, 1) > 0 ? 5 + Noise(0.05) : 0.1 + Noise(0.05));
    var h = hall.Crank("ch1");
    Check(h.Sensor.StartsWith("Hall") && h.Teeth == 36 && h.Missing == 1, $"crank Hall: {h.Sensor} {h.Teeth}-{h.Missing}\n{h}");
    Near(h.Rpm, 800, 10, "crank Hall rpm");
    Check(h.Report.Problems == 0, $"crank Hall: a problem on a good signal\n{h}");

    // two teeth lost once: a break in the wire
    var broken = Make(200_000, 0.4, t => t is > 0.205 and < 0.2068 ? Noise(0.05) : 2 * Wheel(Angle(t, 1000), 60, 2) + Noise(0.05));
    var b = broken.Crank("ch1", "60-2");
    Check(b.Dropouts >= 1 && b.Report.Problems > 0, $"crank: the lost teeth are not told\n{b}");

    // spikes of interference between teeth
    var spiky = Make(100_000, 0.6, t => (t % 0.11 is > 0.05 and < 0.05004 ? Wheel(Angle(t, 800), 36, 1) > 0 ? 0.1 : 5 : Wheel(Angle(t, 800), 36, 1) > 0 ? 5 : 0.1) + Noise(0.05));
    var sp = spiky.Crank("ch1", "36-1");
    Check(sp.Report.Problems > 0, $"crank: interference is not told\n{sp}");

    // a damaged tooth: the 20th comes 8 % late every turn
    var damaged = Make(200_000, 0.4, t => 2 * Wheel(Angle(t, 1000), 60, 2, 20, 0.08) + Noise(0.02));
    var d = damaged.Crank("ch1");
    Check(d.ToString().Contains("tooth 19 after the gap") || d.ToString().Contains("tooth 20 after the gap"), $"crank: the damaged tooth 20 is not named\n{d}");
}

// ------------------------------------------------------------------------------------------- the camshaft

{
    // a Hall cam: high from 78 to 168 and from 438 to 618 degrees of 720, counted from tooth 1 after the gap
    Func<double, double> Cam(double late) => t =>
    {
        var a = ((Angle(t, 1000) - late) % 720 + 720) % 720;
        return (a is > 78 and < 168 || a is > 438 and < 618 ? 5 : 0.1) + Noise(0.05);
    };
    Func<double, double> crank = t => 2 * Wheel(Angle(t, 1000), 60, 2) + Noise(0.05);
    var good = Make(200_000, 0.6, crank, Cam(0));
    var g = good.Cam("ch1", "ch2");
    var rises = g.Edges.Where(e => e.Rise).Select(e => e.Degrees).Order().ToList();
    Check(rises.Count == 2, $"cam: {rises.Count} rising edges\n{g}");
    if (rises.Count == 2)
    {
        // the tooth of the wheel is taken at its middle, half a tooth ( 3 deg ) after its place begins
        Near(rises[0], 75, 2, "cam rise 1");
        Near(rises[1], 435, 2, "cam rise 2");
    }
    var bad = Make(200_000, 0.6, crank, Cam(6));
    var l = bad.Cam("ch1", "ch2", reference: good);
    Near(l.Shift ?? 0, 6, 1, "cam 6 degrees late");
    Check(l.Report.Problems > 0, $"cam: the late cam passes\n{l}");
    Check(good.Cam("ch1", "ch2", reference: Make(200_000, 0.6, crank, Cam(0))).Report.Problems == 0, "cam: a good engine against itself");
    try
    {
        good.Cam("ch1", "ch2", reference: good);
        Check(false, "cam: a record compared with itself passes");
    }
    catch (ScopeException x)
    {
        Check(x.Message.Contains("very record"), "cam against itself: " + x.Message);
    }
    var e = bad.Cam("ch1", "ch2", expect: "rise:75,rise:435,fall:165,fall:615");
    Near(e.Shift ?? 0, 6, 1.5, "cam against expected angles");
}

// ------------------------------------------------------------------------------------------- injector

{
    // 14 V, on 3 ms at 0.6 V every 80 ms ( 1500 rpm ), a 65 V kick, the fall with the needle closing 1.2 ms after off
    Func<double, double> Injector(bool needle) => t =>
    {
        var p = (t + 0.070) % 0.080;
        if (p < 0.003)
            return 0.6 + Noise(0.1);
        var after = p - 0.003;
        var v = 14 + 51 * Math.Exp(-after / 0.0002);
        if (needle)
            v += 2.0 * Math.Exp(-Math.Pow((after - 0.0012) / 0.00012, 2));
        return v + Noise(0.1);
    };
    var i = Make(500_000, 0.4, Injector(true)).Injector("ch1");
    Check(i.Pulses.Count == 5, $"injector: {i.Pulses.Count} pulses\n{i}");
    Near(i.OnTime, 0.003, 0.00005, "injector on time");
    Near(i.Flyback, 65, 3, "injector kick");
    Near(i.OnVolts, 0.6, 0.1, "injector voltage while on");
    Near(i.Rpm ?? 0, 1500, 10, "injector rpm");
    Near(i.PintleTime ?? 0, 0.0012, 0.0002, "injector needle closing");
    Check(i.Report.Problems == 0, $"injector: a good one judged faulty\n{i}");
    var stuck = Make(500_000, 0.4, Injector(false)).Injector("ch1");
    Check(stuck.PintleTime == null, $"injector: a needle bump seen where there is none\n{stuck}");
    var dead = Make(100_000, 0.4, t => (t + 0.070) % 0.080 < 0.003 ? 2.5 : 14.0).Injector("ch1");
    Check(dead.Report.Problems >= 2, $"injector: no kick and a bad driver are not told\n{dead}");
}

// ------------------------------------------------------------------------------------------- ignition

{
    // every 40 ms: dwell 3 ms from 1.5 V rising to 4 V, a 360 V spike, burn 40 V for 1.5 ms, ringing about 14 V
    Func<double, double> Coil(double burn) => t =>
    {
        var p = (t + 0.030) % 0.040;
        if (p < 0.003)
            return 1.5 + 2.5 * p / 0.003;
        var after = p - 0.003;
        if (after < 0.00003)
            return 360;
        if (after < burn)
            return 40 + 4 * Math.Exp(-after / 0.0003);
        var ring = after - burn;
        return 14 + (ring < 0.002 ? 20 * Math.Exp(-ring / 0.0004) * Math.Sin(2 * Math.PI * 5000 * ring) : 0);
    };
    var i = Make(500_000, 0.2, Coil(0.0015)).Ignition("ch1");
    Check(i.Sparks.Count == 5, $"ignition: {i.Sparks.Count} sparks\n{i}");
    Near(i.Dwell, 0.003, 0.0001, "ignition dwell");
    Near(i.Peak, 360, 1, "ignition spike");
    Near(i.BurnTime, 0.0015, 0.0001, "ignition burn time");
    Near(i.BurnVolts, 40, 2, "ignition burn voltage");
    Check(i.Sparks[0].Rings >= 2, $"ignition: {i.Sparks[0].Rings} rings\n{i}");
    Check(i.Report.Problems == 0 && i.Report.Warnings == 0, $"ignition: a good coil judged faulty\n{i}");
    var shortBurn = Make(500_000, 0.2, Coil(0.0005)).Ignition("ch1");
    Check(shortBurn.Report.Problems > 0, $"ignition: a short burn passes\n{shortBurn}");
}

// ------------------------------------------------------------------------------------------- switched actuator

{
    // 100 Hz switched to ground, on duty 20 .. 60 %, 0.4 V while on, a 45 V clamp at off; one pulse missing
    var a = Make(100_000, 1, t =>
    {
        var cycle = (int)(t * 100);
        var p = t * 100 - cycle;
        var duty = 0.2 + 0.4 * t;
        if (cycle != 50 && p < duty)
            return 0.4;
        return cycle != 50 && p - duty < 0.02 ? 45 : 14;
    }).Actuator("ch1");
    Near(a.Hz, 100, 0.5, "actuator frequency");
    Near(a.DutyMin, 20, 2, "actuator duty at the start");
    Near(a.DutyMax, 60, 2, "actuator duty at the end");
    Near(a.OnVolts, 0.4, 0.05, "actuator on voltage");
    Near(a.Flyback, 31, 1, "actuator kick beyond the supply");
    Check(a.Missing == 1, $"actuator: {a.Missing} missing pulses\n{a}");
}

// ------------------------------------------------------------------------------------------- alternator

{
    // three phases at 300 Hz through six diodes: the highest minus the lowest; a dead diode loses one phase upwards
    Func<double, double> Charging(bool bad) => t =>
    {
        double[] phase = [.. Enumerable.Range(0, 3).Select(k => Math.Sin(2 * Math.PI * (300 * t - k / 3.0)))];
        var top = bad ? Math.Max(phase[0], phase[1]) : phase.Max();
        return 12.6 + 1.0 * (top - phase.Min()) - (bad ? 0 : 0.1) + Noise(0.02);
    };
    var good = Make(100_000, 0.2, t => 14.2 + 0.9 * (Charging(false)(t) - 14.2) / 1.0 * 1.0);
    // ripple of a healthy bridge: 13 % of the peak of the phases, here scaled to 0.2 V
    var healthy = Make(100_000, 0.2, t =>
    {
        double[] phase = [.. Enumerable.Range(0, 3).Select(k => Math.Sin(2 * Math.PI * (300 * t - k / 3.0)))];
        return 14.2 + 0.8 * (phase.Max() - phase.Min() - 1.65) + Noise(0.01);
    }).Alternator("ch1");
    Near(healthy.Volts, 14.2, 0.05, "alternator voltage");
    Near(healthy.RippleHz, 1800, 40, "alternator ripple frequency");
    Near(healthy.RipplePp, 0.186, 0.04, "alternator ripple");
    Check(healthy.Report.Problems == 0, $"alternator: a good one judged faulty\n{healthy}");
    var broken = Make(100_000, 0.2, t =>
    {
        double[] phase = [.. Enumerable.Range(0, 3).Select(k => Math.Sin(2 * Math.PI * (300 * t - k / 3.0)))];
        return 14.2 + 0.8 * (Math.Max(phase[0], phase[1]) - phase.Min() - 1.55) + Noise(0.01);
    }).Alternator("ch1");
    Check(broken.Report.Problems > 0, $"alternator: a dead diode passes\n{broken}");
}

// ------------------------------------------------------------------------------------------- cranking

{
    // rest 12.5 V, at 1 s the starter: inrush to 8.5 V, then 10.5 V with a dip a compression at 220 rpm, 4 cylinders,
    // the third of the order weak; engine off at 5 s
    var f = 220.0 * 4 / 120;
    Func<double, double> Battery = t =>
    {
        if (t < 1 || t > 5)
            return 12.5 + Noise(0.02);
        var since = t - 1;
        var beat = (int)(since * f);
        var depth = beat % 4 == 2 ? 0.45 : 1.0;
        var v = 10.8 - depth * 0.5 * (1 - Math.Cos(2 * Math.PI * (since * f - beat)));
        return (since < 0.25 ? v - 2.3 * Math.Exp(-since / 0.08) : v) + Noise(0.02);
    };
    var c = Make(5000, 6, Battery).Cranking("ch1");
    Near(c.Resting, 12.5, 0.05, "cranking: at rest");
    Check(c.Inrush < 9, $"cranking: first dip {c.Inrush}\n{c}");
    Near(c.Rpm, 220, 8, "cranking rpm");
    var weak = c.Cylinders.OrderBy(x => x.Percent).FirstOrDefault();
    Check(weak != null && weak.Percent is > 30 and < 65, $"cranking: the weak cylinder is not found\n{c}");
    Check(c.Cylinders.Count(x => x.Percent > 85) == 3, $"cranking: three should be alike\n{c}");
    // cylinder 1 marked by a pulse at its compression: the weak one is the third of 1-3-4-2, cylinder 4
    var synced = Make(5000, 6, Battery, t => t >= 1 && t <= 5 && ((t - 1) * f) % 4 is > 0.45 and < 0.55 ? 5 : 0).Cranking("ch1", 4, "ch2", "1342");
    var named = synced.Cylinders.OrderBy(x => x.Percent).FirstOrDefault();
    Check(named?.Cylinder == 4, $"cranking with sync: the weak one should be cylinder 4\n{synced}");
}

// ------------------------------------------------------------------------------------------- sensors

{
    // a throttle moved from 0.5 to 4.5 V and back in 4 s; the track is worn at 1.8 V: the wiper drops for 3 ms
    double Track(double t) => 0.5 + 4.0 * (t < 2 ? t / 2 : 2 - t / 2);
    var s = Make(20_000, 4, t =>
    {
        var v = Track(t);
        return Math.Abs(v - 1.8) < 0.003 ? 0.1 : v + Noise(0.01);
    }).SensorSweep("ch1");
    Near(s.Low, 0.5, 0.1, "sweep: low end");
    Near(s.High, 4.5, 0.1, "sweep: high end");
    Check(s.Dropouts.Count == 2, $"sweep: {s.Dropouts.Count} dropouts, expected the worn spot twice\n{s}");
    Check(s.Dropouts.All(d => Math.Abs(d.Was - 1.8) < 0.15), $"sweep: the place of the worn spot\n{s}");
    var fine = Make(20_000, 4, t => Track(t) + Noise(0.01)).SensorSweep("ch1");
    Check(fine.Dropouts.Count == 0 && fine.Report.Problems == 0, $"sweep: a good sensor judged faulty\n{fine}");

    // an oxygen sensor switching 1.5 times a second with fast edges, and a lazy one
    Func<double, double> Oxygen(double hz, double edge) => t =>
    {
        var p = t * hz % 1;
        var up = Math.Clamp(p / (edge * hz), 0, 1);
        var down = Math.Clamp((p - 0.5) / (edge * hz), 0, 1);
        return 0.15 + 0.7 * (up - down) + Noise(0.02);
    };
    var o = Make(1000, 10, Oxygen(1.5, 0.05)).Lambda("ch1");
    Near(o.Hz, 1.5, 0.1, "lambda frequency");
    Near(o.High, 0.85, 0.05, "lambda high");
    Check(o.Report.Problems == 0, $"lambda: a good sensor judged faulty\n{o}");
    var lazy = Make(1000, 10, Oxygen(0.3, 0.6)).Lambda("ch1");
    Check(lazy.Report.Problems > 0, $"lambda: a lazy sensor passes\n{lazy}");
    Check(Make(1000, 10, t => 0.45 + Noise(0.02)).Lambda("ch1").Report.Problems > 0, "lambda: a dead sensor passes");
}

// ------------------------------------------------------------------------------------------- glitches and power

{
    var square = Make(1e6, 0.1, t =>
    {
        var n = (int)Math.Round(t * 1e6);
        if (n is >= 20_100 and < 20_103 or >= 50_600 and < 50_602)
            return t * 1000 % 1 < 0.5 ? 0 : 3.3;          // two glitches
        if (t is >= 0.070 and < 0.073)
            return 0;                                     // three pulses lost
        return (t * 1000 % 1 < 0.5 ? 3.3 : 0) + Noise(0.03);
    }).Glitches("ch1");
    Check(square.Signal == "logic", $"glitches: {square.Signal}\n{square}");
    Check(square.Faults.Count(f => f.Kind is "glitch" or "spike") >= 2 && square.Faults.Any(f => f.Kind == "missing"), $"glitches: of a clock\n{square}");
    Check(square.Faults.Any(f => Math.Abs(f.At - 0.0201) < 0.0002) && square.Faults.Any(f => Math.Abs(f.At - 0.0506) < 0.0002), $"glitches: their moments\n{square}");

    var sine = Make(100_000, 0.5, t => (t is > 0.2 and < 0.21 ? 0.3 : 1) * 2 * Math.Sin(2 * Math.PI * 500 * t) + (t is > 0.4 and < 0.40005 ? 2.5 : 0) + Noise(0.02)).Glitches("ch1");
    Check(sine.Signal == "periodic" && sine.Faults.Any(f => f.Kind is "weak" or "missing" && f.At is > 0.19 and < 0.215), $"glitches: weak cycles of a sine\n{sine}");
    Check(sine.Faults.Any(f => f.Kind == "spike" && Math.Abs(f.At - 0.4) < 0.001), $"glitches: a spike on a sine\n{sine}");

    var level = Make(10_000, 2, t => (t is > 0.7 and < 0.702 ? 0.4 : 2.5) + Noise(0.02)).Glitches("ch1");
    Check(level.Faults.Any(f => Math.Abs(f.At - 0.7) < 0.002), $"glitches: a dip of a level\n{level}");
    var quiet = Make(1e6, 0.1, t => (t * 1000 % 1 < 0.5 ? 3.3 : 0) + Noise(0.03)).Glitches("ch1");
    Check(quiet.Faults.Count == 0, $"glitches: a clean clock has faults\n{quiet}");
    Check(Make(1e5, 0.1, t => 2 * Math.Sin(2 * Math.PI * 500 * t) + Noise(0.02)).Glitches("ch1").Faults.Count == 0, "glitches: a clean sine has faults");

    // 10 V and 1 A of 50 Hz, 60 degrees apart, the current over 0.1 ohm: 2.5 W, factor 0.5
    var p = Make(100_000, 0.1, t => 10 * Math.Sin(2 * Math.PI * 50 * t), t => 0.1 * Math.Sin(2 * Math.PI * 50 * t - Math.PI / 3)).Power("ch1", "ch2", 10);
    Near(p.Mean, 2.5, 0.02, "power");
    Near(p.Factor, 0.5, 0.01, "power factor");
    Near(p.Vrms, 7.071, 0.02, "rms voltage");
}

// ------------------------------------------------------------------------------------------- through the command line

{
    var folder = Path.Combine(Path.GetTempPath(), "check-dsp-" + Environment.ProcessId);
    Directory.CreateDirectory(folder);
    Environment.SetEnvironmentVariable("SCOPE_DATA", folder);
    var make = typeof(Tool).Assembly.GetType("AdHocScope.Vds3102")!.GetConstructors().First(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..]);
    (int Code, string Out) Run(params string[] args)
    {
        var said = new StringWriter();
        var console = Console.Out;
        Console.SetOut(said);
        try
        {
            var code = Tool.Run(args, _ => (Scope)make.Invoke([.. make.GetParameters().Select((q, i) => i == 0 ? "127.0.0.1:1" : q.DefaultValue)])); // nobody there
            return (code, said.ToString());
        }
        finally
        {
            Console.SetOut(console);
        }
    }

    var csv = Path.Combine(folder, "in.csv");
    File.WriteAllLines(csv, Enumerable.Range(0, 200_000).Select(i => FormattableString.Invariant(
        $"{(i - 100_000) / 1e5:0.00000},{2 + Math.Sin(2 * Math.PI * 1000 * i / 1e5) + Math.Sin(2 * Math.PI * 50 * i / 1e5):0.000}")).Prepend("t,ch1"));
    var (code, told) = Run("mx", "ch1/mains:50", "save=clean", $"file={csv}");
    Check(code == 0 && told.Contains("name=clean"), $"mx through the command line: {code}\n{told}");
    (code, told) = Run("m", "name=clean");
    Check(code == 0 && told.Contains("f=1kHz") && told.Contains("avg=2.00V"), $"m of what mx made: {code}\n{told}");
    (code, told) = Run("mx", "ch1/dc", $"file={csv}"); // no name: becomes last, what was last is kept as prev
    (code, told) = Run("m");
    Check(code == 0 && told.Contains("avg=0mV"), $"mx into last: {code}\n{told}");
    // a long record is kept whole beside its data file, with its trigger point
    var probe = new Capture { Rate = 1e6, TriggerIndex = 150_000, Triggered = true, Channels = [new Channel("ch1", new float[300_000], -1, 1)] };
    probe.Ch1[299_999] = 0.5f;
    var scope = (Scope)make.Invoke([.. make.GetParameters().Select((q, i) => i == 0 ? "127.0.0.1:1" : q.DefaultValue)]);
    scope.Save("long", probe);
    var back = scope.Load("long");
    Check(back.Count == 300_000 && back.TriggerIndex == 150_000 && back.Ch1[299_999] == 0.5f, $"a long record came back with {back.Count} samples, trigger {back.TriggerIndex}");
    scope.Save("long", new Capture { Rate = 1e6, Channels = [new Channel("ch1", new float[100], -1, 1)] });
    Check(scope.Load("long").Count == 100, "a short capture over a long one: the old whole record is still read");
    scope.Dispose();

    (code, told) = Run("gl", "ch1", "name=clean");
    Check(code is 0 or 2, $"gl through the command line: {code}\n{told}");
    (code, told) = Run("pf", "name=clean");
    Check(code == 1 && told.Contains("shunt="), $"pf without the shunt does not say what to give: {code}\n{told}");
    foreach (var (command, words) in new[] { ("vk", "teeth"), ("vc", "cam"), ("vj", "injector"), ("vi", "spike"), ("vp", "actuator"), ("va", "charging"), ("vb", "compression"), ("vs", "sensor"), ("vo", "sensor"), ("gl", "glitch"), ("pf", "shunt"), ("mx", "rate=") })
    {
        (code, told) = Run("h", command);
        Check(code == 0 && told.Contains("Example", StringComparison.OrdinalIgnoreCase) && told.Contains(words, StringComparison.OrdinalIgnoreCase), $"h {command}: {code}\n{told}");
    }
    (code, told) = Run("h", "crankshaft");
    Check(told.Contains("vk"), $"h crankshaft does not find vk\n{told}");
    Directory.Delete(folder, true);
}

// ------------------------------------------------------------------------------------------- peak-detect pairs, slow edges

{
    var folder = Path.Combine(Path.GetTempPath(), "check-dsp-pairs-" + Environment.ProcessId);
    Directory.CreateDirectory(folder);
    Environment.SetEnvironmentVariable("SCOPE_DATA", folder);
    var make = typeof(Tool).Assembly.GetType("AdHocScope.Vds3102")!.GetConstructors().First(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..]);
    using var scope = (Scope)make.Invoke([.. make.GetParameters().Select((q, i) => i == 0 ? "127.0.0.1:1" : q.DefaultValue)]);

    // what a screen capture of an instrument holds: of each 4 us the lowest and the highest sample, in this order whatever
    // the signal did. A 1 kHz square whose edges fall inside an instant; withGlitch: 100 ns high in the middle of a low half
    Capture Pairs(bool withGlitch)
    {
        const int instants = 1000;
        var v = new float[2 * instants];
        for (var i = 0; i < instants; i++)
        {
            var (min, max) = (float.MaxValue, float.MinValue);
            for (var k = 0; k < 40; k++)
            {
                var t = (i + k / 40.0) * 4e-6 + 1.7e-6;
                var x = (float)(t * 1000 % 1 < 0.5 ? 3.2 : 0.02);
                if (withGlitch && i == 420 && k is 10 or 11)
                    x = 3.2f;
                (min, max) = (Math.Min(min, x), Math.Max(max, x));
            }
            (v[2 * i], v[2 * i + 1]) = (min, max);
        }
        return new Capture { Rate = 500_000, Pairs = true, Triggered = true, Channels = [new Channel("ch1", v, -1, 5)] };
    }

    (int Code, string Out) Run(params string[] args)
    {
        var said = new StringWriter();
        var console = Console.Out;
        Console.SetOut(said);
        try
        {
            var code = Tool.Run(args, _ => (Scope)make.Invoke([.. make.GetParameters().Select((q, i) => i == 0 ? "127.0.0.1:1" : q.DefaultValue)]));
            return (code, said.ToString());
        }
        finally
        {
            Console.SetOut(console);
        }
    }

    scope.Save("pairs", Pairs(false));
    scope.Save("hit", Pairs(true));
    {
        // one capture: the messages are timed from the trigger, as in the other commands
        double Uart(double t)
        {
            var bit = (int)Math.Floor((t - 2e-3) * 9600);
            return bit is < 0 or > 9 ? 3.3 : bit == 0 ? 0 : bit == 9 ? 3.3 : (0x41 >> (bit - 1) & 1) * 3.3;
        }
        var sent = Make(1e6, 0.01, Uart);
        sent.TriggerIndex = 5000;
        scope.Save("sent", sent);
        var (_, packets) = Run("pa", "ua", "ch1", "baud=9600", "name=sent");
        Check(packets.Contains("times from the trigger") && packets.Contains("-3m"), $"pa of one capture:\n{packets}");
    }
    var back = scope.Load("pairs");
    Check(back.Pairs && back.Count == 2000, $"pairs: came back with {back.Count} samples, pairs {back.Pairs}");
    var (code, told) = Run("ck", "ch1", "name=pairs");
    Check(code == 0 && !told.Contains("glitch"), $"ck of a clean square in pairs: {code}\n{told}");
    Check(told.Contains("rise <12"), $"ck does not say that pairs can not show the edge:\n{told}");
    (code, told) = Run("fd", "ch1", "pulse<5us", "name=pairs");
    Check(told.Contains("0 found"), $"fd pulse<5us on a clean square in pairs:\n{told}");
    (code, told) = Run("pu", "ch1", "name=pairs");
    Check(!told.Contains("WS2812"), $"pu takes a square in pairs for pulse width coding:\n{told}");
    Check(told.Contains("of the whole record: shortest 49") || told.Contains("of the whole record: shortest 50"), $"pu does not tell the shortest and longest pulse:\n{told}");
    (code, told) = Run("m", "name=pairs");
    Check(told.Contains("tr=<12us") && told.Contains("f=1kHz"), $"m of pairs:\n{told}");
    (code, told) = Run("st", "name=pairs");
    Check(told.Contains("<12us"), $"st of pairs gives a time the samples can not show:\n{told}");
    (code, told) = Run("gl", "name=pairs");
    Check(code == 0, $"gl of a clean square in pairs: {code}\n{told}");
    (code, told) = Run("fd", "ch1", "pulse<5us", "name=hit");
    Check(!told.Contains("0 found") && told.Contains("t=1.6"), $"fd loses the glitch inside one pair:\n{told}");

    // a slow rising edge with noise across both thresholds is no runt; a pulse that turns back half way up is one
    double Slow(double t)
    {
        var p = t % 1e-3;
        return p < 0.5e-3 ? Math.Min(3.2, p / 40e-6 * 3.2) : 0;
    }
    var noisy = Make(5e6, 4e-3, t => Slow(t) + Noise(0.12));
    var runts = AdHocScope.Search.Find(noisy, "ch1", ["runt"]).ToString();
    Check(runts.Contains("0 found"), $"runt: noise of a slow edge:\n{runts}");
    var real = Make(5e6, 4e-3, t => t is > 2.7e-3 and < 2.75e-3 ? 2.0 : Slow(t) + Noise(0.12));
    runts = AdHocScope.Search.Find(real, "ch1", ["runt"]).ToString();
    Check(runts.Contains("1 found"), $"runt: the real one:\n{runts}");

    // st on a piece of an edge: an RC rise of 2.4 us time constant
    double Rc(double t) => t < 0 ? 0.04 : 0.04 + 3.16 * (1 - Math.Exp(-t / 2.4e-6));
    var whole = Make(1e8, 40e-6, t => Rc(t - 10e-6) + Noise(0.02));
    var st = whole.Step("ch1");
    Near((st.RiseTime ?? 0) * 1e6, 5.27, 0.3, "st: rise of the whole edge, us");
    foreach (var (from, length) in new[] { (9e-6, 4e-6), (10.5e-6, 1e-6), (8e-6, 5e-6) })
    {
        var cut = Make(5e8, length, t => Rc(t + from - 10e-6) + Noise(0.02)).Step("ch1");
        Check(cut.RiseTime == null && cut.ToString().Contains("does not hold"), $"st: a window of {length * 1e6} us that cuts the edge:\n{cut}");
    }
    Directory.Delete(folder, true);
}

// ------------------------------------------------------------------------------------------- what the time base must not change

{
    // a record of peak detection: each instant of `step` seconds holds the lowest and the highest of the signal in it
    Capture Peaks(double step, double seconds, Func<double, double> f)
    {
        var n = (int)Math.Round(seconds / step);
        var v = new float[2 * n];
        for (var i = 0; i < n; i++)
        {
            double lo = double.MaxValue, hi = double.MinValue;
            for (var k = 0; k < 40; k++)
            {
                var x = f((i + k / 40.0) * step);
                (lo, hi) = (Math.Min(lo, x), Math.Max(hi, x));
            }
            (v[2 * i], v[2 * i + 1]) = i % 2 == 0 ? ((float)lo, (float)hi) : ((float)hi, (float)lo);
        }
        return new Capture { Rate = 2 / step, Pairs = true, Triggered = true, TriggerIndex = n, Channels = [new Channel("ch1", v, -100, 100)] };
    }

    // the alternator with a dead diode: a dip of 1.1 V, 0.53 ms long, 216 times a second
    double Alternator(double t) => 14.1 + 0.02 * Math.Sin(2 * Math.PI * 1300 * t) - ((t + 0.002) % (1 / 216.0) < 0.00053 ? 1.1 : 0);
    foreach (var (step, seconds) in new[] { (400e-6, 0.2), (80e-6, 0.04), (8e-6, 0.004) })
    {
        var c = Peaks(step, seconds, Alternator);
        var va = c.Alternator("ch1").Report.ToString();
        Check(!va.Contains("are whole") && (va.Contains("PROBLEM") || va.Contains("INCONCLUSIVE")), $"va flips with the time base, {seconds} s:\n{va}");
        if (seconds >= 0.04)
        {
            Near(c.Alternator("ch1").RipplePp, 1.14, 0.15, $"va ripple of {seconds} s");
            var rail = c.Rail("ch1").Report.ToString();
            Check(rail.Contains("1.1V pp") || rail.Contains("1.14V pp") || rail.Contains("1.12V pp"), $"ra ripple of {seconds} s:\n{rail}");
        }
    }

    // a square faster than the points follow: levels are told, beat and faults are not
    var fast = Peaks(400e-6, 0.2, t => (t % (1 / 830.0) < 0.5 / 830 ? 5 : 0) + Noise(0.08));
    Check(fast.Faster(fast["ch1"]), "a square of 3 columns a period is not seen as too fast");
    var said = fast.Describe("ch1");
    Check(said.Contains("faster than this time base shows") && !said.Contains("f="), $"m of a too fast square:\n{said}");
    var gl = fast.Glitches("ch1").Report.ToString();
    Check(gl.Contains("cannot be searched") && !gl.Contains("nothing stands out"), $"gl of a too fast square:\n{gl}");
    var vf = Rules.Check(fast, "freq ch1 800..900Hz").ToString();
    Check(vf.Contains("ERROR") && vf.Contains("cannot be judged"), $"vf times a too fast square:\n{vf}");

    // 1 kHz, 50 %: the duty, the rms and the beat hold on slower time bases, as long as they are told at all
    foreach (var step in new[] { 20e-6, 100e-6, 200e-6, 1e-3 })
    {
        var slow = Peaks(step, 1000 * step, t => (t % 1e-3 < 0.5e-3 ? 3.22 : 0) + Noise(0.04));
        var m = slow.Measure("ch1");
        Near(m.Rms, 2.27, 0.06, $"rms of a square at {step * 1e6} us a column");
        if (slow.Faster(slow["ch1"]))
            Check(m.Freq == null, $"a beat is told of a too fast square at {step * 1e6} us");
        else
        {
            Near(m.Freq ?? 0, 1000, 10, $"f of a square at {step * 1e6} us a column");
            Near(100 * (m.Duty ?? 0), 50, 4, $"duty of a square at {step * 1e6} us a column");
        }
    }

    // a supply rail is not judged as a logic line
    var rail3 = Make(1e6, 0.002, t => 3.3 + 0.05 * Math.Sin(2 * Math.PI * 20_000 * t));
    var ck = Diagnose.Signal(rail3, "ch1").ToString();
    Check(ck.Contains("ra ch1 nominal=3.3") && !ck.Contains("PROBLEM"), $"ck of a quiet rail:\n{ck}");
    var rippled = Make(1e6, 0.002, t => 2.4 + 0.8 * Math.Sin(2 * Math.PI * 17_000 * t));
    ck = Diagnose.Signal(rippled, "ch1").ToString();
    Check(ck.Contains("not a logic signal") && !ck.Contains("pull-up"), $"ck of a rippled rail:\n{ck}");

    // ck sp without a data line reads nothing and must not call that sound
    var spi = Make(10e6, 1e-3, t => t is > 100e-6 and < 900e-6 ? 0 : 3.3, t => t is > 200e-6 and < 800e-6 && t % 1e-6 < 0.5e-6 ? 3.3 : 0);
    var sp = Diagnose.Spi(spi, "ch2", null, null, "ch1", null).ToString();
    Check(sp.Contains("no words are read") && !sp.Contains("nothing wrong"), $"ck sp without data:\n{sp}");

    // two periods of a square: a part of a slower signal may look like this, no harmonics are told
    var two = Make(1e6, 0.002, t => t % 1e-3 < 0.5e-3 ? 3 : 0).Spectrum("ch1");
    Check(two.Short && two.Harmonics.Count == 0 && two.ToString().Contains("periods"), $"f of two periods:\n{two}");
    Near(two.F0!.Value.Hz, 1000, 60, "f0 of two periods of a square");

    // the frequency counter against the capture
    var square = Make(1e6, 0.01, t => t % (1 / 32768.0) < 0.5 / 32768 ? 3 : 0);
    Check(square.Counted("ch1", 32768).Contains("agrees"), square.Counted("ch1", 32768));
    Check(square.Counted("ch1", 17230).Contains("do not agree"), square.Counted("ch1", 17230));

    // the gap of a 60-2 wheel is no fault
    double Toothed(double t)
    {
        var place = t / 1.2e-3 % 60;
        return place < 58 && place % 1 < 0.5 ? 5 : 0.1;
    }
    var wheel = Make(100_000, 0.25, Toothed).Glitches("ch1").Report.ToString();
    Check(wheel.Contains("not faults") && !wheel.Contains("PROBLEM"), $"gl of a 60-2 wheel:\n{wheel}");
    Check(wheel.Split('\n').Count(l => l.Contains("60-2") || l.Contains("not faults")) == 1, $"gl of a 60-2 wheel tells of the gap once:\n{wheel}");

    // m: one duty and one width, the low ones follow from the period
    var quarter = Make(1e6, 0.01, t => t % 1e-3 < 0.25e-3 ? 3 : 0);
    foreach (var line in new[] { quarter.Measure("ch1").ToString(), quarter.ToString() })
        Check(line.Contains("duty=25.0% high=250") && !line.Contains("duty-") && !line.Contains("width"), $"m of a 25% square:\n{line}");

    // captures alike one after another are one row of tv
    var rows = TapeRow.Fold(Enumerable.Range(0, 126).Select(i => new TapeRow(i, i, 0, true, 2e-3, 0.32, i == 60 ? 3.0 : 0.78 + 0.001 * (i % 3), 32768, 32768)));
    Check(rows.Count == 3 && rows[0].Last == 59 && rows[1].First == 60 && rows[2].Last == 125, $"tv folds to {rows.Count} rows");
}

// ------------------------------------------------------------------------------------------- what a car record can not carry

{
    // a Hall wheel 60-2 at 1000 rpm: a tooth is 1 ms, a turn 60 ms
    static double Hall(double t, double gone) => t / 1e-3 % 60 < 58 && t / 1e-3 % 1 < 0.5 ? 5 : gone;
    string Refused(Action judge)
    {
        try
        {
            judge();
            return "";
        }
        catch (ScopeException e)
        {
            return e.Message;
        }
    }

    // silences of many teeth: told as such, and the gap of the wheel is none of them
    var silent = Make(100_000, 0.8, t => t is > 0.2015 and < 0.2495 || t is > 0.4103 and < 0.4313 ? 0.1 : Hall(t, 0.1)).Crank("ch1");
    Check(silent.Teeth == 60 && silent.Missing == 2 && silent.Dropouts >= 2 && silent.Report.Problems > 0, $"vk: two long silences\n{silent}");
    var whole = Make(100_000, 0.8, t => Hall(t, 0.1)).Crank("ch1");
    Check(whole.Dropouts == 0 && whole.BadRevolutions == 0 && whole.Report.Problems == 0, $"vk: the gap of a whole wheel is told as lost\n{whole}");

    var coarse = Refused(() => Make(2_000, 1, t => Hall(t, 0.1)).Crank("ch1"));
    Check(coarse.Contains("too coarse"), $"vk on 2 samples a tooth: {coarse}");

    // one tooth weak on every turn is the wheel, not the wiring
    var worn = Make(200_000, 0.4, t =>
    {
        var a = Angle(t, 1000);
        return (a % 360 is >= 180 and < 186 ? 0.72 : 2) * Wheel(a, 60, 2) + Noise(0.02);
    }).Crank("ch1");
    Check(worn.ToString().Contains("the wheel, not"), $"vk: a weak tooth on every turn\n{worn}");

    var twice = Make(100_000, 0.6, t => Hall(t, 0.1), t => Hall(t, 0.1));
    var cam = Refused(() => twice.Cam("ch1", "ch2"));
    Check(cam.Contains("no camshaft signal"), $"vc with the crank signal for a cam: {(cam == "" ? twice.Cam("ch1", "ch2").ToString() : cam)}");

    // an alternator: AC coupled noise can be an engine that is off; a hole in the ripple is a diode whatever the coupling
    var noise = Make(100_000, 0.2, _ => Noise(0.064)).Alternator("ch1");
    Check(noise.Report.Unjudged > 0 && noise.Report.Problems == 0 && !noise.ToString().Contains("are whole"), $"va on AC coupled noise\n{noise}");
    static double Ripple(double t) => 0.1 * Math.Abs(Math.Sin(Math.PI * t * 900));
    static double Hole(double t) => t * 150 % 1 < 0.17 ? -0.95 * Math.Sin(Math.PI * (t * 150 % 1) / 0.17) : 0;
    foreach (var mean in new[] { 0.0, 14.0 })
    {
        var sound = Make(100_000, 0.2, t => mean + Ripple(t) - (mean == 0 ? 0.064 : 0) + Noise(0.01)).Alternator("ch1");
        Check(sound.Report.Problems == 0 && sound.Report.Unjudged == 0, $"va on a sound alternator, mean {mean}\n{sound}");
        var open = Make(100_000, 0.2, t => mean + Ripple(t) + Hole(t) + Noise(0.01)).Alternator("ch1");
        Check(open.Report.Problems > 0 && open.ToString().Contains("diode"), $"va with a diode open, mean {mean}\n{open}");
    }
    // a tenth of the voltage ( the probe switch at x10, not told to the program ): nothing about it is called whole
    var tenth = Make(100_000, 0.2, t => (14 + Ripple(t) + Hole(t) + Noise(0.01)) / 10).Alternator("ch1");
    Check(tenth.Report.Unjudged > 0 && !tenth.ToString().Contains("are whole"), $"va on a voltage ten times too small\n{tenth}");
    Check(Make(1_000, 2, t => 14 + Ripple(t)).Alternator("ch1").Report.Unjudged > 0, "va on a record too coarse for the pulses says that all is well");

    var still = Make(1_000, 5, _ => 0.62 + Noise(0.01)).SensorSweep("ch1");
    Check(still.Report.Unjudged > 0 && still.Report.Problems == 0, $"vs on a sensor nobody moved\n{still}");

    var cranking = Make(10_000, 5, t => 10.65 + 0.35 * Math.Sin(2 * Math.PI * t * 7.2) + Noise(0.05)).Cranking("ch1");
    Check(cranking.Report.Problems == 0 && cranking.ToString().Contains("cranking all through"), $"vb on a record made wholly while cranking\n{cranking}");

    // short and rare: a spike on a rail, one pulse of a square that lasts too long
    var rail = Make(1e6, 0.1, t => 3.3 + Noise(0.04) + (t is > 0.05 and < 0.05001 ? 0.5 : 0)).Glitches("ch1").Report;
    Check(rail.Problems > 0, $"gl: a 10 us spike on a rail\n{rail}");
    Check(Make(1e6, 0.1, _ => 3.3 + Noise(0.04)).Glitches("ch1").Report.Problems == 0, "gl: faults on a quiet rail");
    var late = Make(1e6, 0.1, t => t % 1e-4 < 0.5e-4 || t is >= 0.03105 and < 0.03108 ? 3.3 : 0).Glitches("ch1").Report;
    Check(late.Problems > 0, $"gl: one high pulse of 80 us among 50 us ones\n{late}");

    // the gap of a wheel is no fault for the other ways of looking
    var csvWheel = Path.Combine(Environment.GetEnvironmentVariable("SCOPE_DATA")!, "wheel.csv");
    Directory.CreateDirectory(Path.GetDirectoryName(csvWheel)!);
    File.WriteAllLines(csvWheel, Enumerable.Range(0, 60_000).Select(i => FormattableString.Invariant($"{i / 1e5:0.00000},{Hall(i / 1e5, 0.1):0.0}")).Prepend("t,ch1"));
    var vds = typeof(Tool).Assembly.GetType("AdHocScope.Vds3102")!.GetConstructors().First(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..]);
    foreach (var command in new[] { "ck", "du", "od" })
    {
        var said = new StringWriter();
        var console = Console.Out;
        Console.SetOut(said);
        int code;
        try
        {
            code = Tool.Run([command, "ch1", $"file={csvWheel}"], _ => (Scope)vds.Invoke([.. vds.GetParameters().Select((q, i) => i == 0 ? "127.0.0.1:1" : q.DefaultValue)]));
        }
        finally
        {
            Console.SetOut(console);
        }
        Check(code == 0 && said.ToString().Contains("60-2"), $"{command} of a whole 60-2 wheel: {code}\n{said}");
    }
}

// ------------------------------------------------------------------------------------------- what was told wrong

{
    var folder = Path.Combine(Path.GetTempPath(), "check-dsp-told-" + Environment.ProcessId);
    Directory.CreateDirectory(folder);
    Environment.SetEnvironmentVariable("SCOPE_DATA", folder);
    var make = typeof(Tool).Assembly.GetType("AdHocScope.Vds3102")!.GetConstructors().First(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..]);
    Scope New() => (Scope)make.Invoke([.. make.GetParameters().Select((q, i) => i == 0 ? "127.0.0.1:1" : q.DefaultValue)]);
    using var scope = New();
    (int Code, string Out) Run(params string[] args)
    {
        var said = new StringWriter();
        var console = Console.Out;
        Console.SetOut(said);
        try
        {
            return (Tool.Run(args, _ => New()), said.ToString());
        }
        finally
        {
            Console.SetOut(console);
        }
    }

    // wden keeps a sine at its size
    var noisy = Make(500e3, 0.02, t => Math.Sin(2 * Math.PI * 1000 * t) + Noise(0.2));
    var cleaned = noisy["ch1/wden"];
    Near(Math.Sqrt(cleaned.Sum(x => (double)x * x) / cleaned.Length), 0.7071, 0.03, "wden: the rms of a noisy 1 kHz sine of 1 V");
    scope.Save("noisy", noisy);
    var (code, told) = Run("m", "name=noisy");
    Check(told.Contains(" sine ") && !told.Contains("ampl="), $"m: a noisy sine is called a sine\n{told}");

    // pc: traces that would cover each other get a lane each
    Func<double, double> square = t => t % 1e-3 < 0.5e-3 ? 3 : 0;
    scope.Save("same", Make(1e6, 0.01, square, square));
    (code, told) = Run("pc", "name=same");
    Check(code == 0 && told.Contains("lane 2 of 2") && told.Contains("in lanes"), $"pc of two traces that cover each other: {code}\n{told}");
    (code, told) = Run("pc", "name=same", "stack=off");
    Check(code == 0 && !told.Contains("lane"), $"pc stack=off: {code}\n{told}");
    scope.Save("parted", Make(1e6, 0.01, square, t => square(t) + 5));
    (code, told) = Run("pc", "name=parted");
    Check(code == 0 && !told.Contains("lane"), $"pc of two traces apart: {code}\n{told}");

    // cm: a signal that lost its period is told pulse by pulse
    var steady = Make(1e6, 0.02, square);
    var broken = Make(1e6, 0.02, t => t is > 0.0106 and < 0.0108 ? 3 : square(t));
    var against = Compare.Traces(steady, broken).ToString();
    Check(against.StartsWith("FAIL") && against.Contains("pulses differ") && against.Contains("t=10."), "cm of a square with a long pulse: " + against);
    scope.Save("steady", steady);
    scope.Save("steady2", Make(1e6, 0.02, t => square(t) + 0.001 * Math.Sin(t * 1e5)));
    (code, told) = Run("cm", "steady", "name=steady");
    Check(code == 1 && told.Contains("one and the same record"), $"cm of a record with itself: {code}\n{told}");
    (code, told) = Run("cm", "steady", "name=steady2");
    Check(code == 0 && told.StartsWith("PASS"), $"cm with name= takes no new capture: {code}\n{told}");

    // a computed wave kept and read back has no input window to be cut by; an input cut by its window still is
    (code, told) = Run("mx", "ch1/lp:10k", "name=noisy", "save=below");
    (code, told) = Run("m", "name=below");
    Check(code == 0 && !told.Contains("clipped"), $"m of a kept computed wave: {told}");
    scope.Save("cut", new Capture { Rate = 1e5, Triggered = true, Channels = [new Channel("ch1", [.. Enumerable.Range(0, 2000).Select(i => (float)Math.Min(1, Math.Sin(i * 0.063)))], -2, 1)] });
    (code, told) = Run("m", "name=cut");
    Check(told.Contains("AT TOP"), $"m of a sine cut at the top of its window, read back: {told}");

    // ph: hum and spikes add crossings, the fundamentals are one
    var hummed = Make(100e3, 0.2, t => Math.Sin(2 * Math.PI * 1000 * t) + 0.6 * Math.Sin(2 * Math.PI * 50 * t) + (t % 0.0377 < 2e-5 ? 2 : 0),
                                  t => 0.5 * Math.Sin(2 * Math.PI * 1000 * t - Math.PI / 6));
    var turned = hummed.Phase();
    Check(Math.Abs(turned.Degrees + 30) < 1, "ph under hum and spikes: " + turned);

    // wv both, and st on what has no two levels
    scope.Save("two", Make(1e5, 0.01, square, square));
    (code, told) = Run("wv", "both", "name=two");
    Check(code == 0 && told.Contains("ch1") && told.Contains("ch2"), $"wv both: {code}\n{told}");
    scope.Save("saw", Make(5e6, 2e-4, t => 1.6 + 1.5 * (t * 17.3e3 % 1) + Noise(0.06)));
    (code, told) = Run("st", "ch1", "name=saw");
    Check(code == 1 && told.Contains("no two steady levels"), $"st of a noisy saw: {code}\n{told}");

    // a clock sampled once or twice a pulse: no bytes and no coding taken for real
    var aliased = Make(100e3, 0.02, t => (t * 40e3 % 1) < 0.5 && t % 2e-3 < 0.4e-3 ? 3.3 : 0, t => (int)(t * 100e3 / 7) % 2 * 3.3);
    scope.Save("aliased", aliased);
    (code, told) = Run("sp", "clk=ch1", "mosi=ch2", "name=aliased");
    Check(told.Contains("WARNING: clock pulses of 1 sample"), $"sp of a clock sampled once a pulse: {code}\n{told}");
    (code, told) = Run("pu", "ch1", "name=aliased");
    Check(told.Contains("sampled too coarsely") && !told.Contains("Bd"), $"pu of a clock sampled once a pulse: {code}\n{told}");

    // dy also says whether the two are one signal
    scope.Save("half", Make(1e6, 0.01, t => Math.Sin(2 * Math.PI * 1000 * t), t => 0.5 * Math.Sin(2 * Math.PI * 1000 * (t - 5e-5))));
    (code, told) = Run("dy", "ch1", "ch2", "name=half");
    Check(told.Contains("later than ch1 by 50") && told.Contains("0.50 x its swing") && told.Contains("ch2-ch1 0.35V rms"), $"dy of a half as large and later sine: {code}\n{told}");

    // fd look= on a recording of one capture
    scope.Save("steps", steady);
    (code, told) = Run("fd", "rise", "ch1", "rec=steps", "look=ch1", "within=0.2ms", "limit=2");
    Check(told.Contains("before ") && !told.Contains("warning"), $"fd look= on a recording of one capture: {code}\n{told}");

    // THD takes the high harmonics with it, and a record of no whole number of periods has no DC of its own
    double Rich(double t) => 3 * Math.Sin(2 * Math.PI * 997 * t) + 0.24 * Math.Sin(2 * Math.PI * 7 * 997 * t) + 0.24 * Math.Sin(2 * Math.PI * 11 * 997 * t);
    var rich = Make(1e6, 0.0203, Rich);
    Near(rich.Spectrum("ch1").ThdPercent ?? 0, 100 * Math.Sqrt(2) * 0.08, 0.5, "THD with h7 and h11");
    scope.Save("rich", rich);
    (code, told) = Run("qa", "ch1", "name=rich");
    var offset = System.Text.RegularExpressions.Regex.Match(told, @"around (-?[\d.]+)mV");
    Check(offset.Success && Math.Abs(double.Parse(offset.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)) < 3, $"qa: no DC offset where there is none\n{told}");

    // math has its own units
    (code, told) = Run("mx", "ch1/freq", "name=noisy");
    (code, told) = Run("m");
    Check(told.Contains("Hz") && !System.Text.RegularExpressions.Regex.IsMatch(told, @"(avg|rms|hi)=-?[\d.]+V"), $"m of a frequency over time tells hertz\n{told}");

    // lk: nothing like the piece but itself
    var one = Make(1e6, 0.02, t => (t is > 0.0122 and < 0.01225 ? 3 : 0) + Noise(0.02));
    scope.Save("one", one);
    (code, told) = Run("lk", "ch1", "from=12ms", "to=12.4ms", "name=one");
    Check(told.Contains("only the piece itself"), $"lk when nothing else is alike\n{told}");

    // a recording of screens that overlap: every moment counted once, the signal in one piece
    static double Sweep(int i) => Math.Sin(i * i * 1e-6) + i % 97 * 1e-3;
    Capture Screen(int first) => new() { Rate = 500, Triggered = true, Channels = [new Channel("ch1", [.. Enumerable.Range(first, 1000).Select(i => (float)Sweep(i))], -5, 5)] };
    var roll = new History { Name = "roll" }.OnClock(Enumerable.Range(0, 96).Select(k => (k * 0.136 + (k % 3) * 0.01, Screen(k * 68))));
    Check(roll.Parts.Count == 1, $"overlapping screens are one capture, got {roll.Parts.Count}");
    Near(roll.Seconds, (1000 + 95 * 68) / 500.0, 1e-9, "overlapping screens: seconds of the recording");
    Check(roll.Parts[0].Capture.Ch1.Select((v, i) => v == (float)Sweep(i)).All(x => x), "overlapping screens joined are the signal, sample for sample");
    var apart = new History { Name = "apart" }.OnClock(Enumerable.Range(0, 5).Select(k => (k * 3.0, Screen(k * 5000))));
    Check(apart.Parts.Count == 5 && apart.Overlapping == 0, "screens apart stay apart");
    Near(apart.Seconds, 14, 1e-9, "screens apart: seconds of the recording");

    // the index of a long file ( the web trend ) counts the same: what two screens share, once
    var kept = Path.Combine(Path.GetTempPath(), $"check-dsp-{Environment.ProcessId}.adh");
    var screens = new History { Name = "kept", StartMs = 1_700_000_000_000 };
    for (var k = 0; k < 96; k++)
        screens.Parts.Add(new(k * 0.136, Screen(k * 68)));
    AdHocScope.Files.Recordings.Write(kept, screens);
    var type = typeof(History).Assembly.GetType("AdHocScope.Files.RecordIndex")!;
    var index = type.GetMethod("Of")!.Invoke(null, [kept, false])!;
    var view = (byte[])type.GetMethod("View")!.Invoke(index, [0.0, 0.0, 4096])!;
    Near(BitConverter.ToDouble(view, 16), roll.Seconds, 1e-9, "index of overlapping screens: seconds");
    Near(BitConverter.ToDouble(view, 32), roll.Parts[0].Capture.Count, 0, "index of overlapping screens: instants, read from the file again");
    File.Delete(kept);

    // avg over captures of peak detection: the lowest and the highest each by themselves, the steps at the trigger
    var n = 0;
    Capture Step()
    {
        var at = 500 + n++ % 5 * 4; // the trigger sample moves in the record, the step with it
        var v = new float[2000];
        for (var i = 0; i < 1000; i++)
            (v[2 * i], v[2 * i + 1]) = ((float)((2 * i < at ? 0 : 3) + Noise(0.05)), (float)((2 * i < at ? 1 : 4) + Noise(0.05)));
        return new Capture { Rate = 2000, Pairs = true, Triggered = true, TriggerIndex = at, Channels = [new Channel("ch1", v, -5, 9)] };
    }
    var mean = new Screens(1, 0, Step).Capture(average: 10);
    var m1 = mean.Ch1;
    int middle = mean.TriggerIndex;
    Check(mean.Mode.Contains("mean of 10") && Enumerable.Range(0, 100).All(i => Math.Abs(Math.Abs(m1[2 * i + 1] - m1[2 * i]) - 1) < 0.1) &&
          Math.Abs(Math.Min(m1[middle - 4], m1[middle - 3])) < 0.1 && Math.Abs(Math.Min(m1[middle + 2], m1[middle + 3]) - 3) < 0.1,
        $"avg of pairs: {mean.Mode} low {Math.Min(m1[0], m1[1])} high {Math.Max(m1[0], m1[1])}, at the trigger {m1[middle - 4]} {m1[middle + 2]}");

    // w: what overlaps is seen once
    var busy = new Screens(0.1, 10).Watch(0.5, _ => null);
    Check(busy.Coverage <= 1 && busy.Screens > busy.Seconds && busy.ToString().Contains("at most"), $"w with screens that overlap\n{busy}");
    var sparse = new Screens(0.001, 20).Watch(0.5, _ => "seen: yes");
    Check(sparse.Coverage < 0.1 && sparse.ToString().Contains("100% of them"), $"w with short captures\n{sparse}");
}

// me after a single shot: a record that stands still where the screen of the shot moved is told
{
    var lacks = typeof(Vds3102).GetMethod("Lacks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
    Capture Square(double rate, int count, int trigger, double high) => new()
    {
        Rate = rate, TriggerIndex = trigger, Triggered = true,
        Channels = [new Channel("ch1", [.. Enumerable.Range(0, count).Select(i => (float)((i - trigger) / rate % 0.001 is > 0 and < 0.0005 ? high : 0.02))], -2, 8)],
    };
    var shot = Square(1e4, 1000, 100, 3.3);
    var flat = (string?)lacks.Invoke(null, [shot, Square(1.6e6, 200_000, 16_000, 0.05)]);
    Check(flat != null && flat.StartsWith("ch1 ") && flat.Contains("in the record"), $"a flat record after a shot with a signal is told: {flat}");
    Check(lacks.Invoke(null, [shot, Square(1.6e6, 200_000, 16_000, 3.3)]) == null, "the record of the shot itself is not doubted");
    Check(lacks.Invoke(null, [Square(1e4, 1000, 100, 0.05), Square(1.6e6, 200_000, 16_000, 3.3)]) == null, "a record that shows more than the screen is not doubted");
}

// ------------------------------------------------------------------------------------------- what must never read as all well

{
    Capture Window(float[] one, float[]? two = null) => new()
    {
        Rate = 1e6, Triggered = true,
        Channels = two == null ? [new Channel("ch1", one, -5, 15) { Ranged = true }] : [new Channel("ch1", one, -5, 15) { Ranged = true }, new Channel("ch2", two, -5, 15) { Ranged = true }],
    };
    float[] Wave(Func<int, double> f) => [.. Enumerable.Range(0, 2000).Select(i => (float)f(i))];

    // a dead node: noise, and what the other input puts on it, are no signal and have no frequency
    var square = Wave(i => i % 200 < 100 ? 12 : 0);
    var dead = Window(square, Wave(_ => Noise(0.5))).ToString();
    Check(dead.Contains("no signal of its own") && !dead.Contains("ch2 vs ch1"), $"m of a dead node beside a live one:\n{dead}");
    var still = Window(Wave(_ => Noise(0.3))).ToString();
    Check(still.Contains("no signal") && !still.Contains("f="), $"m of noise alone:\n{still}");
    var rail = Window(Wave(_ => 5 + Noise(0.3))).Rail("ch1", nominal: 5).Report.ToString();
    Check(rail.Contains("ripple: not measured"), $"ra under the noise of the range:\n{rail}");

    // a record too coarse for its signal: the ends of a wire are not compared by it
    var coarse = Window(Wave(i => i % 2 == 0 ? 0 : 5), Wave(i => i % 2 == 0 ? 0 : 5));
    coarse.Pairs = true;
    var ends = Compare.Ends(coarse, "ch1", "ch2").ToString();
    Check(ends.Contains("INCONCLUSIVE") && ends.Contains("me both"), $"cm of a coarse record:\n{ends}");

    // the phases of a regulator: the shift told, and the one that does not switch named
    Func<double, double> Node(double shift) => t => ((t / 3.3333e-6 - shift) % 1 + 1) % 1 < 0.09 ? 12 : 0;
    var two = Make(1e8, 40e-6, Node(0), Node(1 / 3.0)).Phase();
    Check(Math.Abs(two.Degrees - 120) < 3 && two.ToString().Contains("switch alike"), $"ph of two phases:\n{two}");
    var one = Make(1e8, 40e-6, Node(0), _ => Noise(0.3)).Phase().ToString();
    Check(one.Contains("ch2 does not switch"), $"ph with a dead phase:\n{one}");

    // an ok of a short record says how long it looked
    var whole = Make(100_000, 1, t => t / 1e-3 % 60 < 58 && t / 1e-3 % 1 < 0.5 ? 5 : 0.1).Crank("ch1").ToString();
    Check(whole.Contains("not excluded"), $"an ok of vk:\n{whole}");
}

foreach (var f in failed)
    Console.WriteLine("FAILED: " + f);
Console.WriteLine(failed.Count == 0 ? $"ok: {passed} checks" : $"{failed.Count} failed, {passed} passed");
return failed.Count == 0 ? 0 : 1;

/// <summary>An instrument whose captures of so many seconds come every so many ms.</summary>
sealed class Screens(double seconds, int every, Func<Capture>? make = null) : Scope
{
    public override Limits Limits => new() { MaxRate = 1e6, MaxLength = 1000 };
    public override Profile Profile => new() { Instrument = "a fake", Inputs = ["ch1"], MaxRate = 1e6, MaxLength = 1000 };
    public override IReadOnlyList<string> Snapshot() => [];
    public override string Info() => "a fake";
    public override string State() => "";
    protected override void Apply(Setup setup) { }
    protected override Capture? Take(double waitSeconds)
    {
        Thread.Sleep(every);
        return Force();
    }
    protected override Capture Force() => make?.Invoke() ?? new() { Rate = 1000 / seconds, Triggered = true, Channels = [new Channel("ch1", new float[1000], -5, 5)] };
    protected override void Write(Stream to, Capture capture) => to.WriteByte(1);
    protected override Capture Read(Stream from) => Force();
    public override void Dispose() { }
}
