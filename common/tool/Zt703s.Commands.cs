// What only the ZT703S has: the multimeter, the frequency counter, its screen, the generator's sweeps and custom wave,
// the trigger types, the keys, the panel, the zero of the scope, the captures on its drive, as typed methods for scripts
// and as words of the command line. Left out on purpose: the firmware update - it changes the instrument for good.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.ZT703S_;
using On = org.unirail.AdHocScope.ZT703SLink.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.ZT703SLink;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.ZT703S;

namespace AdHocScope;

/// <summary>A capture file on the drive of the instrument; written: its wall clock, null - unknown.</summary>
public sealed record CaptureFile(string Name, long Bytes, DateTime? Written);

/// <summary>What the hardware frequency counter measured on one input; Hz: null - no signal.</summary>
public sealed record CounterValue(int Input, double? Hz, long Edges, double GateSeconds, string Quality)
{
    public override string ToString() => $"ch{Input} " + (Hz is { } hz ? Units.Si(hz, "Hz", 7) : "no signal") + $" edges={Edges} gate={Units.Si(GateSeconds, "s", 4)} {Quality}";
}

public sealed partial class Zt703s
{
    Action<D.MeterReading>? metering;
    readonly D.CounterReading?[] counters = new D.CounterReading?[2];
    byte[]? screen, fetched;
    int screenGot, fetchedGot;
    bool screenDone, fetchedDone;
    D.Captures? listed;

