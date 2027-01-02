// Control requests to a USB device of this computer - what a new firmware needs ( Dfu.cs ): the devices of an id are
// found, one is opened, requests go to it. WinUSB on Windows, usbfs on Linux, as UsbPipe does: no driver to install ( the
// boot loader in the ROM of an STM32 wants WinUsb once on Windows ) and no library of a third party.

using System.Runtime.InteropServices;

namespace AdHocScope;

/// <summary>A device on the bus. Path: how it is opened.</summary>
internal sealed record UsbFound(ushort Vid, ushort Pid, string Serial, string Path)
{
    public override string ToString() => $"{Vid:x4}:{Pid:x4}{(Serial.Length > 0 ? " serial " + Serial : "")}";
}

internal interface IUsbBus
{
    List<UsbFound> Find(ushort vid, ushort pid);
    /// <summary>Throws a ScopeException when another program holds the device or the system gives no way to it.</summary>
    IUsbDevice Open(UsbFound found);
}

internal interface IUsbDevice : IDisposable
{
    /// <summary>The configuration set, if none is, and interface 0 claimed.</summary>
    void Claim();
    /// <summary>Alternate setting 0 of interface 0.</summary>
    void Alternate();
    /// <summary>false: the device refused.</summary>
    bool Out(byte requestType, byte request, ushort value, ushort index, ReadOnlySpan<byte> data);
    /// <summary>What came, at most length bytes; null: the device refused.</summary>
    byte[]? In(byte requestType, byte request, ushort value, ushort index, int length);
}

internal sealed class SystemUsb : IUsbBus
{
    public List<UsbFound> Find(ushort vid, ushort pid) =>
        OperatingSystem.IsWindows() ? WinUsbControl.Find(vid, pid) :
        OperatingSystem.IsLinux() ? UsbFsControl.Find(vid, pid) :
        throw new ScopeException("no direct USB access on this system", "Windows or Linux; elsewhere use the web page");

    public IUsbDevice Open(UsbFound found) =>
        OperatingSystem.IsWindows() ? new WinUsbControl(found) :
        OperatingSystem.IsLinux() ? new UsbFsControl(found) :
        throw new ScopeException("no direct USB access on this system", "Windows or Linux; elsewhere use the web page");
}

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed unsafe class WinUsbControl : IUsbDevice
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
    [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_Initialize(nint device, out nint usb);
    [DllImport("winusb.dll")] static extern bool WinUsb_Free(nint usb);
    [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_SetCurrentAlternateSetting(nint usb, byte setting);
    [DllImport("winusb.dll", SetLastError = true)] static extern bool WinUsb_ControlTransfer(nint usb, SetupPacket setup, byte* buffer, int length, out int moved, nint overlapped);

    readonly nint device, usb;

    public static List<UsbFound> Find(ushort vid, ushort pid)
    {
        var found = new List<UsbFound>();
        var guid = UsbId.AnyDevice;
        var set = SetupDiGetClassDevsW(guid, 0, 0, 0x12 /* PRESENT | DEVICEINTERFACE */);
        if (set == -1)
            return found;
        var data = new InterfaceData { Size = sizeof(InterfaceData) };
        var detail = stackalloc byte[2048];
        for (var i = 0; SetupDiEnumDeviceInterfaces(set, 0, guid, i, ref data); i++)
        {
            *(int*)detail = IntPtr.Size == 8 ? 8 : 6; // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W
            if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, 2048, out _, 0))
                continue;
            var path = new string((char*)(detail + 4));
            if (!path.Contains($"vid_{vid:x4}&pid_{pid:x4}", StringComparison.OrdinalIgnoreCase))
                continue;
            // \\?\usb#vid_xxxx&pid_xxxx#serial#{guid}; a device without a serial has the place on the bus there, with &
            var parts = path.Split('#');
            var serial = parts.Length > 2 && !parts[2].Contains('&') ? parts[2] : "";
            found.Add(new UsbFound(vid, pid, serial, path));
        }
        SetupDiDestroyDeviceInfoList(set);
        return found;
    }

    public WinUsbControl(UsbFound found)
    {
        device = CreateFileW(found.Path, 0xC000_0000, 3, 0, 3, 0x4000_0000 /* overlapped */, 0);
        if (device != -1 && WinUsb_Initialize(device, out usb))
            return;
        var error = Marshal.GetLastPInvokeError();
        if (device != -1)
            CloseHandle(device);
        throw new ScopeException($"cannot open the USB device {found} ( error {error} )",
            "another program holds it, or Windows has no WinUsb driver for it");
    }

    public void Claim() { } // WinUSB has the configuration set and the interface claimed

    public void Alternate()
    {
        if (!WinUsb_SetCurrentAlternateSetting(usb, 0))
            throw new ScopeException($"the boot loader refused a request ( error {Marshal.GetLastPInvokeError()} )");
    }

    public bool Out(byte requestType, byte request, ushort value, ushort index, ReadOnlySpan<byte> data)
    {
        var setup = new SetupPacket { RequestType = requestType, Request = request, Value = value, Index = index, Length = (ushort)data.Length };
        fixed (byte* p = data)
            return WinUsb_ControlTransfer(usb, setup, p, data.Length, out var moved, 0) && moved == data.Length;
    }

    public byte[]? In(byte requestType, byte request, ushort value, ushort index, int length)
    {
        var setup = new SetupPacket { RequestType = requestType, Request = request, Value = value, Index = index, Length = (ushort)length };
        var buffer = new byte[length];
        fixed (byte* p = buffer)
            return WinUsb_ControlTransfer(usb, setup, p, length, out var moved, 0) ? buffer[..moved] : null;
    }

    public void Dispose()
    {
        WinUsb_Free(usb);
        CloseHandle(device);
    }
}

