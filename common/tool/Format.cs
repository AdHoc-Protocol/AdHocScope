// What the instrument sends, as the packs of the common format ( the connection DataFile ): a frame as a Capture, the
// stream as StreamStart and its parts, and a capture the computer made. The samples stay codes; what a code means
// ( the calibration and the correction of its converter ) goes into the slot. The same file as the web page writes for
// these boards ( viewer/core/files.ts ).

using System.Numerics;
using System.Runtime.InteropServices;
using AdHocScope;
using Packs = org.unirail.AdHocScope.Viewer;
using G4 = org.unirail.AdHocScope.Viewer.STM32G474_;
using DataFile = org.unirail.AdHocScope.DataFile;

namespace AdHocScope.Files;

/// <summary>What the numbers of the instrument become volts by.</summary>
/// <param name="Probe">The factor of the probe on an input, which only the computer knows.</param>
internal sealed record Meaning(Chip Chip, G4.Info? Info, G4.Calibration? Calibration, Func<int, int> Probe)
{
    public double Vdda => Info is { vdda_mv: > 0 } i ? i.vdda_mv : 3300;

    /// <summary>Microvolts at the input ( before the probe ) of one code at a gain, and the code of 0 V.</summary>
    public (double Uv, double Zero) Of(int input, int gain)
    {
        var uv = Calibration?._uv_per_code?[input] ?? 0;
        return ((uv != 0 ? uv : Vdda * 1000 / 4095) / (1 << gain), Calibration?._zero_code?[input] ?? 0);
    }

    /// <summary>A converter's correction of its codes: ( code - Offset ) * Gain.</summary>
    public (double Offset, double Gain) Converter(int converter)
    {
        var offset = Calibration?._converter_offset is { } o && converter < o.Length ? o[converter] : 0;
        var gain = Calibration?._converter_gain is { } g && converter < g.Length ? g[converter] : 0;
        return (offset, gain != 0 ? gain : 1);
    }

    /// <summary>The volts of a code at the probe tip: ( code - Zero ) * Per.</summary>
    public (double Zero, double Per) Scale(int input, int gain)
    {
        var (uv, zero) = Of(input, gain);
        return (zero, uv / 1e6 * Probe(input));
    }
}

internal static class Format
{
    static int[] Channels(Chip chip) => [.. Chip.Bits(chip.Available)];

    /// <summary>The channel of the Passport an input is.</summary>
    public static byte Channel(Chip chip, int input) => (byte)Math.Max(0, Array.IndexOf(Channels(chip), input));

    public static Packs.Signature Signature(Chip chip, G4.Info? info)
    {
        var s = new Packs.Signature
        {
            magic = Packs.@const.MAGIC, format = Packs.@const.FORMAT, instrument = chip.Instrument,
            viewer = "adhocscope, https://adhoc-protocol.github.io/AdHocScope",
        };
        if (info != null)
            s.firmware = $"{info.major}.{info.minor}.{info.patch}";
        return s;
    }

