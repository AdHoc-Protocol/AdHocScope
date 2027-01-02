#:property PublishAot=false
#:project ../AdHocScope.csproj
// Fails when what an AI is told on connecting is not there: `h guide` of every instrument ( its own commands in it ),
// the NOTE of a signal cut by the window of an input, and the instrument named in the instructions of the MCP server.
// No instrument and no gateway: dotnet run common/tool/check-ai/Check.cs

using System.Reflection;
using AdHocScope;

var assembly = typeof(Tool).Assembly;
var failed = new List<string>();
void Check(bool ok, string what)
{
    if (!ok)
        failed.Add(what);
}

// ---- every instrument tells how to work with it, with the commands only it has
var drivers = assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Scope)) && !t.IsAbstract &&
    t.GetConstructors().Any(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..] all && all.Skip(1).All(p => p.HasDefaultValue))).ToList();
var own = new Dictionary<string, int>();
foreach (var driver in drivers)
{
    var make = driver.GetConstructors().First(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..]);
    var said = new StringWriter();
    var console = Console.Out;
    Console.SetOut(said);
    int code;
    try
    {
        code = Tool.Run(["h", "guide"], _ => (Scope)make.Invoke([.. make.GetParameters().Select((p, i) => i == 0 ? "127.0.0.1:1" : p.DefaultValue)])); // nobody there
    }
    finally
    {
        Console.SetOut(console);
    }
    var guide = said.ToString();
    Check(code == 0 && guide.Contains("first:  l") && guide.Contains("NOTE"), $"{driver.Name}: no guide ( exit {code} )");
    Check(guide.Contains("ALWAYS offer your own options") && guide.Contains("ground clip") && guide.Contains("h advise"),
        $"{driver.Name}: the guide does not tell how to work with the person");
    var line = guide.Split('\n').FirstOrDefault(l => l.StartsWith("of this instrument alone")) ?? "";
    own[driver.Name] = line.Length == 0 ? 0 : line.Split(',').Length;
    if (driver.Name == "Vds3102")
        foreach (var word in new[] { "me memory", "zm zoom", "mk mask", "hy past", "ge gen", "co counter", "10M", "min/max", "confirm=yes" })
            Check(guide.Contains(word), $"Vds3102: the guide does not tell of {word}");
}
Check(drivers.Count >= 12, $"only {drivers.Count} drivers found");

// ---- a signal that leaves the window of an input is told; a logic signal on the rails of a fixed converter is not
static string Told(double low, double high, bool ranged, float bottom, float top)
{
    var volts = Enumerable.Range(0, 1000).Select(i => i / 100 % 2 == 0 ? bottom : top).ToArray();
    var capture = new Capture { Rate = 1e6, Triggered = true };
    capture.Channels = [new Channel("ch1", volts, low, high) { Ranged = ranged }];
    return capture.ToString();
}
Check(Told(-0.25, 0.75, true, 0f, 0.75f).Contains("NOTE: ch1 leaves its window -0.25V..0.75V at the top"), "a cut top is not told");
Check(Told(-0.25, 0.75, true, -0.25f, 0.75f).Contains("at the top and the bottom"), "a signal cut at both ends is not told");
Check(!Told(-1, 4, true, 0f, 3.2f).Contains("NOTE"), "a signal inside its window is said to be cut");
Check(!Told(0, 3.3, false, 0f, 3.3f).Contains("NOTE") && !Told(0, 3.3, false, 0f, 3.3f).Contains("clipped"), "a logic signal on the rails is said to be cut");

