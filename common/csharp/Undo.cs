// u, re, cg ( undo, redo, changes ): the history of what the commands have changed in the settings of an instrument. A driver that
// can tell its settings as command lines that set them again ( Scope.Snapshot ) has it: a command is compared with the
// settings before and after it, and what differs is kept, old lines and new. undo runs the old lines of one command,
// redo its new ones; what that command did not change is left as it is now. Each command of the command line is a
// process of its own, so the history is a file beside the captures, one an instrument.
//
// Others use the instrument too ( the web page, the person at its knobs ). So a command takes back, records and tells of
// its own settings only: what differs right before and right after each setting a driver sends ( Scope.Setting, Own ).
// What changes while the command waits is another's and stays.

using System.Globalization;
using System.Text;

namespace AdHocScope;

static class Undo
{
    const int Kept = 100;

    sealed class Entry
    {
        public string Command = "", Time = "";
        public readonly List<string> Old = [], New = [];
    }

    sealed class History
    {
        public readonly List<Entry> Entries = [];
        public int At; // how many of them are in effect: undo takes the one before, redo the one at
    }

    // these change no setting, or what they change is not to be taken back: calibrations, the network, the keys,
    // restart. The waiting ones are left out too: what changes meanwhile is the person's
    internal static readonly HashSet<string> Apart =
    [
        "help", "--help", "-h", "functions", "api", "files", "what", "instruments", "load", "save", "excel", "history", "trend", "packets",
        "info", "state", "watch", "monitor", "shown", "point", "note", "tape", "report", "settings", "keys", "net", "selfcal", "restorecal",
        "factory", "restart", "flash", "caltables", "calscript", "undo", "redo", "changes", "math",
        "frontend", "calibration_backup", "calibration_restore", "calibration_save", "calibration_load",
        // these only read: nothing to compare around them
        "counter", "zoom", "probes", "health", "sample", "collate", "golden", "overlay", "measure", "crash", "poweroff", "boot", "drive", "drive get", "drive del", "drive list",
    ];

    /// <summary>Whether the settings are to be compared around this command. An analysis changes none unless it records
    /// anew ( take ); sg load= sets all of them.</summary>
    internal static bool Watches(string command, IReadOnlyDictionary<string, string> kv) =>
        command == "settings" && kv.ContainsKey("load") ||
        !Apart.Contains(command) && !(Reads(command) && !kv.ContainsKey("take"));

    internal static bool Reads(string command) => Analysis.Is(command) ||
        command is "meas" or "spec" or "wave" or "uart" or "i2c" or "spi" or "la" or "cursor" or "xy" or "picture";

    // the settings as the program dispatches them, whichever form a driver tells them in
    static IReadOnlyList<string>? Lines(Scope scope) => scope.Snapshot() is { } lines ? [.. lines.Select(Codes.Named)] : null;

    /// <summary>The settings before a command; null: there is no history for it.</summary>
    internal static IReadOnlyList<string>? Before(Scope scope)
    {
        try
        {
            return scope.Absent == null ? Lines(scope) : null;
        }
        catch (Exception)
        {
            return null; // the command itself tells what is wrong with the instrument
        }
    }

