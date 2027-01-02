// What only the 1013D has: RUN / STOP and Auto set, every setting in its own words, the hardware frequency counter, the
// card, the picture of the screen, the diagnostics report, the clock, the settings store and the panel - as typed methods
// for scripts and as words of the command line. The firmware update is in F1013d.Firmware.cs. Not here: the USB boot
// mode.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.FNIRSI1013D_;
using L = org.unirail.AdHocScope.FNIRSI1013DLink;
using On = org.unirail.AdHocScope.FNIRSI1013DLink.Actor0.Start.OnReceiveD;

namespace AdHocScope;

/// <summary>What the hardware frequency counter counted. Hertz null: no signal, or thresholds that do not fit it.</summary>
public sealed record FrequencyCount(double? Hertz, double? Duty, uint Events, double GateSeconds, string Source, bool Coarse, int Min, int Max, int Level, int Hysteresis)
{
    public override string ToString() =>
        (Hertz is { } f ? $"f={Units.Si(f, "Hz", 7)} duty={(Duty is { } d ? Units.Fixed(d * 100, 1) + "%" : "-")}" : "no signal") +
        $" ( src={Source} gate={Units.Si(GateSeconds, "s")} events={Events} codes {Min}..{Max} level={Level} hyst={Hysteresis}{(Coarse ? ", counted at a reduced rate" : "")} )";
}

/// <summary>A file on the card of the instrument: a picture ( .bmp ) or a waveform ( .wav ).</summary>
public sealed record CardFile(int Number, long Bytes);

public sealed partial class F1013d
{
    static readonly string[] Gates = ["off", "10ms", "100ms", "1s"];
    static readonly double[] GateSeconds = [0, 0.01, 0.1, 1];
    static readonly string[] CounterSources = ["trigger", "ch1", "ch2", "ext"];
    static readonly string[] Folders = ["pictures", "waveforms"];

    D.Counter? counter;
    D.Files? files;
    byte[]? fileBytes, screenBytes, reportBytes;

