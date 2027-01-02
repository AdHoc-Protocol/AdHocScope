// A pipe of bytes as the External of a generated connection: one thread reads the pipe into the receiver, one writes
// what the transmitter has into it. The same for a USB device, a serial port and TCP.

using System.Net.Sockets;
using org.unirail;

namespace AdHocScope;

/// <summary>Bytes both ways. Read blocks until something comes; an exception from it ends the connection.</summary>
public interface IBytePipe : IDisposable
{
    int Read(byte[] buffer);
    void Write(byte[] buffer, int count);
}

/// <summary>A pipe that carries messages: what was written since the last Flush is one of them.</summary>
public interface IMessagePipe : IBytePipe
{
    void Flush();
}

/// <summary>TCP without encryption: a virtual instrument.</summary>
public sealed class TcpPipe : IBytePipe
{
    readonly Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, ReceiveBufferSize = 1 << 20 };

    public TcpPipe(string host, int port)
    {
        try
        {
            socket.Connect(host, port);
        }
        catch (SocketException e)
        {
            socket.Dispose();
            throw new ScopeException($"cannot connect to {host}:{port}: {e.Message}",
                "is the instrument switched on, on this network and listening on that port? a virtual instrument: start it first");
        }
    }

    /// <summary>Whether a Read would not block, waited for that long.</summary>
    public bool Waits(int milliseconds) => socket.Poll(milliseconds * 1000, SelectMode.SelectRead);

    public int Read(byte[] buffer) => socket.Receive(buffer) is > 0 and var n ? n : throw new IOException("the connection closed");
    public void Write(byte[] buffer, int count)
    {
        for (var sent = 0; sent < count;)
            sent += socket.Send(buffer, sent, count - sent, SocketFlags.None);
    }
    public void Dispose() => socket.Dispose();
}

/// <summary>No bytes move: a connection that writes a data file or reads one.</summary>
public sealed class Offline : AdHoc.Connection.External
{
    public AdHoc.Connection.Internal Internal { get; set; } = null!;
    public int ReceiveTimeout { get; set; }
    public int TransmitTimeout { get; set; }
    public bool IsOpen => true;
    public void WakeTransmit() { }
    public void Close() => Abort();
    public void Abort() => throw new ScopeException("this is not a data file of the instrument");
}

public sealed class Link : AdHoc.Connection.External, IDisposable
{
    readonly Action<string> gone; // why the pipe ended; not called when this side closes it
    readonly AutoResetEvent wake = new(true);
    public readonly IBytePipe Pipe;
    Thread? reader, writer;
    volatile bool open, closing;
    int ended;

    /// <summary>The packs go plain, one after another: every line this runs over delivers what was sent, and one that
    /// lost something ends the session ( the next begins with the id of its link ).</summary>
    public Link(IBytePipe pipe, Action<string> gone)
    {
        Pipe = pipe;
        this.gone = gone;
    }

    public AdHoc.Connection.Internal Internal { get; set; } = null!;
    public int ReceiveTimeout { get; set; }
    public int TransmitTimeout { get; set; }
    public bool IsOpen => open;

    /// <summary>Starts moving the bytes; the connection is to be seated on this External before.</summary>
    public void Start()
    {
        open = true;
        Internal.OnExternalEvent(this, Network.TCP.ExternalConnection.Event.THIS_CONNECT);
        Internal.OnOpen();
        (reader = new Thread(Receive) { IsBackground = true, Name = "receive" }).Start();
        (writer = new Thread(Transmit) { IsBackground = true, Name = "transmit" }).Start();
    }

    public void WakeTransmit() => wake.Set();

    // the receiver calls these from inside itself on bytes that do not parse: the link ends, not from inside the
    // receiver that is still at those bytes
    public void Close() => Corrupted();
    public void Abort() => Corrupted();

    void Corrupted()
    {
        open = false;
        ThreadPool.QueueUserWorkItem(_ => End("corrupted bytes from the instrument"));
    }

    /// <summary>This side closes the pipe: what waits to be sent goes first.</summary>
    public void Dispose()
    {
        closing = true;
        wake.Set();
        writer?.Join(300);
        End(null);
    }

    void End(string? why)
    {
        if (Interlocked.Exchange(ref ended, 1) != 0)
            return;
        open = false;
        wake.Set();
        if (why != null)
            gone(why);
        Pipe.Dispose(); // a read or a write still waiting returns
        var self = Thread.CurrentThread;
        if (reader != self)
            reader?.Join(200);
        if (writer != self)
            writer?.Join(200);
        Internal.OnExternalEvent(this, Network.TCP.ExternalConnection.Event.THIS_CLOSE_GRACEFUL);
        Internal.OnClose();
    }

    void Receive()
    {
        var buffer = new byte[1 << 16];
        var into = Internal.BytesDst!;
        try
        {
            while (open)
            {
                var n = Pipe.Read(buffer);
                if (0 < n && open)
                    into.Write(buffer, 0, n);
            }
        }
        catch (Exception e)
        {
            if (!closing)
                End(e.Message);
        }
    }

    void Transmit()
    {
        var buffer = new byte[4096];
        var from = Internal.BytesSrc!;
        try
        {
            while (open)
            {
                wake.WaitOne(100);
                var last = closing;
                for (int n; open && 0 < (n = from.Read(buffer, 0, buffer.Length));)
                    Pipe.Write(buffer, n);
                (Pipe as IMessagePipe)?.Flush();
                if (last)
                    return;
            }
        }
        catch (Exception e)
        {
            if (!closing)
                End(e.Message);
        }
    }
}
