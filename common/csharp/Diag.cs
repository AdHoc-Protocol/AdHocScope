// What the messages of a car mean: ISO 15765-2 ( ISO-TP ) joins CAN frames into messages; OBD-II ( SAE J1979 ), UDS
// ( ISO 14229 ) and KWP2000 ( ISO 14230 ) services, parameters and fault codes are told from the bytes whichever bus
// carried them - CAN, K-line, J1850, LIN. SAE J1939 of trucks and machines by its parameter groups. Pure.

using System.Text;

namespace AdHocScope;

/// <summary>One whole diagnostic message: From / To - samples; Source - who sent it ( "7E8", "ecu 10" ).</summary>
public sealed record DiagMessage(double From, double To, string Source, byte[] Data, string? Fault = null);

public static partial class Bus
{
    // ------------------------------------------------------------------------------------------- ISO-TP

    /// <summary>A CAN identifier that diagnostics use: 0x600..0x7FF of 11 bits, 0x18DAxxxx and 0x18DB33F1 of 29.</summary>
    public static bool DiagId(uint id, bool extended) =>
        extended ? (id & 0x00FF0000) is 0x00DA0000 or 0x00DB0000 : id is >= 0x600 and <= 0x7FF;

    /// <summary>The messages of the frames: single frames, and first and consecutive ones joined. of: which frames take part.</summary>
    public static List<DiagMessage> IsoTp(IEnumerable<CanFrame> frames, Func<CanFrame, bool>? of = null)
    {
        of ??= f => DiagId(f.Id, f.Extended);
        var found = new List<DiagMessage>();
        var open = new Dictionary<uint, (double From, double To, byte[] Data, int Got, int Next)>();
        foreach (var f in frames.Where(f => (f.Fault == null || f.Fault.StartsWith("no ack")) && !f.Remote && f.Data.Length >= 1 && of(f)))
        {
            var d = f.Data;
            var source = f.Id.ToString(f.Extended ? "X8" : "X3");
            var type = d[0] >> 4;
            if (type == 0)
            {
                // CAN FD writes a longer single frame as 00 and the length
                var (length, start) = (d[0] & 15) > 0 ? (d[0] & 15, 1) : d.Length > 8 ? (d[1], 2) : (0, 1);
                if (length > 0 && start + length <= d.Length)
                    found.Add(new DiagMessage(f.From, f.To, source, d[start..(start + length)]));
            }
            else if (type == 1 && d.Length >= 8)
            {
                var total = (d[0] & 15) << 8 | d[1];
                var at = 2;
                if (total == 0)
                    (total, at) = (d[2] << 24 | d[3] << 16 | d[4] << 8 | d[5], 6);
                if (total > d.Length - at && total < 1 << 20)
                {
                    var data = new byte[total];
                    d.AsSpan(at).CopyTo(data);
                    open[f.Id] = (f.From, f.To, data, d.Length - at, 1);
                }
            }
            else if (type == 2 && open.TryGetValue(f.Id, out var m))
            {
                if ((d[0] & 15) != (m.Next & 15))
                {
                    found.Add(new DiagMessage(m.From, f.To, source, m.Data[..m.Got], $"ISO-TP: consecutive frame {d[0] & 15} where {m.Next & 15} was due, frames are lost"));
                    open.Remove(f.Id);
                    continue;
                }
                var take = Math.Min(d.Length - 1, m.Data.Length - m.Got);
                d.AsSpan(1, take).CopyTo(m.Data.AsSpan(m.Got));
                m = (m.From, f.To, m.Data, m.Got + take, m.Next + 1);
                if (m.Got >= m.Data.Length)
                {
                    found.Add(new DiagMessage(m.From, m.To, source, m.Data));
                    open.Remove(f.Id);
                }
                else
                    open[f.Id] = m;
            }
            else if (type == 3 && (d[0] & 15) == 2)
                found.Add(new DiagMessage(f.From, f.To, source, [], "ISO-TP: flow control says overflow, the receiver cannot take the message"));
        }
        foreach (var (id, m) in open)
            found.Add(new DiagMessage(m.From, m.To, id.ToString(id > 0x7FF ? "X8" : "X3"), m.Data[..m.Got], $"ISO-TP: cut after {m.Got} of {m.Data.Length} bytes: no flow control, or the record ended"));
        found.Sort((a, b) => a.From.CompareTo(b.From));
        return found;
    }

    // ------------------------------------------------------------------------------------------- the services

