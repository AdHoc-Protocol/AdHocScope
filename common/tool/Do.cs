// What the web page asks of the program: any command of it, run here, and big files looked at here. The page only shows
// the answers ( viewer/core/compute.ts, viewer/page/program.ts ); what counts over a signal is done by the program.
//
//   GET  /d                       the commands the page has a form for, as lines of tab separated words
//   POST /d                       a command: the first line says on what - "file <name>" ( a data file given to /b, or
//                                 kept here ), "rec <name>" ( a recording ) or "instrument" - then a word a line
//   POST /b/<name>?at=<offset>    a piece of a data file, into captures/view/<name>; at=0 begins it anew
//   GET  /b/<name>                a file of the folder of the captures
//   GET  /b/<name>?columns=&from=&to=   a window of a data file, to draw ( RecordIndex.View )
//   GET  /b/<name>?part=1&from=&to=     that window as a data file of its own

using System.Globalization;
using System.Text;
using AdHocScope;

namespace AdHocScope.Files;

internal static class Do
{
    const long Most = 2L << 30; // of one uploaded file
    static readonly CultureInfo C = CultureInfo.InvariantCulture;

    // ------------------------------------------------------------------------------------------- the commands with a form

    // group | code | title | arguments: "@" a source taken by its place, "key@" by its key, "key=a,b" one of these,
    // "key" a free word; "key:initial" says what stands when nothing is said
    static readonly (string Group, string Code, string Title, string Arguments)[] Forms =
    [
        ("Measure", "m", "Measurements", "@"),
        ("Measure", "lv", "Voltage levels", "@ least:2"),
        ("Measure", "cu", "Cursors", "t1 t2"),
        ("Measure", "wv", "Waveform as text", "@ from to"),
        ("Measure", "pc", "Picture", "@ @"),
        ("Measure", "xy", "XY", "@ @"),
        ("Measure", "f", "Spectrum", "@"),
        ("Measure", "tf", "Spectrum over time", "@ from to"),
        ("Signal", "id", "What is on the line", "@"),
        ("Signal", "st", "Edges and what follows them", "@ band:2"),
        ("Signal", "ra", "Supply rail", "@ nominal tol:5 thr"),
        ("Signal", "ji", "Periods and jitter", "@"),
        ("Signal", "qa", "Purity of a sine", "@"),
        ("Signal", "ey", "Eye of a serial line", "@ baud"),
        ("Signal", "tm", "Delays between two", "@ @ edges=rise,fall|fall,rise|rise,rise|fall,fall|any,any"),
        ("Signal", "ph", "Phase and gain", "@ @"),
        ("Signal", "dy", "Time shift of two signals", "@ @"),
        ("Signal", "pu", "Pulse widths", "@ level"),
        ("Search", "ck", "Check the signal", "ck=ua,i2,sp,ca src@ baud fmt scl@ sda@ clk@ mosi@ miso@ cs@ mode=0,1,2,3 bitrate"),
        ("Search", "fd", "Find events", "@ cond limit:10 level"),
        ("Search", "gl", "Glitches", "@ thr limit:10"),
        ("Search", "od", "Unlike cycles", "@ limit:5"),
        ("Search", "lk", "Places alike", "@ from to min:0.85 limit:10"),
        ("Search", "vf", "Verify by rules", "file"),
        ("Search", "cm", "Compare with a reference", "ref other src@ tol"),
        ("Math", "mx", "Math channels and filters", "expr expr2 rate from to save"),
        ("Math", "pf", "Power", "v@ i@ shunt scale"),
        ("Buses", "de", "Which bus is this", "@ @"),
        ("Buses", "ua", "UART", "@ baud fmt inv=on hex=on"),
        ("Buses", "i2", "I2C", "scl@ sda@ limit"),
        ("Buses", "sp", "SPI", "clk@ mosi@ miso@ cs@ mode=0,1,2,3 lsb=on"),
        ("Buses", "ca", "CAN", "@ bitrate dbitrate id dbc list grep since until errors=on"),
        ("Buses", "ln", "LIN", "@ id list grep errors=on"),
        ("Buses", "kl", "K-line", "@ baud list"),
        ("Buses", "j8", "J1850", "@ mode=vpw,pwm list"),
        ("Buses", "sj", "SENT", "@ tick list"),
        ("Buses", "ob", "OBD", "@ bus=can,kl,j8,ln id list grep"),
        ("Buses", "pm", "SMBus", "scl@ sda@ chip=sbs,charger,pmbus,raw list"),
        ("Buses", "pd", "USB PD", "@"),
        ("Buses", "hd", "HDMI CEC", "@"),
        ("Buses", "fx", "FlexRay", "@"),
        ("Buses", "p5", "PSI5", "@"),
        ("Buses", "du", "PWM", "@"),
        ("Buses", "mb", "Modbus", "@"),
        ("Buses", "dx", "DMX", "@"),
        ("Buses", "nm", "NMEA", "@"),
        ("Buses", "ow", "1-Wire", "@"),
        ("Buses", "et", "Ethernet", "@"),
        ("Buses", "sd", "SWD", "clk@ dio@"),
        ("Buses", "md", "MDIO", "mdc@ mdio@"),
        ("Buses", "is", "I2S", "clk@ ws@ data@"),
        ("Buses", "sb", "SBUS", "@"),
        ("Buses", "cf", "CRSF", "@"),
        ("Buses", "ds", "DShot", "@"),
        ("Buses", "sv", "Servo", "@"),
        ("Buses", "ws", "WS2812", "@"),
        ("Buses", "ir", "Infrared remote", "@"),
        ("Buses", "r5", "RC5", "@"),
        ("Buses", "dh", "DHT", "@"),
        ("Buses", "wg", "Wiegand", "d0@ d1@"),
        ("Buses", "ps", "PS/2", "clk@ data@"),
        ("Buses", "mi", "MIDI", "@"),
        ("Buses", "jg", "JTAG", "tck@ tms@ tdi@ tdo@"),
        ("Buses", "ub", "USB packets", "dp@ dm@"),
        ("Buses", "pl", "Parallel bus", "clk@"),
        ("Buses", "bi", "Bits of a line", "@ code=nrz,nrzi,man,man-thomas,diffman,pwm baud lsb=on level limit:20"),
        ("Buses", "cc", "Which check sum", "@ baud fmt"),
        ("Buses", "la", "Logic lines", ""),
        ("Car", "vk", "Crankshaft sensor", "@ teeth edge=rise,fall"),
        ("Car", "vc", "Camshaft to crankshaft", "crank@ cam@ expect ref tol:3"),
        ("Car", "vj", "Injector", "@ limit:8"),
        ("Car", "vi", "Ignition", "@ limit:8"),
        ("Car", "vp", "Actuator", "@ side=low,high limit:8"),
        ("Car", "va", "Alternator ripple", "@"),
        ("Car", "vb", "Battery and starter", "@ cyls:4 sync@ order current=on"),
        ("Car", "vs", "Sensor", "@ thr min max limit:10"),
        ("Car", "vo", "Lambda probe", "@"),
        ("Recordings", "hi", "What a recording holds", ""),
        ("Recordings", "tr", "Trend over a recording", "@ since until step join what=mean,freq,period,duty,high,low expect"),
        ("Recordings", "pa", "Packets of a recording", "ua@=ua,i2,sp,ca,ln,kl,j8,sj,ow,ir,mb,nm,dx,sv,pm,pd"),
    ];

