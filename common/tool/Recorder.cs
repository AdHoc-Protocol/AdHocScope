// The recorder, a part of the gateway. It waits among the viewers for an order ( Viewer.Record ), takes the data of the
// instrument from inside the gateway ( Inside.cs: its bytes, no socket between ) and writes it into captures/<name>.adh.
// It is passive: a stream or frames that run are taken as they are; only where the instrument sends neither to anyone
// does it ask for frames. It also serves the
// recordings over HTTP: /r/<name> the data file, /x/<name> a workbook ready to read ( Excel.Book.cs ), and for Excel
// a query ( /q/<name> ) that loads binary tables ( /o, /f: Excel.cs ); without a name each is of the newest
// recording, whichever it is when asked.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope.Files;

internal sealed class Recorder(string gateway, int port, string? key = null) // key: lets a page of anywhere in, as the gateway's
{
    public const int Port = 8511;

    /// <summary>The recording that runs.</summary>
    sealed class Running
    {
        public required string Name;
        public required uint? Seconds;
        public required Gated Of; // the instrument, opened for this recording
        public required FileStream File;
        public required DataWriter Writer;
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public bool? Stream; // the recording is of a stream, or of captures; null - nothing came yet
        public long Items, Told = 1000; // packs of data written; when to tell next, ms
    }

    readonly Live live = new(gateway, port);

    // one thread does all the work, so that nothing here is changed by two
    readonly BlockingCollection<Action> work = [];
    Meeting? meeting;
    Running? running;
    long dial; // when to try the gateway again
    string said = "";

    static string Folder => Scope.Folder;
    static string PathOf(string name) => Path.Combine(Folder, name + ".adh");

    public void Start()
    {
        Web.Listen(port, Serve, key);
        new Thread(Work) { IsBackground = true, Name = "recorder" }.Start();
        Console.WriteLine($"recorder: recordings in {Path.GetFullPath(Folder)}, served at http://127.0.0.1:{port}/r/<name> the data file, /x/<name> and /q/<name> ( Excel ), the instrument now at /w and /p");
    }

    void Work()
    {
        while (true)
        {
            try
            {
                if (work.TryTake(out var job, 100))
                    job();
                Tick();
            }
            catch (Exception e)
            {
                Console.WriteLine("recorder: " + e.Message);
                try
                {
                    if (running != null)
                        End(Packs.Fault.Failed, e.Message);
                }
                catch (Exception again) when (again is IOException or ScopeException)
                {
                    running = null;
                }
            }
        }
    }

    void Tick()
    {
        if (meeting is not { IsOpen: true } && Environment.TickCount64 >= dial)
        {
            dial = Environment.TickCount64 + 1000;
            Meeting? meet = null;
            try
            {
                meet = new Meeting(gateway);
                meet.Received += message => work.Add(() => Order(message));
                meet.Start();
                meeting?.Dispose();
                meeting = meet;
                Console.WriteLine($"recorder: among the viewers at {gateway}");
                said = "";
                Tell(); // whoever is there learns that a recorder is
            }
            catch (ScopeException e)
            {
                if (e.Message != said)
                    Console.WriteLine("recorder: " + (said = e.Message));
                meet?.Dispose();
            }
        }

        if (running is not { } r)
            return;
        if (r.Of.Lost)
            End(Packs.Fault.Failed, "the instrument is gone");
        else if (r.Seconds is { } s && r.Clock.Elapsed.TotalSeconds >= s)
            End();
        else if (r.Stream == true && !r.Of.Streaming)
            End(Packs.Fault.Conflict, "another viewer ended the stream: the recording ends there");
        else if (r.Clock.ElapsedMilliseconds >= r.Told)
        {
            r.Told += 1000;
            r.Writer.Put(Now());
            r.File.Flush();
            Tell();
        }
    }