    /// <summary>After a command: what it has changed goes into the history; what was undone before can not be redone
    /// then. own: the settings the command itself set. Returns the settings as they are now; null: they could not be
    /// asked.</summary>
    internal static IReadOnlyList<string>? Record(Scope scope, string command, IReadOnlyList<string> before, Own? own)
    {
        IReadOnlyList<string>? after = null;
        try
        {
            if ((after = Lines(scope)) == null)
                return null;
            var (was, left) = own is { Blind: false } ? (own.Before(before), own.After()) : (before, after);
            var changed = Differing(was, left);
            if (own is { Blind: false })
            {
                changed.IntersectWith(own.Left.Keys);
                changed.IntersectWith(Differing(was, after)); // not what has been set back since ( a failed command )
            }
            changed.Remove(""); // run and stop are no setting: u must not start or stop the captures
            if (changed.Count == 0)
                return after;
            var entry = new Entry { Command = command, Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
            entry.Old.AddRange(was.Where(l => changed.Contains(Key(l))));
            entry.New.AddRange(left.Where(l => changed.Contains(Key(l))));
            var history = Read(scope);
            history.Entries.RemoveRange(history.At, history.Entries.Count - history.At);
            history.Entries.Add(entry);
            if (history.Entries.Count > Kept)
                history.Entries.RemoveRange(0, history.Entries.Count - Kept);
            history.At = history.Entries.Count;
            Write(scope, history);
        }
        catch (Exception e)
        {
            Console.WriteLine("warning: this change is not in the undo history: " + e.Message);
        }
        return after;
    }

    /// <summary>What a line sets: the line without its values; of a line that is a state word ( run, channel ch1 off,
    /// fft ch1 ) all before that word. src= before another setting tells whose it is, and stays.</summary>
    internal static string Key(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var set = words.Count(w => w.Contains('='));
        if (set == 0)
            return string.Join(' ', words[..^1]);
        return string.Join(' ', words.Select(w =>
            w.IndexOf('=') is var at and >= 0 && !(set > 1 && w.StartsWith("src=", StringComparison.Ordinal)) ? w[..at] : w));
    }

    internal static HashSet<string> Differing(IReadOnlyList<string> one, IReadOnlyList<string> other)
    {
        var a = one.ToDictionary(Key);
        var b = other.ToDictionary(Key);
        return [.. a.Keys.Union(b.Keys).Where(k => a.GetValueOrDefault(k) != b.GetValueOrDefault(k))];
    }

    /// <summary>The settings that differ, each told once as old&gt;new; run and stop are left out.</summary>
    internal static List<string> Changed(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var (old, made) = (before.ToDictionary(Key), after.ToDictionary(Key));
        var changed = Differing(before, after);
        changed.Remove("");
        var both = changed.Where(k => old.ContainsKey(k) && made.ContainsKey(k)).Select(k => Short(old[k], made[k])).ToList();
        return both.Count > 0 ? both : [.. changed.Where(made.ContainsKey).Select(k => Codes.Line(made[k]))];
    }

    // ------------------------------------------------------------------------------------------- undo, redo

    static IReadOnlyList<string> Now(Scope scope, string verb) => scope.Absent is { } none ? throw none : Lines(scope) ?? throw new ScopeException(
        $"{Codes.Of(verb)}: the driver of this instrument does not support undo yet", "set what is wanted anew: s, se");

    /// <summary>u [n] and re [n]; 1: a setting did not come back.</summary>
    internal static int Move(Scope scope, bool back, int count)
    {
        var verb = back ? "undo" : "redo";
        using var whole = Busy.Keep("it is setting settings back");
        Now(scope, verb);
        var history = Read(scope);
        var failed = 0;
        var done = 0;
        // many changes at once are not replayed one by one ( a minute for a session ): what they come to is set once
        var steps = Math.Min(count, back ? history.At : history.Entries.Count - history.At);
        if (steps > 5)
            return Jump(scope, history, back, steps);
        for (; done < count && (back ? history.At > 0 : history.At < history.Entries.Count); done++)
        {
            var entry = history.Entries[back ? history.At - 1 : history.At];
            var wanted = back ? entry.Old : entry.New;
            var mine = entry.Old.Concat(entry.New).Select(Key).ToHashSet();
            var before = Now(scope, verb);
            var errors = Replay(scope, wanted);

            // what a setting drags with it ( a level with its source, inputs with a mode ) goes back to where it was
            // just now: only what that command has changed is to change
            var dragged = Differing(before, Now(scope, verb));
            dragged.ExceptWith(mine);
            errors.AddRange(Replay(scope, before.Where(l => dragged.Contains(Key(l)))));

            var after = Now(scope, verb);
            var missed = wanted.Where(l => !after.Contains(l)).ToList();
            history.At += back ? -1 : 1;
            Write(scope, history);

            Console.WriteLine($"{(back ? "undone" : "redone")}: {Codes.Line(entry.Command)}" +
                              (wanted.Where(after.Contains).ToList() is { Count: > 0 } set ? $"  ->  {(back ? "set back" : "set again")}: {string.Join("; ", set.Select(l => scope.Readable(Codes.Line(l))))}" : ""));
            foreach (var line in missed)
                Console.WriteLine($"  not set: {Codes.Line(line)}" + (after.FirstOrDefault(l => Key(l) == Key(line)) is { } now ? $" ( it is: {Codes.Line(now)} )" : ""));
            foreach (var error in errors)
                Console.WriteLine("  " + error);
            failed += missed.Count;
        }

        if (done == 0)
            Console.WriteLine($"nothing to {verb}" + (history.Entries.Count == 0 ? ": no command has changed a setting since the history began" : ""));
        else
            Console.WriteLine($"{history.At} of {history.Entries.Count} changes are in effect");
        return failed > 0 ? 1 : 0;
    }

    // u or re of many commands: the settings as they were before the oldest of them ( as the newest left them ), at once
    static int Jump(Scope scope, History history, bool back, int steps)
    {
        var first = Now(scope, back ? "undo" : "redo");
        var order = first.Select(Key).ToList();
        var target = first.ToDictionary(Key);
        for (var i = 0; i < steps; i++)
        {
            var entry = history.Entries[back ? history.At - 1 - i : history.At + i];
            foreach (var line in back ? entry.Old : entry.New)
            {
                if (!target.ContainsKey(Key(line)))
                    order.Add(Key(line));
                target[Key(line)] = line;
            }
        }

        var missed = Restore(scope, [.. order.Select(k => target[k])]);
        history.At += back ? -steps : steps;
        Write(scope, history);
        var net = Changed(first, Now(scope, back ? "undo" : "redo"));
        Console.WriteLine($"{(back ? "undone" : "redone")}: {steps} commands; " +
                          (net.Count > 0 ? "set: " + string.Join("; ", net.Select(scope.Readable)) : "no setting differs from what it was before this command"));
        foreach (var line in missed)
            Console.WriteLine($"  not set: {scope.Readable(Codes.Line(line))}");
        Console.WriteLine($"{history.At} of {history.Entries.Count} changes are in effect");
        return missed.Count > 0 ? 1 : 0;
    }

    /// <summary>Sets back what differs from the settings told before; the lines that did not come back. own: only the
    /// settings the command itself set, and of those only what still is as it left them - null: all that differs ( sg
    /// load= ). A cancel does not stop it.</summary>
    internal static List<string> Restore(Scope scope, IReadOnlyList<string> before, Own? own = null)
    {
        using var whole = Busy.Keep("it is setting the instrument back");
        var mine = scope.Mine;
        scope.Mine = null; // what is set back is no change of the command
        try
        {
            if (Lines(scope) is not { } first)
                return [];
            var was = own is { Blind: false } ? own.Before(before) : before;
            var keys = Differing(was, first);
            if (own is { Blind: false })
                keys.IntersectWith(own.Standing(scope, first));
            for (var pass = 0; pass < 2 && keys.Count > 0; pass++)
            {
                if (Lines(scope) is not { } now)
                    return [];
                var apart = Differing(was, now);
                apart.IntersectWith(keys);
                if (apart.Count == 0)
                    return [];
                Replay(scope, was.Where(l => apart.Contains(Key(l))));
                // what a setting drags with it goes back to where it was just now, if that is not to change
                if (Lines(scope) is { } then)
                {
                    var dragged = Differing(now, then);
                    dragged.ExceptWith(keys);
                    Replay(scope, now.Where(l => dragged.Contains(Key(l))));
                }
            }

            return Lines(scope) is { } after ? [.. was.Where(l => keys.Contains(Key(l)) && !after.Contains(l))] : [];
        }
        finally
        {
            scope.Mine = mine;
        }
    }

    /// <summary>The settings another has changed while the command ran, as old&gt;new: they were left as they are. began:
    /// when the command did; what commands of the same folder set since is not another's.</summary>
    internal static List<string> Theirs(Scope scope, Own own, IReadOnlyList<string> before, IReadOnlyList<string> now, long began)
    {
        if (own.Blind)
            return [];
        var keys = Differing(before, now);
        keys.ExceptWith(own.Standing(scope, now));
        keys.Remove("");
        var ours = Ours.Since(scope, began);
        keys.ExceptWith(now.Where(l => Ours.Set(ours, l, now)).Select(Key));
        // as the command left it, then as it is now
        var left = own.After(before);
        return Changed([.. left.Where(l => keys.Contains(Key(l)))], [.. now.Where(l => keys.Contains(Key(l)))]);
    }

    /// <summary>Sets the settings of a list of lines where they differ from those of now ( the settings a sample was
    /// taken with ); run and stop are left as they are. The lines that did not go in.</summary>
    internal static List<string> Apply(Scope scope, IReadOnlyList<string> wanted)
    {
        var lines = wanted.Where(l => Key(l).Length > 0).ToList();
        if (Lines(scope) is not { } now)
            return Replay(scope, lines);
        var keys = Differing(lines, now);
        return Replay(scope, lines.Where(l => keys.Contains(Key(l))));
    }

    static List<string> Replay(Scope scope, IEnumerable<string> lines)
    {
        var errors = new List<string>();
        var sent = lines.ToList();
        if (sent.Count == 0)
            return errors;
        // setting back, u and re are the caller's own work as well as a command's settings are
        var before = Before(scope);
        using var sending = Ours.Sending();
        var console = Console.Out;
        // what each setting command prints is not wanted here; what other threads say goes on
        Console.SetOut(new Muted(console, Environment.CurrentManagedThreadId));
        try
        {
            foreach (var line in sent)
            {
                var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var kv = words.Skip(1).Where(w => w.Contains('=')).ToDictionary(w => w[..w.IndexOf('=')], w => w[(w.IndexOf('=') + 1)..], StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (words[0] == "set")
                        scope.Set(Setup.Parse(kv));
                    else if (!scope.Command(words[0], [.. words.Skip(1).Where(w => !w.Contains('='))], kv))
                        errors.Add($"'{Codes.Line(line)}': the driver does not take it");
                }
                catch (ScopeException e)
                {
                    errors.Add($"'{Codes.Line(line)}': {e.Message}");
                }
            }
        }
        finally
        {
            Console.SetOut(console);
            Ours.Add(scope, before, Before(scope));
        }

        return errors;
    }

    internal sealed class Muted(TextWriter through, int thread) : TextWriter
    {
        public override Encoding Encoding => through.Encoding;
        bool Mine => Environment.CurrentManagedThreadId == thread;

        public override void Write(char value)
        {
            if (!Mine)
                through.Write(value);
        }

        public override void Write(string? value)
        {
            if (!Mine)
                through.Write(value);
        }

        public override void WriteLine(string? value)
        {
            if (!Mine)
                through.WriteLine(value);
        }
    }

    // ------------------------------------------------------------------------------------------- the list

    const int Listed = 10, Told = 6;

    /// <summary>cg: the history and where one is in it, a command a line; the last ones unless more are asked.</summary>
    internal static void List(Scope scope, int count = Listed)
    {
        Now(scope, "changes");
        var history = Read(scope);
        if (history.Entries.Count == 0)
        {
            Console.WriteLine("no command has changed a setting since the history began");
            return;
        }

        var first = Math.Max(0, history.Entries.Count - count);
        if (first > 0)
            Console.WriteLine($"( {first} older not listed: cg all )");
        for (var i = first; i < history.Entries.Count; i++)
        {
            var e = history.Entries[i];
            var old = e.Old.ToDictionary(Key);
            var made = e.New.ToDictionary(Key);
            // a setting told only before or only after is of a mode that came or went, not a change of its own
            var changed = old.Keys.Where(made.ContainsKey).Select(k => Short(old[k], made[k])).ToList();
            if (changed.Count == 0)
                changed = [.. made.Values.Select(Codes.Line)];
            Console.WriteLine($"{i + 1,3}{(i < history.At ? "" : " undone")} {e.Time[(e.Time.IndexOf(' ') + 1)..]} {Codes.Line(e.Command)}:  " +
                              string.Join("; ", changed.Take(Told)) + (changed.Count > Told ? $"; +{changed.Count - Told} more" : ""));
        }

        Console.WriteLine($"{history.At} of {history.Entries.Count} in effect; u: {(history.At > 0 ? $"takes back number {history.At}" : "nothing")}, " +
                          $"re: {(history.At < history.Entries.Count ? $"does number {history.At + 1} again" : "nothing")}");
    }

    /// <summary>A line as it was and as it became, told once: ch ch1 vdiv=500mV&gt;1V.</summary>
    static string Short(string was, string now)
    {
        var (a, b) = (Codes.Line(was).Split(' '), Codes.Line(now).Split(' '));
        if (a.Length != b.Length)
            return $"{string.Join(' ', a)} > {string.Join(' ', b)}";
        return string.Join(' ', b.Select((w, i) => w == a[i] ? w :
            w.IndexOf('=') is var at and >= 0 && a[i].StartsWith(w[..(at + 1)], StringComparison.Ordinal) ? $"{a[i]}>{w[(at + 1)..]}" : $"{a[i]}>{w}"));
    }

    // ------------------------------------------------------------------------------------------- the file

    static string FileOf(Scope scope) => Path.Combine(Scope.Folder,
        $"undo-{string.Concat(scope.Profile.Instrument.Split(Path.GetInvalidFileNameChars())).Replace(' ', '-')}.txt");

    static History Read(Scope scope)
    {
        var history = new History();
        var path = FileOf(scope);
        if (!File.Exists(path))
            return history;
        Entry? entry = null;
        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith("at ", StringComparison.Ordinal))
                int.TryParse(line.AsSpan(3), out history.At);
            else if (line.StartsWith("== ", StringComparison.Ordinal))
                history.Entries.Add(entry = new Entry { Command = line[3..] });
            else if (entry != null && line.StartsWith("time ", StringComparison.Ordinal))
                entry.Time = line[5..];
            else if (entry != null && line.StartsWith("- ", StringComparison.Ordinal))
                entry.Old.Add(Codes.Named(line[2..]));
            else if (entry != null && line.StartsWith("+ ", StringComparison.Ordinal))
                entry.New.Add(Codes.Named(line[2..]));
        }

