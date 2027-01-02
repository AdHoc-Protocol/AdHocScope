// A job: the repair of one board or one car, as the AI and the person at the bench carry it on. The person adds photos
// ( of a board, an engine bay, a connector, a wiring diagram ) on the page /j of the gateway; the AI looks at them, marks
// on them where to put which probe and says what to do; the person does it and answers; the AI measures and keeps what
// each point showed. The state is one folder of the captures, job/, owned by the gateway: every command runs there, so the
// page, a chat over MCP and a command line see one job. Commands: jb ja jv jm jq jw jr ( h <code> ); method: h repair,
// h car. What the person sends is told in one line under every reply until jw has read it ( Notice ).

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AdHocScope;

internal sealed class JobData
{
    public string Title { get; set; } = "";
    /// <summary>board or car.</summary>
    public string Kind { get; set; } = "board";
    /// <summary>Raised by every change: the page redraws when it differs from what it has.</summary>
    public int Version { get; set; }
    public List<JobPhoto> Photos { get; set; } = [];
    public List<JobStep> Steps { get; set; } = [];
    /// <summary>What the person sent from the page, oldest first.</summary>
    public List<JobAnswer> Answers { get; set; } = [];
    public List<JobPoint> Points { get; set; } = [];
    /// <summary>Points of the photos with names, marked by the name: jm name=BAT+, the pins of jm pins.</summary>
    public List<JobPlace> Places { get; set; } = [];
    /// <summary>The last note of the AI ( nt ): the person may have this page open and no other.</summary>
    public string? Note { get; set; }
    /// <summary>What was wrong and what was done, for the report.</summary>
    public string? Conclusion { get; set; }
    public int Views { get; set; }
    /// <summary>Changes when another job takes the folder: the page forgets the pictures it holds, their ids repeat.</summary>
    public string Born { get; set; } = "";
}

internal sealed class JobPhoto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Told { get; set; }
}

internal sealed class JobStep
{
    public int N { get; set; }
    public string Text { get; set; } = "";
    public List<JobMark> Marks { get; set; } = [];
}

/// <summary>Coordinates are pixels of the photo. Role: ch1, ch2 - where the tip of that probe goes; gnd - the ground
/// clip; look - something to look at. X2, Y2: the far corner of a box; FromX, FromY: the tail of an arrow.</summary>
internal sealed class JobMark
{
    /// <summary>Its number in the step, for jm off n.</summary>
    public int N { get; set; }
    public string Photo { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double? X2 { get; set; }
    public double? Y2 { get; set; }
    public double? FromX { get; set; }
    public double? FromY { get; set; }
    public string Role { get; set; } = "look";
    public string? Say { get; set; }
    /// <summary>The named point it was put on; null: given by numbers.</summary>
    public string? Name { get; set; }
}

internal sealed class JobPlace
{
    public string Name { get; set; } = "";
    public string Photo { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>The connector it is a pin of ( jm pins ); null: a point by itself.</summary>
    public string? Group { get; set; }
}

/// <summary>Verdict: done, cant ( cannot do it ), unsure, note ( a word that closes no step ).</summary>
internal sealed class JobAnswer
{
    public int Step { get; set; }
    public string Verdict { get; set; } = "done";
    public string? Text { get; set; }
    public List<JobTap> Taps { get; set; } = [];
    public string At { get; set; } = "";
    /// <summary>UTC ticks: which captures were taken with the probes of this answer ( fi ).</summary>
    public long When { get; set; }
    public bool Read { get; set; }
}

internal sealed class JobTap
{
    public string Photo { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
}

/// <summary>What one test point showed. Verdict: ok, bad, fixed ( replaced or repaired ), ? ( not judged yet ).</summary>
internal sealed class JobPoint
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Verdict { get; set; } = "?";
    public string? Photo { get; set; }
    public double? X { get; set; }
    public double? Y { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(JobData))]
internal sealed partial class JobJson : JsonSerializerContext;

internal static partial class Jobs
{
    /// <summary>This process is the gateway: the commands run here. Elsewhere they are sent to the gateway.</summary>
    public static bool Hosted;
    /// <summary>Where the person opens the page; set by the gateway.</summary>
    public static string Page = "http://127.0.0.1:8510/j";

    static readonly object sync = new();
    static JobData? data;
    static string? loadedFrom;

    static string Folder => Path.Combine(Scope.Folder, "job");
    static string StateFile => Path.Combine(Folder, "job.json");

    static readonly string[] Codes_ = ["jb", "ja", "jv", "jm", "jq", "jw", "jr"];

    public static bool Is(string word) => Codes_.Contains(word.ToLowerInvariant());

    static JobData Data
    {
        get
        {
            var from = Path.GetFullPath(StateFile);
            if (data == null || loadedFrom != from)
            {
                loadedFrom = from;
                data = File.Exists(StateFile)
                    ? JsonSerializer.Deserialize(File.ReadAllText(StateFile), JobJson.Default.JobData) ?? new JobData()
                    : new JobData();
            }

            return data;
        }
    }

    static void Save()
    {
        Data.Version++;
        Directory.CreateDirectory(Folder);
        var temporary = StateFile + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(Data, JobJson.Default.JobData));
        File.Move(temporary, StateFile, true);
    }

    static string Shown(string path) => Path.GetFullPath(path).Replace('\\', '/');

    static string N(double v) => Math.Round(v).ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------------------------------- the commands

