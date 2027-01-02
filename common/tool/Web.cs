// HTTP and WebSocket on the server of the AdHoc lib: it speaks WebSocket itself and shows
// every request to the program as its bytes come ( Pages.requests, on pages of no file ); the reading and the writing of
// HTTP are here, but for the commands of the MCP server: those are the library's ( Pages.Commands ).
// A browser is let in from a page of this computer; any other page - one opened from a file says it comes from
// nowhere, as a sandboxed frame of any site does - only with the key in front of the path: /<key>/...
// There are two servers. The local one, on the loopback address, is for the programs of this computer alone: a request
// that came through a tunnel or a proxy, or names this computer by another name, is refused. The server for outside
// ( Access: off until the person switches it on ) serves only under the secret path, /<secret>/..., and behind it is all
// there is. Without it there is nothing.

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using org.unirail;
using Commands = org.unirail.Network.TCP.WebSocket.Pages.Commands;
using Pages = org.unirail.Network.TCP.WebSocket.Pages;

namespace AdHocScope.Files;

/// <summary>A request the program answers, once: at once or later, from any thread. One that asks for a WebSocket is
/// served on the thread that received it: Accept or an answer comes before the first await.</summary>
internal sealed class Request
{
    internal const int MostHead = 16384;

    readonly Dictionary<string, string> headers = new(StringComparer.OrdinalIgnoreCase);
    Web.Connection connection = null!;
    int number; // of this request on its connection: a late answer reaches nobody else

    public string Method { get; private init; } = "";
    /// <summary>The secret and the key in front of it are taken off.</summary>
    public string Path { get; internal set; } = "";
    public string Query { get; private init; } = "";
    public byte[] Body { get; private set; } = [];
    /// <summary>Came through a tunnel or a proxy, or names this computer by another name.</summary>
    public bool Outside { get; internal set; }
    /// <summary>Came by http: a link back to it begins so. Else it came through a tunnel, by https.</summary>
    public bool Plain { get; internal set; }
    /// <summary>"/&lt;secret&gt;" when the request came under the secret path, else "".</summary>
    public string Prefix { get; internal set; } = "";
    public string? Origin => Header("origin");
    /// <summary>The address the connection came from; null: it is closed by now.</summary>
    public IPAddress? From => connection.remote()?.Address;
    internal Peer? Accepted { get; private set; }

    public string? Header(string name) => headers.GetValueOrDefault(name);

    /// <summary>The value of name=value after the ? of the address; null: not said.</summary>
    public string? Asked(string name) => Query.Split('&').Select(p => p.Split('=', 2)).FirstOrDefault(p => p.Length == 2 && p[0] == name) is { } found
        ? Uri.UnescapeDataString(found[1]) : null;

    public bool WantsSocket => Header("upgrade")?.Equals("websocket", StringComparison.OrdinalIgnoreCase) == true;

    internal Request Of(Web.Connection from)
    {
        (connection, number) = (from, from.RequestNumber);
        return this;
    }

    /// <summary>Upgrades to a WebSocket. What the peer does is set on it before the call that serves the request ends.</summary>
    public Peer Accept()
    {
        var peer = new Peer(connection);
        connection.Internal = peer;
        return Accepted = peer;
    }

    byte[] Head(int status, string? type, long length, string more)
    {
        var head = new StringBuilder($"HTTP/1.1 {status} {status switch { 200 => "OK", 202 => "Accepted", 303 => "See Other", _ => "Refused" }}\r\n");
        if (type != null) head.Append($"Content-Type: {type}\r\n");
        head.Append($"Content-Length: {length}\r\nCache-Control: no-store\r\nConnection: close\r\n");
        if (Origin != null) head.Append($"Access-Control-Allow-Origin: {Origin}\r\n");
        // the address holds the secret: it goes to no other site
        if (Prefix.Length > 0) head.Append("Referrer-Policy: no-referrer\r\n");
        return Encoding.Latin1.GetBytes(head.Append(more).Append("\r\n").ToString());
    }

