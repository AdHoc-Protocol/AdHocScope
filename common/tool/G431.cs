// The oscilloscope of an STM32G4 board - the STM32G431 or the STM32G474 - behind the gateway as a script and the command
// line see it. Settings and captures by the instrument's packs on /i ( Session ); what every instrument has is in
// Gated.cs, what a chip and its board are in Chip.cs. The instrument is shared with every other viewer: what is set here
// is set for all. Other files: G431.Commands.cs ( what the command line of these boards adds ).

using System.Numerics;
using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using G4 = org.unirail.AdHocScope.Viewer.STM32G474_;

namespace AdHocScope;

/// <summary>The STM32G431 oscilloscope behind a gateway.</summary>
public sealed class Stm32G431 : Stm32G4
{
    static readonly G431 chip = new();
    static readonly Profile Board = BoardProfile(chip);

    /// <summary>gateway: "" - this computer's; host:port, or a port of this computer. Not yet joined: the first call that
    /// needs the instrument joins.</summary>
    public Stm32G431(string? gateway = null) : base(gateway, chip, new Wire431()) { }

    public override Profile Profile => Board;
}

/// <summary>The STM32G474 oscilloscope behind a gateway.</summary>
public sealed class Stm32G474 : Stm32G4
{
    static readonly G474 chip = new();
    static readonly Profile Board = BoardProfile(chip);

    /// <summary>gateway: "" - this computer's; host:port, or a port of this computer. Not yet joined: the first call that
    /// needs the instrument joins.</summary>
    public Stm32G474(string? gateway = null) : base(gateway, chip, new Wire474()) { }

    public override Profile Profile => Board;
}

/// <summary>What the oscilloscopes of the STM32G4 boards share: their packs are the same.</summary>
public abstract partial class Stm32G4 : Gated
{
    const long LongestRecord = 30_000_000; // instants: what stays in the memory of the computer

    readonly Session session;
    readonly Queue<(G4.Frame Frame, uint Sequence)> frames = new(); // under its own lock
    int series;

    Chip Chip => session.Chip;

    /// <summary>Bits of a sample of the stream of Record: 12, 8, or null - 8 when 12 would not fit the link.</summary>
    public int? StreamBits { get; set; }

    private protected Stm32G4(string? gateway, Chip chip, Wire wire) : base(gateway ?? "")
    {
        session = new Session(this.gateway, chip, wire) { Around = Setting };
        session.Data += (pack, header) =>
        {
            if (pack is G4.Frame frame)
                lock (frames)
                {
                    if (frames.Count == 4)
                        frames.Dequeue(); // a reader slower than the instrument gets the newest
                    frames.Enqueue((frame, (uint)header));
                }
        };
    }

    void Connect()
    {
        session.Connect();
        joinedOnce = true;
    }

    bool joinedOnce;
    public override bool Lost => joinedOnce && !session.IsOpen;
    protected override void Leave() => session.Dispose();

    static string Amplified(Chip chip) => string.Join(' ', Chip.Bits(chip.GainInputs).Select(n => chip.Names[n]));

    private protected static Profile BoardProfile(Chip chip) => new()
    {
        Instrument = chip.Instrument, Inputs = [.. Chip.Bits(chip.Available).Select(i => chip.Names[i])],
        Analog = $"pins, 12 bit, 0 .. 3.3V; amplifiers x1..x64 on {Amplified(chip)}; ch1, ch2 name the first and second input that is on",
        Lines = [.. Enumerable.Range(0, Chip.LogicLines).Select(i => "d" + i)], LinesAre = "pins of 3.3V logic ( pinout: in tells it )",
        Ranges = true, Acquires = ["sample", "avg", "peak"], Hysteresis = true,
        Generators =
        [
            new GeneratorProfile(chip.SquarePin, ["square"], 1, chip.SquareHz),
            new GeneratorProfile(chip.WavePin, ["sine", "triangle", "saw", "square", "noise", "dc", "table"], 1, 7_000_000, MinVpp: 0, Offset: true, Duty: false, Table: chip.Table),
        ],
        MaxRate = chip.TopRate(1u << 1, 0, (int)G4.Overclock.Converters, []), MaxStream = chip.Stream12, MaxLength = chip.Memory,
    };

    public override string Where
    {
        get
        {
            Connect();
            var i = session.Info!;
            return $"{Chip.Board} oscilloscope, firmware {i.major}.{i.minor}.{i.patch}, through the gateway at {gateway}";
        }
    }

    // ------------------------------------------------------------------------------------------- what the instrument told

    public G4.Info? Identity => session.Info;
    public G4.Calibration? Calibration => session.Calibration;
    public G4.Wiring? Wiring => session.Wiring;
    public G4.Horizontal Horizontal => session.Horizontal;
    public G4.Trigger Trigger => session.Trigger;
    /// <summary>The square wave generator.</summary>
    public G4.Square Square => session.Square;
    /// <summary>The analog generator.</summary>
    public G4.Wave Wave => session.Wave;
    public G4.Subscription Subscription => session.Subscription;

    uint InputsOn => session.Horizontal.inputs;
    uint LinesOn => session.Horizontal.logic;
    List<int> Selected => Chip.Bits(InputsOn);
    int Gain(int input) => (int)session.Gains[input];
    uint[] Joined => session.Wiring?._joined?.ToArray() ?? [];

    uint Gained
    {
        get
        {
            uint mask = 0;
            for (var i = 0; i < session.Gains.Length; i++)
                if (Gain(i) != 0)
                    mask |= 1u << i;
            return mask;
        }
    }

