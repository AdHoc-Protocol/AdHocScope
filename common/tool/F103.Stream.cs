// The stream of the STM32F103: samples without gaps into the packs of the common format. The logic inputs alone come
// coded ( what toggles and when ), the instants are made of that here. There is one stream for the instrument: a stream
// another viewer started is taken as it is. What the cable does not carry is counted as lost.

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.STM32F103_;
using On = org.unirail.AdHocScope.STM32F103Link.Actor0.Start.OnReceiveD;

namespace AdHocScope;

public sealed partial class Stm32F103
{
    const long LongestRecord = 20_000_000;                  // instants kept in the memory of the computer
    const int Stream16 = 400_000, Stream8 = 700_000;        // the fastest streams without loss, values a second, measured on the board
    const int StreamMixed = 800_000;                        // bytes a second with the logic inputs along
    const int StreamLogic = 6_000_000;                      // instants a second of the lines alone: what changes is sent
    const uint LogicPins = 0xFF;

    Action<object, uint>? sink;                             // where the packs of the stream go; on the thread of the link, under gate
    Action<F.Frame, uint>? framed;                          // and every whole capture
    F.Problem.Code? problem;

    /// <summary>Bits of a value of the stream of Record: 12, 8, or null - 8 when 12 would not fit the link.</summary>
    public int? StreamBits { get; set; }

