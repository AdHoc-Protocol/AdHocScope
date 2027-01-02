// One program, adhocscope; its first words choose what it does:
// Words that are commands are codes of one or two letters ( ../csharp/Codes.cs ); a name is answered with its code.
//   adhocscope gw [ai]                 the gateway between the instrument and the viewers, with the recorder ( and the
//                                      AI access in the same process if asked ); it always answers MCP at /m ( Mcp.cs ),
//                                      and with page= it is also announced in the local network, unless lan=off
//   adhocscope ai                      the AI access as a long-running viewer: a command a line from the input
//   adhocscope mc                      MCP over the standard input, for a chat program that starts a program ( McpStdio.cs )
//   adhocscope <code> ...              one command of the AI access ( or about a data file ); h tells them all
// `rc <seconds>` is a command ( record the stream ).

using System.Text;
using AdHocScope;
using AdHocScope.Files;

var alone = args.Length == 0 && StartedAlone();
try
{
    var words = args.ToList();
    if (alone)
    {
        words = ["gw"];
        if (Page0() is var (page, home))
        {
            Environment.CurrentDirectory = home; // where the recordings go
            words.Add("page=" + page);
        }
    }

    var first = words.Count > 0 ? words[0].ToLowerInvariant() : "h";
    if (first == "mc")
        return McpStdio.Run(words[1..]);
    if (first is "gw" or "ai" || first == "rc" && words.Skip(1).All(w => w.Contains('=') || Role(w) || w is "gateway" or "record"))
        return Roles(words);

    using var holder = new Holder(Take(words, "gateway"), held: false);
    var done = One(holder, words);
    Bench(words, holder.Gateway);
    // an address the command did not name is told where it was used
    if ((holder.Joined || words.Count > 0 && Jobs.Is(words[0])) && Instrument.ByUse(holder.Gateway) is { } used)
        Console.WriteLine($"( gateway {used}: kept by us )");
    return done;
}
catch (ScopeException e)
{
    Console.WriteLine("error: " + e.Message);
    if (alone) // the window goes with the program
    {
        Console.WriteLine("press a key to close");
        Console.ReadKey(true);
    }
    return 1;
}

// what the person at the bench of a repair job has sent and no AI has read ( Jobs.Notice ), a line under every reply of
// the command line; l and h guide tell the job too. The gateway has the job: here, or asked
static void Bench(IReadOnlyList<string> words, string? gateway)
{
    var brief = Jobs.Begins(words);
    var port = words.FirstOrDefault(w => w.StartsWith("port=", StringComparison.OrdinalIgnoreCase))?[5..];
    var lines = Jobs.Hosted ? Jobs.Waiting(brief) : JobWeb.Waiting(Instrument.Address(port ?? gateway), brief);
    if (lines.Length > 0)
        Console.WriteLine(lines);
}

// the first lines of a script, with the paths of this computer: the package of the runtime is beside the sources, so a
// script anywhere needs to be told ( api prints them )
static string ScriptHead()
{
    string? Built(string key) => System.Reflection.Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .Cast<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
    static bool Holds(DirectoryInfo at) => File.Exists(Path.Combine(at.FullName, "common", "tool", "AdHocScope.csproj"));
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root != null && !Holds(root))
        root = root.Parent;
    // a program copied or built elsewhere: the repository it was built from
    if (root == null && Built("SourceDir") is { } source && new DirectoryInfo(source).Parent?.Parent is { } from && Holds(from))
        root = from;
    if (root == null)
        return AdHocScope.Tool.ScriptHead;
    var at = root.FullName.Replace('\\', '/').TrimEnd('/');
    var head = $"#:project {at}/common/tool/AdHocScope.csproj\n" +
               "// the package of the runtime's native library ( AdHoc.Crypto ) is not on nuget.org: the next line tells a script outside\n" +
               "// the repository where it is ( a project of its own: a nuget.config beside it with that folder as a source,\n" +
               $"// <packageSources><add key=\"adhoc-crypto\" value=\"{at}/common/csharp/obj/adhoc-crypto\" /></packageSources> )\n" +
               $"#:property RestoreAdditionalProjectSources={at}/common/csharp/obj/adhoc-crypto";
    // a build with the code of the protocol from another place: the script's build must be told the same
    var code = Built("AdHocCode");
    if (code != null && !Path.GetFullPath(code).Equals(Path.GetFullPath($"{at}/common/protocol/AdHocScope/InCS/Viewer/"), StringComparison.OrdinalIgnoreCase))
        head += $"\n// set the environment variable AdHocCode={code.Replace('\\', '/')} before dotnet run";
    return head;
}

