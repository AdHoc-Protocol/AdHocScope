#:property PublishAot=false
#:project ../AdHocScope.csproj
// The repair job ( jb ja jv jm jq jw jr, ../../csharp/Job.cs ): a photo in, marks on it, the step, the answer of the
// person, the map of the points, a new job, the files a chat from outside may name, and the guides h repair / h car.
// No instrument and no gateway: dotnet run common/tool/check-job/Check.cs

using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using AdHocScope;

var folder = Path.Combine(Path.GetTempPath(), "check-job-" + Environment.ProcessId);
Directory.CreateDirectory(folder);
Environment.SetEnvironmentVariable("SCOPE_DATA", Path.Combine(folder, "captures"));
var failed = new List<string>();
void Check(bool ok, string what)
{
    if (!ok)
        failed.Add(what);
}

var assembly = typeof(Tool).Assembly;
var jobs = assembly.GetType("AdHocScope.Jobs") ?? throw new Exception("no Jobs");
MethodInfo Method(string name) => jobs.GetMethod(name, BindingFlags.Public | BindingFlags.Static)!;
(int Code, string Text) Run(params string[] words) => ((int, string))Method("Run").Invoke(null, [words])!;
string Ok(params string[] words)
{
    var (code, text) = Run(words);
    Check(code == 0, $"{string.Join(' ', words)}: {text}");
    return text;
}

string Refused(params string[] words)
{
    var (code, text) = Run(words);
    Check(code == 1 && text.StartsWith("error:"), $"{string.Join(' ', words)} was taken: {text}");
    return text;
}

// ---- a PNG of 300x200 in each form a browser or a program writes
static byte[] Png(int width, int height, int kind)
{
    static uint Crc(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c ^= b;
            for (var i = 0; i < 8; i++)
                c = c >> 1 ^ (0xEDB88320u & (0 - (c & 1)));
        }

        return ~c;
    }

    var png = new MemoryStream();
    png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
    void Chunk(string name, byte[] data)
    {
        byte[] whole = [.. name.Select(x => (byte)x), .. data];
        var number = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(whole);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc(whole));
        png.Write(number);
    }

    var head = new byte[13];
    BinaryPrimitives.WriteInt32BigEndian(head, width);
    BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), height);
    head[8] = 8;
    head[9] = (byte)kind; // 0 grey, 2 RGB, 6 RGBA
    Chunk("IHDR", head);
    var channels = kind == 0 ? 1 : kind == 2 ? 3 : 4;
    var rows = new MemoryStream();
    using (var z = new ZLibStream(rows, CompressionLevel.Fastest, true))
        for (var y = 0; y < height; y++)
        {
            var row = new byte[1 + width * channels];
            row[0] = (byte)(y % 3); // none, sub, up
            var raw = new byte[width * channels];
            var above = new byte[width * channels];
            for (var i = 0; i < raw.Length; i++)
                (raw[i], above[i]) = ((byte)(i + y), (byte)(i + y - 1));
            for (var i = 0; i < raw.Length; i++)
                row[1 + i] = (y % 3) switch { 1 => (byte)(raw[i] - (i >= channels ? raw[i - channels] : 0)), 2 => (byte)(raw[i] - (y > 0 ? above[i] : 0)), _ => raw[i] };
            z.Write(row);
        }

    Chunk("IDAT", rows.ToArray());
    Chunk("IEND", []);
    return png.ToArray();
}

static (int Width, int Height) Jpeg(string path)
{
    var b = File.ReadAllBytes(path);
    if (b is not [0xFF, 0xD8, ..] || b[^2] != 0xFF || b[^1] != 0xD9)
        return default;
    for (var i = 2; i + 9 < b.Length; i += 2 + (b[i + 2] << 8 | b[i + 3]))
        if (b[i + 1] == 0xC0)
            return (b[i + 7] << 8 | b[i + 8], b[i + 5] << 8 | b[i + 6]);
    return default;
}

static string PictureOf(string text) => text.Split('\n').First(l => l.StartsWith("picture: "))[9..].Trim();

string? Notice() => (string?)Method("Notice").Invoke(null, null);

