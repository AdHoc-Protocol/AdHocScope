// A new firmware for the 2C53T over its link, as the web page sends it ( viewer/core/drivers/f2c53t.ts ): into a slot
// of its flash, then installed from there.

using org.unirail;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C53T_;
using L = org.unirail.AdHocScope.FNIRSI2C53TLink;

namespace AdHocScope;

public sealed partial class F2c53t
{
    sealed class Image(FirmwareImage.Source source) : F.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => source;
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null; // the gateway reads it as it passes
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => true;
    }

    const int SmallestFirmware = 8192;

    /// <summary>Why the instrument is not to be given this image; null - it may.</summary>
    public static string? RefuseFirmware(byte[] image) =>
        image.Length < SmallestFirmware || image.Length > F.MAX_FIRMWARE_BYTES || (image.Length & 1) != 0 || !FirmwareImage.Cortex(image) ?
            FirmwareImage.NotOurs : null;

    /// <summary>An empty slot keeps what the other one holds; with none empty, the one the loader takes by itself.</summary>
    F.Slot UpdateSlot => Slots is { } s && s.size_b != 0 && s.size_a == 0 ? F.Slot.A : F.Slot.B;

    /// <summary>An action of the update: Done, or a Problem. A setting the hardware did not take answers nothing here.</summary>
    void Updating(F.Done.Action action, Func<L.Connection, bool> send, double milliseconds, Action poll)
    {
        int ended, seen;
        lock (gate)
            (ended, seen) = (done.Count, problems.Count);
        F.Problem.Code? Refusal() => problems.Skip(seen).Where(p => p != F.Problem.Code.Rejected).Cast<F.Problem.Code?>().FirstOrDefault();
        Send(send);
        if (!Wait(() =>
            {
                poll();
                return Refusal() != null || done.IndexOf(action, ended) >= 0;
            }, milliseconds))
            throw new ScopeException($"the instrument does not answer {action}", "see: s");
        lock (gate)
            if (Refusal() is { } refused)
                throw new ScopeException($"{action}: " + refused switch
                {
                    F.Problem.Code.BadImage => "the firmware image is damaged or not for this instrument",
                    F.Problem.Code.NoImage => "the slot holds no checked image",
                    _ => Why(refused),
                }, "see: s");
    }

    /// <summary>A new firmware over the link: into a slot of the flash, checked there, then installed and restarted.</summary>
    public void UpdateFirmware(byte[] image)
    {
        if (RefuseFirmware(image) is { } why)
            throw new ScopeException(why);
        Connect();
        Wait(() => Slots != null, 500);
        var slot = UpdateSlot;
        var source = new FirmwareImage.Source(image);
        var (pack, crc) = (new Image(source), FirmwareImage.Crc32(image));
        Updating(F.Done.Action.UpdateFirmware, c => L.Actor0.Start.send(pack, crc, (byte)slot, c), 300_000, source.Report);
        source.Report();
        Console.WriteLine($"the image is in slot {slot} and checked");
        var install = new F.InstallFirmware(slot);
        Updating(F.Done.Action.InstallFirmware, c => L.Actor0.Start.send(install, c), 30_000, () => { });
        Leave(); // it restarts
    }

    bool FirmwareCommand(IReadOnlyList<string> words, IDictionary<string, string> values)
    {
        Connect();
        Wait(() => Slots != null, 500);
        return FirmwareImage.Command(words, values, new FirmwareUpdate("2C53T", RefuseFirmware,
            $"the image goes over the link with its CRC into slot {UpdateSlot} of the flash ( the running firmware is not touched ), then the instrument installs it from there and restarts",
            [
                "the instrument checks only the size and the start of an image: be sure the file is built for the 2C53T",
                "a build that does not start: leave USB connected, hold MENU and press the reset button in the pinhole, hold MENU some seconds more - the upgrade mode of the factory bootloader comes back",
                $"what slot {UpdateSlot} holds now is replaced",
                "other viewers and a running recording lose the instrument for the restart",
            ],
            UpdateFirmware, "installing: the instrument restarts"));
    }
}