    /// <summary>The service byte of an answer: the request + 0x40, or 7F of a refusal.</summary>
    public static bool IsAnswer(byte[] m) => m.Length > 0 && (m[0] is >= 0x40 and <= 0x7F || m[0] is 0xC1 or 0xC2 or 0xC3 or 0xC5 or >= 0xF0 and <= 0xF7);

    static string Service(int sid) => sid switch
    {
        0x01 => "current data", 0x02 => "freeze frame", 0x03 => "stored fault codes", 0x04 => "clear fault codes", 0x05 => "oxygen sensor tests",
        0x06 => "monitor tests", 0x07 => "pending fault codes", 0x08 => "control of a system", 0x09 => "vehicle information", 0x0A => "permanent fault codes",
        0x10 => "diagnostic session", 0x11 => "ECU reset", 0x13 => "read fault codes ( KWP )", 0x14 => "clear fault codes", 0x17 => "status of fault codes ( KWP )",
        0x18 => "fault codes by status ( KWP )", 0x19 => "read fault code information", 0x1A => "ECU identification ( KWP )", 0x20 => "stop session",
        0x21 => "read data by local id", 0x22 => "read data by identifier", 0x23 => "read memory", 0x24 => "read scaling", 0x27 => "security access",
        0x28 => "communication control", 0x29 => "authentication", 0x2A => "read data periodically", 0x2C => "define data identifier",
        0x2E => "write data by identifier", 0x2F => "input output control", 0x30 => "control by local id ( KWP )", 0x31 => "routine control",
        0x34 => "request download", 0x35 => "request upload", 0x36 => "transfer data", 0x37 => "end of transfer", 0x3B => "write data by local id",
        0x3D => "write memory", 0x3E => "tester present", 0x81 => "start communication", 0x82 => "stop communication", 0x83 => "timing parameters",
        0x85 => "fault code setting", 0x86 => "response on event",
        // the node services of LIN
        0xB0 => "assign node address", 0xB1 => "assign frame identifier", 0xB2 => "read by identifier", 0xB3 => "conditional change of node address",
        0xB4 => "data dump", 0xB6 => "save configuration", 0xB7 => "assign frame identifier range", _ => $"service {sid:X2}",
    };

    static string Refusal(int code) => code switch
    {
        0x10 => "general reject", 0x11 => "service not supported", 0x12 => "sub-function not supported", 0x13 => "wrong length or format",
        0x14 => "answer too long", 0x21 => "busy, repeat", 0x22 => "conditions not correct", 0x24 => "wrong sequence of requests",
        0x25 => "no answer from a sub-component", 0x26 => "a fault prevents it", 0x31 => "request out of range ( no such identifier )",
        0x33 => "security access denied", 0x34 => "authentication required", 0x35 => "invalid key", 0x36 => "too many attempts", 0x37 => "wait: the time delay has not passed",
        0x70 => "download not accepted", 0x71 => "transfer suspended", 0x72 => "programming failed", 0x73 => "wrong block sequence counter",
        0x78 => "received, answer pending", 0x7E => "sub-function not supported in this session", 0x7F => "service not supported in this session",
        0x81 => "engine speed too high", 0x82 => "engine speed too low", 0x83 => "engine is running", 0x84 => "engine is not running",
        0x88 => "vehicle speed too high", 0x92 => "voltage too high", 0x93 => "voltage too low", _ => $"code {code:X2}",
    };