    /// <summary>headers: more lines of the head, each ending with "\r\n".</summary>
    public Task Respond(int status, string? type, ReadOnlyMemory<byte> body, string headers = "")
    {
        connection.Answer(number, [.. Head(status, type, body.Length, headers), .. body.Span]);
        return Task.CompletedTask;
    }

    /// <summary>The body is what the stream holds from where it is; the stream is closed when that is sent.</summary>
    public Task Send(string type, Stream body, string headers = "")
    {
        connection.Answer(number, Head(200, type, body.Length - body.Position, headers), body);
        return Task.CompletedTask;
    }

    /// <summary>The head line that names the file a browser saves: the path does not say it.</summary>
    public static string Saved(string file) => $"Content-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(file)}\r\n";

    public Task Refuse(int status, string why) => Respond(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(why));

    /// <summary>The request of this head: the request line and the header lines, through the empty line. null: error is
    /// the status to answer, these bytes are no request that is taken.</summary>
    internal static Request? Parse(ReadOnlySpan<byte> head, out int error)
    {
        error = 0;
        var lines = Encoding.Latin1.GetString(head[..^4]).Split("\r\n");
        var first = lines[0].Split(' ');
        if (first.Length != 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal))
        {
            error = 400;
            return null;
        }
        var target = first[1];
        if (target.StartsWith("http", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(target, UriKind.Absolute, out var absolute))
            target = absolute.PathAndQuery;
        var split = target.Split('?', 2);
        var request = new Request { Method = first[0], Path = Uri.UnescapeDataString(split[0]), Query = split.Length > 1 ? split[1] : "" };
        foreach (var line in lines.Skip(1))
            if (line.IndexOf(':') is > 0 and var at)
            {
                var name = line[..at].Trim();
                var value = line[(at + 1)..].Trim();
                // a header said twice is one with two values: a proxy adds its own after the caller's
                request.headers[name] = request.headers.TryGetValue(name, out var before) ? before + ", " + value : value;
            }

        return request;
    }

    /// <summary>Takes the body out of what has come behind the head. false: with error 0 not all of it has come yet, else
    /// error is the status to answer. most: what a body may be.</summary>
    internal bool Fill(ReadOnlySpan<byte> body, int most, out int error)
    {
        error = 0;
        if (Header("transfer-encoding") is { } coding)
        {
            if (!coding.Equals("chunked", StringComparison.OrdinalIgnoreCase))
                error = 400;
            else if (!Chunks(body, most, out var whole, out var broken))
                error = body.Length >= most ? 413 : 0;
            else if (broken)
                error = 400;
            else
            {
                Body = whole;
                return true;
            }
            return false;
        }
        if (Header("content-length") is not { } said)
            return true;
        if (!int.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            error = 400;
            return false;
        }
        if (length > most)
        {
            error = 413;
            return false;
        }
        if (body.Length < length)
            return false;
        Body = body[..length].ToArray();
        return true;
    }

    /// <summary>false: more is needed. broken: it is not a chunked body.</summary>
    static bool Chunks(ReadOnlySpan<byte> bytes, int most, out byte[] whole, out bool broken)
    {
        whole = [];
        broken = false;
        var all = new MemoryStream();
        while (true)
        {
            var eol = bytes.IndexOf("\r\n"u8);
            if (eol < 0) return false;
            var size = Encoding.Latin1.GetString(bytes[..eol]).Split(';')[0].Trim();
            if (!int.TryParse(size, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var n) || n < 0 || n > most)
            {
                broken = true;
                return true;
            }
            bytes = bytes[(eol + 2)..];
            if (n == 0)
            {
                // the trailer: nothing, or lines, then an empty one
                if (!bytes.StartsWith("\r\n"u8) && bytes.IndexOf("\r\n\r\n"u8) < 0) return false;
                whole = all.ToArray();
                return true;
            }
            if (bytes.Length < n + 2) return false;
            all.Write(bytes[..n]);
            bytes = bytes[(n + 2)..];
        }
    }
}

