// The instrument as it is now, for a spreadsheet: one more viewer that is there only while somebody asks. It keeps the
// last capture, or the last second of a stream, and a history of one row a second, and serves them at the recorder's port:
// /w ( a workbook whose Power Query loads them again by itself ), /p ( the same query as text ) and the binary
// tables: /g - signal, /t - trend, /u - inputs, /a - about, /k - settings ( Excel.Live.cs ). It is passive as the recorder is:
// only where the instrument sends nothing to anyone does it ask for frames. It takes its own place among the viewers of
// the instrument, so a recording that runs is not disturbed.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope.Files;

/// <summary>What one input was: volts, hertz, the share of a period it was high; NaN - not known.</summary>
internal readonly record struct Gauge(double Min, double Max, double Mean, double Rms, double Hz, double Duty);

/// <summary>One second of the history. Day: as Excel counts it, the time of this computer.</summary>
internal sealed record Second(double Day, Gauge[] Inputs);

/// <summary>What is known at one moment. Day: when the capture came; 0 and Capture null - nothing came.</summary>
internal sealed record Shot(string Instrument, Capture? Capture, double Day, bool Stream, Second[] History, string[] Inputs, string Settings, string Why);

internal sealed class Live(string gateway, int port)
{
    /// <summary>The first letters of its paths.</summary>
    public const string Letters = "wpgtuak";

    const int Day = 86_400;           // rows of history, one a second
    const int Window = 1_000_000;     // instants of a stream that are kept, at most
    const int Waiting = 2000;         // packs on their way to the thread; more are dropped
    const int Fresh = 32;             // captures of one second that are measured, the newest
    static readonly TimeSpan Silent = TimeSpan.FromSeconds(15); // so long nothing: the instrument is joined anew

    // one thread does all the work, so that nothing here is changed by two
    readonly BlockingCollection<Action> work = [];
    readonly object starting = new();
    Thread? thread;

    Gated? of;
    bool streamed;      // of it ran a stream as it was joined
    long held;          // until when somebody is taken to be asking, ms
    long dial, heard, gathered, asked;
    string why = "", instrument = "", settings = "";
    Packs.Passport? passport;

    // what came
    readonly List<Packs.Capture> fresh = [];
    Packs.Capture? latest;
    Packs.StreamStart? start;
    readonly Queue<(ulong First, object Pack)> stream = new();
    double came;        // the day the last of it came
    bool added;         // parts of the stream since the last row of the history

    // what was made of it
    Capture? capture;
    object? made;       // of which pack `capture` is
    bool stale = true;  // of the stream: parts came since `capture` was made
    readonly List<Second> history = [];
    string[] inputs = [];

    // ------------------------------------------------------------------------------------------- the thread