    /// <summary>Two bytes of an OBD-II fault code as it is written ( P0335 ) with what it is, where known.</summary>
    public static string Dtc(int high, int low)
    {
        var code = $"{"PCBU"[high >> 6]}{high >> 4 & 3}{high & 15:X}{low:X2}";
        // the two bytes are the code: P0335 is 0335, U0100 is C100
        var what = (high << 8 | low) switch
        {
            0x0300 => "random misfire", >= 0x0301 and <= 0x0309 => $"misfire cylinder {low}",
            >= 0x0010 and <= 0x0015 => "camshaft position timing / actuator",
            >= 0x0016 and <= 0x0019 => "crankshaft - camshaft correlation: timing chain, belt or phaser",
            >= 0x0100 and <= 0x0104 => "mass air flow circuit", >= 0x0105 and <= 0x0109 => "manifold pressure circuit",
            >= 0x0110 and <= 0x0114 => "intake air temperature circuit", >= 0x0115 and <= 0x0119 => "coolant temperature circuit",
            >= 0x0120 and <= 0x0124 => "throttle / pedal position sensor A", >= 0x0130 and <= 0x0167 => "oxygen sensor",
            0x0171 or 0x0174 => "system too lean", 0x0172 or 0x0175 => "system too rich", >= 0x0200 and <= 0x0212 => "injector circuit",
            >= 0x0325 and <= 0x0334 => "knock sensor", 0x0335 => "crankshaft position sensor A circuit", 0x0336 => "crankshaft sensor A range / performance",
            0x0337 or 0x0338 or 0x0339 => "crankshaft sensor A signal low / high / intermittent", 0x0340 => "camshaft position sensor circuit",
            0x0341 => "camshaft sensor range / performance", 0x0342 or 0x0343 or 0x0344 => "camshaft sensor signal low / high / intermittent",
            >= 0x0350 and <= 0x0362 => "ignition coil circuit", 0x0420 or 0x0430 => "catalyst efficiency low", >= 0x0440 and <= 0x0457 => "evaporative emission system",
            >= 0x0500 and <= 0x0503 => "vehicle speed sensor", >= 0x0505 and <= 0x0507 => "idle control", 0x0562 => "system voltage low", 0x0563 => "system voltage high",
            >= 0x0600 and <= 0x0606 => "control module / internal communication", >= 0x0700 and <= 0x0999 => "transmission",
            0xC001 => "high speed CAN bus", 0xC073 => "CAN bus off", 0xC100 => "lost communication with the engine controller",
            0xC101 => "lost communication with the transmission controller", 0xC121 => "lost communication with ABS", 0xC140 => "lost communication with the body controller",
            0xC155 => "lost communication with the instrument cluster", _ => "",
        };
        return what.Length > 0 ? $"{code} ( {what} )" : code;
    }

    /// <summary>One parameter of OBD-II service 01 / 02: its name, value and unit; null: not decoded.</summary>
    public static (string Name, double Value, string Unit)? Pid(int pid, ReadOnlySpan<byte> d)
    {
        if (d.Length == 0)
            return null;
        double a = d[0], ab = d.Length > 1 ? d[0] * 256 + d[1] : 0;
        var two = d.Length > 1;
        return pid switch
        {
            0x04 => ("engine load", a / 2.55, "%"), 0x05 => ("coolant temperature", a - 40, "C"),
            0x06 => ("short term fuel trim bank 1", a / 1.28 - 100, "%"), 0x07 => ("long term fuel trim bank 1", a / 1.28 - 100, "%"),
            0x08 => ("short term fuel trim bank 2", a / 1.28 - 100, "%"), 0x09 => ("long term fuel trim bank 2", a / 1.28 - 100, "%"),
            0x0A => ("fuel pressure", a * 3, "kPa"), 0x0B => ("manifold pressure", a, "kPa"), 0x0C when two => ("engine speed", ab / 4, "rpm"),
            0x0D => ("vehicle speed", a, "km/h"), 0x0E => ("ignition advance", a / 2 - 64, "deg"), 0x0F => ("intake air temperature", a - 40, "C"),
            0x10 when two => ("air flow", ab / 100, "g/s"), 0x11 => ("throttle position", a / 2.55, "%"),
            >= 0x14 and <= 0x1B => ($"oxygen sensor {pid - 0x13} voltage", a / 200, "V"), 0x1F when two => ("run time", ab, "s"),
            0x21 when two => ("distance with the fault lamp on", ab, "km"), 0x23 when two => ("fuel rail pressure", ab * 10, "kPa"),
            0x2C => ("commanded EGR", a / 2.55, "%"), 0x2F => ("fuel level", a / 2.55, "%"), 0x31 when two => ("distance since the codes were cleared", ab, "km"),
            0x33 => ("barometric pressure", a, "kPa"), >= 0x3C and <= 0x3F when two => ($"catalyst temperature {pid - 0x3B}", ab / 10 - 40, "C"),
            0x42 when two => ("control module voltage", ab / 1000, "V"), 0x43 when two => ("absolute load", ab / 2.55, "%"),
            0x44 when two => ("commanded lambda", ab / 32768, ""), 0x45 => ("relative throttle", a / 2.55, "%"), 0x46 => ("ambient temperature", a - 40, "C"),
            0x47 or 0x48 => ("absolute throttle", a / 2.55, "%"), 0x49 or 0x4A or 0x4B => ("accelerator pedal", a / 2.55, "%"),
            0x4C => ("commanded throttle", a / 2.55, "%"), 0x52 => ("ethanol in the fuel", a / 2.55, "%"), 0x5A => ("relative accelerator pedal", a / 2.55, "%"),
            0x5B => ("hybrid battery charge", a / 2.55, "%"), 0x5C => ("oil temperature", a - 40, "C"), 0x5E when two => ("fuel rate", ab / 20, "L/h"),
            0x61 or 0x62 => ("engine torque", a - 125, "%"), 0x63 when two => ("reference torque", ab, "Nm"),
            _ => null,
        };
    }

