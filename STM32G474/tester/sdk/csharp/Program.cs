// The command line of the component tester: g474 tester help ( ai/g474 starts this program for it )

using System.Globalization;
using System.Text;
using AdHocScope;
using G474;
using TP = org.unirail.G474Tester.Console;

return TesterCommands.Run(args.Length > 0 && args[0] == "tester" ? args[1..] : args);

static class TesterCommands
{
    const string Help = """
        The component tester firmware of the board: probes TP1, TP2, TP3, frequency counter on PA0.
        The part is out of its circuit, a capacitor is discharged. g474 tester <command> [port=...] [save=name]
          identify                     what is on the probes: the part, its pins and values ( the default )
          r 1 2                        resistance between TP1 and TP2, 0.1 ohm .. 15 Mohm
          c 1 2                        capacitance with ESR, 10 pF .. 10 mF
          l 1 2                        inductance, from 10 uH
          d 1 2                        a diode: anode TP1, cathode TP2
          v                            voltage of the three probes
          freq [seconds]               frequency and duty on PA0: logic 0..3.3V, to 20 MHz
          button [seconds]             waits for the button of the board
          discharge                    empties what is on the probes
          info                         firmware, supply, whether it is calibrated
          cal joined | open            calibration: the three probes joined by a wire, then empty ( written into the tester )
          cal show | save <file> | load <file>
          probe tp1=h100 tp2=l680 [tp3=z] [settle=2ms] [avg=64] [sample=c640] [buffered=on]       one static state ( ProbeRun )
              drives: z h100 l100 h680 l680 h470k l470k a<volts> ( the converter to voltage ), several with +
          record before=l100,l100,z after=h100,l100,z [back=...] [period=2us] [points=512] [pre=4] [delay=] [sample=c2]
              [settle=2ms] [repeats=1] [backat=] [buffered=on] [save=name]      a record around a switch ( TransientRun ):
              after and back drive the same resistors as before, only h and l change
          restart | boot
        port=  the USB serial number, host:port, or "sim:R:1:2:4700 ..." the simulator of the firmware ( also G474_SIM ).
        save=name writes what was found into captures/name.txt ( record: captures/name.csv ).
        """;

