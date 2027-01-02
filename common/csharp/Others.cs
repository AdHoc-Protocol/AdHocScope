// What others changed on the instrument between two commands: the person turns its knobs, the web page and other programs set
// it, and a command would then measure another setup than the one its caller has in mind. A process that stays ( ai, MCP )
// keeps what its last command left in memory ( Program.cs ); a plain command line is a process of its own, so there it is
// a file beside the captures, one an instrument. It goes by the settings a driver tells as commands ( Scope.Snapshot ).

namespace AdHocScope;

static class Others
{
    /// <summary>Commands that ask nothing of the instrument, and those that read what is kept by name or in a file:
    /// nothing is compared for them.</summary>
    internal static bool Concerns(string command, IReadOnlyDictionary<string, string> kv) =>
        command is not ("save" or "load" or "files" or "what" or "instruments" or "excel" or "history" or "trend" or "packets") &&
        !kv.ContainsKey("file") && !kv.ContainsKey("rec") && !(Reads(command) && kv.ContainsKey("name"));

    static bool Reads(string command) => Undo.Reads(command) || command == "math";

    /// <summary>The line that tells of the change; null: nothing has changed. A command that reads `last` without
    /// taking a capture ( reads ) is told that this one is of before.</summary>
    internal static string? Note(IReadOnlyList<string> was, IReadOnlyList<string> now, bool reads, Func<string, string?>? itself = null,
                                Func<string, string>? readable = null, string whose = "by the person or another program",
                                Ours.Lines? ours = null)
    {
        // not what a command of the caller's own has set meanwhile: one that runs beside this one, a process of its own
        var changed = now.Except(was).Where(l => !Ours.Set(ours, l, now)).ToList();
        if (changed.Count == 0)
            return null;
        // what the instrument did itself is told as what it is, not laid to another ( Scope.Itself )
        var own = changed.Select(line => itself?.Invoke(line)).ToList();
        var others = changed.Where((_, i) => own[i] == null).Select(Codes.Line).Select(l => readable?.Invoke(l) ?? l).ToList(); // as they are typed
        var notes = new List<string>();
        if (others.Count > 0)
            notes.Add($"NOTE: changed on the instrument since your last command, {whose}: " + string.Join("; ", others));
        notes.AddRange(own.OfType<string>().Distinct().Select(words => "NOTE: " + words));
        if (reads)
            notes.Add("NOTE: this command reads `last`, a capture taken before that ( c takes one with the settings of now )");
        return string.Join('\n', notes);
    }

    /// <summary>Whether the command reads the capture that was taken last, not one it takes itself.</summary>
    internal static bool ReadsLast(string command, Func<string, bool> has) =>
        Reads(command) && !has("new") && !has("take") && !has("name") && !has("file") && !has("rec") && Scope.Files().Contains("last");

    static string FileOf(Scope scope) => Path.Combine(Scope.Folder,
        $"seen-{string.Concat(scope.Profile.Instrument.Split(Path.GetInvalidFileNameChars())).Replace(' ', '-')}.txt");

