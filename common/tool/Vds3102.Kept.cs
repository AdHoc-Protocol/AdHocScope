// What the program keeps about a VDS3102 between the commands, each a process of its own: what `last` was taken with,
// the trigger level asked for in volts, the settings saved under a name, whether this instrument answers about its
// history, mask test and generator; and what it says when the link or the trigger fails.

using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.VDS3102;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using Packs = org.unirail.AdHocScope.Viewer;

namespace AdHocScope;

public sealed partial class Vds3102
{
    // ------------------------------------------------------------------------------------------- the features not served

    bool unserved, featuresTold;

    static string UnservedFile => Path.Combine(Folder, "vds3102-unserved");

    // an instrument that did not answer is not asked again for a day by the commands that only look around
    bool Unserved => unserved || File.Exists(UnservedFile) && File.ReadAllText(UnservedFile) == Identity?.firmware &&
        DateTime.Now - File.GetLastWriteTime(UnservedFile) < TimeSpan.FromDays(1);

    void Served(bool answers)
    {
        (unserved, featuresTold) = (!answers, answers);
        try
        {
            if (answers)
                File.Delete(UnservedFile);
            else
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(UnservedFile, Identity?.firmware ?? "?");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // only the waiting is repeated then
        }
    }

    /// <summary>The lines of Snapshot() that set the generator, the history and the mask test; none where the instrument
    /// does not tell them. Asks for them: the caller holds no lock.</summary>
    List<string> FeatureLines()
    {
        var lines = new List<string>();
        if (!HasFeatures(Identity?.firmware) || Unserved)
            return lines;
        try
        {
            TellState();
        }
        catch (ScopeException)
        {
            return lines; // noted: not asked again by the commands after this one
        }
        lock (gate)
        {
            static string On(bool on) => on ? "on" : "off";
            if (generator.PeriodUs > 0)
                lines.Add($"gen freq={Units.Si(1e6 / generator.PeriodUs, "Hz", 9)} duty={Units.Fixed(100.0 * (generator.HighUs > 0 ? generator.HighUs : generator.PeriodUs / 2.0) / generator.PeriodUs, 3)}");
            lines.Add($"gen {On(generator.On)}");
            lines.Add($"past {On(history.On)}");
            lines.Add($"mask {On(maskTest.On)}");
            lines.Add($"mask stop={On(maskTest.StopOnFail)}");
        }
        return lines;
    }

    // the sync connector as it was before the generator took it: the instrument is to give it back, checked here
    static string ConnectorFile => Path.Combine(Folder, "vds3102-connector");

    // ------------------------------------------------------------------------------------------- the settings by name

    static string SetupFile(string name) => name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
        ? throw new ScopeException($"bad name {name}", "a plain file name") : Path.Combine(Folder, name + ".setup");

    void SaveSetup(string name)
    {
        var lines = Snapshot().Select(Codes.Named).ToList();
        Directory.CreateDirectory(Folder);
        File.WriteAllLines(SetupFile(name), lines);
        Console.WriteLine($"all the settings are kept as {name} ( on the computer ): sg load={name} sets them again");
    }

    void LoadSetup(string name)
    {
        var path = SetupFile(name);
        if (!File.Exists(path))
        {
            var kept = Directory.Exists(Folder) ? string.Join(' ', Directory.GetFiles(Folder, "*.setup").Select(Path.GetFileNameWithoutExtension)) : "";
            throw new ScopeException($"no settings kept as {name}", kept.Length > 0 ? "there are: " + kept : "sg save=name keeps them");
        }
        var wanted = File.ReadAllLines(path);
        var before = Snapshot().Select(Codes.Named).ToList();
        var left = Undo.Restore(this, wanted);
        var changed = Snapshot().Select(Codes.Named).Except(before).Select(Codes.Line).ToList();
        Console.WriteLine(changed.Count == 0 ? $"the settings are as kept in {name} already" : $"set from {name}: {string.Join("; ", changed)}");
        if (left.Count > 0)
            Console.WriteLine("not taken: " + string.Join("; ", left.Select(Codes.Line)));
    }

    // ------------------------------------------------------------------------------------------- the level asked for

    // volts at the input; kept with the code and the scale it was sent in, so that a later command knows it still holds:
    // a level moved by another since is not overridden
    static string LevelFile => Path.Combine(Folder, "vds3102-level");

