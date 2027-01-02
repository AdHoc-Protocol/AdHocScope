// The packs of a link as they pass the gateway. The packs go plain, one after another, so their ends are known only to
// one who reads them: a generated receiver parses the bytes, and its tap of the wire ( AdHoc.cs, Receiver.wireTap )
// tells where each pack ends and which it is. Nothing is serialized anew, the gateway forwards the bytes themselves.
//
// To the viewers the receiver is that of the instrument's link. To the instrument it is that of the link's mirror, the
// Requests of the description: the same packs, received as the instrument receives them.

using System.Collections.Frozen;
using org.unirail;

namespace AdHocScope.Files;

using V = org.unirail.AdHocScope.Viewer;

/// <summary>What the gateway knows of one instrument's link.</summary>
internal sealed class Kind
{
    public required Func<AdHoc.Connection.Internal> Answers, Requests;

    /// <summary>The packs of the instrument that a newer one makes worthless: a viewer that does not keep up loses
    /// these, and nothing else.</summary>
    public required FrozenSet<int> Live;

    /// <summary>The packs that are a whole screen: the last ones are kept for a viewer that comes while none arrive.</summary>
    public required FrozenSet<int> Pictures;

    /// <summary>The packs of a viewer that only a viewer of this computer, or of the page's key, may send: they write a
    /// firmware or the web page into the instrument, restart it into its boot loader, make or forget the keys of its
    /// network port.</summary>
    public required FrozenSet<int> CableOnly;

    /// <summary>By the byte an instrument begins its session with; null: a link this program does not know.</summary>
    public static Kind? Of(int link) => all.Value.GetValueOrDefault(link);

    static readonly Lazy<FrozenDictionary<int, Kind>> all = new(() =>
    {
        static FrozenSet<int> Ids(params int[] ids) => ids.ToFrozenSet();
        var none = Ids();
        Kind[] kinds =
        [
            new()
            {
                Answers = () => new org.unirail.AdHocScope.STM32F103Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.STM32F103Requests.Connection(),
                Live = Ids(V.STM32F103_.Frame.__id_, V.STM32F103_.Samples.__id_, V.STM32F103_.Logic.__id_),
                Pictures = Ids(V.STM32F103_.Frame.__id_),
                CableOnly = none,
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.STM32G431Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.STM32G431Requests.Connection(),
                Live = Ids(V.STM32G474_.Frame.__id_, V.STM32G474_.Samples.__id_, V.STM32G474_.Logic.__id_),
                Pictures = Ids(V.STM32G474_.Frame.__id_),
                CableOnly = Ids(V.STM32G474_.Bootloader.__id_),
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.STM32G474Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.STM32G474Requests.Connection(),
                Live = Ids(V.STM32G474_.Frame.__id_, V.STM32G474_.Samples.__id_, V.STM32G474_.Logic.__id_),
                Pictures = Ids(V.STM32G474_.Frame.__id_),
                CableOnly = Ids(V.STM32G474_.Bootloader.__id_),
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.ZT703SLink.Connection(),
                Requests = () => new org.unirail.AdHocScope.ZT703SRequests.Connection(),
                Live = Ids(V.ZT703S_.Capture.__id_, V.ZT703S_.Samples.__id_),
                Pictures = Ids(V.ZT703S_.Capture.__id_),
                CableOnly = none,
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.DSO5012HLink.Connection(),
                Requests = () => new org.unirail.AdHocScope.DSO5012HRequests.Connection(),
                Live = Ids(V.DSO5012H_.Frame.__id_, V.DSO5012H_.Samples.__id_),
                Pictures = Ids(V.DSO5012H_.Frame.__id_),
                CableOnly = none,
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.DSO510Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.DSO510Requests.Connection(),
                Live = Ids(V.DSO510_.Frame.__id_, V.DSO510_.Samples.__id_),
                Pictures = Ids(V.DSO510_.Frame.__id_),
                CableOnly = Ids(V.DSO510_.UpdateFirmware.__id_, V.DSO510_.UpdatePage.__id_, V.DSO510_.Pair.__id_, V.DSO510_.Unpair.__id_),
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.DSOTC3Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.DSOTC3Requests.Connection(),
                Live = Ids(V.DSOTC3_.Frame.__id_, V.DSOTC3_.Roll.__id_),
                Pictures = Ids(V.DSOTC3_.Frame.__id_),
                CableOnly = none,
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.DSO150Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.DSO150Requests.Connection(),
                Live = Ids(V.DSO150_.Frame.__id_, V.DSO150_.Samples.__id_),
                Pictures = Ids(V.DSO150_.Frame.__id_),
                CableOnly = none,
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.FNIRSI1013DLink.Connection(),
                Requests = () => new org.unirail.AdHocScope.FNIRSI1013DRequests.Connection(),
                Live = Ids(V.FNIRSI1013D_.Frame.__id_, V.FNIRSI1013D_.StreamData.__id_),
                Pictures = Ids(V.FNIRSI1013D_.Frame.__id_),
                CableOnly = Ids(V.FNIRSI1013D_.UpdateFirmware.__id_),
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.FNIRSI2C23TLink.Connection(),
                Requests = () => new org.unirail.AdHocScope.FNIRSI2C23TRequests.Connection(),
                Live = Ids(V.FNIRSI2C23T_.Frame.__id_, V.FNIRSI2C23T_.Roll.__id_),
                Pictures = Ids(V.FNIRSI2C23T_.Frame.__id_),
                CableOnly = Ids(V.FNIRSI2C23T_.UpdateFirmware.__id_),
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.FNIRSI2C53TLink.Connection(),
                Requests = () => new org.unirail.AdHocScope.FNIRSI2C53TRequests.Connection(),
                Live = Ids(V.FNIRSI2C53T_.Frame.__id_),
                Pictures = Ids(V.FNIRSI2C53T_.Frame.__id_),
                CableOnly = Ids(V.FNIRSI2C53T_.UpdateFirmware.__id_, V.FNIRSI2C53T_.InstallFirmware.__id_),
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.Hantek2xx2Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.Hantek2xx2Requests.Connection(),
                Live = Ids(V.Hantek2xx2_.Frame.__id_),
                Pictures = Ids(V.Hantek2xx2_.Frame.__id_),
                CableOnly = none,
            },
            new()
            {
                Answers = () => new org.unirail.AdHocScope.VDS3102Link.Connection(),
                Requests = () => new org.unirail.AdHocScope.VDS3102Requests.Connection(),
                Live = Ids(V.Capture.__id_),
                Pictures = Ids(V.Capture.__id_),
                // GatewayAt is the gateway's own: it tells the instrument where this computer is
                CableOnly = Ids(V.VDS3102_.UpdateBegin.__id_, V.VDS3102_.UpdateData.__id_, V.VDS3102_.UpdateWrite.__id_,
                                V.VDS3102_.PairKeys.__id_, V.VDS3102_.PairCommit.__id_, V.VDS3102_.ClearKeys.__id_, V.VDS3102_.GatewayAt.__id_),
            },
        ];
        // the id of a link is what its connection says it is
        return kinds.ToFrozenDictionary(k => (int)Convert.ToInt32((object)((dynamic)k.Answers()).id));
    });
}

