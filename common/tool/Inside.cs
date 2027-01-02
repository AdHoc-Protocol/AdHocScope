// A client of the gateway that runs in its process: the recorder, the AI of the console, a command of MCP. It has the
// bytes the gateway has, with no socket between, and none of them is left out for it.

using System.Collections.Concurrent;

namespace AdHocScope.Files;

internal sealed class Inner : Client, GatewayPipe.IInside
{
    const long Most = 256 << 20; // of bytes that may wait: it has stopped reading
    readonly BlockingCollection<byte[]> arrives = [];
    long waiting;
    int gone;

    public override bool Behind => false;

    public override bool Post(byte[] bytes)
    {
        if (bytes.Length == 0) return !arrives.IsAddingCompleted;
        if (Interlocked.Add(ref waiting, bytes.Length) > Most) return false;
        try
        {
            arrives.Add(bytes);
            return true;
        }
        catch (InvalidOperationException) // closed meanwhile
        {
            return false;
        }
    }

    public byte[]? Next(int milliseconds)
    {
        if (!arrives.TryTake(out var piece, milliseconds)) return null;
        Interlocked.Add(ref waiting, -piece.Length);
        return piece;
    }

    public void Send(byte[] message)
    {
        if (arrives.IsAddingCompleted) throw new IOException("the gateway closed the connection");
        Take?.Invoke(message);
    }

    public override void Close()
    {
        if (Interlocked.Exchange(ref gone, 1) != 0) return;
        arrives.CompleteAdding();
        // not on this thread: the gateway closes its clients while it goes through their list
        if (Gone is { } leave) ThreadPool.QueueUserWorkItem(_ => leave());
    }

    public override void Drop() => Close();

    public void Dispose() => Close();
}
