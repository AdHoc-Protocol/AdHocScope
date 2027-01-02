#:property PublishAot=false
#:project ../AdHocScope.csproj
// The gateway on a VDS3102, whose stream is plain, without the instrument: the Pulse_ of a silent line is relayed to
// the viewers and answered, and ends nothing; the lines of the log carry their time. Then the program as a gateway: MCP
// on its local port and the server for outside. The settings of that server are the user's: kept and put back.
// dotnet run common/tool/check-gateway/Check.cs

using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.RegularExpressions;
using AdHocScope;

var settings = new[] { "gateway.access", "gateway.secret", "gateway.outside" }
    .Select(name => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdHocScope", name)).ToArray();
var former = settings.Select(file => File.Exists(file) ? File.ReadAllBytes(file) : null).ToArray();
void PutBack()
{
    for (var i = 0; i < settings.Length; i++)
        if (former[i] is { } bytes)
            File.WriteAllBytes(settings[i], bytes);
        else
            File.Delete(settings[i]);
}
AppDomain.CurrentDomain.UnhandledException += (_, _) => PutBack();
Directory.CreateDirectory(Path.GetDirectoryName(settings[0])!);
File.WriteAllText(settings[0], "off"); // the server for outside is opened by this check alone
File.Delete(settings[2]);

var assembly = typeof(Tool).Assembly;
var failed = new List<string>();
void Check(bool ok, string what)
{
    if (!ok)
        failed.Add(what);
}

// ---- the log: every line with its time, but the indented ones of a stack trace
var stamped = assembly.GetType("AdHocScope.Files.Stamped")!;
var log = new StringWriter { NewLine = "\n" };
var writer = (TextWriter)Activator.CreateInstance(stamped, log)!;
writer.Write("gateway: there\nBYTES_DISTORTION at null\t0\n\nSystem.Exception: x\n   at y()\n");
writer.Write("in two ");
writer.Write("pieces\n");
var lines = log.ToString().Split('\n');
const string Time = @"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} ";
Check(Regex.IsMatch(lines[0], Time + "gateway: there$") && Regex.IsMatch(lines[1], Time + "BYTES") && Regex.IsMatch(lines[3], Time + "System") &&
      lines[2] == "" && lines[4] == "   at y()" && Regex.IsMatch(lines[5], Time + "in two pieces$"), "the log is not stamped so: " + log);

// ---- the gateway: an instrument that greets, then falls silent and says Pulse_ twice
var said = new StringWriter();
var console = Console.Out;
Console.SetOut(TextWriter.Synchronized(said));
var instrument = new Silent();
var free = new TcpListener(IPAddress.Loopback, 0);
free.Start();
var port = ((IPEndPoint)free.LocalEndpoint).Port;
free.Stop();
var gateway = assembly.GetType("AdHocScope.Files.Gateway")!;
var access = Activator.CreateInstance(assembly.GetType("AdHocScope.Files.Access")!)!;
Func<IBytePipe> open = () => instrument;
var source = Activator.CreateInstance(assembly.GetType("AdHocScope.Files.Source")!, "silent", open, "a silent instrument", null, true)!;
var made = gateway.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)[0]
    .Invoke([source, null, access, null]);
gateway.GetMethod("Start")!.Invoke(made, [port, "key"]);

const byte Link = 12, Pulse = 0xFF;
var heard = new List<byte>();
instrument.Says([Link]);
Thread.Sleep(300);
using (var viewer = new GatewayPipe($"127.0.0.1:{port}", "/i"))
{
    Check(viewer.Greeting() == Link, "a viewer is not greeted with the link of the instrument");
    Thread.Sleep(200);
    instrument.Says([Pulse]);
    Thread.Sleep(200);
    instrument.Says([Pulse]);
    var buffer = new byte[64];
    var reading = Task.Run(() =>
    {
        while (heard.Count < 2)
            heard.AddRange(buffer.AsSpan(0, viewer.Read(buffer)));
    });
    // a gateway that lets the session go closes the viewer: the read ends with that
    Check(reading.ContinueWith(_ => { }).Wait(3000) && heard is [Pulse, Pulse], "the viewer does not get the pulses: " + Convert.ToHexString([.. heard]));
}
Thread.Sleep(200);
Console.SetOut(console);

// before them the gateway has asked for the state of the session that began ( GetState, 0x11: its name in the network )
Check(instrument.Got() == "11FFFF", "the pulses are not answered: " + instrument.Got());
Check(!instrument.Closed, "a Pulse_ ends the session of the instrument");
var told = said.ToString();
Check(!told.Contains("Exception") && !told.Contains("BYTES_DISTORTION") && !told.Contains("does not parse"), "a Pulse_ is told as an error: " + told);