    static string Ascii(ReadOnlySpan<byte> d)
    {
        var s = new StringBuilder();
        foreach (var b in d)
            if (b is >= 32 and < 127)
                s.Append((char)b);
        return s.ToString();
    }

    static string Did(int id) => id switch
    {
        0xF186 => " ( active session )", 0xF187 => " ( part number )", 0xF189 => " ( software version )", 0xF18A => " ( supplier )", 0xF18B => " ( manufacture date )",
        0xF18C => " ( serial number )", 0xF190 => " ( VIN )", 0xF191 => " ( hardware number )", 0xF193 => " ( hardware version )", 0xF195 => " ( software version )",
        0xF197 => " ( system name )", 0xF19E => " ( diagnostic data file )", _ => "",
    };

    /// <summary>What one diagnostic message says, a request or an answer of OBD-II, UDS or KWP2000.</summary>
    public static string Meaning(byte[] m)
    {
        if (m.Length == 0)
            return "";
        int sid = m[0];
        if (sid == 0x7F && m.Length >= 3)
            return $"REFUSED {Service(m[1])}: {Refusal(m[2])}";
        var answer = IsAnswer(m);
        var service = answer ? sid - 0x40 : sid;
        var rest = m.AsSpan(1);
        var head = answer ? "answer " + Service(service) : Service(service);
        string Values(ReadOnlySpan<byte> d) => d.Length == 0 ? "" : " " + Hex(d.ToArray(), 32);
        switch (service)
        {
            case 0x01 or 0x02:
            {
                if (rest.Length == 0)
                    return head;
                int pid = rest[0];
                var data = rest[1..];
                if (service == 2 && data.Length > 0)
                    data = data[1..]; // the number of the freeze frame
                var label = $"PID {pid:X2}";
                if (!answer)
                    return $"{head} {label}{(Pid(pid, [0, 0]) is { } k ? $" ( {k.Name} )" : "")}";
                if (pid is 0x00 or 0x20 or 0x40 or 0x60 && data.Length >= 4)
                {
                    var supported = new List<string>();
                    for (var i = 0; i < 32; i++)
                        if ((data[i / 8] >> (7 - i % 8) & 1) != 0)
                            supported.Add((pid + i + 1).ToString("X2"));
                    return $"{head}: PIDs {string.Join(' ', supported)}";
                }
                if (pid == 0x01 && data.Length >= 4)
                    return $"{head}: fault lamp {((data[0] & 0x80) != 0 ? "ON" : "off")}, {data[0] & 0x7F} fault codes stored";
                if (Pid(pid, data) is { } v)
                    return $"{head}: {v.Name} {Units.Fixed(v.Value, v.Value % 1 == 0 ? 0 : 2)} {v.Unit}";
                return $"{head} {label}:{Values(data)}";
            }
            case 0x03 or 0x07 or 0x0A:
            {
                if (!answer)
                    return head;
                // over CAN a count comes first; over the older buses the pairs only, padded with zeros
                var data = rest.Length % 2 == 1 ? rest[1..] : rest;
                var codes = new List<string>();
                for (var i = 0; i + 1 < data.Length; i += 2)
                    if (data[i] != 0 || data[i + 1] != 0)
                        codes.Add(Dtc(data[i], data[i + 1]));
                return codes.Count == 0 ? $"{head}: none" : $"{head}: {string.Join(", ", codes)}";
            }
            case 0x04:
                return answer ? "answer: fault codes cleared" : "clear fault codes";
            case 0x09:
                if (rest.Length == 0)
                    return head;
                var info = rest[0] switch { 0x02 => "VIN", 0x04 => "calibration id", 0x06 => "calibration check number", 0x0A => "ECU name", _ => $"item {rest[0]:X2}" };
                return !answer ? $"{head}: {info}" : rest[0] == 0x06 ? $"{head}: {info}{Values(rest[1..])}" : $"{head}: {info} {Ascii(rest[1..])}";
            case 0x10:
                return $"{head} {(rest.Length == 0 ? "" : (rest[0] & 0x7F) switch { 1 => "default", 2 => "programming", 3 => "extended", 0x81 => "standard ( KWP )", 0x85 => "programming ( KWP )", 0x89 => "extended ( KWP )", _ => rest[0].ToString("X2") })}";
            case 0x19:
                if (answer && rest.Length >= 1 && rest[0] is 0x02 or 0x0A && rest.Length >= 2)
                {
                    var codes = new List<string>();
                    for (var i = 2; i + 3 < rest.Length; i += 4)
                        codes.Add($"{Dtc(rest[i], rest[i + 1])}-{rest[i + 2]:X2} status {rest[i + 3]:X2}{((rest[i + 3] & 1) != 0 ? " present now" : (rest[i + 3] & 8) != 0 ? " confirmed" : " stored")}");
                    return codes.Count == 0 ? $"{head}: none" : $"{head}: {string.Join(", ", codes)}";
                }
                return $"{head}{Values(rest)}";
            case 0x18 or 0x13:
                if (answer && rest.Length >= 1)
                {
                    var codes = new List<string>();
                    for (var i = 1; i + 2 < rest.Length; i += 3)
                        codes.Add($"{Dtc(rest[i], rest[i + 1])} status {rest[i + 2]:X2}");
                    return codes.Count == 0 ? $"{head}: none" : $"{head}: {string.Join(", ", codes)}";
                }
                return $"{head}{Values(rest)}";
            case 0x22 or 0x2E:
                if (rest.Length >= 2)
                {
                    var id = rest[0] << 8 | rest[1];
                    var data = rest[2..];
                    var text = Ascii(data);
                    return $"{head} {id:X4}{Did(id)}{(data.Length == 0 ? "" : text.Length >= data.Length * 0.8 && data.Length > 3 ? $": {text}" : ":" + Values(data))}";
                }
                return head;
            case 0x27:
                if (rest.Length == 0)
                    return head;
                var seed = (rest[0] & 1) == 1;
                return $"{head}: {(seed ? answer ? "seed" : "seed request" : answer ? "key accepted" : "key")} level {(rest[0] + 1) / 2}{Values(rest[1..])}";
            case 0x3E:
                return head;
            default:
                return head + Values(rest);
        }
    }

