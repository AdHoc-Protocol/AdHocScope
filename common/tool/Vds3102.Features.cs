// What the firmware of the VDS3102 does since the build of 31.12.2026 ( packs 56 - 63 ): parts of a record finer than a
// capture, a history of the captures, a mask test, a square wave on the sync connector. A firmware before that does not
// know these packs and ends the session on one, so none of them goes to it: Info.firmware names the build. The
// instrument tells the state of history, mask test and generator only to a viewer that has sent one of these packs, which
// an empty History does. The page does the same in viewer/core/drivers/vds3102-features.ts.

using System.Globalization;
using System.Text.RegularExpressions;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using L = org.unirail.AdHocScope.VDS3102Link;
using On = org.unirail.AdHocScope.VDS3102Link.Actor0.Start.OnReceiveD;

namespace AdHocScope;

public sealed partial class Vds3102
{
    const int MostParts = 4;                                    // VDS3102.MAX_ZOOM_SPANS
    const int MaskColumns = 500, ColumnsPerDivision = 25;       // VDS3102.MASK_COLUMNS
    const int PeriodMin = 20, PeriodMax = 10_000_000, HighMin = 5; // of the generator, us
    static readonly DateTime FeaturedSince = new(2026, 12, 31);

    D.Zoom?[]? zoomed;                                          // while parts are read
    D.HistoryEntry? entry;
    (bool On, uint Records) history;
    (bool On, bool StopOnFail, uint Tested, uint Failed) maskTest;
    (bool On, uint PeriodUs, uint HighUs) generator;

