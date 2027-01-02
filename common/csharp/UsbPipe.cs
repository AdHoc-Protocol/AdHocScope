// The USB bulk endpoints of an instrument, with what the system has: WinUSB on Windows, usbfs on Linux. No driver to
// install and no library of a third party. Several reads wait at once, so the instrument is not held between two.
// The requests of the instrument ( open a session, rest the line ) are control transfers to its interface.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace AdHocScope;

/// <summary>Which device and which of its requests. Rest = 0: the instrument has no rest.
/// ByIdsToo: where no interface of the GUID Interface is present, the device is looked for by its ids among all USB devices -
/// for an instrument whose own GUID is registered only by the PCs that installed its driver by themselves.
/// OlderPid: the product id of the instrument's older firmware, looked for as well (0: none).</summary>
public sealed record UsbId(ushort Vid, ushort Pid, Guid Interface, byte Open = 1, byte Rest = 0, byte In = 0x81, byte Out = 0x02,
                           bool ByIdsToo = false, ushort OlderPid = 0)
{
    /// <summary>GUID_DEVINTERFACE_USB_DEVICE: of a device whose driver was installed by hand and has a GUID of its own.</summary>
    public static readonly Guid AnyDevice = new("A5DCBF10-6530-11D2-901F-00C04FB951ED");
}

public sealed unsafe class UsbPipe : IBytePipe
{
    const int Flight = 8, Block = 4096;

    readonly UsbId id;
    readonly Backend usb;
    readonly ManualResetEventSlim drained = new(), resume = new();
    int head, count;
    volatile bool resting, closed;

    abstract class Backend
    {
        public abstract void Control(byte request, ushort value);
        public abstract void Submit(int slot);
        /// <summary>Waits for the read of the slot and gives its bytes.</summary>
        public abstract ReadOnlySpan<byte> Wait(int slot);
        public abstract void Write(byte[] buffer, int count);
        public abstract void Close();
    }

    /// <summary>serial: of the board, when more than one is connected.</summary>
    public UsbPipe(UsbId id, string? serial = null)
    {
        this.id = id;
        usb = OperatingSystem.IsWindows() ? new WinUsb(id, serial) :
              OperatingSystem.IsLinux() ? new UsbFs(id, serial) :
              throw new ScopeException("no direct USB access on this system", "Windows or Linux; elsewhere use the web page");
        usb.Control(id.Open, 0);
        Thread.Sleep(30);
        usb.Control(id.Open, 1); // the session first, the reads after it: a read that waits earlier takes the rest of the last one
    }

    public int Read(byte[] buffer)
    {
        while (true)
        {
            if (closed)
                throw new IOException("closed");
            while (!resting && count < Flight)
                usb.Submit((head + count++) % Flight);
            if (count == 0) // resting: all reads have ended
            {
                drained.Set();
                resume.Wait();
                resume.Reset();
                continue;
            }
            var block = usb.Wait(head);
            head = (head + 1) % Flight;
            count--;
            if (block.Length == 0)
                continue;
            block.CopyTo(buffer); // the buffer of the caller is larger than a block
            return block.Length;
        }
    }

    public void Write(byte[] buffer, int count) => usb.Write(buffer, count);

    /// <summary>Nothing is read for ms: the instrument works while the bus is silent.</summary>
    public void Rest(int ms)
    {
        if (id.Rest == 0)
            return;
        drained.Reset();
        resting = true;
        usb.Control(id.Rest, (ushort)ms); // the instrument ends the reads that wait
        drained.Wait(300);
        Thread.Sleep(ms + 15);            // it captures, and is back within ms + 10
        resting = false;
        resume.Set();
    }

    public void Dispose()
    {
        if (closed)
            return;
        closed = true;
        try
        {
            usb.Control(id.Open, 0);
        }
        catch (Exception e) when (e is IOException or ScopeException) { } // gone already
        resting = false;
        resume.Set();
        usb.Close();
    }