    // ------------------------------------------------------------------------------------------- what an exchange gave

    /// <summary>The diagnostic messages of a bus as a whole: what was asked, what answered, fault codes, live values,
    /// refusals, requests without an answer.</summary>
    public static Report Diagnostics(Capture c, string head, IReadOnlyList<DiagMessage> messages, Filters ask)
    {
        var report = new Report();
        var units = messages.Select(m => new Decoded(m.From, m.To, $"{m.Source} {(IsAnswer(m.Data) ? "<" : ">")} {Meaning(m.Data)}  [{Hex(m.Data, 12)}]", m.Fault, m.Data)).ToList();
        if (ask.Any || ask.List || ask.Limit != null)
            return Digest(c, head, units, ask);

        var requests = 0;
        var answered = 0;
        var waiting = new List<(int Sid, DiagMessage Request)>();
        // the codes of each module and kind apart: who reported what decides where to look
        var codes = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var values = new SortedDictionary<string, (double Min, double Max, double Last, string Unit, int Count)>();
        var told = new List<string>();
        var refused = new List<string>();
        var delays = new List<double>();
        foreach (var m in messages)
        {
            var d = m.Data;
            if (d.Length == 0)
                continue;
            if (!IsAnswer(d))
            {
                requests++;
                if (d[0] != 0x3E)
                    waiting.Add((d[0], m));
                else
                    requests--;
                continue;
            }
            var sid = d[0] == 0x7F && d.Length > 1 ? d[1] : d[0] - 0x40;
            var pending = d[0] == 0x7F && d.Length > 2 && d[2] == 0x78;
            var at = waiting.FindLastIndex(w => w.Sid == sid);
            if (at >= 0 && !pending)
            {
                delays.Add((m.From - waiting[at].Request.To) / c.Rate);
                answered++;
                waiting.RemoveAt(at);
            }
            if (d[0] == 0x7F)
            {
                if (!pending)
                    refused.Add($"t={Report.At(c.Time(m.From))} {m.Source}: {Meaning(d)}");
                continue;
            }
            var meaning = Meaning(d);
            if (sid is 0x03 or 0x07 or 0x0A or 0x19 or 0x18 or 0x13 && meaning.Contains(": "))
            {
                var list = meaning[(meaning.IndexOf(": ", StringComparison.Ordinal) + 2)..];
                if (list != "none")
                {
                    var from = m.Source + sid switch { 0x03 => " stored", 0x07 => " pending", 0x0A => " permanent", _ => "" };
                    if (!codes.TryGetValue(from, out var of))
                        codes[from] = of = new SortedSet<string>(StringComparer.Ordinal);
                    foreach (var code in list.Split(", "))
                        of.Add(code);
                }
                else
                    told.Add($"{m.Source}: {Service(sid)}: none");
            }
            else if (sid is 0x01 or 0x02 && d.Length > 2 && Pid(d[1], d.AsSpan(sid == 2 ? 3 : 2)) is { } v)
            {
                var key = $"{m.Source} {(sid == 2 ? "freeze " : "")}{v.Name}";
                values[key] = values.TryGetValue(key, out var was)
                    ? (Math.Min(was.Min, v.Value), Math.Max(was.Max, v.Value), v.Value, v.Unit, was.Count + 1)
                    : (v.Value, v.Value, v.Value, v.Unit, 1);
            }
            else if (sid is 0x09 or 0x22 or 0x1A || sid == 0x01 || sid == 0x04 || sid == 0x14)
                told.Add($"{m.Source}: {meaning}");
        }

        report.Line($"{head}: {messages.Count} messages, {requests} requests, {answered} answered" +
                    (delays.Count > 0 ? $" in {Units.Si(delays.Min(), "s", 3)}..{Units.Si(delays.Max(), "s", 3)}" : "") +
                    $"{(messages.Count > 0 ? ", from " + string.Join(' ', messages.Select(m => m.Source).Distinct().Take(12)) : "")}");
        if (messages.Count == 0)
            return report.Line("no diagnostic message here: is a scan tool asking? the bus itself: ca / kl / j8");
        foreach (var (from, of) in codes)
            report.Line($"FAULT CODES {from}: {string.Join(", ", of)}");
        foreach (var v in values.Take(32))
            report.Line($"  {v.Key}: {Units.Fixed(v.Value.Last, v.Value.Last % 1 == 0 ? 0 : 2)} {v.Value.Unit}" +
                        (v.Value.Count > 1 && v.Value.Max > v.Value.Min ? $"  ( {Units.Fixed(v.Value.Min, 2)}..{Units.Fixed(v.Value.Max, 2)} over {v.Value.Count} )" : ""));
        foreach (var line in told.Distinct().Take(20))
            report.Line("  " + line);
        if (refused.Count > 0 || waiting.Count > 0 || messages.Any(m => m.Fault != null))
            report.Faulty();
        foreach (var line in refused.Take(8))
            report.Line("!! " + line);
        if (refused.Count > 8)
            report.Line($"!! ... {refused.Count - 8} more refusals");
        foreach (var w in waiting.Take(6))
            report.Line($"!! no answer: t={Report.At(c.Time(w.Request.From))} {w.Request.Source} {Meaning(w.Request.Data)}");
        if (waiting.Count > 6)
            report.Line($"!! ... {waiting.Count - 6} more requests without an answer");
        foreach (var bad in messages.Where(m => m.Fault != null).Take(4))
            report.Line($"!! t={Report.At(c.Time(bad.From))} {bad.Source}: {bad.Fault}");
        return report.Line("the messages one by one: list=on ( grep= since= until= )");
    }