/// <summary>One direction of one link: parses what passes and tells where its packs end.</summary>
internal sealed class Tap : AdHoc.Connection.Receiver.BytesTap, AdHoc.Connection.Receiver.EventsHandler, AdHoc.Connection.External
{
    /// <summary>A part of the piece read last that is of one pack: Head - the pack begins with it, Tail - ends.</summary>
    public readonly record struct Part(int Start, int Length, int Id, bool Head, bool Tail);

    /// <summary>The piece read last, pack by pack, in order; together they are the whole piece.</summary>
    public readonly List<Part> Parts = [];

    /// <summary>A pack was begun and not ended: what comes next goes on with it.</summary>
    public bool Open { get; private set; }

    readonly AdHoc.Connection.Receiver receiver;

    public Tap(AdHoc.Connection.Internal connection)
    {
        CommonFile.Quiet(); // bytes that do not parse are told in the words of this program
        receiver = (AdHoc.Connection.Receiver)connection.BytesDst!;
        receiver.exchange(this);
        receiver.wireTap = this;
        // the generated code hands a Pulse_ to the External of its connection, and throws without one
        ((dynamic)connection).External((AdHoc.Connection.External)this);
    }

    /// <summary>A whole pack was read.</summary>
    public Action<AdHoc.Connection.Receiver.BytesDst>? Got;

    /// <summary>The number of the pack that <see cref="Got"/> tells of, when the pack is one ( a value pack ).</summary>
    public ulong Value => receiver.u8;

    /// <summary>A Pulse_ has come.</summary>
    public Action? Pulsed;

    /// <summary>Reads the piece from there on into <see cref="Parts"/>.</summary>
    /// <exception cref="IOException">the bytes are not the packs of the link: nothing more can be read.</exception>
    public void Read(byte[] piece, int from)
    {
        Parts.Clear();
        if (from < piece.Length && receiver.Write(piece, from, piece.Length - from) < 0)
            throw new IOException("the stream does not parse: the firmware and this program are to agree on the protocol");
    }

    public void pass(AdHoc.Connection.Receiver r, int offset, int count)
    {
        Parts.Add(new(offset, count, r.wireId, !Open, false));
        Open = true;
    }

    public void last(AdHoc.Connection.Receiver r, int offset, int count)
    {
        Parts.Add(new(offset, count, r.wireId, !Open, true));
        Open = false;
    }

    public void fail(AdHoc.Connection.Receiver r) => Open = false;

