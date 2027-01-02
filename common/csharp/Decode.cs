// The words of the bus commands that answer with a summary: keys in, a report out. The decoders are in CanBus.cs,
// Car.cs, BoardBus.cs and Bus.cs.

namespace AdHocScope;

public static class Decode
{
    public static Report Run(Capture c, string command, Func<string> source, Func<string, string?> take)
    {
        double? Number(string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;
        switch (command)
        {
            case "can":
            {
                var src = source();
                var ids = Ids(take("id"));
                var dbc = take("dbc") is { } path ? Dbc.Read(path) : null;
                var read = Bus.CanFrames(c, src, Number("bitrate", 'f'), Number("dbitrate", 'f'), (Number("sp", '%') ?? 70) / 100);
                return Bus.CanReport(c, src, read, Filters.Read(take), ids, dbc);
            }
            case "lin":
            {
                var src = source();
                var ids = Ids(take("id"));
                return Lin(c, src, Filters.Read(take), ids);
            }
            case "kline":
            {
                var src = source();
                var read = Bus.KLineRead(c, src, Number("baud", 'f'));
                var ask = Filters.Read(take);
                var head = $"{src} K-line {Units.Si(read.Baud, "Bd")}";
                var faulty = read.Frames.Count(f => f.Fault != null);
                if (ask.Any || ask.List || ask.Limit != null)
                    return Bus.Digest(c, head, read.Frames, ask);
                var report = new Report().Line($"{head}: {read.Frames.Length} frames, {faulty} with faults");
                foreach (var line in read.Init)
                    report.Line("  " + line);
                Bus.Faults(report, c, read.Frames);
                if (read.Messages.Length > 0)
                    report.Line(Bus.Diagnostics(c, "diagnostics", read.Messages, ask).ToString());
                else if (read.Frames.Length > 0)
                    Bus.Lines(report, c, read.Frames, 12);
                return report;
            }
            case "j1850":
            {
                var src = source();
                var (pwm, frames) = Bus.J1850(c, src, take("mode")?.ToLowerInvariant());
                return Keyed(c, $"{src} J1850 {(pwm ? "PWM 41.6 kbit/s" : "VPW 10.4 kbit/s")}", frames, 3, "header", Filters.Read(take), $"diagnostic messages: ob {src}");
            }
            case "sent":
            {
                var src = source();
                var read = Bus.Sent(c, src, Number("tick", 's'));
                return Sent(c, src, read, Filters.Read(take));
            }
            case "psi5":
            {
                var src = source();
                var (rate, bits, crc, frames) = Bus.Psi5(c, src, Number("baud", 'f'), (int?)Number("bits", 'n'), take("check")?.ToLowerInvariant());
                return Bus.Digest(c, $"{src} PSI5 {Units.Si(rate, "bit/s")}, {bits} data bits, {(crc ? "CRC3" : "parity")}", frames, Filters.Read(take), _ => "data");
            }
            case "pwm":
            {
                var src = source();
                var low = take("low") is "on" or "1";
                var tolerance = (Number("tol", '%') ?? 2) / 100;
                var (states, duty, frequency) = Bus.Pwm(c, src, low, tolerance);
                // the gap of a crankshaft wheel is no dropout
                var wheel = states.Any(s => s.Note != null) ? Vehicle.Wheeled(c, src) : null;
                if (wheel != null)
                    states = [.. states.Select(s => wheel.Within(s.From, s.To) ? s with { Note = null } : s)];
                var report = Pwm(c, src, low, states, duty, frequency, Filters.Read(take));
                return wheel == null ? report : report.Line(wheel.Told(src));
            }
            case "obd":
            {
                var src = source();
                return Obd(c, src, take("bus")?.ToLowerInvariant(), Number("bitrate", 'f'), Number("baud", 'f'), Ids(take("id")), Filters.Read(take));
            }
            case "smbus":
            {
                string Need(string key) => take(key)?.ToLowerInvariant() ?? throw new ScopeException($"pm: give {key}=", "scl= and sda= : d1, ch1 ...");
                var scl = Need("scl");
                var sda = Need("sda");
                return Bus.SmBusReport(c, scl, sda, take("chip")?.ToLowerInvariant(), Filters.Read(take));
            }
            case "usbpd":
            {
                var src = source();
                return Bus.UsbPdReport(c, src, Filters.Read(take));
            }
            case "cec":
            {
                var src = source();
                return Bus.Digest(c, $"{src} HDMI CEC", Bus.Cec(c, src), Filters.Read(take));
            }
            case "flexray":
            {
                var src = source();
                return Bus.FlexRayReport(c, src, Number("baud", 'f'), Filters.Read(take));
            }
            case "onewire":
            {
                var src = source();
                return Bus.Digest(c, $"{src} 1-wire", Bus.OneWire(c, src), Filters.Read(take));
            }
            case "ir":
            {
                var src = source();
                return Bus.Digest(c, $"{src} IR NEC", Bus.Nec(c, src), Filters.Read(take));
            }
            case "ws2812":
            {
                var src = source();
                return Bus.Digest(c, $"{src} WS2812", Bus.Ws2812(c, src), Filters.Read(take), _ => "frames", 12);
            }
            case "dmx":
            {
                var src = source();
                return Bus.DmxReport(c, src, take("ch"), Filters.Read(take));
            }
            default:
            {
                var src = source();
                return Bus.Digest(c, $"{src} 10BASE-T", Bus.Ethernet(c, src), Filters.Read(take), t => string.Join(' ', t.Split(' ').Take(3)), 20);
            }
        }
    }

    // id=7E8,7E0 : identifiers in hex
    static uint[]? Ids(string? text)
    {
        if (text == null)
            return null;
        return [.. text.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t =>
            uint.TryParse(t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? t[2..] : t, System.Globalization.NumberStyles.HexNumber, null, out var id)
                ? id : throw new ScopeException($"id={text}: {t} is not a hex identifier", "for example id=7E8 or id=0C9,3E9"))];
    }

