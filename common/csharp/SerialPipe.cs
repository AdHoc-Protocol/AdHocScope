// A serial port as a pipe of bytes, with the means of the system: CreateFile on Windows, termios on Linux and macOS.
// No helper program, no package. 8N1; DTR and RTS raised while it is open.

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace AdHocScope;

public abstract class SerialPipe : IBytePipe
{
    /// <summary>What was sent and not yet read, both ways, is dropped.</summary>
    protected abstract void Purge();

    /// <summary>The DTR line: "a program is there".</summary>
    protected abstract void Ready(bool on);

    /// <summary>Begins a session of the instrument. Its packs go plain, so not one byte of an earlier session may be
    /// read: the instrument is told to leave it ( a virtual serial port by DTR going down, a UART by a break ), what
    /// has arrived is dropped, and only then DTR rises. An instrument greets 50 ms and more behind that ( a UART one
    /// 100 ms and more behind the break ).</summary>
    protected void Begin()
    {
        Ready(false);
        Break();
        Thread.Sleep(30); // what was on the way arrives
        Purge();
        Ready(true);
    }

    /// <summary>baud matters for a UART bridge; a USB port of the instrument itself takes any.</summary>
    public static SerialPipe Open(string name, int baud = 115200)
    {
        try
        {
            return OperatingSystem.IsWindows() ? new WindowsSerialPort(name, baud) : new UnixSerialPort(name, baud);
        }
        catch (IOException e)
        {
            throw new ScopeException("cannot open " + e.Message, "another program may hold the port: close it");
        }
    }

    /// <summary>Waits a short while for bytes; 0 - none came yet. Throws when the port is gone.</summary>
    public abstract int Read(byte[] buffer);

    /// <summary>A break on the line: a UART instrument that already began a session hears by it that a new one is wanted.</summary>
    public abstract void Break();

    public abstract void Write(byte[] buffer, int count);

    public abstract void Dispose();

    /// <summary>
    /// The serial port of the USB device with that id; null - there is none. Several instruments share an id, so with more
    /// than one such port the choice is the user's. macOS tells no id here: any USB serial port counts.
    /// </summary>
    public static string? Find(ushort vid, ushort pid)
    {
        string[] found =
            OperatingSystem.IsWindows() ? [.. FindOnWindows(vid, pid).Distinct()] :
            OperatingSystem.IsMacOS() ? [.. Directory.EnumerateFiles("/dev", "cu.usbmodem*").Concat(Directory.EnumerateFiles("/dev", "cu.usbserial*"))] :
            [.. FindOnLinux(vid, pid)];
        return found.Length < 2 ? found.FirstOrDefault() :
            throw new ScopeException($"several serial ports may be the instrument: {string.Join(' ', found)}", "name one with port=");
    }

    /// <summary>A serial port of this computer. Vid, Pid: of the USB device it is of, 0 where it is none or not told.
    /// </summary>
    public sealed record Port(string Name, ushort Vid, ushort Pid, string About);

