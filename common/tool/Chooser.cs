// What a gateway is connected to, what there is to connect to, and the choice: a list in its console, a digit connects.
// Nothing is opened to be listed. What each gateway of this computer holds is written down, so that the list of one says
// what another has.

using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;

namespace AdHocScope.Files;

/// <summary>A way to an instrument. Device: as device= names it. Lan: a second way to one on the network, for a page
/// that does the encryption of its link itself ( /s ).</summary>
internal sealed record Source(string Device, Func<IBytePipe> Open, string Where, Func<IBytePipe>? Lan, bool OnUsb);

internal sealed class Chooser
{
    /// <summary>The instruments with a USB interface of their own.</summary>
    internal static readonly (string Name, string Label, UsbId Id)[] Usb =
    [
        ("g431", "STM32G431", new(0x1209, 0x0006, new Guid("8B2F6C1A-4D7E-4A53-9C0B-2E1F7A9D5C34"))),
        ("f103", "STM32F103", new(0x1209, 0x0001, new Guid("8E57B9D3-6BCB-42EC-8FB3-399421239050"), Rest: 2)),
        ("g474", "STM32G474", new(0x1209, 0x0002, new Guid("391DB3AC-AEFD-420C-A230-FF4757BCC0E1"))),
        // interface 0 of the composite device: its own GUID where Windows installed WinUSB by itself; by the ids where the
        // driver was bound to the whole device ( Zadig ). 0x1234: firmware older than the product id of its own
        ("vds3102", "OWON VDS3102", new(0x5345, 0x3102, new Guid("76C73E19-0CD8-4EC3-9AED-583D8FF03B7C"), Out: 0x03, ByIdsToo: true, OlderPid: 0x1234)),
    ];

    // Unknown: a serial port that does not tell what is on it
    sealed record Choice(string Device, string Label, bool Unknown = false);

    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdHocScope", "gateways");

    readonly int port;
    readonly Func<string, Source> make;
    Gateway? gateway;
    bool automatic; // no device was named: the first instrument that is alone is taken

    /// <param name="make">A device as device= names it into the way to it.</param>
    public Chooser(int port, Func<string, Source> make) => (this.port, this.make) = (port, make);

    string Remembered => Path.Combine(Folder, $"{port}.device");
    static string Network => Path.Combine(Folder, "network"); // the addresses that were chosen, the newest first

    /// <summary>What to begin with: what device= names; else what was chosen on this port the last time, if it is there;
    /// else the only instrument that is connected. null: none of these, the console asks.</summary>
    public Source? First(string? named)
    {
        if (named != null)
            return make(named.Trim());
        var found = Found();
        if (Read(Remembered) is [var last, ..] && (IsAddress(last) || found.Any(c => Same(c.Device, last))))
            return make(last);
        var sure = found.Where(c => !c.Unknown).ToList();
        if (sure.Count == 1)
            return make(sure[0].Device);
        automatic = sure.Count == 0;
        return null;
    }

    /// <summary>Lists what there is and takes the keys of the console, on a thread of its own. Without a console only
    /// the watch for the first instrument runs.</summary>
    public void Run(Gateway gateway, bool keys)
    {
        this.gateway = gateway;
        Note(gateway.Source);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Delete(Holds(port));
        Console.CancelKeyPress += (_, _) => Delete(Holds(port));
        new Thread(() => Serve(keys)) { IsBackground = true, Name = "chooser" }.Start();
    }