    // ------------------------------------------------------------------------------------------- J1939

    /// <summary>The parameter group and the source address of a 29 bit identifier.</summary>
    public static (int Pgn, int Source, int Destination) J1939Id(uint id)
    {
        int page = (int)(id >> 24 & 3), format = (int)(id >> 16 & 0xFF), specific = (int)(id >> 8 & 0xFF);
        return (page << 16 | format << 8 | (format >= 240 ? specific : 0), (int)(id & 0xFF), format >= 240 ? 0xFF : specific);
    }

    public static string PgnName(int pgn) => pgn switch
    {
        0 => "TSC1 torque / speed control", 59392 => "acknowledgement", 59904 => "request", 60160 => "transport data", 60416 => "transport control",
        60928 => "address claimed", 61440 => "ERC1 retarder", 61441 => "EBC1 brakes", 61442 => "ETC1 transmission", 61443 => "EEC2 engine", 61444 => "EEC1 engine",
        61445 => "ETC2 gears", 65132 => "TCO1 tachograph", 65215 => "EBC2 wheel speeds", 65217 => "VDHR distance", 65226 => "DM1 active faults", 65227 => "DM2 stored faults",
        65248 => "VD vehicle distance", 65253 => "HOURS engine hours", 65254 => "TD time and date", 65257 => "LFC fuel used", 65262 => "ET1 engine temperatures",
        65263 => "EFL/P1 pressures", 65265 => "CCVS vehicle speed", 65266 => "LFE fuel economy", 65269 => "AMB ambient", 65270 => "IC1 intake", 65271 => "VEP1 electrical power",
        65272 => "TRF1 transmission fluids", 65276 => "DD dash display", >= 65280 and <= 65535 => "proprietary", 61184 => "proprietary A", _ => $"PGN {pgn}",
    };

