// What only the DSO-510 has: its own measurements, the keys, the drive, the panel and the rest, as typed methods for
// scripts and as words of the command line. The firmware update is in Dso510.Firmware.cs. Left out on purpose: the page
// update and the pairing of the network port ( the web page has neither ).

using System.Globalization;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO510_;
using On = org.unirail.AdHocScope.DSO510Link.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.DSO510Link;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO510;

namespace AdHocScope;

/// <summary>The measurements the instrument makes itself; null - it could not make that one.</summary>
public sealed record Reading(double? Frequency, double? Duty, double? Max, double? Min, double? Amplitude, double? Rms, double? Average)
{
    public override string ToString()
    {
        double? period = Frequency > 0 ? 1 / Frequency : null;
        static string Time(double? t) => t is { } s ? Units.Si(s, "s") : "-";
        static string Per(double? x) => x is { } p ? Units.Fixed(p * 100, 1) + "%" : "-";
        static string V(double? x) => x is { } v ? Units.Volts(v) : "-";
        return $"f={(Frequency is { } f ? Units.Si(f, "Hz", 6) : "-")} period={Time(period)} duty={Per(Duty)} high={Time(Duty * period)} " +
               $"max={V(Max)} min={V(Min)} pp={V(Max - Min)} ampl={V(Amplitude)} rms={V(Rms)} avg={V(Average)}";
    }
}

/// <summary>A capture file on the drive of the instrument.</summary>
public sealed record DriveFile(int Number, int Bytes);

public sealed partial class Dso510
{
    Reading? reading;
    (D.Done.Action Action, int File)? done;
    D.Problem.Code? problem;
    Packs.Captures? listed;
    byte[]? data;