    /// <summary>One command line: words[0] its code. Gives the exit code and what it tells.</summary>
    public static (int Code, string Text) Run(IReadOnlyList<string> words)
    {
        var code = words[0].ToLowerInvariant();
        var args = new List<string>();
        var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // jq and jr take free text, where "ripple=400mV" is a value and no argument: only their own keys are keys there
        // ( jq looks at its own itself, Ask: a key there is one only when its value is a place )
        string[]? keys = code switch { "jq" => [], "jr" => ["v", "on"], _ => null };
        foreach (var word in words.Skip(1))
        {
            var at = word.IndexOf('=');
            if (at > 0 && word[..at].All(char.IsAsciiLetterOrDigit) && (keys == null || keys.Contains(word[..at].ToLowerInvariant())))
                kv[word[..at]] = word[(at + 1)..];
            else
                args.Add(word);
        }

        string? Take(string key) => kv.Remove(key, out var v) ? v : null;
        try
        {
            var told = code switch
            {
                "jb" => State(args, Take),
                "ja" => Add(args, Take),
                "jv" => View(args, Take),
                "jm" => Mark(args, Take),
                "jq" => Ask(args),
                "jw" => Wait(Take),
                _ => Record(args, Take),
            };
            if (kv.Count > 0)
                told += "\nwarning: not understood, ignored: " + string.Join(' ', kv.Select(p => $"{p.Key}={p.Value}"));
            return (0, told);
        }
        catch (ScopeException e)
        {
            return (1, "error: " + e.Message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return (1, "error: the job folder: " + e.Message);
        }
    }

    const string Ways = "jb, jb title=\"...\" [kind=car], jb new=yes title=\"...\", jb report [note=\"...\"], jb list, jb open=job-<date>";

    static string State(List<string> args, Func<string, string?> take)
    {
        lock (sync)
        {
            var title = take("title");
            var kind = take("kind")?.ToLowerInvariant();
            var fresh = take("new")?.ToLowerInvariant();
            var open = take("open");
            if (kind is not (null or "board" or "car"))
                throw new ScopeException($"bad value kind={kind}", "kind=board|car");
            if (fresh is not (null or "yes" or "no"))
                throw new ScopeException($"bad value new={fresh}", "jb new=yes title=\"...\"");
            if (title is { Length: 0 })
                throw new ScopeException("title= is empty", "jb title=\"what is broken\"");
            var alone = title == null && kind == null && fresh == null;
            if (args is ["list"] && alone && open == null)
                return Listed();
            if (args is ["report"] && alone && open == null)
                return Finished(take("note"));
            if (args.Count > 0)
                throw new ScopeException($"jb: not understood: {string.Join(' ', args)}", Ways);
            var lead = "";
            if (open != null)
            {
                if (!alone)
                    throw new ScopeException("jb open= goes alone", "jb open=job-<date>; jb list names them");
                lead = Reopen(open);
            }
            else if (fresh == "yes")
                lead = New(title ?? throw new ScopeException("jb new=yes: give title=", "jb new=yes title=\"no power\""), kind ?? "board");
            else if (title != null || kind != null)
            {
                var d = Data;
                if (!Any(d))
                    lead = New(title ?? throw new ScopeException("no job to change yet", "jb title=\"what is broken\" [kind=car]"), kind ?? "board");
                else // never a new job by a title alone: the photos of the person would be left behind
                {
                    (d.Title, d.Kind) = (title ?? d.Title, kind ?? d.Kind);
                    Save();
                    lead = "the same job under this name, its photos, steps and points stay ( another board or car: jb new=yes title=\"...\" )\n";
                }
            }

            return lead + Report(Data);
        }
    }

    static bool Any(JobData d) => d.Title.Length > 0 || d.Photos.Count > 0 || d.Steps.Count > 0 || d.Points.Count > 0 || d.Answers.Count > 0;

    static string Report(JobData d)
    {
        if (!Any(d))
            return $"no job yet. Start one: jb title=\"what is broken\" [kind=car]; then ask the person to open {Page} and add photos. " +
                   "Method: h repair, h car" + (Kept().Any() ? "; earlier jobs: jb list" : "") +
                   (Facts.All() is { Count: > 0 } found ? "\nfound so far: " + string.Join("; ", found.Select(f => $"{f.Key} {f.Value} ( {f.From} )")) : "");
        var text = new StringBuilder($"job \"{d.Title}\" ( {d.Kind} ); the person's page: {Page}");
        text.Append("\nphotos: ").Append(d.Photos.Count == 0 ? "none yet - the person adds them on the page" :
            string.Join("; ", d.Photos.Select(p => $"{p.Id} \"{p.Name}\" {p.Width}x{p.Height}{(p.Told ? "" : " ( new )")}")));
        // listed here is told: jw does not announce it again
        if (d.Photos.Exists(p => !p.Told))
        {
            foreach (var p in d.Photos)
                p.Told = true;
            Save();
        }

        if (d.Places.Count > 0)
            text.Append("\nnamed points: ").Append(Named(d));
        if (Probes(d, DateTime.MaxValue) is { } probes)
            text.Append("\nprobes now ( marks of the steps answered done ): ").Append(probes);
        if (Open(d) is { } step)
            text.Append(step.Text.Length == 0 ? $"\nstep {step.N} ( not sent: jq \"...\" shows it to the person )" :
                $"\nstep {step.N} ( waiting for the person ): {step.Text}").Append(Marks(step));
        // the person's words stay after jw has read them: a context lost does not lose them
        foreach (var a in d.Answers.TakeLast(3))
            text.Append($"\n{a.At} {(a.Step > 0 ? $"step {a.Step}: " : "")}{(a.Verdict == "note" ? "wrote" : a.Verdict)}{(a.Text is { Length: > 0 } said ? $" \"{(said.Length > 160 ? said[..160] + "..." : said).ReplaceLineEndings(" ")}\"" : "")}{(a.Read ? "" : " ( new: jw )")}");
        if (d.Points.Count > 0)
        {
            text.Append("\npoints measured:");
            foreach (var p in d.Points)
                text.Append($"\n  {p.Name} = {p.Value}  [{p.Verdict}]");
        }
        // what the analyses have found once: not to be found out again
        if (Facts.All() is { Count: > 0 } facts)
            text.Append("\nfound so far: ").Append(string.Join("; ", facts.Select(f => $"{f.Key} {f.Value} ( {f.From} )")));

        return text.ToString();
    }

    // ---- the jobs kept: job-<date> beside the folder of the present one

    static IEnumerable<string> Kept() => Directory.Exists(Scope.Folder)
        ? Directory.GetDirectories(Scope.Folder, "job-*").Where(f => File.Exists(Path.Combine(f, "job.json"))).OrderByDescending(Path.GetFileName)
        : [];

    static JobData Read(string folder) =>
        JsonSerializer.Deserialize(File.ReadAllText(Path.Combine(folder, "job.json")), JobJson.Default.JobData) ?? new JobData();

    static string Counted(JobData d) => $"\"{d.Title}\" ( {d.Kind} ), photos: {d.Photos.Count}, steps: {d.Steps.Count}, points: {d.Points.Count}";

    static string Listed()
    {
        var text = new StringBuilder(Any(Data) ? "the present job: " + Counted(Data) : "no present job");
        foreach (var folder in Kept())
        {
            string told;
            try
            {
                told = Counted(Read(folder));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                told = "( not readable )";
            }

            text.Append($"\n{Path.GetFileName(folder)}  {told}");
        }

        return text.Append(Kept().Any() ? "\ntake one up again: jb open=job-<date>" : "\nno job is kept").ToString();
    }

    // the folder of the present job under a name of its own; nothing of it is removed
    static string Keep()
    {
        var kept = $"{Folder}-{DateTime.Now:yyyyMMdd-HHmmss}";
        for (var i = 2; Directory.Exists(kept); i++)
            kept = $"{Folder}-{DateTime.Now:yyyyMMdd-HHmmss}-{i}";
        Directory.Move(Folder, kept);
        return Path.GetFileName(kept);
    }

    // data is what stands in the folder from now on; before: the version the page has, it must see another
    static void Becomes(JobData taken, int before)
    {
        taken.Version = Math.Max(taken.Version, before);
        taken.Born = DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture);
        (data, loadedFrom, decoded) = (taken, Path.GetFullPath(StateFile), null);
        Save();
    }

    static string New(string title, string kind)
    {
        var (old, before) = (Data, Data.Version);
        var said = "";
        if (Directory.Exists(Folder) && Any(old))
        {
            var name = Keep();
            said = $"the job before is kept as {name}: {Counted(old)} ( back: jb open={name} )\n";
        }

        Becomes(new JobData { Title = title, Kind = kind }, before);
        return said;
    }