// ---- the MCP server names the instrument to a chat once it is joined
var mcp = assembly.GetType("AdHocScope.Files.Mcp")!;
var context = assembly.GetType("AdHocScope.Discover")!.GetNestedType("Context", BindingFlags.NonPublic | BindingFlags.Public)!;
var vds = assembly.GetType("AdHocScope.Vds3102")!;
var seenOf = context.GetMethod("Of", BindingFlags.Public | BindingFlags.Static)!;
var instrument = seenOf.Invoke(null, [Activator.CreateInstance(vds, "127.0.0.1:1")])!;
var funcType = typeof(Func<>).MakeGenericType(context);
var seen = typeof(Box).GetMethod(nameof(Box.Of))!.MakeGenericMethod(context).Invoke(null, [instrument])!;
var server = mcp.GetConstructors()[0].Invoke([8510, (Func<string, int>)(_ => 0), (Action)(() => { }), seen]);
((Task)mcp.GetMethod("Join", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(server, null)!).Wait(5000);
var commands = mcp.GetProperty("Commands")!.GetValue(server)!;
var instructions = (string)commands.GetType().GetField("Instructions")!.GetValue(commands)!;
Check(instructions.Contains("h guide"), "the instructions do not send to h guide");
Check(instructions.Contains("Connected now: OWON VDS3102"), "the instructions do not name the instrument");
Check(instructions.Contains("ALWAYS offer your own options") && instructions.Contains("The ground clips of both channels are one wire"),
    "the instructions of a chat do not tell how to work with the person");

// ---- with no instrument every command says so and what to do, a driver's own among them
var none = new ScopeException("the gateway has no instrument ( the instrument is not connected )", "switch it on");
var noInstrument = assembly.GetType("AdHocScope.NoInstrument")!;
string Run(Func<Scope> scope, params string[] line)
{
    var said = new StringWriter();
    var console = Console.Out;
    Console.SetOut(said);
    try
    {
        Tool.Run(line, _ => scope());
    }
    finally
    {
        Console.SetOut(console);
    }
    return said.ToString();
}
var kept = Path.Combine(Path.GetTempPath(), "adhocscope-check-ai-" + Environment.ProcessId);
Environment.SetEnvironmentVariable("SCOPE_DATA", kept);
var folder0 = kept;
var advice = assembly.GetType("AdHocScope.Advice")!;
var probeSeen = advice.GetMethod("Seen", BindingFlags.NonPublic | BindingFlags.Static)!;
var adviceOf = advice.GetMethod("Of", BindingFlags.NonPublic | BindingFlags.Static)!;
Scope Nobody() => (Scope)Activator.CreateInstance(noInstrument, none)!;
foreach (var code in Codes.All.Values.Distinct())
{
    var told = Run(Nobody, code);
    Check(!told.Contains("not a command of this instrument") && !told.Contains("does not support undo") && !told.Contains("has no stream"),
        $"with no instrument `{code}` answers: {told.Trim()}");
}
foreach (var line in new[] { "mk", "rp", "me", "zm 0:1us", "hy", "u", "cg", "rc 1", "sn", "fo", "ne", "s", "c", "pt 1ms" })
    Check(Run(Nobody, line.Split(' ')).Contains("not connected"), $"with no instrument `{line}` does not say it is not connected");

// ---- what writes the calibration for good does nothing without confirm=yes: nobody is at the address, so a line that
// tried to reach the instrument would fail
var keptCalibration = Path.Combine(kept, "kept.cal");
Directory.CreateDirectory(kept);
File.WriteAllText(keptCalibration, "uv_per_code 1 1");
foreach (var (driver, lines) in new[]
{
    ("Dso150", new[] { "zero", "zero cal", "zero clear", "calibration zero", "calibration 5v", "calibration gain 1.01", "calibration reset" }),
    ("Zt703s", new[] { "zero software", "zero hardware", "drive del a.csv" }),
    ("Dso5012h", new[] { "settings reset" }),
    ("Dso510", new[] { "zero", "autozero", "settings save", "settings reset", "drive del 1" }),
    ("F1013d", new[] { "settings save", "settings reset", "drive del 1", "drive del 1 waveforms" }),
    ("F2c23t", new[] { "zero", "autozero", "settings save", "drive del 1" }),
    ("F2c53t", new[] { "zero", "autozero", "settings save", "settings reset" }),
    ("Hantek2xx2", new[] { "zero cal", "zero clear", "settings reset", "reset" }),
    ("Stm32G431", new[] { "join off", "join a1+b12", "calibration load " + keptCalibration }),
    ("Stm32G474", new[] { "join off", "calibration load " + keptCalibration }),
})
{
    using var scope = (Scope)Activator.CreateInstance(assembly.GetType("AdHocScope." + driver)!,
        [.. drivers.First(d => d.Name == driver).GetConstructors().First(c => c.GetParameters() is [{ ParameterType.Name: "String" }, ..])
            .GetParameters().Select((p, i) => i == 0 ? "127.0.0.1:1" : p.DefaultValue)])!;
    foreach (var line in lines)
    {
        var words = line.Split(' ');
        var said = new StringWriter();
        var console = Console.Out;
        Console.SetOut(said);
        try
        {
            Check(scope.Command(words[0], words[1..], new Dictionary<string, string>()), $"{driver}: `{line}` is not taken");
        }
        catch (Exception e)
        {
            Check(false, $"{driver}: `{line}` without confirm=yes: {e.Message}");
        }
        finally
        {
            Console.SetOut(console);
        }
        Check(said.ToString().Contains("nothing was sent") && said.ToString().Contains("confirm=yes"),
            $"{driver}: `{line}` without confirm=yes does not say what it would do: {said.ToString().Trim()}");
    }
}

// ---- every word the list of commands and the help name is answered
foreach (var word in new[] { "conventions", "advise", "guide", "fn", "ap", "repair", "car", "analysis", "diagnosis", "gw", "scenarios", "manual", "reference" })
    Check(Run(Nobody, "h", word) is var told && told.Length > 100 && !told.Contains("nothing about"), $"h {word} is not answered");
Check(Run(Nobody, "h", "conventions").Contains("Exit code"), "h conventions does not tell the exit codes");

// ---- the ground clips are told when two inputs are used, and only once
var pair = new Capture { Rate = 500e3, Triggered = true };
pair.Channels = [.. new[] { "ch1", "ch2" }.Select(n => new Channel(n, [.. Enumerable.Range(0, 1000).Select(i => i / 100 % 2 * 3.3f)], -5, 5))];
using (var s = (Scope)Activator.CreateInstance(vds, "127.0.0.1:1")!)
{
    var told0 = (string?)adviceOf.Invoke(null, [s, pair]);
    Check(told0?.Contains("ground clips of both channels") == true, "two inputs: the ground clips are not told: " + told0);
    Check(adviceOf.Invoke(null, [s, pair]) == null, "the ground clips are told twice");
}

// ---- a plain command line tells what was changed on the instrument since the one before it
var fake = new Fake();
Check(!Run(() => fake, "s").Contains("NOTE"), "a change is told with no command before");
Check(!Run(() => fake, "s").Contains("NOTE"), "a change is told where there is none");
fake.Range = "2V";
var after = Run(() => fake, "s");
Check(after.Contains("NOTE: changed on the instrument since your last command") && after.Contains("ch ch1 vdiv=2V") && !after.Contains("tb div="),
    "a setting changed by another is not told: " + after);
Check(!Run(() => fake, "s").Contains("NOTE"), "a change is told twice");
// its own change is not another's, and a command that reads the kept capture is told that it is of before
Check(Run(() => fake, "c").Length > 0 && !Run(() => fake, "m").Contains("NOTE"), "a change is told after a capture");
fake.Range = "5V";
var measured = Run(() => fake, "m");
Check(measured.Contains("vdiv=5V") && measured.Contains("this command reads `last`"), "m does not tell of another setup: " + measured);
fake.Range = "1V";
Check(Run(() => fake, "c").Contains("vdiv=1V"), "c does not tell of another setup");
Check(!Run(() => fake, "m", "name=last").Contains("NOTE"), "a kept capture by name is compared with the instrument");
Directory.Delete(kept, true);

// ---- mistakes with a probe are told from the data, once
Directory.CreateDirectory(folder0);
float[] Wave(Func<int, double> f) => [.. Enumerable.Range(0, 2000).Select(i => (float)f(i))];
string[] Keys(float[] v, int probe = 1, bool ac = false, double rate = 100e3) =>
    [.. ((IEnumerable<(string Key, string Text)>)probeSeen.Invoke(null, [new Channel("ch1", v, -20, 20) { Ranged = true }, rate, probe, ac])!).Select(x => x.Key)];
Check(Keys(Wave(i => i / 50 % 2 * 0.33)).Contains("x10"), "a 0.33 V logic signal does not point at the probe switch");
Check(Keys(Wave(i => i / 50 % 2 * 33), 10).Contains("x1"), "a 33 V logic signal with probe=10 does not point at the probe switch");
Check(!Keys(Wave(i => i / 50 % 2 * 3.3)).Any(k => k is "x10" or "x1" or "hum" or "ringing"), "a good 3.3 V square is faulted");
Check(Keys(Wave(i => 0.4 * Math.Sin(2 * Math.PI * 50 * i / 100e3 * 4)), rate: 25e3).Contains("hum"), "50 Hz around 0 V is not told");
Check(Keys(Wave(i => i % 500 < 250 ? i % 250 < 10 ? 5.0 : 3.3 : i % 250 < 10 ? -1.7 : 0)).Contains("ringing"), "overshoot does not point at the ground wire");
Check(!Keys(Wave(i => i / 50 % 2 * 5.0)).Contains("coarse") && !Keys(Wave(i => 0.2 * (i % 2))).Contains("coarse") &&
      Keys(Wave(i => 1.2 + 0.1 * (i % 3))).Contains("coarse"), "a range too large is not told");

// ---- what two fresh AIs logged ( complaints 31.12.2026 ), each kept from coming back
var folder = Path.Combine(Path.GetTempPath(), "check-ai-files-" + Environment.ProcessId);
var before = Environment.GetEnvironmentVariable("SCOPE_DATA");
Environment.SetEnvironmentVariable("SCOPE_DATA", folder);
var vdsMake = () => (Scope)Activator.CreateInstance(vds, "127.0.0.1:1")!;
var shot = new Capture { Rate = 500e3, Triggered = true, TriggerIndex = 500 };
shot.Channels = [new Channel("ch1", Enumerable.Range(0, 1000).Select(i => i / 100 % 2 * 5f).ToArray(), -5, 5)];
using (var s = vdsMake())
{
    s.Save("last", shot);
    s.Save("good cap", shot);
}
var cursor = Run(vdsMake, "cu", "0", "100us", "ch1");
Check(cursor.Contains("t1=0s") && cursor.Contains("dt=100us"), "cu 0 is not the trigger: " + cursor);
Check(Run(vdsMake, "cu", "#0").Contains("t1=-1ms") && Run(vdsMake, "cu", "250").Contains("t1=-500us"), "cu #n and cu n are not samples");

Check(Run(vdsMake, "sa", "t.csv").Contains("t.csv") && File.ReadLines(Path.Combine(folder, "t.csv")).First() == "t,ch1", "sa x.csv writes no table");
Check(Run(vdsMake, "m", "file=t.csv").Contains("f=2.5kHz"), "a file of the folder is not taken by its bare name: " + Run(vdsMake, "m", "file=t.csv"));
Check(Run(vdsMake, "sa", "name=book.xlsx").Contains("book.xlsx") && File.Exists(Path.Combine(folder, "book.xlsx")), "sa x.xlsx writes no workbook");
Check(Run(vdsMake, "sa", "name=named").Contains("named.adh") && Run(vdsMake, "ld", "name=named").Contains("n=1000"), "sa / ld do not take name=");
var listed = Run(vdsMake, "fi");
Check(listed.Contains("\"good cap\"") && listed.Contains("ch1 0mV..5.00V") && listed.Contains("2ms") && listed.Split('\n').Length >= 4, "fi does not tell a line each: " + listed);

var picture = Run(() => new Windowed(), "pc");
Check(picture.Contains("ch1 yellow: 1.00V/div, -1.00V .. 9.00V, 0 V 1.0 div up") && picture.Contains("ch2 cyan: 1.00V/div, -5.00V .. 5.00V") &&
      picture.Contains("10 divisions of 200us"), "pc does not draw each input in its window: " + picture);
var zoomed = Run(() => new Windowed(), "pc", "from=-200us", "to=200us", "ch1");
Check(zoomed.Contains("-200us .. 2") && !zoomed.Contains("ignored"), "pc from= to= does not zoom: " + zoomed);
var scopeBase = typeof(Scope);
var screenOf = vds.GetMethod("ScreenOf", BindingFlags.NonPublic | BindingFlags.Instance)!;
using (var s = vdsMake())
{
    var of = ((double Bottom, double Step)?)screenOf.Invoke(s, [new Channel("ch1", [], (-128 + 25) * 0.04, (127 + 25) * 0.04)]);
    Check(of is { } o && Math.Abs(o.Step - 1) < 1e-6 && Math.Abs(o.Bottom + 4) < 1e-6, $"the VDS3102 screen is not its 10 divisions: {of}");
}

var found = Run(vdsMake, "h", "screenshot");
Check(found.Contains("pc picture") && !found.Contains("nothing about"), "h screenshot finds nothing: " + found);
var exported = Run(vdsMake, "h", "export");
Check(exported.Contains("sa save") && !exported.Contains("nothing about"), "h export finds nothing: " + exported);
Check(!Run(vdsMake, "h", "envelope").Contains("on - off"), "h <word> writes | as a minus");
var gatewayHelp = Run(Nobody, "h", "gw");
Check(gatewayHelp.Length < 4000 && gatewayHelp.Contains("h http") && Run(Nobody, "h", "http").Contains("/j"), "h gw is not split: " + gatewayHelp.Length);
Check(Run(Nobody, "h").Length < 13000, $"h with no instrument is {Run(Nobody, "h").Length} characters");
Check(Run(vdsMake, "h").Length < 11000 && Run(vdsMake, "h").Contains("not from its own inputs"), $"h of the VDS3102 is {Run(vdsMake, "h").Length} characters");
var screenshot = Run(vdsMake, "sc");
Check(screenshot.Contains("pc"), "sc of the VDS3102 does not name pc: " + screenshot);

// a recording is told from a kept capture by the time the recorder writes before it
var timed = assembly.GetType("AdHocScope.Files.CommonFile")!.GetMethod("Timed", BindingFlags.NonPublic | BindingFlags.Static)!;
bool Timed(string name) => (bool)timed.Invoke(null, [new FileInfo(Path.Combine(folder, name))])!;
Check(!Timed("last.adh"), "a kept capture is listed as a recording");
var writerType = assembly.GetType("AdHocScope.Files.DataWriter")!;
var stampType = assembly.GetType("AdHocScope.Files.Packs+TimeMark") ?? assembly.GetTypes().First(t => t.Name == "TimeMark" && !t.IsInterface);
var stamp = Activator.CreateInstance(stampType)!;
using (var to = File.Create(Path.Combine(folder, "rec.adh")))
{
    to.Write(File.ReadAllBytes(Path.Combine(folder, "last.adh")));
}
using (var to = new FileStream(Path.Combine(folder, "rec.adh"), FileMode.Create))
{
    var writer = Activator.CreateInstance(writerType, to)!;
    writerType.GetMethod("Put")!.Invoke(writer, [stamp, 0UL]);
}
Check(Timed("rec.adh"), "a recording is not told as one");
Directory.Delete(folder, true);
Environment.SetEnvironmentVariable("SCOPE_DATA", before);

// ---- what a third fresh AI logged: data files with no instrument
var files = Path.Combine(Path.GetTempPath(), "check-ai-tables-" + Environment.ProcessId);
Directory.CreateDirectory(files);
Environment.SetEnvironmentVariable("SCOPE_DATA", Path.Combine(files, "captures"));
var here = Directory.GetCurrentDirectory();
Directory.SetCurrentDirectory(files);
File.WriteAllText("named.csv", "t,vin,ch1\n0,10,1\n1,11,2\n2,10,1\n");
File.WriteAllText("hdr.csv", "x,ch1\n10,1\n11,2\n10,1\n");
File.WriteAllText("bad.csv", "t,ch1\n0,1\n0.001,2\n0.002,x\n0.003,1\n0.004,2\n");
File.WriteAllText("irreg.csv", "t,ch1\n0,1\n0.002,2\n0.001,1\n0.010,2\n");
File.WriteAllText("uneven.csv", "t,ch1\n0,1\n0.001,2\n0.002,1\n0.003,2\n0.010,1\n0.011,2\n");
File.WriteAllText("semi.csv", "t;ch1\n0,000;1,5\n0,001;2,5\n0,002;1,5\n");
var volts = Csv.Read("named.csv");
Check(volts.Ch1[1] == 2 && volts.Ch2[1] == 11 && Csv.About(volts)?.Contains("ch2 = column vin") == true, $"a column ch1 is not ch1: {Csv.About(volts)}");
var x = Csv.Read("hdr.csv", 1000);
Check(x.Ch1[1] == 2 && x.Ch2[0] == 10 && Csv.About(x)?.Contains("ch2 = column x") == true, "ch1 beside an unnamed column");
Check(Csv.About(Csv.Read("bad.csv"))?.Contains("1 row not read ( line 4") == true, "a row left out is not told");
Check(Csv.About(Csv.Read("irreg.csv"))?.Contains("TIME GOES BACK at line 4") == true, "time that goes back is not told");
Check(Csv.About(Csv.Read("uneven.csv"))?.Contains("UNEVEN") == true, "uneven time is not told");
var semi = Csv.Read("semi.csv");
Check(semi.Ch1[1] == 2.5f && Csv.About(semi)?.Contains("decimal commas") == true, "decimal commas");

// a capture with inputs ch1 and ch3 keeps their names through a data file
File.WriteAllText("three.csv", "t,ch3,ch1\n0,3,1\n1,3,2\n2,3,1\n");
var sa = Run(Nobody, "sa", "kept3", "file=three.csv");
Check(sa.Contains("kept3.adh"), "sa of a file= capture: " + sa);
Check(Run(Nobody, "m", "ch3", "name=kept3").Contains("3.00V"), "the names of the inputs are lost in a kept capture: " + Run(Nobody, "m", "ch3", "name=kept3"));
var no = Run(Nobody, "m", "ch1");
Check(no.Contains("no capture: give file= or name="), "no capture says: " + no);
Check(Run(Nobody, "sa", "bad").Contains("no capture to keep: give file= or name="), "sa with nothing to keep");

// without an instrument the file of one command is what the next one reads, and the replies say so
var first = Run(Nobody, "m", "file=named.csv");
Check(first.Contains("NOTE: named.csv: ch2 = column vin") && first.Contains("named.csv is now the current capture"), "file= does not become current: " + first);
var next = Run(Nobody, "m", "ch2");
Check(next.Contains("( the current capture: named.csv )") && next.Contains("11.00V"), "the current capture is not read, or not named: " + next);
Check(!Run(Nobody, "m", "file=named.csv").Contains("is now the current"), "the same file is kept again");
var loaded = Run(Nobody, "ld", "bad.csv");
Check(loaded.Contains("bad.csv is now the current capture") && loaded.Contains("name=prev"), "ld does not make it current: " + loaded);
Check(Run(Nobody, "sa", "again").Contains("again.adh"), "sa after ld");
Check(Run(Nobody, "ld", "kept3").Contains("kept3 is now the current capture") && Run(Nobody, "m", "ch3").Contains("3.00V"), "ld of a kept capture");

// tables and workbooks of a file or a kept capture, with no gateway
var book = Run(Nobody, "ex", "file=named.csv");
Check(book.Contains("named.xlsx") && File.Exists(Path.Combine(files, "captures", "named.xlsx")) || book.Contains("no workbook writer"), "ex file=: " + book);
var keptBook = Run(Nobody, "ex", "out2", "name=kept3");
Check(keptBook.Contains("out2.xlsx") || keptBook.Contains("no workbook writer"), "ex name=: " + keptBook);
var cut = Run(Nobody, "wv", "ch1", "name=kept3", "csv=cut", "from=0", "to=2");
Check(cut.Contains("cut.csv: 2 rows"), "wv csv=: " + cut);
Check(Run(Nobody, "sa", "t.csv", "name=kept3").Contains("t.csv: 3 rows, t and ch1 ch3"), "sa name.csv name=");
var mixed = Run(Nobody, "mx", "ch1", "ch3-ch1", "file=three.csv", "save=diff");
Check(mixed.TrimEnd().Split('\n') is { Length: <= 2 } && mixed.Contains("kept as diff") && mixed.Contains("ch2=ch3-ch1") && !mixed.Contains("ch1=ch1"), "mx save= says more than it must: " + mixed);

// wh of a table and of a kept capture
var what = Run(Nobody, "wv", "file=named.csv");
var describe = assembly.GetType("AdHocScope.Instrument")!.GetMethod("What", BindingFlags.NonPublic | BindingFlags.Static)!;
string Wh(string path)
{
    var to = new StringWriter();
    var console = Console.Out;
    Console.SetOut(to);
    try
    {
        describe.Invoke(null, [path]);
    }
    catch (TargetInvocationException e)
    {
        to.Write(e.InnerException!.Message);
    }
    finally
    {
        Console.SetOut(console);
    }
    return to.ToString();
}
Check(Wh("named.csv") is var table && table.Contains("n=3 fs=1Hz") && table.Contains("ch2 = column vin") && table.Contains("file=named.csv"), "wh of a table: " + Wh("named.csv"));
Check(Wh("hdr.csv").Contains("without a time column: 3 rows"), "wh of a table without time: " + Wh("hdr.csv"));
var inside = Wh(Path.Combine(files, "captures", "kept3.adh"));
Check(inside.Contains("n=3 fs=1Hz") && inside.Contains("ch3") && !inside.Contains("captures: 0"), "wh of a kept capture: " + inside);

// a large table is parsed once
var rows = new System.Text.StringBuilder("t,ch1\n");
for (var i = 0; i < 300_000; i++)
    rows.Append(i).Append(",1.5\n");
File.WriteAllText("large.csv", rows.ToString());
var parsed = Csv.Read("large.csv");
var again = Csv.Read("large.csv");
Check(again.Count == 300_000 && again.Rate == parsed.Rate && again.Ch1[^1] == 1.5f && again.Name == "large.csv", "a table read again differs");
File.AppendAllText("large.csv", "300000,2.5\n");
Check(Csv.Read("large.csv").Count == 300_001, "a table written again is read from what was kept");

// a port of this computer that nobody holds is seen at once; us keeps the gateway of a folder
var stopwatch = System.Diagnostics.Stopwatch.StartNew();
Check(GatewayPipe.Nobody("127.0.0.1:1") && !GatewayPipe.Nobody("192.168.1.5:8510"), "who listens");
try
{
    using var refused = new GatewayPipe("127.0.0.1:1", "/i");
    Check(false, "a connection to nobody");
}
catch (ScopeException) { }
Check(stopwatch.ElapsedMilliseconds < 1000, $"refusing a port nobody holds takes {stopwatch.ElapsedMilliseconds} ms");
var use = assembly.GetType("AdHocScope.Instrument")!;
string Us(params string[] words) => (string)use.GetMethod("Use", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [words])!;
string Address(string? given) => (string)use.GetMethod("Address", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [given])!;
var variable = Environment.GetEnvironmentVariable("SCOPE_GATEWAY");
Environment.SetEnvironmentVariable("SCOPE_GATEWAY", null);
Check(Us("us", "8661").Contains("127.0.0.1:8661") && Address(null) == "127.0.0.1:8661" && Address("8662") == "127.0.0.1:8662", "us does not keep the gateway");
Environment.SetEnvironmentVariable("SCOPE_GATEWAY", "8663");
Check(Address(null) == "127.0.0.1:8663", "SCOPE_GATEWAY is not stronger than us");
Environment.SetEnvironmentVariable("SCOPE_GATEWAY", null);
Check(Us("us", "off").Contains("127.0.0.1:8510") && Address(null) == "127.0.0.1:8510", "us off");
Environment.SetEnvironmentVariable("SCOPE_GATEWAY", variable);

Directory.SetCurrentDirectory(here);
Directory.Delete(files, true);
Environment.SetEnvironmentVariable("SCOPE_DATA", before);

// ---- a command is all or nothing, u and cg are short and leave run / stop alone, and what was taken before a change is
// ---- not read as if it were of now ( A7-A9 A18 A30 A40 A49 A52, C19 C24 C44 )
var bench = Path.Combine(Path.GetTempPath(), "check-ai-bench-" + Environment.ProcessId);
Environment.SetEnvironmentVariable("SCOPE_DATA", bench);
var rig = new Bench();
string On(params string[] line) => Run(() => rig, line);
var partly = On("se", "range1=2V", "level=9V");
Check(partly.Contains("error:") && partly.Contains("nothing of the command stays") && rig.Range == "1V", "a refused command still applies part of itself: " + partly);
var set = On("se", "range1=2V");
Check(set.Contains("changed: ch ch1 vdiv=1V>2V") && !set.Contains("the whole state"), "se does not answer with what changed: " + set);
On("x");
var undone = On("u");
Check(undone.Contains("set back: ch ch1 vdiv=1V") && !undone.Contains("the whole state") && rig.Range == "1V" && !rig.Running,
    "u takes back a run / stop, or says more than it did: " + undone);
Check(!On("s").Contains("NOTE: changed on the instrument"), "what u set is told as another's change");
On("re");
On("se", "span=10ms");
var history = On("cg");
Check(history.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length <= 3 && history.Contains("vdiv=1V>2V"), "cg is not a line a command: " + history);
Check(On("cg", "1").Contains("1 older not listed") && !On("cg", "1").Contains("vdiv=1V>2V"), "cg 1 does not list the last alone");
Check(On("c", "span=4ms", "bogus").Contains("error:"), "c takes an unknown word without a word");
var both = On("m", "ch1", "ch2");
Check(both.Contains("ch1 ") && both.Contains("ch2 ") && On("m").Contains("ch2 "), "m measures one input of two: " + both);
On("c");
On("mx", "ch1-ch2");
var chained = On("mx", "ch1-ch2");
Check(chained.Contains("math read before") && chained.Contains("pp=3.00V"), "mx reads its own result as ch1: " + chained);
Check(On("se", "probe1=7").Contains("no probe factor 7"), "a probe factor that does not exist is taken");
Check(Units.Parse("1G", 'f', "rate") == 1e9, "rate=1G is not a number");
// cm takes the live capture on the time base of the reference and leaves the settings as they were
On("c", "name=ref");
rig.Span = "5ms";
var compared = On("cm", "ref");
Check(rig.Span == "5ms" && compared.Contains("PASS"), $"cm: span left {rig.Span}: {compared}");
Directory.Delete(bench, true);
Environment.SetEnvironmentVariable("SCOPE_DATA", before);

// ---- others use the instrument too: a command takes back, records and tells of its own settings only
var shared = Path.Combine(Path.GetTempPath(), "check-ai-shared-" + Environment.ProcessId);
Environment.SetEnvironmentVariable("SCOPE_DATA", shared);
var two = new Shared();
string With(params string[] line) => Run(() => two, line);
var failedOne = With("x");
Check(two.Range == "1V" && two.Span == "5ms", $"a failed command: its own vdiv goes back, another's span stays ( {two.Range}, {two.Span} ): {failedOne}");
Check(failedOne.Contains("set back ch ch1 vdiv=1V>2V") && failedOne.Contains("changed on the instrument while this command ran") && failedOne.Contains("tb span=20ms>5ms"),
    "a failed command does not tell what went back and what another changed: " + failedOne);
two.Span = "20ms";
var keeps = With("r");
Check(two.Range == "2V" && two.Span == "5ms" && keeps.Contains("changed on the instrument while"), "a command keeps its change and tells another's: " + keeps);
var history2 = With("cg");
Check(history2.Contains("vdiv=1V>2V") && !history2.Contains("span="), "another's change is in the history of the command: " + history2);
With("u");
Check(two.Range == "1V" && two.Span == "5ms", $"u takes back another's change ( {two.Range}, {two.Span} )");
// another changes what the command has set, after it: left as they set it
var overtaken = With("as");
Check(two.Range == "5V" && !overtaken.Contains("set back ch"), "what another set after the command is taken back: " + overtaken);
Directory.Delete(shared, true);
Environment.SetEnvironmentVariable("SCOPE_DATA", before);

// ---- commands of one caller that run beside a long one of its own do not lay its work to others, and still tell theirs
var beside = Path.Combine(Path.GetTempPath(), "check-ai-beside-" + Environment.ProcessId);
Environment.SetEnvironmentVariable("SCOPE_DATA", beside);
Beside.Reset();
string Ask(params string[] line) => Run(() => new Beside(), line);
const string Others_ = "changed on the instrument";
Ask("s"); // what the caller knows
var during = new List<string>();
Beside.While = () =>
{
    Beside.While = null;
    during.Add(Ask("s")); // beside the long one: its trigger mode and range are the caller's own
    Beside.Running = false; // the shot: the instrument stops itself
    during.Add(Ask("s"));
    Beside.Running = true;
    Beside.Span = "5ms"; // the person
    during.Add(Ask("s"));
    during.Add(Ask("r")); // sets the range of ch2
};
var whole = Ask("as"); // sets range and mode, waits, sets the mode back
Check(during.Count == 4 && !during[0].Contains(Others_), "a long command of the caller is laid to another: " + during.FirstOrDefault());
Check(during.Count == 4 && !during[1].Contains(Others_), "the stop of the caller's own single shot is laid to another: " + during.ElementAtOrDefault(1));
Check(during.Count == 4 && during[2].Contains("tb span=5ms") && !during[2].Contains("ch1") && !during[2].Contains("tg mode"),
    "what the person changes beside a long command is not told, or more than that is: " + during.ElementAtOrDefault(2));
Check(whole.Contains("while this command ran") && whole.Contains("tb span=20ms>5ms") && !whole.Contains("ch2"),
    "the long command tells the caller's other command as another's, or not the person: " + whole);
var later = Ask("s");
Check(!later.Contains(Others_), "after the long command its own changes are told as another's: " + later);
Beside.Range = "5V"; // the person
var theirs = Ask("s");
Check(theirs.Contains(Others_) && theirs.Contains("ch ch1 vdiv=5V"), "a real change is hidden: " + theirs);
Beside.Range = "2V"; // the person, to a value the caller has set before all that
theirs = Ask("s");
Check(theirs.Contains("ch ch1 vdiv=2V"), "a change back to what a command set long ago is hidden: " + theirs);
Directory.Delete(beside, true);
Environment.SetEnvironmentVariable("SCOPE_DATA", before);

// ---- a cancel ends a command at its next wait and sets back what it had set
Environment.SetEnvironmentVariable("SCOPE_DATA", shared);
var slow = new Shared();
var stop = new CancellationTokenSource(500);
var busy = assembly.GetType("AdHocScope.Busy")!;
var said2 = new StringWriter();
using (var running = (IDisposable)busy.GetMethod("Command", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public)!.Invoke(null, ["w", stop.Token, false])!)
{
    var console = Console.Out;
    Console.SetOut(said2);
    var clock = System.Diagnostics.Stopwatch.StartNew();
    try
    {
        Tool.Run(["a"], _ => slow);
    }
    finally
    {
        Console.SetOut(console);
    }
    Check(clock.ElapsedMilliseconds < 5000, "a cancel does not end a waiting command");
}
Check(said2.ToString().Contains("cancelled") && slow.Range == "1V", $"a cancelled command: {slow.Range} {said2}");
Directory.Delete(shared, true);
Environment.SetEnvironmentVariable("SCOPE_DATA", before);

Console.WriteLine("own commands told by each: " + string.Join(", ", own.Select(p => $"{p.Key} {p.Value}")));
foreach (var f in failed)
    Console.WriteLine("FAILED: " + f);
Console.WriteLine(failed.Count == 0 ? $"ok: {drivers.Count} instruments" : $"{failed.Count} failed");
return failed.Count == 0 ? 0 : 1;

/// <summary>An instrument another viewer uses: its commands set the range of ch1, and while they run the time base is
/// changed from outside. x fails after that, r ends well, as finds the range set from outside too; a waits for long.</summary>
sealed class Shared : Scope
{
    public string Range = "1V", Span = "20ms";
    public override Limits Limits => new() { MaxRate = 1e6, MaxLength = 1000 };
    public override Profile Profile => new() { Instrument = "a shared one", Inputs = ["ch1"], MaxRate = 1e6, MaxLength = 1000, Ranges = true };
    public override IReadOnlyList<string> Snapshot() => [$"channel ch1 vdiv={Range}", $"timebase span={Span}"];
    public override string Info() => "shared";
    public override string State() => "";
    protected override void Apply(Setup setup) { }
    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        switch (name)
        {
            case "channel": Range = kv["vdiv"]; return true;
            case "timebase": Span = kv["span"]; return true;
            case "stop": // x
                Setting(() => Range = "2V");
                Span = "5ms";
                throw new ScopeException("failed after a setting");
            case "run": // r
                Setting(() => Range = "2V");
                Span = "5ms";
                return true;
            case "autoset": // as
                Setting(() => Range = "2V");
                Range = "5V"; // from outside, after the command's own
                throw new ScopeException("failed");
            case "auto":
                return false;
            default: return false;
        }
    }
    public override Capture Auto(string source = "ch1") // a
    {
        Setting(() => Range = "2V");
        using var waiting = Watched(out var captures);
        return captures;
    }
    IDisposable Watched(out Capture c)
    {
        Watch(60, _ => null);
        c = Force();
        return new MemoryStream();
    }
    protected override Capture? Take(double waitSeconds)
    {
        Thread.Sleep(20);
        return Force();
    }
    protected override Capture Force()
    {
        var c = new Capture { Rate = 1e6, Triggered = true };
        c.Channels = [new Channel("ch1", [0f, 1f, 0f, 1f], -5, 5)];
        return c;
    }
    protected override void Write(Stream to, Capture capture) => to.WriteByte(1);
    protected override Capture Read(Stream from) => Force();
    public override void Dispose() { }
}

