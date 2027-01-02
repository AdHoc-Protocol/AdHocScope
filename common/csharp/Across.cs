// The commands over a whole recording and over a diagnosis: what a single capture can not tell. The manual of them is
// DIAGNOSIS.md beside this file: help diagnosis.
//   history   what a recording holds
//   trend     how a source goes over the time, and every stretch outside its limits
//   packets   every message of a bus over the recording, filtered and counted
//   <analysis> rec=   a check, a search or rules run over every capture of the recording
//   probe     one point of a board against its limits; probes - all of them, and the next one to measure

using System.Globalization;
using System.Text;

namespace AdHocScope;

static class Across
{
    public static bool Is(string command) => command is "history" or "trend" or "packets" or "probe" or "probes";

    // ------------------------------------------------------------------------------------------- history, trend

    public static string Summary(History h)
    {
        var text = new StringBuilder(h.ToString());
        foreach (var name in h.Inputs)
        {
            var bins = h.Bins(name, 64, 0, h.Seconds + 1e-9);
            if (bins.Count == 0)
                continue;
            var lo = bins.Where(b => b.Samples > 0).Min(b => b.Min);
            var hi = bins.Where(b => b.Samples > 0).Max(b => b.Max);
            if (hi - lo < 0.01)
                (lo, hi) = (lo - 0.005, hi + 0.005);
            var width = h.Seconds / 64;
            string Row(Func<Bin, double> value)
            {
                var row = new char[64];
                Array.Fill(row, ' ');
                foreach (var b in bins)
                    if (b.Samples > 0)
                        row[Math.Clamp((int)(b.From / width + 0.5), 0, 63)] = (char)('0' + Math.Clamp((int)Math.Round((value(b) - lo) / (hi - lo) * 9), 0, 9));
                return new string(row);
            }

            text.Append($"\n{name} over the whole, {Units.Si(width, "s", 3)}/col, 0={Units.Volts(lo)} 9={Units.Volts(hi)} ( blank: not recorded )");
            text.Append($"\nmax {Row(b => b.Max)}\nmin {Row(b => b.Min)}");
        }
        return text.ToString();
    }

    static double Nice(double seconds)
    {
        var scale = Math.Pow(10, Math.Floor(Math.Log10(seconds)));
        var lead = seconds / scale;
        return (lead <= 1 ? 1 : lead <= 2 ? 2 : lead <= 5 ? 5 : 10) * scale;
    }

    static readonly string[] PerCycle = ["freq", "period", "duty", "high", "low"];

    /// <summary>One number per cycle of a two level signal: its moment and value.</summary>
    static List<(double At, double Value)> Cycles(History h, string source, string what)
    {
        var all = new List<(double, double)>();
        foreach (var (_, c) in h.Walk())
        {
            var v = c[source];
            // a capture too coarse for the signal has no cycles to count
            if (!Digital.Moves(v) || c.Faster(v))
                continue;
            var d = Digital.Of(v);
            var edges = d.Edges;
            for (var i = 0; i < edges.Count; i++)
            {
                var rise = d.At(edges[i] + 0.01);
                if (what is "high" or "low")
                {
                    if (rise == (what == "high") && i + 1 < edges.Count)
                        all.Add((c.Time(edges[i]), (edges[i + 1] - edges[i]) / c.Rate));
                }
                else if (rise && i + 2 < edges.Count)
                {
                    var period = (edges[i + 2] - edges[i]) / c.Rate;
                    all.Add((c.Time(edges[i]), what == "period" ? period : what == "freq" ? 1 / period : 100 * (edges[i + 1] - edges[i]) / c.Rate / period));
                }
            }
        }
        return all;
    }

    /// <summary>Steps that follow one another with the same figures, as one row: what stands still takes one line.</summary>
    static List<(Bin Bin, bool Several)> Alike(List<Bin> bins, (double Low, double High)? limits)
    {
        var seen = bins.Where(b => b.Samples > 0).ToList();
        var near = seen.Count == 0 ? 0 : 0.03 * (seen.Max(b => b.Max) - seen.Min(b => b.Min));
        bool Out(Bin b) => limits is { } l && (b.Min < l.Low || b.Max > l.High);
        var rows = new List<(Bin Bin, bool Several)>();
        Bin? first = null;
        foreach (var b in bins)
        {
            if (first != null && rows[^1].Bin is var run && b.Samples > 0 && run.Samples > 0 && b.Lost == 0 && run.Lost == 0 &&
                b.From - run.To < 0.01 * (b.To - b.From) && Out(b) == Out(first) &&
                Math.Abs(b.Mean - first.Mean) <= near && Math.Abs(b.Min - first.Min) <= near && Math.Abs(b.Max - first.Max) <= near)
                rows[^1] = (run with
                {
                    To = b.To, Min = Math.Min(run.Min, b.Min), Max = Math.Max(run.Max, b.Max),
                    Mean = (run.Mean * run.Samples + b.Mean * b.Samples) / (run.Samples + b.Samples), Samples = run.Samples + b.Samples,
                }, true);
            else
                rows.Add((first = b, false));
        }
        return rows;
    }

