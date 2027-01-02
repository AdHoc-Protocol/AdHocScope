// The stream of the DSO-510: samples without gaps, 1k .. 500k a second, into the packs of the common format. There is
// one stream for the instrument: a stream another viewer started is taken as it is.

using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO510_;
using On = org.unirail.AdHocScope.DSO510Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO510;

namespace AdHocScope;

public sealed partial class Dso510
{
    const long LongestRecord = 20_000_000;                        // samples kept in the memory of the computer
    static readonly int[] StreamHz = [0, 1000, 2000, 5000, 10_000, 20_000, 50_000, 100_000, 200_000, 500_000]; // by StreamRate

    Action<object, uint>? sink;                                   // where the packs of the stream go; on the thread of the link, under gate
    Action<D.Frame>? framed;                                      // and every whole capture

    static void RegisterStream()
    {
        On.DSO510_StreamScale.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.sink?.Invoke(p, 0));
        On.DSO510_Samples.handlers += (p, header, c, _) =>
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

    /// <summary>The slowest stream rate that is not below the wanted one; the fastest is 500k.</summary>
    static D.StreamRate RateFor(double hz)
    {
        for (var i = 1; i < StreamHz.Length; i++)
            if (StreamHz[i] >= hz * 0.999)
                return (D.StreamRate)i;
        return (D.StreamRate)(StreamHz.Length - 1);
    }

    /// <summary>A stream runs: of this program or of another viewer.</summary>
    public override bool Streaming => Subscription.samples != D.StreamRate.Off;

    /// <summary>Ends the stream, for every viewer.</summary>
    public void StopStream() => Subscribe(new() { samples = D.StreamRate.Off });

    /// <summary>The packs of the instrument as those of the common format, at their places.</summary>
    sealed class Translation(Dso510 of, D.StreamRate rate)
    {
        readonly bool analog = of.Logic.inputs != Packs.Inputs.Logic, line = of.Logic.inputs != Packs.Inputs.Analog;
        readonly List<(object Pack, ulong First)> ready = [];
        D.Scale? scale;
        uint origin;
        ulong shift;
        bool began, state;
        int low = int.MaxValue, high = int.MinValue;              // of the codes so far, for the threshold of the line

        public bool Changed { get; private set; }                 // the stream was ended or restarted at another rate
        public ulong Reached { get; private set; }                // samples from the first one here, the lost ones included

        /// <summary>What comes of a pack of the instrument; header: its first sample. Nothing comes before the scale of
        /// the stream, or after it has changed.</summary>
        public IReadOnlyList<(object Pack, ulong First)> Take(object pack, uint header)
        {
            ready.Clear();
            if (Changed)
                return ready;
            if (pack is D.StreamScale told)
            {
                if (told.rate != rate)
                    Changed = scale != null;
                else
                {
                    scale = told.scale;
                    ready.Add((Start(told.scale), 0));
                }
                return ready;
            }
            if (scale is not { } s)
                return ready; // what is left of an earlier stream
            var samples = pack as D.Samples;
            var lost = pack is Packs.LostSamples gone ? gone.count : 0u;
            var count = samples?._samples?.Count ?? (int)lost;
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
            var fine = samples._fine;
            var codes = Codes(samples._samples!, fine == null ? null : i => fine[i].Value, fine?.Count ?? 0);
            if (analog)
            {
                var bytes = new List<byte>(codes.Length * 2);
                foreach (var code in codes)
                {
                    var v = (int)Math.Max(0, Math.Round(code * D.FINE_STEPS));
                    bytes.Add((byte)v);
                    bytes.Add((byte)(v >> 8));
                }
                ready.Add((new Packs.StreamData { _codes = bytes }, at));
            }
            if (line)
                ready.Add((new Packs.LinesData { _bits = Format.PackLines(Lines(codes, s.zero_code), [0], 8) }, at));
            return ready;
        }