/// <summary>An instrument that several commands of one caller use at once: as sets the range of ch1 and the trigger mode,
/// waits ( While runs ) and sets the mode back; r sets the range of ch2.</summary>
sealed class Beside : Scope
{
    public static string Range = "1V", Range2 = "1V", Span = "20ms", Mode = "auto";
    public static bool Running = true;
    public static Action? While;
    public static void Reset() => (Range, Range2, Span, Mode, Running, While) = ("1V", "1V", "20ms", "auto", true, null);
    public override Limits Limits => new() { MaxRate = 1e6, MaxLength = 1000 };
    public override Profile Profile => new() { Instrument = "used beside", Inputs = ["ch1", "ch2"], MaxRate = 1e6, MaxLength = 1000, Ranges = true };
    public override IReadOnlyList<string> Snapshot() =>
        [$"channel ch1 vdiv={Range}", $"channel ch2 vdiv={Range2}", $"timebase span={Span}", $"trigger mode={Mode}", Running ? "run" : "stop"];
    public override string Info() => "beside";
    public override string State() => "";
    protected override void Apply(Setup setup) { }
    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        switch (name)
        {
            case "autoset": // as
                Setting(() => Range = "2V");
                Setting(() => Mode = "single");
                While?.Invoke();
                Setting(() => Mode = "auto");
                return true;
            case "run": // r
                Setting(() => Range2 = "2V");
                return true;
            default: return false;
        }
    }
    protected override Capture? Take(double waitSeconds) => null;
    protected override Capture Force() => new() { Rate = 1e6 };
    protected override void Write(Stream to, Capture capture) => to.WriteByte(1);
    protected override Capture Read(Stream from) => Force();
    public override void Dispose() { }
}

