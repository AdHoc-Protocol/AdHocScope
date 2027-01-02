// A recording - a data file, however long - indexed so that any window of it is looked at at once. The web page asks for
// windows of it ( /b, Do.cs ) and only draws them: reading the file and counting over it is done here.
// The index keeps, for every Block instants, where their packs are in the file and what each series amounts to; a window
// of many instants is drawn from that, a short one is read from the file again. It is built by reading the file once.
// A series is an analog input or a digital line: input n is series n, the line n is series Lines0 + n.

using System.Numerics;
using AdHocScope;
using DataFile = org.unirail.AdHocScope.DataFile;
using Packs = org.unirail.AdHocScope.Viewer;

namespace org.unirail.AdHocScope.DataFile
{
    public partial class Connection
    {
        internal global::AdHocScope.Files.RecordIndex.Parser? Indexing; // whom the packs of an indexed file are told to
    }
}

namespace AdHocScope.Files
{
    internal sealed class RecordIndex
    {
        public const int Lines0 = 16; // the first series of the digital lines
        const int Block = 4096;       // instants of one block of the index, about
        const int Piece = 1 << 22;    // the most of the file read in one piece
        const double Break = 0.5;     // a time mark ahead of the samples by more than this is a break in the recording

        /// <summary>Instants of one pack: by instant, the volts of the inputs of Inputs; the states of the port.</summary>
        internal sealed class Instants
        {
            public int Count, Inputs, Lines;
            public float[] Volts = [];
            public ushort[] States = [];
            public double Rate; // of the arrays, instants a second
            public Capture? Whole; // the capture they are, when they are one

            /// <summary>Without the first `skip` instants.</summary>
            public Instants From(int skip)
            {
                var k = Count > 0 ? Volts.Length / Count : 0;
                return skip <= 0 ? this : new Instants
                {
                    Count = Count - skip, Inputs = Inputs, Lines = Lines, Rate = Rate, Whole = Whole,
                    Volts = Volts[(skip * k)..], States = States.Length > 0 ? States[skip..] : States,
                };
            }
        }

        sealed class Span
        {
            public long From, To;
            public double T0, Rate;
            public int Count, InputMask, LineMask;
            public int Skip;                    // instants at the start of its pack that the block before has
            public (long From, long To) Scale;
            public float[] Min = [], Max = [];  // by input of the block
            public double[] Sum = [], Sq = [];
            public ushort And = 0xFFFF, Or;
            public long[] High = [];            // by line of the block: instants it was high
        }

        readonly string path;
        readonly List<Span> blocks = [];
        readonly List<(double Time, long Count)> losses = [];
        public double Seconds;
        public double StartMs;

        // while the file is read
        readonly List<(long From, long To)> signatures = [], passports = [];
        long end;
        double rate, marked;
        bool open;
        (long From, long To) scale;
        Capture? screen;             // the last capture that added instants
        double screenMark, screenEnd; // the time mark of the last capture of its run, and where the run ends on the clock

        RecordIndex(string path) => this.path = path;

        // ------------------------------------------------------------------------------------------- reading the packs

        /// <summary>The packs of one parsing: what they hold is told to Sink, with the place each pack ends at.</summary>
        internal sealed class Parser
        {
            public required Action<Instants, bool, long> Data; // the instants, a whole capture, where the pack ends
            public Action<int, long> Head = (_, _) => { };     // 0 - Passport, 2 - Signature
            public Action<double, long> Scale = (_, _) => { };
            public Action<long, long> Lost = (_, _) => { };
            public Action<ulong, long> Mark = (_, _) => { };

            readonly DataFile.Connection link = new();
            Packs.StreamStart? start;
            public long Base; // of the piece being read

            public Parser()
            {
                link.Indexing = this;
                link.External(new Offline());
            }

            public void Write(byte[] bytes, int count) => link.receiver.Write(bytes, 0, count);

            internal void Signature(long at) => Head(2, Base + at);
            internal void Passport(long at) => Head(0, Base + at);
            internal void Mark_(ulong ms, long at) => Mark(ms, Base + at);
            internal void Lost_(long count, long at) => Lost(count, Base + at);

            internal void Start(Packs.StreamStart pack, long at)
            {
                start = pack;
                Scale(pack.period > 0 ? (double)pack.tick_hz / pack.period : 0, Base + at);
            }

