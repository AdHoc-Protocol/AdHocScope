// What the readings of the component tester mean electrically. A probe is a node with up to three resistors to a supply
// rail or to the converter to voltage; the pin that reads it draws nothing. So the voltage of the node tells both the
// voltage at the terminal of the part and the current that goes into it. The same arithmetic as
// tester/client-web/core/meter.ts; the instrument itself only drives pins and reads voltages.

using TP = org.unirail.G474Tester.Console;

namespace G474;

/// <summary>One probe: the pin behind 100 ohm, behind 680 ohm, behind 470 kohm; Dac - the code of the converter while the
/// 470 kohm pin is Analog.</summary>
public sealed record Drive(TP.Drive R100 = TP.Drive.Float, TP.Drive R680 = TP.Drive.Float, TP.Drive R470k = TP.Drive.Float, int Dac = 0)
{
    public static readonly Drive Z = new(), H100 = new(R100: TP.Drive.High), L100 = new(R100: TP.Drive.Low), H680 = new(R680: TP.Drive.High),
        L680 = new(R680: TP.Drive.Low), H470K = new(R470k: TP.Drive.High), L470K = new(R470k: TP.Drive.Low);

    public static Drive Analog(int code) => new(R470k: TP.Drive.Analog, Dac: code);

    /// <summary>Three drives from the driven probes ( 0..2 ): probes not named float.</summary>
    public static Drive[] Of(params (int Probe, Drive Drive)[] set)
    {
        Drive[] d = [Z, Z, Z];
        foreach (var (probe, drive) in set)
            d[probe] = drive;
        return d;
    }
}

/// <summary>One static state of ProbeRun: set the pins, wait, read all three probes.</summary>
public sealed record Step(Drive[] Pins, int SettleUs = 2000, int Averages = 64, TP.SampleTime Sample = TP.SampleTime.C640, bool Buffered = false);

/// <summary>A TransientRun: the pins before, after and back again, and how the record is taken.</summary>
public sealed record RecordSpec(Drive[] Before, Drive[] After, Drive[]? Back = null)
{
    public TP.SampleTime Sample { get; init; } = TP.SampleTime.C2;
    public int PeriodTicks { get; init; }
    public int? DelayTicks { get; init; }
    public int Points { get; init; } = 512;
    public int Pre { get; init; } = 4;
    public int? BackAt { get; init; }
    public int SettleUs { get; init; } = 2000;
    public int Repeats { get; init; } = 1;
    public bool Buffered { get; init; }
}

/// <summary>The codes of a record as they came: sixteenths of a converter code.</summary>
public sealed record Transient(uint PeriodTicks, uint DelayTicks, int Pre, ushort[][] Codes);

/// <summary>Volts at each probe and the current into the part there.</summary>
public sealed record ProbeState(double[] V, double[] I);

/// <summary>A record in time, volts and amperes per probe.</summary>
public sealed record ProbeWave(double[] T, double[][] V, double[][] I, int Pre, int BackAt);

/// <summary>Measurements on the probes, one at a time.</summary>
public sealed class Meter(Tester tester)
{
    public readonly Tester Tester = tester;

    public const int MaxPoints = TP.@const.MAX_POINTS;
    /// <summary>The least period of a record at a sampling time, ticks: the conversion and the margin of the firmware.</summary>
    public static readonly int[] PeriodLeast = [68, 84, 108, 156, 248, 428, 1048, 2620];
    /// <summary>The clock of the times of the instrument, ticks a second.</summary>
    public const double TimerHz = 170e6;
    const double DacOhm = 12000;
    const int DacMax = 4095, Full = DacMax * 16;
    const double PinLowNominal = 22, PinHighNominal = 30;

    public double Vdda => (Tester.Identity?.vdda_mv is > 0 and var mv ? mv : 3300) / 1000.0;
    TesterCalibration? Cal => Tester.Calibration;
    static double Value(double[]? field, int at, double otherwise) => field != null && at < field.Length && field[at] != 0 ? field[at] : otherwise;

    public double PinLow(int p) => Value(Cal?.PinLowOhm, p, PinLowNominal);
    public double PinHigh(int p) => Value(Cal?.PinHighOhm, p, PinHighNominal);
    public double R100(int p) => Value(Cal?.R100Ohm, p, 100);
    public double R680(int p) => Value(Cal?.R680Ohm, p, 680);
    public double R470k(int p) => Value(Cal?.R470kOhm, p, 470_000);
    public double Lead(int p) => Cal?.LeadOhm[p] ?? 0;
    /// <summary>The probe pairs in the order of the calibration: TP1-TP2, TP1-TP3, TP2-TP3.</summary>
    public static readonly (int A, int B)[] Pairs = [(0, 1), (0, 2), (1, 2)];
    static int PairIndex(int a, int b) => Array.FindIndex(Pairs, x => x == (a, b) || x == (b, a));
    public double C0(int a, int b) => Value(Cal?.C0Pf, PairIndex(a, b), 25) * 1e-12;
    public double EsrZero(int a, int b) => Cal?.EsrZeroOhm[PairIndex(a, b)] ?? 0;
    public bool Calibrated => Cal?.PinLowOhm.Any(x => x > 0) == true;