    /// <summary>The signals of the common groups; all ones: the node has no such value.</summary>
    public static string PgnValues(int pgn, byte[] d)
    {
        if (d.Length < 8 && pgn != 65226 && pgn != 65227)
            return "";
        var o = new List<string>();
        void One(string name, int at, double scale, double offset, string unit)
        {
            if (d[at] < 0xFB)
                o.Add($"{name} {Short(d[at] * scale + offset)} {unit}");
        }
        void Two(string name, int at, double scale, double offset, string unit)
        {
            var raw = d[at] | d[at + 1] << 8;
            if (raw < 0xFB00)
                o.Add($"{name} {Short(raw * scale + offset)} {unit}");
        }
        switch (pgn)
        {
            case 61444: Two("engine speed", 3, 0.125, 0, "rpm"); One("torque", 2, 1, -125, "%"); break;
            case 61443: One("accelerator", 1, 0.4, 0, "%"); One("load", 2, 1, 0, "%"); break;
            case 65262: One("coolant", 0, 1, -40, "C"); One("fuel", 1, 1, -40, "C"); Two("oil", 2, 0.03125, -273, "C"); break;
            case 65263: One("fuel pressure", 0, 4, 0, "kPa"); One("oil level", 2, 0.4, 0, "%"); One("oil pressure", 3, 4, 0, "kPa"); break;
            case 65265: Two("speed", 1, 1.0 / 256, 0, "km/h"); break;
            case 65266: Two("fuel rate", 0, 0.05, 0, "L/h"); break;
            case 65269: One("barometer", 0, 0.5, 0, "kPa"); Two("ambient", 3, 0.03125, -273, "C"); break;
            case 65270: One("boost", 1, 2, 0, "kPa"); One("intake", 2, 1, -40, "C"); break;
            case 65271: Two("charging", 2, 0.05, 0, "V"); Two("battery", 4, 0.05, 0, "V"); Two("switched", 6, 0.05, 0, "V"); break;
            case 65276: One("fuel level", 1, 0.4, 0, "%"); break;
            case 65253:
                var hours = (uint)(d[0] | d[1] << 8 | d[2] << 16 | d[3] << 24);
                if (hours < 0xFB000000)
                    o.Add($"engine hours {Units.Fixed(hours * 0.05, 1)}");
                break;
            case 65226 or 65227:
                if (d.Length >= 6)
                {
                    o.Add($"lamps: malfunction {(d[0] >> 6 == 1 ? "ON" : "off")}, stop {((d[0] >> 4 & 3) == 1 ? "ON" : "off")}, warning {((d[0] >> 2 & 3) == 1 ? "ON" : "off")}");
                    for (var i = 2; i + 3 < d.Length; i += 4)
                    {
                        var spn = d[i] | d[i + 1] << 8 | (d[i + 2] >> 5) << 16;
                        var fmi = d[i + 2] & 31;
                        if (spn != 0 && spn != 0x7FFFF)
                            o.Add($"FAULT SPN {spn}{Spn(spn)} FMI {fmi} ( {Fmi(fmi)} ) x{d[i + 3] & 127}");
                    }
                }
                break;
        }
        return string.Join(", ", o);
    }

