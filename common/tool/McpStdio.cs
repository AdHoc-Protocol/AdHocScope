// `adhocscope mc`: the MCP server for a chat program of this computer that starts a program and speaks to it over its
// standard input and output. It does nothing by itself: every message goes to the MCP server of the gateway that runs,
// and its answer comes back. So there is one server and one owner of the instrument.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AdHocScope.Files;

internal static class McpStdio
{
    public static int Run(IReadOnlyList<string> words)
    {
        var port = GatewayPipe.Port;
        foreach (var word in words)
            if (!word.StartsWith("port=", StringComparison.OrdinalIgnoreCase) || !int.TryParse(word.AsSpan(5), CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535)
            {
                Console.Error.WriteLine("adhocscope mc [port=8510]");
                return 1;
            }

        var utf8 = new UTF8Encoding(false);
        using var input = new StreamReader(Console.OpenStandardInput(), utf8);
        var output = Console.OpenStandardOutput();
        var writing = new object();
        using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(120) };
        var url = $"http://127.0.0.1:{port}/m";
        var pending = new List<Task>();

        void Say(string line)
        {
            lock (writing)
            {
                output.Write(utf8.GetBytes(line + "\n"));
                output.Flush();
            }
        }

        while (input.ReadLine() is { } line)
        {
            if (line.Trim().Length == 0) continue;
            pending.RemoveAll(t => t.IsCompleted);
            var work = Pass(http, url, line, Say);
            // the opening of the earlier protocol is answered before the next message is sent on
            if (line.Contains("\"initialize\"", StringComparison.Ordinal)) work.Wait();
            else pending.Add(work);
        }

        Task.WaitAll([.. pending], TimeSpan.FromSeconds(60));
        return 0;
    }

    static async Task Pass(HttpClient http, string url, string line, Action<string> say)
    {
        JsonNode? message = null;
        try
        {
            message = JsonNode.Parse(line);
            using var post = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(line, Encoding.UTF8, "application/json") };
            post.Headers.Add("Accept", "application/json, text/event-stream");
            // the protocol of 2026-07-28 says in headers what the message says
            if (message is JsonObject o && Text(o["method"]) is { } method && Text((o["params"] as JsonObject)?["_meta"]?["io.modelcontextprotocol/protocolVersion"]) is { } version)
            {
                post.Headers.TryAddWithoutValidation("MCP-Protocol-Version", version);
                post.Headers.TryAddWithoutValidation("Mcp-Method", method);
                var parameters = (JsonObject)o["params"]!;
                if (Text(method == "resources/read" ? parameters["uri"] : parameters["name"]) is { } name)
                    post.Headers.TryAddWithoutValidation("Mcp-Name", name.All(c => c is >= ' ' and < (char)127) ? name : "=?base64?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(name)) + "?=");
            }

            using var answer = await http.SendAsync(post);
            var body = (await answer.Content.ReadAsStringAsync()).Trim();
            if (body.Length > 0) say(body.ReplaceLineEndings(" "));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or ArgumentException)
        {
            var id = message is JsonObject o && o.TryGetPropertyValue("id", out var given) ? given?.DeepClone() : null;
            if (message is JsonObject && id == null) return; // a notification waits for nothing
            var words = e is JsonException ? "not JSON" : $"the gateway does not answer at {url}: start it ( adhocscope gw ), then try again ( {e.Message} )";
            say(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["error"] = new JsonObject { ["code"] = e is JsonException ? -32700 : -32603, ["message"] = words },
            }.ToJsonString());
        }
    }

    static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
}
