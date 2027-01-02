// What the programs know of a chip and its board by themselves ( the protocol does not carry it ): the pins of the analog
// inputs, which converters reach them, the clocks, how fast a selection is taken. The same facts as
// viewer/core/drivers/g4/chip431.ts, chip474.ts and firmware/src/inputs.c. Another STM32G4 board is another class here and
// its link ( Wire.cs ): the packs are the same.

using System.Numerics;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments;

namespace AdHocScope.Files;

internal abstract class Chip
{
    /// <summary>The name of the board, as Viewer.Instruments has it.</summary>
    public abstract string Board { get; }
    /// <summary>Signature.instrument of the files.</summary>
    public abstract string Instrument { get; }
    /// <summary>A name files written before carry, null - there is none.</summary>
    public virtual string? Earlier => null;

    /// <summary>The analog inputs of the protocol's Input, by their pins.</summary>
    public readonly string[] Names =
        ["a0", "a1", "a2", "a3", "a4", "a5", "a6", "a7", "a8", "a9", "b0", "b1", "b2", "b11", "b12", "b13", "b14", "b15", "c4"];

    public const int LogicLines = 16;
    /// <summary>The inputs the chip has, bit n - Input n.</summary>
    public abstract uint Available { get; }
    /// <summary>The inputs an amplifier of the chip reaches: only they have a gain.</summary>
    public abstract uint GainInputs { get; }
    public abstract int Converters { get; }
    /// <summary>Samples of all inputs together a capture holds.</summary>
    public abstract int Memory { get; }
    /// <summary>Values of the analog stream a second that come without gaps: 12 bits, 8 bits.</summary>
    public abstract int Stream12 { get; }
    public abstract int Stream8 { get; }
    /// <summary>The pins of the two generators: the square wave and the waveforms.</summary>
    public abstract string SquarePin { get; }
    public abstract string WavePin { get; }
    /// <summary>The highest frequency of the square wave, Hz.</summary>
    public abstract double SquareHz { get; }
    /// <summary>Values of one period of the arbitrary waveform, at the most.</summary>
    public abstract int Table { get; }
    /// <summary>The time bases of a screen, picoseconds a division.</summary>
    public abstract ulong[] PsPerDiv { get; }

    /// <summary>Instants a second of digital lines alone that come without gaps whatever they do.</summary>
    public double StreamLogic(int lines) => Stream8 * 8.0 / Math.Max(1, lines);

    /// <summary>Instants a second an input is taken at the most; with no analog input - the digital pins.</summary>
    public abstract double TopRate(uint inputs, uint gained, int overclock, IReadOnlyList<uint> joined);

    /// <summary>The lines whose pins the analog inputs take: PB0..PB2 and PB11..PB15.</summary>
    public uint TakenLines(uint inputs) => (inputs >> 10 & 7) | (inputs >> 13 & 0x1F) << 11;

    public static List<int> Bits(uint mask)
    {
        var list = new List<int>(BitOperations.PopCount(mask));
        for (var i = 0; i < 32; i++)
            if ((mask >> i & 1) != 0)
                list.Add(i);
        return list;
    }

    public string NamesOf(uint mask) => mask == 0 ? "none" : string.Join(',', Bits(mask).Select(i => Names[i]));

    /// <summary>The number of an input of this chip from its pin: "a1" or "pa1".</summary>
    public bool TryInput(string text, out int input)
    {
        var name = text.Trim().ToLowerInvariant();
        if (name.Length > 1 && name[0] == 'p')
            name = name[1..];
        input = Array.IndexOf(Names, name);
        return input >= 0 && (Available >> input & 1) != 0;
    }

    public int Input(string text) => TryInput(text, out var i) ? i :
        throw new ScopeException($"no analog input {text}", "inputs: " + string.Join(' ', Bits(Available).Select(n => Names[n])));

    /// <summary>"a1,a3,b0", "a0-a3" ( in the order of the pins ), "all", "none".</summary>
    public uint InputMask(string text)
    {
        text = text.Trim().ToLowerInvariant();
        if (text == "all")
            return Available;
        if (text is "none" or "off" or "")
            return 0;
        uint mask = 0;
        foreach (var part in text.Split(',', '+'))
        {
            var dash = part.IndexOf('-');
            if (dash < 0)
                mask |= 1u << Input(part);
            else
                for (int i = Input(part[..dash]), to = Input(part[(dash + 1)..]); i <= to; i++)
                    mask |= Available & 1u << i;
        }
        return mask;
    }

    /// <summary>Digital lines: "0-7", "d0,d3", "all", "off".</summary>
    public static uint LineMask(string text)
    {
        text = text.Trim().ToLowerInvariant();
        if (text == "all")
            return 0xFFFF;
        if (text is "none" or "off" or "")
            return 0;
        uint mask = 0;
        foreach (var part in text.Split(','))
        {
            var range = part.Split('-');
            var from = Line(range[0]);
            var to = range.Length > 1 ? Line(range[1]) : from;
            for (var i = from; i <= to; i++)
                mask |= 1u << i;
        }
        return mask;

        static int Line(string text) => int.TryParse(text.Trim().TrimStart('d'), out var n) && n is >= 0 and < LogicLines ? n :
            throw new ScopeException($"no digital line {text}", "lines: d0..d15 = PB0..PB15, e.g. d=0-7");
    }
}