    static string Short(double x) => x.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    // the parameters fault codes of trucks and machines name most
    static string Spn(int spn) => spn switch
    {
        84 => " vehicle speed", 91 => " accelerator pedal", 94 => " fuel delivery pressure", 97 => " water in fuel", 100 => " engine oil pressure", 102 => " boost pressure",
        105 => " intake manifold temperature", 107 => " air filter differential pressure", 108 => " barometric pressure", 110 => " engine coolant temperature",
        111 => " coolant level", 157 => " fuel rail pressure", 158 => " keyswitch voltage", 168 => " battery voltage", 171 => " ambient air temperature",
        174 => " fuel temperature", 175 => " engine oil temperature", 177 => " transmission oil temperature", 183 => " fuel rate", 190 => " engine speed",
        411 => " EGR differential pressure", 412 => " EGR temperature", 627 => " power supply", 629 => " engine controller", 636 => " camshaft position sensor",
        637 => " crankshaft position sensor", 639 => " J1939 network", >= 651 and <= 662 => $" injector cylinder {spn - 650}", 723 => " camshaft speed sensor",
        1569 => " engine torque derate", 1761 => " exhaust fluid tank level", 3031 => " exhaust fluid tank temperature", 3216 => " NOx before the catalyst",
        3226 => " NOx after the catalyst", 3251 => " particulate filter differential pressure", 3719 => " particulate filter soot load", 4364 => " NOx catalyst efficiency",
        _ => "",
    };

    static string Fmi(int fmi) => fmi switch
    {
        0 => "above the range", 1 => "below the range", 2 => "erratic", 3 => "voltage high or short to supply", 4 => "voltage low or short to ground", 5 => "current low or open",
        6 => "current high or short to ground", 7 => "mechanical system not responding", 8 => "abnormal frequency", 9 => "abnormal update rate", 10 => "abnormal rate of change",
        12 => "bad device", 13 => "out of calibration", 14 => "special instructions", 16 => "above normal, moderate", 18 => "below normal, moderate", 19 => "bad network data", _ => "other",
    };

    /// <summary>The parameter groups of a J1939 bus, the longer ones joined from their transport frames.</summary>
    public static Report J1939(Capture c, string head, IReadOnlyList<CanFrame> frames, Filters ask)
    {
        var messages = new List<(double From, double To, int Pgn, int Source, byte[] Data)>();
        var open = new Dictionary<int, (int Pgn, byte[] Data, int Packets, double From)>();
        foreach (var f in frames.Where(f => f.Extended && (f.Fault == null || f.Fault.StartsWith("no ack"))))
        {
            var (pgn, source, _) = J1939Id(f.Id);
            var d = f.Data;
            if (pgn == 60416 && d.Length == 8 && d[0] is 32 or 16) // announced: a broadcast, or a request to send
                open[source] = (d[5] | d[6] << 8 | d[7] << 16, new byte[Math.Min(d[1] | d[2] << 8, 1785)], d[3], f.From);
            else if (pgn == 60160 && d.Length == 8 && open.TryGetValue(source, out var m))
            {
                var at = (d[0] - 1) * 7;
                if (at >= 0 && at < m.Data.Length)
                    d.AsSpan(1, Math.Min(7, m.Data.Length - at)).CopyTo(m.Data.AsSpan(at));
                if (d[0] == m.Packets)
                {
                    messages.Add((m.From, f.To, m.Pgn, source, m.Data));
                    open.Remove(source);
                }
            }
            else if (pgn != 60416)
                messages.Add((f.From, f.To, pgn, source, d));
        }
        var units = messages.Select(m => new Decoded(m.From, m.To, $"{PgnName(m.Pgn)} from {m.Source:X2}: {(PgnValues(m.Pgn, m.Data) is { Length: > 0 } v ? v : Hex(m.Data, 16))}", null, m.Data)).ToList();
        if (ask.Any || ask.List || ask.Limit != null)
            return Digest(c, head, units, ask);
        var report = new Report().Line($"{head}: {messages.Count} parameter groups from {messages.Select(m => m.Source).Distinct().Count()} nodes");
        var groups = messages.GroupBy(m => (m.Pgn, m.Source)).OrderBy(g => g.Key.Source).ThenBy(g => g.Key.Pgn).ToList();
        foreach (var g in groups.Take(32))
        {
            var last = g.Last();
            var pace = Pace(c, [.. g.Select(m => m.From)]);
            report.Line($"  {g.Count(),5} x {PgnName(g.Key.Pgn)} ( {g.Key.Pgn} ) from {g.Key.Source:X2}{(pace.Length > 0 ? ", " + pace : "")}: " +
                        (PgnValues(g.Key.Pgn, last.Data) is { Length: > 0 } v ? v : Hex(last.Data, 16)));
        }
        if (groups.Count > 32)
            report.Line($"  ... {groups.Count - 32} more groups: grep=");
        return report;
    }
}
