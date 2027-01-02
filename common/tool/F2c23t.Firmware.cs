// A new firmware for the 2C23T over its link, as the web page sends it ( viewer/core/drivers/f2c23t.ts ).

using System.Buffers.Binary;
using org.unirail;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C23T_;
using L = org.unirail.AdHocScope.FNIRSI2C23TLink;

namespace AdHocScope;

public sealed partial class F2c23t
{
    sealed class Image(FirmwareImage.Source source) : F.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => source;
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null; // the gateway reads it as it passes
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => true;
    }

    const int SmallestFirmware = 8192, LargestBefore40 = 0x38000;

    // UpdateStatus.Error in words
    static readonly string[] UpdateErrors =
    [
        "the firmware update failed", "the firmware image does not fit the instrument", "this is not a firmware of this board",
        "the flash of the instrument failed", "the firmware image did not arrive whole",
        "the battery is too low to install: charge the instrument", "the boot logo of the instrument could not be kept",
    ];

    /// <summary>Why the instrument is not to be given this image; null - it may. The images of the two hardware targets
    /// differ in where they begin: the reset handler stands right after the vectors.</summary>
    public string? RefuseFirmware(byte[] image)
    {
        var hw40 = Identity?.hw40;
        if (image.Length < SmallestFirmware || image.Length > (hw40 == false ? LargestBefore40 : F.MAX_FIRMWARE_BYTES) || !FirmwareImage.Cortex(image))
            return FirmwareImage.NotOurs;
        if (hw40 is not { } newer)
            return null;
        var at = BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(4)) - (newer ? 0x0800_7000u : 0x0800_8000u);
        return at < 0x1000 ? null : FirmwareImage.NotOurs;
    }

    /// <summary>A new firmware over the link: the instrument stores it beside the running one, checks it, installs it and
    /// restarts. It may still refuse to install a moment after it took the image: the battery, the boot logo.</summary>
    public void UpdateFirmware(byte[] image)
    {
        Connect();
        if (RefuseFirmware(image) is { } why)
            throw new ScopeException(why);
        var source = new FirmwareImage.Source(image);
        var (pack, crc) = (new Image(source), FirmwareImage.Crc32(image));
        var statuses = Count(F.UpdateStatus.__id_);
        bool Told() => heard.GetValueOrDefault(F.UpdateStatus.__id_) > statuses;
        string? Failed() => Told() && Update.state == F.UpdateStatus.State.Failed ?
            (int)Update.error is var e && e < UpdateErrors.Length ? UpdateErrors[e] : UpdateErrors[0] : null;
        lock (gate)
            (done, problem) = (null, null);
        Send(c => L.Actor0.Start.send(pack, crc, c));
        if (!Wait(() =>
            {
                source.Report();
                return problem != null || done?.Action == F.Done.Action.UpdateFirmware;
            }, 300_000))
            throw new ScopeException("the instrument does not answer", "look at its screen; see: up");
        if (problem is { } refused)
            throw refused == F.Problem.Code.UpdateFailed && Failed() is { } said ? new ScopeException(said) : Refused(refused);
        source.Report();
        try
        {
            Wait(() => problem != null || Failed() != null || Told() && Update.state == F.UpdateStatus.State.Applying, 3000);
        }
        catch (ScopeException) when (broken != null)
        {
            // the link is gone: it went to install, the image is in and checked
        }
        if (Failed() is { } later)
            throw new ScopeException(later, "the image was not installed; the running firmware stays");
        if (problem is { } also)
            Console.WriteLine("the instrument also said: " + Refused(also).Message);
        Leave(); // it restarts
    }

    bool FirmwareCommand(IReadOnlyList<string> words, IDictionary<string, string> values)
    {
        Connect(); // which hardware it is decides what image fits
        var hardware = Identity?.hw40 == true ? "4.0 or newer" : "before 4.0";
        return FirmwareImage.Command(words, values, new FirmwareUpdate($"2C23T ( hardware {hardware} )", RefuseFirmware,
            "the image goes over the link with its CRC; the instrument stores it beside the running one, checks it, installs it and restarts",
            [
                "a transfer that breaks off changes nothing; an install cut short leaves the drive of the bootloader: hold MENU, press power, copy the firmware file onto it",
                "a build that does not work is replaced the same way",
                "the instrument refuses to install with a low battery, or when it can not keep its boot logo",
                "other viewers and a running recording lose the instrument for the restart",
            ],
            UpdateFirmware, "the image is in and checked: the instrument installs it and restarts"));
    }
}
