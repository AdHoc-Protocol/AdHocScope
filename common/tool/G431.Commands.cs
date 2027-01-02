// What these boards have beyond the common commands: typed methods for scripts, and the same as words of the command line
// ( Scope.Extras, Scope.Command ).

using System.Globalization;
using System.Numerics;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using G4 = org.unirail.AdHocScope.Viewer.STM32G474_;

namespace AdHocScope;

public abstract partial class Stm32G4
{
    // ------------------------------------------------------------------------------------------- settings of these boards

    /// <summary>What is taken: a mask of analog inputs and a mask of lines; null - as it is.</summary>
    public void Select(uint? inputs, uint? lines = null)
    {
        Connect();
        var a = inputs ?? InputsOn;
        var d = (lines ?? LinesOn) & ~Chip.TakenLines(a) & 0xFFFF;
        if (a == 0 && d == 0)
            throw new ScopeException("nothing would be taken", "give pins or lines");
        var h = new G4.Horizontal();
        h.inputs = a;
        h.logic = (ushort)d;
        session.Ask(G4.Horizontal.__id_, w => w.Send(h));
        ApplyTrigger(new Setup(), null, null); // the trigger goes to something that is taken
    }

    /// <summary>The clocks: a rate set later takes the ones it needs again.</summary>
    public void SetClock(G4.Overclock clock)
    {
        Connect();
        var h = new G4.Horizontal();
        h.overclock = clock;
        session.Ask(G4.Horizontal.__id_, w => w.Send(h));
    }

    /// <summary>The wires between pins of the assembly, each group a mask of inputs; kept in the instrument's flash.</summary>
    public void Join(params uint[] groups)
    {
        Connect();
        if (groups.Length > Chip.Converters || groups.Any(g => BitOperations.PopCount(g) < 2))
            throw new ScopeException($"at most {Chip.Converters} groups of wires, two pins or more in each", "jn a1+b13 a3+b14");
        var w = new G4.Wiring();
        var list = w.joined_new(groups.Length)!;
        list.Clear();
        list.AddRange(groups);
        var bad = session.Count(G4.Problem.__id_);
        session.Ask(G4.Wiring.__id_, to => to.Send(w), 5000);
        Thread.Sleep(50); // a Problem comes behind the state
        if (session.Count(G4.Problem.__id_) > bad)
            throw new ScopeException($"the wires were not kept: {session.Problem!.Value.code}", "repeat");
    }

    /// <summary>One period of the arbitrary waveform, codes 0 .. 4095 = 0 .. 3.3V; then wave=table gen=Hz.</summary>
    public void Table(IReadOnlyList<ushort> codes)
    {
        if (codes.Count < 2 || codes.Count > Chip.Table)
            throw new ScopeException($"a waveform has 2..{Chip.Table} values, not {codes.Count}");
        var t = new G4.WaveTable();
        var list = t.values_new(codes.Count)!;
        list.Clear();
        list.AddRange(codes.Select(c => Math.Min(c, (ushort)4095)));
        session.Do(w => w.Send(t), "the waveform");
    }

    /// <summary>Writes the calibration into the instrument's flash; what is null stays as it is there.</summary>
    public void WriteCalibration(float[]? uvPerCode = null, float[]? zeroCode = null, float[]? converterOffset = null, float[]? converterGain = null)
    {
        Connect();
        var p = new G4.Calibration();
        static void Copy(float[]? from, Func<float[]> make, string name)
        {
            if (from == null)
                return;
            var to = make();
            if (from.Length != to.Length)
                throw new ScopeException($"{name} has {to.Length} values, not {from.Length}");
            from.CopyTo(to, 0);
        }
        Copy(uvPerCode, () => p.uv_per_code_new()!, "uv_per_code");
        Copy(zeroCode, () => p.zero_code_new()!, "zero_code");
        Copy(converterOffset, () => p.converter_offset_new()!, "converter_offset");
        Copy(converterGain, () => p.converter_gain_new()!, "converter_gain");
        var before = session.Count(G4.Calibration.__id_);
        session.Do(w => w.Send(p), "the calibration");
        if (!session.Wait(() => session.Count(G4.Calibration.__id_) > before, 2000))
            throw new ScopeException("the instrument did not tell the calibration it has now", "see: cb");
    }

