// The buses a board repair meets: SMBus / PMBus with what the registers of a battery, a charger or a voltage
// regulator mean, USB Power Delivery on the CC wire, HDMI CEC, and FlexRay of the cars that have it. Pure.

using System.Text;

namespace AdHocScope;

public static partial class Bus
{
    // ------------------------------------------------------------------------------------------- SMBus, PMBus

    // the units of a register: its name and how its bytes read
    enum Reads { Hex, MilliVolt, MilliAmp, MilliAmpSigned, MilliAmpHour, Percent, Kelvin10, Count, Text, Linear11, Linear16, Exponent, StatusWord, StatusByte, BatteryStatus }

    static (string Name, Reads As) Register(string chip, int command) => chip switch
    {
        "sbs" => command switch
        {
            0x00 => ("ManufacturerAccess", Reads.Hex), 0x03 => ("BatteryMode", Reads.Hex), 0x08 => ("Temperature", Reads.Kelvin10), 0x09 => ("Voltage", Reads.MilliVolt),
            0x0A => ("Current", Reads.MilliAmpSigned), 0x0B => ("AverageCurrent", Reads.MilliAmpSigned), 0x0C => ("MaxError", Reads.Percent), 0x0D => ("RelativeStateOfCharge", Reads.Percent),
            0x0E => ("AbsoluteStateOfCharge", Reads.Percent), 0x0F => ("RemainingCapacity", Reads.MilliAmpHour), 0x10 => ("FullChargeCapacity", Reads.MilliAmpHour),
            0x14 => ("ChargingCurrent", Reads.MilliAmp), 0x15 => ("ChargingVoltage", Reads.MilliVolt), 0x16 => ("BatteryStatus", Reads.BatteryStatus), 0x17 => ("CycleCount", Reads.Count),
            0x18 => ("DesignCapacity", Reads.MilliAmpHour), 0x19 => ("DesignVoltage", Reads.MilliVolt), 0x1A => ("SpecificationInfo", Reads.Hex), 0x1B => ("ManufactureDate", Reads.Hex),
            0x1C => ("SerialNumber", Reads.Count), 0x20 => ("ManufacturerName", Reads.Text), 0x21 => ("DeviceName", Reads.Text), 0x22 => ("DeviceChemistry", Reads.Text),
            0x3C => ("CellVoltage4", Reads.MilliVolt), 0x3D => ("CellVoltage3", Reads.MilliVolt), 0x3E => ("CellVoltage2", Reads.MilliVolt), 0x3F => ("CellVoltage1", Reads.MilliVolt),
            _ => ($"register {command:X2}", Reads.Hex),
        },
        "charger" => command switch
        {
            0x12 => ("ChargeOption", Reads.Hex), 0x13 => ("ChargerStatus", Reads.Hex), 0x14 => ("ChargingCurrent", Reads.MilliAmp), 0x15 => ("ChargingVoltage", Reads.MilliVolt),
            0x3E => ("MinSystemVoltage", Reads.Hex), 0x3F => ("InputCurrent", Reads.Hex), 0xFE => ("ManufacturerID", Reads.Hex), 0xFF => ("DeviceID", Reads.Hex),
            _ => ($"register {command:X2}", Reads.Hex),
        },
        "pmbus" => command switch
        {
            0x00 => ("PAGE", Reads.Count), 0x01 => ("OPERATION", Reads.Hex), 0x02 => ("ON_OFF_CONFIG", Reads.Hex), 0x03 => ("CLEAR_FAULTS", Reads.Hex), 0x19 => ("CAPABILITY", Reads.Hex),
            0x20 => ("VOUT_MODE", Reads.Exponent), 0x21 => ("VOUT_COMMAND", Reads.Linear16), 0x24 => ("VOUT_MAX", Reads.Linear16), 0x25 => ("VOUT_MARGIN_HIGH", Reads.Linear16),
            0x26 => ("VOUT_MARGIN_LOW", Reads.Linear16), 0x40 => ("VOUT_OV_FAULT_LIMIT", Reads.Linear16), 0x44 => ("VOUT_UV_FAULT_LIMIT", Reads.Linear16),
            0x46 => ("IOUT_OC_FAULT_LIMIT", Reads.Linear11), 0x4F => ("OT_FAULT_LIMIT", Reads.Linear11), 0x55 => ("VIN_OV_FAULT_LIMIT", Reads.Linear11),
            0x78 => ("STATUS_BYTE", Reads.StatusByte), 0x79 => ("STATUS_WORD", Reads.StatusWord), 0x7A => ("STATUS_VOUT", Reads.Hex), 0x7B => ("STATUS_IOUT", Reads.Hex),
            0x7C => ("STATUS_INPUT", Reads.Hex), 0x7D => ("STATUS_TEMPERATURE", Reads.Hex), 0x7E => ("STATUS_CML", Reads.Hex), 0x80 => ("STATUS_MFR", Reads.Hex),
            0x88 => ("READ_VIN", Reads.Linear11), 0x89 => ("READ_IIN", Reads.Linear11), 0x8B => ("READ_VOUT", Reads.Linear16), 0x8C => ("READ_IOUT", Reads.Linear11),
            0x8D => ("READ_TEMPERATURE_1", Reads.Linear11), 0x8E => ("READ_TEMPERATURE_2", Reads.Linear11), 0x90 => ("READ_FAN_SPEED_1", Reads.Linear11),
            0x96 => ("READ_POUT", Reads.Linear11), 0x97 => ("READ_PIN", Reads.Linear11), 0x98 => ("PMBUS_REVISION", Reads.Hex), 0x99 => ("MFR_ID", Reads.Text),
            0x9A => ("MFR_MODEL", Reads.Text), 0x9B => ("MFR_REVISION", Reads.Text), 0xAD => ("IC_DEVICE_ID", Reads.Hex), _ => ($"command {command:X2}", Reads.Hex),
        },
        _ => ($"register {command:X2}", Reads.Hex),
    };

