// What only the 2C53T has beside its oscilloscope: the multimeter, the screen and the power settings, the backlight, the
// keys, the buzzer, the settings store, the custom generator wave and the power, as typed methods for scripts and as
// words of the command line. A new firmware is sent and installed by F2c53t.Firmware.cs.

using System.Diagnostics;
using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C53T_;
using On = org.unirail.AdHocScope.FNIRSI2C53TLink.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.FNIRSI2C53TLink;

namespace AdHocScope;

public sealed partial class F2c53t
{
    readonly List<F.Done.Action> done = [];
    byte[]? table; // the custom wave the instrument holds, as it told it last

    static void RegisterCommands()
    {
        On.FNIRSI2C53T_Done.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.done.Add(p.action));
        On.FNIRSI2C53T_Problem.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.problems.Add(p.code));
        On.FNIRSI2C53T_GeneratorWave.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.table = p._table);
    }

    // ------------------------------------------------------------------------------------------- actions

    /// <summary>An action that the instrument answers with Done or Problem.</summary>
    void Act(F.Done.Action action, Func<L.Connection, bool> send, double milliseconds) => Setting(() =>
    {
        Connect();
        int ended, refused;
        lock (gate)
            (ended, refused) = (done.Count, problems.Count);
        Send(send);
        if (!Wait(() => problems.Count > refused || done.IndexOf(action, ended) >= 0, milliseconds))
            throw new ScopeException($"the instrument does not answer {action}", "see: s");
        lock (gate)
            if (problems.Count > refused)
                throw new ScopeException(Why(problems[^1]), "see: s");
    });

    /// <summary>
    /// Measures the code of 0 V of every range of both inputs and keeps it in the instrument. Both probes must be
    /// shorted to their ground clips: the caller asks the person first.
    /// </summary>
    public void AutoZero()
    {
        Screen(F.DeviceMode.Scope);
        Act(F.Done.Action.AutoZero, c => L.Actor0.Start.send_AutoZero(c), 300_000);
        Refresh();
        Changed();
    }

    /// <summary>The settings are stored in the instrument now.</summary>
    public void SaveSettings() => Act(F.Done.Action.SaveSettings, c => L.Actor0.Start.send_SaveSettings(c), 5000);

    /// <summary>Settings of the factory.</summary>
    public void ResetSettings()
    {
        Act(F.Done.Action.ResetSettings, c => L.Actor0.Start.send_ResetSettings(c), 5000);
        Refresh();
        Changed();
    }

    /// <summary>Stops or goes on with the acquisition.</summary>
    public void Run(bool running)
    {
        Connect();
        Change(new F.Trigger { running = running });
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>A key of the front panel. The firmware does not take Power from a computer.</summary>
    public void PressKey(F.Key key) => Setting(() =>
    {
        if (key == F.Key.Power)
            throw new ScopeException("the firmware does not take the Power key from a computer", "po");
        Connect();
        var p = new F.PressKey { key = key };
        Send(c => L.Actor0.Start.send(p, c));
        Thread.Sleep(150); // the instrument takes the keys one by one
        Refresh();
        Changed();
    });

    /// <summary>The buzzer, 10 .. 2000 ms.</summary>
    public void Beep(int milliseconds = 200)
    {
        Connect();
        var p = new Packs.Beep { duration_ms = (ushort)Math.Clamp(milliseconds, 10, 2000) };
        Send(c => L.Actor0.Start.send(p, c));
    }

    /// <summary>Switches the instrument off; only its Power key switches it on again.</summary>
    public void PowerOff()
    {
        Connect();
        Send(c => L.Actor0.Start.send_PowerOff(c));
        Thread.Sleep(200);
    }

    /// <summary>The light of the screen, 0 .. 100 %; 0 - dark until a key is pressed. It is not kept over a power off.</summary>
    public void Light(int percent)
    {
        var p = new F.Backlight { percent = (byte)Math.Clamp(percent, 0, 100) };
        Ask(F.Backlight.__id_, c => L.Actor0.Start.send(p, c));
    }

    /// <summary>One period of the waveform "custom" of the generator: 256 codes, 0 .. 255 = lowest .. highest.</summary>
    public void Table(byte[] period)
    {
        if (period.Length != F.GEN_TABLE)
            throw new ScopeException($"the table is {period.Length} values", $"it is {F.GEN_TABLE} of them, 0..255");
        Connect();
        var p = new F.GeneratorWave();
        p.table(period);
        Send(c => L.Actor0.Start.send(p, c));
        Change(new F.Generator { waveform = F.Waveform.Custom, on = true });
    }

    /// <summary>The waveform "custom" from a function of the phase 0 .. 1 that returns -1 .. 1.</summary>
    public void Table(Func<double, double> shape) =>
        Table([.. Enumerable.Range(0, F.GEN_TABLE).Select(i => (byte)Math.Round((Math.Clamp(shape(i / (double)F.GEN_TABLE), -1, 1) + 1) * 127.5))]);

    /// <summary>Tells what changes on the instrument ( keys pressed on it, battery ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Refresh();
        string Now() => Settings() + "\n" + SupplyText();
        Subscribe(new() { settings = true, health = true });
        try
        {
            var seen = Now();
            told(seen);
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                Busy.Sleep(100);
                if (broken != null)
                    throw new ScopeException("link: " + broken, Again);
                var now = Now();
                if (now == seen)
                    continue;
                var before = seen.Split('\n').ToHashSet();
                told(Units.Fixed(clock.Elapsed.TotalSeconds, 1) + "s: " + string.Join("\n  ", now.Split('\n').Where(l => !before.Contains(l))));
                seen = now;
            }
        }
        finally
        {
            if (broken == null)
                Subscribe(new() { health = false }); // the settings stay: what is cached follows the keys
        }
    }

    // ------------------------------------------------------------------------------------------- the words

    public override string Extras => """
        a [ch1|ch2|both|d0|d1]                auto: range, time base and level for what is on the input, then a capture
        zr [confirm=yes]                      zero calibration: both probes shorted to their ground clips first, some
                                              seconds; kept in the instrument. Without confirm=yes only says what it does
        fo                                    force: a capture now, whatever the trigger says
        x / r                                 stop / run: hold the capture / go on
        vw [scope|meter|gen|settings]         view: what the instrument shows
        vt <1|2> [on=on|off] [range=0..9 | vdiv=500mV]                  vertical: one input
              [coupling=dc|ac] [probe=1|10] [input=analog|logic]
        tb [0..20] [column=n]                 timebase: the time bases and their rates; column: of the screen where the
              trigger is ( 160 middle )
        cb                                    calibration: volts per code of every range, as the instrument told them
        th d0|d1 <V|mid>                      threshold: where the computer cuts a logic line ( or: d0=1.4V d1=auto )
        mt [mode] [view=big|graph|stats|fuse|limits] [hold=on|off]      meter: one reading
              [rel=on|off] [save=name]        mode: dcv acv dcma dca acma aca res cont diode cap temp
        mt auto                               the meter chooses its function
        ml <s> [every=1] [mode=] [save=name]  meter log: min, mean, max of every interval
        mo <name>                             a kept recording or reading of the meter
        pn [screen=scope|meter|generator|settings]                      panel: the screen of the instrument
              [view=time|spectrum|split|waterfall|xy] [active=1|2]
              [math=on|off] [mathop=add|subtract|multiply|invertch1|invertch2] [persist=on|off] [bars=always|auto|off]
              [theme=darkblue|classicgreen|highcontrast|nightred] [autooff=never|5|10|15|30|60] [startup=scope|meter]
              [brightness=0..100]             backlight of the screen ( or: lt <n> )
        tl <file>                             table of the custom generator wave: 256 values 0..255 ( text ), then
              se wave=custom gen=1k
        kp <CH1|CH2|Move|Select|Trigger|Prm|Auto|Save|Menu|Up|Down|Left|Right|Ok> ...      press keys of the instrument
        be [ms] / po                          beep / power off
        ss [confirm=yes]                      save the settings: they are kept in the instrument
        rt [confirm=yes]                      reset the settings to the factory ones; ss, rt without confirm=yes only say
                                              what they would do
        he / mn <s>                           health ( battery ) / monitor what changes on the instrument ( its keys, battery )
        fw <file> [confirm=yes]               firmware: a new one ( firmware.bin ) over the link into a slot, installed, a
              restart; without confirm=yes: the image is checked and what would happen is said
        """;

    public override string ApiExtras => """

        The 2C53T has more: using var g = Instrument.Open<F2c53t>();
            g.ReadMeter(mode)  g.LogMeter(seconds, every)  g.SaveLog("name", log)  g.LoadMeter("name")  g.SetMeter(...)  g.MeterAutoSelect()
            g.ForceNow()  g.Run(false)  g.Threshold(0, 1.4)  g.Light(50)  g.SaveSettings()  g.ResetSettings()  g.AutoZero()
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            g.Table(byte[256])  g.Table(phase => Math.Sin(2 * Math.PI * phase))          // custom generator wave
            g.PressKey(org.unirail.AdHocScope.Viewer.FNIRSI2C53T_.Key.Auto)  g.Beep(ms)  g.PowerOff()  g.Monitoring(seconds, line => ...)
            g.Change(pack)  g.Subscribe(pack)   g.Vertical(0)  g.Horizontal  g.Trigger  g.Generator  g.Meter  g.Panel  g.Supply  g.Identity
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            the inputs are "ch1" "ch2"; the lines "d0" "d1" are the same inputs above a threshold: they come with logic=on
        """;

    static T Named<T>(string value, string key) where T : struct, Enum =>
        Enum.TryParse<T>(value, true, out var v) && Enum.IsDefined(v) && !int.TryParse(value, out _) ? v :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', Enum.GetNames<T>()).ToLowerInvariant()}");

    static readonly string[] AutoOffs = ["never", "5", "10", "15", "30", "60"];

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var typed = Codes.Line(string.Join(' ', words.Take(2).Prepend(name))).Split(' ')[0]; // the code, to say back
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", $"see h {typed}");
        void Done()
        {
            if (values.Count > 0)
                throw new ScopeException($"{typed}: unknown {string.Join(' ', values.Keys.Select(k => k + "="))}", $"see h {typed}");
        }
        int Whole(string text, string what) => int.TryParse(text, CultureInfo.InvariantCulture, out var n) ? n : throw new ScopeException($"{typed}: bad {what} {text}", "a whole number");
        bool Switch(string text, string key) => OneOf(text, ["off", "on"], key) == 1;

        // the words other instruments have for the same
        if (name == "channel")
            name = "vertical";
        if (name == "horizontal")
            name = "timebase";

        switch (name)
        {
            case "autozero" or "zero":
                if (!FirmwareImage.ForGood(values, typed, "zeroes every range of both inputs and keeps the result in the instrument",
                        "both probes are to be shorted to their ground clips first: ask the person; the zero kept before is replaced"))
                    return true;
                AutoZero();
                Console.WriteLine("zero measured and kept");
                return true;
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "stop" or "run":
                Done();
                Run(name == "run");
                Console.WriteLine(State());
                return true;
            case "view":
            {
                Done();
                var screen = words.Count == 0 ? null : words[0].ToLowerInvariant() == "gen" ? "generator" : words[0];
                return Command("panel", [], screen == null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["screen"] = screen });
            }
            case "vertical":
                VerticalWords(Word(0, "the input, 1 or 2"), Key("on"), Key("range"), Key("vdiv"), Key("coupling"), Key("probe"), Key("input"), Done);
                return true;
            case "timebase":
            {
                var column = Key("column");
                Done();
                Refresh();
                if (words.Count > 0 || column != null)
                {
                    var p = new F.Horizontal();
                    if (words.Count > 0)
                        p.time_base = Whole(words[0], "time base") is var code and >= 0 and < F.TIMEBASES ? (byte)code : throw new ScopeException($"bad time base {words[0]}", "0 .. 20");
                    if (column != null)
                        p.trigger_column = Math.Clamp(Whole(column, "column"), ColumnMin, ColumnMax);
                    Change(p);
                }
                var rates = Rates;
                for (var code = 0; code < rates.Length; code++)
                    if (rates[code] > 0)
                        Console.WriteLine($"{(code == Horizontal.time_base ? '*' : ' ')}{code,2}  {Units.Si(rates[code], "S/s", 3),-9} {Units.Si(Record1024 / rates[code], "s", 3)} a capture");
                Console.WriteLine($"trigger column {Horizontal.trigger_column}{(Identity!.own_fpga ? "" : " ( stock FPGA: it moves the picture on the instrument, the trigger stays in the middle )")}");
                return true;
            }
            case "calibration":
            {
                Done();
                Refresh();
                Console.WriteLine("range  ch1                 ch2                 known        zero ch1  ch2 ( code of 0 V; - not measured, see zr )");
                var known = Identity!._calibration; // how good the gain of a range is known
                string Code(int channel, int r) => Measured(channel, r) is { } z ? Units.Fixed(z, 1) : "-"; // the code of 0 V
                for (var r = 0; r < F.RANGES; r++)
                {
                    string Text(int channel) => Calibrated(channel, r) is var per && per > 0 ? (per * 1000).ToString("0.####", CultureInfo.InvariantCulture) + " mV/code" : "not calibrated";
                    Console.WriteLine($"{r,5}  {Text(0),-19} {Text(1),-19} {(known != null && r < known.Count ? known[r].ToString().ToLowerInvariant() : "?"),-12} {Code(0, r),8} {Code(1, r),4}");
                }
                return true;
            }
            case "threshold":
            {
                var lines = new[] { Key("d0"), Key("d1") };
                Done();
                if (words.Count > 0) // threshold d0 <V|mid>, as other instruments take it
                {
                    var text = Word(1, "the volts, or mid").ToLowerInvariant();
                    lines[InputLines.InputOf(words[0])] = text == "mid" ? "auto" : text;
                }
                for (var line = 0; line < 2; line++)
                    if (lines[line] is { } t)
                        Threshold(line, t == "auto" ? null : Units.Parse(t, 'v', "d" + line));
                Console.WriteLine($"d0={ThresholdText(0)} d1={ThresholdText(1)}");
                return true;
            }
            case "meter":
                MeterWords(words, Key, Done, Word);
                return true;
            case "panel":
            {
                var p = new F.Panel(); // every field absent: only those set here travel
                var any = false;
                if (Key("screen") is { } screen) (p.mode, any) = (Named<F.DeviceMode>(screen, "screen"), true);
                if (Key("view") is { } view) (p.view, any) = (Named<F.ScopeView>(view, "view"), true);
                if (Key("active") is { } active) (p.active, any) = ((Packs.TwoChannels)OneOf(active, ["1", "2"], "active"), true);
                if (Key("math") is { } math) (p.math, any) = (Switch(math, "math"), true);
                if (Key("mathop") is { } op) (p.math_op, any) = (Named<F.MathOp>(op, "mathop"), true);
                if (Key("persist") is { } persist) (p.persistence, any) = (Switch(persist, "persist"), true);
                if (Key("bars") is { } bars) (p.bars, any) = (Named<F.Bars>(bars, "bars"), true);
                if (Key("theme") is { } theme) (p.theme, any) = (Named<F.Theme>(theme, "theme"), true);
                if (Key("autooff") is { } off) (p.auto_off, any) = ((F.AutoOff)OneOf(off, AutoOffs, "autooff"), true);
                if (Key("startup") is { } startup) (p.startup, any) = (Named<F.StartupMode>(startup, "startup"), true);
                var light = Key("brightness");
                Done();
                Connect();
                if (light != null)
                    Light(Whole(light, "brightness"));
                if (any)
                    Change(p);
                else
                    Refresh();
                Console.WriteLine(PanelText() + (light != null ? $" brightness={Backlight.percent}" : ""));
                return true;
            }
            case "light":
                Done();
                Light(Whole(Word(0, "the per cent"), "per cent"));
                Console.WriteLine($"light {Backlight.percent}%");
                return true;
            case "table":
            {
                Done();
                var file = Word(0, "a file of 256 numbers 0..255");
                if (!File.Exists(Scope.Local(file)))
                    throw new ScopeException($"no file {file}", "numbers separated by spaces, commas or lines");
                Table(File.ReadAllText(file).Split([' ', ',', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .Select(w => byte.TryParse(w, CultureInfo.InvariantCulture, out var x) ? x : throw new ScopeException($"not 0..255: {w}")).ToArray());
                Console.WriteLine(State());
                return true;
            }
            case "key":
            {
                Done();
                Word(0, "the key");
                var keys = words.Select(w => Named<F.Key>(w, "key")).ToArray(); // all are read before one is pressed
                foreach (var key in keys)
                    PressKey(key);
                Console.WriteLine(Settings());
                return true;
            }
            case "beep":
                Done();
                Beep(words.Count > 0 ? Whole(words[0], "ms") : 200);
                Refresh(); // a beep has no answer: this one tells that the link took it
                Console.WriteLine("beep sent");
                return true;
            case "poweroff":
                if (!FirmwareImage.ForGood(values, typed, "switches the instrument off", "only the person can switch it on again, by its power key; settings not stored may be lost"))
                    return true;
                PowerOff();
                Console.WriteLine("the instrument is switching off");
                return true;
            case "settings":
            {
                var what = Word(0, "ss ( save ) or rt ( reset )");
                if (what is not ("save" or "reset"))
                    throw new ScopeException("ss ( save ), or rt ( reset )");
                if (!FirmwareImage.ForGood(values, typed, what == "save" ? "keeps the present settings in the instrument: it starts with them" :
                        "puts the factory settings in place of those of the instrument",
                        what == "save" ? "the settings kept before are replaced" : "u does not take it back"))
                    return true;
                if (what == "save")
                    SaveSettings();
                else
                    ResetSettings();
                Console.WriteLine(what == "save" ? "kept in the instrument" : State());
                return true;
            }
            case "health":
                Done();
                Refresh();
                Console.WriteLine(SupplyText());
                return true;
            case "firmware":
                return FirmwareCommand(words, values);
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            default:
                return false;
        }
    }

    void VerticalWords(string input, string? on, string? range, string? vdiv, string? coupling, string? probe, string? kind, Action done)
    {
        var channel = input.ToLowerInvariant() switch
        {
            "1" or "ch1" => 0, "2" or "ch2" => 1,
            var other => throw new ScopeException($"no input {other}", "1 or 2"),
        };
        done();
        Refresh();
        var v = new F.Vertical { channel = (Packs.TwoChannels)channel };
        var any = false;
        var probed = vertical[channel].probe;
        if (on != null)
            (v.enabled, any) = (OneOf(on, ["off", "on"], "on") == 1, true);
        if (probe != null)
        {
            probed = probe switch { "1" => Packs.Probe.X1, "10" => Packs.Probe.X10, _ => throw new ScopeException($"bad value probe={probe}", "1 or 10") };
            (v.probe, any) = (probed, true);
        }
        if (range != null)
            (v.Range, any) = (int.TryParse(range, CultureInfo.InvariantCulture, out var r) && r is >= 0 and < F.RANGES ? (byte)r :
                throw new ScopeException($"bad value range={range}", "0 .. 9, see cb"), true);
        else if (vdiv != null)
        {
            // the narrowest range whose division is not smaller than asked
            var division = Units.Parse(vdiv, 'v', "vdiv");
            var best = 0;
            while (best < F.RANGES - 1 && PerCode(channel, best) * FactorOf(probed) * F.CODES_PER_DIV < division * 0.99)
                best++;
            (v.Range, any) = ((byte)best, true);
        }
        if (coupling != null)
            (v.coupling, any) = (OneOf(coupling, ["dc", "ac"], "coupling") == 1 ? Packs.CouplingDcAc.AC : Packs.CouplingDcAc.DC, true);
        if (kind != null)
            (v.input, any) = (Named<F.InputKind>(kind, "input"), true);
        if (any)
            Change(v);
        Console.WriteLine(InputText(channel));
    }

    void MeterWords(IReadOnlyList<string> words, Func<string, string?> key, Action done, Func<int, string, string> word)
    {
        var first = words.Count > 0 ? words[0].ToLowerInvariant() : "";
        var save = key("save") ?? key("name");
        switch (first)
        {
            case "log":
            {
                var every = key("every");
                var mode = key("mode");
                done();
                var log = LogMeter(Units.Parse(word(1, "the seconds"), 's', "seconds"), every != null ? Units.Parse(every, 's', "every") : 1,
                    mode != null ? ModeOf(mode) : null);
                if (save != null)
                    SaveLog(save, log);
                Console.WriteLine(log);
                return;
            }
            case "load" or "show":
                done();
                Console.WriteLine(LoadMeter(word(1, "a name")));
                return;
            case "auto":
                done();
                MeterAutoSelect();
                break;
            default:
            {
                var mode = first.Length > 0 ? first : key("mode");
                var view = key("view");
                var hold = key("hold");
                var relative = key("rel");
                done();
                SetMeter(mode != null ? ModeOf(mode) : null, view != null ? Named<F.MeterView>(view, "view") : null,
                    hold != null ? OneOf(hold, ["off", "on"], "hold") == 1 : null, relative != null ? OneOf(relative, ["off", "on"], "rel") == 1 : null);
                break;
            }
        }
        var reading = ReadMeter();
        if (save != null)
            SaveReading(save, reading);
        Console.WriteLine(reading);
    }

    /// <summary>The screen, the power and the startup settings as words.</summary>
    public string PanelText() =>
        ($"screen={Panel.mode} view={Panel.view} active={(Panel.active == Packs.TwoChannels.CH2 ? 2 : 1)} math={OnOff(Panel.math)} mathop={Panel.math_op} " +
         $"persist={OnOff(Panel.persistence)} bars={Panel.bars} theme={Panel.theme} autooff={AutoOffs[(int)Panel.auto_off]} startup={Panel.startup}").ToLowerInvariant();
}
