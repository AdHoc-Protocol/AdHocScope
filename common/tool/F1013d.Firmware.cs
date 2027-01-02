// A new firmware for the 1013D over its link, as the web page sends it ( viewer/core/drivers/f1013d.ts ).

using System.Buffers.Binary;
using org.unirail;
using D = org.unirail.AdHocScope.Viewer.FNIRSI1013D_;
using L = org.unirail.AdHocScope.FNIRSI1013DLink;

namespace AdHocScope;

public sealed partial class F1013d
{
    sealed class Image(FirmwareImage.Source source) : D.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => source;
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null; // the gateway reads it as it passes
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => true;
    }

    /// <summary>Why the instrument is not to be given this image; null - it may. What it would write to its card: the
    /// eGON header its boot ROM wants, whole sectors, the checksum of the header.</summary>
    public static string? RefuseFirmware(byte[] image)
    {
        if (image.Length < 1024 || image.Length > D.MAX_FIRMWARE_BYTES || (image.Length & 511) != 0 ||
            !image.AsSpan(4, 8).SequenceEqual("eGON.BT0"u8))
            return FirmwareImage.NotOurs;
        uint sum = 0; // of the words, with a constant in the place of the sum itself
        for (var i = 0; i < image.Length; i += 4)
            sum += i == 12 ? 0x5F0A6C39u : BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(i));
        return sum == BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(12)) ? null : FirmwareImage.NotOurs;
    }

    /// <summary>A new firmware over the link: the instrument writes it to its card and is restarted, then runs it.</summary>
    public void UpdateFirmware(byte[] image)
    {
        if (RefuseFirmware(image) is { } why)
            throw new ScopeException(why);
        var source = new FirmwareImage.Source(image);
        var (pack, crc) = (new Image(source), FirmwareImage.Crc32(image));
        Connect();
        int before, failed;
        lock (gate)
            (before, failed) = (heard.GetValueOrDefault(D.Done.__id_), problems);
        Send(c => L.Actor0.Start.send(pack, crc, c));
        if (!Wait(() =>
            {
                source.Report();
                return heard.GetValueOrDefault(D.Done.__id_) > before || problems > failed;
            }, 120_000))
            throw new ScopeException("UpdateFirmware: no answer from the instrument", "see: s; the running firmware was not changed by an image that did not arrive whole");
        if (problems > failed)
            throw Refused("UpdateFirmware", problem);
        if (done.action != D.Done.Action.UpdateFirmware)
            throw new ScopeException($"UpdateFirmware: the instrument answered {done.action}", "repeat in a moment");
        source.Report();
        Console.WriteLine("the image is on the card");
        Order(D.Done.Action.Restart, c => L.Actor0.Start.send_Restart(c), 10_000);
        Leave();
    }

    bool FirmwareCommand(IReadOnlyList<string> words, IDictionary<string, string> values) => FirmwareImage.Command(words, values,
        new FirmwareUpdate("1013D", RefuseFirmware,
            "the image goes over the link with its CRC; the instrument writes it to its card, then is restarted and runs it",
            [
                "a build that does not work, or a card error while writing, leaves an instrument that does not start: take the card out and write a known image on a computer",
                "do not switch the instrument off or pull the cable while it writes",
                "other viewers and a running recording lose the instrument for the restart",
            ],
            UpdateFirmware, "restarted: the instrument runs the new firmware"));
}