    static Packs.TimeMark Now() => new((ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    // ------------------------------------------------------------------------------------------- the orders

    void Order(Message message)
    {
        foreach (var pack in message.Packs)
            switch (pack)
            {
                case Packs.Viewer_.Record order:
                    Begin(order);
                    break;
                case StopOrder:
                    if (running != null)
                        End();
                    else
                        Tell();
                    break;
                case ListOrder:
                    Tell();
                    List();
                    break;
            }
    }

    void Say(Action<DataWriter> write)
    {
        try
        {
            meeting?.Send(write);
        }
        catch (ScopeException e)
        {
            Console.WriteLine("recorder: " + e.Message);
        }
    }

    void Tell() => Say(w => w.Put(running is { } r
        ? new Packs.Viewer_.Recording { name = r.Name, seconds = r.Clock.Elapsed.TotalSeconds, bytes = (ulong)r.File.Length, port = (ushort)port }
        : new Packs.Viewer_.Recording { port = (ushort)port }));

    void Refuse(Packs.Fault fault, string text)
    {
        Console.WriteLine("recorder: refused: " + text);
        Say(w => w.Put(new Packs.Problem { fault = fault, text = text.Length <= Packs.@const.MAX_TEXT ? text : text[..Packs.@const.MAX_TEXT] }));
    }

    void List()
    {
        var files = Directory.Exists(Folder)
            ? new DirectoryInfo(Folder).GetFiles("*.adh").Where(f => Plain(Path.GetFileNameWithoutExtension(f.Name)) && Recording(f))
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(Packs.Viewer_.MAX_LISTED).ToArray()
            : [];
        var list = new Packs.Viewer_.Recordings();
        var items = list.files_new(files.Length)!;
        for (var i = 0; i < files.Length; i++)
        {
            var item = new Packs.Viewer_.Stored
            {
                name = Path.GetFileNameWithoutExtension(files[i].Name),
                // the folder lags behind a file that is being written
                bytes = (ulong)(running is { } r && files[i].Name.Equals(r.Name + ".adh", StringComparison.OrdinalIgnoreCase) ? r.File.Length : files[i].Length),
                written_ms = (ulong)new DateTimeOffset(files[i].LastWriteTimeUtc).ToUnixTimeMilliseconds(),
            };
            if (i < items.Count)
                items[i] = item;
            else
                items.Add(item);
        }
        Say(w => w.Put(list));
    }

    // the captures kept in the same folder are no recordings
    bool Recording(FileInfo file) => file.Name.Equals(running?.Name + ".adh", StringComparison.OrdinalIgnoreCase) || CommonFile.Timed(file);

    /// <summary>A name of a recording: of a file in the folder, and no other.</summary>
    static bool Plain(string name) =>
        name.Length is > 0 and <= Packs.@const.MAX_NAME && name[0] != '.' && name[^1] is not ('.' or ' ') &&
        name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0 && !name.Any(char.IsControl) &&
        name.Split('.')[0].TrimEnd().ToUpperInvariant() is not ("CON" or "PRN" or "AUX" or "NUL" or
            "COM0" or "COM1" or "COM2" or "COM3" or "COM4" or "COM5" or "COM6" or "COM7" or "COM8" or "COM9" or
            "LPT0" or "LPT1" or "LPT2" or "LPT3" or "LPT4" or "LPT5" or "LPT6" or "LPT7" or "LPT8" or "LPT9");

    void Begin(Packs.Viewer_.Record order)
    {
        if (running != null)
        {
            Refuse(Packs.Fault.Busy, $"the recorder records already: {running.Name}");
            return;
        }
        var name = order.name?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            var date = DateTime.Now.ToString("'rec'-yyyyMMdd-HHmmss", CultureInfo.InvariantCulture); // typed without quotes
            name = date;
            for (var n = 2; File.Exists(PathOf(name)); n++)
                name = $"{date}-{n}";
        }
        if (!Plain(name))
        {
            Refuse(Packs.Fault.Unsupported, $"not a name of a file: {name}");
            return;
        }
        if (File.Exists(PathOf(name)))
        {
            Refuse(Packs.Fault.Conflict, $"there is a recording {name} already");
            return;
        }

        Gated? of = null;
        FileStream? file = null;
        try
        {
            of = Instrument.Open(gateway);
            var from = of;
            // joins the instrument; what comes waits in the queue of this thread, behind the head of the file
            of.Feed((item, first) => work.Add(() => Take(from, item, first)), why => work.Add(() =>
            {
                if (running?.Of == from)
                    End(Packs.Fault.Conflict, why);
            }));
            Directory.CreateDirectory(Folder);
            file = new FileStream(PathOf(name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            var writer = new DataWriter(file).Put(of.Signature).Put(of.Passport).Put(Now());
            Settings(writer, of);
            running = new Running { Name = name, Seconds = order.seconds_hasValue ? order.seconds : null, Of = of, File = file, Writer = writer };
        }
        catch (Exception e) when (e is ScopeException or IOException or UnauthorizedAccessException)
        {
            running = null;
            of?.Dispose();
            if (file != null)
            {
                file.Dispose();
                File.Delete(PathOf(name));
            }
            Refuse(Packs.Fault.Failed, e.Message);
            return;
        }
        Console.WriteLine($"recorder: records {name}");
        Tell();
    }

    /// <summary>How the instrument is set as the recording begins, in its own words, a note a line: for whoever reads the file.
    /// An instrument that does not say it leaves no note.</summary>
    static void Settings(DataWriter writer, Gated of)
    {
        string said;
        try
        {
            said = of.State();
        }
        catch (Exception e) when (e is ScopeException or IOException or TimeoutException)
        {
            return;
        }

        const int most = 180; // of a Note.text
        foreach (var line in said.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            for (var from = 0; from < line.Length;)
            {
                var to = line.Length - from <= most ? line.Length : line.LastIndexOf(' ', from + most, most) is var space && space > from ? space : from + most;
                writer.Put(new Packs.Note { by = Excel.SettingsNote, unix_ms = Now().unix_ms, text = line[from..to].Trim() });
                from = to;
            }
    }

    /// <summary>A pack of data of the instrument, into the file.</summary>
    void Take(Gated from, object item, ulong first)
    {
        if (running is not { } r || r.Of != from)
            return;
        if (item is not Packs.MeterReading) // a reading of the multimeter comes beside either kind
            r.Stream ??= item is not Packs.Capture;
        if (item is Packs.Capture)
            r.Writer.Put(Now()); // when each capture came: the screens of a slow time base overlap
        r.Writer.Put(item, first);
        if (item is Packs.Capture or Packs.StreamData or Packs.LinesData or Packs.MeterReading)
            r.Items++;
    }

    void End(Packs.Fault? fault = null, string? text = null)
    {
        if (running is not { } r)
            return;
        running = null;
        var seconds = r.Clock.Elapsed.TotalSeconds;
        long bytes = 0;
        try
        {
            r.Writer.Put(Now());
            bytes = r.File.Length;
            r.File.Dispose();
            if (r.Items == 0)
            {
                File.Delete(PathOf(r.Name)); // nothing was recorded: no file to open
                bytes = 0;
                fault ??= Packs.Fault.Failed;
                text ??= "nothing came from the instrument: nothing recorded ( is it triggered? )";
            }
            else
                Console.WriteLine($"recorder: {r.Name} recorded, {Units.Si(seconds, "s", 3)}, {bytes} bytes");
        }
        finally
        {
            r.File.Dispose();
            r.Of.Dispose();
        }
        if (fault is { } f)
            Refuse(f, text!);
        Say(w => w.Put(new Packs.Viewer_.Recording { seconds = seconds, bytes = (ulong)bytes, port = (ushort)port }));
    }

    // ------------------------------------------------------------------------------------------- HTTP

    async Task Serve(Request request)
    {
        var path = request.Path;
        if (request.Method != "GET")
        {
            await request.Refuse(405, "only GET here");
            return;
        }
        if (path.Length == 2 && Live.Letters.Contains(path[1])) // the instrument as it is now, no recording ( Live.cs )
        {
            await live.Serve(request);
            return;
        }
        // a letter for what of a recording: r - the data file, x - a workbook, q - the query, o and f - the bytes the
        // query loads; behind it the name, without one the newest when it is asked for
        var (what, asked) = path.Split('/') switch
        {
            ["", var letter] => (letter, null),
            ["", var letter, var of] => (letter, of),
            _ => ("", (string?)null),
        };
        var newest = asked == null;
        if (what is not ("r" or "x" or "q" or "o" or "f"))
        {
            await request.Refuse(404, "nothing here: /r/<name> the data file, /x/<name> workbook, /q/<name> query, /o/<name> rows, /f/<name> samples; without a name the newest; the instrument now: /w workbook, /p query, /g /t /u /a /k tables; all paths: /h at the gateway");
            return;
        }
        var name = newest ? Newest() : asked;
        if (name == null || !Plain(name) || !File.Exists(PathOf(name)))
        {
            await request.Refuse(404, "no such recording");
            return;
        }
        if (running?.Name.Equals(name, StringComparison.OrdinalIgnoreCase) == true)
        {
            await request.Refuse(409, "it is being recorded: stop first");
            return;
        }
        if (what is "q" or "o" or "f")
        {
            await ForExcel(request, what, name, newest);
            return;
        }
        if (what == "r")
        {
            await request.Send("application/octet-stream", File.OpenRead(PathOf(name)), Request.Saved(name + ".adh"));
            return;
        }

        await SendBook(request, name);
    }

    /// <summary>The workbook of a recording: made whole before it is sent, on the disk, so that a long one takes no memory.</summary>
    async Task SendBook(Request request, string name)
    {
        var made = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
        double? Number(string key) => double.TryParse(request.Asked(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        try
        {
            Excel.Book(made, PathOf(name), name, request.Asked("date"), request.Asked("hours"), Number("from"), Number("to"));
        }
        catch (Exception e) when (e is ScopeException or IOException or OutOfMemoryException)
        {
            made.Dispose();
            await request.Refuse(500, e.Message);
            return;
        }

        made.Position = 0;
        await request.Send("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", made, Request.Saved(name + ".xlsx"));
    }

    string? Newest() => !Directory.Exists(Folder) ? null : new DirectoryInfo(Folder).GetFiles("*.adh")
        .OrderByDescending(f => f.LastWriteTimeUtc)
        .Where(f => Path.GetFileNameWithoutExtension(f.Name) is var name && Plain(name) && !name.Equals(running?.Name, StringComparison.OrdinalIgnoreCase) && CommonFile.Timed(f))
        .Select(f => Path.GetFileNameWithoutExtension(f.Name)).FirstOrDefault();

    async Task ForExcel(Request request, string what, string name, bool newest)
    {
        double? Number(string key) => double.TryParse(request.Asked(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        var rows = (int)Math.Clamp(Number("rows") ?? 1000, 1, Excel.Sheet);
        byte[] body;
        try
        {
            if (what == "q")
            {
                var of = newest ? "" : "/" + Uri.EscapeDataString(name);
                body = Encoding.UTF8.GetBytes(Excel.Query(PathOf(name), $"http://{request.Header("host")}", of, request.Asked("what") == "samples", Number("from"), Number("to"), rows));
            }
            else
                body = what == "f" ? Excel.Samples(PathOf(name), Number("from"), Number("to")) : Excel.Summary(PathOf(name), Number("from"), Number("to"), rows);
        }
        catch (Exception e) when (e is ScopeException or IOException or OutOfMemoryException)
        {
            await request.Refuse(500, e.Message);
            return;
        }
        await request.Respond(200, what == "q" ? "text/plain; charset=utf-8" : "application/octet-stream", body);
    }
}
