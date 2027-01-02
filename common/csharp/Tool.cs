// The command line of an instrument: one short command in, a short text out. The same commands for every instrument;
// what one has beyond them it adds itself ( Scope.Extras, Scope.Command ).

namespace AdHocScope;

public static class Tool
{
    /// <summary>What an assistant reads first: how the commands are written, and every one of them on a line of its own.</summary>
    internal static string Help(Profile? p) => Discover.Index(new Discover.Context(p));

    /// <summary>The common commands with their words, as the connected instrument takes them; null - none is connected,
    /// all there are. What a search reads ( Discover ).</summary>
    internal static string Usage(Profile? p)
    {
        var text = new List<string>();
        void Add(string line) => text.Add(line);
        var sources = p == null ? "ch1|ch2|both|d0.." : (p.Inputs.Length > 1 ? "ch1|ch2|both" : "ch1") + (p.Lines.Length > 1 ? "|d0.." : p.Lines.Length == 1 ? "|d0" : "");
        if (p != null)
            Add(p + "\n");
        Add("""
            h                                     every command, a line each: its code, its name, what it does ( fn: the same )
            h <code>                              all of one command: arguments, values, what it returns and changes
            h <word>                              searches commands, guides and the API: h swd, h rise time
            ap                                    the C# API for scripts
            l                                     where, settings as they are, one capture; changes no setting
            in                                    firmware, rates, inputs
            s                                     the settings now
            se k=v ...                            changes only what is given; units: 10ms 400k 1.6V
            u [n] / re [n]                        takes back what the last command(s) changed in the settings / does it again
            cg                                    the history of those changes and where one is in it
            """);
        Add(p == null ? "      ( what an instrument takes is told with the gateway running )" : "      " + p.SettingsHelp().Replace("\n", "\n      "));
        Add($"""
            a [{sources}]{new string(' ', Math.Max(1, 34 - sources.Length))}finds range and time base, takes a capture
            c [k=v ...] [wait=s] [avg=n] [smooth=1..4] [name=x]       one capture, its summary; k=v as in se
            sn [wait=10] [name=x]                 arm one shot and wait for it; the acquisition is then held
            """);
        if (p == null || p.HasStream)
            Add($"rc <s> [rate=] [name=x]               the stream without gaps" + (p == null ? "" : $" ( up to {Units.Si(p.MaxStream, "Hz")} )"));
        Add("""
            wv [src] [cols=64] [from= to=]        the shape, two rows of digits; from, to: a time from the trigger ( -1ms 2.2ms ) or a sample number
            m [src ...] / f [src]                 measurements ( every input ) / spectrum, harmonics, THD
            cu t1 [t2] [src ...]                  the values at one or two places ( 0 = trigger, #sample ) and between them
            xy x y [points=20]                    y against x: the straight line through them, the loop
            pc [src ...] [from= to=] | pc xy x y  the screen as a .png [save=name] [ref=kept]
            ua [src] [baud=] [fmt=8N1] [inv=on|off] [hex=on] [limit=400]     speed and format are found when not given
            """);
        if (p == null || p.Signals > 1)
            Add(p == null || p.Lines.Length > 1 && !p.LinesDerived
                ? """
                  i2 scl=d1 sda=d2 [limit=40]           messages; each line a source
                  sp clk=d4 [mosi=d5] [miso=d6] [cs=d3] [mode=0..3] [lsb=on]
                  """
                : """
                  i2 scl=ch1 sda=ch2 [limit=40]         messages
                  sp clk=ch1 mosi=ch2 [mode=0..3] [lsb=on]
                  """);
        if (p == null || p.Lines.Length > 0)
            Add("la                                    what every logic line does");
        Add("""
            w <s> [src=ch1] cond ... [save=x]     cond: pulse<2us vmax>3.2 vmin<0.1 pp<1 freq<990 duty>60; catches rare events,
                                                  keeps the first three as event-1..3
            """);
        if (p == null || p.Sweeps)
        {
            Add(p is { Inputs.Length: 1 }
                ? "sw from=100 to=10k [points=10]        frequency response: the generator drives the circuit, the input hears it"
                : "sw from=100 to=100k [points=10] [in=ch1] [out=ch2]         frequency response by the generator");
            Add("""
                      [save=name] [reference=name] [csv=file]   save: kept, to be the reference of a later sweep ( take one with the
                                                  input on the generator itself ); reference: the gain and phase less that sweep
                """);
        }
        Add($"""
            lr <s> [every=1s] [src=ch1] [name=log] [rows=20] [csv=file]{(p == null || p.HasStream ? " [stream=on] [rate=]" : "")}
                                                  the long recorder, for hours: lowest, mean and highest volts of every interval;
                                                  saved as name.adh all along. ls [name|file.adh] [rows=] [csv=] shows one
            """);
        if (p == null || p.HasStream)
            Add("""
                cx [seconds=30] [src=ch1] [baud=] [fmt=8N1] [inv=on|off] [rate=] [text=".."] [first=on] [words=100] [hex=on] [save=name]
                                                      waits on a quiet serial line and takes every word off the stream, with its time;
                                                      text: only words that hold it; first: stop at it; save: the trace of the last word
                rr <name> [src=ch1] [for=5s] [rate=] [wait=60]        keeps a known good signal from its first change
                rm <name|file.adh> [src=ch1] [tol=10] [wait=60] [save=name]     takes it again and compares pulse by pulse;
                                                      tol: % a width may differ. rd <a> <b> | rw <name> | rl | rk <name> | rn
                """);
        else
            Add("rd <a> <b> [tol=10] | rw <name> | rl | rk <name> | rn <old> <new>      records kept as references");
        Add("""
            ex [signal|trend] [rows=] [every=1] [name=live-signal] [date=ymd|dmy.|dmy/|mdy/] [hours=24|12]
                                                  a workbook of Excel that reads the instrument again by itself, every: minutes
            eq [signal|trend] [rows=] [every=1] [save=file.pq]      the same as a query of Excel's Power Query
            sa <name[.csv|.xlsx]> / ld <name> / fi   captures are .adh files in ./captures; .csv .xlsx: a table
            cm <ref> [other] [src=] [tol=0.1V]    against a kept capture: PASS or what differs. tol: volts of a wave or a level;
                                                  pulses of digital signals may differ by 5% in width
            wh <file.adh> / im [name]             what a data file holds / what an instrument can ( no instrument needed )
            fw <file> board=f103|g431|g474 [serial=SN] [confirm=yes]          a new firmware over the USB of this computer
                                                  into a board that waits in its boot loader ( no instrument needed );
                                                  without confirm=yes: the image checked and what would happen

            Taking a signal apart, numbers instead of looking at samples - id is the first thing to ask:
              id [src]                            what is on the line ( without src: on every input ) and what to run next
              st [src] [band=2]                   edges: rise, fall, overshoot, ringing and damping, settling, RC time constant
              ra [src] [nominal=3.3] [tol=5] [thr=0.1V]       a supply: ripple, dips and spikes with their moments, start-up
              ji [src]                            periods and widths: spread, cycle to cycle, drift, histogram
              tm a b [edges=rise,fall]            from each edge of a to the next of b: delays, overlap, dead time
              ph a b / qa [src]                   phase and gain of two sines / SNR, THD, SFDR, effective bits of one
              ey [src] [baud=] / lv [src]         a serial line folded at its bit / the levels it dwells at, logic family

            Done by the program, numbers and a verdict ( h <code> ):
              mx expr.. [save=x]                  filters and math on channels: ch1-ch2, ch1/mains:50, ch1/med:5/lp:10k
              gl [src] / pf shunt=                rare faults in a long record / power of a load
              vk vc vj vi vp va vb vs vo          car: crank, cam, injector, ignition, PWM actuator, alternator,
                                                  cranking and compression, sensor sweep, oxygen sensor

            Finding faults, more protocols, filters, checks against a specification - h analysis:
              ck [ua|i2|sp|ca] ...   fd  pu  od  lk  dy  tf  vf <rules>
              ca  ow  ir  ws  ln  dx  et  mb  nm  bi  cc
              sd  is  ds  sb  cf  dh  sv  wg  ps  md  mi  jg  ub  r5  pl
              de                                  which bus runs on several lines, on which pins, and the command to read it
            A source is ch1, d0 .. or an expression: ch1-ch2, ch1/lp:10k/med:5

            What was recorded, and diagnosing a board - h diagnosis, worked examples - h scenarios:
              hi <name>                           what a recording holds
              tr rec=x [src] [step=] [expect=3.3+-5%]         how it went over the time, every excursion
              pa ua|i2|sp|spiflash|ca|... rec=x [grep=] [errors=on] [stats=on]      every message
              ck fd od vf ... rec=x               over every capture of the recording; rec=x at=12s - one moment
              pb <point> spec=board.spec  /  pp spec=board.spec        point by point against limits

            The gateway, the recorder ( tp ), showing places to the person ( pt, sh, nt ) - h gateway, h pt, h sh.
            The manual of the whole program - h manual.

            Analysis commands ( wv m f ua and those above ) read the last capture; add name=x for a kept one,
            file=x.csv [fs=] for a table of another device, or new=1 to take a fresh one first. gateway=host:port
            or the variable SCOPE_GATEWAY chooses the gateway ( 127.0.0.1:8510 ).
            """);
        return string.Join('\n', text);
    }

