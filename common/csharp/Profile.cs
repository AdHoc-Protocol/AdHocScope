// What an instrument can, as the viewer's Profile does for its screen ( viewer/core/device.ts ): the help, the API
// text and the checks of settings are built from it, so nothing the connected instrument lacks is offered or taken.

namespace AdHocScope;

/// <summary>A generator output. Waveforms: the words of wave=. MinVpp == MaxVpp: the amplitude is fixed.</summary>
public sealed record GeneratorProfile(string Pin, string[] Waveforms, double MinHz, double MaxHz,
    double MinVpp = 3.3, double MaxVpp = 3.3, bool Offset = false, bool Duty = true, int Table = 0, bool Switch = true);

public sealed record Profile
{
    /// <summary>The name of the instrument.</summary>
    public required string Instrument { get; init; }
    /// <summary>The analog inputs, as sources are named: "ch1", "ch2" or pins.</summary>
    public required string[] Inputs { get; init; }
    /// <summary>What the analog inputs are, in words: connector, bits, span.</summary>
    public string Analog { get; init; } = "";
    /// <summary>The logic lines d0 ..; [] - none.</summary>
    public string[] Lines { get; init; } = [];
    public string LinesAre { get; init; } = "";
    /// <summary>The lines are the analog inputs seen through a threshold: no signals of their own.</summary>
    public bool LinesDerived { get; init; }
    /// <summary>Full scale or volts a division at the input ( probe x1 ) there are; [] - nothing to choose.</summary>
    public double[] VoltsDiv { get; init; } = [];
    /// <summary>The divisions of the screen an input range stands for.</summary>
    public int VoltsDivisions { get; init; } = 8;
    /// <summary>An input range is set by range1= range2= ( also where there are gains instead of divisions ).</summary>
    public bool Ranges { get; init; }
    /// <summary>Seconds a division, where rate and length follow a time base; [] - rate= and len= are free.</summary>
    public double[] TimeDiv { get; init; } = [];
    /// <summary>The trigger is placed by pre=; else it stands where the instrument has it.</summary>
    public bool Pretrigger { get; init; } = true;
    public string[] Couplings { get; init; } = [];
    /// <summary>Why coupling1= is not taken where there is nothing to set.</summary>
    public string CouplingIs { get; init; } = "the inputs take the signal directly";
    public int[] Probes { get; init; } = [1, 10];
    public string[] Acquires { get; init; } = ["sample"];
    public string[] Triggers { get; init; } = ["auto", "normal", "single"];
    /// <summary>The edges of edge=.</summary>
    public string[] Edges { get; init; } = ["rise", "fall"];
    /// <summary>The trigger hysteresis is set by hyst=; else the instrument takes it by itself.</summary>
    public bool Hysteresis { get; init; }
    public GeneratorProfile[] Generators { get; init; } = [];
    /// <summary>A generator that set gen= does not drive, in words with its command; "": none.</summary>
    public string GeneratorOwn { get; init; } = "";
    /// <summary>Samples a second of a capture, of the stream ( 0 - none ), samples of a capture.</summary>
    public double MaxRate { get; init; }
    public double MaxStream { get; init; }
    public int MaxLength { get; init; }
    /// <summary>The generator drives the one input of the instrument for a frequency response.</summary>
    public bool SweepsItself { get; init; }

    public bool HasStream => MaxStream > 0;
    public bool HasGenerator => Generators.Length > 0;
    /// <summary>Signals a bus decoder may take.</summary>
    public int Signals => Inputs.Length + (LinesDerived ? 0 : Lines.Length);
    public bool Sweeps => HasGenerator && (Inputs.Length > 1 || SweepsItself);

    /// <summary>Refuses a setting this instrument has no way to take, saying what it has instead.</summary>
    public void Check(Setup s)
    {
        ScopeException No(string what, string instead = "") => new($"{Instrument}: {what}", instead);

        if (s.Coupling1 != null && Couplings.Length == 0 || s.Coupling2 != null && Couplings.Length == 0)
            throw No("no coupling to set", CouplingIs);
        if ((s.Coupling2 ?? (s.Range2 ?? (object?)s.Probe2)) != null && Inputs.Length < 2)
            throw No("one analog input", "use coupling1= range1= probe1=");
        if (s.Mode?.ToLowerInvariant() is "ch2" or "both" && Inputs.Length < 2)
            throw No("one analog input", "mode=one" + (Lines.Length > 0 ? "|logic" : ""));
        if ((s.Mode?.ToLowerInvariant() == "logic" || s.Logic == true) && Lines.Length == 0)
            throw No("no logic inputs");
        if (s.Source is { } source)
        {
            var src = source.ToLowerInvariant();
            if (src.StartsWith('d') && src.Length > 1 && char.IsDigit(src[1]) &&
                (Lines.Length == 0 || !int.TryParse(src.AsSpan(1), out var line) || line >= Lines.Length))
                throw No($"no line {src}", Lines.Length > 0 ? $"lines d0..d{Lines.Length - 1}" : "no logic inputs");
            if (src == "ch2" && Inputs.Length < 2)
                throw No("one analog input", "src=ch1");
        }
        if ((s.Range1 ?? s.Range2) != null && !Ranges)
            throw No("the input range is fixed", Analog);
        if (s.Acquire is { } acquire && !Acquires.Contains(acquire.ToLowerInvariant()) && Acquires.Length > 0)
            throw No($"no acq={acquire}", "acq=" + string.Join('|', Acquires));
        if (s.Trigger is { } mode && !Triggers.Contains(mode.ToLowerInvariant()))
            throw No($"no trig={mode}", "trig=" + string.Join('|', Triggers));
        if (s.Edge is { } edge && !Edges.Contains(edge.ToLowerInvariant()))
            throw No($"no edge={edge}", "edge=" + string.Join('|', Edges));
        if ((s.Gen != null || s.Duty != null || s.Wave != null || s.Amplitude != null || s.Offset != null) && !HasGenerator)
            throw No("no signal generator", "drive the circuit from another source");
        if (s.Duty != null && !Generators.Any(g => g.Duty))
            throw No("the generator has no duty setting");
        if (s.Wave is { } wave && wave.ToLowerInvariant() != "off" && !Generators.Any(g => g.Waveforms.Contains(wave.ToLowerInvariant())))
            throw No($"no wave={wave}", "wave=" + string.Join('|', Generators.SelectMany(g => g.Waveforms).Distinct()));
        if (s.Amplitude != null && Generators.All(g => g.MinVpp == g.MaxVpp))
            throw No($"the generator swings {Units.Volts(Generators[0].MaxVpp)}, its amplitude is fixed");
        if (s.Offset != null && !Generators.Any(g => g.Offset))
            throw No("the generator has no offset setting");
    }

