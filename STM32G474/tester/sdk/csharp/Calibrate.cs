// Calibration of the component tester: once with the three probes joined by a short wire, once with them empty. The
// result is written into the instrument ( pack Calibration ). The method of tester/client-web/core/calibrate.ts.

using AdHocScope;
using TP = org.unirail.G474Tester.Console;

namespace G474;

/// <summary>The calibration as the tester keeps it, one value a probe; C0Pf and EsrZeroOhm: a probe pair each.</summary>
public sealed class TesterCalibration
{
    public double[] PinLowOhm = new double[3], PinHighOhm = new double[3], R100Ohm = new double[3], R680Ohm = new double[3], R470kOhm = new double[3],
        FollowerOffset = new double[3], LeadOhm = new double[3], C0Pf = new double[3], EsrZeroOhm = new double[3];

    /// <summary>The fields by their names of the protocol.</summary>
    public IEnumerable<(string Name, double[] Values)> Fields =>
    [
        ("pin_low_ohm", PinLowOhm), ("pin_high_ohm", PinHighOhm), ("r100_ohm", R100Ohm), ("r680_ohm", R680Ohm), ("r470k_ohm", R470kOhm),
        ("follower_offset", FollowerOffset), ("lead_ohm", LeadOhm), ("c0_pf", C0Pf), ("esr_zero_ohm", EsrZeroOhm),
    ];

    public TesterCalibration Copy()
    {
        var c = new TesterCalibration();
        foreach (var (mine, theirs) in c.Fields.Zip(Fields))
            theirs.Values.CopyTo(mine.Values, 0);
        return c;
    }

    public override string ToString() => string.Join('\n', Fields.Select(f => f.Name + " " + string.Join(' ', f.Values.Select(v => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)))));
}

public static class Calibrating
{
    /// <summary>All three probes joined: the resistances of the pins and leads, the followers' offsets, the zero of ESR.</summary>
    public static void CalibrateJoined(this Meter m, Action<string>? say = null)
    {
        var had = m.Tester.Calibration;
        try
        {
            Joined(m, say);
        }
        catch
        {
            m.Tester.Calibration = had; // what was worked out halfway is not in the instrument
            throw;
        }
    }

    static void Joined(Meter m, Action<string>? say)
    {
        var c = m.Tester.Calibration?.Copy() ?? new TesterCalibration();
        say?.Invoke("resistances of the chip pins");
        // the 680 ohm resistor is the reference: one state with each rail on it
        Step Long(Drive[] pins, TP.SampleTime sample = TP.SampleTime.C247) => new(pins, 3000, 4096, sample);
        var rails = m.States([.. new[] { 0, 1, 2 }.SelectMany(p => new[]
        {
            Long(Drive.Of((p, new Drive(TP.Drive.Low, TP.Drive.High)))),
            Long(Drive.Of((p, new Drive(TP.Drive.High, TP.Drive.Low)))),
        })]);
        for (var p = 0; p < 3; p++)
        {
            ProbeState low = rails[2 * p], high = rails[2 * p + 1];
            double r1 = m.R100(p), r6 = m.R680(p), u = m.Vdda;
            double v1 = low.V[p], v2 = u - high.V[p];
            double k1 = v1 / (u - v1), k2 = v2 / (u - v2), l = 25, h = 25;
            for (var n = 0; n < 30; n++)
            {
                l = k1 * (r6 + h) - r1;
                h = k2 * (r6 + l) - r1;
            }
            c.PinLowOhm[p] = Math.Clamp(l, 5, 60);
            c.PinHighOhm[p] = Math.Clamp(h, 5, 60);
        }
        m.Tester.Calibration = c;

        say?.Invoke("probes and follower offsets");
        var steps = new List<Step>();
        foreach (var (a, b) in Meter.Pairs)
        {
            steps.Add(Long(Drive.Of((a, Drive.H100), (b, Drive.L100)), TP.SampleTime.C47));
            steps.Add(Long(Drive.Of((a, Drive.L100), (b, Drive.H100)), TP.SampleTime.C47));
        }
        for (var p = 0; p < 3; p++)
        {
            var middle = Drive.Of((p, Drive.H680), ((p + 1) % 3, Drive.L680));
            steps.Add(new Step(middle, Averages: 4096, Sample: TP.SampleTime.C247));
            steps.Add(new Step(middle, Averages: 4096, Sample: TP.SampleTime.C247, Buffered: true));
        }
        var got = m.States([.. steps]);
        var pair = Meter.Pairs.Select((p, n) =>
        {
            var (a, b) = p;
            ProbeState one = got[2 * n], two = got[2 * n + 1];
            var u = one.V[a] - one.V[b] - (two.V[a] - two.V[b]);
            var i = (one.I[a] - one.I[b] - (two.I[a] - two.I[b])) / 2;
            // joined probes carry some 13 mA through the two resistors of 100 ohm
            if (!(i > 5e-3))
                throw new ScopeException($"TP{a + 1} and TP{b + 1} are not joined", "join the three probes with a short wire");
            return Math.Max(0, u / i);
        }).ToArray();
        double ab = pair[0], ac = pair[1], bc = pair[2];
        double[] lead = [(ab + ac - bc) / 2, (ab + bc - ac) / 2, (ac + bc - ab) / 2];
        for (var p = 0; p < 3; p++)
            c.LeadOhm[p] = Math.Clamp(lead[p], 0, 5);
        for (var p = 0; p < 3; p++)
        {
            ProbeState direct = got[6 + 2 * p], buffered = got[7 + 2 * p];
            // Volts() of the buffered reading takes the old offset off: put it back
            c.FollowerOffset[p] = (buffered.V[p] - direct.V[p]) / m.Vdda * 4095 + c.FollowerOffset[p];
        }

        say?.Invoke("ESR zero");
        Array.Clear(c.EsrZeroOhm);
        for (var n = 0; n < 3; n++)
            c.EsrZeroOhm[n] = m.Esr(Meter.Pairs[n].A, Meter.Pairs[n].B);
        m.Tester.WriteCalibration(c);
    }

    /// <summary>Nothing on the probes: their own capacitance.</summary>
    public static void CalibrateOpen(this Meter m, Action<string>? say = null)
    {
        var c = m.Tester.Calibration?.Copy() ?? new TesterCalibration();
        Array.Clear(c.C0Pf);
        say?.Invoke("capacitance of the empty probes");
        for (var n = 0; n < 3; n++)
        {
            var (a, b) = Meter.Pairs[n];
            // the meter has taken the old value away: add it back
            var farads = m.Capacitance(a, b) + m.C0(a, b);
            if (farads > 200e-12)
                throw new ScopeException($"something is between TP{a + 1} and TP{b + 1}", "take everything off the probes");
            c.C0Pf[n] = Math.Max(0.1, farads * 1e12);
        }
        m.Tester.WriteCalibration(c);
    }
}