static class Box
{
    public static Func<T> Of<T>(T value) => () => value;
}

/// <summary>An instrument with windows, 10 divisions of volts.</summary>
sealed class Windowed : Scope
{
    public override Limits Limits => new() { MaxRate = 1e6, MaxLength = 1000 };
    public override Profile Profile => new() { Instrument = "a fake", Inputs = ["ch1", "ch2"], MaxRate = 1e6, MaxLength = 1000, Ranges = true, VoltsDivisions = 10 };
    public override IReadOnlyList<string> Snapshot() => [];
    public override string Info() => "a fake";
    public override string State() => "";
    protected override void Apply(Setup setup) { }
    protected override Capture? Take(double waitSeconds) => Force();
    protected override Capture Force()
    {
        var c = new Capture { Rate = 500e3, Triggered = true, TriggerIndex = 500 };
        c.Channels = [new Channel("ch1", Enumerable.Range(0, 1000).Select(i => i / 100 % 2 * 5f).ToArray(), -1, 9),
                      new Channel("ch2", Enumerable.Range(0, 1000).Select(i => (float)Math.Sin(i / 40.0)).ToArray(), -5, 5)];
        return c;
    }
    protected override void Write(Stream to, Capture capture) => to.WriteByte(1);
    protected override Capture Read(Stream from) => Force();
    public override void Dispose() { }
}

