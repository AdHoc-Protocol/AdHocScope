// The output of one command, no longer than a reader takes at once: the same limit on the command line and over MCP.
// The whole of a longer one is in captures/output.txt, to read on from where it was cut.

using System.Text;

namespace AdHocScope;

internal sealed class Capped : TextWriter
{
    public const int Most = 60_000;

    readonly TextWriter to;
    readonly StringBuilder held = new(); // the whole, until it is too long to give
    StreamWriter? file;
    long total;
    bool lost; // the file could not be written

    Capped(TextWriter to) => this.to = to;

    public override Encoding Encoding => to.Encoding;

    static string Path_ => Path.Combine(Scope.Folder, "output.txt");

    /// <summary>A command line: what it prints from here on is cut at <see cref="Most"/> characters.</summary>
    public static IDisposable Output()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8; // before the writer is taken
        }
        catch (IOException)
        {
        }

        var was = Console.Out;
        var capped = new Capped(was);
        Console.SetOut(capped);
        return new Back(() =>
        {
            Console.SetOut(was);
            capped.End();
        });
    }

    sealed class Back(Action back) : IDisposable
    {
        public void Dispose() => back();
    }

    /// <summary>MCP: a whole answer that is too long, cut in the same way; `rest` says how a chat reads on.</summary>
    public static string Cut(string words, string rest)
    {
        if (words.Length <= Most)
            return words;
        return words[..Most] + Told(words.Length, Kept(words) ? rest : null);
    }

    static bool Kept(string words)
    {
        try
        {
            Directory.CreateDirectory(Scope.Folder);
            File.WriteAllText(Path_, words);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static string Told(long length, string? rest) =>
        $"\n... cut at {Most} of {length} characters: narrow it ( limit= cols= from= to= grep= )" + (rest == null ? "" : ", or all of it: " + rest);

    public override void Write(ReadOnlySpan<char> text)
    {
        var room = (int)Math.Max(0, Math.Min(text.Length, Most - total));
        if (room > 0)
            to.Write(text[..room]);
        total += text.Length;
        if (total <= Most)
        {
            held.Append(text);
            return;
        }

        if (lost)
            return;
        try
        {
            if (file == null)
            {
                Directory.CreateDirectory(Scope.Folder);
                file = new StreamWriter(Path_);
                file.Write(held);
            }

            file.Write(text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lost = true;
        }
    }

    public override void Write(char value) => Write([value]);
    public override void Write(char[] buffer, int index, int count) => Write(buffer.AsSpan(index, count));
    public override void Write(string? value) => Write(value.AsSpan());
    public override void Flush() => to.Flush();

    void End()
    {
        file?.Dispose();
        if (total > Most)
            to.WriteLine(Told(total, lost ? null : Path_));
        to.Flush();
    }
}
