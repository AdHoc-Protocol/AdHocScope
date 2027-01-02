// jb report: the finished job as one page a person reads, prints and keeps - the conclusion, what was replaced, every
// measured point with its verdict, the photos with the points on them and what was done step by step. Made from the job
// itself ( Job.cs ); the AI adds at most its conclusion. The gateway serves it as /j/report.

using System.Globalization;
using System.Net;
using System.Text;

namespace AdHocScope;

internal static partial class Jobs
{
    static string ReportFile => Path.Combine(Scope.Folder, "job-report.html");

    // jb report [note="..."]: under the lock of the state
    static string Finished(string? note)
    {
        var d = Data;
        if (!Any(d))
            throw new ScopeException("jb report: no job", "jb title=\"what is broken\" starts one");
        if (note != null)
        {
            d.Conclusion = note.Length == 0 ? null : note;
            Save();
        }

        Directory.CreateDirectory(Scope.Folder);
        File.WriteAllText(ReportFile, ReportPage(d));
        var bad = d.Points.Count(p => p.Verdict == "bad");
        var open = d.Points.Count(p => p.Verdict == "?");
        return $"report: {Shown(ReportFile)} ( {d.Points.Count} points{(bad > 0 ? $", {bad} bad" : "")}{(open > 0 ? $", {open} not judged" : "")}, {d.Photos.Count} photos ); for the person: {Page}/report" +
               (d.Conclusion == null ? "\nno conclusion in it: jb report note=\"what was wrong and what was done\"; a part replaced: jr <point> \"470uF 16V new\" v=fixed" : "");
    }

    /// <summary>The report of the present job, made now; null: there is no job.</summary>
    public static string? Report()
    {
        lock (sync)
            return Any(Data) ? ReportPage(Data) : null;
    }

    static string ReportPage(JobData d)
    {
        static string H(string text) => WebUtility.HtmlEncode(text);
        static string Word(string verdict) => verdict switch { "ok" => "good", "bad" => "FAULT", "fixed" => "replaced / repaired", _ => "not judged" };
        static string Class(string verdict) => verdict switch { "ok" => "ok", "bad" => "bad", "fixed" => "fixed", _ => "q" };
        var page = new StringBuilder("<!doctype html>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">\n");
        page.Append($"<title>{H(d.Title.Length > 0 ? d.Title : "Repair report")}</title>\n");
        page.Append("""
            <style>
            body{font:15px/1.5 system-ui,sans-serif;color:#111;max-width:60em;margin:2em auto;padding:0 1em}
            h1{margin-bottom:0}h2{margin-top:1.6em;border-bottom:1px solid #ccc}.sub{color:#666}
            table{border-collapse:collapse;width:100%}td,th{border:1px solid #ccc;padding:4px 8px;text-align:left;vertical-align:top}
            .ok{color:#137333}.bad{color:#b3261e;font-weight:600}.fixed{color:#1455b5;font-weight:600}.q{color:#666}
            img{max-width:100%;border:1px solid #ccc}figure{margin:1em 0;page-break-inside:avoid}.said{white-space:pre-wrap}
            </style>

            """);
        page.Append($"<h1>{H(d.Title.Length > 0 ? d.Title : "Repair report")}</h1>\n<div class=\"sub\">{(d.Kind == "car" ? "car electronics" : "circuit board")}, " +
                    $"report of {DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}</div>\n");
        if (d.Conclusion != null)
            page.Append($"<h2>Conclusion</h2>\n<p class=\"said\">{H(d.Conclusion)}</p>\n");

        foreach (var (verdict, heading) in new[] { ("fixed", "Replaced / repaired"), ("bad", "Faults still open") })
        {
            var some = d.Points.Where(p => p.Verdict == verdict).ToList();
            if (some.Count > 0)
                page.Append($"<h2>{heading}</h2>\n<ul>\n").AppendJoin('\n', some.Select(p => $"<li class=\"{Class(verdict)}\">{H(p.Name)}: {H(p.Value)}</li>")).Append("\n</ul>\n");
        }

        if (d.Points.Count > 0)
        {
            page.Append("<h2>Measured</h2>\n<table><tr><th>point</th><th>reading</th><th>verdict</th></tr>\n");
            foreach (var p in d.Points)
                page.Append($"<tr><td>{H(p.Name)}</td><td>{H(p.Value)}</td><td class=\"{Class(p.Verdict)}\">{Word(p.Verdict)}</td></tr>\n");
            page.Append("</table>\n");
        }

        if (d.Photos.Count > 0)
        {
            page.Append("<h2>Photos</h2>\n");
            foreach (var photo in d.Photos)
            {
                if (!File.Exists(Path.Combine(Folder, photo.Id + ".png")))
                    continue;
                var fit = Math.Min(1.0, 1400.0 / Math.Max(photo.Width, photo.Height));
                var image = Drawn(d, photo, (0, 0, photo.Width, photo.Height), ((int)Math.Round(photo.Width * fit), (int)Math.Round(photo.Height * fit)), false, false, null, []);
                var dotted = d.Points.Any(p => p.Photo == photo.Id && p.X != null);
                page.Append($"<figure><img alt=\"{H(photo.Name)}\" src=\"data:image/jpeg;base64,{Convert.ToBase64String(image.ToJpeg(80))}\">" +
                            $"<figcaption>{H(photo.Name)}{(dotted ? " - dots: the measured points ( green good, red fault, blue replaced )" : "")}</figcaption></figure>\n");
            }
        }

        var steps = d.Steps.Where(s => s.Text.Length > 0).ToList();
        if (steps.Count > 0 || d.Answers.Count > 0)
        {
            page.Append("<h2>What was done</h2>\n<ol>\n");
            foreach (var step in steps)
            {
                page.Append($"<li value=\"{step.N}\">{H(step.Text)}");
                foreach (var a in d.Answers.Where(a => a.Step == step.N))
                    page.Append($"<br><span class=\"sub\">{H(a.At)} {H(a.Verdict == "note" ? "wrote" : a.Verdict)}{(a.Text is { Length: > 0 } said ? ": " + H(said) : "")}</span>");
                page.Append("</li>\n");
            }

            page.Append("</ol>\n");
        }

        if (Facts.All() is { Count: > 0 } facts)
            page.Append("<h2>Found by the analyses</h2>\n<ul>\n").AppendJoin('\n', facts.Select(f => $"<li>{H(f.Key)}: {H(f.Value)} <span class=\"sub\">( {H(f.From)} )</span></li>")).Append("\n</ul>\n");
        return page.ToString();
    }
}