    /// <summary>What the board can, as the common format says it.</summary>
    public static Packs.Passport Passport(Chip chip, G4.Info? info)
    {
        var p = new Packs.Passport();
        if (info?._uid is { } uid)
            p.serial = string.Concat(uid.Select(w => w.ToString("x8")));
        p.features = Packs.Features.Stream | Packs.Features.ForceTrigger | Packs.Features.FirmwareUpdate;
        var inputs = Channels(chip);
        uint[] mv = [5, 10, 20, 50, 100, 200, 500, 1000, 2000, 5000, 10000];
        var channels = p.channels_new(inputs.Length)!;
        for (var c = 0; c < inputs.Length; c++)
        {
            var spec = new Packs.ChannelSpec { name = chip.Names[inputs[c]].ToUpperInvariant() };
            var ranges = spec.uv_per_div_new(mv.Length)!;
            for (var i = 0; i < mv.Length; i++)
                ranges[i] = mv[i] * 1000;
            var probes = spec.probe_tenths_new(2)!;
            (probes[0], probes[1]) = (10, 100);
            var couplings = spec.couplings_new(2)!;
            couplings[0] = Packs.Coupling.DC;
            couplings[1] = Packs.Coupling.AC;
            Put(channels, c, spec);
        }
        var lines = p.lines_new(Chip.LogicLines)!;
        for (var n = 0; n < Chip.LogicLines; n++)
            Put(lines, n, $"PB{n}");
        var set = chip.PsPerDiv;
        var times = p.ps_per_div_new(set.Length)!;
        for (var i = 0; i < set.Length; i++)
            times[i] = set[i];
        p.divisions_x = 10;
        p.divisions_y = 8;
        uint[] records = [512, 1024, 2048, 4096, (uint)chip.Memory];
        var lengths = p.record_lengths_new(records.Length)!;
        for (var i = 0; i < records.Length; i++)
            lengths[i] = records[i];
        p.max_rate_hz = (ulong)chip.TopRate(1u << 1, 0, (int)G4.Overclock.Converters, []);
        p.max_stream_hz = (uint)chip.Stream8;
        p.trigger_types_new(1)![0] = Packs.TriggerType.Edge;
        var modes = p.trigger_modes_new(3)!;
        (modes[0], modes[1], modes[2]) = (Packs.TriggerMode.Auto, Packs.TriggerMode.Normal, Packs.TriggerMode.Single);
        var slopes = p.slopes_new(2)!;
        (slopes[0], slopes[1]) = (Packs.Slope.Rising, Packs.Slope.Falling);
        p.trigger_channels = (1u << inputs.Length) - 1;
        p.trigger_lines = 0xFFFF;
        var generators = p.generators_new(2)!;
        Put(generators, 0, Generator(chip.SquarePin, [Packs.Waveform.Square], 100_000_000));
        var wave = Generator(chip.WavePin, [Packs.Waveform.Sine, Packs.Waveform.Triangle, Packs.Waveform.Sawtooth, Packs.Waveform.Square,
            Packs.Waveform.Noise, Packs.Waveform.DC, Packs.Waveform.Custom], 7_000_000);
        wave.max_amplitude_mv = wave.max_offset_mv = 3300;
        wave.table_points = (ushort)chip.Table;
        wave.table_bits = 12;
        Put(generators, 1, wave);
        return p;

        static Packs.GeneratorSpec Generator(string name, Packs.Waveform[] shapes, ulong maxHz)
        {
            var g = new Packs.GeneratorSpec { name = name, min_mhz = 1000, max_mhz = maxHz * 1000, max_duty_permille = 1000 };
            var list = g.waveforms_new(shapes.Length)!;
            for (var i = 0; i < shapes.Length; i++)
                list[i] = shapes[i];
            return g;
        }
    }

    // a list made by ..._new(n) is empty or holds n places, as the generated code likes: both ways are filled
    static void Put<T>(List<T> list, int at, T value)
    {
        if (at < list.Count)
            list[at] = value;
        else
            list.Add(value);
    }

    static List<byte> Bytes(int length)
    {
        var list = new List<byte>(length);
        CollectionsMarshal.SetCount(list, length);
        CollectionsMarshal.AsSpan(list).Clear();
        return list;
    }

    static Packs.Slot Slot(byte channel, Packs.SlotKind kind, double nv, double zeroQ8, int probe, int delay) => new()
    {
        channel = channel, kind = kind, nv_per_code = (uint)Math.Round(Math.Max(1, nv)), zero_q8 = (int)Math.Round(zeroQ8),
        probe_tenths = (uint)probe * 10, delay = delay,
    };

    static List<Packs.Slot> Slots(Func<int, List<Packs.Slot>> make, IReadOnlyList<Packs.Slot> slots)
    {
        var list = make(slots.Count);
        for (var i = 0; i < slots.Count; i++)
            Put(list, i, slots[i]);
        return list;
    }

    // ------------------------------------------------------------------------------------------- a frame

    /// <summary>Two 12-bit codes lie in three bytes, the first in the lower bits: n of them into codes.</summary>
    static void Unpack12(ReadOnlySpan<byte> bytes, Span<ushort> codes)
    {
        int i = 0, k = 0;
        for (; i + 1 < codes.Length; i += 2, k += 3)
        {
            codes[i] = (ushort)(bytes[k] | (bytes[k + 1] & 15) << 8);
            codes[i + 1] = (ushort)(bytes[k + 1] >> 4 | bytes[k + 2] << 4);
        }
        if (i < codes.Length)
            codes[i] = (ushort)(bytes[k] | (bytes[k + 1] & 15) << 8);
    }