    void Want((int Channel, double Volts)? level)
    {
        wantedLevel = level;
        try
        {
            if (level is not { } w)
            {
                File.Delete(LevelFile);
                return;
            }
            var code = (int)Math.Clamp(Math.Round(w.Volts / Unit(w.Channel)) + sides[w.Channel].Zero, -LevelLimit, LevelLimit);
            Directory.CreateDirectory(Folder);
            File.WriteAllText(LevelFile, string.Join(' ', w.Channel, w.Volts.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                code, sides[w.Channel].Range, sides[w.Channel].Zero));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the level is then only known to this command
        }
    }

    /// <summary>The level asked for earlier, when what stood before the change ( was ) is still what it gave.</summary>
    double? Wanted(int channel, (int Channel, int Range, int Zero, double Level, double Upper, double Lower) was)
    {
        if (wantedLevel is { } held && held.Channel == channel)
            return held.Volts;
        if (!File.Exists(LevelFile))
            return null;
        var words = File.ReadAllText(LevelFile).Split(' ');
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        if (words.Length != 5 || !int.TryParse(words[0], out var of) || !double.TryParse(words[1], culture, out var volts) ||
            !int.TryParse(words[2], out var code) || !int.TryParse(words[3], out var range) || !int.TryParse(words[4], out var zero))
            return null;
        var stood = (int)Math.Round(was.Level / (Constants.UV_PER_DIV[was.Range] / 1e6 / Steps)) + was.Zero;
        return of == channel && range == was.Range && zero == was.Zero && code == stood ? volts : null;
    }

    // ------------------------------------------------------------------------------------------- what `last` was taken with

    /// <summary>The settings that make a capture what it is: inputs and time base. ask: of the instrument now, else as
    /// last told.</summary>
    internal override string? Stamp(bool ask)
    {
        if (ask)
            Refresh();
        lock (gate)
        {
            var inputs = string.Join(' ', sides.Select((s, i) => s.On ? $"ch{i + 1}:{s.Range},{s.Zero},{(int)s.Coupling},{s.Invert},{s.Limit},x{Probe(i)}" : $"ch{i + 1}:off"));
            return $"{inputs} tb:{timeBase},{position},{(int)acquire},{depth},{hires} fft:{(int)spectrum}";
        }
    }

    internal override bool Halted => !running;
    internal override double? SpanNow => Divisions * TimeDivSeconds;

    // ------------------------------------------------------------------------------------------- failures

    /// <summary>What to do when the instrument does not answer: what the gateway knows of its link to it.</summary>
    string NoAnswer()
    {
        var said = AdHocScope.Files.Gateway.Status(gateway);
        return said switch
        {
            null => "the gateway does not answer: start it ( adhocscope gw ), then repeat",
            { Lost: { } why, For: var seconds } => $"the gateway lost the instrument {seconds:0} s ago ( {why} ) and tries again: repeat in a few seconds",
            { For: var seconds } when seconds > 2 => $"the gateway has heard nothing from the instrument for {seconds:0} s: it is busy, restarting or unreachable",
            _ => Again,
        };
    }

    // why an edge or pulse trigger can not fire on a signal that spans low .. high volts; null: it can
    string? CannotFire(double low, double high)
    {
        if (External || alternate)
            return null;
        if (Qualified != null)
            return QualifiedCannotFire(low, high); // they wait for the event in every mode
        if (mode == Packs.BasicTriggerMode.Auto)
            return null;
        var (i, n) = (Edited, numbers[Edited]);
        if (n.Kind is not (D.TriggerKind.Edge or D.TriggerKind.Pulse))
            return null;
        double level = VoltsOfCode(i, n.Level), noise = hysteresis * Unit(i) * Probe(i);
        var rises = n.Kind == D.TriggerKind.Edge ? n.Slope == (Packs.Edge)0 : n.PulseWhen < D.TimeCondition.NegativeLonger;
        var seen = $"ch{i + 1} was {Units.Volts(low)}..{Units.Volts(high)}";
        // a line at rest, on the side the edge starts from, is what a normal or single trigger waits on ( a button not yet
        // pressed ): nothing is wrong with it
        var beyond = rises ? level - noise - high : low - level - noise;
        if (beyond > 0 && high - low <= Math.Max(noise, 0.25 * beyond))
            return null;
        if (noise >= high - low)
            return $"hyst {Units.Volts(noise)} is not smaller than the signal ( {seen} ): tg noise=auto, or hyst= smaller";
        if (rises ? high < level || low > level - noise : low > level || high < level + noise)
            return $"{seen}: it never goes {(rises ? $"from below {Units.Volts(level - noise)} ( level - hyst ) up to {Units.Volts(level)}" : $"from above {Units.Volts(level + noise)} ( level + hyst ) down to {Units.Volts(level)}")}: " +
                   "this trigger cannot fire; move level= or make hyst= smaller";
        return null;
    }