    /// <summary>The serial ports there are. Nothing is opened: opening one restarts some boards.</summary>
    public static List<Port> Ports()
    {
        var found = new List<Port>();
        if (OperatingSystem.IsWindows())
        {
            var names = new List<string>();
            using (var map = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM"))
                foreach (var name in map?.GetValueNames() ?? [])
                    if (map!.GetValue(name) is string port)
                        names.Add(port);
            var told = Told();
            foreach (var name in names.Distinct().OrderBy(n => n.Length).ThenBy(n => n, StringComparer.OrdinalIgnoreCase))
                found.Add(told.GetValueOrDefault(name) ?? new Port(name, 0, 0, ""));
        }
        else if (Directory.Exists("/dev"))
            foreach (var path in Directory.EnumerateFiles("/dev", OperatingSystem.IsMacOS() ? "cu.usb*" : "ttyACM*")
                         .Concat(OperatingSystem.IsMacOS() ? [] : Directory.EnumerateFiles("/dev", "ttyUSB*")).Order())
            {
                var at = $"/sys/class/tty/{Path.GetFileName(path)}/device";
                var port = new Port(path, 0, 0, "");
                foreach (var up in new[] { "/..", "/../.." })
                    if (File.Exists(at + up + "/idVendor"))
                    {
                        string Attribute(string name) => File.Exists($"{at}{up}/{name}") ? File.ReadAllText($"{at}{up}/{name}").Trim() : "";
                        port = new Port(path, Convert.ToUInt16(Attribute("idVendor"), 16), Convert.ToUInt16(Attribute("idProduct"), 16), Attribute("product"));
                        break;
                    }
                found.Add(port);
            }
        return found;
    }

    // what Windows tells of the ports of USB devices: the name of the port in the parameters of the device
    [SupportedOSPlatform("windows")]
    static Dictionary<string, Port> Told()
    {
        var told = new Dictionary<string, Port>(StringComparer.OrdinalIgnoreCase);
        foreach (var bus in new[] { "USB", "FTDIBUS" })
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + bus);
            foreach (var id in key?.GetSubKeyNames() ?? [])
            {
                var m = Regex.Match(id, "VID_([0-9A-F]{4})[&+]PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
                using var device = m.Success ? key!.OpenSubKey(id) : null;
                foreach (var instance in device?.GetSubKeyNames() ?? [])
                {
                    using var one = device!.OpenSubKey(instance);
                    using var parameters = one?.OpenSubKey("Device Parameters");
                    if (parameters?.GetValue("PortName") is not string port)
                        continue;
                    // "USB Serial Device (COM7)": the port is said already
                    var about = (one!.GetValue("FriendlyName") as string ?? "").Replace($"({port})", "").Trim();
                    told[port] = new Port(port, Convert.ToUInt16(m.Groups[1].Value, 16), Convert.ToUInt16(m.Groups[2].Value, 16), about);
                }
            }
        }
        return told;
    }

    [SupportedOSPlatform("windows")]
    static IEnumerable<string> FindOnWindows(ushort vid, ushort pid)
    {
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var map = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\SERIALCOMM"))
            if (map != null)
                foreach (var name in map.GetValueNames())
                    if (map.GetValue(name) is string port)
                        present.Add(port);

        // the port of a composite device is one of its interfaces: Windows keeps each under a key of its own
        using var usb = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB");
        foreach (var id in usb?.GetSubKeyNames() ?? [])
        {
            if (!id.StartsWith($"VID_{vid:X4}&PID_{pid:X4}", StringComparison.OrdinalIgnoreCase))
                continue;
            using var device = usb!.OpenSubKey(id);
            foreach (var instance in device!.GetSubKeyNames())
            {
                using var parameters = device.OpenSubKey(instance + @"\Device Parameters");
                if (parameters?.GetValue("PortName") is string port && present.Contains(port))
                    yield return port;
            }
        }
    }

    static IEnumerable<string> FindOnLinux(ushort vid, ushort pid)
    {
        foreach (var path in Directory.EnumerateFiles("/dev", "ttyACM*").Concat(Directory.EnumerateFiles("/dev", "ttyUSB*")))
        {
            // the port is an interface of the device ( ACM ) or a child of it ( a bridge )
            var at = $"/sys/class/tty/{Path.GetFileName(path)}/device";
            foreach (var up in new[] { "/..", "/../.." })
            {
                var file = at + up + "/idVendor";
                if (File.Exists(file) && File.ReadAllText(file).Trim() == vid.ToString("x4") && File.ReadAllText(at + up + "/idProduct").Trim() == pid.ToString("x4"))
                {
                    yield return path;
                    break;
                }
            }
        }
    }
}
[SupportedOSPlatform("windows")]
sealed partial class WindowsSerialPort : SerialPipe
{
    readonly SafeFileHandle handle;
    readonly FileStream stream;