    static string Reopen(string name)
    {
        var from = Path.Combine(Scope.Folder, name);
        if (!name.StartsWith("job-", StringComparison.Ordinal) || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ||
            !File.Exists(Path.Combine(from, "job.json")))
            throw new ScopeException($"no kept job {name}", "jb list");
        var back = Read(from); // before anything moves: a broken one must not displace the present job
        var (old, before) = (Data, Data.Version);
        var said = "";
        if (Directory.Exists(Folder))
        {
            var kept = Keep();
            said = Any(old) ? $"the job before is kept as {kept}: {Counted(old)}\n" : "";
        }

        Directory.Move(from, Folder);
        Becomes(back, before);
        return said;
    }

    static string Add(List<string> args, Func<string, string?> take)
    {
        if (args.Count != 1)
            throw new ScopeException("ja: give one picture file", $"ja board.png name=top; other formats: the person adds them on {Page}");
        var path = Scope.Local(Scope.Found(args[0], any: true) ?? args[0]);
        if (!File.Exists(path))
            throw new ScopeException($"no file {args[0]}", "ja takes a .png of this computer");
        var photo = AddPhoto(take("name") ?? Path.GetFileNameWithoutExtension(path), File.ReadAllBytes(path), own: true);
        return $"added {photo.Id} \"{photo.Name}\" {photo.Width}x{photo.Height}; look: jv {photo.Id}";
    }

    /// <summary>A photo the person or a command gave, as a PNG; its full size JPEG for the page is made with it. own: the
    /// AI added it itself, jw and the notice do not tell it.</summary>
    public static JobPhoto AddPhoto(string name, byte[] png, bool own = false)
    {
        var picture = Picture.FromPng(png);
        var jpeg = picture.ToJpeg();
        lock (sync)
        {
            var d = Data;
            var n = d.Photos.Count + 1;
            while (File.Exists(Path.Combine(Folder, $"p{n}.png")))
                n++;
            var photo = new JobPhoto { Told = own, Id = $"p{n}", Name = name.Length > 60 ? name[..60] : name, Width = picture.Width, Height = picture.Height };
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(Path.Combine(Folder, photo.Id + ".png"), png);
            File.WriteAllBytes(Path.Combine(Folder, photo.Id + ".jpg"), jpeg);
            d.Photos.Add(photo);
            Save();
            return photo;
        }
    }