    /// <summary>GET /d: "cmd code name title description", "arg key kind initial values" after it, "group title" before.</summary>
    static string Catalog()
    {
        var text = new StringBuilder();
        var group = "";
        foreach (var (g, code, title, arguments) in Forms)
        {
            if (Codes.Name(code) is not { } name) continue;
            if (g != group)
                text.Append("group\t").Append(group = g).Append('\n');
            text.Append("cmd\t").Append(code).Append('\t').Append(name).Append('\t').Append(title).Append('\t')
                .Append(Discover.Line(name).Replace('\t', ' ').ReplaceLineEndings(" ")).Append('\n');
            foreach (var argument in arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var (head, values) = argument.IndexOf('=') is > 0 and var equals ? (argument[..equals], argument[(equals + 1)..]) : (argument, "");
                var (key, initial) = head.IndexOf(':') is > 0 and var colon ? (head[..colon], head[(colon + 1)..]) : (head, "");
                var kind = key == "@" ? "src" : key.EndsWith('@') ? "src" : values.Length > 0 ? "choice" : "text";
                if (key.StartsWith("expr", StringComparison.Ordinal) || key is "ref" or "other" or "file" or "cond" or "t1" or "t2")
                    text.Append("arg\t-\t").Append(kind).Append('\t').Append(key).Append('\t').Append(initial).Append('\t').Append(values).Append('\n');
                else if (code is "ck" or "pa" && key.TrimEnd('@') is "ck" or "ua")
                    text.Append("arg\t-\tchoice\tprotocol\t\t").Append(values).Append('\n');
                else
                    text.Append("arg\t").Append(key == "@" ? "-" : key.TrimEnd('@')).Append('\t').Append(kind).Append('\t')
                        .Append(key == "@" ? "source" : key.TrimEnd('@')).Append('\t').Append(initial).Append('\t').Append(values).Append('\n');
            }
        }
        return text.ToString();
    }