    /// <summary>A capture now, whatever the trigger says.</summary>
    public Capture ForceNow()
    {
        Connect();
        return Keep(Force());
    }

    /// <summary>false: holds the capture; true: acquisition goes on.</summary>
    public void Run(bool running)
    {
        Connect();
        var t = new G4.Trigger();
        t.running = running;
        SendTrigger(t);
    }

    /// <summary>Tells what changes in the settings ( another program ) for that long.</summary>
    public void Monitoring(double seconds, Action<string> told)
    {
        Connect();
        var was = session.Subscription.settings;
        session.Subscribe(new G4.Subscription { settings = true });
        try
        {
            Changes(seconds, told);
        }
        finally
        {
            session.Subscribe(new G4.Subscription { settings = was });
        }
    }

    /// <summary>Ends the stream, for every viewer.</summary>
    public void StopStream()
    {
        Connect();
        var s = new G4.Subscription();
        s.stream_hz = 0;
        session.Subscribe(s);
    }

    /// <summary>Starts the stream, for every viewer; rate: samples a second of an input.</summary>
    public void StartStream(double rate)
    {
        Connect();
        var (hz, bits) = session.StreamAt(rate, StreamBits);
        var s = new G4.Subscription();
        s.stream_hz = hz;
        s.stream_bits = bits;
        session.Subscribe(s);
    }

    /// <summary>Restarts the firmware.</summary>
    public void Restart()
    {
        Connect();
        session.Send(w => w.Restart());
        Thread.Sleep(200);
        session.Disconnect();
        left = true;
    }

    /// <summary>Restarts into the bootloader of the chip ( USB DFU ), to take a new firmware.</summary>
    public void Bootloader()
    {
        Connect();
        session.Send(w => w.Bootloader());
        Thread.Sleep(200);
        session.Disconnect();
        left = true;
    }

    // ------------------------------------------------------------------------------------------- the words

    public override string Extras => $"""
        ip <pins|all|none> [d=0-7|off]        inputs: what is taken, any set: ip a1,a3,b0   ip a0-a3   ip none d=all
        se mode=<pins> ...                    set: the same inside it; src= a pin, d0..d15, ch1 | ch2 ( 1st, 2nd input on )
        gn <pin> x1..x64                      gain: the amplifier of {Amplified(Chip)} ( se range1= range2= picks it too )
        pb <pin> <factor>                     probe: its switch on a pin, kept on this computer
        oc rated|core208|core240|converters     overclock: the clocks; a rate= above the rated one raises them by itself
        jn a1+b13 [a3+b14 ...] | off [confirm=yes]   join: wires fitted between pins, kept in the instrument ( up to
                                              {Chip.Converters} groups ); without confirm=yes it only says what it would do
        se gen= duty=                         set: square wave on {Chip.SquarePin}; wave=sine|triangle|saw|square|noise|dc|table|off
                                              with gen= ampl= offset= is the analog generator on {Chip.WavePin} ( up to 7 MHz )
        tl <file> [unit=v]                    table: one period of an arbitrary waveform ( 2..{Chip.Table} numbers ), then se wave=table gen=1k
        fo                                    force: a capture now, whatever the trigger says
        x / r                                 stop: hold the capture / run: go on
        sm <rate>|off                         stream: starts it for every viewer and the recorder / ends it
        rc <s> [rate=] [bits=8|12]            record: 12 bits to {Chip.Stream12 / 1000}k values/s over all inputs, 8 bits to {Chip.Stream8 / 1000}k
        sw from=100 to=100k [points=10] [in=a1] [out=a3] [gen=sine|square]     sweep: {Chip.WavePin} ( or {Chip.SquarePin} ) drives the circuit
        cb                                    calibration: the values of the converters
        bs <file>                             calibration: keeps it as text
        bl <file> [confirm=yes]               calibration: writes a kept one into the instrument's flash; without
                                              confirm=yes it only says so
        mn <s>                                monitor: what another program changes on the instrument
        rs / bo                               restart: the firmware anew / boot: into the USB bootloader
        fw <file> [serial=SN] [confirm=yes]     firmware: a new one ( {(Chip.Board == "STM32G474" ? "g474" : "g431")}.bin ) over USB at this computer;
                                              without confirm=yes: the image checked and what would happen; board={(Chip.Board == "STM32G474" ? "g474" : "g431")}
                                              where the board waits in its boot loader and no instrument is there
        """;

