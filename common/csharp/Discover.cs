// How a program finds what there is without reading everything: `h` lists every command a line each ( code, name, what it
// does ), `h <code>` tells all of one, `h <word>` searches the commands, the guides and the methods of the API, and says where
// to read more. The gateway serves the same over HTTP ( /h ). The list has a line of its own for every command; the rest
// is made from the names and the texts the tool has: what is added to them is found with no change here.

using System.Globalization;
using System.Reflection;
using System.Text;

namespace AdHocScope;

static class Discover
{
    /// <summary>What is known of the instrument of the gateway: nothing where none answers.</summary>
    internal sealed record Context(Profile? Instrument = null, string Extras = "", Type? Driver = null, string ApiExtras = "", string? ScriptHead = null,
        string Notes = "")
    {
        public static Context Of(Scope scope) => scope.Absent != null ? new() :
            new(scope.Profile, scope.Extras, scope.GetType(), scope.ApiExtras + Calls(scope.GetType()), Notes: scope.Notes);
    }

    /// <summary>The guides built into the tool: the word of help, the file.</summary>
    static readonly (string Topic, string Resource)[] Guides =
        [("advise", "ADVISE.md"), ("analysis", "ANALYSIS.md"), ("car", "CAR.md"), ("diagnosis", "DIAGNOSIS.md"), ("gateway", "GATEWAY.md"), ("manual", "COMMANDS.md"), ("repair", "REPAIR.md"), ("scenarios", "SCENARIOS.md")];

    // h gateway tells how to start; these are its other sections, by the words of their headings ( GATEWAY.md )
    static readonly (string Topic, string[] Headings)[] GatewayTopics =
    [
        ("http", ["Every path"]), ("mcp", ["A chat that cannot run code"]), ("recorder", ["The recorder", "The instrument of this moment"]),
        ("viewer", ["For who writes a viewer"]), ("excel", ["Excel for the person"]),
    ];

    static string? Resource(string name)
    {
        if (typeof(Discover).Assembly.GetManifestResourceStream(name) is not { } stream)
            return null;
        using var text = new StreamReader(stream);
        return text.ReadToEnd().ReplaceLineEndings("\n");
    }

    static string? Guide(string topic)
    {
        var resource = Guides.FirstOrDefault(g => g.Topic == topic).Resource;
        return resource == null ? null : Resource(resource);
    }

    /// <summary>`h topic` for a topic that is a text: a guide, or a part of the guide of the gateway; null: it is none.
    /// A chat over MCP can start no program: of `h gateway` it is told its own part.</summary>
    internal static string? Topic(string topic)
    {
        if (topic == "gateway" && Chat.Value)
            topic = "mcp";
        if (topic == "take")
            return Takes.Help;
        var headings = GatewayTopics.FirstOrDefault(t => t.Topic == topic).Headings;
        if (topic != "gateway" && headings == null)
            return Guide(topic);
        if (Guide("gateway") is not { } guide)
            return null;
        var parts = ("\n" + guide).Split("\n## ");
        if (headings != null)
            return string.Join('\n', parts.Skip(1).Where(part => headings.Any(h => part.StartsWith(h, StringComparison.Ordinal))).Select(part => "## " + part.TrimEnd() + "\n"));
        // how to start: what stands before the first section
        return parts[0].Trim() + "\n\nmore: " + string.Join(", ", GatewayTopics.Select(t => "h " + t.Topic)) + " ( " +
               "every path; a chat over MCP; the recorder; who writes a viewer; the data in the person's Excel ); h pt, h sh, h ap: marks for the person, what they show, scripts";
    }

    // ------------------------------------------------------------------------------------------- who asks

    /// <summary>A chat over MCP asks ( Mcp.cs ): it runs no code and starts no program, so no C# is told to it.</summary>
    internal static readonly AsyncLocal<bool> Chat = new();

    internal const string NoScripts = "ap: the C# API is for scripts on a computer that runs code; a chat has the commands ( h ), which do the same";

    /// <summary>What to type where this instrument has no command of that name; null: nothing to say.</summary>
    internal static string? Instead(string name) => name is "screenshot" ? "pc draws the screen of a capture as a .png ( h pc )" : null;

    // ------------------------------------------------------------------------------------------- what there is

    /// <summary>The commands of the command line itself; the analyses and the buses name themselves ( Analysis.All ).</summary>
    static readonly string[] Core =
    [
        "help", "functions", "api", "look", "info", "state", "set", "undo", "redo", "changes", "auto", "cap", "single", "record", "sweep", "watch", "wave", "meas", "spec",
        "uart", "i2c", "spi", "la", "math", "save", "load", "files", "cmp", "what", "instruments", "tape", "history", "trend", "packets", "probe", "probes",
        "point", "shown", "note", "longrec", "catch", "ref", "excel", "cursor", "xy", "picture",
        "job", "job add", "job view", "job mark", "job ask", "job wait", "job record",
        "sample", "collate", "golden", "overlay",
    ];

    // the order of the list; what a command of the common tool is in no group of comes under "more"
    static readonly (string Group, string[] Names)[] Groups =
    [
        ("start", ["help", "look", "identify", "functions", "api"]),
        ("instrument", ["info", "state", "set", "undo", "redo", "changes", "auto", "cap", "single", "record", "sweep", "watch", "longrec", "longrec show", "catch"]),
        ("signal", ["wave", "meas", "math", "power", "cursor", "xy", "picture", "spec", "tf", "levels", "step", "rail", "jitter", "quality", "eye", "timing", "phase", "delay", "pulses"]),
        ("faults, specs", ["check", "find", "glitches", "odd", "like", "verify", "cmp", "ref", "ref record", "ref compare", "ref diff", "ref show", "ref list", "ref del", "ref rename"]),
        ("car links, decoded", ["can", "lin", "obd", "kline", "j1850", "sent", "psi5", "pwm", "flexray"]),
        ("buses", ["uart", "i2c", "spi", "smbus", "usbpd", "cec", "modbus", "dmx", "nmea", "onewire", "eth", "swd", "mdio", "i2s", "sbus", "crsf", "dshot", "servo",
            "ws2812", "ir", "rc5", "dht", "wiegand", "ps2", "midi", "jtag", "usb", "parallel", "detect", "bits", "crc", "la"]),
        ("car verdicts ( h car )",
            ["crank", "cam", "injector", "ignition", "actuator", "alternator", "battery", "sensor", "lambda"]),
        ("recordings, boards", ["tape", "tape start", "tape stop", "tape view", "tape get", "tape xlsx", "tape excel", "history", "trend", "packets", "probe", "probes"]),
        ("person", ["point", "shown", "note"]),
        ("repair job ( h repair, h car )",
            ["job", "job add", "job view", "job mark", "job ask", "job wait", "job record"]),
        ("compare with a good one ( h gc )", ["sample", "collate", "golden", "overlay"]),
        ("files", ["save", "load", "files", "what", "instruments", "excel", "excel query"]),
        ("program", ["gateway", "ai", "mcp", "exit", "use", "firmware"]),
    ];

