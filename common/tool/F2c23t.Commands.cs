// What only the 2C23T has: the multimeter, the keys, the drive, the panel and the screens, the sweep and the FM of the
// generator and the rest, as typed methods for scripts and as words of the command line. The firmware update is in
// F2c23t.Firmware.cs.

using System.Diagnostics;
using System.Globalization;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C23T_;
using On = org.unirail.AdHocScope.FNIRSI2C23TLink.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.FNIRSI2C23TLink;

namespace AdHocScope;

public sealed partial class F2c23t
{
    /// <summary>One reading of the multimeter. Value is null when State is not "value" ( open, waiting, ... ).</summary>
    public sealed record MeterSample(double Time, string Function, string State, double? Value, string Unit, bool Ac = false, bool Continuity = false)
    {
        (double Factor, string Unit) InBase => Unit switch
        {
            "mV" => (1e-3, "V"), "mA" => (1e-3, "A"), "uA" => (1e-6, "A"), "kOhm" => (1e3, "Ohm"), "MOhm" => (1e6, "Ohm"),
            "nF" => (1e-9, "F"), "uF" => (1e-6, "F"), "mF" => (1e-3, "F"), "None" => (1, ""), _ => (1, Unit),
        };

        /// <summary>The value in V, A, Ohm, F or degrees, for arithmetic over readings of different ranges.</summary>
        public double? Base => Value * InBase.Factor;
        public string BaseUnit => InBase.Unit;
        public string Text => Value is { } v
            ? v.ToString("0.####", CultureInfo.InvariantCulture) + (Unit == "None" ? "" : Unit) + (Ac ? " AC" : "") + (Continuity ? " closed" : "")
            : State;
        public override string ToString() => $"{Function} {Text}";
    }

    /// <summary>Readings collected over a time. ToString() is their statistics.</summary>
    public sealed class MeterLog
    {
        public string Function { get; }
        public IReadOnlyList<MeterSample> Readings { get; }

        public MeterLog(string function, IReadOnlyList<MeterSample> readings) => (Function, Readings) = (function, readings);

        static string FileOf(string name, string extension) =>
            name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                ? throw new ScopeException($"bad name {name}", "a plain file name")
                : Path.Combine(Scope.Folder, "meter", name + extension);

        public static string[] Names()
        {
            var folder = Path.Combine(Scope.Folder, "meter");
            return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*.csv").Select(f => Path.GetFileNameWithoutExtension(f)!).Order()] : [];
        }

        internal static string Csv(string name) => FileOf(name, ".csv");
        internal static string Adh(string name) => FileOf(name, ".adh");

        /// <summary>A log kept by `meter log`.</summary>
        public static MeterLog Load(string name = "last")
        {
            var csv = Csv(name);
            if (!File.Exists(csv))
                throw new ScopeException($"no meter log {name}", "kept: " + string.Join(' ', Names()));
            var list = File.ReadLines(csv).Skip(1).Select(line => line.Split(';')).Where(f => f.Length == 7).Select(f => new MeterSample(
                double.Parse(f[0], CultureInfo.InvariantCulture), f[1], f[2],
                f[3].Length > 0 ? double.Parse(f[3], CultureInfo.InvariantCulture) : null, f[4], f[5] == "ac", f[6] == "closed")).ToList();
            return new MeterLog(list.Count > 0 ? list[0].Function : "", list);
        }

        static string Value(double x, string unit, int digits = 6) =>
            unit is "degC" or "degF" or "" ? x.ToString("0.####", CultureInfo.InvariantCulture) + unit : Units.Si(x, unit, digits);

