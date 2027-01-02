// A data file as a recording on one time line, and a recording written as a data file: its captures with the clock of
// their TimeMarks, the same packs the recorder writes.

using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope.Files;

public static class Recordings
{
    /// <summary>A recording or capture by its name in the folder of captures, or a .adh or .csv by its path; null: no
    /// such file here.</summary>
    internal static History? Local(string name)
    {
        if (name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            return History.Of(Csv.Read(name));
        if (name.EndsWith(".adh", StringComparison.OrdinalIgnoreCase) && File.Exists(Scope.Local(name)))
            return Read(name);
        var path = Scope.PathOf(name);
        return File.Exists(path) ? Read(path, name) : null;
    }

    /// <summary>The captures of a data file one after another at the clock of their marks, or its stream.</summary>
    public static History Read(string path, string? name = null)
    {
        if (!File.Exists(path))
            throw new ScopeException($"no file {path}");
        using var from = File.OpenRead(path);
        var file = CommonFile.Parse(from);
        var history = new History { Name = name ?? Path.GetFileNameWithoutExtension(path), StartMs = file.StartMs };
        // the channels under the names the file has for them
        string? Named(int n) => file.Passport?._channels is { } list && n < list.Count ? list[n].name?.ToLowerInvariant() : null;
        var parts = file.Parts(Named);
        if (parts.Count == 0)
            return history.Add(file.ToCapture(channel => channel.ToLowerInvariant())); // nothing in it: says what it holds
        double At(ulong ms) => ms > file.StartMs ? (ms - file.StartMs) / 1000.0 : 0;
        var timed = new (double, Capture)[parts.Count];
        for (var i = 0; i < parts.Count;)
        {
            // captures under one mark came one after another until the next mark: spread over that time
            var n = 1;
            while (i + n < parts.Count && parts[i + n].Ms == parts[i].Ms)
                n++;
            var next = i + n < parts.Count ? parts[i + n].Ms : file.EndMs;
            var each = next > parts[i].Ms ? (At(next) - At(parts[i].Ms)) / n : 0;
            for (var k = 0; k < n; k++, i++)
                timed[i] = (At(parts[i - k].Ms) + k * each, parts[i].Capture);
        }
        history.OnClock(timed);
        for (var i = 0; i < history.Parts.Count; i++)
            history.Parts[i].Capture.Name = history.Parts.Count == 1 ? history.Name : $"{history.Name} #{i + 1}";
        return history;
    }

    /// <summary>A recording as a data file: a recording made of captures of a script, of a table of another device, or a
    /// part cut out of a longer one. start: the clock at its second 0 when the history does not say.</summary>
    public static void Write(string path, History history, DateTimeOffset? start = null, string instrument = "a recording of the computer")
    {
        if (history.Parts.Count == 0)
            throw new ScopeException("an empty recording", "add captures to it first");
        var passport = new Packs.Passport();
        var names = history.Inputs;
        var channels = passport.channels_new(names.Length)!;
        channels.Clear();
        foreach (var name in names)
            channels.Add(new Packs.ChannelSpec { name = name });
        var zero = history.StartMs != 0 ? history.StartMs : (ulong)(start ?? DateTimeOffset.Now).ToUnixTimeMilliseconds();

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var to = File.Create(path);
        var writer = new DataWriter(to).Put(new Packs.Signature
        {
            magic = Packs.@const.MAGIC, format = Packs.@const.FORMAT, instrument = instrument,
            viewer = "adhocscope, https://adhoc-protocol.github.io/AdHocScope",
        }).Put(passport);
        foreach (var (at, c) in history.Parts)
        {
            writer.Put(new Packs.TimeMark(zero + (ulong)Math.Round(at * 1000)));
            foreach (var (pack, first) in Format.Of(c, name => (byte)Math.Max(0, Array.IndexOf(names, name)), _ => 1))
                writer.Put(pack, first);
        }
        writer.Put(new Packs.TimeMark(zero + (ulong)Math.Round(history.Seconds * 1000)));
    }
}