/// <summary>One the gateway gives bytes to and takes them from: a WebSocket ( <see cref="Peer"/> ), or a driver of its
/// own process ( <see cref="Inner"/> ).</summary>
internal abstract class Client
{
    public bool Greeted, InStep;
    /// <summary>Of a viewer of the instrument: the pack in progress is left out for it; it has been given the last
    /// captures, or is to be given none; when it came.</summary>
    public bool Skips, Shown;
    public long Joined;
    /// <summary>Its packs on their way to the instrument.</summary>
    public Requests? Requests;
    public Action<byte[]>? Take;
    /// <summary>It is there; it is gone, once. Neither on the thread that closes or drops it.</summary>
    public Action? Opened, Gone;

    /// <summary>Much is waiting: it does not keep up, what a newer pack replaces may be left out for it.</summary>
    public abstract bool Behind { get; }
    /// <summary>false: it is not sent - the client is gone or has too much waiting.</summary>
    public abstract bool Post(byte[] bytes);
    /// <summary>What waits goes to it, then it is let go.</summary>
    public abstract void Close();
    /// <summary>Let go at once, nothing more is taken from it.</summary>
    public abstract void Drop();
}

/// <summary>A WebSocket the program took: what is posted goes to it, a message a post; its messages go to Take. The
/// bytes are as they are, no packs.</summary>
internal sealed class Peer(Web.Connection connection) : Client, AdHoc.Connection.Internal, AdHoc.BytesDst, AdHoc.BytesSrc
{
    public const int Longest = 1 << 20; // of a message of a viewer
    // bounded in bytes, not in pieces: a USB read gives pieces of a packet, a serial one of a few bytes. Behind: the
    // gateway leaves out what a newer pack replaces; Most: what may not be left out ( a dump of the memory ) does not
    // fit any more, and the peer is let go
    const long Slow = 4 << 20, Most = 64 << 20;
    internal const int Silent = 30_000; // a peer that says nothing is pinged

    readonly ConcurrentQueue<byte[]> queue = new();
    readonly MemoryStream message = new();
    readonly object gate = new();
    long waiting;
    byte[]? part; // being sent, from `at`
    int at;
    bool closing, ended;

    public override bool Behind => Interlocked.Read(ref waiting) > Slow;

    public override bool Post(byte[] bytes)
    {
        lock (gate)
        {
            if (ended || closing) return false;
            if (bytes.Length == 0) return true;
            if (Interlocked.Read(ref waiting) + bytes.Length > Most) return false;
            Interlocked.Add(ref waiting, bytes.Length);
            queue.Enqueue(bytes);
            connection.WakeTransmit();
            return true;
        }
    }

    public override void Close()
    {
        lock (gate)
        {
            if (ended || closing) return;
            closing = true;
            connection.Close();
        }
    }

    // what waits is not sent and the way it came by is closed: a graceful close would go on receiving until the other
    // side agreed
    public override void Drop()
    {
        lock (gate)
        {
            if (ended) return;
            closing = true;
            Take = null;
        }

        connection.Abort();
    }

    internal void Ended()
    {
        lock (gate)
            ended = true;
        var gone = Gone;
        Gone = null;
        gone?.Invoke();
    }

    AdHoc.BytesDst? AdHoc.Connection.Internal.BytesDst => this;
    AdHoc.BytesSrc? AdHoc.Connection.Internal.BytesSrc => this;

    void AdHoc.Connection.Internal.OnOpen()
    {
        connection.Upgraded = true;
        connection.ReceiveTimeout = Silent;
        Opened?.Invoke();
    }

    int AdHoc.Connection.Internal.OnReceiveTimeout()
    {
        // the body of a request stopped coming; at the open port a request that never came is no better
        if (connection.Awaits || connection.Open && !connection.Upgraded && !connection.Done) connection.Abort();
        else if (connection.Upgraded) connection.ping(null);
        return Silent;
    }

