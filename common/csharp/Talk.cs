// What the viewers that meet at a gateway show each other, whatever the instrument: a program points at places of a
// capture on the web page, reads what the person there shows, says a line. An instrument sends and receives the packs
// ( ITalk ); the rest - places, what goes on a page, the commands - is here.

using System.Globalization;
using System.Text;

namespace AdHocScope;

/// <summary>
/// A place on a screen: seconds from the trigger, volts at the probe. From alone is a moment, From and To a span of
/// time, Low alone a level, Low and High a band, all four an area.
/// </summary>
public sealed record Spot(double? From = null, double? To = null, double? Low = null, double? High = null, string? Text = null)
{
    /// <summary>time[/volts][:label] or volts[:label]: 1.2ms, 1ms..2ms:burst, 3.3V:rail, 1ms..2ms/0.8V..2V:undefined</summary>
    public static Spot Parse(string text)
    {
        var at = text.IndexOf(':');
        var (place, label) = at < 0 ? (text, null) : (text[..at], text[(at + 1)..]);
        double? from = null, to = null, low = null, high = null;
        foreach (var part in place.Split('/'))
        {
            var ends = part.Split("..");
            if (ends.Length > 2 || ends.Any(e => e.Length == 0))
                throw Bad(text);
            var volts = ends[^1].EndsWith('V') || ends[^1].EndsWith('v');
            var first = Units.Parse(ends[0], volts ? 'v' : 's', "place");
            double? second = ends.Length == 2 ? Units.Parse(ends[1], volts ? 'v' : 's', "place") : null;
            if (second is { } other && other < first)
                (first, second) = (other, first);
            if (volts)
                (low, high) = low == null && high == null ? (first, second) : throw Bad(text);
            else
                (from, to) = from == null ? (first, second) : throw Bad(text);
        }

        return new Spot(from, to, low, high, label);

        static ScopeException Bad(string text) =>
            new($"bad place {text}", "time[/volts][:label], for example 1.2ms:glitch 1ms..2ms 3.3V:rail 1ms..2ms/0.8V..2V:zone");
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (From is { } f)
            parts.Add(To is { } t ? $"{Units.Si(f, "s")} .. {Units.Si(t, "s")}" : $"at {Units.Si(f, "s")}");
        if (Low is { } l)
            parts.Add(High is { } h ? $"{Units.Volts(l)} .. {Units.Volts(h)}" : $"level {Units.Volts(l)}");
        return string.Join(", ", parts) + (Text is { Length: > 0 } ? $"  '{Text}'" : "");
    }
}

/// <summary>What a person at the web page showed; Capture - the one that was on the screen.</summary>
public sealed record Shown(string By, DateTimeOffset At, string? Text, Spot[] Spots, Capture? Capture);

/// <summary>An instrument behind a gateway where viewers meet. The words are of the packs.</summary>
public interface ITalk
{
    /// <summary>The most places one pointing carries.</summary>
    int MaxSpots { get; }
    /// <summary>The longest line of a note or of a place, in characters.</summary>
    int MaxText { get; }
    /// <summary>The most samples of the capture one pointing carries.</summary>
    int MaxFrame { get; }

    /// <summary>Says a line to the other viewers.</summary>
    void Note(string text);

    /// <summary>
    /// Sends a pointing. `frame`: the capture the places are on, at most MaxFrame samples, its trigger inside it;
    /// null: the live screen. The times of `spots` are of that frame. All empty: the marks off.
    /// </summary>
    void SendPointing(Capture? frame, IReadOnlyList<Spot> spots, string? text);

    /// <summary>What a person showed last while this program listens, or with wait ( seconds ) what one shows from now on;
    /// null: nothing.</summary>
    Shown? Shown(double wait = 0);
}

public static class Talk
{
    public const string Usage = """
        pt [say=text] [name=] place ... | pt live place ... | pt off              show places on the web page
        sh [wait=120] [save=shown]                                               waits for what a person shows there
        nt words ...                                                             a line of words on the page
        """;

    static string Cut(string text, int most) => text.Length <= most ? text : text[..most];

    /// <summary>Says a line to the person at the web page.</summary>
    public static void AddNote(this ITalk talk, string text)
    {
        if (text.Trim().Length == 0)
            throw new ScopeException("nt: give the words", "nt the generator is on 1 kHz now");
        talk.Note(Cut(text, talk.MaxText));
    }