    /// <summary>The settings of `set`, as this instrument takes them.</summary>
    public string SettingsHelp()
    {
        var lines = new List<string>();
        var use = new List<string>();
        if (Inputs.Length > 1)
            use.Add("mode=one|ch2|both" + (Lines.Length > 0 ? "|logic" : ""));
        else if (Lines.Length > 0)
            use.Add("mode=one|logic");
        if (Lines.Length > 0)
            use.Add("logic=on|off");
        if (Acquires.Length > 1)
            use.Add("acq=" + string.Join('|', Acquires));
        if (use.Count > 0)
            lines.Add(string.Join(' ', use));

        lines.Add("rate= span= " + (TimeDiv.Length == 0 ? "len= " : "") + (Pretrigger ? "pre=%" : "") +
                  (TimeDiv.Length == 0 ? "" : $"   ( time bases {Units.Si(TimeDiv[0], "s")} .. {Units.Si(TimeDiv[^1], "s")}/div: rate and length follow span= )"));

        var sources = Inputs.Length > 1 ? "src=ch1|ch2" : "src=ch1";
        if (Lines.Length > 0)
            sources += Lines.Length == 1 ? "|d0" : $"|d0..d{Lines.Length - 1}";
        lines.Add($"trig={string.Join('|', Triggers)} {sources} edge={string.Join('|', Edges)} level=V|mid" + (Hysteresis ? " hyst=V" : ""));

        var input = new List<string>();
        if (Ranges)
            input.Add(Inputs.Length > 1 ? "range1= range2=" : "range1=");
        if (Couplings.Length > 0)
            input.Add((Inputs.Length > 1 ? "coupling1= coupling2=" : "coupling1=") + string.Join('|', Couplings));
        input.Add((Inputs.Length > 1 ? "probe1= probe2=" : "probe1=") + string.Join('|', Probes));
        lines.Add(string.Join(' ', input) + (Ranges && VoltsDiv.Length > 0 ? $"   ( {Units.Volts(VoltsDiv[0])} .. {Units.Volts(VoltsDiv[^1])}/div at probe x1; range is the full height, {VoltsDivisions} divisions )" : ""));

        foreach (var g in Generators)
        {
            var words = new List<string> { $"gen={Units.Si(g.MinHz, "Hz")}..{Units.Si(g.MaxHz, "Hz")}" + (g.Switch ? "|off" : "") };
            if (g.Duty)
                words.Add("duty=%");
            if (g.Waveforms.Length > 1)
                words.Add("wave=" + string.Join('|', g.Waveforms));
            if (g.MaxVpp > g.MinVpp)
                words.Add($"ampl={Units.Volts(g.MinVpp)}..{Units.Volts(g.MaxVpp)}");
            if (g.Offset)
                words.Add("offset=V");
            lines.Add(string.Join(' ', words) + (g.Pin.Length > 0 ? $"   ( out on {g.Pin} )" : ""));
        }
        return string.Join('\n', lines);
    }

    /// <summary>A few lines on the instrument, for `info` and the head of `help`.</summary>
    public override string ToString()
    {
        var text = new List<string> { $"{Instrument}: {Inputs.Length} analog input{(Inputs.Length > 1 ? "s" : "")} ( {string.Join(' ', Inputs)}{(Analog.Length > 0 ? "; " + Analog : "")} )" };
        if (Lines.Length > 0)
            text.Add($"logic: {(Lines.Length == 1 ? "d0" : $"d0..d{Lines.Length - 1}")}{(LinesAre.Length > 0 ? " - " + LinesAre : "")}");
        text.Add($"capture up to {Units.Si(MaxRate, "S/s")}, {MaxLength} samples" +
                 (HasStream ? $"; stream without gaps up to {Units.Si(MaxStream, "Hz")}" : "; no stream"));
        text.Add(HasGenerator
            ? string.Join("; ", Generators.Select(g => $"generator {string.Join(' ', g.Waveforms)} to {Units.Si(g.MaxHz, "Hz")}{(g.Pin.Length > 0 ? " on " + g.Pin : "")}"))
            : GeneratorOwn.Length > 0 ? GeneratorOwn : "no generator");
        return string.Join('\n', text);
    }
}

/// <summary>What a method gives a script several of: printed, an item a line.</summary>
public sealed class Listed<T> : List<T>
{
    public override string ToString() => Count > 0 ? string.Join('\n', this) : "none";
}