    // ------------------------------------------------------------------------------------------- running

    // these go over every capture of a recording: they take the whole file as a recording, the others as a capture
    static readonly string[] OverRecording = ["hi", "tr", "pa", "ck", "fd", "vf"];

    static string Run(string body, bool outside, Func<List<string>, int>? live)
    {
        var lines = body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        if (lines.Count < 2)
            throw new ScopeException("give what to run on, and the command");
        var (on, words) = (lines[0], lines.Skip(1).ToList());
        var code = words[0].ToLowerInvariant();
        if (code is "q" or "gw" or "ai" || words.Any(w => w.StartsWith("gateway=", StringComparison.OrdinalIgnoreCase) || w.StartsWith("port=", StringComparison.OrdinalIgnoreCase)))
            throw new ScopeException($"{(code is "q" or "gw" or "ai" ? words[0] : "gateway= and port=")}: not a command here", "the gateway runs and goes on running");

        var began = DateTime.UtcNow.AddMilliseconds(-20); // the files written from now on are of this command
        var found = new Tool.Found();
        Func<int> command;
        if (on == "instrument")
        {
            if (live == null)
                throw new ScopeException("there is no instrument here");
            command = () => live(words);
        }
        else
        {
            var space = on.IndexOf(' ');
            var (kind, name) = space > 0 ? (on[..space], on[(space + 1)..]) : (on, "");
            if (kind is not ("file" or "rec"))
                throw new ScopeException($"bad first line {on}", "file <name> | rec <name> | instrument");
            var path = Found(name) ?? throw new ScopeException($"no file {name}");
            words.RemoveAll(w => w.StartsWith("file=", StringComparison.OrdinalIgnoreCase) || w.StartsWith("rec=", StringComparison.OrdinalIgnoreCase));
            var whole = OverRecording.Contains(code) && !(code == "ck" && words.Count > 1 && !words[1].Contains('='));
            words.Add((whole || kind == "rec" ? "rec=" : "file=") + path);
            if (code == "mx" && !words.Any(w => w.StartsWith("save=", StringComparison.OrdinalIgnoreCase)))
                words.Add("save=viewer-math"); // without it the kept "last" of the person would be replaced
            command = () => Tool.Run([.. words], _ => new NoInstrument(new ScopeException("this runs on a file: the instrument is not asked")));
        }

        var (result, text) = Printed.Collect(() =>
        {
            Scope.Outside.Value = outside;
            Tool.Wanted.Value = found;
            return command();
        });

        var answer = new StringBuilder($"code {result}\n");
        foreach (var p in found.Places)
            answer.Append("place ").Append(p.From?.ToString("R", C)).Append('\t').Append(p.To?.ToString("R", C)).Append('\t')
                .Append(p.Low?.ToString("R", C)).Append('\t').Append(p.High?.ToString("R", C)).Append('\t').Append(p.Bad ? 1 : 0).Append('\t')
                .Append(p.Text?.Replace('\t', ' ').ReplaceLineEndings(" ")).Append('\n');
        if (found.Made != null)
            answer.Append("made ").Append(found.Made).Append(".adh\n");
        var root = Path.GetFullPath(Scope.Folder);
        foreach (var made in Mcp.Made(began))
        {
            var relative = Path.GetRelativePath(root, made).Replace('\\', '/');
            if (!relative.StartsWith("view/", StringComparison.Ordinal))
                answer.Append("file ").Append(relative).Append('\n');
        }
        return answer.Append('\n').Append(text.ReplaceLineEndings("\n")).ToString();
    }

    // ------------------------------------------------------------------------------------------- the files

    static readonly string[] Served = [".adh", ".csv", ".png", ".bmp", ".jpg", ".xlsx", ".pq", ".txt"];

