// Every command in full, for `h <code>`: REFERENCE.md, built into the tool. What depends on the instrument is
// its part of a section ( "## name @Driver" ) and, for `set`, the keys its profile takes.

using System.Text;

namespace AdHocScope;

static class CommandReference
{
    sealed record Section(string[] Names, string[] For, string Body);

    // the text of REFERENCE.md, with what the code tells put in
    static readonly string Text = Load();
    static readonly List<Section> sections = Parse(Text);

    static readonly Dictionary<string, string> Called = new()
    {
        ["Dso150"] = "DSO-150", ["Dso510"] = "DSO-510", ["Dso5012h"] = "DSO5012H", ["DsoTc3"] = "DSO-TC3", ["F1013d"] = "FNIRSI-1013D",
        ["F2c23t"] = "FNIRSI-2C23T", ["F2c53t"] = "FNIRSI-2C53T", ["Hantek2xx2"] = "Hantek 2xx2", ["Stm32F103"] = "STM32F103",
        ["Stm32G4"] = "STM32G431 / G474", ["Zt703s"] = "ZT-703S",
    };

    static string Load()
    {
        using var stream = typeof(CommandReference).Assembly.GetManifestResourceStream("REFERENCE.md")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").Replace("{rules}", Rules.Grammar.ReplaceLineEndings("\n"));
    }