/// <summary>An instrument without a link: settings it tells as commands, a capture of a square wave.</summary>
sealed class Fake : Scope
{
    public string Range = "1V";
    public override Limits Limits => new() { MaxRate = 1e6, MaxLength = 1000 };
    public override Profile Profile => new() { Instrument = "a fake", Inputs = ["ch1"], MaxRate = 1e6, MaxLength = 1000 };
    public override IReadOnlyList<string> Snapshot() => [$"channel ch1 vdiv={Range}", "timebase div=1ms"];
    public override string Info() => "a fake";
    public override string State() => "ch1 " + Range;
    protected override void Apply(Setup setup) { }
    protected override Capture? Take(double waitSeconds) => Force();
    protected override Capture Force()
    {
        var c = new Capture { Rate = 1e6, Triggered = true };
        c.Channels = [new Channel("ch1", Enumerable.Range(0, 1000).Select(i => i / 100 % 2 * 3f).ToArray(), -5, 5)];
        return c;
    }
    // the last capture is read back as one of no file: the check is about what is said before it
    protected override void Write(Stream to, Capture capture) => to.WriteByte(1);
    protected override Capture Read(Stream from) => Force();
    public override void Dispose() { }
}

/// <summary>An instrument without a link whose settings commands change and replay: two inputs, run and stop.</summary>
sealed class Bench : Scope
{
    public string Range = "1V", Span = "20ms";
    public bool Running = true;
    public override Limits Limits => new() { MaxRate = 1e6, MaxLength = 1000 };
    public override Profile Profile => new() { Instrument = "a bench", Inputs = ["ch1", "ch2"], MaxRate = 1e6, MaxLength = 1000, Ranges = true };
    public override IReadOnlyList<string> Snapshot() => [$"channel ch1 vdiv={Range}", $"timebase span={Span}", Running ? "run" : "stop"];
    public override string Info() => "a bench";
    public override string State() => "the whole state";
    protected override void Apply(Setup setup)
    {
        if (setup.Range1 is { } volts)
            Range = Units.Si(volts, "V");
        if (setup.Span is { } seconds)
            Span = Units.Si(seconds, "s");
        if (setup.Level != null)
            throw new ScopeException("level is off the screen", "level=mid");
    }
    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        switch (name)
        {
            case "channel": Range = kv["vdiv"]; break;
            case "timebase": Span = kv["span"]; break;
            case "run" or "stop": Running = name == "run"; break;
            default: return false;
        }
        return true;
    }
    protected override Capture? Take(double waitSeconds) => Force();
    protected override Capture Force()
    {
        var c = new Capture { Rate = 1e6, Triggered = true };
        c.Channels = [new Channel("ch1", Enumerable.Range(0, 1000).Select(i => i / 100 % 2 * 3f).ToArray(), -5, 5),
                      new Channel("ch2", Enumerable.Range(0, 1000).Select(_ => 1f).ToArray(), -5, 5)];
        return c;
    }
    protected override void Write(Stream to, Capture capture)
    {
        var w = new BinaryWriter(to);
        w.Write(capture.Rate);
        w.Write(capture.Channels.Count);
        foreach (var channel in capture.Channels)
        {
            w.Write(channel.Name);
            w.Write(channel.Volts.Length);
            foreach (var v in channel.Volts)
                w.Write(v);
        }
    }
    protected override Capture Read(Stream from)
    {
        var r = new BinaryReader(from);
        var c = new Capture { Rate = r.ReadDouble(), Triggered = true };
        var channels = new Channel[r.ReadInt32()];
        for (var k = 0; k < channels.Length; k++)
        {
            var name = r.ReadString();
            var volts = new float[r.ReadInt32()];
            for (var i = 0; i < volts.Length; i++)
                volts[i] = r.ReadSingle();
            channels[k] = new Channel(name, volts, -5, 5);
        }
        c.Channels = [.. channels];
        return c;
    }
    public override void Dispose() { }
}