        Packs.StreamStart Start(D.Scale s)
        {
            var start = new Packs.StreamStart
            {
                tick_hz = (uint)StreamHz[(int)rate], period = 1, format = Packs.SampleFormat.U16, divisor = D.FINE_STEPS,
                lines = line ? 1u : 0u, width = (byte)(line ? 8 : 0),
            };
            var slots = start.slots_new(analog ? 1 : 0)!;
            slots.Clear();
            if (analog)
                slots.Add(new Packs.Slot
                {
                    channel = 0, kind = Packs.SlotKind.Value, zero_q8 = s.zero_code * 256, probe_tenths = (uint)FactorOf(s.probe) * 10,
                    nv_per_code = (uint)Math.Round(Constants.UV_PER_DIV[(int)s.volts_div] * 1000.0 / D.CODES_PER_DIV),
                });
            return start;
        }

        // the threshold of the instrument, or the middle of what the stream has shown so far; with a hysteresis
        ushort[] Lines(float[] codes, int zeroCode)
        {
            var bits = new ushort[codes.Length];
            foreach (var x in codes)
                (low, high) = (Math.Min(low, (int)x), Math.Max(high, (int)x));
            var swing = high - low;
            var level = of.Logic.threshold != 0 ? of.Logic.threshold : swing >= 8 ? (low + high) / 2 : zeroCode + 12;
            var width = Math.Max(3, swing / 8);
            var up = level + width / 2;
            var down = up - width;
            for (var i = 0; i < codes.Length; i++)
            {
                var code = (int)codes[i];
                state = state ? code >= down : code > up;
                bits[i] = state ? (ushort)1 : (ushort)0;
            }
            return bits;
        }
    }

    /// <summary>The samples without gaps for that long. rate: 1k .. 500k samples a second, 100k when not given.</summary>
    public override Capture Record(double seconds, double? rate = null)
    {
        Connect();
        var joined = Streaming;
        var chosen = joined ? Subscription.samples : RateFor(rate ?? 100_000);
        var hz = StreamHz[(int)chosen];
        if (seconds <= 0 || seconds * hz > LongestRecord)
            throw new ScopeException($"{Units.Si(seconds, "s")} at {Units.Si(hz, "Hz")} is too much to keep",
                joined ? "a shorter record, or the recorder: ts" : "a shorter record or a lower rate=, or the recorder: ts");
        var wanted = (ulong)Math.Ceiling(seconds * hz);

        var packs = new List<(object Pack, ulong First)>();
        var stream = new Translation(this, chosen);
        lock (gate)
            sink = (pack, header) => packs.AddRange(stream.Take(pack, header));
        var cut = false;                                          // another viewer changed or ended the stream
        try
        {
            // a rate starts the stream anew; asked again for the running one, the instrument only tells its scale
            Subscribe(new() { samples = chosen });
            if (!Streaming)
                throw new ScopeException("the instrument did not start the stream", "it is busy: close its menu, then repeat");
            var patience = Math.Max(3000, 3000.0 * 1024 / hz); // a pack comes when it is full
            ulong last = ulong.MaxValue;
            while (!Wait(() => stream.Reached >= wanted || stream.Changed || !Streaming, patience))
            {
                if (stream.Reached == last)
                    throw new ScopeException("the stream stopped coming", "the Run key of the instrument ends a stream; see s");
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
        var use = Logic.inputs;
        c.Mode = "stream" + (use == Packs.Inputs.Logic ? " logic" : use == Packs.Inputs.Mixed ? " logic=on" : "") +
                 (joined ? " ( the stream that already ran )" : "") + (cut ? " ( another viewer changed or ended it: cut there )" : "");
        return Keep(c);
    }

    public override void Feed(Action<object, ulong> take, Action<string> ended)
    {
        Connect();
        if (Streaming)
        {
            var stream = new Translation(this, Subscription.samples);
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
            Subscribe(new() { samples = Subscription.samples }); // the instrument tells its scale anew
            return;
        }
        lock (gate)
            framed = frame => take(ToCapture(frame).Raw!, 0);
        if (!Subscription.frames)
            Subscribe(new() { frames = true });
    }
}