    static List<Section> Parse(string text)
    {
        var found = new List<Section>();
        string[]? head = null;
        var body = new StringBuilder();
        foreach (var line in text.Split('\n').Append("## "))
            if (line.StartsWith("## "))
            {
                if (head != null)
                    found.Add(new Section([.. head.Where(w => w[0] != '@').Select(w => w.Replace('_', ' '))], head.FirstOrDefault(w => w[0] == '@')?[1..].Split(',') ?? [], body.ToString().TrimEnd()));
                head = line[3..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                body.Clear();
            }
            else
                body.Append(line).Append('\n');
        return found;
    }

    // the decoders whose answer takes the narrowing keys ( Filters ), by their names
    static readonly HashSet<string> Narrowed =
    [
        "uart", "i2c", "spi", "can", "onewire", "ir", "lin", "dmx", "modbus", "nmea", "swd", "mdio", "i2s", "sbus", "crsf", "dshot", "servo", "dht", "wiegand", "ps2",
        "midi", "jtag", "usb", "rc5", "parallel", "bits", "ws2812", "eth", "kline", "j1850", "sent", "psi5", "pwm", "obd", "smbus", "usbpd", "cec", "flexray",
    ];

    static bool Of(Section s, Type? driver)
    {
        for (var t = driver; t != null; t = t.BaseType)
            if (s.For.Contains(t.Name))
                return true;
        return false;
    }

    /// <summary>The instrument of the driver has something of its own to say about the command.</summary>
    internal static bool Own(string name, Type? driver) => sections.Any(s => s.Names.Contains(name) && Of(s, driver));

    /// <summary>Name and text of every section that holds for the instrument of the driver.</summary>
    internal static IEnumerable<(string Name, string Body)> All(Type? driver) =>
        sections.Where(s => s.For.Length == 0 || Of(s, driver)).Select(s => (s.Names[0], s.Body));

    // the entries of the instrument's own list that are about the command: a command added with a line there only
    static List<string> Listed(string name, string extras) =>
        [.. Discover.Lines(extras, "this instrument").Select(e => e.Raw).Where(raw =>
        {
            var line = raw.Split('\n')[0].Replace("  /  ", " / ");
            var gap = line.IndexOf("  ", StringComparison.Ordinal);
            return (gap < 0 ? line : line[..gap]).Split(" / ").Any(use => use.Split(' ')[0] == Codes.Of(name));
        })];

    // the words a section may stand under: the names of the command and, of a command of a command that has no section of
    // its own ( "## job_view" ), of the one it is of
    static HashSet<string> Under(string name)
    {
        var own = Codes.Same(name).ToList();
        return name.Contains(' ') && sections.Any(s => s.Names.Any(own.Contains))
            ? [.. own]
            : [.. own.Append(name.Split(' ')[0]).SelectMany(Codes.Same)];
    }

    /// <summary>All there is about one command, as the instrument of the gateway takes it; null: no such command here.</summary>
    internal static string? Help(string name, Discover.Context context)
    {
        var under = Under(name);
        var found = sections.Where(s => s.Names.Any(under.Contains)).ToList();
        var common = found.Where(s => s.For.Length == 0).ToList();
        var particular = found.Where(s => s.For.Length > 0).ToList();
        var driver = context.Driver;
        var own = particular.Where(s => Of(s, driver)).ToList();
        var listed = Listed(name, context.Extras);
        if (common.Count == 0 && own.Count == 0 && listed.Count == 0 && (driver != null || particular.Count == 0))
            return null;

        var parts = common.Select(s => s.Body).ToList();
        if (common.Count > 0 && Narrowed.Contains(name))
            parts.Add("Also: grep=text since=<time> until=<time> errors=on limit=N list=on narrow the answer.");
        var p = context.Instrument;
        if (name == "set" && p != null)
            parts.Add($"As {p.Instrument} takes them:\n  " + p.SettingsHelp().Replace("\n", "\n  "));
        if (p != null && common.Count > 0 && Discover.Cannot(name, context) is { } cannot)
            parts.Add($"{p.Instrument} can not take that from its own inputs: {cannot}. file= and kept captures still work.");
        if (driver != null)
        {
            var mine = own.Select(s => s.Body).ToList();
            // the list of the instrument holds the numbers of the chip, and what has no section of its own yet
            if (own.Count == 0 || driver.BaseType?.Name == "Stm32G4")
                mine.AddRange(listed);
            if (mine.Count > 0)
                parts.Add((common.Count > 0 ? $"On {p?.Instrument ?? driver.Name}:\n" : "") + string.Join('\n', mine));
        }
        else if (particular.Count > 0)
        {
            // no instrument is asked: each that has its own, unless they are too many to be of use
            var labels = particular.Select(s => string.Join(", ", s.For.Select(f => Called.GetValueOrDefault(f, f)))).ToList();
            if (common.Count > 0 && particular.Count > 4)
                parts.Add($"Differs on {string.Join(", ", labels.SelectMany(l => l.Split(", ")).Distinct())}: told with that instrument connected.");
            else
                parts.AddRange(particular.Select((s, i) => $"On {labels[i]}:\n{s.Body}"));
        }

        var told = string.Join("\n\n", parts);
        return $"{Codes.Of(name)}  {name}\n" + (name.StartsWith("factory ", StringComparison.Ordinal) ? One(told, Codes.Of(name)) : told);
    }

    // of one factory order: the warning that holds for all of them and its own lines, not the other orders
    static string One(string section, string code)
    {
        static bool Order(string line) => line.Length > 2 && line[0] == 'y' && line[2] == ' ';
        var lines = section.Split('\n');
        var head = lines.TakeWhile(l => !Order(l));
        var own = lines.SkipWhile(l => !l.StartsWith(code + " ", StringComparison.Ordinal)).ToList();
        return own.Count == 0 ? section : string.Join('\n', head.Concat(own.Take(1)).Concat(own.Skip(1).TakeWhile(l => !Order(l))));
    }

    /// <summary>Units, sources, files, exit codes: `h conventions`.</summary>
    internal static string Conventions => sections.First(s => s.Names[0] == "conventions").Body;

    /// <summary>The whole reference, each section under the codes and names of its commands.</summary>
    internal static string Told() => string.Join("\n\n", sections.Select(s =>
        "## " + string.Join(", ", s.Names.Select(n => Codes.All.TryGetValue(n, out var code) ? $"{code} {n}" : n)) +
        (s.For.Length > 0 ? $"   ( {string.Join(", ", s.For.Select(f => Called.GetValueOrDefault(f, f)))} )" : "") + "\n" + s.Body));

    /// <summary>The instruments that have the command; "": none says so.</summary>
    internal static string Having(string name)
    {
        var under = Under(name);
        return string.Join(", ", sections.Where(s => s.Names.Any(under.Contains)).SelectMany(s => s.For).Select(f => Called.GetValueOrDefault(f, f)).Distinct());
    }
}
