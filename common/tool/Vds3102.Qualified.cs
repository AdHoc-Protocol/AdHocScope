// The triggers the instrument's software qualifies - runt, window, dropout - and high resolution. They are apart from
// the kinds of the Trigger pack ( those are the FPGA's ): each has a pack of its own, one is on at a time, on the one
// input of the trigger ( not two in turn, not the external one ), and waits as in normal mode. Choosing a kind of the
// FPGA switches it off. Thresholds and level are codes above the middle of the screen, as the level of the other kinds.

using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using L = org.unirail.AdHocScope.VDS3102Link;
using On = org.unirail.AdHocScope.VDS3102Link.Actor0.Start.OnReceiveD;

namespace AdHocScope;

public sealed partial class Vds3102
{
    static readonly string[] QualifiedKinds = ["runt", "window", "dropout"];
    static readonly string[] BandWords = ["leave", "enter"];   // WindowTrigger.enter
    static readonly string[] StuckWords = ["low", "high"];     // DropoutTrigger.stuck_high

    /// <summary>What the instrument told of the three: which is on, and the numbers of each.</summary>
    sealed class Qualifying
    {
        public bool Runt, Window, Dropout;
        public Packs.Edge Polarity;
        public bool Enter, High;
        public int RuntUpper = 20, RuntLower = -20, WindowUpper = 20, WindowLower = -20, Level;
        public long Time = 1;                   // 10 ns
    }

    Qualifying qualifying = new();
    bool hires;

    /// <summary>The qualified trigger that is on: "runt", "window", "dropout"; null: none.</summary>
    string? Qualified => qualifying.Runt ? "runt" : qualifying.Window ? "window" : qualifying.Dropout ? "dropout" : null;

    static void RegisterQualified()
    {
        On.VDS3102_RuntTrigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            var q = o.qualifying;
            if (p.on_hasValue) q.Runt = p.on;
            if (p.polarity_hasValue) q.Polarity = p.polarity;
            if (p.upper_hasValue) q.RuntUpper = p.upper;
            if (p.lower_hasValue) q.RuntLower = p.lower;
        });
        On.VDS3102_WindowTrigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            var q = o.qualifying;
            if (p.on_hasValue) q.Window = p.on;
            if (p.enter_hasValue) q.Enter = p.enter;
            if (p.upper_hasValue) q.WindowUpper = p.upper;
            if (p.lower_hasValue) q.WindowLower = p.lower;
        });
        On.VDS3102_DropoutTrigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            var q = o.qualifying;
            if (p.on_hasValue) q.Dropout = p.on;
            if (p.stuck_high_hasValue) q.High = p.stuck_high;
            if (p.time_hasValue) q.Time = p.time;
            if (p.level_hasValue) q.Level = p.level;
        });
        On.VDS3102_HighResolution.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (p.hasValue) o.hires = p.on;
        });
    }

    public void Change(D.RuntTrigger p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.WindowTrigger p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.DropoutTrigger p) => Commit(c => L.Actor0.Start.send(p, c));
    public void Change(D.HighResolution p) => Commit(c => L.Actor0.Start.send(p, c));

    /// <summary>Switches a qualified trigger on: the instrument switches the others off.</summary>
    void Choose(string kind)
    {
        if (kind == "runt")
            Change(new D.RuntTrigger { on = true });
        else if (kind == "window")
            Change(new D.WindowTrigger { on = true });
        else
            Change(new D.DropoutTrigger { on = true });
    }

    /// <summary>Switches off the one that is on; throws when the instrument keeps it: a command must not answer that it
    /// left a trigger that is still in effect.</summary>
    void Unqualify()
    {
        if (Qualified is not { } kind)
            return;
        if (kind == "runt")
            Change(new D.RuntTrigger { on = false });
        else if (kind == "window")
            Change(new D.WindowTrigger { on = false });
        else
            Change(new D.DropoutTrigger { on = false });
        if (Qualified is { } still)
            throw new ScopeException($"the trigger stays {still}: the instrument did not switch it off", "restart the gateway, or power the instrument off and on");
    }

    /// <summary>Level, upper and lower of the trigger in effect, codes: of a band the level is its middle.</summary>
    (int Level, int Upper, int Lower) TriggerCodes(Numbers n)
    {
        var q = qualifying;
        return Qualified switch
        {
            "runt" => ((q.RuntUpper + q.RuntLower) / 2, q.RuntUpper, q.RuntLower),
            "window" => ((q.WindowUpper + q.WindowLower) / 2, q.WindowUpper, q.WindowLower),
            "dropout" => (q.Level, q.Level, q.Level),
            _ => (n.Level, n.Upper, n.Lower),
        };
    }

    /// <summary>The level of the screen for the qualified trigger that is on: the thresholds keep their distance, their
    /// middle goes to it.</summary>
    void MoveQualified(int code)
    {
        if (Qualified == "dropout")
        {
            Change(new D.DropoutTrigger { level = (sbyte)code });
            return;
        }
        var (_, upper, lower) = TriggerCodes(numbers[Edited]);
        var span = Math.Clamp(upper - lower, 1, 2 * LevelLimit);
        var top = Math.Clamp(code + (span + 1) / 2, -LevelLimit + span, LevelLimit);
        Thresholds((sbyte)top, (sbyte)(top - span));
    }

    /// <summary>Both thresholds of the runt or the window trigger, whichever is on.</summary>
    void Thresholds(sbyte upper, sbyte lower)
    {
        if (Qualified == "runt")
            Change(new D.RuntTrigger { upper = upper, lower = lower });
        else
            Change(new D.WindowTrigger { upper = upper, lower = lower });
    }

    /// <summary>The numbers of one of the three in words.</summary>
    string QualifiedWords(string kind)
    {
        var (i, q) = (Edited, qualifying);
        return kind switch
        {
            "runt" => $"kind=runt polarity={Edges[(int)q.Polarity]} upper={LevelWords(i, q.RuntUpper)} lower={LevelWords(i, q.RuntLower)}",
            "window" => $"kind=window when={BandWords[q.Enter ? 1 : 0]} upper={LevelWords(i, q.WindowUpper)} lower={LevelWords(i, q.WindowLower)}",
            _ => $"kind=dropout stuck={StuckWords[q.High ? 1 : 0]} time={Duration(q.Time, 1e-8)} level={LevelWords(i, q.Level)}",
        };
    }

    /// <summary>The numbers of the three as commands that set them again, none of which switches one on.</summary>
    IEnumerable<string> QualifiedLines()
    {
        var q = qualifying;
        return
        [
            $"runt polarity={Edges[(int)q.Polarity]}",
            $"runt uppercode={q.RuntUpper} lowercode={q.RuntLower}",
            $"band when={BandWords[q.Enter ? 1 : 0]}",
            $"band uppercode={q.WindowUpper} lowercode={q.WindowLower}",
            $"dropout stuck={StuckWords[q.High ? 1 : 0]}",
            $"dropout time={Units.Si(q.Time * 1e-8, "s", 10)}",
            $"dropout code={q.Level}",
        ];
    }
}
