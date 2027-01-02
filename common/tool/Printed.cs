// Running a command inside the gateway's process for a caller who wants its text: what the command prints is collected,
// what the gateway and the recorder print goes to the console as before.

using System.Text;

namespace AdHocScope.Files;

internal sealed class Printed : TextWriter
{
    sealed class Sink
    {
        public readonly StringBuilder Text = new();
        public bool Closed;
    }

    /// <summary>Held while a command runs: the tool keeps state of the command that runs, so they go one at a time.</summary>
    public static readonly object Turn = new();

    // flows to what a command starts; a thread that outlives the command finds the sink closed
    static readonly AsyncLocal<Sink?> into = new();
    static bool installed;

    readonly TextWriter console;

    Printed(TextWriter console) => this.console = console;

    public override Encoding Encoding => console.Encoding;

    static void Install()
    {
        if (installed) return; // under Turn
        try
        {
            Console.OutputEncoding = Encoding.UTF8; // before the writer is taken: a later set leaves a writer of our own in place
        }
        catch (IOException) { }
        Console.SetOut(new Printed(Console.Out));
        installed = true;
    }

    /// <summary>Runs a command and gives its code and what it printed.</summary>
    public static (int Code, string Text) Collect(Func<int> command)
    {
        lock (Turn)
        {
            Install();
            var sink = new Sink();
            var before = into.Value;
            into.Value = sink;
            var code = 1;
            try
            {
                code = command();
            }
            catch (Exception e)
            {
                Console.WriteLine("error: " + (e is ScopeException ? e.Message : $"{e.GetType().Name}: {e.Message}"));
            }
            finally
            {
                lock (sink.Text) sink.Closed = true;
                into.Value = before;
            }
            lock (sink.Text) return (code, sink.Text.ToString());
        }
    }

    void Put(ReadOnlySpan<char> text)
    {
        if (into.Value is { } sink)
            lock (sink.Text)
                if (!sink.Closed)
                {
                    sink.Text.Append(text);
                    return;
                }
        console.Write(text);
    }

    public override void Write(char value) => Put([value]);
    public override void Write(char[] buffer, int index, int count) => Put(buffer.AsSpan(index, count));
    public override void Write(ReadOnlySpan<char> buffer) => Put(buffer);
    public override void Write(string? value) => Put(value);
    public override void Flush() => console.Flush();
}
