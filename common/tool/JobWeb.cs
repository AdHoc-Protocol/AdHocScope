// /j of the gateway: the job of a repair ( ../csharp/Job.cs ) for the person at the bench, and the way a command line of
// this computer runs a job command here.
//   GET  /j                      the page
//   GET  /j/state                the job as JSON
//   GET  /j/report               the finished report ( jb report )
//   GET  /j/photo?id=p1          a photo, full size JPEG
//   POST /j/photo?upload=&part=&of=&name=   a new photo as PNG, in parts ( a request of the server is at most 1 MiB )
//   POST /j/answer?verdict=done|cant|unsure|note&taps=p1:812:440,...   body: the person's words
//   POST /j/note                 body: a note of the AI for the page ( nt ); answer: seen ( the page is open ) or closed
//   GET  /j/unread[?job=1]       the NOTE line of what the person sent and no AI has read, with job= the job in a line
//   POST /j/run                  body: the words of one job command, a line each; answer: the exit code, then the text
// Who may reach it is decided as for the other paths ( Web ): this computer, or from outside under the secret path.

using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text;

namespace AdHocScope.Files;

internal static class JobWeb
{
    const int MostUpload = 64 << 20, MostUploads = 4;

    sealed class Upload
    {
        public byte[]?[] Parts = [];
        public long Size;
        public long Since = Environment.TickCount64;
    }

    static readonly Dictionary<string, Upload> uploads = [];
    static long polled = long.MinValue / 2; // when the page asked for the job last: it asks every second while open

    static byte[] Resource(string name)
    {
        using var stream = typeof(JobWeb).Assembly.GetManifestResourceStream(name)!;
        var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    static Task Text(Request request, int status, string text, string type = "text/plain") =>
        request.Respond(status, type + "; charset=utf-8", Encoding.UTF8.GetBytes(text));

    /// <summary>path: what follows /j.</summary>
    public static async Task Serve(Request request, string path)
    {
        var post = request.Method == "POST";
        try
        {
            switch (path.TrimEnd('/'))
            {
                case "" when !post:
                    await Text(request, 200, Encoding.UTF8.GetString(Resource("job.html")), "text/html");
                    return;
                case "/report" when !post:
                    if (Jobs.Report() is { } report)
                        await Text(request, 200, report, "text/html");
                    else
                        await Text(request, 404, "no job yet");
                    return;
                case "/state" when !post:
                    Volatile.Write(ref polled, Environment.TickCount64);
                    await Text(request, 200, Jobs.Json(), "application/json");
                    return;
                case "/photo" when !post:
                    if (Jobs.Jpeg(request.Asked("id") ?? "") is { } jpeg)
                        await request.Respond(200, "image/jpeg", jpeg);
                    else
                        await Text(request, 404, "no such photo");
                    return;
                case "/photo":
                    await Text(request, 200, Take(request));
                    return;
                case "/unread" when !post:
                    await Text(request, 200, Jobs.Waiting(request.Asked("job") != null));
                    return;
                case "/note" when post:
                    Jobs.Say(Encoding.UTF8.GetString(request.Body).Trim());
                    await Text(request, 200, Environment.TickCount64 - Volatile.Read(ref polled) < 5000 ? "seen" : "closed");
                    return;
                case "/answer" when post:
                    var verdict = request.Asked("verdict");
                    if (verdict is not ("done" or "cant" or "unsure" or "note"))
                    {
                        await Text(request, 400, "verdict=done|cant|unsure|note");
                        return;
                    }

                    var taps = new List<JobTap>();
                    foreach (var tap in (request.Asked("taps") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Take(8))
                        if (tap.Split(':') is [var id, var x, var y] && int.TryParse(x, out var px) && int.TryParse(y, out var py))
                            taps.Add(new JobTap { Photo = id, X = px, Y = py });
                    var said = Encoding.UTF8.GetString(request.Body).Trim();
                    Jobs.Answer(verdict, said.Length == 0 ? null : said.Length > 1000 ? said[..1000] : said, taps);
                    await Text(request, 200, "ok");
                    return;
                case "/run" when post:
                    var words = Encoding.UTF8.GetString(request.Body).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length == 0 || !Jobs.Is(words[0]))
                    {
                        await Text(request, 400, "not a job command");
                        return;
                    }

                    Scope.Outside.Value = request.Outside;
                    var (code, text) = await Task.Run(() => Jobs.Run(words)); // jw waits for long
                    await Text(request, 200, $"{code}\n{text}");
                    return;
                default:
                    await Text(request, 404, "nothing here");
                    return;
            }
        }
        catch (ScopeException e)
        {
            await Text(request, 400, e.Message);
        }
    }

    static string Take(Request request)
    {
        var id = request.Asked("upload") ?? "";
        if (id.Length is 0 or > 40 || !int.TryParse(request.Asked("part"), out var part) || !int.TryParse(request.Asked("of"), out var of) ||
            of is < 1 or > 200 || part < 0 || part >= of)
            throw new ScopeException("upload=, part= and of= are wanted");
        byte[] whole;
        lock (uploads)
        {
            foreach (var old in uploads.Where(u => Environment.TickCount64 - u.Value.Since > 600_000).Select(u => u.Key).ToList())
                uploads.Remove(old);
            if (!uploads.TryGetValue(id, out var upload))
            {
                if (uploads.Count >= MostUploads)
                    throw new ScopeException("too many photos are on their way", "wait a moment");
                uploads[id] = upload = new Upload { Parts = new byte[of][] };
            }

            if (upload.Parts.Length != of)
                throw new ScopeException("this upload was begun otherwise");
            upload.Size += request.Body.Length - (upload.Parts[part]?.Length ?? 0);
            upload.Parts[part] = request.Body;
            if (upload.Size > MostUpload)
            {
                uploads.Remove(id);
                throw new ScopeException("the photo is too big");
            }

            if (upload.Parts.Any(p => p == null))
                return "more";
            uploads.Remove(id);
            whole = [.. upload.Parts.SelectMany(p => p!)];
        }

        var name = request.Asked("name") ?? "photo";
        return Jobs.AddPhoto(name, whole).Id;
    }

    static string Host(string gateway) =>
        (gateway.Contains("://") ? gateway[(gateway.IndexOf("://", StringComparison.Ordinal) + 3)..] : gateway).TrimEnd('/');

    /// <summary>Puts a note of the AI on the job page. True: somebody has that page open now.</summary>
    public static bool Note(string gateway, string text)
    {
        try
        {
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(2) };
            return client.PostAsync($"http://{Host(gateway)}/j/note", new StringContent(text, Encoding.UTF8)).Result.Content.ReadAsStringAsync().Result == "seen";
        }
        catch (Exception e) when (e is AggregateException or UriFormatException or HttpRequestException)
        {
            return false;
        }
    }