[System.Runtime.Versioning.SupportedOSPlatform("linux")]
internal sealed unsafe class UsbFsControl : IUsbDevice
{
    [StructLayout(LayoutKind.Sequential)]
    struct ControlTransfer { public byte RequestType, Request; public ushort Value, Index, Length; public uint Timeout; public void* Data; }

    [DllImport("libc", SetLastError = true)] static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc")] static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, nuint request, void* argument);

    static nuint Code(int direction, int number, int size) => (nuint)((uint)direction << 30 | (uint)size << 16 | 'U' << 8 | (uint)number);

    readonly int fd;
    readonly string folder; // in /sys/bus/usb/devices

    static string Attribute(string folder, string name) => File.Exists($"{folder}/{name}") ? File.ReadAllText($"{folder}/{name}").Trim() : "";

    public static List<UsbFound> Find(ushort vid, ushort pid) =>
    [
        .. from folder in Directory.EnumerateDirectories("/sys/bus/usb/devices")
           where Attribute(folder, "idVendor") == vid.ToString("x4") && Attribute(folder, "idProduct") == pid.ToString("x4")
           select new UsbFound(vid, pid, Attribute(folder, "serial"), folder),
    ];

    public UsbFsControl(UsbFound found)
    {
        folder = found.Path;
        var path = $"/dev/bus/usb/{int.Parse(Attribute(folder, "busnum")):d3}/{int.Parse(Attribute(folder, "devnum")):d3}";
        fd = open(path, 2 /* read and write */);
        if (fd < 0)
            throw new ScopeException($"cannot open {path}", "a udev rule gives the right, see the README of the instrument");
    }

    public void Claim()
    {
        if (Attribute(folder, "bConfigurationValue") is "" or "0")
        {
            uint configuration = 1;
            if (ioctl(fd, Code(2, 5, 4), &configuration) < 0)
                throw new ScopeException($"cannot configure the USB device ( errno {Marshal.GetLastPInvokeError()} )");
        }
        uint face = 0;
        if (ioctl(fd, Code(2, 15, 4), &face) < 0)
            throw new ScopeException($"cannot claim the USB device ( errno {Marshal.GetLastPInvokeError()} )", "another program holds it");
    }

    public void Alternate()
    {
        var setting = stackalloc uint[2]; // interface, alternate setting
        setting[0] = setting[1] = 0;
        if (ioctl(fd, Code(2, 4, 8), setting) < 0)
            throw new ScopeException($"the boot loader refused a request ( errno {Marshal.GetLastPInvokeError()} )");
    }

    int Transfer(byte requestType, byte request, ushort value, ushort index, byte* data, int length)
    {
        var transfer = new ControlTransfer { RequestType = requestType, Request = request, Value = value, Index = index, Length = (ushort)length, Timeout = 5000, Data = data };
        return ioctl(fd, Code(3, 0, sizeof(ControlTransfer)), &transfer);
    }

    public bool Out(byte requestType, byte request, ushort value, ushort index, ReadOnlySpan<byte> data)
    {
        fixed (byte* p = data)
            return Transfer(requestType, request, value, index, p, data.Length) == data.Length;
    }

    public byte[]? In(byte requestType, byte request, ushort value, ushort index, int length)
    {
        var buffer = new byte[length];
        fixed (byte* p = buffer)
            return Transfer(requestType, request, value, index, p, length) is >= 0 and var moved ? buffer[..moved] : null;
    }

    public void Dispose() => close(fd);
}