    /// <summary>The first lines of a script: how a program that hosts this tool is referred to. It sets them to the paths
    /// of this computer.</summary>
    public static string ScriptHead = "#:project <AdHocScope>/common/tool/AdHocScope.csproj";

    /// <summary>The C# API, with the calls the connected instrument has.</summary>
    internal static string Api(Profile? p, string? head = null)
    {
        var text = new List<string>
        {
            "// a script: these lines in script.cs, then dotnet run script.cs while the gateway runs",
            head ?? ScriptHead,
            "using AdHocScope;",
        };
        if (p != null)
            text.Add("// " + p.ToString().Replace("\n", "\n// "));
        var source = p == null || p.Inputs.Contains("ch2") || p.Inputs.Length > 1 ? "ch2" : "ch1";
        text.Add($"""
            using var scope = Instrument.Open();                // the instrument of the gateway; Open("host:port") another port
            scope.Profile.Inputs .Lines .Generators .MaxRate    // what it has: nothing else is taken
            scope.Set(new() {"{"} Span = 0.01, Source = "ch1", Level = 1.6, Trigger = "normal" {"}"});        // Setup: the keys of se
            Capture c = scope.Capture(new() {"{"} Rate = 1e6 {"}"}, wait: 3, average: 1, smooth: 0);  c = scope.Auto("ch1");
            """);
        if (p == null || p.HasStream)
            text.Add($"Capture r = scope.Record(seconds: 2, rate: {Math.Min(200_000, p?.MaxStream ?? 200_000):0});   // no gaps");
        text.Add("""
            c.Rate, c.Count, c.Seconds, c.Triggered, c.Lost, c.Time(i)                  // data
            float[] v = c.Ch1;  c["ch1"];  ushort[]? c.Logic                            // samples in volts; one bit a line
            c.Measure("ch1") -> Min Max Pp Mean Rms Ampl Freq? Period? Duty? DutyMinus? WidthPlus? WidthMinus? Rise? Fall? Rises[]
            c.Spectrum("ch1") -> F0?(Hz,Volts,Db) Harmonics ThdPercent? Others
            c.Uart("ch1") -> Baud Format Invert Bytes Starts Errors Text
            """);
        if (p == null || p.Signals > 1)
            text.Add("c.I2c(scl, sda) -> Address Read Data Nak Time;  c.Spi(clk, mosi, miso, cs) -> Mosi Miso Time    // by the names of sources");
        if (p == null || p.Lines.Length > 0)
            text.Add("""c["d0"];  c.Lines() -> Level Edges MinPulse Freq Duty""");
        if (p == null || p.Signals > 1)
            text.Add("c.DetectBuses() -> Id Name Wires Mode Command;  Bus.Midi Rc5 Jtag Usb Parallel ...            // decoders: h analysis");
        text.Add("""
            c.Slice(from, to), c.Smoothed(level), c.Wave("ch1", columns, from, to)
            scope.Watch(30, "ch1", "pulse<2us", "vmax>3.5")  or  scope.Watch(30, cap => cap.Measure().Pp > 1 ? "big: ..." : null)
            """);
        if (p == null || p.Sweeps)
            text.Add("scope.Sweep(100, 100_000, points: 12)                                       // SweepPoint[]: Hz In Out GainDb Phase");
        text.Add("""
            scope.Save("ref", c); scope.Load("ref"); scope.CompareWith("ref") -> Pass Detail; Compare.Traces(a, b)
            c["ch1/lp:10k"] samples of an expression;  Csv.Read("x.csv");  h analysis: Search, Bus, Diagnose, Rules
            c.Identify("ch1") .Step .Rail .Jitter .Eye .Quality .Levels;  c.Timing("d0","d1") .Phase("ch1","ch2")   // numbers as fields
            History h = scope.LoadHistory("night");  h.Parts  h.Bins("ch1", 100, 0, h.Seconds)  h.Outside("ch1", 3.1, 3.5)
            Print results, not arrays: captures, measurements, histories and reports print their short form. ScopeException says what to do.
            // Setup, the keys of se: mode Mode, logic Logic, acq Acquire, rate Rate, span Span, len Length, pre Pretrigger, trig Trigger,
            // src Source, edge Edge, level Level ( NaN: mid ), hyst Hysteresis, range1 Range1, coupling1 Coupling1, probe1 Probe1 ( and 2 ),
            // gen Gen ( 0 off ), duty Duty, wave Wave, ampl Amplitude, offset Offset. What a command does: h <code>
            """);
        return string.Join('\n', text);
    }

    /// <summary>What a command made beside its text, for a caller that shows it itself: the gateway for the web page
    /// ( /d, common/tool/Do.cs ).</summary>
    internal sealed class Found
    {
        public readonly List<Place> Places = []; // of the report of an analysis, on the capture it read
        public string? Made;                     // the capture the command kept
    }
    internal static readonly AsyncLocal<Found?> Wanted = new();

    /// <summary>Set by the program that hosts the tool, which knows the data format: a capture file as a workbook of
    /// Excel, and a few words of what a capture file holds ( fi ).</summary>
    public static Action<Stream, string, string>? Book;
    public static Func<string, string?>? Described;

    // the samples as a table that file= reads; a bare name: in the folder of the captures
    static string Table(Capture c, string name)
    {
        var path = name.AsSpan().IndexOfAny('/', '\\') >= 0 ? Scope.Local(name) : Path.Combine(Scope.Folder, Path.ChangeExtension(name, ".csv"));
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
            Directory.CreateDirectory(folder);
        Csv.Write(path, c);
        return $"{path}: {c.Count} rows, t and {string.Join(' ', c.Channels.Select(ch => ch.Name))}{(c.Logic != null ? $" d0..d{c.LogicLines - 1}" : "")}" +
               (c.Pairs ? " ( two rows an instant: lowest and highest )" : "") + $"; read it again: m file={path}";
    }

