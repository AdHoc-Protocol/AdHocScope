// What the analyses have found once and should not have to find again during a job: the toothed wheel, the speed of the
// engine, the bit rate of a bus. One line a fact in the folder of the job ( of the captures when there is no job ), with
// the capture it was found on, so that a fact used later says where it came from.

namespace AdHocScope;

public sealed record Fact(string Key, string Value, string From, DateTime At)
{
    public string Source => $"as found on {From} at {At:dd.MM HH:mm}";
}

public static class Facts
{
    static readonly object Gate = new();

    static string File
    {
        get
        {
            var job = Path.Combine(Scope.Folder, "job");
            return Path.Combine(Directory.Exists(job) ? job : Scope.Folder, "facts");
        }
    }

    public static List<Fact> All()
    {
        lock (Gate)
        {
            var list = new List<Fact>();
            try
            {
                foreach (var line in System.IO.File.ReadAllLines(File))
                {
                    var part = line.Split('\t');
                    if (part.Length == 4 && DateTime.TryParse(part[3], System.Globalization.CultureInfo.InvariantCulture, out var at))
                        list.Add(new Fact(part[0], part[1], part[2], at));
                }
            }
            catch (IOException) { } // none yet
            catch (UnauthorizedAccessException) { }
            return list;
        }
    }

    public static Fact? Get(string key) => All().LastOrDefault(f => f.Key == key);

    /// <summary>Keeps a fact in place of the one of the same key. A folder that cannot be written only loses the memory.</summary>
    public static void Keep(string key, string value, string from)
    {
        lock (Gate)
        {
            var list = All().Where(f => f.Key != key).Append(new Fact(key, value, from, DateTime.Now));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(File))!);
                System.IO.File.WriteAllLines(File, list.Select(f =>
                    string.Join('\t', f.Key, f.Value, f.From, f.At.ToString("s", System.Globalization.CultureInfo.InvariantCulture))));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