    /// <summary>The serial numbers of the devices of these ids that are connected, "" for one without a number. Nothing
    /// is opened.</summary>
    public static List<string> Present(UsbId id)
    {
        var found = new List<string>();
        bool Wanted(int vid, int pid) => vid == id.Vid && (pid == id.Pid || id.OlderPid != 0 && pid == id.OlderPid);
        if (OperatingSystem.IsWindows())
            foreach (var path in WinUsb.Paths())
            {
                // \\?\usb#vid_1209&pid_0001#<serial, or a name Windows made up: it has '&'>#{guid}
                var words = path.Split('#');
                if (words.Length > 2 && Regex.Match(words[1], "^vid_([0-9a-f]{4})&pid_([0-9a-f]{4})$", RegexOptions.IgnoreCase) is { Success: true } m &&
                    Wanted(Convert.ToInt32(m.Groups[1].Value, 16), Convert.ToInt32(m.Groups[2].Value, 16)))
                    found.Add(words[2].Contains('&') ? "" : words[2]);
            }
        else if (OperatingSystem.IsLinux() && Directory.Exists("/sys/bus/usb/devices"))
            foreach (var folder in Directory.EnumerateDirectories("/sys/bus/usb/devices"))
            {
                string Attribute(string name) => File.Exists($"{folder}/{name}") ? File.ReadAllText($"{folder}/{name}").Trim() : "";
                if (int.TryParse(Attribute("idVendor"), NumberStyles.HexNumber, null, out var vid) &&
                    int.TryParse(Attribute("idProduct"), NumberStyles.HexNumber, null, out var pid) && Wanted(vid, pid))
                    found.Add(Attribute("serial"));
            }
        return found;
    }

    static ScopeException NotFound(bool busy) => busy
        ? new ScopeException("cannot open the instrument: another program holds it", "close the web page or the other program that uses it")
        : new ScopeException("the instrument is not found", "connect its USB cable; is the firmware flashed?");