    /// <summary>The values of each block of a frame in codes of the converter ( fractions where averaging made them ),
    /// corrected.</summary>
    static double[][] Blocks(G4.Frame p, Meaning m)
    {
        var blocks = new double[p._values?.Count ?? 0][];
        var packed = CollectionsMarshal.AsSpan(p._packed);
        var fine = CollectionsMarshal.AsSpan(p._fine);
        var at = 0;
        for (var b = 0; b < blocks.Length; b++)
        {
            var n = (int)p._values![b];
            var (offset, gain) = m.Converter(p._converter![b]);
            var block = blocks[b] = new double[n];
            if (packed.Length > 0)
            {
                var codes = new ushort[n];
                Unpack12(packed[at..], codes);
                for (var i = 0; i < n; i++)
                    block[i] = Math.Clamp((codes[i] - offset) * gain, 0, 4095);
                at += (n * 3 + 1) / 2; // each block starts at a new byte
            }
            else
            {
                double scale = p.scale != 0 ? p.scale : 1;
                for (var i = 0; i < n; i++)
                    block[i] = Math.Clamp((fine[at + i] / scale - offset) * gain, 0, 4095);
                at += n;
            }
        }
        return blocks;
    }

    /// <summary>A frame: every input a block of its own with its own times, codes in sixteenths.</summary>
    public static Packs.Capture Capture(G4.Frame f, uint sequence, Meaning m)
    {
        var inputs = Chip.Bits(f.inputs);
        var peak = f.acquire == Packs.BasicAcquire.Peak && inputs.Count > 0 ? 2 : 1; // an instant is two values, lowest and highest
        var blocks = Blocks(f, m);
        var capture = new Packs.Capture { record = sequence, triggered = f.triggered };
        var list = capture.blocks_new(inputs.Count)!;
        for (var e = 0; e < inputs.Count; e++)
        {
            int input = inputs[e], count = (int)f._count![e], values = count * peak;
            int lanes = (int)f._lanes![e], ways = Math.Max(1, lanes & 7), at = f._start![e];
            var own = new double[values];
            // one converter: its block holds the inputs of its sequence in turn; several in turn: value j is of way j % ways
            for (var way = 0; way < ways; way++)
            {
                var b = lanes >> (3 + 3 * way) & 7;
                int width = f._width![b], from = at;
                for (var j = way; j < values; j += ways, from += width)
                    own[j] = blocks[b][from];
            }

            var codes = Bytes(values * 2);
            var bytes = CollectionsMarshal.AsSpan(codes);
            for (var i = 0; i < values; i++)
            {
                var code = (ushort)Math.Clamp(Math.Round(own[i] * 16), 0, 65535);
                (bytes[2 * i], bytes[2 * i + 1]) = ((byte)code, (byte)(code >> 8));
            }

            var (uv, zero) = m.Of(input, f._gain![e]);
            var channel = Channel(m.Chip, input);
            var block = new Packs.Block
            {
                tick_hz = f.tick_hz, period = f._period![e], start = f._first![e], format = Packs.SampleFormat.U16, divisor = 16, _codes = codes,
            };
            Slots(n => block.slots_new(n)!, [.. Enumerable.Range(0, peak).Select(k => Slot(channel,
                peak == 1 ? Packs.SlotKind.Value : k == 0 ? Packs.SlotKind.Min : Packs.SlotKind.Max, uv * 1000, zero * 256, m.Probe(input), 0))]);
            Put(list, e, block);
        }

        if (f.logic_pins != 0 && f._logic is { Count: > 0 } logic)
        {
            var pins = Chip.Bits(f.logic_pins);
            var width = WidthOf(pins.Count);
            capture.lines = new Packs.Lines
            {
                tick_hz = f.tick_hz, period = f.logic_period, start = f.logic_first, lines = f.logic_pins, width = (byte)width,
                samples = (uint)logic.Count, _bits = PackLines(CollectionsMarshal.AsSpan(logic), pins, width),
            };
        }
        return capture;
    }