            internal void Stream(object pack, long at)
            {
                var instants = new Instants();
                if (start != null)
                    try
                    {
                        instants = Of(CommonFile.Segment(start, pack), pack is Packs.LinesData);
                    }
                    catch (ScopeException) { } // a part with nothing in it
                Data(instants, false, Base + at);
            }

            internal void Capture(Packs.Capture pack, long at)
            {
                var instants = new Instants();
                try
                {
                    instants = Of(CommonFile.Of(pack), false);
                }
                catch (ScopeException) { } // an empty capture
                Data(instants, true, Base + at);
            }

            static Instants Of(Capture c, bool linesAlone)
            {
                var channels = linesAlone ? [] : c.Channels.Select(channel => (Channel: channel, Number: int.Parse(channel.Name.AsSpan(2)) - 1))
                    .OrderBy(x => x.Number).ToArray();
                var count = channels.Length > 0 ? channels[0].Channel.Volts.Length : c.Logic?.Length ?? 0;
                var volts = new float[count * channels.Length];
                var inputs = 0;
                for (var e = 0; e < channels.Length; e++)
                {
                    inputs |= 1 << channels[e].Number;
                    var from = channels[e].Channel.Volts;
                    for (var i = 0; i < count; i++)
                        volts[i * channels.Length + e] = from[i];
                }
                return new Instants
                {
                    Count = count, Inputs = inputs, Volts = volts, Rate = c.Rate,
                    States = c.Logic ?? [], Lines = c.Logic != null ? (1 << Math.Min(c.LogicLines, 16)) - 1 : 0, Whole = c,
                };
            }
        }

        static RecordIndex()
        {
            CommonFile.Quiet();
            DataFile.Actor0.Start.OnReceiveD.Signature.handlers += (_, c, _) => c.Indexing?.Signature(c.receiver.byte_);
            DataFile.Actor0.Start.OnReceiveD.Passport.handlers += (_, c, _) => c.Indexing?.Passport(c.receiver.byte_);
            DataFile.Actor0.Start.OnReceiveD.TimeMark.handlers += (p, c, _) => c.Indexing?.Mark_(p.unix_ms, c.receiver.byte_);
            DataFile.Actor0.Start.OnReceiveD.StreamStart.handlers += (p, c, _) => c.Indexing?.Start(p, c.receiver.byte_);
            DataFile.Actor0.Start.OnReceiveD.StreamData.handlers += (p, _, c, _) => c.Indexing?.Stream(p, c.receiver.byte_);
            DataFile.Actor0.Start.OnReceiveD.LinesData.handlers += (p, _, c, _) => c.Indexing?.Stream(p, c.receiver.byte_);
            DataFile.Actor0.Start.OnReceiveD.Lost.handlers += (p, _, c, _) => c.Indexing?.Lost_(p.count, c.receiver.byte_);
            DataFile.Actor0.Start.OnReceiveD.Capture.handlers += (p, c, _) => c.Indexing?.Capture(p, c.receiver.byte_);
        }

        // ------------------------------------------------------------------------------------------- building

        static readonly Dictionary<string, (long Length, DateTime Written, DateTime Created, RecordIndex Index)> kept = [];

        /// <summary>The index of a data file, built when it is first asked for and anew when the file has changed. A
        /// recording that is being written only grows: it is read on from where the index stopped.</summary>
        public static RecordIndex Of(string path, bool grows)
        {
            var file = new FileInfo(path);
            lock (kept)
            {
                if (kept.TryGetValue(file.FullName, out var had) && had.Created == file.CreationTimeUtc)
                {
                    if (had.Length == file.Length && had.Written == file.LastWriteTimeUtc)
                        return had.Index;
                    if (grows && file.Length > had.Length)
                    {
                        had.Index.Continue();
                        kept[file.FullName] = (file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc, had.Index);
                        return had.Index;
                    }
                }
                var index = new RecordIndex(file.FullName);
                index.Continue();
                if (kept.Count >= 8) // not many are looked at at a time
                    kept.Clear();
                kept[file.FullName] = (file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc, index);
                return index;
            }
        }

        FileStream Read() => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);

        (long, long) Pack(long at)
        {
            var from = end;
            end = at;
            return (from, at);
        }

