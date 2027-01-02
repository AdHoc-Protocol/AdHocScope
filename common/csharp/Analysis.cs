// The commands of analysis: the same for every instrument, they read a capture. The words of the command line in,
// a report out. The manual of them is ANALYSIS.md beside this file, built into every tool: help analysis.

namespace AdHocScope;

static class Analysis
{
    static readonly HashSet<string> Names =
        ["pulses", "find", "odd", "like", "delay", "tf", "check", "can", "onewire", "ir", "ws2812", "dmx", "eth", "bits", "modbus", "nmea", "lin", "crc", "verify", "detect",
         "kline", "j1850", "sent", "psi5", "pwm", "obd", "smbus", "usbpd", "cec", "flexray"];

    public static bool Is(string command) => Names.Contains(command) || Examine.Is(command) || Bus.Wired.Contains(command) || Vehicle.Is(command) || VehicleSupply.Is(command) || Hunt.Is(command);

    /// <summary>The names of all of them, for the list of functions.</summary>
    public static IEnumerable<string> All => Names.Concat(Examine.Commands).Concat(Bus.Wired).Concat(Vehicle.Commands).Concat(VehicleSupply.Commands).Concat(Hunt.Commands);

    /// <summary>One command; capture() reads the capture it is about. null: nothing to read was needed, it printed itself.</summary>
    public static (Report Report, Capture? Capture) Run(string command, List<string> words, List<string> conditions, Func<string, string?> take, Func<Capture> capture,
                                                       Examine.Longer? longer = null)
    {
        double? Number(string key, char kind) => take(key) is { } t ? Units.Parse(t, kind, key) : null;
        int Count(string key, int fallback) => (int)(Number(key, 'n') ?? fallback);

        // taking a signal apart ( Examine.cs )
        if (Examine.Is(command))
            return Examine.Run(command, words, take, capture, command == "identify" ? Probe.Known : null, longer);
        // car electronics, the hunt for rare faults, power
        if (Vehicle.Is(command))
            return Vehicle.Run(command, words, take, capture);
        if (VehicleSupply.Is(command))
            return VehicleSupply.Run(command, words, take, capture);
        if (Hunt.Is(command))
            return Hunt.Run(command, words, take, capture);

        if (command == "verify" && words.Count == 0)
            return (new Report().Line("vf <rules file> [name=x | file=x.csv] - the rules:\n" + Rules.Grammar), null);
        // bytes on the command line, or a source to read them from: "d0" alone is a line, not one byte
        if (command == "crc" && words.Count > 0 && (words.Count > 1 || words[0].Length >= 6 && words[0].AsSpan().IndexOfAny("/-+*") < 0))
            return (Bus.FindCrc([Bytes(words)]), null);

        if (command == "verify")
        {
            if (!File.Exists(Scope.Local(words[0])))
                throw new ScopeException($"vf: no file {words[0]}", "the rules are lines of text; vf without a file tells them");
            var rules = File.ReadAllText(words[0]);
            var on = capture();
            return (Rules.Check(on, rules), on);
        }

        // "check uart d0": the kind comes first, the source after it
        var what = command == "check" && words.Count > 0 && words[0] is "uart" or "i2c" or "spi" or "can" or "signal" ? words[0] : null;
        if (what != null)
            words.RemoveAt(0);

        var c = capture();
        string Source(int index = 0, string? fallback = null) =>
            index < words.Count ? words[index] : (index == 0 ? take("src") : null) ?? fallback ?? c.Source;
        string Need(string key) => take(key) ?? throw new ScopeException($"{Codes.Of(command)}: give {key}=", "a source: d1, ch1 ...");
        double? level = null;
        if (take("level") is { } l)
            level = Units.Parse(l, 'v', "level");

        Report report;
        switch (command)
        {
            case "pulses":
                report = Search.Pulses(c, Source(), level);
                break;
            case "find":
            {
                var named = words.Where(w => w is "runt" or "rise" or "fall" or "edge").ToList();
                words.RemoveAll(named.Contains);
                conditions.AddRange(named);
                if (conditions.Count == 0)
                    throw new ScopeException("fd: no condition", "conditions: " + Search.Conditions);
                report = Search.Find(c, Source(), conditions, Count("limit", 10), level);
                break;
            }
            case "odd":
                report = Search.Odd(c, Source(), Count("limit", 5));
                break;
            case "like":
            {
                var source = Source();
                var reference = take("ref");
                var from = take("from");
                var to = take("to");
                float[] template;
                int? self = null;
                if (reference != null)
                {
                    var r = Tool.Kept(reference);
                    var (a, b) = Window(r, from, to);
                    template = r[source].AsSpan(a, b - a).ToArray();
                }
                else
                {
                    if (from == null || to == null)
                        throw new ScopeException("lk: give the piece to look for", "from= to= ( times of this capture ), or ref=name of a kept one");
                    var (a, b) = Window(c, from, to);
                    template = c[source].AsSpan(a, b - a).ToArray();
                    self = a;
                }
                report = Search.Like(c, source, template, self, Number("min", 'n') ?? 0.85, Count("limit", 10));
                break;
            }
            case "delay":
                report = Search.Delay(c, Source(0, "ch1"), words.Count > 1 ? words[1] : "ch2");
                break;
            case "tf":
            {
                var (a, b) = Window(c, take("from"), take("to"));
                report = Search.TimeFrequency(c, Source(), a, b, Count("cols", 64), Count("rows", 12), Number("fmin", 'f'), Number("fmax", 'f'));
                break;
            }
            case "check":
                switch (what)
                {
                    case "uart":
                        report = Diagnose.Uart(c, Source(0, c.Logic != null && c.Channels.Count == 0 ? "d0" : null), Number("baud", 'f'), take("fmt"));
                        break;
                    case "i2c":
                        report = Diagnose.I2c(c, Need("scl"), Need("sda"));
                        break;
                    case "spi":
                        report = Diagnose.Spi(c, Need("clk"), take("mosi"), take("miso"), take("cs"), (int?)Number("mode", 'n'));
                        break;
                    case "can":
                        report = Diagnose.Can(c, Source(), Number("bitrate", 'f'));
                        break;
                    default:
                        report = Diagnose.Signal(c, Source());
                        break;
                }
                break;
            case "can" or "onewire" or "ir" or "ws2812" or "dmx" or "eth" or "lin" or "kline" or "j1850" or "sent" or "psi5" or "pwm" or "obd" or "smbus" or "usbpd" or "cec" or "flexray":
                report = Decode.Run(c, command, () => Source(), take);
                break;
            case "bits":
            {
                var source = Source();
                var code = take("code")?.ToLowerInvariant() ?? throw new ScopeException("bi: give code=", Bus.Codes);
                var lsb = take("lsb") != null;
                var units = Bus.LineCode(c, source, code, out var found, Number("baud", 'f'), lsb, level);
                report = Bus.Digest(c, $"{source} {code} {Units.Si(found, "bit/s")}", units, Filters.Read(take), few: 20);
                break;
            }
            case "modbus":
            {
                var (u, frames) = Bus.Modbus(c, Source(), Number("baud", 'f'), take("fmt"));
                report = Bus.Digest(c, $"Modbus RTU {Units.Si(u.Baud, "Bd")} {u.Format}{(frames.Any(f => f.Text.Contains(Bus.NotJudged)) ? " ( the last request: answer not judged, the capture ends too soon )" : "")}", frames, Filters.Read(take));
                break;
            }
            case "nmea":
            {
                var (u, sentences) = Bus.Nmea(c, Source(), Number("baud", 'f'));
                report = Bus.Digest(c, $"NMEA {Units.Si(u.Baud, "Bd")}", sentences, Filters.Read(take), t => t.Split(',')[0]);
                break;
            }
            case "detect":
            {
                string[] sources = [.. words.Select(w => w.ToLowerInvariant())];
                // a wire of a bus of several lines is not tried as a link of its own
                var taken = Detect.Buses(c, sources).SelectMany(b => b.Wires).Select(w => w.Source.ToLowerInvariant()).ToHashSet();
                var proven = Probe.Protocols(c, sources).Where(p => !taken.Contains(p.Source)).ToList();
                report = Detect.Told(c, sources, proven.Count > 0);
                Probe.Add(report, proven);
                break;
            }
            case var _ when Bus.Wired.Contains(command):
            {
                var (head, units) = Bus.Read(c, command, () => Source(), take);
                report = Bus.Digest(c, head, units, Filters.Read(take), t => Bus.Kind(command, t), command == "i2s" ? 20 : 24);
                break;
            }
            case "crc":
            {
                var u = c.Uart(Source(), Number("baud", 'f'), take("fmt"));
                var frames = Bus.Frames(u, c.Rate, 2);
                report = Bus.FindCrc([.. frames.Skip(u.Doubtful > 0 ? 1 : 0).Select(f => f.Bytes)]);
                break;
            }
            default:
                throw new ScopeException($"unknown command {command}", "see h analysis");
        }
        return (report, c);
    }

    // from= to= : times from the trigger ( -1ms 2.2ms ) or sample numbers
    internal static (int From, int To) Window(Capture c, string? from, string? to)
    {
        int At(string? t, int fallback) =>
            t == null ? fallback :
            t.EndsWith('s') ? Math.Clamp((int)Math.Round(c.Sample(Units.Parse(t, 's', "from/to"))), 0, c.Count) :
            int.TryParse(t, out var n) ? Math.Clamp(n, 0, c.Count) : throw new ScopeException($"bad value {t}", "a time like 2.2ms, or a sample number");
        int a = At(from, 0), b = At(to, c.Count);
        return b > a ? (a, b) : throw new ScopeException("nothing between from and to", $"the capture is t={Report.At(c.Time(0))}..{Report.At(c.Time(c.Count))}");
    }

    static byte[] Bytes(IEnumerable<string> words)
    {
        var hex = string.Concat(words.Select(w => w.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? w[2..] : w)).Replace(",", "").Replace(":", "");
        try
        {
            return Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            throw new ScopeException($"cc: not hex bytes: {string.Join(' ', words)}", "for example cc 01 03 00 00 00 02 C4 0B");
        }
    }
}
