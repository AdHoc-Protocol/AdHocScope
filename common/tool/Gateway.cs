// The gateway: the cable of the instrument on one side, WebSockets on the other, and a place where viewers meet. It
// reads every pack that passes, both ways ( Tap.cs ), and forwards the bytes as they are.
//
// /i - the instrument. Its bytes go to every viewer that is connected, a message of a viewer goes to it.
//               A session of the instrument begins with one byte, the id of its link; its packs follow one after
//               another, with nothing around them ( no AdHoc framing: docs/framing.md ). A viewer that comes later is
//               given that byte and then the stream from where a pack begins; while no captures arrive, the last ones.
//               A viewer that falls behind loses the captures and stream data that a newer one replaces, and nothing
//               else. The packs of a viewer go to the instrument whole, so those of several viewers never mix. Bytes
//               that do not parse end the session; so does an instrument that answers nothing.
// /v    - the viewers among themselves: a message of one goes to all the others. Whole packs in every message.
// /s     - an instrument on the network whose link is encrypted, for a page that holds its key: a TCP connection of
//               its own for the page, the bytes relayed as they are. The handshake and the encryption are the page's, so
//               the key stays in the browser. The cable of /i stays: the instrument serves several on the network
//               ( one more on USB ) and refuses, with a Problem, the one too many.
// /           - the page of the viewer.
// /h          - what the tool can do and every path with its parameters, plain text; /h/<word> the words of help.
// /m          - the MCP server: the commands of the tool for a chat that cannot run code.
// /c          - the server for outside, its switch, port and secret: read and set by the web page of this computer.
// /n          - "network" or "direct": how the instrument is reached.
// Every path is one letter: AI and programs are who reads them, and the table of them is in /h ( Discover.Served ).
// A page that is not of this computer - one opened from a file among them - puts the key of the gateway in front:
// /<key>/i, /<key>/v. This port serves this computer alone. For outside - through a tunnel, or in the local network -
// there is a second server on a port of its own with the same paths, all under the secret path, /<secret>/... ( Web ),
// while the person has it switched on ( Access ).

using System.Runtime.InteropServices;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using org.unirail;
using Commands = org.unirail.Network.TCP.WebSocket.Pages.Commands;

namespace AdHocScope.Files;

using V = org.unirail.AdHocScope.Viewer;
using O = org.unirail.AdHocScope.Viewer.VDS3102_;

internal sealed class Gateway(Source? from, string? page, Access access, Mcp? mcp = null)
{
    // the way to the instrument; null: none is chosen. Changed from the console ( Chooser.cs ), under `cable`
    volatile Source? source = from;

    /// <summary>The way to the instrument that is chosen; null: none.</summary>
    public Source? Source => source;

    /// <summary>There is a page of the viewer to open.</summary>
    public bool Serves => page != null;

    /// <summary>Leaves the instrument it holds and takes this one: the viewers dial again and find it.</summary>
    public void Use(Source next)
    {
        lock (cable)
        {
            source = next;
            pipe?.Dispose(); // the thread of the cable finds it closed and opens the new one
            pipe = null;
        }
        lock (instrument)
        {
            (named, called) = ("", (null, ""));
            locked = false;
            trouble = "not reached yet";
        }
    }

    /// <summary>Whether the instrument answers, what it is, and why not.</summary>
    public (bool There, string Instrument, string Why) Link()
    {
        lock (instrument)
            return (greeting != null, greeting != null ? named : "", trouble);
    }

    readonly List<Peer> outside = []; // the sockets of those outside: closed when their way in is taken away
    Discovery? discovery;             // how the gateway is found in the local network, while it is open to it
    int openPort;                     // the port of that
    bool announced;                   // the instrument's name is said there
    PosixSignalRegistration? closed;  // held: a registration that is collected is taken back
    bool ask;                         // a session of a VDS3102 has begun: its state is to be asked for
    // a VDS3102 offers the page of this gateway to a page it serves itself to this computer, once it knows the addresses
    // ( GatewayAt ). takes: the firmware of the session knows the pack; say: it is to be told them
    bool takes;
    volatile bool say;

    /// <summary>The local network may come in: the gateway is announced there and serves its page. Not for a gateway
    /// that holds the key of an encrypted instrument: it would hand the link on in the clear. Nor for an instrument that
    /// says its link over the network is locked ( a VDS3102 held by its cable, below ).</summary>
    public bool Open { get; init; }

    readonly List<Client> instrument = [], viewers = [];
    readonly object cable = new();
    IBytePipe? pipe;
    byte[]? greeting; // of the session of the instrument that runs
    Tap? answers;     // reads what the instrument of that session says
    Kind? kind;       // of its link
    bool vds;         // it is a VDS3102
    // the captures of the last moments of the session, whole packs: for a viewer that comes while none arrive
    readonly MemoryStream screens = new();
    int screensWhole; // bytes of it that are whole packs
    long screensSince, screensLast;
    bool screen;      // the pack in progress is one
    const int Burst = 100, MostKept = 4 << 20; // ms of captures kept; of bytes
    // when the instrument was sent something and has answered nothing since ( 0: nothing waits ), and whether it was
    // asked for its state to see that it is there
    long waits;
    bool probed;
    bool pulsed;      // it sent a Pulse_ that is not answered yet
    // a VDS3102 tells how its link over the network is protected. What the one of this session has told, null: nothing
    // yet. locked: the last to tell had it encrypted ( or closed ) - kept, when it is lost, until one says Open
    org.unirail.AdHocScope.Viewer.VDS3102_.LanSecurity? told;
    volatile bool locked;
    // the viewers that came from the open port. Under `instrument`
    readonly HashSet<Client> network = [];
    // whether they may have the instrument: never before it has told that its own link is open
    bool Shared => greeting != null && (!vds ? !locked : told == org.unirail.AdHocScope.Viewer.VDS3102_.LanSecurity.Open);
    int released;     // while there is one the cable is let go: a firmware goes over USB. Written under `cable`