        Parser NewReading()
        {
            var parser = new Parser
            {
                Data = (d, capture, at) =>
                {
                    var (from, to) = Pack(at);
                    if (capture)
                    {
                        open = false;
                        if (d.Rate <= 0 || d.Count == 0) return;
                        // as History.OnClock: a screen that overlaps the one before adds only what is new in it
                        var c = d.Whole!;
                        var skip = 0;
                        if (screen != null && marked > screenMark && marked < screenEnd - History.Jitter && History.Alike(screen, c))
                        {
                            screenMark = marked;
                            skip = History.Covered(screen, c, (screenEnd - marked) * c.Rate);
                            if (skip >= d.Count) return; // nothing new in it
                            screenEnd += (d.Count - skip) / d.Rate;
                        }
                        else
                        {
                            if (marked > Seconds) Seconds = marked; // a capture stands where it was taken
                            (screenMark, screenEnd) = (marked, Seconds + d.Count / d.Rate);
                        }
                        screen = c;
                        d = d.From(skip);
                        Add(from, Seconds, d.Rate, d, default);
                        blocks[^1].Skip = skip;
                        Take(d, to);
                        Seconds += d.Count / d.Rate;
                        return;
                    }
                    screen = null;
                    if (rate <= 0 || d.Count == 0) return;
                    var each = d.Rate; // with peak detection the arrays hold two values an instant
                    var last = blocks.Count > 0 ? blocks[^1] : null;
                    if (!open || last!.Count >= Block || last.InputMask != d.Inputs || last.LineMask != d.Lines)
                    {
                        Add(from, Seconds, each, d, scale);
                        open = true;
                    }
                    Take(d, to);
                    Seconds += d.Count / each;
                },
            };
            parser.Head = (kind, at) =>
            {
                (kind == 0 ? passports : signatures).Add(Pack(at));
                if (kind == 0) open = false;
            };
            parser.Scale = (of, at) =>
            {
                scale = Pack(at);
                rate = of;
                open = false;
            };
            parser.Lost = (count, at) =>
            {
                Pack(at);
                if (rate <= 0) return;
                losses.Add((Seconds, count));
                Seconds += count / rate;
                open = false;
            };
            parser.Mark = (ms, at) =>
            {
                Pack(at);
                if (StartMs == 0) StartMs = ms - Seconds * 1000;
                marked = (ms - StartMs) / 1000.0;
                if (marked > Seconds + Break) // never back
                {
                    Seconds = marked;
                    open = false;
                }
            };

            return parser;
        }

        Parser? reading; // of the whole file: it keeps what a pack cut at the end of one reading has said

        /// <summary>Reads what the file has beyond what is indexed.</summary>
        void Continue()
        {
            lock (blocks)
            {
                reading ??= NewReading();
                var buffer = new byte[1 << 20];
                using var file = Read();
                file.Position = reading.Base;
                try
                {
                    for (int n; (n = file.Read(buffer)) > 0; reading.Base += n)
                        reading.Write(buffer, n);
                }
                catch (Exception e) when (e is not (IOException or OutOfMemoryException))
                {
                    if (blocks.Count == 0)
                        throw new ScopeException("this is not a data file of the common format");
                }
                if (signatures.Count == 0)
                    throw new ScopeException("this is not a data file of the common format");
            }
        }

        static int CountOf(int mask) => BitOperations.PopCount((uint)mask);
        static int[] BitsOf(int mask) => [.. Enumerable.Range(0, 32).Where(n => (mask >> n & 1) != 0)];

        void Add(long from, double t0, double of, Instants d, (long, long) stands)
        {
            var inputs = CountOf(d.Inputs);
            var span = new Span
            {
                From = from, To = from, T0 = t0, Rate = of, InputMask = d.Inputs, LineMask = d.Lines, Scale = stands,
                Min = new float[inputs], Max = new float[inputs], Sum = new double[inputs], Sq = new double[inputs], High = new long[CountOf(d.Lines)],
            };
            Array.Fill(span.Min, float.PositiveInfinity);
            Array.Fill(span.Max, float.NegativeInfinity);
            blocks.Add(span);
        }