    static Report Lin(Capture c, string source, Filters ask, uint[]? ids)
    {
        var (baud, all) = Bus.LinFrames(c, source);
        var frames = ids == null ? all : [.. all.Where(f => ids.Contains((uint)f.Id))];
        var head = $"{source} LIN" + (baud > 0 ? " " + Units.Si(baud, "Bd") : "");
        var units = frames.Select(f => f.Unit).ToList();
        if (all.Count(f => f.Fault == null) >= 3)
            Facts.Keep("LIN bit rate", Units.Si(baud, "Bd"), $"{source} of {c.Name}");
        if (ask.Any || ask.List || ask.Limit != null)
            return Bus.Digest(c, head, units, ask);
        var faulty = frames.Count(f => f.Fault != null);
        var report = new Report().Line($"{head}: {frames.Length} frames, {faulty} with faults{(frames.Length > 1 ? ", " + Bus.Pace(c, [.. frames.Select(f => f.From)]) : "")}");
        if (frames.Length == 0)
            return all.Length > 0 ? report.Line("none with these ids")
                : report.Inconclusive($"no break followed by a sync byte 55: nothing is said of the bus - the source, the 12 V bus itself or RXD of the transceiver, a longer record ( a frame is 10 ms at 19200: ln {source} take )");
        Bus.Faults(report, c, units);
        report.Line("id  frames len  last data, checksum, what moves, pace");
        foreach (var g in frames.Where(f => f.Id >= 0).GroupBy(f => f.Id).OrderBy(g => g.Key).Take(64))
        {
            var good = g.Where(f => f.Fault == null).ToList();
            var silent = g.Count(f => f.Fault == "no slave answered");
            var last = good.Count > 0 ? good[^1] : g.Last();
            var moving = Bus.Moving([.. good.Select(f => f.Data)]);
            var pace = Bus.Pace(c, [.. g.Select(f => f.From)]);
            report.Line($"{g.Key:X2}  {g.Count(),6} {last.Data.Length,3}  {(good.Count == 0 ? silent == g.Count() ? "no slave answers" : g.Last(f => f.Fault != "no slave answered").Fault : Bus.Hex(last.Data))}" +
                        $"{(last.Sum.Length > 0 ? " " + last.Sum : "")}{(moving.Length > 0 ? $"   [{moving}]" : good.Count > 1 ? "   [constant]" : "")}" +
                        $"{(silent > 0 && good.Count > 0 ? $"   {silent} unanswered" : "")}{(pace.Length > 0 ? "   " + pace : "")}{(g.Key is 0x3C or 0x3D ? "   diagnostic frame" : "")}");
        }
        if (frames.Any(f => f.Id is 0x3C or 0x3D))
            report.Line($"diagnostic frames among them: ob {source} bus=lin");
        return report.Line("frames one by one: list=on; one id: id=10; since= until= grep= errors=on");
    }

