// The decoders against generated signals: clean, noisy, ringing, inverted, of unknown speed, cut at both ends.
//   dotnet run --project common/tool/check-decoders -c Release [-- word]      ( word: the groups with it only; csv <folder>, perf: see Perf.cs )

using System.Diagnostics;
using AdHocScope;

var only = args.Length > 0 ? args[0] : "";
if (only == "csv")
{
    Extra.Files(args[1]);
    return 0;
}
if (only == "perf")
{
    Extra.Speed();
    return 0;
}
foreach (var (name, group) in Tests.All())
{
    if (!name.Contains(only, StringComparison.OrdinalIgnoreCase))
        continue;
    var watch = Stopwatch.StartNew();
    try
    {
        group();
    }
    catch (Exception e)
    {
        T.Ok(false, $"{name}: {e.GetType().Name}: {e.Message}{(e is ScopeException ? "" : "\n" + e.StackTrace)}");
    }
    Console.WriteLine($"{name}: {watch.ElapsedMilliseconds} ms");
}
foreach (var f in T.Failed)
    Console.WriteLine("FAILED: " + f);
Console.WriteLine(T.Failed.Count == 0 ? $"ok: {T.Count} checks" : $"{T.Failed.Count} of {T.Count} failed");
return T.Failed.Count == 0 ? 0 : 1;

static class T
{
    public static int Count;
    public static readonly List<string> Failed = [];
    public static void Ok(bool ok, string what)
    {
        Count++;
        if (!ok)
            Failed.Add(what);
    }

    public static void Try(string what, Action test)
    {
        try
        {
            test();
        }
        catch (Exception e)
        {
            Ok(false, $"{what}: {e.GetType().Name}: {e.Message}{(e is ScopeException ? "" : "\n" + e.StackTrace)}");
        }
    }
}