    /// <summary>trend [src] [step=] [expect=range] [what=mean|freq|period|duty|high|low] [join=]</summary>
    public static Report Trend(History h, string source, double? step, string? expect, string what, double? join)
    {
        if (what != "mean" && !PerCycle.Contains(what))
            throw new ScopeException($"tr: unknown what={what}", "what=mean ( the signal itself ), freq, period, duty, high ( pulse width ) or low");
        var cycles = what == "mean" ? null : Cycles(h, source, what);
        var unit = what switch { "freq" => "Hz", "period" or "high" or "low" => "s", "duty" => "%", _ => Signal.Of(h.Parts[0].Capture, source).Unit };
        string U(double x) => unit == "V" ? Units.Volts(x) : unit == "%" ? Units.Fixed(x, 1) + "%" : Units.Si(x, unit, 4);
        string Bound(double x) => double.IsFinite(x) ? U(x) : x < 0 ? "-inf" : "+inf";
        (double Low, double High)? limits = expect == null ? null : Rules.Range(expect, unit switch { "V" => 'v', "Hz" => 'f', "s" => 's', "%" => '%', _ => 'n' });

        var report = new Report();
        var every = step ?? Nice(h.Seconds / 40);
        var count = (int)Math.Clamp(Math.Ceiling(h.Seconds / every - 1e-9), 1, 2000);
        List<Bin> bins;
        if (cycles == null)
            bins = h.Bins(source, count, 0, count * every);
        else
            bins = [.. cycles.GroupBy(x => Math.Min((int)(x.At / every), count - 1)).OrderBy(g => g.Key).Select(g => new Bin(g.Key * every, (g.Key + 1) * every,
                g.Min(x => x.Value), g.Max(x => x.Value), g.Average(x => x.Value), 0, g.Count(), 0))];
        var blind = cycles == null ? [] : h.Parts.Where(p => p.Capture.Faster(p.Capture[source])).ToList();
        if (bins.Count == 0)
            return blind.Count > 0
                ? report.Warning($"{h.Name} {source}: no {what} can be told: {source} is {blind[0].Capture.FasterText}")
                : report.Line($"{h.Name} {source}: no cycle to measure {what} of, the line does not move");

        // a step that holds no capture has no row
        var empty = count - bins.Count;
        report.Line($"{h.Name} {source}{(what == "mean" ? "" : " " + what)}, " +
                    (empty > 0 ? $"steps of {Units.Si(every, "s", 3)} ( {empty} of the {count} hold nothing and have no row )" : $"a row each {Units.Si(every, "s", 3)}") +
                    (limits is { } e ? $", expected {Bound(e.Low)} .. {Bound(e.High)}" : ""));
        if (blind.Count > 0)
            report.Warning($"{blind.Count} of {h.Parts.Count} captures are left out: {source} is faster than their points follow");
        var rows = Alike(bins, limits);
        report.Line("      time  clock             mean      min      max" + (cycles == null ? "       pp" : "   cycles") +
                    (rows.Count < bins.Count ? "   ( alike steps folded )" : ""));
        foreach (var (b, several) in rows.Count <= 60 ? rows : rows.Take(30).Concat(rows.TakeLast(30)))
        {
            if (rows.Count > 60 && b == rows[^30].Bin)
                report.Line($"  ... {rows.Count - 60} rows left out: give a longer step=, or since= until=");
            var time = Units.Si(b.From, "s", 4) + (several ? ".." + Units.Si(b.To, "s", 4) : "");
            var line = $"{time,10}  {h.Clock(b.From),-12}";
            if (b.Samples > 0)
            {
                line += $"  {U(b.Mean),8} {U(b.Min),8} {U(b.Max),8} {(cycles == null ? U(b.Max - b.Min) : b.Samples.ToString(CultureInfo.InvariantCulture)),8}";
                if (limits is { } range && (b.Min < range.Low || b.Max > range.High))
                    line += "  OUT";
            }
            else
                line += "  did not come";
            report.Line(line);
        }

        if (limits is not { } limit)
            return report;
        var outside = cycles == null
            ? h.Outside(source, limit.Low, limit.High, join)
            : [.. cycles.Where(x => x.Value < limit.Low || x.Value > limit.High).Select(x => new Excursion(x.At, x.At, x.Value, x.Value < limit.Low))];
        if (outside.Count == 0)
            return report.Ok($"every {(cycles == null ? "sample" : "cycle")} inside {Bound(limit.Low)} .. {Bound(limit.High)}");
        var below = outside.Count(x => x.Below);
        report.Problem($"{source}{(what == "mean" ? "" : " " + what)} leaves {Bound(limit.Low)} .. {Bound(limit.High)} {outside.Count} times ( {below} below, {outside.Count - below} above )" +
                       (cycles == null ? $", {Units.Si(outside.Sum(x => x.To - x.From), "s", 3)} in all" : $" of {cycles.Count} cycles"));
        foreach (var x in outside.OrderByDescending(x => x.Below ? limit.Low - x.Worst : x.Worst - limit.High).Take(10).OrderBy(x => x.From))
            report.Line($"  {h.Stamp(x.From)}: {(x.Below ? "down" : "up")} to {U(x.Worst)}" + (cycles == null ? $" for {Units.Si(x.To - x.From, "s", 3)}" : ""));
        return report;
    }