        void Take(Instants d, long to)
        {
            var b = blocks[^1];
            var k = CountOf(d.Inputs);
            var n = d.Count;
            for (var e = 0; e < k; e++)
            {
                float low = b.Min[e], high = b.Max[e];
                double sum = 0, sq = 0;
                for (int i = 0, j = e; i < n; i++, j += k)
                {
                    var v = d.Volts[j];
                    if (v < low) low = v;
                    if (v > high) high = v;
                    sum += v;
                    sq += (double)v * v;
                }
                (b.Min[e], b.Max[e]) = (low, high);
                b.Sum[e] += sum;
                b.Sq[e] += sq;
            }
            if (d.Lines != 0)
            {
                var pins = BitsOf(d.Lines);
                for (var i = 0; i < n;)
                {
                    var state = (ushort)(d.States[i] & d.Lines); // a digital signal stands for long: a run at once
                    var from = i;
                    while (++i < n && (d.States[i] & d.Lines) == state) { }
                    b.And &= state;
                    b.Or |= state;
                    for (var l = 0; l < pins.Length; l++)
                        if ((state >> pins[l] & 1) != 0)
                            b.High[l] += i - from;
                }
            }
            b.To = to;
            b.Count += n;
        }

        // ------------------------------------------------------------------------------------------- windows

        public (double From, double To) Window(double from, double to)
        {
            if (!(to > from)) return (0, Seconds);
            from = Math.Min(Math.Max(from, 0), Seconds);
            return (from, Math.Min(Math.Max(to, from), Seconds));
        }

