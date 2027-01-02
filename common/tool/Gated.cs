// What every instrument behind a gateway has, whatever it is: the other viewers through /v ( pointing and notes
// for the person at the web page, what they show back, the orders to the recorder ) and the data files of the common
// format.

using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

/// <summary>An instrument behind a gateway. <see cref="Instrument.Open"/> gives the class of the one that is there.</summary>
public abstract partial class Gated : Scope, ITalk, IRecorder
{
    const string Me = "AI"; // Note.by of this program

    /// <summary>host:port of the gateway.</summary>
    protected readonly string gateway;
    internal bool Held; // one instrument serves many commands of a process: the end of a command does not leave

    protected Gated(string gateway) => this.gateway = Instrument.Address(gateway);

    internal override bool Stays => Held;
    internal override int? Pages => AdHocScope.Files.Gateway.Status(gateway)?.Viewers;
    internal override bool NoteToJobPage(string text) => JobWeb.Note(gateway, text);
    internal override string PageAt => $"http://{gateway}/";
    internal override string? Session => AdHocScope.Files.Gateway.Status(gateway) is { Lost: null } up ? up.Began : null;

    public override void Dispose()
    {
        if (Held)
            return;
        Leave();
        meeting?.Dispose();
    }

    /// <summary>Leaves the instrument's side of the gateway.</summary>
    protected abstract void Leave();

    /// <summary>It was joined and the link has gone: the instrument is to be opened anew, it may be another one.</summary>
    public abstract bool Lost { get; }

    // ------------------------------------------------------------------------------------------- data files, the recorder

    /// <summary>Tells the settings, then every line of them that changes, for that long: the instrument, another program.
    /// For an instrument that sends its settings as they change.</summary>
    protected void Changes(double seconds, Action<string> told)
    {
        var seen = State();
        told(seen);
        var until = Environment.TickCount64 + (long)(seconds * 1000);
        while (Environment.TickCount64 < until)
        {
            Busy.Sleep(100);
            var now = State();
            if (now == seen)
                continue;
            var before = seen.Split('\n').ToHashSet();
            told(Units.Fixed(seconds - (until - Environment.TickCount64) / 1000.0, 1) + "s: " + string.Join("\n  ", now.Split('\n').Where(l => !before.Contains(l))));
            seen = now;
        }
    }

    /// <summary>A stream of the instrument runs.</summary>
    public virtual bool Streaming => false;

    /// <summary>For the recorder: hands over what the instrument sends, as packs of the common format at their places:
    /// whole captures ( Viewer.Capture ), or StreamStart, StreamData, LinesData and Lost of a stream that runs. Nothing
    /// is changed for the other viewers but that captures are asked for where the instrument sends nothing to anyone.
    /// take, and ended - the stream taken was changed or ended by another - are called on the thread of the link.
    /// Dispose ends it.</summary>
    public abstract void Feed(Action<object, ulong> take, Action<string> ended);

    /// <summary>Of the connected instrument, as a data file says it; null - not known.</summary>
    protected virtual string? Firmware => null;

    /// <summary>The first pack of a data file of this instrument.</summary>
    public Packs.Signature Signature
    {
        get
        {
            var s = new Packs.Signature
            {
                magic = Packs.@const.MAGIC, format = Packs.@const.FORMAT, instrument = Profile.Instrument,
                viewer = "adhocscope, https://adhoc-protocol.github.io/AdHocScope",
            };
            if (Firmware is { } version)
                s.firmware = version;
            return s;
        }
    }

    /// <summary>What the instrument can, as a data file says it.</summary>
    public virtual Packs.Passport Passport => DataFiles.PassportOf(AdHocScope.Instrument.ConstantsOf(Profile.Instrument)!);

