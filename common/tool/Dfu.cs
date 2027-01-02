// A new firmware over USB by DfuSe, the protocol the boot loader in the ROM of an STM32 speaks ( AN3156 ); the boot
// loaders of the STM32F103 and STM32G431 boards speak it too. What a firmware of a board is, how the running board comes
// to its boot loader, and the writing: as the web page does them ( viewer/core/firmware.ts, viewer/core/dfu.ts ).
//
// The order of the writing keeps a board that can be updated again. The head of the firmware, which holds the vectors,
// is erased first and written last, the vectors after all: what was interrupted never starts. A chip whose boot loader is
// in its ROM gets a stand-in head meanwhile ( Rescue ), which starts that boot loader by itself.

using System.Buffers.Binary;

namespace AdHocScope;

/// <summary>A board that takes a firmware over USB. Head: written last. Room: bytes of a firmware at most. Stacks: where
/// the first vector may point, above .. up to. ChipIds: its boot loader has the ids every chip of the maker has.</summary>
internal sealed record DfuBoard(string Key, string Name, string File, ushort[] Running, ushort BootVid, ushort BootPid,
    uint Base, int Page, int Head, byte[]? Rescue, int Room, (uint Above, uint To)[] Stacks, bool ChipIds, string[] Help);

internal static class Dfu
{
    const ushort Vendor = 0x1209;
    const byte BootAsk = 3; // the request by which a running firmware goes to the boot loader ( USB_REQ_BOOT, its usb.h )

    // The stand-in head of the flash of the G474 while its firmware is written: two vectors and the code that hands the
    // chip over to the boot loader of the ROM, as bootloader_restart() of the firmware does.
    static readonly byte[] Rescue =
    [
        0x00, 0x00, 0x02, 0x20, 0x09, 0x00, 0x00, 0x08, 0x05, 0x48, 0x01, 0x21, 0x01, 0x60, 0x02, 0x68,
        0x04, 0x48, 0x01, 0x60, 0x04, 0x48, 0x01, 0x68, 0x42, 0x68, 0x81, 0xF3, 0x08, 0x88, 0x10, 0x47,
        0x60, 0x10, 0x02, 0x40, 0x00, 0x00, 0x01, 0x40, 0x00, 0x00, 0xFF, 0x1F, 0xFF, 0xFF, 0xFF, 0xFF,
    ];

    // The boot loader takes the start of the flash or is in ROM and stays: what was interrupted never starts, and the boot
    // loader is there to write it again. The last pages keep the calibrations.
    public static readonly DfuBoard[] Boards =
    [
        new("f103", "STM32F103", "bluepill.bin", [0x0001], Vendor, 0x0004, 0x0800_1000, 1024, 1024, null, 0x0800_FC00 - 0x0800_1000,
            [(0x2000_0000, 0x2000_5000)], false,
            ["to reach the boot loader by hand: move the BOOT1 jumper to 1 and press the reset button"]),
        new("g431", "STM32G431", "g431.bin", [0x0006], Vendor, 0x0005, 0x0800_1000, 2048, 2048, null, 122 * 1024,
            [(0x2000_0000, 0x2000_8000)], false,
            ["to reach the boot loader by hand: hold K1, press and release RST, release K1"]),
        // the oscilloscope and the component tester; pages of 2 KB, or of 4 KB with one bank: the head takes both whole
        new("g474", "STM32G474", "g474.bin", [0x0002, 0x0003], 0x0483, 0xDF11, 0x0800_0000, 2048, 4096, Rescue, 508 * 1024,
            [(0x2000_0000, 0x2002_0000), (0x1000_0000, 0x1000_8000)], true,
            ["to reach the boot loader by hand: hold BOOT0, press and release RST, release BOOT0",
             "the first time Windows needs a driver for the boot loader: Device Manager, DFU in FS Mode, Update driver, Let me pick, Universal Serial Bus devices, WinUsb Device"]),
    ];

    /// <summary>The USB of this computer; another one in a test.</summary>
    internal static IUsbBus Bus = new SystemUsb();

    /// <summary>Set by a gateway of this process: lets go of its cable until disposed, so that the device can be opened.</summary>
    internal static Func<IDisposable>? Cable;

    /// <summary>How long the boot loader of a board that was asked has to show up, ms. The web page gives it 2 s; a system
    /// that sees the device for the first time takes longer.</summary>
    internal static int Appears = 6000;

    public static DfuBoard Of(string key) =>
        Boards.FirstOrDefault(b => b.Key.Equals(key, StringComparison.OrdinalIgnoreCase) || b.Name.Equals(key, StringComparison.OrdinalIgnoreCase)) ??
        throw new ScopeException($"no board {key}", "board=" + string.Join('|', Boards.Select(b => b.Key)));