    // the unit of a LINEAR11 value goes with the register
    static string Unit(string name) =>
        name.Contains("TEMPERATURE") || name.StartsWith("OT_", StringComparison.Ordinal) ? " C" : name.Contains("FAN") ? " rpm" :
        name.EndsWith("POUT", StringComparison.Ordinal) || name.EndsWith("PIN", StringComparison.Ordinal) ? " W" :
        name.Contains("IOUT") || name.Contains("IIN") ? " A" : name.Contains("VIN") || name.Contains("VOUT") ? " V" : "";

    // the data bytes a register has; 0 - not known
    static int Holds(string kind, int command, Reads reads, byte[] data) => reads switch
    {
        Reads.Text => data.Length > 0 && data[0] < data.Length ? data[0] + 1 : 0,
        Reads.StatusByte or Reads.Exponent => 1,
        Reads.Hex => kind switch
        {
            "pmbus" => command is 0x01 or 0x02 or 0x19 or 0x98 or (>= 0x7A and <= 0x80) ? 1 : 0,
            "sbs" or "charger" when !Register(kind, command).Name.StartsWith("register", StringComparison.Ordinal) => 2,
            _ => 0,
        },
        _ => kind == "pmbus" && command == 0 ? 1 : 2,
    };

    static string Bits(int value, string[] names)
    {
        var set = new List<string>();
        for (var i = 0; i < names.Length; i++)
            if ((value >> (names.Length - 1 - i) & 1) != 0 && names[i].Length > 0)
                set.Add(names[i]);
        return set.Count > 0 ? string.Join(' ', set) : "nothing";
    }

    static string Value(Reads reads, byte[] data, ref int? exponent)
    {
        if (data.Length == 0)
            return "";
        var word = data.Length >= 2 ? data[0] | data[1] << 8 : data[0];
        switch (reads)
        {
            case Reads.MilliVolt: return $"{word} mV";
            case Reads.MilliAmp: return $"{word} mA";
            case Reads.MilliAmpSigned: return $"{(short)word} mA ( {((short)word < 0 ? "discharging" : word == 0 ? "idle" : "charging")} )";
            case Reads.MilliAmpHour: return $"{word} mAh";
            case Reads.Percent: return $"{word} %";
            case Reads.Kelvin10: return $"{Units.Fixed(word / 10.0 - 273.15, 1)} C";
            case Reads.Count: return word.ToString();
            case Reads.Text:
                // a block read: the count, then the characters
                var text = data.Length > 1 && data[0] < data.Length ? data[1..(1 + data[0])] : data;
                return "\"" + new string([.. text.Where(b => b is >= 32 and < 127).Select(b => (char)b)]) + "\"";
            case Reads.Linear11:
            {
                var mantissa = word & 0x7FF;
                if (mantissa > 1023) mantissa -= 2048;
                var e = word >> 11;
                if (e > 15) e -= 32;
                return (mantissa * Math.Pow(2, e)).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            }
            case Reads.Linear16:
                return (word * Math.Pow(2, exponent ?? -9)).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " V" + (exponent == null ? " ( exponent -9 assumed, VOUT_MODE not seen )" : "");
            case Reads.Exponent:
                var x = data[0] & 31;
                exponent = x > 15 ? x - 32 : x;
                return $"linear, exponent {exponent}";
            case Reads.StatusWord:
                return $"{word:X4}: {Bits(word, ["VOUT", "IOUT", "INPUT", "MFR", "POWER_GOOD_OFF", "FANS", "OTHER", "UNKNOWN", "BUSY", "OFF", "VOUT_OV", "IOUT_OC", "VIN_UV", "TEMPERATURE", "CML", ""])}";
            case Reads.StatusByte:
                return $"{data[0]:X2}: {Bits(data[0], ["BUSY", "OFF", "VOUT_OV", "IOUT_OC", "VIN_UV", "TEMPERATURE", "CML", ""])}";
            case Reads.BatteryStatus:
                return $"{word:X4}: {Bits(word >> 4, ["OVER_CHARGED", "TERMINATE_CHARGE", "", "OVER_TEMP", "TERMINATE_DISCHARGE", "", "LOW_CAPACITY", "LOW_TIME", "INITIALIZED", "DISCHARGING", "FULL", "EMPTY"])}" +
                       ((word & 15) != 0 ? $" error {word & 15}" : "");
            default:
                return data.Length == 2 ? $"{word:X4}" : Hex(data, 16);
        }
    }

