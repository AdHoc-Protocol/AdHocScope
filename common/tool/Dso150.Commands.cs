// What only the DSO150 has: its input ranges and logic line, the calibration it keeps in its flash, the frequency
// response by its square wave, its keys and restart, as typed methods for scripts and as words of the command line. Left
// out on purpose: the speed of its UART - behind a gateway that is the gateway's.

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO150_;
using On = org.unirail.AdHocScope.DSO150Link.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.DSO150Link;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO150;

namespace AdHocScope;

public sealed partial class Dso150
{
    int done;                                   // Done packs that came
    D.Problem.Code? problem;                    // the last Problem, null - none since it was asked

    const int DoneId = -1;                      // Done carries no pack: a place of its own in the counts

    static void RegisterCommands()
    {
        On.Done.handlers += (c, _) => c.Owner?.Heard(DoneId, o => o.done++);
        On.DSO150_Problem.handlers += (p, c, _) =>
        {
            var code = p.code;
            c.Owner?.Heard(D.Problem.__id_, o => o.problem = code);
        };
    }

    // ------------------------------------------------------------------------------------------- actions

    static readonly Dictionary<D.Problem.Code, string> Problems = new()
    {
        [D.Problem.Code.FlashFailed] = "the flash was not written", [D.Problem.Code.Busy] = "the instrument is busy",
        [D.Problem.Code.Rejected] = "a value is out of its limits: nothing was written", [D.Problem.Code.NoInstrument] = "the gateway has no instrument",
        [D.Problem.Code.FileError] = "the gateway could not read or write the recording",
    };

    /// <summary>Sends a command and waits for Done; a Problem from the instrument is thrown.</summary>
    void Do(Func<L.Connection, bool> send, double milliseconds = 4000) => Setting(() =>
    {
        Connect();
        int before;
        lock (gate)
            (before, problem) = (done, null);
        Send(send);
        if (!Wait(() => problem != null || done > before, milliseconds))
            throw new ScopeException("the instrument does not answer", "check the cable and repeat");
        if (problem is { } p)
            throw new ScopeException(Problems.GetValueOrDefault(p) ?? $"the instrument refuses: {p}", p == D.Problem.Code.Busy ? "repeat later" : "");
    });

    /// <summary>Holds the captures, or goes on with them.</summary>
    public void Run(bool running)
    {
        Connect();
        Change(new D.Trigger { running = running });
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>A key of the front panel pressed, short or long; a knob turned.</summary>
    public void PressKey(D.Key key, bool longPress = false) => Setting(() =>
    {
        Connect();
        var p = new D.PressKey { key = key, press = longPress ? Packs.Press.Long : Packs.Press.Short };
        Send(c => L.Actor0.Start.send(p, c));
        Thread.Sleep(400); // the instrument takes the keys of its queue one at a time
        Refresh();
        Forget();
    });

    /// <summary>Restarts the firmware; the link is opened anew by the next call.</summary>
    public void Restart()
    {
        Do(c => L.Actor0.Start.send_Restart(c));
        Leave();
        connection = null;
    }

    /// <summary>Tells what changes on the instrument ( keys pressed on it ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Connect();
        Subscribe(new D.Subscription { settings = true });
        try
        {
            var seen = Settings();
            told(seen);
            var until = Environment.TickCount64 + (long)(seconds * 1000);
            while (Environment.TickCount64 < until)
            {
                Busy.Sleep(100);
                if (broken != null)
                    throw new ScopeException("link: " + broken, Again);
                var now = Settings();
                if (now == seen)
                    continue;
                var before = seen.Split('\n').ToHashSet();
                told(Units.Fixed(seconds - (until - Environment.TickCount64) / 1000.0, 1) + "s: " + string.Join("\n  ", now.Split('\n').Where(l => !before.Contains(l))));
                seen = now;
            }
        }
        finally
        {
            if (broken == null)
                Subscribe(new D.Subscription { settings = false });
        }
    }

    // ------------------------------------------------------------------------------------------- frequency response

    /// <summary>
    /// The frequency response of a circuit between the test lug and ch1. The generator makes a square wave at each
    /// frequency; Out is the swing of the fundamental at the input ( peak to peak ), In that of the fundamental of the
    /// wave sent ( 4 / pi of its half swing ). No phase: the instrument has one input.
    /// </summary>
    public override SweepPoint[] Sweep(double from, double to, int points = 10, string input = "ch1", string output = "ch1") =>
        Response(from, to, points);