    Task<T> On<T>(Func<T> job)
    {
        lock (starting)
            if (thread == null)
            {
                thread = new Thread(Work) { IsBackground = true, Name = "live" };
                thread.Start();
            }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        work.Add(() =>
        {
            try
            {
                done.SetResult(job());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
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
                Console.WriteLine("live: " + e.Message);
                why = e.Message;
                Drop();
            }
        }
    }

    void Tick()
    {
        var now = Environment.TickCount64;
        if (now >= held)
        {
            if (of != null)
                Console.WriteLine("live: nobody asks: the instrument is left");
            Drop();
            Forget();
            return;
        }

        if (of is { Lost: true })
        {
            why = "the instrument is gone";
            Drop();
        }
        else if (of != null && (of.Streaming != streamed || now - heard > Silent.TotalMilliseconds))
            Drop(); // a stream began or ended meanwhile: what is sent now is joined

        if (of == null && now >= dial)
        {
            dial = now + 2000;
            Join();
        }

        if (now - gathered >= 1000)
        {
            gathered = now;
            Gather();
        }
    }

    void Join()
    {
        Gated? joined = null;
        try
        {
            joined = Instrument.Open(gateway);
            var from = joined;
            from.Feed((item, first) =>
            {
                if (work.Count < Waiting)
                    work.Add(() => Take(from, item, first));
            }, _ => work.Add(() =>
            {
                if (of == from)
                    Drop(); // another viewer changed what is sent: joined anew, to what it sends now
            }));
            of = from;
            streamed = from.Streaming;
            heard = Environment.TickCount64;
            passport = from.Passport;
            var name = from.Signature.instrument ?? "";
            if (name != instrument)
                Forget(); // another instrument
            instrument = name;
        }
        catch (Exception e) // whatever it was, the joined is left, and it is tried again
        {
            why = e.Message;
            joined?.Dispose();
        }
    }

    void Drop()
    {
        var left = of;
        of = null;
        start = null; // the places of the next stream count anew
        stream.Clear();
        try
        {
            left?.Dispose();
        }
        catch (Exception e) when (e is ScopeException or IOException)
        {
            why = e.Message;
        }
    }

    void Forget()
    {
        fresh.Clear();
        stream.Clear();
        history.Clear();
        (latest, start, capture, made, inputs, came, added, stale, settings, asked) = (null, null, null, null, [], 0, false, true, "", 0);
    }

    // ------------------------------------------------------------------------------------------- what comes

    void Take(Gated from, object item, ulong first)
    {
        if (of != from)
            return;
        heard = Environment.TickCount64;
        came = DateTime.Now.ToOADate();
        switch (item)
        {
            case Packs.Capture c:
                latest = c;
                start = null;
                stream.Clear();
                if (fresh.Count == Fresh)
                    fresh.RemoveAt(0);
                fresh.Add(c);
                break;
            case Packs.StreamStart s:
                start = s;
                latest = null;
                fresh.Clear();
                stream.Clear();
                break;
            case Packs.StreamData or Packs.LinesData or Packs.Lost when start is { period: > 0 } s:
                stream.Enqueue((first, item));
                // the last second of it, and no more than is kept
                var span = (ulong)Math.Clamp(s.tick_hz / (double)s.period, 1000, Window);
                while (stream.Peek().First + span < first)
                    stream.Dequeue();
                added = stale = true;
                break;
        }
    }

    string? Named(int n) => passport?._channels is { } list && n < list.Count ? list[n].name : null;

    Capture? Of(Packs.Capture pack)
    {
        try
        {
            var c = CommonFile.Of(pack, Named);
            c.Name = "live";
            return c;
        }
        catch (ScopeException e)
        {
            why = e.Message;
            return null;
        }
    }

    /// <summary>The kept parts of the stream as one capture: written as a data file and read back, so that they become
    /// volts as any recording does.</summary>
    Capture? Joined()
    {
        if (of == null || start == null || stream.Count == 0)
            return null;
        var origin = ulong.MaxValue;
        foreach (var (first, _) in stream)
            origin = Math.Min(origin, first);
        var file = new MemoryStream();
        var writer = new DataWriter(file).Put(of.Signature).Put(passport!).Put(start);
        foreach (var (first, pack) in stream)
            writer.Put(pack, first - origin);
        file.Position = 0;
        try
        {
            var parts = CommonFile.Parse(file).Parts(Named);
            if (parts.Count == 0)
                return null;
            var c = parts[^1].Capture;
            c.Name = "live";
            return c;
        }
        catch (ScopeException e)
        {
            why = e.Message;
            return null;
        }
    }

    /// <summary>The last of what came as a capture, made when it is asked for.</summary>
    Capture? Last()
    {
        if (latest != null)
        {
            if (!ReferenceEquals(made, latest))
                (capture, made) = (Of(latest), latest);
        }
        else if (start != null && stale)
        {
            stale = false;
            (capture, made) = (Joined() ?? capture, null);
        }

        return capture;
    }

    /// <summary>A row of the history of what came in this second; nothing came - no row.</summary>
    void Gather()
    {
        List<Capture> seen = [];
        if (start != null)
        {
            if (added && Last() is { } c)
                seen.Add(c);
        }
        else
            foreach (var pack in fresh)
                if (Of(pack) is { } c)
                    seen.Add(c);
        fresh.Clear();
        added = false;
        if (seen.Count == 0)
            return;

        var names = seen[^1].Channels.Select(c => c.Name).ToArray();
        if (!names.SequenceEqual(inputs))
        {
            history.Clear(); // other inputs: another history
            inputs = names;
        }

        var sums = new Gauge[names.Length];
        for (var n = 0; n < names.Length; n++)
            sums[n] = new(double.PositiveInfinity, double.NegativeInfinity, 0, 0, 0, 0);
        var count = new int[names.Length];
        var beats = new int[names.Length];
        foreach (var c in seen)
        {
            var gauges = Excel.Gauges(c);
            for (var n = 0; n < names.Length; n++)
            {
                var at = c.Channels.FindIndex(ch => ch.Name == names[n]);
                if (at < 0 || double.IsNaN(gauges[at].Min))
                    continue;
                var (g, s) = (gauges[at], sums[n]);
                count[n]++;
                var beat = !double.IsNaN(g.Hz);
                if (beat)
                    beats[n]++;
                sums[n] = new(Math.Min(s.Min, g.Min), Math.Max(s.Max, g.Max), s.Mean + g.Mean, s.Rms + g.Rms * g.Rms,
                    s.Hz + (beat ? g.Hz : 0), s.Duty + (beat ? g.Duty : 0));
            }
        }

        for (var n = 0; n < names.Length; n++)
        {
            var s = sums[n];
            sums[n] = count[n] == 0 ? new(double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN)
                : new(s.Min, s.Max, s.Mean / count[n], Math.Sqrt(s.Rms / count[n]),
                    beats[n] > 0 ? s.Hz / beats[n] : double.NaN, beats[n] > 0 ? s.Duty / beats[n] : double.NaN);
        }

        if (history.Count >= Day)
            history.RemoveRange(0, Day / 24);
        history.Add(new Second(came, sums));
    }

    /// <summary>The settings as the instrument says them; asked of it not oftener than every 5 s.</summary>
    string Settings()
    {
        if (of == null || Environment.TickCount64 - asked < 5000)
            return settings;
        asked = Environment.TickCount64;
        try
        {
            settings = of.State();
        }
        catch (Exception e) when (e is ScopeException or IOException or TimeoutException)
        {
            why = e.Message;
        }

        heard = Environment.TickCount64; // the time it took is not silence of the instrument
        return settings;
    }

    Shot Look(bool told)
    {
        var last = Last();
        return new Shot(instrument, last, last == null ? 0 : came, start != null, [.. history],
            history.Count > 0 ? inputs : last?.Channels.Select(c => c.Name).ToArray() ?? [], told ? Settings() : "", why);
    }

    /// <summary>What is known, waiting up to that long until there is something: a capture, and rows of the history where
    /// they are wanted. Keeps the instrument for another `hold`.</summary>
    async Task<Shot> Seen(TimeSpan hold, int rows, bool told, double seconds = 8)
    {
        var until = Environment.TickCount64 + (long)(seconds * 1000);
        while (true)
        {
            var shot = await On(() =>
            {
                held = Math.Max(held, Environment.TickCount64 + (long)hold.TotalMilliseconds);
                Tick();
                return Look(told);
            });
            if (shot.Capture != null && shot.History.Length >= rows || Environment.TickCount64 >= until)
                return shot;
            await Task.Delay(200);
        }
    }

    // ------------------------------------------------------------------------------------------- HTTP

    public async Task Serve(Request request)
    {
        var path = request.Path;
        // w the workbook, p the query, else a table
        var letter = path.Length == 2 ? path[1] : ' ';
        var table = letter switch { 'g' => "signal", 't' => "trend", 'u' => "inputs", 'a' => "about", 'k' => "settings", _ => "" };

        double? Number(string key) => double.TryParse(request.Asked(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        var what = table is "signal" or "trend" ? table : request.Asked("what") ?? "signal";
        if (what is not ("signal" or "trend"))
        {
            await request.Refuse(400, "what=signal or trend");
            return;
        }

        var trend = what == "trend";
        var rows = (int)Math.Clamp(Number("rows") ?? (trend ? 3600 : 2000), trend ? 1 : 10, trend ? Day : 100_000);
        var every = (int)Math.Clamp(Number("every") ?? 1, 1, 1440);
        // left after ten minutes without a request, later where the requests come rarer than that
        var hold = TimeSpan.FromMinutes(Math.Max(10, 2 * every + 1));
        var address = $"http://127.0.0.1:{port}/";
        try
        {
            if (letter == 'p')
            {
                var url = $"{address}{(trend ? 't' : 'g')}?rows={rows}&every={every}";
                await request.Respond(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(
                    $"// AdHocScope, the instrument now ( {what} ). Data, Get Data, Blank Query, Advanced Editor: paste; then Query\n" +
                    $"// Properties: refresh every {every} minute(s).\n" + Excel.LiveQuery(url)));
                return;
            }

            var about = table == "settings";
            var shot = await Seen(hold, trend ? letter == 'w' ? 2 : 1 : 0, about || letter == 'w');
            if (shot.Capture == null)
            {
                await request.Refuse(503, "nothing came from the instrument yet ( is it there, is it triggered? )" + (shot.Why.Length > 0 ? ": " + shot.Why : ""));
                return;
            }

            if (letter == 'w')
            {
                var book = new MemoryStream();
                Excel.LiveBook(book, shot, trend, rows, every, address, request.Asked("date"), request.Asked("hours"));
                await request.Respond(200, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", book.GetBuffer().AsMemory(0, (int)book.Length),
                    Request.Saved($"live-{what}.xlsx"));
                return;
            }

            // the columns the workbook was made with, so that they stay what its charts refer to
            var names = request.Asked("inputs")?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? shot.Inputs;
            await request.Respond(200, "application/octet-stream", Excel.Binary(table switch
            {
                "signal" => Excel.SignalTable(shot.Capture, rows, request.Asked("unit"), names,
                    (int)Math.Clamp(Number("lines") ?? (shot.Capture.Logic != null ? shot.Capture.LogicLines : 0), 0, 16)),
                "trend" => Excel.TrendTable(shot, rows, names),
                "inputs" => Excel.InputsTable(shot, trend, names),
                "settings" => Excel.SettingsTable(shot),
                _ => Excel.AboutTable(shot, trend),
            }));
        }
        catch (Exception e) when (e is ScopeException or IOException or OutOfMemoryException)
        {
            await request.Refuse(500, e.Message);
        }
    }
}
