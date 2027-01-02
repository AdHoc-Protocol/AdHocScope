// Fails when a command of the program has no description in ../../csharp/REFERENCE.md, a key it reads is not told
// there, or a code of ../../csharp/Codes.cs has no line in the list of commands: dotnet run common/tool/check-help/Check.cs ( not a part of the tool: its project takes only its own folder ).

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

var tool = Path.GetDirectoryName(Path.GetDirectoryName(Here()))!;
var core = Path.Combine(tool, "..", "csharp");
string Read(params string[] path) => File.ReadAllText(Path.Combine(path)).ReplaceLineEndings("\n");

// the sections: names, the instruments ( none: all ), the text
var sections = Regex.Split(Read(core, "REFERENCE.md"), "^## ", RegexOptions.Multiline).Skip(1).Select(s =>
{
    var head = s.Split('\n')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
    return (Names: head.Where(w => w[0] != '@').ToArray(), For: head.FirstOrDefault(w => w[0] == '@')?[1..].Split(',') ?? [], Text: s);
}).ToList();

var missing = new SortedSet<string>(StringComparer.Ordinal);
static IEnumerable<string> Quoted(string text) => Regex.Matches(text, "\"([a-z][a-z0-9_-]*)\"").Select(m => m.Groups[1].Value);
static bool Tells(string text, string key) => Regex.IsMatch(text, $@"\b{key}=");

// the common commands: the list of `functions`, the analyses, what Tool.cs dispatches
var names = new SortedSet<string>(StringComparer.Ordinal);
foreach (var (file, list) in new[] { ("Discover.cs", @"string\[\] Core =\s*\[(.*?)\];"), ("Analysis.cs", @"Names =\s*\[(.*?)\];"),
             ("Examine.cs", @"Names =\s*\[(.*?)\];"), ("Wires.cs", @"Wired =\s*\[(.*?)\];"),
             ("Vehicle.cs", @"Names =\s*\[(.*?)\];"), ("VehicleSupply.cs", @"Names =\s*\[(.*?)\];"), ("Hunt.cs", @"Names =\s*\[(.*?)\];") })
{
    var found = Regex.Match(Read(core, file), list, RegexOptions.Singleline);
    if (!found.Success)
        missing.Add($"the check itself: no list of commands in {file}");
    names.UnionWith(Quoted(found.Groups[1].Value));
}
var toolCs = Read(core, "Tool.cs");
foreach (Match m in Regex.Matches(toolCs[toolCs.IndexOf("public static int Run(", StringComparison.Ordinal)..], "(?:case|command ==|command is) (\"[a-z0-9]+\"(?: or \"[a-z0-9]+\")*)"))
    names.UnionWith(Quoted(m.Groups[1].Value));
foreach (var name in names.Where(n => !sections.Any(s => s.For.Length == 0 && s.Names.Contains(n))))
    missing.Add($"command {name}: no section `## {name}`");

// and their keys, somewhere in the file
var all = string.Join('\n', sections.Select(s => s.Text));
foreach (var file in new[] { "Tool.cs", "Analysis.cs", "Examine.cs", "Wires.cs", "Talk.cs", "Tape.cs", "Across.cs", "Vehicle.cs", "VehicleSupply.cs", "Hunt.cs", "Golden.cs", "GoldenCompare.cs", "GoldenLive.cs" })
    foreach (Match m in Regex.Matches(Read(core, file), "\\b(?:Take|take|Number|MaybeLine|Line|Time|Sample|Count|Key|kv\\.Remove|kv\\.ContainsKey)\\(\"([a-z][a-z0-9_]*)\""))
        if (!Tells(all, m.Groups[1].Value))
            missing.Add($"key {m.Groups[1].Value}= of {file}: told nowhere");
foreach (Match m in Regex.Matches(Read(core, "Scope.cs"), "\\[\"([a-z0-9]+)\"\\] = '"))
    if (!sections.Any(s => s.Names.Contains("set") && Tells(s.Text, m.Groups[1].Value)))
        missing.Add($"set key {m.Groups[1].Value}=: not in `## set`");