    /// <summary>
    /// Shows places to the person at the web page: on the capture `on` ( the page shows that capture ), or without one on
    /// the live screen. Returns which time of the capture is t=0 of the page, where it had to be cut.
    /// </summary>
    public static double Point(this ITalk talk, IEnumerable<Spot> places, string? text = null, Capture? on = null)
    {
        var spots = places.ToList();
        text = text is { Length: > 0 } ? Cut(text, talk.MaxText) : null;
        Capture? frame = null;
        var shift = 0.0;
        if (on != null)
        {
            (frame, shift) = Fit(on, spots, talk.MaxFrame);
            foreach (var (from, count) in frame.Gaps) // a hole is a flat stretch on the page: it has to say what it is
                if (spots.Count < talk.MaxSpots)
                    spots.Add(new Spot(frame.Time(from) + shift, frame.Time(from + count) + shift, Text: "not received"));
        }

        if (spots.Count > talk.MaxSpots)
            throw new ScopeException($"{spots.Count} places, at most {talk.MaxSpots}", "show fewer at a time");
        talk.SendPointing(frame,
            [.. spots.Select(s => s with { From = s.From - shift, To = s.To - shift, Text = s.Text is { Length: > 0 } t ? Cut(t, talk.MaxText) : null })],
            text);
        return shift;
    }

    /// <summary>Takes the marks off the pages.</summary>
    public static void PointOff(this ITalk talk) => talk.Point([]);

    /// <summary>The places an analysis found ( mark=on ): as many as one pointing carries, the worst first.</summary>
    internal static string ShowOn(ITalk talk, IReadOnlyList<Place> places, string text, Capture on)
    {
        var shown = places.Take(talk.MaxSpots - 2).Select(p => new Spot(p.From, p.To, p.Low, p.High, p.Text)).ToList();
        talk.Point(shown, text, on);
        return $"{Sent(talk as Scope)}: {shown.Count} of {places.Count} places ( " +
               $"{string.Join("; ", shown.Take(3))}{(shown.Count > 3 ? "; ..." : "")} ), in place of earlier marks";
    }

    // ------------------------------------------------------------------------------------------- what goes on a page

    /// <summary>
    /// The capture itself, or a part of a long one around the places, brought to at most `most` samples; Shift - the
    /// time of the capture that is t=0 of the part, where its trigger is outside it.
    /// </summary>
    static (Capture Part, double Shift) Fit(Capture c, List<Spot> spots, int most)
    {
        var (a, b) = (0, c.Count);
        var times = spots.SelectMany(s => new[] { s.From, s.To }).OfType<double>().ToArray();
        if (c.Count > most && times.Length > 0)
        {
            int Sample(double t) => (int)Math.Clamp(Math.Round(t * c.Rate) + c.TriggerIndex, 0, c.Count);
            var (lo, hi) = (Sample(times.Min()), Sample(times.Max()));
            var margin = Math.Max((hi - lo) / 4, 100);
            (a, b) = (Math.Max(0, lo - margin), Math.Min(c.Count, hi + margin));
            if (b - a < most)
            {
                a = Math.Clamp((lo + hi) / 2 - most / 2, 0, c.Count - most);
                b = a + most;
            }
        }

        var part = a == 0 && b == c.Count ? c : c.Slice(a, b);
        if (part.Count > most)
            part = Thin(part, most);
        // a frame counts time from a sample of its own: where the trigger lies outside, from its first one
        var shift = 0.0;
        if (part.TriggerIndex < 0 || part.TriggerIndex > part.Count)
        {
            shift = part.Time(0);
            part = part.Slice(0, part.Count);
            part.TriggerIndex = 0;
        }

        return (part, shift);
    }

    /// <summary>At most `most` samples: of every stretch the lowest and highest of each channel, so a glitch stays.</summary>
    static Capture Thin(Capture c, int most)
    {
        var per = 2 * Math.Max(1, c.Channels.Count); // samples kept of a stretch
        var step = (int)Math.Ceiling(c.Count / (double)(most / per));
        var picks = new List<int>(most);
        Span<int> mine = stackalloc int[per];
        for (var from = 0; from < c.Count; from += step)
        {
            var to = Math.Min(from + step, c.Count);
            mine.Fill(from);
            for (var channel = 0; channel < c.Channels.Count; channel++)
            {
                var volts = c.Channels[channel].Volts;
                int low = from, high = from;
                for (var i = from + 1; i < to; i++)
                {
                    if (volts[i] < volts[low]) low = i;
                    if (volts[i] > volts[high]) high = i;
                }

                (mine[2 * channel], mine[2 * channel + 1]) = (low, high);
            }

            if (c.Channels.Count == 0) // logic lines alone: the first sample and the first change
                for (var i = from + 1; i < to; i++)
                    if (c.Logic![i] != c.Logic[from])
                    {
                        mine[1] = i;
                        break;
                    }

            mine.Sort();
            foreach (var i in mine)
                picks.Add(i);
        }

        return new Capture
        {
            Rate = c.Rate * per / step, TriggerIndex = (int)Math.Round(c.TriggerIndex * (double)per / step), Triggered = c.Triggered, Mode = c.Mode,
            Name = c.Name, LogicLines = c.LogicLines,
            Channels = [.. c.Channels.Select(ch => ch with { Volts = [.. picks.Select(i => ch.Volts[i])] })],
            Logic = c.Logic is { } bits ? [.. picks.Select(i => bits[i])] : null,
            Gaps = [.. c.Gaps.Select(g => (From: g.From * per / step, Count: Math.Max(1, g.Count * per / step)))],
        };
    }