    static int WidthOf(int lines) => lines <= 1 ? 1 : lines <= 2 ? 2 : lines <= 4 ? 4 : lines <= 8 ? 8 : 16;

    /// <summary>The bits of the lines of `pins`, `width` of them a sample, one sample after another, the low bit of a
    /// byte first.</summary>
    internal static List<byte> PackLines(ReadOnlySpan<ushort> states, List<int> pins, int width)
    {
        var list = Bytes((states.Length * width + 7) / 8);
        var bits = CollectionsMarshal.AsSpan(list);
        for (var i = 0; i < states.Length; i++)
        {
            var v = 0;
            for (var k = 0; k < pins.Count; k++)
                v |= (states[i] >> pins[k] & 1) << k;
            var at = i * width;
            bits[at >> 3] |= (byte)(v << (at & 7));
            if (width == 16)
                bits[(at >> 3) + 1] = (byte)(v >> 8);
        }
        return list;
    }

    // ------------------------------------------------------------------------------------------- the stream

    /// <summary>The scale of the stream of the instrument. 12-bit values stay packed, 8-bit ones bytes.</summary>
    public static Packs.StreamStart Start(G4.StreamScale s, Meaning m)
    {
        var inputs = Chip.Bits(s.inputs);
        var pins = Chip.Bits(s.logic);
        var eight = s.bits == G4.StreamBits.B8;
        var width = inputs.Count > 0 ? 0 : pins.Count <= 8 ? 8 : 16; // whole bytes: a pack carries no count of its samples
        var rate = (double)s.rate_hz;
        // the period in whole ticks; a rate that does not divide its clock gets a clock of its own
        var exact = Math.Abs(s.tick_hz / Math.Max(1, Math.Round(s.tick_hz / rate)) - rate) <= rate * 1e-7;
        var step = Math.Max(1, Math.Min(1000, Math.Floor(4e9 / rate)));
        var start = new Packs.StreamStart
        {
            tick_hz = exact ? s.tick_hz : (uint)Math.Round(rate * step),
            period = exact ? (uint)Math.Round(s.tick_hz / rate) : (uint)step,
            format = eight || inputs.Count == 0 ? Packs.SampleFormat.U8 : Packs.SampleFormat.U12,
            divisor = 1, lines = inputs.Count > 0 ? 0u : s.logic, width = (byte)width,
        };
        var slots = new List<Packs.Slot>(inputs.Count);
        for (var e = 0; e < inputs.Count; e++)
        {
            int input = inputs[e];
            var (uv, zero) = m.Of(input, s._gain![e]);
            var (offset, gain) = m.Converter(s._converter![e]);
            // ( ( code - offset ) * gain - zero ) * uv = ( code - ( offset + zero / gain ) ) * gain * uv
            (uv, zero) = (uv * gain, offset + zero / gain);
            var delay = (int)Math.Round((s._offset is { } o && e < o.Count ? o[e] : 0u) * (double)start.tick_hz / s.tick_hz);
            // 8 bits: the upper byte of a code, the code itself being byte * 16 + 8
            slots.Add(eight ? Slot(Channel(m.Chip, input), Packs.SlotKind.Value, uv * 16_000, (zero - 8) * 16, m.Probe(input), delay)
                            : Slot(Channel(m.Chip, input), Packs.SlotKind.Value, uv * 1000, zero * 256, m.Probe(input), delay));
        }
        Slots(n => start.slots_new(n)!, slots);
        return start;
    }

    public static Packs.StreamData Data(G4.Samples samples) => new() { _codes = samples._data };

