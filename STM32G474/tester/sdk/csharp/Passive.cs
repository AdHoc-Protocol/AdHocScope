// Resistance, capacitance with its series resistance, inductance between two probes ( 0..2 = TP1..TP3 ).
// The method of tester/client-web/core/passive.ts.

using TP = org.unirail.G474Tester.Console;

namespace G474;

public static class Passive
{
    const double TicksPerUs = Meter.TimerHz / 1e6, TicksPerSecond = Meter.TimerHz;

    // the two resistors of the tester that divide best with a resistance of this order
    static (Drive, Drive, Drive, Drive) Arms(double r) =>
        r < 600 ? (Drive.H100, Drive.L100, Drive.L100, Drive.H100) :
        r < 25e3 ? (Drive.H680, Drive.L680, Drive.L680, Drive.H680) :
        r < 600e3 ? (Drive.H470K, Drive.L680, Drive.L470K, Drive.H680) :
        (Drive.H470K, Drive.L470K, Drive.L470K, Drive.H470K);

    /// <summary>Ohms between two probes; infinity when nothing conducts. Both directions: offsets cancel.</summary>
    public static double Resistance(this Meter m, int a, int b, double? rough = null)
    {
        if (rough == null)
        {
            var s = m.State(Drive.Of((a, Drive.H680), (b, Drive.L680)), settleUs: 5000);
            var i0 = (s.I[a] - s.I[b]) / 2;
            rough = i0 > 3e-6 ? (s.V[a] - s.V[b]) / i0 : 1e6;
        }
        var (ha, lb, la, hb) = Arms(rough.Value);
        var settle = rough > 1e5 ? 30000 : 3000;
        var averages = rough < 50 ? 1024 : 256;
        var got = m.States(new Step(Drive.Of((a, ha), (b, lb)), settle, averages), new Step(Drive.Of((a, la), (b, hb)), settle, averages));
        ProbeState one = got[0], two = got[1];
        var u = one.V[a] - one.V[b] - (two.V[a] - two.V[b]);
        // the current of a branch of 470 kohm is measured far better than the millivolts on a small resistor
        var sides = ha.R470k != TP.Drive.Float && lb.R470k == TP.Drive.Float;
        var i = sides ? one.I[a] - two.I[a] : (one.I[a] - one.I[b] - (two.I[a] - two.I[b])) / 2;
        return i < 2e-8 ? double.PositiveInfinity : u / i - m.Lead(a) - m.Lead(b);
    }

    readonly record struct Charge(double Farads, double Fraction, int J63);

    // charge over the change of the voltage, both of the same record: the shape of the curve does not matter
    static Charge ChargeOf(Meter m, ProbeWave w, int a, int b, double leak)
    {
        int n = w.T.Length, first = w.Pre;
        var u = new double[n];
        for (var j = 0; j < n; j++)
            u[j] = w.V[a][j] - w.V[b][j];
        var start = Meter.Mean(u, 0, first);
        var rise = Meter.Mean(u, n - 8, n) - start;
        var j63 = n;
        for (var j = first; j < n; j++)
            if (u[j] - start > 0.63 * rise)
            {
                j63 = j - first;
                break;
            }
        var last = first;
        while (last < n - 1 && u[last] - start < 0.85 * rise)
            last++;
        // from the first point after the switch: the jump on the series resistance is left out
        var from = last - first >= 4 ? first : first - 1;
        double q = 0;
        double Current(int j) => j < first ? w.I[a][first] : w.I[a][j] - (leak > 0 ? u[j] / leak : 0);
        for (var j = from + 1; j <= last; j++)
        {
            var t0 = j - 1 < first ? 0 : w.T[j - 1];
            q += (Current(j) + Current(j - 1)) / 2 * (w.T[j] - t0);
        }
        var dv = u[last] - (from < first ? start : u[from]);
        return new Charge(dv > 0 ? q / dv : 0, rise / m.Vdda, j63);
    }