    /// <summary>Made once and kept, so that an address a page remembers goes on working.</summary>
    public static string Key() => Kept("gateway.key", 16, "key");

    static string Kept(string name, int length, string what)
    {
        const string letters = "abcdefghjkmnpqrstuvwxyz23456789";
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdHocScope", name);
        try
        {
            if (File.Exists(file) && File.ReadAllText(file).Trim() is var kept && kept.Length == length && kept.All(letters.Contains))
                return kept;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a new one
        var made = RandomNumberGenerator.GetString(letters, length);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, made);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"gateway: the {what} is for this run only: {e.Message}");
        }
        return made;
    }

    /// <summary>The stock firmware of the DSO-TC3 is a console: these bytes and one more, 1 to open and 0 to close,
    /// alone in their write, begin and end the session of its link.</summary>
    static ReadOnlySpan<byte> Tc3Words => [0xAD, 0x0C, 0x41, 0x64, 0x48, 0x6F, 0x63];

    /// <summary>The session of a DSO-TC3 on a serial port just opened: one left open is ended first and what it had
    /// under way is read off, then a new one, so the greeting comes.</summary>
    public static IBytePipe Tc3(IBytePipe pipe)
    {
        byte[] words = [.. Tc3Words, 0];
        var buffer = new byte[1 << 16];
        pipe.Write(words, words.Length);
        for (var i = 0; i < 20 && pipe.Read(buffer) > 0; i++) { } // a read gives 0 after 100 ms of silence
        words[^1] = 1;
        pipe.Write(words, words.Length);
        return pipe;
    }

    /// <summary>A serial port of a ZT703S waits to be asked for AdHoc. One that does not name the link by itself within
    /// a second gets SYSTem:ADHoc, and the text up to its answer is skipped.</summary>
    public static IBytePipe Zt703s(IBytePipe pipe)
    {
        var link = new org.unirail.AdHocScope.ZT703SLink.Connection().id;
        var buffer = new byte[1 << 16];
        int Next(long until) // 0: nothing came in time
        {
            while (Environment.TickCount64 < until)
                if (pipe is not TcpPipe tcp || tcp.Waits(100))
                    if (pipe.Read(buffer) is > 0 and var got) return got;
            return 0;
        }

        var n = Next(Environment.TickCount64 + 1000);
        if (n > 0 && buffer[0] == link) return new Begun(pipe, buffer[..n]); // a session is open already
        var words = "\nSYSTem:ADHoc\n"u8.ToArray();
        pipe.Write(words, words.Length);
        var line = new StringBuilder();
        for (var until = Environment.TickCount64 + 3000; (n = Next(until)) > 0;)
            for (var i = 0; i < n; i++)
            {
                if (buffer[i] != '\n')
                {
                    if (line.Length < 256) line.Append((char)buffer[i]);
                    continue;
                }
                if (line.ToString().TrimEnd().EndsWith("ADHOC 1", StringComparison.Ordinal))
                    return new Begun(pipe, buffer[(i + 1)..n]);
                line.Clear();
            }
        pipe.Dispose();
        throw new ScopeException("the instrument does not answer SYSTem:ADHoc", "a ZT703S with the firmware of this repository is meant");
    }

    /// <summary>A pipe of which some bytes were read already.</summary>
    sealed class Begun(IBytePipe pipe, byte[] read) : IBytePipe
    {
        int at;

        public int Read(byte[] buffer)
        {
            if (at == read.Length) return pipe.Read(buffer);
            var n = Math.Min(buffer.Length, read.Length - at);
            Array.Copy(read, at, buffer, 0, n);
            at += n;
            return n;
        }

        public void Write(byte[] buffer, int count) => pipe.Write(buffer, count);
        public void Dispose() => pipe.Dispose();
    }

    /// <summary>Runs a command for the page on the instrument of this gateway ( /d, Do.cs ).</summary>
    public Func<List<string>, int>? Runner { get; init; }

    // the server for outside while it is wanted and could be had. Under `fronts`
    readonly object fronts = new();
    Network.TCP.Server? front;
    (Web.Outward Who, int Port)? opened;
    bool taken; // its port could not be had
    int local;
    string pageKey = "";

    public void Start(int port, string key)
    {
        Dropped.Producers(); // before any driver of this process sets its own
        (local, pageKey) = (port, key);
        GatewayPipe.Inside = (at, path) => at == $"127.0.0.1:{port}" || at == $"localhost:{port}" ? Inside(path) : null;
        // the port behind the recorder's
        access.Usual = port <= ushort.MaxValue - 2 ? port + 2 : port - 2;
        // a message to a viewer goes in one buffer, so that it arrives as one
        Web.Listen(port, Serve, key, Peer.Longest + 1024, Commanded);
        access.Changed = Front;
        Front();
        if (page != null) NetworkChange.NetworkAddressChanged += (_, _) => say = true;
        if (Open && page != null) Announce(port);
        new Thread(Cable) { IsBackground = true, Name = "cable" }.Start();
        new Thread(Mind) { IsBackground = true, Name = "mind" }.Start();
        new Thread(Rests) { IsBackground = true, Name = "rests" }.Start();
        Dfu.Cable = Release; // a command of this process writes a firmware over USB: the device is to be free
    }

    // ------------------------------------------------------------------------------------------- the local network

    string product = ""; // of the instrument that answered last, as the description names it
    string named = "";   // the product the announced name is of
    (string? Host, string Name) called = (null, ""); // what that instrument has told of its names

    // the instrument's name, and "gateway" after it. A VDS3102 tells its own name in the network and its owner's: it is
    // asked for at the beginning of every session, and heard as it passes by
    void Name(byte link)
    {
        var assembly = typeof(org.unirail.AdHocScope.VDS3102Link.Connection).Assembly;
        product = "AdHocScope";
        foreach (var set in typeof(org.unirail.AdHocScope.Viewer.Viewer_.Instruments).GetNestedTypes())
            if (assembly.GetType($"org.unirail.AdHocScope.{set.Name}Link.Connection") is { } type &&
                Activator.CreateInstance(type) is { } connection && Convert.ToInt32(type.GetProperty("id")!.GetValue(connection)) == link &&
                set.GetField("INSTRUMENT")?.GetValue(null) is string instrument)
                product = instrument;
        ask = vds;
        if (named != product) // a session that begins anew keeps the name it was told
            (named, called) = (product, (null, ""));
        Advertise();
    }

    // says the instrument's name in the local network, or takes it back when the instrument is locked
    void Advertise()
    {
        if (discovery == null) return;
        if (locked)
        {
            if (!announced) return;
            discovery.Dispose(); // says goodbye to the names
            discovery = new Discovery(openPort); // silent until it is given what to show
            announced = false;
        }
        else if (!vds || told == org.unirail.AdHocScope.Viewer.VDS3102_.LanSecurity.Open)
        {
            discovery.Show(Announced.Of(named, called.Host, called.Name, source?.OnUsb == true));
            announced = true;
        }
    }

    /// <summary>The page and the link to the instrument on a port open to the local network, and the gateway announced
    /// there as the instrument announces itself.</summary>
    void Announce(int main)
    {
        for (var port = main + 4; ; port++)
            try
            {
                Web.Listen(port, ServeOpen, null, Peer.Longest + 1024, open: true);
                discovery = new Discovery(openPort = port);
                // the names are taken back as the gateway goes
                Console.CancelKeyPress += (_, _) => discovery.Dispose(); // the one of that moment ( Advertise )
                AppDomain.CurrentDomain.ProcessExit += (_, _) => discovery.Dispose();
                // the window closed with the gateway in it
                closed = PosixSignalRegistration.Create(PosixSignal.SIGHUP, _ => discovery.Dispose());
                var at = string.Join(' ', discovery.Addresses.Select(a => $"http://{a}:{port}/"));
                Console.WriteLine($"gateway: in the local network it is announced as \"{(source?.OnUsb == true ? "USB " : "")}Gateway\" with the instrument's name and opens at {at} " +
                                  "- for everyone in that network, as the instrument's own web server does; lan=off keeps it to this computer");
                return;
            }
            catch (ScopeException e) when (port < main + 8) { Console.WriteLine($"gateway: {e.Message}"); }
            catch (ScopeException e)
            {
                Console.WriteLine($"gateway: not announced in the local network: {e.Message}");
                return;
            }
    }

    // what the page of the open port is given before anything of it runs: this gateway is its own, and there is no
    // meeting of viewers for those who come from the network
    const string OpenScript = "<script>(function(){var K=\"adhocscope.gateway\";window.adhocscopeNetworkGateway=true;" +
        "try{var k=sessionStorage.getItem(K);if(!k||k.split(\"/\")[0]===location.host)sessionStorage.setItem(K,location.host)}catch(e){return}" +
        "var S=window.WebSocket;window.WebSocket=class extends S{constructor(u,p){var t=new URL(u,location.href);" +
        "if(t.host===location.host&&/\\/v$/.test(t.pathname))return{readyState:3,send:function(){},close:function(){}};super(u,p)}}})();</script>";

    /// <summary>The open port: the page, the instrument and the description the Network folder reads. No commands, no
    /// files, no repair jobs, no settings of the access, no MCP: those stay with this computer and the secret link.
    /// This computer itself, which comes here by a double click on the icon in the Network folder, is sent to the whole
    /// page.</summary>
    async Task ServeOpen(Request request)
    {
        var path = request.Path;
        if (request.Method != "GET")
            await request.Refuse(405, "only GET here");
        else if (path == "/" && !request.WantsSocket && Own(request.From))
            await request.Respond(303, null, default, $"Location: http://127.0.0.1:{local}/\r\n");
        else if (locked)
            await request.Refuse(403, "the instrument's link over the network is locked with a key: the gateway keeps it to its own computer");
        else if (path == "/i" && request.WantsSocket)
            Join(request, among: false, fromNetwork: true);
        else if (path == "/s" && request.WantsSocket && source?.Lan != null)
            Relay(request, fromNetwork: true);
        else if (path == "/n")
            await request.Respond(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(source?.Lan != null ? "network" : "direct"));
        else if (path == "/q")
            await request.Respond(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(Said()));
        else if (path == "/upnp.xml" && discovery != null)
            await request.Respond(200, "text/xml; charset=utf-8", Encoding.UTF8.GetBytes(discovery.Description(request.Header("host") ?? "")));
        else if (path == "/" && File.Exists(page))
        {
            var html = await File.ReadAllTextAsync(page);
            var head = html.IndexOf("</head>", StringComparison.Ordinal);
            await request.Respond(200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(head < 0 ? html : html.Insert(head, OpenScript)));
        }
        else
            await request.Refuse(404, "nothing here");
    }

    // by the loopback address or by one it has in a network
    static bool Own(System.Net.IPAddress? from)
    {
        if (from == null) return false;
        if (from.IsIPv4MappedToIPv6) from = from.MapToIPv4();
        try
        {
            return System.Net.IPAddress.IsLoopback(from) ||
                   NetworkInterface.GetAllNetworkInterfaces().Any(a => a.GetIPProperties().UnicastAddresses.Any(u => u.Address.Equals(from)));
        }
        catch (NetworkInformationException)
        {
            return false;
        }
    }

    long refused; // when a message of a viewer was last told to be refused

    // a message of a viewer. The gateway holds the instrument by a cable the instrument trusts, so what a page from the
    // network may not do is stopped here ( Kind.CableOnly )
    void FromViewer(Client client, byte[] message, bool fromNetwork)
    {
        int link;
        Kind of;
        lock (instrument)
        {
            if (greeting == null || fromNetwork && !Shared) return;
            (link, of) = (greeting[0], kind!);
        }

        // the session of a DSO-TC3 is the gateway's: a viewer that leaves must not end it for the others
        var words = message.AsSpan().IndexOf(Tc3Words);
        if (words == 0 && message.Length == Tc3Words.Length + 1) return;
        try
        {
            if (words >= 0 && fromNetwork) throw new IOException("the session of the instrument is not one of the network's");
            if (client.Requests?.Link != link) client.Requests = new Requests(link, of);
            if (client.Requests.Take(message, fromNetwork) is { } whole) ToInstrument(whole);
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            client.Requests = null;
            client.Close(); // what it sends from here on has no known beginning: it dials again
            if (Environment.TickCount64 - refused <= 5000) return; // anyone can send them as fast as they like
            refused = Environment.TickCount64;
            Console.WriteLine($"gateway: a message of a {(fromNetwork ? "page from the network" : "viewer")} is not passed on: {e.Message}");
        }
    }

    /// <summary>Opens, closes or opens anew the server for outside, as Access has it.</summary>
    void Front()
    {
        lock (fronts)
        {
            (Web.Outward, int)? want = access.On ? (new Web.Outward(access.Secret, access.Lan), access.Port) : null;
            if (front != null && want == opened) return;
            var closed = front != null;
            if (front is { } former)
            {
                former.deafen(); // its port is free at once
                (front, opened) = (null, null);
                Peer[] cut;
                lock (outside)
                    cut = [.. outside]; // a peer takes itself off the list as it goes
                foreach (var peer in cut) peer.Drop();
                _ = Task.Delay(300).ContinueWith(_ => former.shutdown()); // what was being said is said first
            }
            taken = false;
            if (want is not var (who, port))
            {
                if (closed) Console.WriteLine("gateway: nothing for outside this computer any more");
                return;
            }
            try
            {
                if (port == local) throw new ScopeException("that is the port of the gateway itself", "another port");
                front = Web.Listen(port, Serve, pageKey, Peer.Longest + 1024, Commanded, who);
                opened = want;
                Console.WriteLine(who.Lan
                    ? $"gateway: open to the local network: port {port} serves under a secret path, over plain HTTP"
                    : $"gateway: open to outside: 127.0.0.1:{port} serves under a secret path; point the tunnel there");
            }
            catch (ScopeException e)
            {
                taken = true;
                Console.WriteLine($"gateway: the server for outside does not listen: {e.Message}");
            }
        }
    }

    /// <summary>The IPv4 addresses of this computer in its networks, divided by spaces; those of an adapter with a router
    /// first: the others are mostly of virtual machines.</summary>
    static string Here()
    {
        var found = new List<(bool Routed, string Address)>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var properties = adapter.GetIPProperties();
                var routed = properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any));
                foreach (var one in properties.UnicastAddresses)
                {
                    var text = one.Address.ToString();
                    // 169.254: an adapter that was given no address
                    if (one.Address.AddressFamily == AddressFamily.InterNetwork && !text.StartsWith("169.254.", StringComparison.Ordinal) && !text.StartsWith("127.", StringComparison.Ordinal))
                        found.Add((routed, text));
                }
            }
        }
        catch (NetworkInformationException e)
        {
            Console.WriteLine($"gateway: the addresses of this computer cannot be read: {e.Message}");
        }
        return string.Join(' ', found.OrderByDescending(f => f.Routed).Select(f => f.Address).Take(6));
    }

    /// <summary>Lets go of the cable until disposed.</summary>
    IDisposable Release()
    {
        lock (cable)
        {
            released++;
            pipe?.Dispose(); // the thread of the cable finds it closed and waits
            pipe = null;
        }
        return new Released(this);
    }

    sealed class Released(Gateway gateway) : IDisposable
    {
        public void Dispose()
        {
            lock (gateway.cable)
                gateway.released--;
        }
    }

    // the viewers that are pages of a browser ( they name where they come from; a program does not ). Under `viewers`
    readonly HashSet<Client> pages = [];
    // of the link: when a byte last came, since when the session runs; null heard: the instrument is lost since `lost`
    long heard, began, lost = Environment.TickCount64;
    string trouble = "not reached yet";
    string beganAt = "";

    string Said()
    {
        lock (instrument)
        {
            var now = Environment.TickCount64;
            int count;
            lock (viewers)
                count = viewers.Count(pages.Contains);
            return greeting != null
                ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"there {(now - heard) / 1000.0:0.0} {beganAt} {count}\n")
                : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"lost {(now - lost) / 1000.0:0.0} - {count} {trouble}\n");
        }
    }

    /// <summary>What a gateway tells of its link: since when, and why it is lost ( null: it is there ). null: nothing
    /// answers at that address, or it is a gateway that does not tell.</summary>
    internal static (string? Lost, double For, string Began, int Viewers)? Status(string at)
    {
        try
        {
            using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(1) };
            var address = at is "" or "auto" ? $"127.0.0.1:{GatewayPipe.Port}" : at;
            var words = client.GetStringAsync($"http://{address}/q").GetAwaiter().GetResult().Trim().Split(' ', 5);
            var seconds = double.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture);
            return words[0] == "there" ? (null, seconds, words[2], int.Parse(words[3])) : (words.Length > 4 ? words[4] : "", seconds, "", int.Parse(words[3]));
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or FormatException or IndexOutOfRangeException or UriFormatException)
        {
            return null;
        }
    }

    void Cable()
    {
        var told = "";
        while (true)
        {
            while (Volatile.Read(ref released) > 0)
                Thread.Sleep(200);
            var way = source;
            if (way == null)
            {
                trouble = "no instrument is chosen in the gateway";
                Thread.Sleep(200);
                continue;
            }
            try
            {
                using var opened = way.Open();
                lock (cable)
                {
                    // the cable was asked for, or another instrument chosen, while this was being opened
                    if (released > 0 || source != way) continue;
                    pipe = opened;
                }
                Console.WriteLine($"gateway: {way.Where} is there");
                told = "";
                var buffer = new byte[1 << 16];
                Volatile.Write(ref waits, Environment.TickCount64); // for the greeting
                while (true)
                {
                    var n = opened.Read(buffer);
                    if (n > 0)
                    {
                        Volatile.Write(ref heard, Environment.TickCount64);
                        Volatile.Write(ref waits, 0);
                        probed = false;
                        Spread(buffer.AsSpan(0, n).ToArray());
                        if (ask)
                        {
                            ask = false;
                            ToInstrument([(byte)org.unirail.AdHocScope.Viewer.GetState.__id_]);
                        }
                        // the gateway dialed the instrument, so it answers the Pulse_ of a silent line: with no viewer
                        // there is nobody else to, and the instrument lets a silent client go
                        if (pulsed)
                        {
                            pulsed = false;
                            ToInstrument([(byte)org.unirail.AdHocScope.VDS3102Link.Connection.Pulse_.__id_]);
                        }
                    }
                    // with a page to serve, and only to a firmware that knows the pack: another would lose the stream
                    if (say && takes && page != null && vds)
                    {
                        say = false;
                        ToInstrument(GatewayAt(Computer(), (ushort)local));
                    }
                }
            }
            catch (Exception e) when (e is IOException or ScopeException or System.Net.Sockets.SocketException or ObjectDisposedException)
            {
                // closed here to make way for a firmware or for another instrument: nothing to tell
                if (e.Message != told && Volatile.Read(ref released) == 0 && source == way) Console.WriteLine($"gateway: {way.Where}: {told = e.Message}");
            }
            lock (cable) pipe = null;
            lock (instrument)
            {
                if (greeting != null)
                    lost = Environment.TickCount64;
                trouble = source != way ? "not reached yet" : told.Length > 0 ? told.ReplaceLineEndings(" ") : "the link was closed";
                greeting = null;
                answers = null;
                screens.SetLength(0);
                screensWhole = 0;
                takes = false;
                pulsed = false;
                turbo.Forget();
                foreach (var client in instrument) client.Close(); // a new session begins anew: the viewers dial again
                instrument.Clear();
            }
            Thread.Sleep(1000);
        }
    }

    /// <summary>A piece of what the instrument said, to every viewer of it.</summary>
    /// <exception cref="IOException">not the packs of the link: the session is to end.</exception>
    void Spread(byte[] bytes)
    {
        lock (instrument)
        {
            var from = 0;
            if (greeting == null)
            {
                kind = Kind.Of(bytes[0]) ?? throw new IOException($"the instrument names a link this program does not know: {bytes[0]}");
                answers = new Tap(kind.Answers()) { Got = Heard, Pulsed = () => pulsed = true };
                greeting = [bytes[0]];
                began = Environment.TickCount64;
                beganAt = DateTime.Now.ToString("HH:mm:ss");
                vds = bytes[0] == new org.unirail.AdHocScope.VDS3102Link.Connection().id;
                told = null;
                if (!vds) locked = false; // another instrument than a VDS3102
                Name(bytes[0]);
                from = 1;
            }
            // before any of this piece goes out: what is told in it decides who may have it ( Heard )
            answers!.Read(bytes, from);
            foreach (var client in instrument)
            {
                if (network.Contains(client) && !Shared) continue;
                if (!client.Greeted) client.Greeted = client.Post(greeting);
                if (client.Greeted) Give(client, bytes);
            }
            Remember(bytes);
        }
    }

    readonly List<(int Start, int End)> runs = []; // of one viewer in the piece; under `instrument`

    // what of the piece read last is this viewer's: all of it, but for one that is behind not the packs that a newer
    // one replaces
    void Give(Client client, byte[] piece)
    {
        var parts = answers!.Parts;
        var first = 0;
        if (!client.InStep)
        {
            while (first < parts.Count && !parts[first].Head) first++; // a viewer begins with a pack
            if (first == parts.Count) return;
            (client.InStep, client.Skips) = (true, false);
        }

        var behind = client.Behind;
        var length = 0;
        runs.Clear();
        for (var i = first; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.Head) client.Skips = behind && kind!.Live.Contains(part.Id);
            if (client.Skips) continue;
            length += part.Length;
            if (runs.Count > 0 && runs[^1].End == part.Start) runs[^1] = (runs[^1].Start, part.Start + part.Length);
            else runs.Add((part.Start, part.Start + part.Length));
        }

        if (length == 0) return;
        var bytes = piece; // shared by all that take the whole of it
        if (length != piece.Length)
        {
            bytes = new byte[length];
            var at = 0;
            foreach (var (start, end) in runs)
            {
                piece.AsSpan(start, end - start).CopyTo(bytes.AsSpan(at));
                at += end - start;
            }
        }

        // so far behind that even what may not be lost does not fit: it dials again
        if (!client.Post(bytes)) client.Close();
    }

    // keeps the captures of the last moments
    void Remember(byte[] piece)
    {
        var now = Environment.TickCount64;
        foreach (var part in answers!.Parts)
        {
            if (part.Head)
            {
                screen = kind!.Pictures.Contains(part.Id);
                if (screen && now - screensSince > Burst)
                {
                    screens.SetLength(0);
                    (screensWhole, screensSince) = (0, now);
                }
            }

            if (!screen) continue;
            screensLast = now;
            screens.Write(piece, part.Start, part.Length);
            if (part.Tail) screensWhole = (int)screens.Length;
            if (screens.Length <= MostKept) continue;
            screens.SetLength(0);
            (screensWhole, screen) = (0, false);
        }
    }

    // what the clock decides: the screen of a viewer that came to an instrument that sends none, and an instrument that
    // does not answer
    void Mind()
    {
        while (true)
        {
            Thread.Sleep(250);
            var now = Environment.TickCount64;
            lock (instrument)
            {
                // between two packs only
                if (greeting != null && !answers!.Open)
                    foreach (var client in instrument)
                    {
                        if (client.Shown || !client.Greeted || now - client.Joined < 500 || network.Contains(client) && !Shared) continue;
                        client.Shown = true;
                        if (screensWhole == 0 || now - screensLast < 500) continue; // none yet, or they are coming
                        (client.InStep, client.Skips) = (true, false);
                        client.Post(screens.GetBuffer().AsSpan(0, screensWhole).ToArray());
                    }
            }

            // a session that says nothing to what it is sent, or never greets: every instrument answers GetState, one
            // that does not has lost the stream ( it stops then, Tap.cs ) and a new session finds it
            var since = Volatile.Read(ref waits);
            if (since == 0) continue;
            if (now - since > 10_000 && !probed && greeting != null)
            {
                probed = true;
                ToInstrument([(byte)org.unirail.AdHocScope.Viewer.GetState.__id_]);
            }

            // an instrument may be silent for long while it is busy ( installing, a long record ): it is given the time
            if (now - since <= (greeting == null ? 5_000 : 45_000)) continue;
            Volatile.Write(ref waits, 0);
            lock (cable) pipe?.Dispose(); // the thread of the cable finds it closed and opens it anew
        }
    }

    readonly Turbo turbo = new(); // under `instrument`

    // A Blue Pill is given the silence its turbo captures need ( Turbo.cs ). On a thread of its own: the one of the
    // cable has to go on reading while the reads of the rest end
    void Rests()
    {
        var ms = 0;
        while (true)
        {
            // what has changed is answered at once; a rest that brought nothing is taken again after a while
            turbo.Changed.WaitOne(ms > 0 ? 60 : Timeout.Infinite);
            lock (instrument)
                ms = greeting != null && instrument.Count > 0 ? turbo.Rest : 0;
            if (ms == 0) continue;
            lock (cable) // nothing is written meanwhile: the instrument does not listen
                try
                {
                    (pipe as UsbPipe)?.Rest(ms);
                }
                catch (Exception e) when (e is IOException or ScopeException or ObjectDisposedException)
                {
                    // the thread that reads finds the cable gone
                }
        }
    }

    // what the gateway takes note of as it passes by: a VDS3102 tells how it is reached, a Blue Pill what it captures
    void Heard(org.unirail.AdHoc.Connection.Receiver.BytesDst pack)
    {
        turbo.Heard(pack, answers!.Value);
        switch (pack)
        {
            case org.unirail.AdHocScope.Viewer.VDS3102_.Info { firmware: { Length: > 0 } firmware }:
                // told with every state: said once to a session
                if (!takes && TakesGatewayAt(firmware)) takes = say = true;
                break;
            case org.unirail.AdHocScope.Viewer.VDS3102_.Network { hostname: { Length: > 0 } host } names:
                called = (host, names.name ?? "");
                Advertise();
                break;
            case org.unirail.AdHocScope.Viewer.VDS3102_.Security security:
                told = security.lan;
                locked = security.lan != org.unirail.AdHocScope.Viewer.VDS3102_.LanSecurity.Open;
                if (locked)
                    foreach (var client in instrument.Where(network.Contains).ToArray()) client.Drop();
                Advertise();
                break;
        }
    }

    /// <summary>The bytes of a GatewayAt: the addresses of this computer and the port of the gateway.</summary>
    static byte[] GatewayAt(uint[] addresses, ushort port)
    {
        var connection = new org.unirail.AdHocScope.VDS3102Link.Connection();
        connection.External(new Offline());
        var pack = new org.unirail.AdHocScope.Viewer.VDS3102_.GatewayAt { port = port };
        pack.addresses([.. addresses]);
        org.unirail.AdHocScope.VDS3102Link.Actor0.Start.send(pack, connection);
        var bytes = new byte[64];
        var n = 0;
        for (int read; n < bytes.Length && 0 < (read = connection.transmitter.Read(bytes, n, bytes.Length - n));)
            n += read;
        return bytes[..n];
    }

    /// <summary>Whether a firmware of this name, "adhoc version, date", knows GatewayAt: from 1.2 on.</summary>
    static bool TakesGatewayAt(string firmware) =>
        firmware.Split(' ', ',') is ["adhoc", var number, ..] && Version.TryParse(number, out var version) && version >= new Version(1, 2);

    /// <summary>The IPv4 addresses this computer has in its networks, as GatewayAt carries them: the instrument compares
    /// them with the address a page of its own comes from. Those of interfaces with a way out go first, a computer may
    /// have more than the pack takes.</summary>
    static uint[] Computer()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(a => a.OperationalStatus == OperationalStatus.Up && a.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(a => a.GetIPProperties())
                .OrderByDescending(p => p.GatewayAddresses.Count)
                .SelectMany(p => p.UnicastAddresses)
                .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(u => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(u.Address.GetAddressBytes()))
                .Distinct()
                .Take(8)
                .ToArray();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    void ToInstrument(byte[] bytes)
    {
        Interlocked.CompareExchange(ref waits, Environment.TickCount64, 0); // an answer is due
        lock (cable)
        {
            try
            {
                pipe?.Write(bytes, bytes.Length);
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or ScopeException or ObjectDisposedException)
            {
                // the thread that reads finds the cable gone
            }
        }
    }

    /// <summary>A connection of its own to the instrument for one page, the bytes both ways as they are. The instrument is
    /// reached before the upgrade, so that a failure is told as one; on the thread of the request. For a page from the
    /// network only to an instrument that is encrypted: the handshake of Noise goes first ( a length, 48, and that many
    /// bytes, sealed.ts ) and nothing more until it is answered. One in the clear says the id of its link instead, and
    /// the page is let go: through here it would pass by what FromNetwork stops.</summary>
    void Relay(Request request, bool fromNetwork = false)
    {
        IBytePipe link;
        try
        {
            if (source?.Lan is not { } dial) throw new ScopeException("the instrument is another one now");
            link = dial();
        }
        catch (ScopeException e)
        {
            request.Refuse(503, e.Message);
            return;
        }
        var client = Accept(request, fromNetwork);
        bool shaken = false, answered = !fromNetwork;
        client.Take = message =>
        {
            if (!Volatile.Read(ref answered))
            {
                if (shaken || message.Length != 49 || message[0] != 48)
                {
                    client.Close();
                    return;
                }

                shaken = true;
            }

            try
            {
                link.Write(message, message.Length);
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
            {
                client.Close();
            }
        };
        client.Opened = () => new Thread(() =>
        {
            try
            {
                var buffer = new byte[1 << 16];
                // a piece that can not be kept would break the encrypted stream: the page is let go instead
                while (link.Read(buffer) is var n)
                {
                    if (n > 0 && !Volatile.Read(ref answered))
                    {
                        if (buffer[0] != 48) break;
                        Volatile.Write(ref answered, true);
                    }

                    if (!client.Post(buffer.AsSpan(0, n).ToArray())) break;
                }
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or ObjectDisposedException) { }
            client.Close();
        }) { IsBackground = true, Name = "sealed" }.Start();
        client.Gone = () =>
        {
            Forget(client);
            link.Dispose();
        };
    }

    /// <summary>A viewer of the instrument, or one among the viewers.</summary>
    void Join(Request request, bool among, bool fromNetwork = false)
    {
        var client = Accept(request, fromNetwork);
        if (among && request.Origin != null)
            lock (viewers)
                pages.Add(client);
        // the last captures are for a page, which shows them to a person; a program would take one for new
        client.Shown = request.Origin == null;
        Enter(client, among, fromNetwork);
    }

    /// <summary>A driver of this process joins: the recorder, the AI of the console, a command of MCP.</summary>
    GatewayPipe.IInside Inside(string path)
    {
        var client = new Inner { Shown = true };
        Enter(client, path == "/v", false);
        client.Opened!();
        return client;
    }

    void Enter(Client client, bool among, bool fromNetwork)
    {
        var list = among ? viewers : instrument;
        client.Take = among
            ? message =>
            {
                lock (viewers)
                    foreach (var other in viewers)
                        if (other != client) other.Post(message);
            }
            : message => FromViewer(client, message, fromNetwork);
        client.Opened = () =>
        {
            lock (list)
            {
                list.Add(client);
                client.Joined = Environment.TickCount64;
                if (fromNetwork) network.Add(client);
                // from the network: the greeting waits until the instrument may be shared ( Spread )
                if (!among && greeting != null && (!fromNetwork || Shared)) client.Greeted = client.Post(greeting);
            }
        };
        client.Gone = () =>
        {
            Forget(client);
            lock (list) list.Remove(client);
            lock (instrument) network.Remove(client);
            lock (viewers) pages.Remove(client);
        };
    }

    Peer Accept(Request request, bool fromNetwork = false)
    {
        var peer = request.Accept();
        if (request.Outside && !fromNetwork) // the open port is not taken away with the server for outside
            lock (outside) outside.Add(peer);
        return peer;
    }

    void Forget(Client client)
    {
        if (client is Peer peer)
            lock (outside) outside.Remove(peer);
    }

    /// <summary>GET: the server for outside as it is now; POST: changes it. For a page of this computer alone: who came
    /// from outside changes nothing and does not learn the secret.</summary>
    async Task Control(Request request)
    {
        if (request.Outside)
        {
            await request.Refuse(404, "nothing here");
            return;
        }
        if (request.Method == "POST" && access.Set(Encoding.UTF8.GetString(request.Body)) is { } wrong)
        {
            await request.Refuse(400, wrong);
            return;
        }
        string state;
        lock (fronts)
            state = $"{access}listening={(front != null ? "on" : "off")}\ntaken={(taken ? "yes" : "no")}\nhere={(access.Lan ? Here() : "")}\n";
        await request.Respond(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(state));
    }

    /// <summary>A page of elsewhere has nothing to ask of the MCP server, with the key of the gateway or without; who
    /// knows the secret may be anywhere.</summary>
    static bool Foreign(Request request) => request.Prefix.Length == 0 && request.Origin is { } origin && !Web.LocalPage(origin);

    /// <summary>A POST of the MCP server is the library's ( Pages.Commands ): it reads the body and speaks the protocol.
    /// It is taken at /m and at '/': so the one link of the secret path serves a browser ( GET, the page ) and a chat.
    /// null: the request is served here, and here it is refused.</summary>
    Commands? Commanded(Request request) =>
        request.Method == "POST" && request.Path is "/" or "/m" or "/m/" && !Foreign(request) ? mcp?.Commands : null;

    /// <summary>The page of the viewer: one file, read as it is asked for.</summary>
    static async Task Page(Request request, string file) =>
        await request.Respond(200, "text/html; charset=utf-8", await File.ReadAllBytesAsync(file));

    async Task Serve(Request request)
    {
        var path = request.Path;
        // every path is one letter, and it alone tells the paths apart; '/': the page
        var letter = path.Length == 2 || path.Length > 2 && path[2] == '/' ? path[1] : path == "/" ? '/' : ' ';
        if (letter == 'm')
        {
            if (mcp == null)
                await request.Refuse(404, "nothing here");
            else if (request.WantsSocket)
                await request.Refuse(400, "the MCP server is not a WebSocket");
            else if (Foreign(request))
                await request.Refuse(403, "not for pages from elsewhere");
            else if (request.Method is not ("GET" or "POST"))
                await request.Refuse(405, "only GET and POST here");
            else
                await mcp.Serve(request, path[2..]);
            return;
        }
        if (request.Method != "GET" && !(letter is 'c' or 'j' or 'd' or 'b' && request.Method == "POST"))
        {
            await request.Refuse(405, "only GET here");
            return;
        }
        switch (letter)
        {
            case 'i' or 'v' when request.WantsSocket:
                Join(request, letter == 'v');
                return;
            // "network": the instrument is reached over the network with no key of the gateway's own, so what /i says
            // is proved by nobody. A page that holds a key of an instrument asks before it takes such a line
            case 'c':
                await Control(request);
                return;
            // a repair job: the photos, the marks of the AI and the answers of the person ( JobWeb.cs )
            case 'j':
                await JobWeb.Serve(request, path[2..]);
                return;
            // the commands of the program for the page, and the big files it looks at ( Do.cs )
            case 'd' or 'b':
                await Do.Serve(request, letter, Runner);
                return;
            case 'n':
                await request.Respond(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(source?.Lan != null ? "network" : "direct"));
                return;
            // the link to the instrument, for whoever got no answer through it: "there|lost seconds [why]", and how many
            // viewers are joined
            case 'q':
                await request.Respond(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(Said()));
                return;
            case 's' when request.WantsSocket && source?.Lan != null:
                Relay(request);
                return;
            // a chat that listens for messages of the server at the link: there is no stream here, and it is told so
            case '/' when request.Header("accept")?.Contains("text/event-stream") == true:
                await request.Refuse(405, "no stream here: POST the messages");
                return;
            case '/' when page != null && File.Exists(page):
                await Page(request, page);
                return;
            // what the tool can do, for whoever has the address of the gateway alone; the key or a page of this computer,
            // as for the rest ( Web ); the text tells neither the key nor the secret
            case 'h':
                await request.Respond(200, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(AdHocScope.Discover.Served(path)));
                return;
        }
        await request.Refuse(404, "nothing here: the paths are listed at /h");
    }
}