    // sa: a capture under a name; a name ending in .csv or .xlsx: as a table for another program. from: what file= or
    // name= named; null: the current capture
    static string Keep(Scope scope, string name, Capture? from = null)
    {
        var as_ = Path.GetExtension(name).ToLowerInvariant();
        var c = from ?? scope.Last ?? (Scope.Files().Contains("last") ? scope.Load("last") :
            throw new ScopeException("no capture to keep: give file= or name=", "sa <name> file=x.csv, sa <name> name=<kept>; a new one of the instrument: cg"));
        if (as_ is not (".csv" or ".xlsx"))
            return scope.Save(as_ == ".adh" ? name[..^4] : name, c);
        var plain = name[..^as_.Length];
        var path = Path.ChangeExtension(Scope.PathOf(plain), as_);
        Directory.CreateDirectory(Scope.Folder);
        if (as_ == ".csv")
            return Table(c, plain);
        if (Book == null)
            throw new ScopeException("no workbook writer in this program", $"sa {plain}.csv");
        var whole = Path.Combine(Path.GetTempPath(), $"adhocscope-{Environment.ProcessId}-{Environment.CurrentManagedThreadId}.adh");
        try
        {
            using (var file = File.Create(whole))
                scope.Put(file, c);
            using var writing = c.Count > 100_000 ? Busy.Step($"writing a workbook of {c.Count} samples") : null;
            Busy.Writing(path, () =>
            {
                using var to = File.Create(path);
                Book(to, whole, plain);
            });
        }
        finally
        {
            File.Delete(whole);
        }
        return path;
    }

    // ---- the current capture: what a command reads without name= and file=. A file or a kept capture becomes it by ld,
    // and by file= where there is no instrument; the replies say so, that it is not taken for what is on an input

    static string Marker => Path.Combine(Scope.Folder, "last.from");