        /// <summary>The blocks [first, last) with samples of the window.</summary>
        (int First, int Last) Spanned(double from, double to)
        {
            int lo = 0, hi = blocks.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) >> 1;
                if (blocks[mid].T0 + blocks[mid].Count / blocks[mid].Rate <= from) lo = mid + 1;
                else hi = mid;
            }
            var last = lo;
            while (last < blocks.Count && blocks[last].T0 < to) last++;
            return (lo, last);
        }

        /// <summary>Reads the instants of blocks [first, last) from the file again, each with the packs it needs.</summary>
        void Raw(FileStream file, int first, int last, Action<int, Instants, int> each)
        {
            var block = 0;
            var done = 0;
            var parser = new Parser
            {
                Data = (d, _, _) =>
                {
                    d = d.From(blocks[block].Skip);
                    each(block, d, done);
                    done += d.Count;
                },
            };
            byte[] Bytes(long from, long to)
            {
                var bytes = new byte[to - from];
                file.Position = from;
                file.ReadExactly(bytes);
                return bytes;
            }
            if (passports.Count > 0)
                parser.Write(Bytes(passports[^1].From, passports[^1].To), (int)(passports[^1].To - passports[^1].From));
            var scaled = (-1L, -1L);
            for (var i = first; i < last; i++)
            {
                var b = blocks[i];
                if (b.Scale != scaled)
                {
                    scaled = b.Scale;
                    if (scaled.Item2 > scaled.Item1)
                        parser.Write(Bytes(scaled.Item1, scaled.Item2), (int)(scaled.Item2 - scaled.Item1));
                }
                block = i;
                done = 0;
                var piece = Bytes(b.From, b.To);
                parser.Write(piece, piece.Length);
            }
        }

        /// <summary>Where each series of a block stands among `series`.</summary>
        static (int[] Inputs, int[] Lines, int[] Pins) Places(Span b, List<int> series) =>
            ([.. BitsOf(b.InputMask).Select(n => series.IndexOf(n))], [.. BitsOf(b.LineMask).Select(n => series.IndexOf(Lines0 + n))], BitsOf(b.LineMask));

        /// <summary>A window as lines of at most two points a column: its samples, or the lowest and the highest of each
        /// column, and what they amount to. The bytes are those the page reads ( viewer/core/compute.ts ), little endian:
        /// f64 from, to, seconds of the recording, unix ms of its start, instants, instants lost, rate ( 0 - several ),
        /// bytes of the file; u32 inputs, lines, points n, series s; f64 time[n]; f32 value[s*n], series after series
        /// ( NaN - nothing there ); f32 min[s], max[s], mean[s], rms[s].</summary>
        public byte[] View(double from, double to, int columns)
        {
            lock (blocks)
                return Seen(from, to, columns);
        }

        byte[] Seen(double from, double to, int columns)
        {
            columns = Math.Clamp(columns, 16, 8192);
            (from, to) = Window(from, to);
            var (first, last) = Spanned(from, to);
            int inputs = 0, lines = 0;
            for (var i = first; i < last; i++)
            {
                inputs |= blocks[i].InputMask;
                lines |= blocks[i].LineMask;
            }
            List<int> series = [.. BitsOf(inputs), .. BitsOf(lines).Select(n => Lines0 + n)];
            var s = series.Count;
            var cells = s * columns;
            double[] min = new double[cells], max = new double[cells], sum = new double[cells], sq = new double[cells], count = new double[cells];
            Array.Fill(min, double.PositiveInfinity);
            Array.Fill(max, double.NegativeInfinity);
            var instants = new double[columns];
            var lost = new double[columns];
            var width = (to - from) / columns;
            using var file = Read();

            void Put(int cell, double lo, double hi, double total, double squares, double n)
            {
                if (lo < min[cell]) min[cell] = lo;
                if (hi > max[cell]) max[cell] = hi;
                sum[cell] += total;
                sq[cell] += squares;
                count[cell] += n;
            }

            var of = -1;
            (int[] Inputs, int[] Lines, int[] Pins) places = default;
            void Sample(int i, Instants d, int done)
            {
                if (i != of) places = Places(blocks[of = i], series);
                var b = blocks[i];
                var dt = 1 / b.Rate;
                var k = places.Inputs.Length;
                for (var m = 0; m < d.Count; m++)
                {
                    var t = b.T0 + (done + m) * dt;
                    if (t < from || t >= to) continue;
                    var column = Math.Min(columns - 1, (int)((t - from) / width));
                    instants[column]++;
                    for (var e = 0; e < k; e++)
                    {
                        double v = d.Volts[m * k + e];
                        Put(places.Inputs[e] * columns + column, v, v, v, v * v, 1);
                    }
                    for (var l = 0; l < places.Lines.Length; l++)
                    {
                        double v = d.States[m] >> places.Pins[l] & 1;
                        Put(places.Lines[l] * columns + column, v, v, v, v, 1);
                    }
                }
            }

            if (width > 0)
            {
                foreach (var (time, n) in losses)
                    if (time >= from && time < to)
                        lost[Math.Min(columns - 1, (int)((time - from) / width))] += n;
                long samples = 0;
                for (var i = first; i < last; i++)
                    samples += blocks[i].Count;
                // parts finer than the blocks are read; with many series a block to a column is fine enough
                if (samples <= (long)columns * Block * Math.Max(1, 4 / (s > 0 ? s : 1)))
                    Raw(file, first, last, Sample);
                else
                    for (var i = first; i < last; i++)
                    {
                        var b = blocks[i];
                        var length = b.Count / b.Rate;
                        if (b.T0 < from || b.T0 + length > to) // an edge of the window
                        {
                            Raw(file, i, i + 1, Sample);
                            continue;
                        }
                        var lowest = (int)((b.T0 - from) / width);
                        var highest = Math.Min(columns - 1, (int)((b.T0 + length - from) / width));
                        var (analog, digital, pins) = Places(b, series);
                        for (var k = lowest; k <= highest; k++)
                        {
                            var share = (Math.Min(b.T0 + length, from + (k + 1) * width) - Math.Max(b.T0, from + k * width)) / length;
                            instants[k] += b.Count * share;
                            for (var e = 0; e < analog.Length; e++)
                                Put(analog[e] * columns + k, b.Min[e], b.Max[e], b.Sum[e] * share, b.Sq[e] * share, b.Count * share);
                            for (var l = 0; l < digital.Length; l++)
                            {
                                var high = b.High[l] * share;
                                Put(digital[l] * columns + k, b.And >> pins[l] & 1, b.Or >> pins[l] & 1, high, high, b.Count * share);
                            }
                        }
                    }
            }

            var total = instants.Sum();
            var size = columns * 2;
            var at = new double[size];
            var value = new float[s * size];
            float[] low = new float[s], top = new float[s], mean = new float[s], rms = new float[s];
            var points = 0;
            for (var e = 0; e < s; e++)
            {
                double lo = double.PositiveInfinity, hi = double.NegativeInfinity, a = 0, q = 0, n = 0;
                for (var k = e * columns; k < (e + 1) * columns; k++)
                {
                    if (min[k] < lo) lo = min[k];
                    if (max[k] > hi) hi = max[k];
                    a += sum[k];
                    q += sq[k];
                    n += count[k];
                }
                (low[e], top[e]) = n > 0 ? ((float)lo, (float)hi) : (float.NaN, float.NaN);
                mean[e] = (float)(a / n);
                rms[e] = (float)Math.Sqrt(q / n);
            }

            void Gap(double t)
            {
                at[points] = t;
                for (var e = 0; e < s; e++)
                    value[e * size + points] = float.NaN;
                points++;
            }

            if (total <= size) // few enough to draw them as they are
            {
                var next = double.NegativeInfinity;
                of = -1;
                Raw(file, first, last, (i, d, done) =>
                {
                    if (i != of) places = Places(blocks[of = i], series);
                    var b = blocks[i];
                    var dt = 1 / b.Rate;
                    var k = places.Inputs.Length;
                    for (var m = 0; m < d.Count && points < size - 1; m++)
                    {
                        var t = b.T0 + (done + m) * dt;
                        if (t < from || t >= to) continue;
                        if (t > next + dt / 2 && points > 0) Gap(next);
                        at[points] = t;
                        for (var e = 0; e < s; e++)
                            value[e * size + points] = float.NaN;
                        for (var e = 0; e < k; e++)
                            value[places.Inputs[e] * size + points] = d.Volts[m * k + e];
                        for (var l = 0; l < places.Lines.Length; l++)
                            value[places.Lines[l] * size + points] = d.States[m] >> places.Pins[l] & 1;
                        points++;
                        next = t + dt;
                    }
                });
            }
            else
            {
                var empty = false;
                for (var i = 0; i < columns; i++)
                {
                    var t = from + (i + 0.5) * width;
                    if (instants[i] == 0)
                    {
                        if (!empty && points > 0) Gap(t);
                        empty = true;
                        continue;
                    }
                    empty = false;
                    at[points] = at[points + 1] = t;
                    for (var e = 0; e < s; e++)
                    {
                        var k = e * columns + i;
                        var there = count[k] > 0;
                        value[e * size + points] = there ? (float)min[k] : float.NaN;
                        value[e * size + points + 1] = there ? (float)max[k] : float.NaN;
                    }
                    points += 2;
                }
            }

            var one = first < last ? blocks[first].Rate : 0;
            for (var i = first + 1; i < last && one != 0; i++)
                if (blocks[i].Rate != one)
                    one = 0;

            var bytes = new MemoryStream();
            var w = new BinaryWriter(bytes);
            foreach (var x in new[] { from, to, Seconds, StartMs, Math.Round(total), lost.Sum(), one, new FileInfo(path).Length })
                w.Write(x);
            w.Write(inputs);
            w.Write(lines);
            w.Write(points);
            w.Write(s);
            for (var i = 0; i < points; i++)
                w.Write(at[i]);
            for (var e = 0; e < s; e++)
                for (var i = 0; i < points; i++)
                    w.Write(value[e * size + i]);
            foreach (var x in low.Concat(top).Concat(mean).Concat(rms))
                w.Write(x);
            return bytes.ToArray();
        }

        /// <summary>The window as a data file of its own: the pieces of the file that make it, in order. At most `most`
        /// instants and `limit` bytes; a longer window is cut at its end. Empty: nothing is there.</summary>
        public byte[] Part(double from, double to, long most = 1_500_000, long limit = 16 << 20)
        {
            lock (blocks)
                return PartOf(from, to, most, limit);
        }

        byte[] PartOf(double from, double to, long most, long limit)
        {
            (from, to) = Window(from, to);
            var (first, last) = Spanned(from, to);
            if (first >= last) return [];
            var start = blocks[first].From;
            List<(long From, long To)> pieces = [];
            foreach (var heads in new[] { signatures, passports }) // what was said of the instrument when the window began
            {
                var i = heads.Count;
                while (i > 0 && heads[i - 1].To > start) i--;
                if (i > 0) pieces.Add(heads[i - 1]);
            }
            var scaled = blocks[first].Scale;
            if (scaled.To > scaled.From && scaled.To <= start) pieces.Add(scaled);
            var head = pieces.Sum(p => p.To - p.From);
            long samples = 0, stop = start;
            for (var i = first; i < last; i++)
            {
                samples += blocks[i].Count;
                if (i > first && (samples > most || head + blocks[i].To - start > limit)) break;
                stop = blocks[i].To;
            }
            pieces.Add((start, stop));

            var all = new byte[pieces.Sum(p => p.To - p.From)];
            using var file = Read();
            var at = 0;
            foreach (var (a, b) in pieces)
            {
                file.Position = a;
                file.ReadExactly(all.AsSpan(at, (int)(b - a)));
                at += (int)(b - a);
            }
            return all;
        }
    }
}