    /// <summary>The SMBus transactions of two lines: the register of each read or write by name and value. chip:
    /// sbs ( smart battery ), charger, pmbus, raw; not given: told by the address.</summary>
    public static Report SmBusReport(Capture c, string scl, string sda, string? chip, Filters ask)
    {
        if (chip is not (null or "sbs" or "charger" or "pmbus" or "raw"))
            throw new ScopeException($"pm: chip={chip}?", "chip=sbs|charger|pmbus|raw, or without it: by the address");
        var messages = c.I2c(scl, sda);
        var exponents = new Dictionary<int, int?>();
        var units = new List<Decoded>();
        var last = new SortedDictionary<(int Address, int Command, bool Read), (int Count, string Value, double From)>();
        var names = new Dictionary<int, string>();
        for (var i = 0; i < messages.Length; i++)
        {
            var m = messages[i];
            var kind = chip ?? (m.Address == 0x0B ? "sbs" : m.Address == 0x09 ? "charger" : m.Address is >= 0x50 and <= 0x57 ? "raw" : "pmbus");
            var end = (double)m.At;
            string text;
            string? fault = null;
            if (m.Nak[0])
            {
                text = $"{m.Address:X2} {(m.Read ? "read" : "write")}: nobody answers";
                fault = "nobody answers the address";
            }
            else
            {
                // a write of the command, then a repeated start and the read of its value
                I2cMessage? back = !m.Read && m.Data.Length >= 1 && i + 1 < messages.Length && messages[i + 1] is { Read: true, Restart: true } r && r.Address == m.Address ? r : null;
                if (back != null)
                    i++;
                if (m.Read && back == null)
                    text = $"{m.Address:X2} read without a command: {Hex(m.Data)}";
                else if (m.Data.Length == 0)
                    text = $"{m.Address:X2} address only ( quick command, a scan )";
                else
                {
                    var command = (int)m.Data[0];
                    var data = back?.Data ?? m.Data[1..];
                    // the packet error check: a CRC-8 of everything, the address bytes included
                    var all = new List<byte> { (byte)(m.Address << 1) };
                    all.AddRange(m.Data);
                    if (back != null)
                    {
                        all.Add((byte)(m.Address << 1 | 1));
                        all.AddRange(back.Data);
                    }
                    var computed = Crc(all.Take(all.Count - 1).ToArray(), 8, 0x07, 0, false, 0);
                    var pec = data.Length >= 2 && computed == all[^1];
                    var (name, reads) = kind == "raw" ? ($"at {command:X2}", Reads.Hex) : Register(kind, command);
                    // one byte more than the register holds is the check byte, right or not
                    var holds = Holds(kind, command, reads, data);
                    if (!pec && holds > 0 && data.Length == holds + 1)
                    {
                        fault = $"bad PEC: got {data[^1]:X2}, expected {computed:X2}";
                        data = data[..^1];
                    }
                    else if (pec)
                        data = data[..^1];
                    exponents.TryGetValue(m.Address, out var exponent);
                    var value = Value(reads, data, ref exponent);
                    if (reads == Reads.Linear11 && value.Length > 0)
                        value += Unit(name);
                    exponents[m.Address] = exponent;
                    var isRead = back != null;
                    text = $"{m.Address:X2} {(isRead ? "read" : data.Length == 0 ? "send" : "write")} {name}{(value.Length > 0 ? (isRead ? " = " : " <- ") + value : "")}{(pec ? " ( PEC ok )" : "")}";
                    if (fault == null && (back ?? m).Nak is var nak && !(isRead) && nak.Skip(1).Any(n => n))
                        fault = "a byte refused";
                    names[m.Address] = kind;
                    var key = (m.Address, command, isRead);
                    last.TryGetValue(key, out var was);
                    last[key] = (was.Count + 1, $"{name}{(value.Length > 0 ? (isRead ? " = " : " <- ") + value : "")}", m.At);
                }
                if (!m.Stopped && back == null)
                    fault ??= "no stop condition";
            }
            units.Add(new Decoded(m.At, end, text, fault));
        }
        var head = $"SMBus scl={scl} sda={sda}";
        if (ask.Any || ask.List || ask.Limit != null || units.Count <= 24)
            return Digest(c, head, units, ask);
        var report = new Report().Line($"{head}: {units.Count} transactions, {units.Count(u => u.Fault != null)} with faults");
        Faults(report, c, units);
        foreach (var device in names)
            report.Line($"{device.Key:X2}: {(device.Value == "sbs" ? "smart battery" : device.Value == "charger" ? "battery charger" : device.Value == "pmbus" ? "read as PMBus ( chip=raw if it is no regulator )" : "bytes")}");
        foreach (var (key, value) in last.Take(48))
            report.Line($"  {key.Address:X2} {value.Count,5} x {value.Value}");
        return report.Line("each transaction: list=on; grep= since= until= errors=on");
    }