    /// <summary>The states of the lines of a Logic pack. Packed: every instant is the taken lines, a bit each. Edges: the
    /// lines at the first instant, then one record for every line that toggles.</summary>
    static ushort[] Unpack(G4.Logic p, ushort lines)
    {
        var pins = Chip.Bits(lines).ToArray();
        var data = CollectionsMarshal.AsSpan(p._data);
        var instants = new ushort[p.instants];
        int at = 0, fill = 0, order = p.order;
        ulong bits = 0;
        int Read(ReadOnlySpan<byte> from, int n) // up to 24 bits, the lowest first
        {
            while (fill < n)
            {
                bits |= (ulong)(at < from.Length ? from[at] : (byte)0) << fill;
                at++;
                fill += 8;
            }
            var v = (int)(bits & ((1UL << n) - 1));
            bits >>= n;
            fill -= n;
            return v;
        }
        if (pins.Length == 0)
            return instants;
        if (p.code == Packs.LogicCode.Packed)
        {
            for (var i = 0; i < instants.Length; i++)
            {
                var taken = Read(data, pins.Length);
                for (var k = 0; k < pins.Length; k++)
                    instants[i] |= (ushort)((taken >> k & 1) << pins[k]);
            }
            return instants;
        }
        var width = pins.Length > 1 ? 32 - BitOperations.LeadingZeroCount((uint)pins.Length - 1) : 0;
        var state = (ushort)(p.lines & lines);
        var written = 0;
        for (var e = 0; e < p.edges; e++)
        {
            var line = Read(data, width);
            var size = 0;
            while (Read(data, 1) == 0 && size < 16)
                size++; // zeros up to a one: the size of the gap
            var gap = (long)((1 << size | Read(data, size)) - 1) * (1 << order) + Read(data, order);
            var n = (int)Math.Min(gap, instants.Length - written);
            instants.AsSpan(written, n).Fill(state);
            written += n;
            state ^= (ushort)(1 << pins[Math.Min(line, pins.Length - 1)]);
        }
        instants.AsSpan(written).Fill(state);
        return instants;
    }

    /// <summary>A Logic pack as the LinesData packs of the file.</summary>
    public static IEnumerable<(Packs.LinesData Pack, ulong First)> Lines(G4.Logic p, ushort lines, ulong first)
    {
        var states = Unpack(p, lines);
        var pins = Chip.Bits(lines);
        var width = pins.Count <= 8 ? 8 : 16;
        var most = Packs.@const.MAX_STREAM_BYTES * 8 / width;
        for (var at = 0; at < states.Length; at += most)
            yield return (new Packs.LinesData { _bits = PackLines(states.AsSpan(at, Math.Min(most, states.Length - at)), pins, width) }, first + (ulong)at);
    }

    // ------------------------------------------------------------------------------------------- a capture of the computer

