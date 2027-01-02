// What only the Hantek 2xx2 has: the auto set of the instrument, the multimeter, the calibration of its zero, its keys,
// screen, panel and counters, the spectrum on its screen and the generator's shapes, as typed methods for scripts and as
// words of the command line. Left out on purpose: the firmware update - it changes the instrument for good.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.Hantek2xx2_;
using On = org.unirail.AdHocScope.Hantek2xx2Link.Actor0.Start.OnReceiveD;
using L = org.unirail.AdHocScope.Hantek2xx2Link;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.Hantek2xx2;

namespace AdHocScope;

public sealed partial class Hantek2xx2
{
    const int Columns = 320, Rows = 240;

    static readonly string[] MeterWords = ["vdc", "vac", "mvdc", "res", "cont", "diode", "cap", "adc", "aac", "madc", "maac"]; // MeterFunction

    Action<D.MeterReading>? metering;
    D.ZeroInterleave? zeros;
    D.Diagnostics? counters;
    readonly byte[] screen = new byte[D.ROW_BYTES * Rows];
    int rows;

    static void RegisterCommands()
    {
        On.Hantek2xx2_MeterReading.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            o.LastReading = p;
            o.metering?.Invoke(p);
        });
        On.Hantek2xx2_ZeroInterleave.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.zeros = p);
        On.Hantek2xx2_Diagnostics.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.counters = p);
        On.Hantek2xx2_ScreenRow.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            var pixels = CollectionsMarshal.AsSpan(p._pixels);
            if (p.row >= Rows || pixels.Length > D.ROW_BYTES)
                return;
            pixels.CopyTo(o.screen.AsSpan(p.row * D.ROW_BYTES));
            o.rows++;
        });
    }

    /// <summary>The last reading of the multimeter that came.</summary>
    public D.MeterReading? LastReading { get; private set; }

    // ------------------------------------------------------------------------------------------- the commands

    /// <summary>Captures go on.</summary>
    public void Run()
    {
        Refresh();
        ScopeScreen();
        Change(new D.Trigger { running = true });
        Refresh();
    }

    /// <summary>The present capture is held.</summary>
    public void Stop()
    {
        Change(new D.Trigger { running = false });
        Refresh();
    }

    /// <summary>One triggered capture, then held.</summary>
    public void Single()
    {
        Refresh();
        ScopeScreen();
        Change(new D.Trigger { sweep = D.Sweep.Single, running = true });
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow() => Keep(Force());

    /// <summary>The auto set of the instrument itself: it looks for a signal and sets inputs, time base and trigger.</summary>
    public void AutoSet()
    {
        Do(D.Done.Action.AutoSet, c => L.Actor0.Start.send_AutoSet(c), 60_000);
        wantedLevel = null;
        Refresh();
        Forget();
    }

    /// <summary>The settings of the first start: scope, generator, meter and screen.</summary>
    public void ResetSettings()
    {
        Do(D.Done.Action.ResetSettings, c => L.Actor0.Start.send_ResetSettings(c), 15_000);
        for (var i = 0; i < 2; i++)
            (inputs.AsLine[i], inputs.AlsoAnalog[i], inputs.Threshold[i]) = (false, false, null);
        inputs.Save();
        wantedLevel = null;
        Refresh();
        Forget();
    }

    /// <summary>A key of the instrument is held that long.</summary>
    public void PressKey(D.Key key, int holdMs = 100)
    {
        if (holdMs is < 0 or > 10_000)
            throw new ScopeException($"bad value ms={holdMs}", "a key is held 0..10000 ms");
        var p = new D.PressKey { key = key, hold_ms = (ushort)holdMs };
        Do(D.Done.Action.PressKey, c => L.Actor0.Start.send(p, c), holdMs + 5000);
        Refresh();
        Forget();
    }

    /// <summary>The statistics of the multimeter start anew.</summary>
    public void ResetStatistics() => Do(D.Done.Action.ResetStatistics, c => L.Actor0.Start.send_ResetStatistics(c));

    /// <summary>Measures the zeros of the inputs that are on and stores them in the instrument. Both inputs at 0 V;
    /// about half a minute.</summary>
    public void ZeroCalibrate() => Do(D.Done.Action.ZeroCalibrate, c => L.Actor0.Start.send_Hantek2xx2_ZeroCalibrate(c), 90_000);

    /// <summary>Forgets the zero calibration.</summary>
    public void ZeroClear() => Do(D.Done.Action.ZeroClear, c => L.Actor0.Start.send_Hantek2xx2_ZeroClear(c), 10_000);

    /// <summary>The measured zeros of the interleaved sampling, tenths of a code; CH1 then CH2, at 250, 200, 142.9 and
    /// 76.9 MS/s, the even and the odd samples; -32768: not measured.</summary>
    public short[] ZeroInterleave()
    {
        zeros = null;
        Ask(D.ZeroInterleave.__id_, c => L.Actor0.Start.send_Hantek2xx2_ReadZeroInterleave(c));
        return zeros!._tenths ?? [];
    }

    /// <summary>Counters of the firmware: memory, captures, the link.</summary>
    public D.Diagnostics Diagnostics()
    {
        Ask(D.Diagnostics.__id_, c => L.Actor0.Start.send_Hantek2xx2_GetDiagnostics(c));
        return counters!;
    }

    /// <summary>One period of the custom wave, 512 points: 0 is its lowest point, 255 the highest; ampl and offset scale
    /// it. Another number of points is stretched to 512. It plays with wave=custom.</summary>
    public void Table(ReadOnlySpan<byte> codes)
    {
        Refresh();
        if (Identity!.generator == false && !Generator.forced)
            throw new ScopeException("this model has no generator", "a C model has only the square test signal");
        if (codes.Length == 0)
            throw new ScopeException("an empty wave", $"one period is up to {D.GEN_TABLE} points");
        var table = new D.WaveTable();
        var samples = table.samples_new();
        for (var i = 0; i < samples.Length; i++)
            samples[i] = codes[(int)((long)i * codes.Length / samples.Length)];
        var told = Problems;
        var before = Count(D.WaveTable.__id_);
        Send(c => L.Actor0.Start.send(table, c));
        var answered = Wait(() => heard.GetValueOrDefault(D.WaveTable.__id_) > before || problems.Count > told, 5000);
        Refused(told);
        if (!answered)
            throw new ScopeException("the instrument does not tell that it took the wave", Again);
    }

    /// <summary>The custom wave from a function of the phase 0 .. 1 that returns -1 .. 1.</summary>
    public void Table(Func<double, double> shape) =>
        Table([.. Enumerable.Range(0, D.GEN_TABLE).Select(i => (byte)Math.Round((Math.Clamp(shape(i / (double)D.GEN_TABLE), -1, 1) + 1) * 127.5))]);

    // ------------------------------------------------------------------------------------------- the multimeter

    static string UnitOf(D.MeterUnit unit) => unit switch
    {
        D.MeterUnit.Volt => "V", D.MeterUnit.Ampere => "A", D.MeterUnit.Ohm => "Ohm", D.MeterUnit.Farad => "F",
        D.MeterUnit.Hertz => "Hz", D.MeterUnit.Percent => "%", _ => "",
    };

    static MeterValue Reading(double time, D.MeterReading r)
    {
        var name = (int)r.measure < MeterWords.Length ? MeterWords[(int)r.measure] : r.measure.ToString();
        var ok = r.status == D.MeterReading.Status.Ok;
        var digits = r.digits / Math.Pow(10, r.decimals);
        var unit = (r.prefix switch { -9 => "n", -6 => "u", -3 => "m", 3 => "k", 6 => "M", _ => "" }) + UnitOf(r.unit);
        var shown = r.status switch
        {
            D.MeterReading.Status.Ok => Units.Fixed(digits, r.decimals),
            D.MeterReading.Status.Overload => "OL",
            D.MeterReading.Status.NoNumber => "----",
            _ => "",
        };
        double? value = ok ? digits * Math.Pow(10, r.prefix) : null;
        var words = $"{name} {shown} {unit}".TrimEnd() + string.Concat(r.ac ? " AC" : "", r.dc ? " DC" : "", r.auto_range ? " auto" : "",
            r.hold ? " HOLD" : "", r.relative ? " REL" : "", r.low_battery ? " LOW-BATTERY" : "", ok ? "" : $" status={r.status}");
        if (r.statistics is { count: > 0 } s)
        {
            var scale = Math.Pow(10, s.exponent);
            var of = UnitOf(r.unit);
            words += $" ( of the meter's {s.count}: min={Units.Si(s.min * scale, of)} mean={Units.Si(s.mean * scale, of)} max={Units.Si(s.max * scale, of)} )";
        }
        return new MeterValue(time, name, r.unit == D.MeterUnit.None ? name : r.unit.ToString().ToLowerInvariant(), value, shown, unit,
            r.status.ToString(), words, r);
    }

    /// <summary>The readings of the multimeter for that long, or until there are count of them. The multimeter is turned
    /// on and left on: the scope stands still meanwhile.</summary>
    public Listed<MeterValue> Meter(double seconds = 8, int count = 1, Action<MeterValue>? each = null)
    {
        Refresh();
        if (!Multimeter.on)
            Change(new D.Meter { on = true });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var list = new Listed<MeterValue>();
        var wanted = Multimeter.measure;
        var had = Subscription.meter; // of another viewer
        lock (gate)
            metering = p =>
            {
                // the first ones after a change of the function have no number yet, or are of the function before
                if (p.time_ms == 0 || p.status == D.MeterReading.Status.NoData || p.measure != wanted || list.Count >= count)
                    return;
                var reading = Reading(clock.Elapsed.TotalSeconds, p);
                list.Add(reading);
                each?.Invoke(reading);
            };
        try
        {
            Subscribe(new D.Subscription { meter = true });
            Wait(() => list.Count >= count, seconds * 1000);
        }
        finally
        {
            lock (gate)
                metering = null;
            if (broken == null && !had)
                Subscribe(new D.Subscription { meter = false });
        }
        return list.Count > 0 ? list : throw new ScopeException("no reading of the multimeter comes", "is it on hold, or its function not answering? see: s");
    }

    // ------------------------------------------------------------------------------------------- the screen

    /// <summary>The picture of the screen of the instrument, 320 x 240, as a .png file. A screen that is dark while the
    /// instrument is watched is given back first.</summary>
    public byte[] Screenshot()
    {
        Refresh();
        if (Panel.remote || Subscription.frames || Subscription.settings || Subscription.state || Subscription.meter)
        {
            Change(new D.Panel { remote = false });
            Thread.Sleep(500); // it draws
        }
        var told = Problems;
        lock (gate)
            rows = 0;
        Send(c => L.Actor0.Start.send_ReadScreen(c));
        var whole = Wait(() => rows >= Rows || problems.Count > told, 15_000);
        Refused(told);
        if (!whole)
            throw new ScopeException($"the screen did not come: {rows} rows of {Rows}", "repeat");
        lock (gate)
            return Png(screen);
    }

    // pixels: RGB565, the low byte first
    static byte[] Png(ReadOnlySpan<byte> pixels)
    {
        var raw = new byte[Rows * (1 + Columns * 3)];
        for (var y = 0; y < Rows; y++)
            for (var x = 0; x < Columns; x++)
            {
                var p = BinaryPrimitives.ReadUInt16LittleEndian(pixels[((y * Columns + x) * 2)..]);
                var at = y * (1 + Columns * 3) + 1 + x * 3;
                raw[at] = (byte)((p >> 11) * 255 / 31);
                raw[at + 1] = (byte)((p >> 5 & 63) * 255 / 63);
                raw[at + 2] = (byte)((p & 31) * 255 / 31);
            }
        var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, true))
            zlib.Write(raw);
        var file = new MemoryStream();
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        Span<byte> head = stackalloc byte[13];
        head.Clear();
        BinaryPrimitives.WriteInt32BigEndian(head, Columns);
        BinaryPrimitives.WriteInt32BigEndian(head[4..], Rows);
        (head[8], head[9]) = (8, 2); // 8 bits, RGB
        Chunk(file, "IHDR"u8, head);
        Chunk(file, "IDAT"u8, packed.ToArray());
        Chunk(file, "IEND"u8, []);
        return file.ToArray();
    }

    static void Chunk(Stream to, ReadOnlySpan<byte> kind, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        to.Write(word);
        to.Write(kind);
        to.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~Crc(data, Crc(kind, uint.MaxValue)));
        to.Write(word);
    }

    static uint Crc(ReadOnlySpan<byte> bytes, uint crc)
    {
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = crc >> 1 ^ (0xEDB88320 & (uint)-(int)(crc & 1));
        }
        return crc;
    }

    // ------------------------------------------------------------------------------------------- watching the panel

    /// <summary>Tells what changes on the instrument ( its keys, readings of a multimeter that is on, battery ) for that
    /// long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Refresh();
        string Now() => Settings() + "\n" + Words(Supply) +
                        (Multimeter.on && LastReading is { time_ms: > 0 } r ? "\nreading " + Reading(0, r).Words : "");
        var was = Subscription;
        Subscribe(new D.Subscription { settings = true, state = true, health = true, meter = true });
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
                Subscribe(new D.Subscription { settings = was.settings, state = was.state, health = was.health, meter = was.meter });
        }
    }

    // ------------------------------------------------------------------------------------------- the words

    static string MeterWord(D.MeterFunction function) => (int)function < MeterWords.Length ? MeterWords[(int)function] : function.ToString();

    /// <summary>What an input is taken as, kept on this computer: 0 - volts, 1 - volts and the logic line of it,
    /// 2 - the line alone.</summary>
    void LineUse(int i, int use)
    {
        Refresh();
        (inputs.AsLine[i], inputs.AlsoAnalog[i]) = (use > 0, use == 1);
        inputs.Save();
        if (channels[i].logic) // another viewer had the instrument make the line: it is made here
            Change(new D.Vertical { channel = (D.ChannelId)i, logic = false });
        Forget();
    }

    public override string Extras => """
        fo                      force: a capture now, whatever the trigger says
        r / x                   run / stop: captures go on / hold the present one
        as                      autoset: the instrument's own automatic setup ( a is the computer's )
        ch ch1|ch2 [on|off] [vdiv=1V] [pos=div] [coupling=dc|ac|gnd] [probe=1|10|100|1000] [bw=on|off]   channel: one input
        tb [div=1ms] [pos=div] [view=yt|roll|xy|fft] [limit=off|grade100|grade80|grade40] [interleave=on|off]    timebase
        tg [mode=auto|normal|single] [src=ch1|ch2] [edge=rise|fall|either] [level=V|code=-100..100]      trigger
        th d0|d1 <V|mid>        threshold of a logic line ( CH1, CH2 )
        th d0|d1 line off|on|only    the input as volts, as volts and a logic line, as the line alone
        fs [log=on|off] [window=rectangular|hann|flattop]     the instrument's spectrum
              [avg=off|of4|of16|of64|maxhold] [ref=dBV] [db=10|5|2]
        ge [on|off] [hz=] [wave=sine|square|triangle|saw|ramp|trapezoid|custom] [duty=%] [sym=%]        generator
              [rise=%] [high=%] [fall=%] [ampl=Vpp] [offset=V] [screen=on|off] [forced=on|off]
              forced: take a C model for a D one
        tl <file>               table of the custom wave, one period of numbers 0..255 ( stretched to 512 points )
        mt [vdc|vac|mvdc|res|cont|diode|cap|adc|aac|madc|maac|off] [hold=on|off] [rel=on|off] [n=1]      meter
              settings, readings; the multimeter stops the scope, off: back to it
        ml <seconds> [csv=file]                               meter log: every reading of that time ( or: lg )
        zs                      reset statistics: those the meter of the instrument keeps start anew
        vw [scope|meter|gen]    view: what the instrument shows
        sc [name] [file=path]                                 screenshot: the screen as captures/<name>.png
        kp <f1|f2|f3|f4|menu|awg|dmm|scope|enter|up|down|left|right|multi|auto|trig|runstop|time|channel> [ms=100]
              press a key of the instrument
        pn [brightness=1..10] [sound=on|off] [persist=off|seconds1|seconds5|infinite]                  panel
              [cursors=off|time|voltage|both] [xa=col] [xb=col] [ya=px] [yb=px] [remote=on|off]
              remote=off: the screen, dark while watched, is back
        zr                      zeros as measured
        zc / zl [confirm=yes]   zero calibration, both inputs at 0 V, kept in the instrument / clear it
        rt [confirm=yes]        reset: all settings of the instrument as at the first start; zc, zl, rt without
                                confirm=yes only say what they would do
        mn <s>                  monitor what changes on the instrument ( its keys, readings, battery )
        he / di                 health: the battery / diagnostics: counters of the firmware
        """;

    public override string ApiExtras => """

        The Hantek has more: using var h = Instrument.Open<Hantek2xx2>();
            h.Meter(seconds, count)  h.Screenshot()  h.Monitoring(seconds, line => ...)  h.Diagnostics()
            h.Run()  h.Stop()  h.Single()  h.ForceNow()  h.AutoSet()  h.ResetStatistics()  h.PressKey(org.unirail.AdHocScope.Viewer.Hantek2xx2_.Key.F1, ms)
            h.Table(byte[] codes)  h.Table(phase => Math.Sin(2 * Math.PI * phase))          // custom generator wave ( D models )
            h.ZeroCalibrate()  h.ZeroClear()  h.ZeroInterleave()  h.ResetSettings()
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            h.Threshold(0, volts)  ( the logic line d0; 1 is d1; null - half way up the swing )
            h.Change(pack): Hantek2xx2_.Vertical Horizontal Trigger Spectrum Generator Meter Panel; h.Subscribe(pack)
            h.Vertical(0)  h.Horizontal  h.Trigger  h.Spectrum  h.Generator  h.Multimeter  h.Panel  h.Supply  h.Identity
            h.TapeStart("name", seconds);  h.TapeStop();  h.Note("text");  h.Shown(wait)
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
        byte? Percent(string key) => Number(key, '%') is { } p ? (byte)Math.Round(Within(key, p, 0, 100)) : null;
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
                var v = new D.Vertical { channel = (D.ChannelId)i };
                var changed = false;
                if (words.Count > 1)
                    (v.on, changed) = (OnOff(words[1], "channel"), true);
                var probe = Number("probe", 'n');
                if (probe is { } factor)
                    (v.probe, changed) = (ProbeOf(factor, "probe"), true);
                if (Key("coupling") is { } coupling)
                    (v.coupling, changed) = ((D.Coupling)OneOf(coupling, Couplings, "coupling"), true);
                if (Number("pos", 'n') is { } position)
                    (v.position, changed) = ((sbyte)Math.Round(Within("pos", position, -4, 4) * Steps), true);
                if (Switch("bw") is { } limit)
                    (v.bandwidth_limit, changed) = (limit, true);
                var vdiv = Number("vdiv", 'v');
                Done();
                Refresh();
                if (vdiv is { } volts)
                {
                    var of = probe is { } x ? (int)x : Factor(channels[i].probe);
                    var at = Array.FindIndex(Constants.UV_PER_DIV, uv => Math.Abs(uv / 1e6 * of - volts) < volts * 0.001);
                    (v.volts_div, changed) = (at >= 0 ? (Packs.VoltsDiv)at : throw new ScopeException($"no {Units.Si(volts, "V")}/div",
                        $"with probe x{of}: " + string.Join(' ', Constants.UV_PER_DIV.Select(uv => Units.Si(uv / 1e6 * of, "V")))), true);
                }
                if (changed)
                    Change(v);
                Console.WriteLine(VerticalWords(i));
                return true;
            }
            case "timebase":
            {
                var h = new D.Horizontal();
                var changed = false;
                if (Number("div", 's') is { } seconds)
                {
                    var at = Array.FindIndex(Constants.PS_PER_DIV, ps => Math.Abs(ps * 1e-12 - seconds) < seconds * 0.001);
                    (h.time_div, changed) = (at >= 0 ? (D.TimeDiv)at
                        : throw new ScopeException($"no time base {Units.Si(seconds, "s")}/div", "1, 2, 5 steps from 5ns to 500s"), true);
                }
                if (Number("pos", 'n') is { } position)
                    (h.position, changed) = ((short)Math.Round(Within("pos", position, -9, 9) * Steps), true);
                if (Key("view") is { } view)
                    (h.view, changed) = (Of<D.View>("view", view), true);
                if (Key("limit") is { } limit)
                    (h.rate_limit, changed) = (Of<D.RateLimit>("limit", limit), true);
                if (Switch("interleave") is { } interleave)
                    (h.interleave, changed) = (interleave, true);
                Done();
                Refresh();
                if (h.view_hasValue && h.view == D.View.Roll && h.time_div_hasValue) // roll needs the slow time base already
                    Change(new D.Horizontal { time_div = h.time_div });
                if (changed)
                    Change(h);
                Console.WriteLine(Settings());
                return true;
            }
            case "trigger":
            {
                var t = new D.Trigger();
                var changed = false;
                if (Key("mode") is { } mode)
                    (t.sweep, t.running, changed) = ((D.Sweep)OneOf(mode, TriggerModes, "mode"), true, true);
                if (Key("src") is { } source)
                    (t.source, changed) = ((D.ChannelId)InputLines.InputOf(source), true);
                if (Key("edge") is { } edge)
                    (t.slope, changed) = ((D.Slope)OneOf(edge, Edges, "edge"), true);
                if (Number("code", 'n') is { } code)
                {
                    (t.level, changed) = ((sbyte)Within("code", code, -100, 100), true);
                    wantedLevel = null;
                }
                var level = Number("level", 'v');
                Done();
                Refresh();
                if (changed)
                    Change(t);
                var watched = (int)Trigger.source;
                if (level is { } volts)
                {
                    if (IsLine(watched) && !IsAnalog(watched))
                        Threshold(watched, volts);
                    else
                        SendLevel(watched, volts);
                }
                Refresh();
                Console.WriteLine(TriggerWords());
                return true;
            }
            case "threshold":
            {
                Done();
                var line = Word(0, "d0 or d1");
                if (!line.StartsWith('d') && !line.StartsWith('D'))
                    throw new ScopeException($"bad line {line}", "d0 is CH1, d1 is CH2");
                var i = InputLines.InputOf(line);
                var text = Word(1, "the volts, mid, or line off|on|only");
                if (text.Equals("line", StringComparison.OrdinalIgnoreCase))
                {
                    var use = OneOf(Word(2, "off, on or only"), ["off", "on", "only"], "line");
                    LineUse(i, use);
                    Console.WriteLine($"d{i} line {(use == 0 ? "off" : use == 1 ? "on" : "only")}");
                    return true;
                }
                double? volts = text.Equals("mid", StringComparison.OrdinalIgnoreCase) ? null : Units.Parse(text, 'v', "threshold");
                Threshold(i, volts);
                Console.WriteLine($"d{i} threshold={(volts is { } v ? Units.Volts(v) : "mid")}");
                return true;
            }
            case "spectrum":
            {
                var s = new D.Spectrum();
                var changed = false;
                if (Switch("log") is { } log)
                    (s.log_frequency, changed) = (log, true);
                if (Key("window") is { } window)
                    (s.window, changed) = (Of<D.Window>("window", window), true);
                if (Key("avg") is { } average)
                    (s.average, changed) = (Of<D.Average>("avg", average), true);
                if (Number("ref", 'n') is { } reference)
                    (s.reference_cdb, changed) = ((short)Math.Round(Within("ref", reference, -160, 120) * 100), true);
                if (Number("db", 'n') is { } db)
                    (s.db_per_division, changed) = (db is 10 or 5 or 2 ? (byte)db : throw new ScopeException($"bad value db={db}", "10, 5 or 2"), true);
                Done();
                Refresh();
                if (changed)
                    Change(s);
                var now = Spectrum;
                Console.WriteLine($"spectrum log={(now.log_frequency ? "on" : "off")} window={now.window.ToString().ToLowerInvariant()} avg={now.average.ToString().ToLowerInvariant()} " +
                                  $"ref={Units.Fixed(now.reference_cdb / 100.0, 2)}dBV db={now.db_per_division}  ( shown with tb view=fft )");
                return true;
            }
            case "gen":
            {
                var g = new D.Generator();
                var changed = false;
                if (words.Count > 0)
                    (g.output, changed) = (OnOff(words[0], "gen"), true);
                if (Number("hz", 'f') is { } hz)
                    (g.frequency_hz, changed) = ((uint)Math.Round(Within("hz", hz, Constants.GEN_MIN_MHZ / 1000.0, Constants.GEN_MAX_MHZ / 1000.0)), true);
                if (Key("wave")?.ToLowerInvariant() is { } wave)
                {
                    if (wave == "ramp")
                        g.wave = D.Wave.Ramp;
                    else
                        Shape(g, wave);
                    changed = true;
                }
                if (Percent("duty") is { } duty)
                    (g.duty_percent, changed) = (duty, true);
                if (Percent("sym") is { } symmetry)
                    (g.symmetry_percent, changed) = (symmetry, true);
                if (Percent("rise") is { } rise)
                    (g.rise_percent, changed) = (rise, true);
                if (Percent("high") is { } high)
                    (g.high_percent, changed) = (high, true);
                if (Percent("fall") is { } fall)
                    (g.fall_percent, changed) = (fall, true);
                if (Number("ampl", 'v') is { } amplitude)
                    (g.amplitude_mv, changed) = (Peak(amplitude), true);
                if (Number("offset", 'v') is { } offset)
                    (g.offset_mv, changed) = (OffsetOf(offset), true);
                if (Switch("screen") is { } shown)
                    (g.on_screen, changed) = (shown, true);
                if (Switch("forced") is { } forced)
                    (g.forced, changed) = (forced, true);
                Done();
                Refresh();
                var dutyGiven = g.duty_percent_hasValue;
                if (changed)
                    Change(g);
                Console.WriteLine(GeneratorWords());
                if (dutyGiven)
                    DutyNote();
                return true;
            }
            case "table":
            {
                Done();
                var path = Word(0, "a file of numbers");
                if (!File.Exists(Scope.Local(path)))
                    throw new ScopeException($"no file {path}", "numbers 0..255 separated by spaces, commas or lines");
                Table(File.ReadAllText(path).Split([' ', '\t', '\r', '\n', ',', ';'], StringSplitOptions.RemoveEmptyEntries)
                    .Select(word => byte.TryParse(word, out var code) ? code : throw new ScopeException($"{path}: {word} is not a point", "numbers 0..255"))
                    .ToArray());
                Console.WriteLine("the custom wave is loaded; play it: se wave=custom gen=1k");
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
                var m = new D.Meter();
                var changed = false;
                if (words.Count > 0)
                {
                    var word = words[0].ToLowerInvariant();
                    if (word is "on" or "off")
                        m.on = word == "on";
                    else
                        (m.measure, m.on) = ((D.MeterFunction)OneOf(word, MeterWords, "meter"), true);
                    changed = true;
                }
                if (Switch("hold") is { } hold)
                    (m.hold, changed) = (hold, true);
                if (Switch("rel") is { } relative)
                    (m.relative, changed) = (relative, true);
                var count = (int)Within("n", Number("n", 'n') ?? 1, 1, 100_000);
                Done();
                Refresh();
                if (changed)
                    Change(m);
                if (m.on_hasValue && !m.on)
                {
                    Console.WriteLine("the multimeter is off");
                    return true;
                }
                if (Multimeter.on && Multimeter.hold)
                    Console.WriteLine($"meter {MeterWord(Multimeter.measure)} on hold");
                else
                    Console.WriteLine(MeterValue.Spread(Meter(Math.Max(8, count), count)));
                return true;
            }
            case "resetstats":
                Done();
                ResetStatistics();
                Console.WriteLine("done");
                return true;
            case "view":
            {
                var what = words.Count > 0 ? (D.Screen)OneOf(words[0], ["scope", "meter", "gen"], "view") : (D.Screen?)null;
                Done();
                Refresh();
                switch (what)
                {
                    case D.Screen.Scope:
                        ScopeScreen();
                        break;
                    case D.Screen.Meter:
                        Change(new D.Meter { on = true });
                        break;
                    case D.Screen.Generator:
                        Change(new D.Generator { on_screen = true });
                        break;
                }
                Refresh();
                Console.WriteLine($"screen {Acquisition.screen.ToString().ToLowerInvariant()}");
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
                    path = Path.Combine(Folder, Path.HasExtension(called) ? called : called + ".png");
                }
                var image = Screenshot();
                File.WriteAllBytes(Scope.Local(path), image);
                Console.WriteLine($"{path}: {image.Length} bytes");
                return true;
            }
            case "key":
            {
                var word = Word(0, "a key");
                var ms = (int)Within("ms", Number("ms", 'n') ?? 100, 0, 10_000);
                Done();
                PressKey(Of<D.Key>("key", word), ms);
                Console.WriteLine(Settings());
                return true;
            }
            case "panel":
            {
                var p = new D.Panel();
                var changed = false;
                if (Number("brightness", 'n') is { } light)
                    (p.backlight, changed) = ((byte)Within("brightness", light, 1, 10), true);
                if (Switch("sound") is { } sound)
                    (p.sound, changed) = (sound, true);
                if (Key("persist") is { } persistence)
                    (p.persistence, changed) = (Of<D.Persistence>("persist", persistence), true);
                if (Key("cursors") is { } cursors)
                    (p.cursor_mode, changed) = (Of<D.CursorMode>("cursors", cursors), true);
                if (Number("xa", 'n') is { } xa)
                    (p.cursor_xa, changed) = ((short)Within("xa", xa, -150, 149), true);
                if (Number("xb", 'n') is { } xb)
                    (p.cursor_xb, changed) = ((short)Within("xb", xb, -150, 149), true);
                if (Number("ya", 'n') is { } ya)
                    (p.cursor_ya, changed) = ((sbyte)Within("ya", ya, -99, 100), true);
                if (Number("yb", 'n') is { } yb)
                    (p.cursor_yb, changed) = ((sbyte)Within("yb", yb, -99, 100), true);
                if (Switch("remote") is { } remote)
                    (p.remote, changed) = (remote, true);
                Done();
                Refresh();
                if (changed)
                    Change(p);
                var now = Panel;
                Console.WriteLine($"brightness {now.backlight}, sound {(now.sound ? "on" : "off")}, persistence {now.persistence.ToString().ToLowerInvariant()}, " +
                                  $"cursors {now.cursor_mode.ToString().ToLowerInvariant()} xa={now.cursor_xa} xb={now.cursor_xb} ya={now.cursor_ya} yb={now.cursor_yb}, " +
                                  $"keys act on ch{(int)now.keys_channel + 1}, remote {(now.remote ? "on ( screen off )" : "off")}");
                return true;
            }
            case "zero":
            {
                var writes = words.Count > 0 ? words[0].ToLowerInvariant() : null;
                if (writes is "cal" or "clear")
                {
                    if (!FirmwareImage.ForGood(values, typed, writes == "cal" ? "measures the zeros of both inputs and keeps them in the instrument, about half a minute" :
                            "removes the zero calibration kept in the instrument",
                            writes == "cal" ? "both inputs are to be at 0 V: ask the person; a signal goes into the zero" :
                                "zc measures it anew, with both inputs at 0 V"))
                        return true;
                }
                else
                    Done();
                switch (writes)
                {
                    case "cal":
                        ZeroCalibrate();
                        Console.WriteLine("zeros measured and stored in the instrument");
                        break;
                    case "clear":
                        ZeroClear();
                        Console.WriteLine("zero calibration cleared");
                        break;
                    case null:
                        var tenths = ZeroInterleave();
                        var rates = tenths.Length / 4;
                        Console.WriteLine("zeros of the interleaved sampling, codes ( - not measured ):");
                        for (var channel = 0; channel < 2; channel++)
                            Console.WriteLine($"ch{channel + 1}: " + string.Join(' ', Enumerable.Range(0, rates).Select(r => string.Join('/',
                                new[] { 0, 1 }.Select(half => tenths[(channel * rates + r) * 2 + half] is var t && t == D.NOT_MEASURED ? "-" : Units.Fixed(t / 10.0, 1))))));
                        break;
                    default:
                        throw new ScopeException("zr ( the measured zeros ), zc ( calibrate ), zl ( clear )", $"see h {typed}");
                }
                return true;
            }
            case "reset":
            case "settings" when words is ["reset"]:
                if (!FirmwareImage.ForGood(values, typed, "puts all settings of the instrument as at the first start", "u does not take it back"))
                    return true;
                ResetSettings();
                Console.WriteLine(Settings());
                return true;
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "health":
                Done();
                Refresh();
                Console.WriteLine(Words(Supply));
                return true;
            case "diag":
            {
                Done();
                var d = Diagnostics();
                Console.WriteLine($"""
                    memory: stack never used {d.stack_unused}, heap free {d.heap_free} ( least {d.heap_low} )
                    fpga: {d.transfers} transfers, {d.unanswered} unanswered, {d.failed} failed; captures {d.captures}, dropped {d.dropped}, skipped {d.skipped}, unheard {d.unheard}
                    usb resets {d.usb_resets}; flash pages sequence {string.Join(' ', d._page_sequence ?? [])}, bytes used {string.Join(' ', d._page_used ?? [])}
                    """);
                return true;
            }
            default:
                return false;
        }
    }
}