try
{
    Check(Ok("jb").Contains("no job yet"), "a job before there is one");
    Check(Ok("jb", "title=dead board").Contains("dead board"), "jb title=");
    foreach (var kind in new[] { 0, 2, 6 })
    {
        var file = Path.Combine(folder, $"k{kind}.png");
        File.WriteAllBytes(file, Png(300, 200, kind));
        Check(Ok("ja", file, "name=board" + kind).Contains("300x200"), $"ja of colour type {kind}");
    }

    Check(Jpeg(Path.Combine(folder, "captures", "job", "p1.jpg")) == (300, 200), "the full size JPEG of the page");
    File.WriteAllText(Path.Combine(folder, "not.png"), "text");
    Refused("ja", Path.Combine(folder, "not.png"));

    // a picture the AI added itself is no news: jw waits for the person, nothing is noted
    Check(Ok("jw", "s=0.3").Contains("no answer yet"), "jw ends on photos of ja");
    Check(Notice() == null, "ja photos are noted: " + Notice());
    // one the person added is
    Method("AddPhoto").Invoke(null, ["from the page", Png(300, 200, 2), false]);
    Check(Notice()?.Contains("added 1 photo") == true, "a photo of the person is not noted: " + Notice());
    var news = Ok("jw", "s=5");
    Check(news.Contains("new photo p4 \"from the page\"") && !news.Contains("new photo p1"), "jw does not tell the photo of the person: " + news);
    Check(Notice() == null, "a photo read by jw is still noted");

    var view = Ok("jv", "p1");
    Check(Jpeg(PictureOf(view)).Width >= 300, "jv gives no picture");
    Check(Jpeg(PictureOf(Ok("jv", "board2", "at=100,100", "size=50"))).Width >= 800, "a part is not enlarged");
    Refused("jv", "p9");

    // jm shows the place at once; the person sees the mark with the words of jq
    var put = Ok("jm", "p1", "200,150", "role=ch1", "say=pin 8", "from=10,10");
    Check(put.Contains("step 1, mark 1") && put.Contains("does not see it before jq"), "jm: " + put);
    Check(Jpeg(PictureOf(put)).Width >= 400, "jm gives no picture of the place");
    var moved = Ok("jm", "p1", "120,80", "role=ch1");
    Check(moved.Contains("mark 1") && moved.Contains("replaces 200,150"), "a tip put again does not replace its mark: " + moved);
    Check(Ok("jm", "p1", "20,20", "role=gnd", "box=60,60").Contains("mark 2"), "jm of the ground");
    Ok("jm", "p1", "250,20");
    Check(Ok("jm", "p1", "251,21").Contains("replaces 250,20"), "a second look mark on the same spot");
    Check(Ok("jm", "p1", "100,190").Contains("mark 4"), "a look mark elsewhere is another one");
    var off = Ok("jm", "off", "3");
    Check(off.Contains("mark 3 is off") && off.Contains("4) p1 100,190") && !off.Contains("251,21"), "jm off n: " + off);
    Refused("jm", "off", "9");
    Ok("jm", "off", "4");
    Check(Ok("jb").Contains("not sent") && Ok("jb").Contains("1) p1 120,80 ch1 \"pin 8\""), "the step being prepared: " + Ok("jb"));
    Check(!((string)Method("Json").Invoke(null, null)!).Contains("\"marks\""), "the page gets marks of a step not asked yet");
    Refused("jm", "p1", "900,80", "role=ch1");
    Refused("jm", "p1", "20,20", "role=ch3");
    Ok("jq", "Put CH1 on pin 8 (Vcc=3.3 V), then press Done");
    var state = Ok("jb");
    Check(state.Contains("Vcc=3.3 V") && state.Contains("pin 8"), "the open step is not told: " + state);
    Check(Ok("jv", "p1").Contains("ch1 at 120,80"), "the marks are not in the view");
    Check(((string)Method("Json").Invoke(null, null)!).Contains("\"marks\""), "the page gets no marks after jq");
    Check(Ok("jw", "s=0.3").Contains("no answer yet"), "jw ends without an answer");

    var tap = Activator.CreateInstance(assembly.GetType("AdHocScope.JobTap")!)!;
    foreach (var (key, value) in new (string, object)[] { ("Photo", "p1"), ("X", 7), ("Y", 9) })
    {
        var property = tap.GetType().GetProperty(key)!;
        property.SetValue(tap, Convert.ChangeType(value, property.PropertyType));
    }

    var taps = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tap.GetType()))!;
    taps.Add(tap);
    var waiting = Task.Run(() => Ok("jw", "s=10"));
    await Task.Delay(300);
    Method("Answer").Invoke(null, ["cant", "no room there", taps]);
    var answer = await waiting;

    // a word of the person is noted in one line until jw has read it
    var none = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tap.GetType()))!;
    Method("Answer").Invoke(null, ["note", "wrong pin:\nit was U5", none]);
    var note = Notice();
    Check(note != null && note.StartsWith("NOTE:") && note.Contains("step 1: wrote") && note.Contains("wrong pin: it was U5") && !note.Contains('\n'), "the notice: " + note);
    Check(Notice() == note && Ok("jb").Length > 0 && Notice() == note, "the notice goes before jw has read it");
    Check(((string)Method("Waiting").Invoke(null, [true])!).Split('\n') is [var head, var last] && head.StartsWith("job: \"dead board\"") && last == note, "the job and the notice under l");
    Check(Ok("jw", "s=5").Contains("wrong pin") && Notice() == null, "jw does not take the notice away");
    Check(answer.Contains("step 1: cant") && answer.Contains("no room there") && answer.Contains("p1 at 7,9"), "the answer: " + answer);
    Check(Ok("jm", "p1", "50,50", "role=ch1").Contains("step 2"), "an answered step is not closed");
    var recalled = Ok("jb");
    Check(recalled.Contains("step 1: cant \"no room there\"") && recalled.Contains("wrote \"wrong pin: it was U5\""), "jb loses the words of the person after jw: " + recalled);
    var marked = Ok("jr", "TP9", "1.8V", "on=ch1");
    Check(marked.Contains("dot at p1 50,50"), "jr on=ch1 does not put the dot at the mark: " + marked);
    Ok("jr", "off", "TP9");
    // a wait a caller cancels ends at once
    var stop = new CancellationTokenSource();
    var command = tap.GetType().Assembly.GetType("AdHocScope.Busy")!.GetMethod("Command", BindingFlags.NonPublic | BindingFlags.Static)!;
    var cancelled = Task.Run(() =>
    {
        using var busy = (IDisposable)command.Invoke(null, ["jw", stop.Token, false])!;
        return Run("jw", "s=60");
    });
    await Task.Delay(300);
    stop.Cancel();
    var over = await Task.WhenAny(cancelled, Task.Delay(3000)) == cancelled;
    Check(over && (cancelled.IsFaulted ? cancelled.Exception!.ToString().Contains("CancelledException") : cancelled.Result.Text.Contains("cancelled")), "a wait is not cancelled");

    Check(Ok("jr", "U7.out", "ripple=400mV at 0.92 V", "v=bad", "on=p1:120,80").Contains("ripple=400mV"), "jr loses its value");
    Ok("jr", "U7.out", "v=ok");
    Check(Ok("jb").Contains("U7.out = ripple=400mV at 0.92 V  [ok]"), "the map of the points");
    Ok("jr", "off", "U7.out");

    var json = (string)Method("Json").Invoke(null, null)!;
    Check(json.Contains("\"photos\"") && json.Contains("\"version\""), "the state for the page");
    // a title on a job that runs only names it: nothing is lost
    var named = Ok("jb", "title=board does not start");
    Check(named.Contains("board does not start") && named.Contains("p1 \"board0\"") && named.Contains("U7.out") == false, "rename: " + named);
    Check(Ok("jb", "kind=car").Contains("( car )") && Ok("jb").Contains("p4 \"from the page\""), "kind= alone");
    Check(Directory.GetDirectories(Path.Combine(folder, "captures"), "job-*").Length == 0, "a rename made a job");
    Ok("jr", "J1.12V", "12.1 V", "v=ok");
    Refused("jb", "new=yes");

    // another job only when it is asked for; the one before is kept and can be taken up again
    var fresh = Ok("jb", "new=yes", "title=a car", "kind=car");
    var keptDirs = Directory.GetDirectories(Path.Combine(folder, "captures"), "job-*");
    Check(keptDirs.Length == 1, "the old job is not kept");
    var kept = Path.GetFileName(keptDirs.FirstOrDefault() ?? "job-none");
    Check(fresh.Contains("( car )") && fresh.Contains("jb open=" + kept) && fresh.Contains("photos: none"), "jb new=yes: " + fresh);
    var list = Ok("jb", "list");
    Check(list.Contains(kept) && list.Contains("\"board does not start\"") && list.Contains("photos: 4"), "jb list: " + list);
    Refused("jb", "open=job-19990101-000000");
    Refused("jb", "open=../x");
    Refused("jb", "bogus");
    var back = Ok("jb", "open=" + kept);
    Check(back.Contains("board does not start") && back.Contains("p4 \"from the page\"") && back.Contains("J1.12V"), "jb open=: " + back);
    Check(File.Exists(Path.Combine(folder, "captures", "job", "p1.png")) && Ok("jv", "p1").Contains("board0"), "the photos of the job taken up again");
    Check(Ok("jb", "list").Contains("\"a car\""), "the job left by open= is not kept");

    // a chat from outside names files of the captures folder only
    var outside = (AsyncLocal<bool>)typeof(Scope).GetField("Outside", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
    outside.Value = true;
    Refused("ja", Path.Combine(folder, "k2.png"));
    outside.Value = false;

    // ---- named points and pins, the whole step in one command, where the probes are
    Ok("jb", "new=yes", "title=connector", "kind=car");
    Method("AddPhoto").Invoke(null, ["ecu", Png(2000, 1500, 2), false]);
    var listed = Ok("jb");
    Check(listed.Contains("p1 \"ecu\" 2000x1500 ( new )"), "jb does not mark a new photo: " + listed);
    Check(Ok("jw", "s=0.3").Contains("no answer yet") && Notice() == null, "a photo jb has listed is announced again");
    Method("AddPhoto").Invoke(null, ["second", Png(300, 200, 2), false]);
    Ok("jv", "p2");
    Check(Notice() == null && Ok("jw", "s=0.3").Contains("no answer yet"), "a photo jv has shown is announced again");

    var battery = Ok("jm", "name=BAT+", "p1", "1590,200");
    Check(battery.Contains("BAT+ = p1 1590,200") && Jpeg(PictureOf(battery)).Width >= 400, "jm name=: " + battery);
    var pins = Ok("jm", "pins", "ECU", "p1", "1475,1105", "to", "1867,1105", "1475,1169", "count=15", "rows=3");
    Check(pins.Contains("ECU.1..45 on p1") && Jpeg(PictureOf(pins)).Width >= 400, "jm pins: " + pins);
    Refused("jm", "pins", "ECU", "p1", "1475,1105", "1867,1105", "count=15", "rows=3");
    var byName = Ok("jm", "ECU.23", "role=ch1");
    Check(byName.Contains("ch1 on ECU.23 ( p1 1671,1137 )"), "a pin by its name: " + byName);
    Check(Ok("jm", "p1", "1643,1137", "role=ch1").Contains("it is on ECU.22"), "jm does not tell the pin under the mark");
    Check(Ok("jm", "p1", "1657,1137", "role=ch1").Contains("NOT on a named point"), "jm between two pins says nothing");
    var none_ = Refused("jm", "ECU.99", "role=ch1");
    Check(none_.Contains("no named point ECU.99") && none_.Contains("ECU.1..45"), "an unknown name: " + none_);
    Check(Ok("jb").Contains("named points: BAT+ p1, ECU.1..45 p1"), "jb lists no named points");

    Refused("jq", "Probe it then press Done", "ch1=ECU.77");
    var one = Ok("jq", "Probe pin 23 then press Done", "ch1=ECU.23", "gnd=BAT+", "wait=0.3");
    Check(one.Contains("is on the person's page: ch1 on ECU.23") && one.Contains("gnd on BAT+") && one.Contains("no answer yet") && !one.Contains("picture:"), "jq in one call: " + one);
    var open = Ok("jb");
    Check(open.Contains("step 1 ( waiting for the person ): Probe pin 23 then press Done") && !open.Contains("probes now"), "the step of jq: " + open);
    Check(Ok("jq", "Keep the ripple under ch1=2V, press Done").Contains("is on the person's page"), "a sentence with = is taken for a mark");
    Ok("jq", "Probe pin 23 then press Done");
    var nothing = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tap.GetType()))!;
    Method("Answer").Invoke(null, ["done", null, nothing]);
    Ok("jw", "s=5");
    Check(Ok("jb").Contains("probes now ( marks of the steps answered done ): ch1=ECU.23 gnd=BAT+"), "jb does not tell where the probes are: " + Ok("jb"));
    Check((string?)Method("ProbesAt").Invoke(null, [DateTime.UtcNow.AddSeconds(1)]) == "ch1=ECU.23 gnd=BAT+", "the probes of a capture taken after");
    Check(Method("ProbesAt").Invoke(null, [DateTime.UtcNow.AddHours(-1)]) == null, "a capture from before the answer has probes");
    var raw = Ok("jq", "Now pin 8, press Done", "ch2=p1:1500,300");
    Check(raw.Contains("ch2 on p1 1500,300") && Jpeg(PictureOf(raw)).Width >= 400, "places given by numbers are not shown back: " + raw);
    Ok("jr", "CKP", "2.5 V", "v=ok", "on=ECU.7");
    Ok("jr", "TP2", "0 V", "v=bad", "on=p1:100,100");
    var drawn = Ok("jv", "p1");
    Check(drawn.Contains("points drawn: CKP[ok] TP2[bad]") && !drawn.Contains("point CKP at"), "jv repeats the places of the points: " + drawn);

    // ---- the report for the owner: made by the program from the job
    Ok("jr", "CKP", "sensor replaced <new>", "v=fixed");
    var report = Ok("jb", "report", "note=The crank sensor failed when warm; replaced.");
    var written = Path.Combine(folder, "captures", "job-report.html");
    var page = File.Exists(written) ? File.ReadAllText(written) : "";
    Check(report.Contains("2 points, 1 bad") && report.Contains("/j/report") && !report.Contains("no conclusion"), "jb report: " + report);
    Check(page.Contains("The crank sensor failed when warm") && page.Contains("Replaced / repaired") && page.Contains("sensor replaced &lt;new&gt;")
          && page.Contains("FAULT") && page.Contains("data:image/jpeg;base64,") && page.Contains("Now pin 8, press Done"), "the report lacks its parts");
    Check(Method("Report").Invoke(null, null) is string served && served.Contains("Faults still open"), "/j/report gives nothing");
    Refused("jb", "report", "title=x");

    // several names in one command; a named mark brings no picture, a mark by numbers does
    var names = Ok("jm", "names", "p1", "GND.A", "30,30", "OUT", "250,150");
    Check(names.Contains("GND.A 30,30, OUT 250,150") && Jpeg(PictureOf(names)).Width >= 400, "jm names: " + names);
    Refused("jm", "names", "p1", "A", "30,30", "B");
    var by = Ok("jm", "OUT", "role=ch2");
    Check(!by.Contains("picture:"), "a named mark brings its picture again: " + by);
    Check(Ok("jm", "OUT", "role=ch2", "picture=yes").Contains("picture:"), "jm picture=yes");
    var asked = Ok("jq", "Both probes on, then press Done", "ch1=ECU.23", "ch2=OUT");
    Check(asked.Contains("ground clips are one wire"), "jq with a second probe says nothing of the grounds: " + asked);
    var near = Ok("jv", "p1", "at=1671,1137", "size=100");
    Check(near.Contains("ch1 at 1671,1137") && near.Contains("ch2 at 250,150 ( outside this view )") && !near.Contains("TP2"), "jv draws what is outside: " + near);
    Method("Say").Invoke(null, ["look at pin 8"]);
    Check(((string)Method("Json").Invoke(null, null)!).Contains("look at pin 8"), "the page gets no note");
    var before = DateTime.UtcNow;
    Check(!(bool)Method("MovedSince").Invoke(null, [before])!, "a capture after every done is taken for an old one");
    await Task.Delay(20);
    Method("Answer").Invoke(null, ["done", null, nothing]);
    Ok("jw", "s=5");
    Check((bool)Method("MovedSince").Invoke(null, [before])!, "a capture from before done is not seen as old");
    var again = Ok("jr", "CKP", "0 V", "v=bad");
    Check(again.Contains("replaces sensor replaced <new> [fixed]"), "jr replaces without a word: " + again);
    Ok("jr", "CKP", "2.5 V", "v=ok");

    // ---- the guides and the help
    string Help(string words)
    {
        var said = new StringWriter();
        var console = Console.Out;
        Console.SetOut(said);
        try
        {
            Tool.Run(["h", words], _ => new Vds3102("127.0.0.1:1")); // nobody there
        }
        catch (Exception e)
        {
            failed.Add($"h {words}: {e.Message}");
        }
        finally
        {
            Console.SetOut(console);
        }

        return said.ToString();
    }

    foreach (var (words, part) in new[] { ("repair", "Mains"), ("repair", "switch node"), ("repair", "symptom is the test"), ("car", "Ignition secondary"),
                 ("jb", "jb new=yes"), ("jm", "role=ch1"), ("guide", "h car") })
        Check(Help(words).Contains(part), $"h {words} lacks \"{part}\"");
    // every job command tells itself, not the whole job
    (string Code, string Own)[] own = [("ja", "ja board.png"), ("jv", "jv p1 at="), ("jm", "jm off [n]"), ("jq", "jq \"Put"), ("jw", "jw [wait=120]"), ("jr", "jr off U7.out")];
    foreach (var (code, _) in own)
    {
        var told = Help(code);
        foreach (var (other, text) in own)
            Check(told.Contains(text) == (other == code), $"h {code} {(other == code ? "lacks its own text" : "tells " + other + " too")}");
    }
}
finally
{
    Directory.Delete(folder, true);
}

foreach (var one in failed)
    Console.WriteLine("FAILED: " + one);
Console.WriteLine(failed.Count == 0 ? "check-job: all is well" : $"check-job: {failed.Count} failed");
return failed.Count == 0 ? 0 : 1;
