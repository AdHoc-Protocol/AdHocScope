// The slow roll of the 2C23T: points come as they are sampled, both channels at each, from 50 ms/div ( 100 ms/div on
// hardware 4.0 ) on. Here it is the stream: StreamStart, StreamData, LinesData and Lost of the common format. A point may
// be sampled with another range than the one before ( or not at all ): the stream then tells its scale anew.

using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C23T_;

namespace AdHocScope;

public sealed partial class F2c23t
{
    const long LongestRecord = 20_000_000;        // points kept in the memory of the computer

    Action<F.Roll>? rolled;                       // where the points of the roll go; on the thread of the link, under gate
    Action<F.Frame, uint>? framed;                // and every whole capture

    /// <summary>The roll runs: that is the stream of this instrument.</summary>
    public override bool Streaming => link != null && Identity != null && Rolling && Trigger.running && Panel.mode == F.DeviceMode.Scope;

    /// <summary>Milliseconds between two points of the roll: a screen of 12 divisions holds 300.</summary>
    static int RollInterval(int timeDiv) => Math.Max(1, ((int)Math.Round(DivSeconds[timeDiv] * 1000) * F.X_DIVS + 150) / 300);

    /// <summary>The roll time base whose rate is nearest.</summary>
    int RollFor(double hz) => Enumerable.Range(RollFrom, DivSeconds.Length - RollFrom).MinBy(t => Math.Abs(Math.Log(1000.0 / RollInterval(t) / hz)));

    /// <summary>The Roll packs as those of the common format, at their places.</summary>
    sealed class Translation(F2c23t of)
    {
        readonly List<(object Pack, ulong First)> ready = [];
        readonly LineReader?[] readers = new LineReader?[2];
        (int Ranges, int Probes) told = (-1, -1);  // of the StreamStart sent last
        int interval, channels = -1, lines;        // the stream is of them: a change ends it
        uint origin;
        ulong shift;

        public bool Changed { get; private set; }  // the time base or the channels were changed
        public ulong Reached { get; private set; } // points from the first one here, the lost ones included

        public IReadOnlyList<(object Pack, ulong First)> Take(F.Roll r)
        {
            ready.Clear();
            var ranges = r._ranges;
            var n = ranges?.Count ?? 0;
            if (Changed || n == 0 || r.interval_ms == 0)
                return ready;
            var codes1 = r.ch1_hasValue && r._ch1_samples is { } a && a.Count >= n ? a : null;
            var codes2 = r.ch2_hasValue && r._ch2_samples is { } b && b.Count >= n ? b : null;
            var present = (codes1 != null ? 1 : 0) | (codes2 != null ? 2 : 0);
            var logic = (codes1 != null && r.ch1.threshold_mv_hasValue ? 1 : 0) | (codes2 != null && r.ch2.threshold_mv_hasValue ? 2 : 0);
            if (present == 0)
                return ready;
            if (channels < 0)
                (interval, channels, lines, origin) = (r.interval_ms, present, logic, r.first);
            else if (interval != r.interval_ms || channels != present || lines != logic)
            {
                Changed = true;
                return ready;
            }
            if (r.first < origin || shift + (r.first - origin) < Reached) // the roll started anew
                (shift, origin) = (Reached, r.first);
            var place = shift + (r.first - origin);

            var width = present == 3 ? 2 : 1;
            var probes = (codes1 != null ? Times(r.ch1.probe) : 0) | (codes2 != null ? Times(r.ch2.probe) : 0) << 8;
            for (var from = 0; from < n;)
            {
                var range = ranges![from];
                var to = from + 1;
                while (to < n && ranges[to] == range)
                    to++;
                var range1 = (range & 15) - 1;
                var range2 = (range >> 4) - 1;
                if (range == F.ROLL_GAP || codes1 != null && range1 is < 0 or >= F.RANGES || codes2 != null && range2 is < 0 or >= F.RANGES)
                {
                    ready.Add((new Packs.Lost((uint)(to - from)), place + (ulong)from));
                    from = to;
                    continue;
                }

                var mv1 = codes1 != null ? of.Millivolts(0, range1) : 0;
                var mv2 = codes2 != null ? of.Millivolts(1, range2) : 0;
                if (told != (range, probes))
                {
                    told = (range, probes);
                    ready.Add((Start(r, mv1, mv2), 0));
                }

                var bytes = new List<byte>((to - from) * width);
                for (var i = from; i < to; i++)
                {
                    if (codes1 != null)
                        bytes.Add(codes1[i]);
                    if (codes2 != null)
                        bytes.Add(codes2[i]);
                }
                ready.Add((new Packs.StreamData { _codes = bytes }, place + (ulong)from));

                if (lines != 0)
                {
                    var states = new ushort[to - from];
                    for (var channel = 0; channel < 2; channel++)
                        if ((lines >> channel & 1) != 0)
                        {
                            var at = ThresholdCode(channel == 0 ? r.ch1 : r.ch2, channel == 0 ? mv1 : mv2);
                            var codes = channel == 0 ? codes1! : codes2!;
                            var reader = readers[channel] ?? new LineReader(at);
                            for (var i = from; i < to; i++)
                                states[i - from] |= (ushort)(reader.Of(codes[i]) << channel);
                            readers[channel] = reader;
                        }
                    var pins = PinsOf((uint)lines);
                    ready.Add((new Packs.LinesData { _bits = Format.PackLines(states, pins, WidthOf(pins.Count)) }, place + (ulong)from));
                }
                from = to;
            }
            Reached = place + (ulong)n;
            return ready;
        }

