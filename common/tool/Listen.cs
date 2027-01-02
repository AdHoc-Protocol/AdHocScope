// The gap-free stream of an instrument, piece after piece for as long as it is listened to: what `record` keeps and
// gives at its end, taken as it comes. It is joined as a second viewer of the gateway, as the recorder joins; a stream
// that runs already is taken as it is and goes on, else one is started and ended after.

using System.Collections.Concurrent;
using System.Diagnostics;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F23 = org.unirail.AdHocScope.Viewer.FNIRSI2C23T_;
using F13 = org.unirail.AdHocScope.Viewer.FNIRSI1013D_;
using F13Link = org.unirail.AdHocScope.FNIRSI1013DLink;
using Tc3 = org.unirail.AdHocScope.Viewer.DSOTC3_;

namespace AdHocScope;

/// <summary>Samples of one source that follow each other without a gap; Low, High: the window of the input, volts.</summary>
internal sealed record StreamRun(float[] Volts, double Rate, double Low, double High);

public abstract partial class Gated
{
    /// <summary>Starts the stream, for every viewer, at about that rate; what ends it and puts the settings back.
    /// seconds: how long it is wanted, for an instrument that is told that at the start.</summary>
    private protected virtual Action Flow(double rate, double seconds) =>
        throw new ScopeException($"{Profile.Instrument}: no stream without gaps", "captures: c, w, rc");

    /// <summary>The stream is told only when it starts: who is to read it listens before.</summary>
    private protected virtual bool FeedsFirst => false;

    /// <summary>
    /// The stream of one input ( ch1, ch2, a pin ) or line ( d0 .. ) for that long at most. samples: the next run; false
    /// ends it. lost: so many samples did not come, before the next run. Why it ended before the time, or null.
    /// </summary>
    internal string? Listen(string source, double rate, double seconds, Func<StreamRun, bool> samples, Action<long> lost)
    {
        if (!Profile.HasStream)
            throw new ScopeException($"{Profile.Instrument}: no stream without gaps", "captures: c, w, rc");
        using var ear = (Gated)AdHocScope.Instrument.Open(gateway);
        _ = ear.State(); // joined: it knows whether a stream runs
        var joined = Streaming || ear.Streaming;
        var queue = new BlockingCollection<(object Pack, ulong First)>();
        string? ended = null;
        Action? stop = null;
        void Feed() => ear.Feed((pack, first) => queue.Add((pack, first)), why => ended = why);
        try
        {
            if (ear.FeedsFirst)
            {
                if (joined)
                    throw new ScopeException("a stream already runs, and this instrument tells it only at its start: it can not be joined", "sm off ends it for all");
                Feed();
                stop = ear.Flow(rate, seconds);
            }
            else
            {
                if (!joined)
                    stop = ear.Flow(rate, seconds);
                Feed();
            }

            var line = source.Length > 1 && source[0] is 'd' or 'D' && int.TryParse(source.AsSpan(1), out var bit) ? bit : -1;
            var passport = ear.Passport;
            string? Named(int n) => passport._channels is { } list && n < list.Count ? list[n].name : null;
            var clock = Stopwatch.StartNew();
            var came = TimeSpan.Zero;       // when a sample of the source came last
            var any = false;
            Packs.StreamStart? start = null;
            var per = 1;                    // samples of an input in one instant of the stream
            long? next = null;              // the instant the next one has to be
            var pending = new List<(object Pack, ulong First)>();

            // the packs that came, in volts; false - enough
            bool Give()
            {
                if (pending.Count == 0 || start == null)
                    return true;
                var origin = pending.Min(p => p.First);
                var file = new MemoryStream();
                var writer = new DataWriter(file).Put(ear.Signature).Put(passport).Put(start);
                foreach (var (pack, first) in pending)
                    writer.Put(pack, first - origin);
                pending.Clear();
                file.Position = 0;
                var parts = CommonFile.Parse(file).Parts(Named);
                if (parts.Count == 0)
                    return true;
                var c = parts[^1].Capture;
                float[] v;
                double low = -1, high = 4.3; // of a logic line
                if (line >= 0)
                    v = c[source];
                else
                {
                    var channel = c.Channels.Find(ch => ch.Name.Equals(source, StringComparison.OrdinalIgnoreCase));
                    // ch1, ch2 where the inputs have names of their own: by their order
                    if (channel == null && source.StartsWith("ch", StringComparison.OrdinalIgnoreCase) && int.TryParse(source.AsSpan(2), out var n) &&
                        n >= 1 && n <= c.Channels.Count && !c.Channels.Exists(ch => ch.Name.StartsWith("ch", StringComparison.OrdinalIgnoreCase)))
                        channel = c.Channels[n - 1];
                    if (channel == null)
                        throw new ScopeException($"the stream has no {source}", "it carries " + string.Join(' ', c.Channels.Select(ch => ch.Name)) + "; set what is taken");
                    (v, low, high) = (channel.Volts, channel.Low, channel.High);
                }
                if (next is { } expected && (long)origin > expected)
                    lost(((long)origin - expected) * per);
                next = (long)origin + v.Length / per;
                var at = 0;
                foreach (var (gap, count) in c.Gaps.OrderBy(g => g.From).Append((From: v.Length, Count: 0)))
                {
                    var end = Math.Min(gap, v.Length);
                    if (end > at)
                    {
                        any = true;
                        came = clock.Elapsed;
                        if (!samples(new StreamRun(v[at..end], c.Rate, low, high)))
                            return false;
                    }
                    if (count > 0)
                        lost(count);
                    at = Math.Max(at, gap + count);
                }
                return true;
            }

            while (clock.Elapsed.TotalSeconds < seconds)
            {
                if (!queue.TryTake(out var item, 100))
                {
                    Busy.Halt(); // nothing comes: a cancel is not waiting for samples
                    if (ended != null)
                        return ended;
                    if (ear.Lost)
                        throw new ScopeException("the link to the instrument is gone", "look whether the gateway runs");
                    // a pack of a slow roll comes when it is full
                    if ((clock.Elapsed - came).TotalSeconds > (any ? 15 : 10))
                        throw new ScopeException(any ? "the stream stopped coming" : $"no samples of {source} came in the stream",
                            "see: s ( is the input or the line taken, is the acquisition running ); a lower rate=");
                    continue;
                }

                do
                {
                    switch (item.Pack)
                    {
                        case Packs.StreamStart s:
                            if (!Give())
                                return null;
                            start = s;
                            next = null;
                            per = Math.Max(1, (s._slots ?? []).GroupBy(slot => slot.channel).Select(g => g.Count()).DefaultIfEmpty(1).Max());
                            if ((s._slots ?? []).Any(slot => slot.kind != Packs.SlotKind.Value))
                                per = 2;
                            break;
                        case Packs.Lost gone when start != null:
                            if (!Give())
                                return null;
                            lost((long)gone.count * per);
                            next = (long)(item.First + gone.count);
                            break;
                        case Packs.StreamData when line < 0 && start != null:
                        case Packs.LinesData when line >= 0 && start != null:
                            pending.Add(item);
                            break;
                    }
                } while (queue.TryTake(out item));

                if (!Give())
                    return null;
                if (ended != null)
                    return ended;
            }
            return null;
        }
        finally
        {
            // a stream another viewer has changed is theirs now
            if (ended == null && !ear.Lost)
                stop?.Invoke();
        }
    }
}

