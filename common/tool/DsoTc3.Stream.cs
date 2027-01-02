// The roll of the DSO-TC3: from 100 ms a division the instrument sends its samples without gaps, at most 250 a second,
// each with the index of its V/div in the top 4 bits. Here they are a capture ( the next 600 ), a record and the stream
// of the recorder in the packs of the common format, and the long record. The time base sets the rate.

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSOTC3_;
using On = org.unirail.AdHocScope.DSOTC3Link.Actor0.Start.OnReceiveD;

namespace AdHocScope;

public sealed partial class DsoTc3
{
    const long LongestRecord = 20_000_000;  // samples kept in the memory of the computer

    Action<D.Roll>? rolled;                 // where the packs of the roll go; on the thread of the link, under gate

    static void RegisterStream() =>
        On.DSOTC3_Roll.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (p.gain != 0 && p._samples is { Count: > 0 } samples && samples[^1] >> 12 is var range && range < o.gains.Length)
                o.gains[range] = p.gain; // the gain told is of the newest sample
            o.rolled?.Invoke(p);
        });

    static int RangeOf(ushort sample) => Math.Min(sample >> 12, Ranges - 1);

    /// <summary>The roll is on and at a time base that has one.</summary>
    public override bool Streaming => Subscription.roll && (int)Horizontal.time_div >= RollDiv;

    /// <summary>
    /// Takes the roll until done() is true; sink and done are called under the gate. reached: grows while samples come.
    /// The roll is switched off again only where it was off before.
    /// </summary>
    void Roll(Action<D.Roll> sink, Func<bool> done, Func<ulong> reached, Action? tick = null)
    {
        if (!Trigger.running)
            throw new ScopeException("the oscilloscope is stopped: the roll does not move", "r");
        var timeDiv = (int)Horizontal.time_div;
        var on = Subscription.roll;
        lock (gate)
            rolled = sink;
        try
        {
            Subscribe(new() { roll = true, settings = true });
            var last = ulong.MaxValue;
            var moved = Environment.TickCount64;
            var stall = 3000 + 2000 * D.ROLL_SAMPLES / RateOf(timeDiv); // a pack may wait until it is full
            while (!Wait(done, 200))
            {
                ulong now;
                lock (gate)
                    now = reached();
                if (now != last)
                    (last, moved) = (now, Environment.TickCount64);
                else if (Environment.TickCount64 - moved > stall)
                    throw new ScopeException("the roll stopped coming", "is the oscilloscope on its screen and running? s");
                if ((int)Horizontal.time_div != timeDiv)
                    throw new ScopeException("the time base was changed on the instrument", "repeat");
                tick?.Invoke();
            }
        }
        finally
        {
            lock (gate)
                rolled = null;
            if (!on && broken == null)
                Subscribe(new() { roll = false });
        }
    }

    // ------------------------------------------------------------------------------------------- a capture

    /// <summary>One capture of a roll time base: the next 600 samples, all of one range.</summary>
    Capture Rolled()
    {
        var timeDiv = (int)Horizontal.time_div;
        var codes = new ushort[Samples];
        int count = 0, range = -1, factor = 1, epoch = -1;
        uint next = 0;
        ulong seen = 0;
        Roll(p =>
        {
            if ((int)p.time_div != timeDiv || p._samples is not { } samples)
                return; // of the time base before
            if (p.epoch != epoch || p.first_index != next || FactorOf(p.probe) != factor)
                (count, epoch, factor) = (0, p.epoch, FactorOf(p.probe)); // without gaps and of one scale
            next = p.first_index + (uint)samples.Count;
            seen += (ulong)samples.Count;
            foreach (var x in CollectionsMarshal.AsSpan(samples))
            {
                if (RangeOf(x) != range)
                    (count, range) = (0, RangeOf(x));
                if (count < codes.Length)
                    codes[count++] = (ushort)(x & 0xFFF);
            }
        }, () => count == codes.Length, () => seen);

        var rate = RateOf(timeDiv);
        var tick = rate == Math.Floor(rate) ? (uint)rate : 1_000_000u;
        var period = rate == Math.Floor(rate) ? 1u : (uint)Math.Round(1e6 / rate);
        ushort[]? states = null;
        var high = false;
        if (Vertical.logic)
            states = Line(codes, Vertical.threshold, ref high, true);
        else if (session.Mixed)
            states = Line(codes, ThresholdCode(codes, range, factor), ref high, true);
        var pack = Pack(false, tick, period, 0, Vertical.logic ? default : codes, states, GainOf(range), factor);
        return lastTaken = ToCapture(pack, "roll" + (Vertical.logic ? " logic" : session.Mixed ? " logic=on" : ""));
    }

    // ------------------------------------------------------------------------------------------- the stream

    /// <summary>The packs of the roll as those of the common format, at their places.</summary>
    sealed class Translation(DsoTc3 of, int timeDiv)
    {
        readonly bool analog = of.Use != Packs.Inputs.Logic, line = of.Use != Packs.Inputs.Analog;
        readonly double rate = RateOf(timeDiv);
        readonly List<(object Pack, ulong First)> ready = [];
        bool began, high;
        int epoch, shape = -1;
        uint origin;
        ulong shift;

        public bool Changed { get; private set; }                 // the time base was changed: the stream is over
        public ulong Reached { get; private set; }                // samples from the first one here, the lost ones included

        public IReadOnlyList<(object Pack, ulong First)> Take(D.Roll p)
        {
            ready.Clear();
            if (Changed)
                return ready;
            if ((int)p.time_div != timeDiv)
            {
                Changed = began; // before the first one: still of the time base before
                return ready;
            }
            if (p._samples is not { Count: > 0 } list)
                return ready;
            var header = p.first_index;
            if (!began)
                (origin, epoch, began) = (header, p.epoch, true);
            else if (p.epoch != epoch)
                (shift, origin, epoch) = (Reached, header, p.epoch);
            var at = shift + (header - origin);
            if (at < Reached) // the instrument counts anew
                (shift, origin, at) = (Reached, header, Reached);

            var samples = CollectionsMarshal.AsSpan(list);
            var factor = FactorOf(p.probe);
            for (int from = 0, to; from < samples.Length; from = to)
            {
                var range = RangeOf(samples[from]);
                for (to = from + 1; to < samples.Length && RangeOf(samples[to]) == range; to++) { }
                var place = at + (ulong)from;
                if (range * 2 + (factor == 10 ? 1 : 0) is var now && now != shape)
                {
                    shape = now;
                    ready.Add((Start(range, factor), 0));
                }
                if (from == 0 && at > Reached)
                    ready.Add((new Packs.Lost((uint)(at - Reached)), Reached));
                Run(samples[from..to], range, factor, place);
            }
            Reached = at + (ulong)samples.Length;
            return ready;
        }

        Packs.StreamStart Start(int range, int factor)
        {
            var start = new Packs.StreamStart
            {
                tick_hz = 1_000_000, period = (uint)Math.Round(1e6 / rate), format = Packs.SampleFormat.U16, divisor = 1,
                lines = line ? 1u : 0u, width = (byte)(line ? 8 : 0),
            };
            var slots = start.slots_new(analog ? 1 : 0)!;
            slots.Clear();
            if (analog)
                slots.Add(SlotOf(of.GainOf(range), factor));
            return start;
        }

        void Run(ReadOnlySpan<ushort> samples, int range, int factor, ulong place)
        {
            var codes = new ushort[samples.Length];
            for (var i = 0; i < codes.Length; i++)
                codes[i] = (ushort)(samples[i] & 0xFFF);
            if (analog)
                ready.Add((new Packs.StreamData { _codes = Bytes(codes) }, place));
            if (!line)
                return;
            var threshold = of.Vertical.logic ? of.Vertical.threshold : of.ThresholdCode(codes, range, factor);
            ready.Add((new Packs.LinesData { _bits = Format.PackLines(Line(codes, threshold, ref high, false), [0], 8) }, place));
        }
    }

    /// <summary>
    /// The samples without gaps for that long: the roll, at most 250 a second. A faster time base is set to 100ms a
    /// division for the record and put back after it. rate: of the roll, the time base of it is taken.
    /// </summary>
    public override Capture Record(double seconds, double? rate = null)
    {
        Connect();
        var fastest = RateOf(RollDiv);
        if (rate > fastest * 1.01)
            throw new ScopeException($"no stream faster than {Units.Si(fastest, "Hz")}: above it the instrument takes separate captures",
                $"rc at rate={Units.Fixed(fastest, 0)} or less, or use c, fr or w");
        var was = (int)Horizontal.time_div;
        var timeDiv = rate is { } r ? Math.Max(RollDiv, BaseForRate(Math.Max(1e-3, r))) : Math.Max(RollDiv, was);
        var hz = RateOf(timeDiv);
        if (seconds <= 0 || seconds * hz > LongestRecord)
            throw new ScopeException($"{Units.Si(seconds, "s")} at {Units.Si(hz, "Hz")} is too much to keep", "a shorter record; for hours use lg");
        var wanted = (ulong)Math.Ceiling(seconds * hz);
        if (!Trigger.running)
            throw new ScopeException("the oscilloscope is stopped: the roll does not move", "r");

        var packs = new List<(object Pack, ulong First)>();
        try
        {
            if (timeDiv != was)
                Change(new D.Horizontal { time_div = (D.TimeDiv)timeDiv });
            var stream = new Translation(this, timeDiv);
            Roll(p => packs.AddRange(stream.Take(p)), () => stream.Reached >= wanted, () => stream.Reached);
        }
        finally
        {
            if (timeDiv != was && broken == null)
                Change(new D.Horizontal { time_div = (D.TimeDiv)was });
        }

        var file = new MemoryStream();
        var writer = new DataWriter(file).Put(Signature).Put(Passport);
        foreach (var (pack, first) in packs)
            writer.Put(pack, first);
        file.Position = 0;
        var c = CommonFile.Parse(file).ToCapture();
        c.Raw = packs;
        c.LogicLines = 1;
        c.Mode = "roll" + (Use == Packs.Inputs.Logic ? " logic" : Use == Packs.Inputs.Mixed ? " logic=on" : "");
        return Keep(c);
    }

    public override void Feed(Action<object, ulong> take, Action<string> ended)
    {
        Connect();
        if ((int)Horizontal.time_div >= RollDiv)
        {
            var stream = new Translation(this, (int)Horizontal.time_div);
            var over = false;
            lock (gate)
                rolled = p =>
                {
                    foreach (var (item, first) in stream.Take(p))
                        take(item, first);
                    if (stream.Changed && !over)
                    {
                        over = true;
                        ended("the time base was changed: the recording ends there");
                    }
                };
            Subscribe(new() { roll = true, settings = true });
            return;
        }
        lock (gate)
            framed = f => take(Pack(f, Trigger.mode != Packs.BasicTriggerMode.Auto), 0);
        if (!Subscription.frames)
            Subscribe(new() { frames = true, settings = true });
    }

    // ------------------------------------------------------------------------------------------- the long record

    /// <summary>
    /// For hours: the roll at 100ms a division, and of every interval its lowest, mean and highest volts, kept as
    /// name.adh ( LogPoints packs, as the web page writes them ). Nothing is missed but what the link loses. The file is
    /// written every half minute too, so a break keeps the most of it.
    /// </summary>
    public LongRecord Log(double seconds, double every = 1, string name = "log")
    {
        Connect();
        if (Vertical.logic)
            throw new ScopeException("a logic line tells no voltage", "se mode=one");
        if (every < 0.1 || seconds < every || seconds / every > LongRecord.Most)
            throw new ScopeException("bad interval or length", "every= from 100ms, the length at least one interval");
        if (!Trigger.running)
            throw new ScopeException("the oscilloscope is stopped: the roll does not move", "r");
        var per = RateOf(RollDiv) * every;                        // samples of an interval
        var log = new LongRecord(every, (int)Math.Round(seconds / every), DateTimeOffset.UtcNow);
        var path = PathOf(name);
        Directory.CreateDirectory(Folder);

        var volts = new float[D.ROLL_SAMPLES];
        long position = 0;                                        // samples from the start, the lost ones included
        uint next = 0;
        var epoch = -1;

        // samples at their place: an interval that is over is closed
        void Put(ReadOnlySpan<float> samples, long lost)
        {
            while (log.Count < log.Min.Length && (lost > 0 || samples.Length > 0))
            {
                var end = (long)Math.Round((log.Count + 1) * per);
                var room = end - position;
                if (lost > 0)
                {
                    var skip = Math.Min(room, lost);
                    (position, lost) = (position + skip, lost - skip);
                }
                else
                {
                    var n = (int)Math.Min(room, samples.Length);
                    log.Add(samples[..n]);
                    position += n;
                    samples = samples[n..];
                }
                if (position >= end)
                    log.Close();
            }
        }

        void Flush()
        {
            using var file = File.Create(path);
            lock (gate)
                log.Write(file, Signature, Passport);
        }

        var was = (int)Horizontal.time_div;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var kept = 0.0;
        try
        {
            if (was != RollDiv)
                Change(new D.Horizontal { time_div = (D.TimeDiv)RollDiv });
            Roll(p =>
            {
                if ((int)p.time_div != RollDiv || p._samples is not { Count: > 0 } list)
                    return;
                var samples = CollectionsMarshal.AsSpan(list);
                long gap = epoch == p.epoch ? Math.Max(0, (int)(p.first_index - next)) : 0;
                (epoch, next) = (p.epoch, p.first_index + (uint)samples.Length);
                var factor = FactorOf(p.probe);
                var n = Math.Min(samples.Length, volts.Length);
                for (var i = 0; i < n; i++)
                    volts[i] = (float)VoltsAt(samples[i] & 0xFFF, RangeOf(samples[i]), factor);
                Put(default, gap);
                Put(volts.AsSpan(0, n), 0);
            }, () => log.Count >= log.Min.Length, () => (ulong)position, () =>
            {
                if (clock.Elapsed.TotalSeconds - kept < 30)
                    return;
                Flush();
                kept = clock.Elapsed.TotalSeconds;
            });
        }
        finally
        {
            if (log.Count > 0)
                Flush();
            if (was != RollDiv && broken == null)
                Change(new D.Horizontal { time_div = (D.TimeDiv)was });
        }
        return log;
    }
}