    Meeting? meeting;
    readonly object heard = new(); // what the other viewers said, and who waits for it
    Packs.Viewer_.Recording? recording;
    Packs.Viewer_.Recordings? recordings;
    Packs.Problem? problem;
    Message? shownLast;
    int recordingsTold, listsTold, problemsTold, shownTold;

    /// <summary>Joins the other viewers: from here on what a person shows is kept.</summary>
    public void Listen() => Meet();

    Meeting Meet()
    {
        if (meeting is { IsOpen: true })
            return meeting;
        meeting?.Dispose();
        var meet = new Meeting(gateway);
        meet.Received += message =>
        {
            lock (heard)
            {
                foreach (var pack in message.Packs)
                    switch (pack)
                    {
                        case Packs.Viewer_.Recording p: (recording, recordingsTold) = (p, recordingsTold + 1); break;
                        case Packs.Viewer_.Recordings p: (recordings, listsTold) = (p, listsTold + 1); break;
                        case Packs.Problem p: (problem, problemsTold) = (p, problemsTold + 1); break;
                    }
                if (message.Packs.OfType<Packs.Note>().Any(n => n.by != Me))
                    (shownLast, shownTold) = (message, shownTold + 1);
                Monitor.PulseAll(heard);
            }
        };
        meet.Start();
        return meeting = meet;
    }

    bool Hear(Func<bool> done, double milliseconds)
    {
        var until = Environment.TickCount64 + (long)milliseconds;
        lock (heard)
            while (!done())
            {
                Busy.Halt();
                if (meeting is not { IsOpen: true })
                    throw new ScopeException("the gateway is gone", "look whether it runs, then repeat");
                var left = until - Environment.TickCount64;
                if (left <= 0)
                    return false;
                Monitor.Wait(heard, (int)Math.Min(left, 100));
            }
        return true;
    }

    // ------------------------------------------------------------------------------------------- pointing

    int ITalk.MaxSpots => 16;
    int ITalk.MaxText => Packs.@const.MAX_TEXT;
    int ITalk.MaxFrame => Profile.MaxLength;

    static Packs.Note NoteOf(string text) => new() { by = Me, unix_ms = (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), text = text };

    public void Note(string text) => Meet().Send(w => w.Put(NoteOf(text)));

    public void SendPointing(Capture? frame, IReadOnlyList<Spot> spots, string? text)
    {
        var notes = new List<Packs.Note>();
        if (text != null || spots.Count == 0)
            notes.Add(NoteOf(text ?? "")); // empty and no place: the marks off
        foreach (var s in spots)
        {
            var note = NoteOf(s.Text ?? "");
            if (s.From is { } from)
                note.from_s = from;
            if (s.To is { } to)
                note.to_s = to;
            if (s.Low is { } low)
                note.low_v = (float)low;
            if (s.High is { } high)
                note.high_v = (float)high;
            notes.Add(note);
        }

        byte[]? shown = null;
        if (frame != null)
        {
            var file = new MemoryStream();
            Write(file, frame); // Signature, Passport, the capture
            shown = file.ToArray();
        }
        Meet().Send(w =>
        {
            if (shown != null)
                w.Raw(shown);
            foreach (var note in notes)
                w.Put(note);
        });
    }