internal sealed class G431 : Chip
{
    public override string Board => "STM32G431";
    public override string Instrument => Constants.STM32G431.INSTRUMENT;
    public override string? Earlier => "AdHoc G431 oscilloscope";
    public override uint Available => available;
    public override uint GainInputs => 1u << 1 | 1u << 3 | 1u << 7 | 1u << 10 | 1u << 16;
    public override int Converters => 2;
    public override int Memory => 7168;
    public override int Stream12 => 560_000;
    public override int Stream8 => 850_000;
    public override string SquarePin => "PB9";
    public override string WavePin => "PB1";
    public override double SquareHz => 60_000_000;
    public override int Table => 512;
    public override ulong[] PsPerDiv => Constants.STM32G431.PS_PER_DIV;

    /// <summary>The channel of each converter ( ADC1, ADC2 ) on each input, 0 - none.</summary>
    static readonly int[,] Channel =
    {
        { 1, 1 }, { 2, 2 }, { 3, 0 }, { 4, 0 }, { 0, 17 }, { 0, 13 }, { 0, 3 }, { 0, 4 }, { 0, 0 }, { 0, 0 },
        { 15, 0 }, { 12, 0 }, { 0, 12 }, { 14, 14 }, { 11, 0 }, { 0, 0 }, { 5, 0 }, { 0, 15 }, { 0, 5 },
    };

    const int Inputs = 19, Fast = 15, Slow = 19, InTurn = 16, LogicClocks = 9;

    static readonly double[] CoreHz = [170e6, 208e6, 240e6, 170e6];
    static readonly double[] AdcHz = [42.5e6, 52e6, 60e6, 85e6];

    /// <summary>The amplifiers each input can go through, the first free one is taken: ( amplifier, input ).</summary>
    static readonly (int Amplifier, int Input)[] Amplifiers = [(1, 1), (3, 1), (1, 3), (1, 7), (2, 7), (3, 10), (2, 10), (2, 16)];
    static readonly int[] AmplifierConverter = [-1, 0, 1, 1];

    static readonly uint available = Present();
    static uint Present()
    {
        var mask = 0u;
        for (var i = 0; i < Inputs; i++)
            if (Channel[i, 0] != 0 || Channel[i, 1] != 0)
                mask |= 1u << i;
        return mask;
    }

    // how each input that is on is converted: by each converter the clocks a reading takes, 0 - that one cannot
    static int[][] ReachOf(List<int> list, uint gained, IReadOnlyList<uint> joined)
    {
        var reach = new int[Inputs][];
        for (var i = 0; i < Inputs; i++)
            reach[i] = [0, 0];
        var busy = 0;
        foreach (var i in list)
        {
            if ((gained >> i & 1) != 0)
            {
                var amplifier = Amplifiers.FirstOrDefault(a => a.Input == i && (busy >> a.Amplifier & 1) == 0).Amplifier;
                if (amplifier != 0)
                {
                    busy |= 1 << amplifier;
                    reach[i][AmplifierConverter[amplifier]] = Slow;
                    continue;
                }
            }
            var pins = 1u << i;
            foreach (var group in joined)
                if ((group >> i & 1) != 0)
                    pins |= group;
            foreach (var pin in Bits(pins))
                for (var a = 0; a < 2 && pin < Inputs; a++)
                {
                    var channel = Channel[pin, a];
                    var clocks = channel > 5 ? Slow : Fast;
                    if (channel != 0 && (reach[i][a] == 0 || clocks < reach[i][a]))
                        reach[i][a] = clocks;
                }
        }
        return reach;
    }

    // converter clocks of the longest sequence: the sequences as short in values as the pins let, inputs with less
    // choice and fast channels first ( layout_make of the firmware )
    static int Sequence(List<int> list, int[][] reach)
    {
        var at = new int[Inputs];
        var load = new int[2];
        var limit = (list.Count + 1) / 2;

        bool Place(int i, ref int seen)
        {
            foreach (var clocks in new[] { Fast, Slow })
                for (var a = 0; a < 2; a++)
                    if (reach[i][a] == clocks && (seen >> a & 1) == 0 && load[a] < limit)
                    {
                        load[a]++;
                        at[i] = a;
                        return true;
                    }
            for (var a = 0; a < 2; a++)
            {
                if (reach[i][a] == 0 || (seen >> a & 1) != 0)
                    continue;
                seen |= 1 << a;
                foreach (var j in list)
                {
                    if (j == i || at[j] != a)
                        continue;
                    at[j] = -1;
                    if (Place(j, ref seen))
                    {
                        at[i] = a;
                        return true;
                    }
                    at[j] = a;
                }
            }
            return false;
        }

        for (; ; limit++)
        {
            Array.Fill(at, -1);
            Array.Clear(load);
            var all = true;
            for (var choice = 1; choice <= 2 && all; choice++)
                foreach (var i in list)
                    if (all && reach[i].Count(c => c != 0) == choice)
                    {
                        var seen = 0;
                        all = Place(i, ref seen);
                    }
            if (all || limit >= list.Count)
                break;
        }
        var sum = new int[2];
        foreach (var i in list)
            if (at[i] >= 0)
                sum[at[i]] += reach[i][at[i]];
        return Math.Max(sum[0], sum[1]);
    }