    public void OnReceived(AdHoc.Connection.Receiver src, AdHoc.Connection.Receiver.BytesDst dst) => Got?.Invoke(dst);

    public void HeardPulse() => Pulsed?.Invoke();

    // nothing is sent and no time is kept here; bytes that do not parse are told by Read
    public AdHoc.Connection.Internal Internal { get; set; } = null!;
    public int ReceiveTimeout { get; set; }
    public int TransmitTimeout { get; set; }
    public bool IsOpen => true;
    public void WakeTransmit() { }
    public void Close() { }
    public void Abort() { }
}

/// <summary>The packs of one viewer on their way to the instrument. Only whole ones go on, so that those of several
/// viewers never mix within one.</summary>
internal sealed class Requests(int link, Kind kind)
{
    const int Longest = 16 << 20; // of a pack that waits to be whole

    public readonly int Link = link;
    readonly Tap tap = new(kind.Requests());
    readonly MemoryStream held = new(); // the beginning of a pack, until its end comes

    /// <summary>Takes a message of the viewer and gives what of it, with what was held, is whole packs; null: nothing
    /// yet.</summary>
    /// <exception cref="IOException">not packs of the link, or one that the viewer may not send ( <paramref name="limited"/> ):
    /// nothing of the message goes on, and this is done with.</exception>
    public byte[]? Take(byte[] message, bool limited)
    {
        tap.Read(message, 0);
        var end = 0; // behind the last whole pack of the message
        foreach (var part in tap.Parts)
        {
            if (limited && kind.CableOnly.Contains(part.Id))
                throw new IOException("a new firmware or other keys are not taken from the network");
            if (part.Tail) end = part.Start + part.Length;
        }

        byte[]? whole = null;
        if (end > 0)
        {
            if (held.Length == 0 && end == message.Length) return message;
            held.Write(message, 0, end);
            whole = held.ToArray();
            held.SetLength(0);
        }

        held.Write(message, end, message.Length - end);
        if (held.Length > Longest)
            throw new IOException("a pack that does not end");
        return whole;
    }
}

/// <summary>Where a pack the gateway reads keeps its bytes: nowhere, the gateway keeps none. A driver of this process sets
/// its own afterwards.</summary>
internal static class Dropped
{
    sealed class Drive : V.CaptureData
    {
        protected override Stream data_(AdHoc.Connection.Receiver scope) => Stream.Null;
    }

    sealed class CardBytes : V.FNIRSI1013D_.FileData
    {
        protected override Stream data_(AdHoc.Connection.Receiver scope) => Stream.Null;
    }

    sealed class ScreenBytes : V.FNIRSI1013D_.Screen
    {
        protected override Stream pixels_(AdHoc.Connection.Receiver scope) => Stream.Null;
    }

    sealed class ReportBytes : V.FNIRSI1013D_.Report
    {
        protected override Stream text_(AdHoc.Connection.Receiver scope) => Stream.Null;
    }

    sealed class Firmware510 : V.DSO510_.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null;
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => Stream.Null;
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => false;
    }

    sealed class Page510 : V.DSO510_.UpdatePage
    {
        protected override Stream page_(AdHoc.Connection.Receiver scope) => Stream.Null;
        protected override Stream page_(AdHoc.Connection.Transmitter scope) => Stream.Null;
        protected override bool _page_hasValue(AdHoc.Connection.Transmitter scope) => false;
    }

    sealed class Firmware1013d : V.FNIRSI1013D_.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null;
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => Stream.Null;
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => false;
    }

    sealed class Firmware2c23t : V.FNIRSI2C23T_.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null;
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => Stream.Null;
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => false;
    }

    sealed class Firmware2c53t : V.FNIRSI2C53T_.UpdateFirmware
    {
        protected override Stream image_(AdHoc.Connection.Receiver scope) => Stream.Null;
        protected override Stream image_(AdHoc.Connection.Transmitter scope) => Stream.Null;
        protected override bool _image_hasValue(AdHoc.Connection.Transmitter scope) => false;
    }

    public static void Producers()
    {
        var make = org.unirail.AdHocScope._Allocator.DEFAULT;
        make.new_CaptureData = _ => new Drive();
        make.new_FNIRSI1013D_FileData = _ => new CardBytes();
        make.new_FNIRSI1013D_Screen = _ => new ScreenBytes();
        make.new_FNIRSI1013D_Report = _ => new ReportBytes();
        make.new_DSO510_UpdateFirmware = _ => new Firmware510();
        make.new_DSO510_UpdatePage = _ => new Page510();
        make.new_FNIRSI1013D_UpdateFirmware = _ => new Firmware1013d();
        make.new_FNIRSI2C23T_UpdateFirmware = _ => new Firmware2c23t();
        make.new_FNIRSI2C53T_UpdateFirmware = _ => new Firmware2c53t();
    }
}