    public Shown? Shown(double wait = 0)
    {
        Meet();
        var before = shownTold;
        if (wait >= 0 || shownLast == null)
        {
            using var waiting = Busy.Step("waiting for the person to press \"Show to AI\"", wait >= 0 ? wait : 120);
            if (!Hear(() => shownTold > before, (wait >= 0 ? wait : 120) * 1000))
                return null;
        }
        Message message;
        lock (heard)
            message = shownLast!;

        var notes = message.Packs.OfType<Packs.Note>().ToList();
        static bool Placed(Packs.Note n) => n.from_s_hasValue || n.low_v_hasValue;
        var spots = notes.Where(Placed).Select(n => new Spot(n.from_s_hasValue ? n.from_s : null, n.to_s_hasValue ? n.to_s : null,
            n.low_v_hasValue ? n.low_v : null, n.high_v_hasValue ? n.high_v : null, string.IsNullOrEmpty(n.text) ? null : n.text)).ToArray();
        var words = string.Join(' ', notes.Where(n => !Placed(n) && !string.IsNullOrEmpty(n.text)).Select(n => n.text));
        Capture? capture = null;
        if (message.First<Packs.Signature>() != null)
            try
            {
                capture = Read(new MemoryStream(message.Bytes));
                capture.Name = "shown";
            }
            catch (ScopeException)
            {
                // a message with no capture in it: the notes are what was shown
            }
        var last = notes[^1];
        return new Shown(last.by ?? "a viewer", DateTimeOffset.FromUnixTimeMilliseconds((long)last.unix_ms).ToLocalTime(),
            words.Length > 0 ? words : null, spots, capture);
    }

    // ------------------------------------------------------------------------------------------- the recorder

    static ScopeException NoRecorder() => new("no recorder answers", "the gateway records: look whether it runs ( adhocscope gw )");

    /// <summary>Asks for the list: the recorder tells what it records now, then the list.</summary>
    (Packs.Viewer_.Recording Now, Packs.Viewer_.Recordings List) Ask()
    {
        var meet = Meet();
        int lists, told;
        lock (heard)
            (lists, told) = (listsTold, recordingsTold);
        meet.Send(w => w.Put(new ListOrder()));
        if (!Hear(() => listsTold > lists && recordingsTold > told, 3000))
            throw NoRecorder();
        lock (heard)
            return (recording!, recordings!);
    }

    static TapeNow? Told(Packs.Viewer_.Recording r) => string.IsNullOrEmpty(r.name) ? null : new TapeNow(r.name, r.seconds, r.bytes);

    public TapeNow? TapeNow() => Told(Ask().Now);

    // l tells of a recording; it does not wait for a recorder that is not there
    internal override string InProgress
    {
        get
        {
            var meet = Meet();
            int told;
            lock (heard)
                told = recordingsTold;
            meet.Send(w => w.Put(new ListOrder()));
            if (!Hear(() => recordingsTold > told, 300))
                return "";
            lock (heard)
                return Told(recording!) is { } now ? $"recording now: {now.Name}, {Units.Si(now.Seconds, "s", 3)} ( tx ends it )" : "";
        }
    }

    public TapeEntry[] Tapes() => [.. (Ask().List._files ?? []).Select(f =>
        new TapeEntry(f.name ?? "", f.bytes, DateTimeOffset.FromUnixTimeMilliseconds((long)f.written_ms).ToLocalTime()))];

    public TapeNow TapeStart(string? name = null, double? seconds = null)
    {
        if (TapeNow() is { } running)
            throw new ScopeException($"the recorder records already: {running.Name}, {Units.Si(running.Seconds, "s")}", "end it first: tx");
        var order = new Packs.Viewer_.Record();
        if (name != null)
            order.name = name.Length <= Packs.@const.MAX_NAME ? name : throw new ScopeException($"a name has at most {Packs.@const.MAX_NAME} characters");
        if (seconds is { } s)
            order.seconds = (uint)Math.Clamp(Math.Ceiling(s), 1, uint.MaxValue);
        int problems, told;
        lock (heard)
            (problems, told) = (problemsTold, recordingsTold);
        Meet().Send(w => w.Put(order));
        if (!Hear(() => problemsTold > problems || recordingsTold > told && recording!.name is { Length: > 0 } made && (name == null || made == name), 5000))
            throw NoRecorder();
        lock (heard)
            return problemsTold > problems ? throw new ScopeException("the recorder refused: " + problem!.text) : Told(recording!)!;
    }

