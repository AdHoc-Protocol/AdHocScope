// A new firmware, or a new viewer page for the instrument to serve itself, over the link: "fw <file>". The checks and
// the order are those of the page ( viewer/core/drivers/vds3102.ts ) and of the instrument: it collects the image in
// memory, checks it whole and only then writes it over the old one; the boot loader is never written. Every UpdateData
// is answered with Done, and a few at most are on the way: the receive path of the instrument can not hold the sender
// back.

using System.Buffers.Binary;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using L = org.unirail.AdHocScope.VDS3102Link;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.VDS3102;

namespace AdHocScope;

public sealed partial class Vds3102
{
    const int Piece = 4096, Unanswered = 4;
    // a firmware starts with its reset vector, "b 0x1b4", and holds the factory part of the image at least
    const uint FirmwareFirst = 0xEA00006B;
    const int FirmwareLeast = 0x472C8, FirmwareMost = 0x180000 - 2;
    // a viewer page as tools/web_page.py packs it: a header of 32 bytes, then the page as gzip
    const uint PageMagic = 0x47504557;
    const int PageHeader = 32, PageRoom = 0x130000;

    /// <summary>What the image is, checked as the instrument will check it; null: it takes neither.</summary>
    static string? ImageKind(byte[] image)
    {
        if (image.Length < PageHeader)
            return null;
        uint At(int at) => BinaryPrimitives.ReadUInt32LittleEndian(image.AsSpan(at));
        if (At(0) == FirmwareFirst)
            return image.Length is >= FirmwareLeast and <= FirmwareMost ? "firmware" : null;
        if (At(0) != PageMagic || image.Length > PageRoom)
            return null;
        var length = At(8);
        return BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(4)) == PageHeader && BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(6)) == 1 &&
               length > 0 && length <= image.Length - PageHeader && At(28) == FirmwareImage.Crc32(image.AsSpan(0, 28)) &&
               At(12) == FirmwareImage.Crc32(image.AsSpan(PageHeader, (int)length))
            ? "page" : null;
    }

    /// <summary>Writes a firmware ( then restarts the instrument into it ) or the viewer page it serves. progress: the
    /// percent taken. Over the LAN only with encryption keys made over USB.</summary>
    public void UpdateInstrument(byte[] image, Action<string>? progress = null)
    {
        var kind = ImageKind(image) ?? throw new ScopeException("this is neither a firmware nor a viewer page of this instrument", "see h fw");
        Connect();
        int before, told;
        lock (gate)
            (before, told) = (done.GetValueOrDefault(D.UpdateData.__id_), problems.Count);
        int Answered()
        {
            lock (gate)
                return done.GetValueOrDefault(D.UpdateData.__id_) - before;
        }
        // waits until there() or a refusal of any of the three
        void Until(Func<bool> there)
        {
            var refused = "";
            if (!Wait(() => there() || (refused = string.Join("; ", problems.Skip(told)
                    .Where(p => p.Request == D.UpdateBegin.__id_ || p.Request == D.UpdateData.__id_ || p.Request == D.UpdateWrite.__id_)
                    .Select(p => p.Why).Distinct())).Length > 0, 10_000))
                throw new ScopeException("the instrument does not answer: nothing is written", Again);
            if (refused.Length > 0)
                throw new ScopeException(refused, "nothing is written; over the LAN an update needs encryption keys made over USB ( ks over USB )");
        }

        var target = kind == "page" ? D.FlashTarget.ViewerPage : D.FlashTarget.Firmware;
        var begin = new D.UpdateBegin { target = target, length = (uint)image.Length, crc32 = FirmwareImage.Crc32(image) };
        Send(c => L.Actor0.Start.send(begin, c));
        var (sent, shown) = (0, 0);
        using var whole = Busy.Keep("broken off half way an update would have to start over");
        using var sending_ = Busy.Step("sending the image");
        for (var at = 0; at < image.Length; at += Piece)
        {
            Until(() => sent - (done.GetValueOrDefault(D.UpdateData.__id_) - before) < Unanswered);
            var piece = new D.UpdateData { offset = (uint)at };
            piece.data([.. image.AsSpan(at, Math.Min(Piece, image.Length - at))]);
            Send(c => L.Actor0.Start.send(piece, c));
            sent++;
            var percent = (int)Math.Min(100L, Answered() * (long)Piece * 100 / image.Length);
            Busy.Done(percent / 100.0);
            if (percent >= shown + 10)
                progress?.Invoke($"{(shown = percent / 10 * 10)}% sent");
        }
        Until(() => done.GetValueOrDefault(D.UpdateData.__id_) - before >= sent);
        progress?.Invoke("writing the flash: keep the power on");
        using var writing = Busy.Step("writing the flash: keep the power on");
        Do(D.UpdateWrite.__id_, c => L.Actor0.Start.send_VDS3102_UpdateWrite(c), 60_000);
        if (kind == "firmware")
            Restart();
    }

    bool UpdateWords(IReadOnlyList<string> words, IDictionary<string, string> values) =>
        FirmwareImage.Command(words, values, new FirmwareUpdate(
            Constants.INSTRUMENT,
            image => ImageKind(image) == null ? "this is neither a firmware nor a viewer page of this instrument" : null,
            "the image goes into the memory of the instrument, is checked whole and only then written over the old one and " +
            "read back; after a firmware the instrument restarts. The boot loader is never written",
            [
                "power off while the flash is written: a damaged firmware is written again over USB ( the flasher of the firmware )",
                "a firmware that does not start: the same",
                "over the LAN only with encryption keys made over USB",
            ],
            image => UpdateInstrument(image, Console.WriteLine),
            "written; after a firmware the instrument restarts"));
}
