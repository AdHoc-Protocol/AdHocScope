// What is on the probes: a survey of every pair, then the tests the survey asks for
// ( tester/client-web/core/identify.ts ).

namespace G474;

public static class Identification
{
    enum Way { Open, Resistive, Junction }

    // way[from, to]: from the positive probe to the grounded one; volts: across the pair with 680 ohm at both ends
    sealed record Survey(Way[,] Ways, double[,] Ohm, double[,] Volts, bool[] Charging);

    static Survey Look(Meter m)
    {
        var way = new Way[3, 3];
        var ohm = new double[3, 3];
        var volts = new double[3, 3];
        var charging = new List<bool>();
        foreach (var (a, b) in Meter.Pairs)
        {
            m.Discharge();
            (int, int)[] directions = [(a, b), (b, a)];
            Step[] steps = [.. directions.SelectMany(p => new[]
            {
                new Step(Drive.Of((p.Item1, Drive.H680), (p.Item2, Drive.L680)), 1000, 32),
                new Step(Drive.Of((p.Item1, Drive.H680), (p.Item2, Drive.L680)), 20000, 32),
                new Step(Drive.Of((p.Item1, Drive.H470K), (p.Item2, Drive.L680)), 5000),
                new Step(Drive.Of((p.Item1, Drive.H470K), (p.Item2, Drive.L680)), 40000),
            })];
            var got = m.States(steps);
            var moving = false;
            for (var d = 0; d < 2; d++)
            {
                var (x, y) = directions[d];
                ProbeState early = got[4 * d], settled = got[4 * d + 1], earlySmall = got[4 * d + 2], small = got[4 * d + 3];
                double U(ProbeState s) => s.V[x] - s.V[y];
                if (Math.Abs(U(settled) - U(early)) > 0.015 || Math.Abs(U(small) - U(earlySmall)) > 0.035)
                    moving = true;
                double i = settled.I[x], iSmall = small.I[x];
                volts[x, y] = U(settled);
                ohm[x, y] = double.PositiveInfinity;
                bool on = i > 15e-6, onSmall = m.Vdda - small.V[x] > 0.1;
                if (!on && !onSmall)
                    continue;
                var r = on ? U(settled) / i : double.PositiveInfinity;
                var rSmall = onSmall ? U(small) / iSmall : double.PositiveInfinity;
                ohm[x, y] = on && r < 50e3 ? r : rSmall;
                way[x, y] = on && U(settled) > 0.1 && U(small) > 0.08 && onSmall && rSmall > 4 * r ? Way.Junction : Way.Resistive;
            }
            charging.Add(moving);
        }
        m.Discharge();
        return new Survey(way, ohm, volts, [.. charging]);
    }

    static string Under50m(double r, out Item item, string name)
    {
        item = r < 0.05 ? new Item(name, r, "ohm", "< 50 mohm") : Quantity.Item(name, r, "ohm", 4);
        return item.Text;
    }

    static Found? Capacitor(Meter m, int a, int b, double leak)
    {
        var c = m.Capacitance(a, b, leak);
        if (c < 8e-12)
            return null;
        if (leak == 0 && c > 1e-6 && c < 600e-6)
        {
            // charged for ten time constants, what still flows goes through a resistance in parallel
            var settle = new Step(Drive.Of((a, Drive.H680), (b, Drive.L680)), (int)Math.Max(1000, c * 1500 * 10 * 1e6));
            var got = m.States(settle, settle);
            ProbeState first = got[0], later = got[1];
            double i = (later.I[a] - later.I[b]) / 2, u = later.V[a] - later.V[b];
            if (i > 10e-6 && Math.Abs(u - (first.V[a] - first.V[b])) < 0.005)
            {
                leak = u / i;
                c = m.Capacitance(a, b, leak);
            }
        }
        List<Item> items = [Quantity.Item("Capacitance", c, "F")];
        if (c > 0.5e-6)
        {
            Under50m(m.Esr(a, b), out var esr, "ESR");
            items.Add(esr);
        }
        if (double.IsFinite(leak) && leak > 0)
            items.Add(Quantity.Item("Leakage resistance", leak, "ohm", 2));
        if (c > 10e-6 && !(leak > 0 && double.IsFinite(leak)))
        {
            // charged, then left alone: how fast it loses the charge
            var got = m.States(
                new Step(Drive.Of((a, Drive.H100), (b, Drive.L100)), (int)Math.Min(10e6, Math.Max(100e3, c * 250 * 8e6))),
                new Step(Drive.Of((b, Drive.L100)), 50000, 256),
                new Step(Drive.Of((b, Drive.L100)), (int)5e6, 256));
            ProbeState first = got[1], later = got[2];
            var lost = first.V[a] - first.V[b] - (later.V[a] - later.V[b]);
            // half a millivolt over the five seconds is the least that shows
            var amps = c * Math.Max(lost, 5e-4) / 5;
            items.Add(new Item("Self-discharge", amps, "A", (lost < 5e-4 ? "< " : "") + Quantity.Of(amps, "A", 2)));
            m.Discharge();
        }
        return new Found("capacitor", "Capacitor", [new(a, "+"), new(b, "−")], items, c > 1e-6 ? [$"Plus was on TP{a + 1} while measuring."] : []);
    }