// ----------------------------------------------------------------------------------------- how each instrument starts it

public sealed partial class Stm32F103
{
    private protected override Action Flow(double rate, double seconds)
    {
        StartStream(rate);
        return StopStream;
    }
}

public sealed partial class Dso150
{
    private protected override Action Flow(double rate, double seconds)
    {
        StartStream(rate, StreamBits);
        return StopStream;
    }
}

public sealed partial class Dso510
{
    private protected override Action Flow(double rate, double seconds)
    {
        Connect();
        Subscribe(new() { samples = RateFor(rate) });
        return StopStream;
    }
}

public abstract partial class Stm32G4
{
    private protected override Action Flow(double rate, double seconds)
    {
        StartStream(rate);
        return StopStream;
    }
}

public sealed partial class F1013d
{
    private protected override bool FeedsFirst => true;

    private protected override Action Flow(double rate, double seconds)
    {
        Connect();
        var inputs = Math.Max(1, (channels[0].on ? 1 : 0) + (channels[1].on ? 1 : 0));
        var carried = (double)LinkBytes / inputs / (Horizontal.filter == F13.Filter.Peak ? 2 : 1);
        var start = StreamOf(Math.Min(rate, carried), (uint)Math.Round(Math.Clamp(seconds, 1, 3600) * 1000));
        Halt();
        Ask(F13.StreamInfo.__id_, c => F13Link.Actor0.Start.send(start, c), "record");
        return () =>
        {
            if (Streaming)
                StopStream();
        };
    }
}

public sealed partial class F2c23t
{
    // the roll is the stream of this instrument
    private protected override Action Flow(double rate, double seconds)
    {
        Connect();
        Screen(F23.DeviceMode.Scope);
        var was = (Horizontal.time_div, Horizontal.display, Trigger.running);
        var timeDiv = RollFor(rate);
        Change(new F23.Horizontal { time_div = (F23.TimeDiv)timeDiv, display = F23.Display.YT });
        Change(new F23.Trigger { running = true });
        return () =>
        {
            Change(new F23.Horizontal { time_div = was.time_div, display = was.display });
            Change(new F23.Trigger { running = was.running });
        };
    }
}

public sealed partial class DsoTc3
{
    // from 100 ms a division on the instrument rolls: that is its stream
    private protected override Action Flow(double rate, double seconds)
    {
        Connect();
        if (!Trigger.running)
            throw new ScopeException("the oscilloscope is stopped: the roll does not move", "run");
        var was = Horizontal.time_div;
        var rolled = Subscription.roll;
        var timeDiv = Math.Max(RollDiv, BaseForRate(Math.Max(1e-3, rate)));
        if (timeDiv != (int)was)
            Change(new Tc3.Horizontal { time_div = (Tc3.TimeDiv)timeDiv });
        return () =>
        {
            if (!rolled)
                Subscribe(new() { roll = false });
            if (timeDiv != (int)was)
                Change(new Tc3.Horizontal { time_div = was });
        };
    }
}