// ---- the whole of it as a chat meets it: the program as a gateway with no instrument, spoken to over MCP
var folder = Path.Combine(Path.GetTempPath(), "check-gateway-" + Environment.ProcessId);
var captures = Path.Combine(folder, "captures");
Directory.CreateDirectory(captures);
Environment.SetEnvironmentVariable("SCOPE_DATA", captures);
var shot = new AdHocScope.Capture { Rate = 500e3, Triggered = true, TriggerIndex = 500 };
shot.Channels = [new Channel("ch1", Enumerable.Range(0, 1000).Select(i => i / 100 % 2 * 5f).ToArray(), -5, 5)];
using (var s = (Scope)Activator.CreateInstance(assembly.GetType("AdHocScope.Vds3102")!, "127.0.0.1:1")!)
    s.Save("last", shot);

static int FreePort(int from = 8560)
{
    for (var p = from; p < from + 20; p++)
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, p);
            listener.Start();
            listener.Stop();
            return p;
        }
        catch (SocketException) { }
    throw new Exception($"no free port from {from}");
}

var at = FreePort();
var start = new System.Diagnostics.ProcessStartInfo("dotnet")
{
    WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
};
foreach (var word in new[] { assembly.Location, "gw", $"port={at}", "device=127.0.0.1:1" })
    start.ArgumentList.Add(word);
using var program = System.Diagnostics.Process.Start(start)!;
program.OutputDataReceived += (_, _) => { };
program.ErrorDataReceived += (_, _) => { };
program.BeginOutputReadLine();
program.BeginErrorReadLine();
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
var number = 0;
async Task<(bool Error, string Text)> Call(object arguments)
{
    var body = System.Text.Json.JsonSerializer.Serialize(new { jsonrpc = "2.0", id = ++number, method = "tools/call", @params = new { name = "c", arguments } });
    var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{at}/m") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
    request.Headers.Add("Accept", "application/json, text/event-stream");
    var reply = await (await http.SendAsync(request)).Content.ReadAsStringAsync();
    if (reply.StartsWith("event:") || reply.StartsWith("data:"))
        reply = reply.Split('\n').First(l => l.StartsWith("data:"))[5..];
    using var json = System.Text.Json.JsonDocument.Parse(reply);
    var result = json.RootElement.GetProperty("result");
    var text = string.Join("\n", result.GetProperty("content").EnumerateArray().Where(c => c.GetProperty("type").GetString() == "text").Select(c => c.GetProperty("text").GetString()));
    return (result.TryGetProperty("isError", out var failedCall) && failedCall.GetBoolean(), text);
}
(bool Error, string Text) Say(string command) => Call(new { c = command }).GetAwaiter().GetResult();

