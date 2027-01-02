// What a fresh AI found wrong on files of its own, each as a command line and what its answer must hold. The captures
// are its files, packed: data/<name>.gz is "seconds_per_sample name..." and lines "count value..." , a run each.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;

static partial class Tests
{
    // a folder of this run alone: two runs at once must not delete each other's files
    static readonly string Unpacked = Path.Combine(Path.GetTempPath(), $"adhocscope-complaints-{Environment.ProcessId}");

    static string Unpack(string name)
    {
        var csv = Path.Combine(Unpacked, name + ".csv");
        if (File.Exists(csv))
            return csv;
        using var packed = new StreamReader(new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "data", name + ".gz")), CompressionMode.Decompress));
        var head = packed.ReadLine()!.Split(' ');
        var dt = double.Parse(head[0], CultureInfo.InvariantCulture);
        var text = new StringBuilder("t," + string.Join(',', head[1..]) + "\n");
        var i = 0;
        while (packed.ReadLine() is { } line)
        {
            var space = line.IndexOf(' ');
            var values = line[(space + 1)..].Replace(' ', ',');
            for (var k = int.Parse(line.AsSpan(0, space)); k > 0; k--)
                text.Append((i++ * dt).ToString("G10", CultureInfo.InvariantCulture)).Append(',').Append(values).Append('\n');
        }
        File.WriteAllText(csv, text.ToString());
        return csv;
    }

    // the tool as an AI runs it: its exit code and what it printed
    static (int Code, string Text) Said(string file, params string[] words)
    {
        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Unpacked, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "adhocscope.dll"));
        foreach (var w in words)
            start.ArgumentList.Add(w);
        if (file.Length > 0)
            start.ArgumentList.Add("file=" + Unpack(file));
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, text);
    }

    static void Complaints()
    {
        Directory.CreateDirectory(Unpacked);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "data", "sig.dbc"), Path.Combine(Unpacked, "sig.dbc"), true);

        // a line: the file, the command, the exit code ( -1: any ), what the answer holds, after "!" what it must not
        void Case(string file, string command, int code, params string[] holds)
        {
            var said = Said(file, command.Split(' '));
            var bad = holds.Where(h => h.StartsWith('!') ? said.Text.Contains(h[1..]) : !said.Text.Contains(h)).ToArray();
            T.Ok(bad.Length == 0 && (code < 0 || said.Code == code),
                $"{file}: {command} -> {said.Code} {string.Join(" | ", bad)} in: {said.Text[..Math.Min(said.Text.Length, 400)]}");
        }

        // a ground drop across two points, both ends of a wire, injectors side by side, a rail while another line works
        Case("ground_drop", "ra ch1 ch2 max=0.2V", 2, "drop ch1 above ch2", "worst 1ms 0.340V", "PROBLEM", "resistance between the two points");
        Case("ground_drop", "ra ch1 max=0.5V", 0, "drop ch1 to the ground clip", "ok: the worst 1ms");
        Case("ground_drop", "ra ch2 ch1", 0, "ch1 above ch2", "max= judges it", "!PROBLEM");
        Case("ground_drop", "ra ch1 ch2 nominal=5", 1, "judged by max= alone");
        Case("wire_good", "cm ch1 ch2", 0, "ok: the same at both ends", "!PROBLEM");
        Case("wire_open", "cm ch1 ch2", 2, "3 places where the ends differ", "3 missing at ch2", "t=7.001ms");
        Case("wire_loss", "cm ch1 ch2", 2, "high arrives 1.80V lower", "!places where");
        Case("injectors", "vj ch1 ch2", 0, "ch1  on 2.5ms, kick 62.00V", "ch2  on 2.5ms, kick 40.00V", "WARNING: kick differs", "!odd one");
        Case("injectors", "vj ch1", 0, "kick at off 62.00V", "side by side");
        Case("injectors", "sa inj12", 0, "inj12");
        Case("injectors", "vj ch1 ch2 with=inj12", 0, "inj12:ch1", "inj12:ch2  on 2.5ms, kick 40.00V");
        Case("rail_bursts", "ra ch1 around=ch2", 0, "around 10 bursts of ch2", "between them 3.300V", "down to 3.150V", "10 of 10 bursts");
        Case("rail_bursts", "ra ch1 around=ch2 nominal=3.3 tol=3", 2, "PROBLEM: during a burst it falls to 3.150V");

        // SPI: what it is as a whole before the rows, with the clock
        Case("spi_mode0", "sp clk=d0 mosi=d1 miso=d2 cs=d3 limit=1", 0, "clock 2MHz while it runs", "12 bytes, 4..8 a transfer", "mosi first byte of a transfer: 9Fx1 03x1", "!28.5us");

        // UART: the format asked for, garbage refused, what else fits, the speeds, the place of a bad byte
        Case("uart_rs232_7e1", "ua ch1 fmt=7E1 baud=9600", 0, "7E1", "$TEMP,+021.4,OK*");
        Case("uart_rs232_7e1", "ua ch1", 0, "also fits 7E1");
        Case("uart_rs232_7e1", "ua ch1 fmt=garbage", 1, "error:");
        Case("uart_rs232_7e1", "ck ua ch1 baud=9600 fmt=7E1", 0, "7E1");
        Case("uart_9n1", "ua d0 fmt=9N1", 0, "101 022 055 102 0FF");
        Case("uart_74880_2ch", "ua ch1", 0, "74.88k", "!76.8k");
        Case("uart_74880_2ch", "ua ch2", -1, "1 error", "byte 7", "5.579ms");
        Case("uart_74880_2ch", "pa ua ch2", 2, "1 with faults");
        Case("uart_1m", "ua ch1", 0, "1MBd 8N1", "0 errors");
        Case("crsf", "ua d0", 0, "420k", "0 errors");
        Case("dmx", "ua d0", -1, "250k");
        Case("uart_115k", "pa ua ch1 since=4ms", 0, "1 messages", "!not understood");
        Case("uart_115k", "ua ch1 grep=sensor", 0, "sensor", "!not understood", "!Boot v2");
        Case("modbus_19k2_8e1", "pa mb ch1 rec=" + Unpack("modbus_19k2_8e1") + " since=40ms until=50ms", -1, "!CRC wrong");

        // frames as pa cuts them, counts that agree, a number alone, a limit inside one sample
        var rules = Path.Combine(Unpacked, "u.rules");
        File.WriteAllText(rules, "ua ch1 115200 8N1\nframe ch1 115200 = 42 6F *\ncount ch1 rise 172\n");
        Case("uart_115k", "vf " + rules, 2, "56 checked", "2 of 3 broke", "PASS line 3");
        File.WriteAllText(rules, "i2 ch1 ch2 speed <=400k\n");
        Case("i2c_400k", "vf " + rules, -1, "INCONCLUSIVE", "!FAIL");

        // parallel, SPI mode, SMBus
        Case("parallel", "pl clk=d8", 0, "d0 d1 d2 d3 d4 d5 d6 d7", "48", "81");
        Case("parallel_clk15", "pl clk=d15", 0, "d0 d1 d2 d3 d4 d5 d6 d7");
        foreach (var mode in new[] { 0, 1, 2, 3 })
            Case($"spi_mode{mode}", "sp clk=d0 mosi=d1 miso=d2 cs=d3", 0, $"mode {mode} ( found )");
        Case("smbus_sbs", "pm scl=ch1 sda=ch2", 2, "bad PEC: got F4, expected AE");
        Case("pmbus", "pm scl=d0 sda=d1", -1, "12.25", "23.5", "A");

        // CAN FD at 1 and 5 Mbit/s, diagnostic identifiers, value tables
        Case("can_fd_5m_bad", "ca ch1-ch2", 2, "1Mbit/s", "201", "203");
        Case("can_500k", "ca ch1-ch2", -1, "!7FF   8   [diagnostics]");
        Case("can_dbc", "ca ch1-ch2 dbc=" + Path.Combine(Unpacked, "sig.dbc"), 0, "GEAR 1 Reverse");

        // car links
        Case("j1850_pwm", "ob ch1 bus=j8", 0, "1726");
        Case("j1850_vpw", "j8 ch1", -1, "VPW", "68 6A F1");
        Case("lin_19k2", "ln ch1", 2, "checksum wrong");

        // Modbus data by addresses, DMX channels and what changed, MIDI system exclusive, CEC, Ethernet, check sums
        Case("modbus_19k2_8e1", "mb ch1", 2, "0x006B=AE41 0x006C=5652 0x006D=4340", "( request )", "( done )", "request: from 16 count 2 = 000A 0102");
        Case("dmx", "dx d0 ch=1,2,512", 0, "1=3 2=6 512=0", "1=255", "changed between packets of start code 00");
        Case("midi", "mi d0", 0, "sysex 7E 01", "!end of exclusive");

        // detection names what a fresh AI had to guess: MIDI, not a UART of 31250 Bd; 10BASE-T; JTAG and its four lines
        Case("midi", "id", 0, "MIDI, ", "mi d0", "!31.25kBd UART");
        Case("midi", "pu d0", 0, "coding: MIDI");
        Case("eth10", "id", 0, "10BASE-T - 2 frames with a right FCS", "et ch1");
        Case("eth10", "pu ch1", 0, "10BASE-T Ethernet");
        Case("jtag", "de", 0, "JTAG · TCK d0 · TMS d1 · TDI d2 · TDO d3", "jg tck=d0 tms=d1 tdi=d2 tdo=d3");
        Case("jtag", "id", 0, "of the same bus");
        // what fits as well is said: 7E1 behind 8N1, 9N1 behind 8E1
        Case("uart_rs232_7e1", "id", 0, "also fits 7E1");
        Case("uart_9n1", "ua d0", 0, "also fits 9N1: 101 022 055 102 0FF");
        Case("uart_9n1", "id", 0, "also fits 9N1");
        // a request the capture ends behind is not judged, and said so; a long table answers with its summary first
        Case("modbus_19k2_8e1", "mb ch1", -1, "answer not judged: the capture ends");
        Case("can_500k", "pa ca ch1", 2, "rows: grep= errors=on since= until= limit=", "every ");
        Case("cec", "hd ch1", 2, "Active Source 1.0.0.0", "Set OSD Name \"Box\"");
        Case("eth10", "et ch1", 0, "udp ports 1234 > 2000 data 4 bytes \"data\"");
        Case("", "cc 31 32 33 34 35 36 37 38 39 BC", 0, "crc8-dvbs2");
        Case("nec", "pu ch1", 0, "infrared, NEC: address 04 command 08", "!NRZ like UART");

        // what a line is: the protocol that proves itself, and no other
        Case("can_500k", "id ch1", 0, "CAN", "!1-wire");
        Case("j1850_pwm", "de", -1, "!1-wire", "!1-Wire");
        Case("spi_mode2", "id", 0, "SPI", "!I2C", "!LIN");
        Case("ps2", "id d0", 0, "PS/2");
        Case("usb_ls", "id d0", 0, "USB");
        Case("wiegand", "id d0", 0, "Wiegand");
        Case("crsf", "id d0", 0, "CRSF", "cf d0");
        Case("dmx", "id d0", 0, "DMX512", "dx d0");
        Case("sbus", "id d0", 0, "SBUS", "sb d0");
        Case("nmea_4800", "id ch1", 0, "NMEA", "nm ch1");
        Case("modbus_19k2_8e1", "id ch1", 0, "Modbus", "mb ch1");
        Case("dht22", "id ch1", 0, "DHT", "dh ch1");
        Case("rc5", "id d0", 0, "RC5");
        Case("servo", "id d0", 0, "servo pulses", "sv d0");
        Case("ppm", "id d0", 0, "PPM");
        // and what is none: a slow sensor is no UART, a PWM of changing duty neither infrared nor a servo
        Case("lambda_good", "id ch1", 0, "!UART");
        Case("ramp_pwm", "id ch1", 0, "!infrared", "!servo");
        Case("uart_noisy", "id ch1", 0, "UART 19.2kBd", "Hello, filtered world!");
        Directory.Delete(Unpacked, true);
    }
}
