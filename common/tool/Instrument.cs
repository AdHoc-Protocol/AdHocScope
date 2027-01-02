// The instrument behind the gateway, whichever it is: its greeting names its link, and the class of that link drives it.
// What it can is its Profile; the help, the API text and the checks of settings follow it. Also the commands about data
// files and instruments, which need none connected.

using System.Reflection;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

public static class Instrument
{
    /// <summary>host:port of the gateway from what was given, or SCOPE_GATEWAY, or what us kept for this folder, or this
    /// computer's.</summary>
    internal static string Address(string? given)
    {
        var at = (string.IsNullOrWhiteSpace(given) ? Environment.GetEnvironmentVariable("SCOPE_GATEWAY") : given)?.Trim() ?? "";
        if (at.Length == 0)
            at = Remembered() ?? "";
        return int.TryParse(at, out var port) ? $"127.0.0.1:{port}" : at is "" or "auto" ? $"127.0.0.1:{GatewayPipe.Port}" : at;
    }

    // ---- us: the gateway of a folder, for a shell that keeps no variable from one call to the next

    static string Kept => Path.Combine(Scope.Folder, "gateway");

    static string? Remembered()
    {
        try
        {
            return File.Exists(Kept) && File.ReadAllText(Kept).Trim() is { Length: > 0 } at ? at : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The address that comes from us and nothing stronger; null: none does.</summary>
    internal static string? ByUse(string? given) =>
        string.IsNullOrWhiteSpace(given) && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SCOPE_GATEWAY")) && Remembered() != null ? Address(null) : null;

    /// <summary>us [host:port|port|off]</summary>
    internal static string Use(IReadOnlyList<string> words)
    {
        if (words.Count > 2)
            throw new ScopeException("us: one address", "us 192.168.1.5:8510, us 8661, us off");
        if (words.Count == 2)
        {
            if (words[1].Equals("off", StringComparison.OrdinalIgnoreCase))
                File.Delete(Kept);
            else
            {
                var split = words[1].LastIndexOf(':');
                if (!int.TryParse(words[1].AsSpan(split + 1), out var port) || port is <= 0 or > 65535 || words[1].Contains('/') || split == 0)
                    throw new ScopeException($"bad address {words[1]}", "host:port, or a port of this computer");
                Directory.CreateDirectory(Scope.Folder);
                File.WriteAllText(Kept, words[1]);
            }
        }

        var at = Address(null);
        var from = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SCOPE_GATEWAY")) ? "the variable SCOPE_GATEWAY, which is stronger than us" :
            Remembered() != null ? "kept by us for this folder; gateway= is stronger, us off forgets it" : "the usual one, nothing is kept";
        return $"commands go to the gateway at {at} ( {from} ){(GatewayPipe.Nobody(at) ? "; nothing listens there now" : "")}";
    }

    // the drivers by the id of the link the instrument opens with
    static readonly (Func<int> Link, Func<string, Gated> Make)[] Drivers =
    [
        (() => new org.unirail.AdHocScope.STM32G431Link.Connection().id, at => new Stm32G431(at)),
        (() => new org.unirail.AdHocScope.DSO510Link.Connection().id, at => new Dso510(at)),
        (() => new org.unirail.AdHocScope.STM32G474Link.Connection().id, at => new Stm32G474(at)),
        (() => new org.unirail.AdHocScope.STM32F103Link.Connection().id, at => new Stm32F103(at)),
        (() => new org.unirail.AdHocScope.DSO5012HLink.Connection().id, at => new Dso5012h(at)),
        (() => new org.unirail.AdHocScope.DSOTC3Link.Connection().id, at => new DsoTc3(at)),
        (() => new org.unirail.AdHocScope.DSO150Link.Connection().id, at => new Dso150(at)),
        (() => new org.unirail.AdHocScope.ZT703SLink.Connection().id, at => new Zt703s(at)),
        (() => new org.unirail.AdHocScope.Hantek2xx2Link.Connection().id, at => new Hantek2xx2(at)),
        (() => new org.unirail.AdHocScope.FNIRSI1013DLink.Connection().id, at => new F1013d(at)),
        (() => new org.unirail.AdHocScope.FNIRSI2C23TLink.Connection().id, at => new F2c23t(at)),
        (() => new org.unirail.AdHocScope.FNIRSI2C53TLink.Connection().id, at => new F2c53t(at)),
        (() => new org.unirail.AdHocScope.VDS3102Link.Connection().id, at => new Vds3102(at)),
    ];

    /// <summary>Joins the gateway and gives the instrument behind it. gateway: "" - this computer's; host:port.</summary>
    public static Gated Open(string? gateway = null)
    {
        var at = Address(gateway);
        int id;
        using (var pipe = new GatewayPipe(at, "/i"))
            id = pipe.Greeting();
        foreach (var (link, make) in Drivers)
            if (link() == id)
                return make(at);
        var name = LinkNames().FirstOrDefault(n => n.Id == id).Name ?? $"link {id}";
        throw new ScopeException($"the gateway has {name}: the AI access does not drive it yet",
            "it drives " + string.Join(", ", Drivers.Select(d => LinkNames().First(n => n.Id == d.Link()).Name)) +
            "; its recordings and data files still open ( wh, m file=... )");
    }

    /// <summary>The class of one instrument, for what only it has: Open&lt;Stm32G431&gt;().</summary>
    public static T Open<T>(string? gateway = null) where T : Gated
    {
        var scope = Open(gateway);
        if (scope is T of)
            return of;
        var what = scope.Profile.Instrument;
        scope.Dispose();
        throw new ScopeException($"the gateway has {what}, not {typeof(T).Name}");
    }

    static IEnumerable<(int Id, string Name)> LinkNames()
    {
        foreach (var type in typeof(Packs.Signature).Assembly.GetTypes())
            if (type is { Name: "Connection", Namespace: { } space } && space.EndsWith("Link", StringComparison.Ordinal) && space.StartsWith("org.unirail.AdHocScope.", StringComparison.Ordinal))
            {
                var connection = Activator.CreateInstance(type)!;
                var id = (int)Convert.ChangeType(type.GetField("id")?.GetValue(connection) ?? type.GetProperty("id")!.GetValue(connection)!, typeof(int));
                yield return (id, space["org.unirail.AdHocScope.".Length..^"Link".Length]);
            }
    }

    // ------------------------------------------------------------------------------------------- data files, instruments

    /// <summary>`what file.adh`: which instrument wrote a data file, and what it holds.</summary>
    internal static void What(string path)
    {
        if (!File.Exists(Scope.Local(path)))
            throw new ScopeException($"no file {path}");
        if (SettingsReport.Of(path) is { } settings)
        {
            Console.WriteLine(settings);
            return;
        }
        if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            Table(path);
            return;
        }
        using var from = File.OpenRead(path);
        var file = CommonFile.Parse(from);
        var mine = file.Signature!.instrument == "a capture of the computer"; // sa, mx, a table: its header tells nothing
        if (!mine || !file.Sampled)
            Console.WriteLine(file);
        if (file.Sampled) // what is in it: the samples, the rate, the length, the levels
        {
            var c = FullRecord.Read(path) ?? file.ToCapture();
            c.Name = Path.GetFileName(path);
            Console.WriteLine(c);
            if (mine)
                Console.WriteLine($"a capture kept by this program; read it with file={path}");
        }
        if (ConstantsOf(file.Signature!.instrument) is { } set)
            Console.WriteLine($"what it can: im {set.Name}");
    }

    // wh of a table: what reading it gives, so that no rows are read to learn it
    static void Table(string path)
    {
        Capture c;
        try
        {
            c = Csv.Read(path);
        }
        catch (ScopeException e) when (e.Message.Contains("give fs="))
        {
            c = Csv.Read(path, 1);
            Console.WriteLine($"a table of numbers without a time column: {c.Count} rows, inputs {string.Join(' ', c.Channels.Select(x => x.Name))}; read it with file={path} fs=<samples a second>");
            if (Csv.About(c) is { } more)
                Console.WriteLine("NOTE: " + more);
            return;
        }
        if (Csv.About(c) is { } note)
            Console.WriteLine("NOTE: " + note);
        Console.WriteLine(c);
        Console.WriteLine($"a table of numbers; read it with file={path} ( m, wv, ua ... )");
    }

    // the constants of the description, a set per instrument ( Viewer.Instruments in the description ): nothing here knows them by name
    static Type[] Sets => [.. typeof(Packs.Viewer_.Instruments).GetNestedTypes().OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)];