    public WindowsSerialPort(string name, int baud)
    {
        var path = name.StartsWith(@"\\.\", StringComparison.Ordinal) ? name : @"\\.\" + name;
        handle = CreateFileW(path, 0xC0000000 /* read, write */, 0, 0, 3 /* open existing */, 0x40000000 /* overlapped */, 0);
        if (handle.IsInvalid)
            throw Failure(name);

        var dcb = new Dcb { length = (uint)Marshal.SizeOf<Dcb>() };
        if (!GetCommState(handle, ref dcb))
            throw Failure(name);
        dcb.baudRate = (uint)baud;
        dcb.flags = 1 /* binary */ | 1 << 12 /* RTS on */; // DTR stays low until the session is begun ( Begin )
        dcb.byteSize = 8;
        dcb.parity = 0;
        dcb.stopBits = 0;
        // a read returns with what has come, or empty after 100 ms
        var timeouts = new CommTimeouts { readInterval = uint.MaxValue, readMultiplier = uint.MaxValue, readConstant = 100 };
        // the instrument now and then refuses the line setting for some milliseconds: ask again
        var set = SetCommState(handle, ref dcb);
        for (var tries = 1; !set && tries < 10; tries++)
        {
            Thread.Sleep(15);
            set = SetCommState(handle, ref dcb);
        }
        if (!set || !SetCommTimeouts(handle, ref timeouts))
            throw Failure(name);
        SetupComm(handle, 1 << 16, 1 << 16);
        stream = new FileStream(handle, FileAccess.ReadWrite, 1, true);
        Begin();
    }

    protected override void Purge() => PurgeComm(handle, 0x4 | 0x8 /* TXCLEAR, RXCLEAR */);
    protected override void Ready(bool on) => EscapeCommFunction(handle, on ? 5u /* SETDTR */ : 6u /* CLRDTR */);

    IOException Failure(string name)
    {
        var error = new Win32Exception(Marshal.GetLastPInvokeError()).Message;
        handle.Dispose();
        return new IOException($"{name}: {error}");
    }

    public override int Read(byte[] buffer)
    {
        try { return stream.Read(buffer, 0, buffer.Length); }
        catch (OperationCanceledException e) { throw Gone(e); }
    }

    public override void Write(byte[] buffer, int count)
    {
        try { stream.Write(buffer, 0, count); }
        catch (OperationCanceledException e) { throw Gone(e); }
    }

    // Windows calls off what waits on a port that was unplugged, or whose instrument restarts
    static IOException Gone(Exception e) => new("the serial port is gone", e);

    public override void Break()
    {
        EscapeCommFunction(handle, 8 /* SETBREAK */);
        Thread.Sleep(5);
        EscapeCommFunction(handle, 9 /* CLRBREAK */);
    }

    public override void Dispose()
    {
        if (!handle.IsClosed)
            CancelIoEx(handle, 0);
        stream.Dispose(); // closing the handle drops DTR
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Dcb
    {
        public uint length, baudRate, flags;
        public ushort reserved, xonLim, xoffLim;
        public byte byteSize, parity, stopBits, xonChar, xoffChar, errorChar, eofChar, evtChar;
        public ushort reserved1;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CommTimeouts
    {
        public uint readInterval, readMultiplier, readConstant, writeMultiplier, writeConstant;
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCommState(SafeFileHandle handle, ref Dcb dcb);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCommState(SafeFileHandle handle, ref Dcb dcb);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetCommTimeouts(SafeFileHandle handle, ref CommTimeouts timeouts);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PurgeComm(SafeFileHandle handle, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EscapeCommFunction(SafeFileHandle handle, uint function);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetupComm(SafeFileHandle handle, uint inQueue, uint outQueue);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CancelIoEx(SafeFileHandle handle, nint overlapped);
}

/// <summary>Linux and macOS. The termios structure is left to <c>cfmakeraw</c>: its layout differs between them.</summary>
sealed partial class UnixSerialPort : SerialPipe
{
    int fd;
    readonly nuint speed;

    public UnixSerialPort(string name, int baud)
    {
        var mac = OperatingSystem.IsMacOS();
        var flags = 2 /* O_RDWR */ | (mac ? 0x20000 | 0x4 : 0x100 | 0x800) /* O_NOCTTY, O_NONBLOCK */;
        fd = open(name, flags);
        if (fd < 0)
            throw Failure(name);
        Span<byte> termios = stackalloc byte[512]; // larger than any struct termios
        if (tcgetattr(fd, termios) != 0)
            throw Failure(name);
        cfmakeraw(termios);
        speed = Speed(baud, mac);
        if (cfsetspeed(termios, speed) != 0)
            throw Failure(name);
        if (tcsetattr(fd, 0 /* TCSANOW */, termios) != 0)
            throw Failure(name);
        Begin();
    }

    protected override void Purge() => tcflush(fd, OperatingSystem.IsMacOS() ? 3 : 2 /* TCIOFLUSH */);

    // the speed 0 lowers the modem lines ( POSIX ), the speed of the port raises them again
    protected override void Ready(bool on)
    {
        Span<byte> termios = stackalloc byte[512];
        if (tcgetattr(fd, termios) == 0 && cfsetspeed(termios, on ? speed : 0) == 0)
            tcsetattr(fd, 0 /* TCSANOW */, termios);
    }

    IOException Failure(string name)
    {
        var error = Marshal.GetLastPInvokeErrorMessage();
        Dispose();
        return new IOException($"{name}: {error}");
    }

    // termios of Linux names the speeds by numbers of its own, of macOS by the speed itself
    static nuint Speed(int baud, bool mac) => mac ? (nuint)baud : baud switch
    {
        9600 => 0xD, 19200 => 0xE, 38400 => 0xF, 57600 => 0x1001, 115200 => 0x1002, 230400 => 0x1003, 460800 => 0x1004, 500000 => 0x1005, 576000 => 0x1006,
        921600 => 0x1007, 1000000 => 0x1008, 1500000 => 0x100A, 2000000 => 0x100B,
        _ => throw new ScopeException($"the speed {baud} is not one of the system's", "use 115200, 460800, 921600 or 2000000"),
    };

    static bool Again() => Marshal.GetLastPInvokeError() is 4 /* EINTR */ or 11 or 35 /* EAGAIN */;

    public override int Read(byte[] buffer)
    {
        var wait = new PollFd { fd = fd, events = 1 /* POLLIN */ };
        var ready = poll(ref wait, 1, 100);
        if (ready == 0 || ready < 0 && Again())
            return 0;
        var n = read(fd, buffer, buffer.Length);
        if (0 < n)
            return (int)n;
        if (n < 0 && Again())
            return 0;
        throw new IOException("the serial port closed");
    }

    public override void Break() => tcsendbreak(fd, 0);

    public override unsafe void Write(byte[] buffer, int count)
    {
        fixed (byte* at = buffer)
            for (var sent = 0; sent < count;)
            {
                var wait = new PollFd { fd = fd, events = 4 /* POLLOUT */ };
                poll(ref wait, 1, 100);
                var n = write(fd, at + sent, count - sent);
                if (0 < n)
                    sent += (int)n;
                else if (n < 0 && !Again() || fd < 0)
                    throw new IOException("the serial port closed");
            }
    }

    public override void Dispose()
    {
        var was = Interlocked.Exchange(ref fd, -1);
        if (0 <= was)
            close(was);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PollFd
    {
        public int fd;
        public short events, revents;
    }

    [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int open(string path, int flags);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int close(int fd);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcsendbreak(int fd, int duration);

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint read(int fd, byte[] buffer, nint count);

    [LibraryImport("libc", SetLastError = true)]
    private static unsafe partial nint write(int fd, byte* buffer, nint count);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int poll(ref PollFd fds, nuint count, int timeout);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcgetattr(int fd, Span<byte> termios);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcsetattr(int fd, int when, Span<byte> termios);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int tcflush(int fd, int queue);

    [LibraryImport("libc")]
    private static partial void cfmakeraw(Span<byte> termios);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int cfsetspeed(Span<byte> termios, nuint speed);
}