    public static int Run(string[] args)
    {
        var words = new List<string>();
        var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in args)
            if (a.IndexOf('=') is var at && at > 0)
                kv[a[..at]] = a[(at + 1)..];
            else
                words.Add(a);
        var command = words.Count > 0 ? words[0].ToLowerInvariant() : "identify";
        if (command is "help" or "--help" or "-h")
        {
            Console.WriteLine(Help);
            return 0;
        }
        var port = kv.Remove("port", out var chosen) ? chosen : null;
        var save = kv.Remove("save", out var name) ? name : null;
        var output = new StringBuilder();
        void Say(string line)
        {
            Console.WriteLine(line);
            output.AppendLine(line);
        }

        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"tester {command}: give {what}", "see tester help");
        double Number(string text, char kind, string what) => Units.Parse(text, kind, what);
        double Option(string key, char kind, double otherwise) => kv.Remove(key, out var v) ? Number(v, kind, key) : otherwise;
        (int, int) Two()
        {
            int Probe(int i) => int.TryParse(Word(i, "two probes of 1, 2, 3").Replace("tp", "", StringComparison.OrdinalIgnoreCase), out var n) && n is >= 1 and <= 3
                ? n - 1 : throw new ScopeException($"not a probe: {words[i]}", "probes are 1, 2, 3");
            var (a, b) = (Probe(1), Probe(2));
            return a != b ? (a, b) : throw new ScopeException("two different probes are wanted");
        }
        void NoMore()
        {
            if (kv.Count > 0)
                throw new ScopeException($"tester {command}: unknown word {kv.Keys.First()}=", "see tester help");
        }

        try
        {
            if (command is not ("identify" or "info" or "v" or "r" or "c" or "l" or "d" or "freq" or "button" or "discharge" or "cal" or "probe" or "record" or "restart" or "boot"))
                throw new ScopeException($"unknown tester command {command}", "see tester help");
            using var tester = new Tester(port);
            var meter = tester.Meter;
            Action<string> doing = what => Console.Error.WriteLine("... " + what);
            switch (command)
            {
                case "info":
                {
                    NoMore();
                    var i = Connected(tester).Identity!;
                    Say($"component tester firmware {i.major}.{i.minor}.{i.patch}, chip {string.Concat((i._uid ?? []).Select(w => w.ToString("x8")))}");
                    Say($"VDDA {Units.Fixed(i.vdda_mv / 1000.0, 3)}V, crystal {(i.hse_hz != 0 ? Quantity.Of(i.hse_hz, "Hz") : "not found: frequency to about 1%")}");
                    Say("probes TP1 TP2 TP3; frequency counter on PA0 ( logic 0..3.3V, to 20 MHz )");
                    Say(meter.Calibrated ? "calibrated" : "not calibrated: nominal values are used ( cal joined, then cal open )");
                    break;
                }
                case "identify":
                    NoMore();
                    Connected(tester);
                    foreach (var found in meter.Identify(doing))
                        Say(found.ToString());
                    break;
                case "v":
                {
                    NoMore();
                    Connected(tester);
                    var s = meter.State([Drive.Z, Drive.Z, Drive.Z]);
                    for (var p = 0; p < 3; p++)
                        Say($"TP{p + 1}  {Quantity.Of(s.V[p], "V")}");
                    break;
                }
                case "r":
                {
                    NoMore();
                    var (a, b) = Two();
                    Connected(tester);
                    var r = meter.Resistance(a, b);
                    Say(double.IsFinite(r) ? $"R TP{a + 1}-TP{b + 1} = {Quantity.Of(r, "ohm", 4)}" : $"R TP{a + 1}-TP{b + 1}: open circuit");
                    break;
                }
                case "c":
                {
                    NoMore();
                    var (a, b) = Two();
                    Connected(tester);
                    var c = meter.Capacitance(a, b);
                    Say($"C TP{a + 1}(+)-TP{b + 1} = {Quantity.Of(c, "F")}");
                    if (c > 0.5e-6)
                        Say($"ESR {Quantity.Of(meter.Esr(a, b), "ohm", 2)}");
                    break;
                }
                case "l":
                {
                    NoMore();
                    var (a, b) = Two();
                    Connected(tester);
                    var l = meter.Inductance(a, b);
                    Say(l > 0 ? $"L TP{a + 1}-TP{b + 1} = {Quantity.Of(l, "H", 2)}" : $"L TP{a + 1}-TP{b + 1}: no inductance seen");
                    break;
                }
                case "d":
                {
                    NoMore();
                    var (a, k) = Two();
                    Connected(tester);
                    Say(meter.Diode(a, k).ToString());
                    break;
                }
                case "freq":
                {
                    var gateMs = (int)(Option("gate", 's', 0.2) * 1000);
                    NoMore();
                    var seconds = words.Count > 1 ? Number(words[1], 's', "seconds") : 2;
                    foreach (var f in Connected(tester).Frequencies(seconds, gateMs))
                        Say(f.ToString());
                    break;
                }
                case "button":
                {
                    NoMore();
                    var seconds = words.Count > 1 ? Number(words[1], 's', "seconds") : 30;
                    Say(Connected(tester).WaitButton(seconds) ? "pressed" : $"not pressed within {Units.Si(seconds, "s")}");
                    break;
                }
                case "discharge":
                {
                    NoMore();
                    var (mv, ms) = Connected(tester).Discharge();
                    Say($"discharged in {ms} ms: TP1 {mv[0]} mV, TP2 {mv[1]} mV, TP3 {mv[2]} mV");
                    break;
                }
                case "cal":
                    NoMore();
                    Calibration(tester, words, Say, doing);
                    break;
                case "probe":
                {
                    var drives = new[] { Drive.Z, Drive.Z, Drive.Z };
                    for (var p = 0; p < 3; p++)
                        if (kv.Remove($"tp{p + 1}", out var text))
                            drives[p] = ParseDrive(text, meterVdda: () => Connected(tester).Meter.Vdda);
                    var settle = (int)(Option("settle", 's', 2e-3) * 1e6);
                    var averages = (int)Option("avg", 'n', 64);
                    var sample = ParseSample(kv.Remove("sample", out var st) ? st : "c640");
                    var buffered = kv.Remove("buffered", out var bt) && bt == "on";
                    NoMore();
                    Connected(tester);
                    var state = meter.State(drives, settle, averages, sample, buffered);
                    for (var p = 0; p < 3; p++)
                        Say($"TP{p + 1}  {Quantity.Of(state.V[p], "V", 4)}  current into the part {Quantity.Of(state.I[p], "A", 4)}");
                    break;
                }
                case "record":
                {
                    Connected(tester);
                    Drive[] Three(string key)
                    {
                        if (!kv.Remove(key, out var text))
                            throw new ScopeException($"tester record: give {key}=", "e.g. before=l100,l100,z after=h100,l100,z");
                        var parts = text.Split(',');
                        if (parts.Length != 3)
                            throw new ScopeException($"{key}= needs the drives of TP1,TP2,TP3");
                        return [.. parts.Select(t => ParseDrive(t, () => meter.Vdda))];
                    }
                    var before = Three("before");
                    var after = Three("after");
                    var back = kv.ContainsKey("back") ? Three("back") : null;
                    var period = (int)Math.Round(Option("period", 's', 2e-6) * Meter.TimerHz);
                    int? delay = kv.ContainsKey("delay") ? (int)Math.Round(Option("delay", 's', 0) * Meter.TimerHz) : null;
                    int? backAt = kv.ContainsKey("backat") ? (int)Option("backat", 'n', 0) : null;
                    var spec = new RecordSpec(before, after, back)
                    {
                        PeriodTicks = period, DelayTicks = delay, BackAt = backAt, Points = (int)Option("points", 'n', 512), Pre = (int)Option("pre", 'n', 4),
                        Sample = ParseSample(kv.Remove("sample", out var st) ? st : "c2"), SettleUs = (int)(Option("settle", 's', 2e-3) * 1e6),
                        Repeats = (int)Option("repeats", 'n', 1), Buffered = kv.Remove("buffered", out var bt) && bt == "on",
                    };
                    NoMore();
                    if (spec.Points is < 2 or > TP.@const.MAX_POINTS)
                        throw new ScopeException($"points= 2..{TP.@const.MAX_POINTS}");
                    var wave = meter.Record(spec);
                    var csv = new StringBuilder("t_s,v1,v2,v3,i1,i2,i3\n");
                    for (var j = 0; j < wave.T.Length; j++)
                        csv.Append(string.Join(',', new[] { wave.T[j], wave.V[0][j], wave.V[1][j], wave.V[2][j], wave.I[0][j], wave.I[1][j], wave.I[2][j] }
                            .Select(x => x.ToString("G6", CultureInfo.InvariantCulture)))).Append('\n');
                    Directory.CreateDirectory(Scope.Folder);
                    var file = Path.Combine(Scope.Folder, (save ?? "tester-record") + ".csv");
                    File.WriteAllText(file, csv.ToString());
                    save = null;
                    Console.WriteLine($"{wave.T.Length} points, {Units.Si(wave.T[0], "s", 3)} .. {Units.Si(wave.T[^1], "s", 3)} after the switch, saved to {file}");
                    for (var p = 0; p < 3; p++)
                        Console.WriteLine($"TP{p + 1}  {Quantity.Of(wave.V[p].Min(), "V")} .. {Quantity.Of(wave.V[p].Max(), "V")}, at the end {Quantity.Of(wave.V[p][^1], "V")}");
                    break;
                }
                case "restart":
                    NoMore();
                    Connected(tester).Restart();
                    Say("restarting");
                    break;
                case "boot":
                    NoMore();
                    Connected(tester).Bootloader();
                    Say("in the USB bootloader ( DFU ): write a firmware, or unplug and plug the board");
                    break;
            }
            if (save != null)
            {
                Directory.CreateDirectory(Scope.Folder);
                var file = Path.Combine(Scope.Folder, save + ".txt");
                File.WriteAllText(file, output.ToString());
                Console.WriteLine("saved to " + file);
            }
            return 0;
        }
        catch (ScopeException e)
        {
            Console.WriteLine("error: " + e.Message);
            return 1;
        }
    }

    static Tester Connected(Tester t)
    {
        t.Connect();
        return t;
    }

    static void Calibration(Tester tester, List<string> words, Action<string> say, Action<string> doing)
    {
        var what = words.Count > 1 ? words[1].ToLowerInvariant() : "show";
        var meter = tester.Meter;
        Connected(tester);
        switch (what)
        {
            case "joined":
                meter.CalibrateJoined(doing);
                say(tester.Calibration!.ToString());
                break;
            case "open":
                meter.CalibrateOpen(doing);
                say(tester.Calibration!.ToString());
                break;
            case "show":
                say(meter.Calibrated ? "calibrated; per probe TP1 TP2 TP3, pairs TP1-TP2 TP1-TP3 TP2-TP3" : "not calibrated: zeros mean nominal values");
                say(tester.Calibration!.ToString());
                break;
            case "save" when words.Count > 2:
                File.WriteAllText(words[2], tester.Calibration!.ToString() + "\n");
                say("saved to " + words[2]);
                break;
            case "load" when words.Count > 2:
            {
                if (!File.Exists(words[2]))
                    throw new ScopeException($"no file {words[2]}", "cal save <file> writes one");
                var c = new TesterCalibration();
                var fields = c.Fields.ToDictionary(f => f.Name, f => f.Values);
                foreach (var line in File.ReadAllLines(words[2]))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 0)
                        continue;
                    if (parts.Length != 4 || !fields.TryGetValue(parts[0], out var into))
                        throw new ScopeException($"bad line in {words[2]}: {line}", "a name and three numbers, as cal save writes them");
                    for (var i = 0; i < 3; i++)
                        into[i] = double.TryParse(parts[i + 1], CultureInfo.InvariantCulture, out var x) ? x : throw new ScopeException($"not a number: {parts[i + 1]}");
                }
                tester.WriteCalibration(c);
                say("written into the tester");
                break;
            }
            default:
                throw new ScopeException("cal joined | open | show | save <file> | load <file>", "see tester help");
        }
    }

    static TP.SampleTime ParseSample(string text) => Enum.TryParse<TP.SampleTime>(text, true, out var s) && Enum.IsDefined(s) && !char.IsDigit(text[0])
        ? s : throw new ScopeException($"bad value sample={text}", "sample=" + string.Join('|', Enum.GetNames<TP.SampleTime>()).ToLowerInvariant());

    /// <summary>"h100", "l680+h470k", "a1.5", "z".</summary>
    static Drive ParseDrive(string text, Func<double> meterVdda)
    {
        var d = Drive.Z;
        foreach (var part in text.ToLowerInvariant().Split('+'))
            d = part switch
            {
                "z" => d,
                "h100" => d with { R100 = TP.Drive.High }, "l100" => d with { R100 = TP.Drive.Low },
                "h680" => d with { R680 = TP.Drive.High }, "l680" => d with { R680 = TP.Drive.Low },
                "h470k" => d with { R470k = TP.Drive.High }, "l470k" => d with { R470k = TP.Drive.Low },
                _ when part.Length > 1 && part[0] == 'a' && double.TryParse(part.TrimStart('a').TrimEnd('v'), CultureInfo.InvariantCulture, out var volts) =>
                    d with { R470k = TP.Drive.Analog, Dac = (int)Math.Round(Math.Clamp(volts / meterVdda(), 0, 1) * 4095) },
                _ => throw new ScopeException($"unknown drive {part}", "z h100 l100 h680 l680 h470k l470k a<volts>"),
            };
        return d;
    }
}