    // a runt or window trigger needs the signal to cross one of its thresholds; a dropout needs it to be on the stuck side
    // of its level for a while, and a signal that is there all the time is "stuck" for ever
    string? QualifiedCannotFire(double low, double high)
    {
        var (i, q) = (Edited, qualifying);
        var seen = $"ch{i + 1} was {Units.Volts(low)}..{Units.Volts(high)}";
        bool Crossed(int code) => VoltsOfCode(i, code) is var v && v > low && v < high;
        switch (Qualified)
        {
            case "runt":
                var from = q.Polarity == (Packs.Edge)0 ? q.RuntLower : q.RuntUpper;
                return Crossed(from) ? null : $"{seen}: it never crosses {Units.Volts(VoltsOfCode(i, from))}, where this runt starts: no event can come; move upper= lower=";
            case "window":
                return Crossed(q.WindowLower) || Crossed(q.WindowUpper) ? null : $"{seen}: it crosses neither threshold: no event can come; move upper= lower=";
            default:
                var level = VoltsOfCode(i, q.Level);
                if (q.High ? high < level : low > level)
                    return $"{seen}: it never goes {(q.High ? "above" : "below")} level {Units.Volts(level)}, so it is never stuck {(q.High ? "high" : "low")}: level= inside the signal";
                if (q.High ? low > level : high < level)
                    return $"{seen}: always {(q.High ? "above" : "below")} level {Units.Volts(level)}, so it counts as stuck all the time: level= inside the signal for silences only";
                if (SpanNow is { } span && q.Time * 1e-8 > span)
                    return $"the screen ( {Units.Si(span, "s")} ) is shorter than time=: a signal that stays dead is not seen, only one that comes back; tb span= longer than time=";
                return null;
        }
    }

    // of the capture kept as last; null: there is none, or it has not that input, or it is shorter than a screen ( a part
    // of the record memory, a zoom ): what it shows of the signal is not all of it
    (double Low, double High)? SignalSeen(int channel)
    {
        try
        {
            var c = Last ?? (Files().Contains("last") ? Load("last") : null);
            if (c?.Channels.Find(x => x.Name == $"ch{channel + 1}") is not { } input || input.Volts.Length == 0 ||
                SpanNow is { } span && c.Seconds < 0.9 * span)
                return null;
            var (low, high) = Measure.Range(input.Volts);
            return (low, high);
        }
        catch (Exception e) when (e is IOException or ScopeException)
        {
            return null;
        }
    }

    protected override ScopeException NoTrigger(double wait)
    {
        var waited = $"in {Units.Fixed(wait, 0)}s";
        if (Qualified is { } qualified)
            return new ScopeException($"no {qualified} event {waited} ( {QualifiedWords(qualified)} )", qualified == "dropout"
                ? "the signal kept moving: a shorter time=, the other stuck=, or another level=; tg mode=auto kind=edge looks at it"
                : "other thresholds ( sg shows them ), or tg kind=edge mode=auto to look at the signal") { KeepsSettings = true };
        if (External)
            return new ScopeException($"no trigger {waited} on the external input ( level code {numbers[Edited].Level} )",
                "tg mode=auto, fo ( one capture without it ), or another code=") { KeepsSettings = true };
        var seen = "";
        string? why = null;
        try
        {
            var c = Force();
            if (c.Channels.Find(x => x.Name == $"ch{Edited + 1}") is { } input)
            {
                var (low, high) = Measure.Range(input.Volts);
                seen = $"; ch{Edited + 1} is {Units.Volts(low)}..{Units.Volts(high)} now";
                why = CannotFire(low, high);
            }
        }
        catch (ScopeException)
        {
            // no capture without a trigger either: the message stands without the levels
        }
        var n = numbers[Edited];
        var trigger = n.Kind is D.TriggerKind.Edge or D.TriggerKind.Pulse
            ? $"level {Units.Volts(VoltsOfCode(Edited, n.Level))}, hyst {Units.Volts(hysteresis * Unit(Edited) * Probe(Edited))}" : $"kind={KindWords[(int)n.Kind]}";
        return new ScopeException($"no trigger {waited} ( {trigger} ){seen}",
            why ?? "the level is inside the signal: the event did not come in that time; wait= longer, or tg mode=auto") { KeepsSettings = true };
    }
}