// the window was opened for this program alone: it was started by a double click, not typed in a terminal
static bool StartedAlone()
{
    if (!OperatingSystem.IsWindows() || Console.IsInputRedirected)
        return false;
    var list = new uint[2];
    return GetConsoleProcessList(list, 2) == 1;
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetConsoleProcessList(uint[] processes, uint count);
}

// the page of the viewer and the folder that goes with it: beside the program, as a release has it, or that of the
// repository the program was built in ( then the recordings go to the repository, not beside the program )
static (string Page, string Home)? Page0()
{
    var beside = Path.Combine(AppContext.BaseDirectory, "AdHocScope.html");
    if (File.Exists(beside))
        return (beside, AppContext.BaseDirectory);
    for (var at = new DirectoryInfo(AppContext.BaseDirectory); at != null; at = at.Parent)
        if (Path.Combine(at.FullName, "viewer", "dist", "AdHocScope.html") is var page && File.Exists(page))
            return (page, at.FullName);
    return null;
}

static bool Role(string word) => word.ToLowerInvariant() is "gw" or "rc" or "ai";


static string? Take(List<string> words, string key)
{
    var at = words.FindIndex(w => w.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
    if (at < 0)
        return null;
    var value = words[at][(key.Length + 1)..];
    words.RemoveAt(at);
    return value;
}

// ----------------------------------------------------------------------------------------------- the long-running roles

static int Roles(List<string> words)
{
    var roles = words.Where(w => !w.Contains('=')).Select(w => w.ToLowerInvariant()).ToHashSet();
    if (roles.FirstOrDefault(r => !Role(r)) is { } unknown)
    {
        Codes.Typed([unknown]); // a name typed for a role is answered with its code
        throw new ScopeException($"not a role: {unknown}", "adhocscope gw [ai]");
    }
    bool gateway = roles.Contains("gw"), ai = roles.Contains("ai");
    if (roles.Contains("rc") && !gateway) // the recorder is a part of the gateway
        throw new ScopeException("the gateway records by itself: there is no recorder to start beside it", "adhocscope gw");

    var at = Take(words, "gateway");
    string? key = null;
    var numbered = Take(words, "port");
    var port = Number(numbered, GatewayPipe.Port, "port");
    var asked = Take(words, "records");
    var records = asked == null ? 0 : Number(asked, 0, "records"); // 0: the port behind the gateway's
    var device = Take(words, "device");
    var secret = Take(words, "key");            // the key file of an instrument whose LAN link is encrypted
    var page = Take(words, "page");
    var local = Take(words, "lan")?.ToLowerInvariant(); // lan=off: the local network neither sees nor reaches the gateway
    if (local is not (null or "on" or "off"))
        throw new ScopeException($"bad value lan={local}", "lan=on or lan=off");
    if (words.FirstOrDefault(w => w.Contains('=')) is { } rest)
        throw new ScopeException($"unknown option {rest}", "port= device= key= page= lan= records= gateway=");
    if (gateway && at != null)
        throw new ScopeException("gateway= names a gateway that runs elsewhere, but this process is the gateway", "drop gateway=, or give port=");
    if (!gateway && (device != null || page != null || secret != null || local != null))
        throw new ScopeException("device=, key=, page= and lan= are the gateway's", "adhocscope gw device=...");

    if (gateway)
    {
        Stamped.Install(); // the console of a gateway is its log
        if (numbered == null)
            port = Chooser.FreePort(port); // a second gateway of this computer
        // the key is of the instrument device= names, not of one chosen later
        var chooser = new Chooser(port, named => Cable(named, named == device?.Trim() ? secret : null));
        var source = chooser.First(device);
        if (page != null && !File.Exists(page))
            throw new ScopeException($"no page {page}");
        key = Gateway.Key();
        var access = new Access(); // the server for outside: switched, and its secret set, in the web page
        var mcp = Chat($"127.0.0.1:{port}", port, out var runner);
        Jobs.Hosted = true; // a repair job lives here: its commands run in this process ( common/csharp/Job.cs )
        Jobs.Page = $"http://127.0.0.1:{port}/j";
        // with the key of an encrypted instrument nobody else is let in: the gateway would hand the link on in the clear
        var bridge = new Gateway(source, page == null ? null : Path.GetFullPath(page), access, mcp) { Runner = runner, Open = local != "off" && secret == null };
        bridge.Start(port, key);
        Console.WriteLine($"gateway: ws://127.0.0.1:{port}/i and /v" + (page != null ? $", the page at http://127.0.0.1:{port}/" : "") + $"; the instrument: {source?.Where ?? "none is chosen"}");
        Console.WriteLine($"gateway: a page opened from a file connects to 127.0.0.1:{port}/{key}");
        Console.WriteLine($"gateway: what there is to do with it: http://127.0.0.1:{port}/h");
        Console.WriteLine($"gateway: a repair job with photos, the page of the person: {Jobs.Page}");
        Console.WriteLine($"gateway: MCP, for a chat that runs no code: http://127.0.0.1:{port}/m on this computer; " +
                          "from outside it is switched on in the web page: the AI key");
        at = $"127.0.0.1:{port}";
        // the console takes the keys, unless the commands of `ai` are read from it or there is none
        chooser.Run(bridge, keys: !ai && !Console.IsInputRedirected && !Console.IsOutputRedirected);
    }
    at = Instrument.Address(at);
    if (gateway)
        StartRecorder();
    if (ai && Lines(at))
        return 0; // told to exit: the whole process
    if (gateway) // the input ended or there was none: the gateway goes on
        Thread.Sleep(Timeout.Infinite);
    return 0;

    // a second gateway of this computer finds the usual port taken and takes another one: the page learns it from the
    // recorder itself
    void StartRecorder()
    {
        for (var attempt = 0; ; attempt++)
            try
            {
                new Recorder(at!, records != 0 ? records : port + 1 + attempt * 100, key).Start();
                return;
            }
            catch (ScopeException e) when (records == 0 && attempt < 3)
            {
                Console.WriteLine("recorder: " + e.Message);
            }
    }

    static int Number(string? text, int otherwise, string key) => text == null ? otherwise :
        int.TryParse(text, out var n) && n is > 0 and < 65536 ? n : throw new ScopeException($"bad value {key}={text}", "a port, 1..65535");
}

/// <summary>The way to the instrument that device= names.</summary>
static Source Cable(string device, string? keyFile = null)
{
    if (keyFile != null)
    {
        // read now, so that a wrong path is told at once and not once a second by the thread of the cable
        var keys = NoiseKeys.Load(keyFile);
        var split = device.LastIndexOf(':');
        if (split <= 1 || !int.TryParse(device.AsSpan(split + 1), out var number) || device.StartsWith("zt703s:", StringComparison.OrdinalIgnoreCase) || device.StartsWith("tc3:", StringComparison.OrdinalIgnoreCase))
            throw new ScopeException("key= is for the encrypted LAN link of the VDS3102", "device=host:port key=FILE");
        var name = device[..split];
        return new(device, () => new NoisePipe(new TcpPipe(name, number), keys), $"{device}, encrypted", null, false);
    }
    // an instrument with a USB interface of its own: its name, and :<serial number> where several are connected
    var mark = device.IndexOf(':');
    var name0 = mark > 0 ? device[..mark] : device;
    var number0 = mark > 0 ? device[(mark + 1)..] : null;
    foreach (var (name, label, id) in Chooser.Usb)
        if (name0.Equals(name, StringComparison.OrdinalIgnoreCase) && !(int.TryParse(number0, out var asPort) && asPort < 65536))
            return new(device, () => new UsbPipe(id, number0), $"the {label} on USB" + (number0 == null ? "" : $" ( {number0} )"), null, true);
    if (device.StartsWith("zt703s:", StringComparison.OrdinalIgnoreCase) && device.Length > 7)
    {
        var at = device[7..];
        var split = at.LastIndexOf(':');
        if (split > 0 && int.TryParse(at[(split + 1)..], out var number))
        {
            var name = at[..split];
            return new(device, () => Gateway.Zt703s(new TcpPipe(name, number)), "the ZT703S at " + at, null, false);
        }
        return new(device, () => Gateway.Zt703s(SerialPipe.Open(at)), "the ZT703S on " + at, null, true);
    }
    if (device.StartsWith("tc3:", StringComparison.OrdinalIgnoreCase) && device.Length > 4)
    {
        var serial = device[4..];
        return new(device, () => Gateway.Tc3(SerialPipe.Open(serial)), "the DSO-TC3 on " + serial, null, true);
    }
    if (device.StartsWith("/dev/", StringComparison.Ordinal) ||
        device.StartsWith("COM", StringComparison.OrdinalIgnoreCase) && int.TryParse(device.AsSpan(3), out _))
        return new(device, () => SerialPipe.Open(device), device, null, true);
    var speed = device.LastIndexOf('@');
    if (speed > 0 && int.TryParse(device.AsSpan(speed + 1), out var baud) && baud > 0)
    {
        var serial = device[..speed];
        return new(device, () => SerialPipe.Open(serial, baud), $"{serial} at {baud} baud", null, true);
    }
    var colon = device.LastIndexOf(':');
    if (colon > 0 && int.TryParse(device.AsSpan(colon + 1), out var port))
    {
        var host = device[..colon];
        Func<IBytePipe> tcp = () => new TcpPipe(host, port);
        return new(device, tcp, device, tcp, false);
    }
    throw new ScopeException($"unknown device {device}", "device=g431, g474, f103 or vds3102 ( USB; :<serial number> where several are connected ), a serial port name ( COM5, or COM4@921600 for a speed other than 115200 ), tc3:<serial port>, zt703s:<serial port or host:port>, or host:port");
}

// ----------------------------------------------------------------------------------------------- the AI access

/// <summary>The MCP server of the gateway runs its commands here, as `ai` does: one instrument held for all of them.</summary>
static Mcp Chat(string gateway, int port, out Func<List<string>, int> page)
{
    var holder = new Holder(gateway, held: true);
    // the web page runs its commands on the same instrument; it takes no note of what has changed: the AI is told then
    page = words => One(holder, words);
    return new Mcp(port,
        line =>
        {
            var words = Split(line);
            if (words.Count == 0)
                return 0;
            if (words[0].ToLowerInvariant() is "q" or "gw" or "ai" or "us" or "mc")
            {
                Console.WriteLine($"error: {words[0]} is not a command here: the gateway runs and goes on running");
                return 1;
            }
            // another address would take these commands to another program than this gateway
            if (words.Any(w => w.StartsWith("gateway=", StringComparison.OrdinalIgnoreCase) || w.StartsWith("port=", StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine("error: gateway= and port= are not taken here: the commands go to the instrument of this gateway");
                return 1;
            }
            try
            {
                return Told(holder, words);
            }
            catch (ScopeException e)
            {
                Console.WriteLine("error: " + e.Message);
                return 1;
            }
        },
        () => holder.Get(null),
        () => holder.Seen);
}

/// <summary>Commands, one a line, from the input. Every answer ends with a line [code]: 0 - done, 1 - failed, 2 - a
/// check found a difference. The process stays among the viewers, so `shown` gives what was shown meanwhile.</summary>
static bool Lines(string gateway)
{
    Stamped.Plain.Value = true; // the answers, in the console of a gateway too
    using var holder = new Holder(gateway, held: true);
    // joined at once, so that what a person shows from now on is kept
    lock (Printed.Turn) // the commands of this input and of MCP go one at a time
        if (holder.Get(null).Absent is { } none)
            Console.WriteLine("error: " + none.Message);
    Console.WriteLine("ai: a command a line, by its code: h; fn; h <word>; q");
    var told = false;
    while (Console.ReadLine() is { } line)
    {
        var words = Split(line);
        if (words.Count == 0)
            continue;
        if (words[0].ToLowerInvariant() is "q")
        {
            told = true;
            break;
        }
        Take(words, "gateway");
        var code = 1;
        try
        {
            lock (Printed.Turn)
                code = Told(holder, words);
        }
        catch (ScopeException e)
        {
            Console.WriteLine("error: " + e.Message);
        }
        Bench(words, gateway);
        Console.WriteLine($"[{code}]");
        Console.Out.Flush();
    }
    return told;
}

/// <summary>One command of a process that stays among the viewers: told first what others have changed on the instrument
/// since its last command, so that it does not act on a picture that is gone.</summary>
static int Told(Holder holder, List<string> words)
{
    // the commands that ask nothing of the instrument
    if (words.Count > 0 && (words[0].ToLowerInvariant() is "h" or "-h" or "--help" or "fn" or "ap" or "wh" or "im" || Jobs.Is(words[0])))
        return One(holder, words);
    var name = words.Count > 0 ? Codes.Name(words[0]) ?? "" : "";
    if (holder.Since(Others.ReadsLast(name, key => words.Any(w => w.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)))) is { } changed)
        Console.WriteLine(changed);
    try
    {
        return One(holder, words);
    }
    finally
    {
        holder.Mark();
    }
}

/// <summary>The words of a line; "quoted words" are one.</summary>
static List<string> Split(string line)
{
    var words = new List<string>();
    var word = new StringBuilder();
    var (quoted, any) = (false, false);
    foreach (var c in line)
        if (c == '"')
            (quoted, any) = (!quoted, true);
        else if (char.IsWhiteSpace(c) && !quoted)
        {
            if (any)
                words.Add(word.ToString());
            word.Clear();
            any = false;
        }
        else
        {
            word.Append(c);
            any = true;
        }
    if (any)
        words.Add(word.ToString());
    return words;
}

/// <summary>One command: what is particular to this board is taken here, the rest is the common tool's.</summary>
// jr TP1 ch1 [words]: what the point showed is what was measured on the last capture of ch1, written by the program; the
// dot goes where the ch1 mark was put ( on= says another place )
static List<string> Measured(List<string> words)
{
    if (words.Count < 3 || words[1].Equals("off", StringComparison.OrdinalIgnoreCase) ||
        !System.Text.RegularExpressions.Regex.IsMatch(words[2], @"^(ch[1-9]|d1?\d)([-/+*][a-z0-9:.\-+*/]+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        return words;
    var source = words[2].ToLowerInvariant();
    var path = Scope.PathOf("last");
    if (!File.Exists(path))
        throw new ScopeException($"jr: no capture to measure {source} on", "take one first: c, or give the value in words");
    if (Jobs.MovedSince(File.GetLastWriteTimeUtc(path)))
        throw new ScopeException($"jr: the last capture is from before their done, {source} may have been elsewhere then", $"c first, then jr {words[1]} {source}");
    Capture c;
    using (var file = File.OpenRead(path))
        c = CommonFile.Parse(file).ToCapture();
    var m = c.Measure(source);
    var told = $"{Units.Volts(m.Mean)} mean, {Units.Volts(m.Min)}..{Units.Volts(m.Max)}, {Units.Volts(m.Pp)}pp" +
               (m.Freq is { } f ? $", {Units.Si(f, "Hz", 4)}" : "") + $" ( {source}, {File.GetLastWriteTime(path):HH:mm:ss} )";
    var rest = words.Skip(3).ToList();
    var on = rest.Any(w => w.StartsWith("on=", StringComparison.OrdinalIgnoreCase)) || source.Length != 3 || source[0] != 'c' ? [] : new[] { $"on={source}?" };
    var text = rest.Where(w => !w.StartsWith("v=", StringComparison.OrdinalIgnoreCase) && !w.StartsWith("on=", StringComparison.OrdinalIgnoreCase)).ToList();
    return [words[0], words[1], text.Count > 0 ? $"{told}; {string.Join(' ', text)}" : told, .. rest.Except(text), .. on];
}

static int One(Holder holder, List<string> words)
{
    var command = words.Count > 0 ? words[0].ToLowerInvariant() : "h";
    // a repair job is the gateway's: here if this process is the gateway, else asked of it
    if (Jobs.Is(command))
    {
        if (command == "jr")
            words = Measured(words);
        if (!Jobs.Hosted)
            return JobWeb.Remote(Instrument.Address(holder.Gateway), words);
        var (code, text) = Jobs.Run([.. words]);
        Console.WriteLine(text);
        return code;
    }
    // what other command lines of this folder do now, or cancel them ( MCP: wj of its own )
    if (command == "wj")
    {
        if (words.Count > 2 || words.Count == 2 && !words[1].Equals("cancel", StringComparison.OrdinalIgnoreCase))
            throw new ScopeException("wj [cancel]", "what runs here longer than 3 s, or cancel it");
        Console.WriteLine(Busy.Others(words.Count == 2));
        return 0;
    }
    if (command == "us")
    {
        if (Jobs.Hosted)
            throw new ScopeException("us: not a command here", "the gateway runs the commands of its own instrument");
        Console.WriteLine(Instrument.Use(words));
        return 0;
    }
    // the two commands about data files and instruments need none connected
    if (command is "wh" or "im")
    {
        var argument = words.Count > 1 ? words[1] : null;
        if (argument != null && argument.StartsWith("file=", StringComparison.OrdinalIgnoreCase))
            argument = argument[5..];
        if (command == "wh" && argument != null) // a kept capture by the name ld takes, a file of the folder by its own
            argument = Scope.Found(argument, any: true) ?? Scope.Found(argument + ".adh") ?? argument;
        if (command == "im")
            Console.WriteLine(Instrument.List(argument));
        else
            Instrument.What(argument ?? throw new ScopeException("wh: give the file"));
        return 0;
    }
    // a board that waits in its boot loader is no instrument at the gateway: board= says which it is
    if (command == "fw" && words.Any(w => w.StartsWith("board=", StringComparison.OrdinalIgnoreCase)))
    {
        using var run = Busy.Current == null ? Busy.Command("fw", byFile: true) : null;
        using var status = run != null ? Busy.Shown(Console.Error) : null;
        using var writing = Busy.Step("fw: writing the firmware");
        return Dfu.Run(words);
    }
    // words of some instruments that the common tool does not know: gen= of the STM32G4 boards, bits= of them and the STM32F103
    var sine = command == "sw" ? Take(words, "gen") : null;
    var bits = command == "rc" ? Take(words, "bits") : null;
    Tool.ScriptHead = ScriptHead();
    return Tool.Run([.. words], port =>
    {
        var scope = holder.Get(port);
        int? Bits() => bits == null ? null : bits is "8" or "12" ? int.Parse(bits) : throw new ScopeException($"bad value bits={bits}", "bits=8|12");
        switch (scope)
        {
            case Stm32G4 g4:
                g4.SineSweep = sine is null or "sine" || (sine == "square" ? false : throw new ScopeException($"bad value gen={sine}",
                    $"gen=sine ( {g4.Profile.Generators[1].Pin} ) or gen=square ( {g4.Profile.Generators[0].Pin} )"));
                g4.StreamBits = Bits();
                break;
            case Dso150 dso150:
                dso150.StreamBits = Bits();
                if (sine != null)
                    Console.WriteLine("warning: not understood, ignored: gen= ( the generator of this instrument is a square wave )");
                break;
            case Stm32F103 f103:
                f103.StreamBits = Bits();
                if (sine != null)
                    Console.WriteLine("warning: not understood, ignored: gen= ( the generator of this instrument is a square wave )");
                break;
            default:
                if (scope.Absent == null && (sine ?? bits) != null)
                    Console.WriteLine($"warning: not understood, ignored: {(sine != null ? "gen=" : "bits=")} ( not of this instrument )");
                break;
        }
        return scope;
    });
}

/// <summary>The instrument of the gateway as long as a process runs: opened at the first command that asks for it, anew
/// after its link was lost - it may be another instrument then.</summary>
sealed class Holder(string? gateway, bool held) : IDisposable
{
    Gated? current;

    /// <summary>A command of this process has reached the instrument.</summary>
    public bool Joined => current != null;

    /// <summary>The gateway the command line named ( gateway= ); null: the usual one.</summary>
    public string? Gateway => gateway;

    IReadOnlyList<string>? marked; // the settings as the last command left them
    long markedAt; // when they were asked

    /// <summary>What another viewer, or the person at the instrument, has changed since the last command; null: nothing,
    /// or nothing to tell it by.</summary>
    public string? Since(bool readsLast) => marked is not { } was || Settings() is not { } now ? null : Others.Note(was, now, readsLast, current is null ? null : current.Itself, current is null ? null : current.Readable,
        ours: current is null ? null : Ours.Since(current, markedAt));

    /// <summary>A command is done: what stands now is what it knows.</summary>
    public void Mark() => (markedAt, marked) = (DateTime.UtcNow.Ticks, Settings());

    IReadOnlyList<string>? Settings()
    {
        try
        {
            return current is { Lost: false } there ? there.Snapshot() : null;
        }
        catch (ScopeException) // the link went: the next command says so
        {
            return null;
        }
    }

    /// <summary>What is known of the instrument that is joined; nothing where none is.</summary>
    public Discover.Context Seen => current is { Lost: false } there ? Discover.Context.Of(there) : new();

    public Scope Get(string? port)
    {
        if (current != null && (current.Lost || port != null))
            Drop();
        if (current == null)
            try
            {
                current = Instrument.Open(port ?? gateway);
                current.Held = held;
                if (held)
                    current.Listen();
            }
            catch (ScopeException e)
            {
                return new NoInstrument(e);
            }
        return current;
    }

    void Drop()
    {
        if (current == null)
            return;
        current.Held = false;
        current.Dispose();
        current = null;
    }

    public void Dispose() => Drop();
}