    /// <summary>Farads between two probes, a the positive one. The record is made longer or shorter until the charge
    /// fills it. leak: a resistance in parallel, 0 - none.</summary>
    public static double Capacitance(this Meter m, int a, int b, double leak = 0)
    {
        const int points = 512;
        var slow = false;
        var period = 340;
        var got = new Charge(0, 0, 0);
        Charge? filled = null; // the last record the charge filled
        var filledPeriod = 0;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            m.Discharge();
            var low = slow ? Drive.L470K : Drive.L680;
            var high = slow ? Drive.H470K : Drive.H680;
            var sample = slow ? TP.SampleTime.C12 : TP.SampleTime.C6;
            var w = m.Record(new RecordSpec(Drive.Of((a, low), (b, Drive.L680)), Drive.Of((a, high), (b, Drive.L680)))
            {
                Sample = sample, Buffered = slow, PeriodTicks = period, Points = points, Pre = 4,
                SettleUs = slow ? 3000 : 200, Repeats = (double)period * points < TicksPerSecond / 100 ? 16 : 1,
            });
            got = ChargeOf(m, w, a, b, leak);
            // a record made shorter that is not filled: the estimate was off, the longer one stands
            if (got.Fraction >= 0.5)
                (filled, filledPeriod) = (got, period);
            else if (filled != null)
            {
                (got, period) = (filled.Value, filledPeriod);
                break;
            }
            var longest = (int)Math.Floor(19 * TicksPerSecond / points / 4) * 4;
            if (got.Fraction < 0.5 && period < longest)
            {
                var f = Math.Max(0.001, got.Fraction);
                var times = f < 0.05 ? 20 : Math.Min(20, Math.Max(2, 2.5 / -Math.Log(1 - f)));
                period = Math.Min(longest, (int)Math.Ceiling(period * times / 4) * 4);
            }
            else if (got.J63 < 25)
            {
                var least = Meter.PeriodLeast[(int)sample];
                if (period > least)
                    period = Math.Max(least, (int)Math.Ceiling(period * (double)Math.Max(1, got.J63) / 100 / 4) * 4);
                else if (!slow)
                    (slow, period, filled) = (true, 340, null);
                else
                    break;
            }
            else
                break;
        }
        return got.Farads - (got.Farads < 1e-8 ? m.C0(a, b) : 0);
    }

    // the jump of the voltage over the jump of the current at the switch of point at
    static double Jump(ProbeWave w, int a, int b, int at, double instant)
    {
        var u = new double[at + 6];
        var i = new double[at + 6];
        for (var j = at - 6; j < at + 6; j++)
        {
            u[j] = w.V[a][j] - w.V[b][j];
            i[j] = (w.I[a][j] - w.I[b][j]) / 2;
        }
        // the lines through six points before and six after, both taken to the instant of the switch
        var du = Meter.LineAt(w.T, u, at, at + 6, instant) - Meter.LineAt(w.T, u, at - 6, at, instant);
        var di = Meter.LineAt(w.T, i, at, at + 6, instant) - Meter.LineAt(w.T, i, at - 6, at, instant);
        return Math.Abs(di) > 1e-3 ? du / di : 0;
    }

    /// <summary>Equivalent series resistance, ohms: a current that turns round, and the voltage jumps with it.</summary>
    public static double Esr(this Meter m, int a, int b)
    {
        m.Discharge();
        const int pre = 4, backAt = 20, period = 340;
        var w = m.Record(new RecordSpec(Drive.Of((a, Drive.L100), (b, Drive.L100)), Drive.Of((a, Drive.H100), (b, Drive.L100)), Drive.Of((a, Drive.L100), (b, Drive.H100)))
        {
            Sample = TP.SampleTime.C2, PeriodTicks = period, DelayTicks = period / 2, Pre = pre, BackAt = backAt, Points = 36, SettleUs = 200, Repeats = 500,
        });
        return Jump(w, a, b, backAt, (backAt - pre) * period / TicksPerSecond) - m.EsrZero(a, b) - m.Lead(a) - m.Lead(b);
    }

    /// <summary>Henries of the path between two probes: the flux over the current it ends with; 0 - no inductance to speak of.</summary>
    public static double Inductance(this Meter m, int a, int b)
    {
        // eight records, the instants of each shifted by an eighth of the period: their points together in the order of time
        const int points = 128, pre = 4, shifts = 8, n = (points - pre) * shifts;
        double[] t = new double[n], u = new double[n], i = new double[n];
        for (var period = 170; period <= 17000; period *= 10)
        {
            var short_ = false;
            for (var k = 0; k < shifts && !short_; k++)
            {
                var w = m.Record(new RecordSpec(Drive.Of((a, Drive.L100), (b, Drive.L100)), Drive.Of((a, Drive.H100), (b, Drive.L100)))
                {
                    Sample = TP.SampleTime.C2, PeriodTicks = period, DelayTicks = (int)Math.Round(period * (k + 0.5) / shifts), Pre = pre, Points = points,
                    SettleUs = (int)Math.Round(period * points / TicksPerUs), Repeats = 64,
                });
                double[] va = w.V[a], vb = w.V[b], ia = w.I[a], ib = w.I[b];
                // the later in its period a record was delayed, the earlier it reads: no sorting is needed
                for (int j = pre, at = shifts - 1 - k; j < points; j++, at += shifts)
                {
                    t[at] = w.T[j];
                    u[at] = va[j] - vb[j];
                    i[at] = (ia[j] - ib[j]) / 2;
                }
                // one record shows a current that is far from its end: the other seven are not taken
                short_ = k == 0 && Meter.Mean(ia, 78, 97) - Meter.Mean(ib, 78, 97) < 0.97 * (Meter.Mean(ia, points - 16, points) - Meter.Mean(ib, points - 16, points));
            }
            if (short_)
                continue;
            double iEnd = Meter.Mean(i, n - 128, n), uEnd = Meter.Mean(u, n - 128, n);
            if (Meter.Mean(i, (int)(n * 0.6), (int)(n * 0.75)) < 0.98 * iEnd)
                continue; // still growing: a longer record
            var ohm = uEnd / iEnd;
            var slope = t[1] > t[0] ? (u[0] - ohm * i[0] - (u[1] - ohm * i[1])) / (t[1] - t[0]) : 0;
            double flux = 0, last = 0, over = Math.Min(m.Vdda, u[0] - ohm * i[0] + Math.Max(0, slope) * t[0]);
            for (var k = 0; k < n; k++)
            {
                var now = u[k] - ohm * i[k];
                flux += (now + over) / 2 * (t[k] - last);
                last = t[k];
                over = now;
            }
            var henries = flux / iEnd;
            return henries > 8e-6 ? henries : 0;
        }
        return 0;
    }
}
