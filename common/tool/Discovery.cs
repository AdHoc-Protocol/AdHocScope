// How the gateway is found in the local network: the way the instrument itself is ( the VDS3102's firmware,
// firmware/src/adhoc/discovery.c ), under the instrument's name with "Gateway" in front.
//
// mDNS with DNS-SD ( RFC 6762, 6763 ): the gateway is <host>.local and offers "_http._tcp", its page. No "_adhoc._tcp":
// that is the protocol on a bare TCP port, which a gateway does not have.
// SSDP ( UPnP ): Windows lists it in the Network folder of Explorer, and a double click opens its page. The description
// it reads from there is Description().
//
// Simplified as in the instrument: no probing for the names before they are announced and no renaming on a conflict, no
// known-answer suppression. IPv4 only. Every network of the computer is told the address the computer has in it.
//
// This computer is the exception: it hears itself in all its networks, Windows keeps for the icon whichever address it
// likes, often that of a virtual machine's adapter, and a double click needs it to be the one of the page. So it is told
// one address only, the chief one: of the first adapter with a router. SSDP announcements are sent there alone, and of
// its own searches only that from the chief address is answered; other computers are answered in their network.
//
// As the gateway goes it takes its names back. One that was killed cannot: Windows keeps its icon until the max-age of
// the last SSDP announcement is over, so that is short, far below the 1800 s UPnP asks for.
//
// Two gateways of one computer that would go under one name ( two instruments of one product that name no host ): the
// second puts 2 behind its names, and so on. Each holds a named mutex, which goes with its process however that ends.

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace AdHocScope.Files;

/// <summary>What a gateway says it is. Friendly - the name Windows lists; Instance - the same as one DNS label; Host -
/// without ".local".</summary>
internal sealed record Announced(string Friendly, string Instance, string Host, string Maker, string Model, string Serial)
{
    const string Head = "Gateway", Powered = "powered by AdHoc protocol", Tail = "gateway"; // Tail: of the host name
    const int Label = 63 - 3; // bytes of one DNS label, less what Numbered() may add