        history.At = Math.Clamp(history.At, 0, history.Entries.Count);
        return history;
    }

    static void Write(Scope scope, History history)
    {
        var text = new StringBuilder($"# the changes of the settings made by commands, the oldest first ( commands: cg, u, re )\nat {history.At}\n");
        foreach (var e in history.Entries)
        {
            text.Append($"== {e.Command.ReplaceLineEndings(" ")}\ntime {e.Time}\n");
            foreach (var line in e.Old)
                text.Append("- ").Append(line).Append('\n');
            foreach (var line in e.New)
                text.Append("+ ").Append(line).Append('\n');
        }

        Directory.CreateDirectory(Scope.Folder);
        var path = FileOf(scope);
        File.WriteAllText(path + ".new", text.ToString());
        File.Move(path + ".new", path, true);
    }
}

/// <summary>What one command has set on the instrument: per setting ( Undo.Key ) the line it had right before the command
/// first changed it, and the line the command left.</summary>
internal sealed class Own
{
    readonly Dictionary<string, string?> was = [];
    public readonly Dictionary<string, string?> Left = [];
    /// <summary>The settings could not be told around a change: every difference is taken as the command's.</summary>
    public bool Blind;
    int depth;

    /// <summary>Runs one setting of the command and notes what it changed. One inside another is part of it.</summary>
    public void Follow(Scope scope, Action send)
    {
        if (depth > 0)
        {
            send();
            return;
        }

        depth++;
        try
        {
            var before = Told(scope);
            using var sending = Ours.Sending();
            try
            {
                send();
            }
            finally // also a refused or cancelled one: it may have set a part
            {
                if (before == null || Told(scope) is not { } after)
                    Blind = true;
                else
                {
                    Note(before, after);
                    Ours.Add(scope, before, after);
                }
            }
        }
        finally
        {
            depth--;
        }
    }