    /// <summary>
    /// The packs of a capture the computer made ( averaged, smoothed, cut out, from a table ): a Capture, or the packs of
    /// a stream where it is too long for one. channel: the place in the Passport of each of its channels.
    /// </summary>
    public static List<(object Pack, ulong First)> Of(Capture c, Func<string, byte> channel, Func<string, int> probe)
    {
        var per = c.Pairs ? 2 : 1;
        var rate = Math.Max(1e-3, c.Rate / per);
        var step = (uint)Math.Max(1, Math.Min(1000, Math.Floor(4e9 / rate)));
        var tick = (uint)Math.Clamp(Math.Round(rate * step), 1, uint.MaxValue);
        var scales = c.Channels.Select(ch =>
        {
            var (low, high) = Measure.Range(ch.Volts);
            var factor = probe(ch.Name);
            // read back, the ends of the codes are the window of the input: that of the capture, where it has one, so that
            // a cut wave is still told; else wider than the samples, which else would read as cut at their own extremes
            var window = ch.Low > -1e8 && ch.High < 1e8;
            var margin = Math.Max((double)Math.Max(high, 0) - Math.Min(low, 0), 0.1) * 0.01;
            var from = (window ? Math.Min(ch.Low, Math.Min(low, 0)) : Math.Min(low, 0) - margin) / factor;
            var to = (window ? Math.Max(ch.High, Math.Max(high, 0)) : Math.Max(high, 0) + margin) / factor;
            var nv = Math.Max(1, Math.Ceiling((to - from) * 1e9 / (window ? 65535 : 65000))); // the last code is the window's top
            var zero = Math.Ceiling(-from * 1e9 / nv); // the code of 0 V
            return (Nv: nv, Zero: zero, Factor: factor);
        }).ToArray();

        List<byte> Codes(int k, int from, int count)
        {
            var list = Bytes(count * 2);
            var bytes = CollectionsMarshal.AsSpan(list);
            var volts = c.Channels[k].Volts;
            var (nv, zero, factor) = scales[k];
            for (var i = 0; i < count; i++)
            {
                var code = (ushort)Math.Clamp(Math.Round(volts[from + i] / factor * 1e9 / nv + zero), 0, 65535);
                (bytes[2 * i], bytes[2 * i + 1]) = ((byte)code, (byte)(code >> 8));
            }
            return list;
        }

        Packs.Slot SlotOf(int k, Packs.SlotKind kind) => Slot(channel(c.Channels[k].Name), kind, scales[k].Nv, scales[k].Zero * 256, scales[k].Factor, 0);
        var lines = c.Logic != null ? Enumerable.Range(0, Math.Min(16, c.LogicLines)).ToList() : [];
        var mask = (ushort)((1 << lines.Count) - 1);

        if (c.Count * 2 <= Packs.@const.MAX_BLOCK_BYTES && c.Lost == null)
        {
            var capture = new Packs.Capture { triggered = c.Triggered };
            var blocks = capture.blocks_new(c.Channels.Count)!;
            var start = -(long)(c.TriggerIndex / per) * step;
            for (var k = 0; k < c.Channels.Count; k++)
            {
                var block = new Packs.Block
                {
                    tick_hz = tick, period = step, start = start, format = Packs.SampleFormat.U16, divisor = 1, _codes = Codes(k, 0, c.Count),
                };
                if (per == 2) // the Min slot takes the lower of each pair, whatever their order in the samples ( Capture.Chain )
                {
                    var codes = MemoryMarshal.Cast<byte, ushort>(CollectionsMarshal.AsSpan(block._codes));
                    for (var i = 0; i + 1 < codes.Length; i += 2)
                        if (codes[i] > codes[i + 1])
                            (codes[i], codes[i + 1]) = (codes[i + 1], codes[i]);
                }
                Slots(n => block.slots_new(n)!, per == 1 ? [SlotOf(k, Packs.SlotKind.Value)] : [SlotOf(k, Packs.SlotKind.Min), SlotOf(k, Packs.SlotKind.Max)]);
                Put(blocks, k, block);
            }
            if (c.Logic != null)
            {
                var states = new ushort[c.Count / per];
                for (var i = 0; i < states.Length; i++)
                    states[i] = c.Logic[i * per];
                capture.lines = new Packs.Lines
                {
                    tick_hz = tick, period = step, start = start, lines = mask, width = 16, samples = (uint)states.Length,
                    _bits = PackLines(states, lines, 16),
                };
            }
            return [(capture, 0)];
        }

        // too long for a Capture: the parts of a stream, the samples that did not come told as Lost
        var list = new List<(object, ulong)>();
        var head = new Packs.StreamStart { tick_hz = tick, period = step, format = Packs.SampleFormat.U16, divisor = 1, lines = mask, width = (byte)(c.Logic != null ? 16 : 0) };
        Slots(n => head.slots_new(n)!, [.. c.Channels.Select((_, k) => SlotOf(k, Packs.SlotKind.Value))]);
        head.tick_hz = (uint)Math.Clamp(Math.Round(c.Rate * step), 1, uint.MaxValue);
        list.Add((head, 0));
        var chunk = Packs.@const.MAX_STREAM_BYTES / 2 / Math.Max(1, c.Channels.Count);
        var done = 0;
        foreach (var (gap, size) in c.Gaps.Append((From: c.Count, Count: 0)))
        {
            for (var at = done; at < gap; at += chunk)
            {
                var n = Math.Min(chunk, gap - at);
                if (c.Channels.Count > 0)
                {
                    var data = Bytes(n * c.Channels.Count * 2);
                    var bytes = CollectionsMarshal.AsSpan(data);
                    for (var k = 0; k < c.Channels.Count; k++)
                    {
                        var codes = CollectionsMarshal.AsSpan(Codes(k, at, n));
                        for (var i = 0; i < n; i++)
                            codes.Slice(2 * i, 2).CopyTo(bytes[((i * c.Channels.Count + k) * 2)..]);
                    }
                    list.Add((new Packs.StreamData { _codes = data }, (ulong)at));
                }
                if (c.Logic != null)
                    list.Add((new Packs.LinesData { _bits = PackLines(c.Logic.AsSpan(at, n), lines, 16) }, (ulong)at));
            }
            if (size > 0)
                list.Add((new Packs.Lost((uint)size), (ulong)gap));
            done = gap + size;
        }
        return list;
    }
}