    void AdHoc.Connection.Internal.OnExternalEvent(AdHoc.Connection.External external, Network.TCP.ExternalConnection.Event e)
    {
        if (e == Network.TCP.ExternalConnection.Event.REMOTE_CONNECT && connection.Open)
            connection.ReceiveTimeout = Silent; // a connection is silent for ever otherwise, until it is a WebSocket
        if (e == Network.TCP.ExternalConnection.Event.WEBSOCKET_EMPTY_FRAME && connection.Ends(message.Length))
            Whole();
    }

    // one Read - one frame of the WebSocket: the buffers of the server hold the longest message whole
    int AdHoc.BytesSrc.Read(byte[] dst, int dst_byte, int dst_bytes)
    {
        if (part == null)
        {
            if (!queue.TryDequeue(out part)) return 0;
            at = 0;
        }
        var n = Math.Min(dst_bytes, part.Length - at);
        part.AsSpan(at, n).CopyTo(dst.AsSpan(dst_byte));
        if ((at += n) == part.Length)
        {
            Interlocked.Add(ref waiting, -part.Length);
            part = null;
        }
        return n;
    }

    int AdHoc.BytesDst.Write(byte[] src, int src_byte, int src_bytes)
    {
        if (message.Length + src_bytes > Longest)
        {
            connection.Abort();
            return -1;
        }
        message.Write(src, src_byte, src_bytes);
        if (connection.Ends(message.Length))
            Whole();
        return src_bytes;
    }

    void Whole()
    {
        var bytes = message.ToArray();
        message.SetLength(0);
        Take?.Invoke(bytes);
    }

    bool AdHoc.BytesSrc.isOpen() => !ended;
    void AdHoc.BytesSrc.Close() { }
    bool AdHoc.BytesDst.isOpen() => !ended;
    void AdHoc.BytesDst.Close() { }
}

internal static class Web
{
    internal sealed class Connection : Network.TCP.WebSocket
    {
        readonly Peer idle; // seated while the connection is no WebSocket of the program

        // The library hands over the payload of the messages without saying where one ends. The headers of the frames
        // say it: they are read here from the bytes as they come, before the library takes the frames apart.
        readonly Queue<long> ends = new(); // lengths of the messages whose last header has come
        readonly byte[] header = new byte[14];
        int have;           // bytes of the header
        long skip, length;  // of the payload of the frame; of the message so far
        internal bool Upgraded;
        /// <summary>Of the port open to the local network: one that asks for nothing is not held.</summary>
        internal bool Open { get; init; }

        public Connection(Network.TCP host) : base(host) => Internal = idle = new Peer(this);

        // The request being read. The library shows its head line by line and then, of a request taken here, the body as
        // it comes; it keeps none of it, so it is kept here
        internal readonly MemoryStream Read = new(); // the head, then the body
        internal Request? Asked;                     // the head is read
        internal Commands? Library;                  // the request is the library's from here on
        internal bool Done;                          // it is served or refused
        int reading;                                 // the RequestNumber these are of
        int? patience;                               // the receive timeout as it was, while a body is awaited

        internal bool Awaits => patience != null;

        /// <summary>Another request on this connection object: what was of the former one is dropped.</summary>
        internal void Begin()
        {
            if (reading == RequestNumber) return;
            Forget();
            reading = RequestNumber;
        }

        /// <summary>A body not whole in this time closes the connection.</summary>
        internal void Await()
        {
            patience ??= ReceiveTimeout;
            ReceiveTimeout = Peer.Silent;
        }

        /// <summary>The request is served or refused: nothing more of it is read.</summary>
        internal void Whole()
        {
            Done = true;
            Read.SetLength(0);
            Read.Capacity = 0; // a pooled connection does not keep the room of a long body
            if (patience is { } former) ReceiveTimeout = former;
            patience = null;
        }

        void Forget()
        {
            Read.SetLength(0);
            Read.Capacity = 0;
            (Asked, Library, Done, patience) = (null, null, false, null);
        }