        Packs.StreamStart Start(F.Roll r, double mv1, double mv2)
        {
            var pins = PinsOf((uint)lines);
            var start = new Packs.StreamStart
            {
                tick_hz = 1000, period = r.interval_ms, format = Packs.SampleFormat.U8, divisor = 1,
                lines = (uint)lines, width = (byte)(lines != 0 ? WidthOf(pins.Count) : 0),
            };
            var slots = start.slots_new(channels == 3 ? 2 : 1)!;
            slots.Clear();
            for (var channel = 0; channel < 2; channel++)
                if ((channels >> channel & 1) != 0)
                    slots.Add(new Packs.Slot
                    {
                        channel = (byte)channel, kind = Packs.SlotKind.Value, nv_per_code = (uint)Math.Round((channel == 0 ? mv1 : mv2) * 1e6),
                        zero_q8 = F.ADC_CENTER * 256, probe_tenths = (uint)Times((channel == 0 ? r.ch1 : r.ch2).probe) * 10,
                    });
            return start;
        }
    }

    /// <summary>
    /// The packs of the roll until it holds that many points, at most that long. The subscription is sent anew: the
    /// instrument gives what it holds of the roll first, then each point as it is taken.
    /// </summary>
    List<(object Pack, ulong First)> Collect(ulong points, double milliseconds)
    {
        var packs = new List<(object Pack, ulong First)>();
        var stream = new Translation(this);
        var next = 0UL;
        lock (gate)
            rolled = r =>
            {
                if (r.first < next) // sent from its start once more
                {
                    packs.Clear();
                    stream = new Translation(this);
                }
                next = r.first + (ulong)(r._ranges?.Count ?? 0);
                packs.AddRange(stream.Take(r));
            };
        try
        {
            Subscribe(new() { frames = true });
            var until = Environment.TickCount64 + (long)milliseconds;
            var stall = 3000 + RollInterval((int)Horizontal.time_div) * F.ROLL_CHUNK;
            var got = 0UL;
            while (!Wait(() => stream.Reached >= points || stream.Changed, Math.Max(0, Math.Min(stall, until - Environment.TickCount64))))
            {
                if (Environment.TickCount64 >= until || stream.Reached == got)
                    break;
                got = stream.Reached;
            }
        }
        finally
        {
            lock (gate)
                rolled = null;
        }
        return packs;
    }