    /// <summary>Whether a file is a firmware of the board: its vectors, and the USB ids it carries.</summary>
    public static bool Fits(DfuBoard board, ReadOnlySpan<byte> image)
    {
        if (image.Length < 1024 || image.Length > board.Room)
            return false;
        var (stack, entry) = (BinaryPrimitives.ReadUInt32LittleEndian(image), BinaryPrimitives.ReadUInt32LittleEndian(image[4..]));
        var stacked = false;
        foreach (var (above, to) in board.Stacks)
            stacked |= stack > above && stack <= to;
        if (!stacked)
            return false;
        if ((entry & 1) == 0 || entry < board.Base || entry >= board.Base + (uint)image.Length)
            return false;
        for (var i = 0; i + 4 <= image.Length; i++)
            if (BinaryPrimitives.ReadUInt16LittleEndian(image[i..]) == Vendor && board.Running.Contains(BinaryPrimitives.ReadUInt16LittleEndian(image[(i + 2)..])))
                return true;
        return false;
    }

    // ------------------------------------------------------------------------------------------- the command

    /// <summary>The USB of this computer is not that of a gateway elsewhere: from an instrument behind such a gateway the
    /// command is refused.</summary>
    public static void Here(string gateway)
    {
        if (gateway[..Math.Max(0, gateway.LastIndexOf(':'))] is not ("127.0.0.1" or "localhost" or "[::1]"))
            throw new ScopeException($"the instrument is at the gateway {gateway}, and a new firmware goes over the USB of this computer",
                "run the command at the gateway's computer; for a board on this one give board=");
    }

