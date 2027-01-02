// The console of a gateway is its log: every line of it carries the time it was written. The answers of commands are not
// log lines: those of MCP are collected before they come here ( Printed ), those of `ai` in the same process are Plain.

using System.Globalization;
using System.Text;

namespace AdHocScope.Files;

internal sealed class Stamped(TextWriter log) : TextWriter
{
    /// <summary>Set on a flow whose lines are answers, not log.</summary>
    public static readonly AsyncLocal<bool> Plain = new();

    bool begun; // inside a line

    public override Encoding Encoding => log.Encoding;

    public static void Install()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8; // before the writer is taken: a later set leaves a writer of our own in place
        }
        catch (IOException) { }
        Console.SetOut(new Stamped(Console.Out));
    }

    // the runtime reports an error as one text of several lines: a stamp goes before each, not before those of a stack
    // trace, which are indented
    void Put(ReadOnlySpan<char> text)
    {
        lock (log)
            while (text.Length > 0)
            {
                var end = text.IndexOf('\n');
                var piece = end < 0 ? text : text[..(end + 1)];
                if (!begun && !Plain.Value && !char.IsWhiteSpace(piece[0]))
                    log.Write(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ", CultureInfo.InvariantCulture));
                log.Write(piece);
                begun = end < 0;
                text = text[piece.Length..];
            }
    }

    public override void Write(char value) => Put([value]);
    public override void Write(char[] buffer, int index, int count) => Put(buffer.AsSpan(index, count));
    public override void Write(ReadOnlySpan<char> buffer) => Put(buffer);
    public override void Write(string? value) => Put(value);
    public override void Flush() => log.Flush();
}