    static JobPhoto PhotoOf(JobData d, string id) =>
        d.Photos.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase) || p.Name.Equals(id, StringComparison.OrdinalIgnoreCase))
        ?? throw new ScopeException($"no photo {id}", d.Photos.Count == 0 ? $"none yet: the person adds them on {Page}" : "jb lists them: " + string.Join(' ', d.Photos.Select(p => p.Id)));

    static (double X, double Y) Spot(string text, JobPhoto photo, string key)
    {
        var parts = text.Split(',');
        if (parts.Length != 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            throw new ScopeException($"bad {key} {text}", "x,y in pixels of the photo, for example 812,440");
        if (x < 0 || y < 0 || x > photo.Width || y > photo.Height)
            throw new ScopeException($"{key} {text} is outside {photo.Id} ( {photo.Width}x{photo.Height} )", "take the coordinates from the grid of jv");
        return (x, y);
    }

    // ---- where the probes are: the last mark of each in the steps the person has answered done

    static string? Probes(JobData d, DateTime until)
    {
        var at = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var answer in d.Answers.Where(a => a.Verdict == "done" && a.When <= until.Ticks))
            foreach (var mark in d.Steps.FirstOrDefault(s => s.N == answer.Step)?.Marks ?? [])
                if (mark.Role != "look")
                    at[mark.Role] = mark.Name ?? $"{mark.Photo}:{N(mark.X)},{N(mark.Y)}";
        return at.Count == 0 ? null : string.Join(' ', at.Select(p => $"{p.Key}={p.Value}"));
    }

    /// <summary>The probes of the job as they were at a time ( UTC ), for the list of the captures; null: not known.</summary>
    public static string? ProbesAt(DateTime time)
    {
        try
        {
            lock (sync)
                return File.Exists(StateFile) ? Probes(Data, time) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null; // the list of the captures is told without them
        }
    }

    /// <summary>The person has answered done after that time ( UTC ): the probes may be elsewhere now, a capture from
    /// before is not of them.</summary>
    public static bool MovedSince(DateTime time)
    {
        try
        {
            lock (sync)
            {
                if (!File.Exists(StateFile))
                    return false;
                if (!Hosted)
                    data = null; // the gateway writes it
                return Data.Answers.Any(a => a.Verdict == "done" && a.When > time.Ticks);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    // ---- the picture the AI looks at

    static (string Id, long Written, Picture Picture)? decoded; // the last photo read: a few crops of one are asked in a row

    static Picture Pixels(JobPhoto photo)
    {
        var path = Path.Combine(Folder, photo.Id + ".png");
        var written = File.GetLastWriteTimeUtc(path).Ticks;
        if (decoded is not { } kept || kept.Id != Shown(path) || kept.Written != written)
            decoded = (Shown(path), written, Picture.FromPng(File.ReadAllBytes(path)));
        return decoded.Value.Picture;
    }

    static readonly Dictionary<string, (uint Back, uint Ink, string Name)> Roles = new()
    {
        ["ch1"] = (0xFFD21F, 0x000000, "CH1"), ["ch2"] = (0x3DE0E8, 0x000000, "CH2"),
        ["gnd"] = (0x202020, 0xFFFFFF, "GND"), ["look"] = (0xFF5AD0, 0x000000, "LOOK"),
    };

    static string View(List<string> args, Func<string, string?> take)
    {
        lock (sync)
        {
            var d = Data;
            if (args.Count != 1)
                throw new ScopeException("jv: give a photo", "jv p1 ( all of it ), jv p1 at=812,440 size=400 ( a part, enlarged )");
            var photo = PhotoOf(d, args[0]);
            photo.Told = true;
            var at = take("at");
            var size = take("size");
            var grid = take("grid")?.ToLowerInvariant() != "off";
            var marks = take("marks")?.ToLowerInvariant() != "off";
            double x0 = 0, y0 = 0, w = photo.Width, h = photo.Height;
            int outWidth, outHeight;
            if (at != null || size != null)
            {
                var side = size != null && double.TryParse(size, CultureInfo.InvariantCulture, out var s) && s >= 20 ? s
                    : size != null ? throw new ScopeException($"bad value size={size}", "the side of the part in photo pixels, 20 or more")
                    : Math.Max(200, Math.Max(photo.Width, photo.Height) / 4.0);
                var centre = at != null ? Spot(at, photo, "at") : (X: photo.Width / 2.0, Y: photo.Height / 2.0);
                (w, h) = (Math.Min(side, photo.Width), Math.Min(side, photo.Height));
                (x0, y0) = (Math.Clamp(centre.X - w / 2, 0, photo.Width - w), Math.Clamp(centre.Y - h / 2, 0, photo.Height - h));
                var grow = 900 / Math.Max(w, h);
                (outWidth, outHeight) = ((int)Math.Round(w * grow), (int)Math.Round(h * grow));
            }
            else
            {
                var fit = 1280 / Math.Max(w, h);
                (outWidth, outHeight) = ((int)Math.Round(w * fit), (int)Math.Round(h * fit));
            }

            (x0, y0, w, h) = (Math.Round(x0), Math.Round(y0), Math.Round(w), Math.Round(h));
            var legend = new List<string>();
            var image = Drawn(d, photo, (x0, y0, w, h), (outWidth, outHeight), grid, marks, null, legend);
            var file = Written(d, "view", image);
            Save();
            var text = new StringBuilder($"{photo.Id} \"{photo.Name}\": photo pixels x {N(x0)}..{N(x0 + w)}, y {N(y0)}..{N(y0 + h)}");
            text.Append(at == null && size == null ? $" ( all of it; a part enlarged: jv {photo.Id} at=x,y size=n )" : "");
            text.Append($"\npicture: {Shown(file)}");
            if (outWidth != (int)w)
                text.Append($"\nx,y are the numbers of the grid, not the pixels of this {outWidth}x{outHeight} picture");
            foreach (var line in legend)
                text.Append('\n').Append(line);
            return text.ToString();
        }
    }

    static string Written(JobData d, string name, Picture image)
    {
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, $"{name}-{++d.Views}.jpg");
        File.WriteAllBytes(file, image.ToJpeg(82));
        return file;
    }

    // a part of a photo with the grid, the points and the marks of the open step; aim: the mark that was just put, drawn
    // so that what lies under it stays visible
    static Picture Drawn(JobData d, JobPhoto photo, (double X, double Y, double W, double H) part, (int Width, int Height) size,
        bool grid, bool marks, JobMark? aim, List<string> legend)
    {
        var (x0, y0, w, h) = part;
        var image = Pixels(photo).Part((int)x0, (int)y0, (int)w, (int)h, size.Width, size.Height);
        var scale = size.Width / w;
        double VX(double x) => (x - x0) * scale;
        double VY(double y) => (y - y0) * scale;

        if (grid)
            Grid(image, x0, y0, w, h, scale);
        bool Within(double x, double y) => x >= x0 && x <= x0 + w && y >= y0 && y <= y0 + h;
        // a label pushed to the edge would name the wrong thing: what is outside the view is not drawn
        var drawn = d.Points.Where(p => p.Photo == photo.Id && p.X != null && Within(p.X.Value, p.Y!.Value)).ToList();
        foreach (var p in drawn)
        {
            var (px, py) = ((int)VX(p.X!.Value), (int)VY(p.Y!.Value));
            var color = p.Verdict == "ok" ? 0x30D050u : p.Verdict == "bad" ? 0xFF3030u : p.Verdict == "fixed" ? 0x40A0FFu : 0x909090u;
            image.Disc(px, py, 9, 0);
            image.Disc(px, py, 7, color);
            image.Label(px + 12, py, p.Name, color, 0x000000, 1);
        }

        // they are in the picture: their names alone, not their places again
        if (drawn.Count > 0)
            legend.Add($"points drawn: {string.Join(' ', drawn.Select(p => p.Verdict == "?" ? p.Name : $"{p.Name}[{p.Verdict}]"))}");

        if (!marks || Open(d) is not { } step)
            return image;
        foreach (var m in step.Marks.Where(m => m.Photo == photo.Id).OrderBy(m => m == aim)) // the new one on top
        {
            var role = Roles.GetValueOrDefault(m.Role, Roles["look"]);
            var (px, py) = (VX(m.X), VY(m.Y));
            var line = $"mark {m.N}: {m.Role} at {N(m.X)},{N(m.Y)}{(m.Say != null ? $" \"{m.Say}\"" : "")}";
            if (!Within(m.X, m.Y) && (m.X2 == null || !Within(m.X2.Value, m.Y2!.Value)))
            {
                legend.Add(line + " ( outside this view )");
                continue;
            }

            if (m.X2 != null)
                image.Box(px, py, VX(m.X2.Value), VY(m.Y2!.Value), role.Back);
            if (m == aim)
            {
                // a ring with four ticks outside it, nothing in the middle and no label near it
                var bright = m.Role == "gnd" ? 0xFFFFFFu : role.Back; // the dark colour of the clip is lost on a board
                image.Ring((int)px, (int)py, 25, 7, 0);
                image.Ring((int)px, (int)py, 23, 3, bright);
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    image.Line(px + 25 * dx, py + 25 * dy, px + 44 * dx, py + 44 * dy, 7, 0);
                    image.Line(px + 26 * dx, py + 26 * dy, px + 43 * dx, py + 43 * dy, 3, bright);
                }
            }
            else if (m.X2 == null)
            {
                image.Ring((int)px, (int)py, 16, 6, 0);
                image.Ring((int)px, (int)py, 14, 3, role.Back);
                image.Disc((int)px, (int)py, 2, role.Back);
            }

            if (m.FromX != null)
                image.Arrow(VX(m.FromX.Value), VY(m.FromY!.Value), px, py, role.Back);
            if (m != aim)
                image.Label((int)px + 18, (int)py - 18, $"{step.N} {role.Name}", role.Back, role.Ink);
            legend.Add(line);
        }

        return image;
    }

    // lines at round photo pixels with their numbers at the top and the left edge: coordinates are read from them
    static void Grid(Picture image, double x0, double y0, double w, double h, double scale)
    {
        var rough = Math.Max(w, h) / 14; // close lines: a small part is placed by them
        var unit = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = unit * (rough / unit < 1.5 ? 1 : rough / unit < 3.5 ? 2 : rough / unit < 7.5 ? 5 : 10);
        for (var x = Math.Ceiling(x0 / step) * step; x <= x0 + w; x += step)
        {
            var v = (x - x0) * scale;
            image.Line(v, 0, v, image.Height - 1, 1, 0xFFFFFF, 0.3);
            image.Label((int)v + 2, 8, N(x), 0x000000, 0xFFE060, 1);
        }

        for (var y = Math.Ceiling(y0 / step) * step; y <= y0 + h; y += step)
        {
            var v = (y - y0) * scale;
            image.Line(0, v, image.Width - 1, v, 1, 0xFFFFFF, 0.3);
            if (v > 20)
                image.Label(0, (int)v, N(y), 0x000000, 0xFFE060, 1);
        }
    }

    // ---- what the person is asked

    /// <summary>The step the person has not answered yet; null: none.</summary>
    static JobStep? Open(JobData d) =>
        d.Steps.Count > 0 && d.Steps[^1] is var last && !d.Answers.Any(a => a.Step == last.N && a.Verdict != "note") ? last : null;

    static JobStep Current(JobData d)
    {
        if (Open(d) is { } step)
            return step;
        var next = new JobStep { N = d.Steps.Count + 1 };
        d.Steps.Add(next);
        return next;
    }

    static string Marks(JobStep step) => step.Marks.Count == 0 ? "" :
        "\n  marks: " + string.Join("; ", step.Marks.Select(m => $"{m.N}) {m.Photo} {N(m.X)},{N(m.Y)} {m.Role}{(m.Say != null ? $" \"{m.Say}\"" : "")}"));

    static string Off(JobData d, List<string> args)
    {
        var open = Open(d);
        var count = open?.Marks.Count ?? 0;
        if (args.Count == 2)
        {
            if (!int.TryParse(args[1], out var number) || open == null || open.Marks.RemoveAll(m => m.N == number) == 0)
                throw new ScopeException($"no mark {args[1]} in this step", count == 0 ? "it has none" : "jb shows them with their numbers");
        }
        else
            open?.Marks.Clear();

        if (open is { Marks.Count: 0, Text.Length: 0 })
            d.Steps.Remove(open); // a step of marks alone, never sent
        Save();
        return args.Count == 2 ? $"mark {args[1]} is off" + Marks(open!) : $"the marks of this step are off ( {count} )";
    }

    const string Marking = "jm p1 812,440 role=ch1 say=\"pin 8 of U3\"; jm BAT+ role=gnd; jm name=BAT+ p1 812,440; jm names p1 BAT+ 812,440 GND 900,440; jm pins ECU p1 100,200 500,200 100,260 count=15 rows=3; jm off [n]";

    // a named point, or pN:x,y
    static (JobPhoto Photo, double X, double Y, string? Name)? Place(JobData d, string text, string key)
    {
        if (d.Places.Find(p => p.Name.Equals(text, StringComparison.OrdinalIgnoreCase)) is { } place)
            return (PhotoOf(d, place.Photo), place.X, place.Y, place.Name);
        var colon = text.IndexOf(':');
        if (colon < 1 || text.IndexOf(',') < colon)
            return null;
        var photo = PhotoOf(d, text[..colon]);
        var (x, y) = Spot(text[(colon + 1)..], photo, key);
        return (photo, x, y, null);
    }

    // the named points in one line, the pins of a connector as a range
    static string Named(JobData d) => string.Join(", ", d.Places.Where(p => p.Group == null).Select(p => $"{p.Name} {p.Photo}")
        .Concat(d.Places.Where(p => p.Group != null).GroupBy(p => p.Group!).Select(g => $"{g.Key}.1..{g.Count()} {g.First().Photo}")));

    // what is at a spot of a photo: the named point or the pin it is on, or lies beside; "": nothing near
    static string Under(JobData d, JobPhoto photo, double x, double y)
    {
        var here = d.Places.Where(p => p.Photo == photo.Id).Select(p => (Place: p, Far: Math.Sqrt((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y)))).ToList();
        if (here.Count == 0)
            return "";
        var (nearest, far) = here.MinBy(p => p.Far);
        // how far apart the points of its kind stand
        var apart = here.Where(p => p.Place != nearest && p.Place.Group == nearest.Group && nearest.Group != null)
            .Select(p => Math.Sqrt((p.Place.X - nearest.X) * (p.Place.X - nearest.X) + (p.Place.Y - nearest.Y) * (p.Place.Y - nearest.Y)))
            .DefaultIfEmpty(Math.Max(photo.Width, photo.Height) / 50.0).Min();
        return far <= 0.3 * apart ? $"; it is on {nearest.Name}" :
            far <= 1.2 * apart ? $"; NOT on a named point: {N(far)} px from {nearest.Name} ( they stand {N(apart)} px apart )" : "";
    }

    // puts a mark into the open step; replaced: what it took the place of
    static (JobStep Step, JobMark Mark) Put(JobData d, JobPhoto photo, JobMark mark, out string replaced)
    {
        var step = Current(d);
        // a tip or the clip is at one place of a photo in one step: the mark put again corrects it. look marks add up,
        // unless one is put on the same spot
        var near = Math.Max(photo.Width, photo.Height) / 100.0;
        var at = step.Marks.FindIndex(m => m.Photo == photo.Id && m.Role == mark.Role &&
                                           (mark.Role != "look" || Math.Abs(m.X - mark.X) <= near && Math.Abs(m.Y - mark.Y) <= near));
        replaced = "";
        if (at >= 0)
        {
            var was = step.Marks[at];
            mark.N = was.N;
            mark.Say ??= was.Say;
            replaced = $" ( replaces {was.Name ?? $"{N(was.X)},{N(was.Y)}"} )";
            step.Marks[at] = mark;
        }
        else
        {
            if (step.Marks.Count >= 12)
                throw new ScopeException("12 marks in this step already", "jm off n, or finish the step first");
            mark.N = step.Marks.Count == 0 ? 1 : step.Marks.Max(m => m.N) + 1;
            step.Marks.Add(mark);
        }

        return (step, mark);
    }

    // a picture of the part of a photo that holds these points, with room around them
    static string Around(JobData d, JobPhoto photo, IReadOnlyList<(double X, double Y)> spots, Action<Picture, Func<double, double>, Func<double, double>>? draw, string name, JobMark? aim = null)
    {
        double left = spots.Min(s => s.X), right = spots.Max(s => s.X), top = spots.Min(s => s.Y), bottom = spots.Max(s => s.Y);
        var side = Math.Clamp(Math.Max(photo.Width, photo.Height) / 8.0, 200, 400);
        var (w, h) = (Math.Round(Math.Min(Math.Max(side, 1.3 * (right - left)), photo.Width)), Math.Round(Math.Min(Math.Max(side, 1.3 * (bottom - top)), photo.Height)));
        var (x0, y0) = (Math.Round(Math.Clamp((left + right - w) / 2, 0, photo.Width - w)), Math.Round(Math.Clamp((top + bottom - h) / 2, 0, photo.Height - h)));
        var grow = (spots.Count > 1 ? 900 : 600) / Math.Max(w, h);
        var image = Drawn(d, photo, (x0, y0, w, h), ((int)Math.Round(w * grow), (int)Math.Round(h * grow)), true, true, aim, []);
        draw?.Invoke(image, x => (x - x0) * grow, y => (y - y0) * grow);
        return Shown(Written(d, name, image));
    }

    // jm name=BAT+ p1 812,440: a point with a name, used by that name from then on
    static void NameOf(string name)
    {
        if (name.Length is 0 or > 30 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '_' or '.')) || name is "off" or "pins" or "names")
            throw new ScopeException($"bad name {name}", "letters, digits, + - _ . , for example BAT+ or CKP.2");
    }

    static void AddPlace(JobData d, string name, JobPhoto photo, double x, double y)
    {
        d.Places.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (d.Places.Count >= 300)
            throw new ScopeException("300 named points already");
        d.Places.Add(new JobPlace { Name = name, Photo = photo.Id, X = x, Y = y });
        photo.Told = true;
    }

    // jm names p1 BAT+ 812,440 GND 900,440: several points with names in one command, shown in one picture
    static string Names(JobData d, List<string> args)
    {
        const string Form = "jm names p1 BAT+ 812,440 GND 900,440 [more: name x,y]";
        if (args.Count < 4 || args.Count % 2 != 0)
            throw new ScopeException("jm names: not understood", Form);
        var photo = PhotoOf(d, args[1]);
        var spots = new List<(string Name, double X, double Y)>();
        for (var i = 2; i < args.Count; i += 2)
        {
            NameOf(args[i]);
            var (x, y) = Spot(args[i + 1], photo, args[i]);
            spots.Add((args[i], x, y));
        }

        foreach (var (name, x, y) in spots) // all are understood: now they are kept
            AddPlace(d, name, photo, x, y);
        var file = Around(d, photo, [.. spots.Select(s => (s.X, s.Y))], (image, vx, vy) =>
        {
            foreach (var (name, x, y) in spots)
            {
                var (px, py) = ((int)vx(x), (int)vy(y));
                image.Disc(px, py, 4, 0);
                image.Disc(px, py, 3, 0x30FF60);
                image.Label(px + 7, py - 12, name, 0x000000, 0x30FF60, 1);
            }
        }, "points");
        Save();
        return $"{spots.Count} points on {photo.Id}: {string.Join(", ", spots.Select(s => $"{s.Name} {N(s.X)},{N(s.Y)}"))}; from now on by name: jm {spots[0].Name} role=ch1, jq ... ch1={spots[0].Name}" +
               $"\npicture: {file}\nlook: does each dot sit on its point? wrong one: jm name={spots[0].Name} {photo.Id} x,y";
    }

    static string Keep(JobData d, string name, JobPhoto photo, double x, double y)
    {
        NameOf(name);
        AddPlace(d, name, photo, x, y);
        var file = Around(d, photo, [(x, y)], null, "point", new JobMark { Photo = photo.Id, X = x, Y = y });
        Save();
        return $"{name} = {photo.Id} {N(x)},{N(y)}; from now on: jm {name} role=ch1, jq ... ch1={name}, jr ... on={name}\npicture: {file}" +
               "\nlook at it; wrong spot: the same command with the right x,y";
    }

    // jm pins ECU p1 x1,y1 x2,y2 [x3,y3] count=15 rows=3: pin 1, the last pin of its row, pin 1 of the last row
    static string Pins(JobData d, List<string> args, Func<string, string?> take)
    {
        const string Form = "jm pins ECU p1 1475,1105 1867,1105 [1475,1169] count=15 [rows=3]: x,y of pin 1 and of pin <count> - the two ENDS of the first row, never pin 2 - " +
                            "and with rows>1 of the first pin of the last row";
        args = [.. args.Where(a => !a.Equals("to", StringComparison.OrdinalIgnoreCase))];
        int Whole(string key, int otherwise) => take(key) is not { } t ? otherwise :
            int.TryParse(t, out var n) && n is > 0 and <= 100 ? n : throw new ScopeException($"bad value {key}={t}", Form);
        var count = Whole("count", 0);
        var rows = Whole("rows", 1);
        if (count < 2 || args.Count != (rows > 1 ? 6 : 5) || count * rows > 200)
            throw new ScopeException("jm pins: not understood", Form);
        var name = args[1];
        if (name.Length is 0 or > 20 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw new ScopeException($"bad name {name}", "letters and digits, for example ECU or X2");
        var photo = PhotoOf(d, args[2]);
        var first = Spot(args[3], photo, "pin 1");
        var last = Spot(args[4], photo, "the last pin of the row");
        var down = rows > 1 ? Spot(args[5], photo, "pin 1 of the last row") : first;
        d.Places.RemoveAll(p => name.Equals(p.Group, StringComparison.OrdinalIgnoreCase));
        if (d.Places.Count + count * rows > 300)
            throw new ScopeException("300 named points is the most of a job");
        var pins = new List<(double X, double Y)>();
        for (var row = 0; row < rows; row++)
            for (var i = 0; i < count; i++)
            {
                var (a, b) = ((double)i / (count - 1), rows > 1 ? (double)row / (rows - 1) : 0);
                var (x, y) = (first.X + a * (last.X - first.X) + b * (down.X - first.X), first.Y + a * (last.Y - first.Y) + b * (down.Y - first.Y));
                pins.Add((x, y));
                d.Places.Add(new JobPlace { Name = $"{name}.{row * count + i + 1}", Group = name, Photo = photo.Id, X = Math.Round(x), Y = Math.Round(y) });
            }

        photo.Told = true;
        var file = Around(d, photo, pins, (image, vx, vy) =>
        {
            for (var i = 0; i < pins.Count; i++)
            {
                var (px, py) = ((int)vx(pins[i].X), (int)vy(pins[i].Y));
                image.Disc(px, py, 4, 0);
                image.Disc(px, py, 3, 0x30FF60);
                // a small connector carries every number; a large one the ends of every row and every fifth
                if (count * rows <= 16 || i % count == 0 || i % count == count - 1 || (i % count + 1) % 5 == 0)
                    image.Label(px - 4, py - 12, (i + 1).ToString(CultureInfo.InvariantCulture), 0x000000, 0x30FF60, 1);
            }
        }, "pins");
        Save();
        return $"{name}.1..{count * rows} on {photo.Id}: {count} a row, {rows} row(s), numbered along the row from pin 1, the next row the same way; " +
               $"pin 1 = {N(first.X)},{N(first.Y)} and pin {count} = {N(last.X)},{N(last.Y)} are taken as the two ENDS of the first row; use: jm {name}.{Math.Min(count * rows, 2)} role=ch1" +
               $"\npicture: {file}\nlook: does each dot sit on its pin, and is the numbering that of the diagram? ( pins given that are not the ends put dots between pins )";
    }

    static string Mark(List<string> args, Func<string, string?> take)
    {
        lock (sync)
        {
            var d = Data;
            if (args is ["off"] or ["off", _])
                return Off(d, args);
            if (args.Count > 0 && args[0].Equals("pins", StringComparison.OrdinalIgnoreCase))
                return Pins(d, args, take);
            if (args.Count > 0 && args[0].Equals("names", StringComparison.OrdinalIgnoreCase))
                return Names(d, args);
            // as jq writes them: jm ch1=BAT+ gnd=p1:90,90
            var byRole = args.Count == 0 ? Roles.Keys.Select(r => (Role: r, At: take(r))).Where(p => p.At != null).ToList() : [];
            if (byRole.Count > 0)
            {
                var (say, shown) = (take("say"), take("picture"));
                return string.Join('\n', byRole.Select(p => Mark([p.At!], key => key == "role" ? p.Role : key == "picture" ? shown : byRole.Count == 1 && key == "say" ? say : null)));
            }

            if (take("name") is { } name)
            {
                var point = args.Count == 2 ? (Photo: PhotoOf(d, args[0]), At: Spot(args[1], PhotoOf(d, args[0]), "place")) :
                    args.Count == 1 && Place(d, args[0], "place") is { } given ? (Photo: given.Photo, At: (given.X, given.Y)) :
                    throw new ScopeException("jm name=: give a photo and x,y", "jm name=BAT+ p1 812,440");
                return Keep(d, name, point.Photo, point.At.X, point.At.Y);
            }

            JobPhoto photo;
            double x, y;
            string? named = null;
            if (args.Count == 2)
            {
                photo = PhotoOf(d, args[0]);
                (x, y) = Spot(args[1], photo, "place");
            }
            else if (args.Count == 1 && Place(d, args[0], "place") is { } at)
                (photo, x, y, named) = at;
            else
                throw new ScopeException(args.Count == 1 ? $"no named point {args[0]}" : "jm: give a photo and x,y, or a named point",
                    (d.Places.Count > 0 ? $"named: {Named(d)}; " : "") + Marking);
            var role = take("role")?.ToLowerInvariant() ?? "look";
            if (!Roles.ContainsKey(role))
                throw new ScopeException($"bad value role={role}", "role=ch1|ch2|gnd|look");
            var mark = new JobMark { Photo = photo.Id, X = x, Y = y, Role = role, Say = take("say"), Name = named };
            if (take("box") is { } box)
                (mark.X2, mark.Y2) = Spot(box, photo, "box");
            if (take("from") is { } from)
                (mark.FromX, mark.FromY) = Spot(from, photo, "from");
            photo.Told = true;
            // the place of a named point was shown when it got its name: its picture only on request
            var picture = take("picture")?.ToLowerInvariant() ?? (named == null ? "yes" : "no");
            if (picture is not ("yes" or "no"))
                throw new ScopeException($"bad value picture={picture}", "picture=yes|no");

            var (step, _) = Put(d, photo, mark, out var replaced);
            var told = $"step {step.N}, mark {mark.N}: {role} on {(named != null ? $"{named} ( {photo.Id} {N(x)},{N(y)} )" : $"{photo.Id} at {N(x)},{N(y)}{Under(d, photo, x, y)}")}{replaced}; " +
                       (step.Text.Length == 0 ? "the person does not see it before jq" : "the person sees it now");
            if (picture == "no")
            {
                Save();
                return told;
            }

            // the place enlarged, at once: a mark on the wrong pin is seen before the person acts on it
            var (cx, cy) = (mark.X2 is { } x2 ? (x + x2) / 2 : x, mark.Y2 is { } y2 ? (y + y2) / 2 : y);
            var side = Math.Clamp(Math.Max(photo.Width, photo.Height) / 8.0, 200, 400);
            if (mark.X2 != null)
                side = Math.Max(side, 1.4 * Math.Max(Math.Abs(mark.X2.Value - x), Math.Abs(mark.Y2!.Value - y)));
            var (w, h) = (Math.Round(Math.Min(side, photo.Width)), Math.Round(Math.Min(side, photo.Height)));
            var (x0, y0) = (Math.Round(Math.Clamp(cx - w / 2, 0, photo.Width - w)), Math.Round(Math.Clamp(cy - h / 2, 0, photo.Height - h)));
            var grow = 400 / Math.Max(w, h);
            var image = Drawn(d, photo, (x0, y0, w, h), ((int)Math.Round(w * grow), (int)Math.Round(h * grow)), true, true, mark, []);
            var file = Written(d, "mark", image);
            Save();
            return told + $"\npicture: {Shown(file)}" +
                   $"\nlook at it; wrong spot: jm again with the right x,y, or jm off {mark.N}";
        }
    }

    // jq "words" [ch1=point] [ch2=point] [gnd=point] [look=point] [wait=s]: the marks, the words and the wait of a step
    // in one command. A point: a name ( jm name=, jm pins ) or p1:x,y
    static string Ask(List<string> args)
    {
        const string Form = "jq \"Put CH1 on pin 8 of U3 and the ground clip on the screw, then press Done\" [ch1=p1:812,440|<named point>] [ch2=] [gnd=] [wait=120]";
        var words = new List<string>();
        var asked = new List<(string Role, string At)>();
        double? wait = null;
        var marked = "";
        lock (sync)
        {
            var d = Data;
            var sentence = args.Exists(a => a.Contains(' '));
            foreach (var arg in args)
            {
                var at = arg.IndexOf('=');
                var key = at > 0 && !arg.Contains(' ') ? arg[..at].ToLowerInvariant() : "";
                if (Roles.ContainsKey(key) && Place(d, arg[(at + 1)..], key) != null)
                    asked.Add((key, arg[(at + 1)..]));
                else if (key == "wait" && double.TryParse(arg.AsSpan(at + 1).TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
                    wait = seconds;
                else if (Roles.ContainsKey(key) && sentence) // beside a sentence it is meant as a mark
                    throw new ScopeException($"no point {arg[(at + 1)..]}", (d.Places.Count > 0 ? $"named: {Named(d)}; " : "name one: jm name=BAT+ p1 x,y; or ") + $"{key}=p1:x,y");
                else
                    words.Add(arg);
            }

            var text = string.Join(' ', words).Trim();
            if (text.Length == 0)
                throw new ScopeException("jq: give what the person has to do", Form);

            var step = Current(d);
            var raw = new List<(JobPhoto Photo, double X, double Y)>();
            foreach (var (role, spot) in asked)
            {
                var (photo, x, y, name) = Place(d, spot, role)!.Value;
                photo.Told = true;
                Put(d, photo, new JobMark { Photo = photo.Id, X = x, Y = y, Role = role, Name = name }, out var replaced);
                marked += $"{(marked.Length > 0 ? ", " : "")}{role} on {name ?? $"{photo.Id} {N(x)},{N(y)}{Under(d, photo, x, y)}"}{replaced}";
                if (name == null)
                    raw.Add((photo, x, y));
            }

            step.Text = text.Length > 600 ? text[..600] : text;
            // places given by numbers are shown back once: a mark on the wrong pin is seen before the person acts on it
            var pictures = string.Join("", raw.GroupBy(r => r.Photo).Select(g => $"\npicture: {Around(d, g.Key, [.. g.Select(r => (r.X, r.Y))], null, "mark")}"));
            Save();
            marked = $"step {step.N} is on the person's page{(marked.Length > 0 ? $": {marked}" : step.Marks.Count > 0 ? $" with its {step.Marks.Count} mark(s)" : "")}" +
                     (wait == null ? "; their answer: jw" : "") + pictures;
            if (step.Marks.Exists(m => m.Role == "ch2"))
                marked += "\nthe page warns them that the two ground clips are one wire: say it too, and name the one ground both clips go to";
            // the first step of a job: what is tried is agreed with the person, not decided for them
            if (step.N == 1 && d.Answers.Count == 0)
                marked += "\nNOTE: agree with them what will be tried and what may not be done, and ask for a good unit to compare with";
        }

        return wait is { } limit ? marked + "\n" + Wait(key => key == "wait" ? limit.ToString(CultureInfo.InvariantCulture) : null) : marked;
    }

    // ---- what the person has sent and the AI has not read: one line under every reply, until jw

    /// <summary>null: nothing unread.</summary>
    public static string? Notice()
    {
        lock (sync)
        {
            var d = Data;
            var unread = d.Answers.Where(a => !a.Read).ToList();
            var photos = d.Photos.Count(p => !p.Told);
            var parts = new List<string>();
            if (unread.Count > 0)
            {
                var a = unread.LastOrDefault(a => a.Text is { Length: > 0 }) ?? unread[^1];
                var said = a.Text?.ReplaceLineEndings(" ") ?? "";
                if (said.Length > 160)
                    said = said[..160] + "...";
                var about = a.Step > 0 ? $"step {a.Step}: " : "";
                parts.Add($"{about}{(a.Verdict == "note" ? "wrote" : a.Verdict)} at {a.At}{(said.Length > 0 ? $": \"{said}\"" : "")}" +
                          (unread.Count > 1 ? $" ( and {unread.Count - 1} more )" : ""));
            }

            if (photos > 0)
                parts.Add($"added {photos} photo(s)");
            return parts.Count == 0 ? null : $"NOTE: the person at the bench, {string.Join("; ", parts)} - jw reads it";
        }
    }

    /// <summary>The job in one line, for the commands a work begins with ( l, h guide ); null: none.</summary>
    public static string? Brief()
    {
        lock (sync)
        {
            var d = Data;
            if (!Any(d))
                return null;
            var step = Open(d) is not { } open ? "no step open" : open.Text.Length == 0 ? $"step {open.N} not sent" : $"step {open.N} waits for the person";
            return $"job: \"{d.Title}\" ( {d.Kind} ), photos: {d.Photos.Count}, {step}, points: {d.Points.Count} - jb";
        }
    }

    public static bool Begins(IReadOnlyList<string> words) =>
        words.Count > 0 && Codes.Name(words[0]) is "look" && words.Count == 1 ||
        words.Count == 2 && Codes.Name(words[0]) is "help" && words[1].Equals("guide", StringComparison.OrdinalIgnoreCase);

    /// <summary>The lines of both under one reply; "": none.</summary>
    public static string Waiting(bool brief) => string.Join('\n', new[] { brief ? Brief() : null, Notice() }.OfType<string>());

    /// <summary>A note of the AI, shown on the job page.</summary>
    public static void Say(string text)
    {
        lock (sync)
        {
            Data.Note = text.Length > 600 ? text[..600] : text;
            Save();
        }
    }

    /// <summary>What the person sent from the page.</summary>
    public static void Answer(string verdict, string? text, List<JobTap> taps)
    {
        lock (sync)
        {
            var d = Data;
            // of the step that was asked: one the AI is preparing is not seen by the person
            var asked = d.Steps.LastOrDefault(s => s.Text.Length > 0);
            var step = asked?.N ?? 0;
            // done with a second probe: they have read the warning of the page about the ground clips
            if (verdict == "done" && asked?.Marks.Exists(m => m.Role == "ch2") == true)
                Golden.GroundsSeen();
            d.Answers.Add(new JobAnswer { Step = step, Verdict = verdict, Text = text, Taps = taps, At = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), When = DateTime.UtcNow.Ticks });
            Save();
        }
    }

    static string Wait(Func<string, string?> take)
    {
        var seconds = (take("wait") ?? take("s")) is { } s ? Units.Parse(s, 's', "wait") : 120;
        var until = Environment.TickCount64 + (long)(Math.Clamp(seconds, 0, 3600) * 1000);
        using var waiting = Busy.Step("waiting for the person", seconds);
        while (true)
        {
            lock (sync)
            {
                var d = Data;
                var answers = d.Answers.Where(a => !a.Read).ToList();
                var photos = d.Photos.Where(p => !p.Told).ToList();
                // a photo alone ends the wait too: the person may be adding one that was asked for
                if (answers.Count > 0 || photos.Count > 0)
                {
                    var text = new StringBuilder();
                    foreach (var a in answers)
                    {
                        a.Read = true;
                        text.Append($"step {a.Step}: {a.Verdict} at {a.At}{(a.Text is { Length: > 0 } t ? $": \"{t}\"" : "")}");
                        foreach (var tap in a.Taps)
                            text.Append($"\n  they tapped {tap.Photo} at {N(tap.X)},{N(tap.Y)} ( jv {tap.Photo} at={N(tap.X)},{N(tap.Y)} size=300 )");
                        text.Append('\n');
                    }

                    foreach (var p in photos)
                    {
                        p.Told = true;
                        text.Append($"new photo {p.Id} \"{p.Name}\" {p.Width}x{p.Height}\n");
                    }

                    Save();
                    return text.ToString().TrimEnd();
                }
            }

            Busy.Halt();
            if (Environment.TickCount64 >= until)
                return $"no answer yet ( the person's page: {Page} ); jw again, or jb";
            Thread.Sleep(200);
        }
    }

    static string Record(List<string> args, Func<string, string?> take)
    {
        lock (sync)
        {
            var d = Data;
            if (args is ["off", var gone])
            {
                if (d.Points.RemoveAll(p => p.Name.Equals(gone, StringComparison.OrdinalIgnoreCase)) == 0)
                    throw new ScopeException($"no point {gone}", "jb lists them");
                Save();
                return $"{gone} removed";
            }

            if (args.Count == 0)
                throw new ScopeException("jr: give the point", "jr U7.out \"0.92 V, ripple 400 mV\" v=bad on=p1:812,440");
            var point = d.Points.FirstOrDefault(p => p.Name.Equals(args[0], StringComparison.OrdinalIgnoreCase));
            var verdict = take("v")?.ToLowerInvariant();
            if (verdict is not (null or "ok" or "bad" or "fixed" or "?"))
                throw new ScopeException($"bad value v={verdict}", "v=ok|bad|fixed|?");
            (string Photo, double X, double Y)? place = null;
            var on = take("on");
            var where = "";
            if (on != null && Roles.ContainsKey(on.TrimEnd('?').ToLowerInvariant())) // on=ch1: where that probe was put last
            {
                var role = on.TrimEnd('?').ToLowerInvariant();
                if (d.Steps.LastOrDefault(s => s.Marks.Any(m => m.Role == role))?.Marks.Last(m => m.Role == role) is { } mark)
                    (place, where) = ((mark.Photo, mark.X, mark.Y), $", dot at {mark.Photo} {N(mark.X)},{N(mark.Y)} ( the {role} mark )");
                else if (!on.EndsWith('?'))
                    throw new ScopeException($"no {role} mark yet", "on=p1:812,440, or jm first");
            }
            else if (on != null)
            {
                var spot = Place(d, on, "on") ?? throw new ScopeException($"bad value on={on}", d.Places.Count > 0 ? $"on=p1:812,440 or a named point: {Named(d)}" : "on=p1:812,440");
                place = (spot.Photo.Id, spot.X, spot.Y);
            }

            var was = point is { Value.Length: > 0 } && (args.Count > 1 && point.Value != string.Join(' ', args.Skip(1)) || verdict != null && verdict != point.Verdict)
                ? $"; replaces {point.Value} [{point.Verdict}]" : "";
            if (point == null)
                d.Points.Add(point = new JobPoint { Name = args[0] });
            if (args.Count > 1)
                point.Value = string.Join(' ', args.Skip(1));
            if (verdict != null)
                point.Verdict = verdict;
            if (place is { } at)
                (point.Photo, point.X, point.Y) = at;
            Save();
            return $"{point.Name} = {point.Value}  [{point.Verdict}]{was}{where}; {d.Points.Count} points";
        }
    }

    // ------------------------------------------------------------------------------------------- the page

    /// <summary>The job as the page takes it: without a step that is not sent yet ( its marks may still move ).</summary>
    public static string Json()
    {
        lock (sync)
        {
            var seen = JsonSerializer.Deserialize(JsonSerializer.Serialize(Data, JobJson.Default.JobData), JobJson.Default.JobData)!;
            seen.Steps.RemoveAll(s => s.Text.Length == 0);
            return JsonSerializer.Serialize(seen, JobJson.Default.JobData);
        }
    }

    /// <summary>The full size JPEG of a photo; null: none of that id.</summary>
    public static byte[]? Jpeg(string id)
    {
        lock (sync)
            return Data.Photos.Any(p => p.Id == id) ? File.ReadAllBytes(Path.Combine(Folder, id + ".jpg")) : null;
    }
}