    void Serve(bool keys)
    {
        Stamped.Plain.Value = true; // the list is not a line of the log
        var shown = "";
        var choices = new List<Choice>();
        var due = Environment.TickCount64 + 1500; // the first list: after the lines of the start
        while (true)
        {
            Thread.Sleep(50);
            try
            {
                if (keys && Console.KeyAvailable)
                {
                    Key(Console.ReadKey(true), choices);
                    shown = "";
                    due = Environment.TickCount64 + 1500; // what came of it
                    continue;
                }

                if (Environment.TickCount64 < due)
                    continue;
                due = Environment.TickCount64 + 2000;
                if (automatic && gateway!.Source == null && Found().Where(c => !c.Unknown).ToList() is [var alone])
                    Use(alone.Device, keep: false);
                if (!keys)
                    continue;

                choices = Choices();
                Title(gateway!.Source, gateway.Link().Instrument);
                // printed anew when it says something else: a cable was plugged or pulled, the link came or went
                var text = List(choices);
                if (text == shown)
                    continue;
                shown = text;
                Console.Write(text);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Console.WriteLine("gateway: the list of the instruments: " + e.Message);
                due = Environment.TickCount64 + 10_000;
            }
        }
    }

    // what can be connected to, as far as it is seen without opening anything
    static List<Choice> Found()
    {
        var found = new List<Choice>();
        foreach (var (name, label, id) in Usb)
        {
            var serials = UsbPipe.Present(id);
            foreach (var serial in serials)
                found.Add(serials.Count > 1 && serial.Length > 0
                    ? new($"{name}:{serial}", $"{label} on USB, number {serial}")
                    : new(name, $"{label} on USB"));
        }

        foreach (var serial in SerialPipe.Ports())
            found.Add(serial is { Vid: 0x2E3C, Pid: 0x5720 }
                ? new(serial.Name, $"{serial.Name}  FNIRSI DSO-510")
                : new(serial.Name, $"{serial.Name}  {serial.About}".TrimEnd(), Unknown: true));
        return found;
    }

    // with the addresses of the network chosen before, and what is connected now although it is not seen
    List<Choice> Choices()
    {
        var choices = Found();
        foreach (var address in Read(Network))
            choices.Add(new(address, address + "  ( the network )"));
        if (gateway!.Source is { } now && !choices.Any(c => Is(now.Device, c.Device)))
            choices.Add(new(now.Device, now.Where));
        return choices;
    }

    string List(List<Choice> choices)
    {
        var now = gateway!.Source;
        var (there, instrument, why) = gateway.Link();
        var held = Held();
        var text = new System.Text.StringBuilder();
        text.AppendLine().AppendLine(new string('-', 78));
        text.AppendLine($" The gateway runs on port {port}" + (gateway.Serves ? $". The viewer: http://127.0.0.1:{port}/" : ""));
        text.AppendLine(now == null ? " Not connected: choose the instrument."
            : there ? $" Connected: {instrument} ( {now.Where} )"
            : $" Not connected to {now.Where}: {why}");
        text.AppendLine();
        for (var i = 0; i < choices.Count && i < 9; i++)
        {
            var c = choices[i];
            var mine = now != null && Is(now.Device, c.Device);
            var other = held.FirstOrDefault(h => Is(h.Device, c.Device)).Port;
            text.AppendLine($" {(mine ? '>' : ' ')} {i + 1}  {c.Label}" + (other != 0 ? $"   - the gateway on port {other} has it" : ""));
        }

        if (choices.Count == 0)
            text.AppendLine("    nothing is connected to this computer");
        text.AppendLine();
        text.AppendLine($" {(choices.Count > 1 ? $"1-{Math.Min(choices.Count, 9)}" : "1")}: connect   A: an address in the network" +
                        (gateway.Serves ? "   V: open the viewer" : "") + "   Enter: this list again");
        text.AppendLine(new string('-', 78));
        return text.ToString();
    }