    /// <summary>As Sweep, with the amplitude of the generator ( 3.3 or 0.1 V ) and, instead of the fundamental of the
    /// wave sent, a reference: the same sweep taken with ch1 on the lug itself.</summary>
    public SweepPoint[] Response(double from, double to, int points = 10, double amplitude = 3.3, SweepPoint[]? reference = null)
    {
        if (!(from >= 1 && to >= from && to <= D.TEST_MAX_HZ && points is >= 1 and <= 1000))
            throw new ScopeException($"cannot sweep {points} points from {from} to {to} Hz", "1Hz <= from <= to <= 1MHz, 1 .. 1000 points");
        Refresh();
        var before = (h: Horizontal, v: Vertical, t: Trigger, g: Generator);
        var result = new List<SweepPoint>();
        var range = 7;
        try
        {
            for (var i = 0; i < points; i++)
            {
                var hz = Math.Round(points > 1 ? from * Math.Pow(to / from, (double)i / (points - 1)) : from);
                var rate = Math.Min((double)Constants.MAX_RATE_HZ, hz * 500);
                Set(new Setup
                {
                    Mode = Vertical.inputs == Packs.Inputs.Logic ? "one" : null, Gen = hz, Duty = 50, Amplitude = amplitude, Trigger = "free",
                    Acquire = "sample", Rate = rate, Length = (int)Math.Min(D.MAX_LENGTH, rate * 8 / hz),
                });
                if (Vertical.input_range != range)
                    Range(range);
                Busy.Sleep(Math.Clamp(3000 / hz, 20, 500));
                Capture c;
                for (var attempt = 0; ; attempt++) // the range follows the signal
                {
                    c = Take(3 + Window / 1000) ?? Force();
                    var (low, high) = Measure.Range(c.Ch1);
                    var channel = c.Channels[0];
                    var window = channel.High - channel.Low;
                    if (attempt < 8 && (high >= channel.High - window / 500 || low <= channel.Low + window / 500) && range < D.RANGES - 1)
                        Range(++range);
                    else if (attempt < 8 && range > 1 && Math.Max(Math.Abs(low), Math.Abs(high)) < 0.83 * Half(range - 1) * Probe(0))
                        Range(--range);
                    else
                        break;
                }
                var made = MadeHz > 0 && Math.Abs(MadeHz / hz - 1) < 0.05 ? MadeHz : hz;
                var swing = 2 * Measure.Tone(c.Ch1, c.Rate, made).Volts;
                var sent = reference != null ? Interpolate(reference, made) : 4 * amplitude / Math.PI;
                result.Add(new SweepPoint(made, sent, swing, 20 * Math.Log10(Math.Max(swing, 1e-6) / sent), null));
            }
        }
        finally
        {
            if (broken == null)
                Restore(before.h, before.v, before.t, before.g);
        }
        return [.. result];
    }

    static double Interpolate(SweepPoint[] points, double hz)
    {
        var i = Array.FindIndex(points, p => p.Hz >= hz);
        if (i == 0) return points[0].Out;
        if (i < 0) return points[^1].Out;
        var share = Math.Log(hz / points[i - 1].Hz) / Math.Log(points[i].Hz / points[i - 1].Hz);
        return points[i - 1].Out + (points[i].Out - points[i - 1].Out) * share;
    }

    static string ResponsePath(string name) => Scope.Local(Path.Combine(Folder, name + ".response.csv"));