    static void RegisterStream()
    {
        On.STM32F103_StreamScale.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.sink?.Invoke(p, 0));
        On.STM32F103_Samples.handlers += (p, header, c, _) =>
        {
            var first = header.first_index(); // a header lives only during the call
            c.Owner?.Heard(p.__id, o => o.sink?.Invoke(p, first));
        };
        On.STM32F103_Logic.handlers += (p, header, c, _) =>
        {
            var first = header.first_index();
            c.Owner?.Heard(p.__id, o => o.sink?.Invoke(p, first));
        };
        On.LostSamples.handlers += (p, header, c, _) =>
        {
            var first = header.first_index();
            c.Owner?.Heard(Packs.LostSamples.__id_, o => o.sink?.Invoke(p, first));
        };
    }

    /// <summary>A stream runs: of this program or of another viewer.</summary>
    public override bool Streaming => Subscription.stream_hz != 0;

    /// <summary>Starts the stream, for every viewer; rate: samples a second of an input.</summary>
    public void StartStream(double rate)
    {
        Connect();
        var (hz, eight) = StreamAt(rate);
        Subscribe(new() { stream_hz = hz, stream_8_bit = eight });
    }

    /// <summary>Ends the stream, for every viewer.</summary>
    public void StopStream() => Subscribe(new() { stream_hz = 0, stream_8_bit = false });

    /// <summary>The stream of what is taken now at about the wished rate; none wished - the fastest that comes whole, not
    /// above the rate of the captures.</summary>
    (uint Hz, bool Eight) StreamAt(double? rate)
    {
        var alone = Horizontal.mode == F.Mode.Logic;
        var along = Along;
        var inputs = Horizontal.mode == F.Mode.Both ? 2 : 1;
        if (StreamBits == 8 && (alone || along))
            throw new ScopeException("bits=8 is of the analog inputs alone", "drop bits=, or logic=off");
        var whole = alone ? StreamLogic : along ? StreamMixed / (2 * inputs + 1) : (StreamBits == 8 ? Stream8 : Stream16) / inputs;
        var wanted = rate ?? Math.Min(Horizontal.rate_hz, whole); // a faster one is taken as asked, and what is lost is counted
        var eight = !alone && !along && (StreamBits == 8 || StreamBits == null && wanted * inputs > Stream16);
        return ((uint)Math.Round(Math.Clamp(wanted, 1, StreamLogic)), eight);
    }

    /// <summary>The states of the lines of a Logic pack, a byte an instant: as they are, or from the edges.</summary>
    static byte[] States(F.Logic p)
    {
        var instants = new byte[p.instants];
        ReadOnlySpan<byte> data = CollectionsMarshal.AsSpan(p._data);
        if (p.code == Packs.LogicCode.Packed)
        {
            data[..Math.Min(data.Length, instants.Length)].CopyTo(instants);
            return instants;
        }
        int at = 0, fill = 0, order = p.order;
        ulong bits = 0;
        int Read(ReadOnlySpan<byte> from, int n) // the lowest bit first
        {
            for (; fill < n; fill += 8, at++)
                bits |= (ulong)(at < from.Length ? from[at] : (byte)0) << fill;
            var v = (int)(bits & ((1UL << n) - 1));
            bits >>= n;
            fill -= n;
            return v;
        }
        var state = (byte)p.lines;
        var written = 0;
        for (var e = 0; e < p.edges; e++)
        {
            var line = Read(data, 3);
            var size = 0;
            while (Read(data, 1) == 0 && size < 16)
                size++; // zeros up to a one: the size of the gap
            var gap = (long)((1 << size | Read(data, size)) - 1) * (1 << order) + Read(data, order);
            var n = (int)Math.Min(gap, instants.Length - written);
            instants.AsSpan(written, n).Fill(state);
            written += n;
            state ^= (byte)(1 << line);
        }
        instants.AsSpan(written).Fill(state);
        return instants;
    }

    /// <summary>The packs of the instrument as those of the common format, at their places.</summary>
    sealed class Translation(Stm32F103 of)
    {
        readonly List<(object Pack, ulong First)> ready = [];
        F.StreamScale? scale;
        bool began, eight, mixed;                             // StreamStart is out; what the values of the stream are
        long shift = long.MinValue, at;                       // what is added to a place of the instrument, and the place reached

        public bool Changed { get; private set; }             // the stream was ended or goes on differently
        public long Reached => at;                            // instants from the first one here, the lost ones included
        public double Rate => scale?.rate_hz ?? 0;

        /// <summary>What comes of a pack of the instrument; header: its first instant. Nothing comes before the scale of
        /// the stream, or after it has changed. What the values are is seen in the first pack of them.</summary>
        public IReadOnlyList<(object Pack, ulong First)> Take(object pack, uint header)
        {
            ready.Clear();
            if (Changed)
                return ready;
            if (pack is F.StreamScale told)
            {
                if (told.rate_hz <= 0 || scale is { } was && (told.rate_hz != was.rate_hz || told.mode != was.mode ||
                    told.range1 != was.range1 || told.range2 != was.range2 || told.offset1 != was.offset1 || told.offset2 != was.offset2))
                    Changed = scale != null;
                else
                    scale = told;
                return ready;
            }
            if (scale is not { } s)
                return ready; // what is left of an earlier stream
            switch (pack)
            {
                case F.Samples p when s.mode != F.Mode.Logic:
                {
                    var high = p._high;
                    var upper = p._codes is not { Count: > 0 }; // the upper 8 bits alone, else high is the logic inputs
                    var count = upper ? high?.Count ?? 0 : p._codes!.Count;
                    var instants = count / (s.mode == F.Mode.Both ? 2 : 1);
                    if (instants == 0 || !Begin(s, upper, !upper && high is { Count: > 0 }))
                        break;
                    var place = Place(header, instants);
                    ready.Add((new Packs.StreamData { _codes = upper ? [.. high!] : Bytes(p._codes!) }, place));
                    if (mixed)
                        ready.Add((new Packs.LinesData { _bits = [.. CollectionsMarshal.AsSpan(high)[..Math.Min(instants, high!.Count)]] }, place));
                    break;
                }
                case F.Logic p when s.mode == F.Mode.Logic:
                {
                    if (p.instants == 0 || !Begin(s, false, false))
                        break;
                    var states = States(p);
                    var first = Place(header, states.Length);
                    for (var from = 0; from < states.Length; from += Packs.@const.MAX_STREAM_BYTES)
                        ready.Add((new Packs.LinesData { _bits = [.. states.AsSpan(from, Math.Min(Packs.@const.MAX_STREAM_BYTES, states.Length - from))] }, first + (ulong)from));
                    break;
                }
                case Packs.LostSamples lost when began:
                    ready.Add((new Packs.Lost(lost.count), Place(header, lost.count)));
                    break;
            }
            return ready;
        }

        // the start of the stream in the file, told by its first values
        bool Begin(F.StreamScale s, bool upper, bool along)
        {
            if (began)
            {
                Changed = upper != eight || along != mixed;
                return !Changed;
            }
            (began, eight, mixed) = (true, upper, along);
            ReadOnlySpan<int> inputs = s.mode switch
            {
                F.Mode.Logic => [],
                F.Mode.Both => [0, 1],
                F.Mode.CH2 => [1],
                _ => [0],
            };
            var (tick, period) = Grid(s.rate_hz);
            var narrow = eight || inputs.Length == 0;
            var lines = s.mode == F.Mode.Logic || mixed;
            var start = new Packs.StreamStart
            {
                tick_hz = tick, period = period, format = narrow ? Packs.SampleFormat.U8 : Packs.SampleFormat.U16, divisor = narrow ? 1u : 16u,
                lines = lines ? LogicPins : 0u, width = (byte)(lines ? 8 : 0),
            };
            var slots = start.slots_new(inputs.Length)!;
            slots.Clear();
            foreach (var channel in inputs)
            {
                var (nv, zero) = of.Coding(channel, channel == 0 ? s.range1 : s.range2, channel == 0 ? s.offset1 : s.offset2);
                slots.Add(new Packs.Slot
                {
                    channel = (byte)channel, kind = Packs.SlotKind.Value, probe_tenths = (uint)of.Probe(channel) * 10,
                    // 8 bits: the upper byte of a code, the code itself being raw * 16 + 8
                    nv_per_code = (uint)Math.Round(nv * (eight ? 16 : 1)), zero_q8 = eight ? (zero - 8) * 16 : zero * 256,
                });
            }
            ready.Add((start, 0));
            return true;
        }

        // the instrument counts from where it likes, and anew after a stream was stopped: in the file the places go on from 0
        ulong Place(uint first, long instants)
        {
            if (shift == long.MinValue)
                shift = -(long)first;
            if (first + shift < at)
                shift = at - first;
            var place = first + shift;
            at = place + instants;
            return (ulong)place;
        }
    }

    /// <summary>The samples without gaps for that long. A stream that already runs ( another viewer asked it ) is taken
    /// as it is and goes on; else one is started and ended after.</summary>
    public override Capture Record(double seconds, double? rate = null)
    {
        Connect();
        var joined = Streaming;
        var (hz, eight) = joined ? (Subscription.stream_hz, Subscription.stream_8_bit) : StreamAt(rate);
        if (seconds <= 0 || seconds * hz > LongestRecord)
            throw new ScopeException($"{Units.Si(seconds, "s")} at {Units.Si(hz, "Hz")} is too much to keep",
                joined ? "a shorter record, or the recorder: ts" : "a shorter record or a lower rate=, or the recorder: ts");

        var packs = new List<(object Pack, ulong First)>();
        var stream = new Translation(this);
        lock (gate)
        {
            problem = null;
            sink = (pack, header) => packs.AddRange(stream.Take(pack, header));
        }
        var cut = false;                                      // another viewer changed or ended the stream
        try
        {
            Subscribe(new() { stream_hz = hz, stream_8_bit = eight }); // asked again for the running one, its scale is told anew
            bool Done() => problem == F.Problem.Code.StreamTooFast || stream.Changed || !Streaming ||
                           stream.Rate > 0 && stream.Reached >= seconds * stream.Rate;
            // a pack comes when it is full: a slow stream needs its time for the first one
            var patience = Math.Max(3000, 3000.0 * (Horizontal.mode == F.Mode.Logic ? F.MAX_LOGIC : F.MAX_SAMPLES) / hz);
            long last = -1;
            while (!Wait(Done, patience))
            {
                if (stream.Reached == last)
                    throw new ScopeException("the stream stopped coming", "lower rate=, or a longer record");
                last = stream.Reached;
            }
            if (problem == F.Problem.Code.StreamTooFast)
                throw new ScopeException($"{Units.Si(hz, "Hz")} is too fast a stream for the link", "lower rate=, or bits=8");
            cut = stream.Changed || !Streaming;
        }
        finally
        {
            lock (gate)
                sink = null;
            if (!joined && broken == null && !cut)
                StopStream();
        }

        if (!packs.Exists(p => p.Pack is Packs.StreamData or Packs.LinesData))
            throw new ScopeException("no samples came", "give more seconds, or raise rate=");
        var file = new MemoryStream();
        var writer = new DataWriter(file).Put(Signature).Put(Passport);
        foreach (var (pack, first) in packs)
            writer.Put(pack, first);
        file.Position = 0;
        var c = CommonFile.Parse(file).ToCapture();
        c.Raw = packs;
        var lines = packs.Exists(p => p.Pack is Packs.LinesData);
        if (lines)
            c.LogicLines = 8;
        c.Mode = "stream " + Modes[(int)Horizontal.mode] + (lines && Horizontal.mode != F.Mode.Logic ? " logic=on" : "") + (eight ? " 8bit" : "") +
                 (joined ? " ( the stream that already ran )" : "") + (cut ? " ( another viewer changed or ended it: cut there )" : "");
        return Keep(c);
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
        if (Streaming)
        {
            var stream = new Translation(this);
            lock (gate)
                sink = (pack, header) =>
                {
                    if (over)
                        return;
                    foreach (var (item, first) in stream.Take(pack, header))
                        take(item, first);
                    if (stream.Changed)
                        End("another viewer changed or ended the stream: the recording ends there");
                };
            Subscribe(new() { stream_hz = Subscription.stream_hz }); // the instrument tells its scale anew
            return;
        }
        lock (gate)
        {
            framed = (frame, sequence) =>
            {
                if (!over && Whole(frame))
                    take(PackOf(frame, sequence), 0);
            };
            sink = (pack, _) =>
            {
                if (pack is F.StreamScale { rate_hz: > 0 })
                    End("another viewer started a stream: the recording of captures ends there");
            };
        }
        if (!Subscription.frames)
            Frames();
    }
}