    /// <summary>The collected roll as one record, at most that many points; null: no points.</summary>
    Capture? Joined(List<(object Pack, ulong First)> packs, ulong points)
    {
        if (!packs.Exists(p => p.Pack is Packs.StreamData))
            return null;
        var file = new MemoryStream();
        var writer = new DataWriter(file).Put(Signature).Put(Passport);
        foreach (var (pack, first) in packs)
            writer.Put(pack, first);
        file.Position = 0;
        var c = CommonFile.Parse(file).ToCapture();
        c.Raw = packs;
        if ((ulong)c.Count > points)
        {
            c = c.Slice(0, (int)points);
            c.TriggerIndex = 0;
            c.Lost = c.Gaps.Sum(g => (long)g.Count);
        }
        c.Mode = "roll";
        if (c.Logic != null)
            c.LogicLines = 2;
        return c;
    }

    // a capture while the instrument rolls: a screen of 300 points, or what there is
    Capture? TakeRoll(double waitSeconds)
    {
        var window = ScreenSeconds((int)Horizontal.time_div) * 1000;
        return Joined(Collect(300, Trigger.running ? Math.Max(waitSeconds * 1000, window * 1.1) : 500), 300);
    }

    /// <summary>
    /// The roll for that long, from its first point: the slow time base is set for it and put back after. rate: the
    /// nearest of the roll, up to 500 points a second; not given: that of the present time base, else the fastest.
    /// </summary>
    public override Capture Record(double seconds, double? rate = null)
    {
        Connect();
        if (rate is <= 0)
            throw new ScopeException("bad value rate", "a rate above 0");
        Screen(F.DeviceMode.Scope);
        var was = (Horizontal.time_div, Horizontal.display, Trigger.mode, Trigger.running);
        var timeDiv = rate is { } hz ? RollFor(hz) : Rolling ? (int)Horizontal.time_div : RollFrom;
        var interval = RollInterval(timeDiv);
        if (seconds <= 0 || seconds * 1000 / interval > LongestRecord)
            throw new ScopeException($"{Units.Si(seconds, "s")} at {Units.Si(1000.0 / interval, "Hz")} is too much to keep",
                "a shorter record or a lower rate=, or the recorder: ts");
        var points = (ulong)Math.Max(2, Math.Round(seconds * 1000 / interval));
        try
        {
            Change(new F.Trigger { mode = F.TriggerMode.Auto, running = false });
            Change(new F.Trigger { running = true });
            Change(new F.Horizontal { time_div = (F.TimeDiv)timeDiv, display = F.Display.YT });
            Change(new F.Trigger { running = false });
            Change(new F.Trigger { running = true }); // a roll of its own, from the first point
            var c = Joined(Collect(points, points * (double)interval * 1.5 + 5000), points) ??
                    throw new ScopeException("no roll points came", "see: s");
            if ((ulong)c.Count < points)
                c.Mode += $" ( it stopped after {Units.Si(c.Seconds, "s", 3)} of {Units.Si(seconds, "s", 3)} )";
            return Keep(c);
        }
        finally
        {
            if (broken == null)
            {
                Change(new F.Horizontal { time_div = was.time_div, display = was.display });
                Change(new F.Trigger { mode = was.mode, running = was.running });
            }
        }
    }

    public override void Feed(Action<object, ulong> take, Action<string> ended)
    {
        Connect();
        var over = false;
        void End(string why)
        {
            if (over)
                return;
            over = true;
            ended(why);
        }

        if (Rolling)
        {
            var stream = new Translation(this);
            lock (gate)
            {
                rolled = r =>
                {
                    if (over)
                        return;
                    foreach (var (item, first) in stream.Take(r))
                        take(item, first);
                    if (stream.Changed)
                        End("another viewer changed the roll: the recording ends there");
                };
                framed = (_, _) => End("another viewer changed the time base: the recording of the roll ends there");
            }
        }
        else
            lock (gate)
            {
                framed = (frame, sequence) =>
                {
                    if (!over)
                        take(PackOf(frame, sequence), 0);
                };
                rolled = _ => End("another viewer changed the time base to a roll: the recording of captures ends there");
            }
        Frames();
    }
}