    static IReadOnlyList<string>? Told(Scope scope)
    {
        using var whole = Busy.Keep();
        return Undo.Before(scope);
    }

    void Note(IReadOnlyList<string> before, IReadOnlyList<string> after)
    {
        var keys = Undo.Differing(before, after);
        if (keys.Count == 0)
            return;
        var one = before.ToDictionary(Undo.Key);
        var other = after.ToDictionary(Undo.Key);
        foreach (var key in keys)
        {
            was.TryAdd(key, one.GetValueOrDefault(key));
            Left[key] = other.GetValueOrDefault(key);
        }
    }

    /// <summary>The settings before the command's changes: begin, with each of its own as it was right before the first.</summary>
    public IReadOnlyList<string> Before(IReadOnlyList<string> begin) =>
        [.. begin.Where(l => !was.ContainsKey(Undo.Key(l))), .. was.Values.OfType<string>()];

    /// <summary>The settings as the command left them: begin with its own changes, nothing of others.</summary>
    public IReadOnlyList<string> After(IReadOnlyList<string>? begin = null) =>
        [.. (begin ?? []).Where(l => !Left.ContainsKey(Undo.Key(l))), .. Left.Values.OfType<string>()];

    /// <summary>Its own settings that still are as it left them - or that the instrument has moved by itself: a single shot
    /// stops the captures, a failing mask test too.</summary>
    public HashSet<string> Standing(Scope scope, IReadOnlyList<string> now)
    {
        var told = now.ToDictionary(Undo.Key);
        var single = Left.Values.Any(l => l != null && l.EndsWith("=single", StringComparison.Ordinal));
        return [.. Left.Keys.Where(k => told.GetValueOrDefault(k) == Left[k] || k.Length == 0 && single ||
                                        told.GetValueOrDefault(k) is { } line && scope.Itself(line) != null)];
    }
}