    double TopRate(uint inputs, int overclock) => Chip.TopRate(inputs, Gained, overclock, Joined);

    /// <summary>The overclock that reaches a rate: converters for analog inputs, the core for lines alone.</summary>
    static int Fastest(uint inputs) => inputs != 0 ? (int)G4.Overclock.Converters : (int)G4.Overclock.Core240;

    public override bool Streaming => session.Subscription.stream_hz != 0;

    protected override string? Firmware => session.Info is { } i ? $"{i.major}.{i.minor}.{i.patch}" : null;
    public override Packs.Passport Passport => Format.Passport(Chip, session.Info);

    public override void Feed(Action<object, ulong> take, Action<string> ended)
    {
        Connect();
        probes = null; // the switches as they are written now
        var translator = new Translator();
        bool? stream = null; // of a stream, or of captures; null - nothing came yet
        var over = false;
        session.Data += (pack, header) =>
        {
            if (over)
                return;
            var frame = pack is G4.Frame;
            stream ??= !frame;
            if (stream != !frame)
            {
                if (frame)
                    return; // what was on the way when the stream began; its end is seen in the Subscription
                over = true;
                ended("another viewer started a stream: the recording of captures ends there");
                return;
            }
            foreach (var (item, first) in translator.Take(pack, header, Meaning))
                take(item, first);
            if (translator.Changed)
            {
                over = true;
                ended("another viewer changed the stream: the recording ends there");
            }
        };
        var now = session.Subscription;
        var ask = new G4.Subscription();
        if (now.stream_hz != 0)
        {
            stream = true;
            ask.stream_hz = now.stream_hz; // asked for the stream that runs, the instrument only tells its scale anew
            ask.stream_bits = now.stream_bits;
        }
        else if (now.frames)
            return;
        else
            ask.frames = true;
        session.Subscribe(ask);
    }

    /// <summary>The first analog input that is on, by its pin; with none - "d" and the lowest line.</summary>
    public string FirstPin
    {
        get
        {
            Connect();
            return InputsOn != 0 ? Chip.Names[Selected[0]] : "d" + BitOperations.TrailingZeroCount(LinesOn);
        }
    }

    public override Limits Limits
    {
        get
        {
            Connect();
            // the rates of one input, of two, and of the lines alone at the rated clocks; the overclocks go further
            var one = aliases != null ? 1u << aliases[0] : InputsOn != 0 ? InputsOn : 1u << 1;
            var two = aliases != null ? 1u << aliases[0] | 1u << aliases[1] : 1u << 1 | 1u << 3;
            return new Limits
            {
                Analog = BitOperations.PopCount(Chip.Available), LogicLines = Chip.LogicLines, Generator = true, Stream = true,
                MaxRate = TopRate(one, 0), MaxRateBoth = TopRate(two, 0), MaxRateLogic = TopRate(0, 0),
                MaxLength = Chip.Memory, MaxLengthBoth = Chip.Memory / 2, MaxLengthLogic = Chip.Memory,
            };
        }
    }

    // ------------------------------------------------------------------------------------------- volts

    Meaning Meaning => new(Chip, session.Info, session.Calibration, Factor);

    double Volts(int input, double code)
    {
        var (zero, per) = Meaning.Scale(input, Gain(input));
        return (code - zero) * per;
    }

    int Code(int input, double volts)
    {
        var (zero, per) = Meaning.Scale(input, Gain(input));
        return (int)Math.Round(volts / per + zero);
    }

    double PerCode(int input) => Meaning.Scale(input, Gain(input)).Per;

    double Vdda => Meaning.Vdda / 1000;

    // ------------------------------------------------------------------------------------------- probes

    Probes? probes;
    Probes Kept_ => probes ??= new Probes(Chip);

    /// <summary>The factor of the probe on an input, 1 unless told.</summary>
    public int Factor(int input) => Kept_[input];

    public void SetFactor(int input, int factor)
    {
        if (factor < 1)
            throw new ScopeException($"bad probe factor {factor}", "1, 10, 100 ... as the switch of the probe");
        Kept_.Set(input, factor);
    }

    // ------------------------------------------------------------------------------------------- words about the board

    static readonly string[] Acquires = ["sample", "avg", "peak"];
    static readonly string[] TriggerModes = ["auto", "normal", "single"];
    static readonly string[] Overclocks = ["rated", "core208", "core240", "converters"];
    static readonly string[] Shapes = ["sine", "triangle", "saw", "square", "noise", "dc", "table"];

