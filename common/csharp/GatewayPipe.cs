// A connection to the gateway of this computer: its WebSocket as a pipe of bytes.
//   /i - the instrument: the first byte of the stream is the id of its link ( ViewerPort ), behind it the
//                 connection of that link
//   /v    - the other viewers: the packs of the connection DataFile, not framed

using System.Net.NetworkInformation;
using System.Net.WebSockets;

namespace AdHocScope;

public sealed class GatewayPipe : IMessagePipe
{
    public const int Port = 8510;

    /// <summary>A way into a gateway that runs in this process, with no socket between.</summary>
    public interface IInside : IDisposable
    {
        /// <summary>The next piece of what the gateway gives; waits that long. null: none came, or it let go.</summary>
        byte[]? Next(int milliseconds);
        /// <summary>A message to the gateway.</summary>
        void Send(byte[] message);
    }

    /// <summary>Set by the gateway of this process: the way into it; null - that address is another's.</summary>
    public static Func<string, string, IInside?>? Inside;

    readonly IInside? inside;
    readonly ClientWebSocket socket = new();
    readonly MemoryStream out_ = new();
    byte[] ahead = []; // read and not yet taken
    readonly int piece; // 0: a message is what was written between two Flush

    /// <summary>gateway: "" or "auto" - this computer's; host:port.</summary>
    public GatewayPipe(string gateway, string path)
    {
        var at = gateway is "" or "auto" ? $"127.0.0.1:{Port}" : gateway;
        piece = path == "/i" ? 1 << 16 : 0;
        if ((inside = Inside?.Invoke(at, path)) != null) return;
        if (Nobody(at))
        {
            socket.Dispose();
            throw new ScopeException($"no gateway at {at}: nothing listens there", "start it: adhocscope gw");
        }
        try
        {
            if (!socket.ConnectAsync(new Uri($"ws://{at}{path}"), CancellationToken.None).Wait(3000))
                throw new ScopeException($"the gateway at {at} does not answer", "start it: adhocscope gw");
        }
        catch (AggregateException e)
        {
            socket.Dispose();
            throw new ScopeException($"no gateway at {at}: {e.GetBaseException().Message}", "start it: adhocscope gw");
        }
    }

    /// <summary>A port of this computer that no program listens on. Windows retries a refused connection for about 2 s,
    /// and every command without a gateway paid that; the list of listeners tells it at once. false also where it can not
    /// be told: another computer, a text that is no address.</summary>
    public static bool Nobody(string at)
    {
        try
        {
            var uri = new Uri($"ws://{at}");
            return uri.IsLoopback && !IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == uri.Port);
        }
        catch (Exception e) when (e is UriFormatException or NetworkInformationException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>The id of the link of the instrument: the first byte of the session. Waits for the instrument.</summary>
    public int Greeting(int milliseconds = 3000)
    {
        static ScopeException NoneThere() => new("the gateway has no instrument ( the instrument is not connected )",
            "switch it on and connect it to the computer of the gateway ( a network one: to its network ), then repeat; what the gateway prints says why it has none");
        if (inside != null)
        {
            var first = inside.Next(milliseconds) ?? throw NoneThere();
            ahead = first[1..];
            return first[0];
        }
        var buffer = new byte[1 << 16];
        using var late = new CancellationTokenSource(milliseconds);
        try
        {
            var got = socket.ReceiveAsync(buffer.AsMemory(), late.Token).AsTask().GetAwaiter().GetResult();
            if (got.MessageType == WebSocketMessageType.Close || got.Count == 0)
                throw NoneThere(); // while it has none, the gateway closes who waits each time it has looked for it
            ahead = buffer[1..got.Count];
            return buffer[0];
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException)
        {
            throw NoneThere();
        }
    }

    public int Read(byte[] buffer)
    {
        if (ahead.Length > 0)
        {
            var take = Math.Min(ahead.Length, buffer.Length);
            ahead.AsSpan(0, take).CopyTo(buffer);
            ahead = ahead[take..];
            return take;
        }
        if (inside != null)
        {
            var piece = NextInside();
            var take = Math.Min(piece.Length, buffer.Length);
            piece.AsSpan(0, take).CopyTo(buffer);
            ahead = piece[take..];
            return take;
        }
        try
        {
            var got = socket.ReceiveAsync(buffer.AsMemory(), CancellationToken.None).AsTask().GetAwaiter().GetResult();
            return got.MessageType == WebSocketMessageType.Close ? throw new IOException("the gateway closed the connection") : got.Count;
        }
        catch (WebSocketException e)
        {
            throw new IOException(e.Message);
        }
    }

    byte[] NextInside() => inside!.Next(Timeout.Infinite) ?? throw new IOException("the gateway closed the connection");

    /// <summary>The next message whole; blocks until it comes.</summary>
    public byte[] ReadMessage()
    {
        if (inside != null) return NextInside();
        var message = new MemoryStream();
        var chunk = new byte[1 << 16];
        try
        {
            while (true)
            {
                var got = socket.ReceiveAsync(chunk.AsMemory(), CancellationToken.None).AsTask().GetAwaiter().GetResult();
                if (got.MessageType == WebSocketMessageType.Close || message.Length + got.Count > 1 << 22)
                    throw new IOException("the gateway closed the connection");
                message.Write(chunk, 0, got.Count);
                if (got.EndOfMessage)
                    return message.ToArray();
            }
        }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException or OperationCanceledException)
        {
            throw new IOException(e.Message);
        }
    }

    // The bytes to the instrument are a stream: a long pack ( a firmware image ) goes in pieces, as the viewer sends it -
    // the gateway takes no message over 1 MB and writes each to the cable at once. To the viewers a message stays whole.
    public void Write(byte[] buffer, int count)
    {
        out_.Write(buffer, 0, count);
        if (piece > 0 && out_.Length >= piece) Flush();
    }

    public void Flush()
    {
        if (out_.Length == 0) return;
        if (inside != null)
        {
            inside.Send(out_.ToArray());
            out_.SetLength(0);
            return;
        }
        try
        {
            socket.SendAsync(out_.GetBuffer().AsMemory(0, (int)out_.Length), WebSocketMessageType.Binary, true, CancellationToken.None)
                  .AsTask().GetAwaiter().GetResult();
        }
        catch (WebSocketException e)
        {
            throw new IOException(e.Message);
        }
        out_.SetLength(0);
    }

    /// <summary>Says goodbye first, so that what was sent arrives before the gateway sees the socket gone.</summary>
    public void Dispose()
    {
        inside?.Dispose();
        try
        {
            if (socket.State == WebSocketState.Open)
                socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None).Wait(500);
        }
        catch (Exception e) when (e is WebSocketException or IOException or AggregateException or InvalidOperationException) { }
        socket.Dispose();
    }
}