    void Key(ConsoleKeyInfo key, List<Choice> choices)
    {
        if (key.KeyChar is >= '1' and <= '9')
        {
            var i = key.KeyChar - '1';
            if (i >= choices.Count)
                return;
            var device = choices[i].Device;
            if (choices[i].Unknown && (device = Ask(device)) == "")
                return;
            Use(device, keep: true);
        }
        else if (key.Key == ConsoleKey.A)
        {
            Console.Write(" Address ( host:port, or anything device= takes ), empty to leave: ");
            var typed = Console.ReadLine()?.Trim() ?? "";
            if (typed.Length > 0)
                Use(typed, keep: true);
        }
        else if (key.Key == ConsoleKey.V && gateway!.Serves)
        {
            try
            {
                Process.Start(new ProcessStartInfo($"http://127.0.0.1:{port}/") { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                Console.WriteLine("gateway: no browser: " + e.Message);
            }
        }
    }

    // a serial port does not tell what is on it, and two instruments wait to be asked in a way of their own
    static string Ask(string name)
    {
        Console.WriteLine($" What is on {name}?   1 or Enter: an instrument that speaks AdHoc   2: DSO-TC3   3: ZT703S   Esc: nothing");
        var key = Console.ReadKey(true);
        return key.Key == ConsoleKey.Escape ? "" : key.KeyChar switch { '2' => "tc3:" + name, '3' => "zt703s:" + name, _ => name };
    }

    void Use(string device, bool keep)
    {
        Source source;
        try
        {
            source = make(device);
        }
        catch (ScopeException e)
        {
            Console.WriteLine(" " + e.Message);
            return;
        }

        automatic = false;
        gateway!.Use(source);
        Note(source);
        Console.WriteLine($" Connecting to {source.Where} ...");
        if (!keep)
            return;
        Write(Remembered, [device]);
        if (IsAddress(device))
            Write(Network, [device, .. Read(Network).Where(a => a != device).Take(2)]);
    }

    // the window says which gateway it is
    void Title(Source? source, string instrument)
    {
        try
        {
            Console.Title = $"AdHocScope gateway {port}: " + (source == null ? "no instrument" : instrument.Length > 0 ? $"{instrument} ( {source.Where} )" : source.Where);
        }
        catch (Exception e) when (e is IOException or PlatformNotSupportedException) { } // no window
    }

    // the window says which gateway it is, and the others learn what this one holds
    void Note(Source? source)
    {
        Title(source, "");
        if (source == null)
            return;
        using var me = Process.GetCurrentProcess();
        Write(Holds(port), [me.Id.ToString(CultureInfo.InvariantCulture), me.ProcessName, source.Device]);
    }

    static string Holds(int port) => Path.Combine(Folder, $"{port}.holds");

    // what the other gateways of this computer hold; of one that is gone the note is removed
    List<(int Port, string Device)> Held()
    {
        var held = new List<(int, string)>();
        if (!Directory.Exists(Folder))
            return held;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.holds"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out var other) || other == port || Read(file) is not [var id, var name, var device])
                continue;
            try
            {
                using var process = Process.GetProcessById(int.Parse(id, CultureInfo.InvariantCulture));
                if (process.ProcessName == name)
                {
                    held.Add((other, device));
                    continue;
                }
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException) { }
            Delete(file);
        }

        return held;
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    // a serial port may be named with its speed or with what is on it
    static bool Is(string device, string choice) =>
        Same(device, choice) || Same(device, "tc3:" + choice) || Same(device, "zt703s:" + choice) || device.StartsWith(choice + "@", StringComparison.OrdinalIgnoreCase);

    static bool IsAddress(string device)
    {
        var colon = device.LastIndexOf(':');
        return colon > 0 && int.TryParse(device.AsSpan(colon + 1), out var number) && number is > 0 and < 65536 &&
               !Usb.Any(u => device.StartsWith(u.Name + ":", StringComparison.OrdinalIgnoreCase));
    }

    static string[] Read(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllLines(file) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    static void Write(string file, IEnumerable<string> lines)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(file, lines);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine("gateway: not remembered: " + e.Message);
        }
    }

    static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the next one to list it does
    }

    /// <summary>The first port from `port` on, in steps of ten, that no other program listens on, with those behind it
    /// that the recorder and the local network take.</summary>
    public static int FreePort(int port)
    {
        try
        {
            var taken = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(l => l.Port).ToHashSet();
            var free = port;
            while (free < port + 100 && Enumerable.Range(free, 5).Any(taken.Contains))
                free += 10;
            return free;
        }
        catch (NetworkInformationException)
        {
            return port;
        }
    }
}
