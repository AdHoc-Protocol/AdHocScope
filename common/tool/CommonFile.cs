// A data file of the common format ( ../protocol/AdHocScope.cs, the connection DataFile ) as a Capture, the thing all
// the analysis commands work on. Nothing here depends on an instrument: the file says by itself how its numbers become
// volts and seconds. The same reading of the numbers as ../typescript/core/files.ts.

using System.Text;
using AdHocScope;
using DataFile = org.unirail.AdHocScope.DataFile;
using Packs = org.unirail.AdHocScope.Viewer;

namespace org.unirail.AdHocScope.DataFile
{
    public partial class Connection
    {
        internal global::AdHocScope.Files.CommonFile? Owner; // whom the packs of a file are read to
    }
}

namespace AdHocScope.Files
{
    /// <summary>What a data file holds.</summary>
    internal sealed class CommonFile
    {
        const int MOST = 1 << 25; // samples of an input made of one file

        public Packs.Signature? Signature;
        public Packs.Passport? Passport;
        /// <summary>The clock of the first TimeMark, ms of Unix time: when the file begins; 0 - it says none.</summary>
        public ulong StartMs;
        public readonly List<Packs.Capture> Captures = [];
        /// <summary>The clock of the TimeMark before each capture, ms of Unix time; 0 - the file says none.</summary>
        public readonly List<ulong> CaptureMs = [];
        ulong mark;
        /// <summary>The clock of the last TimeMark: of a recording, when it ended.</summary>
        public ulong EndMs => mark;
        /// <summary>Captures and streams in the order they were written, each with the clock before it: a Capture, or the
        /// place of a StreamStart among the parts of the stream.</summary>
        readonly List<(ulong Ms, object Part)> order = [];
        /// <summary>The parts of the stream in their order: StreamStart, StreamData, LinesData or Lost, at their place.</summary>
        readonly List<(ulong First, object Pack)> stream = [];
        readonly List<Packs.LogPoints> log = [];
        /// <summary>The parts of a long record.</summary>
        public IReadOnlyList<Packs.LogPoints> Log => log;
        /// <summary>The notes of the file: who wrote them, and the words.</summary>
        public readonly List<(string By, string Text)> Notes = [];
        int readings;

        // what the library would print about bytes that are not packs: the tool says it in its own words
        sealed class Silent : global::org.unirail.AdHoc.Connection.Receiver.OnErrorHandler
        {
            [ThreadStatic] public static string? First; // the handler is one for all links: each thread hears its own
            public void error(global::org.unirail.AdHoc.BytesDst src, object? arg,
                global::org.unirail.AdHoc.Connection.Receiver.OnError error, Exception? ex = null) => First ??= error.ToString();
        }

        static readonly Silent errors = new();
        /// <summary>Makes the library silent: whoever tries bytes as packs asks for it first.</summary>
        internal static void Quiet() { } // the static constructor does it
        int marks; // TimeMark packs read

        static CommonFile()
        {
            global::org.unirail.AdHoc.Connection.Receiver.error_handler = errors;
            // the handlers are static: they see the packs of every connection of DataFile, also of the one to the viewers
            DataFile.Actor0.Start.OnReceiveD.TimeMark.handlers += (p, c, _) => { if (c.Owner is { } o) (o.marks, o.mark, o.StartMs) = (o.marks + 1, p.unix_ms, o.marks == 0 ? p.unix_ms : o.StartMs); };
            DataFile.Actor0.Start.OnReceiveD.Signature.handlers += (p, c, _) => { if (c.Owner is { } o) o.Signature = p; };
            DataFile.Actor0.Start.OnReceiveD.Passport.handlers += (p, c, _) => { if (c.Owner is { } o) o.Passport = p; };
            DataFile.Actor0.Start.OnReceiveD.Capture.handlers += (p, c, _) =>
            {
                c.Owner?.Captures.Add(p);
                c.Owner?.CaptureMs.Add(c.Owner.mark);
                c.Owner?.order.Add((c.Owner.mark, p));
            };
            DataFile.Actor0.Start.OnReceiveD.StreamStart.handlers += (p, c, _) =>
            {
                c.Owner?.order.Add((c.Owner.mark, c.Owner.stream.Count));
                c.Owner?.stream.Add((0, p));
            };
            DataFile.Actor0.Start.OnReceiveD.StreamData.handlers += (p, at, c, _) => c.Owner?.stream.Add((at?.first() ?? 0, p));
            DataFile.Actor0.Start.OnReceiveD.LinesData.handlers += (p, at, c, _) => c.Owner?.stream.Add((at?.first() ?? 0, p));
            DataFile.Actor0.Start.OnReceiveD.Lost.handlers += (p, at, c, _) => c.Owner?.stream.Add((at?.first() ?? 0, p));
            DataFile.Actor0.Start.OnReceiveD.LogPoints.handlers += (p, c, _) => c.Owner?.log.Add(p);
            DataFile.Actor0.Start.OnReceiveD.MeterReading.handlers += (_, c, _) => { if (c.Owner is { } o) o.readings++; };
            DataFile.Actor0.Start.OnReceiveD.Note.handlers += (p, c, _) => c.Owner?.Notes.Add((p.by ?? "", p.text ?? ""));
        }