    /// <summary>product: "OWON VDS3102"; host: the instrument's own name in the network, null - it has none; name: what
    /// its owner calls it, "" - nothing; usb: the gateway has the instrument by a USB cable, not over the network.</summary>
    public static Announced Of(string product, string? host, string name, bool usb)
    {
        // the instrument names itself owon-vds3102-<serial>
        var serial = host is { Length: > 0 } && host.LastIndexOf('-') is >= 0 and var at ? host[(at + 1)..] : "";
        var number = serial.Length > 0 ? $"({serial})" : "";
        string Joined(params string[] words) => string.Join(' ', words.Where(w => w.Length > 0));
        // The owner's wording: "Gateway" first - the icon's label is short and must not lose it - and no product name where
        // the serial number or the given name tells which instrument it is.
        var kind = number.Length > 0 || name.Length > 0 ? "" : product;
        // "USB Gateway": the one at the cable. It is another entry than the gateway of the same instrument over the network,
        // also when both run on one computer, so its host name, and with it its UUID, is its own
        var head = usb ? "USB " + Head : Head;
        var friendly = Joined(head, Powered, kind, number, name);
        // a label too long loses its middle ( "powered by ..." ), as the instrument's does; then the end of the name
        var instance = friendly;
        var kept = name;
        while (Encoding.UTF8.GetByteCount(instance) > Label && (instance = Joined(head, kind, number, kept)) is var _
               && Encoding.UTF8.GetByteCount(instance) > Label && kept.Length > 0)
            kept = kept[..^(char.IsLowSurrogate(kept[^1]) ? 2 : 1)];
        var own = host is { Length: > 0 } ? host : "adhocscope-" + new string([.. product.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')]);
        return new Announced(friendly, instance, $"{own}-{(usb ? "usb-" : "")}{Tail}", product.Split(' ')[0], product, serial);
    }

    /// <summary>As the gateway of this computer with that number under one name; the first has none.</summary>
    public Announced Numbered(int number) => number < 2 ? this :
        this with { Friendly = $"{Friendly} {number}", Instance = $"{Instance} {number}", Host = $"{Host}-{number}" };
}

/// <summary>Answers mDNS and SSDP for one page served at `port` of every address of this computer.</summary>
internal sealed class Discovery : IDisposable
{
    const int MdnsPort = 5353, SsdpPort = 1900, SsdpMaxAge = 120, SsdpEvery = 40, LookEvery = 30;
    const int A = 1, Ptr = 12, Txt = 16, Aaaa = 28, Srv = 33, Nsec = 47, Any = 255;
    const string Services = "_services._dns-sd._udp.local", Http = "_http._tcp.local";
    // Only this type gets Windows' router icon in the Network folder ( it heeds neither categories nor an iconList
    // there ). The description has no services and no devices within, so a port-mapping client finds nothing to use.
    const string DeviceType = "urn:schemas-upnp-org:device:InternetGatewayDevice:1";
    static readonly IPAddress MdnsGroup = IPAddress.Parse("224.0.0.251"), SsdpGroup = IPAddress.Parse("239.255.255.250");

    readonly int port;
    readonly object sync = new();
    readonly Socket? mdns, ssdp;
    readonly Timer clock;
    readonly HashSet<int> joined = [];
    Dictionary<int, IPAddress> networks = []; // by the index of the adapter, those with a router first
    (int Index, IPAddress? Address) chief;     // the first of them that has a router, else the first
    Announced? who;
    (Mutex? Held, string Host, int Number) place; // among the gateways of this computer that go under one name
    bool gone;                                    // disposed: nothing is announced any more
    int announcements, wait, since, sinceSsdp;

    public Discovery(int port)
    {
        this.port = port;
        mdns = Open(MdnsPort, 255);
        ssdp = Open(SsdpPort, 2);
        Look();
        if (mdns != null) Listen(mdns, "mdns", Query);
        if (ssdp != null) Listen(ssdp, "ssdp", Search);
        clock = new Timer(_ => Tick(), null, 1000, 1000);
    }

    /// <summary>Announces this from now on; another name than before takes the former one back.</summary>
    public void Show(Announced next)
    {
        lock (sync)
        {
            if (gone) return;
            next = next.Numbered(Number(next.Host));
            if (who == next) return;
            if (who != null) Notify(goodbye: true);
            var unsaid = who?.Host != next.Host;
            who = next;
            if (unsaid) Notify(goodbye: true); // what a gateway that was killed left behind under this name is forgotten
            (announcements, wait, since) = (3, 0, 0);
        }
    }

    // the lowest number that no gateway of this computer holds for that host name. Under `sync`
    int Number(string host)
    {
        if (place.Host == host) return place.Number;
        place.Held?.Dispose();
        place = (null, host, 1);
        for (var number = 1; number < 100; number++)
            try
            {
                var held = new Mutex(false, $"Global\\AdHocScope.announced.{host}.{number}", out var made);
                if (made)
                    return (place = (held, host, number)).Number;
                held.Dispose();
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException) { } // another user's
        return place.Number;
    }

    /// <summary>The addresses of this computer that are told, for the log of the gateway.</summary>
    public string[] Addresses { get { lock (sync) return [.. networks.Values.Select(a => a.ToString())]; } }

    public void Dispose()
    {
        lock (sync)
        {
            if (who != null) Notify(goodbye: true);
            (who, gone) = (null, true);
            place.Held?.Dispose();
        }
        clock.Dispose();
        mdns?.Dispose();
        ssdp?.Dispose();
    }

    /// <summary>The UPnP description. host: the Host the asker used, which is an address of ours that it reaches.</summary>
    public string Description(string host)
    {
        lock (sync)
        {
            if (who is not { } me) return "";
            static string Xml(string text) => SecurityElement.Escape(text);
            return "<?xml version=\"1.0\"?>\r\n<root xmlns=\"urn:schemas-upnp-org:device-1-0\">" +
                   "<specVersion><major>1</major><minor>0</minor></specVersion>" +
                   $"<device><deviceType>{DeviceType}</deviceType><friendlyName>{Xml(me.Friendly)}</friendlyName>" +
                   $"<manufacturer>{Xml(me.Maker)}</manufacturer><modelDescription>AdHocScope gateway</modelDescription>" +
                   $"<modelName>{Xml(me.Model)}</modelName><modelURL>https://github.com/AdHoc-Protocol/AdHoc-protocol</modelURL>" +
                   $"<serialNumber>{Xml(me.Serial)}</serialNumber><UDN>{Uuid(me)}</UDN>" +
                   $"<presentationURL>http://{Xml(host)}/</presentationURL></device></root>\r\n";
        }
    }

    // the same at every start, and not that of the instrument: this computer's gateway of that instrument. The device type
    // is in it: Windows keeps what it once learnt of a UUID, the icon among it
    static string Uuid(Announced me) => "uuid:" + new Guid(MD5.HashData(Encoding.UTF8.GetBytes($"{Environment.MachineName}|{me.Host}|{DeviceType}")));

    // ------------------------------------------------------------------------------------------- the sockets

    /// <summary>A socket beside those of the system that listen at the same port; null: it could not be had.</summary>
    static Socket? Open(int at, int hops)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Bind(new IPEndPoint(IPAddress.Any, at));
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true);
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, hops);
            return socket;
        }
        catch (SocketException e)
        {
            Console.WriteLine($"gateway: UDP port {at} is not to be had, the gateway is not announced there: {e.Message}");
            socket.Dispose();
            return null;
        }
    }

    // the adapters as they are now; a group is joined once on each
    void Look()
    {
        var found = new Dictionary<int, IPAddress>();
        var routed = new List<(bool Router, int Index, IPAddress Address)>();
        try
        {
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || !adapter.SupportsMulticast ||
                    adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                var properties = adapter.GetIPProperties();
                // 169.254: an adapter that was given no address
                if (properties.UnicastAddresses.Select(u => u.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork &&
                        !a.ToString().StartsWith("169.254.", StringComparison.Ordinal)) is { } address)
                    routed.Add((properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)),
                                properties.GetIPv4Properties().Index, address));
            }
            // an adapter with a router is the first: those of virtual machines are not what another computer could open
            foreach (var one in routed.OrderByDescending(n => n.Router))
                found[one.Index] = one.Address;
        }
        catch (NetworkInformationException e)
        {
            Console.WriteLine($"gateway: the adapters of this computer cannot be read: {e.Message}");
        }
        lock (sync)
        {
            var head = routed.OrderByDescending(n => n.Router).FirstOrDefault();
            chief = (head.Index, head.Address);
            var changed = !found.OrderBy(n => n.Key).SequenceEqual(networks.OrderBy(n => n.Key));
            networks = found;
            foreach (var index in found.Keys)
                if (joined.Add(index))
                {
                    Join(mdns, MdnsGroup, index);
                    Join(ssdp, SsdpGroup, index);
                }
            joined.IntersectWith(found.Keys); // an adapter that comes back is joined again
            if (changed && who != null) (announcements, wait, since) = (3, 0, 0);
        }
    }

    static void Join(Socket? socket, IPAddress group, int index)
    {
        try { socket?.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(group, index)); }
        catch (SocketException) { } // joined already, or an adapter without multicast
        catch (ObjectDisposedException) { } // an adapter that came as the gateway went
    }

    void Listen(Socket socket, string name, Action<byte[], int, IPEndPoint, IPAddress> heard) => new Thread(() =>
    {
        var buffer = new byte[9000];
        var told = false;
        while (true)
            try
            {
                var flags = SocketFlags.None;
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                var n = socket.ReceiveMessageFrom(buffer, 0, buffer.Length, ref flags, ref from, out var packet);
                IPAddress? own;
                lock (sync) own = networks.GetValueOrDefault(packet.Interface);
                // from this computer itself: any of its addresses serves
                if (own == null && IPAddress.IsLoopback(((IPEndPoint)from).Address)) own = IPAddress.Loopback;
                if (own != null) heard(buffer, n, (IPEndPoint)from, own);
            }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) when (socket.SafeHandle.IsClosed) { return; }
            catch (SocketException) { } // what a sender did not take comes back as an error of the next receive
            catch (Exception e) // anyone in the network can send here: a packet that cannot be handled is skipped
            {
                if (!told) Console.WriteLine($"gateway: an {name} packet was skipped: {e.Message}");
                told = true;
            }
    }) { IsBackground = true, Name = name }.Start();

    void Send(Socket? socket, byte[] bytes, IPEndPoint to)
    {
        try { socket?.SendTo(bytes, to); }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { } // that network is gone
    }

    // to the group, once in every network ( or in that of `only` ), each told our address there
    void ToEvery(Socket? socket, IPAddress group, int to, Func<IPAddress, byte[]> message, int? only = null)
    {
        foreach (var (index, own) in networks.Where(n => only == null || n.Key == only))
            try
            {
                socket?.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, IPAddress.HostToNetworkOrder(index));
                Send(socket, message(own), new IPEndPoint(group, to));
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
    }

    // ------------------------------------------------------------------------------------------- time

    void Tick()
    {
        if (++sinceSsdp % LookEvery == 0) Look();
        lock (sync)
        {
            if (who == null) return;
            if (announcements > 0 && since++ >= wait)
            {
                announcements--;
                (since, wait) = (0, wait == 0 ? 0 : wait * 2);
                if (wait == 0) wait = 1; // at once, after 1 s, after 2 s more
                Notify(goodbye: false);
            }
            else if (sinceSsdp % SsdpEvery == 0)
                Alive(goodbye: false);
        }
    }

    void Notify(bool goodbye)
    {
        ToEvery(mdns, MdnsGroup, MdnsPort, own => Answer([.. Present.Where(r => r != Record.Nsec)], own, 0, [], 0, legacy: false, goodbye));
        Alive(goodbye);
    }

    // ------------------------------------------------------------------------------------------- SSDP

    string[] Targets() => ["upnp:rootdevice", Uuid(who!), DeviceType];

    string Usn(string target) => target == Uuid(who!) ? target : $"{Uuid(who!)}::{target}";

    void Alive(bool goodbye)
    {
        foreach (var target in Targets())
            ToEvery(ssdp, SsdpGroup, SsdpPort, own => Encoding.ASCII.GetBytes(
                $"NOTIFY * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nNTS: ssdp:{(goodbye ? "byebye" : "alive")}\r\nNT: {target}\r\n" +
                $"USN: {Usn(target)}\r\n{Where(own)}"), goodbye ? null : chief.Index);
    }

    string Where(IPAddress own) => $"CACHE-CONTROL: max-age={SsdpMaxAge}\r\nSERVER: AdHocScope UPnP/1.0 gateway/1\r\n" +
                                   $"LOCATION: http://{own}:{port}/upnp.xml\r\n\r\n";

    void Search(byte[] bytes, int n, IPEndPoint from, IPAddress own)
    {
        var text = Encoding.ASCII.GetString(bytes, 0, n);
        if (!text.StartsWith("M-SEARCH * HTTP/1.1", StringComparison.Ordinal)) return;
        var wanted = text.Split("\r\n").FirstOrDefault(l => l.StartsWith("ST:", StringComparison.OrdinalIgnoreCase))?[3..].Trim();
        lock (sync)
        {
            if (who == null || wanted == null) return;
            // a search of this computer itself: see the head of the file
            if ((IPAddress.IsLoopback(from.Address) || networks.ContainsValue(from.Address)) && !from.Address.Equals(chief.Address)) return;
            foreach (var target in Targets())
                if (wanted == "ssdp:all" || wanted == target)
                    Send(ssdp, Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nEXT:\r\nST: {target}\r\nUSN: {Usn(target)}\r\n{Where(own)}"), from);
        }
    }

    // ------------------------------------------------------------------------------------------- mDNS

    enum Record { Enum, Pointer, Service, Text, Address, Nsec }

    static readonly Record[] Present = [Record.Enum, Record.Pointer, Record.Service, Record.Text, Record.Address, Record.Nsec];

    void Query(byte[] m, int length, IPEndPoint from, IPAddress own)
    {
        // a query: not a response, opcode 0
        if (length < 12 || (m[2] & 0xF8) != 0) return;
        var questions = Math.Min(m[4] << 8 | m[5], 16);
        var at = 12;
        var asked = new HashSet<Record>();
        lock (sync)
        {
            if (who is not { } me) return;
            var host = me.Host + ".local";
            var service = me.Instance.Replace(".", "\\.") + "." + Http;
            for (var q = 0; q < questions; q++)
            {
                if (ReadName(m, length, ref at) is not { } name || at + 4 > length) return;
                var type = m[at] << 8 | m[at + 1];
                var kind = (m[at + 2] << 8 | m[at + 3]) & 0x7FFF; // the top bit: "answer me alone"
                at += 4;
                if (kind is not (1 or 255)) continue;
                bool Is(string other) => name.Equals(other, StringComparison.OrdinalIgnoreCase);
                if (Is(host)) asked.UnionWith(type is A or Any ? [Record.Address] : type == Aaaa ? [Record.Nsec] : []);
                else if (Is(Services) && type is Ptr or Any) asked.Add(Record.Enum);
                else if (Is(Http) && type is Ptr or Any) asked.Add(Record.Pointer);
                else if (Is(service)) asked.UnionWith(type == Srv ? [Record.Service] : type == Txt ? [Record.Text] : type == Any ? [Record.Service, Record.Text] : []);
            }
            if (asked.Count == 0) return;
            if (from.Port != MdnsPort) // a one-shot query: to its sender, with its id and questions
                Send(mdns, Answer(asked, own, (ushort)(m[0] << 8 | m[1]), m.AsSpan(12, at - 12).ToArray(), questions, legacy: true, goodbye: false), from);
            else
                foreach (var (index, address) in networks)
                    if (address.Equals(own))
                    {
                        mdns!.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, IPAddress.HostToNetworkOrder(index));
                        Send(mdns, Answer(asked, own, 0, [], 0, legacy: false, goodbye: false), new IPEndPoint(MdnsGroup, MdnsPort));
                    }
        }
    }

    // the answer, and what the asker will want next
    byte[] Answer(ICollection<Record> asked, IPAddress own, ushort id, byte[] echo, int questions, bool legacy, bool goodbye)
    {
        var more = new HashSet<Record>();
        if (asked.Contains(Record.Pointer)) more.UnionWith([Record.Service, Record.Text]);
        if (asked.Contains(Record.Service) || more.Contains(Record.Service)) more.UnionWith([Record.Address, Record.Nsec]);
        if (asked.Contains(Record.Address)) more.Add(Record.Nsec);
        if (asked.Contains(Record.Nsec)) more.Add(Record.Address);
        more.ExceptWith(asked);

        var message = new List<byte>(512);
        Put16(message, id);
        Put16(message, 0x8400); // a response, authoritative
        Put16(message, echo.Length > 0 ? questions : 0);
        Put16(message, asked.Count);
        Put16(message, 0);
        Put16(message, more.Count);
        message.AddRange(echo);
        foreach (var record in Present.Where(asked.Contains).Concat(Present.Where(more.Contains)))
            Write(message, record, own, legacy, goodbye);
        return [.. message];
    }

    void Write(List<byte> message, Record record, IPAddress own, bool legacy, bool goodbye)
    {
        var me = who!;
        string[] host = [me.Host, "local"], http = Http.Split('.'), service = [me.Instance, .. http];
        var data = new List<byte>();
        string[] name;
        int type;
        var (unique, ttl) = (true, 4500u);
        switch (record)
        {
            case Record.Enum:
                (name, type, unique) = (Services.Split('.'), Ptr, false);
                Put(data, http);
                break;
            case Record.Pointer:
                (name, type, unique) = (http, Ptr, false);
                Put(data, service);
                break;
            case Record.Service:
                (name, type, ttl) = (service, Srv, 120);
                Put16(data, 0); // priority, weight
                Put16(data, 0);
                Put16(data, port);
                Put(data, host);
                break;
            case Record.Text:
                (name, type) = (service, Txt);
                var path = "path=/"u8;
                data.Add((byte)path.Length);
                data.AddRange(path);
                break;
            case Record.Address:
                (name, type, ttl) = (host, A, 120);
                data.AddRange(own.GetAddressBytes());
                break;
            default: // of the host there is an A and nothing else, AAAA is not to be waited for
                (name, type, ttl) = (host, Nsec, 120);
                Put(data, host);
                data.AddRange([0, 1, 0x40]); // window 0, one byte of bits, type 1
                break;
        }
        if (goodbye && record is not (Record.Address or Record.Nsec)) ttl = 0;
        if (legacy && ttl > 10) ttl = 10; // for a querier that does not listen for changes
        Put(message, name);
        Put16(message, type);
        Put16(message, unique && !legacy ? 0x8001 : 1); // "this is all there is of this name and type"
        Put16(message, (int)(ttl >> 16));
        Put16(message, (int)ttl);
        Put16(message, data.Count);
        message.AddRange(data);
    }

    static void Put16(List<byte> to, int value) => to.AddRange([(byte)(value >> 8), (byte)value]);

    static void Put(List<byte> to, string[] labels)
    {
        foreach (var label in labels)
        {
            var bytes = Encoding.UTF8.GetBytes(label);
            to.Add((byte)bytes.Length);
            to.AddRange(bytes);
        }
        to.Add(0);
    }

    // the name at `at`, its labels with dots ( a dot inside a label as "\." ); `at` goes behind it. null: not a name
    static string? ReadName(byte[] m, int length, ref int at)
    {
        var name = new StringBuilder();
        var (p, behind) = (at, 0);
        for (var jumps = 0; ;)
        {
            if (p >= length) return null;
            int c = m[p];
            if (c == 0) break;
            if ((c & 0xC0) == 0xC0) // the rest is elsewhere in the message
            {
                if (p + 1 >= length || ++jumps > 8) return null;
                if (behind == 0) behind = p + 2;
                p = (c & 0x3F) << 8 | m[p + 1];
                continue;
            }
            if (c > 63 || p + 1 + c > length || name.Length > 255) return null;
            if (name.Length > 0) name.Append('.');
            name.Append(Encoding.UTF8.GetString(m, p + 1, c).Replace(".", "\\."));
            p += 1 + c;
        }
        at = behind > 0 ? behind : p + 1;
        return name.ToString();
    }
}