    public override double TopRate(uint inputs, uint gained, int overclock, IReadOnlyList<uint> joined)
    {
        if (inputs == 0)
            return Math.Floor(CoreHz[overclock] / LogicClocks);
        var list = Bits(inputs);
        var reach = ReachOf(list, gained, joined);
        if (list.Count == 1 && reach[list[0]].All(c => c != 0))
            return Math.Floor(AdcHz[overclock] * 2 / InTurn);
        return Math.Floor(AdcHz[overclock] / Sequence(list, reach));
    }
}

internal sealed class G474 : Chip
{
    public override string Board => "STM32G474";
    public override string Instrument => Constants.STM32G474.INSTRUMENT;
    public override uint Available => (1u << Inputs) - 1;
    public override uint GainInputs => 1u << 1 | 1u << 3 | 1u << 7 | 1u << 10 | 1u << 14 | 1u << 15 | 1u << 16;
    public override int Converters => 5;
    public override int Memory => 49152;
    public override int Stream12 => 560_000;
    public override int Stream8 => 850_000;
    public override string SquarePin => "PA15";
    public override string WavePin => "PB12";
    public override double SquareHz => 85_000_000;
    public override int Table => 2048;
    public override ulong[] PsPerDiv => Constants.STM32G474.PS_PER_DIV;

    const int Inputs = 19, LogicClocks = 9;

    /// <summary>The converters that reach each input, bit k - ADC k+1.</summary>
    static readonly uint[] Reach = [3, 3, 1, 1, 2, 2, 2, 2, 16, 16, 5, 5, 2, 3, 9, 4, 9, 10, 2];

    static readonly double[] CoreHz = [170e6, 208e6, 240e6, 170e6];
    static readonly double[] AdcHz = [42.5e6, 52e6, 60e6, 85e6];
    /// <summary>Converter clocks a reading of converters in turn takes, by their number.</summary>
    static readonly int[] Period = [0, 15, 16, 15, 16, 15];

    /// <summary>Converters that take one input in turn: all of them share the inputs that are on.</summary>
    int Ways(uint inputs, uint gained, IReadOnlyList<uint> joined)
    {
        var count = BitOperations.PopCount(inputs);
        var ways = count >= Converters ? 1 : Converters / count;
        foreach (var i in Bits(inputs))
        {
            var reach = Reach[i];
            foreach (var group in joined)
                if ((group >> i & 1) != 0)
                    foreach (var pin in Bits(group & Available))
                        reach |= Reach[pin];
            ways = Math.Min(ways, (gained >> i & 1) != 0 ? 1 : BitOperations.PopCount(reach));
        }
        return ways;
    }

    public override double TopRate(uint inputs, uint gained, int overclock, IReadOnlyList<uint> joined)
    {
        if (inputs == 0)
            return Math.Floor(CoreHz[overclock] / LogicClocks);
        var ways = Ways(inputs, gained, joined);
        var turns = (BitOperations.PopCount(inputs) + Converters - 1) / Converters;
        return Math.Floor(AdcHz[overclock] * ways / Period[ways] / turns);
    }
}

/// <summary>The factor of the switch of a probe belongs to a pin, and only the computer knows it: kept beside the
/// captures.</summary>
internal sealed class Probes(Chip chip)
{
    string File_ => Path.Combine(Scope.Folder, "probes-" + chip.Board.ToLowerInvariant());

    Dictionary<int, int> Read()
    {
        var factors = new Dictionary<int, int>();
        if (File.Exists(File_))
            foreach (var word in File.ReadAllText(File_).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (word.Split('=') is [var pin, var x] && chip.TryInput(pin, out var i) && int.TryParse(x, out var f) && f > 0)
                    factors[i] = f;
        return factors;
    }

    Dictionary<int, int>? factors;

    /// <summary>The factor of the probe on an input, 1 unless told.</summary>
    public int this[int input] => (factors ??= Read()).GetValueOrDefault(input, 1);

    /// <summary>Another program may have written what is kept.</summary>
    public void Forget() => factors = null;

    public void Set(int input, int factor)
    {
        var kept = Read();
        if (factor == 1)
            kept.Remove(input);
        else
            kept[input] = factor;
        Directory.CreateDirectory(Scope.Folder);
        File.WriteAllText(File_, string.Join(' ', kept.Select(p => $"{chip.Names[p.Key]}={p.Value}")));
        factors = kept;
    }
}