    static object? Value(Type set, string field) => set.GetField(field, BindingFlags.Public | BindingFlags.Static)?.GetValue(null);

    /// <summary>The set of constants of the instrument of that name, null - the description has none.</summary>
    internal static Type? ConstantsOf(string instrument) => Sets.FirstOrDefault(s => Value(s, "INSTRUMENT") as string == instrument);

    /// <summary>`instruments [name]`: the instruments of this repository, what one of them can.</summary>
    internal static string List(string? name)
    {
        if (name == null)
            return string.Join('\n', Sets.Select(s => $"{s.Name,-14}{Value(s, "INSTRUMENT")}"));
        var set = Sets.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ??
                  throw new ScopeException($"no instrument {name}", "see: im");
        return Described(set);
    }

    // what it can, as one reads it: by its driver where the program has one ( the ranges, the words of set, the commands
    // of its own ), with units, nothing empty
    static string Described(Type set)
    {
        var text = new List<string>();
        var driver = typeof(Scope).Assembly.GetTypes().FirstOrDefault(t => t.IsSubclassOf(typeof(Scope)) && !t.IsAbstract &&
            t.Name.Equals(set.Name, StringComparison.OrdinalIgnoreCase));
        var make = driver?.GetConstructors().FirstOrDefault(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..] all && all.Skip(1).All(p => p.HasDefaultValue));
        using var scope = (Scope?)make?.Invoke([.. make.GetParameters().Select((p, i) => i == 0 ? "127.0.0.1:1" : p.DefaultValue)]); // nobody is asked
        if (scope != null)
        {
            text.Add(scope.Profile.ToString());
            if (Value(set, "DIVISIONS_X") is int across && Value(set, "DIVISIONS_Y") is int up)
                text.Add($"screen: {across} x {up} divisions");
            if (Value(set, "RECORD_LENGTHS") is uint[] lengths && lengths.Length > 0)
                text.Add("record lengths: " + string.Join(' ', lengths.Select(n => n >= 1_000_000 ? $"{n / 1e6:0.#}M" : n >= 1000 ? $"{n / 1e3:0.#}k" : n.ToString())));
            text.Add("set:\n  " + scope.Profile.SettingsHelp().Replace("\n", "\n  "));
            if (scope.TriggerKinds.Length > 0)
                text.Add("trigger kinds: " + scope.TriggerKinds);
            var own = Discover.Own(Discover.Context.Of(scope)).Where(n => !n.StartsWith("factory ")).ToList(); // the factory adjustment: h y
            if (own.Count > 0)
                text.Add("commands of its own ( h <code> ): " + string.Join(", ", own.Select(n => $"{Codes.Of(n)} {n}")));
            return string.Join('\n', text);
        }
        foreach (var field in set.GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            var value = field.GetValue(null);
            var name = field.Name.ToLowerInvariant().Replace('_', ' ');
            if (value is System.Collections.IEnumerable list and not string)
            {
                var items = list.Cast<object>().Select(x => field.Name switch
                {
                    "PS_PER_DIV" => Units.Si(Convert.ToDouble(x) * 1e-12, "s", 3),
                    "UV_PER_DIV" => Units.Si(Convert.ToDouble(x) * 1e-6, "V", 3),
                    _ => x is "" ? "-" : x.ToString(),
                }).ToList();
                if (items.Count > 0)
                    text.Add($"{(field.Name == "PS_PER_DIV" ? "time/div" : field.Name == "UV_PER_DIV" ? "volts/div" : name)}: {string.Join(' ', items)}");
            }
            else if (value is not (null or false or 0 or "" or 0L or 0u))
                text.Add(value is true ? name : $"{name}: {value}");
        }
        return string.Join('\n', text);
    }
}

/// <summary>Where no instrument is needed or there is none: files are read and written, the rest says why it can not.</summary>
internal sealed partial class NoInstrument(ScopeException why) : Scope
{
    public override Limits Limits => throw why;
    public override Profile Profile => throw why;
    public override ScopeException? Absent => why;
    public override string Info() => throw why;
    public override string State() => throw why;
    protected override void Apply(Setup setup) => throw why;
    protected override Capture? Take(double waitSeconds) => throw why;
    protected override Capture Force() => throw why;
    protected override void Write(Stream to, Capture capture) => DataFiles.Write(to, capture, "a capture of the computer");
    public override History LoadHistory(string name) => Recordings.Local(name) ?? throw new ScopeException($"no recording or capture {name}", "see: fi");
    protected override Capture Read(Stream from) => CommonFile.Parse(from).ToCapture();
    // every command of an instrument, whichever it is: without this a driver's command is "not a command" of nothing
    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv) => throw why;
    public override Capture Record(double seconds, double? rate = null) => throw why;
    public override string? ShowPlaces(IReadOnlyList<Place> places, string text, Capture on) => "mark: nothing is shown: " + why.Message;
    public override void Dispose() { }
}