    public TapeNow? TapeStop()
    {
        if (TapeNow() is not { } running)
            return null;
        int problems, told;
        lock (heard)
            (problems, told) = (problemsTold, recordingsTold);
        Meet().Send(w => w.Put(new StopOrder()));
        if (!Hear(() => recordingsTold > told && string.IsNullOrEmpty(recording!.name), 5000))
            throw NoRecorder();
        lock (heard)
            return problemsTold > problems ? throw new ScopeException(problem!.text ?? "the recording failed")
                : new TapeNow(running.Name, recording!.seconds, recording.bytes);
    }

    public string TapeView(string name, double? from = null, double? to = null, int cols = 64, bool list = false)
    {
        const int ROWS = 40;
        var path = TapeGet(name, "tape");
        using var bytes = File.OpenRead(path);
        var file = CommonFile.Parse(bytes);
        var text = new System.Text.StringBuilder($"{name}: ");
        var count = file.Captures.Count;
        if (count == 0)
        {
            var c = file.ToCapture(channel => channel.ToLowerInvariant());
            int At(double? time, int otherwise) => time is { } t ? Math.Clamp((int)Math.Round(t * c.Rate), 0, c.Count) : otherwise;
            var (first, last) = (At(from, 0), At(to, c.Count));
            if (last <= first)
                throw new ScopeException("nothing between from and to", $"the recording is {Units.Si(c.Seconds, "s", 3)} long");
            c.Name = name;
            return c.ToString() + "\n" + c.Wave(c.Source, cols, first, last);
        }

        var start = file.CaptureMs[0];
        var shown = Enumerable.Range(0, count).Where(i => (file.CaptureMs[i] - start) / 1000.0 is var at && at >= (from ?? 0) && at <= (to ?? double.MaxValue)).ToList();
        using var looking = Busy.Step($"measuring {shown.Count} captures");
        var seenSoFar = 0;
        var looked = shown.Select(i =>
        {
            Busy.Halt();
            Busy.Done((double)seenSoFar++ / shown.Count);
            var c = CommonFile.Of(file.Captures[i], n => file.Passport?._channels is { } channels && n < channels.Count ? channels[n].name?.ToLowerInvariant() : null);
            var seen = c.Channels.Count > 0 ? c.Measure(c.Channels[0].Name) : null;
            return new TapeRow(i, i, file.CaptureMs[i], c.Triggered, c.Seconds, seen?.Min ?? 0, seen?.Max ?? 0, seen?.Freq, seen?.Freq);
        });
        var rows = list ? [.. looked] : TapeRow.Fold(looked);

        var whole = Recordings.Read(path, name);
        var once = whole.Overlapping > 0 ? $" ( their screens overlap: {Units.Si(whole.Seconds, "s", 3)} of signal in all, see hi )" : "";
        text.Append($"{count} captures{once}, {shown.Count} in the window{(rows.Count < shown.Count ? $", alike ones folded ( list=on: each )" : "")}; name=tape reads the last one\n      #  clock         trig  span      min     max     f");
        for (var k = 0; k < rows.Count; k++)
        {
            if (rows.Count > ROWS && !list && k == ROWS / 2)
            {
                text.Append($"\n   ... {rows.Count - ROWS} rows more: take a narrower window, from= to=, or list=on");
                k = rows.Count - ROWS / 2;
            }

            var r = rows[k];
            var clock = r.Ms == 0 ? "-" :
                DateTimeOffset.FromUnixTimeMilliseconds((long)r.Ms).ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
            var number = r.Last > r.First ? $"{r.First + 1}-{r.Last + 1}" : $"{r.First + 1}";
            var f = r.Low is not { } low ? "-" : r.High!.Value - low > 0.0005 * low ? $"{Units.Si(low, "Hz", 4)}..{Units.Si(r.High.Value, "Hz", 4)}" : Units.Si(low, "Hz", 4);
            text.Append($"\n  {number,7}  {clock,-12}  {(r.Trig ? "yes" : "no"),-4}  {Units.Si(r.Span, "s", 3),-8} {Units.Volts(r.Min),7} {Units.Volts(r.Max),7}  {f}");
        }
        return text.ToString();
    }