    /// <summary>fw &lt;file&gt; board= [serial=] [confirm=yes]: for a board that has no instrument at a gateway.</summary>
    public static int Run(IReadOnlyList<string> line)
    {
        var words = new List<string>();
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in line.Skip(1))
        {
            var at = a.IndexOf('=');
            if (at > 0 && a.AsSpan(0, at).IndexOfAny(':', ' ', '.') < 0) // as the words of every command are told apart
                values[a[..at]] = a[(at + 1)..];
            else
                words.Add(a);
        }
        var board = Of(values.Remove("board", out var key) ? key : "");
        Command(board, words, values, null);
        return 0;
    }

    /// <summary>The word "firmware" of a board. ask: sends the running board to its boot loader over the link, where one
    /// can; null - over USB only.</summary>
    public static bool Command(DfuBoard board, IReadOnlyList<string> words, IDictionary<string, string> values, Action? ask)
    {
        var yes = FirmwareImage.Confirmed(values);
        var serial = values.Remove("serial", out var named) ? named : null;
        if (values.Count > 0 || words.Count != 1)
            throw new ScopeException("fw <file> [serial=SN] [confirm=yes]", $"the file is the firmware of the {board.Name}, {board.File}");
        var image = FirmwareImage.Read(words[0]);
        if (!Fits(board, image))
            throw new ScopeException(FirmwareImage.NotOurs,
                $"{words[0]}: {image.Length} bytes is not a {board.File} of the {board.Name} ( its vectors or its USB ids ); nothing was sent");
        Console.WriteLine($"{words[0]}: {image.Length} bytes, crc32 {FirmwareImage.Crc32(image):X8} - passes the checks of a firmware for the {board.Name}");
        var (running, loaders) = OnTheBus(board);
        Console.WriteLine($"on the USB of this computer: {Listed(running, "no running " + board.Name)}; {Listed(loaders, "no boot loader")}");
        if (!yes)
        {
            FirmwareImage.Tell($"the running {board.Name} is asked into its boot loader, the image is written to its flash over USB and read back, the board starts it",
            [
                "an interrupted write ( cable pulled, power off ) leaves a board that does not start the firmware; its boot loader stays: write again",
                "a firmware that passes the checks and does not work is replaced the same way",
                .. board.Help,
                .. board.ChipIds ? new[] { $"the boot loader {board.BootVid:x4}:{board.BootPid:x4} answers for every STM32: without a running board to ask, name yours with serial=" } : [],
                "other viewers and a running recording lose the instrument until it starts again",
            ]);
            return true;
        }
        Write(board, image, serial, ask);
        return true;
    }

    static string Listed(List<UsbFound> found, string none) => found.Count == 0 ? none : string.Join(", ", found.Select(f => f.ToString()));

    static (List<UsbFound> Running, List<UsbFound> Loaders) OnTheBus(DfuBoard board) =>
        ([.. board.Running.SelectMany(pid => Bus.Find(Vendor, pid))], Bus.Find(board.BootVid, board.BootPid));

    static void Write(DfuBoard board, byte[] image, string? serial, Action? ask)
    {
        var (running, before) = OnTheBus(board);
        IDisposable? released = null;
        try
        {
            UsbFound loader;
            if (serial != null && before.Where(f => f.Serial.Equals(serial, StringComparison.OrdinalIgnoreCase)).ToList() is [var one])
                loader = one; // named by the user: nothing is asked
            else
            {
                if (serial != null)
                    throw new ScopeException($"no boot loader with serial={serial}", $"there is: {Listed(before, "none")}");
                if (running.Count > 1)
                    throw new ScopeException($"several running boards: {Listed(running, "")}",
                        "leave one connected, or put yours into its boot loader and name it with serial=");
                var asked = false;
                if (running.Count == 1)
                {
                    asked = Ask(running[0], ask, ref released);
                    if (!asked)
                        throw new ScopeException("the running board could not be asked into its boot loader: another program holds it",
                            $"close the page or the gateway that uses it, or {board.Help[0]}; then repeat");
                    Console.WriteLine("the running board was asked into its boot loader");
                }
                List<UsbFound> found;
                for (var until = Environment.TickCount64 + (asked ? Appears : 0); ; Thread.Sleep(100))
                {
                    found = Bus.Find(board.BootVid, board.BootPid);
                    if (asked) // the one that came now is the board that was asked, whatever waited before
                        found = [.. found.Where(f => before.All(b => b.Path != f.Path))];
                    if (found.Count > 0 || Environment.TickCount64 >= until)
                        break;
                }
                if (found.Count == 0)
                    throw new ScopeException("no boot loader on the USB of this computer", string.Join("; ", board.Help));
                if (found.Count > 1)
                    throw new ScopeException($"several boot loaders: {Listed(found, "")}", "name yours with serial=");
                if (board.ChipIds && !asked)
                    throw new ScopeException($"a boot loader {found[0]} waits, but every STM32 has these ids and this command did not ask your board into it",
                        found[0].Serial.Length > 0 ? $"if it is your {board.Name}: serial={found[0].Serial}" : "disconnect it and repeat with the running board connected");
                loader = found[0];
            }

            var tenth = 0;
            using (var device = Bus.Open(loader))
                Install(device, image, board, share =>
                {
                    if ((int)(share * 10) <= tenth)
                        return;
                    tenth = (int)(share * 10);
                    Console.WriteLine($"written {tenth * 10}%");
                });
            Console.WriteLine("installed: the board starts the new firmware");
        }
        finally
        {
            released?.Dispose();
        }
    }

    /// <summary>Sends the running board to its boot loader: over USB; where another holds it - over the link, or with the
    /// cable of the gateway of this process let go.</summary>
    static bool Ask(UsbFound running, Action? overLink, ref IDisposable? released)
    {
        if (ToBootLoader(running))
            return true;
        if (overLink != null)
        {
            overLink();
            return true;
        }
        if (Cable == null)
            return false;
        released = Cable();
        for (var tries = 0; tries < 10; tries++)
        {
            if (ToBootLoader(running))
                return true;
            Thread.Sleep(100);
        }
        return false;
    }

    /// <summary>false: another program holds the board, or it did not take the request.</summary>
    static bool ToBootLoader(UsbFound running)
    {
        try
        {
            using var device = Bus.Open(running);
            device.Claim();
            return device.Out(0x41 /* vendor, interface */, BootAsk, 0, 0, []);
        }
        catch (Exception e) when (e is ScopeException or IOException)
        {
            return false;
        }
    }

    // ------------------------------------------------------------------------------------------- DfuSe

    const byte DNLOAD = 1, UPLOAD = 2, GETSTATUS = 3, CLRSTATUS = 4, ABORT = 6;
    const byte IDLE = 2, DNLOAD_IDLE = 5, ERROR = 10;
    const byte SET_ADDRESS = 0x21, ERASE = 0x41;

    sealed class Loader(IUsbDevice device)
    {
        int transfer = 2048;

        void Out(byte request, ushort value, ReadOnlySpan<byte> data = default)
        {
            if (!device.Out(0x21 /* class, interface */, request, value, 0, data))
                throw new ScopeException("the boot loader refused a request");
        }

        (byte Code, int Wait, byte State) Status()
        {
            var d = device.In(0xA1, GETSTATUS, 0, 0, 6);
            if (d is not { Length: >= 6 })
                throw new ScopeException("the boot loader does not answer");
            return (d[0], (int)(BinaryPrimitives.ReadUInt32LittleEndian(d) >> 8), d[4]);
        }

        void Idle()
        {
            for (var i = 0; i < 10; i++)
            {
                var state = Status().State;
                if (state == IDLE)
                    return;
                Out(state == ERROR ? CLRSTATUS : ABORT, 0);
            }
            throw new ScopeException("the boot loader does not come to idle");
        }

        void Download(ushort block, ReadOnlySpan<byte> data)
        {
            Out(DNLOAD, block, data);
            while (true)
            {
                var (code, wait, state) = Status();
                if (state == DNLOAD_IDLE)
                    return;
                if (state == ERROR)
                    throw new ScopeException($"the boot loader reports error {code} ( a protected chip refuses )");
                Thread.Sleep(wait == 0 ? 1 : wait);
            }
        }

        void Command(byte code, uint address)
        {
            Span<byte> c = stackalloc byte[5];
            c[0] = code;
            BinaryPrimitives.WriteUInt32LittleEndian(c[1..], address);
            Download(0, c);
        }

        public void Erase(uint from, uint to, int page, Action<int> done)
        {
            Idle();
            for (var at = from; at < to; at += (uint)page)
            {
                Command(ERASE, at);
                done(page);
            }
        }

        /// <summary>Writes and reads back.</summary>
        public void Write(uint address, ReadOnlySpan<byte> data, Action<int> done)
        {
            Idle();
            Command(SET_ADDRESS, address);
            for (var (at, block) = (0, 2); at < data.Length; at += transfer, block++)
            {
                var part = data.Slice(at, Math.Min(transfer, data.Length - at));
                Download((ushort)block, part);
                done(part.Length);
            }
            Idle();
            Command(SET_ADDRESS, address);
            Idle();
            for (var (at, block) = (0, 2); at < data.Length; at += transfer, block++)
            {
                var n = Math.Min(transfer, data.Length - at);
                var back = device.In(0xA1, UPLOAD, (ushort)block, 0, n);
                if (back == null || back.Length != n)
                    throw new ScopeException("the flash cannot be read back");
                if (!back.AsSpan().SequenceEqual(data.Slice(at, n)))
                    throw new ScopeException("what is read back differs");
                done(n);
            }
            Idle();
        }

        /// <summary>Starts the firmware: the boot loader leaves the bus.</summary>
        public void Leave(uint address)
        {
            Idle();
            Command(SET_ADDRESS, address);
            Idle();
            try
            {
                Out(DNLOAD, 0);
                Status();
            }
            catch (Exception e) when (e is ScopeException or IOException) { } // it may be gone already
        }

        /// <summary>wTransferSize of the DFU functional descriptor.</summary>
        public void ReadTransferSize()
        {
            var d = device.In(0x80 /* standard, device */, 6, 0x0200, 0, 512);
            if (d == null)
                return;
            for (var i = 0; i + 7 <= d.Length && d[i] != 0; i += d[i])
                if (d[i + 1] == 0x21 && d[i] >= 7)
                    transfer = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(i + 5)) is > 0 and var size ? size : transfer;
        }
    }

    /// <summary>Writes `image` through the boot loader `device` and starts it. `progress` goes from 0 to 1.</summary>
    internal static void Install(IUsbDevice device, byte[] image, DfuBoard board, Action<double> progress)
    {
        var (at, page, head, rescue) = (board.Base, board.Page, board.Head, board.Rescue);
        // the ROM writes 8 bytes at a time
        var whole = new byte[image.Length + 7 & ~7];
        whole.AsSpan().Fill(0xFF);
        image.CopyTo(whole, 0);
        var top = whole.AsMemory(0, Math.Min(head, whole.Length));
        var rest = whole.AsMemory(top.Length);

        device.Claim();
        device.Alternate();
        var loader = new Loader(device);
        loader.ReadTransferSize();

        var work = 0L;
        var total = (double)(head + rest.Length + 2 * whole.Length);
        void Done(int bytes) => progress(Math.Min(1, (work += bytes) / total));
        static void Silent(int bytes) { }

        loader.Erase(at, at + (uint)head, page, Done);
        if (rescue != null)
            loader.Write(at, rescue, Silent);
        loader.Erase(at + (uint)head, at + (uint)whole.Length, page, Done);
        if (rest.Length > 0)
            loader.Write(at + (uint)head, rest.Span, Done);
        if (rescue != null)
            loader.Erase(at, at + (uint)head, page, Silent);
        // the vectors at its very start are written when all the rest is there
        loader.Write(at + 8, top.Span[8..], Done);
        loader.Write(at, top.Span[..8], Done);
        progress(1);
        loader.Leave(at);
    }
}
