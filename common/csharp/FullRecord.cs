// A data file holds a capture as the instrument sends it, at most 2M samples of a record memory, and a long capture the
// computer made without its trigger point. Beside such a file - name.adh - the whole record is kept as plain floats in
// name.smp, and that is what the commands read back: a 10M record is analysed whole, not its middle.

using System.Runtime.InteropServices;
using System.Text;

namespace AdHocScope;

static class FullRecord
{
    const uint Magic = 0x31534D53; // "SMS1"

    /// <summary>The samples a data file keeps of a capture the computer made, with its trigger point.</summary>
    const int Whole = 1 << 16;

    static string Beside(string adh) => Path.ChangeExtension(adh, ".smp");

    /// <summary>After name.adh was written: keeps the whole record beside it where the file can not, else drops an
    /// older one.</summary>
    public static void Keep(string adh, Capture c)
    {
        var path = Beside(adh);
        // the units of what math made are kept here too: the data file knows volts only
        if (!(c.Longer || c.Raw == null && c.Count > Whole || c.Channels.Exists(x => x.Unit != "V")))
        {
            File.Delete(path);
            return;
        }
        Write(path, c);
    }

    /// <summary>A record as plain floats, to read back by <see cref="Load"/>.</summary>
    internal static void Write(string path, Capture c)
    {
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        using var w = new BinaryWriter(file, Encoding.UTF8);
        w.Write(Magic);
        w.Write(c.Rate);
        w.Write(c.TriggerIndex);
        w.Write(c.Triggered);
        w.Write(c.Offset);
        w.Write(c.Pairs);
        w.Write(c.Mode);
        w.Write(c.Lost ?? -1);
        w.Write(c.Channels.Count);
        foreach (var channel in c.Channels)
        {
            w.Write(channel.Name);
            w.Write(channel.Low);
            w.Write(channel.High);
            w.Write(channel.Ranged);
            w.Write(channel.Volts.Length);
            w.Write(MemoryMarshal.AsBytes(channel.Volts.AsSpan()));
        }
        w.Write(c.LogicLines);
        w.Write(c.Logic?.Length ?? -1);
        if (c.Logic != null)
            w.Write(MemoryMarshal.AsBytes(c.Logic.AsSpan()));
        w.Write(c.Gaps.Count);
        foreach (var (from, count) in c.Gaps)
        {
            w.Write(from);
            w.Write(count);
        }
        foreach (var channel in c.Channels)
            w.Write(channel.Unit);
    }

    /// <summary>The whole record kept beside name.adh, when it is as new as that file; null: there is none.</summary>
    public static Capture? Read(string adh)
    {
        var path = Beside(adh);
        // written after the data file: an older one belongs to a capture that was written over since
        if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < File.GetLastWriteTimeUtc(adh).AddSeconds(-2))
            return null;
        return Load(path);
    }

    /// <summary>What <see cref="Write"/> wrote; null: not such a file.</summary>
    internal static Capture? Load(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        using var r = new BinaryReader(file, Encoding.UTF8);
        if (r.ReadUInt32() != Magic)
            return null;
        var c = new Capture { Rate = r.ReadDouble(), TriggerIndex = r.ReadInt32(), Triggered = r.ReadBoolean(), Offset = r.ReadDouble(), Pairs = r.ReadBoolean(), Mode = r.ReadString() };
        var lost = r.ReadInt64();
        c.Lost = lost < 0 ? null : lost;
        for (var k = r.ReadInt32(); k > 0; k--)
        {
            var name = r.ReadString();
            double low = r.ReadDouble(), high = r.ReadDouble();
            var ranged = r.ReadBoolean();
            var volts = new float[r.ReadInt32()];
            file.ReadExactly(MemoryMarshal.AsBytes(volts.AsSpan()));
            c.Channels.Add(new Channel(name, volts, low, high) { Ranged = ranged });
        }
        c.LogicLines = r.ReadInt32();
        if (r.ReadInt32() is var lines and >= 0)
        {
            c.Logic = new ushort[lines];
            file.ReadExactly(MemoryMarshal.AsBytes(c.Logic.AsSpan()));
        }
        for (var k = r.ReadInt32(); k > 0; k--)
            c.Gaps.Add((r.ReadInt32(), r.ReadInt32()));
        for (var k = 0; k < c.Channels.Count && file.Position < file.Length; k++)
            c.Channels[k] = c.Channels[k] with { Unit = r.ReadString() };
        return c;
    }
}