    // ------------------------------------------------------------------------------------------- packets

    /// <summary>One message of a bus: At - seconds from the start of the recording; Kind - what it is counted by.</summary>
    public sealed record Message(double At, string Text, string? Fault, string Kind);

    static readonly string[] Buses = ["uart", "i2c", "spi", "spiflash", "can", "onewire", "ir", "lin", "dmx", "modbus", "nmea", "kline", "j1850", "sent", "psi5", "smbus", "usbpd", "cec", "flexray", .. Bus.Wired];

    /// <summary>Every message of the bus in one capture, seconds from its first sample.</summary>
    internal static IEnumerable<Message> Decode(Capture c, string bus, string source, Func<string, string?> key)
    {
        double S(double sample) => sample / c.Rate;
        double? Number(string name, char kind) => key(name) is { } t ? Units.Parse(t, kind, name) : null;
        string Need(string name) => key(name) ?? throw new ScopeException($"pa {Codes.Of(bus)}: give {name}=", "a source: d1, ch1 ...");
        IEnumerable<Message> Of(IEnumerable<Decoded> units) =>
            units.Select(u => new Message(S(u.From), u.Text, u.Fault, bus == "nmea" ? u.Text.Split(',')[0] : string.Join(' ', u.Text.Split(' ').Take(bus is "can" or "lin" ? 1 : 3))));

        switch (bus)
        {
            case "uart":
            {
                var u = c.Uart(source, Number("baud", 'f'), key("fmt"), key("inv") is { } inv ? inv is "on" or "1" : null);
                var pause = Number("pause", 's') is { } p ? p * u.Baud / 10 : 2.0;
                return Bus.UartMessages(c, u, Math.Max(pause, 1.5)).Select(m => new Message(S(m.From), m.Text, m.Fault, $"{m.Bytes!.Length} bytes"));
            }
            case "i2c":
                return c.I2c(Need("scl"), Need("sda")).Select(m =>
                {
                    var refused = m.Nak[0] || !m.Read && m.Nak.Skip(1).Any(n => n);
                    return new Message(S(m.At), m + Device(m.Address), m.Nak[0] ? "nobody answers the address" : refused ? "a byte refused" : null, $"{m.Address:X2} {(m.Read ? "R" : "W")}");
                });
            case "spi" or "spiflash":
            {
                var transfers = c.Spi(Need("clk"), key("mosi"), key("miso"), key("cs"), (int?)Number("mode", 'n'), key("lsb") != null);
                return bus == "spi"
                    ? transfers.Select(t => new Message(S(t.At), t.ToString(), null, t.Mosi.Length > 0 ? $"mosi {t.Mosi[0]:X2}" : "miso"))
                    : transfers.Select(t => Flash(S(t.At), t));
            }
            case "can":
                return Of(Bus.Can(c, source, Number("bitrate", 'f')).Frames);
            case "kline":
                return Of(Bus.KLineRead(c, source, Number("baud", 'f')).Frames);
            case "j1850":
                return Of(Bus.J1850(c, source, key("mode")).Frames);
            case "sent":
                return Bus.Sent(c, source, Number("tick", 's')).Frames.Select(f => new Message(S(f.From), $"status {f.Status:X} data {string.Concat(f.Data.Select(n => n.ToString("X")))}", f.Good ? null : "CRC wrong", "data"));
            case "psi5":
                return Bus.Psi5(c, source, Number("baud", 'f'), (int?)Number("bits", 'n'), key("check")).Frames.Select(u => new Message(S(u.From), u.Text, u.Fault, "data"));
            case "smbus":
                return c.I2c(Need("scl"), Need("sda")).Select(m => new Message(S(m.At), m.ToString(), m.Nak[0] ? "nobody answers the address" : null, $"{m.Address:X2} {(m.Read ? "R" : "W")}"));
            case "usbpd":
                return Of(Bus.UsbPd(c, source).Messages);
            case "cec":
                return Of(Bus.Cec(c, source));
            case "flexray":
                return Bus.FlexRay(c, source, Number("baud", 'f')).Frames.Select(f => new Message(S(f.From), $"slot {f.Id} cycle {f.Cycle} {Convert.ToHexString(f.Data)}", f.Fault, $"slot {f.Id}"));
            case "onewire":
                return Of(Bus.OneWire(c, source));
            case "ir":
                return Of(Bus.Nec(c, source));
            case "lin":
                return Of(Bus.Lin(c, source).Frames);
            case "dmx":
                return Of(Bus.Dmx(c, source));
            case "modbus":
                return Of(Bus.Modbus(c, source, Number("baud", 'f'), key("fmt")).Frames);
            case var _ when Bus.Wired.Contains(bus):
                return Bus.Read(c, bus, () => source, key).Units.Select(u => new Message(S(u.From), u.Text, u.Fault, Bus.Kind(bus, u.Text)));
            default:
                return Of(Bus.Nmea(c, source, Number("baud", 'f')).Sentences);
        }
    }