/// <summary>Writes packs into the bytes of a data file, or of a message to the other viewers.</summary>
internal sealed class DataWriter
{
    readonly DataFile.Connection link = new();
    readonly byte[] buffer = new byte[1 << 16];
    readonly Stream to;

    public DataWriter(Stream to)
    {
        this.to = to;
        link.External(new Offline());
    }

    /// <summary>Packs written before, as they are.</summary>
    public DataWriter Raw(byte[] packs)
    {
        to.Write(packs);
        return this;
    }

    /// <summary>One pack of the connection DataFile; first: its place in the stream, for the packs that have one.</summary>
    public DataWriter Put(object pack, ulong first = 0)
    {
        var queued = pack switch
        {
            Packs.Signature p => DataFile.Actor0.Start.send(p, link),
            Packs.Passport p => DataFile.Actor0.Start.send(p, link),
            Packs.Horizontal p => DataFile.Actor0.Start.send(p, link),
            Packs.Trigger p => DataFile.Actor0.Start.send(p, link),
            Packs.Capture p => DataFile.Actor0.Start.send(p, link),
            Packs.StreamStart p => DataFile.Actor0.Start.send(p, link),
            Packs.StreamData p => DataFile.Actor0.Start.send(p, first, link),
            Packs.LinesData p => DataFile.Actor0.Start.send(p, first, link),
            Packs.Lost p => DataFile.Actor0.Start.send(p, first, link),
            Packs.LogPoints p => DataFile.Actor0.Start.send(p, link),
            Packs.TimeMark p => DataFile.Actor0.Start.send(p, link),
            Packs.Note p => DataFile.Actor0.Start.send(p, link),
            Packs.Problem p => DataFile.Actor0.Start.send(p, link),
            Packs.MeterReading p => DataFile.Actor0.Start.send(p, link),
            Packs.Viewer_.Record p => DataFile.Actor0.Start.send(p, link),
            StopOrder => DataFile.Actor0.Start.send_Viewer_StopRecording(link),
            ListOrder => DataFile.Actor0.Start.send_Viewer_ListRecordings(link),
            Packs.Viewer_.Recording p => DataFile.Actor0.Start.send(p, link),
            Packs.Viewer_.Recordings p => DataFile.Actor0.Start.send(p, link),
            _ => throw new ScopeException($"a {pack.GetType().Name} has no place in a data file"),
        };
        if (!queued)
            throw new ScopeException("a pack can not be written");
        for (int n; 0 < (n = link.transmitter.Read(buffer, 0, buffer.Length));) // taken at once: the queue never holds more than one
            to.Write(buffer, 0, n);
        return this;
    }
}

/// <summary>Data files of the common format of any instrument.</summary>
internal static class DataFiles
{
    /// <summary>A capture as a data file: its packs as they came, else made of its volts. passport: of the instrument it
    /// was taken by; where its channels are not the capture's, the file names the capture's own.</summary>
    public static void Write(Stream to, Capture c, string instrument, string? firmware = null, Packs.Passport? passport = null)
    {
        var known = passport?._channels;
        int At(string name) => known?.FindIndex(s => string.Equals(s.name, name, StringComparison.OrdinalIgnoreCase)) ?? -1;
        var its = passport != null && (c.Raw != null || c.Channels.All(ch => At(ch.Name) >= 0));
        List<(object Pack, ulong First)> items = c.Raw switch
        {
            Packs.Capture pack => [(pack, 0)],
            List<(object Pack, ulong First)> parts => parts,
            _ => Format.Of(c, name => (byte)Math.Max(0, its ? At(name) : c.Channels.FindIndex(x => x.Name == name)), _ => 1),
        };
        if (!its)
        {
            passport = new Packs.Passport();
            var channels = passport.channels_new(c.Channels.Count)!;
            channels.Clear();
            foreach (var channel in c.Channels)
                channels.Add(new Packs.ChannelSpec { name = channel.Name });
        }
        var signature = new Packs.Signature
        {
            magic = Packs.@const.MAGIC, format = Packs.@const.FORMAT, instrument = instrument,
            viewer = "adhocscope, https://adhoc-protocol.github.io/AdHocScope",
        };
        if (firmware != null)
            signature.firmware = firmware;
        var writer = new DataWriter(to).Put(signature).Put(passport!);
        foreach (var (pack, first) in items)
            writer.Put(pack, first);
    }