    public override bool Command(string name, IReadOnlyList<string> words, IReadOnlyDictionary<string, string> kv)
    {
        var typed = Codes.All.GetValueOrDefault(name, name); // the code, as it was typed
        string Word(int i, string what) => i < words.Count ? words[i] : throw new ScopeException($"{typed}: give {what}", "see h");
        void Only(params string[] keys)
        {
            foreach (var key in kv.Keys)
                if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                    throw new ScopeException($"{typed}: unknown word {key}=", "see h");
        }
        switch (name)
        {
            case "inputs":
                Only("d");
                Connect();
                Select(words.Count > 0 ? Chip.InputMask(string.Join(',', words)) : null, kv.TryGetValue("d", out var d) ? Chip.LineMask(d) : null);
                Console.WriteLine(State());
                return true;
            case "gain":
            {
                Only();
                var pin = Chip.Input(Word(0, "a pin"));
                var text = Word(1, "x1..x64").ToLowerInvariant().TrimStart('x');
                var gain = Array.IndexOf(["1", "2", "4", "8", "16", "32", "64"], text);
                SetGain(pin, gain >= 0 ? gain : throw new ScopeException($"bad gain {words[1]}", "x1 x2 x4 x8 x16 x32 x64"));
                Console.WriteLine(State());
                return true;
            }
            case "probe":
                Only();
                SetFactor(Chip.Input(Word(0, "a pin")), (int)Units.Parse(Word(1, "the factor").TrimStart('x'), 'n', "factor"));
                Console.WriteLine(State());
                return true;
            case "overclock":
                Only();
                SetClock((G4.Overclock)OneOf(Word(0, "the clocks").ToLowerInvariant(), Overclocks, "overclock"));
                Console.WriteLine(State());
                return true;
            case "join":
            {
                Word(0, "groups of pins, or off");
                uint[] wires = words is ["off" or "none"] ? [] : [.. words.Select(Chip.InputMask)];
                if (!FirmwareImage.ForGood(new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase), typed,
                        $"keeps in the flash of the instrument the wires between its pins: {(wires.Length == 0 ? "none" : string.Join(' ', words))}",
                        "wires that are not fitted as told give wrong volts and times", "u does not take it back; jn off takes them out"))
                    return true;
                Join(wires);
                Console.WriteLine(State());
                return true;
            }
            case "table":
            {
                Only("unit");
                var file = Word(0, "a file of numbers");
                if (!File.Exists(Scope.Local(file)))
                    throw new ScopeException($"no file {file}", "numbers separated by spaces, commas or lines");
                var volts = kv.TryGetValue("unit", out var unit) && (unit == "v" ? true : unit == "code" ? false : throw new ScopeException($"bad value unit={unit}", "unit=code|v"));
                Connect();
                var codes = File.ReadAllText(file).Split([' ', ',', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(w =>
                    double.TryParse(w, CultureInfo.InvariantCulture, out var x) ? (ushort)Math.Clamp(Math.Round(volts ? x / Vdda * 4095 : x), 0, 4095) :
                    throw new ScopeException($"not a number: {w}", "numbers separated by spaces, commas or lines")).ToArray();
                Table(codes);
                Console.WriteLine($"{codes.Length} values written; play them: se wave=table gen=1k");
                return true;
            }
            case "force":
                Only();
                Console.WriteLine(ForceNow());
                return true;
            case "stop" or "run":
                Only();
                Run(name == "run");
                Console.WriteLine(State());
                return true;
            case "stream":
                Only();
                if (Word(0, "a rate or off") == "off")
                    StopStream();
                else
                    StartStream(Units.Parse(words[0], 'f', "rate"));
                Console.WriteLine(State());
                return true;
            case "calibration":
                if (words is ["load", var kept, ..])
                {
                    if (!File.Exists(Scope.Local(kept)))
                        throw new ScopeException($"no file {kept}", "bs <file> writes one");
                    if (!FirmwareImage.ForGood(new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase), typed,
                            $"writes the calibration of {kept} into the flash of the instrument",
                            "a wrong calibration gives wrong volts", "u does not take it back; bs <file> keeps the present one first"))
                        return true;
                }
                else
                    Only();
                CalibrationWords(words);
                return true;
            case "monitor":
                Only();
                Monitoring(Units.Parse(Word(0, "the seconds"), 's', "seconds"), Console.WriteLine);
                return true;
            case "restart":
                if (!FirmwareImage.ForGood(new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase), typed, "the firmware restarts; the link is gone for some seconds", "settings not stored are lost, a recording or stream that runs ends"))
                    return true;
                Restart();
                Console.WriteLine("restarting");
                return true;
            case "boot":
                if (!FirmwareImage.ForGood(new Dictionary<string, string>(kv, StringComparer.OrdinalIgnoreCase), typed, "the board leaves its firmware for the USB bootloader ( DFU )",
                        "the instrument is gone from the program until a firmware is written ( fw board= ) or the person unplugs and plugs the board"))
                    return true;
                Bootloader();
                Console.WriteLine("in the USB bootloader ( DFU ): write a firmware, or unplug and plug the board - at the gateway's computer");
                return true;
            case "firmware":
                return FirmwareCommand(words, kv);
            default:
                return false;
        }
    }

    void CalibrationWords(IReadOnlyList<string> words)
    {
        Connect();
        var cal = Calibration;
        (string Name, float[]? Values)[] fields =
        [
            ("uv_per_code", cal?._uv_per_code), ("zero_code", cal?._zero_code),
            ("converter_offset", cal?._converter_offset), ("converter_gain", cal?._converter_gain),
        ];
        string Line((string Name, float[]? Values) f) => f.Name + " " + string.Join(' ', (f.Values ?? []).Select(x => x.ToString("R", CultureInfo.InvariantCulture)));
        switch (words.Count > 0 ? words[0] : "")
        {
            case "":
                Console.WriteLine("zero: not set, the defaults are used ( uv_per_code from VDDA, zero_code 0, converters as they are )");
                foreach (var f in fields)
                    Console.WriteLine(Line(f));
                Console.WriteLine("inputs in order: " + string.Join(' ', Chip.Names));
                break;
            case "save" when words.Count > 1:
                File.WriteAllLines(Scope.Local(words[1]), fields.Select(Line));
                Console.WriteLine($"saved to {words[1]}");
                break;
            case "load" when words.Count > 1:
            {
                if (!File.Exists(Scope.Local(words[1])))
                    throw new ScopeException($"no file {words[1]}", "bs <file> writes one");
                var read = new Dictionary<string, float[]>();
                foreach (var line in File.ReadAllLines(words[1]))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 0)
                        continue;
                    read[parts[0]] = [.. parts.Skip(1).Select(w => float.TryParse(w, CultureInfo.InvariantCulture, out var x) ? x :
                        throw new ScopeException($"not a number in {words[1]}: {w}"))];
                }
                foreach (var key in read.Keys)
                    if (!fields.Any(f => f.Name == key))
                        throw new ScopeException($"unknown line {key} in {words[1]}", "lines: " + string.Join(' ', fields.Select(f => f.Name)));
                WriteCalibration(read.GetValueOrDefault("uv_per_code"), read.GetValueOrDefault("zero_code"),
                    read.GetValueOrDefault("converter_offset"), read.GetValueOrDefault("converter_gain"));
                Console.WriteLine("written into the instrument");
                break;
            }
            default:
                throw new ScopeException("cb | bs <file> | bl <file>", "see h");
        }
    }

    // ------------------------------------------------------------------------------------------- the API, for `adhocscope ap`

    public override string ApiExtras => $"""

        The {Chip.Board} has more, using var g = Instrument.Open<{GetType().Name}>();
            g.Select(mask, lines);  g.SetGain(1, 2);  g.SetFactor(1, 10);  g.SetClock(...);  g.Join(...)
            g.Table(ushort[] codes);  g.WriteCalibration(...);  g.Run(false);  g.ForceNow();  g.StopStream();  g.Restart();  g.Monitoring(seconds, line => ...)
            // a call that writes into the instrument for good does it at once: no confirm here, ask the person first
            g.Identity  g.Calibration  g.Wiring  g.Horizontal  g.Trigger  g.Square  g.Wave  g.Subscription    // the packs as told
            g.TapeStart("name", seconds);  g.TapeStop();  g.Note("text");  g.Shown(wait)
            channels of a capture are named by pins: c["a1"], c.Measure("a3"), or ch1, ch2; lines c["d0"]; c.Lost after Record
        """;
}