    /// <summary>What the gateway has to say under the reply of a command typed elsewhere ( Jobs.Waiting ); "": nothing, or
    /// no gateway there. brief: with the job in one line.</summary>
    public static string Waiting(string gateway, bool brief)
    {
        try
        {
            var uri = new Uri($"http://{Host(gateway)}/j/unread{(brief ? "?job=1" : "")}");
            if (GatewayPipe.Nobody(uri.Authority))
                return "";
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(1) };
            return client.GetStringAsync(uri).Result.Trim();
        }
        catch (Exception e) when (e is AggregateException or UriFormatException or NetworkInformationException)
        {
            return "";
        }
    }

    /// <summary>A job command typed where the gateway is not: it runs there, so that the page and every AI see one job.</summary>
    public static int Remote(string gateway, IReadOnlyList<string> words)
    {
        var at = Host(gateway);
        if (GatewayPipe.Nobody(at))
            throw new ScopeException($"the gateway at {at} does not answer: nothing listens there", "start it: adhocscope gw ...");
        using var running = Busy.Command(words[0], byFile: true);
        using var status = Busy.Shown(Console.Error);
        try
        {
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(3700) };
            (int Code, string Text) Run(IReadOnlyList<string> line)
            {
                var answer = client.PostAsync($"http://{at}/j/run",
                    new StringContent(string.Join('\n', line.Select(w => w.ReplaceLineEndings(" "))), Encoding.UTF8)).Result;
                var text = answer.Content.ReadAsStringAsync().Result;
                var end = text.IndexOf('\n');
                if (!answer.IsSuccessStatusCode || end < 0 || !int.TryParse(text[..end], out var code))
                    throw new ScopeException("the gateway did not run it: " + text.Trim(), "is it the current build?");
                return (code, text[(end + 1)..]);
            }

            // a wait for the person is made of short ones here: a cancel ends it, and no answer goes to a wait nobody reads
            var command = words[0].ToLowerInvariant();
            var given = command is "jw" or "jq" ? words.FirstOrDefault(w => w.StartsWith("wait=", StringComparison.OrdinalIgnoreCase) ||
                                                                          command == "jw" && w.StartsWith("s=", StringComparison.OrdinalIgnoreCase)) : null;
            var seconds = given != null ? Units.Parse(given[(given.IndexOf('=') + 1)..], 's', "wait") : command == "jw" ? 120 : 0;
            var (first, told) = Run(command == "jw" ? ["jw", "s=0"] : [.. words.Where(w => w != given)]);
            if (seconds > 0 && first == 0 && (command == "jq" || told.StartsWith("no answer yet", StringComparison.Ordinal)))
            {
                if (command == "jq")
                    Console.WriteLine(told);
                using var waiting = Busy.Step("waiting for the person", seconds);
                var until = Environment.TickCount64 + (long)(seconds * 1000);
                do
                {
                    Busy.Halt();
                    var left = (until - Environment.TickCount64) / 1000.0;
                    (first, told) = Run(["jw", $"s={Math.Clamp(left, 0, 2).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}"]);
                } while (Environment.TickCount64 < until && told.StartsWith("no answer yet", StringComparison.Ordinal));
            }

            Console.WriteLine(told);
            return first;
        }
        catch (CancelledException)
        {
            Console.WriteLine("cancelled ( the step stays on the person's page; jw waits for their answer )");
            return 1;
        }
        catch (AggregateException e)
        {
            throw new ScopeException($"the gateway at {at} does not answer: {e.GetBaseException().Message}", "start it: adhocscope gw ...");
        }
    }
}