    /// <summary>What usually sits at an I2C address.</summary>
    static string Device(int address) => address switch
    {
        >= 0x50 and <= 0x57 => "  ( EEPROM / memory module SPD )",
        >= 0x48 and <= 0x4F => "  ( temperature sensor / ADC )",
        >= 0x20 and <= 0x27 => "  ( port expander )",
        >= 0x2C and <= 0x2F => "  ( fan / hardware monitor )",
        0x3C or 0x3D => "  ( OLED display )",
        0x68 or 0x69 => "  ( real time clock / IMU )",
        0x76 or 0x77 => "  ( pressure sensor )",
        0x40 => "  ( power monitor / PWM driver )",
        0x0B => "  ( smart battery )",
        0x09 => "  ( battery charger )",
        _ => "",
    };

    /// <summary>A transfer to a SPI memory: the command, its address, what came back.</summary>
    static Message Flash(double at, SpiTransfer t)
    {
        var (o, i) = (t.Mosi, t.Miso);
        if (o.Length == 0)
            return new Message(at, "empty transfer", "no command: give mosi=", "?");
        string Addr(int bytes = 3) => o.Length > bytes ? Convert.ToHexString(o, 1, bytes) : "?";
        byte[] Back(int skip) => i.Length > skip ? i[skip..] : [];
        static string Bytes(byte[] b) => Convert.ToHexString(b, 0, Math.Min(b.Length, 8)) + (b.Length > 8 ? $"... ( {b.Length} bytes )" : "");
        static bool Silent(byte[] b) => b.Length > 0 && (b.All(x => x == 0xFF) || b.All(x => x == 0));

        var name = o[0] switch
        {
            0x9F => "read JEDEC ID", 0x90 => "read maker and device", 0xAB => "wake from power down", 0xB9 => "power down", 0x03 => "read",
            0x0B => "fast read", 0x3B => "dual read", 0x6B => "quad read", 0x13 => "read ( 4 byte address )", 0x5A => "read SFDP", 0x05 => "read status",
            0x35 => "read status 2", 0x01 => "write status", 0x06 => "write enable", 0x04 => "write disable", 0x02 => "page program", 0x20 => "erase 4K",
            0x52 => "erase 32K", 0xD8 => "erase 64K", 0xC7 or 0x60 => "erase chip", 0x66 => "reset enable", 0x99 => "reset", 0xB7 => "4 byte mode", _ => $"command {o[0]:X2}",
        };
        var text = name;
        string? fault = null;
        switch (o[0])
        {
            case 0x9F:
            {
                var id = Back(1);
                text += $" -> {Bytes(id)}";
                if (Silent(id))
                    fault = "the memory does not answer ( MISO stays " + (id[0] == 0 ? "low" : "high") + " ): no power, held in reset, or dead";
                else if (id.Length > 0)
                    text += id[0] switch { 0xEF => " ( Winbond )", 0xC2 => " ( Macronix )", 0xC8 => " ( GigaDevice )", 0x20 => " ( Micron / XMC )", 0x1F => " ( Adesto )", 0xBF => " ( SST )", 0x01 => " ( Spansion )", 0x9D => " ( ISSI )", _ => "" };
                break;
            }
            case 0x05 or 0x35:
            {
                var s = Back(1);
                text += $" -> {Bytes(s)}";
                if (s.Length > 0 && o[0] == 0x05 && s[^1] != 0xFF && (s[^1] & 1) != 0)
                    text += " busy";
                break;
            }
            case 0x03 or 0x13:
                text += $" {(o[0] == 0x13 ? Addr(4) : Addr())} -> {Bytes(Back(o[0] == 0x13 ? 5 : 4))}";
                break;
            case 0x0B or 0x3B or 0x6B or 0x5A:
                text += $" {Addr()} -> {Bytes(Back(5))}";
                break;
            case 0x02:
                text += $" {Addr()} <- {Bytes(o.Length > 4 ? o[4..] : [])}";
                break;
            case 0x20 or 0x52 or 0xD8:
                text += $" {Addr()}";
                break;
        }
        return new Message(at, text, fault, name);
    }