try
{
    for (var i = 0; ; i++)
        try
        {
            using var probe = new TcpClient("127.0.0.1", at);
            break;
        }
        catch (SocketException) when (i < 100)
        {
            Thread.Sleep(100);
        }

    var aliased = Call(new { command = "jb" }).GetAwaiter().GetResult();
    Check(!aliased.Error && aliased.Text.Contains("no job"), "the argument command is not taken as c: " + aliased.Text);
    var batch = Say("jb title=\"t\"\njb");
    Check(batch.Text.Contains("> jb\n") && !batch.Text.Contains("[0]"), "a batch echoes more than it must: " + batch.Text);
    var unknown = Say("jb\nxyzzy");
    Check(unknown.Error && unknown.Text.Contains("nothing of these lines was run"), "an unknown code of a batch does not say nothing ran: " + unknown.Text);
    var many = Say(string.Join('\n', Enumerable.Repeat("jb", 33)));
    Check(many.Error && many.Text.Contains("32"), "33 lines: " + many.Text);
    var api = Say("ap");
    Check(api.Text.Length < 200 && api.Text.Contains("code"), "ap gives a chat the C# API: " + api.Text.Length);
    var help = Say("h gw");
    Check(help.Text.Contains("MCP") && help.Text.Length < 4000 && !help.Text.Contains("adhocscope gw [rc] [ai]"), "h gw of a chat: " + help.Text.Length);
    var all = Say("h").Text;
    Check(!all.Contains("\nap ") && !all.Contains("\nai ") && all.Contains("wj"), "h lists a chat what it can not: " + all.Length);

    // a picture of the folder is a photo to mark: the screen itself
    Say("pc name=last save=board");
    var added = Say("ja board.png");
    Check(!added.Error && added.Text.Contains("added p1"), "ja does not take a bare name of the folder: " + added.Text);
    var marked = Say("jm p1 4,5 role=ch1\njr TP1 ch1 v=bad\njb");
    Check(marked.Text.Contains("TP1 = 2.50V mean") && marked.Text.Contains("5.00Vpp") && marked.Text.Contains("dot at p1 4,5"), "jr TP1 ch1 writes no measurement: " + marked.Text);
    var measured = Say("m file=missing.csv");
    Check(measured.Error, "a missing file is taken: " + measured.Text);
    var pictured = Say("pc name=last save=shot");
    Check(pictured.Text.Contains("picture: shot.png") && !pictured.Text.Contains("http://") && !pictured.Text.Contains(folder), "pc over MCP says its path or link: " + pictured.Text);
    Say("fp limits.rules\nch1 pp < 6");
    var verified = Say("vf limits.rules name=last");
    Check(!verified.Text.Contains("no file"), "vf does not take the bare name: " + verified.Text);

    // fp ends its text at a line .end, what follows are commands of the same call
    var both = Say("fp two.rules\nch1 pp < 6\n.end\nvf two.rules name=last\njb");
    Check(!both.Error && both.Text.Contains("written. Commands take it as two.rules") && both.Text.Contains("> jb") &&
          File.ReadAllText(Path.Combine(folder, "captures", "two.rules")).Trim() == "ch1 pp < 6", "fp with .end: " + both.Text);
    var wrong = Say("fp no.rules\nch1 pp < 6\n.end\nxyzzy");
    Check(wrong.Error && wrong.Text.Contains("nothing was written") && !File.Exists(Path.Combine(folder, "captures", "no.rules")), "fp before a wrong command: " + wrong.Text);
    var asked = Say("jm name=TP9 p1 8,9\njq \"Probe it then press Done\" ch1=TP9 wait=0.5");
    Check(asked.Text.Contains("ch1 on TP9") && asked.Text.Contains("no answer yet"), "jq with a mark and a wait over MCP: " + asked.Text);
    var used = Say("us 8661");
    Check(used.Error && used.Text.Contains("not a command here"), "a chat moves the gateway: " + used.Text);

    // a wait: told what waits and for how long, what is done at once; one behind it says so; cancel ends it
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var waiting = Say("jb\njw s=120\njb");
    Check(waiting.Text.Contains("job \"t\"") && waiting.Text.Contains("line 2 of 3: jw s=120") && waiting.Text.Contains("s left of 120") ,
        "a waiting batch does not say what waits: " + waiting.Text);
    var behind = Say("jb");
    Check(behind.Text.Contains("behind wj") && behind.Text.Contains("jw s=120"), "a call behind a wait does not say what it waits for: " + behind.Text);
    var cancelled = Say($"wj {System.Text.RegularExpressions.Regex.Match(waiting.Text, @"`wj (\d+)` gets").Groups[1].Value} cancel");
    Check(cancelled.Text.Contains("cancelled") && cancelled.Text.Contains("not run") && !cancelled.Text.Contains("job \"t\""), "wj cancel does not end it, or repeats what was given: " + cancelled.Text);
    Check(watch.Elapsed.TotalSeconds < 80, "cancel waited for the wait to end");
    var later = Say("wj");
    Check(later.Text.Contains("job \"t\""), "wj with no number does not give the one that waits: " + later.Text);

    // ---- the server for outside: off until it is switched on, everything under the secret
    const string Secret = "check-secret-0123456789ab";
    var away = FreePort(at + 1);
    async Task<(int Status, string Text)> Asks(string url, string? body = null, params (string Name, string Value)[] headers)
    {
        var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, url);
        if (body != null)
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, body.StartsWith('{') ? "application/json" : "text/plain");
        request.Headers.Add("Accept", "application/json, text/event-stream");
        foreach (var (name, value) in headers)
            if (name == "Host") request.Headers.Host = value;
            else request.Headers.Add(name, value);
        try
        {
            using var reply = await http.SendAsync(request);
            return ((int)reply.StatusCode, await reply.Content.ReadAsStringAsync());
        }
        catch (HttpRequestException)
        {
            return (0, ""); // nothing listens there
        }
    }
    (int Status, string Text) Ask(string url, string? body = null, params (string, string)[] headers) => Asks(url, body, headers).GetAwaiter().GetResult();

    var local = $"http://127.0.0.1:{at}";
    var outward = $"http://127.0.0.1:{away}/{Secret}";
    const string List = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}";
    var control = Ask(local + "/c");
    Check(control.Text.Contains("access=off") && control.Text.Contains($"port={at + 2}") && control.Text.Contains("listening=off"), "/c at the start: " + control.Text.Replace('\n', ' '));
    Check(Ask(local + "/m", List, ("X-Forwarded-For", "203.0.113.7")).Status == 403, "the local port takes what came through a tunnel");
    Check(Ask(local + "/c", "access=on", ("Origin", "https://example.com")).Status == 403, "a page of elsewhere switches the access");
    Check(Ask(local + "/c", "secret=short").Status == 400, "a short secret is taken");
    control = Ask(local + "/c", $"access=on\nsecret={Secret}\nport={away}");
    Check(control.Text.Contains("listening=on") && control.Text.Contains("taken=no"), "the server for outside does not open: " + control.Status);
    var listed = Ask(outward + "/m", List);
    Check(listed.Status == 200 && listed.Text.Contains("\"c\""), "no tool under the secret: " + listed.Status);
    var through = Ask(outward + "/m", List, ("Host", "four-words.trycloudflare.com"), ("X-Forwarded-For", "203.0.113.7"));
    Check(through.Status == 200 && through.Text.Contains("\"c\""), "no tool through a tunnel: " + through.Status);
    // the one link: what a browser opens, a chat posts to
    var one = Ask(outward + "/", List, ("Host", "four-words.trycloudflare.com"), ("X-Forwarded-For", "203.0.113.7"));
    Check(one.Status == 200 && one.Text.Contains("\"c\""), "no tool at the link itself: " + one.Status);
    // a GET that asks for a stream of the server ( Asks accepts one ) is told there is none, and gets no page
    Check(Ask(outward + "/").Status == 405, "a GET for a stream at the link: " + Ask(outward + "/").Status);
    Check(Ask(local + "/", List).Text.Contains("\"c\""), "no tool at the root of this computer");
    Check(Ask($"http://127.0.0.1:{away}/m", List).Status == 404 && Ask($"http://127.0.0.1:{away}/").Status == 404, "there is something without the secret");
    Check(Ask($"http://127.0.0.1:{away}/{Secret}x/m", List).Status == 404, "a longer secret is taken");
    Check(Ask(outward + "/c").Status == 404 && Ask(outward + "/c", "access=off").Status == 404, "who is outside reads or changes the access");
    Check(Ask(outward + "/h").Status == 200, "no /h under the secret");
    using (var socket = new System.Net.WebSockets.ClientWebSocket())
    {
        var opened = socket.ConnectAsync(new Uri($"ws://127.0.0.1:{away}/{Secret}/v"), CancellationToken.None);
        Check(opened.ContinueWith(_ => { }).Wait(3000) && socket.State == System.Net.WebSockets.WebSocketState.Open, "no WebSocket under the secret");
        control = Ask(local + "/c", "secret=new");
        Check(control.Text.Contains("listening=on") && !control.Text.Contains(Secret), "a new secret: " + control.Status);
        var read = socket.ReceiveAsync(new byte[64], CancellationToken.None);
        Check(read.ContinueWith(_ => { }).Wait(3000), "who came by the former secret stays");
    }
    Check(Ask(outward + "/m", List).Status == 404, "the former secret is still taken");
    control = Ask(local + "/c", $"port={at}");
    Check(control.Text.Contains("listening=off") && control.Text.Contains("taken=yes"), "the port of the gateway is taken for outside: " + control.Status);
    control = Ask(local + "/c", $"port={away}\nsecret={Secret}\naddress=https://four-words.trycloudflare.com/");
    Check(control.Text.Contains("listening=on") && control.Text.Contains("address=https://four-words.trycloudflare.com\n"), "back to a free port: " + control.Status);
    control = Ask(local + "/c", "access=off");
    Check(control.Text.Contains("listening=off") && Ask(outward + "/m", List).Status == 0, "switched off and still there");
    Check(Ask(local + "/m", List).Status == 200, "MCP of this computer goes with the server for outside");
}
finally
{
    program.Kill(entireProcessTree: true);
    program.WaitForExit(5000);
    PutBack();
    try
    {
        Directory.Delete(folder, true);
    }
    catch (IOException) { }
}

foreach (var f in failed)
    Console.WriteLine("FAILED: " + f);
Console.WriteLine(failed.Count == 0 ? "ok: the gateway" : $"{failed.Count} failed");
Environment.Exit(failed.Count == 0 ? 0 : 1); // the gateway's threads go on

/// <summary>An instrument that says what it is made to and keeps what it is told.</summary>
sealed class Silent : IBytePipe
{
    readonly System.Collections.Concurrent.BlockingCollection<byte[]> say = [];
    readonly List<byte> got = [];
    public volatile bool Closed;

    public void Says(byte[] bytes) => say.Add(bytes);

    public string Got()
    {
        lock (got)
            return Convert.ToHexString([.. got]);
    }

    public int Read(byte[] buffer)
    {
        if (!say.TryTake(out var bytes, 100))
            return 0;
        bytes.CopyTo(buffer, 0);
        return bytes.Length;
    }

    public void Write(byte[] buffer, int count)
    {
        lock (got)
            got.AddRange(buffer.AsSpan(0, count));
    }

    public void Dispose() => Closed = true;
}