    /// <summary>The line of a command in the list; "": it has none. For the web page ( common/tool/Do.cs ).</summary>
    internal static string Line(string name) => What.GetValueOrDefault(name, "");

    /// <summary>A line of every command: what the list and a search say of it. A command added gets its line here.</summary>
    static readonly Dictionary<string, string> What = new()
    {
        ["help"] = "this list; h <code>; h <words> searches",
        ["look"] = "settings + one capture, changes nothing, run first",
        ["identify"] = "what is on the inputs, how sure, and its decoder",
        ["functions"] = "this list",
        ["api"] = "C# API for scripts",
        ["gateway"] = "as a program: the gateway",
        ["record"] = "<s>: gap-free stream; alone: the recorder",
        ["ai"] = "as a program: a command a line from input",
        ["mcp"] = "as a program: MCP on its input, for a chat",
        ["exit"] = "ends ai",
        ["use"] = "gateway host:port of this folder",
        ["info"] = "firmware, inputs, rates, lengths, generator",
        ["state"] = "settings now",
        ["set"] = "change settings k=v",
        ["undo"] = "take back the last setting change",
        ["redo"] = "redo what u took back",
        ["changes"] = "history of setting changes",
        ["auto"] = "auto range, time base, trigger + capture",
        ["cap"] = "one capture, summary",
        ["single"] = "single shot: wait for one trigger",
        ["sweep"] = "frequency response ( generator )",
        ["watch"] = "wait for rare events ( pulse<2us vmax>3.5 )",
        ["longrec"] = "hours-long log: min/mean/max volts per interval",
        ["longrec show"] = "a kept long record",
        ["catch"] = "every word off a quiet serial line, with time",
        ["wave"] = "shape as text",
        ["meas"] = "volts, frequency, duty, widths, rise/fall",
        ["cursor"] = "values at one or two places",
        ["xy"] = "y against x: fitted line, loop",
        ["picture"] = "screen as .png",
        ["spec"] = "spectrum, harmonics, THD",
        ["math"] = "filters, math ( ch1-ch2, ch1/lp:10k )",
        ["power"] = "power W/VA/PF, energy, inrush",
        ["glitches"] = "rare glitches, dropouts, intermittent faults",
        ["crank"] = "car: crankshaft sensor VR/Hall: rpm, missing teeth",
        ["cam"] = "car: camshaft vs crankshaft, timing chain",
        ["injector"] = "car: injector on time, flyback",
        ["ignition"] = "car: ignition primary: dwell, spark",
        ["actuator"] = "car: PWM valve, fan, pump",
        ["alternator"] = "car: charging ripple, bad diode",
        ["battery"] = "car: cranking dip, compression",
        ["sensor"] = "car: sensor sweep ( throttle ) dropouts",
        ["lambda"] = "car: oxygen sensor",
        ["tf"] = "spectrum over time",
        ["levels"] = "logic levels a line dwells at",
        ["step"] = "edges: rise, overshoot, ringing, settling",
        ["rail"] = "supply: ripple, dips, spikes, start-up",
        ["jitter"] = "period/width jitter, drift",
        ["quality"] = "sine: SNR, THD, SFDR, ENOB",
        ["eye"] = "eye diagram of a serial line",
        ["timing"] = "delays, dead time between two signals",
        ["phase"] = "phase and gain of two sines; switching phases compared",
        ["delay"] = "time shift between two signals",
        ["pulses"] = "pulse width groups, coding",
        ["check"] = "what is wrong with a signal or bus, and why",
        ["find"] = "places meeting a condition",
        ["odd"] = "cycles unlike the typical one",
        ["like"] = "places shaped like a piece",
        ["verify"] = "PASS/FAIL by a rules file",
        ["cmp"] = "compare with a kept capture",
        ["ref"] = "list of known good signals ( references )",
        ["ref record"] = "record",
        ["ref compare"] = "compare",
        ["ref diff"] = "diff two",
        ["ref show"] = "show",
        ["ref list"] = "list",
        ["ref del"] = "delete",
        ["ref rename"] = "rename",
        ["uart"] = "UART, speed found",
        ["i2c"] = "I2C",
        ["spi"] = "SPI",
        ["can"] = "CAN / CAN FD, speed found, per id, dbc=",
        ["lin"] = "LIN, per id, checksums",
        ["obd"] = "OBD-II/UDS/J1939: fault codes, live values",
        ["kline"] = "K-line ( ISO 9141, KWP2000 )",
        ["j1850"] = "SAE J1850",
        ["sent"] = "SENT sensor",
        ["psi5"] = "PSI5 sensor",
        ["pwm"] = "PWM-coded signal states",
        ["smbus"] = "SMBus/PMBus registers",
        ["usbpd"] = "USB-PD contract",
        ["cec"] = "HDMI CEC",
        ["flexray"] = "FlexRay frames",
        ["modbus"] = "Modbus RTU",
        ["dmx"] = "DMX512",
        ["nmea"] = "GPS NMEA",
        ["onewire"] = "1-Wire",
        ["eth"] = "10BASE-T",
        ["swd"] = "ARM SWD",
        ["mdio"] = "MDIO",
        ["i2s"] = "I2S audio",
        ["sbus"] = "SBUS",
        ["crsf"] = "CRSF/ELRS",
        ["dshot"] = "DShot",
        ["servo"] = "servo/PPM",
        ["ws2812"] = "WS2812",
        ["ir"] = "IR NEC",
        ["rc5"] = "IR RC5",
        ["dht"] = "DHT11/22",
        ["wiegand"] = "Wiegand",
        ["ps2"] = "PS/2",
        ["midi"] = "MIDI",
        ["jtag"] = "JTAG",
        ["usb"] = "USB low speed",
        ["parallel"] = "parallel word",
        ["detect"] = "which bus is on which lines",
        ["bits"] = "unknown protocol as bits/bytes",
        ["crc"] = "which CRC the frames carry",
        ["la"] = "what every logic line does",
        ["tape"] = "recordings of the gateway recorder",
        ["tape start"] = "start recording",
        ["tape stop"] = "stop recording",
        ["tape view"] = "shape of a recording",
        ["tape get"] = "recording as a capture",
        ["tape xlsx"] = "recording as .xlsx",
        ["tape excel"] = "Power Query of a recording",
        ["history"] = "what a recording holds",
        ["trend"] = "a value over a recording",
        ["packets"] = "all bus messages of a recording/capture",
        ["probe"] = "measure a test point against limits",
        ["probes"] = "all points of a board spec: PASS/FAIL",
        ["point"] = "mark places on the person's screen",
        ["shown"] = "wait for what the person shows",
        ["note"] = "message to the person",
        ["job"] = "repair job: photos, steps, points",
        ["job add"] = "add a photo/diagram",
        ["job view"] = "see a photo ( image ), grid, marks",
        ["job mark"] = "mark where the probe/ground goes",
        ["job ask"] = "tell the person the next step",
        ["job wait"] = "wait for the person's answer",
        ["job record"] = "keep a point's result",
        ["sample"] = "record a point of the good one",
        ["collate"] = "compare that point: SAME|DIFFERS",
        ["golden"] = "whole board against the good one",
        ["overlay"] = "picture: good and this one",
        ["save"] = "keep a capture ( .adh; .csv/.xlsx table )",
        ["load"] = "show a kept capture",
        ["files"] = "kept captures, newest first",
        ["what"] = "what a data file holds",
        ["instruments"] = "instruments known, what one can",
        ["excel"] = "live Excel workbook for the person ( h excel )",
        ["excel query"] = "the same as Power Query",
        ["firmware"] = "write new firmware ( confirm=yes )",

        // what some instruments have
        ["force"] = "capture now, without trigger",
        ["run"] = "captures go on",
        ["stop"] = "hold the capture",
        ["autoset"] = "instrument's own autoset",
        ["channel"] = "input: on, range, coupling, probe",
        ["vertical"] = "as ch",
        ["timebase"] = "time base",
        ["horizontal"] = "as tb",
        ["trigger"] = "trigger",
        ["pulse"] = "pulse trigger numbers",
        ["slope"] = "slope trigger numbers",
        ["video"] = "video trigger numbers",
        ["runt"] = "runt trigger numbers",
        ["band"] = "window trigger numbers",
        ["dropout"] = "dropout trigger numbers",
        ["levelmid"] = "trigger level to mid-signal",
        ["fft"] = "FFT sampling",
        ["outputs"] = "output connectors",
        ["zoom"] = "parts of the record in detail",
        ["past"] = "captures the instrument keeps",
        ["mask"] = "mask test",
        ["counter"] = "hardware frequency counter",
        ["memory"] = "record memory of a stopped instrument",
        ["mem"] = "as me",
        ["settings"] = "settings the instrument keeps",
        ["settings save"] = "store settings in the instrument",
        ["settings reset"] = "factory-default settings",
        ["selfcal"] = "self calibration",
        ["restorecal"] = "factory calibration back",
        ["net"] = "network settings",
        ["network"] = "network",
        ["keys"] = "LAN encryption keys",
        ["keys set"] = "new LAN keys",
        ["keys check"] = "does a key file fit",
        ["keys clear"] = "remove keys",
        ["restart"] = "restart the instrument",
        ["report"] = "diagnostics as text",
        ["monitor"] = "watch changes on the instrument",
        ["flash"] = "copy of the flash",
        ["caltables"] = "calibration tables",
        ["calscript"] = "calibration script",
        ["factory"] = "factory adjustment",
        ["factory dac"] = "factory: the codes of the offset converter",
        ["factory trigshift"] = "factory: the trigger shift of an input",
        ["factory fullscale"] = "factory: the full scale code of the converter",
        ["factory finegain"] = "factory: the fine gain of a branch of the converter",
        ["factory coarsegain"] = "factory: the gain code",
        ["factory trigvalue"] = "factory: the value of the trigger comparator",
        ["factory adcphase"] = "factory: the next phase of the converter",
        ["factory identity"] = "factory: the board and serial names",
        ["factory store"] = "factory: keeps the adjustments",
        ["factory script"] = "factory: writes a calibration script",
        ["factory bench"] = "factory: the calibration against the factory bench",
        ["factory bench start"] = "factory bench: starts it",
        ["factory bench next"] = "factory bench: what is asked for now",
        ["factory bench accept"] = "factory bench: the generator gives what was asked",
        ["factory bench reject"] = "factory bench: it does not",
        ["factory bench abort"] = "factory bench: leaves it",
        ["health"] = "battery, supply",
        ["log"] = "long record on this computer",
        ["log show"] = "a kept long record",
        ["logic"] = "input as a logic line",
        ["panel"] = "instrument's screen settings",
        ["threshold"] = "logic threshold",
        ["captures"] = "every capture of a kept file",
        ["calibration"] = "calibration",
        ["calibration zero"] = "zero the ranges",
        ["calibration 5v"] = "gain by a known DC voltage",
        ["calibration gain"] = "write a gain",
        ["calibration reset"] = "factory calibration",
        ["calibration backup"] = "calibration to a file",
        ["calibration restore"] = "calibration from a file",
        ["calibration save"] = "calibration as text",
        ["calibration load"] = "write a calibration",
        ["drive"] = "files on the instrument's drive",
        ["drive get"] = "copy a drive file here",
        ["drive del"] = "delete a drive file",
        ["drive save"] = "instrument saves waveform on its drive",
        ["drive picture"] = "instrument saves its screen",
        ["table"] = "generator wave from a file",
        ["measure"] = "the instrument's own measurements",
        ["poweroff"] = "switch off ( confirm=yes )",
        ["stream"] = "start/end the stream",
        ["response"] = "frequency response, own test signal",
        ["gain"] = "amplifier of a pin",
        ["key"] = "press a key of the instrument",
        ["range"] = "input range by number",
        ["zero"] = "zero calibration",
        ["zero cal"] = "zero calibration, kept",
        ["zero clear"] = "remove zero calibration",
        ["zero cancel"] = "stop zero calibration",
        ["average"] = "average of many captures",
        ["clock"] = "set the instrument's clock",
        ["held"] = "capture held on a stopped screen",
        ["screenshot"] = "instrument's screen as a picture file",
        ["segment"] = "one segment",
        ["segments"] = "captures in the instrument's memory",
        ["center"] = "volts in the middle of a range",
        ["frontend"] = "analog front end fitted or not",
        ["inputs"] = "which pins are sampled",
        ["join"] = "pins joined for a faster signal",
        ["boot"] = "restart into USB bootloader",
        ["overclock"] = "chip clocks",
        ["meter"] = "multimeter",
        ["meter log"] = "meter readings over time",
        ["meter load"] = "a kept meter log",
        ["view"] = "scope / meter / generator on screen",
        ["frames"] = "several captures in one file",
        ["tester"] = "component tester calibration",
        ["crash"] = "fault an earlier firmware run ended in",
        ["window"] = "capture of a part of the record",
        ["diag"] = "firmware counters",
        ["resetstats"] = "meter statistics anew",
        ["spectrum"] = "spectrum on the instrument's screen",
        ["update"] = "state of a firmware update",
        ["wavefile"] = "waveform onto the drive for the generator",
        ["gen"] = "the instrument's generator",
        ["light"] = "screen backlight",
        ["beep"] = "buzzer",
    };