    static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value) is var i and >= 0 ? i :
        throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

    string Groups() => Joined.Length == 0 || Joined.All(g => g == 0) ? "none" : string.Join(' ', Joined.Where(g => g != 0).Select(g => Chip.NamesOf(g).Replace(',', '+')));

    /// <summary>"d0-d7,d9" of a mask of lines.</summary>
    static string Lines(uint mask)
    {
        if (mask == 0)
            return "off";
        var parts = new List<string>();
        var bits = Chip.Bits(mask);
        for (var i = 0; i < bits.Count;)
        {
            var j = i;
            while (j + 1 < bits.Count && bits[j + 1] == bits[j] + 1)
                j++;
            parts.Add(j > i ? $"d{bits[i]}-d{bits[j]}" : $"d{bits[i]}");
            i = j + 1;
        }
        return string.Join(',', parts);
    }

    public override string Info()
    {
        Connect();
        var i = session.Info!;
        string Rate(uint inputs, int clock) => Units.Si(Chip.TopRate(inputs, 0, clock, Joined), "Hz");
        uint a1 = 1u << 1, pair = 1u << 1 | 1u << 3;
        return $"""
            {Chip.Board} oscilloscope, firmware {i.major}.{i.minor}.{i.patch}, chip {Convert.ToHexString(MemoryMarshal.AsBytes<uint>(i._uid ?? []))}, VDDA {Units.Volts(i.vdda_mv / 1000.0)}, crystal {(i.hse_hz != 0 ? Units.Si(i.hse_hz, "Hz") : "none")}
            analog inputs {string.Join(' ', Chip.Bits(Chip.Available).Select(n => Chip.Names[n]))}, 0..3.3V; gain x1..x64 on {string.Join(' ', Chip.Bits(Chip.GainInputs).Select(n => Chip.Names[n]))}
            lines d0..d15 = PB0..PB15; generators: square wave on {Chip.SquarePin}, waveforms on {Chip.WavePin}
            rate of an input ( rated / overclocked ): a1 alone {Rate(a1, 0)} / {Rate(a1, 3)}, a1,a3 {Rate(pair, 0)} / {Rate(pair, 3)}, all {Rate(Chip.Available, 0)} / {Rate(Chip.Available, 3)}; lines alone {Rate(0, 0)} / {Rate(0, 2)}
            capture memory {Chip.Memory} samples for all inputs together; stream without gaps: {Chip.Stream12 / 1000}k values/s 12 bit, {Chip.Stream8 / 1000}k 8 bit over all inputs
            wires between pins: {Groups()}
            """;
    }

    public override string State()
    {
        Connect();
        var h = session.Horizontal;
        var t = session.Trigger;
        var selected = Selected;
        var trigger = $"trig={TriggerModes[(int)t.mode]} src={(t.digital ? "d" + t.logic_bit : Chip.Names[(int)t.source])} edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}";
        if (!t.digital)
        {
            var input = (int)t.source;
            trigger += $" level={Units.Volts(Volts(input, t.level))} hyst={Units.Volts(t.hysteresis * PerCode(input))}";
        }
        var amplified = string.Join(' ', Enumerable.Range(0, session.Gains.Length).Where(i => Gain(i) != 0).Select(i => $"{Chip.Names[i]} x{1 << Gain(i)}"));
        var probed = string.Join(' ', Enumerable.Range(0, session.Gains.Length).Where(i => Factor(i) != 1).Select(i => $"{Chip.Names[i]} x{Factor(i)}"));
        var square = session.Square;
        var made = square.on ? $"gen {Chip.SquarePin} {Units.Si(session.SquareMhz / 1000.0, "Hz", 7)} duty={Units.Fixed(square.duty_permille / 10.0, 1)}%" : $"gen {Chip.SquarePin} off";
        var w = session.Wave;
        var wave = !w.on ? $"wave {Chip.WavePin} off" :
            $"wave {Chip.WavePin} {Shapes[(int)w.shape]} {Units.Si(session.WaveMhz / 1000.0, "Hz", 7)} ampl={Units.Volts(w.amplitude * Vdda / 4095)} offset={Units.Volts(w.offset * Vdda / 4095)}";
        return $"""
            inputs={(selected.Count > 0 ? Chip.NamesOf(InputsOn) : "none")} logic={Lines(LinesOn)} acq={Acquires[(int)h.acquire]} rate={Units.Si(h.rate_hz, "Hz")} len={h.length} span={Units.Si((double)h.length / h.rate_hz, "s", 3)} pre={Units.Fixed(h.pretrigger_permille / 10.0, 1)}% clock={Overclocks[(int)h.overclock]}
            {trigger}{(t.running ? "" : " STOPPED")}
            {made}; {wave}
            gain: {(amplified.Length > 0 ? amplified : "all x1")}{(probed.Length > 0 ? "; probes " + probed : "")}; wires: {Groups()}{(Streaming ? $"\nSTREAM running at {Units.Si(session.Subscription.stream_hz, "Hz")}: no captures until it ends ( rc takes it, sm off ends it )" : "")}
            """;
    }

    // ------------------------------------------------------------------------------------------- settings

    // restarted on purpose ( rs, bo, fw ): Snapshot does not join the board again by itself while it starts anew
    bool left;

    public override IReadOnlyList<string>? Snapshot()
    {
        if (left && !session.IsOpen)
            return null;
        Connect();
        session.Refresh();
        return SettingLines();
    }

    /// <summary>The settings as the instrument told them last, as command lines that set them again: a line comes after
    /// those it depends on ( inputs and gains before the rate, the source before the level ). The wires between pins ( jn )
    /// and the calibration are kept in flash and are not among them.</summary>
    IReadOnlyList<string> SettingLines()
    {
        static string V(double volts) => Units.Fixed(volts, 5) + "V";
        var h = session.Horizontal;
        var t = session.Trigger;
        var lines = Chip.Bits(Chip.Available).Select(i => $"probe {Chip.Names[i]} {Factor(i)}").ToList();
        lines.Add($"set mode={(h.inputs == 0 ? "logic" : Chip.NamesOf(h.inputs))}");
        lines.Add($"inputs d={Lines(h.logic)}");
        lines.AddRange(Chip.Bits(Chip.GainInputs).Select(i => $"gain {Chip.Names[i]} x{1 << Gain(i)}"));
        lines.Add($"set acq={Acquires[(int)h.acquire]}");
        lines.Add($"set rate={h.rate_hz}");
        lines.Add($"overclock {Overclocks[(int)h.overclock]}"); // after the rate, which sets the clocks it needs itself
        lines.Add($"set len={h.length}");
        lines.Add($"set pre={Units.Fixed(h.pretrigger_permille / 10.0, 1)}%");
        lines.Add($"set trig={TriggerModes[(int)t.mode]}");
        // a source that is not taken would be taken when it is set again
        if (t.digital ? (h.logic >> t.logic_bit & 1) != 0 : (h.inputs >> (int)t.source & 1) != 0)
            lines.Add($"set src={(t.digital ? "d" + t.logic_bit : Chip.Names[(int)t.source])}");
        lines.Add($"set edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}");
        if (!t.digital)
        {
            var input = (int)t.source;
            lines.Add($"set level={V(Volts(input, t.level))}");
            lines.Add($"set hyst={V(t.hysteresis * PerCode(input))}");
        }
        var square = session.Square;
        lines.Add(square.on ? $"set gen={square.frequency_hz}" : "set gen=off");
        lines.Add($"set duty={Units.Fixed(square.duty_permille / 10.0, 1)}%");
        var w = session.Wave;
        lines.Add(!w.on ? "set wave=off" :
            $"set wave={Shapes[(int)w.shape]} gen={w.frequency_hz} ampl={V(w.amplitude * Vdda / 4095)} offset={V(w.offset * Vdda / 4095)} duty={Units.Fixed(w.duty_permille / 10.0, 1)}%");
        lines.Add(Streaming ? $"stream {session.Subscription.stream_hz}" : "stream off");
        if (t.mode != Packs.BasicTriggerMode.Single) // a single shot stops by itself: armed or done is no setting
            lines.Add(t.running ? "run" : "stop");
        return lines;
    }

    // while the common code looks for a signal ( Auto, Sweep ) it speaks of "ch1" and "ch2": the pins they are then
    int[]? aliases;
    /// <summary>The frequency response is driven by the waveform generator ( a sine ), else by the square wave.</summary>
    public bool SineSweep { get; set; } = true;
    bool sweeping;

    /// <summary>The inputs after a word of mode=: one | ch2 | both | logic, or pins.</summary>
    uint ModeInputs(string mode, uint now)
    {
        var list = Chip.Bits(now);
        var first = aliases?[0] ?? (list.Count > 0 ? list[0] : 1);
        var second = aliases?[1] ?? (list.Count > 1 ? list[1] : first == 3 ? 1 : 3);
        return mode switch
        {
            "one" => 1u << first,
            "ch2" => 1u << second,
            "both" => 1u << first | 1u << second,
            "logic" => 0,
            _ => Chip.InputMask(mode),
        };
    }

    /// <summary>The input a source names: a pin, or ch1 | ch2 - the first and the second that are on.</summary>
    int Named(string source, uint inputs)
    {
        if (source is "ch1" or "ch2")
        {
            var at = source[2] - '1';
            if (aliases != null)
                return aliases[at];
            var list = Chip.Bits(inputs);
            return list.Count > at ? list[at] : at == 0 ? 1 : 3;
        }
        return Chip.Input(source);
    }

    static bool IsLine(string source, out int line)
    {
        line = 0;
        return source.Length > 1 && source[0] == 'd' && int.TryParse(source.AsSpan(1), out line) && line is >= 0 and < Chip.LogicLines;
    }

    protected override void Apply(Setup s)
    {
        Connect();
        if (s.Coupling1 != null || s.Coupling2 != null)
            throw new ScopeException("this board has no coupling switch", "the inputs take 0..3.3V directly");

        var now = session.Horizontal;
        uint inputs = now.inputs, lines = now.logic;
        var mode = s.Mode?.ToLowerInvariant();
        var source = s.Source?.ToLowerInvariant();
        int? input = null, line = null;
        if (mode != null)
            inputs = ModeInputs(mode, inputs);
        if (source != null)
        {
            if (IsLine(source, out var d))
                line = d;
            else
                input = Named(source, inputs);
        }
        if (input is { } wanted && (inputs >> wanted & 1) == 0)
        {
            if (mode == "logic")
                throw new ScopeException($"src={source} is an analog input, mode=logic takes none", "drop mode=logic");
            inputs = BitOperations.PopCount(inputs) <= 1 ? 1u << wanted : inputs | 1u << wanted;
        }
        if (s.Logic is { } along)
            lines = along ? (lines != 0 ? lines : 0xFF) : 0;
        else if (mode == "logic")
            lines = lines != 0 ? lines : 0xFF;
        else if (mode != null && now.inputs == 0)
            lines = 0; // back from the lines alone
        if (line is { } bit && (lines >> bit & 1) == 0)
        {
            if (s.Logic == false)
                throw new ScopeException($"src={source} is a line, logic=off takes none", "drop logic=off");
            if (lines == 0 && s.Logic == null && mode == null)
                inputs = 0; // a line as the source means the lines alone, unless they are asked along
            lines |= lines == 0 ? 0xFFu | 1u << bit : 1u << bit;
        }
        lines &= ~Chip.TakenLines(inputs) & 0xFFFF;
        if (line is { } asked && (lines >> asked & 1) == 0)
            throw new ScopeException($"PB{asked} is an analog input now, not a line", "take another pin, or take that input away");
        if (inputs == 0 && lines == 0)
            throw new ScopeException("nothing would be taken", "mode=logic, or ip a1");

        // a settings pack starts with every field absent: only those to change are set
        var h = new G4.Horizontal();
        var changed = false;
        if (inputs != now.inputs) { h.inputs = inputs; changed = true; }
        if (lines != now.logic) { h.logic = (ushort)lines; changed = true; }
        var peak = now.acquire == Packs.BasicAcquire.Peak;
        if (s.Acquire != null)
        {
            var acquire = (Packs.BasicAcquire)OneOf(s.Acquire, Acquires, "acq");
            h.acquire = acquire;
            peak = acquire == Packs.BasicAcquire.Peak;
            changed = true;
        }
        var most = Chip.Memory / Math.Max(1, BitOperations.PopCount(inputs) * (peak ? 2 : 1));
        var top = TopRate(inputs, Fastest(inputs));
        var rate = s.Rate is { } r ? Math.Clamp(r, 1, top) : (double?)null;
        var length = s.Length;
        if (s.Span is { } span)
        {
            if (span <= 0)
                throw new ScopeException("bad value span", "span is a time, e.g. 10ms");
            if (rate != null)
                length = (int)Math.Round(rate.Value * span);
            else
            {
                var n = length ?? Math.Min(4000, most);
                rate = Math.Max(1, n / span);
                if (rate > top) { rate = top; n = (int)Math.Round(span * top); }
                length = n;
            }
        }
        if (rate != null)
        {
            h.rate_hz = (uint)Math.Round(rate.Value);
            // beyond what the chip is rated for, the clocks go up; a lower rate brings them back
            var clock = rate.Value > TopRate(inputs, 0) * 1.02 ? Fastest(inputs) : 0;
            if (clock != (int)now.overclock)
                h.overclock = (G4.Overclock)clock;
            changed = true;
        }
        if (length is { } samples) { h.length = (ushort)Math.Clamp(samples, 16, most); changed = true; }
        if (s.Pretrigger is { } pre) { h.pretrigger_permille = (ushort)Math.Round(Math.Clamp(pre, 0, 100) * 10); changed = true; }
        if (changed)
            session.Ask(G4.Horizontal.__id_, w => w.Send(h));

        // the probes and the ranges are of the first and the second input
        var picked = Selected;
        foreach (var (at, factor) in new[] { (0, s.Probe1), (1, s.Probe2) })
            if (factor is { } f)
                SetFactor(at < picked.Count ? picked[at] : throw new ScopeException($"probe{at + 1}: there is no second input", "pb <pin> <factor>"), f);
        foreach (var (at, full) in new[] { (0, s.Range1), (1, s.Range2) })
        {
            if (full is not { } volts)
                continue;
            if (at >= picked.Count)
                throw new ScopeException($"range{at + 1}: there is no such input", "gn <pin> x1..x64");
            SetGain(picked[at], GainFor(picked[at], volts));
        }

        ApplyTrigger(s, input, line);
        ApplyGenerators(s);
    }

    /// <summary>The largest gain whose range still holds `volts` at the probe tip.</summary>
    int GainFor(int input, double volts)
    {
        if ((Chip.GainInputs >> input & 1) == 0)
            return 0;
        var full = Vdda * Factor(input);
        var gain = 0;
        while (gain < 6 && full / (2 << gain) >= volts)
            gain++;
        return gain;
    }

    /// <summary>Sets the amplifier of an input: 0 - x1 .. 6 - x64. The trigger level of that input stays in volts.</summary>
    public void SetGain(int input, int gain)
    {
        Connect();
        if (gain != 0 && (Chip.GainInputs >> input & 1) == 0)
            throw new ScopeException($"{Chip.Names[input]} has no amplifier", "gn takes: " + string.Join(' ', Chip.Bits(Chip.GainInputs).Select(n => Chip.Names[n])));
        var t = session.Trigger;
        var holds = !t.digital && (int)t.source == input;
        var (level, hysteresis) = holds ? (Volts(input, t.level), t.hysteresis * PerCode(input)) : (0, 0);
        var vertical = new G4.Vertical();
        vertical.input = (G4.Input)input;
        vertical.gain = (G4.Gain)gain;
        session.Ask(G4.Vertical.__id_, w => w.Send(vertical));
        if (holds)
        {
            var back = new G4.Trigger();
            back.level = (ushort)Math.Clamp(Code(input, level), 0, 4095);
            back.hysteresis = (ushort)Math.Clamp(Math.Round(hysteresis / PerCode(input)), 0, 4095);
            SendTrigger(back);
        }
    }

    void SendTrigger(G4.Trigger t) => session.Ask(G4.Trigger.__id_, w => w.Send(t));

    void ApplyTrigger(Setup s, int? input, int? line)
    {
        var t = new G4.Trigger();
        var changed = false;
        var old = session.Trigger;
        var digital = old.digital;
        var source = (int)old.source;
        if (s.Trigger != null) { t.mode = (Packs.BasicTriggerMode)OneOf(s.Trigger, TriggerModes, "trig"); t.running = true; changed = true; }
        if (line is { } bit)
        {
            t.digital = digital = true;
            t.logic_bit = (byte)bit;
            changed = true;
        }
        else if (input is { } chosen)
        {
            t.digital = digital = false;
            t.source = (G4.Input)(source = chosen);
            changed = true;
        }
        else
        {
            // the trigger goes to something that is taken
            var lost = digital ? (LinesOn >> old.logic_bit & 1) == 0 : (InputsOn >> source & 1) == 0;
            if (lost)
            {
                digital = InputsOn == 0 || digital && LinesOn != 0;
                t.digital = digital;
                if (digital)
                    t.logic_bit = (byte)BitOperations.TrailingZeroCount(LinesOn);
                else
                    t.source = (G4.Input)(source = Selected[0]);
                changed = true;
            }
        }
        if (s.Edge != null) { t.edge = (Packs.Edge)OneOf(s.Edge, ["rise", "fall"], "edge"); changed = true; }
        if (s.Level is { } level)
        {
            if (digital)
                throw new ScopeException("a line has no level", "src= an analog input");
            var code = Code(source, level);
            if (code is < -8 or > 4103)
                throw new ScopeException($"level={Units.Volts(level)} is outside the input, {Units.Volts(Volts(source, 0))}..{Units.Volts(Volts(source, 4095))}", "give a level inside it, or level=mid");
            t.level = (ushort)Math.Clamp(code, 0, 4095);
            changed = true;
        }
        if (s.Hysteresis is { } hysteresis && !digital)
        {
            t.hysteresis = (ushort)Math.Clamp(Math.Round(hysteresis / PerCode(source)), 0, 4095);
            changed = true;
        }
        if (changed)
            SendTrigger(t);
    }

    void ApplyGenerators(Setup s)
    {
        var gen = s.Gen;
        var wave = s.Wave?.ToLowerInvariant();
        if (sweeping && SineSweep && gen is > 0)
            wave = "sine";
        // wave=off only stops the analog generator: gen= and duty= in the same line are then the square wave's
        if (wave == "off")
        {
            var off = new G4.Wave();
            off.on = false;
            session.Ask(G4.Wave.__id_, w => w.Send(off));
            wave = null;
        }
        if (wave != null || s.Amplitude != null || s.Offset != null)
        {
            var w = new G4.Wave();
            w.on = true;
            if (wave != null)
                w.shape = (G4.Shape)OneOf(wave, Shapes, "wave");
            if (s.Duty is { } part)
                w.duty_permille = (ushort)Math.Round(Math.Clamp(part, 0, 100) * 10);
            if (gen is { } hz)
            {
                if (hz > 0)
                    w.frequency_hz = (uint)Math.Clamp(Math.Round(hz), 1, 7_000_000);
                else
                    w.on = false;
            }
            if (s.Amplitude is { } amplitude)
                w.amplitude = (ushort)Math.Clamp(Math.Round(amplitude / Vdda * 4095), 0, 4095);
            if (s.Offset is { } offset)
                w.offset = (ushort)Math.Clamp(Math.Round(offset / Vdda * 4095), 0, 4095);
            // the header ( what the hardware makes ) is told by the instrument, not asked
            session.Ask(G4.Wave.__id_, to => to.Send(w));
            Thread.Sleep(5); // the output settles
            // the other waves are built without a duty, and the instrument takes it without a word
            if (s.Duty != null && session.Wave.shape is var made && made is not (G4.Shape.Square or G4.Shape.Triangle))
                Console.WriteLine($"NOTE: duty= acts on square and triangle only: wave={Shapes[(int)made]} on {Chip.WavePin} does not change by it, it is kept for those " +
                                  $"( the square wave on {Chip.SquarePin}: se duty= without wave=, ampl=, offset= )");
        }
        else if (gen != null || s.Duty != null)
        {
            var q = new G4.Square();
            if (gen is { } hz)
            {
                q.on = hz > 0;
                if (hz > 0)
                    q.frequency_hz = (uint)Math.Clamp(Math.Round(hz), 1, 100_000_000);
            }
            if (s.Duty is { } duty)
                q.duty_permille = (ushort)Math.Round(Math.Clamp(duty, 0, 100) * 10);
            session.Ask(G4.Square.__id_, w => w.Send(q));
            Thread.Sleep(5);
        }
    }

    protected override void Widest(int channel)
    {
        if (aliases != null && Gain(aliases[channel]) != 0)
            SetGain(aliases[channel], 0);
    }

    protected override void FitRange(string source, double min, double max)
    {
        var input = Named(source, InputsOn);
        var gain = GainFor(input, max * 1.1);
        if (Gain(input) != gain)
            SetGain(input, gain);
    }

    // ------------------------------------------------------------------------------------------- what works by itself

    /// <summary>
    /// Finds the level and a time base for a signal and takes a capture. source: a pin ( "a1" ), "ch1" | "ch2" ( the
    /// first and second input that are on ), "both", two pins "a1,a3", a line "d0"; "" - the first input that is on.
    /// </summary>
    public override Capture Auto(string source = "ch1")
    {
        Connect();
        source = source.Trim().ToLowerInvariant();
        if (source.Length == 0)
            source = FirstPin;
        if (source == "ch1" && InputsOn == 0 && LinesOn != 0)
            source = FirstPin;
        if (IsLine(source, out _))
            return base.Auto(source);
        var on = Selected;
        var first = on.Count > 0 ? on[0] : 1;
        var second = on.Count > 1 ? on[1] : first == 3 ? 1 : 3;
        var what = source;
        if (source is "both" or "ch1+2")
            what = "both";
        else if (source.Contains(','))
        {
            var pins = source.Split(',');
            if (pins.Length != 2)
                throw new ScopeException($"auto takes one input or two, not {source}", "auto a1,a3");
            (first, second, what) = (Chip.Input(pins[0]), Chip.Input(pins[1]), "both");
        }
        else if (source == "ch2")
            what = "ch2";
        else
        {
            first = source == "ch1" ? first : Chip.Input(source);
            what = "ch1";
        }
        aliases = [first, second];
        Capture c;
        try
        {
            c = base.Auto(what);
        }
        finally
        {
            aliases = null;
        }
        return Keep(Pins(c));
    }

    /// <summary>
    /// Frequency response: the generator ( SineSweep: a sine on the waveform pin, else the square wave ) drives the
    /// circuit and the pin `input`; the output of the circuit is on the pin `output`.
    /// </summary>
    public override SweepPoint[] Sweep(double from, double to, int points = 10, string input = "ch1", string output = "ch2")
    {
        var most = SineSweep ? 7_000_000 : 100_000_000;
        if (!(from >= 1 && to >= 1 && from <= most && to <= most) || points is < 1 or > 1000)
            throw new ScopeException("sweep: from= to= are frequencies of the generator, points= 1..1000", SineSweep ? "1 Hz .. 7 MHz with the sine" : "1 Hz .. 100 MHz with the square");
        Connect();
        var a = input is "ch1" ? (InputsOn != 0 ? Selected[0] : 1) : Chip.Input(input);
        var b = output is "ch2" ? (Selected.Count > 1 ? Selected[1] : a == 3 ? 1 : 3) : Chip.Input(output);
        aliases = [a, b];
        sweeping = true;
        try
        {
            return base.Sweep(from, to, points, "ch1", a == b ? "ch1" : "ch2");
        }
        finally
        {
            aliases = null;
            sweeping = false;
        }
    }

    // ------------------------------------------------------------------------------------------- captures

    sealed class Counting(Stm32G4 of) : IDisposable
    {
        public void Dispose() => of.series--;
    }

    protected override IDisposable Series()
    {
        if (series++ == 0)
            lock (frames)
                frames.Clear(); // what came before is of the past
        return new Counting(this);
    }

    ScopeException Stream_() => new($"a stream runs at {Units.Si(session.Subscription.stream_hz, "Hz")}: someone records or watches it, no captures meanwhile",
        "rc <s> takes it; sm off ends it for all");

    /// <summary>The instrument sends frames. Once on they stay on: other viewers may watch them.</summary>
    void Frames()
    {
        Connect();
        if (Streaming)
            throw Stream_();
        if (!session.Trigger.running)
        {
            var run = new G4.Trigger();
            run.running = true;
            SendTrigger(run);
        }
        if (!session.Subscription.frames)
        {
            var on = new G4.Subscription();
            on.frames = true;
            session.Subscribe(on);
        }
    }

    static int Count(G4.Frame f)
    {
        var most = 0;
        foreach (var n in f._count ?? [])
            most = Math.Max(most, (int)n);
        return f.inputs != 0 ? most : f._logic?.Count ?? 0;
    }

    /// <summary>The next frame that holds a screen.</summary>
    (G4.Frame Frame, uint Sequence)? Next(double milliseconds)
    {
        // a slow time base shows its record while it fills: a picture that holds less than 2/5 of it is not the capture
        bool Full()
        {
            lock (frames)
                while (frames.TryPeek(out var f))
                    if (Count(f.Frame) >= session.Horizontal.length * 2 / 5)
                        return true;
                    else
                        frames.Dequeue();
            return false;
        }
        if (!session.Wait(() => Streaming || Full(), milliseconds))
            return null;
        if (Streaming)
            throw Stream_();
        lock (frames)
            return frames.TryDequeue(out var frame) ? frame : null;
    }

    double Window => (double)session.Horizontal.length / Math.Max(1, session.Horizontal.rate_hz) * 1000; // ms

    protected override Capture? Take(double waitSeconds)
    {
        using var one = Series();
        Frames();
        return Next(waitSeconds * 1000 + Window * 3) is { } f ? ToCapture(f.Frame, f.Sequence) : null;
    }

    protected override Capture Force()
    {
        using var one = Series();
        Frames();
        lock (frames)
            frames.Clear();
        session.Send(w => w.ForceTrigger());
        var f = Next(1000 + Window * 3) ?? throw new ScopeException("no capture from the instrument", "check the settings ( s ), or restart ( rs )");
        return ToCapture(f.Frame, f.Sequence);
    }

    /// <summary>A frame as volts and time. Channels are named by their pins, or ch1 | ch2 while the common code looks
    /// for a signal.</summary>
    Capture ToCapture(G4.Frame f, uint sequence)
    {
        var inputs = Chip.Bits(Chip.Available);
        var c = CommonFile.Of(Format.Capture(f, sequence, Meaning), n =>
        {
            var at = aliases == null ? -1 : Array.IndexOf(aliases, inputs[n]);
            return at >= 0 ? "ch" + (at + 1) : Chip.Names[inputs[n]];
        });
        c.LogicLines = Chip.LogicLines;
        c.Mode = (f.inputs != 0 ? Chip.NamesOf(f.inputs) : "lines") + (f.logic_pins != 0 ? " logic=" + Lines(f.logic_pins) : "") +
                 (f.acquire == 0 ? "" : " acq=" + Acquires[(int)f.acquire]) + (f.overclock == 0 ? "" : " clock=" + Overclocks[(int)f.overclock]);
        return c;
    }

    /// <summary>The channels of a capture taken under ch1 | ch2 by their pins again.</summary>
    Capture Pins(Capture c)
    {
        if (c.Raw is Packs.Capture pack)
        {
            var inputs = Chip.Bits(Chip.Available);
            var numbers = (pack._blocks ?? []).SelectMany(b => b._slots ?? []).Select(s => (int)s.channel).Distinct().Order().ToArray();
            for (var e = 0; e < c.Channels.Count && e < numbers.Length; e++)
                c.Channels[e] = c.Channels[e] with { Name = Chip.Names[inputs[numbers[e]]] };
        }
        return c;
    }

    // ------------------------------------------------------------------------------------------- the stream

    /// <summary>
    /// The samples without gaps. A stream that already runs ( another viewer asked it ) is taken as it is and goes on;
    /// else one is started and ended after. rate: none - the fastest that comes whole, not above the rate of the captures.
    /// </summary>
    public override Capture Record(double seconds, double? rate = null)
    {
        Connect();
        var before = session.Subscription;
        var joined = before.stream_hz != 0;
        var (hz, bits) = joined ? (before.stream_hz, before.stream_bits) : session.StreamAt(rate, StreamBits);
        if (seconds <= 0 || seconds * hz > LongestRecord)
            throw new ScopeException($"{Units.Si(seconds, "s")} at {Units.Si(hz, "Hz")} is too much to keep",
                joined ? "a shorter record, or the recorder: ts" : "a shorter record or a lower rate=, or the recorder: ts");

        var parts = new List<(object Pack, ulong First)>();
        var stream = new Translator();
        var meaning = Meaning;
        void Collect(object pack, ulong header)
        {
            if (pack is not G4.Frame)
                lock (parts)
                    parts.AddRange(stream.Take(pack, header, meaning));
        }

        var cut = false; // another viewer changed or ended the stream
        session.Data += Collect;
        try
        {
            var ask = new G4.Subscription(); // asked again for the stream that runs, the instrument only tells its scale anew
            ask.stream_hz = hz;
            ask.stream_bits = bits;
            session.Subscribe(ask);
            bool Done() => stream.Changed || !Streaming || stream.Rate > 0 && stream.Reached >= seconds * stream.Rate; // ours too can be ended by another viewer
            var k = BitOperations.PopCount(InputsOn);
            // a pack comes when it is full: a slow stream needs its time for the first one
            var patience = Math.Max(3000, 3000.0 * 1024 * Math.Max(1, k) / hz);
            long last = -1;
            while (!session.Wait(Done, patience))
            {
                if (stream.Reached == last)
                    throw new ScopeException("the stream stopped coming", "lower rate=, or a longer record");
                last = stream.Reached;
            }
            cut = stream.Changed || !Streaming;
        }
        finally
        {
            session.Data -= Collect;
            if (!joined && session.IsOpen && !stream.Changed && Streaming) // ours, still as we asked it
            {
                var end = new G4.Subscription();
                end.stream_hz = 0;
                end.stream_bits = before.stream_bits;
                session.Subscribe(end);
            }
        }

        Capture c;
        lock (parts)
        {
            if (!parts.Exists(p => p.Pack is Packs.StreamData or Packs.LinesData))
                throw new ScopeException("no samples came", "give more seconds, or raise rate=");
            var file = new MemoryStream();
            var writer = new DataWriter(file).Put(Format.Signature(Chip, session.Info)).Put(Format.Passport(Chip, session.Info));
            foreach (var (pack, first) in parts)
                writer.Put(pack, first);
            file.Position = 0;
            c = CommonFile.Parse(file).ToCapture(Pin);
            c.Raw = parts;
        }
        c.LogicLines = Chip.LogicLines;
        c.Mode = "stream " + (InputsOn != 0 ? Chip.NamesOf(InputsOn) : "lines logic=" + Lines(LinesOn)) +
                 (bits == G4.StreamBits.B8 && InputsOn != 0 ? " 8bit" : "") + (joined ? " ( the stream that already ran )" : "") +
                 (cut ? " ( another viewer changed or ended it: cut there )" : "");
        Keep(c);
        return c;
    }

    // ------------------------------------------------------------------------------------------- files

    string? Pin(string name) => Chip.TryInput(name, out var i) ? Chip.Names[i] : null;

    protected override void Write(Stream to, Capture capture)
    {
        // the channels of the Passport are the pins of the board; a table of another device has its own names
        var pins = capture.Raw != null || capture.Channels.All(c => Chip.TryInput(c.Name, out _));
        List<(object Pack, ulong First)> items = capture.Raw switch
        {
            Packs.Capture pack => [(pack, 0)],
            List<(object Pack, ulong First)> parts => parts,
            _ => Format.Of(capture, Channel, name => Chip.TryInput(name, out var i) ? Factor(i) : 1),
        };
        var passport = Format.Passport(Chip, session.Info);
        if (!pins) // its channels by their names
        {
            var channels = passport.channels_new(capture.Channels.Count)!;
            channels.Clear();
            foreach (var c in capture.Channels)
                channels.Add(new Packs.ChannelSpec { name = c.Name });
        }
        var signature = Format.Signature(Chip, session.Info);
        if (!pins)
            signature.instrument = "a capture of the computer";
        var writer = new DataWriter(to).Put(signature).Put(passport);
        foreach (var (pack, first) in items)
            writer.Put(pack, first);

        byte Channel(string name) => pins && Chip.TryInput(name, out var i) ? Format.Channel(Chip, i)
            : (byte)Math.Max(0, capture.Channels.FindIndex(c => c.Name == name));
    }

    protected override Capture Read(Stream from)
    {
        var file = CommonFile.Parse(from);
        var own = file.Signature!.instrument == Chip.Instrument || file.Signature.instrument == Chip.Earlier;
        var c = file.ToCapture(own ? Pin : null);
        if (own)
            c.LogicLines = c.Logic != null ? Chip.LogicLines : c.LogicLines;
        else
            c.Raw = null; // the channels of the file are another instrument's: to be saved by their names
        return c;
    }
}
