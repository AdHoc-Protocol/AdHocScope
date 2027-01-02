// The stream of the DSO150: samples without gaps into the packs of the common format. A value is 12 bits of the
// converter ( two in three bytes, or sixteenths where averaged ) or its upper 8 bits; of the logic line alone 8 instants
// are a byte. There is one stream for the instrument: a stream another viewer started is taken as it is.

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO150_;
using On = org.unirail.AdHocScope.DSO150Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO150;

namespace AdHocScope;

public sealed partial class Dso150
{
    const long LongestRecord = 20_000_000;          // samples kept in the memory of the computer
    const double Carried12 = 60_000;                // 12-bit values a second a serial port at 921600 baud carries
    const double DefaultStream = 50_000;

    Action<object, uint>? sink;                     // where the packs of the stream go; on the thread of the link, under gate
    Action<D.Frame, uint>? framed;                  // and every whole capture

    static void RegisterStream()
    {
        On.DSO150_StreamScale.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.sink?.Invoke(p, 0));
        On.DSO150_Samples.handlers += (p, header, c, _) =>
        {
            var first = header.first_index(); // a header lives only during the call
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

    /// <summary>The bits of a value of record; null: 12 where a serial link carries them.</summary>
    public int? StreamBits { get; set; }

    /// <summary>Starts the stream for every viewer and the recorder. bits: 8 or 12 a value; null: 12 where a serial link
    /// carries them.</summary>
    public void StartStream(double rate, int? bits = null)
    {
        Connect();
        var (hz, eight) = StreamAt(rate, bits);
        Subscribe(new() { stream_hz = hz, stream_8_bit = eight });
    }

    (uint Hz, bool Eight) StreamAt(double rate, int? bits)
    {
        if (bits is not (null or 8 or 12))
            throw new ScopeException($"bad value bits={bits}", "bits=8 or bits=12");
        var hz = (uint)Math.Round(Math.Clamp(rate, 1, Constants.MAX_STREAM_HZ));
        return (hz, Vertical.inputs != Packs.Inputs.Logic && (bits == 8 || bits == null && hz > Carried12));
    }

    /// <summary>Ends the stream, for every viewer.</summary>
    public void StopStream() => Subscribe(new() { stream_hz = 0, stream_8_bit = false });

    /// <summary>The packs of the instrument as those of the common format, at their places. The StreamStart comes with
    /// the first samples: they say what a value is.</summary>
    sealed class Translation(Dso150 of)
    {
        readonly Packs.Inputs inputs = of.Vertical.inputs;
        readonly int threshold = of.Vertical.threshold, hysteresis = of.LineHysteresis;
        readonly List<(object Pack, ulong First)> ready = [];
        D.StreamScale? scale;
        bool started, eight, alone, began, high;
        uint origin;
        ulong shift;

        public bool Changed { get; private set; }   // the stream was ended or restarted with another scale
        public ulong Reached { get; private set; }  // instants from the first one here, the lost ones included
        public double Rate => scale?.rate_hz ?? 0;

        /// <summary>What comes of a pack of the instrument; header: its first instant. Nothing comes before the scale of
        /// the stream, or after it has changed.</summary>
        public IReadOnlyList<(object Pack, ulong First)> Take(object pack, uint header)
        {
            ready.Clear();
            if (Changed)
                return ready;
            if (pack is D.StreamScale told)
            {
                if (scale is { } had)
                    Changed = told.rate_hz != had.rate_hz || told.input_range != had.input_range || told.coupling != had.coupling;
                else if (told.rate_hz > 0) // 0: the end of an earlier one
                    scale = told;
                return ready;
            }
            if (scale is null)
                return ready; // what is left of an earlier stream
            var samples = pack as D.Samples;
            var lost = pack is Packs.LostSamples gone ? gone.count : 0u;
            var bits = samples?._bits is { Count: > 0 } b ? b : null;
            var upper = samples?._high is { Count: > 0 } h ? h : null;
            var count = samples == null ? (int)lost :
                bits != null ? bits.Count * 8 :
                upper?.Count ?? (samples._codes is { Count: > 0 } fine ? fine.Count : (samples._packed?.Count ?? 0) / 3 * 2);
            if (count == 0)
                return ready;
            if (!began)
                (origin, began) = (header, true);
            var at = shift + (header - origin);
            if (at < Reached) // the instrument counts anew
                (shift, origin, at) = (Reached, header, Reached);
            Reached = at + (ulong)count;
            if (samples == null)
            {
                ready.Add((new Packs.Lost(lost), at));
                return ready;
            }

            if (!started)
            {
                (started, alone, eight) = (true, bits != null, upper != null);
                ready.Add((Start(), 0));
            }
            if (bits != null)
            {
                if (alone)
                    ready.Add((new Packs.LinesData { _bits = [.. bits] }, at));
                return ready;
            }
            if (alone)
                return ready;

            ushort[]? codes = null; // in sixteenths
            if (upper != null)
            {
                if (!eight || inputs == Packs.Inputs.Mixed)
                {
                    codes = new ushort[count];
                    for (var i = 0; i < codes.Length; i++)
                        codes[i] = (ushort)((upper[i] * 16 + 8) * 16); // an upper byte stands for the middle of its sixteen codes
                }
            }
            else
                codes = Sixteenths(samples._codes, samples._packed);

            List<byte> bytes;
            if (!eight)
                bytes = [.. MemoryMarshal.AsBytes(codes.AsSpan())];
            else if (upper != null)
                bytes = [.. upper];
            else
                bytes = [.. codes!.Select(x => (byte)(x >> 8))];
            ready.Add((new Packs.StreamData { _codes = bytes }, at));

            if (inputs == Packs.Inputs.Mixed)
            {
                var states = new ushort[count];
                LineOf(codes!, threshold, hysteresis, states, ref high);
                ready.Add((new Packs.LinesData { _bits = Format.PackLines(states, [0], 8) }, at));
            }
            return ready;
        }

        Packs.StreamStart Start()
        {
            var s = scale!.Value;
            var (tick, period) = Grid(s.rate_hz);
            var mixed = inputs == Packs.Inputs.Mixed && !alone;
            var start = new Packs.StreamStart
            {
                tick_hz = tick, period = period, format = alone || eight ? Packs.SampleFormat.U8 : Packs.SampleFormat.U16,
                divisor = alone || eight ? 1u : 16u, lines = alone || mixed ? 1u : 0u,
                width = (byte)(alone ? 1 : mixed ? 8 : 0), // whole bytes: a pack carries no count of its instants
            };
            var slots = start.slots_new(alone ? 0 : 1)!;
            slots.Clear();
            if (!alone)
            {
                var (zero, per) = of.Scale(s.input_range, s.coupling);
                slots.Add(new Packs.Slot
                {
                    channel = 0, kind = Packs.SlotKind.Value, probe_tenths = (uint)of.Probe(0) * 10,
                    // 8 bits: the upper byte of a code, the code itself being byte * 16 + 8
                    nv_per_code = (uint)Math.Round(per * (eight ? 16e9 : 1e9)),
                    zero_q8 = (int)Math.Round(eight ? (zero - 8) * 16 : zero * 256),
                });
            }
            return start;
        }
    }

    /// <summary>The samples without gaps for that long. rate: 50k when not given.</summary>
    public override Capture Record(double seconds, double? rate = null) => Record(seconds, rate, StreamBits);

    /// <summary>The samples without gaps. bits: 8 or 12 a value; null: 12 where a serial link carries them.</summary>
    public Capture Record(double seconds, double? rate, int? bits)
    {
        Connect();
        var joined = Streaming;
        var (hz, eight) = joined ? (Subscription.stream_hz, Subscription.stream_8_bit) : StreamAt(rate ?? DefaultStream, bits);
        if (seconds <= 0 || seconds * hz > LongestRecord)
            throw new ScopeException($"{Units.Si(seconds, "s")} at {Units.Si(hz, "Hz")} is too much to keep",
                joined ? "a shorter record, or the recorder: ts" : "a shorter record or a lower rate=, or the recorder: ts");

        var packs = new List<(object Pack, ulong First)>();
        var stream = new Translation(this);
        lock (gate)
            sink = (pack, header) => packs.AddRange(stream.Take(pack, header));
        var cut = false;                                          // another viewer changed or ended the stream
        try
        {
            // a rate starts the stream; asked again for the running one, the instrument only tells its scale
            Subscribe(new() { stream_hz = hz, stream_8_bit = eight });
            if (!Streaming)
                throw new ScopeException("the instrument did not start the stream", "it is busy: repeat, or restart ( rs )");
            var patience = 3000 + 64_000.0 / hz; // a slow stream sends seldom
            var last = ulong.MaxValue;
            while (!Wait(() => stream.Changed || !Streaming || stream.Rate > 0 && stream.Reached >= seconds * stream.Rate, patience))
            {
                if (stream.Reached == last)
                    throw new ScopeException("the stream stopped coming", "a push of the knob stops it; lower rate=");
                last = stream.Reached;
            }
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
        c.LogicLines = 1;
        var use = Vertical.inputs;
        c.Mode = "stream" + (use == Packs.Inputs.Logic ? " logic" : use == Packs.Inputs.Mixed ? " logic=on" : "") + (eight ? " 8bit" : "") +
                 (joined ? " ( the stream that already ran )" : "") + (cut ? " ( another viewer changed or ended it: cut there )" : "");
        return Keep(c);
    }

    public override void Feed(Action<object, ulong> take, Action<string> ended)
    {
        Connect();
        if (Streaming)
        {
            var stream = new Translation(this);
            var over = false;
            lock (gate)
                sink = (pack, header) =>
                {
                    foreach (var (item, first) in stream.Take(pack, header))
                        take(item, first);
                    if (stream.Changed && !over)
                    {
                        over = true;
                        ended("another viewer changed or ended the stream: the recording ends there");
                    }
                };
            Subscribe(new() { stream_hz = Subscription.stream_hz, stream_8_bit = Subscription.stream_8_bit }); // the instrument tells its scale anew
            return;
        }
        lock (gate)
            framed = (frame, sequence) => take(ToCapture(frame, sequence).Raw!, 0);
        if (!Subscription.frames)
            Subscribe(new() { frames = true });
    }
}
