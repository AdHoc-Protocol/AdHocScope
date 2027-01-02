// What the tools of the web page do, as commands: the long recorder ( longrec ), catching the words of a serial line off
// the stream ( catch ), a signal against a known good one ( ref ), live data for Excel ( excel ). The same for every
// instrument.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

/// <summary>The words of the commands that need only files.</summary>
internal static class PageFiles
{
    public const double Tolerance = 0.1;

    public static double? Number(Func<string, string?> take, string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;

    public static bool On(Func<string, string?> take, string key) => take(key)?.ToLowerInvariant() switch
    {
        null or "off" or "0" or "false" => false,
        "on" or "1" or "true" => true,
        var other => throw new ScopeException($"bad value {key}={other}", $"{key}=on|off"),
    };

    static string Word(IReadOnlyList<string> words, int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"give {what}", "see h");

    /// <summary>Runs the command when it needs no instrument; null - it needs one.</summary>
    public static int? Run(string command, IReadOnlyList<string> words, Func<string, string?> take)
    {
        var verb = words.Count > 0 ? words[0].ToLowerInvariant() : "";
        if (command == "longrec" && verb == "show")
        {
            var rows = (int)(Number(take, "rows", 'n') ?? 20);
            var csv = take("csv");
            var record = LongRecord.Kept(words.Count > 1 ? words[1] : take("name") ?? "log");
            Console.WriteLine(record.Told(rows));
            if (csv != null)
            {
                record.Csv(csv);
                Console.WriteLine($"table: {csv}");
            }
            return 0;
        }
        if (command != "ref")
            return null;
        switch (verb)
        {
            case "" or "list":
                List();
                return 0;
            case "show":
            {
                var kept = Reference.Load(Word(words, 1, "the name of the reference"));
                Console.WriteLine($"{kept.Shape}\n{Units.Si(kept.Rate, "S/s")}, {Units.Si(kept.Volts.Length / kept.Rate, "s", 3)} taken; its window {Units.Volts(kept.Low)}..{Units.Volts(kept.High)}");
                return 0;
            }
            case "diff":
            {
                var tolerance = (Number(take, "tol", '%') ?? 100 * Tolerance) / 100;
                var good = Reference.Load(Word(words, 1, "the reference"));
                var other = Reference.Load(Word(words, 2, "the record to compare with it"));
                var verdict = Pulses.Compare(good.Shape, Pulses.Of(other.Volts, other.Rate, good.Shape), tolerance);
                Console.WriteLine(verdict);
                return verdict.Pass ? 0 : 2;
            }
            case "del":
            {
                var path = Reference.Find(Word(words, 1, "the name of the reference"), mustExist: true);
                if (!path.EndsWith(".ref.adh", StringComparison.OrdinalIgnoreCase))
                    throw new ScopeException($"{words[1]} is no reference", "see: rl");
                File.Delete(path);
                Console.WriteLine($"deleted: {words[1]}");
                return 0;
            }
            case "rename":
            {
                var from = Reference.Find(Word(words, 1, "the name of the reference"), mustExist: true);
                var to = Scope.PathOf(Word(words, 2, "the new name") + ".ref");
                if (File.Exists(to))
                    throw new ScopeException($"there is a reference {words[2]} already", "rk it first, or another name");
                File.Move(from, to);
                Console.WriteLine($"renamed: {words[1]} -> {words[2]}");
                return 0;
            }
            case "record" or "compare":
                return null;
            default:
                throw new ScopeException($"rf {verb}: no such thing", "rr rm rd rw rl rk rn, see h");
        }
    }

    static void List()
    {
        var files = Directory.Exists(Scope.Folder) ? Directory.GetFiles(Scope.Folder, "*.ref.adh").Order().ToArray() : [];
        if (files.Length == 0)
            Console.WriteLine("no references yet: rr <name>");
        foreach (var file in files)
        {
            var name = Path.GetFileName(file)[..^".ref.adh".Length];
            try
            {
                Console.WriteLine($"  {name}  {Reference.Load(name).Shape}  ( {File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} )");
            }
            catch (ScopeException e)
            {
                Console.WriteLine($"  {name}  {e.Message}");
            }
        }
    }
}

/// <summary>A record a signal is compared by: its volts, and their pulses.</summary>
internal sealed record Reference(float[] Volts, double Rate, double Low, double High, Pulses Shape)
{
    /// <summary>The file of a name: name.ref.adh, else a kept capture of that name; or the path of an .adh ( one the web
    /// page saved ).</summary>
    public static string Find(string name, bool mustExist)
    {
        if (name.EndsWith(".adh", StringComparison.OrdinalIgnoreCase))
            return File.Exists(Scope.Local(name)) ? name : throw new ScopeException($"no file {name}");
        var path = Scope.PathOf(name + ".ref");
        if (File.Exists(path))
            return path;
        var plain = Scope.PathOf(name);
        return File.Exists(plain) ? plain : mustExist ? throw new ScopeException($"no reference {name}", "see: rl") : path;
    }