        public override string ToString()
        {
            var seconds = Readings.Count > 0 ? Readings[^1].Time - Readings[0].Time : 0;
            var text = $"meter {Function}: {Readings.Count} readings in {Units.Si(seconds, "s", 3)}";
            // a function may change the unit with the range: the arithmetic is in the base units
            foreach (var group in Readings.Where(r => r.Base != null).GroupBy(r => r.BaseUnit))
            {
                var v = group.Select(r => r.Base!.Value).ToArray();
                var mean = v.Average();
                var deviation = Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / v.Length);
                if (deviation <= Math.Abs(mean) * 1e-9) // what is left of the arithmetic
                    deviation = 0;
                text += $"\nmin {Value(v.Min(), group.Key)} max {Value(v.Max(), group.Key)} avg {Value(mean, group.Key)} sd {Value(deviation, group.Key, 3)}" +
                        $"\nfirst {Value(v[0], group.Key)} last {Value(v[^1], group.Key)}";
            }
            var without = Readings.Where(r => r.Value == null).GroupBy(r => r.State).Select(g => $"{g.Key} {g.Count()}").ToArray();
            return without.Length > 0 ? text + "\nwithout a value: " + string.Join(", ", without) : text;
        }
    }

    /// <summary>A capture file on the drive of the instrument.</summary>
    public sealed record DriveFile(int Number, int Bytes);

    static readonly string[] Functions = // in the order of MeterMode
        ["auto", "dcv", "acv", "ohm", "diode", "cap", "live", "cont", "degc", "aca", "dca", "acma", "dcma", "degf"];
    static readonly Packs.MeterFunction[] Measures = // the same as the common format names them
    [
        Packs.MeterFunction.Auto, Packs.MeterFunction.VoltsDC, Packs.MeterFunction.VoltsAC, Packs.MeterFunction.Resistance,
        Packs.MeterFunction.Diode, Packs.MeterFunction.Capacitance, Packs.MeterFunction.LiveWire, Packs.MeterFunction.Continuity,
        Packs.MeterFunction.TemperatureC, Packs.MeterFunction.AmperesAC, Packs.MeterFunction.AmperesDC,
        Packs.MeterFunction.MilliAmperesAC, Packs.MeterFunction.MilliAmperesDC, Packs.MeterFunction.TemperatureF,
    ];
    static readonly (Packs.Unit Unit, double Factor)[] InCommon = // in the order of Unit of this instrument
    [
        (Packs.Unit.None, 1), (Packs.Unit.Volt, 1), (Packs.Unit.Volt, 1e-3), (Packs.Unit.Ampere, 1), (Packs.Unit.Ampere, 1e-3),
        (Packs.Unit.Ampere, 1e-6), (Packs.Unit.Ohm, 1), (Packs.Unit.Ohm, 1e3), (Packs.Unit.Ohm, 1e6), (Packs.Unit.Farad, 1),
        (Packs.Unit.Farad, 1e-9), (Packs.Unit.Farad, 1e-6), (Packs.Unit.Farad, 1e-3), (Packs.Unit.Celsius, 1), (Packs.Unit.Fahrenheit, 1),
    ];
    static readonly string[] Screens = ["meter", "scope", "generator"]; // in the order of DeviceMode
    static readonly string[] Sleeps = ["never", "10", "20", "30"];
    static readonly string[] Starts = ["menu", "meter", "scope", "generator"];
    static readonly string[] Displays = ["yt", "roll", "xy"]; // in the order of Display
    static readonly string[] Keys = // in the order of Key
        ["move", "f2", "f3", "f4", "auto", "menu", "left", "right", "up", "down", "ok", "ch1", "ch2", "save"];

    static readonly Dictionary<F.Problem.Code, string> Problems = new()
    {
        [F.Problem.Code.Busy] = "the instrument or a computer uses the drive",
        [F.Problem.Code.NoVolume] = "the drive of the instrument has no file system",
        [F.Problem.Code.DirectoryFull] = "the directory of the drive is full",
        [F.Problem.Code.DriveFull] = "the drive of the instrument is full",
        [F.Problem.Code.WriteFailed] = "the drive could not be written",
        [F.Problem.Code.WrongScreen] = "the instrument is on another screen",
        [F.Problem.Code.NoInstrument] = "the gateway has no instrument",
        [F.Problem.Code.NoCapture] = "there is no capture on the screen",
        [F.Problem.Code.NoSuchFile] = "no such file on the drive",
    };

    F.Problem.Code? problem;
    (F.Done.Action Action, int File)? done;
    Packs.Captures? listed;
    byte[]? data;
    int zeros, shots;                       // ZeroDone and ScreenshotSaved that came
    bool zeroed;
    List<(long At, F.MeterReading Pack)>? metering; // meter readings being collected

    static void RegisterCommands()
    {
        On.FNIRSI2C23T_MeterReading.handlers += (p, c, _) =>
        {
            var at = Stopwatch.GetTimestamp();
            c.Owner?.Heard(p.__id, o => o.metering?.Add((at, p)));
        };
        On.FNIRSI2C23T_Problem.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.problem = p.code);
        On.FNIRSI2C23T_Done.handlers += (p, file, c, _) =>
        {
            var number = file.file_number(); // a header lives only during the call
            c.Owner?.Heard(p.__id, o => o.done = (p.action, number));
        };
        On.FNIRSI2C23T_ZeroDone.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => (o.zeros, o.zeroed) = (o.zeros + 1, p.ok));
        On.FNIRSI2C23T_ScreenshotSaved.handlers += (c, _) => c.Owner?.Heard(F.ScreenshotSaved.__id_, o => o.shots++);
        On.Captures.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.listed = p);
        On.CaptureData.handlers += (p, _, c, _) => c.Owner?.Heard(p.__id, o => o.data = ((DriveData)p).Bytes);
    }

    static ScopeException Refused(F.Problem.Code code) => new(Problems.GetValueOrDefault(code) ?? $"the instrument refuses: {code}",
        code == F.Problem.Code.WrongScreen ? "see: s ( screen= )" : code == F.Problem.Code.Busy ? "repeat later" : "");

    /// <summary>Sends a command and waits for the answer; a Problem from the instrument is thrown.</summary>
    void Answered(Func<L.Connection, bool> send, Func<bool> answer, double milliseconds) => Setting(() =>
    {
        Connect();
        lock (gate)
            (done, problem) = (null, null);
        Send(send);
        if (!Wait(() => problem != null || answer(), milliseconds))
            throw new ScopeException("the instrument does not answer", "look at its screen: a menu or a message may hold it");
        if (problem is { } p)
            throw Refused(p);
    });

    /// <summary>Sends a command that has no answer; a Problem that comes within the time is thrown.</summary>
    void Told(Func<L.Connection, bool> send, int milliseconds) => Setting(() =>
    {
        Connect();
        lock (gate)
            problem = null;
        Send(send);
        if (Wait(() => problem != null, milliseconds))
            throw Refused(problem!.Value);
    });

    // ------------------------------------------------------------------------------------------- actions

    /// <summary>A key of the front panel; held: a long press. The settings are read anew after it.</summary>
    public void PressKey(F.Key key, bool held = false)
    {
        var p = new F.PressKey { key = key, held = held };
        Told(c => L.Actor0.Start.send(p, c), 250); // the key is taken by the next turn of the instrument's loop
        Refresh();
        Forget();
    }

    /// <summary>The instrument's own Auto set. It does not say when it is done: the settings stop changing.</summary>
    public void AutoSet() => Setting(() =>
    {
        Screen(F.DeviceMode.Scope);
        if (!Trigger.running)
            Change(new F.Trigger { running = true });
        int Changes() => heard.GetValueOrDefault(F.Horizontal.__id_) + heard.GetValueOrDefault(F.Vertical.__id_) + heard.GetValueOrDefault(F.Trigger.__id_);
        lock (gate)
            problem = null;
        Send(c => L.Actor0.Start.send_AutoSet(c));
        var until = Environment.TickCount64 + 20_000;
        for (int was; Environment.TickCount64 < until;)
        {
            lock (gate)
                was = Changes();
            if (!Wait(() => Changes() > was || problem != null, 1500))
                break;
            if (problem is { } p)
                throw Refused(p);
        }
        Refresh();
        Forget();
    });

    /// <summary>The zero of the inputs, a minute or more; both probes must be shorted: what is read now is 0 V.</summary>
    public void AutoZero()
    {
        Screen(F.DeviceMode.Scope);
        int before;
        lock (gate)
            before = zeros;
        Answered(c => L.Actor0.Start.send_AutoZero(c), () => zeros > before, 300_000);
        if (!zeroed)
            throw new ScopeException("auto zero did not finish", "short both probes and repeat");
        Refresh(); // Info comes anew with the zero
        Forget();
    }

    /// <summary>The settings are kept in the flash of the instrument.</summary>
    public void SaveSettings() => Told(c => L.Actor0.Start.send_SaveSettings(c), 500);

    /// <summary>The buzzer, 10 .. 2000 ms.</summary>
    public void Beep(int milliseconds = 100)
    {
        var p = new Packs.Beep { duration_ms = (ushort)Math.Clamp(milliseconds, 10, 2000) };
        Told(c => L.Actor0.Start.send(p, c), 100);
    }

    public void PowerOff()
    {
        Connect();
        Send(c => L.Actor0.Start.send_PowerOff(c));
        Thread.Sleep(200);
    }

    /// <summary>Stops or goes on with the acquisition, as the key of the instrument.</summary>
    public void Run(bool running)
    {
        Screen(F.DeviceMode.Scope);
        Change(new F.Trigger { running = running });
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    // ------------------------------------------------------------------------------------------- the drive and the screen

    int Do(F.Done.Action action, Func<L.Connection, bool> send, double milliseconds = 10_000) => Setting(() =>
    {
        Answered(send, () => done?.Action == action, milliseconds);
        return done!.Value.File;
    });

    static ushort Number(int file) => file is > 0 and <= ushort.MaxValue ? (ushort)file : throw new ScopeException($"no file {file}", "see: dv");

    /// <summary>Stores the capture on the screen to the drive of the instrument; the number of its file.</summary>
    public int SaveToDrive()
    {
        Screen(F.DeviceMode.Scope);
        return Do(F.Done.Action.SaveCapture, c => L.Actor0.Start.send_SaveCapture(c), 20_000);
    }

    public void DeleteDrive(int number)
    {
        var n = Number(number);
        Do(F.Done.Action.DeleteCapture, c => L.Actor0.Start.send_DeleteCapture(n, c));
    }

    /// <summary>The capture files of the drive, the newest first, and its free bytes.</summary>
    public (IReadOnlyList<DriveFile> Files, long Free) ListDrive()
    {
        var files = new List<DriveFile>();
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
        var bytes = ReadDrive(number);
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(path, bytes);
        return Load(name);
    }

    static Dictionary<string, DateTime> Pictures(string drive) =>
        Directory.EnumerateFiles(drive, "IMG_*.BMP").ToDictionary(f => f, File.GetLastWriteTimeUtc);

    /// <summary>
    /// The instrument saves its screen to its own drive. With the path of that drive on this computer the picture is
    /// copied into captures/ and its path returned. The computer sees the drive only while it is turned on in the
    /// instrument's Settings.
    /// </summary>
    public string? Screenshot(string? drive = null)
    {
        Connect();
        if (drive != null && !Directory.Exists(drive))
            throw new ScopeException($"no folder {drive}", "drive= is the drive of the instrument as this computer shows it: turn it on in the instrument's Settings");
        var before = drive != null ? Pictures(drive) : null;
        int saved;
        lock (gate)
            saved = shots;
        Answered(c => L.Actor0.Start.send_FNIRSI2C23T_Screenshot(c), () => shots > saved, 15_000);
        if (drive == null)
            return null;
        // the computer may show the new file a little later
        for (var until = Environment.TickCount64 + 5000; Environment.TickCount64 < until; Busy.Sleep(200))
        {
            var fresh = Pictures(drive).Where(p => !before!.TryGetValue(p.Key, out var time) || time != p.Value).Select(p => p.Key).FirstOrDefault();
            if (fresh == null)
                continue;
            Directory.CreateDirectory(Folder);
            var copy = Path.Combine(Folder, Path.GetFileName(fresh));
            File.Copy(fresh, copy, true);
            return copy;
        }
        throw new ScopeException("saved on the instrument, but this computer does not show the new file yet", "look at the drive, replug the USB cable if need be");
    }

    /// <summary>
    /// Puts a waveform of your own on the drive of the instrument: numbers 0 .. 255, at most 2048, one period. The
    /// firmware reads at most 8 such .csv files, with names of at most 8 characters, in the root of the drive.
    /// </summary>
    public static string PutWaveFile(string csv, string drive)
    {
        if (!File.Exists(csv))
            throw new ScopeException($"no file {csv}", "numbers 0..255 separated by commas, spaces or lines");
        if (!Directory.Exists(drive))
            throw new ScopeException($"no folder {drive}", "drive= is the drive of the instrument as this computer shows it: turn it on in the instrument's Settings");
        var name = Path.GetFileNameWithoutExtension(csv);
        if (name.Length is 0 or > 8 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') || !Path.GetExtension(csv).Equals(".csv", StringComparison.OrdinalIgnoreCase))
            throw new ScopeException($"the instrument can not take the name {Path.GetFileName(csv)}", "NAME.CSV with at most 8 letters, digits or _");
        var words = File.ReadAllText(Scope.Local(csv)).Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is 0 or > 2048 || words.Any(w => !byte.TryParse(w, CultureInfo.InvariantCulture, out _)))
            throw new ScopeException($"{words.Length} values: a waveform is 1 .. 2048 whole numbers 0 .. 255");
        var target = Path.Combine(drive, name.ToUpperInvariant() + ".CSV");
        var others = Directory.EnumerateFiles(drive, "*.csv").Count(f => !Path.GetFileName(f).Equals(Path.GetFileName(target), StringComparison.OrdinalIgnoreCase));
        if (others >= 8)
            throw new ScopeException("the drive has 8 .csv files already, the instrument reads no more", "remove one");
        File.Copy(csv, target, true);
        return target;
    }

    // ------------------------------------------------------------------------------------------- the generator

    /// <summary>One period of the waveform "custom" of the generator: 256 codes, 0 .. 255 = low .. high of the swing.</summary>
    public void Table(byte[] period)
    {
        if (period.Length != F.GEN_TABLE)
            throw new ScopeException($"the table is {period.Length} values", $"it is {F.GEN_TABLE} of them, 0..255");
        var g = new F.Generator { waveform = F.Waveform.Arbitrary, on = true };
        g.table(period);
        Change(g);
    }

    /// <summary>The waveform "custom" from a function of the phase 0 .. 1 that returns -1 .. 1.</summary>
    public void Table(Func<double, double> shape) =>
        Table([.. Enumerable.Range(0, F.GEN_TABLE).Select(i => (byte)Math.Round((Math.Clamp(shape(i / (double)F.GEN_TABLE), -1, 1) + 1) * 127.5))]);

    // ------------------------------------------------------------------------------------------- the multimeter

    /// <summary>
    /// Chooses the function ( auto dcv acv ohm diode cap live cont degc degf aca dca acma dcma ) and shows the meter
    /// screen; without one the function stays. The leads and jacks must fit the function.
    /// </summary>
    public void SelectMeter(string? function = null)
    {
        Connect();
        if (function != null)
        {
            var mode = (F.MeterMode)OneOf(function, Functions, "meter");
            // the same function again would drop HOLD and REL
            if (Meter.mode != mode || Panel.mode != F.DeviceMode.Meter)
            {
                Change(new F.Meter { mode = mode });
                Refresh();
            }
        }
        Screen(F.DeviceMode.Meter);
    }

    /// <summary>Collects the readings until enough() says so, or for that long. Once on they stay on.</summary>
    List<(long At, F.MeterReading Pack)> Listen(Func<List<(long At, F.MeterReading Pack)>, bool> enough, double milliseconds)
    {
        var list = new List<(long At, F.MeterReading Pack)>();
        lock (gate)
            metering = list;
        try
        {
            Subscribe(new() { meter = true }); // sends the present reading at once, then every new one
            Wait(() => enough(list), milliseconds);
        }
        finally
        {
            lock (gate)
                metering = null;
        }
        return list;
    }

    static MeterSample Sample(F.MeterReading p, double time) => new(
        time, Functions[(int)p.mode], p.state.ToString().ToLowerInvariant(),
        p.reading_hasValue ? p.reading / 1e4 : null, p.unit.ToString(), p.ac, p.continuity);

    bool Settled(F.MeterReading r) => r.mode == Meter.mode && r.state is not (F.MeterState.Waiting or F.MeterState.Searching);

    /// <summary>One settled reading of the multimeter.</summary>
    public MeterSample ReadMeter(string? function = null, double wait = 5)
    {
        SelectMeter(function);
        var list = Listen(l => l.Exists(r => Settled(r.Pack)), wait * 1000);
        var index = list.FindIndex(r => Settled(r.Pack));
        if (index < 0)
            index = list.Count - 1;
        return index >= 0 ? Sample(list[index].Pack, 0) : throw new ScopeException("no reading from the multimeter", "see: s ( screen=meter )");
    }

    /// <summary>So many readings in a row.</summary>
    public MeterSample[] ReadMeters(int count, string? function = null)
    {
        SelectMeter(function);
        var list = Listen(l => l.Count >= count, 2000 + count * 1000);
        return list.Count > 0 ? [.. list.Take(count).Select(r => Sample(r.Pack, 0))] : throw new ScopeException("no reading from the multimeter", "see: s ( screen=meter )");
    }

    /// <summary>
    /// Every reading of so many seconds, with its time; kept as captures/meter/name.csv, and name.adh with the readings
    /// as the common format holds them.
    /// </summary>
    public MeterLog LogMeter(double seconds, string? function = null, string name = "last")
    {
        var (csv, adh) = (MeterLog.Csv(name), MeterLog.Adh(name));
        SelectMeter(function);
        var start = Stopwatch.GetTimestamp();
        var list = Listen(_ => false, seconds * 1000);
        var readings = list.Select(r => Sample(r.Pack, Math.Max(0, (r.At - start) / (double)Stopwatch.Frequency))).ToList();

        Directory.CreateDirectory(Path.GetDirectoryName(csv)!);
        using (var file = File.Create(adh))
        {
            var writer = new DataWriter(file).Put(Signature).Put(Passport);
            foreach (var (_, p) in list)
            {
                var (unit, factor) = InCommon[(int)p.unit];
                var reading = new Packs.MeterReading { measures = Measures[(int)p.mode], unit = unit, overload = p.state == F.MeterState.Open, hold = Meter.hold };
                if (p.state == F.MeterState.Value && p.reading_hasValue)
                    reading.value = (float)(p.reading / 1e4 * factor);
                writer.Put(reading);
            }
        }
        File.WriteAllLines(csv, readings.Select(r => string.Join(';', r.Time.ToString("0.000", CultureInfo.InvariantCulture), r.Function, r.State,
            r.Value?.ToString("0.####", CultureInfo.InvariantCulture), r.Unit, r.Ac ? "ac" : "", r.Continuity ? "closed" : ""))
            .Prepend("seconds;function;state;value;unit;ac;continuity"));
        return new MeterLog(Functions[(int)Meter.mode], readings);
    }

    // ------------------------------------------------------------------------------------------- watching the instrument

    /// <summary>Tells what changes on the instrument ( keys pressed on it, battery, firmware update ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Connect();
        string Now()
        {
            lock (gate)
                return $"{Settings()}\n{HealthText}\n{UpdateText}";
        }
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

    // ------------------------------------------------------------------------------------------- the words

    public override string Extras => """
        r / x                                 run / stop: go on / hold the capture
        sn [wait=10] [name=x]                 single: arm one trigger, show what it caught
        fo                                    force: a capture now, whatever the trigger says
        as                                    autoset: the instrument's own Auto set ( `a` is the computer's )
        zr [confirm=yes]                      zero of the inputs, a minute or more: short both probes first; without
                                              confirm=yes it only says what it would do
        vw [scope|meter|gen]                  view: what the instrument shows
        th d0|d1 <V>                          threshold: where an input becomes a logic line ( ch threshold= )
        tb [tdiv=1ms] [pos=-120..120] [display=yt|roll|xy]               timebase
        ch ch1|ch2 [on=on|off] [vdiv=] [probe=1|10] [coupling=dc|ac]     channel: one input
              [offset=-100..100] [logic=on|off] [threshold=]       offset: a zero trim of the input
        ge [Hz|on|off] [wave=] [duty=%] [ampl=]                          generator
              [sweep=off|lin|log from= to= ms=100..9999] [fm=on|off fmsrc=sine|triangle|square fmhz=1..10]
              wave: sine square saw halfwave fullwave posstep revstep exprise expfall dc multiaudio sinker lorentz
              triangle noise custom
        tl <file>                             table of the custom generator wave: 256 values 0..255 ( text )
        wf <name.csv> drive=path              wave file: a waveform on the drive for wave=custom: 1..2048 numbers 0..255
        mt [function] [n=5] [hold=on|off] [rel=on|off]                   meter
              function: auto dcv acv ohm diode cap live cont degc degf aca dca acma dcma
        ml <s> [function] [save=name]         meter log: every reading of the meter, kept with its time; statistics
        mo <name> [list=on]                   a kept meter log
        pn [mode=meter|scope|generator] [brightness=0..4] [beep=0..4]    panel: the instrument's own
              [autooff=never|10|20|30] [startup=menu|meter|scope|generator]
        kp <name> [long] [n=1]                press a key of the front panel: move f2 f3 f4 auto menu left right up down
              ok ch1 ch2 save
        sc [drive=path]                       screenshot: saved on the drive of the instrument; with drive= copied to captures/
        dv                                    drive: the list of the captures on the instrument's own drive
        dw / dg <n> [name]                    save a capture on the drive / get one
        dd <n> [confirm=yes]                  delete one; without confirm=yes it only says so
        ss [confirm=yes]                      save the settings in the instrument; without confirm=yes it only says so
        mn <s>                                monitor what changes on the instrument, its supply and firmware update
        be [ms] / po                          beep / power off
        he / up                               health ( battery ) / the state of a firmware update
        fw <file> [confirm=yes]               firmware: a new one ( F2C23T-*.bin of this hardware ) over the link, then a
              restart; without confirm=yes: the image is checked and what would happen is said
        """;

    public override string ApiExtras => """

        The 2C23T has more: using var g = Instrument.Open<F2c23t>();
            g.ReadMeter("dcv")  g.ReadMeters(5)  g.LogMeter(seconds, "ohm", "name")  F2c23t.MeterLog.Load("name")  g.SelectMeter("cap")
            g.AutoSet()  g.AutoZero()  g.SaveSettings()  g.Run(false)  g.ForceNow()  g.Monitoring(seconds, line => ...)
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            g.Table(byte[256])  g.Table(phase => Math.Sin(2 * Math.PI * phase))  F2c23t.PutWaveFile(csv, drive)     // custom generator wave
            g.ListDrive()  g.SaveToDrive()  g.FetchDrive(n, "name")  g.DeleteDrive(n)  g.Screenshot(drive)          // its own drive
            g.PressKey(org.unirail.AdHocScope.Viewer.FNIRSI2C23T_.Key.Ok, held: true)  g.Beep(ms)  g.PowerOff()
            g.Screen(org.unirail.AdHocScope.Viewer.FNIRSI2C23T_.DeviceMode.Meter)  g.Refresh()
            g.Change(pack)  ( Vertical Horizontal Trigger Generator Meter Panel: only the fields set change; sweep and FM are in Generator )
            g.Vertical  g.Horizontal  g.Trigger  g.Generator  g.Meter  g.Panel  g.Supply  g.Update  g.Identity  g.Subscribe(pack)
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            the inputs are "ch1" "ch2"; the lines "d0" "d1" are the same inputs through a threshold ( logic=on )
        """;

    static bool OnOff(string value, string key) => value.ToLowerInvariant() switch
    {
        "on" or "1" => true,
        "off" or "0" => false,
        _ => throw new ScopeException($"bad value {key}={value}", "on or off"),
    };

    static int Whole(string value, string key, int min, int max) => int.TryParse(value, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max ? n :
        throw new ScopeException($"bad value {key}={value}", $"a whole number {min}..{max}");

    static uint Hertz(string value, string key, int min)
    {
        var hz = Units.Parse(value, 'f', key);
        return hz >= min && hz <= Highest ? (uint)Math.Round(hz) : throw new ScopeException($"bad value {key}={value}", $"{min}Hz .. 2MHz");
    }

    /// <summary>The index of a step that the instrument has, or an error that lists them.</summary>
    static int Step(double value, IEnumerable<double> steps, string key, string text, string unit)
    {
        var all = steps.ToArray();
        var at = Array.FindIndex(all, s => Math.Abs(s / value - 1) < 0.01);
        return at >= 0 ? at : throw new ScopeException($"bad value {key}={text}", "one of " + string.Join(' ', all.Select(s => Units.Si(s, unit))));
    }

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

        // the words other instruments have for the same
        if (name == "vertical")
            name = "channel";
        if (name is "horizontal" or "timebase")
        {
            name = "timebase";
            if (values.Remove("div", out var division))
                values["tdiv"] = division;
        }

        switch (name)
        {
            case "run" or "stop":
                Done();
                Run(name == "run");
                Console.WriteLine(TriggerText);
                return true;
            case "single":
            {
                var wait = Key("wait") is { } w ? Units.Parse(w, 's', "wait") : 10;
                var keep = Key("name");
                Done();
                Set(new() { Trigger = "single" });
                var shot = Capture(wait: wait);
                if (keep != null)
                    Save(keep, shot);
                Console.WriteLine(shot);
                return true;
            }
            case "threshold":
            {
                Done();
                var line = InputLines.InputOf(Word(0, "d0 or d1"));
                return Command("channel", [line == 0 ? "ch1" : "ch2"], new Dictionary<string, string> { ["threshold"] = Word(1, "the volts") });
            }
            case "view":
            {
                Done();
                if (words.Count > 0)
                    Screen(words[0].ToLowerInvariant() switch
                    {
                        "scope" => F.DeviceMode.Scope,
                        "meter" => F.DeviceMode.Meter,
                        "gen" or "generator" => F.DeviceMode.Generator,
                        var other => throw new ScopeException($"{typed}: {other}?", "vw [scope|meter|gen]"),
                    });
                else
                    Refresh();
                Console.WriteLine(PanelText);
                return true;
            }
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "autoset" or "autozero" or "zero":
                if (name == "autoset")
                {
                    Done();
                    AutoSet();
                }
                else
                {
                    if (!FirmwareImage.ForGood(values, typed, "measures the zero of the inputs and changes the calibration of the instrument, a minute or more",
                            "both probes are to be shorted first: ask the person; a signal goes into the zero"))
                        return true;
                    AutoZero();
                }
                Console.WriteLine($"{HorizontalText}\n{VerticalText(0)}\n{VerticalText(1)}\n{TriggerText}");
                return true;
            case "timebase":
            {
                var h = new F.Horizontal();
                var any = false;
                if (Key("tdiv") is { } tdiv)
                    (h.time_div, any) = ((F.TimeDiv)Step(Units.Parse(tdiv, 's', "tdiv"), DivSeconds, "tdiv", tdiv, "s"), true);
                if (Key("pos") is { } pos)
                    (h.trigger_position, any) = ((sbyte)Whole(pos, "pos", -120, 120), true);
                if (Key("display") is { } display)
                    (h.display, any) = ((F.Display)OneOf(display, Displays, "display"), true);
                Done();
                Screen(F.DeviceMode.Scope);
                if (any)
                {
                    Change(h);
                    if (h.time_div_hasValue && Horizontal.time_div != h.time_div)
                        throw new ScopeException("the time base of a held capture does not change", "r first");
                }
                else
                    Refresh();
                Console.WriteLine(HorizontalText);
                return true;
            }
            case "channel":
            {
                var channel = OneOf(Word(0, "ch1 or ch2"), ["ch1", "ch2"], "channel");
                Connect();
                var v = new F.Vertical { channel = (Packs.TwoChannels)channel };
                var any = false;
                var factor = Times(Vertical[channel].probe);
                if (Key("probe") is { } probe)
                {
                    factor = probe == "1" ? 1 : probe == "10" ? 10 : throw new ScopeException($"bad value probe={probe}", "1 or 10");
                    (v.probe, any) = (factor == 10 ? Packs.Probe.X10 : Packs.Probe.X1, true);
                }
                if (Key("vdiv") is { } vdiv)
                    (v.volts_div, any) = ((F.VoltsDiv)Step(Units.Parse(vdiv, 'v', "vdiv"), VoltsDivs.Select(d => d * factor), "vdiv", vdiv, "V"), true);
                if (Key("on") is { } on)
                    (v.enabled, any) = (OnOff(on, "on"), true);
                if (Key("coupling") is { } coupling)
                    (v.coupling, any) = ((Packs.CouplingAcDc)OneOf(coupling, ["ac", "dc"], "coupling"), true);
                if (Key("offset") is { } offset)
                    (v.zero_offset, any) = ((sbyte)Whole(offset, "offset", -100, 100), true);
                if (Key("logic") is { } logic)
                    (v.logic, any) = (OnOff(logic, "logic"), true);
                if (Key("threshold") is { } threshold)
                {
                    var mv = Units.Parse(threshold, 'v', "threshold") * 1000;
                    (v.threshold_mv, any) = (Math.Abs(mv) <= F.MAX_THRESHOLD_MV ? (short)Math.Round(mv) :
                        throw new ScopeException($"bad value threshold={threshold}", "-32V .. 32V"), true);
                }
                Done();
                Screen(F.DeviceMode.Scope);
                if (any)
                    Change(v);
                else
                    Refresh();
                Console.WriteLine(VerticalText(channel));
                return true;
            }
            case "gen":
            {
                var g = new F.Generator();
                var any = words.Count > 0;
                if (words.Count > 0)
                {
                    if (words[0] is "on" or "off")
                        g.on = words[0] == "on";
                    else
                        (g.frequency_hz, g.on) = (Hertz(words[0], "frequency", 1), true);
                }
                if (Key("wave") is { } wave)
                    (g.waveform, any) = ((F.Waveform)OneOf(wave, Waves, "wave"), true);
                if (Key("duty") is { } duty)
                    (g.duty_percent, any) = ((byte)Whole(duty.TrimEnd('%'), "duty", 1, 100), true);
                if (Key("ampl") is { } ampl)
                    (g.amplitude_dv, any) = (Amplitude(Units.Parse(ampl, 'v', "ampl")), true);
                if (Key("sweep") is { } sweep)
                    (g.sweep, any) = ((F.SweepMode)OneOf(sweep, ["off", "lin", "log"], "sweep"), true);
                if (Key("from") is { } from)
                    (g.sweep_start_hz, any) = (Hertz(from, "from", 0), true);
                if (Key("to") is { } to)
                    (g.sweep_stop_hz, any) = (Hertz(to, "to", 0), true);
                if (Key("ms") is { } ms)
                    (g.sweep_ms, any) = ((ushort)Whole(ms, "ms", 100, 9999), true);
                if (Key("fm") is { } fm)
                    (g.fm, any) = (OnOff(fm, "fm"), true);
                if (Key("fmsrc") is { } source)
                    (g.fm_source, any) = ((F.FmSource)OneOf(source, ["sine", "triangle", "square"], "fmsrc"), true);
                if (Key("fmhz") is { } fmhz)
                    (g.fm_hz, any) = ((byte)Whole(fmhz, "fmhz", 1, 10), true);
                Done();
                var dutyGiven = g.duty_percent_hasValue;
                if (any)
                    Change(g);
                else
                    Refresh();
                Console.WriteLine(GeneratorText);
                if (dutyGiven)
                    DutyNote();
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
                Console.WriteLine(GeneratorText);
                return true;
            }
            case "wavefile":
            {
                var drive = Key("drive") ?? throw new ScopeException("wf: give drive=path");
                Done();
                Console.WriteLine(PutWaveFile(Word(0, "the .csv file"), drive) + "\nthen: ge wave=custom; with several files the instrument's generator screen chooses");
                return true;
            }
            case "meter" when words.Count > 0 && words[0] == "log":
            {
                var kept = Key("name") ?? Key("save") ?? "last";
                Done();
                var log = LogMeter(Units.Parse(Word(1, "the seconds"), 's', "seconds"), words.Count > 2 ? words[2] : null, kept);
                Console.WriteLine($"{log}\nkept: {MeterLog.Csv(kept)}");
                return true;
            }
            case "meter" when words.Count > 0 && words[0] is "show" or "load":
            {
                var list = Key("list") is { } l && OnOff(l, "list");
                Done();
                var log = MeterLog.Load(words.Count > 1 ? words[1] : "last");
                Console.WriteLine(log);
                if (list)
                    foreach (var r in log.Readings)
                        Console.WriteLine($"{Units.Si(r.Time, "s", 4)} {r.Text}");
                return true;
            }
            case "meter":
            {
                var (hold, rel, count) = (Key("hold"), Key("rel"), Key("n"));
                Done();
                var function = words.Count > 0 ? words[0] : null;
                if (hold != null || rel != null)
                {
                    SelectMeter(function);
                    var change = new F.Meter();
                    if (hold != null)
                        change.hold = OnOff(hold, "hold");
                    if (rel != null)
                        change.relative = OnOff(rel, "rel");
                    Change(change);
                    function = null;
                }
                var samples = count != null ? ReadMeters(Whole(count, "n", 1, 1000), function) : [ReadMeter(function)];
                Console.WriteLine($"{MeterText}: {string.Join("  ", samples.Select(s => s.Text))}");
                return true;
            }
            case "panel":
            {
                var p = new F.Panel();
                var any = false;
                if (Key("mode") is { } mode)
                    (p.mode, any) = ((F.DeviceMode)OneOf(mode, Screens, "mode"), true);
                if ((Key("brightness") ?? Key("bright")) is { } bright)
                    (p.brightness, any) = ((byte)Whole(bright, "brightness", 0, 4), true);
                if (Key("beep") is { } beep)
                    (p.beep_volume, any) = ((byte)Whole(beep, "beep", 0, 4), true);
                if ((Key("autooff") ?? Key("sleep")) is { } sleep)
                    (p.sleep, any) = ((F.SleepAfter)OneOf(sleep, Sleeps, "autooff"), true);
                if (Key("startup") is { } startup)
                    (p.startup, any) = ((F.StartScreen)OneOf(startup, Starts, "startup"), true);
                Done();
                if (any)
                    Change(p);
                else
                    Refresh();
                Console.WriteLine(PanelText);
                return true;
            }
            case "key":
            {
                var times = Key("n") is { } n ? Whole(n, "n", 1, 100) : 1;
                Done();
                var key = (F.Key)OneOf(Word(0, "the key"), Keys, "key");
                var held = words.Count > 1 && (words[1] == "long" ? true : throw new ScopeException($"{typed}: {words[1]}?", "only: long"));
                for (; times > 0; times--)
                    PressKey(key, held);
                Console.WriteLine(Settings());
                return true;
            }
            case "screenshot" or "shot":
            {
                var drive = Key("drive");
                Done();
                Console.WriteLine(Screenshot(drive) ?? "saved on the drive of the instrument ( drive=path copies it here )");
                return true;
            }
            case "drive":
                if (words is ["del", ..])
                {
                    var gone = Whole(Word(1, "the number"), "number", 1, ushort.MaxValue);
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
                        Console.WriteLine(FetchDrive(Whole(Word(1, "the number"), "number", 1, ushort.MaxValue), words.Count > 2 ? words[2] : null));
                        break;
                    default:
                        throw new ScopeException("dv ( the list ), dw ( save ), dg <n> [name] ( get ), dd <n> ( delete )");
                }
                return true;
            case "settings":
                if (Word(0, "save") != "save")
                    throw new ScopeException("ss", "this instrument has no reset of its settings from a computer");
                if (!FirmwareImage.ForGood(values, typed, "keeps the present settings in the instrument: it starts with them",
                        "the settings kept before are replaced"))
                    return true;
                SaveSettings();
                Console.WriteLine("kept in the instrument");
                return true;
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "beep":
                Done();
                Beep(words.Count > 0 ? Whole(words[0], "ms", 10, 2000) : 100);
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
                Console.WriteLine(HealthText);
                return true;
            case "update":
                Done();
                Refresh();
                Console.WriteLine(UpdateText);
                return true;
            case "firmware":
                return FirmwareCommand(words, values);
            default:
                return false;
        }
    }
}