    static void RegisterFeatures()
    {
        On.VDS3102_Zoom.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (o.zoomed is { } parts && p.span < parts.Length && p._blocks is { Count: > 0 })
                parts[p.span] = p;
        });
        On.VDS3102_History.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (p.on_hasValue) o.history.On = p.on;
            if (p.records_hasValue) o.history.Records = p.records;
        });
        On.VDS3102_HistoryEntry.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.entry = p);
        On.VDS3102_MaskTest.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (p.on_hasValue) o.maskTest.On = p.on;
            if (p.stop_on_fail_hasValue) o.maskTest.StopOnFail = p.stop_on_fail;
            if (p.tested_hasValue) o.maskTest.Tested = p.tested;
            if (p.failed_hasValue) o.maskTest.Failed = p.failed;
        });
        On.VDS3102_Generator.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
        {
            if (p.on_hasValue) o.generator.On = p.on;
            if (p.period_us_hasValue) o.generator.PeriodUs = p.period_us;
            if (p.high_us_hasValue) o.generator.HighUs = p.high_us;
        });
    }

    /// <summary>Whether a firmware of this name, "adhoc version, Mmm dd yyyy", knows the packs.</summary>
    static bool HasFeatures(string? firmware) =>
        firmware != null && Regex.Match(firmware, @"^adhoc [\d.]+, ([A-Z][a-z]{2}) +(\d+) (\d{4})$") is { Success: true } m &&
        DateTime.TryParseExact($"{m.Groups[1].Value} {m.Groups[2].Value} {m.Groups[3].Value}", "MMM d yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var built) && built >= FeaturedSince;

    /// <summary>The settings anew, of a firmware that knows these packs.</summary>
    void Featured()
    {
        Refresh();
        if (!HasFeatures(Identity?.firmware))
            throw new ScopeException($"the firmware {Identity?.firmware} has no history, mask test, parts in detail or generator",
                "update it: fw <file>");
    }

    /// <summary>Has the instrument tell the history, the mask test and the generator.</summary>
    void TellState()
    {
        var before = (Count(D.History.__id_), Count(D.MaskTest.__id_), Count(D.Generator.__id_));
        Send(c => L.Actor0.Start.send(new D.History(), c));
        var answered = Wait(() => heard.GetValueOrDefault(D.History.__id_) > before.Item1 && heard.GetValueOrDefault(D.MaskTest.__id_) > before.Item2 &&
                                  heard.GetValueOrDefault(D.Generator.__id_) > before.Item3, featuresTold ? 4000 : 2000);
        Served(answered);
        if (!answered)
            throw new ScopeException($"the instrument did not answer about history, mask test and generator: this one does not serve them ( hy mk ge; firmware {Identity?.firmware} )",
                "the rest works as usual; the link: " + (AdHocScope.Files.Gateway.Status(gateway) is { Lost: null } ? "up" : NoAnswer()));
    }

    // ------------------------------------------------------------------------------------------- parts in detail

    /// <summary>Parts of the record finer than a capture, up to 4, each (start, length) in seconds from the trigger; a
    /// part that the record does not reach is not in what is returned. Of a running instrument, of the records it takes
    /// now.</summary>
    public List<Capture> ReadZoom(params (double Start, double Length)[] parts)
    {
        if (parts.Length is < 1 or > MostParts)
            throw new ScopeException($"1 to {MostParts} parts", "zm 0:10us -5us:2us");
        Featured();
        var pack = new D.ZoomSpans();
        var list = pack.spans_new(parts.Length)!;
        for (var i = 0; i < parts.Length; i++)
            list[i] = new D.ZoomSpan { start = (long)Math.Round(parts[i].Start * 1e12), length = (ulong)Math.Max(1, Math.Round(parts[i].Length * 1e12)) };
        lock (gate)
            zoomed = new D.Zoom?[parts.Length];
        try
        {
            Frames(); // the parts come with the captures
            Send(c => L.Actor0.Start.send(pack, c));
            // a part comes with a record: at a slow time base that takes the time of a screen
            Wait(() => zoomed.All(z => z != null) || silent != null, 3000 + 1200 * Divisions * TimeDivSeconds);
            Silent();
            D.Zoom?[] got;
            lock (gate)
                got = zoomed;
            var captures = new List<Capture>();
            foreach (var z in got)
                if (z != null)
                {
                    var shot = new Packs.Capture { record = z.record, triggered = true };
                    Lists.Of(shot.blocks_new, [.. z._blocks!]);
                    captures.Add(Keep(ToCapture(shot, !running)));
                }
            return captures.Count > 0 ? captures : throw new ScopeException("the instrument sent no part of the record ( zm )",
                "the parts must lie inside the record ( me tells its length ); an instrument that does not serve zm answers the same");
        }
        finally
        {
            lock (gate)
                zoomed = null;
            var none = new D.ZoomSpans();
            none.spans_new(0);
            Send(c => L.Actor0.Start.send(none, c));
        }
    }

    // ------------------------------------------------------------------------------------------- the history

    /// <summary>Whether the instrument keeps its captures and how many it has.</summary>
    public (bool On, uint Records) History
    {
        get
        {
            Featured();
            TellState();
            return history;
        }
    }

    /// <summary>Keeps the captures from now on, or forgets them.</summary>
    public void SetHistory(bool on)
    {
        Featured();
        Commit(c => L.Actor0.Start.send(new D.History { on = on }, c));
        TellState();
    }

    /// <summary>The capture `back` records before the newest kept, 0: the newest, and how many milliseconds older than
    /// that one it is. The acquisition is left stopped: the instrument keeps no more meanwhile.</summary>
    public (Capture Capture, uint AgeMs) ReadPast(uint back)
    {
        Featured();
        TellState();
        // refused before anything is touched: reading stops the acquisition
        if (history.Records == 0)
            throw new ScopeException(history.On ? "the history holds no capture yet" : "the history is off: nothing is kept", "hy on, then hy back=n");
        if (back >= history.Records)
            throw new ScopeException($"no capture {back} back: {history.Records} kept", $"hy back=0 .. {history.Records - 1}");
        var was = running;
        if (running)
            Acquiring(false);
        try
        {
            return ReadKept(back);
        }
        catch when (was)
        {
            Acquiring(true); // a read that fails leaves the instrument as it was
            throw;
        }
    }

    (Capture Capture, uint AgeMs) ReadKept(uint back)
    {
        Frames();
        Thread.Sleep(700); // the frames it stopped in must have left
        lock (gate)
            entry = null;
        Forget();
        Do(D.ReadHistory.__id_, c => L.Actor0.Start.send(new D.ReadHistory(back), c), 10_000);
        D.HistoryEntry? told;
        Packs.Capture? shot;
        lock (gate)
        {
            told = entry;
            shot = shots.FirstOrDefault(s => told != null && s.record == told.record);
        }
        return told != null && shot != null ? (Keep(ToCapture(shot, true)), told.age_ms) :
            throw new ScopeException("a part of the record was lost", "repeat: hy");
    }

    // ------------------------------------------------------------------------------------------- the mask test

    /// <summary>The mask test: on, whether it stops on a failure, the records tested and failed.</summary>
    public (bool On, bool StopOnFail, uint Tested, uint Failed) MaskState
    {
        get
        {
            Featured();
            TellState();
            return maskTest;
        }
    }

    public void SetMaskTest(bool? on = null, bool? stopOnFail = null)
    {
        Featured();
        var p = new D.MaskTest();
        if (on is { } test)
            p.on = test;
        if (stopOnFail is { } stop)
            p.stop_on_fail = stop;
        Commit(c => L.Actor0.Start.send(p, c));
        TellState();
    }

    /// <summary>Makes the limits of the mask around the present capture of the inputs asked for, that far above and below
    /// and left and right of it, in divisions of the screen.</summary>
    public void MakeMask(bool ch1, bool ch2, double vertical = 0.2, double horizontal = 0.1)
    {
        Featured();
        var pack = Aligned();
        var made = 0;
        var sends = new List<Func<L.Connection, bool>>();
        for (var i = 0; i < 2; i++)
        {
            if (!(i == 0 ? ch1 : ch2) || CodesOf(pack, i) is not { Count: > 0 } codes)
                continue;
            // without a trigger the records do not line up: limits around a moving signal would fail all but one
            if (!pack.triggered && codes.Max() - codes.Min() > 4 * vertical * Steps)
                throw new ScopeException($"ch{i + 1} is not triggered: its records do not line up, limits would fail them",
                                         "set the trigger first: tg level=mid, then mk make");
            var (low, high) = MaskOf(codes, vertical * Steps, (int)Math.Round(horizontal * ColumnsPerDivision));
            var mask = new D.Mask { channel = (Packs.TwoChannels)i };
            mask.low_new(MaskColumns);
            mask.high_new(MaskColumns);
            for (var k = 0; k < MaskColumns; k++)
                (mask._low![k], mask._high![k]) = ((byte)low[k], (byte)high[k]);
            sends.Add(c => L.Actor0.Start.send(mask, c));
            made++;
        }
        if (made == 0)
            throw new ScopeException("the capture has none of these inputs", "switch it on: ch ch1 on");
        Commit([.. sends]);
    }

    /// <summary>The frame a mask is made from: one the instrument takes by itself, aligned as the records the test will
    /// compare with it. Never a forced one: ForceTrigger cuts a record wherever the signal is at that instant, the
    /// instrument still calls it triggered ( its trigger line stays high for half a second after an event ), and limits
    /// made around it fail every later record ( seen on the instrument: 2 of 30 makes ).</summary>
    Packs.Capture Aligned()
    {
        Refresh();
        var held = !running;
        Forget();
        Frames(); // a stopped instrument sends the capture it holds
        return Next(3) ?? throw new ScopeException(held ? "the acquisition is stopped and holds no capture" : "no capture: the trigger does not come",
                                                   held ? "start it: r" : "tg level=mid, or tg mode=auto");
    }

    /// <summary>No limits: nothing is tested.</summary>
    public void ClearMask()
    {
        Featured();
        SetMaskTest(false); // the instrument keeps a test without limits "on": it tests nothing and says it does
        Commit([.. new[] { 0, 1 }.Select(i =>
        {
            var mask = new D.Mask { channel = (Packs.TwoChannels)i };
            return (Func<L.Connection, bool>)(c => L.Actor0.Start.send(mask, c));
        })]);
    }

    /// <summary>The codes of an input in a capture, as the screen shows them: of pairs both values.</summary>
    static List<double> CodesOf(Packs.Capture pack, int channel)
    {
        var codes = new List<double>();
        foreach (var block in pack._blocks ?? [])
        {
            if (block._slots is not [var slot, ..] || (slot.channel & 1) != channel || block._codes is not { } bytes)
                continue;
            var unit = 1.0 / Math.Max(1, (int)block.divisor);
            if (block.format == Packs.SampleFormat.S16)
                for (var i = 0; i + 1 < bytes.Count; i += 2)
                    codes.Add((short)(bytes[i] | bytes[i + 1] << 8) * unit);
            else
                foreach (var b in bytes)
                    codes.Add((sbyte)b * unit);
        }
        return codes;
    }

    /// <summary>In each column the lowest and the highest code around it, moved apart by a margin ( core/mask.ts of the
    /// page ).</summary>
    static (sbyte[] Low, sbyte[] High) MaskOf(List<double> codes, double vertical, int across)
    {
        double[] low = new double[MaskColumns], high = new double[MaskColumns];
        var n = codes.Count;
        for (var c = 0; c < MaskColumns; c++)
        {
            var from = Math.Min(n - 1, (int)((long)c * n / MaskColumns));
            var to = Math.Min(n, Math.Max((int)((long)(c + 1) * n / MaskColumns), from + 2));
            (low[c], high[c]) = (codes[from], codes[from]);
            for (var i = from + 1; i < to; i++)
                (low[c], high[c]) = (Math.Min(low[c], codes[i]), Math.Max(high[c], codes[i]));
        }
        sbyte[] lower = new sbyte[MaskColumns], upper = new sbyte[MaskColumns];
        for (var c = 0; c < MaskColumns; c++)
        {
            double lo = 127, hi = -128;
            for (var k = Math.Max(0, c - across); k <= Math.Min(MaskColumns - 1, c + across); k++)
                (lo, hi) = (Math.Min(lo, low[k]), Math.Max(hi, high[k]));
            (lower[c], upper[c]) = ((sbyte)Math.Max(-128, Math.Floor(lo - vertical)), (sbyte)Math.Min(127, Math.Ceiling(hi + vertical)));
        }
        return (lower, upper);
    }

    // ------------------------------------------------------------------------------------------- the generator

    /// <summary>The square wave on the sync connector: on, its frequency and duty cycle.</summary>
    public (bool On, double Hz, double Duty) SquareWave
    {
        get
        {
            Featured();
            TellState();
            var period = Math.Max(1u, generator.PeriodUs);
            return (generator.On, 1e6 / period, (generator.HighUs > 0 ? generator.HighUs : period / 2.0) / period);
        }
    }

    /// <summary>3.3 V square wave on the sync connector; the instrument makes the connector the pass / fail output for it
    /// and gives it back when the generator stops. A field left out stays.</summary>
    public void SetSquareWave(bool? on = null, double? hz = null, double? duty = null)
    {
        Featured();
        TellState();
        if (on == true && External)
            throw new ScopeException("the sync connector is the input of the external trigger", "tg src=ch1 frees it");
        var p = new D.Generator();
        if (on is { } run)
            p.on = run;
        if (hz != null || duty != null)
        {
            var was = generator.PeriodUs > 0 ? (generator.HighUs > 0 ? generator.HighUs : generator.PeriodUs / 2.0) / generator.PeriodUs : 0.5;
            var period = Math.Clamp(Math.Round(hz is { } f ? 1e6 / f : generator.PeriodUs > 0 ? generator.PeriodUs : 1000), PeriodMin, PeriodMax);
            var high = Math.Clamp(Math.Round(period * (duty ?? was)), HighMin, period - HighMin);
            (p.period_us, p.high_us) = ((uint)period, (uint)high);
        }
        Commit(c => L.Actor0.Start.send(p, c));
        TellState();
    }

    // ------------------------------------------------------------------------------------------- the words

    string HistoryWords => history.On ? $"history on, {history.Records} captures kept" : "history off";

    string MaskWords => $"mask test {(maskTest.On ? "on" : "off")}{(maskTest.StopOnFail && maskTest.On ? ", stops on a failure ( mk on stop=off )" : "")}: " +
                        $"{maskTest.Tested} records tested, {maskTest.Failed} failed" + (maskTest.On && !running && !(maskTest.StopOnFail && maskTest.Failed > 0) ? " ( the acquisition is stopped: no record is tested until r )" : "") +
                        (maskTest.StopOnFail && maskTest.Failed > 0 ? "; the acquisition stopped on the first failing record and holds it ( c shows it, r goes on )" : "");

    string SquareWords
    {
        get
        {
            var (on, hz, duty) = SquareWave;
            return $"generator {(on ? "on" : "off")}: square {Units.Si(hz, "Hz", 6)} duty={Units.Fixed(duty * 100, 1)}% 3.3 V on the sync connector";
        }
    }
}
