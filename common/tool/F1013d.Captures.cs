// The captures of the 1013D: Arm asks for one with the settings as they are, Force fires its trigger, a Frame answers.
// The instrument sends the readings of its two converter cores untouched; here they become the pack of the common format,
// every core in a slot of its own with its correction, and that becomes volts and time. Segments and averaging keep
// several captures in the instrument and hand them out one by one.

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.FNIRSI1013D_;
using L = org.unirail.AdHocScope.FNIRSI1013DLink;
using On = org.unirail.AdHocScope.FNIRSI1013DLink.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI1013D;

namespace AdHocScope;

/// <summary>One segment of a segmented capture: seconds since Arm and whether a trigger began it.</summary>
public sealed record SegmentTime(double Seconds, bool Triggered);

public sealed partial class F1013d
{
    D.Frame? frame;
    uint sequence;                                                // the number of the capture of `frame`
    D.Segments? segments;
    Action<D.Frame, uint>? framed;                                // every capture, on the thread of the link, under gate
    /// <summary>The ADC code a logic line was cut at, as the last capture told it: the trigger takes it.</summary>
    readonly byte?[] thresholds = new byte?[2];

    static void RegisterCaptures()
    {
        On.FNIRSI1013D_Frame.handlers += (p, header, c, _) =>
        {
            var number = header.capture_sequence(); // a header lives only during the call
            c.Owner?.Heard(p.__id, o => o.Got(p, number));
        };
        On.FNIRSI1013D_Segments.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.segments = p);
    }

    void Got(D.Frame p, uint number)
    {
        if (p.capture == null || (p._ch1 == null || p.scaling1 == null) && (p._ch2 == null || p.scaling2 == null))
            return; // nothing in it: both inputs are off
        (frame, sequence) = (p, number);
        if (p.scaling1 is { } one) scaling[0] = one;
        if (p.scaling2 is { } two) scaling[1] = two;
        if (p.level1_hasValue) thresholds[0] = p.level1;
        if (p.level2_hasValue) thresholds[1] = p.level2;
        framed?.Invoke(p, number);
    }

    // ------------------------------------------------------------------------------------------- arm

    /// <summary>The instrument's own acquisition ( RUN ) stands still for a capture of the computer.</summary>
    void Halt()
    {
        if (!Trigger.running)
            return;
        Order(D.Done.Action.Stop, c => L.Actor0.Start.send_Stop(c));
        Trigger.running = false;
    }

    void CaptureOfOne()
    {
        Connect();
        if (Sequence.mode != D.SequenceMode.Off)
            Change(new D.Sequence { mode = D.SequenceMode.Off });
    }

    /// <summary>Arm and the pack that answers it; false: none within the time, and the capture is given up.</summary>
    bool Arm(int answer, double milliseconds, bool force, string what)
    {
        Halt();
        int seen = Count(answer), failed = problems;
        bool Came() => heard.GetValueOrDefault(answer) > seen;
        Send(c => L.Actor0.Start.send_FNIRSI1013D_Arm(c));
        if (force && !Wait(() => Came() || problems > failed, 60))
        {
            var answers = Count(D.Done.__id_);
            var before = problems;
            Send(c => L.Actor0.Start.send_Force(c));
            // a capture that triggered by itself meanwhile takes no Force: that is no fault
            Wait(() => heard.GetValueOrDefault(D.Done.__id_) > answers || problems > before, 1000);
            if (problems > before && seen < Count(answer))
                failed = problems;
        }
        var came = Wait(() => Came() || problems > failed, milliseconds);
        if (came && !Came())
            throw Refused(what, problem);
        if (!came)
            Stop(); // a sequence that is stopped ends with what it holds
        return came;
    }

    /// <summary>Gives up the running capture or stream. Through a gateway: it ends a stream the recorder takes, too.</summary>
    public void Stop() => Order(D.Done.Action.Stop, c => L.Actor0.Start.send_Stop(c));

    double RecordSeconds => Samples / Rate;

    D.Frame Held()
    {
        lock (gate)
            return frame!;
    }

    protected override Capture? Take(double waitSeconds)
    {
        CaptureOfOne();
        return Arm(D.Frame.__id_, (waitSeconds + RecordSeconds) * 1000 + 500, false, "capture") ? ToCapture(Held(), sequence) : null;
    }

    protected override Capture Force()
    {
        CaptureOfOne();
        return Arm(D.Frame.__id_, RecordSeconds * 1000 + 3000, true, "capture") ? ToCapture(Held(), sequence) :
            throw new ScopeException("no capture from the instrument", "see: s; then: rs");
    }

    // a capture only to learn the scale of the inputs: a long record is made short for it
    void ForceShort()
    {
        var was = Samples;
        var pre = Pretrigger;
        var shorten = RecordSeconds > 0.5 && was > MinSamples;
        if (shorten)
            Change(new D.Trigger { samples = MinSamples, pretrigger = MinSamples / 2 });
        try
        {
            Force();
        }
        finally
        {
            if (shorten)
                Change(new D.Trigger { samples = (ushort)was, pretrigger = (ushort)pre });
        }
    }

    byte ThresholdOf(int channel)
    {
        if (thresholds[channel] is null)
            ForceShort();
        return thresholds[channel] ?? throw new ScopeException($"d{channel} is not a logic line", $"ch {channel + 1} mode=logic");
    }

    /// <summary>
    /// The capture the instrument's own acquisition holds, as its screen shows it: nothing is armed and RUN stays.
    /// null: the instrument gave none within the time.
    /// </summary>
    public Capture? Peek(double waitSeconds = 1)
    {
        Connect();
        var seen = Count(D.Frame.__id_);
        var was = Subscription.frames_hasValue && Subscription.frames;
        Subscribe(new D.Subscription { frames = true });
        try
        {
            return Wait(() => heard.GetValueOrDefault(D.Frame.__id_) > seen, waitSeconds * 1000) ? Keep(ToCapture(Held(), sequence)) : null;
        }
        finally
        {
            if (broken == null && !was)
                Subscribe(new D.Subscription { frames = false });
        }
    }

    // ------------------------------------------------------------------------------------------- sequences

    /// <summary>
    /// count captures one after another in the memory of the instrument ( segments ), each 2^slot words. The times of
    /// their triggers; read one with Segment(i). circular: goes round until the wait ends.
    /// </summary>
    public SegmentTime[] Segments(int count, int? slot = null, bool circular = false, double? holdoffSeconds = null, double wait = 3)
    {
        Connect();
        if (count is < 1 or > 2048)
            throw new ScopeException($"bad count={count}", "1 .. 2048, the list holds 256");
        // the slot is named: the instrument would otherwise keep the last one. The smallest 2^m words that hold a record
        var words = (Filtered(Horizontal.filter) ? Samples : (Samples + 1) / 2) + 2;
        var m = 5;
        while (m < 12 && 1 << m < words)
            m++;
        if (slot == null && count > 8192 >> m && !circular)
            throw new ScopeException($"{count} segments of {Samples} samples do not fit the memory of 8192 words", $"at most {8192 >> m} of this length; for more set a shorter len=");
        var q = new D.Sequence { mode = D.SequenceMode.Segments, count = (ushort)count, circular = circular, slot = (byte)Math.Clamp(slot ?? m, 5, 12) };
        if (holdoffSeconds is { } h)
            q.holdoff = (uint)Math.Clamp(Math.Round(h * 1e9), 0, uint.MaxValue - 1);
        try
        {
            Change(q);
        }
        catch (ScopeException) when (problem == D.Problem.Code.BadArgument)
        {
            throw new ScopeException($"{count} segments of {Samples} samples do not fit the memory of 8192 words ( 2 samples each, 1 with a filter )", "fewer count=, a shorter record ( len= ), or a larger slot=");
        }
        var seen = Count(D.Segments.__id_);
        if (!Arm(D.Segments.__id_, wait * 1000, false, "segments") && !Wait(() => heard.GetValueOrDefault(D.Segments.__id_) > seen, 3000))
            throw new ScopeException("no segments came", "is there a trigger? trig=auto, or a level inside the signal");
        lock (gate)
            return [.. (segments!._segments ?? []).Select(x => new SegmentTime(x.time / Clock, x.triggered))];
    }

    /// <summary>The sum of `records` captures as one capture of their mean; positions: that many such sums along the record.</summary>
    public Capture Average(int records, int positions = 1, double wait = 5)
    {
        Connect();
        if (records is < 1 or > 65536 || positions is < 1 or > 2048)
            throw new ScopeException("bad average", "records 1 .. 65536, positions 1 .. 2048");
        try
        {
            Change(new D.Sequence { mode = D.SequenceMode.Average, records = (uint)records, count = (ushort)positions });
        }
        catch (ScopeException) when (problem == D.Problem.Code.BadArgument)
        {
            throw new ScopeException($"an average of {Samples} samples x {positions} positions does not fit", "len at most 4000 ( 2000 with a filter ), and positions x len within that: set len=");
        }
        var seen = Count(D.Frame.__id_);
        if (!Arm(D.Frame.__id_, wait * 1000, false, "average") && !Wait(() => heard.GetValueOrDefault(D.Frame.__id_) > seen, 3000))
            throw new ScopeException("no average came", "is there a trigger? fewer records, or wait longer");
        return Keep(ToCapture(Held(), sequence));
    }

    /// <summary>One record of the last Segments or Average: the segment of that number, or the averaging position.</summary>
    public Capture Segment(int number)
    {
        Connect();
        var p = new D.ReadSegment { segment = (ushort)Math.Clamp(number, 0, ushort.MaxValue) };
        try
        {
            Ask(D.Frame.__id_, c => L.Actor0.Start.send(p, c), $"segment {number}");
        }
        catch (ScopeException) when (problem is D.Problem.Code.BadArgument)
        {
            throw new ScopeException($"there is no segment {number}", "the list of segments tells how many");
        }
        catch (ScopeException) when (problem is D.Problem.Code.WrongState)
        {
            throw new ScopeException($"segment {number}: no segmented capture or average is held", "take one first: gs count=10, or av 64");
        }
        return Keep(ToCapture(Held(), sequence));
    }

    // ------------------------------------------------------------------------------------------- a Frame as the common format

    /// <summary>A Frame as the pack of the common format, and that as volts and time.</summary>
    Capture ToCapture(D.Frame f, uint number)
    {
        var cap = f.capture!;
        var layout = f.layout;
        var peak = layout == D.Layout.Peak;
        var records = cap.records == 0 ? 1u : cap.records;
        var iv = cap.sample_interval == 0 ? 1u : cap.sample_interval;
        var start = -(long)cap.pretrigger * iv;

        var blocks = new List<Packs.Block>(2);
        var windows = new (double Low, double High)[2];
        var states = Array.Empty<ushort>();
        var mask = 0u;
        var words = new List<string>();
        if (cap.filter != D.Filter.Off)
            words.Add("filter=" + Filters[(int)cap.filter]);
        if (records > 1)
            words.Add($"average={records}");
        if (cap.segment_hasValue)
            words.Add(records > 1 ? $"position={cap.segment}" : $"segment={cap.segment}");

        for (var channel = 0; channel < 2; channel++)
        {
            var data = channel == 0 ? f._ch1 : f._ch2;
            var scale = channel == 0 ? f.scaling1 : f.scaling2;
            if (data == null || scale == null)
                continue;
            var raw = CollectionsMarshal.AsSpan(data);
            if (scale.clipped)
                words.Add($"ch{channel + 1} CLIPPED");

            if ((f.lines >> channel & 1) != 0) // a logic line: a bit a sample
            {
                var bits = Math.Min(cap.samples > 0 ? cap.samples : raw.Length * 8, raw.Length * 8);
                if (bits > states.Length)
                    Array.Resize(ref states, bits);
                for (var i = 0; i < bits; i++)
                    states[i] |= (ushort)((raw[i >> 3] >> (i & 7) & 1) << channel);
                mask |= 1u << channel;
                words.Add($"d{channel}=ch{channel + 1}");
                continue;
            }

            var sum = layout is D.Layout.Sum16 or D.Layout.Sum32 ? records : 1u;
            var top = layout is D.Layout.Raw8 or D.Layout.Peak or D.Layout.Sum16 ? 255u : 65535u; // the full scale of a reading
            var block = new Packs.Block
            {
                tick_hz = (uint)Clock, period = 2 * iv, start = start, divisor = sum,
                format = layout switch
                {
                    D.Layout.Raw8 or D.Layout.Peak => Packs.SampleFormat.U8,
                    D.Layout.Sum32 => Packs.SampleFormat.U32,
                    _ => Packs.SampleFormat.U16,
                },
                _codes = Codes(raw, layout, scale.invert, top * sum),
            };
            var u = scale.uv_per_code_q8 / 256e6;
            var slots = block.slots_new(peak ? 4 : 2)!;
            slots.Clear();
            for (var core = 0; core < 2; core++) // the cores take turns, each with its own correction
            {
                var adc = core == 0 ? scale.even : scale.odd;
                var g = adc.gain / 16777216.0;
                var zero = (scale.zero_q8 / 256.0 - adc.offset / 65536.0) / g; // the reading of 0 V
                if (scale.invert)
                    zero = top - zero;
                var slot = new Packs.Slot
                {
                    channel = (byte)channel, kind = peak ? Packs.SlotKind.Min : Packs.SlotKind.Value, nv_per_code = (uint)Math.Round(g * u * 1e9),
                    zero_q8 = (int)Math.Round(zero * 256), probe_tenths = Constants.PROBE_TENTHS[(int)scale.probe], delay = (int)(core * iv),
                };
                slots.Add(slot);
                if (peak)
                    slots.Add(new Packs.Slot
                    {
                        channel = slot.channel, kind = Packs.SlotKind.Max, nv_per_code = slot.nv_per_code, zero_q8 = slot.zero_q8,
                        probe_tenths = slot.probe_tenths, delay = slot.delay,
                    });
            }
            blocks.Add(block);
            windows[channel] = Window(scale);
        }

        var pack = new Packs.Capture { triggered = cap.triggered, record = number };
        if (blocks.Count > 0)
        {
            var list = pack.blocks_new(blocks.Count)!;
            list.Clear();
            list.AddRange(blocks);
        }
        if (mask != 0)
        {
            List<int> pins = [.. Enumerable.Range(0, 2).Where(n => (mask >> n & 1) != 0)];
            pack.lines = new Packs.Lines
            {
                tick_hz = (uint)Clock, period = iv, start = start, lines = mask, width = (byte)pins.Count, samples = (uint)states.Length,
                _bits = Format.PackLines(states, pins, pins.Count),
            };
        }

        var c = CommonFile.Of(pack);
        // the ends of the converter, not of the format of the numbers
        for (var i = 0; i < c.Channels.Count; i++)
        {
            var (low, high) = windows[c.Channels[i].Name == "ch2" ? 1 : 0];
            c.Channels[i] = c.Channels[i] with { Low = low, High = high };
        }
        var mode = mask != 0 ? blocks.Count == 0 ? "logic" : "one logic=on" :
            words.Count == 0 ? "" : blocks.Count == 2 ? "both" : f._ch1 != null ? "one" : "ch2";
        c.Mode = string.Join(' ', mode.Length > 0 ? [mode, .. words] : words);
        return c;
    }

    /// <summary>
    /// The readings of a channel as the block holds them: as they came; of a peak detector the lower of the two readings of
    /// an instant first; inverted: top - reading.
    /// </summary>
    static List<byte> Codes(ReadOnlySpan<byte> raw, D.Layout layout, bool invert, uint top)
    {
        var codes = new List<byte>(raw.Length);
        CollectionsMarshal.SetCount(codes, raw.Length);
        var to = CollectionsMarshal.AsSpan(codes);
        raw.CopyTo(to);
        if (invert)
            switch (layout)
            {
                case D.Layout.Raw8 or D.Layout.Peak:
                    foreach (ref var x in to)
                        x = (byte)(255 - x);
                    break;
                case D.Layout.Sum32:
                    foreach (ref var x in MemoryMarshal.Cast<byte, uint>(to))
                        x = top - x;
                    break;
                default:
                    foreach (ref var x in MemoryMarshal.Cast<byte, ushort>(to))
                        x = (ushort)(top - x);
                    break;
            }
        if (layout == D.Layout.Peak)
            for (var i = 0; i + 1 < to.Length; i += 2)
                if (to[i] > to[i + 1])
                    (to[i], to[i + 1]) = (to[i + 1], to[i]);
        return codes;
    }
}
