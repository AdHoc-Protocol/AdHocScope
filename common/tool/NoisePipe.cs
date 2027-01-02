// The encrypted LAN link of the VDS3102 AdHoc firmware, the gateway's side ( firmware/adhoc/glue/secure.c is the
// instrument's ): Noise_KK_25519_ChaChaPoly_SHA256 of the AdHoc runtime ( NoiseNK.Of, pattern KK ) with the wire of
// its NoiseStream, as a pipe of bytes around the TCP pipe, so that the gateway above it sees the same bytes as ever.
//
//   -> [48][message 1]
//   <- [48][message 2], then records [length u16 LE][ciphertext][tag 16], the length the associated data
//   -> records; the first one, empty here, proves this side - until then the instrument gives no session

using System.Buffers.Binary;
using System.Text.Json;
using org.unirail;

namespace AdHocScope.Files;

/// <summary>What the gateway needs of the key file that `adhoc_client.py key new` wrote: its own secret key and the
/// public key of the instrument.</summary>
public sealed record NoiseKeys(byte[] Secret, byte[] Instrument)
{
    public static NoiseKeys Load(string path)
    {
        try
        {
            using var file = JsonDocument.Parse(File.ReadAllBytes(path));
            var root = file.RootElement;
            if (root.GetProperty("format").GetString() != "vds3102-noise-kk-1")
                throw new ScopeException($"{path} is not a key file of the VDS3102", "make one: adhoc_client.py key new FILE (over USB)");
            byte[] Key(string name) => Convert.FromHexString(root.GetProperty(name).GetString()!) is { Length: 32 } key
                ? key
                : throw new ScopeException($"{path}: {name} is not a key of 32 bytes");
            return new(Key("client_secret"), Key("device_public"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ScopeException($"cannot read the key file {path}: {(e is FileNotFoundException or DirectoryNotFoundException ? "there is none" : e.Message)}",
                "ks confirm=yes makes keys; key= names another file");
        }
    }
}

/// <summary>Read and Write may run on two threads at once, each direction has its own key and count; two writers may not.</summary>
public sealed class NoisePipe : IBytePipe
{
    const int Message = 48;             // each handshake message: an ephemeral key and a tag
    const int RecordMost = 16 * 1024;   // plaintext of one record
    const int Tag = 16;
    const int Answer = 5000;            // ms for the instrument's part of the handshake

    readonly IBytePipe pipe;
    readonly ChaCha20.Aead send, receive;
    ulong sent, received;

    readonly byte[] inbox = new byte[1 << 16];          // from the pipe, not looked at yet
    int inboxAt, inboxEnd;
    readonly byte[] record = new byte[2 + RecordMost + Tag];
    int plainAt, plainEnd;                              // the opened part of `record` not handed out yet
    readonly byte[] outbox = new byte[2 + RecordMost + Tag];

    /// <summary>Takes over <paramref name="pipe"/>, just connected: it is closed if the instrument does not answer as
    /// the holder of the key in <paramref name="keys"/>. Never falls back to the clear.</summary>
    public NoisePipe(IBytePipe pipe, NoiseKeys keys)
    {
        this.pipe = pipe;
        try
        {
            var handshake = NoiseNK.Of(NoiseNK.PATTERN_KK, true, "AdHoc stream 1"u8, keys.Secret, keys.Instrument);
            var message = new byte[1 + Message];
            message[0] = Message;
            if (handshake.WriteMessage(message.AsSpan(1), default) != Message)
                throw new ScopeException("the key of the instrument in the key file is not a usable key");
            pipe.Write(message, message.Length);

            var answer = new byte[1 + Message];
            try
            {
                Fill(answer.AsSpan(0, 1), Answer);
                if (answer[0] != Message)
                    throw new ScopeException("the instrument answers in the clear: its link is not encrypted", "see adhoc_client.py key status (USB), or drop key=");
                Fill(answer.AsSpan(1), Answer);
            }
            catch (IOException e)
            {
                throw new ScopeException($"the instrument did not take the key: {e.Message}", "key= must be the file of the last adhoc_client.py key new");
            }
            if (handshake.ReadMessage(answer.AsSpan(1), default) != 0)
                throw new ScopeException("the answer is not of the instrument this key file was made for");
            handshake.Split(out send, out receive);
            handshake.Wipe();
            Seal(default);      // the empty record that proves this side
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
    }

    /// <summary>Exactly that many bytes from the pipe.</summary>
    void Fill(Span<byte> into, int milliseconds = -1)
    {
        while (into.Length > 0)
        {
            if (inboxAt == inboxEnd)
            {
                if (milliseconds >= 0 && pipe is TcpPipe tcp && !tcp.Waits(milliseconds))
                    throw new IOException("no answer to the handshake");
                inboxEnd = pipe.Read(inbox);
                inboxAt = 0;
                continue;
            }
            var n = Math.Min(into.Length, inboxEnd - inboxAt);
            inbox.AsSpan(inboxAt, n).CopyTo(into);
            inboxAt += n;
            into = into[n..];
        }
    }

    public int Read(byte[] buffer)
    {
        while (plainAt == plainEnd)
        {
            Fill(record.AsSpan(0, 2));
            int length = BinaryPrimitives.ReadUInt16LittleEndian(record);
            if (length > RecordMost)
                throw new IOException("the encrypted stream is broken: a record too long");
            Fill(record.AsSpan(2, length + Tag));
            if (!receive.Open(received++, record.AsSpan(0, 2), record.AsSpan(2, length), record.AsSpan(2 + length, Tag)))
                throw new IOException("the encrypted stream is broken: a record does not open");
            (plainAt, plainEnd) = (2, 2 + length);
        }
        var n = Math.Min(buffer.Length, plainEnd - plainAt);
        record.AsSpan(plainAt, n).CopyTo(buffer);
        plainAt += n;
        return n;
    }

    public void Write(byte[] buffer, int count)
    {
        for (var at = 0; at < count; at += RecordMost)
            Seal(buffer.AsSpan(at, Math.Min(RecordMost, count - at)));
    }

    void Seal(ReadOnlySpan<byte> plain)
    {
        var length = plain.Length;
        BinaryPrimitives.WriteUInt16LittleEndian(outbox, (ushort)length);
        plain.CopyTo(outbox.AsSpan(2));
        send.Seal(sent++, outbox.AsSpan(0, 2), outbox.AsSpan(2, length), outbox.AsSpan(2 + length, Tag));
        pipe.Write(outbox, 2 + length + Tag);
    }

    public void Dispose() => pipe.Dispose();
}