        /// <summary>true: a message ends with the got bytes of it.</summary>
        internal bool Ends(long got)
        {
            if (!ends.TryPeek(out var size) || size != got) return false;
            ends.Dequeue();
            return true;
        }

        protected override void receive(byte[] src, int src_bytes)
        {
            var was = Upgraded;
            if (was)
                Track(src.AsSpan(0, src_bytes));
            base.receive(src, src_bytes);
            // frames sent on the heels of the request that asked for the upgrade
            if (!was && Upgraded && src.AsSpan(0, src_bytes).IndexOf("\r\n\r\n"u8) is >= 0 and var end)
                Track(src.AsSpan(end + 4, src_bytes - end - 4));
        }

        void Track(ReadOnlySpan<byte> bytes)
        {
            while (bytes.Length > 0)
            {
                if (skip > 0)
                {
                    var n = (int)Math.Min(skip, bytes.Length);
                    skip -= n;
                    bytes = bytes[n..];
                    continue;
                }
                header[have++] = bytes[0];
                bytes = bytes[1..];
                if (have < 2) continue;
                var small = header[1] & 0x7F;
                var extended = small == 126 ? 2 : small == 127 ? 8 : 0;
                if (have < 2 + extended + ((header[1] & 0x80) != 0 ? 4 : 0)) continue;
                long payload = extended == 0 ? small : 0;
                for (var i = 2; i < 2 + extended; i++)
                    payload = payload << 8 | header[i];
                skip = payload;
                have = 0;
                if ((header[0] & 0x08) != 0) continue; // ping, pong, close
                length += payload;
                if ((header[0] & 0x80) == 0) continue; // the message goes on in another frame
                ends.Enqueue(length);
                length = 0;
            }
        }

        protected override void OnDispose()
        {
            base.OnDispose();
            Forget();
            ends.Clear();
            (have, skip, length, Upgraded) = (0, 0, 0, false);
            if (Internal is Peer peer && peer != idle)
            {
                Internal = idle; // the slot serves the next caller
                peer.Ended();
            }
        }
    }

    /// <summary>The server for outside: everything on it is under this secret; Lan - on every IPv4 address of the
    /// computer, over plain HTTP, else on the loopback address, for a tunnel.</summary>
    internal sealed record Outward(string Secret, bool Lan);