    public double Volts(int p, double sixteenths, bool buffered) =>
        (sixteenths - (buffered ? (Cal?.FollowerOffset[p] ?? 0) * 16 : 0)) / Full * Vdda;

    // what the pins of a probe make of its node: amperes into it at 0 V, and the siemens that take from them
    (double Source, double Siemens) Node(int p, Drive d)
    {
        double source = 0, siemens = 0;
        void Rail(TP.Drive what, double ohm)
        {
            if (what == TP.Drive.High)
            {
                var s = 1 / (ohm + PinHigh(p));
                source += Vdda * s;
                siemens += s;
            }
            else if (what == TP.Drive.Low)
                siemens += 1 / (ohm + PinLow(p));
        }
        Rail(d.R100, R100(p));
        Rail(d.R680, R680(p));
        if (d.R470k == TP.Drive.Analog)
        {
            var s = 1 / (R470k(p) + DacOhm);
            source += (double)d.Dac / DacMax * Vdda * s;
            siemens += s;
        }
        else
            Rail(d.R470k, R470k(p));
        return (source, siemens);
    }

    /// <summary>Amperes into the node from the pins of a probe at the voltage it has.</summary>
    public double Current(int p, Drive d, double v)
    {
        var (source, siemens) = Node(p, d);
        return source - siemens * v;
    }

    /// <summary>Static states one after another, as many in a command as the instrument takes.</summary>
    public ProbeState[] States(params Step[] steps)
    {
        var result = new ProbeState[steps.Length];
        for (var at = 0; at < steps.Length; at += TP.@const.MAX_STEPS)
        {
            var part = steps.AsSpan(at, Math.Min(TP.@const.MAX_STEPS, steps.Length - at)).ToArray();
            var codes = Tester.ProbeRun(part);
            for (var j = 0; j < part.Length; j++)
            {
                var step = part[j];
                double[] v = [Volts(0, codes[0][j], step.Buffered), Volts(1, codes[1][j], step.Buffered), Volts(2, codes[2][j], step.Buffered)];
                result[at + j] = new ProbeState(v, [Current(0, step.Pins[0], v[0]), Current(1, step.Pins[1], v[1]), Current(2, step.Pins[2], v[2])]);
            }
        }
        return result;
    }

    public ProbeState State(Drive[] pins, int settleUs = 2000, int averages = 64, TP.SampleTime sample = TP.SampleTime.C640, bool buffered = false) =>
        States(new Step(pins, settleUs, averages, sample, buffered))[0];

    /// <summary>A record in time, volts and amperes, at the instants after the switch.</summary>
    public ProbeWave Record(RecordSpec r)
    {
        var period = Math.Max(PeriodLeast[(int)r.Sample], (r.PeriodTicks + 3) / 4 * 4);
        var full = r with
        {
            PeriodTicks = period, DelayTicks = Math.Min(period - 1, Math.Max(1, r.DelayTicks ?? period / 2)),
            BackAt = r.Back != null ? r.BackAt ?? r.Points - 1 : 0,
        };
        var got = Tester.TransientRun(full);
        var n = full.Points;
        var t = new double[n];
        for (var j = 0; j < n; j++)
            t[j] = ((j - got.Pre + 1) * (double)got.PeriodTicks - got.DelayTicks) / TimerHz;
        var v = new double[3][];
        var i = new double[3][];
        var turn = full.Back != null ? Math.Max(full.Pre, full.BackAt!.Value) : n;
        for (var p = 0; p < 3; p++)
        {
            var codes = got.Codes[p];
            if (codes.Length != n)
                throw new AdHocScope.ScopeException($"the tester sent {codes.Length} record points instead of {n}", "repeat; replug the USB if it stays");
            v[p] = new double[n];
            i[p] = new double[n];
            var zero = full.Buffered ? (Cal?.FollowerOffset[p] ?? 0) * 16 : 0;
            for (var j = 0; j < n; j++)
                v[p][j] = (codes[j] - zero) * Vdda / Full;
            void Currents(Drive d, int from, int to)
            {
                var (source, siemens) = Node(p, d);
                for (var j = from; j < to; j++)
                    i[p][j] = source - siemens * v[p][j];
            }
            Currents(full.Before[p], 0, full.Pre);
            Currents(full.After[p], full.Pre, turn);
            if (full.Back != null)
                Currents(full.Back[p], turn, n);
        }
        return new ProbeWave(t, v, i, full.Pre, full.BackAt!.Value);
    }

    /// <summary>Empties what is on the probes.</summary>
    public void Discharge() => Tester.Discharge();

    internal static double Mean(double[] x, int from, int to)
    {
        double sum = 0;
        for (var k = from; k < to; k++)
            sum += x[k];
        return sum / (to - from);
    }

    /// <summary>The least squares line y = a + b * ( x - zero ) through the points from .. to: a.</summary>
    internal static double LineAt(double[] x, double[] y, int from, int to, double zero)
    {
        double mx = Mean(x, from, to) - zero, my = Mean(y, from, to), xx = 0, xy = 0;
        for (var k = from; k < to; k++)
        {
            var d = x[k] - zero - mx;
            xx += d * d;
            xy += d * (y[k] - my);
        }
        return my - (xx != 0 ? xy / xx : 0) * mx;
    }
}
