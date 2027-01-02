// What an analysis found: lines of text, and places in the capture that can be shown to the person on the screen.

using System.Text;

namespace AdHocScope;

/// <summary>A place in a capture: seconds from the trigger and volts. One side of a pair alone is a line.</summary>
public sealed record Place(double? From = null, double? To = null, double? Low = null, double? High = null, string? Text = null, bool Bad = false);

public sealed class Report
{
    readonly StringBuilder text = new();
    /// <summary>What is worth showing on the screen, the worst first.</summary>
    public readonly List<Place> Places = [];
    /// <summary>Rules or checks that did not pass.</summary>
    public int Problems { get; private set; }
    public int Warnings { get; private set; }
    /// <summary>What the data could not decide: neither sound nor faulty. Told in words, and the command returns 2.</summary>
    public int Unjudged { get; private set; }

    public Report Line(string line)
    {
        if (text.Length > 0)
            text.Append('\n');
        text.Append(line);
        return this;
    }

    /// <summary>Something is wrong: what, and what to do about it.</summary>
    public Report Problem(string what, Place? where = null)
    {
        Problems++;
        return Tell("PROBLEM", what, where);
    }

    /// <summary>It works, but not by a good margin.</summary>
    public Report Warning(string what, Place? where = null)
    {
        Warnings++;
        return Tell("WARNING", what, where);
    }

    public Report Ok(string what) => Line("ok: " + what);

    /// <summary>What an "ok" can not cover: a fault that comes and goes less often than the record is long. how: the line
    /// or the act that would catch it.</summary>
    public Report Seen(double seconds, string how) => Line($"{Units.Si(seconds, "s", 2)} seen: a fault that comes and goes less often is not excluded -> {how}");

    /// <summary>The lines told carry faults ( marked "!!" ): counted, so the command returns 2.</summary>
    public Report Faulty()
    {
        Problems++;
        return this;
    }

    /// <summary>The record can not support a verdict: why, and what would. Never beside an "ok" on the same matter.</summary>
    public Report Inconclusive(string what, Place? where = null)
    {
        Unjudged++;
        return Tell("INCONCLUSIVE", what, where);
    }

    /// <summary>A problem told in words of its own ( a rule that failed ).</summary>
    public Report Failed(string line, Place? where = null)
    {
        Problems++;
        Line(line);
        if (where != null)
            Places.Add(where with { Bad = true });
        return this;
    }

    Report Tell(string level, string what, Place? where)
    {
        Line($"{level}: {what}{(where?.From is { } t ? $" [t={At(t)}]" : "")}");
        if (where != null)
            Places.Add(where with { Bad = level == "PROBLEM" });
        return this;
    }

    public static string At(double seconds) => Units.Si(seconds, "s", 5);

    /// <summary>The commands offered ( "  next: a; b" ) are to read the capture of this name; c takes one of its own.</summary>
    internal void Reading(string name)
    {
        const string Next = "  next: ";
        var lines = text.ToString().Split('\n').Select(line => !line.StartsWith(Next, StringComparison.Ordinal) ? line :
            Next + string.Join("; ", line[Next.Length..].Split("; ").Select(c => c.StartsWith("c ", StringComparison.Ordinal) ? c : $"{c} name={name}")));
        var all = string.Join('\n', lines);
        text.Clear().Append(all);
    }

    public override string ToString() => text.ToString();
}