    /// <summary>The moment ( UTC ticks ) the kept settings were asked at; 0: not told.</summary>
    internal static long At(Scope scope)
    {
        try
        {
            if (!File.Exists(FileOf(scope)))
                return 0;
            var line = File.ReadLines(FileOf(scope)).Take(2).FirstOrDefault(l => l.StartsWith("# at ", StringComparison.Ordinal));
            return line != null && long.TryParse(line.AsSpan(5), out var at) ? at : File.GetLastWriteTimeUtc(FileOf(scope)).Ticks;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>The settings as the last command line left them; null: there was none.</summary>
    internal static IReadOnlyList<string>? Last(Scope scope)
    {
        try
        {
            return File.Exists(FileOf(scope)) ? [.. File.ReadAllLines(FileOf(scope)).Where(l => !l.StartsWith('#'))] : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null; // nothing to compare with
        }
    }

    /// <summary>Told when the link stands since another moment than at the last command: what differs then is what a
    /// started instrument or gateway has, and nobody turned a knob.</summary>
    internal static string? Anew(Scope scope)
    {
        try
        {
            return scope.Session is { } now && File.Exists(FileOf(scope)) && File.ReadLines(FileOf(scope)).FirstOrDefault() is { } first &&
                   first.StartsWith("# since ", StringComparison.Ordinal) && first[8..] != now
                ? $"NOTE: the instrument has been connected anew ( since {now} ): a started instrument or gateway may have other settings than you left" : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The settings can not be told now: what is kept would blame the next difference on others.</summary>
    internal static void Forget(Scope scope)
    {
        try
        {
            File.Delete(FileOf(scope));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the next command then tells of a change of its own
        }
    }

    internal static void Keep(Scope scope, IReadOnlyList<string> lines, long at)
    {
        try
        {
            Directory.CreateDirectory(Scope.Folder);
            string[] head = scope.Session is { } since ? [$"# since {since}", $"# at {at}"] : [$"# at {at}"];
            File.WriteAllLines(FileOf(scope), [.. head, .. lines]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine("warning: what the settings are now is not kept, the next command can not tell what changes: " + e.Message);
        }
    }
}

// What the commands of this folder set themselves, so that none lays the work of another to a stranger: a command runs
// beside a long one ( sn, me ), each a process of its own. Every setting a command sends is noted with its time in a file
// beside the captures, one an instrument; while one is on its way a mark stands there, and a command that compares waits
// for it. Only what a setting stands at as the caller left it last counts: any other value is somebody else's.
static class Ours
{
    const string Mark = ".setting-";

    static string FileOf(Scope scope) => Path.Combine(Scope.Folder,
        $"own-{string.Concat(scope.Profile.Instrument.Split(Path.GetInvalidFileNameChars())).Replace(' ', '-')}.txt");

    static string OwnMark => $"{Mark}{Environment.ProcessId}-{Environment.CurrentManagedThreadId}";

    /// <summary>A setting is on its way until what comes back is disposed of.</summary>
    internal static IDisposable Sending()
    {
        var path = Path.Combine(Scope.Folder, OwnMark);
        try
        {
            Directory.CreateDirectory(Scope.Folder);
            File.WriteAllText(path, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a command beside this one may then tell this setting as another's
        }
        return new Done(path);
    }

    sealed class Done(string path) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a mark left behind is passed over after a while
            }
        }
    }

    /// <summary>Notes the lines a setting of a command has made.</summary>
    internal static void Add(Scope scope, IReadOnlyList<string>? before, IReadOnlyList<string>? after)
    {
        if (before == null || after == null || after.Except(before).ToList() is not { Count: > 0 } made)
            return;
        var now = DateTime.UtcNow.Ticks;
        for (var attempt = 0; attempt < 50; attempt++)
            try
            {
                Directory.CreateDirectory(Scope.Folder);
                using var file = new FileStream(FileOf(scope), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                if (file.Length > 100_000) // what is an hour old has been kept by the commands since
                {
                    var recent = new StreamReader(file).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries)
                        .Where(l => Ticks(l) > now - TimeSpan.TicksPerHour).ToList();
                    file.SetLength(0);
                    file.Write(System.Text.Encoding.UTF8.GetBytes(string.Concat(recent.Select(l => l + "\n"))));
                }
                file.Seek(0, SeekOrigin.End);
                file.Write(System.Text.Encoding.UTF8.GetBytes(string.Concat(made.Select(l => $"{now}\t{l}\n"))));
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(20); // another command writes it just now
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
    }

    static long Ticks(string line) => line.IndexOf('\t') is var tab and > 0 && long.TryParse(line.AsSpan(0, tab), out var at) ? at : 0;

    /// <summary>The line each setting was last left at by a command of this folder: since the moment, and ever.</summary>
    internal sealed record Lines(Dictionary<string, string> Since, Dictionary<string, string> Ever);

    /// <summary>What the commands of the folder have left of the settings; null: nothing is noted.</summary>
    internal static Lines? Since(Scope scope, long since)
    {
        Settle();
        for (var attempt = 0; attempt < 50; attempt++)
            try
            {
                if (since <= 0 || !File.Exists(FileOf(scope)))
                    return null;
                var made = new Lines([], []);
                using var reader = new StreamReader(new FileStream(FileOf(scope), FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                while (reader.ReadLine() is { } line)
                    if (Ticks(line) is var at and > 0)
                    {
                        var set = line[(line.IndexOf('\t') + 1)..];
                        made.Ever[Undo.Key(set)] = set;
                        if (at >= since)
                            made.Since[Undo.Key(set)] = set;
                    }
                return made;
            }
            catch (IOException)
            {
                Thread.Sleep(20);
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        return null;
    }

    // a setting of a command beside this one that is on its way: waited for, a few seconds at most
    static void Settle()
    {
        var until = Environment.TickCount64 + 3000;
        while (Environment.TickCount64 < until && OnTheWay())
            Thread.Sleep(50);
    }

    static bool OnTheWay()
    {
        try
        {
            return Directory.Exists(Scope.Folder) && Directory.EnumerateFiles(Scope.Folder, Mark + "*").Any(path =>
                Path.GetFileName(path) != OwnMark && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromMinutes(1) &&
                Alive(Path.GetFileName(path)[Mark.Length..].Split('-')[0]));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static bool Alive(string process)
    {
        if (!int.TryParse(process, out var id))
            return false;
        try
        {
            using var running = System.Diagnostics.Process.GetProcessById(id);
            return !running.HasExited;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Whether the setting stands as a command of the caller's own left it. A stop under a single mode the
    /// caller's own command set is the shot: the instrument stops by itself then.</summary>
    internal static bool Set(Lines? ours, string line, IReadOnlyList<string> now)
    {
        if (ours == null)
            return false;
        var named = Codes.Named(line);
        var key = Undo.Key(named);
        return ours.Since.GetValueOrDefault(key) == named || named == "stop" && now.Select(Codes.Named).Any(l =>
            l.EndsWith("=single", StringComparison.Ordinal) && ours.Ever.GetValueOrDefault(Undo.Key(l)) == l);
    }
}