    static void RegisterCommands()
    {
        On.ZT703S_MeterReading.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.metering?.Invoke(p));
        On.ZT703S_CounterReading.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.counters[(int)p.channel] = p);
        On.ZT703S_Captures.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.listed = p);
        On.ZT703S_ScreenImage.handlers += (p, position, c, _) =>
        {
            var (offset, total) = ((int)position.offset(), (int)position.total()); // a header lives only during the call
            c.Owner?.Heard(p.__id, o => o.screenDone = Part(ref o.screen, ref o.screenGot, p._bytes, offset, total));
        };
        On.ZT703S_CaptureData.handlers += (p, position, c, _) =>
        {
            var (offset, total) = ((int)position.file_offset(), (int)position.file_bytes());
            c.Owner?.Heard(p.__id, o => o.fetchedDone = Part(ref o.fetched, ref o.fetchedGot, p._bytes, offset, total));
        };
    }

    /// <summary>A part of a file that comes in pieces; true: it is whole.</summary>
    static bool Part(ref byte[]? whole, ref int got, List<byte>? part, int offset, int total)
    {
        if (offset == 0 || whole == null || whole.Length != total)
            (whole, got) = (new byte[total], 0);
        var bytes = CollectionsMarshal.AsSpan(part);
        var n = Math.Min(bytes.Length, total - offset);
        bytes[..n].CopyTo(whole.AsSpan(offset));
        got += n;
        return got >= total;
    }

    // ------------------------------------------------------------------------------------------- the commands

    /// <summary>Captures go on.</summary>
    public void Run()
    {
        Do(D.Command.Run, c => L.Actor0.Start.send_ZT703S_Run(c));
        Refresh();
    }

    /// <summary>The present capture is held.</summary>
    public void Stop()
    {
        Do(D.Command.Stop, c => L.Actor0.Start.send_Stop(c));
        Refresh();
    }

    /// <summary>One triggered capture, then held.</summary>
    public void Single() => Do(D.Command.Single, c => L.Actor0.Start.send_ZT703S_Single(c));

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>The instrument's own automatic setup.</summary>
    public void AutoSet()
    {
        Do(D.Command.AutoSetup, c => L.Actor0.Start.send_ZT703S_AutoSetup(c), 20_000);
        wantedLevel = null;
        Refresh();
        Forget();
    }

    /// <summary>The minimum, maximum and average the multimeter of the instrument keeps.</summary>
    public void ResetStatistics() => Do(D.Command.ResetStatistics, c => L.Actor0.Start.send_ResetStatistics(c));

    /// <summary>A key of the instrument is held that long.</summary>
    public void PressKey(D.Key key, int holdMs = 100)
    {
        if (holdMs is < 30 or > 10_000)
            throw new ScopeException($"bad value ms={holdMs}", "a key is held 30..10000 ms");
        var p = new D.PressKey { key = key, hold_ms = (ushort)holdMs };
        Do(D.Command.PressKey, c => L.Actor0.Start.send(p, c), holdMs + 5000);
        Refresh();
        Forget();
    }

    /// <summary>One period of the custom wave: codes 0..4095 of the DAC. It plays with wave=custom.</summary>
    public void Table(ReadOnlySpan<ushort> codes)
    {
        Connect();
        var i = Identity!;
        int min = i.arbitrary_min_points, max = i.arbitrary_max_points;
        if (max == 0)
            throw new ScopeException("this instrument has no custom wave", "see: in");
        if (codes.Length < min || codes.Length > max)
            throw new ScopeException($"{codes.Length} points", $"one period is {min}..{max} points");
        foreach (var code in codes)
            if (code > 4095)
                throw new ScopeException($"point {code}", "a point is a code of the DAC, 0..4095");
        var table = new D.ArbitraryTable();
        var points = table.points_new(codes.Length)!;
        CollectionsMarshal.SetCount(points, codes.Length);
        codes.CopyTo(CollectionsMarshal.AsSpan(points));
        Do(D.Command.ArbitraryTable, c => L.Actor0.Start.send(table, c));
        Refresh(); // Output tells the points loaded
        if (Generator.shape == D.Shape.Arbitrary && Generator.frequency_millihertz > 0) // the sample rate of the new length
            Change(new D.Generator
            {
                arbitrary_rate_hz = (uint)Math.Clamp(Math.Round(Generator.frequency_millihertz / 1000.0 * codes.Length), 1, uint.MaxValue),
            });
    }

    /// <summary>The custom wave from a function of the phase 0 .. 1 that returns -1 .. 1.</summary>
    public void Table(Func<double, double> shape, int points = D.ARBITRARY_POINTS) =>
        Table([.. Enumerable.Range(0, points).Select(i => (ushort)Math.Round((Math.Clamp(shape(i / (double)points), -1, 1) + 1) * 2047.5))]);

    // ------------------------------------------------------------------------------------------- multimeter, counter

    /// <summary>The multimeter is made to run: beside the scope, where its screen is not the one shown.</summary>
    void Metering()
    {
        Refresh();
        if (Mode.screen != D.InstrumentMode.Multimeter && !Mode.parallel)
            Change(new D.Mode { parallel = true });
    }

    static MeterValue Reading(double time, D.MeterReading r)
    {
        var words = $"{r.meter_function} {r.text} {r.unit}".TrimEnd();
        double? value = r.value_hasValue ? r.value : null;
        if (value is { } v)
            words += $" ( {v.ToString("G7", CultureInfo.InvariantCulture)} in SI units of {r.quantity.ToString().ToLowerInvariant()} )";
        if (!string.IsNullOrEmpty(r.secondary_text))
            words += $", {r.secondary_text}";
        if (r.secondary_value_hasValue)
            words += $" ( {(r.secondary_quantity_hasValue ? r.secondary_quantity.ToString().ToLowerInvariant() + " " : "")}{r.secondary_value.ToString("G7", CultureInfo.InvariantCulture)} )";
        words += $" {r.range_mode.ToString().ToLowerInvariant()}{(r.hold ? " hold" : "")}{(r.relative ? " relative" : "")}{(r.true_rms ? " true-rms" : "")}" +
                 (r.status != D.Status.Ok ? $" status={r.status}" : "");
        return new MeterValue(time, r.meter_function.ToString(), r.quantity.ToString().ToLowerInvariant(), value, r.text ?? "", r.unit ?? "",
            r.status.ToString(), words, r);
    }

    /// <summary>The readings of the multimeter for that long, or until there are count of them.</summary>
    public Listed<MeterValue> Meter(double seconds = 3, int count = 1, Action<MeterValue>? each = null)
    {
        Metering();
        var had = Subscription.meter; // of another viewer
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var list = new Listed<MeterValue>();
        var wanted = MeterSettings.meter_function;
        lock (gate)
            metering = p =>
            {
                if (p.meter_function != wanted || list.Count >= count) // one of another function is still on its way
                    return;
                var reading = Reading(clock.Elapsed.TotalSeconds, p);
                list.Add(reading);
                each?.Invoke(reading);
            };
        try
        {
            Subscribe(new D.Subscription { meter = true }); // the present reading comes at once
            Wait(() => list.Count >= count, seconds * 1000);
        }
        finally
        {
            lock (gate)
                metering = null;
            if (broken == null && !had)
                Subscribe(new D.Subscription { meter = false });
        }
        return list.Count > 0 ? list : throw new ScopeException("no reading from the multimeter", "show its screen: vw meter");
    }

    /// <summary>The frequency of the signal of each input that is on, as the hardware counter measures it.</summary>
    public Listed<CounterValue> Counters(double seconds = 1.2)
    {
        Connect();
        lock (gate)
            counters[0] = counters[1] = null;
        var had = Subscription.counter;
        Subscribe(new D.Subscription { counter = true });
        try
        {
            Busy.Sleep(seconds * 1000);
        }
        finally
        {
            if (broken == null && !had)
                Subscribe(new D.Subscription { counter = false });
        }
        var got = new Listed<CounterValue>();
        lock (gate)
            got.AddRange(counters.OfType<D.CounterReading>().Select(r => new CounterValue((int)r.channel + 1,
                r.hertz_hasValue ? (double)(decimal)r.hertz : null, r.edges, r.gate_us / 1e6, r.quality.ToString().ToLowerInvariant())));
        return got;
    }

    // ------------------------------------------------------------------------------------------- screen, zero, drive

    /// <summary>The screen of the instrument as a BMP file.</summary>
    public byte[] Screenshot()
    {
        Connect();
        var told = Told(D.Command.ReadScreen);
        lock (gate)
            (screen, screenDone) = (null, false);
        Send(c => L.Actor0.Start.send_ReadScreen(c));
        var came = Wait(() => screenDone || results.GetValueOrDefault(D.Command.ReadScreen).Count > told, 20_000);
        Refused(D.Command.ReadScreen, told);
        return came && screenDone ? screen! : throw new ScopeException("the screen did not come", Again);
    }

    /// <summary>Zeroes the scope with both inputs shorted, Software or Hardware; the instrument takes no way back to the
    /// factory zero over the link. Waits for the end; the zero stays in the instrument.</summary>
    public void Zero(D.Zero zero)
    {
        var p = new D.ZeroScope { zero = zero };
        Do(D.Command.ZeroScope, c => L.Actor0.Start.send(p, c), 10_000);
        var until = Environment.TickCount64 + 120_000;
        do
        {
            Thread.Sleep(500);
            Refresh();
        }
        while (Zeroing.result == D.ZeroResult.Running && Environment.TickCount64 < until);
        lock (gate)
            scales.Clear();
        if (Zeroing.result is not (D.ZeroResult.Complete or D.ZeroResult.None))
            throw new ScopeException($"zeroing: {Zeroing.result}", Zeroing.result == D.ZeroResult.InputNotQuiet ? "short both inputs and repeat" : "see: s");
    }

    public void CancelZero()
    {
        Connect();
        Send(c => L.Actor0.Start.send_ZT703S_CancelZero(c));
        Thread.Sleep(200);
        Refresh();
    }

    /// <summary>Stores the capture on the screen to the drive of the instrument.</summary>
    public void SaveToDrive() => Do(D.Command.SaveCapture, c => L.Actor0.Start.send_SaveCapture(c), 30_000);

    /// <summary>The capture files of the drive and its free bytes.</summary>
    public (IReadOnlyList<CaptureFile> Files, long Free) ListDrive()
    {
        Connect();
        var files = new Listed<CaptureFile>();
        while (true)
        {
            lock (gate)
                listed = null;
            var told = Told(D.Command.ListCaptures);
            var p = new D.ListCaptures { skip = (ushort)files.Count };
            Send(c => L.Actor0.Start.send(p, c));
            var came = Wait(() => listed != null || results.GetValueOrDefault(D.Command.ListCaptures).Count > told, 10_000);
            Refused(D.Command.ListCaptures, told);
            if (!came || listed is not { } page)
                throw new ScopeException("the list of the drive did not come", Again);
            foreach (var f in page._files ?? [])
                files.Add(new CaptureFile(f.name ?? "", f.bytes, TimeOf(f.written)));
            if (page._files is not { Count: > 0 } || files.Count >= page.total)
                return (files, page.free_bytes);
        }
    }

    static DateTime? TimeOf(uint fat)
    {
        int date = (int)(fat >> 16), time = (int)(fat & 0xFFFF);
        int year = 1980 + (date >> 9), month = date >> 5 & 15, day = date & 31;
        int hour = time >> 11, minute = time >> 5 & 63, second = (time & 31) * 2;
        return month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) && hour < 24 && minute < 60 && second < 60
            ? new DateTime(year, month, day, hour, minute, second) : null;
    }

    static string FileName(string name) => name.Length is > 0 and <= D.MAX_FILE_NAME ? name :
        throw new ScopeException($"bad file name {name}", "see: dv");

    /// <summary>The bytes of one capture file of the drive.</summary>
    public byte[] ReadDrive(string name)
    {
        Connect();
        var told = Told(D.Command.ReadCapture);
        lock (gate)
            (fetched, fetchedDone) = (null, false);
        var p = new D.ReadCapture { name = FileName(name) };
        Send(c => L.Actor0.Start.send(p, c));
        var came = Wait(() => fetchedDone || results.GetValueOrDefault(D.Command.ReadCapture).Count > told, 30_000);
        Refused(D.Command.ReadCapture, told);
        return came && fetchedDone ? fetched! : throw new ScopeException($"{name} did not come", Again);
    }

    public void DeleteDrive(string name)
    {
        var p = new D.DeleteCapture { name = FileName(name) };
        Do(D.Command.DeleteCapture, c => L.Actor0.Start.send(p, c), 10_000);
    }

    // ------------------------------------------------------------------------------------------- watching the panel

    /// <summary>Tells what changes on the instrument ( keys pressed on it, battery ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Connect();
        string Now() => Settings() + (Supply is { } s ? "\n" + Words(s) : "");
        bool settings = Subscription.settings, health = Subscription.health; // of other viewers
        Subscribe(new D.Subscription { settings = true, health = true });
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
            if (broken == null && (!settings || !health))
                Subscribe(new D.Subscription { settings = settings, health = health });
        }
    }

    // ------------------------------------------------------------------------------------------- the words

    /// <summary>The frequencies a sweep of the generator steps through, Hz.</summary>
    public static readonly int[] SweepHz = [1, 2, 5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000, 50000, 100000, 129000, 200000, 223214, 294000, 344000];

    static byte SweepStep(double hz)
    {
        var best = 0;
        for (var i = 1; i < SweepHz.Length; i++)
            if (Math.Abs(Math.Log(SweepHz[i] / hz)) < Math.Abs(Math.Log(SweepHz[best] / hz)))
                best = i;
        return (byte)best;
    }

    static readonly Dictionary<string, D.MeterFunction> Functions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vdc"] = D.MeterFunction.VoltageDc, ["vac"] = D.MeterFunction.VoltageAc, ["res"] = D.MeterFunction.Resistance,
        ["cont"] = D.MeterFunction.Continuity, ["diode"] = D.MeterFunction.Diode, ["cap"] = D.MeterFunction.Capacitance,
        ["adc"] = D.MeterFunction.CurrentDc, ["aac"] = D.MeterFunction.CurrentAc, ["mvdc"] = D.MeterFunction.MillivoltsDc,
        ["mvac"] = D.MeterFunction.MillivoltsAc, ["madc"] = D.MeterFunction.MilliampsDc, ["maac"] = D.MeterFunction.MilliampsAc,
        ["temp"] = D.MeterFunction.Temperature, ["loop"] = D.MeterFunction.CurrentLoop,
    };

    public override string Extras => """
        fo                      force: a capture now, whatever the trigger says
        r / x                   run / stop: captures go on / hold the present one
        as                      autoset: the instrument's own automatic setup ( a is the computer's )
        ch ch1|ch2 [on|off] [vdiv=1V] [pos=0..160] [coupling=dc|ac] [probe=10] [probediv=1]      channel: one input
        tb [div=1ms] [len=64k|128k|256k|512k] [roll=on|off] [long=on|off] [interleave=on|off]     timebase
        tg [mode=auto|normal|single] [src=ch1|ch2] [edge=rise|fall] [level=V|code=n]             trigger
              [pos=%] [reject=on|off] [type=edge|width|runt|transition|video] [cond=any|less|greater|inside|outside]
              [level2=V|code2=n] [min=time] [max=time] [video=pal|ntsc] [event=anyfield|field1|field2|anyline|line]
              [line=1..625]
        th d0|d1 <V|mid>        threshold of a logic line ( CH1, CH2 )
        th d0|d1 use off|only|beside                          line: none, in place of the analog input, beside it
        wn [first=n] [max=n] [wait=s] [name=x]                window: a capture of a part of the record
        mt [vdc|vac|res|cont|diode|cap|adc|aac|mvdc|mvac|madc|maac|temp|loop] [auto=on] [range=n]      meter
              [hold=on|off] [rel=on|off] [tc=B|E|J|K|N|R|S|T] [junction=manual|startup|live] [jt=25] [unit=c|f] [n=1]
              settings, readings
        ml <seconds> [csv=file]                               meter log: every reading of that time ( or: lg )
        zs                      reset statistics: the minimum, maximum and average the meter of the instrument keeps
        co [seconds]            the hardware frequency counter
        ge [on|off] [hz=] [wave=sine|square|triangle|halfsine|positivesine|saw|custom] [duty=%]     generator
              [ampl=Vpp] [offset=V] [level=dedicated|low|high|custom] [codes=min..max] [dac=mV] [drive=factory|pwm]
              [restore=on|off] [rate=] [sweep=continuous|linear|log|burst] [dir=up|down|updown] [from=Hz] [to=Hz]
              [time=s] [cycles=] [idle=]
        tl <file> [volts=on]    table of the custom wave, one period: numbers, codes 0..4095 of the DAC or volts
        sc [name] [file=path]                                 screenshot: the screen as captures/<name>.bmp
        vw [scope|meter|gen] [parallel=on|off]                view: what it shows; parallel: all three run together
        kp <f1|f2|f3|f4|menu|up|down|left|right|mode|hold|auto|rel> [ms=100]                       press a key
        pn [brightness=10..100] [off=never|30s|1|2|5|10|30] [idle=dark|5..25]                      panel
              [autooff=never|15|30|60] [wake=keys|meter|scope|both]
        zr software|hardware [confirm=yes]                    zero of the scope, kept in the instrument ( inputs shorted );
                                                              without confirm=yes: it only says what it would do
        zx                                                    zero cancel
        dv                                                    drive: the list of the captures on the instrument's own drive
        dw / dg <name> [file]                                 save a capture on the drive / get one
        dd <name> [confirm=yes]                               delete one; without confirm=yes it only says so
        mn <s>                  monitor what changes on the instrument ( its keys, battery )
        he / cr                 health: the supply / crash: the fault an earlier run of the firmware ended in
        """;

    public override string ApiExtras => """

        The ZT703S has more: using var z = Instrument.Open<Zt703s>();
            z.Meter(seconds, count)  z.Counters(seconds)  z.Screenshot()  z.Monitoring(seconds, line => ...)
            z.Run()  z.Stop()  z.Single()  z.ForceNow()  z.AutoSet()  z.ResetStatistics()  z.PressKey(org.unirail.AdHocScope.Viewer.ZT703S_.Key.F1, ms)
            z.Table(ushort[] codes)  z.Table(phase => Math.Sin(2 * Math.PI * phase))          // custom generator wave
            z.Threshold(0, volts)  ( the logic line d0; 1 is d1; null - half way up the swing )
            z.SaveToDrive()  z.ListDrive()  z.ReadDrive("name")  z.DeleteDrive("name")    z.Zero(zero)  z.CancelZero()
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            z.Change(pack): ZT703S_.Channel Horizontal Trigger Mode MeterSettings Generator Panel; z.Subscribe(pack)
            z.Vertical(0)  z.Horizontal  z.Trigger  z.Generator  z.Mode  z.MeterSettings  z.Output  z.Panel  z.Supply  z.Identity  z.Crashed
            z.TapeStart("name", seconds);  z.TapeStop();  z.Note("text");  z.Shown(wait)
            inputs "ch1" "ch2", lines "d0" ( CH1 ) "d1" ( CH2 ); captures on a line need logic=on or mode=logic
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var typed = Codes.Line(string.Join(' ', words.Take(2).Prepend(name))).Split(' ')[0]; // the code, to say back
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        double? Number(string key, char kind) => Key(key) is { } text ? Units.Parse(text, kind, key) : null;
        bool OnOff(string value, string key) => value.ToLowerInvariant() switch
        {
            "on" or "1" or "true" => true,
            "off" or "0" or "false" => false,
            _ => throw new ScopeException($"{typed}: bad value {key}={value}", "on or off"),
        };
        bool? Switch(string key) => Key(key) is { } text ? OnOff(text, key) : null;
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", $"see h {typed}");
        T Of<T>(string key, string value) where T : struct, Enum =>
            Enum.GetNames<T>().FirstOrDefault(n => n.Equals(value, StringComparison.OrdinalIgnoreCase)) is { } found
                ? Enum.Parse<T>(found)
                : throw new ScopeException($"{typed}: bad value {key}={value}", key + " is " + string.Join('|', Enum.GetNames<T>().Select(n => n.ToLowerInvariant())));
        double Within(string key, double v, double low, double high) =>
            v >= low && v <= high ? v : throw new ScopeException($"{typed}: bad value {key}={v.ToString(CultureInfo.InvariantCulture)}", $"{key} is {low}..{high}");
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
            if (values.Remove("tdiv", out var division))
                values["div"] = division;
        }

        switch (name)
        {
            case "force":
                Done();
                Console.WriteLine(ForceNow());
                return true;
            case "run" or "stop":
                Done();
                if (name == "run") Run(); else Stop();
                Console.WriteLine(State());
                return true;
            case "autoset":
                Done();
                AutoSet();
                Console.WriteLine(Settings());
                return true;
            case "channel":
            {
                var i = InputLines.InputOf(Word(0, "ch1 or ch2"));
                var group = new D.Channel { channel = (D.ChannelId)i };
                var changed = false;
                if (words.Count > 1)
                    (group.enabled, changed) = (OnOff(words[1], "channel"), true);
                var probe = Number("probe", 'n');
                var divider = Number("probediv", 'n');
                if (probe is { } x)
                    (group.probe_numerator, group.probe_denominator, changed) =
                        ((ushort)Within("probe", x, 1, 10000), (ushort)Within("probediv", divider ?? 1, 1, 10000), true);
                else if (divider is { } d)
                    (group.probe_denominator, changed) = ((ushort)Within("probediv", d, 1, 10000), true);
                if (Number("pos", 'n') is { } position)
                    (group.position, changed) = ((byte)Within("pos", position, 0, PositionMax), true);
                if (Key("coupling") is { } coupling)
                    (group.coupling, changed) = (OneOf(coupling, Couplings, "coupling") == 1 ? Packs.CouplingDcAc.AC : Packs.CouplingDcAc.DC, true);
                var vdiv = Number("vdiv", 'v');
                Done();
                Refresh();
                if (vdiv is { } volts)
                    (group.volts_div, changed) = (Narrowest(volts, probe is { } n ? n / (divider ?? 1) : Factor(channels[i])), true);
                if (changed)
                    Change(group);
                Console.WriteLine(VerticalWords(i));
                return true;
            }
            case "timebase":
            {
                var group = new D.Horizontal();
                var changed = false;
                if (Number("div", 's') is { } seconds)
                    (group.time_div, changed) = (Holding(seconds), true);
                if (Key("len") is { } length)
                    (group.record_length, changed) = (length.ToLowerInvariant() switch
                    {
                        "64k" or "65536" => D.RecordLength.k64, "128k" or "131072" => D.RecordLength.k128,
                        "256k" or "262144" => D.RecordLength.k256, "512k" or "524288" => D.RecordLength.k512,
                        _ => throw new ScopeException($"bad value len={length}", "len is 64k|128k|256k|512k"),
                    }, true);
                if (Switch("roll") is { } roll)
                    (group.roll_auto, changed) = (roll, true);
                if (Switch("long") is { } longer)
                    (group.longer_record, changed) = (longer, true);
                if (Switch("interleave") is { } interleave)
                    (group.interleave, changed) = (interleave, true);
                Done();
                Refresh();
                if (group.interleave_hasValue && !Identity!.interleave)
                    throw new ScopeException("this instrument can not interleave");
                if (changed)
                    Change(group);
                Console.WriteLine(Settings());
                return true;
            }
            case "trigger":
            {
                var group = new D.Trigger();
                var changed = false;
                var single = false;
                if (Key("mode") is { } mode)
                {
                    var m = OneOf(mode, TriggerModes, "mode");
                    (group.mode, changed, single) = ((Packs.BasicTriggerMode)m, true, m == 2);
                }
                if (Key("src") is { } source)
                    (group.channel, changed) = ((D.ChannelId)InputLines.InputOf(source), true);
                if (Key("edge") is { } edge)
                    (group.edge, changed) = (OneOf(edge, ["rise", "fall"], "edge") == 1 ? Packs.Edge.Falling : Packs.Edge.Rising, true);
                if (Number("pos", '%') is { } pre)
                    (group.position, changed) = ((ushort)Math.Round(Within("pos", pre, 0, 100) * 10), true);
                if (Switch("reject") is { } reject)
                    (group.reject, changed) = (reject, true);
                if (Key("type") is { } type)
                    (group.tYpe, changed) = (Of<D.TriggerType>("type", type), true);
                if (Key("cond") is { } condition)
                    (group.condition, changed) = (Of<D.TriggerCondition>("cond", condition), true);
                if (Number("min", 's') is { } min)
                    (group.min_ns, changed) = ((uint)Within("min", Math.Round(min * 1e9), 0, uint.MaxValue), true);
                if (Number("max", 's') is { } max)
                    (group.max_ns, changed) = ((uint)Within("max", Math.Round(max * 1e9), 0, uint.MaxValue), true);
                if (Key("video") is { } standard)
                    (group.video_standard, changed) = (Of<D.VideoStandard>("video", standard), true);
                if (Key("event") is { } when)
                    (group.video_event, changed) = (Of<D.VideoEvent>("event", when), true);
                if (Number("line", 'n') is { } line)
                    (group.video_line, changed) = ((ushort)Within("line", line, 1, 625), true);
                var level = Number("level", 'v');
                var level2 = Number("level2", 'v');
                if (Number("code", 'n') is { } code)
                {
                    (group.level, changed) = ((sbyte)Within("code", code, -128, 127), true);
                    wantedLevel = null;
                }
                if (Number("code2", 'n') is { } code2)
                    (group.level2, changed) = ((sbyte)Within("code2", code2, -128, 127), true);
                Done();
                Refresh();
                if (changed)
                    Change(group);
                var watched = (int)Trigger.channel;
                if (level is { } volts)
                {
                    if (IsLine(watched) && !IsAnalog(watched))
                        Threshold(watched, volts);
                    else
                        SendLevel(watched, volts);
                }
                if (level2 is { } second)
                    Change(new D.Trigger { level2 = (sbyte)Within("level2", CodeOf(watched, second), -128, 127) });
                if (single)
                    Single();
                Refresh();
                Console.WriteLine($"{TriggerWords()} {StateWords()}");
                return true;
            }
            case "threshold":
            {
                Done();
                var line = Word(0, "d0 or d1");
                if (!line.StartsWith('d') && !line.StartsWith('D'))
                    throw new ScopeException($"bad line {line}", "d0 is CH1, d1 is CH2");
                var i = InputLines.InputOf(line.ToLowerInvariant());
                var text = Word(1, "the volts, mid, or use");
                if (text.Equals("use", StringComparison.OrdinalIgnoreCase))
                {
                    var use = OneOf(Word(2, "off, only or beside"), LineUses, "use");
                    LineUse(i, use);
                    Console.WriteLine($"d{i} use={LineUses[use]}");
                    return true;
                }
                double? volts = text.Equals("mid", StringComparison.OrdinalIgnoreCase) ? null : Units.Parse(text, 'v', "threshold");
                Threshold(i, volts);
                Console.WriteLine($"d{i} threshold={(volts is { } v ? Units.Volts(v) : "mid")}");
                return true;
            }
            case "window":
            {
                var first = (uint)Within("first", Number("first", 'n') ?? 0, 0, uint.MaxValue);
                var max = (uint)Within("max", Number("max", 'n') ?? 0, 0, uint.MaxValue);
                var wait = Number("wait", 's') ?? 3;
                var keep = Key("name");
                Done();
                Connect();
                Forget();
                Subscribe(new D.Subscription { frames = true, first_sample = first, max_samples = max });
                try
                {
                    if (!Acquisition.running || Acquisition.held)
                        Present();
                    var frame = Next(wait) ?? throw new ScopeException($"no capture in {Units.Fixed(wait, 0)}s", "fo, or se trig=auto");
                    var c = Keep(ToCapture(frame));
                    if (keep != null)
                        Save(keep, c);
                    var head = frame.Head;
                    Console.WriteLine($"points {head.first_sample}..{head.first_sample + head.sample_count} of {head.samples}, trigger at {head.trigger_index}");
                    Console.WriteLine(c);
                }
                finally
                {
                    if (broken == null)
                        Subscribe(new D.Subscription { first_sample = 0, max_samples = 0 });
                    Forget();
                }
                return true;
            }
            case "log":
            case "meter" when words.Count > 0 && words[0] == "log":
            {
                var seconds = Units.Parse(Word(name == "log" ? 0 : 1, "the seconds"), 's', "seconds");
                var table = Key("csv");
                Done();
                var got = Meter(seconds, int.MaxValue);
                Console.WriteLine(MeterValue.Spread(got));
                if (table != null)
                {
                    MeterValue.Table(Scope.Local(table), got);
                    Console.WriteLine(table);
                }
                return true;
            }
            case "meter":
            {
                var group = new D.MeterSettings();
                var changed = false;
                if (words.Count > 0)
                    (group.meter_function, changed) = (Functions.TryGetValue(words[0], out var known) ? known : Of<D.MeterFunction>("meter", words[0]), true);
                if (Switch("auto") is { } auto)
                    (group.auto_range, changed) = (auto, true);
                if (Number("range", 'n') is { } range)
                    (group.range_index, changed) = ((byte)Within("range", range, 0, 31), true);
                if (Switch("hold") is { } hold)
                    (group.hold, changed) = (hold, true);
                if (Switch("rel") is { } relative)
                    (group.relative, changed) = (relative, true);
                if (Key("tc") is { } couple)
                    (group.thermocouple, changed) = (Of<D.Thermocouple>("tc", couple), true);
                if (Key("junction") is { } junction)
                    (group.junction_source, changed) = (junction.ToLowerInvariant() switch
                    {
                        "manual" => D.JunctionSource.Manual, "startup" => D.JunctionSource.McuStartup, "live" => D.JunctionSource.McuLive,
                        _ => throw new ScopeException($"bad value junction={junction}", "manual|startup|live"),
                    }, true);
                if (Number("jt", 'n') is { } degrees)
                    (group.junction_deci_c, changed) = ((short)Math.Round(Within("jt", degrees, -50, 100) * 10), true);
                if (Key("unit") is { } unit)
                    (group.fahrenheit, changed) = (OneOf(unit, ["c", "f"], "unit") == 1, true);
                var count = (int)Within("n", Number("n", 'n') ?? 1, 1, 100_000);
                Done();
                Metering();
                if (changed)
                {
                    Change(group);
                    Thread.Sleep(600); // hold, relative and the range show from the meter's next reading on
                }
                Console.WriteLine(MeterValue.Spread(Meter(Math.Max(3, count), count)));
                return true;
            }
            case "resetstats":
                Done();
                ResetStatistics();
                Console.WriteLine("done");
                return true;
            case "counter":
            {
                Done();
                var got = Counters(words.Count > 0 ? Units.Parse(words[0], 's', "seconds") : 1.2);
                Console.WriteLine(got.Count > 0 ? got.ToString() : "no counter reading came: is an input on?");
                return true;
            }
            case "gen":
            {
                Refresh();
                var group = new D.Generator();
                var changed = false;
                if (words.Count > 0)
                    (group.enabled, changed) = (OnOff(words[0], "gen"), true);
                if (Number("hz", 'f') is { } hz)
                    (group.frequency_millihertz, changed) =
                        ((ulong)Math.Round(Within("hz", hz, Constants.GEN_MIN_MHZ / 1000.0, Constants.GEN_MAX_MHZ / 1000.0) * 1000), true);
                if (Key("wave") is { } wave)
                    (group.shape, changed) = ((D.Shape)OneOf(wave, Waves, "wave"), true);
                if (Number("duty", '%') is { } duty)
                    (group.duty_permille, changed) = ((ushort)Math.Round(Within("duty", duty, 0, 100) * 10), true);
                if (Key("level") is { } level)
                    (group.level, changed) = (Of<D.OutputLevel>("level", level), true);
                if (Key("codes") is { } codes)
                {
                    var parts = codes.Split("..");
                    if (parts.Length != 2 || !ushort.TryParse(parts[0], out var low) || !ushort.TryParse(parts[1], out var high) || low > high || high > 4095)
                        throw new ScopeException($"bad value codes={codes}", "codes=min..max of the DAC, 0..4095");
                    (group.level, group.minimum_code, group.maximum_code, changed) = (D.OutputLevel.Custom, low, high, true);
                }
                if (Number("dac", 'n') is { } dac)
                    (group.dac_scale_mv, changed) = ((ushort)Within("dac", dac, 1000, 2600), true);
                if (Key("drive") is { } drive)
                    (group.square_drive, changed) = (Of<D.SquareDrive>("drive", drive), true);
                if (Switch("restore") is { } restore)
                    (group.restore_at_start, changed) = (restore, true);
                if (Number("rate", 'f') is { } rate)
                    (group.arbitrary_rate_hz, changed) = ((uint)Within("rate", Math.Round(rate), 1, uint.MaxValue), true);
                if (Key("sweep") is { } sweep)
                    (group.sweep_mode, changed) = (Of<D.SweepMode>("sweep", sweep), true);
                if (Key("dir") is { } direction)
                    (group.sweep_direction, changed) = (Of<D.SweepDirection>("dir", direction), true);
                if (Number("from", 'f') is { } from)
                    (group.low_step, changed) = (SweepStep(from), true);
                if (Number("to", 'f') is { } to)
                    (group.high_step, changed) = (SweepStep(to), true);
                if (Number("time", 's') is { } time)
                    (group.time_tenths, changed) = ((ushort)Within("time", Math.Round(time * 10), 1, 6000), true);
                if (Number("cycles", 'n') is { } cycles)
                    (group.cycles, changed) = ((byte)Within("cycles", cycles, 0, 255), true);
                if (Number("idle", 'n') is { } idle)
                    (group.idle, changed) = ((byte)Within("idle", idle, 0, 255), true);
                var amplitude = Number("ampl", 'v');
                var offset = Number("offset", 'v');
                Done();
                if (amplitude != null || offset != null)
                {
                    Amplitude(ref group, amplitude, offset);
                    changed = true;
                }
                var dutyGiven = group.duty_permille_hasValue;
                if (changed)
                    Change(group);
                Console.WriteLine(GeneratorWords());
                if (dutyGiven)
                    DutyNote();
                Console.WriteLine($"output {(Output.running ? "running" : "not running")} status={Output.status} fault={Output.fault} faults={Output.faults} custom_points={Output.arbitrary_points}");
                return true;
            }
            case "table":
            {
                var volts = Switch("volts") == true;
                Done();
                var path = Word(0, "a file of numbers");
                if (!File.Exists(Scope.Local(path)))
                    throw new ScopeException($"no file {path}", "numbers separated by spaces, commas or lines");
                Refresh();
                var full = DacFull;
                Table(File.ReadAllText(path).Split([' ', '\t', '\r', '\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries)
                    .Select(word => double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                        ? Math.Round(volts ? value / full * 4095 : value) is >= 0 and <= 4095 and var code ? (ushort)code
                            : throw new ScopeException($"{path}: {word} is outside the output", volts ? $"0..{Units.Volts(full)}" : "codes are 0..4095")
                        : throw new ScopeException($"{path}: {word} is not a number", "numbers only"))
                    .ToArray());
                Console.WriteLine($"{Output.arbitrary_points} points loaded; play them: se wave=custom gen=1k");
                return true;
            }
            case "shot" or "screenshot":
            {
                var path = Key("file");
                Done();
                if (path == null)
                {
                    var called = words.Count > 0 ? words[0] : "screen";
                    Directory.CreateDirectory(Folder);
                    path = Path.Combine(Folder, Path.HasExtension(called) ? called : called + ".bmp");
                }
                var image = Screenshot();
                File.WriteAllBytes(Scope.Local(path), image);
                Console.WriteLine($"{path}: {image.Length} bytes");
                return true;
            }
            case "view":
            {
                var group = new D.Mode();
                var changed = false;
                if (words.Count > 0)
                    (group.screen, changed) = ((D.InstrumentMode)OneOf(words[0], ["scope", "meter", "gen"], "view"), true);
                if (Switch("parallel") is { } together)
                    (group.parallel, changed) = (together, true);
                Done();
                Refresh();
                if (changed)
                    Change(group);
                Console.WriteLine($"screen {Mode.screen.ToString().ToLowerInvariant()}, parallel {(Mode.parallel ? "on" : "off")}");
                return true;
            }
            case "key":
            {
                var word = Word(0, "a key").ToLowerInvariant();
                var ms = (int)Within("ms", Number("ms", 'n') ?? 100, 30, 10_000);
                Done();
                PressKey(word switch { "hold" => D.Key.HoldSave, "auto" => D.Key.AutoRange, "rel" => D.Key.Relative, _ => Of<D.Key>("key", word) }, ms);
                Console.WriteLine(Settings());
                return true;
            }
            case "panel":
            {
                var group = new D.Panel();
                var changed = false;
                if (Number("brightness", 'n') is { } light)
                    (group.brightness, changed) = ((byte)Within("brightness", light, 10, 100), true);
                if (Key("off") is { } off)
                    (group.backlight_off, changed) = ((D.BacklightOff)OneOf(off, ["never", "30s", "1", "2", "5", "10", "30"], "off"), true);
                if (Key("idle") is { } idle)
                    (group.idle_level, changed) = ((D.IdleLevel)OneOf(idle, ["dark", "5", "10", "15", "20", "25"], "idle"), true);
                if ((Key("poweroff") ?? Key("autooff")) is { } after)
                    (group.power_off, changed) = ((D.PowerOff)OneOf(after, ["never", "15", "30", "60"], "poweroff"), true);
                if (Key("wake") is { } wake)
                    (group.wake, changed) = (Of<D.Wake>("wake", wake), true);
                Done();
                Refresh();
                if (changed)
                    Change(group);
                Console.WriteLine($"brightness {Panel.brightness}, backlight off {Panel.backlight_off}, idle {Panel.idle_level}, power off {Panel.power_off}, wake {Panel.wake}");
                return true;
            }
            case "zero":
            {
                var what = Word(0, "software or hardware ( cancel: zx )").ToLowerInvariant();
                var yes = what != "cancel" && FirmwareImage.Confirmed(values);
                Done();
                if (what == "cancel")
                    CancelZero();
                else
                {
                    var zero = Of<D.Zero>("zero", what);
                    if (!yes)
                    {
                        FirmwareImage.Tell($"the instrument zeroes the scope ( {what} ) and keeps the result", [
                            "a signal on CH1 or CH2 goes into the zero: both inputs shorted to ground first, ask the person",
                            "there is no way back to the factory zero over the link",
                            "it takes a while; zx stops it",
                        ]);
                        return true;
                    }
                    Zero(zero);
                }
                Console.WriteLine($"zero in force: {Zeroing.in_force}, last zeroing: {Zeroing.result}");
                return true;
            }
            case "drive":
                if (words is ["del", ..])
                {
                    var gone = Word(1, "the name");
                    if (FirmwareImage.ForGood(values, typed, $"deletes {gone} of the drive of the instrument",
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
                            Console.WriteLine($"{f.Name}  {f.Bytes} bytes{(f.Written is { } t ? "  " + t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "")}");
                        Console.WriteLine($"{files.Count} files, {free / 1024} KB free");
                        break;
                    }
                    case "save":
                        SaveToDrive();
                        Console.WriteLine("saved");
                        break;
                    case "get":
                    {
                        var file = Word(1, "the name");
                        var path = words.Count > 2 ? words[2] : Path.Combine(Folder, Path.GetFileName(file));
                        var bytes = ReadDrive(file);
                        if (words.Count <= 2)
                            Directory.CreateDirectory(Folder);
                        File.WriteAllBytes(Scope.Local(path), bytes);
                        Console.WriteLine($"{path}: {bytes.Length} bytes");
                        break;
                    }
                    default:
                        throw new ScopeException("dv ( the list ), dw ( save ), dg <name> [file] ( get ), dd <name> ( delete )");
                }
                return true;
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "health":
                Done();
                Refresh();
                Console.WriteLine(Supply is { } s ? Words(s) : "the instrument tells no supply");
                return true;
            case "crash":
                Done();
                Refresh();
                Console.WriteLine(Crashed is { } fault
                    ? $"fault of an earlier run: {fault.cause} in the {fault.image.ToString().ToLowerInvariant()} image, pc=0x{fault.pc:x8} lr=0x{fault.lr:x8} cfsr=0x{fault.cfsr:x8} hfsr=0x{fault.hfsr:x8} detail=0x{fault.detail:x8}"
                    : "no fault on record");
                return true;
            default:
                return false;
        }
    }
}