    public static Reference Load(string name)
    {
        using var file = File.OpenRead(Find(name, mustExist: true));
        var c = CommonFile.Parse(file).ToCapture();
        if (c.Channels.Count == 0)
            throw new ScopeException($"{name} holds no analog signal", "a reference is a record of volts");
        var channel = c.Channels[0];
        return new Reference(channel.Volts, c.Rate, channel.Low, channel.High, Pulses.Of(channel.Volts, c.Rate));
    }

    /// <summary>The record as a data file: the samples of a stream as codes whose scale spans the window of the record,
    /// as the web page writes a reference.</summary>
    public static void Write(string path, Packs.Signature signature, Packs.Passport passport, float[] volts, double rate, double low, double high)
    {
        var step = (high - low) / 4095;
        if (!(step > 0) || !double.IsFinite(step))
            step = 1e-3;
        var zero = (int)Math.Clamp(Math.Round(-low / step), 0, 4095);
        // a thousand ticks a sample, so that the rate is kept to a thousandth; a rate too high for that in whole ticks
        var fine = rate * 1000 <= uint.MaxValue;
        var start = new Packs.StreamStart
        {
            tick_hz = (uint)Math.Round(fine ? rate * 1000 : rate), period = fine ? 1000u : 1u,
            format = Packs.SampleFormat.U16, divisor = 16, lines = 0, width = 0,
        };
        var slots = start.slots_new(1)!;
        slots.Clear();
        slots.Add(new Packs.Slot
        {
            channel = 0, kind = Packs.SlotKind.Value, nv_per_code = (uint)Math.Round(step * 1e9), zero_q8 = zero * 256,
            probe_tenths = 10, // volts at the tip: a probe of 1
        });
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var to = File.Create(path);
        var writer = new DataWriter(to).Put(signature).Put(passport).Put(start);
        var most = Packs.@const.MAX_STREAM_BYTES / 2;
        for (var first = 0; first < volts.Length; first += most)
        {
            var codes = new List<byte>(2 * Math.Min(most, volts.Length - first));
            for (var i = first; i < Math.Min(volts.Length, first + most); i++)
            {
                var code = (ushort)Math.Clamp(Math.Round((volts[i] / step + zero) * 16), 0, ushort.MaxValue);
                codes.Add((byte)code);
                codes.Add((byte)(code >> 8));
            }
            writer.Put(new Packs.StreamData { _codes = codes }, (ulong)first);
        }
    }
}

internal sealed partial class NoInstrument : IPageTools
{
    int IPageTools.PageTool(string command, IReadOnlyList<string> words, Func<string, string?> take) =>
        PageFiles.Run(command, words, take) ?? throw Absent!;
}

public abstract partial class Gated : IPageTools
{
    int IPageTools.PageTool(string command, IReadOnlyList<string> words, Func<string, string?> take) =>
        PageFiles.Run(command, words, take) ?? command switch
        {
            "longrec" => LongWords(words, take),
            "catch" => CatchWords(words, take),
            "ref" => ReferenceWords(words, take),
            "excel" => ExcelWords(words, take),
            _ => throw new ScopeException($"unknown command {command}", "see h"),
        };

    // ------------------------------------------------------------------------------------------- the long recorder