    /// <summary>packets bus [source] [grep=text] [errors=on] [stats=on] [limit=50]</summary>
    public static Report Packets(History h, List<string> words, Func<string, string?> take)
    {
        var bus = words.Count > 0 ? words[0].ToLowerInvariant() : "";
        if (!Buses.Contains(bus))
            throw new ScopeException("pa: which bus?", "pa " + string.Join('|', Buses.Select(Codes.Of)) + " [source] rec=name; see h diagnosis");
        var grep = take("grep");
        var only = take("errors") != null;
        var stats = take("stats") != null;
        var most = take("limit") is { } n ? (int?)Units.Parse(n, 'n', "limit") : null;
        var limit = most ?? 50;
        var named = words.Count > 1 ? words[1].ToLowerInvariant() : take("src")?.ToLowerInvariant();
        // since= until= choose among the messages of the whole: a record cut before decoding would break the ones at the cut
        double? since = take("since") is { } first ? Units.Parse(first, 's', "since") : null;
        double? until = take("until") is { } last ? Units.Parse(last, 's', "until") : null;

        // the keys of a decoder are asked for in every capture: taken from the command line once
        var keys = new Dictionary<string, string?>();
        string? Key(string name) => keys.TryGetValue(name, out var v) ? v : keys[name] = take(name);

        // one capture: its times are told from the trigger, as everywhere else; of a recording, from its start
        var single = h.Parts.Count == 1 && h.StartMs == 0;
        var all = new List<Message>();
        string? silent = null;
        var read = 0;
        foreach (var (at, c) in h.Walk())
            try
            {
                all.AddRange(Decode(c, bus, named ?? c.Source, Key).Select(m => m with { At = at + m.At - (single ? c.TriggerIndex / c.Rate : 0) }));
                read++;
            }
            catch (ScopeException e)
            {
                silent ??= e.Message; // a capture with nothing to read in it
            }

        if (read == 0)
            throw new ScopeException(silent ?? "nothing could be read", "check the source and the rate: hi, or wv rec= at=");
        var report = new Report();
        if (since != null || until != null)
            all = [.. all.Where(m => (since == null || m.At >= since) && (until == null || m.At < until))];
        var faults = all.Count(m => m.Fault != null);
        report.Line($"{h.Name} {bus}: {all.Count} messages, {faults} with faults, in {read} of {h.Parts.Count} captures" +
                    (since != null || until != null ? $", those from {Units.Si(since ?? 0, "s", 4)}{(until != null ? " to " + Units.Si(until.Value, "s", 4) : "")}" : "") +
                    (single ? "; times from the trigger" : "; times from the start of the recording"));
        // many messages and none asked for in particular: what is on the bus and what went wrong, not the rows
        var summed = stats || !only && grep == null && since == null && until == null && most == null && all.Count > 16;
        if (faults > 0 && !summed) // the summary lists each faulty one itself
            report.Problem($"{faults} faulty messages: {string.Join("; ", all.Where(m => m.Fault != null).GroupBy(m => m.Fault).OrderByDescending(g => g.Count()).Take(3).Select(g => $"{g.Count()} x {g.Key}"))}");
        if (summed)
        {
            if (faults > 0)
                report.Faulty();
            var groups = all.GroupBy(m => m.Kind).OrderByDescending(g => g.Count()).ToList();
            report.Line("kind: count, every median ( min..max ), first at; different texts, the last");
            foreach (var g in groups.Take(limit == 50 ? 24 : limit))
            {
                var times = g.Select(m => m.At).ToArray();
                var gaps = times.Zip(times.Skip(1), (a, b) => b - a).Order().ToArray();
                var every = gaps.Length == 0 ? "" : $", every {Units.Si(gaps[gaps.Length / 2], "s", 3)}" +
                    (gaps[^1] - gaps[0] > gaps[gaps.Length / 2] * 0.02 ? $" ( {Units.Si(gaps[0], "s", 3)}..{Units.Si(gaps[^1], "s", 3)} )" : "");
                var different = g.Select(m => m.Text).Distinct().Count();
                report.Line($"  {g.Key}: {g.Count()}{every}, at {Units.Si(times[0], "s", 4)}" +
                            (g.Count(m => m.Fault != null) is var bad and > 0 ? $", {bad} faulty" : "") +
                            $"; {(different > 1 ? $"{different} different, last " : "")}{Bus.Cut(g.Last().Text.StartsWith(g.Key + " ", StringComparison.Ordinal) ? g.Last().Text[(g.Key.Length + 1)..] : g.Last().Text, 80)}");
            }
            if (groups.Count > 24 && limit == 50)
                report.Line($"  +{groups.Count - 24} kinds ( limit= )");
            var faulty = all.Where(m => m.Fault != null).ToList();
            foreach (var m in faulty.Take(8))
                report.Line($"  !! {Units.Si(m.At, "s", 5)}  {Bus.Cut(m.Text, 80)}: {m.Fault}");
            if (faulty.Count > 8)
                report.Line($"  +{faulty.Count - 8} faulty ( errors=on )");
            return report.Line("rows: grep= errors=on since= until= limit=");
        }

        var wanted = all.Where(m => (!only || m.Fault != null) && (grep == null || m.Text.Contains(grep, StringComparison.OrdinalIgnoreCase) || m.Fault?.Contains(grep, StringComparison.OrdinalIgnoreCase) == true)).ToList();
        if (grep != null || only)
            report.Line($"{wanted.Count} match{(only ? " errors=on" : "")}{(grep != null ? $" grep={grep}" : "")}");
        foreach (var m in wanted.Take(limit))
            report.Line($"{h.Stamp(m.At)}  {m.Text}{(m.Fault != null ? "  !! " + m.Fault : "")}");
        if (wanted.Count > limit)
            report.Line($"... {wanted.Count - limit} more: limit=, grep=, errors=on, since= until=, stats=on");
        return report;
    }

