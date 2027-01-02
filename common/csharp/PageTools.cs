// The tools of the web page that need the stream, the recorder or the data files: the long recorder, catching words, the
// comparison with a reference, live data for Excel. The program of the gateway has them; here only the way to them.

namespace AdHocScope;

public interface IPageTools
{
    /// <summary>Runs longrec, catch, ref or excel; take: the value of a key=, which is then used. The code of the
    /// command: 0 - done, 2 - a comparison found a difference.</summary>
    int PageTool(string command, IReadOnlyList<string> words, Func<string, string?> take);
}