// the commands of the instruments: every file with a Command of its own
foreach (var path in Directory.GetFiles(tool, "*.cs"))
{
    var code = Read(path);
    var at = code.IndexOf("override bool Command(", StringComparison.Ordinal);
    if (at < 0)
        continue;
    var driver = Regex.Match(code, @"partial class (\w+)").Groups[1].Value;
    var mine = sections.Where(s => s.For.Length == 0 || s.For.Contains(driver)).ToList();
    var end = code.IndexOf("\n    }\n", at, StringComparison.Ordinal);
    var method = code[at..(end < 0 ? code.Length : end)];

    void Named(string name, string block)
    {
        var own = mine.Where(s => s.Names.Contains(name)).ToList();
        if (own.Count == 0)
        {
            missing.Add($"{driver}: command {name}: no section `## {name} @{driver}`");
            return;
        }

        foreach (Match m in Regex.Matches(block, "\\b(?:Key|key|Number|Int|Flag|Switch|Percent|values\\.Remove|kv\\.TryGetValue)\\(\"([a-z][a-z0-9_]*)\""))
            if (!own.Any(s => Tells(s.Text, m.Groups[1].Value)))
                missing.Add($"{driver}: key {m.Groups[1].Value}= of {name}: not in its section");
    }

    // a case of the switch goes on to the next one
    var cases = Regex.Matches(method, "^ {12}case (\"[a-z0-9]+\"(?: or \"[a-z0-9]+\")*)", RegexOptions.Multiline).ToList();
    for (var i = 0; i < cases.Count; i++)
    {
        var block = method[cases[i].Index..(i + 1 < cases.Count ? cases[i + 1].Index : method.Length)];
        // cases one after another share what follows
        for (var next = i + 1; next < cases.Count && block.TrimEnd().EndsWith(':'); next++)
            block += method[cases[next].Index..(next + 1 < cases.Count ? cases[next + 1].Index : method.Length)];
        foreach (var name in Quoted(cases[i].Groups[1].Value))
            Named(name, block);
    }
    // other words for the same
    foreach (Match m in Regex.Matches(method, "\\bname (?:==|is) (\"[a-z0-9]+\"(?: or \"[a-z0-9]+\")*)"))
        foreach (var name in Quoted(m.Groups[1].Value).Where(n => !mine.Any(s => s.Names.Contains(n))))
            missing.Add($"{driver}: word {name}: no section names it");
    // keys read by helpers
    foreach (Match m in Regex.Matches(code, "\\b(?:Key|key)\\(\"([a-z][a-z0-9_]*)\""))
        if (!mine.Any(s => Tells(s.Text, m.Groups[1].Value)))
            missing.Add($"{driver}: key {m.Groups[1].Value}=: told in no section of this instrument");
}

// every code is short and has a line of the list of commands ( Discover.What ) under one of its names
var table = Regex.Match(Read(core, "Codes.cs"), "const string Table = \"\"\"(.*?)\"\"\";", RegexOptions.Singleline).Groups[1].Value;
var what = Regex.Matches(Read(core, "Discover.cs"), "^ {8}\\[\"([a-z0-9 ]+)\"\\] = ", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet();
foreach (var code in table.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(':')).GroupBy(p => p[1], p => p[0].Replace('_', ' ')))
{
    if (code.Key.Length > 2)
        missing.Add($"code {code.Key}: longer than two");
    if (!code.Any(what.Contains))
        missing.Add($"code {code.Key} ( {string.Join(", ", code)} ): no line in Discover.What");
}

foreach (var line in missing)
    Console.WriteLine(line);
Console.WriteLine(missing.Count == 0 ? $"every command has its description ( {sections.Count} sections )" : $"{missing.Count} missing in common/csharp/REFERENCE.md");
return missing.Count == 0 ? 0 : 1;

static string Here([CallerFilePath] string path = "") => path;
