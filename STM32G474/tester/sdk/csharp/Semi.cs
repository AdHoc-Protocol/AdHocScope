// Diodes, bipolar and field-effect transistors, thyristors. The method of tester/client-web/core/semi.ts.
// Probes are 0..2 = TP1..TP3.

using TP = org.unirail.G474Tester.Console;

namespace G474;

/// <summary>Current flows from A to K when A is the positive one, and not the other way about.</summary>
public readonly record struct Junction(int A, int K);

public static class Semi
{
    static int Third(int a, int b) => 3 - a - b;

    static Item Value(string name, double x, string unit, string rest = "", int digits = 3) => new(name, x, unit, Quantity.Of(x, unit, digits) + rest);

    /// <summary>Forward voltage at three currents, leakage and capacitance when reversed.</summary>
    public static Found Diode(this Meter m, int a, int k, int? number = null)
    {
        var got = m.States(
            new Step(Drive.Of((a, Drive.H100), (k, Drive.L100)), Averages: 256, Sample: TP.SampleTime.C47),
            new Step(Drive.Of((a, Drive.H680), (k, Drive.L680)), Averages: 256, Sample: TP.SampleTime.C47),
            new Step(Drive.Of((a, Drive.H470K), (k, Drive.L680)), 20000, 256),
            new Step(Drive.Of((k, Drive.H470K), (a, Drive.L680)), 30000, 1024));
        ProbeState ten = got[0], two = got[1], small = got[2], back = got[3];
        Item Forward(string name, ProbeState s) => Value(name, s.V[a] - s.V[k], "V", " at " + Quantity.Of((s.I[a] - s.I[k]) / 2, "A"));
        var vf = two.V[a] - two.V[k];
        var reverse = Math.Max(0, back.I[k]);
        List<Item> items =
        [
            Forward("Forward voltage", ten), Forward("", two), Forward("", small),
            reverse < 5e-9 ? new Item("Reverse current", reverse, "A", "< 5 nA") : Value("Reverse current", reverse, "A"),
        ];
        var c = JunctionCapacitance(m, k, a);
        if (c > 2e-12)
            items.Add(Value("Junction capacitance", c, "F", digits: 2));
        var title = number != null ? $"Diode {number}" : vf > 1.45 ? "Diode: LED" : vf < 0.45 ? "Diode: Schottky or germanium diode" : "Diode: Silicon diode";
        return new Found("diode", title, [new(a, "anode"), new(k, "cathode")], items, []);
    }