    int LongWords(IReadOnlyList<string> words, Func<string, string?> take)
    {
        var every = PageFiles.Number(take, "every", 's') ?? 1;
        var source = take("src")?.ToLowerInvariant() ?? "ch1";
        var name = take("name") ?? "log";
        var rows = (int)(PageFiles.Number(take, "rows", 'n') ?? 20);
        var csv = take("csv");
        var stream = PageFiles.On(take, "stream");
        var rate = PageFiles.Number(take, "rate", 'f');
        if (words.Count != 1)
            throw new ScopeException("lr <seconds>, or ls [name]", "for example lr 600 every=1s; see h");
        var record = LongLog(Units.Parse(words[0], 's', "seconds"), every, name, source, stream, rate);
        if (csv != null)
            record.Csv(csv);
        Console.WriteLine(record.Told(rows));
        Console.WriteLine($"kept in {name}.adh" + (csv != null ? $" and {csv}" : "") + "; ls " + name);
        return 0;
    }

    /// <summary>
    /// The long recorder, for hours: of every interval the lowest, mean and highest volts, kept as name.adh ( LogPoints
    /// packs, as the web page writes them ). It takes captures, between two of them nothing is seen; where a stream runs,
    /// or stream is wanted, it takes the stream without gaps. The file is written every half minute too.
    /// </summary>
    public LongRecord LongLog(double seconds, double every = 1, string name = "log", string source = "ch1", bool stream = false, double? rate = null)
    {
        _ = State(); // joined
        source = source.ToLowerInvariant();
        var channel = Array.FindIndex(Profile.Inputs, i => i.Equals(source, StringComparison.OrdinalIgnoreCase));
        if (channel < 0 && source.StartsWith("ch") && int.TryParse(source.AsSpan(2), out var n) && n >= 1 && n <= Profile.Inputs.Length)
            channel = n - 1;
        if (channel < 0)
            throw new ScopeException($"lr records volts of an input, not {source}", "src=" + string.Join('|', Profile.Inputs));
        if (!(every >= 0.1 && seconds >= every && seconds / every <= LongRecord.Most))
            throw new ScopeException("bad interval or length", "every= from 100ms, the length at least one interval");
        var path = PathOf(name);
        stream |= Streaming;
        // two instruments have their own long record: it sets up what they need for it
        if (!stream && channel == 0 && this is Dso5012h old)
            return old.Log(seconds, every, name);
        if (!stream && channel == 0 && this is DsoTc3 tc3)
            return tc3.Log(seconds, every, name);

        var log = new LongRecord(every, (int)Math.Round(seconds / every), DateTimeOffset.UtcNow) { Channel = (byte)channel };
        Directory.CreateDirectory(Folder);
        using var step = Busy.Step("long record", seconds);
        var clock = Stopwatch.StartNew();
        var written = 0.0;
        void Flush()
        {
            using var file = File.Create(path);
            log.Write(file, Signature, Passport);
        }
        void Kept() // cancelled: what is recorded stays
        {
            Flush();
            Console.WriteLine($"cancelled after {Units.Si(clock.Elapsed.TotalSeconds, "s", 3)}: what was recorded is kept, ls {name}");
        }
        void Due()
        {
            if (Busy.Current?.Wanted == true)
            {
                Kept();
                Busy.Halt();
            }
            Busy.Done(clock.Elapsed.TotalSeconds / seconds);
            if (clock.Elapsed.TotalSeconds - written < 30)
                return;
            Flush();
            written = clock.Elapsed.TotalSeconds;
        }

        if (stream)
        {
            var per = 0.0;              // samples of an interval
            long position = 0;          // samples from the start, the lost ones included
            long waiting = 0;           // lost before the first run told the rate

            // samples at their place: an interval that is over is closed
            void Put(ReadOnlySpan<float> volts, long gone)
            {
                while (log.Count < log.Min.Length && (gone > 0 || volts.Length > 0))
                {
                    var end = (long)Math.Round((log.Count + 1) * per);
                    var room = end - position;
                    if (gone > 0)
                    {
                        var skip = Math.Min(room, gone);
                        (position, gone) = (position + skip, gone - skip);
                    }
                    else
                    {
                        var count = (int)Math.Min(room, volts.Length);
                        log.Add(volts[..count]);
                        position += count;
                        volts = volts[count..];
                    }
                    if (position >= end)
                        log.Close();
                }
            }

            var why = Listen(source, Math.Min(Profile.MaxStream, rate ?? 100_000), seconds + 10, run =>
            {
                if (per == 0)
                {
                    per = run.Rate * every;
                    Put([], waiting);
                }
                Put(run.Volts, 0);
                Due();
                return log.Count < log.Min.Length;
            }, gone =>
            {
                if (per == 0)
                    waiting += gone;
                else
                    Put([], gone);
            });
            if (why != null)
                Console.WriteLine("ended early: " + why);
        }
        else
        {
            using var series = Series();
            while (log.Count < log.Min.Length)
            {
                Due();
                Capture? c;
                try
                {
                    c = Take(Math.Clamp(log.Min.Length * every - clock.Elapsed.TotalSeconds, 1, 3));
                }
                catch (CancelledException)
                {
                    Kept();
                    throw;
                }
                while (log.Count < log.Min.Length && clock.Elapsed.TotalSeconds >= (log.Count + 1) * every)
                {
                    log.Close();
                    Due();
                }
                if (c != null && log.Count < log.Min.Length)
                    log.Add(c[source]);
            }
        }
        Flush();
        return log;
    }