    // frames of a bus by the first bytes of each: how often, the last data, what moves
    static Report Keyed(Capture c, string head, Decoded[] frames, int key, string named, Filters ask, string? also)
    {
        if (ask.Any || ask.List || ask.Limit != null || frames.Length <= 24)
        {
            var listed = Bus.Digest(c, head, frames, ask);
            return also != null && frames.Length > 0 ? listed.Line(also) : listed;
        }
        var report = new Report().Line($"{head}: {frames.Length} frames, {frames.Count(f => f.Fault != null)} with faults, {Bus.Pace(c, [.. frames.Select(f => f.From)])}");
        Bus.Faults(report, c, frames);
        report.Line($"{named}, frames, last data, what moves, pace");
        foreach (var g in frames.Where(f => f.Fault == null && f.Bytes!.Length > key).GroupBy(f => Bus.Hex(f.Bytes!.Take(key))).OrderBy(g => g.Key).Take(48))
        {
            var data = g.Select(f => f.Bytes![key..^1]).ToList();
            var moving = Bus.Moving(data);
            var pace = Bus.Pace(c, [.. g.Select(f => f.From)]);
            report.Line($"{g.Key}  {g.Count(),6}  {Bus.Hex(data[^1], 16)}{(moving.Length > 0 ? $"   [{moving}]" : data.Count > 1 ? "   [constant]" : "")}{(pace.Length > 0 ? "   " + pace : "")}");
        }
        if (also != null)
            report.Line(also);
        return report.Line("frames one by one: list=on; since= until= grep= errors=on");
    }

    static Report Sent(Capture c, string source, SentRead read, Filters ask)
    {
        var good = read.Frames.Where(f => f.Good).ToList();
        var head = $"{source} SENT, tick {Units.Si(read.Tick, "s", 3)}, {read.Nibbles} data nibbles{(read.Pause ? ", pause pulse" : "")}{(read.Legacy ? ", legacy CRC" : "")}";
        var units = read.Frames.Select(f => new Decoded(f.From, f.To,
            f.Data.Length == 0 ? "a nibble out of 12..27 ticks" : $"status {f.Status:X} data {string.Concat(f.Data.Select(n => n.ToString("X")))}{(read.Nibbles == 6 ? $" = {Fast(f.Data).First} {Fast(f.Data).Second}" : "")}",
            f.Good ? null : f.Data.Length == 0 ? "a nibble out of range" : "CRC wrong")).ToList();
        if (ask.Any || ask.List || ask.Limit != null)
            return Bus.Digest(c, head, units, ask);
        var report = new Report().Line($"{head}: {read.Frames.Length} messages, {read.Frames.Length - good.Count} bad{(read.Frames.Length > 1 ? ", " + Bus.Pace(c, [.. read.Frames.Select(f => f.From)]) : "")}");
        if (read.Frames.Length == 0)
            return report.Line("no whole message: a longer record");
        Bus.Faults(report, c, units);
        var drift = read.Frames.Select(f => f.Tick / read.Tick - 1).ToList();
        report.Line($"tick of the sensor varies {Units.Fixed(drift.Min() * 100, 1)}..{Units.Fixed(drift.Max() * 100, 1)}% ( 20% is allowed )");
        if (good.Count == 0)
            return report;
        report.Line($"status nibble: {string.Join(' ', good.Select(f => f.Status & 3).Distinct().Select(s => s == 0 ? "ok" : $"error bits {s}"))}");
        if (read.Nibbles == 6)
        {
            void Signal(string name, Func<SentFrame, int> value)
            {
                var v = good.Select(value).ToList();
                report.Line($"{name}: last {v[^1]}, {v.Min()}..{v.Max()}, mean {Units.Fixed(v.Average(), 1)} ( 0..4095 )");
            }
            Signal("signal 1 ( nibbles 1-3 )", f => Fast(f.Data).First);
            Signal("signal 2 ( nibbles 4-6, low first )", f => Fast(f.Data).Second);
            report.Line("the split into two signals is that of a throttle sensor; other sensors put the 24 bits together otherwise");
        }
        else
        {
            var v = good.Select(f => f.Data.Aggregate(0L, (a, n) => a << 4 | n)).ToList();
            report.Line($"data: last {v[^1]}, {v.Min()}..{v.Max()}");
        }
        if (read.Slow.Count > 0)
            report.Line("slow channel: " + string.Join(", ", read.Slow.Distinct().Take(16)));
        return report.Line("messages one by one: list=on; since= until= errors=on");

        static (int First, int Second) Fast(byte[] d) => d.Length == 6 ? (d[0] << 8 | d[1] << 4 | d[2], d[5] << 8 | d[4] << 4 | d[3]) : (0, 0);
    }