    /// <summary>Why the connected instrument can not take a command from its own inputs; null - it can.</summary>
    internal static string? Cannot(string name, Context context) => context.Instrument is not { } p ? null : name switch
    {
        "i2c" or "spi" or "swd" or "wiegand" or "ps2" or "mdio" or "usb" or "parallel" or "detect" or "delay" or "phase" or "timing" or "cam" or "power" when p.Signals < 2 => "takes two signals",
        "i2s" or "jtag" when p.Signals < 3 => "takes three signals",
        "usb" when p.MaxRate < 4.5e6 => "needs 4.5 MS/s",
        "la" when p.Lines.Length == 0 => "no logic inputs",
        // an instrument without a stream may record in a way of its own
        "record" when !p.HasStream && !CommandReference.Own(name, context.Driver) => "no stream",
        "sweep" when !p.Sweeps => "no generator to sweep with",
        "catch" or "ref record" or "ref compare" when !p.HasStream => "no stream",
        "eth" when p.MaxRate < 40e6 => "needs 40 MS/s",
        "ws2812" when p.MaxRate < 8e6 => "needs 8 MS/s",
        "undo" or "redo" or "changes" when context.Driver?.GetMethod(nameof(Scope.Snapshot))?.DeclaringType == typeof(Scope) =>
            "not with the driver of this instrument yet",
        _ => null,
    };