    // ------------------------------------------------------------------------------------------- Windows

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    sealed class WinUsb : Backend
    {
        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceData { public int Size; public Guid Class; public int Flags; public nint Reserved; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct SetupPacket { public byte RequestType, Request; public ushort Value, Index, Length; }

        [DllImport("setupapi.dll", SetLastError = true)] static extern nint SetupDiGetClassDevsW(in Guid guid, nint enumerator, nint parent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(nint set, nint info, in Guid guid, int index, ref InterfaceData data);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref InterfaceData data, void* detail, int size, out int required, nint info);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(nint set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint CreateFileW(string name, uint access, int share, nint security, int creation, int flags, nint template);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);
        [DllImport("kernel32.dll")] static extern nint CreateEventW(nint security, bool manual, bool initial, nint name);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_Initialize(nint device, out nint usb);
        [DllImport("winusb.dll")] static extern bool WinUsb_Free(nint usb);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_SetPipePolicy(nint usb, byte pipe, int policy, int size, void* value);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ControlTransfer(nint usb, SetupPacket setup, byte* buffer, int length, out int moved, nint overlapped);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ReadPipe(nint usb, byte pipe, byte* buffer, int length, int* moved, NativeOverlapped* overlapped);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_WritePipe(nint usb, byte pipe, byte* buffer, int length, out int moved, nint overlapped);
        [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_GetOverlappedResult(nint usb, NativeOverlapped* overlapped, out int moved, bool wait);
        [DllImport("winusb.dll")] static extern bool WinUsb_AbortPipe(nint usb, byte pipe);
        [DllImport("winusb.dll")] static extern bool WinUsb_ResetPipe(nint usb, byte pipe);
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);

        /// <summary>The paths of the interface every connected USB device has.</summary>
        public static List<string> Paths()
        {
            var paths = new List<string>();
            var data = new InterfaceData { Size = sizeof(InterfaceData) };
            var detail = stackalloc byte[2048];
            var guid = UsbId.AnyDevice;
            var set = SetupDiGetClassDevsW(guid, 0, 0, 0x12 /* PRESENT | DEVICEINTERFACE */);
            for (var i = 0; set != -1 && SetupDiEnumDeviceInterfaces(set, 0, guid, i, ref data); i++)
            {
                *(int*)detail = IntPtr.Size == 8 ? 8 : 6;
                if (SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, 2048, out _, 0))
                    paths.Add(new string((char*)(detail + 4)));
            }
            if (set != -1)
                SetupDiDestroyDeviceInfoList(set);
            return paths;
        }

        volatile bool closing;
        readonly UsbId id;
        readonly nint device, usb;
        readonly byte* blocks = (byte*)NativeMemory.Alloc(Flight * Block);
        readonly NativeOverlapped* overlapped = (NativeOverlapped*)NativeMemory.AllocZeroed(Flight, (nuint)sizeof(NativeOverlapped));

        public WinUsb(UsbId id, string? serial)
        {
            this.id = id;
            var busy = false;
            var data = new InterfaceData { Size = sizeof(InterfaceData) };
            var detail = stackalloc byte[2048];
            foreach (var guid in id.ByIdsToo ? new[] { id.Interface, UsbId.AnyDevice } : [id.Interface])
            {
                var set = SetupDiGetClassDevsW(guid, 0, 0, 0x12 /* PRESENT | DEVICEINTERFACE */);
                for (var i = 0; usb == 0 && set != -1 && SetupDiEnumDeviceInterfaces(set, 0, guid, i, ref data); i++)
                {
                    *(int*)detail = IntPtr.Size == 8 ? 8 : 6; // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
                    if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, 2048, out _, 0))
                        continue;
                    var path = new string((char*)(detail + 4));
                    // the interface every USB device has: the device is told by its ids
                    if (guid == UsbId.AnyDevice && !path.Contains($"vid_{id.Vid:x4}&pid_{id.Pid:x4}", StringComparison.OrdinalIgnoreCase)
                        && (id.OlderPid == 0 || !path.Contains($"vid_{id.Vid:x4}&pid_{id.OlderPid:x4}", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (serial is { Length: > 0 } && !path.Contains(serial, StringComparison.OrdinalIgnoreCase))
                        continue;
                    device = CreateFileW(path, 0xC000_0000, 3, 0, 3, 0x4000_0000 /* overlapped */, 0);
                    if (device != -1 && WinUsb_Initialize(device, out usb))
                        break;
                    usb = 0;
                    busy = true;
                    if (device != -1)
                        CloseHandle(device);
                }
                SetupDiDestroyDeviceInfoList(set);
                if (usb != 0)
                    break;
            }
            if (usb == 0)
                throw NotFound(busy);
            byte on = 1;
            var limit = 1000;
            WinUsb_SetPipePolicy(usb, id.In, 7 /* RAW_IO */, 1, &on);                /* the reads go to the bus as they are asked */
            WinUsb_SetPipePolicy(usb, id.Out, 3 /* PIPE_TRANSFER_TIMEOUT */, 4, &limit);
            for (var i = 0; i < Flight; i++)
                overlapped[i].EventHandle = CreateEventW(0, true, false, 0);
            timeBeginPeriod(1); /* a rest is some tens of milliseconds */
        }

        static IOException Gone(string what) => new($"{what} ( error {Marshal.GetLastPInvokeError()} )");

        public override void Control(byte request, ushort value)
        {
            if (!WinUsb_ControlTransfer(usb, new SetupPacket { RequestType = 0x41, Request = request, Value = value }, null, 0, out _, 0))
                throw Gone("the instrument does not answer");
        }

        public override void Submit(int slot)
        {
            if (!WinUsb_ReadPipe(usb, id.In, blocks + slot * Block, Block, null, overlapped + slot) && Marshal.GetLastPInvokeError() != 997 /* pending */)
                throw Gone("the instrument is gone");
        }

        public override ReadOnlySpan<byte> Wait(int slot)
        {
            if (WinUsb_GetOverlappedResult(usb, overlapped + slot, out var moved, true))
                return new(blocks + slot * Block, moved);
            var gone = Gone("the instrument is gone");
            // a pipe halted by an error: both ends start anew. Not for the reads that Close ends: a reset sent then leaves
            // the next program that opens the instrument without answers
            if (!closing && Marshal.GetLastPInvokeError() != 995 /* ERROR_OPERATION_ABORTED */)
                WinUsb_ResetPipe(usb, id.In);
            throw gone;
        }

        public override void Write(byte[] buffer, int count)
        {
            fixed (byte* p = buffer)
                if (!WinUsb_WritePipe(usb, id.Out, p, count, out _, 0))
                    throw Gone("the instrument takes nothing");
        }

        // the buffers stay: a read still waiting on another thread may write them until the process ends
        public override void Close()
        {
            closing = true;
            WinUsb_AbortPipe(usb, id.In);
            Thread.Sleep(5);
            WinUsb_Free(usb);
            CloseHandle(device);
        }
    }

    // ------------------------------------------------------------------------------------------- Linux

    sealed class UsbFs : Backend
    {
        [StructLayout(LayoutKind.Sequential)]
        struct ControlTransfer { public byte RequestType, Request; public ushort Value, Index, Length; public uint Timeout; public void* Data; }

        [StructLayout(LayoutKind.Sequential)]
        struct BulkTransfer { public uint Endpoint, Length, Timeout; public void* Data; }

        [StructLayout(LayoutKind.Sequential)]
        struct Urb
        {
            public byte Type, Endpoint;
            public int Status;
            public uint Flags;
            public void* Buffer;
            public int BufferLength, ActualLength, StartFrame, Packets, ErrorCount;
            public uint Signal;
            public void* Context;
        }

        [DllImport("libc", SetLastError = true)] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
        [DllImport("libc")] static extern int close(int fd);
        [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, nuint request, void* argument);

        static nuint Code(int direction, int number, int size) => (nuint)((uint)direction << 30 | (uint)size << 16 | 'U' << 8 | (uint)number);

        readonly UsbId id;
        readonly int fd = -1;
        readonly byte* blocks = (byte*)NativeMemory.Alloc(Flight * Block);
        readonly Urb* urbs = (Urb*)NativeMemory.AllocZeroed(Flight, (nuint)sizeof(Urb));
        readonly bool[] done = new bool[Flight];

        public UsbFs(UsbId id, string? serial)
        {
            this.id = id;
            var busy = false;
            foreach (var folder in Directory.EnumerateDirectories("/sys/bus/usb/devices"))
            {
                string? Attribute(string name) => File.Exists($"{folder}/{name}") ? File.ReadAllText($"{folder}/{name}").Trim() : null;
                if (Attribute("idVendor") != id.Vid.ToString("x4") ||
                    Attribute("idProduct") != id.Pid.ToString("x4") && (id.OlderPid == 0 || Attribute("idProduct") != id.OlderPid.ToString("x4")))
                    continue;
                if (serial is { Length: > 0 } && Attribute("serial") != serial)
                    continue;
                var path = $"/dev/bus/usb/{int.Parse(Attribute("busnum")!):d3}/{int.Parse(Attribute("devnum")!):d3}";
                var file = open(path, 2 /* read and write */);
                if (file < 0)
                    throw new ScopeException($"cannot open {path}", "a udev rule gives the right, see the README of the instrument");
                uint face = 0;
                if (ioctl(file, Code(2, 15, 4), &face) == 0)
                {
                    fd = file;
                    break;
                }
                busy = true;
                close(file);
            }
            if (fd < 0)
                throw NotFound(busy);
        }

        static IOException Gone(string what) => new($"{what} ( errno {Marshal.GetLastPInvokeError()} )");

        public override void Control(byte request, ushort value)
        {
            var transfer = new ControlTransfer { RequestType = 0x41, Request = request, Value = value, Timeout = 1000 };
            if (ioctl(fd, Code(3, 0, sizeof(ControlTransfer)), &transfer) < 0)
                throw Gone("the instrument does not answer");
        }

        public override void Submit(int slot)
        {
            var urb = urbs + slot;
            *urb = new Urb { Type = 3 /* bulk */, Endpoint = id.In, Buffer = blocks + slot * Block, BufferLength = Block };
            done[slot] = false;
            if (ioctl(fd, Code(2, 10, sizeof(Urb)), urb) < 0)
                throw Gone("the instrument is gone");
        }

        public override ReadOnlySpan<byte> Wait(int slot)
        {
            while (!done[slot])
            {
                Urb* ended;
                if (ioctl(fd, Code(1, 12, sizeof(void*)), &ended) < 0)
                    throw Gone("the instrument is gone");
                if (ended->Status != 0)
                    throw Gone("the instrument is gone");
                done[ended - urbs] = true;
            }
            return new(blocks + slot * Block, urbs[slot].ActualLength);
        }

        public override void Write(byte[] buffer, int count)
        {
            fixed (byte* p = buffer)
            {
                var transfer = new BulkTransfer { Endpoint = id.Out, Length = (uint)count, Timeout = 1000, Data = p };
                if (ioctl(fd, Code(3, 2, sizeof(BulkTransfer)), &transfer) < 0)
                    throw Gone("the instrument takes nothing");
            }
        }

        public override void Close()
        {
            for (var i = 0; i < Flight; i++)
                ioctl(fd, Code(0, 11, 0), urbs + i);
            close(fd);
        }
    }
}