    static Report Pwm(Capture c, string source, bool low, PwmState[] states, double[] duty, double[] frequency, Filters ask)
    {
        string F(double x) => Units.Si(x, "Hz", 4);
        string D(double x) => Units.Fixed(x, 1) + "%";
        var units = states.Select(s => new Decoded(s.From, s.To, $"{F(s.Frequency)} duty {D(s.Duty)}, {s.Periods} periods over {Units.Si((s.To - s.From) / c.Rate, "s", 3)}", s.Note)).ToList();
        var head = $"{source} PWM{(low ? " ( active low )" : "")}";
        if (ask.Any || ask.List || ask.Limit != null)
            return Bus.Digest(c, head + ", states", units, ask);
        var sorted = frequency.Order().ToArray();
        var report = new Report().Line($"{head}: {duty.Length} periods, {F(sorted[sorted.Length / 2])} ( {F(sorted[0])}..{F(sorted[^1])} ), duty {D(duty.Average())} mean ( {D(duty.Min())}..{D(duty.Max())} ), " +
                                       $"{states.Length} states");
        Bus.Faults(report, c, units);
        if (states.Length <= 24)
            Bus.Lines(report, c, units, 24);
        else
        {
            report.Line($"the duty keeps changing ( a modulated signal ): m {source}/duty and wv {source}/duty show it over time; the first and last states:");
            Bus.Lines(report, c, [.. units.Take(6)], 6);
            Bus.Lines(report, c, [.. units.TakeLast(6)], 6);
            report.Line("list=on limit= shows them all");
        }
        return report;
    }

    // the diagnostic messages of whatever bus is on the line: CAN, the K-line, J1850, LIN; J1939 by its groups
    static Report Obd(Capture c, string source, string? bus, double? bitrate, double? baud, uint[]? ids, Filters ask)
    {
        var tried = new List<string>();
        if (bus is null or "can" or "ca")
        {
            try
            {
                var read = Bus.CanFrames(c, source, bitrate);
                var good = read.Frames.Count(f => f.Fault == null || f.Fault.StartsWith("no ack"));
                if (good > 0 && (bus != null || good * 2 > read.Frames.Length))
                {
                    var head = $"{source} CAN {Units.Si(read.Rate, "bit/s")}";
                    var messages = Bus.IsoTp(read.Frames, ids == null ? null : f => ids.Contains(f.Id));
                    // extended identifiers and nothing of ISO 15765: a J1939 network
                    return messages.Count == 0 && ids == null && read.Frames.Count(f => f.Extended) * 2 > read.Frames.Length
                        ? Bus.J1939(c, head + " J1939", read.Frames, ask)
                        : Bus.Diagnostics(c, head, messages, ask);
                }
                tried.Add($"CAN: {good} sound frames");
            }
            catch (ScopeException e) when (bus == null)
            {
                tried.Add("CAN: " + e.Message.Split('\n')[0]);
            }
        }
        if (bus is null or "kline" or "kl")
        {
            try
            {
                var read = Bus.KLineRead(c, source, baud);
                if (read.Messages.Length > 0 || bus != null)
                    return Bus.Diagnostics(c, $"{source} K-line {Units.Si(read.Baud, "Bd")}", read.Messages, ask);
                tried.Add("K-line: no frame");
            }
            catch (ScopeException e) when (bus == null)
            {
                tried.Add("K-line: " + e.Message.Split('\n')[0]);
            }
        }
        if (bus is null or "j1850" or "j8")
        {
            try
            {
                var (pwm, frames) = Bus.J1850(c, source);
                var messages = Bus.J1850Messages(frames);
                if (messages.Count > 0 || bus != null)
                    return Bus.Diagnostics(c, $"{source} J1850 {(pwm ? "PWM" : "VPW")}", messages, ask);
                tried.Add("J1850: no frame");
            }
            catch (ScopeException e) when (bus == null)
            {
                tried.Add("J1850: " + e.Message.Split('\n')[0]);
            }
        }
        if (bus is "lin" or "ln")
        {
            var (baud2, frames) = Bus.LinFrames(c, source);
            return Bus.Diagnostics(c, $"{source} LIN {Units.Si(baud2, "Bd")}", Bus.LinDiagnostics(frames), ask);
        }
        if (bus is not (null or "can" or "ca" or "kline" or "kl" or "j1850" or "j8"))
            throw new ScopeException($"ob: bus={bus}?", "bus=can|kl|j8|ln, or without it: found");
        throw new ScopeException($"ob: no diagnostic bus found on {source} ( {string.Join("; ", tried)} )",
            "OBD socket: CAN pins 6, 14 ( ch1-ch2 ), K-line 7, J1850 2; or bus= bitrate= baud=");
    }
}