    static void RegisterCommands()
    {
        On.DSO510_Measurements.handlers += (p, c, _) =>
        {
            // the groups hold numbers in units of their own: 100 uV, per mille
            var (t, e, l) = (p.timing, p.extremes, p.levels);
            var r = new Reading(
                t.frequency_hz_hasValue ? t.frequency_hz : null,
                t.duty_percent_hasValue ? t.duty_percent / 1000.0 : null,
                e.max_v_hasValue ? e.max_v / 1e4 : null,
                e.min_v_hasValue ? e.min_v / 1e4 : null,
                l.amplitude_v_hasValue ? l.amplitude_v / 1e4 : null,
                p.rms_v_hasValue ? p.rms_v.Units / 1e4 : null,
                l.average_v_hasValue ? l.average_v / 1e4 : null);
            c.Owner?.Heard(p.__id, o => o.reading = r);
        };
        // Done and Problem answer the commands; the header of Done is the number of the file it made or deleted
        On.DSO510_Done.handlers += (p, file, c, _) =>
        {
            var number = file.file_number();
            c.Owner?.Heard(D.Done.__id_, o => o.done = (p.action, number));
        };
        On.DSO510_Problem.handlers += (p, c, _) => c.Owner?.Heard(D.Problem.__id_, o => o.problem = p.code);
        On.Captures.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.listed = p);
        On.CaptureData.handlers += (p, _, c, _) => c.Owner?.Heard(p.__id, o => o.data = ((DriveData)p).Bytes);
    }

    // ------------------------------------------------------------------------------------------- actions

    static readonly Dictionary<D.Problem.Code, string> Problems = new()
    {
        [D.Problem.Code.NoCapture] = "there is no capture on screen", [D.Problem.Code.DriveFull] = "the drive of the instrument is full",
        [D.Problem.Code.DriveBusy] = "a computer is writing the drive", [D.Problem.Code.DriveError] = "the drive of the instrument failed",
        [D.Problem.Code.NoSuchFile] = "no such file on the drive", [D.Problem.Code.ZeroFailed] = "auto zero did not finish",
        [D.Problem.Code.AdcTimeout] = "a capture did not complete", [D.Problem.Code.Busy] = "the instrument is busy",
        [D.Problem.Code.BadImage] = "the firmware image is damaged or not for this instrument",
        [D.Problem.Code.UsbOnly] = "only over the USB cable",
    };

    /// <summary>Sends a command and waits for the answer; a Problem from the instrument is thrown.</summary>
    void Answered(Func<L.Connection, bool> send, Func<bool> answer, double milliseconds)
    {
        Connect();
        lock (gate)
            (done, problem) = (null, null);
        Send(send);
        if (!Wait(() => problem != null || answer(), milliseconds))
            throw new ScopeException("the instrument does not answer", "look at its screen: a menu or a message may hold it");
        if (problem is { } p)
            throw new ScopeException(Problems.GetValueOrDefault(p) ?? $"the instrument refuses: {p}",
                p == D.Problem.Code.Busy ? "a stream or another file is in the way: repeat later" : "");
    }

    int Do(D.Done.Action action, Func<L.Connection, bool> send, double milliseconds = 10_000) => Setting(() =>
    {
        Answered(send, () => done?.Action == action, milliseconds);
        return done!.Value.File;
    });

    /// <summary>The Auto key: the instrument picks range and time base itself.</summary>
    public void AutoSet() => Do(D.Done.Action.AutoSet, c => L.Actor0.Start.send_AutoSet(c), 30_000);

    /// <summary>Zero of every range, one to two minutes; the probe tip must be shorted to the ground clip.</summary>
    public void AutoZero() => Do(D.Done.Action.AutoZero, c => L.Actor0.Start.send_AutoZero(c), 300_000);

    /// <summary>The settings are kept in the flash of the instrument.</summary>
    public void SaveSettings() => Do(D.Done.Action.SaveSettings, c => L.Actor0.Start.send_SaveSettings(c));

    /// <summary>Settings of the factory.</summary>
    public void ResetSettings()
    {
        Do(D.Done.Action.ResetSettings, c => L.Actor0.Start.send_ResetSettings(c));
        wantedLevel = null;
        Refresh();
    }

    /// <summary>Stores the capture on the screen to the drive of the instrument; the number of its file.</summary>
    public int SaveToDrive() => Do(D.Done.Action.SaveCapture, c => L.Actor0.Start.send_SaveCapture(c), 20_000);

    public void DeleteDrive(int number)
    {
        var n = Number(number);
        Do(D.Done.Action.DeleteCapture, c => L.Actor0.Start.send_DeleteCapture(n, c));
    }

    static ushort Number(int file) => file is > 0 and <= ushort.MaxValue ? (ushort)file : throw new ScopeException($"no file {file}", "see: dv");

    /// <summary>The capture files of the drive, the newest first, and its free bytes.</summary>
    public (IReadOnlyList<DriveFile> Files, long Free) ListDrive()
    {
        var files = new Listed<DriveFile>();
        ushort below = 0; // 0: from the newest
        while (true)
        {
            lock (gate)
                listed = null;
            var from = below;
            Answered(c => L.Actor0.Start.send_ListCaptures(from, c), () => listed != null, 10_000);
            var page = listed!;
            foreach (var f in page._files ?? [])
                files.Add(new DriveFile(f.file_number, f.bytes));
            if (page.older == 0 || page._files is not { Count: > 0 })
                return (files, page.free_bytes);
            below = page._files[^1].file_number;
        }
    }

    /// <summary>The bytes of one file of the drive: a data file of the common format.</summary>
    public byte[] ReadDrive(int number)
    {
        var n = Number(number);
        lock (gate)
            data = null;
        Answered(c => L.Actor0.Start.send_ReadCapture(n, c), () => data != null, 20_000);
        return data!;
    }

    /// <summary>A file of the drive kept on the computer under a name, and read.</summary>
    public Capture FetchDrive(int number, string? name = null)
    {
        name ??= "drive-" + number;
        var path = PathOf(name);
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(path, ReadDrive(number));
        return Load(name);
    }

    /// <summary>A key of the instrument pressed, short or long.</summary>
    public void PressKey(D.Key key, bool longPress = false) => Setting(() =>
    {
        Connect();
        var p = new D.PressKey { key = key, press = longPress ? Packs.Press.Long : Packs.Press.Short };
        Send(c => L.Actor0.Start.send(p, c));
        Thread.Sleep(400); // the instrument takes the keys of its queue one at a time
        Refresh();
        Forget();
    });

    /// <summary>The buzzer, 10 .. 2000 ms.</summary>
    public void Beep(int milliseconds = 100)
    {
        Connect();
        var p = new Packs.Beep { duration_ms = (ushort)Math.Clamp(milliseconds, 10, 2000) };
        Send(c => L.Actor0.Start.send(p, c));
    }

    public void PowerOff()
    {
        Connect();
        Send(c => L.Actor0.Start.send_PowerOff(c));
        Thread.Sleep(200);
        Leave();
        left = true;
    }

    /// <summary>Stops or goes on with the acquisition, as the Run key.</summary>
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

    // ------------------------------------------------------------------------------------------- measurements, generator, watching the panel

    /// <summary>The measurements the instrument makes itself, that many in a row.</summary>
    public Listed<Reading> Readings(int count = 1, double waitSeconds = 5)
    {
        Connect();
        if (Subscription.samples != D.StreamRate.Off)
            StopStream();
        var list = new Listed<Reading>();
        lock (gate)
            reading = null;
        Subscribe(new() { measurements = true });
        try
        {
            while (list.Count < count)
            {
                if (!Wait(() => reading != null, waitSeconds * 1000 + Window * 2))
                    break;
                lock (gate)
                {
                    list.Add(reading!);
                    reading = null;
                }
            }
        }
        finally
        {
            if (broken == null)
                Subscribe(new() { measurements = false });
        }
        return list.Count > 0 ? list : throw new ScopeException("no measurements came", "with trig=normal there may be no trigger: se trig=auto");
    }

    /// <summary>One period of the waveform "custom" of the generator: 256 codes, 0 .. 255 = low .. high of the swing.</summary>
    public void Table(byte[] period)
    {
        if (period.Length != D.GEN_TABLE)
            throw new ScopeException($"the table is {period.Length} values", $"it is {D.GEN_TABLE} of them, 0..255");
        var g = new D.Generator { waveform = D.Waveform.Custom, on = true };
        g.table(period);
        Change(g);
    }

    /// <summary>The waveform "custom" from a function of the phase 0 .. 1 that returns -1 .. 1.</summary>
    public void Table(Func<double, double> shape) =>
        Table([.. Enumerable.Range(0, D.GEN_TABLE).Select(i => (byte)Math.Round((Math.Clamp(shape(i / (double)D.GEN_TABLE), -1, 1) + 1) * 127.5))]);

    /// <summary>
    /// The frequency response of a circuit between the generator and the input: a sine of each frequency, its swing at
    /// the input ( Out ) against the swing set ( In ). No phase: the instrument has one input.
    /// </summary>
    public override SweepPoint[] Sweep(double from, double to, int points = 10, string input = "ch1", string output = "ch1")
    {
        if (!(from >= 1 && to >= from && to <= Highest && points is >= 1 and <= 1000))
            throw new ScopeException($"cannot sweep {points} points from {from} to {to} Hz", "1Hz <= from <= to <= 50kHz, 1 .. 1000 points");
        Refresh();
        var (wave, hz0, on, amplitude) = (Generator.waveform, Generator.frequency_hz, Generator.on, Generator.amplitude_dv);
        var result = new List<SweepPoint>();
        try
        {
            Set(new() { Wave = "sine", Trigger = "auto", Source = "ch1" });
            var set = Generator.amplitude_dv / 10.0;
            for (var i = 0; i < points; i++)
            {
                var wanted = points > 1 ? from * Math.Pow(to / from, (double)i / (points - 1)) : from;
                // eight periods in the capture
                Set(new() { Gen = wanted, Span = 8 / Math.Round(Math.Max(1, wanted)) });
                Busy.Sleep(Math.Min(500, 3000 / wanted) + 20);
                Forget();
                var c = Force();
                var (low, high) = Measure.Range(c.Ch1);
                var channel = c.Channels[0];
                var window = channel.High - channel.Low;
                if (high >= channel.High - window / 100 || low <= channel.Low + window / 100 || high - low < window / 5)
                {
                    FitRange("ch1", low, high);
                    c = Force();
                }
                var made = MadeHz > 0 ? MadeHz : wanted;
                var swing = 2 * Measure.Tone(c.Ch1, c.Rate, made).Volts;
                result.Add(new SweepPoint(made, set, swing, 20 * Math.Log10(Math.Max(1e-6, swing) / set), null));
            }
        }
        finally
        {
            if (broken == null)
                Change(new D.Generator { waveform = wave, frequency_hz = hz0, amplitude_dv = amplitude, on = on });
        }
        return [.. result];
    }

    /// <summary>Tells what changes on the instrument ( keys pressed on it, battery ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Connect();
        string Now() => Settings() + $"\nbattery={Units.Fixed(Supply.battery / 1000.0, 2)}V {Supply.battery_percent}%";
        Subscribe(new() { settings = true, health = true });
        try
        {
            var seen = Now();
            told(seen);
            var until = Environment.TickCount64 + (long)(seconds * 1000);
            while (Environment.TickCount64 < until)
            {
                Busy.Sleep(100);
                if (broken != null)
                    throw new ScopeException("link: " + broken, Again);
                var now = Now();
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
                Subscribe(new() { settings = false, health = false });
        }
    }

    // ------------------------------------------------------------------------------------------- the words

    static readonly string[] AutoOffs = ["never", "5", "10", "30"];
    static readonly string[] Views = ["trace", "spectrum"];

    public override string Extras => """
        fo                                    force: a capture now, whatever the trigger says
        x / r                                 stop: hold the capture / run: go on
        sm <rate>|off                         stream: starts it for every viewer and the recorder / ends it
        vt [vdiv=100mV] [pos=-4..4] [coupling=dc|ac] [probe=1|10] [smoothing=off|low|medium|high]     vertical: the input
        hz [tdiv=1ms] [column=0..299]         horizontal: time of a division ( 50ns..50ms ); column of the screen with the trigger
        lc [inputs=analog|mixed|logic] [threshold=1.6V|mid]     logic: d0 = ch1 through a threshold
        th d0 <V|mid>                         threshold: the same one, as other instruments take it
        tl <file>                             table of a custom generator wave: 256 values 0..255 ( text ), then wave=custom gen=1k
        ms [count]                            measure: what the instrument measures itself
        mn <s>                                monitor: what changes on the instrument ( its keys, battery )
        as / zr [confirm=yes]                 autoset: the Auto key / zero of all ranges ( probe shorted, 1-2 min )
        ss / rt [confirm=yes]                 save the settings in the instrument / settings of the factory
        dv / dw                               drive: the captures on the instrument's own one / it saves the present one
        dg <n> [name] / dd <n> [confirm=yes]  drive: copy one to captures/ / delete it there
                                              zr, ss, rt, dd write for good: without confirm=yes they only say what they would do
        pn [slot1= slot2= slot3=] [autooff=never|5|10|30] [brightness=0..100] [view=trace|spectrum]     panel: its screen
        kp <Power|Run|Up|Down|Mode|Auto|WheelRight|WheelPress|WheelLeft> [long]     key: one of the instrument pressed
        be [ms] / po                          beep: the buzzer / poweroff: switches the instrument off
        he / ne                               health: the battery / network module
        fw <file> [confirm=yes]               firmware: a new one ( APP_DSO-510_*.bin ) over the link, then the instrument restarts;
                                              without confirm=yes: the image is checked and what would happen is said
        """;

    public override string ApiExtras => """

        The DSO-510 has more: using var g = Instrument.Open<Dso510>();
            g.Readings(count)  ( the instrument's own measurements )   g.Monitoring(seconds, line => ...)
            g.AutoSet()  g.AutoZero()  g.SaveSettings()  g.ResetSettings()  g.Run(false)  g.ForceNow()  g.StopStream()
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            g.Table(byte[256])  g.Table(phase => Math.Sin(2 * Math.PI * phase))          // custom generator wave
            g.ListDrive()  g.SaveToDrive()  g.FetchDrive(n, "name")  g.DeleteDrive(n)    // its own drive
            g.PressKey(org.unirail.AdHocScope.Viewer.DSO510_.Key.Run)  g.Beep(ms)  g.PowerOff()
            g.Change(pack)  g.Subscribe(pack)   // the packs of the instrument; State() says them in words
            g.Vertical.volts_div  g.Horizontal.time_div  g.Trigger  g.Generator  g.Logic  g.Panel  g.Supply.battery_percent  g.Identity
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            the one channel is "ch1", the line "d0"; captures on d0 need logic=on
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        var typed = AdHocScope.Codes.All.GetValueOrDefault(name, name); // the code, as it was typed ( here Codes is a method )
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", "see h");
        void Done()
        {
            if (values.Count > 0)
                throw new ScopeException($"{typed}: unknown {string.Join(' ', values.Keys.Select(k => k + "="))}", "see h");
        }
        int Whole(string text, string what) => int.TryParse(text, CultureInfo.InvariantCulture, out var n) ? n : throw new ScopeException($"{typed}: bad {what} {text}", "a whole number");

        // the words other instruments have for the same
        if (name == "channel")
        {
            name = "vertical";
            if (words.Count > 0 && words[0].ToLowerInvariant() is not ("ch1" or "1"))
                throw new ScopeException($"no channel {words[0]}", "the one channel is ch1");
        }
        if (name == "timebase")
        {
            name = "horizontal";
            if (values.Remove("div", out var division))
                values["tdiv"] = division;
        }

        switch (name)
        {
            case "threshold" when words.Count == 2 && words[0].ToLowerInvariant() == "d0":
                Done();
                return Command("logic", [], new Dictionary<string, string> { ["threshold"] = words[1] });
            case "threshold":
                throw new ScopeException("th d0 <V|mid>", "d0 is CH1 as a logic line");
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "stop" or "run":
                Done();
                Run(name == "run");
                Console.WriteLine(State());
                return true;
            case "stream":
                Done();
                Connect();
                if (Word(0, "a rate or off") == "off")
                    StopStream();
                else
                    Subscribe(new() { samples = RateFor(Units.Parse(words[0], 'f', "rate")) });
                Console.WriteLine(State());
                return true;
            case "vertical":
            {
                var p = new D.Vertical();
                var any = false;
                Connect();
                if (Key("probe") is { } probe)
                    (p.probe, any) = (probe switch { "1" => Packs.Probe.X1, "10" => Packs.Probe.X10, _ => throw new ScopeException($"bad value probe={probe}", "1 or 10") }, true);
                if (Key("vdiv") is { } vdiv)
                {
                    var volts = Units.Parse(vdiv, 'v', "vdiv");
                    var factor = p.probe_hasValue ? FactorOf(p.probe) : FactorOf(Vertical.probe);
                    var i = Array.FindIndex(Constants.UV_PER_DIV, uv => Math.Abs(uv / 1e6 * factor / volts - 1) < 0.01);
                    (p.volts_div, any) = (i >= 0 ? (Packs.VoltsDiv)i : throw new ScopeException($"bad value vdiv={vdiv}",
                        "one of " + string.Join(' ', Constants.UV_PER_DIV.Select(uv => Units.Si(uv / 1e6 * factor, "V")))), true);
                }
                if (Key("pos") is { } pos)
                    (p.offset, any) = ((sbyte)Math.Clamp(Math.Round(Units.Parse(pos, 'n', "pos") * D.CODES_PER_DIV), -100, 100), true);
                if (Key("coupling") is { } coupling)
                    (p.coupling, any) = ((Packs.CouplingAcDc)OneOf(coupling, ["ac", "dc"], "coupling"), true);
                if (Key("smoothing") is { } smoothing)
                    (p.smoothing, any) = ((D.Smoothing)OneOf(smoothing, Smoothings, "smoothing"), true);
                Done();
                if (any)
                    Change(p);
                Console.WriteLine(State());
                return true;
            }
            case "horizontal":
            {
                var p = new D.Horizontal();
                var any = false;
                if (Key("tdiv") is { } tdiv)
                {
                    var seconds = Units.Parse(tdiv, 's', "tdiv");
                    var i = Array.FindIndex(Constants.PS_PER_DIV, ps => Math.Abs(ps * 1e-12 / seconds - 1) < 0.01);
                    (p.time_div, any) = (i >= 0 ? (D.TimeDiv)i : throw new ScopeException($"bad value tdiv={tdiv}",
                        "one of " + string.Join(' ', Constants.PS_PER_DIV.Select(ps => Units.Si(ps * 1e-12, "s")))), true);
                }
                if (Key("column") is { } column)
                    (p.trigger_position, any) = ((ushort)Math.Clamp(Whole(column, "column"), 0, Columns - 1), true);
                Done();
                Connect();
                if (any)
                    Change(p);
                Console.WriteLine(State());
                return true;
            }
            case "logic":
            {
                var p = new D.Logic();
                var any = false;
                Connect();
                if (Key("inputs") is { } inputs)
                    (p.inputs, any) = ((Packs.Inputs)OneOf(inputs, InputUses, "inputs"), true);
                if (Key("threshold") is { } threshold)
                    (p.threshold, any) = (threshold == "mid" ? (byte)0 : (byte)Math.Clamp(Math.Round(Units.Parse(threshold, 'v', "threshold") / PerCode + ZeroCode), 1, 255), true);
                Done();
                if (any)
                    Change(p);
                Console.WriteLine(State());
                return true;
            }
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
            case "measure":
                Done();
                foreach (var r in Readings(words.Count > 0 ? Whole(words[0], "count") : 1))
                    Console.WriteLine(r);
                return true;
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "autoset" or "autozero" or "zero":
                if (name == "autoset")
                {
                    Done();
                    AutoSet();
                }
                else
                {
                    if (!FirmwareImage.ForGood(values, typed, "zeroes all ranges and keeps the result in the instrument, 1-2 minutes",
                            "the probe is to be shorted to its ground clip first: ask the person; a signal goes into the zero"))
                        return true;
                    AutoZero();
                }
                wantedLevel = null;
                Refresh();
                Forget();
                Console.WriteLine(Settings());
                return true;
            case "settings":
                var what = Word(0, "ss ( keeps the settings ) or rt ( the factory ones )");
                if (what is not ("save" or "reset"))
                    throw new ScopeException("ss | rt");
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
            case "drive":
                if (words is ["del", ..])
                {
                    var gone = Whole(Word(1, "the number"), "number");
                    if (FirmwareImage.ForGood(values, typed, $"deletes file {gone} of the drive of the instrument",
                            $"it can not be taken back; dg {gone} copies it here first"))
                    {
                        DeleteDrive(gone);
                        Console.WriteLine("deleted");
                    }
                    return true;
                }
                Done();
                switch (words.Count > 0 ? words[0] : "list")
                {
                    case "list":
                    {
                        var (files, free) = ListDrive();
                        foreach (var f in files)
                            Console.WriteLine($"{f.Number,5}  {f.Bytes} bytes");
                        Console.WriteLine($"{files.Count} files, {free / 1024} KB free");
                        break;
                    }
                    case "save":
                        Console.WriteLine($"file {SaveToDrive()}");
                        break;
                    case "get":
                        Console.WriteLine(FetchDrive(Whole(Word(1, "the number"), "number"), words.Count > 2 ? words[2] : null));
                        break;
                    default:
                        throw new ScopeException("dv | dw | dg <n> [name] | dd <n>");
                }
                return true;
            case "panel":
            {
                var p = new D.Panel();
                var any = false;
                D.Measurement Slot(string text) => Enum.TryParse<D.Measurement>(text, true, out var m) ? m :
                    throw new ScopeException($"bad measurement {text}", "one of " + string.Join(' ', Enum.GetNames<D.Measurement>()));
                if (Key("slot1") is { } one)
                    (p.slot1, any) = (Slot(one), true);
                if (Key("slot2") is { } two)
                    (p.slot2, any) = (Slot(two), true);
                if (Key("slot3") is { } three)
                    (p.slot3, any) = (Slot(three), true);
                if (Key("autooff") is { } off)
                    (p.auto_off, any) = ((D.AutoOff)OneOf(off, AutoOffs, "autooff"), true);
                if (Key("brightness") is { } light)
                    (p.brightness, any) = ((byte)Math.Clamp(Whole(light, "brightness"), 0, 100), true);
                if (Key("view") is { } view)
                    (p.view, any) = ((D.ScreenView)OneOf(view, Views, "view"), true);
                Done();
                Connect();
                if (any)
                    Change(p);
                else
                    Refresh();
                Console.WriteLine($"slots {Panel.slot1} {Panel.slot2} {Panel.slot3}, autooff {Panel.auto_off}, brightness {Panel.brightness}, view {Panel.view}");
                return true;
            }
            case "key":
            {
                var key = Enum.TryParse<D.Key>(Word(0, "a key"), true, out var named) && Enum.IsDefined(named) ? named :
                    throw new ScopeException($"no key {words[0]}", "one of " + string.Join(' ', Enum.GetNames<D.Key>()));
                // the Power key switches the instrument off: as po
                if (key == D.Key.Power && !FirmwareImage.ForGood(values, typed, "presses the Power key: the instrument may switch off", "only the person can switch it on again"))
                    return true;
                Done();
                PressKey(key, words.Count > 1 && words[1] == "long");
                Console.WriteLine(Settings());
                return true;
            }
            case "beep":
                Done();
                Beep(words.Count > 0 ? Whole(words[0], "ms") : 100);
                return true;
            case "poweroff":
                if (!FirmwareImage.ForGood(values, typed, "switches the instrument off", "only the person can switch it on again, by its power key; settings not stored may be lost"))
                    return true;
                PowerOff();
                Console.WriteLine("the instrument is switching off");
                return true;
            case "health":
                Done();
                Refresh();
                Console.WriteLine($"battery {Units.Fixed(Supply.battery / 1000.0, 2)}V {Supply.battery_percent}%");
                return true;
            case "firmware":
                return FirmwareCommand(words, values);
            case "network":
            {
                Done();
                Refresh();
                var a = Network.address;
                Console.WriteLine($"{Network.link}, address {(a == 0 ? "-" : $"{a >> 24}.{a >> 16 & 255}.{a >> 8 & 255}.{a & 255}")}, clients {Network.clients}");
                return true;
            }
            default:
                return false;
        }
    }
}