    // what the current capture was made of: its shown name and its identity; null: taken, computed, or written over since
    static (string Shown, string Identity)? CurrentOf()
    {
        var last = Path.Combine(Scope.Folder, "last.adh");
        try
        {
            if (!File.Exists(Marker) || !File.Exists(last))
                return null;
            var lines = File.ReadAllLines(Marker);
            return lines.Length == 3 && lines[2] == File.GetLastWriteTimeUtc(last).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) ? (lines[0], lines[1]) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null; // another command of this folder writes it just now
        }
    }

    static void MakeCurrent(Scope scope, Capture c, string shown, string path, string? rate = null)
    {
        var file = new FileInfo(path);
        if (!file.Exists || shown is "last")
            return;
        var identity = $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{rate}";
        if (CurrentOf()?.Identity == identity)
            return; // already: a large one is not written again
        try
        {
            var before = Scope.Files().Contains("last");
            if (before)
                scope.Save("prev", scope.Load("last"));
            scope.Save("last", c);
            File.WriteAllLines(Marker, [shown, identity, File.GetLastWriteTimeUtc(Scope.PathOf("last")).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            Console.WriteLine($"( {shown} is now the current capture: commands without name= / file= read it{(before ? "; what was before: name=prev" : "")} )");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // commands run side by side in one folder: what was read is judged all the same
            Console.WriteLine($"( {shown} is not kept as the current capture: {e.Message} )");
        }
    }

    // fi: the newest first, a line each, a name as it is typed
    static string KeptFiles()
    {
        var files = Directory.Exists(Scope.Folder)
            ? new DirectoryInfo(Scope.Folder).GetFiles("*.adh").OrderByDescending(f => f.LastWriteTimeUtc).ToList()
            : [];
        if (files.Count == 0)
            return "no captures kept";
        const int Told = 20;
        static string Typed(FileInfo f) => Path.GetFileNameWithoutExtension(f.Name) is var name && name.Contains(' ') ? $"\"{name}\"" : Path.GetFileNameWithoutExtension(f.Name);
        var text = files.Take(Told).Select(f => $"{Typed(f),-14} {f.LastWriteTime.ToString(f.LastWriteTime.Date == DateTime.Today ? "HH:mm:ss" : "yyyy-MM-dd HH:mm")}" +
                                                (Described?.Invoke(f.FullName) is { } what ? "  " + what : "") +
                                                (Jobs.ProbesAt(f.LastWriteTimeUtc) is { } probes ? "  probes: " + probes : "")).ToList();
        if (files.Count > Told)
            text.Add($"older: {string.Join(' ', files.Skip(Told).Take(100).Select(Typed))}{(files.Count > Told + 100 ? " ..." : "")}");
        return string.Join('\n', text);
    }

    /// <summary>A kept capture or a table, by the name a command got.</summary>
    internal static Capture Kept(string name) => kept!.Load(name);
    static Scope? kept;

    // what a command that failed or was cancelled had set goes back; nothing another has set meanwhile
    static void SetBack(Scope scope, IReadOnlyList<string> before)
    {
        using var whole = Busy.Keep("it is setting the instrument back");
        try
        {
            if (Undo.Before(scope) is not { } now)
                return;
            var missed = Undo.Restore(scope, before, scope.Mine);
            if (missed.Count > 0)
                Console.WriteLine("  NOTE: the command had set settings before it failed; not set back: " + string.Join("; ", missed.Select(Codes.Line).Select(scope.Readable)));
            else if (Undo.Before(scope) is { } back && Undo.Changed(back, now) is { Count: > 0 } done)
                Console.WriteLine($"  ( nothing of the command stays: set back {string.Join("; ", done.Select(scope.Readable))} )");
        }
        catch (Exception e)
        {
            Console.WriteLine("  NOTE: settings the command had set may stay ( s tells them ): " + e.Message);
        }
    }

    /// <summary>One command line as it was typed: a code and its words.</summary>
    // the forms of a command, the first lines of its help, so that the next try is right without asking for it
    static string Usage(string command, Scope? scope)
    {
        var code = Codes.Of(command);
        var uses = CommandReference.Help(command, scope != null ? Discover.Context.Of(scope) : new Discover.Context())?
            .Split('\n').Skip(1).Where(l => l == code || l.StartsWith(code + " ", StringComparison.Ordinal)).Take(3).ToList();
        return uses is { Count: > 0 } ? $"{string.Join("\n     ", uses)}\n     ( h {code} )" : $"h {code}";
    }

    public static int Run(string[] args, Func<string?, Scope> make)
    {
        var words = new List<string>();
        var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var conditions = new List<string>();
        var command = ""; // the name the code of the line stands for; "": there is none
        string? Take(string key)
        {
            if (!kv.Remove(key, out var v))
                return null;
            return v;
        }
        double? Number(string key, char kind) => Take(key) is { } t ? Units.Parse(t, kind, key) : null;

        // a command line of its own says what it waits for and can be cancelled; one of MCP has its run already
        using var run = Busy.Current == null ? Busy.Command(args.Length > 0 ? args[0] : "h", byFile: true) : null;
        using var status = run != null ? Busy.Shown(Console.Error) : null;
        using var capped = run != null ? Capped.Output() : null;
        using var running = Busy.Step($"{(args.Length > 0 ? args[0].ToLowerInvariant() : "h")} runs");

        Scope? scope = null;
        IReadOnlyList<string>? settings = null; // as they were before a command that may change them
        var keeps = false; // a plain command line: what it leaves is kept for the next one ( Others )
        long began = 0; // when the command compared the settings first
        Capture? had = null; // a capture this command takes is looked at for what a probe does wrong ( Advice )
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8; // µ, ° of the decoders, whatever the console is set to
            var given = args.Length > 0 ? Codes.Typed(args) : ["help"];
            command = given[0];
            foreach (var a in given.Skip(1))
            {
                var at = a.IndexOf('=');
                if (command is "watch" or "find" && (a.Contains('<') || a.Contains('>')))
                    conditions.Add(a);
                else if (at > 0 && a.AsSpan(0, at).IndexOfAny(':', ' ', '.') < 0) // a word with '=' further on is a word
                    kv[a[..at]] = a[(at + 1)..];
                else
                    words.Add(a);
            }
            if (Takes.Can(command) && words.RemoveAll(w => w.Equals("take", StringComparison.OrdinalIgnoreCase)) > 0)
                kv.TryAdd("take", "");
            var typed = Codes.Of(command); // as the messages name it
            var port = Take("port");
            var topic = words.Count > 0 ? (Codes.Name(words[0]) ?? words[0]).ToLowerInvariant() : "";
            if (command == "help" && words.Count == 1 && kv.Count == 0 && (topic != "excel" || words[0].Equals("excel", StringComparison.OrdinalIgnoreCase)) && // ex is a command
                Discover.Topic(topic) is { } guide) // needs no instrument
            {
                Console.WriteLine(guide.TrimEnd());
                return 0;
            }
            if (command == "help")
            {
                scope = make(port);
                words.AddRange(kv.Keys); // h rec= asks for the word
                if (words.Count > 0) // a code, words to search for, or a guide
                    Console.WriteLine(Discover.Answer(words, Discover.Context.Of(scope)));
                else
                    Console.WriteLine(Discover.Index(Discover.Context.Of(scope)) + (scope.Absent is { } none
                        ? $"\n\n( no instrument is reached, so its limits are not told: {none.Message}. Files and recordings work without one. )"
                        : ""));
                return 0;
            }
            if (command == "functions")
            {
                scope = make(port);
                Console.WriteLine(Discover.Answer(words.Count > 0 ? words : ["functions"], Discover.Context.Of(scope)));
                return 0;
            }
            if (command == "api")
            {
                if (Discover.Chat.Value)
                {
                    Console.WriteLine(Discover.NoScripts);
                    return 0;
                }
                scope = make(port);
                var context = Discover.Context.Of(scope);
                Console.WriteLine(Api(context.Instrument) + context.ApiExtras);
                return 0;
            }
            if (command == "files")
            {
                Console.WriteLine(KeptFiles());
                return 0;
            }
            // a file of the folder of the captures is named by its bare name too ( fp, fg and the person see it so )
            if (command != "save" && !command.StartsWith("drive", StringComparison.Ordinal))
            {
                words = [.. words.Select(w => Scope.Found(w) ?? w)];
                foreach (var key in new[] { "spec", "dbc", "file" })
                    if (kv.TryGetValue(key, out var bare) && (key != "file" || command is not ("flash" or "caltables" or "calscript" or "report" or "keys set")) &&
                        Scope.Found(bare, key == "file") is { } found)
                        kv[key] = found;
            }
            scope = make(port);
            kept = scope;
            had = scope.Last;
            if (command is "undo" or "redo" or "changes")
            {
                var all = command == "changes" && words.Count == 1 && words[0].Equals("all", StringComparison.OrdinalIgnoreCase);
                var count = all ? int.MaxValue : words.Count > 0 ? (int)Units.Parse(words[0], 'n', "n") : command == "changes" ? 10 : 1;
                if (words.Count > 1 || kv.Count > 0 || count < 1)
                    throw new ScopeException($"{typed}: not understood", command == "changes" ? $"{typed} [n|all]" : $"{typed} [n]");
                if (command == "changes")
                {
                    Undo.List(scope, count);
                    return 0;
                }
                var moved = Undo.Move(scope, command == "undo", count);
                // what u and re set is this caller's own: not told to it as another's change the next time
                var asked = DateTime.UtcNow.Ticks;
                if (!scope.Stays && Undo.Before(scope) is { } set)
                    Others.Keep(scope, set, asked);
                return moved;
            }
            var watched = Undo.Watches(command, kv);
            var compare = keeps = !scope.Stays && Others.Concerns(command, kv);
            began = DateTime.UtcNow.Ticks;
            var standing = watched || compare ? Undo.Before(scope) : null;
            if (compare && standing != null && Others.Anew(scope) is { } anew)
            {
                Console.WriteLine(anew);
                compare = false;
            }
            if (watched)
            {
                settings = standing;
                scope.Mine = new Own();
            }
            if (compare && standing != null && Others.Last(scope) is { } left &&
                Others.Note(left, standing, Others.ReadsLast(command, kv.ContainsKey), scope.Itself, scope.Readable, scope.Whose,
                    Ours.Since(scope, Others.At(scope))) is { } changed)
                Console.WriteLine(changed);

            // rec=: a recording; at= one moment of it, since= until= a window of its time
            History? recording = null;
            Capture? moment = null;
            double? Time(string key) => Take(key) is { } t ? Units.Parse(t, 's', key) : null;
            if (command == "history" && words.Count > 0 && !kv.ContainsKey("rec"))
                (kv["rec"], words) = (words[0], words[1..]);
            if (Take("rec") is { } rec)
            {
                recording = scope.LoadHistory(rec);
                if (Time("at") is { } at)
                {
                    var (start, part) = recording.At(at);
                    var span = Time("span");
                    if (span != null)
                    {
                        var first = (int)Math.Clamp((at - start - span.Value / 2) * part.Rate, 0, part.Count - 1);
                        part = part.Slice(first, first + (int)Math.Clamp(span.Value * part.Rate, 1, part.Count));
                        start += first / recording.At(at).Capture.Rate;
                    }
                    part.Name = $"{rec} at {recording.Stamp(start)}";
                    moment = part;
                }
                else
                {
                    // pa decodes the whole and then chooses by time: a cut record would cut its messages
                    if (command != "packets")
                        recording = recording.Window(Time("since"), Time("until"));
                    if (recording.Parts.Count == 1)
                        moment = recording.Parts[0].Capture;
                }
            }

            // a data file or a table
            Capture FromFile(string file, string? rate)
            {
                var c = file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                    ? Csv.Read(file, rate != null ? Units.Parse(rate, 'f', "fs") : null)
                    : scope.OpenFile(file);
                if (Csv.About(c) is { } table)
                    Console.WriteLine("NOTE: " + table);
                return c;
            }

            // the settings in the words that set them, div= as span= of the whole screen
            void Div()
            {
                if (Take("div") is not { } div)
                    return;
                if (kv.ContainsKey("span"))
                    throw new ScopeException($"{typed}: span= or div=, not both", $"span= is the whole screen: {scope.ScreenDivisions.Across} divisions");
                kv["span"] = (Units.Parse(div, 's', "div") * scope.ScreenDivisions.Across).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            }
            void Stepped(double? span)
            {
                if (span is > 0 && scope.SpanNow is { } now && Math.Abs(now - span.Value) > 0.01 * span.Value)
                    Console.WriteLine($"span={Units.Si(span.Value, "s")} is taken as {Units.Si(now, "s")}: the time bases go in steps");
            }
            // only what a command changed; all of the state where the driver does not tell its settings
            void Told(IReadOnlyList<string>? was)
            {
                if (was != null && Undo.Before(scope) is { } now)
                {
                    // what the command set, not what another did meanwhile
                    if (scope.Mine is { Blind: false } own)
                        (was, now) = (own.Before(was), own.After(was));
                    Console.WriteLine(Undo.Changed(was, now) is { Count: > 0 } changed ? "changed: " + string.Join("; ", changed.Select(scope.Readable)) : "no setting changed: it was so already");
                }
                else
                    Console.WriteLine(scope.State());
            }

            // the capture an analysis command reads
            var dated = false;
            Capture Of()
            {
                if (moment != null)
                    return moment;
                if (recording != null)
                    throw new ScopeException($"{typed}: the recording has {recording.Parts.Count} captures", "at= takes one moment; ck, fd, vf go over all; pa, tr and hi too");
                var fresh = Take("new") != null;
                var name = Take("name");
                if (Take("file") is { } file) // a CSV of any device, or an .adh; else a path the instrument reads
                {
                    var rate = file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? Take("fs") : null;
                    var c = FromFile(file, rate);
                    // without an instrument the next command means the same file. math keeps its own result
                    if (scope.Absent != null && command != "math")
                        MakeCurrent(scope, c, Path.GetFileName(file), Scope.Local(file), rate);
                    return c;
                }
                if (name != null)
                    return scope.Load(name);
                if (!fresh && Scope.Files().Contains("last"))
                {
                    if (CurrentOf() is { } current)
                        Console.WriteLine($"( the current capture: {current.Shown} )");
                    else if (scope.Absent is { } none)
                        Console.WriteLine("NOTE: this is the last kept capture, not what is on an input now: " + none.Message);
                    else if (scope.LastOfAnother() is { } other)
                    {
                        // taken with another instrument: says nothing of what is on an input of this one
                        Console.WriteLine($"( new capture: `last` was taken with the {other} )");
                        return scope.Capture();
                    }
                    else if (Jobs.MovedSince(File.GetLastWriteTimeUtc(Scope.PathOf("last"))))
                    {
                        // the probes may be elsewhere since: what was kept is not read
                        Console.WriteLine(scope.Halted
                            ? "NOTE: the person answered done after `last` was taken and the instrument is stopped: this is the record it holds, taken before or after - r, then c for a new one"
                            : "( new capture: they answered done since the last one; name=prev reads that )");
                        return scope.Capture();
                    }
                    else if (scope.LastIsStale())
                    {
                        // taken before the settings were as they are: a new one, unless the instrument holds its capture
                        if (scope.Halted)
                            Console.WriteLine("NOTE: `last` was taken with other settings than now; the instrument is stopped, so it is read as it is ( r, then c takes a new one )");
                        else
                        {
                            Console.WriteLine("( new capture: the settings changed )");
                            return scope.Capture();
                        }
                    }
                    var kept_ = scope.Load("last");
                    if (!dated && scope.Absent == null && File.GetLastWriteTime(Scope.PathOf("last")) is var at)
                        Console.WriteLine($"( capture {(DateTime.Now - at).TotalSeconds:0} s old, {Units.Si(kept_.Seconds, "s", 3)}{(DateTime.Now - at > TimeSpan.FromMinutes(1) ? "; new=1: a new one" : "")} )");
                    dated = true;
                    return kept_;
                }
                if (!fresh && scope.Absent is { } absent)
                    throw new ScopeException("no capture: give file= or name=", "fi lists the kept ones; a new one needs the instrument: " + absent.Message);
                var taken = scope.Capture();
                taken.Name = "a new capture";
                return taken;
            }
            string Source(Capture c, string fallback = "") =>
                words.Count > 0 ? words[0].ToLowerInvariant() : Take("src")?.ToLowerInvariant() ?? (fallback.Length > 0 ? fallback : c.Source);
            string Line(string key) => Take(key)?.ToLowerInvariant() ??
                throw new ScopeException($"{typed}: give {key}=", $"for example {typed} {(key is "scl" or "sda" ? "scl=ch1 sda=ch2" : "clk=ch1 mosi=ch2")} ( d0.. : logic lines )");
            string? MaybeLine(string key) => Take(key)?.ToLowerInvariant();
            string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", "see h");

            // pb <pin> <factor>, the probe switch of the STM32G4, is the driver's; pb <point> spec= is a test point of a board
            if (command == "probe" && words.Count == 2 && !kv.ContainsKey("spec") && scope.Command(command, words, kv))
                return 0;
            // the good sample keeps its own settings and puts them back
            if (Golden.Is(command))
                return Golden.Run(scope, command, words, kv);
            if (Across.Is(command) || recording != null && (moment == null || command == "find" && kv.ContainsKey("look")) && Analysis.Is(command))
                return Over();

            int Over()
            {
                History Whole() => recording ?? (Take("name") is { } n ? scope.LoadHistory(n) : History.Of(Of()));
                Report report;
                switch (command)
                {
                    case "history":
                    {
                        Console.WriteLine(Across.Summary(Whole()));
                        Leftover();
                        return 0;
                    }
                    case "trend":
                    {
                        var h = Whole();
                        var step = Time("step");
                        var join = Time("join");
                        var what = Take("what")?.ToLowerInvariant() ?? "mean";
                        report = Across.Trend(h, words.Count > 0 ? words[0].ToLowerInvariant() : h.Inputs.FirstOrDefault() ?? "d0", step, Take("expect"), what, join);
                        break;
                    }
                    case "packets":
                        report = Across.Packets(Whole(), words, Take);
                        break;
                    case "probe":
                    {
                        var spec = Take("spec") ?? throw new ScopeException($"{typed}: give spec=", "pb NAME spec=board.spec; see h diagnosis");
                        var name = Word(0, "the point");
                        Capture? Given() => recording != null || kv.ContainsKey("name") || kv.ContainsKey("file") ? Of() : null;
                        return Across.Probe(scope, spec, name, Given, kv);
                    }
                    case "probes":
                        return Across.Probes(scope, Take("spec") ?? throw new ScopeException($"{typed}: give spec=", "see h diagnosis"));
                    case "odd":
                        report = Across.Odd(recording!, words, Take("limit") is { } few ? (int)Units.Parse(few, 'n', "limit") : 20, Take);
                        break;
                    case "find":
                        report = Across.Find(recording!, words, conditions, Take("limit") is { } most ? (int)Units.Parse(most, 'n', "limit") : 30, Take);
                        break;
                    default:
                        report = Across.Everywhere(recording!, command, words, conditions, kv);
                        break;
                }
                Console.WriteLine(report);
                Leftover();
                return report.Problems > 0 || report.Unjudged > 0 ? 2 : 0;
            }

            void Leftover()
            {
                if (kv.Count > 0)
                    Console.WriteLine("warning: not understood, ignored: " + string.Join(' ', kv.Select(p => $"{p.Key}={p.Value}")));
            }

            switch (command)
            {
                case "tape" when scope is IRecorder recorder:
                    var starting = words.Count > 0 && words[0].Equals("start", StringComparison.OrdinalIgnoreCase);
                    Tapes.Run(recorder, scope, words, Take);
                    if (starting && scope.Halted)
                        Console.WriteLine("NOTE: the instrument is stopped: the recording gets nothing new until r");
                    if (kv.Count > 0)
                        Console.WriteLine("warning: not understood, ignored: " + string.Join(' ', kv.Select(p => $"{p.Key}={p.Value}")));
                    break;
                case "point" or "shown" or "note" when scope is ITalk talk:
                    Talk.Run(talk, scope, command, words, Take);
                    if (kv.Count > 0)
                        Console.WriteLine("warning: not understood, ignored: " + string.Join(' ', kv.Select(p => $"{p.Key}={p.Value}")));
                    break;
                case "look":
                    if (scope.Where.Length > 0)
                        Console.WriteLine(scope.Where);
                    Console.WriteLine(scope.State());
                    Console.WriteLine(scope.Look());
                    if (Scope.Files().Count(n => n is not ("last" or "prev")) is > 0 and var captures)
                        Console.WriteLine($"kept captures: {captures} ( fi )");
                    if (scope.InProgress is { Length: > 0 } open)
                        Console.WriteLine(open);
                    break;
                case "info":
                    Console.WriteLine(scope.Info());
                    break;
                case "state":
                    Console.WriteLine(scope.State());
                    break;
                case "set":
                    if (words.Count > 0)
                        throw new ScopeException($"not a setting: {string.Join(' ', words)}", "settings are k=v, for example range1=1V");
                {
                    Div();
                    var was = settings ?? Undo.Before(scope);
                    var asked = Setup.Parse(kv);
                    scope.Set(asked);
                    Stepped(asked.Span);
                    Told(was);
                    break;
                }
                case "auto":
                {
                    var was = settings ?? Undo.Before(scope);
                    Console.WriteLine(scope.Auto(words.Count > 0 ? words[0] : "ch1"));
                    Told(was);
                    break;
                }
                case "cap":
                {
                    var wait = Number("wait", 's') ?? 3;
                    var average = (int)(Number("avg", 'n') ?? 1);
                    var smooth = (int)(Number("smooth", 'n') ?? 0);
                    var name = Take("name");
                    if (words.Count > 0)
                        throw new ScopeException($"{typed}: not understood: {string.Join(' ', words)}", "c [k=v ...] [wait=s] [avg=n] [smooth=1..4] [name=x]");
                    Div();
                    var setup = kv.Count > 0 ? Setup.Parse(kv) : null;
                    kv.Clear(); // Parse refuses a key it does not know: whatever is here was taken
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var c = scope.Capture(setup, wait, average, smooth);
                    if (name != null)
                        scope.Save(name, c);
                    Stepped(setup?.Span);
                    Console.WriteLine(c);
                    if (scope.SingleShot)
                        Console.WriteLine("the shot is held ( also name=shot ); r goes on");
                    if (c.Seconds > 1 && watch.Elapsed.TotalSeconds < c.Seconds / 2)
                        Console.WriteLine($"( a screen this long fills as it goes: it holds the last {Units.Si(c.Seconds, "s", 3)}, partly from before this command )");
                    break;
                }
                case "record":
                {
                    var seconds = Units.Parse(Word(0, "the seconds"), 's', "seconds");
                    var rate = Number("rate", 'f');
                    Capture c;
                    using (Busy.Step("recording", seconds))
                        c = scope.Record(seconds, rate);
                    scope.Save("last", c);
                    if (Take("name") is { } name)
                        scope.Save(name, c);
                    Console.WriteLine(c);
                    break;
                }
                case "wave":
                {
                    var c = Of();
                    int? Sample(string key)
                    {
                        if (Take(key) is not { } t)
                            return null;
                        if (t.EndsWith('s') || t == "0") // a time from the trigger; a bare 0 is the trigger itself
                            return Math.Clamp((int)Math.Round(c.Sample(Units.Parse(t, 's', key))), 0, c.Count);
                        return int.TryParse(t, out var n) ? n :
                            throw new ScopeException($"bad value {key}={t}", $"a time like 2.2ms, or a sample number 0..{c.Count}");
                    }
                    int from = Sample("from") ?? 0, to = Sample("to") ?? c.Count;
                    if (from >= c.Count || to <= from)
                        throw new ScopeException($"nothing between from and to", $"the capture is t={Units.Si(c.Time(0), "s", 3)}..{Units.Si(c.Time(c.Count), "s", 3)}, {c.Count} samples");
                    if (Take("csv") is { } sheet)
                        Console.WriteLine(Table(c.Slice(from, to), sheet));
                    else
                    {
                        var cols = (int)(Number("cols", 'n') ?? 64);
                        foreach (var s in words.Count > 1 || words is ["both"] ? words.SelectMany(w => w == "both" ? ["ch1", "ch2"] : new[] { w.ToLowerInvariant() }).Distinct() : [Source(c)])
                            Console.WriteLine(c.Wave(s, cols, from, to));
                    }
                    break;
                }
                case "meas":
                {
                    var c = Of();
                    if (Take("csv") is { } sheet)
                        Console.WriteLine(Table(c, sheet));
                    // every source named; none named: every input the capture has
                    var named = words.Count > 0 ? words.Select(w => w.ToLowerInvariant()).ToList() :
                        Take("src") is { } only ? [only.ToLowerInvariant()] :
                        c.Channels.Count > 1 ? [.. c.Channels.Select(x => x.Name)] : [c.Source];
                    foreach (var s in named.SelectMany(s => s == "both" ? ["ch1", "ch2"] : new[] { s }).Distinct())
                        Console.WriteLine(c.Describe(s));
                    break;
                }
                case "spec":
                {
                    var c = Of();
                    Console.WriteLine(c.Spectrum(Source(c)));
                    break;
                }
                case "uart":
                {
                    var c = Of();
                    var baud = Number("baud", 'f');
                    var format = Take("fmt");
                    var invert = Take("inv") is { } inv ? inv is "on" or "1" : (bool?)null;
                    var hex = Take("hex") != null;
                    var ask = Filters.Read(Take);
                    var line = c.Uart(Source(c), baud, format, invert);
                    if (ask.Any || ask.List) // chosen messages, split at the pauses of the line
                        Console.WriteLine(Bus.Digest(c, $"uart {Units.Si(line.Baud, "Bd")} {line.Format}{(line.Invert ? " inverted" : "")}, messages", Bus.UartMessages(c, line), ask));
                    else
                        Console.WriteLine(line.Told(hex, ask.Limit ?? (hex ? 2000 : 400)));
                    break;
                }
                case "i2c":
                {
                    var c = Of();
                    var limit = (int)(Number("limit", 'n') ?? 40);
                    string scl = Line("scl"), sda = Line("sda");
                    var ask = Filters.Read(Take);
                    var messages = c.I2c(scl, sda);
                    var found = messages.Length;
                    if (ask.Any)
                        messages = [.. messages.Where(m => ask.Takes(c, m.At, m.ToString(), m.Nak[0] ? "no ACK" : null))];
                    Console.WriteLine($"{messages.Length} messages{(ask.Any ? $"{ask.Told}, of {found}" : "")}" + (found > 0 ? "" : $" in this capture ( {Units.Si(c.Seconds, "s", 3)} ): ck i2 scl={scl} sda={sda} tells why"));
                    foreach (var m in messages.Take(limit))
                        Console.WriteLine($"{Units.Si(m.Time, "s", 4)} {m}");
                    break;
                }
                case "spi":
                {
                    var c = Of();
                    var limit = (int)(Number("limit", 'n') ?? 40);
                    var clk = Line("clk");
                    string? mosi = MaybeLine("mosi"), miso = MaybeLine("miso"), cs = MaybeLine("cs");
                    var told = (int?)Number("mode", 'n');
                    var shown = c.SpiMode(clk, mosi, miso, cs);
                    var ask = Filters.Read(Take);
                    var transfers = c.Spi(clk, mosi, miso, cs, told ?? shown.Mode, Take("lsb") != null);
                    if (ask.Any)
                        transfers = [.. transfers.Where(t => ask.Takes(c, t.At, t.ToString()!, null))];
                    Console.WriteLine($"{transfers.Length} transfers, mode {told ?? shown.Mode}" + (told != null ? "" : shown.Seen ? " ( found )" : " ( assumed: the data does not show the phase; mode= )") +
                                      (told != null && shown.Seen && told != shown.Mode ? $"   !! the lines show mode {shown.Mode}" : "") + ask.Told +
                                      (transfers.Length > 0 ? "" : ": ck sp with the same lines tells why"));
                    if (c.ShortestPulse(clk) is > 0 and < 3 and var least)
                        Console.WriteLine($"WARNING: clock pulses of {least} sample{(least == 1 ? "" : "s")}: the bytes are not to be trusted, raise rate=");
                    if (c.SpiSummary(clk, transfers, mosi != null, miso != null) is { Length: > 0 } whole)
                        Console.WriteLine(whole);
                    foreach (var t in transfers.Take(limit))
                        Console.WriteLine($"{Units.Si(t.Time, "s", 4)} {t}");
                    break;
                }
                case "cursor" or "xy" or "picture": // what the screen of the web page shows a person
                    Console.WriteLine(Views.Run(command, words, Take, Of, scope.Absent == null ? scope.ScreenDivisions : (10, 8), scope.Absent == null && scope.Profile.Ranges ? scope.ScreenOf : null));
                    break;
                case "math": // channels made of expressions, kept as a capture every command reads
                {
                    if (words.Count == 0)
                        throw new ScopeException($"{typed}: give expressions", $"for example {typed} ch1-ch2 ch1/mains:50 save=clean; h {typed} lists the stages");
                    var rate = Number("rate", 'f');
                    var save = Take("save");
                    // ch1 means the input: after a math that became `last`, the next one reads what that was made of
                    var again = !kv.ContainsKey("name") && !kv.ContainsKey("file") && !kv.ContainsKey("new") && recording == null && moment == null &&
                                File.Exists(Scope.MadeFile) && Scope.Files().Contains("prev");
                    var c = again ? scope.Load("prev") : Of();
                    if (again)
                        Console.WriteLine($"( ch1, ch2 are the inputs of the capture math read before: `last` is {File.ReadAllText(Scope.MadeFile)}; name=last reads that )");
                    var (from, to) = Analysis.Window(c, Take("from"), Take("to"));
                    var made = c.Derive(words, out var units, rate, from, to);
                    // no save=: the result is what the next command reads, and what it was made of stays as prev
                    if (save == null && !again && Scope.Files().Contains("last"))
                        scope.Save("prev", scope.Load("last"));
                    scope.Save(save ?? "last", made);
                    if (save == null)
                        File.WriteAllText(Scope.MadeFile, string.Join(' ', words.Select((w, i) => $"ch{i + 1}={w}")));
                    made.Name = save ?? "last";
                    // what is a new name for the same is not told: ch1=ch1
                    var mapping = string.Join(' ', words.Select((w, i) => w.Equals($"ch{i + 1}", StringComparison.OrdinalIgnoreCase) && units[i] == "V" ? null :
                        $"ch{i + 1}={w}{(units[i] == "V" ? "" : $" [{units[i]}]")}").OfType<string>());
                    if (Take("csv") is { } sheet)
                        Console.WriteLine(Table(made, sheet));
                    if (save != null && Wanted.Value == null) // kept under a name was asked: a line; m name= measures it
                        Console.WriteLine($"kept as {save}: {made.Count} samples at {Units.Si(made.Rate, "S/s", 4)}{(mapping.Length > 0 ? ", " + mapping : "")}; read it with name={save}");
                    else
                    {
                        Console.WriteLine(made);
                        if (mapping.Length > 0)
                            Console.WriteLine(mapping);
                        Console.WriteLine(save != null ? $"kept as {save}: read it with name={save}" : "kept as last: every command reads it now; what was last is prev ( name=prev )");
                    }
                    if (Wanted.Value is { } wanted)
                        wanted.Made = save ?? "last";
                    break;
                }
                case "la":
                    if (scope.Absent == null && scope.Profile.Lines.Length == 0 && !kv.ContainsKey("file") && !kv.ContainsKey("name"))
                        throw new ScopeException($"{typed}: this instrument has no logic inputs", "m, id and the decoders read its analog inputs");
                    foreach (var line in Of().Lines())
                        Console.WriteLine(line);
                    break;
                case "watch":
                {
                    if (conditions.Count == 0)
                        throw new ScopeException($"{typed}: no condition", "for example w 30 pulse<2us vmax>3.5");
                    var keep = Take("save");
                    var report = scope.Watch(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Take("src") ?? "ch1", [.. conditions]);
                    if (keep != null && report.Events.Count > 0)
                        scope.Save(keep, report.Events[0].Capture);
                    Console.WriteLine(report);
                    break;
                }
                case "sweep":
                {
                    var from = Number("from", 'f') ?? (words.Count > 0 ? Units.Parse(words[0], 'f', "from") : 100);
                    var to = Number("to", 'f') ?? (words.Count > 1 ? Units.Parse(words[1], 'f', "to") : 100_000);
                    var (keep, table) = (Take("save"), Take("csv"));
                    var good = Take("reference") is { } known ? Responses.Load(known) : null; // read before the sweep: a wrong name costs no time
                    var points = scope.Sweep(from, to, (int)(Number("points", 'n') ?? 10), Take("in") ?? "ch1", Take("out") ?? (scope.Limits.Analog > 1 ? "ch2" : "ch1"));
                    if (good != null)
                    {
                        points = Responses.Against(points, good);
                        Console.WriteLine("gain_db is against the reference: 0 dB - as it was");
                    }
                    foreach (var p in points)
                        Console.WriteLine(p);
                    if (Responses.Summary(points) is { Length: > 0 } summed)
                        Console.WriteLine(summed);
                    if (keep != null)
                        Console.WriteLine($"kept: {Responses.Save(keep, points)}");
                    if (table != null)
                        Console.WriteLine($"table: {Responses.Save(table.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) ? table : table + ".csv", points)}");
                    break;
                }
                case "save":
                {
                    // sa <name> [file=x.csv | name=kept]: without a word name= is what to keep the current one as
                    var (file, kept_) = (Take("file"), Take("name"));
                    var target = words.Count > 0 ? words[0] : kept_ ?? Word(0, "a name");
                    var from = file != null ? FromFile(Scope.Found(file, true) ?? file, Take("fs")) : words.Count > 0 && kept_ != null ? scope.Load(kept_) : null;
                    Console.WriteLine(Keep(scope, target, from));
                    break;
                }
                case "load":
                {
                    var rate = Take("fs");
                    var what = Take("file") ?? Take("name") ?? Word(0, "a name");
                    var table = what.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
                    var path = table || File.Exists(what) ? what : Scope.PathOf(what);
                    var c = table || path == what ? FromFile(Scope.Found(what, true) ?? what, rate) : scope.Load(what);
                    Console.WriteLine(c);
                    MakeCurrent(scope, c, table || path == what ? Path.GetFileName(what) : what, Scope.Local(table ? Scope.Found(what) ?? what : path), rate);
                    break;
                }
                // ex of a file or a kept capture: its samples as a workbook. ex of the live instrument is its own tool below
                case "excel" when kv.ContainsKey("file") || scope.Absent != null && (words.Count == 0 || words[0] is not ("signal" or "trend" or "query")):
                {
                    var (file, kept_) = (Take("file"), Take("name"));
                    var from = file != null ? FromFile(Scope.Found(file, true) ?? file, Take("fs")) : kept_ != null ? scope.Load(kept_) : null;
                    var target = words.Count > 0 ? words[0] : Path.GetFileNameWithoutExtension(file) ?? kept_ ?? "last";
                    Console.WriteLine(Keep(scope, Path.ChangeExtension(target, ".xlsx"), from));
                    Leftover();
                    break;
                }
                case "cmp" when words.Count == 2 && Compare.IsInput(words[0]) && Compare.IsInput(words[1]): // both ends of a wire
                {
                    var ends = Compare.Ends(Of(), words[0], words[1], Number("tol", 'v'));
                    Console.WriteLine(ends);
                    Leftover();
                    return ends.Problems > 0 || ends.Unjudged > 0 ? 2 : 0;
                }
                case "cmp":
                {
                    // with file= or name= that capture is the other side: no new one is taken
                    Comparison Files()
                    {
                        var (kept_, other) = (scope.Load(Word(0, "the reference")), Of());
                        // one record under two names says nothing of each other, and reads as "same"
                        if (Vehicle.Itself(kept_, other))
                            throw new ScopeException($"cm: {words[0]} and the capture it is compared with are one and the same record", "name= another one, or a new capture: cm ref alone");
                        return Compare.Traces(kept_, other, Take("src"), Number("tol", 'v') ?? 0.1);
                    }
                    var verdict = words.Count < 2 && (kv.ContainsKey("file") || kv.ContainsKey("name"))
                        ? Files()
                        : scope.CompareWith(Word(0, "the reference"), words.Count > 1 ? words[1] : null, Take("src"), Number("tol", 'v') ?? 0.1);
                    Console.WriteLine(verdict);
                    if (!verdict.Pass)
                        return 2; // a script can tell a difference from a failure ( 1 )
                    break;
                }
                case "longrec" or "catch" or "ref" or "excel" when scope is IPageTools page: // the tools of the web page
                {
                    var code = page.PageTool(command, words, Take);
                    Leftover();
                    return code;
                }
                default:
                    if (Analysis.Is(command))
                    {
                        var mark = Take("mark") != null;
                        var say = Take("say");
                        var source = (Func<Capture>)Of;
                        Examine.Longer? longer = null;
                        var length = Takes.Can(command) ? Take("take") : null;
                        // id on what is on the inputs now may record longer by itself; never over a file, a kept capture, a
                        // loaded one or the record a stopped instrument holds
                        if (command == "identify" && length is "no" or "off")
                            length = null;
                        else if (command == "identify" && length == null && moment == null && recording == null && !kv.ContainsKey("file") && !kv.ContainsKey("name") &&
                                 scope.Absent == null && !scope.Halted && CurrentOf() == null)
                            longer = (first, inputs) =>
                            {
                                try
                                {
                                    var seconds = Math.Clamp(20 * first.Seconds, 0.05, 0.5);
                                    return Takes.Record(scope, command, inputs, new Dictionary<string, string>(), string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{seconds:0.###}s"), null, null, seen: first);
                                }
                                catch (ScopeException e)
                                {
                                    Console.WriteLine("( no longer record: " + e.Message + " )");
                                    return null;
                                }
                            };
                        if (length != null)
                        {
                            if (kv.ContainsKey("file") || recording != null || moment != null)
                                throw new ScopeException($"{typed}: take records anew, it does not go with file= or rec=", $"{typed} ch1 take");
                            var (grounds, stuck, waited, named) = (Take("grounds"), Take("stuck")?.ToLowerInvariant(), Number("wait", 's'), Take("name"));
                            var (taken, told) = Takes.Record(scope, command, words, kv, length, waited, named, grounds, stuck);
                            Console.WriteLine(told);
                            source = () => taken;
                        }
                        // the file of a capture does not say that the ends of an input are a window: for id a cut signal of
                        // this instrument is cut when read back too ( Raw: null for another instrument's file )
                        if (command == "identify" && scope.Absent == null && scope.Profile.Ranges)
                        {
                            var read = source;
                            source = () =>
                            {
                                var held = read();
                                if (held.Raw != null)
                                    held.Channels = [.. held.Channels.Select(x => x with { Ranged = true })];
                                return held;
                            };
                        }
                        var (report, on) = Analysis.Run(command, words, conditions, Take, source, longer);
                        Console.WriteLine(report);
                        if (on != null)
                            Wanted.Value?.Places.AddRange(report.Places);
                        if ((mark || say != null) && on != null)
                            Console.WriteLine(report.Places.Count == 0 ? "mark: nothing to show" :
                                scope.ShowPlaces(report.Places, say ?? $"{typed}: {report.Places[0].Text}", on) ?? "mark: this instrument or this link cannot show places on a screen");
                        if (kv.Count > 0)
                            Console.WriteLine("warning: not understood, ignored: " + string.Join(' ', kv.Select(p => $"{p.Key}={p.Value}")));
                        return report.Problems > 0 || report.Unjudged > 0 ? 2 : 0;
                    }
                    if (Codes.Same(command).Any(name => scope.Command(name, words, kv))) // mem and memory are one
                        break;
                    if (command != "single")
                        throw new ScopeException($"{(args.Length > 0 ? args[0] : typed)} ( {command} ): not a command of this instrument",
                            Discover.Instead(command) ?? "h lists what it takes, h <code> tells one");
                    // one shot of an instrument that needs nothing of its own for it: a capture with trig=single
                    var within = Number("wait", 's') ?? 10;
                    var shot = Take("name");
                    if (words.Count > 0 || kv.Count > 0)
                        throw new ScopeException($"{typed} [wait=10] [name=x]", "see h");
                    var one = scope.Capture(new Setup { Trigger = "single" }, within);
                    if (shot != null)
                        scope.Save(shot, one);
                    Console.WriteLine(one);
                    break;
            }
            // what a command of the core did not take is a spelling mistake, say so
            if (kv.Count > 0 && command is "info" or "state" or "auto" or "cap" or "record" or "wave" or "meas" or "spec" or "uart" or "i2c" or "spi" or "la" or "math" or "sweep" or "files" or "cmp" or "cursor" or "xy" or "picture" or "save" or "load")
                Console.WriteLine("warning: not understood, ignored: " + string.Join(' ', kv.Select(p => $"{p.Key}={p.Value}")));
            return 0;
        }
        catch (CancelledException)
        {
            Console.WriteLine("cancelled");
            if (settings != null)
                SetBack(scope!, settings);
            return 1;
        }
        catch (ScopeException e)
        {
            // where the hint is only "see h": what to send, from the help of this very command
            var see = command.Length == 0 ? null : new[] { "see h", "see h " + Codes.Of(command) }.FirstOrDefault(s => e.Message.EndsWith("-> " + s, StringComparison.Ordinal));
            Console.WriteLine("error: " + (see != null ? e.Message[..^see.Length] + Usage(command, scope) : e.Message));
            // all or nothing: what a refused command had set before it failed goes back
            if (!e.KeepsSettings && settings != null)
                SetBack(scope!, settings);
            return 1;
        }
        catch (Exception e)
        {
            // one line for a model too: the whole trace with the variable SCOPE_TRACE
            Console.WriteLine("error: " + (Environment.GetEnvironmentVariable("SCOPE_TRACE") != null ? e.ToString() : $"{e.GetType().Name}: {e.Message}"));
            return 1;
        }
        finally
        {
            using var whole = Busy.Keep();
            if (command is "look" or "auto" or "cap" or "single" && scope is { Absent: null, Last: { } took } && !ReferenceEquals(took, had) &&
                Advice.Of(scope, took) is { } advice)
                Console.WriteLine(advice);
            var asked = DateTime.UtcNow.Ticks;
            var after = settings != null // also after a command that failed part way
                ? Undo.Record(scope!, string.Join(' ', args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)), settings, scope!.Mine)
                : null;
            // what another set while the command ran stays, and is told: the next command would take it for known
            if (after != null && scope!.Mine is { } own && Undo.Theirs(scope, own, settings!, after, began) is { Count: > 0 } theirs)
                Console.WriteLine($"NOTE: changed on the instrument while this command ran, {scope.Whose} ( left so ): " + string.Join("; ", theirs.Select(scope.Readable)));
            if (scope != null)
                scope.Mine = null;
            if (keeps && scope is { Absent: null })
            {
                if ((after ?? Undo.Before(scope!)) is { } now)
                    Others.Keep(scope!, now, asked);
                else
                    Others.Forget(scope!);
            }
            scope?.Dispose();
        }
    }
}