    // ------------------------------------------------------------------------------------------- catching words

    sealed class Heard
    {
        public required byte[] Bytes;
        public required int Errors;
        public required bool Cut;
        public double At, Last;
        public int Count = 1;
    }

    int CatchWords(IReadOnlyList<string> words, Func<string, string?> take)
    {
        var source = take("src")?.ToLowerInvariant() ?? "ch1";
        var baud = PageFiles.Number(take, "baud", 'f');
        var format = take("fmt")?.ToUpperInvariant();
        var invert = take("inv") is { } inv ? inv is "on" or "1" : (bool?)null;
        var rate = PageFiles.Number(take, "rate", 'f');
        var wanted = take("text");
        var first = PageFiles.On(take, "first");
        var most = (int)(PageFiles.Number(take, "words", 'n') ?? 100);
        var hex = PageFiles.On(take, "hex");
        var save = take("save");
        if (words.Count > 1)
            throw new ScopeException("cx [seconds] [key=value ...]", "text with spaces in text=\"...\"; see h");
        var seconds = words.Count > 0 ? Units.Parse(words[0], 's', "seconds") : 30;
        if (!Profile.HasStream)
            throw new ScopeException($"{Profile.Instrument}: no stream without gaps, words can not be caught", "w, or c then ua");
        if (baud * 3 > Profile.MaxStream)
            throw new ScopeException($"{Units.Si(baud!.Value, "Bd")} is too fast for the stream of this instrument", "record the line with c at a high rate= and ua");

        // the speed known sets the rate of the stream; unknown, the fastest measures it
        var asked = rate ?? Math.Min(Profile.MaxStream, baud is { } b ? b * 16 : 400_000);
        var caught = new List<Heard>();
        var stop = false;
        Listener? listener = null;
        double used = 0, low = 0, high = 0;
        double speed = baud ?? 0;           // the setting the words are read with
        var form = format;
        var inverted = invert;
        var tail = "";                      // the end of what ran by, for a wanted text that lies over two pieces
        var found = wanted == null;
        var clock = Stopwatch.StartNew();
        byte[] running = [];                // the bytes of a line that does not pause
        var runningErrors = 0;
        (float[] Volts, double Rate, double Low, double High, int Start)? shown = null;

        Uart? Read(float[] v, double? at, string? fmt, bool? inv)
        {
            try
            {
                return Decoders.Uart(v, used, at, fmt, inv);
            }
            catch (ScopeException)
            {
                return null; // a spike, not a word
            }
        }

        double Speed(float[] traffic)
        {
            if (Read(traffic, baud, format, invert) is not { Bytes.Length: > 0 } u)
                return 0;
            (speed, form, inverted) = (u.Baud, u.Format, u.Invert);
            return u.Baud;
        }

        int Hear(Caught c)
        {
            if (stop)
                return c.Volts.Length;
            var u = Read(c.Volts, speed > 0 ? speed : null, form, inverted);
            if (u == null || u.Errors > 0)
                // the sender may have changed its speed or its format
                if (Read(c.Volts, baud, format, invert) is { Errors: 0, Bytes.Length: >= 3 } other)
                    u = other;
            if (u == null || u.Bytes.Length == 0)
                return c.Volts.Length;
            (speed, form, inverted) = (baud ?? u.Baud, u.Format, u.Invert);
            if (u.Bytes.Length >= 3 && u.Errors == 0 && baud == null)
                listener!.Tune(u.Baud);
            var text = Encoding.Latin1.GetString(u.Bytes);
            var at = clock.Elapsed.TotalSeconds;
            shown = (c.Volts, used, low, high, c.Start);
            if (c.Cut || c.Joined) // a piece of a line that does not pause, or of a very long message
            {
                running = [.. running, .. u.Bytes];
                runningErrors += u.Errors;
                if (running.Length > 1 << 16)
                    running = running[^(1 << 16)..];
                if (wanted != null)
                {
                    var both = tail + text;
                    found |= both.Contains(wanted);
                    tail = wanted.Length > 1 ? both[Math.Max(0, both.Length - wanted.Length + 1)..] : "";
                    stop |= first && found;
                }
                // read as far as the middle of the last stop bit: the next piece goes on from there
                var bit = used / u.Baud;
                var end = u.Starts[^1] + bit * u.FrameBits;
                return Math.Clamp((int)Math.Floor(end - bit / 2), 1, c.Volts.Length);
            }
            if (wanted != null && !text.Contains(wanted))
                return c.Volts.Length;
            found = true;
            if (caught.Count > 0 && caught[^1] is { } last && at - last.Last < 2 && last.Cut == c.Cut && last.Errors == u.Errors && last.Bytes.AsSpan().SequenceEqual(u.Bytes))
                (last.Count, last.Last) = (last.Count + 1, at); // a repeating sender: one line, counted
            else
                caught.Add(new Heard { Bytes = u.Bytes, Errors = u.Errors, Cut = c.Cut, At = at, Last = at });
            stop |= first || caught.Count >= most;
            return c.Volts.Length;
        }

        using var step = Busy.Step("listening", seconds);
        var why = Listen(source, asked, seconds, run =>
        {
            if (listener == null || run.Rate != used)
            {
                (used, low, high) = (run.Rate, run.Low, run.High);
                var floor = (float)Math.Max(0.3, 8.0 / 256 * (high - low));
                listener = new Listener(floor, used, speed, Speed, Hear);
            }
            listener.Feed(run.Volts);
            return !stop && Busy.Current?.Wanted != true; // cancelled: what came is told
        }, _ => listener?.Break());
        if (!stop)
            listener?.End();

        var told = running.Length == 0 ? caught.Count : caught.Count + 1;
        Console.WriteLine(told == 0 || !found
            ? $"nothing{(wanted != null ? $" with \"{wanted}\"" : "")} was caught in {Units.Si(clock.Elapsed.TotalSeconds, "s", 3)}" +
              (speed > 0 ? $" ( {$"{Units.Si(speed, "Bd")} {form}".TrimEnd()} )" : ": the line was quiet, or its speed could not be told ( baud= )")
            : $"{Units.Si(speed, "Bd")} {form}{(inverted == true ? " inverted" : "")}, stream {Units.Si(used, "S/s")}; times from the start of the listening");
        foreach (var w in caught)
            Console.WriteLine($"+{Units.Fixed(w.At, 2)}s  {Show.Bytes(w.Bytes, hex, 400)}" +
                              (w.Count > 1 ? $"  x{w.Count}" : "") + (w.Errors > 0 ? $"  {w.Errors} errors" : "") + (w.Cut ? "  ( cut )" : ""));
        if (running.Length > 0)
            Console.WriteLine($"without a pause, {running.Length} bytes{(runningErrors > 0 ? $", {runningErrors} errors" : "")}:\n{Show.Bytes(running, hex, 2000)}");
        if (why != null)
            Console.WriteLine("ended early: " + why);
        if (save != null && shown is { } trace)
        {
            var kept = new Capture { Rate = trace.Rate, TriggerIndex = trace.Start, Triggered = true, Mode = "a caught word" };
            if (source.StartsWith('d') && int.TryParse(source.AsSpan(1), out var bit))
            {
                kept.Logic = [.. trace.Volts.Select(x => (ushort)(x > 1.65f ? 1 << bit : 0))];
                kept.LogicLines = Math.Max(8, bit + 1);
            }
            else
                kept.Channels.Add(new Channel(source, trace.Volts, trace.Low, trace.High));
            Save(save, kept);
            Console.WriteLine($"the trace of the last word is kept: ua name={save}, wv name={save}");
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------- against a reference

    // a record off the stream from the first change: seconds of it, waited for at most `wait`
    (float[] Volts, double Rate, double Low, double High, bool Lost, string? Why) FromChange(string source, double rate, double seconds, double wait, double least)
    {
        using var step = Busy.Step("waiting for a change on the line", wait);
        FromFirstChange? taken = null;
        StreamRun? line = null;
        var clock = Stopwatch.StartNew();
        var why = Listen(source, rate, wait + seconds + 10, run =>
        {
            if (taken == null)
            {
                line = run;
                taken = new FromFirstChange(run.Rate, seconds, (float)Math.Max(6.0 / 256 * (run.High - run.Low), least));
            }
            else if (run.Rate != line!.Rate || Math.Abs(run.Low - line.Low) > 1e-6 || Math.Abs(run.High - line.High) > 1e-6)
                throw new ScopeException("the settings of the input changed: start again");
            taken.Feed(run.Volts);
            if (taken.State == FromFirstChange.Phase.Armed && clock.Elapsed.TotalSeconds > wait)
                return false;
            return taken.State != FromFirstChange.Phase.Done;
        }, gone => taken?.Hole(gone));
        Busy.Halt();
        if (taken == null || taken.State == FromFirstChange.Phase.Settling)
            throw new ScopeException("too little of the line came to tell anything" + (why != null ? ": " + why : ""), "see: s");
        if (taken.State == FromFirstChange.Phase.Armed)
            throw new ScopeException($"no change on the line in {Units.Si(wait, "s", 3)}: it rests at {Units.Volts(taken.Rest)}",
                "start the board ( or make it send ) while this waits; wait= for longer");
        return (taken.Taken, line!.Rate, line.Low, line.High, taken.Lost, why);
    }

    static bool Clipped(float[] v, double low, double high)
    {
        var step = (high - low) / 4095;
        var under = low < -8 * step ? low + 8 * step : double.NegativeInfinity;
        var over = high - 8 * step;
        var n = 0;
        foreach (var x in v)
            if (x <= under || x >= over)
                n++;
        return n > v.Length * 0.002;
    }

    int ReferenceWords(IReadOnlyList<string> words, Func<string, string?> take)
    {
        var compare = words[0].ToLowerInvariant() == "compare";
        if (words.Count != 2)
            throw new ScopeException($"{Codes.Of("ref " + words[0])} <name>", "see h");
        var name = words[1];
        var source = take("src")?.ToLowerInvariant() ?? "ch1";
        var wait = PageFiles.Number(take, "wait", 's') ?? 60;
        var asked = PageFiles.Number(take, "rate", 'f');
        var lasting = compare ? null : PageFiles.Number(take, "for", 's');
        var tolerance = compare ? (PageFiles.Number(take, "tol", '%') ?? 100 * PageFiles.Tolerance) / 100 : 0;
        var save = compare ? take("save") : null;
        if (!Profile.HasStream)
            throw new ScopeException($"{Profile.Instrument}: no stream without gaps, a reference can not be taken", "cm compares captures");
        if (source.StartsWith('d'))
            throw new ScopeException("a reference is a record of volts", "src=ch1|ch2");

        var good = compare ? Reference.Load(name) : null;
        var path = compare ? "" : name.EndsWith(".adh", StringComparison.OrdinalIgnoreCase) ? Local(name) : PathOf(name + ".ref");
        var seconds = good != null ? good.Shape.Seconds : lasting ?? 5;
        // the other record is taken as fast as the reference was
        var rate = Math.Min(Profile.MaxStream, good != null ? Math.Round(good.Rate) : asked ?? 400_000);
        if (!(seconds > 0 && wait > 0) || seconds * rate > 20_000_000)
            throw new ScopeException($"{Units.Si(seconds, "s", 3)} at {Units.Si(rate, "S/s")} is too much to keep", "a shorter for= or a lower rate=");
        // a change that starts a record: of the reference a share of its swing, else 0.3 V
        var least = good != null ? Math.Max(0.3, 0.2 * (good.Shape.High - good.Shape.Low)) : 0.3;
        var taken = FromChange(source, rate, seconds, wait, least);
        var notes = new StringBuilder();
        if (taken.Lost)
            notes.Append("\nsamples were lost: repeat, or take a lower sample rate");
        if (Clipped(taken.Volts, taken.Low, taken.High))
            notes.Append("\nthe signal leaves the window of the input: change the range and record again");
        if (taken.Why != null)
            notes.Append("\nended early: " + taken.Why);

        Directory.CreateDirectory(Folder);
        void Keep(string to) => Reference.Write(to, Signature, Passport, taken.Volts, taken.Rate, taken.Low, taken.High);
        if (!compare)
        {
            Keep(path);
            Console.WriteLine($"reference {name}: {Pulses.Of(taken.Volts, taken.Rate)}, {Units.Si(taken.Rate, "S/s")}; then rm {name}{notes}");
            return 0;
        }
        Keep(PathOf("last"));
        if (save != null)
            Keep(PathOf(save));
        var verdict = Pulses.Compare(good!.Shape, Pulses.Of(taken.Volts, taken.Rate, good.Shape), tolerance);
        Console.WriteLine($"{verdict}{notes}\nwhat was taken is kept as last" + (save != null ? $" and {save}" : "") + ": wave, uart");
        return verdict.Pass ? 0 : 2;
    }

    // ------------------------------------------------------------------------------------------- live data for Excel

    int ExcelWords(IReadOnlyList<string> words, Func<string, string?> take)
    {
        var query = words.Count > 0 && words[0].ToLowerInvariant() == "query";
        var what = words.Count > (query ? 1 : 0) ? words[query ? 1 : 0].ToLowerInvariant() : "signal";
        if (what is not ("signal" or "trend") || words.Count > (query ? 2 : 1))
            throw new ScopeException("ex [signal|trend], or eq [signal|trend]", "see h");
        var rows = PageFiles.Number(take, "rows", 'n') is { } r ? (int)r : (int?)null;
        var every = (int)(PageFiles.Number(take, "every", 'n') ?? 1);
        var save = take("save");
        var name = query ? null : take("name") ?? save;
        if (query)
        {
            // the query is for the person's Excel: it goes to a file, not through the one who asks
            var path = Path.GetFullPath(Local(save == null ? Path.Combine(Folder, $"live-{what}.pq") : save.Contains('.') ? save : Path.Combine(Folder, save + ".pq")));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, LiveQuery(what == "trend", rows, every));
            Console.WriteLine($"Excel query: {path}, read every {every} min ( the person's steps: h excel )");
            return 0;
        }
        var book = LiveXlsx(what == "trend", rows, every, name, take("date"), take("hours"));
        Console.WriteLine($"kept: {book} - the instrument {(what == "trend" ? "over time" : "now")}, read again every {every} min while the gateway runs; " +
                          "the person opens it on the gateway's computer and presses Enable Content ( h excel )");
        return 0;
    }