    /// <summary>Serves port until the process ends, or the caller shuts the server down. Throws when the port is taken.
    /// key: lets a page of anywhere in. buffer: of a connection, each way - the longest request and the longest message
    /// sent. commands: asked when the head of an admitted request is read; what it gives takes the request over ( a POST
    /// of the MCP protocol ). outward: this is the server for outside; null - the local one, of 127.0.0.1.</summary>
    public static Network.TCP.Server Listen(int port, Func<Request, Task> serve, string? key = null, int buffer = 1 << 16,
                                            Func<Request, Commands?>? commands = null, Outward? outward = null, bool open = false)
    {
        var host = open || outward is { Lan: true } ? IPAddress.Any : IPAddress.Loopback;
        var taken = $"cannot listen on {host}:{port}";
        const string Else = "another program holds the port: give another one";
        // Windows lets 0.0.0.0 be bound beside a listener of 127.0.0.1: the one who has the port would get no word
        if ((open || outward != null) && IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == port))
            throw new ScopeException($"{taken}: the port is taken", Else);
        var server = new Network.TCP.Server($"port {port}", peer => new Connection(peer) { Open = open }, Failed, buffer, 64, null);
        // a connection takes two buffers of `buffer` bytes: anyone of the network may open them
        if (open)
            (server.max_connections, server.max_per_address) = (48, 16);
        var pages = Nothing();
        pages.requests = (socket, bytes, from, to) => Asked((Connection)socket, bytes, from, to, buffer, serve, key, outward, commands, open);
        server.pages = pages;
        try
        {
            server.bind(0, null, new IPEndPoint(host, port)); // only now: every request is seen
        }
        catch (SocketException e)
        {
            server.shutdown();
            throw new ScopeException($"{taken}: {e.Message}", Else);
        }
        return server;
    }

    /// <summary>The library shows requests to a port with pages only: these are of no file. Their image is a file the
    /// server maps, so it is written once and shared.</summary>
    static Pages Nothing()
    {
        var image = Pages.Image(new Dictionary<string, byte[]>());
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdHocScope");
        var file = Path.Combine(folder, "pages.img");
        try
        {
            Directory.CreateDirectory(folder);
            if (!File.Exists(file) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(image))
                File.WriteAllBytes(file, image);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.WriteAllBytes(file = Path.GetTempFileName(), image); // held by a gateway of another version
        }
        return Pages.Of(file);
    }

    static void Failed(object source, Exception e)
    {
        // the other side went away, or was no program of ours
        for (var one = e; one != null; one = one.InnerException)
            if (one is SocketException or IOException or TimeoutException or ObjectDisposedException or Network.TCP.NotProtocolException)
                return;
        Console.WriteLine($"http: {e.GetType().Name}: {e.Message}");
    }

    /// <summary>The hook of the pages, with the lines of a head as they come and then the body of a request taken here:
    /// 0 - not decided, negative - upgrade to WebSocket, positive - taken.</summary>
    static int Asked(Connection connection, byte[] bytes, int from, int to, int most, Func<Request, Task> serve, string? key, Outward? outward,
                     Func<Request, Commands?>? commands, bool open)
    {
        try
        {
            connection.Begin();
            if (connection.Library is { } library)
            {
                library.Request(connection, bytes, from, to);
                return 1;
            }
            if (connection.Done) return 1;

            var read = connection.Read;
            read.Write(bytes, from, to - from);
            if (connection.Asked is not { } request)
            {
                var head = read.GetBuffer().AsSpan(0, (int)read.Length);
                if (head.Length == 0) return 0;
                var error = !char.IsAsciiLetterUpper((char)head[0]) ? 400 : head.Length > Request.MostHead ? 431 : 0;
                if (error == 0 && !head.EndsWith("\r\n\r\n"u8)) return 0;
                request = error == 0 ? Request.Parse(head, out error) : null;
                if (request == null)
                    return Refused(connection, new Request().Of(connection), error);
                if (!(open ? AdmittedOpen(request.Of(connection)) : Admitted(request.Of(connection), key, outward)))
                {
                    connection.Whole();
                    return 1;
                }
                connection.Asked = request;
                if (request.WantsSocket)
                {
                    connection.Whole();
                    if (request.Header("sec-websocket-key") == null)
                    {
                        request.Refuse(400, "a WebSocket is expected");
                        return 1;
                    }
                    _ = Serve(serve, request); // decides here: the library upgrades as this call returns
                    return request.Accepted != null ? -1 : 1;
                }
                if (commands?.Invoke(request) is { } taking)
                {
                    // the path was checked here, the secret one too: the library is given the request at its own path
                    byte[] own = [.. "POST / HTTP/1.1\r"u8, .. head[head.IndexOf((byte)'\n')..]];
                    connection.Whole();
                    connection.Library = taking;
                    taking.Request(connection, own, 0, own.Length);
                    return 1;
                }
                read.SetLength(0); // what comes from here on is the body
            }

            if (!request.Fill(read.GetBuffer().AsSpan(0, (int)read.Length), most, out var wrong))
            {
                if (wrong != 0) return Refused(connection, request, wrong);
                connection.Await();
                return 1;
            }
            connection.Whole();
            _ = Task.Run(() => Serve(serve, request));
            return 1;
        }
        catch (Exception e)
        {
            Console.WriteLine($"http: a request: {e.GetType().Name}: {e.Message}");
            new Request().Of(connection).Refuse(400, "this request cannot be read");
            return 1;
        }
    }

    static int Refused(Connection connection, Request request, int status)
    {
        connection.Whole();
        request.Of(connection).Refuse(status, "this request is not taken");
        return 1;
    }

    static async Task Serve(Func<Request, Task> serve, Request request)
    {
        try
        {
            await serve(request);
        }
        catch (Exception e)
        {
            if (e is not (IOException or SocketException))
                Console.WriteLine($"http: {request.Path}: {e.GetType().Name}: {e.Message}");
            await request.Refuse(500, "the request failed"); // nothing, when it was answered already
        }
    }

    static bool Here(string host) => host is "localhost" or "127.0.0.1" or "[::1]";

    /// <summary>A page of this computer.</summary>
    public static bool LocalPage(string origin) => Uri.TryCreate(origin, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" && Here(url.Host);

    // what tunnels and proxies add - a caller cannot take it away
    static readonly string[] Forwarded = ["cf-connecting-ip", "cf-ray", "cf-visitor", "x-forwarded-for", "x-forwarded-host", "x-forwarded-proto", "x-real-ip", "forwarded", "true-client-ip"];

    static bool HostHere(Request request)
    {
        var host = request.Header("host") ?? "";
        if (host.LastIndexOf(':') is > 0 and var colon && !host.EndsWith(']')) host = host[..colon];
        return Here(host.ToLowerInvariant());
    }

    static bool FromOutside(Request request) => Forwarded.Any(h => request.Header(h) != null) || !HostHere(request);

    /// <summary>The port that is open to the local network, with no secret: it is the page of the viewer and the link to
    /// the instrument, nothing else ( Gateway.ServeOpen ). As the instrument's own web server does, it takes only a Host
    /// that is an address or a local name ( a public name that resolves here is DNS rebinding ), and an Origin only of
    /// its own page. false: refused and answered.</summary>
    static bool AdmittedOpen(Request request)
    {
        var host = request.Header("host") ?? "";
        var name = host.LastIndexOf(':') is > 0 and var colon && !host.EndsWith(']') ? host[..colon] : host;
        var local = IPAddress.TryParse(name.Trim('[', ']'), out _) || name.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
        if (!local || request.Origin is { } origin && !origin.Equals("http://" + host, StringComparison.OrdinalIgnoreCase))
        {
            request.Refuse(403, "only the page of this gateway, asked for by an address or a local name");
            return false;
        }
        request.Outside = true;
        request.Plain = true;
        return true;
    }

    /// <summary>Who may ask what. false: refused and answered.</summary>
    static bool Admitted(Request request, string? key, Outward? outward)
    {
        var path = request.Path;
        var behind = outward != null;
        if (behind)
        {
            var secret = outward!.Secret;
            if (path.Length <= secret.Length ||
                !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(path.Substring(1, secret.Length)), Encoding.UTF8.GetBytes(secret)) ||
                path.Length > secret.Length + 1 && path[secret.Length + 1] != '/')
            {
                request.Refuse(404, "not found");
                return false;
            }
            request.Outside = true;
            request.Plain = outward.Lan || HostHere(request);
            request.Prefix = "/" + secret;
            path = path[request.Prefix.Length..];
            if (path.Length == 0) // a page takes its addresses from the path it came by: it ends with a slash
            {
                request.Respond(303, null, default, $"Location: {request.Prefix}/\r\n");
                return false;
            }
        }
        else if (FromOutside(request))
        {
            request.Refuse(403, "this port is for the programs of this computer alone. A tunnel points at the server for outside: " +
                                "the web page of the viewer switches it on, in Gateway");
            return false;
        }

        var keyed = key != null && path.StartsWith($"/{key}/", StringComparison.Ordinal);
        if (keyed)
            path = path[(key!.Length + 1)..];
        request.Path = path;

        // without the key or the secret a page of another site must not reach the instrument, neither directly nor
        // through a name of its own that resolves to this computer ( such a name is "outside" )
        if (!behind && !keyed && request.Origin is { } origin && !LocalPage(origin))
        {
            request.Refuse(403, "only from this computer, or with the key of the gateway");
            return false;
        }
        return true;
    }
}
