// The stream of the 1013D: samples without gaps, as many as the link carries ( about 500 KB a second ), into the packs of
// the common format. There is one stream for the instrument, and it is told once, when it starts: a viewer that joins
// later can not read it.

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.FNIRSI1013D_;
using L = org.unirail.AdHocScope.FNIRSI1013DLink;
using On = org.unirail.AdHocScope.FNIRSI1013DLink.Actor0.Start.OnReceiveD;

namespace AdHocScope;

public sealed partial class F1013d
{
    const long LongestRecord = 20_000_000;                        // samples kept in the memory of the computer
    const int CorrectedSteps = 128;                               // of a code: what a corrected sample of the Raw8 format keeps
    const int Flat = 10, Hysteresis = 2;                          // codes, of a logic line the computer cuts

    D.StreamInfo? streamInfo;                                     // of the stream that runs, when its start was heard
    long dataAt = -1_000_000;                                     // when a piece of a stream came last
    Action<object>? sink;                                         // where the packs of the stream go; on the thread of the link, under gate

    static void RegisterStream()
    {
        On.FNIRSI1013D_StreamInfo.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            o.streamInfo = p;
            o.dataAt = Environment.TickCount64;
            if (p.scaling1 is { } one) o.scaling[0] = one;
            if (p.scaling2 is { } two) o.scaling[1] = two;
            o.sink?.Invoke(p);
        });
        On.FNIRSI1013D_StreamData.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            o.dataAt = Environment.TickCount64;
            o.sink?.Invoke(p);
        });
        On.FNIRSI1013D_StreamEnd.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            o.streamInfo = null;
            o.dataAt = -1_000_000;
            o.sink?.Invoke(p);
        });
    }

    /// <summary>A stream runs: of this program or of another viewer.</summary>
    public override bool Streaming => streamInfo != null || Environment.TickCount64 - dataAt < 1000;

    /// <summary>Ends the stream, for every viewer.</summary>
    public void StopStream()
    {
        Stop();
        lock (gate)
            (streamInfo, dataAt) = (null, -1_000_000);
    }

    /// <summary>The stream of the inputs that are on, at that rate; null: as the instrument is set, as far as the link carries it.</summary>
    D.StreamStart StreamOf(double? rate, uint milliseconds)
    {
        bool one = channels[0].on, two = channels[1].on;
        var inputs = (one ? 1 : 0) + (two ? 1 : 0);
        if (inputs == 0)
            throw new ScopeException("both inputs are off", "se mode=one|ch2|both");

        var filter = Horizontal.filter;
        var peak = filter == D.Filter.Peak;
        var carried = (double)LinkBytes / inputs / (peak ? 2 : 1);
        if (rate > carried * 1.01) // faster than the port: most of it would be lost
            throw new ScopeException($"rate={Units.Si(rate.Value, "Hz")} does not fit the link", $"a stream of these inputs goes up to {Units.Si(carried, "Hz")}; faster, take a capture: c");
        var hz = Math.Clamp(rate ?? Math.Min(Rate, carried), Clock / (MaxDivider + 1), Clock);
        var interval = (uint)Math.Max(1, Math.Round(Clock / hz));
        if (Filtered(filter) && interval > 1 && interval % 2 != 0)
            interval++;
        // the filtered signal goes as 16 bits where the link carries them, else as its high byte
        var format = !Filtered(filter) || interval == 1 ? D.StreamFormat.Raw8 :
                     peak ? D.StreamFormat.Peak :
                     Clock / interval * inputs * 2 <= LinkBytes ? D.StreamFormat.Wide16 : D.StreamFormat.High8;
        return new D.StreamStart
        {
            ch1 = one, ch2 = two, format = format, divider = Math.Min(interval - 1, MaxDivider), duration_ms = milliseconds,
        };
    }

    /// <summary>The packs of the instrument as those of the common format, at their places.</summary>
    sealed class Translation(F1013d of, bool joins = false)
    {
        ulong origin; // the number of the first word: of a stream joined while it runs, of the first piece heard
        D.StreamInfo? info;
        D.StreamFormat format;
        int perWord, step, width;                                 // samples of a word; bytes of it ( bits, where info.bits ); of one channel
        bool bits, peak;
        readonly List<int> present = [], analog = [], lines = []; // the channels: in the stream, as volts, as logic lines
        readonly (bool High, double Middle)[] cut = new (bool, double)[2]; // of a line the computer cuts

        public bool Ended { get; private set; }                   // the stream stopped, or another one began
        public ulong Words { get; private set; }                  // from the first one, the lost ones included
        public ulong Samples => Words * (ulong)perWord;           // of each channel
        public double Rate { get; private set; }

        /// <summary>What comes of a pack of the instrument, added to `into`. Nothing before the start of a stream.</summary>
        public void Take(object pack, List<(object Pack, ulong First)> into)
        {
            if (Ended)
                return;
            switch (pack)
            {
                case D.StreamInfo told:
                    if (info == null)
                        into.Add((Start(told), 0));
                    else if (!told.Equals(info)) // the same one is told again for a state asked
                        Ended = true;
                    break;
                case D.StreamData data when info != null:
                    Data(data, into);
                    break;
                case D.StreamEnd end when info != null:
                    if (end.words > origin + Words)
                        Lose(end.words - origin - Words, into);
                    Ended = true;
                    break;
            }
        }

        void Lose(ulong words, List<(object Pack, ulong First)> into)
        {
            into.Add((new Packs.Lost((uint)Math.Min(words * (ulong)perWord, uint.MaxValue)), Samples));
            Words += words;
        }

        Packs.StreamStart Start(D.StreamInfo told)
        {
            info = told;
            format = told.format;
            bits = told.bits;
            peak = format == D.StreamFormat.Peak;
            perWord = format == D.StreamFormat.Raw8 ? 2 : 1;
            width = format == D.StreamFormat.High8 ? 1 : 2;
            var interval = Math.Max(1u, (told.word_interval == 0 ? (uint)perWord : told.word_interval) / (uint)perWord);
            Rate = Clock / interval * (peak ? 2 : 1);

            var mask = 0u;
            for (var c = 0; c < 2; c++)
            {
                if ((c == 0 ? told.scaling1 : told.scaling2) == null)
                    continue;
                present.Add(c);
                if (bits || of.channels[c].mode != D.InputMode.Analog)
                {
                    lines.Add(c);
                    mask |= 1u << c;
                }
                else
                    analog.Add(c);
            }
            step = width * present.Count;

            var start = new Packs.StreamStart
            {
                tick_hz = (uint)Clock, period = interval,
                format = format is D.StreamFormat.Raw8 or D.StreamFormat.Wide16 ? Packs.SampleFormat.U16 : Packs.SampleFormat.U8,
                divisor = format == D.StreamFormat.Raw8 ? CorrectedSteps : 1u,
                lines = mask, width = (byte)lines.Count,
            };
            var per = peak ? 2 : 1;
            var slots = start.slots_new(analog.Count * per)!;
            slots.Clear();
            foreach (var c in analog)
            {
                var scale = Scaled(c);
                double g = 1, b = 0; // of a code of the stream: corrected ones of Raw8, the instrument's own otherwise
                if (format != D.StreamFormat.Raw8)
                {
                    (g, b) = (scale.even.gain / 16777216.0, scale.even.offset / 65536.0);
                    if (format == D.StreamFormat.High8)
                    {
                        b += 128 * g; // the middle of what the low byte could have been
                        g *= 256;
                    }
                }
                var zero = (scale.zero_q8 / 256.0 - b) / g;
                if (scale.invert)
                    zero = Top - zero;
                for (var e = 0; e < per; e++)
                    slots.Add(new Packs.Slot
                    {
                        channel = (byte)c, kind = !peak ? Packs.SlotKind.Value : e == 0 ? Packs.SlotKind.Min : Packs.SlotKind.Max,
                        nv_per_code = (uint)Math.Round(g * scale.uv_per_code_q8 / 256e6 * 1e9), zero_q8 = (int)Math.Round(zero * 256),
                        probe_tenths = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI1013D.PROBE_TENTHS[(int)scale.probe],
                    });
            }
            return start;
        }

        D.Scaling Scaled(int channel) => (channel == 0 ? info!.scaling1 : info!.scaling2)!;

        // the full scale of a code of the stream
        int Top => format == D.StreamFormat.Wide16 ? 65535 : 255;

        void Data(D.StreamData data, List<(object Pack, ulong First)> into)
        {
            if (data._data is not { } list || step == 0)
                return;
            var raw = CollectionsMarshal.AsSpan(list);
            var words = bits ? raw.Length * 8 / step : raw.Length / step;
            if (bits && data.words_hasValue)
                words = Math.Min(data.words, words);

            if (joins)
                (origin, joins) = (data.word, false);
            var gone = (uint)(data.word - (uint)(origin + Words)); // the number of the first word is 32 bits of the count
            if (gone != 0 && gone < int.MaxValue)
                Lose(gone, into);
            var first = Samples;
            Words += (ulong)words;
            var n = words * perWord;
            if (n == 0)
                return;

            var states = lines.Count > 0 ? new ushort[n] : null;
            var per = peak ? 2 : 1;
            var bytes = format is D.StreamFormat.Raw8 or D.StreamFormat.Wide16 ? 2 : 1; // of a code that goes out
            var stride = analog.Count * per * bytes;                                     // of an instant
            var codes = new List<byte>(n * stride);
            CollectionsMarshal.SetCount(codes, n * stride);
            var to = CollectionsMarshal.AsSpan(codes);

            for (var k = 0; k < present.Count; k++)
            {
                var c = present[k];
                var at = k * width; // of this channel in a word
                if (bits) // the bytes of a word are bits one after another
                {
                    for (var w = 0; w < words; w++)
                        for (var j = 0; j < perWord; j++)
                        {
                            var bit = w * step + at + j;
                            states![w * perWord + j] |= (ushort)((raw[bit >> 3] >> (bit & 7) & 1) << c);
                        }
                    continue;
                }
                var place = analog.IndexOf(c);
                if (place < 0)
                    Cut(c, raw, at, words, states!);
                else
                    Codes(Scaled(c), raw, at, words, to, place * per * bytes, stride);
            }

            // a pack of the format is shorter than a piece of the instrument: cut at whole instants
            var most = Math.Min(analog.Count > 0 ? Packs.@const.MAX_STREAM_BYTES / stride : n,
                lines.Count > 0 ? Packs.@const.MAX_STREAM_BYTES * 8 / lines.Count : n);
            for (var i = 0; i < n; i += most)
            {
                var part = Math.Min(most, n - i);
                if (analog.Count > 0)
                    into.Add((new Packs.StreamData { _codes = codes.GetRange(i * stride, part * stride) }, first + (ulong)i));
                if (states != null)
                    into.Add((new Packs.LinesData { _bits = Format.PackLines(states.AsSpan(i, part), lines, lines.Count) }, first + (ulong)i));
            }
        }

        // the codes of one channel, from byte `at` of every word, into place `out` of every instant
        void Codes(D.Scaling scale, ReadOnlySpan<byte> raw, int at, int words, Span<byte> to, int place, int stride)
        {
            var invert = scale.invert;
            switch (format)
            {
                case D.StreamFormat.Raw8: // two samples a word, the even core first; corrected, 128 steps to a code
                    double g0 = scale.even.gain / 16777216.0, b0 = scale.even.offset / 65536.0;
                    double g1 = scale.odd.gain / 16777216.0, b1 = scale.odd.offset / 65536.0;
                    for (int w = 0, i = at, o = place; w < words; w++, i += step, o += 2 * stride)
                    {
                        double x = raw[i] * g0 + b0, y = raw[i + 1] * g1 + b1;
                        if (invert)
                            (x, y) = (255 - x, 255 - y);
                        var e = (int)Math.Clamp(Math.Round(x * CorrectedSteps), 0, 65535);
                        var f = (int)Math.Clamp(Math.Round(y * CorrectedSteps), 0, 65535);
                        (to[o], to[o + 1]) = ((byte)e, (byte)(e >> 8));
                        (to[o + stride], to[o + stride + 1]) = ((byte)f, (byte)(f >> 8));
                    }
                    break;
                case D.StreamFormat.High8:
                    for (int w = 0, i = at, o = place; w < words; w++, i += step, o += stride)
                        to[o] = invert ? (byte)(255 - raw[i]) : raw[i];
                    break;
                case D.StreamFormat.Wide16:
                    for (int w = 0, i = at, o = place; w < words; w++, i += step, o += stride)
                    {
                        var v = raw[i] | raw[i + 1] << 8;
                        if (invert)
                            v = 65535 - v;
                        (to[o], to[o + 1]) = ((byte)v, (byte)(v >> 8));
                    }
                    break;
                default: // the lowest and the highest reading of an interval
                    for (int w = 0, i = at, o = place; w < words; w++, i += step, o += stride)
                    {
                        byte lo = raw[i], hi = raw[i + 1];
                        if (invert)
                            (lo, hi) = ((byte)(255 - lo), (byte)(255 - hi));
                        (to[o], to[o + 1]) = lo < hi ? (lo, hi) : (hi, lo);
                    }
                    break;
            }
        }

        // the stream carries the readings of a line beside an analog input: the computer cuts them, as the instrument does
        void Cut(int c, ReadOnlySpan<byte> raw, int at, int words, ushort[] states)
        {
            var scale = Scaled(c);
            double g0 = scale.even.gain / 16777216.0, b0 = scale.even.offset / 65536.0;
            double g1 = scale.odd.gain / 16777216.0, b1 = scale.odd.offset / 65536.0;
            var v = new double[words * perWord]; // ADC codes, corrected
            for (int w = 0, i = at; w < words; w++, i += step)
                switch (format)
                {
                    case D.StreamFormat.Raw8:
                        (v[2 * w], v[2 * w + 1]) = (raw[i] * g0 + b0, raw[i + 1] * g1 + b1);
                        break;
                    case D.StreamFormat.High8:
                        v[w] = (raw[i] * 256 + 128) * g0 + b0;
                        break;
                    case D.StreamFormat.Wide16:
                        v[w] = (raw[i] | raw[i + 1] << 8) * g0 + b0;
                        break;
                    default:
                        v[w] = (raw[i] + raw[i + 1]) * 0.5 * g0 + b0;
                        break;
                }

            var (high, middle) = cut[c];
            if (of.thresholds[c] is { } known)
                middle = known;
            else
            {
                var (min, max) = (v[0], v[0]);
                foreach (var x in v)
                    (min, max) = (Math.Min(min, x), Math.Max(max, x));
                if (max - min >= Flat)
                    middle = (min + max) / 2;
                else if (middle == 0)
                    middle = RawOfVolts(scale, 1.65);
            }
            double up = middle + Hysteresis, down = middle - Hysteresis;
            for (var i = 0; i < v.Length; i++)
            {
                high = high ? v[i] >= down : v[i] > up;
                if (high)
                    states[i] |= (ushort)(1 << c);
            }
            cut[c] = (high, middle);
        }
    }

    /// <summary>
    /// The samples of the inputs that are on, without gaps for that long. About 500 KB a second go without loss; what
    /// the link does not carry is counted in Capture.Lost. rate: the present one, as far as the link carries it, when not given.
    /// </summary>
    public override Capture Record(double seconds, double? rate = null)
    {
        Connect();
        if (seconds is not (>= 0.001 and <= 3600))
            throw new ScopeException($"bad seconds={seconds}", "0.001 .. 3600");
        if (Streaming)
            throw new ScopeException("a stream already runs ( another viewer or the recorder ): it can not be joined", "sm off ends it for all; or read the recording: tt");
        var start = StreamOf(rate, (uint)Math.Round(seconds * 1000));
        var hz = Clock / (start.divider + 1);
        if (seconds * hz > LongestRecord)
            throw new ScopeException($"{Units.Si(seconds, "s")} at {Units.Si(hz, "Hz")} is too much to keep", "a shorter record or a lower rate=, or the recorder: ts");
        Halt();

        var packs = new List<(object Pack, ulong First)>();
        var stream = new Translation(this);
        lock (gate)
            sink = pack => stream.Take(pack, packs);
        try
        {
            Ask(D.StreamInfo.__id_, c => L.Actor0.Start.send(start, c), "record");
            var until = Environment.TickCount64 + (long)(seconds * 1000) + 15_000;
            for (var got = 0UL; !Wait(() => stream.Ended, 3000);)
            {
                ulong now;
                lock (gate)
                    now = stream.Words;
                if (now == got && seconds > 3 || Environment.TickCount64 > until)
                {
                    Stop();
                    if (!Wait(() => stream.Ended, 3000))
                        throw new ScopeException("the stream did not end", "lower rate=");
                    break;
                }
                got = now;
            }
        }
        finally
        {
            lock (gate)
                sink = null;
            if (streamInfo != null && broken == null)
                StopStream();
        }

        if (!packs.Exists(p => p.Pack is Packs.StreamData or Packs.LinesData))
            throw new ScopeException("no samples came", "record longer, or raise rate=");
        var file = new MemoryStream();
        var writer = new DataWriter(file).Put(Signature).Put(Passport);
        foreach (var (pack, first) in packs)
            writer.Put(pack, first);
        file.Position = 0;
        var c = CommonFile.Parse(file).ToCapture();
        c.Raw = packs;
        // the ends of the converter, not of the format of the numbers
        for (var i = 0; i < c.Channels.Count; i++)
            if (scaling[c.Channels[i].Name == "ch2" ? 1 : 0] is { } s)
            {
                var (low, high) = Window(s);
                c.Channels[i] = c.Channels[i] with { Low = low, High = high };
            }
        var filter = Horizontal.filter;
        c.Mode = "stream" + (c.Logic == null ? "" : c.Channels.Count == 0 ? " logic" : " logic=on") + (Filtered(filter) ? " filter=" + Filters[(int)filter] : "");
        return Keep(c);
    }

    /// <summary>For the recorder: the captures, and a stream that runs or starts while it records.</summary>
    public override void Feed(Action<object, ulong> take, Action<string> ended)
    {
        Connect();
        var runs = Streaming;
        var stream = new Translation(this, runs);
        var packs = new List<(object Pack, ulong First)>();
        var over = false;
        bool? streamed = null; // a recording is of a stream, or of captures: of what came first
        lock (gate)
        {
            sink = pack =>
            {
                if (streamed == false)
                    return;
                packs.Clear();
                stream.Take(pack, packs);
                foreach (var (item, first) in packs)
                {
                    streamed = true;
                    take(item, first);
                }
                if (streamed == true && stream.Ended && !over)
                {
                    over = true;
                    ended("the stream ended or was restarted: the recording ends there");
                }
            };
            framed = (f, number) =>
            {
                if (streamed == true)
                    return;
                streamed = false;
                take(ToCapture(f, number).Raw!, 0);
            };
        }
        if (runs)
            Send(c => L.Actor0.Start.send_GetState(c)); // the form of the stream that runs is told again
        if (!(Subscription.frames_hasValue && Subscription.frames))
            Subscribe(new D.Subscription { frames = true });
    }
}