    // capacitance of the reversed junction: the node of the cathode k charged through 470 kohm
    static double JunctionCapacitance(Meter m, int k, int a)
    {
        var period = 340;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            const int points = 256, pre = 4;
            var w = m.Record(new RecordSpec(Drive.Of((k, Drive.L470K), (a, Drive.L680)), Drive.Of((k, Drive.H470K), (a, Drive.L680)))
            {
                Sample = TP.SampleTime.C6, Buffered = true, PeriodTicks = period, Points = points, Pre = pre, SettleUs = 3000, Repeats = 32,
            });
            var v = w.V[k];
            double start = Meter.Mean(v, 0, pre), goal = m.Vdda;
            if (Meter.Mean(v, points - 8, points) - start < 0.75 * (goal - start))
            {
                period *= 8;
                continue;
            }
            // the follower is true away from the rails: the charge between a fifth and two thirds of the way
            var from = pre;
            while (from < points - 1 && v[from] < start + 0.15 * goal)
                from++;
            var to = from;
            while (to < points - 1 && v[to] < 0.66 * goal)
                to++;
            if (to - from < 2)
                return 0;
            double q = 0;
            for (var j = from + 1; j <= to; j++)
                q += (w.I[k][j] + w.I[k][j - 1]) / 2 * (w.T[j] - w.T[j - 1]);
            return Math.Max(0, q / (v[to] - v[from]) - m.C0(k, a));
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------- bipolar

    public sealed record Gain(int C, int A, int B, bool Npn, double Hfe);

    /// <summary>Every way of base, upper and lower terminal is tried; the largest gain is the right one.</summary>
    public static Gain[] BipolarGains(this Meter m)
    {
        var ways = new List<Gain>();
        for (var c = 0; c < 3; c++)
        {
            var rest = new[] { 0, 1, 2 }.Where(p => p != c).ToArray();
            foreach (var (a, b) in new[] { (rest[0], rest[1]), (rest[1], rest[0]) })
                foreach (var npn in new[] { true, false })
                    ways.Add(new Gain(c, a, b, npn, 0));
        }
        var steps = new List<Step>();
        foreach (var w in ways)
        {
            var upper = w.Npn ? Drive.H680 : Drive.H100;
            var lower = w.Npn ? Drive.L100 : Drive.L680;
            foreach (var bias in new[] { Drive.Z, w.Npn ? Drive.H470K : Drive.L470K })
                steps.Add(new Step(Drive.Of((w.A, upper), (w.B, lower), (w.C, bias)), 5000));
        }
        var got = m.States([.. steps]);
        return [.. ways.Select((w, n) =>
        {
            ProbeState off = got[2 * n], on = got[2 * n + 1];
            var collector = w.Npn ? w.A : w.B; // the upper terminal of an NPN, the lower one of a PNP
            var ic = Math.Abs(on.I[collector]) - Math.Abs(off.I[collector]);
            var ib = Math.Abs(on.I[w.C]);
            return w with { Hfe = ib > 3e-7 ? ic / ib : 0 };
        })];
    }

    public static Found Bipolar(this Meter m, Gain g)
    {
        int b0 = g.C, collector = g.Npn ? g.A : g.B, emitter = g.Npn ? g.B : g.A;
        var npn = g.Npn;
        Drive[] Common(Drive bias) => npn ? Drive.Of((collector, Drive.H100), (emitter, Drive.L100), (b0, bias))
            : Drive.Of((emitter, Drive.H100), (collector, Drive.L100), (b0, bias));
        var got = m.States(
            new Step(Common(Drive.Z), 10000, 1024),
            new Step(Common(npn ? Drive.H470K : Drive.L470K), 10000, 256),
            // the leakage through 470 kohm: nanoamperes show
            new Step(npn ? Drive.Of((collector, Drive.H470K), (emitter, Drive.L100)) : Drive.Of((emitter, Drive.H100), (collector, Drive.L470K)), 100000, 1024));
        ProbeState off = got[0], on = got[1], dark = got[2];
        var share = Math.Abs(dark.V[collector] - dark.V[emitter]) / m.Vdda;
        var leak = share > 0.2 ? Math.Abs(dark.I[collector]) : Math.Abs(off.I[collector]);
        double ib = Math.Abs(on.I[b0]), ic = Math.Abs(on.I[collector]);
        var how = "common emitter";
        var hfe = (ic - Math.Abs(off.I[collector])) / ib;
        var vbe = Math.Abs(on.V[b0] - on.V[emitter]);
        if (Math.Abs(on.V[collector] - on.V[emitter]) < 0.25)
        {
            // saturated: the gain is above what the base current gives, the emitter follower limits itself
            var s = m.State(npn ? Drive.Of((collector, Drive.H100), (emitter, Drive.L680), (b0, Drive.H470K))
                : Drive.Of((emitter, Drive.H680), (collector, Drive.L100), (b0, Drive.L470K)), 10000, 256);
            ib = Math.Abs(s.I[b0]);
            ic = Math.Abs(s.I[emitter]) - ib;
            hfe = ic / ib;
            how = "follower";
        }
        List<Item> items =
        [
            new("hFE (gain)", hfe, "", $"{Quantity.Of(hfe, "")} at Ic = {Quantity.Of(ic, "A")} ({how})"),
            Value("Vbe", vbe, "V", " at Ib = " + Quantity.Of(ib, "A")),
            leak < 1e-7 ? new Item("Collector leakage", leak, "A", "< 0.1 uA") : Value("Collector leakage", leak, "A"),
        ];
        return new Found("bjt", (npn ? "NPN" : "PNP") + " transistor", [new(b0, "base"), new(collector, "collector"), new(emitter, "emitter")], items,
            vbe > 1.0 ? ["High Vbe: a Darlington or a resistor in the base."] : []);
    }

    // ------------------------------------------------------------------------------------------- MOSFET

    /// <summary>The body diode j tells the source and the drain once the type is known; the third probe is the gate.</summary>
    public static Found? Mosfet(this Meter m, Junction j)
    {
        var g = Third(j.A, j.K);
        foreach (var n in new[] { true, false })
        {
            // N channel: the body diode goes from the source to the drain; P channel: from the drain to the source
            int s = n ? j.A : j.K, d = n ? j.K : j.A;
            Drive[] Set(Drive gate) => n ? Drive.Of((d, Drive.H680), (s, Drive.L100), (g, gate)) : Drive.Of((s, Drive.H100), (d, Drive.L680), (g, gate));
            var got = m.States(
                new Step(Set(n ? Drive.L680 : Drive.H680), 5000),
                new Step(Set(n ? Drive.H680 : Drive.L680), 5000),
                new Step(Set(n ? Drive.H470K : Drive.L470K), 50000));
            double off = Math.Abs(got[0].I[d]), on = Math.Abs(got[1].I[d]);
            if (on - off < 2e-4 || off > 1e-4)
                continue;
            if (Math.Abs(got[2].I[g]) > 1e-6)
                continue; // a gate takes no current
            return MosfetValues(m, n, g, d, s);
        }
        return null;
    }

    static Found MosfetValues(Meter m, bool n, int g, int d, int s)
    {
        var items = new List<Item>();
        Drive[] Set(int code) => n ? Drive.Of((d, Drive.H680), (s, Drive.L100), (g, Drive.Analog(code))) : Drive.Of((s, Drive.H100), (d, Drive.L680), (g, Drive.Analog(code)));
        // the threshold as the data sheets define it: the gate to source voltage at 250 uA
        const double at = 250e-6;
        (int Code, double Vgs, double Id)[] Sweep(int lo, int hi)
        {
            var codes = Enumerable.Range(0, 16).Select(k => (int)Math.Round(lo + (hi - lo) * k / 15.0)).ToArray();
            var got = m.States([.. codes.Select(code => new Step(Set(code), 3000, 16))]);
            return [.. got.Select((x, k) => (codes[k], Math.Abs(x.V[g] - x.V[s]), Math.Abs(x.I[d])))];
        }
        var (from, to) = n ? (0, 4095) : (4095, 0);
        for (var round = 0; round < 2; round++)
        {
            var points = Sweep(from, to);
            var k = Array.FindIndex(points, p => p.Id > at);
            if (k <= 0)
            {
                if (round == 0)
                    items.Add(k == 0 ? new Item("Threshold Vgs", 0, "V", "open already at zero voltage") : new Item("Threshold Vgs", points[15].Vgs, "V", "> " + Quantity.Of(points[15].Vgs, "V")));
                break;
            }
            var (a, b) = (points[k - 1], points[k]);
            (from, to) = (a.Code, b.Code);
            if (round == 1)
                items.Add(Value("Threshold Vgs (at 250 uA)", a.Vgs + (b.Vgs - a.Vgs) * (at - a.Id) / (b.Id - a.Id), "V"));
        }
        // on resistance: the channel conducts both ways; the body diode is read in the same command, the gate off
        var on = m.States(
            new Step(n ? Drive.Of((d, Drive.H680), (s, Drive.L100), (g, Drive.H680)) : Drive.Of((s, Drive.H100), (d, Drive.L680), (g, Drive.L680)), 5000, 4096, TP.SampleTime.C47),
            new Step(n ? Drive.Of((s, Drive.H680), (d, Drive.L100), (g, Drive.H680)) : Drive.Of((d, Drive.H100), (s, Drive.L680), (g, Drive.L680)), 5000, 4096, TP.SampleTime.C47),
            new Step(n ? Drive.Of((s, Drive.H680), (d, Drive.L680), (g, Drive.L680)) : Drive.Of((d, Drive.H680), (s, Drive.L680), (g, Drive.H680)), Sample: TP.SampleTime.C47));
        ProbeState one = on[0], two = on[1], body = on[2];
        var u = one.V[d] - one.V[s] - (two.V[d] - two.V[s]);
        var i = (one.I[d] - one.I[s] - (two.I[d] - two.I[s])) / 2;
        var rds = i != 0 ? u / i : double.PositiveInfinity;
        var vgs = " at |Vgs| = " + Quantity.Of(Math.Abs(one.V[g] - one.V[s]), "V", 2);
        items.Add(rds < 0.5 ? new Item("On resistance", rds, "ohm", "< 0.5 ohm" + vgs) : Value("On resistance", rds, "ohm", vgs, 2));
        var cg = GateCapacitance(m, n, g, d, s);
        if (cg > 1e-12)
            items.Add(Value("Gate capacitance", cg, "F", digits: 2));
        items.Add(Value("Body diode", Math.Abs(body.V[d] - body.V[s]), "V"));
        return new Found("mosfet", $"MOSFET, {(n ? "N" : "P")} channel", [new(g, "gate"), new(d, "drain"), new(s, "source")], items,
            rds > 20 ? ["3.3 V is too little to open this transistor fully."] : []);
    }

    static double GateCapacitance(Meter m, bool n, int g, int d, int s)
    {
        var period = 680;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            const int points = 256, pre = 4;
            var hold = n ? Drive.L100 : Drive.H100;
            var w = m.Record(new RecordSpec(Drive.Of((d, hold), (s, hold), (g, n ? Drive.L470K : Drive.H470K)), Drive.Of((d, hold), (s, hold), (g, n ? Drive.H470K : Drive.L470K)))
            {
                Sample = TP.SampleTime.C12, Buffered = true, PeriodTicks = period, Points = points, Pre = pre, SettleUs = period * 3, Repeats = 4,
            });
            // a P channel is charged towards ground: turned over, both kinds are read the same way
            double sign = n ? 1 : -1, level = n ? 0 : m.Vdda;
            var v = new double[points];
            var i = new double[points];
            for (var j = 0; j < points; j++)
            {
                v[j] = level + sign * w.V[g][j];
                i[j] = sign * w.I[g][j];
            }
            if (Meter.Mean(v, points - 8, points) < 0.75 * m.Vdda)
            {
                period *= 8;
                continue;
            }
            var from = pre;
            while (from < points - 1 && v[from] < 0.1 * m.Vdda)
                from++;
            var to = from;
            while (to < points - 1 && v[to] < 0.75 * m.Vdda)
                to++;
            if (to - from < 2)
                return 0;
            double q = 0;
            for (var j = from + 1; j <= to; j++)
                q += (i[j] + i[j - 1]) / 2 * (w.T[j] - w.T[j - 1]);
            return Math.Max(0, q / (v[to] - v[from]) - m.C0(g, s));
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------------- JFET

    /// <summary>g has a junction to each of x and y, which conduct between themselves by themselves. null: the gate does
    /// not act on the path, these are diodes and a resistance.</summary>
    public static Found? Jfet(this Meter m, int g, int x, int y, bool n)
    {
        // the source is raised above the gate by the drop on its own resistor: the gate is biased against the channel
        Drive[] Set(Drive source) => n ? Drive.Of((x, Drive.H100), (y, source), (g, Drive.L100)) : Drive.Of((x, Drive.L100), (y, source), (g, Drive.H100));
        var got = m.States(
            new Step(Set(n ? Drive.L680 : Drive.H680), 10000, 256),
            new Step(n ? Drive.Of((x, Drive.H100), (y, Drive.L680)) : Drive.Of((x, Drive.L100), (y, Drive.H680)), 10000, 256),
            new Step(Set(n ? Drive.L470K : Drive.H470K), 100000, 256));
        ProbeState one = got[0], free = got[1], pinch = got[2];
        double vgs1 = Math.Abs(one.V[y] - one.V[g]), i1 = Math.Abs(one.I[x]);
        double off = Math.Abs(pinch.V[y] - pinch.V[g]), i2 = Math.Abs(pinch.I[y]);
        double Ohm(ProbeState s) => Math.Abs(s.V[x] - s.V[y]) / Math.Max(1e-9, Math.Abs(s.I[x]));
        if (Ohm(one) < 1.08 * Ohm(free))
            return null;
        var items = new List<Item>();
        if (off < m.Vdda - 0.3)
        {
            items.Add(Value("Cut-off voltage", off, "V", $" (at {Quantity.Of(i2, "A")})"));
            var share = 1 - vgs1 / off;
            if (share > 0.05)
                items.Add(new Item("Initial drain current", i1 / (share * share), "A", "about " + Quantity.Of(i1 / (share * share), "A", 2)));
        }
        else
            items.Add(new Item("Cut-off voltage", off, "V", "more than the tester has (3.3 V)"));
        items.Add(Value("Drain current", i1, "A", " at |Vgs| = " + Quantity.Of(vgs1, "V")));
        return new Found("jfet", $"JFET, {(n ? "N" : "P")} channel", [new(g, "gate"), new(x, "drain/source"), new(y, "source/drain")], items,
            ["Drain and source are interchangeable: the tester cannot tell them."]);
    }

    // ------------------------------------------------------------------------------------------- thyristor

    /// <summary>A junction j from the gate to the cathode and a third probe: does the path anode - cathode latch?</summary>
    public static Found? Thyristor(this Meter m, Junction j)
    {
        int g = j.A, k = j.K, a = Third(g, k);
        (bool Latches, ProbeState Fired, ProbeState Held) Latch(int plus, int minus, Drive gate)
        {
            var got = m.States(
                new Step(Drive.Of((plus, Drive.H100), (minus, Drive.L100))),
                new Step(Drive.Of((plus, Drive.H100), (minus, Drive.L100), (g, gate))),
                new Step(Drive.Of((plus, Drive.H100), (minus, Drive.L100))),
                new Step(Drive.Of((minus, Drive.L100))),
                new Step(Drive.Of((plus, Drive.H100), (minus, Drive.L100))));
            var on = got.Select(s => Math.Abs(s.I[minus]) > 1.5e-3).ToArray();
            return (!on[0] && on[1] && on[2] && !on[4], got[1], got[2]);
        }
        var forth = Latch(a, k, Drive.H680);
        if (!forth.Latches)
            return null;
        var triac = Latch(k, a, Drive.L680).Latches;
        var (fired, held) = (forth.Fired, forth.Held);
        List<Item> items =
        [
            Value("On-state voltage", held.V[a] - held.V[k], "V", " at " + Quantity.Of(Math.Abs(held.I[k]), "A")),
            Value("Control voltage", fired.V[g] - fired.V[k], "V", " at " + Quantity.Of(Math.Abs(fired.I[g]), "A")),
        ];
        List<Pin> pins = triac ? [new(g, "control"), new(k, "T1"), new(a, "T2")] : [new(g, "control"), new(a, "anode"), new(k, "cathode")];
        return new Found(triac ? "triac" : "thyristor", triac ? "Triac" : "Thyristor", pins, items,
            ["Large devices need more holding current than the tester gives: they look like a diode."]);
    }
}