    // ------------------------------------------------------------------------------------------- the commands

    /// <summary>point, shown, note of the command line.</summary>
    internal static void Run(ITalk talk, Scope scope, string command, List<string> words, Func<string, string?> take)
    {
        switch (command)
        {
            case "point": PointCommand(talk, scope, words, take); break;
            case "shown": ShownCommand(talk, scope, words, take); break;
            default:
                var text = string.Join(' ', words);
                talk.AddNote(text);
                // the person at the bench may have the job page alone
                Console.WriteLine(scope.NoteToJobPage(text) ? $"sent; the job page is open and shows it{(scope.Pages > 0 ? ", the other pages of the gateway too" : "")}" : Sent(scope));
                break;
        }
    }

    /// <summary>Where a note or a mark has gone: nobody sees it while no page is open.</summary>
    static string Sent(Scope? scope, string else_ = "") => scope?.Pages == 0
        ? $"sent, but NO PAGE IS OPEN at the gateway: nobody sees it ( the page: {scope.PageAt} )"
        : "sent to the pages open at the gateway" + else_;

    static void PointCommand(ITalk talk, Scope scope, List<string> words, Func<string, string?> take)
    {
        var say = take("say");
        var name = take("name");
        if (words is ["off"] && say == null)
        {
            talk.PointOff();
            Console.WriteLine("the marks are off");
            return;
        }

        var live = words.Remove("live");
        var spots = words.Select(Spot.Parse).ToList();
        if (spots.Count == 0 && say == null)
            throw new ScopeException("pt: give a place or say=", "pt 1ms..2ms:burst say=\"look here\"");
        // the capture the places were found on: the one named, or the last one taken
        var on = live ? null : name != null ? scope.Load(name) : Scope.Files().Contains("last") ? scope.Load("last") : null;
        var shift = talk.Point(spots, say, on);
        Console.WriteLine(Sent(scope, " ( a page that opens later does not get it )"));
        if (on != null)
            foreach (var spot in spots.Where(s => s.From is { } f && (f > on.Time(on.Count) || (s.To ?? f) < on.Time(0))))
                Console.WriteLine($"NOTE: {Units.Si(spot.From!.Value, "s", 4)} lies outside the capture ( {Units.Si(on.Time(0), "s", 3)} .. {Units.Si(on.Time(on.Count), "s", 3)} ): nothing is drawn there");
        if (on != null)
            Console.WriteLine($"a page shows the capture {name ?? "last"} with the places marked" +
                              (shift != 0 ? $"; t=0 on the page is {Units.Si(shift, "s")} of the capture" : ""));
        else
            Console.WriteLine("the places are marked on the live screen: times are from the trigger of what runs now");
    }

    static void ShownCommand(ITalk talk, Scope scope, List<string> words, Func<string, string?> take)
    {
        // sh 30 is sh wait=30
        if (words.Count > 1)
            throw new ScopeException($"sh: not understood: {string.Join(' ', words.Skip(1))}", "sh [wait=s] [save=name]");
        var wait = (take("wait") ?? (words.Count == 1 ? words[0] : null)) is { } w ? Units.Parse(w, 's', "wait") : -1;
        var save = take("save") ?? "shown";
        if (talk.Shown(wait) is not { } s)
        {
            Console.WriteLine("nothing was shown: the person presses \"Show to AI\" ( AI ) on the web page while this waits; sh wait=300 waits longer");
            return;
        }

        var text = new StringBuilder($"shown by {s.By} at {s.At.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}" + (s.Text is { Length: > 0 } ? $": {s.Text}" : ""));
        foreach (var spot in s.Spots)
            text.Append($"\nmarked: {spot}");
        Console.WriteLine(text);
        if (s.Capture is not { } c)
            return;
        scope.Save(save, c);
        Console.WriteLine($"their capture is kept as {save}: m, wv, f, ua, la name={save}");
        Console.WriteLine(c);
        // what they marked, measured on its own
        if (s.Spots.FirstOrDefault(x => x is { From: not null, To: not null }) is { } m)
        {
            var part = c.Slice((int)Math.Round(m.From!.Value * c.Rate) + c.TriggerIndex, (int)Math.Round(m.To!.Value * c.Rate) + c.TriggerIndex);
            if (part.Count > 1)
                Console.WriteLine($"-- the marked span alone\n{part}");
        }
    }
}