    // ------------------------------------------------------------------------------------------- the texts, in entries

    /// <summary>A piece of a text that stands for itself: a command with its words, a row of a table, a paragraph.
    /// Source: the word of help that shows the whole.</summary>
    internal sealed record Entry(string Source, string Section, string Raw);

    // a help or api text: an entry a line, a line indented six or more goes on the one before
    internal static IEnumerable<Entry> Lines(string text, string source)
    {
        var entry = new StringBuilder();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            var indent = line.Length - line.TrimStart().Length;
            if (entry.Length > 0 && indent >= 6)
            {
                entry.Append("\n      ").Append(line.TrimStart());
                continue;
            }
            if (entry.Length > 0)
                yield return new Entry(source, "", entry.ToString());
            entry.Clear().Append(line.TrimStart());
        }
        if (entry.Length > 0)
            yield return new Entry(source, "", entry.ToString());
    }

    // a guide: rows of tables, items of lists, lines of code blocks, paragraphs
    static List<Entry> Markdown(string text, string source)
    {
        var found = new List<Entry>();
        var entry = new StringBuilder();
        var section = "";
        var code = false;
        void Flush()
        {
            if (entry.Length > 0)
                found.Add(new Entry(source, section, entry.ToString()));
            entry.Clear();
        }
        var lines = text.Replace("\r", "").Split('\n');
        static bool Rule(string line) => line.StartsWith('|') && line.All(c => c is '|' or '-' or ':' or ' ');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```"))
            {
                Flush();
                code = !code;
            }
            else if (code)
            {
                if (entry.Length > 0 && line.Length - trimmed.Length >= 6)
                    entry.Append(' ').Append(trimmed);
                else
                {
                    Flush();
                    entry.Append(line);
                }
            }
            else if (line.StartsWith('#'))
            {
                Flush();
                section = line.TrimStart('#').Trim();
            }
            else if (trimmed.Length == 0)
                Flush();
            else if (line.StartsWith('|'))
            {
                Flush();
                if (!Rule(line) && !(i + 1 < lines.Length && Rule(lines[i + 1]))) // not the head of a table
                {
                    entry.Append(line);
                    Flush();
                }
            }
            else
            {
                if (trimmed.StartsWith("- "))
                    Flush();
                if (entry.Length > 0)
                    entry.Append(' ');
                entry.Append(entry.Length > 0 ? trimmed : line);
            }
        }
        Flush();
        return found;
    }

    static List<Entry> Texts(Context context)
    {
        var all = new List<Entry>();
        all.AddRange(Lines(Tool.Usage(context.Instrument), "help"));
        all.AddRange(Lines(context.Extras, "this instrument"));
        all.AddRange(Lines(context.Notes, "this instrument"));
        foreach (var (topic, _) in Guides)
            if (Guide(topic) is { } text)
                all.AddRange(Markdown(text, topic));
        all.AddRange(Lines(Tool.Api(context.Instrument, context.ScriptHead) + context.ApiExtras, "api"));
        all.AddRange(Methods(context.Driver));
        return all;
    }

    // ------------------------------------------------------------------------------------------- the methods of the API

    // tuple: the names of the elements of the tuple in it, as the compiler left them
    static string Named(Type t, IList<string?>? tuple = null)
    {
        if (Nullable.GetUnderlyingType(t) is { } of)
            return Named(of, tuple) + "?";
        if (t.IsByRef)
            return "out " + Named(t.GetElementType()!, tuple);
        if (t.IsArray)
            return Named(t.GetElementType()!, tuple) + "[]";
        if (t.IsGenericType)
        {
            var parts = t.GetGenericArguments();
            if (t.Name.StartsWith("ValueTuple", StringComparison.Ordinal))
                return "(" + string.Join(", ", parts.Select((a, i) => Named(a) + (tuple != null && i < tuple.Count && tuple[i] is { } n ? " " + n : ""))) + ")";
            return $"{t.Name.Split('`')[0]}<{string.Join(", ", parts.Select(a => Named(a, tuple)))}>";
        }
        if (t.IsNested)
            return Named(t.DeclaringType!) + "." + t.Name; // a pack or its enum: VDS3102_.Vertical
        return Type.GetTypeCode(t) switch
        {
            _ when t.IsEnum => t.Name, _ when t == typeof(void) => "void",
            TypeCode.Int32 => "int", TypeCode.Int64 => "long", TypeCode.Double => "double", TypeCode.Single => "float", TypeCode.Boolean => "bool",
            TypeCode.String => "string", TypeCode.Byte => "byte", TypeCode.UInt16 => "ushort", TypeCode.UInt32 => "uint", _ => t == typeof(object) ? "object" : t.Name,
        };
    }

    static IList<string?>? Names(ICustomAttributeProvider of) =>
        of.GetCustomAttributes(typeof(System.Runtime.CompilerServices.TupleElementNamesAttribute), false) is
            [System.Runtime.CompilerServices.TupleElementNamesAttribute told, ..] ? told.TransformNames : null;

    /// <summary>The calls the class of an instrument adds to the common ones, with their types as compiled: its own text
    /// ( ApiExtras ) tells what they do, not whether a number is an int or a uint. "": it adds none.</summary>
    internal static string Calls(Type? driver)
    {
        const BindingFlags Own = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var lines = new List<string>();
        var name = driver?.Name;
        // up to what is common to all of them
        for (; driver != null && driver != typeof(Scope) && driver.Name != "Gated"; driver = driver.BaseType)
        {
            foreach (var p in driver.GetProperties(Own))
                if (p.GetGetMethod() is { } get && get.GetBaseDefinition().DeclaringType == driver)
                    lines.Add($"{Named(p.PropertyType, Names(p))} {p.Name}");
            foreach (var group in driver.GetMethods(Own).Where(m => !m.IsSpecialName && !m.IsGenericMethod && m.GetBaseDefinition().DeclaringType == driver)
                         .GroupBy(m => m.Name))
                // one call for many packs ( Change ): the packs in one line
                if (group.Count() > 3 && group.All(m => m.GetParameters().Length == 1) && group.Select(m => m.ReturnType).Distinct().Count() == 1)
                    lines.Add($"{Named(group.First().ReturnType)} {group.Key}({string.Join(" | ", group.Select(m => Named(m.GetParameters()[0].ParameterType)))})");
                else
                    lines.AddRange(group.Select(m => $"{Named(m.ReturnType, Names(m.ReturnParameter))} {m.Name}(" + string.Join(", ", m.GetParameters()
                        .Select(p => $"{(p.IsDefined(typeof(ParamArrayAttribute)) ? "params " : "")}{Named(p.ParameterType, Names(p))} {p.Name}{Given(p)}")) + ")"));
        }
        return lines.Count == 0 ? "" : $"\nthe calls of {name} with their types:\n    " + string.Join("\n    ", lines.Distinct());
    }

    static string Given(ParameterInfo p) => !p.HasDefaultValue ? "" : " = " + (p.DefaultValue switch
    {
        null => "null", string s => $"\"{s}\"", bool b => b ? "true" : "false", var v => Convert.ToString(v, CultureInfo.InvariantCulture),
    });

    // the public static classes, Capture, Scope, History and the class of the connected instrument
    static IEnumerable<Entry> Methods(Type? driver)
    {
        var types = typeof(Discover).Assembly.GetExportedTypes()
            .Where(t => t.Namespace == "AdHocScope" && (t.IsAbstract && t.IsSealed || t == typeof(Capture) || t == typeof(Scope) || t == typeof(History)))
            .OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
        for (var t = driver; t != null && t != typeof(Scope) && t != typeof(object); t = t.BaseType)
            types.Add(t);
        foreach (var type in types)
        {
            var seen = new HashSet<string>();
            foreach (var m in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (m.IsSpecialName || m.Name.Contains('<') || m.Name is "ToString" or "Equals" or "GetHashCode" or "Deconstruct" or "Dispose" or "Run" && type == typeof(Tool))
                    continue;
                var parameters = m.GetParameters();
                var extension = m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false) && parameters.Length > 0;
                var on = extension ? Named(parameters[0].ParameterType).ToLowerInvariant()
                    : type == typeof(Capture) ? "capture" : type == typeof(Scope) ? "scope" : type == typeof(History) ? "history"
                    : typeof(Scope).IsAssignableFrom(type) ? "g" : type.Name;
                var list = string.Join(", ", parameters.Skip(extension ? 1 : 0).Select(p => $"{Named(p.ParameterType)} {p.Name}{Given(p)}"));
                var text = $"{on}.{m.Name}({list}) -> {Named(m.ReturnType)}";
                if (seen.Add(text))
                    yield return new Entry("api methods", type.Name, text);
            }
        }
    }

    // ------------------------------------------------------------------------------------------- the list of commands

    static string Short(string text, int most = 110)
    {
        if (text.Length <= most)
            return text;
        var cut = text.LastIndexOf(' ', most);
        return text[..(cut > most / 2 ? cut : most)].TrimEnd(' ', ',', ';', ':') + " ...";
    }

    static string Line(string name, Context context)
    {
        var cannot = Cannot(name, context);
        return $"{Codes.Of(name),-3}{name,-13} {What.GetValueOrDefault(name, "")}{(cannot != null ? $"  [ {cannot} ]" : "")}";
    }

    // one command in the index: its code and its few words; the group tells that it is of a car
    static string Item(string name, Context context)
    {
        var words = What.GetValueOrDefault(name, name);
        return $"{Codes.Of(name)} {(words.StartsWith("car: ", StringComparison.Ordinal) ? words[5..] : words)}";
    }

    // commands of one kind, told together: a line each would be read on every `h`. Words: what stands behind a code; empty:
    // the name of the command
    static readonly (string Lead, string Tail, (string Name, string Word)[] Of)[] Together =
    [
        ("more buses:", "", [("smbus", "SMBus/PMBus"), ("usbpd", "USB-PD"), ("cec", "CEC"), ("modbus", "Modbus"), ("dmx", "DMX"), ("nmea", "NMEA"),
            ("onewire", "1-Wire"), ("eth", "Ethernet"), ("swd", "SWD"), ("mdio", "MDIO"), ("i2s", "I2S"), ("sbus", "SBUS"), ("crsf", "CRSF"), ("dshot", "DShot"),
            ("servo", "servo/PPM"), ("ws2812", "WS2812"), ("ir", "IR NEC"), ("rc5", "IR RC5"), ("dht", "DHT11/22"), ("wiegand", "Wiegand"), ("ps2", "PS/2"),
            ("midi", "MIDI"), ("jtag", "JTAG"), ("usb", "USB LS"), ("parallel", "parallel word")]),
        ("references:", "", [("ref", "the references"), ("ref record", "record"), ("ref compare", "compare"), ("ref diff", "diff two"),
            ("ref show", "show"), ("ref list", "list"), ("ref del", "delete"), ("ref rename", "rename")]),
        ("recorder:", "", [("tape", "list"), ("tape start", "start"), ("tape stop", "stop"), ("tape view", "look"),
            ("tape get", "as a capture"), ("tape xlsx", "Excel"), ("tape excel", "Power Query")]),
        ("LAN keys:", "", [("keys", "show"), ("keys set", "new"), ("keys check", "check"), ("keys clear", "remove")]),
        ("factory, writes for good ( h y first ):", "", [.. Codes.All.Keys.Where(n => n == "factory" || n.StartsWith("factory ", StringComparison.Ordinal))
            .Select(n => (n, "-"))]),
        ("same as:", "", [("horizontal", "= tb"), ("vertical", "= ch")]),
    ];

    // names with their words, several to a line
    static void Wrapped(StringBuilder text, string lead, IEnumerable<string> items, string between = ",")
    {
        var line = new StringBuilder(lead);
        var first = true;
        foreach (var item in items)
        {
            if (!first && line.Length + item.Length + 2 > 118)
            {
                text.Append('\n').Append(line).Append(between);
                line.Clear().Append("  ");
                first = true;
            }

            line.Append(first ? line.Length > 2 ? " " : "" : between + " ").Append(item);
            first = false;
        }

        text.Append('\n').Append(line);
    }

    // the commands of the common tool: what every instrument takes
    static HashSet<string> Common => [.. Core, .. Analysis.All, .. Groups.SelectMany(g => g.Names)];

    /// <summary>Every command as its code and a few words ( `h`, `fn` ): an index to choose from, `h <code>` tells the
    /// rest. With an instrument only what it takes; a family has a line of its own.</summary>
    internal static string Index(Context context)
    {
        var p = context.Instrument;
        var chat = Chat.Value;
        var text = new StringBuilder($"Commands{(p == null ? "" : $" of {p.Instrument}")}: `code [word ...] [k=v ...]`. h <code>: its words and keys, read before first use; h <words>: search;\n" +
                                     "h conventions: units, exit codes; guides: h guide|advise|repair|car|analysis|diagnosis|excel|gw|manual" +
                                     (chat ? "" : "; scripts: ap"));
        if (p == null)
            text.Append("\n( no instrument asked: h with a running gateway lists only what its instrument takes )");
        var common = Common;
        var listed = new HashSet<string>(); // by code: a command of two names is listed once
        var cannot = new List<(string Code, string Why)>();
        void Group(string group, IEnumerable<string> names)
        {
            var here = new List<string>();
            foreach (var name in names.Where(n => listed.Add(Codes.Of(n))))
                if (name is "help" or "functions" or "api" || chat && name is "gateway" or "ai" or "mcp" or "exit" or "use") // the head tells these
                    continue;
                else if (Cannot(name, context) is { } why)
                    cannot.Add((Codes.Of(name), why));
                else
                    here.Add(name);
            if (here.Count == 0)
                return;
            var told = new HashSet<string>();
            var items = new List<string>();
            var families = new List<(string Lead, string Tail, (string Name, string Word)[] Of)>();
            foreach (var name in here)
            {
                if (name is "gateway" or "ai" or "mcp" or "exit")
                {
                    if (told.Add("program"))
                        items.Add("gw ai mc q from a shell: gateway, commands from input, MCP for a chat, end");
                    continue;
                }

                var family = Together.FirstOrDefault(t => t.Of.Any(o => o.Name == name));
                if (family.Of == null)
                    items.Add(Item(name, context));
                else if (told.Add(family.Lead))
                    families.Add(family);
            }
            if (items.Count > 0)
                Wrapped(text, group + ":", items, ";");
            foreach (var family in families)
            {
                var members = family.Of.Where(o => here.Contains(o.Name)).ToList();
                Wrapped(text, family.Lead, members.Select(o => o.Word == "-" ? Codes.Of(o.Name) : $"{Codes.Of(o.Name)} {o.Word}"));
            }
        }
        foreach (var (group, names) in Groups)
            Group(group, names);
        Group("more", common);
        // without an instrument no codes of single instruments are listed: an assistant would try what its own does not take
        if (context.Driver == null)
            text.Append("\nsome instruments have more ( trigger kinds, meter, generator, calibration, their drive, network ): listed once " +
                        "one is asked; h <words> finds them");
        else
            Group("this instrument", Own(context));
        if (cannot.Count > 0)
            text.Append("\nnot from its own inputs ( file= and kept captures still work ): ")
                .Append(string.Join("; ", cannot.GroupBy(c => c.Why).Select(g => string.Join(' ', g.Select(c => c.Code)) + $" ( {g.Key} )")));
        return text.ToString();
    }

    /// <summary>What the instrument of the context has beyond the common commands, a name for every code: the commands its
    /// sections of the reference name, and those its own texts begin a use with.</summary>
    internal static IEnumerable<string> Own(Context context)
    {
        if (context.Driver == null)
            return [];
        var common = Common;
        var taken = common.Select(Codes.Of).ToHashSet();
        var told = CommandReference.All(context.Driver).Select(s => s.Body).Append(context.Extras);
        var usages = told.SelectMany(t => t.Split('\n')).Select(l => l.Trim()).Where(l => l.Contains("  ")) // a use, its words, two spaces, what it does
            .SelectMany(l => l.Split(" / ")).Select(u => u.TrimStart().Split(' ')[0]).ToHashSet();
        return Codes.All.Keys.Where(n => !common.Contains(n) && (CommandReference.Own(n, context.Driver) || usages.Contains(Codes.Of(n))))
            .Where(n => taken.Add(Codes.Of(n))); // a command of two names once
    }

    // ------------------------------------------------------------------------------------------- the search

    // runs of letters and digits, lower case; a CamelCase name also by its parts
    static HashSet<string> Words(string text)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < text.Length;)
        {
            if (!char.IsLetterOrDigit(text[i]))
            {
                i++;
                continue;
            }
            var from = i;
            var part = i;
            for (; i < text.Length && char.IsLetterOrDigit(text[i]); i++)
                if (i > part && char.IsUpper(text[i]) && char.IsLower(text[i - 1]))
                {
                    words.Add(text[part..i].ToLowerInvariant());
                    part = i;
                }
            words.Add(text[part..i].ToLowerInvariant());
            words.Add(text[from..i].ToLowerInvariant());
        }
        return words;
    }

    // a short word as a whole one ( "ir" is not in "their" ), a longer one also as the beginning of one
    static bool Has(HashSet<string> words, string word) =>
        words.Contains(word) || (word.Length <= 3 ? words.Contains(word + "s") : words.Any(w => w.StartsWith(word, StringComparison.Ordinal)));

    // the name of the command an entry is a use of: its first word is the code, in a text of commands or in quotes. A
    // search finds such an entry by the name too.
    static string Named(Entry e)
    {
        var at = e.Raw.TrimStart('-', ' ', '|');
        if (e.Source is not ("help" or "this instrument") && !at.StartsWith('`'))
            return "";
        var word = at.TrimStart('`').Split(' ', 2)[0].TrimEnd('`');
        return Codes.Name(word) ?? "";
    }

    internal static string Search(IReadOnlyList<string> query, Context context)
    {
        var asked = string.Join(' ', query);
        var wanted = query.SelectMany(q => Words(q.ToLowerInvariant())).Distinct().ToList();
        if (wanted.Count == 0)
            return "h <word>: nothing to search for; h lists every command";
        var texts = Texts(context).Where(e => !Chat.Value || !e.Source.StartsWith("api", StringComparison.Ordinal)).ToList();
        var entries = texts.Select((e, order) =>
        {
            var name = Named(e);
            var own = Words(e.Raw + " " + name);
            var around = Words(e.Section);
            var inside = wanted.Count(w => Has(own, w));
            var at = e.Raw.TrimStart('-', ' ', '|', '`');
            var leads = wanted.Any(w => name == w || at.StartsWith(w, StringComparison.OrdinalIgnoreCase) && (at.Length == w.Length || !char.IsLetterOrDigit(at[w.Length])));
            return (Entry: e, Order: order, Inside: inside, All: wanted.All(w => Has(own, w) || Has(around, w)), Score: inside * 2 + (leads ? 3 : 0));
        }).Where(x => x.Inside > 0).ToList();
        var chosen = entries.Where(x => x.All).ToList();
        var loose = chosen.Count == 0;
        if (loose)
            chosen = entries;

        var text = new StringBuilder();
        // a command asked for by its name is answered with its code
        var had = context.Driver == null ? null : Common.Concat(Own(context)).Select(Codes.Of).ToHashSet();
        var named = Codes.All.Keys.Where(n => (wanted.Contains(n) || n == asked.ToLowerInvariant()) && (had == null || had.Contains(Codes.Of(n))))
            .OrderByDescending(n => n.Length).Take(3).ToList();
        foreach (var name in named)
            text.Append(Line(name, context)).Append('\n');
        // the commands whose full description has every word
        // words people use that the texts of the commands do not have
        foreach (var name in wanted.SelectMany(w => Synonyms.GetValueOrDefault(w, [])).Distinct().Where(n => had == null || had.Contains(Codes.Of(n))))
            if (!named.Contains(name))
                text.Append(Line(name, context)).Append('\n');
        var told = CommandReference.All(context.Driver).Where(s => s.Name is not ("help" or "conventions")).Where(s =>
        {
            var words = Words(s.Name + " " + s.Body);
            return wanted.All(w => Has(words, w));
        }).Select(s => Codes.Of(s.Name)).Distinct().Take(6).ToList();
        if (told.Count > 0)
            text.Append("all of one command: ").Append(string.Join(", ", told.Select(n => "h " + n))).Append('\n');
        if (chosen.Count == 0)
            return text.Append(text.Length == 0 ? $"nothing about \"{asked}\". h lists every command; h analysis, h diagnosis, h gateway are the guides" : "").ToString().TrimEnd();
        if (loose && wanted.Count > 1)
            text.Append($"nothing has all of \"{asked}\"; with some of the words:\n");

        var seen = new HashSet<string>();
        var total = 0;
        // the sources with the best matches first
        foreach (var source in chosen.GroupBy(x => x.Entry.Source).OrderByDescending(g => g.Max(x => x.Score)).ThenBy(g => g.Min(x => x.Order)))
        {
            var lines = new List<string>();
            var left = 0;
            foreach (var x in source.OrderByDescending(x => x.Score).ThenBy(x => x.Order))
            {
                var plain = Plain(x.Entry.Raw.Trim()).Replace("\n", "\n    ");
                if (!seen.Add(plain))
                    continue;
                // a search points to where to read, it is not the reading: a few short entries of each source
                if (lines.Count < (source.Key.StartsWith("api", StringComparison.Ordinal) ? 3 : 4) && total + lines.Count < 18)
                    lines.Add("  " + Short(plain, 220));
                else
                    left++;
            }
            if (lines.Count == 0)
                continue;
            total += lines.Count;
            var more = source.Key switch { "help" or "this instrument" => "h", "api methods" => null, "api" => "ap", var topic => "h " + topic };
            var head = more == null ? (left > 0 ? $" ( {left} more: a narrower word )" : " ( for a script: ap )")
                : left > 0 ? $" ( {left} more: {more} )" : $" ( all of it: {more} )";
            text.Append('\n').Append(source.Key).Append(head).Append('\n').Append(string.Join('\n', lines)).Append('\n');
        }
        return text.ToString().TrimEnd();
    }

    static readonly Dictionary<string, string[]> Synonyms = new()
    {
        ["screenshot"] = ["picture"], ["image"] = ["picture"], ["png"] = ["picture"], ["export"] = ["save", "tape xlsx", "excel"],
        ["csv"] = ["save", "longrec"], ["xlsx"] = ["save", "tape xlsx", "excel"],
        ["good"] = ["sample", "collate"], ["golden"] = ["sample", "collate", "golden"], ["difference"] = ["collate", "cmp"],
    };

    // the cells of a row of a table are set apart by a dash; a | elsewhere is a choice of words ( on|off ) and stays
    static string Plain(string text)
    {
        var plain = text.Replace("\\|", "\u0001").Trim();
        if (plain.StartsWith('|'))
            plain = plain.Trim('|').Replace("|", " - ");
        return plain.Replace("`", "").Replace("**", "").Replace('\u0001', '|').Trim();
    }

    // ------------------------------------------------------------------------------------------- an answer to a word

    /// <summary>`h word ...`: all of the command whose code it is, a guide, the list, the API, else a search.</summary>
    internal static string Answer(IReadOnlyList<string> words, Context context)
    {
        var first = words.Count == 1 ? words[0].ToLowerInvariant() : "";
        return (first == "excel" ? "excel" : Codes.Name(first) ?? first) switch // fn, ap, gw are asked as functions, api, gateway are
        {
            "guide" => Welcome.Of(context),
            "functions" => Index(context),
            "api" => Chat.Value ? NoScripts : Tool.Api(context.Instrument, context.ScriptHead) + context.ApiExtras,
            "reference" => CommandReference.Told(),
            "conventions" => CommandReference.Conventions, // a section of the reference, no command
            var topic => (topic == "excel" && first != "excel" ? null : Topic(topic)) ?? Command(words, context) ?? Search(words, context),
        };
    }

    // `h ts`, `h ck i2`: a code, and further words only if the description of its command has them
    static string? Command(IReadOnlyList<string> words, Context context)
    {
        if (words.Count == 0 || Codes.Name(words[0]) is not { } name)
            return null;
        if (CommandReference.Help(name, context) is { } full)
            return words.Skip(1).All(w => full.Contains(w, StringComparison.OrdinalIgnoreCase)) ? full : null;
        if (words.Count > 1)
            return null;
        return CommandReference.Having(name) is { Length: > 0 } others
            ? $"{words[0]} ( {name} ): not a command of this instrument; it is one of {others}" + (Instead(name) is { } hint ? $". Here: {hint}" : "")
            : Line(name, context);
    }

    /// <summary>The text of GET /h and /h/word of the gateway: no instrument is asked, and nothing of this computer
    /// is told - no key, no path.</summary>
    internal static string Served(string path)
    {
        var context = new Context(ScriptHead: "#:project <AdHocScope>/common/tool/AdHocScope.csproj\n" +
            "// <AdHocScope>: the folder of the repository on this computer; `adhocscope ap` run there prints the lines with it in place\n" +
            "#:property RestoreAdditionalProjectSources=<AdHocScope>/common/csharp/obj/adhoc-crypto");
        var rest = path["/h".Length..].Trim('/');
        if (rest.Length > 0)
            return Answer([.. rest.Split([' ', '+', '/'], StringSplitOptions.RemoveEmptyEntries).Take(8)], context);
        return """
            An AdHocScope gateway: an oscilloscope is behind it. Commands run on this computer: adhocscope <code> ...
            Start there: `adhocscope h guide` ( the instrument, how to work with it ), then `adhocscope l`.
            What there is, over HTTP:
              /h/<word>   the words of `h`: a code ( /h/rc ), what to search ( /h/rise+time ), fn,
                          a guide ( advise, repair, car, analysis, diagnosis, gateway, manual, scenarios ), reference, ap

            """ + "\n" + Paths() + "\n\n" + Index(context);
    }

    /// <summary>Every HTTP path with what it takes and gives: that section of the guide of the gateway, one table for
    /// all who ask.</summary>
    static string Paths()
    {
        var guide = Guide("gateway")?.ReplaceLineEndings("\n") ?? "";
        var from = guide.IndexOf("\n## Every path", StringComparison.Ordinal);
        if (from < 0)
            return "";
        var to = guide.IndexOf("\n## ", from + 1, StringComparison.Ordinal);
        return guide[(from + 1)..(to < 0 ? guide.Length : to)].TrimEnd();
    }
}