        static readonly Dictionary<(string, long, long), bool> timed = [];

        /// <summary>Whether a file is a recording: the recorder writes the time before what it records, a kept capture has
        /// none. Only its beginning is read.</summary>
        internal static bool Timed(FileInfo of)
        {
            var key = (of.FullName, of.LastWriteTimeUtc.Ticks, of.Length);
            lock (timed)
                if (timed.TryGetValue(key, out var told))
                    return told;
            var file = new CommonFile();
            var link = new DataFile.Connection { Owner = file };
            link.External(new Offline());
            Silent.First = null;
            try
            {
                using var from = new FileStream(of.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var buffer = new byte[4096];
                for (int n, seen = 0; file.marks == 0 && seen < 1 << 16 && 0 < (n = from.Read(buffer)); seen += n)
                    link.receiver.Write(buffer, 0, n);
            }
            catch (Exception)
            {
                // not such a file: not a recording
            }
            var found = file.marks > 0;
            lock (timed)
            {
                if (timed.Count > 1000)
                    timed.Clear();
                if (of.Length > 0) // one that just begins is asked again
                    timed[key] = found;
            }
            return found;
        }

        /// <summary>The packs of a file. Refuses, saying why, what is not a file of this format.</summary>
        public static CommonFile Parse(Stream from)
        {
            var file = new CommonFile();
            var link = new DataFile.Connection { Owner = file };
            link.External(new Offline());
            var buffer = new byte[1 << 16];
            var failed = false;
            Silent.First = null;
            try
            {
                var long_ = from.CanSeek && from.Length > 8 << 20;
                using var reading = long_ ? Busy.Step($"reading {from.Length >> 20} MB") : null;
                for (int n; 0 < (n = from.Read(buffer));)
                {
                    link.receiver.Write(buffer, 0, n);
                    Busy.Halt();
                    if (long_)
                        Busy.Done((double)from.Position / from.Length);
                }

                // a whole file ends where a pack ends: one more pack after it is read as a pack
                var (before, ended) = (file.marks, file.mark);
                if (Silent.First == null && DataFile.Actor0.Start.send(new Packs.TimeMark(), link))
                    for (int n; 0 < (n = link.BytesSrc!.Read(buffer, 0, buffer.Length));)
                        link.receiver.Write(buffer, 0, n);
                failed = Silent.First != null || file.marks == before;
                file.mark = ended; // the pack read after the end is not of the file
            }
            catch (Exception e) when (e is not CancelledException)
            {
                failed = true; // whatever the receiver threw on them: the bytes are not such a file
            }

            var s = file.Signature;
            if (s == null || s.magic != Packs.@const.MAGIC)
                throw new ScopeException("this is not a data file of the common format",
                    "a file written by the program of one instrument is opened by the tool of that instrument");
            if (s.instrument == SettingsReport.NAME)
                throw new ScopeException("this is a settings file of the viewer, not a capture", "`wh` tells what it holds");
            if (s.format != Packs.@const.FORMAT)
                throw new ScopeException(
                    $"{file.Whose} in the data format {s.format}; this tool reads the format {Packs.@const.FORMAT}: the file is " +
                    (s.format > Packs.@const.FORMAT ? "newer than the tool" : "of an older one"),
                    string.IsNullOrEmpty(s.viewer) ? "open it with the viewer it was made by" : $"its viewer: {s.viewer}");
            if (failed)
                throw new ScopeException($"{file.Whose}, and it is damaged or cut off: the data can not be read to the end");
            return file;
        }

        string Whose
        {
            get
            {
                var s = Signature!;
                return $"this file was written by {(string.IsNullOrEmpty(s.instrument) ? "an instrument that did not name itself" : s.instrument)}" +
                       (string.IsNullOrEmpty(s.firmware) ? "" : $" ( firmware {s.firmware} )");
            }
        }

        /// <summary>What the file is, in words.</summary>
        public override string ToString()
        {
            var s = Signature!;
            var text = new StringBuilder($"{Whose}, data format {s.format}");
            if (!string.IsNullOrEmpty(s.viewer))
                text.Append($"\nits viewer: {s.viewer}");
            if (Passport?._channels is { } channels)
                text.Append("\ninputs: ").AppendJoin(", ", channels.Select((c, i) => $"ch{i + 1} = {c.name}"));
            var parts = stream.Count(p => p.Pack is Packs.StreamData || p.Pack is Packs.LinesData);
            // a file that holds a stream alone is not one of "captures: 0"
            text.Append(Captures.Count > 0 || parts == 0 ? $"\ncaptures: {Captures.Count}{(parts > 0 ? $", a stream of {parts} parts" : "")}" : $"\na stream of {parts} parts");
            if (readings > 0)
                text.Append($", {readings} meter readings");
            if (log.Count > 0)
                text.Append('\n').Append(Long());
            foreach (var (_, note) in Notes)
                text.Append("\nnote: ").Append(note);
            return text.ToString();
        }

        string Long()
        {
            var (low, high, sum, seen, count) = (float.PositiveInfinity, float.NegativeInfinity, 0.0, 0, 0);
            foreach (var p in log)
            {
                var n = p._avg?.Count ?? 0;
                count = Math.Max(count, (int)p.first + n);
                for (var i = 0; i < n; i++)
                    if (!float.IsNaN(p._avg![i]))
                    {
                        low = Math.Min(low, p._min![i]);
                        high = Math.Max(high, p._max![i]);
                        sum += p._avg[i];
                        seen++;
                    }
            }
            return $"long record: {count} intervals of {log[0].interval_ms / 1000.0:0.###} s" +
                   (seen > 0 ? $", {Units.Volts(low)} .. {Units.Volts(high)}, mean {Units.Volts(sum / seen)}" : "");
        }

        /// <summary>The file holds samples: a capture or a stream.</summary>
        public bool Sampled => Captures.Count > 0 || stream.Exists(p => p.Pack is Packs.StreamData or Packs.LinesData);

        /// <summary>The newest capture of the file, or its stream. pin: what an input of the Passport is called, where the
        /// program knows it by another name than ch1, ch2 ...</summary>
        public Capture ToCapture(Func<string, string?>? pin = null)
        {
            // a capture of the computer ( sa, mx, a table ) keeps the names of its inputs: ch1 and ch3 stay ch1 and ch3
            var computed = Signature!.instrument == "a capture of the computer";
            if (computed)
                pin ??= n => n;
            Func<int, string?>? name = pin == null ? null : n => Passport?._channels is { } list && n < list.Count && list[n].name is { } of ? pin(of) : null;
            var c = Captures.Count > 0 ? Of(Captures[^1], name)
                : stream.Count > 0 ? Joined(stream, name)
                : throw new ScopeException($"{Whose}; it holds no capture and no stream", "wh <file> tells what it holds");
            var whose = computed ? "" : Signature!.instrument;
            c.Mode = string.Join(' ', new[] { whose, c.Mode }.Where(t => !string.IsNullOrEmpty(t))) +
                     (Captures.Count > 1 ? $" ( the last of {Captures.Count} captures )" : "");
            return c;
        }

        // ------------------------------------------------------------------------------------------- the numbers

        static int Bits(Packs.SampleFormat format) => format switch
        {
            Packs.SampleFormat.U8 or Packs.SampleFormat.S8 => 8,
            Packs.SampleFormat.U16 or Packs.SampleFormat.S16 => 16,
            Packs.SampleFormat.U32 => 32,
            _ => 12,
        };

        static double Raw(Packs.SampleFormat format, List<byte> b, int i)
        {
            switch (format)
            {
                case Packs.SampleFormat.U8: return b[i];
                case Packs.SampleFormat.S8: return (sbyte)b[i];
                case Packs.SampleFormat.U16: return b[2 * i] | b[2 * i + 1] << 8;
                case Packs.SampleFormat.S16: return (short)(b[2 * i] | b[2 * i + 1] << 8);
                case Packs.SampleFormat.U32: return (uint)(b[4 * i] | b[4 * i + 1] << 8 | b[4 * i + 2] << 16 | b[4 * i + 3] << 24);
                default: // U12: two in three bytes
                    var at = (i >> 1) * 3;
                    return (i & 1) != 0 ? b[at + 1] >> 4 | b[at + 2] << 4 : b[at] | (b[at + 1] & 15) << 8;
            }
        }

        // the codes at the ends of the converter's scale, as far as the format of the numbers tells
        static (double Low, double High) Ends(Packs.SampleFormat format, double divisor) => format switch
        {
            Packs.SampleFormat.S8 => (-128 / divisor, 127 / divisor),
            Packs.SampleFormat.S16 => (-32768 / divisor, 32767 / divisor),
            _ => (0, (Math.Pow(2, Bits(format)) - 1) / divisor),
        };

        static double Volts(Packs.Slot s, double code) =>
            s.nv_per_code == 0 ? code : (code - s.zero_q8 / 256.0) * s.nv_per_code / 1e9 * (s.probe_tenths == 0 ? 10 : s.probe_tenths) / 10;

        /// <summary>One analog input: its samples, each with its time.</summary>
        sealed class Input
        {
            public readonly List<(double Time, float Value)> Points = [];
            public double Low = double.PositiveInfinity, High = double.NegativeInfinity;
            public double Rate; // samples in a second, of one kind
            public bool Peak, Codes;
        }

        /// <summary>A Capture pack in volts and seconds. name: of the channel number of the Passport.</summary>
        internal static Capture Of(Packs.Capture pack, Func<int, string?>? name = null)
        {
            var inputs = new SortedDictionary<int, Input>();
            foreach (var block in pack._blocks ?? [])
            {
                var slots = block._slots;
                if (slots == null || slots.Count == 0 || block.tick_hz == 0 || block._codes is not { } bytes)
                    continue;
                var groups = (int)(bytes.Count * 8L / Bits(block.format)) / slots.Count;
                var divisor = Math.Max(1u, block.divisor);
                var six = block._sixteenths;
                for (var k = 0; k < slots.Count; k++)
                {
                    var s = slots[k];
                    if (!inputs.TryGetValue(s.channel, out var input))
                        inputs[s.channel] = input = new Input();
                    var (low, high) = Ends(block.format, divisor);
                    input.Low = Math.Min(input.Low, Volts(s, low));
                    input.High = Math.Max(input.High, Volts(s, high));
                    input.Peak |= s.kind != Packs.SlotKind.Value;
                    input.Codes |= s.nv_per_code == 0;
                    for (var g = 0; g < groups; g++)
                    {
                        var i = g * slots.Count + k;
                        var code = Raw(block.format, bytes, i) / divisor;
                        if (six != null && i < six.Count)
                            code += six[i].Value / 16.0;
                        input.Points.Add(((block.start + (double)g * block.period + s.delay) / block.tick_hz, (float)Volts(s, code)));
                    }
                }
            }

            foreach (var number in inputs.Where(i => i.Value.Points.Count == 0).Select(i => i.Key).ToArray())
                inputs.Remove(number); // a block that names an input and holds no sample of it

            var lines = pack.lines is { tick_hz: > 0, period: > 0, lines: > 0, width: > 0 } l && l._bits != null ? l : null;
            var c = new Capture { Triggered = pack.triggered, Raw = pack };
            var peak = inputs.Values.Any(i => i.Peak);
            foreach (var input in inputs.Values)
            {
                input.Points.Sort((a, b) => a.Time.CompareTo(b.Time));
                var p = input.Points;
                var instants = input.Peak ? p.Count / 2 : p.Count;
                var span = p.Count > 1 ? p[^1].Time - p[0].Time : 0;
                input.Rate = span > 0 && instants > 1 ? (input.Peak ? (instants - 1) : (p.Count - 1)) / span : 0;
            }

            // one time base for everything: that of the fastest input, or of the lines
            var lineRate = lines != null ? (double)lines.tick_hz / lines.period : 0;
            var rate = Math.Max(inputs.Values.Select(i => i.Rate).DefaultIfEmpty(0).Max(), lineRate);
            if (rate <= 0)
                throw new ScopeException("the capture of this file is empty");
            var analog = inputs.Values.Where(i => i.Points.Count > 0).ToArray();
            var from = analog.Length > 0 ? analog.Min(i => i.Points[0].Time) : lines!.start / (double)lines.tick_hz;
            var to = analog.Length > 0 ? analog.Max(i => i.Points[^1].Time)
                : lines!.start / (double)lines.tick_hz + (lines.samples - 1) / lineRate;
            var count = (int)Math.Min(MOST, Math.Floor((to - from) * rate + 0.5) + 1);

            var per = peak ? 2 : 1; // a peak detector: each instant holds the lowest and the highest sample
            c.Rate = rate * per;
            c.TriggerIndex = (int)Math.Round(-from * rate) * per;
            c.Pairs = peak;
            foreach (var (number, input) in inputs)
            {
                var volts = new float[count * per];
                if (input.Peak)
                    Pairs(input.Points, from, rate, volts);
                else
                    Resample(input.Points, from, rate, volts, per);
                c.Channels.Add(new Channel(name?.Invoke(number) ?? $"ch{number + 1}", volts, input.Low, input.High));
            }
            if (lines != null)
            {
                var words = Unpack(lines.lines, lines.width, lines._bits!, (int)Math.Min(lines.samples, int.MaxValue), out var pins);
                var first = lines.start / (double)lines.tick_hz;
                c.LogicLines = pins;
                c.Logic = new ushort[count * per];
                for (var i = 0; i < c.Logic.Length && words.Length > 0; i++)
                    c.Logic[i] = words[Math.Clamp((int)Math.Floor((from + i / c.Rate - first) * lineRate + 1e-6), 0, words.Length - 1)];
            }
            if (inputs.Values.Any(i => i.Codes))
                c.Mode = "not calibrated: codes, not volts";
            c.Chain();
            return c;
        }

        // the samples of an input on the common time base: between two of them - a straight line
        static void Resample(List<(double Time, float Value)> points, double from, double rate, float[] to, int per)
        {
            var at = 0;
            for (var i = 0; i < to.Length / per; i++)
            {
                var t = from + i / rate;
                while (at + 1 < points.Count && points[at + 1].Time <= t)
                    at++;
                var (t0, v0) = points[at];
                var v = v0;
                if (at + 1 < points.Count && t > t0)
                {
                    var (t1, v1) = points[at + 1];
                    var part = (t - t0) / (t1 - t0);
                    v = part > 0.999 ? v1 : part < 0.001 ? v0 : (float)(v0 + (v1 - v0) * part);
                }
                for (var k = 0; k < per; k++)
                    to[i * per + k] = v;
            }
        }

        // of each instant the lowest and the highest of what came in it
        static void Pairs(List<(double Time, float Value)> points, double from, double rate, float[] to)
        {
            var at = 0;
            float low = points.Count > 0 ? points[0].Value : 0, high = low;
            for (var i = 0; i < to.Length / 2; i++)
            {
                var (min, max) = (float.PositiveInfinity, float.NegativeInfinity);
                for (; at < points.Count && points[at].Time < from + (i + 0.5) / rate; at++)
                    (min, max) = (Math.Min(min, points[at].Value), Math.Max(max, points[at].Value));
                if (min <= max)
                    (low, high) = (min, max);
                to[2 * i] = low;
                to[2 * i + 1] = high;
            }
        }

        // a sample is `width` bits, the low one first, a bit for each line set in `mask`, in their order
        static ushort[] Unpack(uint mask, int width, List<byte> bits, int samples, out int pins)
        {
            var set = Enumerable.Range(0, 16).Where(n => (mask >> n & 1) != 0).ToArray();
            pins = set.Length > 0 ? set[^1] + 1 : 0;
            samples = (int)Math.Min(samples, bits.Count * 8L / width);
            var words = new ushort[samples];
            for (var i = 0; i < samples; i++)
            {
                var at = (long)i * width;
                var v = 0;
                for (var k = 0; k < set.Length && k < width; k++)
                    v |= (bits[(int)((at + k) >> 3)] >> (int)((at + k) & 7) & 1) << set[k];
                words[i] = (ushort)v;
            }
            return words;
        }

        // ------------------------------------------------------------------------------------------- the stream

        /// <summary>One part of a stream in volts, for an index of a long file ( RecordIndex ).</summary>
        internal static Capture Segment(Packs.StreamStart start, object pack) => new CommonFile().Joined([(0, start), (0, pack)], null);

        /// <summary>Every capture and every stream of the file in the order they were written, each with the clock before
        /// it ( 0 - none ). A stream stopped and started again is two.</summary>
        public List<(ulong Ms, Capture Capture)> Parts(Func<int, string?>? name)
        {
            var starts = order.Where(o => o.Part is int).Select(o => (int)o.Part).ToList();
            var parts = new List<(ulong, Capture)>();
            using var reading = order.Count > 500 ? Busy.Step($"reading {order.Count} captures") : null;
            foreach (var (ms, part) in order)
            {
                Busy.Halt();
                if (order.Count > 500)
                    Busy.Done((double)parts.Count / order.Count);
                if (part is Packs.Capture pack)
                    parts.Add((ms, Of(pack, name)));
                else
                {
                    var from = (int)part;
                    var next = starts.IndexOf(from) + 1;
                    var segment = stream.GetRange(from, (next < starts.Count ? starts[next] : stream.Count) - from);
                    if (segment.Exists(p => p.Pack is Packs.StreamData or Packs.LinesData))
                        parts.Add((ms, Joined(segment, name)));
                }
            }

            return parts;
        }

        /// <summary>A stream as one recording; where parts did not come the last value is held.</summary>
        Capture Joined(List<(ulong First, object Pack)> stream, Func<int, string?>? name)
        {
            Packs.StreamStart? start = null;
            var channels = new SortedSet<int>();
            var (peak, mask) = (false, 0u);
            foreach (var (_, pack) in stream)
                if (pack is Packs.StreamStart s)
                {
                    start ??= s;
                    if (s.tick_hz != start.tick_hz || s.period != start.period)
                        throw new ScopeException("the stream of this file changes its rate on the way", "open a recording of one rate");
                    foreach (var slot in s._slots ?? [])
                    {
                        channels.Add(slot.channel);
                        peak |= slot.kind != Packs.SlotKind.Value;
                    }
                    mask |= s.lines;
                }
            if (start == null || start.tick_hz == 0 || start.period == 0)
                throw new ScopeException("the stream of this file does not say how it was taken");

            // the slots of one input in a group: converters taken in turn ( or the lowest and the highest )
            var per = peak ? 2 : Math.Max(1, (start._slots ?? []).GroupBy(s => s.channel).Select(g => g.Count()).DefaultIfEmpty(1).Max());
            var numbers = channels.ToArray();
            var volts = numbers.Select(_ => new List<float>()).ToArray();
            var lows = numbers.Select(_ => double.PositiveInfinity).ToArray();
            var highs = numbers.Select(_ => double.NegativeInfinity).ToArray();
            var words = new List<ushort>();
            var gaps = new List<(int From, int Count)>();
            var (pins, codes, cut) = (0, false, false);
            ulong end = 0, endLines = 0, offset = 0; // in groups
            Packs.StreamStart now = start;
            var restarted = false;

            foreach (var (first, pack) in stream)
                switch (pack)
                {
                    case Packs.StreamStart s:
                        (now, restarted) = (s, end > 0 || endLines > 0);
                        break;
                    case Packs.StreamData d when d._codes is { } bytes && now._slots is { Count: > 0 } slots:
                        var at = Place(first);
                        var groups = (int)(bytes.Count * 8L / Bits(now.format)) / slots.Count;
                        if ((at + (ulong)groups) * (ulong)per > MOST)
                        {
                            cut = true;
                            break;
                        }
                        var divisor = Math.Max(1u, now.divisor);
                        var six = d._sixteenths;
                        for (var n = 0; n < numbers.Length; n++)
                        {
                            var places = Enumerable.Range(0, slots.Count).Where(k => slots[k].channel == numbers[n])
                                .OrderBy(k => peak ? (int)slots[k].kind : slots[k].delay).ToArray();
                            if (places.Length == 0)
                                continue;
                            var list = volts[n];
                            Fill(list, (int)at * per);
                            foreach (var k in places)
                            {
                                var (low, high) = Ends(now.format, divisor);
                                lows[n] = Math.Min(lows[n], Volts(slots[k], low));
                                highs[n] = Math.Max(highs[n], Volts(slots[k], high));
                                codes |= slots[k].nv_per_code == 0;
                            }
                            for (var g = 0; g < groups; g++)
                                for (var k = 0; k < per; k++)
                                {
                                    var slot = places[Math.Min(k, places.Length - 1)];
                                    var i = g * slots.Count + slot;
                                    var code = Raw(now.format, bytes, i) / divisor;
                                    if (six != null && i < six.Count)
                                        code += six[i].Value / 16.0;
                                    list.Add((float)Volts(slots[slot], code));
                                }
                        }
                        Gap(end, at);
                        end = Math.Max(end, at + (ulong)groups);
                        break;
                    case Packs.LinesData l when l._bits is { } bits && now.width > 0:
                        var place = Place(first);
                        if (place * (ulong)per > MOST)
                        {
                            cut = true;
                            break;
                        }
                        var states = Unpack(mask, now.width, bits, int.MaxValue, out pins);
                        var last = words.Count > 0 ? words[^1] : (ushort)0;
                        while (words.Count < (int)place * per)
                            words.Add(last);
                        foreach (var w in states)
                            for (var k = 0; k < per; k++)
                                words.Add(w);
                        if (numbers.Length == 0)
                            Gap(endLines, place);
                        endLines = Math.Max(endLines, place + (ulong)states.Length);
                        break;
                    case Packs.Lost lost:
                        var from = Place(first);
                        var until = from + lost.count;
                        if (until * (ulong)per <= MOST)
                        {
                            Gap(end > 0 || numbers.Length > 0 ? end : endLines, until);
                            if (numbers.Length > 0)
                                end = Math.Max(end, until);
                            else
                                endLines = Math.Max(endLines, until);
                        }
                        break;
                }

            var length = (int)Math.Max(end, endLines) * per;
            if (length == 0)
                throw new ScopeException("the stream of this file is empty");
            var c = new Capture
            {
                Rate = (double)start.tick_hz / start.period * per, Lost = gaps.Sum(g => (long)g.Count) / per, Gaps = gaps, Pairs = peak,
                Mode = "stream" + (codes ? " ( not calibrated: codes, not volts )" : "") + (cut ? $" ( cut: the first {length} samples )" : ""),
            };
            for (var n = 0; n < numbers.Length; n++)
            {
                Fill(volts[n], length);
                c.Channels.Add(new Channel(name?.Invoke(numbers[n]) ?? $"ch{numbers[n] + 1}", [.. volts[n]], lows[n], highs[n]));
            }
            if (words.Count > 0)
            {
                c.LogicLines = pins;
                c.Logic = new ushort[length];
                for (var i = 0; i < length; i++)
                    c.Logic[i] = words[Math.Min(i, words.Count - 1)];
            }
            c.Chain();
            return c;

            // the place of a part: a new StreamStart may count from zero again
            ulong Place(ulong first)
            {
                if (restarted)
                {
                    var reached = Math.Max(end, endLines);
                    offset = first + offset >= reached ? offset : reached - first;
                    restarted = false;
                }
                return first + offset;
            }

            void Gap(ulong reached, ulong at)
            {
                if (at > reached)
                    gaps.Add(((int)reached * per, (int)(at - reached) * per));
            }

            // what did not come holds the last value that did
            static void Fill(List<float> list, int to)
            {
                var last = list.Count > 0 ? list[^1] : 0;
                while (list.Count < to)
                    list.Add(last);
            }
        }
    }
}