    /// <summary>A recording of this computer's folder, else fetched from the recorder.</summary>
    public override History LoadHistory(string name)
    {
        if (Recordings.Local(name) is { } here)
            return here;
        try
        {
            return Recordings.Read(TapeGet(name), name);
        }
        catch (ScopeException)
        {
            throw new ScopeException($"no recording or capture {name}", "see: tp, fi");
        }
    }

    public string TapeExcel(string? name = null, bool samples = false, double? from = null, double? to = null, int rows = 1000)
    {
        var (now, _) = Ask();
        var ask = new List<string> { "what=" + (samples ? "samples" : "summary"), "rows=" + rows };
        if (from is { } f)
            ask.Add("from=" + f.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (to is { } t)
            ask.Add("to=" + t.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var url = $"http://{gateway[..gateway.LastIndexOf(':')]}:{now.port}" +
                  (name == null ? "/q" : $"/q/{Uri.EscapeDataString(name)}") + "?" + string.Join('&', ask);
        try
        {
            using var web = new HttpClient();
            using var answer = web.GetAsync(url).GetAwaiter().GetResult();
            var text = answer.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return answer.IsSuccessStatusCode ? text : throw new ScopeException(text, "see: tp");
        }
        catch (HttpRequestException e)
        {
            throw new ScopeException($"cannot fetch {url}: {e.Message}", "look whether the recorder runs");
        }
    }

    public string TapeXlsx(string? name = null, string? save = null, double? from = null, double? to = null)
    {
        var (now, _) = Ask();
        var ask = new List<string>();
        if (from is { } f)
            ask.Add("from=" + f.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (to is { } t)
            ask.Add("to=" + t.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var url = $"http://{gateway[..gateway.LastIndexOf(':')]}:{now.port}" +
                  (name == null ? "/x" : $"/x/{Uri.EscapeDataString(name)}") + (ask.Count > 0 ? "?" + string.Join('&', ask) : "");
        var kept = save ?? name ?? "recording";
        if (kept.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            kept = kept[..^5];
        var path = Path.ChangeExtension(PathOf(kept), ".xlsx");
        try
        {
            using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            using var making = Busy.Step("the recorder makes the workbook");
            using var answer = Busy.Await(web.GetAsync(url, HttpCompletionOption.ResponseHeadersRead));
            if (!answer.IsSuccessStatusCode)
                throw new ScopeException(answer.Content.ReadAsStringAsync().GetAwaiter().GetResult(), "see: tp");
            Directory.CreateDirectory(Folder);
            Busy.Writing(path, () =>
            {
                using var file = File.Create(path);
                Busy.Await(answer.Content.CopyToAsync(file).ContinueWith(t => { t.GetAwaiter().GetResult(); return true; }));
            });
        }
        catch (HttpRequestException e)
        {
            throw new ScopeException($"cannot fetch {url}: {e.Message}", "look whether the recorder runs");
        }
        return path;
    }

    public string TapeGet(string name, string save = "tape")
    {
        var (now, _) = Ask();
        if (now.name == name)
            throw new ScopeException($"{name} is being recorded", "tx first");
        var path = PathOf(save);
        var url = $"http://{gateway[..gateway.LastIndexOf(':')]}:{now.port}/r/{Uri.EscapeDataString(name)}";
        try
        {
            using var web = new HttpClient();
            using var answer = web.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            if (!answer.IsSuccessStatusCode)
                throw new ScopeException($"no recording {name}", "see: tp");
            Directory.CreateDirectory(Folder);
            var whole = answer.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            File.WriteAllBytes(path, whole);
        }
        catch (HttpRequestException e)
        {
            throw new ScopeException($"cannot fetch {url}: {e.Message}", "look whether the recorder runs");
        }
        return path;
    }
}
