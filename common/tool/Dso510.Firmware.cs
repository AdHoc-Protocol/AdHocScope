// A new firmware for the DSO-510 over its link, as the web page sends it ( viewer/core/drivers/dso510.ts ).

using org.unirail;
using D = org.unirail.AdHocScope.Viewer.DSO510_;
using L = org.unirail.AdHocScope.DSO510Link;

namespace AdHocScope;

public sealed partial class Dso510
{
    sealed class Image(FirmwareImage.Source source) : D.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => source;
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null; // the gateway reads it as it passes
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => true;
    }

    /// <summary>Why the instrument is not to be given this image; null - it may.</summary>
    public static string? RefuseFirmware(byte[] image) =>
        image.Length > D.MAX_FIRMWARE_BYTES || !FirmwareImage.Cortex(image) ? FirmwareImage.NotOurs : null;

    /// <summary>A new firmware over the link: the instrument checks its CRC, stores it, installs it and restarts.</summary>
    public void UpdateFirmware(byte[] image)
    {
        if (RefuseFirmware(image) is { } why)
            throw new ScopeException(why);
        var source = new FirmwareImage.Source(image);
        var (pack, crc) = (new Image(source), FirmwareImage.Crc32(image));
        Answered(c => L.Actor0.Start.send(pack, crc, c), () =>
        {
            source.Report();
            return done?.Action == D.Done.Action.UpdateFirmware;
        }, 120_000);
        source.Report();
        Leave(); // it restarts
        left = true;
    }

    bool FirmwareCommand(IReadOnlyList<string> words, IDictionary<string, string> values) => FirmwareImage.Command(words, values,
        new FirmwareUpdate(Board.Instrument, RefuseFirmware,
            "the image goes over the link with its CRC; the instrument stores it, checks it, installs it and restarts",
            [
                "a build that does not work leaves the instrument without its firmware: the factory bootloader stays, write another firmware over the update drive of the instrument",
                "do not switch the instrument off or pull the cable while it installs",
                "the instrument takes it over the USB cable only, not from the network",
                "other viewers and a running recording lose the instrument for the restart",
            ],
            UpdateFirmware, "installing: the instrument restarts"));
}