    // ------------------------------------------------------------------------------------------- analysis over every capture

    /// <summary>A check, a search or rules run over every capture of the recording: equal findings are told once, with the
    /// number of captures they were in and the first of them.</summary>
    public static Report Everywhere(History h, string command, List<string> words, List<string> conditions, Dictionary<string, string> kv)
    {
        var groups = new Dictionary<string, (int Count, double At, string Text, int Level)>();
        var (bad, read) = (0, 0);
        string? silent = null;
        Dictionary<string, string> left = kv;
        foreach (var (at, c) in h.Walk())
        {
            left = new(kv, StringComparer.OrdinalIgnoreCase);
            var rest = left;
            try
            {
                var (report, _) = Analysis.Run(command, [.. words], [.. conditions], k => rest.Remove(k, out var v) ? v : null, () => c);
                read++;
                if (report.Problems > 0)
                    bad++;
                foreach (var line in report.ToString().Replace("\n  ->", "  ->").Split('\n'))
                {
                    var key = command == "detect" ? line : Shape(line); // of detect the digits are the lines: d0 is not d2
                    var level = line.StartsWith("PROBLEM") || line.StartsWith("FAIL") || line.StartsWith("ERROR") ? 0 : line.StartsWith("WARNING") ? 1 : line.StartsWith("NOT TESTED") || line.StartsWith("INCONCLUSIVE") ? 2 : 3;
                    if (groups.TryGetValue(key, out var g))
                        groups[key] = g with { Count = g.Count + 1 };
                    else if (line.Length > 0 && !line.Contains(" passed, "))
                        groups[key] = (1, at, line, level);
                }
            }
            catch (ScopeException e)
            {
                silent ??= e.Message;
            }
        }

        kv.Clear();
        foreach (var (k, v) in left)
            kv[k] = v;
        if (read == 0)
            throw new ScopeException(silent ?? "nothing could be read", "hi shows what the recording holds");
        var total = new Report().Line($"{Codes.Of(command)} over {read} captures of {h.Name}" + (bad > 0 ? $": {bad} with problems" : command is "check" or "verify" ? ": no capture with a problem" : ""));
        if (read < h.Parts.Count)
            total.Line($"{h.Parts.Count - read} captures had nothing to read: {silent}");
        foreach (var g in groups.Values.OrderBy(g => g.Level).ThenByDescending(g => g.Count).Take(30))
        {
            var line = $"[{g.Count} of {read}, first at {h.Stamp(g.At)}] {g.Text}";
            if (g.Level == 0)
                total.Failed(line);
            else
                total.Line(line);
        }
        if (groups.Count > 30)
            total.Line($"... {groups.Count - 30} more kinds of lines: take a window, since= until=");
        return total;
    }

