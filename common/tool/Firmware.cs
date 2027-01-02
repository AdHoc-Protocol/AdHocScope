// A new firmware from a file: the word "firmware" of the instruments that take one over the link or over USB. The image
// is checked as the web page checks it before anything is sent ( viewer/core/link.ts, viewer/core/drivers/*.ts,
// viewer/core/firmware.ts ). Without confirm=yes nothing goes to the instrument: the command checks and tells.

using System.Buffers.Binary;

namespace AdHocScope;

/// <summary>What the word "firmware" of an instrument says and does.</summary>
internal sealed record FirmwareUpdate(
    string Instrument,
    Func<byte[], string?> Refuse, // why the instrument is not to be given the image; null - it may
    string Then,                  // what confirm=yes does
    string[] Risks,
    Action<byte[]> Send,          // returns when the image is taken; throws what went wrong
    string Done);

internal static class FirmwareImage
{
    public const string NotOurs = "This is not a firmware of this board";

    /// <summary>The image of a file. From a chat outside only a file of the folder of captures.</summary>
    public static byte[] Read(string path)
    {
        var file = new FileInfo(Scope.Local(path));
        if (!file.Exists)
            throw new ScopeException($"no file {path}", "the firmware image, a .bin");
        return file.Length <= 4 << 20 ? File.ReadAllBytes(file.FullName) :
            throw new ScopeException(NotOurs, $"{file.Length} bytes: no instrument here takes that much");
    }

    /// <summary>CRC-32 ( IEEE ), as the headers of a firmware image carry it.</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = crc >> 1 ^ (0xEDB88320u & (0u - (crc & 1)));
        }
        return ~crc;
    }

    /// <summary>A firmware of a Cortex-M begins with its stack, in RAM, and its reset handler, in flash, thumb.</summary>
    public static bool Cortex(ReadOnlySpan<byte> image)
    {
        if (image.Length < 8)
            return false;
        var (stack, reset) = (BinaryPrimitives.ReadUInt32LittleEndian(image), BinaryPrimitives.ReadUInt32LittleEndian(image[4..]));
        return stack >> 20 == 0x200 && reset >> 24 == 0x08 && (reset & 1) == 1;
    }

    internal const string Unbroken = "it writes into the instrument or restarts it: broken off half way would be worse";

    /// <summary>Whether confirm=yes stands among the settings of the words; it is taken out of them.</summary>
    public static bool Confirmed(IDictionary<string, string> values)
    {
        if (!values.Remove("confirm", out var word))
            return false;
        if (!word.Equals("yes", StringComparison.OrdinalIgnoreCase))
            throw new ScopeException($"bad value confirm={word}", "confirm=yes, or leave it out to only check");
        // what follows writes into the instrument or cuts its link: broken off half way it would be worse off
        _ = Busy.Keep(Unbroken);
        return true;
    }

    /// <summary>The gate of a command that writes into the instrument for good: true with confirm=yes. Without it what the
    /// command would do and what can go wrong is told, and the caller sends nothing. Settings left beside confirm= are
    /// refused.</summary>
    public static bool ForGood(IDictionary<string, string> values, string typed, string then, params string[] risks)
    {
        var yes = Confirmed(values);
        if (values.Count > 0)
            throw new ScopeException($"{typed}: unknown {string.Join(' ', values.Keys.Select(k => k + "="))}", $"see h {typed}");
        if (!yes)
            Tell(then, risks);
        return yes;
    }

    /// <summary>fw &lt;file&gt; [confirm=yes]: the settings left in `values` are refused.</summary>
    public static bool Command(IReadOnlyList<string> words, IDictionary<string, string> values, FirmwareUpdate update)
    {
        var yes = Confirmed(values);
        if (values.Count > 0 || words.Count != 1)
            throw new ScopeException("fw <file> [confirm=yes]", "the file is the firmware image of this instrument, a .bin");
        var image = Read(words[0]);
        if (update.Refuse(image) is { } why)
            throw new ScopeException(why, $"{words[0]}: {image.Length} bytes; nothing was sent");
        Console.WriteLine($"{words[0]}: {image.Length} bytes, crc32 {Crc32(image):X8} - passes the checks of an image for the {update.Instrument}");
        if (!yes)
        {
            Tell(update.Then, update.Risks);
            return true;
        }
        update.Send(image);
        Console.WriteLine(update.Done);
        return true;
    }

    /// <summary>What a run without confirm=yes says.</summary>
    public static void Tell(string then, IEnumerable<string> risks)
    {
        Console.WriteLine("with confirm=yes: " + then);
        Console.WriteLine("what can go wrong:");
        foreach (var risk in risks)
            Console.WriteLine("  " + risk);
        Console.WriteLine("nothing was sent; repeat with confirm=yes to do it");
    }

    /// <summary>The image as the stream the transmitter of the link reads: it tells what share was taken.</summary>
    public sealed class Source(byte[] image) : MemoryStream(image, false)
    {
        readonly int size = Math.Max(1, image.Length);
        long taken; // counted here: the stream is closed by the transmitter when it has it all
        int next = 10;

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = base.Read(buffer, offset, count);
            Interlocked.Add(ref taken, n);
            return n;
        }

        public override int ReadByte()
        {
            var b = base.ReadByte();
            if (b >= 0)
                Interlocked.Increment(ref taken);
            return b;
        }

        /// <summary>Prints the share taken when it passed another tenth. For the thread of the command.</summary>
        public void Report()
        {
            var percent = (int)(Interlocked.Read(ref taken) * 100 / size);
            if (percent < next)
                return;
            Console.WriteLine($"sent {percent}%");
            next = percent / 10 * 10 + 10;
        }
    }
}