    static void RegisterCommands()
    {
        On.FNIRSI1013D_Counter.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.counter = p);
        On.FNIRSI1013D_Files.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.files = p);
        On.FNIRSI1013D_FileData.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.fileBytes = ((CardBytes)p).Bytes);
        On.FNIRSI1013D_Screen.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.screenBytes = ((ScreenBytes)p).Bytes);
        On.FNIRSI1013D_Report.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.reportBytes = ((ReportBytes)p).Bytes);
        var make = org.unirail.AdHocScope._Allocator.DEFAULT; // which class a received pack is made of
        make.new_FNIRSI1013D_FileData = _ => new CardBytes();
        make.new_FNIRSI1013D_Screen = _ => new ScreenBytes();
        make.new_FNIRSI1013D_Report = _ => new ReportBytes();
    }

    // ------------------------------------------------------------------------------------------- actions

    /// <summary>The instrument's own acquisition: the RUN / STOP button.</summary>
    public void Run(bool running)
    {
        Connect();
        if (running)
            Change(new D.Trigger { running = true });
        else
        {
            Stop();
            Refresh();
        }
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>The instrument's own Auto set: it chooses time base, ranges and trigger.</summary>
    public void AutoSet()
    {
        Order(D.Done.Action.AutoSet, c => L.Actor0.Start.send_AutoSet(c), 30_000);
        Refresh();
    }

    /// <summary>The settings are stored in the instrument now.</summary>
    public void SaveSettings() => Order(D.Done.Action.SaveSettings, c => L.Actor0.Start.send_SaveSettings(c));

    /// <summary>Settings of the factory.</summary>
    public void ResetSettings()
    {
        Order(D.Done.Action.ResetSettings, c => L.Actor0.Start.send_ResetSettings(c));
        Refresh();
    }

    /// <summary>Restarts the firmware: the gateway loses the instrument for a moment.</summary>
    public void Restart() => Order(D.Done.Action.Restart, c => L.Actor0.Start.send_Restart(c));

    /// <summary>The clock of the instrument, for the dates of its files.</summary>
    public void SetClock(DateTime time)
    {
        if (time.Year is < 2000 or > 2099)
            throw new ScopeException($"bad year {time.Year}", "2000 .. 2099");
        var p = new D.SetClock { year = (ushort)time.Year, month = (byte)time.Month, day = (byte)time.Day, hour = (byte)time.Hour, minute = (byte)time.Minute };
        var refused = problems;
        try { Order(D.Done.Action.SetClock, c => L.Actor0.Start.send(p, c)); }
        // the date is a good one, so "out of range" can only mean that no clock module is fitted
        catch (ScopeException) when (problems > refused && problem == D.Problem.Code.BadArgument)
        {
            throw new ScopeException($"{(global::AdHocScope.Codes.Line("SetClock"))}: this tablet has no clock module ( DS3231 ), there is no clock to set", "");
        }
    }

    // ------------------------------------------------------------------------------------------- the counter

    /// <summary>
    /// The hardware frequency counter, `n` results. source: trigger | ch1 | ch2 | ext; gate: 10ms | 100ms | 1s ( a counter
    /// that was off is switched off again ); level, hysteresis: ADC codes, 0 - found from the signal.
    /// </summary>
    public FrequencyCount[] Frequency(int n = 1, string? source = null, string? gate = null, int? level = null, int? hysteresis = null)
    {
        Connect();
        if (n is < 1 or > 1000)
            throw new ScopeException($"bad n={n}", "1 .. 1000");
        var was = CounterSetup.gate_hasValue ? CounterSetup.gate : D.CounterGate.Off;
        var set = new D.CounterSetup();
        if (source != null)
            set.source = (D.CounterSource)OneOf(source, CounterSources, "src");
        if (gate != null)
            set.gate = (D.CounterGate)OneOf(gate, Gates, "gate");
        else if (was == D.CounterGate.Off)
            set.gate = D.CounterGate.s1;
        if (level is { } l)
            set.level = (byte)Math.Clamp(l, 0, 255);
        if (hysteresis is { } h)
            set.hysteresis = (byte)Math.Clamp(h, 0, 255);
        if (source != null || set.gate_hasValue || level != null || hysteresis != null)
            Change(set); // a pack with no field set is not one to send
        if (CounterSetup.gate == D.CounterGate.Off)
            return [];
        var seconds = GateSeconds[(int)CounterSetup.gate];
        var told = Subscription.counter_hasValue && Subscription.counter;
        if (!told)
            Subscribe(new D.Subscription { counter = true });
        try
        {
            var got = new FrequencyCount[n];
            var seen = Count(D.Counter.__id_) + 1; // the first one may have been counted with the old setup
            for (var i = 0; i < n; i++)
            {
                if (!Wait(() => heard.GetValueOrDefault(D.Counter.__id_) > seen, seconds * 2000 + 2000))
                    throw new ScopeException("the counter gives no result", "is a stream or a capture running? see: s");
                D.Counter c;
                lock (this.gate) // the parameter is the time of the gate
                    (c, seen) = (counter!, heard[D.Counter.__id_]);
                var valid = c.valid && c.period > 0 && c.events > 0;
                got[i] = new FrequencyCount(valid ? c.events * Clock / c.period : null, valid ? (double)c.width / c.period : null, c.events,
                    GateSeconds[(int)c.gate], CounterSources[(int)c.source], c.coarse, c.min, c.max, c.level, c.hysteresis);
            }
            return got;
        }
        finally
        {
            if (broken == null)
            {
                if (!told)
                    Subscribe(new D.Subscription { counter = false });
                if (was == D.CounterGate.Off && gate == null)
                    Change(new D.CounterSetup { gate = D.CounterGate.Off });
            }
        }
    }

    // ------------------------------------------------------------------------------------------- the card

    static D.Folder FolderOf(string folder) => (D.Folder)OneOf(folder, Folders, "folder");

    /// <summary>The files of a folder of the card: "pictures" or "waveforms", and the free space in bytes.</summary>
    public (CardFile[] Files, long Free) ListCard(string folder = "pictures")
    {
        var p = new D.ListFiles { folder = FolderOf(folder) };
        Ask(D.Files.__id_, c => L.Actor0.Start.send(p, c), "drive", 10_000);
        lock (gate)
            return ([.. (files!._files ?? []).Select(f => new CardFile(f.file, f.bytes))], files.free_kb * 1024L);
    }

    /// <summary>A file of the card into captures/; no name: pictures_n.bmp or waveforms_n.wav. The path it went to.</summary>
    public string FetchCard(int number, string folder = "pictures", string? name = null)
    {
        var p = new D.ReadFile { folder = FolderOf(folder), file = FileNumber(number) };
        var path = Target(name ?? $"{Folders[(int)p.folder]}_{number}", p.folder == D.Folder.Pictures ? ".bmp" : ".wav");
        fileBytes = null;
        Ask(D.FileData.__id_, c => L.Actor0.Start.send(p, c), $"drive get {number}", 60_000);
        File.WriteAllBytes(path, fileBytes ?? []);
        return path;
    }

    /// <summary>Deletes a file of the card for good.</summary>
    public void DeleteCard(int number, string folder = "pictures")
    {
        var p = new D.DeleteFile { folder = FolderOf(folder), file = FileNumber(number) };
        Order(D.Done.Action.DeleteFile, c => L.Actor0.Start.send(p, c), 10_000);
    }

    /// <summary>The instrument saves its screen as a picture on its card; the number of the file.</summary>
    public int SavePicture() => Order(D.Done.Action.SavePicture, c => L.Actor0.Start.send_FNIRSI1013D_SavePicture(c), 20_000);

    /// <summary>The instrument saves its waveform on its card; the number of the file.</summary>
    public int SaveWaveform() => Order(D.Done.Action.SaveWaveform, c => L.Actor0.Start.send_FNIRSI1013D_SaveWaveform(c), 20_000);

    static ushort FileNumber(int number) => number is >= 0 and <= ushort.MaxValue ? (ushort)number : throw new ScopeException($"no file {number}", "see: dv");

    // a file beside the captures
    static string Target(string name, string extension)
    {
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ScopeException($"not a name of a file: {name}", "a name without folders");
        Directory.CreateDirectory(Folder);
        return Path.Combine(Folder, Path.HasExtension(name) ? name : name + extension);
    }

    // ------------------------------------------------------------------------------------------- the screen, the report

    /// <summary>The picture of the screen as a PNG file in captures/; the path it went to.</summary>
    public string Screenshot(string name = "screen")
    {
        var path = Target(name, ".png");
        screenBytes = null;
        Ask(D.Screen.__id_, c => L.Actor0.Start.send_ReadScreen(c), "screenshot", 30_000);
        var pixels = screenBytes;
        if (pixels is not { Length: D.SCREEN_WIDTH * D.SCREEN_HEIGHT * 2 })
            throw new ScopeException($"the picture of the screen is not whole: {pixels?.Length ?? 0} bytes", "repeat in a moment");
        SavePng(path, pixels, D.SCREEN_WIDTH, D.SCREEN_HEIGHT);
        return path;
    }

    /// <summary>The diagnostics report of the instrument, as text.</summary>
    public string Report()
    {
        reportBytes = null;
        Ask(D.Report.__id_, c => L.Actor0.Start.send_FNIRSI1013D_GetReport(c), "report", 30_000);
        return Encoding.UTF8.GetString(reportBytes ?? []);
    }

    // pixels: RGB565, the low byte first, row by row
    static void SavePng(string path, ReadOnlySpan<byte> pixels, int width, int height)
    {
        var rows = new byte[height * (1 + width * 3)]; // a row is a filter byte ( 0: none ) and RGB
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var v = BinaryPrimitives.ReadUInt16LittleEndian(pixels[((y * width + x) * 2)..]);
                var at = y * (1 + width * 3) + 1 + x * 3;
                rows[at] = (byte)((v >> 11) * 255 / 31);
                rows[at + 1] = (byte)((v >> 5 & 63) * 255 / 63);
                rows[at + 2] = (byte)((v & 31) * 255 / 31);
            }

        var packed = new MemoryStream();
        using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(rows);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bits a sample
        header[9] = 2; // RGB

        using var file = File.Create(path);
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        Chunk(file, "IHDR"u8, header);
        Chunk(file, "IDAT"u8, packed.ToArray());
        Chunk(file, "IEND"u8, []);
    }

    static void Chunk(Stream to, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        to.Write(word);
        to.Write(type);
        to.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~Crc(data, Crc(type, uint.MaxValue)));
        to.Write(word);
    }

    static uint Crc(ReadOnlySpan<byte> bytes, uint c)
    {
        foreach (var b in bytes)
        {
            c ^= b;
            for (var k = 0; k < 8; k++)
                c = c >> 1 ^ 0xEDB88320 & (uint)-(int)(c & 1);
        }
        return c;
    }

    // ------------------------------------------------------------------------------------------- watching the instrument

    /// <summary>What changes on the instrument ( its keys and touch screen ) and its supply, for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Connect();
        string Now() => Settings() + (Health is { } h ? "\n" + SupplyText(h) : "");
        var was = Subscription;
        var (settings, health) = (was.settings_hasValue && was.settings, was.health_hasValue && was.health);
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
                var before = seen.Split('\n');
                // the supply counts its seconds: told with a change of something else
                var news = now.Split('\n').Where(l => !before.Contains(l) && !l.StartsWith("battery ", StringComparison.Ordinal)).ToList();
                seen = now;
                if (news.Count > 0)
                    told(Units.Fixed(seconds - (until - Environment.TickCount64) / 1000.0, 1) + "s: " + string.Join("\n  ", news));
            }
        }
        finally
        {
            if (broken == null && !(settings && health))
                Subscribe(new D.Subscription { settings = settings, health = health });
        }
    }

    // ------------------------------------------------------------------------------------------- the command line

    public override string Extras => """
        r / x                                 run / stop: go on / hold the instrument's own acquisition
        fo                                    force: a capture now, whatever the trigger says
        as                                    autoset: the instrument's own Auto set ( `a` is the computer's )
        ch ch1|ch2 [on=on|off] [mode=analog|logic|1v8|3v3|5v] [vdiv=]     channel: one input
              [probe=x0.5|x1|..|x1000] [coupling=dc|ac] [invert=on|off] [offset=-200..200]
              mode: the input as volts, or as a logic line with that threshold; offset: codes, 25 a division
        hz [tdiv=1ms] [divider=0..1048575]                               horizontal: time base and filter
              [filter=off|boxcar|cic2|cic3|peak] [fir=on|off]
        tg [src=ch1|ch2|ext] [edge=rise|fall] [level=volts] [code=0..255] [mode=auto|single|normal]      trigger
              [samples=80..16382] [pre=samples] [kind=edge|pulse|nth|timeout] [longer=on|off] [time=] [count=]
              [idle=samples] [holdoff=] [running=on|off]
              pulse: longer|shorter than time=; nth: the count-th edge after idle= quiet samples
              ( count and idle are samples of the trigger: two of the record without a filter, one with it, 5 ns on ext )
        pk [wait=s] [name=x]                  peek: the capture the screen shows: nothing is armed, RUN goes on
        gs [count=10] [slot=5..12] [circular=on] [holdoff=] [wait=s]     segments: captures one after another; their
              trigger times
        gm <n> [name=x]                       segment: one of them ( or one position of an average )
        av <records> [positions=n] [wait=s] [name=x]                     average: the sum of 1..65536 captures, made in
              the instrument
        sm off                                ends a stream another viewer left running
        co [n=1] [src=trigger|ch1|ch2|ext] [gate=10ms|100ms|1s|off]      hardware frequency counter
              [level=code] [hyst=code]
        dv [pictures|waveforms]               drive: the files on the card
        dg <n> [name] [pictures|waveforms]    get a file of the card
        dd <n> [pictures|waveforms] [confirm=yes]     delete a file of the card; without confirm=yes it only says so
        dw / dp                               the instrument saves its waveform / its screen on the card
        sc [name] [file=path]                 screenshot: the screen as captures/<name>.png
        rp [name]                             report: the diagnostics report, printed or kept in captures/
        kk [yyyy-mm-dd hh:mm]                 clock of the instrument: sets it; without a time: that of this computer
        pn [brightness=0..100] [grid=0..100]  panel: brightness of the screen and of its grid, percent
        ss [confirm=yes]                      save the settings: they are kept in the instrument
        rt [confirm=yes]                      reset the settings to the factory ones; ss, rt without confirm=yes only say
                                              what they would do
        he                                    health: battery and temperature
        mn <s>                                monitor what changes on the instrument, and its supply
        rs                                    restart the firmware
        fw <file> [confirm=yes]               firmware: a new one ( fnirsi_1013d.bin ) over the link to the card, then a
              restart; without confirm=yes: the image is checked and what would happen is said
        """;

    public override string ApiExtras => """

        The 1013D has more: using var g = Instrument.Open<F1013d>();
            g.Run(false)  g.ForceNow()  g.AutoSet()  g.Peek(seconds)  g.Stop()  g.StopStream()
            g.Segments(count, slot, circular, holdoffSeconds, wait)  g.Segment(n)  g.Average(records, positions, wait)
            g.Frequency(n, "ch1", "1s")                                 // the hardware frequency counter
            g.ListCard("pictures")  g.FetchCard(n, "waveforms", "name")  g.DeleteCard(n)  g.SavePicture()  g.SaveWaveform()
            g.Screenshot("name")  g.Report()  g.SetClock(DateTime.Now)  g.SaveSettings()  g.ResetSettings()  g.Restart()
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            g.Monitoring(seconds, line => ...)  g.Refresh()  g.Subscribe(pack)
            g.Change(pack)   // Channel Horizontal Trigger Sequence Generator CounterSetup Panel: only the fields set change
            g.Channel(0)  g.Horizontal  g.Trigger  g.Sequence  g.Generator  g.CounterSetup  g.Panel  g.Health  g.Identity  g.Rate
            the inputs are "ch1" "ch2"; the lines "d0" "d1" are the same inputs through a threshold ( logic=on: one beside the other input )
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var typed = global::AdHocScope.Codes.Line(string.Join(' ', words.Take(2).Prepend(name))).Split(' ')[0]; // the code, to say back
        var values = new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase);
        string? Key(string key) => values.Remove(key, out var v) ? v : null;
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", $"see h {typed}");
        void Done()
        {
            if (values.Count > 0)
                throw new ScopeException($"{typed}: unknown {string.Join(' ', values.Keys.Select(k => k + "="))}", $"see h {typed}");
        }
        int Whole(string text, string what) => int.TryParse(text, CultureInfo.InvariantCulture, out var n) ? n : throw new ScopeException($"{typed}: bad {what} {text}", "a whole number");
        int? Int(string key) => Key(key) is { } t ? Whole(t, key) : null;
        double? Number(string key, char kind) => Key(key) is { } t ? Units.Parse(t, kind, key) : null;
        bool? Flag(string key) => Key(key)?.ToLowerInvariant() switch
        {
            null => null,
            "on" or "1" or "true" => true,
            "off" or "0" or "false" => false,
            var other => throw new ScopeException($"bad value {key}={other}", $"{key} is on or off"),
        };
        void Kept(Capture c)
        {
            if (Key("name") is { } as_)
                Save(as_, c);
            Done();
            Console.WriteLine(c);
        }
        void Now()
        {
            Done();
            Console.WriteLine(State());
        }

        // the words other instruments have for the same
        if (name == "vertical")
            name = "channel";
        if (name is "horizontal" or "timebase")
        {
            name = "horizontal";
            if (values.Remove("div", out var division))
                values["tdiv"] = division;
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
            case "stream" when words is ["off"]:
                Done();
                Connect();
                StopStream();
                Console.WriteLine(State());
                return true;
            case "autoset":
                Done();
                AutoSet();
                Console.WriteLine(State());
                return true;
            case "channel":
            {
                var which = Word(0, "ch1 or ch2").ToLowerInvariant() switch
                {
                    "1" or "ch1" => 0,
                    "2" or "ch2" => 1,
                    var other => throw new ScopeException($"no channel {other}", "ch1 or ch2"),
                };
                Connect();
                var p = new D.Channel { channel = (D.ChannelName)which };
                var any = false;
                if (Flag("on") is { } on)
                    (p.on, any) = (on, true);
                if (Key("mode") is { } mode)
                    (p.mode, any) = ((D.InputMode)OneOf(mode, InputModes, "mode"), true);
                if (Key("probe") is { } probe)
                    (p.probe, any) = ((D.Probe)OneOf(probe.StartsWith('x') ? probe : "x" + probe, Probes, "probe"), true);
                if (Key("vdiv") is { } vdiv)
                {
                    var volts = Units.Parse(vdiv, 'v', "vdiv");
                    var factor = ProbeFactor(p.probe_hasValue ? p.probe : channels[which].probe);
                    var i = Array.FindIndex(org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI1013D.UV_PER_DIV, uv => Math.Abs(uv / 1e6 * factor / volts - 1) < 0.01);
                    (p.volts_div, any) = (i >= 0 ? (D.VoltsDiv)i : throw new ScopeException($"bad value vdiv={vdiv}",
                        "one of " + string.Join(' ', org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI1013D.UV_PER_DIV.Select(uv => Units.Si(uv / 1e6 * factor, "V")))), true);
                }
                if (Key("coupling") is { } coupling)
                    (p.coupling, any) = ((Packs.CouplingDcAc)OneOf(coupling, Couplings, "coupling"), true);
                if (Flag("invert") is { } invert)
                    (p.invert, any) = (invert, true);
                if (Int("offset") is { } offset)
                    (p.offset, any) = ((short)Math.Clamp(offset, -MaxOffset, MaxOffset), true);
                Done();
                if (any)
                    Change(p);
                Now();
                return true;
            }
            case "horizontal":
            {
                Connect();
                var p = new D.Horizontal();
                var any = false;
                if (Key("tdiv") is { } tdiv)
                {
                    var seconds = Units.Parse(tdiv, 's', "tdiv");
                    var set = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI1013D.PS_PER_DIV;
                    var i = Array.FindIndex(set, RollBases, ps => Math.Abs(ps * 1e-12 / seconds - 1) < 0.01);
                    (p.time_div, any) = (i >= 0 ? (D.TimeDiv)i : throw new ScopeException($"bad value tdiv={tdiv}",
                        "one of " + string.Join(' ', set.Skip(RollBases).Select(ps => Units.Si(ps * 1e-12, "s")))), true);
                }
                if (Int("divider") is { } divider)
                    (p.divider, any) = ((uint)Math.Clamp(divider, 0, MaxDivider), true);
                if (Key("filter") is { } filter)
                    (p.filter, any) = ((D.Filter)OneOf(filter, Filters, "filter"), true);
                if (Flag("fir") is { } fir)
                    (p.fir, any) = (fir, true);
                Done();
                if (any)
                    Change(p);
                Now();
                return true;
            }
            case "trigger":
            {
                Connect();
                Refresh();
                var p = new D.Trigger();
                var any = false;
                if (Key("src") is { } src)
                    (p.source, any) = ((D.TriggerSource)OneOf(src, Sources, "src"), true);
                if (Key("edge") is { } edge)
                    (p.edge, any) = ((Packs.Edge)OneOf(edge, ["rise", "fall"], "edge"), true);
                if (Int("code") is { } code)
                    (p.level, any) = ((byte)Math.Clamp(code, 0, 255), true);
                var level = Number("level", 'v');
                if (Key("mode") is { } mode)
                    (p.mode, any) = ((D.TriggerMode)OneOf(mode, TriggerModes, "mode"), true);
                if (Int("samples") is { } samples)
                    (p.samples, any) = ((ushort)(Math.Clamp(samples, MinSamples, MostSamples) & ~1), true);
                if (Int("pre") is { } pre)
                    (p.pretrigger, any) = ((ushort)(Math.Clamp(pre, 0, MaxSamples - 2) & ~1), true);
                if (Key("kind") is { } kind)
                    (p.kind, any) = ((D.TriggerType)OneOf(kind, Kinds, "kind"), true);
                if (Flag("longer") is { } longer)
                    (p.longer, any) = (longer, true);
                if (Int("count") is { } count)
                    (p.count, any) = ((uint)Math.Clamp(count, 0, 16_777_215), true);
                if (Number("time", 's') is { } time)
                {
                    var word = TriggerWord(p.source_hasValue ? p.source : Trigger.source); // of the source this command leaves
                    var units = Math.Round(time * Clock / word, MidpointRounding.AwayFromZero);
                    if (units < 1) // a count of none is refused without saying why
                        throw new ScopeException($"bad value time={Units.Si(time, "s", 3)}",
                            $"a sample of the trigger takes {Units.Si((double)word / Clock, "s", 3)} here, less with a faster time base ( hz tdiv= )");
                    (p.count, any) = ((uint)Math.Min(units, 16_777_215), true);
                }
                if (Int("idle") is { } idle)
                    (p.idle, any) = ((uint)Math.Clamp(idle, 0, 16_777_215), true);
                if (Number("holdoff", 's') is { } holdoff)
                    (p.holdoff, any) = ((uint)Math.Clamp(Math.Round(holdoff * Clock), 0, uint.MaxValue - 1), true);
                if (Flag("running") is { } running)
                    (p.running, any) = (running, true);
                Done();
                if (any)
                    Change(p);
                if (level is { } volts) // of the source as it is now
                {
                    Apply(new Setup { Level = volts });
                }
                Now();
                return true;
            }
            case "peek" or "held":
            {
                var held = Peek(Number("wait", 's') ?? 1) ?? throw new ScopeException("the instrument shows no capture", "r, then repeat; or take one: c");
                Kept(held);
                return true;
            }
            case "segments":
            {
                var times = Segments(Int("count") ?? 10, Int("slot"), Flag("circular") ?? false, Number("holdoff", 's'), Number("wait", 's') ?? 3);
                Done();
                Console.WriteLine($"{times.Length} segments; read one: gm <n>");
                for (var i = 0; i < times.Length; i++)
                    Console.WriteLine($"{i,4}  t={Units.Si(times[i].Seconds, "s", 7)}{(times[i].Triggered ? "" : "  no trigger")}");
                return true;
            }
            case "segment":
                Kept(Segment(Whole(Word(0, "the number"), "number")));
                return true;
            case "average":
                Kept(Average(Whole(Word(0, "the records"), "records"), Int("positions") ?? 1, Number("wait", 's') ?? 5));
                return true;
            case "counter":
            {
                var results = Frequency(Int("n") ?? 1, Key("src"), Key("gate"), Int("level"), Int("hyst"));
                Done();
                if (results.Length == 0)
                    Console.WriteLine("the counter is off");
                foreach (var r in results)
                    Console.WriteLine(r);
                return true;
            }
            case "drive":
            {
                var folder = "pictures";
                var rest = new List<string>();
                foreach (var word in words)
                    if (Folders.Contains(word.ToLowerInvariant()))
                        folder = word.ToLowerInvariant();
                    else
                        rest.Add(word);
                if (rest.Count > 1 && rest[0].ToLowerInvariant() == "del")
                {
                    var gone = Whole(rest[1], "number");
                    if (FirmwareImage.ForGood(values, typed, $"deletes {folder} {gone} of the card of the instrument",
                            $"it can not be taken back; dg {gone} {folder} copies it here first"))
                    {
                        Connect();
                        DeleteCard(gone, folder);
                        Console.WriteLine($"deleted {folder} {rest[1]}");
                    }
                    return true;
                }
                Done();
                Connect();
                switch (rest.Count > 0 ? rest[0].ToLowerInvariant() : "list")
                {
                    case "list":
                    {
                        var (list, free) = ListCard(folder);
                        foreach (var f in list)
                            Console.WriteLine($"{f.Number,5}  {f.Bytes} bytes");
                        Console.WriteLine($"{list.Length} {folder}, {Units.Si(free, "B")} free");
                        break;
                    }
                    case "get" when rest.Count > 1:
                        Console.WriteLine(FetchCard(Whole(rest[1], "number"), folder, rest.Count > 2 ? rest[2] : null));
                        break;
                    case "picture":
                        Console.WriteLine($"saved as pictures {SavePicture()}");
                        break;
                    case "wave" or "save":
                        Console.WriteLine($"saved as waveforms {SaveWaveform()}");
                        break;
                    default:
                        throw new ScopeException($"{typed}: dv ( the list ), dg <n> ( get ), dd <n> ( delete ), dw ( save ), dp ( picture )", $"see h {typed}");
                }
                return true;
            }
            case "screenshot" or "shot":
            {
                var file = Key("file");
                Done();
                var picture = Screenshot(words.Count > 0 ? words[0] : "screen");
                if (file != null)
                    File.Move(picture, picture = Scope.Local(file), true);
                Console.WriteLine(picture);
                return true;
            }
            case "report":
            {
                Done();
                var text = Report();
                if (words.Count == 0)
                    Console.WriteLine(text);
                else
                {
                    var path = Target(words[0], ".txt");
                    File.WriteAllText(path, text);
                    Console.WriteLine(path);
                }
                return true;
            }
            case "clock":
            {
                Done();
                var time = DateTime.Now;
                if (words.Count > 0 && !DateTime.TryParse(string.Join(' ', words), CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
                    throw new ScopeException($"not a time: {string.Join(' ', words)}", "kk 2026-12-31 23:59");
                SetClock(time);
                Console.WriteLine($"the clock is {time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
                return true;
            }
            case "panel":
            {
                Connect();
                var p = new D.Panel();
                var any = false;
                if ((Int("brightness") ?? Int("bright")) is { } bright)
                    (p.brightness, any) = ((byte)Math.Clamp(bright, 0, 100), true);
                if (Int("grid") is { } grid)
                    (p.grid_brightness, any) = ((byte)Math.Clamp(grid, 0, 100), true);
                Done();
                if (any)
                    Change(p);
                else
                    Refresh();
                Console.WriteLine($"brightness={(Panel.brightness_hasValue ? Panel.brightness : "?")} grid={(Panel.grid_brightness_hasValue ? Panel.grid_brightness : "?")}");
                return true;
            }
            case "settings":
            {
                var which = Word(0, "ss ( save ) or rt ( reset )").ToLowerInvariant();
                if (which is not ("save" or "reset"))
                    throw new ScopeException($"{typed}: ss ( save ) or rt ( reset )", $"see h {typed}");
                if (!FirmwareImage.ForGood(values, typed, which == "save" ? "keeps the present settings in the instrument: it starts with them" :
                        "puts the factory settings in place of those of the instrument",
                        which == "save" ? "the settings kept before are replaced" : "u does not take it back"))
                    return true;
                Connect();
                if (which == "save")
                {
                    SaveSettings();
                    Console.WriteLine("the settings are kept in the instrument");
                }
                else
                {
                    ResetSettings();
                    Console.WriteLine(State());
                }
                return true;
            }
            case "health":
                Done();
                Refresh();
                Console.WriteLine(Health is { } h ? SupplyText(h) : "the instrument has not told");
                return true;
            case "monitor":
                Done();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "restart":
                if (!FirmwareImage.ForGood(values, typed, "the instrument restarts; the link is gone for some seconds", "settings not stored are lost, a recording or stream that runs ends"))
                    return true;
                Connect();
                Restart();
                Console.WriteLine("restarted");
                return true;
            case "firmware":
                return FirmwareCommand(words, values);
            default:
                return false;
        }
    }

    /// <summary>The bytes of a file of the card.</summary>
    internal sealed class CardBytes : D.FileData
    {
        MemoryStream? stream;
        public byte[] Bytes => stream?.ToArray() ?? []; // ToArray works after the receiver has closed the stream
        protected override Stream data_(org.unirail.AdHoc.Connection.Receiver scope) => stream = new MemoryStream();
    }

    /// <summary>The pixels of the screen.</summary>
    internal sealed class ScreenBytes : D.Screen
    {
        MemoryStream? stream;
        public byte[] Bytes => stream?.ToArray() ?? [];
        protected override Stream pixels_(org.unirail.AdHoc.Connection.Receiver scope) => stream = new MemoryStream();
    }

    /// <summary>The text of the diagnostics report.</summary>
    internal sealed class ReportBytes : D.Report
    {
        MemoryStream? stream;
        public byte[] Bytes => stream?.ToArray() ?? [];
        protected override Stream text_(org.unirail.AdHoc.Connection.Receiver scope) => stream = new MemoryStream();
    }
}