    /// <summary>find over a recording: every place with its moment, and how far apart they are.</summary>
    public static Report Find(History h, List<string> words, List<string> conditions, int limit, Func<string, string?> take)
    {
        var named = words.Where(w => w is "runt" or "rise" or "fall" or "edge").ToList();
        conditions = [.. conditions, .. named];
        var source = words.Except(named).FirstOrDefault()?.ToLowerInvariant() ?? take("src") ?? h.Parts[0].Capture.Source;
        if (conditions.Count == 0)
            throw new ScopeException("fd: no condition", "conditions: " + Search.Conditions);
        var level = take("level") is { } l ? Units.Parse(l, 'v', "level") : (double?)null;
        var look = take("look")?.ToLowerInvariant();
        var within = take("within") is { } w ? Units.Parse(w, 's', "within") : 0.01;
        var report = new Report();
        foreach (var condition in conditions)
        {
            var found = new List<(double At, double Width, string What)>();
            string? silent = null;
            var read = 0;
            foreach (var (at, c) in h.Walk())
                try
                {
                    var v = c[source];
                    read++;
                    found.AddRange(Search.Found(c, v, condition, level).Select(f => (c.Time(f.From), (f.To - f.From) / c.Rate, f.What)));
                }
                catch (ScopeException e)
                {
                    silent ??= e.Message;
                }
            if (read == 0)
                throw new ScopeException(silent ?? "nothing could be read", "hi shows what the recording holds");
            report.Line($"{source} {condition}: {found.Count} found in {read} captures of {h.Name}" + (found.Count > limit ? $", the first {limit} ( limit= )" : ""));
            if (found.Count > 1)
            {
                var steps = found.Zip(found.Skip(1), (a, b) => b.At - a.At).Order().ToArray();
                report.Line($"  apart: {Units.Si(steps[0], "s", 4)} .. {Units.Si(steps[^1], "s", 4)}, usually {Units.Si(steps[steps.Length / 2], "s", 4)}");
            }
            foreach (var (at, width, what) in found.Take(limit))
                report.Line($"  {h.Stamp(at)}  {what}" + (look == null ? "" : "   " + Around(h, look, at, within)));
        }
        return report;
    }

    /// <summary>What another signal did around a moment: its mean before, its range after, and when it moved most.</summary>
    static string Around(History h, string source, double moment, double within)
    {
        var c = h.At(moment).Capture;
        var v = c[source];
        int Clamp(double s) => (int)Math.Clamp(Math.Round(s), 0, v.Length);
        int from = Clamp(c.Sample(moment - within)), here = Clamp(c.Sample(moment)), to = Clamp(c.Sample(moment + within));
        if (here <= from || to <= here)
            return $"{source}: not recorded around it";
        var before = 0.0;
        for (var i = from; i < here; i++)
            before += v[i];
        before /= here - from;
        var (low, high) = Measure.Range(v.AsSpan(here, to - here));
        var far = here;
        for (var i = here; i < to; i++)
            if (Math.Abs(v[i] - before) > Math.Abs(v[far] - before))
                far = i;
        return $"{source} before {Units.Volts(before)}, after {Units.Volts(low)}..{Units.Volts(high)}, furthest +{Units.Si(c.Time(far) - moment, "s", 3)}";
    }

    /// <summary>odd over a recording: the cycles that differ from the rest of their capture, with their moments.</summary>
    public static Report Odd(History h, List<string> words, int limit, Func<string, string?> take)
    {
        var source = words.FirstOrDefault()?.ToLowerInvariant() ?? take("src") ?? h.Parts[0].Capture.Source;
        var found = new List<Place>();
        var (read, silent) = (0, (string?)null);
        foreach (var (_, c) in h.Walk())
            try
            {
                if (!Digital.Moves(c[source]))
                    continue; // noise on a still line has no cycles
                found.AddRange(Search.Odd(c, source, 100).Places);
                read++;
            }
            catch (ScopeException e)
            {
                silent ??= e.Message;
            }
        if (read == 0)
            throw new ScopeException(silent ?? "no capture with cycles to compare", "od needs five cycles in a capture; fd takes a condition");
        var report = new Report().Line($"{source} odd: {found.Count} cycles stand out in {read} captures with cycles, of {h.Parts.Count}" +
                                       (found.Count > limit ? $", the first {limit} ( limit= )" : ""));
        foreach (var p in found.OrderBy(p => p.From).Take(limit))
            report.Line($"  {h.Stamp(p.From!.Value)}  {p.Text}");
        return report;
    }

    // lines that differ only in their numbers are one finding
    static string Shape(string line)
    {
        var s = new StringBuilder(line.Length);
        foreach (var ch in line)
            if (char.IsDigit(ch) || ch == '.')
            {
                if (s.Length == 0 || s[^1] != '#')
                    s.Append('#');
            }
            else
                s.Append(ch);
        return s.ToString();
    }

    // ------------------------------------------------------------------------------------------- the points of a board

    /// <summary>A place to put the probe, what to set, and what is expected there.</summary>
    public sealed class Point
    {
        public required string Name;
        public string Where = "";
        public readonly Dictionary<string, string> Settings = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Notes = [];
        public readonly List<string> Rules = [];
    }

