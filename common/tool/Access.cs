// The server for outside: a second server of the gateway, on a port of its own, off until the person switches it on.
// Everything on it is under a secret path. A tunnel the person runs points at it; or, if they choose that, the local
// network reaches it. All of this is set in the web page of the viewer and nowhere else ( /c ), and kept in the user's
// application data, so a restart changes nothing.

using System.Globalization;
using System.Security.Cryptography;

namespace AdHocScope.Files;

internal sealed class Access
{
    const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";
    public const int Least = 22, Most = 128, MostAddress = 200; // characters of a secret, of the tunnel's address

    readonly object sync = new();
    bool on, lan;
    int port; // 0: Usual
    string secret, address = "";

    /// <summary>The port while the person has chosen none.</summary>
    public int Usual = 8512;

    /// <summary>Told after every change.</summary>
    public Action? Changed;

    public Access()
    {
        on = Read("gateway.access") == "on";
        if (Read("gateway.secret") is { } kept && Fits(kept))
            secret = kept;
        else
            Write("gateway.secret", secret = Made());
        foreach (var line in (Read("gateway.outside") ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (line.StartsWith("port=", StringComparison.Ordinal) && Number(line["port=".Length..]) is { } p)
                port = p;
            else if (line == "lan=on")
                lan = true;
            else if (line.StartsWith("address=", StringComparison.Ordinal) && Fine(line["address=".Length..]))
                address = line["address=".Length..];
    }

    public bool On { get { lock (sync) return on; } }
    public bool Lan { get { lock (sync) return lan; } }
    public int Port { get { lock (sync) return port == 0 ? Usual : port; } }
    public string Secret { get { lock (sync) return secret; } }

    static bool Fits(string word) => word.Length is >= Least and <= Most && word.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    static bool Fine(string at) => at.Length <= MostAddress && !at.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));

    static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 65536 ? n : null;

    static string Made() => RandomNumberGenerator.GetString(Letters, 32);

    /// <summary>Lines `access=on|off`, `secret=new` or `secret=word`, `port=n`, `lan=on|off`, `address=url`. null: done,
    /// else what is wrong with them - then nothing was changed.</summary>
    public string? Set(string lines)
    {
        bool? wanted = null, network = null;
        string? word = null, at = null;
        int? number = null;
        foreach (var line in lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (line is "access=on" or "access=off")
                wanted = line == "access=on";
            else if (line is "lan=on" or "lan=off")
                network = line == "lan=on";
            else if (line == "secret=new")
                word = Made();
            else if (line.StartsWith("secret=", StringComparison.Ordinal))
            {
                if (!Fits(word = line["secret=".Length..]))
                    return $"a secret has {Least}..{Most} characters: letters, digits, - and _";
            }
            else if (line.StartsWith("port=", StringComparison.Ordinal))
            {
                if ((number = Number(line["port=".Length..])) == null)
                    return "a port is 1..65535";
            }
            else if (line.StartsWith("address=", StringComparison.Ordinal))
            {
                if (!Fine(at = line["address=".Length..].TrimEnd('/')))
                    return $"an address has no spaces and at most {MostAddress} characters";
            }
            else
                return "the lines are access=on|off, secret=new|<word>, port=<n>, lan=on|off and address=<url of the tunnel>";

        lock (sync)
        {
            if (wanted is { } to && to != on)
                Write("gateway.access", (on = to) ? "on" : "off");
            if (word != null)
                Write("gateway.secret", secret = word);
            if (number != null || network != null || at != null)
            {
                (port, lan, address) = (number ?? port, network ?? lan, at ?? address);
                Write("gateway.outside", $"port={port}\nlan={(lan ? "on" : "off")}\naddress={address}\n");
            }
        }

        Changed?.Invoke();
        return null;
    }

    public override string ToString()
    {
        lock (sync)
            return $"access={(on ? "on" : "off")}\nsecret={secret}\nport={(port == 0 ? Usual : port)}\nlan={(lan ? "on" : "off")}\naddress={address}\n";
    }

    static string At(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdHocScope", name);

    static string? Read(string name)
    {
        try
        {
            return File.Exists(At(name)) ? File.ReadAllText(At(name)).Trim() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static void Write(string name, string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(name))!);
            File.WriteAllText(At(name), text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"gateway: {name} is for this run only: {e.Message}");
        }
    }
}