    // ------------------------------------------------------------------------------------------- USB Power Delivery

    static readonly int[] PdSymbols = [0x1E, 0x09, 0x14, 0x15, 0x0A, 0x0B, 0x0E, 0x0F, 0x12, 0x13, 0x16, 0x17, 0x1A, 0x1B, 0x1C, 0x1D];
    const int Sync1 = 0x18, Sync2 = 0x11, Sync3 = 0x06, Rst1 = 0x07, Rst2 = 0x19, Eop = 0x0D;

    static string PdControl(int type) => type switch
    {
        1 => "GoodCRC", 2 => "GotoMin", 3 => "Accept", 4 => "Reject", 5 => "Ping", 6 => "PS_RDY", 7 => "Get_Source_Cap", 8 => "Get_Sink_Cap", 9 => "DR_Swap",
        10 => "PR_Swap", 11 => "VCONN_Swap", 12 => "Wait", 13 => "Soft_Reset", 16 => "Not_Supported", 17 => "Get_Source_Cap_Extended", 18 => "Get_Status", 20 => "Get_PPS_Status", _ => $"control {type}",
    };

    static string PdData(int type) => type switch
    {
        1 => "Source_Capabilities", 2 => "Request", 3 => "BIST", 4 => "Sink_Capabilities", 5 => "Battery_Status", 6 => "Alert", 8 => "Enter_USB", 9 => "EPR_Request", 10 => "EPR_Mode", 15 => "Vendor_Defined", _ => $"data {type}",
    };

    static string PdOffer(uint pdo)
    {
        string V(uint raw, double step) => Units.Fixed(raw * step, 2).TrimEnd('0').TrimEnd('.');
        return (pdo >> 30) switch
        {
            0 => $"{V(pdo >> 10 & 0x3FF, 0.05)} V {V(pdo & 0x3FF, 0.01)} A",
            1 => $"battery {V(pdo >> 10 & 0x3FF, 0.05)}..{V(pdo >> 20 & 0x3FF, 0.05)} V {V(pdo & 0x3FF, 0.25)} W",
            2 => $"variable {V(pdo >> 10 & 0x3FF, 0.05)}..{V(pdo >> 20 & 0x3FF, 0.05)} V {V(pdo & 0x3FF, 0.01)} A",
            _ => $"PPS {V(pdo >> 8 & 0xFF, 0.1)}..{V(pdo >> 17 & 0xFF, 0.1)} V {V(pdo & 0x7F, 0.05)} A",
        };
    }