    // the recorder gives the live tables ( Live.cs ): an address of it with what is asked
    async Task<byte[]> FromRecorder(string path)
    {
        var (now, _) = Ask();
        var url = $"http://{gateway[..gateway.LastIndexOf(':')]}:{now.port}{path}";
        try
        {
            using var web = new HttpClient();
            using var answer = await web.GetAsync(url);
            var bytes = await answer.Content.ReadAsByteArrayAsync();
            return answer.IsSuccessStatusCode ? bytes : throw new ScopeException(Encoding.UTF8.GetString(bytes), "see: s");
        }
        catch (HttpRequestException e)
        {
            throw new ScopeException($"cannot fetch {url}: {e.Message}", "look whether the recorder runs");
        }
    }

    static string LiveAsked(bool trend, int? rows, int every) =>
        $"?what={(trend ? "trend" : "signal")}&every={Math.Clamp(every, 1, 1440)}" + (rows is { } n ? "&rows=" + n : "");

    /// <summary>A workbook of Excel that reads the instrument again by itself ( the signal now, or the measurements over
    /// time ), kept under `save`; the path. every: minutes between two readings. It needs the recorder.</summary>
    public string LiveXlsx(bool trend = false, int? rows = null, int every = 1, string? save = null, string? date = null, string? hours = null)
    {
        var bytes = FromRecorder("/w" + LiveAsked(trend, rows, every) +
                                 (date != null ? "&date=" + Uri.EscapeDataString(date) : "") + (hours != null ? "&hours=" + Uri.EscapeDataString(hours) : ""))
            .GetAwaiter().GetResult();
        var path = Path.ChangeExtension(PathOf(save ?? (trend ? "live-trend" : "live-signal")), ".xlsx");
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>The query of Excel's Power Query that loads the instrument as it is now. It needs the recorder.</summary>
    public string LiveQuery(bool trend = false, int? rows = null, int every = 1) =>
        Encoding.UTF8.GetString(FromRecorder("/p" + LiveAsked(trend, rows, every)).GetAwaiter().GetResult());
}