    /// <summary>Keeps a sweep, to be the reference of another: Response( reference: ), ro reference=.</summary>
    public static string SaveResponse(string name, SweepPoint[] points)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllLines(ResponsePath(name), points.Select(p => FormattableString.Invariant($"{p.Hz},{p.Out}")).Prepend("hz,volts"));
        return ResponsePath(name);
    }

    public static SweepPoint[] LoadResponse(string name)
    {
        if (!File.Exists(ResponsePath(name)))
            throw new ScopeException($"no response {name}", "take one with ro save=name");
        return [.. File.ReadLines(ResponsePath(name)).Skip(1).Select(line => line.Split(','))
            .Select(f => new SweepPoint(double.Parse(f[0], CultureInfo.InvariantCulture), 0, double.Parse(f[1], CultureInfo.InvariantCulture), 0, null))];
    }

    /// <summary>Puts back the settings a measurement changed.</summary>
    void Restore(D.Horizontal h, D.Vertical v, D.Trigger t, D.Generator? g = null)
    {
        Change(new D.Vertical { input_range = v.input_range, inputs = v.inputs, threshold = v.threshold });
        Change(new D.Horizontal { rate_hz = h.rate_hz, length = h.length, pretrigger_permille = h.pretrigger_permille, acquire = h.acquire });
        Change(new D.Trigger { mode = t.mode, edge = t.edge, level = t.level, hysteresis = t.hysteresis, running = t.running });
        if (g is { } was)
            Change(new D.Generator { on = was.on, frequency_hz = was.frequency_hz, duty_permille = was.duty_permille, low_amplitude = was.low_amplitude });
    }

    // ------------------------------------------------------------------------------------------- calibration

    ushort[] Zeros(bool ac) => (ushort[])((ac ? Calibration!._zero_ac : Calibration!._zero_dc) ?? [.. Enumerable.Repeat((ushort)2048, D.RANGES)]).Clone();

    /// <summary>Writes the calibration into the flash of the instrument. The former one is kept first, in
    /// captures/before-calibration.cal.</summary>
    public void SetCalibration(ushort[] zeroDc, ushort[] zeroAc, float gain)
    {
        Refresh();
        if (zeroDc.Length != D.RANGES || zeroAc.Length != D.RANGES)
            throw new ScopeException($"{D.RANGES} zero codes a coupling", "one for each range");
        if (!(gain > 0.5f && gain < 2f))
            throw new ScopeException($"bad gain {gain}", "a gain between 0.5 and 2");
        SaveCalibration("before-calibration");
        var (shots, hz) = (Subscription.frames, Subscription.stream_hz);
        if (shots || hz != 0)
            Subscribe(new() { frames = false, stream_hz = 0 }); // refused while a capture is on its way
        var pack = new D.Calibration { gain = gain };
        zeroDc.CopyTo(pack.zero_dc_new()!, 0);
        zeroAc.CopyTo(pack.zero_ac_new()!, 0);
        for (var attempt = 0; ; attempt++)
            try
            {
                Do(c => L.Actor0.Start.send(pack, c));
                break;
            }
            catch (ScopeException) when (attempt < 4 && problem == D.Problem.Code.Busy)
            {
                Thread.Sleep(200);
            }
        if (shots)
            Subscribe(new() { frames = true });
        Refresh();
    }

    /// <summary>The calibration in captures/name.cal.</summary>
    public string SaveCalibration(string name)
    {
        Connect();
        var path = Scope.Local(Path.Combine(Folder, name + ".cal"));
        Directory.CreateDirectory(Folder);
        File.WriteAllLines(path,
        [
            "chip " + Serial, FormattableString.Invariant($"gain {Calibration!.gain}"),
            "zero_dc " + string.Join(' ', Zeros(false)), "zero_ac " + string.Join(' ', Zeros(true)),
        ]);
        return path;
    }

    /// <summary>Writes a calibration kept by SaveCalibration back into the instrument.</summary>
    public void LoadCalibration(string name)
    {
        Refresh();
        var path = Scope.Local(Path.Combine(Folder, name + ".cal"));
        if (!File.Exists(path))
            throw new ScopeException($"no file {path}", "see: bk");
        var words = File.ReadLines(path).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length > 1)
            .ToDictionary(w => w[0], w => w[1..]);
        if (!words.ContainsKey("gain") || !words.ContainsKey("zero_dc") || !words.ContainsKey("zero_ac"))
            throw new ScopeException($"{path} holds no calibration");
        if (words.TryGetValue("chip", out var chip) && chip[0] != Serial)
            throw new ScopeException($"{path} is of another instrument ( another chip id )", "calibrate this one, or give its own file");
        SetCalibration([.. words["zero_dc"].Select(ushort.Parse)], [.. words["zero_ac"].Select(ushort.Parse)],
            float.Parse(words["gain"][0], CultureInfo.InvariantCulture));
    }

    /// <summary>The mean code of two captures of a range and their swing, codes.</summary>
    (double Mean, double Swing) MeanAt(int range)
    {
        Range(range);
        double sum = 0, low = Codes12, high = 0;
        var count = 0;
        for (var k = 0; k < 2; k++)
        {
            Forget();
            var frame = Forced().Frame;
            foreach (var code in Sixteenths(frame._codes, frame._packed))
            {
                var x = code / 16.0;
                sum += x;
                low = Math.Min(low, x);
                high = Math.Max(high, x);
                count++;
            }
        }
        return (sum / count, high - low);
    }

    T Measuring<T>(Func<T> work)
    {
        Refresh();
        var before = (h: Horizontal, v: Vertical, t: Trigger);
        try
        {
            Set(new Setup { Mode = "one", Logic = false, Trigger = "free", Acquire = "sample", Rate = 200_000, Length = 1000 });
            Frames();
            return work();
        }
        finally
        {
            if (broken == null)
                Restore(before.h, before.v, before.t);
        }
    }

    /// <summary>With the input shorted to ground: measures the code of 0 V on every range for the position of the
    /// coupling switch and writes it. Throws, and writes nothing, when the input does not look shorted.</summary>
    public void CalibrationZero()
    {
        var (zeros, ac) = Measuring(() =>
        {
            var ac = Vertical.coupling == D.Coupling.AC;
            var zeros = Zeros(ac);
            for (var r = 0; r < D.RANGES; r++)
            {
                var (mean, swing) = MeanAt(r);
                if (Math.Abs(mean - 2048) > 512 || swing > 512)
                    throw new ScopeException($"the input is not at zero on range {r}: mean code {Units.Fixed(mean, 0)}, swing {Units.Fixed(swing, 0)}",
                        "short it to ground and repeat; nothing was written");
                zeros[r] = (ushort)Math.Round(mean);
            }
            return (zeros, ac);
        });
        SetCalibration(ac ? Zeros(false) : zeros, ac ? zeros : Zeros(true), Calibration!.gain);
    }

    /// <summary>With a known DC voltage on the input ( 5 V as the menu of the instrument ): corrects the gain and writes
    /// it.</summary>
    public float CalibrationVolts(double volts = 5)
    {
        var gain = Measuring(() =>
        {
            if (Vertical.coupling != D.Coupling.DC)
                throw new ScopeException("the coupling switch of the instrument is to be at DC", "move it and repeat");
            var (mean, _) = MeanAt(Widest_);
            var (zero, per) = Scale(Widest_, D.Coupling.DC);
            var measured = (mean - zero) * per; // the gain already applied
            var gain = (float)(Calibration!.gain * volts / measured);
            if (!(measured > 0.7 * volts && measured < 1.3 * volts && gain > 0.5f && gain < 2f))
                throw new ScopeException($"the input reads {Units.Volts(measured)}, not {Units.Volts(volts)}", "apply that DC voltage, or volts=; nothing was written");
            return gain;
        });
        SetCalibration(Zeros(false), Zeros(true), gain);
        return gain;
    }

    /// <summary>The calibration in words: microvolts of a code and the codes of 0 V of every range, the gain.</summary>
    public string CalibrationText()
    {
        Refresh();
        var microvolts = Identity!._uv_per_code;
        var k = Calibration!;
        return $"gain {Units.Fixed(k.gain, 4)}\nrange  uV/code  zero DC  zero AC\n" + string.Join('\n', Enumerable.Range(0, D.RANGES).Select(r =>
            $"{r,5}  {Units.Fixed(microvolts![r], 1),7}  {k._zero_dc?[r],7}  {k._zero_ac?[r],7}"));
    }

    // ------------------------------------------------------------------------------------------- the words

    /// <summary>What a command that writes the calibration says without confirm=yes.</summary>
    static void Unwritten(string then, params string[] risks) => FirmwareImage.Tell(then,
        [.. risks, "written into the flash of the instrument at once; bk <name> keeps the present calibration first " +
            "( each write also leaves the one before it in captures/before-calibration.cal )"]);

    public override string Extras => """
        fo                                    force: a capture now, whatever the trigger says
        x / r                                 stop: hold the captures / run: go on
        rg [0..11]                            range: the input range by its number ( 0 grounds the input ); without one: all of them
        th [d0] <volts>                       threshold of the logic line d0
        zr [confirm=yes]                      zero calibration, the input shorted, written to the flash; this and every
                                              write below: without confirm=yes it only says what it would do
        zl [confirm=yes]                      zero: the factory zeros
        sm <rate>|off                         stream: starts it for every viewer and the recorder / ends it
        rc <s> [rate=] [bits=8|12]            record: 12 bits to 60k values/s on a serial port, 8 bits above; logic alone 8 instants a byte
        ro [from=100] [to=100k] [points=10] [ampl=3.3|0.1] [save=name] [reference=name]
                                              response: as sw, with the amplitude, and against a sweep kept before
        mn <s>                                monitor: tells the settings as keys or another program change them
        cb                                    calibration: uV per code and zero codes of every range, the gain
        bz [confirm=yes]                      calibration with the input shorted: measures the zeros of all ranges, writes them to the flash
        bv [volts=5] [confirm=yes]            calibration by a known DC voltage on the input: corrects the gain, writes it
        bg <x> [confirm=yes]                  calibration: writes that gain ( 0.5..2 )
        br [confirm=yes]                      calibration: the factory values
        bk <name>                             keeps the calibration in captures/<name>.cal
        bt <name> [confirm=yes]               writes the calibration of captures/<name>.cal back
        kp <VDiv|SecDiv|Trigger|Ok|Knob|TurnLeft|TurnRight> [long]     key: one of the panel pressed, the knob turned
        rs                                    restart: the firmware anew
        se trig=free edge=both ampl=3.3V|0.1V     set: these values it takes too
        """;

    public override string ApiExtras => """

        The DSO150 has more: using var g = Instrument.Open<Dso150>();
            g.Range(n)  g.Threshold(volts)  g.Run(false)  g.ForceNow()  g.Record(seconds, rate, bits)  g.StartStream(rate, bits)  g.StopStream()
            g.Response(from, to, points, ampl, reference)   Dso150.SaveResponse(name, r)  Dso150.LoadResponse(name)
            g.Monitoring(seconds, line => ...)  g.PressKey(org.unirail.AdHocScope.Viewer.DSO150_.Key.Ok, longPress)  g.Restart()
            g.CalibrationText()  g.CalibrationZero()  g.CalibrationVolts(5)  g.SetCalibration(zeroDc, zeroAc, gain)
            g.SaveCalibration(name)  g.LoadCalibration(name)     // the calls write at once: no confirm here, ask the person
            g.Change(pack)  g.Subscribe(pack)   g.Vertical  g.Horizontal  g.Trigger  g.Generator  g.Identity  g.Calibration
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            the one channel is "ch1", the line "d0"; captures on d0 need logic=on or mode=logic
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        double? Number(string key, char kind) => Key(key) is { } t ? Units.Parse(t, kind, key) : null;
        var typed = Codes.All.GetValueOrDefault(name, name); // the code, as it was typed
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", "see h");
        void Done()
        {
            if (values.Count > 0)
                throw new ScopeException($"{typed}: unknown {string.Join(' ', values.Keys.Select(k => k + "="))}", "see h");
        }

        switch (name)
        {
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "stop" or "run":
                Done();
                Run(name == "run");
                Console.WriteLine(State());
                return true;
            case "range":
                Done();
                Connect();
                if (words.Count > 0)
                {
                    Range((int)Units.Parse(words[0], 'n', "range"));
                    Console.WriteLine(State());
                }
                else
                    for (var r = 0; r < D.RANGES; r++)
                        Console.WriteLine($"{(r == Vertical.input_range ? "*" : " ")} {RangeText(r)}");
                return true;
            case "threshold":
                Done();
                var line = words.Count > 1 && words[0].ToLowerInvariant() == "d0" ? 1 : 0; // the line may be named, as other instruments take it
                Threshold(Units.Parse(Word(line, "the volts"), 'v', "threshold"));
                Console.WriteLine($"threshold of d0: {Units.Volts(VoltsOf(Vertical.threshold))}");
                return true;
            case "stream":
                Done();
                if (words is not [var setting])
                    throw new ScopeException("sm <rate>|off", "e.g. sm 50k");
                Connect();
                if (setting == "off")
                    StopStream();
                else
                    StartStream(Units.Parse(setting, 'f', "rate"), StreamBits);
                Console.WriteLine(State());
                return true;
            case "response":
            {
                var from = Number("from", 'f') ?? 100;
                var to = Number("to", 'f') ?? 100_000;
                var points = (int)(Number("points", 'n') ?? 10);
                var amplitude = Number("ampl", 'v') ?? 3.3;
                var save = Key("save");
                var against = Key("reference");
                Done();
                var result = Response(from, to, points, amplitude, against != null ? LoadResponse(against) : null);
                foreach (var p in result)
                    Console.WriteLine(p);
                Console.WriteLine(against == null ? "gain against the fundamental of the square wave sent" : $"gain against {against}");
                if (save != null)
                    Console.WriteLine(SaveResponse(save, result));
                return true;
            }
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "zero":
            {
                var yes = FirmwareImage.Confirmed(values);
                Done();
                var clear = words is ["clear"];
                if (!clear && words.Count > 0 && words is not ["cal"])
                    throw new ScopeException("zr | zl [confirm=yes]", "zr: the input shorted, measures the zeros; zl: the factory zeros");
                if (!yes)
                {
                    if (clear)
                        Unwritten("the factory zeros ( code 2048 on every range ) take the place of the measured ones; the gain stays");
                    else
                        Unwritten("measures the code of 0 V on every range, for the position of the coupling switch, and writes it",
                            "the input is to be shorted to ground: ask the person");
                    return true;
                }
                if (clear)
                {
                    Refresh();
                    var nominal = Enumerable.Repeat((ushort)2048, D.RANGES).ToArray();
                    SetCalibration(nominal, nominal, Calibration!.gain);
                }
                else
                    CalibrationZero();
                Console.WriteLine("written\n" + CalibrationText());
                return true;
            }
            case "calibration":
            {
                var what = words.Count > 0 ? words[0].ToLowerInvariant() : "";
                var volts = what == "5v" ? Number("volts", 'v') : null;
                var writes = what is "zero" or "5v" or "gain" or "reset" or "restore";
                var yes = writes && FirmwareImage.Confirmed(values);
                Done();
                if (writes && !yes)
                {
                    // what the line asks for is checked here too: a missing or wrong word is told before the person is asked
                    switch (what)
                    {
                        case "zero":
                            Unwritten("measures the code of 0 V on every range and writes it", "the input is to be shorted to ground: ask the person");
                            break;
                        case "5v":
                            Unwritten($"corrects the gain by the {Units.Volts(volts ?? 5)} on the input and writes it",
                                $"the input is to carry {Units.Volts(volts ?? 5)} DC, the coupling switch at DC: another voltage makes every reading wrong");
                            break;
                        case "gain":
                            var gain = (float)Units.Parse(Word(1, "the gain"), 'n', "gain");
                            if (!(gain > 0.5f && gain < 2f))
                                throw new ScopeException($"bad gain {gain}", "a gain between 0.5 and 2");
                            Unwritten(FormattableString.Invariant($"writes the gain {gain}"), "every reading is scaled by it");
                            break;
                        case "reset":
                            Unwritten("writes the factory values: zeros at 2048, gain 1", "the calibration of this unit is replaced");
                            break;
                        default:
                            var kept = Word(1, "a name");
                            var path = Scope.Local(Path.Combine(Folder, kept + ".cal"));
                            if (!File.Exists(path))
                                throw new ScopeException($"no file {path}", "see: bk");
                            Unwritten($"writes the calibration of captures/{kept}.cal back");
                            break;
                    }
                    return true;
                }
                switch (what)
                {
                    case "":
                        Console.WriteLine(CalibrationText());
                        return true;
                    case "zero":
                        CalibrationZero();
                        break;
                    case "5v":
                        Console.WriteLine($"gain {Units.Fixed(CalibrationVolts(volts ?? 5), 4)}");
                        break;
                    case "gain":
                        Refresh();
                        SetCalibration(Zeros(false), Zeros(true), (float)Units.Parse(Word(1, "the gain"), 'n', "gain"));
                        break;
                    case "reset":
                        var factory = Enumerable.Repeat((ushort)2048, D.RANGES).ToArray();
                        SetCalibration(factory, factory, 1);
                        break;
                    case "backup":
                        Refresh();
                        Console.WriteLine(SaveCalibration(Word(1, "a name")));
                        return true;
                    case "restore":
                        LoadCalibration(Word(1, "a name"));
                        break;
                    default:
                        throw new ScopeException($"bad value cb {what}", "cb shows it; bz bv bg br bk bt change and keep it, see h");
                }
                Console.WriteLine("written\n" + CalibrationText());
                return true;
            }
            case "key":
                Done();
                var word = Word(0, "a key");
                PressKey(Enum.TryParse<D.Key>(word, true, out var key) && Enum.IsDefined(key) ? key :
                    throw new ScopeException($"no key {word}", "one of " + string.Join(' ', Enum.GetNames<D.Key>())), words.Count > 1 && words[1] == "long");
                Console.WriteLine(Settings());
                return true;
            case "restart":
                if (!FirmwareImage.ForGood(values, typed, "the firmware restarts; the link is gone for some seconds", "settings not stored are lost, a recording or stream that runs ends"))
                    return true;
                Restart();
                Console.WriteLine("the firmware restarts");
                return true;
            default:
                return false;
        }
    }
}