    /// <summary>The messages of USB Power Delivery on a CC wire ( BMC, 300 kbit/s ), with their CRC.</summary>
    public static (Decoded[] Messages, uint[] Offers) UsbPd(Capture c, string source)
    {
        var line = Deglitch(Digitize(c[source], glitch: 2.5, minSwing: 0.3), c.Rate * 0.5e-6);
        var ui = c.Rate / 300_000;
        if (ui < 8)
            throw new ScopeException("pd: the rate is too low for 300 kbit/s", "rate=4m or more");
        var edges = line.Edges;
        var found = new List<Decoded>();
        var offers = Array.Empty<uint>();
        var i = 0;
        while (i + 1 < edges.Count)
        {
            // the bits of a burst: an interval of a unit is a zero, two halves are a one
            var bits = new List<byte>(512);
            var from = edges[i];
            var k = i;
            var unit = ui;
            while (k + 1 < edges.Count)
            {
                var d = edges[k + 1] - edges[k];
                if (d > unit * 0.75 && d < unit * 1.3)
                {
                    bits.Add(0);
                    unit += (d - unit) * 0.1;
                    k++;
                }
                else if (d > unit * 0.25 && d <= unit * 0.75 && k + 2 < edges.Count && edges[k + 2] - edges[k + 1] is var e && e > unit * 0.25 && e < unit * 0.75)
                {
                    bits.Add(1);
                    unit += (d + e - unit) * 0.1;
                    k += 2;
                }
                else
                    break;
            }
            var to = edges[k];
            i = k == i ? i + 1 : k + 1;
            if (bits.Count < 80)
                continue;

            int Symbol(int at)
            {
                if (at + 5 > bits.Count)
                    return -1;
                var v = 0;
                for (var b = 0; b < 5; b++)
                    v |= bits[at + b] << b;
                return v;
            }

            // the ordered set after the preamble: four symbols
            var start = -1;
            var kind = "";
            for (var at = 16; at + 20 <= bits.Count && start < 0; at++)
            {
                int a = Symbol(at), b = Symbol(at + 5), d = Symbol(at + 10), e = Symbol(at + 15);
                kind = (a, b, d, e) switch
                {
                    (Sync1, Sync1, Sync1, Sync2) => "", (Sync1, Sync1, Sync3, Sync3) => "cable ( SOP' ) ", (Sync1, Sync3, Sync1, Sync3) => "cable ( SOP'' ) ",
                    (Rst1, Rst1, Rst1, Rst2) => "Hard Reset", (Rst1, Sync1, Rst1, Sync3) => "Cable Reset", _ => null!,
                };
                if (kind != null)
                    start = at + 20;
            }
            if (start < 0)
            {
                found.Add(new Decoded(from, to, $"{bits.Count} bits", "no start of packet after the preamble"));
                continue;
            }
            if (kind is "Hard Reset" or "Cable Reset")
            {
                found.Add(new Decoded(from, to, kind, kind == "Hard Reset" ? "hard reset: one side gave up, power is cycled" : null));
                continue;
            }
            var bytes = new List<byte>();
            var ended = false;
            var low = -1;
            for (var at = start; at + 5 <= bits.Count + 1 && !ended; at += 5)
            {
                var s = Symbol(at);
                if (s == Eop || s < 0)
                {
                    ended = s == Eop;
                    break;
                }
                var nibble = Array.IndexOf(PdSymbols, s);
                if (nibble < 0)
                    break;
                if (low < 0)
                    low = nibble;
                else
                {
                    bytes.Add((byte)(low | nibble << 4));
                    low = -1;
                }
            }
            if (bytes.Count < 6)
            {
                found.Add(new Decoded(from, to, $"{kind}{bytes.Count} bytes", "too short"));
                continue;
            }
            var header = bytes[0] | bytes[1] << 8;
            var objects = header >> 12 & 7;
            var type = header & 31;
            var body = bytes.Count - 4;
            var good = Crc(bytes.ToArray().AsSpan(0, body), 32, 0x04C11DB7, 0xFFFFFFFF, true, 0xFFFFFFFF) == (uint)(bytes[body] | bytes[body + 1] << 8 | bytes[body + 2] << 16 | bytes[body + 3] << 24);
            var data = new uint[Math.Min(objects, (body - 2) / 4)];
            for (var n = 0; n < data.Length; n++)
                data[n] = (uint)(bytes[2 + n * 4] | bytes[3 + n * 4] << 8 | bytes[4 + n * 4] << 16 | bytes[5 + n * 4] << 24);
            var text = new StringBuilder(kind);
            text.Append(kind.Length > 0 ? "" : (header & 0x100) != 0 ? "source: " : "sink: ");
            text.Append((header & 0x8000) != 0 ? $"extended {type}" : objects == 0 ? PdControl(type) : PdData(type));
            if (objects > 0 && type == 1 && (header & 0x8000) == 0)
            {
                offers = data;
                text.Append(": ").Append(string.Join(", ", data.Select((p, n) => $"{n + 1}) {PdOffer(p)}")));
            }
            else if (objects > 0 && type == 2 && data.Length > 0)
            {
                var request = data[0];
                var position = (int)(request >> 28 & 15);
                var offer = position >= 1 && position <= offers.Length ? offers[position - 1] : 0;
                text.Append($": offer {position}{(offer != 0 ? $" ( {PdOffer(offer)} )" : "")}");
                text.Append(offer >> 30 == 3 ? $", {Units.Fixed((request >> 9 & 0x7FF) * 0.02, 2)} V {Units.Fixed((request & 0x7F) * 0.05, 2)} A" : $", {Units.Fixed((request >> 10 & 0x3FF) * 0.01, 2)} A");
                if ((request & 1 << 26) != 0)
                    text.Append(", CAPABILITY MISMATCH: the sink needs more than is offered");
            }
            else if (objects > 0)
                text.Append(": ").Append(string.Join(' ', data.Select(x => x.ToString("X8"))));
            text.Append($" [id {header >> 9 & 7}]");
            found.Add(new Decoded(from, to, text.ToString(), !good ? "CRC32 wrong" : !ended ? "no end of packet" : null, [.. bytes]));
        }
        return ([.. found], offers);
    }