    /// <summary>What an instrument can, as the file says it, from its constants in the description
    /// ( Viewer.Instruments.X ).</summary>
    public static Packs.Passport PassportOf(Type constants, string? serial = null)
    {
        T Of<T>(string field, T otherwise) => constants.GetField(field)?.GetValue(null) is T value ? value : otherwise;
        static List<T> Fill<T>(Func<int, List<T>?> make, IEnumerable<T> values)
        {
            var all = values.ToList();
            var list = make(all.Count)!;
            list.Clear();
            list.AddRange(all);
            return list;
        }

        var p = new Packs.Passport();
        if (serial != null)
            p.serial = serial;
        var uv = Of<uint[]>("UV_PER_DIV", []);
        Fill(p.channels_new, Of<string[]>("CHANNELS", []).Select(name =>
        {
            var spec = new Packs.ChannelSpec { name = name };
            Fill(spec.uv_per_div_new, uv);
            Fill(spec.probe_tenths_new, Of<uint[]>("PROBE_TENTHS", [10, 100]));
            var couplings = Of<string[]>("COUPLINGS", []);
            var list = spec.couplings_new(couplings.Length)!;
            for (var i = 0; i < couplings.Length; i++)
                list[i] = Enum.Parse<Packs.Coupling>(couplings[i]);
            return spec;
        }));
        Fill(p.lines_new, Of<string[]>("LINES", []));
        Fill(p.ps_per_div_new, Of<ulong[]>("PS_PER_DIV", []));
        p.divisions_x = Of<byte>("DIVISIONS_X", 10);
        p.divisions_y = Of<byte>("DIVISIONS_Y", 8);
        Fill(p.record_lengths_new, Of<uint[]>("RECORD_LENGTHS", []));
        p.max_rate_hz = Of<ulong>("MAX_RATE_HZ", 0);
        p.max_stream_hz = Of<uint>("MAX_STREAM_HZ", 0);
        // a kind the format has no name for ( the Slope trigger of the VDS3102 ) is left out, as the page leaves it
        var types = Of<string[]>("TRIGGER_TYPES", []).Select(name => name is "Width" or "PulseWidth" or "Pulse" ? "PulseLonger" : name)
            .Where(name => Enum.TryParse<Packs.TriggerType>(name, out _)).ToArray();
        var type = p.trigger_types_new(types.Length)!;
        for (var i = 0; i < types.Length; i++)
            type[i] = Enum.Parse<Packs.TriggerType>(types[i]);
        var modes = Of<string[]>("TRIGGER_MODES", []);
        var mode = p.trigger_modes_new(modes.Length)!;
        for (var i = 0; i < modes.Length; i++)
            mode[i] = Enum.Parse<Packs.TriggerMode>(modes[i]);
        var slopes = Of<string[]>("SLOPES", []);
        var slope = p.slopes_new(slopes.Length)!;
        for (var i = 0; i < slopes.Length; i++)
            slope[i] = Enum.Parse<Packs.Slope>(slopes[i]);
        p.trigger_channels = (1u << Of<string[]>("CHANNELS", []).Length) - 1;
        var waveforms = Of<string[]>("WAVEFORMS", []).Where(name => Enum.TryParse<Packs.Waveform>(name, out _)).ToArray();
        if (waveforms.Length > 0)
        {
            var g = new Packs.GeneratorSpec
            {
                name = "Generator", min_mhz = Of<ulong>("GEN_MIN_MHZ", 1000), max_mhz = Of<ulong>("GEN_MAX_MHZ", 0), max_duty_permille = 1000,
                max_amplitude_mv = Of<ushort>("GEN_MAX_AMPLITUDE_MV", 3300),
            };
            var shapes = g.waveforms_new(waveforms.Length)!;
            for (var i = 0; i < waveforms.Length; i++)
                shapes[i] = Enum.Parse<Packs.Waveform>(waveforms[i]);
            Fill(p.generators_new, [g]);
        }
        return p;
    }
}