    /// <summary>A file of the folder of the captures by its name in it, or of what was uploaded; null: none, or a name
    /// that leads out of the folder.</summary>
    static string? Found(string name)
    {
        var root = Path.GetFullPath(Scope.Folder) + Path.DirectorySeparatorChar;
        foreach (var candidate in new[] { name, name + ".adh", "view/" + name, "view/" + name + ".adh" })
        {
            var full = Path.GetFullPath(Path.Combine(root, candidate));
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full) && Served.Contains(Path.GetExtension(full).ToLowerInvariant()))
                return full;
        }
        return null;
    }

    static void Upload(string name, long at, byte[] bytes)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (name.Length > 120 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.StartsWith('.') || extension is not (".adh" or ".csv"))
            throw new ScopeException($"bad name {name}", "a plain name of a .adh or .csv file");
        var folder = Path.Combine(Scope.Folder, "view");
        Directory.CreateDirectory(folder);
        if (at == 0)
            Bounded(folder, name);
        using var file = new FileStream(Path.Combine(folder, name), at == 0 ? FileMode.Create : FileMode.Open, FileAccess.Write, FileShare.Read);
        if (at != file.Length || at + bytes.Length > Most)
            throw new ScopeException($"the piece at {at} does not follow the {file.Length} bytes that are here");
        file.Position = at;
        file.Write(bytes);
    }

    // captures/view holds copies of what a page shows - the originals are with the person - and every session of a page
    // adds some: only the newest stay. What anyone keeps under a name is not here.
    const int ViewFiles = 20;
    const long ViewBytes = 2L << 30;

    static void Bounded(string folder, string coming)
    {
        long bytes = 0;
        var files = 1; // the coming one
        foreach (var old in new DirectoryInfo(folder).GetFiles().Where(f => !f.Name.Equals(coming, StringComparison.OrdinalIgnoreCase))
                     .OrderByDescending(f => f.LastWriteTimeUtc))
        {
            bytes += old.Length;
            if (++files <= ViewFiles && bytes <= ViewBytes)
                continue;
            try
            {
                old.Delete();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // being read just now: at a later upload
            }
        }
    }

    // what was uploaded is written anew; a recording only grows
    static Files.RecordIndex Indexed(string file) => Files.RecordIndex.Of(file,
        !string.Equals(Path.GetDirectoryName(file), Path.GetFullPath(Path.Combine(Scope.Folder, "view")), StringComparison.OrdinalIgnoreCase));

    static double Asked(Request request, string name) => double.TryParse(request.Asked(name), NumberStyles.Float, C, out var v) ? v : 0;

    static Task Text(Request request, int status, string text) => request.Respond(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text));

    /// <summary>A request of /d or /b. Counting goes on a thread of the pool, not on the one that reads the network.</summary>
    public static async Task Serve(Request request, char letter, Func<List<string>, int>? live)
    {
        var outside = request.Outside || request.Prefix.Length > 0;
        var path = request.Path;
        var name = path.Length > 3 ? Uri.UnescapeDataString(path[3..]) : "";
        try
        {
            if (letter == 'd')
            {
                if (request.Method == "GET")
                    await Text(request, 200, Catalog());
                else
                {
                    var body = Encoding.UTF8.GetString(request.Body);
                    await Text(request, 200, await Task.Run(() => Run(body, outside, live)));
                }
            }
            else if (request.Method == "POST")
            {
                Upload(name, (long)Asked(request, "at"), request.Body);
                await Text(request, 200, "");
            }
            else if (Found(name) is not { } file)
                await request.Refuse(404, "no such file");
            else if (request.Asked("columns") != null)
            {
                var view = await Task.Run(() => Indexed(file).View(Asked(request, "from"), Asked(request, "to"), (int)Asked(request, "columns")));
                await request.Respond(200, "application/octet-stream", view);
            }
            else if (request.Asked("part") != null)
                await request.Respond(200, "application/octet-stream", await Task.Run(() => Indexed(file).Part(Asked(request, "from"), Asked(request, "to"))));
            else
                {
                var type = Path.GetExtension(file).ToLowerInvariant() switch
                {
                    ".png" => "image/png", ".jpg" => "image/jpeg", ".bmp" => "image/bmp", ".csv" or ".txt" => "text/plain; charset=utf-8", _ => "application/octet-stream",
                };
                await request.Send(type, new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), Request.Saved(Path.GetFileName(file)));
            }
        }
        catch (Exception e) when (e is ScopeException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            await request.Refuse(400, e.Message);
        }
    }
}

// what the common commands ( sa x.xlsx, fi ) can do here, where the data format is known
static class FileHooks
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Set()
    {
        AdHocScope.Tool.Book = (to, path, name) => Excel.Book(to, path, name);
        AdHocScope.Tool.Described = path =>
        {
            try
            {
                using var from = File.OpenRead(path);
                var c = CommonFile.Parse(from).ToCapture();
                var inputs = c.Channels.Select(ch =>
                {
                    var (low, high) = AdHocScope.Measure.Range(ch.Volts);
                    return $"{ch.Name} {Units.Volts(low)}..{Units.Volts(high)}";
                });
                return $"{string.Join(", ", inputs)}{(c.Logic != null ? $", d0..d{c.LogicLines - 1}" : "")}, {Units.Si(c.Seconds, "s", 3)}";
            }
            catch (Exception e) when (e is ScopeException or IOException or UnauthorizedAccessException)
            {
                return null; // told by its name alone
            }
        };
    }
}