    /// <summary>
    /// point NAME "where to put the probe"
    ///   se span=10ms range1=2V      ( optional: the settings of the capture, the keys of se )
    ///   note what a fault here means
    ///   mean 3.135..3.465           ( rules, verify without a file tells them; ch1 where no source is named )
    /// </summary>
    public static List<Point> Parse(string path)
    {
        if (!File.Exists(Scope.Local(path)))
            throw new ScopeException($"no file {path}", "a specification: points with their limits, see h diagnosis");
        var points = new List<Point>();
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var word = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (word[0] == "point" && word.Length == 2)
            {
                var rest = word[1].Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                points.Add(new Point { Name = rest[0], Where = rest.Length > 1 ? rest[1].Trim().Trim('"') : "" });
            }
            else if (points.Count == 0)
                continue;
            else if (word[0] is "se" or "set" && word.Length == 2)
                foreach (var kv in word[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var at = kv.IndexOf('=');
                    points[^1].Settings[at > 0 ? kv[..at] : kv] = at > 0 ? kv[(at + 1)..] : "on";
                }
            else if (word[0] == "note" && word.Length == 2)
                points[^1].Notes.Add(word[1]);
            else
                points[^1].Rules.Add(line);
        }
        return points.Count > 0 ? points : throw new ScopeException($"{path}: no point in it", "point NAME \"where\", then its rules; see h diagnosis");
    }

    static string CaseFolder(string spec) => Path.Combine(Scope.Folder, "cases", Path.GetFileNameWithoutExtension(spec));

    static string FileOf(string spec, string point) =>
        Path.Combine(CaseFolder(spec), string.Concat(point.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".adh");

    static (string Status, Report Report) Judge(Point p, Capture c)
    {
        var report = Rules.Check(c, string.Join('\n', p.Rules));
        var text = report.ToString();
        var status = report.Problems > 0 ? "FAIL" : p.Rules.Count == 0 ? "seen" : text.Contains("NOT TESTED") || report.Unjudged > 0 ? "UNPROVEN" : "PASS";
        return (status, report);
    }

    /// <summary>probe NAME spec=file [k=v] [name=|file=]: a capture at the point, kept, judged by its rules.</summary>
    public static int Probe(Scope scope, string spec, string name, Func<Capture?> given, Dictionary<string, string> kv)
    {
        var points = Parse(spec);
        var p = points.Find(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ??
                throw new ScopeException($"no point {name} in {spec}", "points: " + string.Join(' ', points.Select(x => x.Name)));
        var note = kv.Remove("note", out var said) ? said : null;
        var c = given();
        if (c == null)
        {
            var settings = new Dictionary<string, string>(p.Settings, StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in kv)
                settings[k] = v;
            c = settings.Count > 0 ? scope.Capture(Setup.Parse(settings)) : scope.Auto("ch1");
        }
        kv.Clear();
        Directory.CreateDirectory(CaseFolder(spec));
        var path = FileOf(spec, p.Name);
        scope.Save("last", c);
        File.Copy(Path.Combine(Scope.Folder, "last.adh"), path, true);
        if (note != null)
            File.WriteAllText(path + ".note", note);
        else
            File.Delete(path + ".note");

        var (status, report) = Judge(p, c);
        Console.WriteLine($"point {p.Name} ( {p.Where} ): {status}");
        Console.WriteLine($"kept: {path}");
        foreach (var n in p.Notes)
            Console.WriteLine("note: " + n);
        Console.WriteLine(c);
        if (p.Rules.Count > 0)
            Console.WriteLine(report);
        return report.Problems > 0 ? 2 : 0;
    }

    /// <summary>probes spec=file: all the points, what was found at each, and the next one to measure.</summary>
    public static int Probes(Scope scope, string spec)
    {
        var points = Parse(spec);
        Console.WriteLine($"{Path.GetFileName(spec)}: {points.Count} {(points.Count == 1 ? "point" : "points")}, kept in {CaseFolder(spec)}");
        var (fail, open) = (0, (Point?)null);
        foreach (var p in points)
        {
            var path = FileOf(spec, p.Name);
            if (!File.Exists(path))
            {
                open ??= p;
                Console.WriteLine($"  {"not measured",-12} {p.Name,-14} {p.Where}");
                continue;
            }
            var c = scope.OpenFile(path);
            var (status, report) = Judge(p, c);
            if (status == "FAIL")
                fail++;
            var seen = c.Channels.Count > 0 ? c.Measure(c.Channels[0].Name) : null;
            Console.WriteLine($"  {status,-12} {p.Name,-14} {(seen == null ? "" : $"mean {Units.Volts(seen.Mean)}, pp {Units.Volts(seen.Pp)}{(seen.Freq is { } f ? $", f {Units.Si(f, "Hz")}" : "")}")}" +
                              (File.Exists(path + ".note") ? $"  \"{File.ReadAllText(path + ".note")}\"" : ""));
            foreach (var line in report.ToString().Split('\n').Where(l => l.StartsWith("FAIL") || l.StartsWith("ERROR") || l.StartsWith("NOT TESTED") || l.StartsWith("INCONCLUSIVE")))
                Console.WriteLine("               " + line);
        }
        Console.WriteLine(open != null ? $"next: put the probe on {open.Name} - {open.Where}; then pb {open.Name} spec={spec}"
            : $"all points measured, {fail} failed");
        return fail > 0 ? 2 : 0;
    }
}