    public static Report UsbPdReport(Capture c, string source, Filters ask)
    {
        var (messages, _) = UsbPd(c, source);
        var head = $"{source} USB PD";
        if (ask.Any || ask.List || ask.Limit != null)
            return Digest(c, head, messages, ask);
        var real = messages.Where(m => !m.Text.Contains("GoodCRC")).ToList();
        var report = new Report().Line($"{head}: {messages.Length} packets ( {messages.Length - real.Count} GoodCRC left out ), {messages.Count(m => m.Fault != null)} with faults");
        if (messages.Length == 0)
            return report.Line("no packet: the CC wire of the cable ( A5 or B5 ), a record that holds the moment of plugging in ( se trig=normal on its first edge )");
        Lines(report, c, real, 24);
        var accepted = real.FindLastIndex(m => m.Text.Contains("source: Accept"));
        var ready = real.FindLastIndex(m => m.Text.Contains("PS_RDY"));
        var request = real.LastOrDefault(m => m.Text.Contains("Request: offer"));
        report.Line(request == null ? "outcome: no Request from the sink seen: only the first offer, or the sink does not answer" :
            ready > 0 && accepted >= 0 ? $"outcome: contract made - {request.Text[(request.Text.IndexOf("offer", StringComparison.Ordinal))..request.Text.LastIndexOf(" [", StringComparison.Ordinal)]}" :
            "outcome: requested, but no Accept and PS_RDY of the source: refused, or the record ends before");
        if (messages.Count(m => !m.Text.Contains("GoodCRC") && m.Fault == null) > 0 && !messages.Any(m => m.Text.Contains("GoodCRC")))
            report.Line("!! no GoodCRC at all: nobody acknowledges, the other side does not receive");
        return report;
    }

    // ------------------------------------------------------------------------------------------- HDMI CEC

    static string CecAddress(int a) => a switch
    {
        0 => "TV", 1 or 2 or 9 => "recorder", 3 or 6 or 7 or 10 => "tuner", 4 or 8 or 11 => "player", 5 => "audio", 15 => "all", _ => a.ToString("X"),
    };

    static string CecOp(int op) => op switch
    {
        0x00 => "Feature Abort", 0x04 => "Image View On", 0x0D => "Text View On", 0x32 => "Set Menu Language", 0x36 => "Standby", 0x44 => "Key Pressed", 0x45 => "Key Released",
        0x46 => "Give OSD Name", 0x47 => "Set OSD Name", 0x70 => "System Audio Request", 0x71 => "Give Audio Status", 0x72 => "Set System Audio Mode", 0x7A => "Report Audio Status",
        0x80 => "Routing Change", 0x81 => "Routing Information", 0x82 => "Active Source", 0x83 => "Give Physical Address", 0x84 => "Report Physical Address",
        0x85 => "Request Active Source", 0x86 => "Set Stream Path", 0x87 => "Device Vendor ID", 0x89 => "Vendor Command", 0x8C => "Give Vendor ID", 0x8D => "Menu Request",
        0x8E => "Menu Status", 0x8F => "Give Power Status", 0x90 => "Report Power Status", 0x9D => "Inactive Source", 0x9E => "CEC Version", 0x9F => "Get CEC Version",
        0xA0 => "Vendor Command With ID", 0xC0 => "Initiate ARC", 0xC1 => "Report ARC Started", 0xC3 => "Request ARC Initiation", 0xFF => "Abort", _ => $"opcode {op:X2}",
    };

    // the parameters of a message as what they mean: a name as text, a physical address as a.b.c.d
    static string CecSaid(int op, byte[] p)
    {
        static string Place(byte a, byte b) => $"{a >> 4}.{a & 15}.{b >> 4}.{b & 15}";
        static string Name(IEnumerable<byte> text) => $"\"{new string([.. text.Select(x => x is >= 32 and < 127 ? (char)x : '.')])}\"";
        return op switch
        {
            0x47 => Name(p),
            0x64 when p.Length > 1 => Name(p.Skip(1)),
            0x32 => Name(p),
            0x82 or 0x9D or 0x86 or 0x70 or 0x81 when p.Length == 2 => Place(p[0], p[1]),
            0x80 when p.Length == 4 => $"{Place(p[0], p[1])} -> {Place(p[2], p[3])}",
            0x84 when p.Length == 3 => $"{Place(p[0], p[1])} ( {p[2] switch { 0 => "TV", 1 => "recorder", 3 => "tuner", 4 => "player", 5 => "audio system", _ => $"type {p[2]}" }} )",
            0x90 when p.Length == 1 => p[0] switch { 0 => "on", 1 => "standby", 2 => "going on", 3 => "going to standby", _ => $"{p[0]:X2}" },
            _ => Hex(p),
        };
    }

    /// <summary>HDMI CEC, pin 13 of the connector: start bit, blocks of eight bits with end of message and acknowledge.</summary>
    public static Decoded[] Cec(Capture c, string source)
    {
        var line = Deglitch(Digitize(c[source], minSwing: 1.0), c.Rate * 50e-6);
        var ms = c.Rate / 1000;
        var low = line.Pulses().Where(p => !p.High).ToArray();
        var found = new List<Decoded>();
        for (var i = 0; i < low.Length; i++)
        {
            if (low[i].Width < 3.4 * ms || low[i].Width > 4.0 * ms)
                continue;
            var bytes = new List<byte>();
            var acked = new List<bool>();
            var k = i + 1;
            var end = false;
            var broken = false;
            var to = low[i].To;
            while (!end && !broken && k + 9 < low.Length)
            {
                var value = 0;
                for (var b = 0; b < 10 && !broken; b++, k++)
                {
                    var width = low[k].Width / ms;
                    broken = width > 2.0 || b > 0 && low[k].From - low[k - 1].From > 3.0 * ms;
                    var one = width < 1.05;
                    if (b < 8)
                        value = value << 1 | (one ? 1 : 0);
                    else if (b == 8)
                        end = one;
                    else
                        acked.Add(!one);
                    to = low[k].To;
                }
                if (!broken)
                    bytes.Add((byte)value);
            }
            i = k - 1;
            if (bytes.Count == 0)
                continue;
            var header = bytes[0];
            int from = header >> 4, dest = header & 15;
            // a broadcast is acknowledged by nobody: a low there is a refusal
            var ok = acked.Take(bytes.Count).All(a => dest == 15 ? !a : a);
            var text = $"{CecAddress(from)} > {CecAddress(dest)} {(bytes.Count == 1 ? "( poll )" : CecOp(bytes[1]))}{(bytes.Count > 2 ? " " + CecSaid(bytes[1], [.. bytes.Skip(2)]) : "")}";
            found.Add(new Decoded(low[Math.Max(0, i - bytes.Count * 10)].From, to, text,
                broken || !end ? "the message is cut" : ok ? null : dest == 15 ? "a device rejects the broadcast" : "not acknowledged: nobody at that address", [.. bytes]));
        }
        return [.. found];
    }

    // ------------------------------------------------------------------------------------------- FlexRay

    /// <summary>One FlexRay frame.</summary>
    public sealed record FlexRayFrame(double From, double To, int Id, int Cycle, byte[] Data, bool Null, bool Startup, string? Fault);

    static uint CrcBits(IEnumerable<int> bits, uint poly, int width, uint init)
    {
        var crc = init;
        var mask = (1u << width) - 1;
        foreach (var b in bits)
        {
            var feed = (uint)b ^ (crc >> (width - 1) & 1);
            crc = crc << 1 & mask;
            if (feed != 0)
                crc ^= poly;
        }
        return crc;
    }

    /// <summary>FlexRay off the difference of BP and BM ( ch1-ch2 ): three states, idle between frames. Needs 8 samples
    /// a bit: 80 MS/s at 10 Mbit/s.</summary>
    public static (double BitRate, FlexRayFrame[] Frames) FlexRay(Capture c, string source, double? baud = null)
    {
        var v = c[source];
        float min = 0, max = 0;
        foreach (var x in v)
        {
            if (x < min) min = x;
            if (x > max) max = x;
        }
        var threshold = Math.Min(max, -min) * 0.4f;
        if (threshold < 0.15f)
            throw new ScopeException("fx: the signal does not swing both ways around zero", "the source is the difference BP - BM: fx ch1-ch2");
        var rate = baud ?? 10_000_000;
        var bit = c.Rate / rate;
        if (bit < 6)
            throw new ScopeException($"fx: {Units.Fixed(bit, 1)} samples per bit", "80 MS/s or more for 10 Mbit/s; baud=5m or 2.5m for the slower variants");

        var frames = new List<FlexRayFrame>();
        var state = 0; // -1 data 0, 0 idle, 1 data 1
        var changes = new List<(int At, int State)>();
        for (var i = 0; i < v.Length; i++)
        {
            var now = v[i] > threshold ? 1 : v[i] < -threshold ? -1 : v[i] > threshold / 2 && state == 1 ? 1 : v[i] < -threshold / 2 && state == -1 ? -1 : 0;
            if (now != state)
            {
                changes.Add((i, now));
                state = now;
            }
        }
        // a passage through zero between the two data states is no idle
        for (var i = changes.Count - 2; i >= 0; i--)
            if (changes[i].State == 0 && changes[i + 1].At - changes[i].At < bit * 0.5)
                changes.RemoveAt(i);

        int Level(int at, ref int k)
        {
            while (k + 1 < changes.Count && changes[k + 1].At <= at)
                k++;
            return changes[k].State;
        }

        var idle = -1;
        for (var e = 0; e < changes.Count; e++)
        {
            if (changes[e].State == 0)
            {
                idle = changes[e].At;
                continue;
            }
            if (idle >= 0 && changes[e].At - idle < bit * 8)
                continue;
            // the transmission start sequence is data 0; the frame start and the first byte start are two ones after it
            var k = e;
            var j = e;
            while (j + 1 < changes.Count && changes[j].State != 1)
                j++;
            var fall = j;
            while (fall + 1 < changes.Count && changes[fall].State != -1)
                fall++;
            if (changes[fall].State != -1 || changes[fall].At - changes[j].At > bit * 3)
                continue;
            var bss = (double)changes[fall].At;
            var bytes = new List<byte>();
            var length = 8;
            var end = changes[fall].At;
            while (bytes.Count < length)
            {
                if (bss + bit * 9.5 >= v.Length)
                    break;
                var value = 0;
                var dead = false;
                for (var b = 0; b < 8; b++)
                {
                    var level = Level((int)(bss + bit * (1.5 + b)), ref k);
                    dead |= level == 0;
                    value = value << 1 | (level > 0 ? 1 : 0);
                }
                if (dead)
                    break;
                bytes.Add((byte)value);
                end = (int)(bss + bit * 9);
                if (bytes.Count == 3)
                    length = 5 + 2 * (bytes[2] >> 1) + 3;
                // the next byte start: one then zero, its falling edge sets the clock again
                var due = bss + bit * 10;
                var next = k;
                while (next + 1 < changes.Count && changes[next + 1].At < due + bit * 0.6)
                {
                    next++;
                    if (changes[next].State == -1 && Math.Abs(changes[next].At - due) < bit * 0.6)
                        due = changes[next].At;
                }
                bss = due;
            }
            idle = -1;
            while (e + 1 < changes.Count && changes[e + 1].At <= end)
                e++;
            if (bytes.Count < 5)
                continue;
            var id = (bytes[0] & 7) << 8 | bytes[1];
            var words = bytes[2] >> 1;
            var headerCrc = (bytes[2] & 1) << 10 | bytes[3] << 2 | bytes[4] >> 6;
            var cycle = bytes[4] & 63;
            var covered = new List<int> { bytes[0] >> 4 & 1, bytes[0] >> 3 & 1 };
            for (var b = 10; b >= 0; b--)
                covered.Add(id >> b & 1);
            for (var b = 6; b >= 0; b--)
                covered.Add(words >> b & 1);
            string? fault = bytes.Count < length ? "cut: the frame ends early" : null;
            fault ??= CrcBits(covered, 0x385, 11, 0x1A) != headerCrc ? "header CRC wrong" : null;
            if (fault == null)
            {
                var all = bytes.Take(length - 3).SelectMany(x => Enumerable.Range(0, 8).Select(b => x >> (7 - b) & 1)).ToArray();
                var sent = (uint)(bytes[length - 3] << 16 | bytes[length - 2] << 8 | bytes[length - 1]);
                if (CrcBits(all, 0x5D6DCB, 24, 0xFEDCBA) != sent && CrcBits(all, 0x5D6DCB, 24, 0xABCDEF) != sent)
                    fault = "frame CRC wrong";
            }
            var data = bytes.Count >= 5 ? bytes.Skip(5).Take(Math.Min(words * 2, bytes.Count - 5)).ToArray() : [];
            frames.Add(new FlexRayFrame(changes[k > e ? e : e].At, end, id, cycle, data, (bytes[0] & 0x20) == 0, (bytes[0] & 0x08) != 0, fault));
        }
        return (rate, [.. frames]);
    }

    public static Report FlexRayReport(Capture c, string source, double? baud, Filters ask)
    {
        var (rate, frames) = FlexRay(c, source, baud);
        var head = $"{source} FlexRay {Units.Si(rate, "bit/s")}";
        var units = frames.Select(f => new Decoded(f.From, f.To, $"slot {f.Id} cycle {f.Cycle} {(f.Null ? "null frame" : $"[{f.Data.Length}] {Hex(f.Data, 32)}")}{(f.Startup ? " startup" : "")}", f.Fault)).ToList();
        if (ask.Any || ask.List || ask.Limit != null || frames.Length <= 24)
            return Digest(c, head, units, ask);
        var report = new Report().Line($"{head}: {frames.Length} frames, {frames.Count(f => f.Fault != null)} faulty, {frames.Count(f => f.Startup && f.Fault == null)} startup frames");
        Faults(report, c, units);
        report.Line("slot  frames len  last data, what moves");
        foreach (var g in frames.Where(f => f.Fault == null).GroupBy(f => f.Id).OrderBy(g => g.Key).Take(48))
        {
            var list = g.ToList();
            var moving = Moving([.. list.Select(f => f.Data)]);
            report.Line($"{g.Key,4}  {list.Count,6} {list[^1].Data.Length,3}  {Hex(list[^1].Data, 16)}{(moving.Length > 0 ? $"   [{moving}]" : "")}");
        }
        return report.Line("frames one by one: list=on; grep= since= until= errors=on");
    }
}