    static Found Resistor(Meter m, int a, int b, double rough)
    {
        var r = m.Resistance(a, b, rough);
        Under50m(r, out var item, "Resistance");
        List<Item> items = [item];
        var (kind, title) = ("resistor", r < 0.5 ? "Jumper" : "Resistor");
        if (r < 2000 && m.Inductance(a, b) is > 0 and var l)
        {
            (kind, title) = ("inductor", "Inductor");
            items = [Quantity.Item("Inductance", l, "H", 2), item with { Name = "Winding resistance" }];
        }
        return new Found(kind, title, [new(a, "lead"), new(b, "lead")], items, []);
    }

    /// <summary>Looks at the probes and names what is there. say: told what it is doing.</summary>
    public static Found[] Identify(this Meter m, Action<string>? say = null)
    {
        say?.Invoke("looking between the probes"); // the survey empties the probes before each pair
        var s = Look(m);
        bool Is(int x, int y, Way w) => s.Ways[x, y] == w;
        bool Both(int x, int y) => Is(x, y, Way.Resistive) && Is(y, x, Way.Resistive) && Math.Abs(s.Ohm[x, y] - s.Ohm[y, x]) < 0.2 * (s.Ohm[x, y] + s.Ohm[y, x]);

        var junctions = new List<Junction>();
        for (var n = 0; n < 3; n++)
        {
            var (a, b) = Meter.Pairs[n];
            if (s.Charging[n])
                continue;
            if (Is(a, b, Way.Junction))
                junctions.Add(new(a, b));
            if (Is(b, a, Way.Junction))
                junctions.Add(new(b, a));
        }
        bool Has(int a, int k) => junctions.Contains(new(a, k));

        var found = new List<Found>();
        if (junctions.Count > 0)
        {
            say?.Invoke("checking transistors");
            for (var g = 0; g < 3; g++)
            {
                var rest = new[] { 0, 1, 2 }.Where(p => p != g).ToArray();
                int x = rest[0], y = rest[1];
                if (!Both(x, y))
                    continue;
                var n = Has(g, x) && Has(g, y);
                if (!n && !(Has(x, g) && Has(y, g)))
                    continue;
                if (m.Jfet(g, x, y, n) is { } jfet)
                    return [jfet];
            }
            var best = m.BipolarGains().Where(g =>
            {
                int collector = g.Npn ? g.A : g.B, emitter = g.Npn ? g.B : g.A;
                return g.Npn ? Has(g.C, collector) && Has(g.C, emitter) : Has(collector, g.C) && Has(emitter, g.C);
            }).OrderByDescending(g => g.Hfe).FirstOrDefault();
            if (best is { Hfe: > 3 })
            {
                var bjt = m.Bipolar(best);
                int collector = best.Npn ? best.A : best.B, emitter = best.Npn ? best.B : best.A;
                if (best.Npn ? Has(emitter, collector) : Has(collector, emitter))
                    bjt.Notes.Add("There is a body diode collector - emitter.");
                return [bjt];
            }
            foreach (var j in junctions)
                if (m.Mosfet(j) is { } mosfet)
                    return [mosfet];
            foreach (var j in junctions)
                if (m.Thyristor(j) is { } thyristor)
                    return [thyristor];
            say?.Invoke("measuring diodes");
            // a junction in series with a resistance of another pair is not a junction of its own: the lower voltage is
            foreach (var (x, y) in Meter.Pairs)
            {
                if (!Both(x, y))
                    continue;
                var o = 3 - x - y;
                foreach (var (one, two) in new[] { (x, y), (y, x) })
                {
                    if (Has(o, one) && Has(o, two) && s.Volts[o, two] > s.Volts[o, one] + 0.05)
                        junctions.RemoveAll(j => j.A == o && j.K == two);
                    if (Has(one, o) && Has(two, o) && s.Volts[two, o] > s.Volts[one, o] + 0.05)
                        junctions.RemoveAll(j => j.A == two && j.K == o);
                }
            }
            foreach (var j in junctions)
            {
                var d = m.Diode(j.A, j.K, junctions.Count > 1 ? found.Count + 1 : null);
                if (Has(j.K, j.A))
                    d.Notes.Add("Conducts both ways: two back-to-back diodes or a zener below 3 V.");
                found.Add(d);
            }
            foreach (var (a, b) in Meter.Pairs)
                if (Both(a, b))
                    found.Add(Resistor(m, a, b, s.Ohm[a, b]));
            return [.. found];
        }

        for (var n = 0; n < 3; n++)
        {
            if (!s.Charging[n])
                continue;
            var (a, b) = Meter.Pairs[n];
            say?.Invoke($"measuring capacitor TP{a + 1} – TP{b + 1}");
            var leak = Both(a, b) && s.Ohm[a, b] > 1000 ? s.Ohm[a, b] : 0;
            if (Capacitor(m, a, b, leak) is { } c)
                found.Add(c);
        }
        if (found.Count > 0)
            return [.. found];

        var resistive = Meter.Pairs.Where(p => Both(p.A, p.B)).ToArray();
        if (resistive.Length == 1)
        {
            // the gate of a triac is a resistance to one of its terminals: does a path latch?
            var (x, y) = resistive[0];
            if (s.Ohm[x, y] < 1000)
                foreach (var j in new[] { new Junction(x, y), new Junction(y, x) })
                    if (m.Thyristor(j) is { } latched)
                        return [latched];
        }
        if (resistive.Length > 0)
        {
            say?.Invoke("measuring resistance");
            if (resistive.Length == 3)
            {
                double[] r = [.. Meter.Pairs.Select(p => m.Resistance(p.A, p.B, s.Ohm[p.A, p.B]))];
                var most = Array.IndexOf(r, r.Max());
                var (a, b) = Meter.Pairs[most];
                var mid = 3 - a - b;
                var sum = r.Sum() - r[most];
                var pot = Math.Abs(sum - r[most]) < 0.05 * r[most] + 2;
                return
                [
                    new Found(pot ? "potentiometer" : "resistors", pot ? "Variable resistor (potentiometer)" : "Three resistances",
                        pot ? [new(mid, "wiper"), new(a, "end"), new(b, "end")] : [],
                        [.. Meter.Pairs.Select((p, n) => Quantity.Item($"TP{p.A + 1} – TP{p.B + 1}", r[n], "ohm", 4))],
                        pot ? [] : ["Measured with the third lead free."]),
                ];
            }
            foreach (var (a, b) in resistive)
                found.Add(Resistor(m, a, b, s.Ohm[a, b]));
            return [.. found];
        }

        say?.Invoke("looking for a small capacitance");
        var small = Meter.Pairs.Select(p => (p.A, p.B, Farads: m.Capacitance(p.A, p.B))).ToArray();
        // a capacitor on one pair shows on the other two as well, in series with the stray capacitance of the third
        // probe: what is much less than the largest is that shadow
        var largest = small.Max(c => c.Farads);
        foreach (var (a, b, farads) in small)
        {
            if (farads < 8e-12 || farads < 0.7 * largest)
                continue;
            if (Capacitor(m, a, b, 0) is { } c)
                found.Add(c);
        }
        return found.Count > 0 ? [.. found] : [new Found("none", "Nothing found", [], [], [])];
    }
}
