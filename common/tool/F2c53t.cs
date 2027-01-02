// The FNIRSI 2C53T behind a gateway, as scripts and the command line see it. Two inputs of 8 bits, records of 1024
// samples, no stream. A logic line is an input read above a threshold: the computer cuts it from the samples, the
// instrument keeps which inputs are read so ( InputKind ). The instrument answers every settings pack with the whole
// group as it is now, after its own limits, and a Problem follows where it did not take one. The captures go into the
// common format, as the web page writes them ( viewer/core/drivers/f2c53t.ts ).

using System.Globalization;
using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C53T_;
using L = org.unirail.AdHocScope.FNIRSI2C53TLink;
using On = org.unirail.AdHocScope.FNIRSI2C53TLink.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI2C53T;

namespace org.unirail.AdHocScope.FNIRSI2C53TLink
{
    public partial class Connection
    {
        internal global::AdHocScope.F2c53t? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class F2c53t : Gated
    {
        const int Record1024 = F.RECORD;
        const int Columns = 320;                        // of the screen of the instrument: where the trigger point is
        const int StockColumnMin = 8, StockColumnMax = 312;
        const int ColumnMin = -57184, ColumnMax = 1008; // own FPGA design: the trigger may stand far off the screen
        const double Lowest = 0.1, Highest = 25_000;    // of the generator, Hz
        const double LogicVolts = 1.65, LogicSwing = 0.5; // a 3.3 V line: its middle, the least swing that tells its own

        readonly object gate = new();                   // what was received, and who waits for it
        readonly Queue<F.Frame> frames = new();
        readonly Dictionary<int, int> heard = [];       // how many packs of each id came
        readonly List<F.Problem.Code> problems = [];
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        bool stale;                                     // the next frame may hold samples of the former settings
        bool shot;                                      // the one capture of trig=single has been taken
        uint captures;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public F.Info? Identity { get; private set; }
        public F.Health? Supply { get; private set; }
        public F.FirmwareSlots? Slots { get; private set; }
        public F.Horizontal Horizontal { get; private set; }
        public F.Trigger Trigger { get; private set; }
        public F.Generator Generator { get; private set; }
        /// <summary>The frequency the generator hardware really plays, Hz.</summary>
        public double MadeHz { get; private set; }
        public F.Meter Meter { get; private set; }
        public F.Panel Panel { get; private set; }
        public F.Backlight Backlight { get; private set; }
        public Packs.MeterSubscription Subscription { get; private set; }
        readonly F.Vertical[] vertical = new F.Vertical[2];
        /// <summary>An input as the instrument told it last, 0 is CH1.</summary>
        public F.Vertical Vertical(int channel) => vertical[channel];

        public F2c53t(string? gateway = null) : base(gateway ?? "") => manual = ReadThresholds();

        public override string Where
        {
            get
            {
                Connect();
                return $"FNIRSI 2C53T, firmware \"{Identity!.build}\", through the gateway at {gateway}";
            }
        }

        static readonly string[] Waves = ["sine", "square", "triangle", "saw", "fullwave", "halfwave", "pulse", "noise", "custom"]; // of Waveform
        static readonly string[] Acquires = ["sample", "peak", "avg"]; // of AcquireMode
        static readonly string[] TriggerModes = ["auto", "normal", "single"];

        static readonly Profile Board = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1", "ch2"], Analog = "two inputs, 8 bit", Lines = ["d0", "d1"],
            LinesAre = "d0 = ch1 and d1 = ch2 read above a threshold ( mode=logic, logic=on, src=d0 ), not separate inputs",
            VoltsDiv = [.. Constants.INPUT_RANGE_UV.Select(uv => uv / 8e6)], Ranges = true,
            TimeDiv = [.. Constants.PS_PER_DIV.Distinct().Select(ps => ps * 1e-12)],
            Couplings = ["dc", "ac"], Probes = [1, 10], Acquires = Acquires,
            Generators = [new GeneratorProfile("GEN", Waves, Lowest, Highest, Constants.GEN_MIN_AMPLITUDE_MV / 1000.0, Constants.GEN_MAX_AMPLITUDE_MV / 1000.0,
                Offset: true, Table: F.GEN_TABLE)],
            MaxRate = Constants.MAX_RATE_HZ, MaxStream = 0, MaxLength = Record1024,
        };

        static readonly Profile Stock = Board with { Acquires = ["sample"] }; // the stock FPGA design has no peak, no average

        public override Profile Profile => Identity is { own_fpga: false } ? Stock : Board;

        public override Limits Limits
        {
            get
            {
                Connect();
                var top = Rates.Max();
                return new Limits
                {
                    Analog = 2, LogicLines = 2, Generator = true, Stream = false,
                    MaxRate = top, MaxRateBoth = top, MaxRateLogic = top,
                    MaxLength = Record1024, MaxLengthBoth = Record1024, MaxLengthLogic = Record1024,
                };
            }
        }

        // ------------------------------------------------------------------------------------------- the link

        static F2c53t()
        {
            On.FNIRSI2C53T_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.FNIRSI2C53T_Health.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Supply = p);
            On.FNIRSI2C53T_FirmwareSlots.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Slots = p);
            On.FNIRSI2C53T_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.FNIRSI2C53T_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.vertical[(int)p.channel] = p);
            On.FNIRSI2C53T_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.FNIRSI2C53T_Meter.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Meter = p);
            On.FNIRSI2C53T_Panel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Panel = p);
            On.FNIRSI2C53T_Backlight.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Backlight = p);
            On.MeterSubscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.FNIRSI2C53T_Generator.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz32(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => (o.Generator, o.MadeHz) = (p, mhz / 1000.0));
            };
            On.FNIRSI2C53T_Frame.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (o.frames.Count == 4)
                    o.frames.Dequeue(); // a reader slower than the instrument gets the newest
                o.frames.Enqueue(p);
                o.framed?.Invoke(p);
            });
            RegisterCommands();
            RegisterMeter();
        }

        void Heard(int id, Action<F2c53t> keep)
        {
            lock (gate)
            {
                keep(this);
                heard[id] = heard.GetValueOrDefault(id) + 1;
                Monitor.PulseAll(gate);
            }
        }

        int Count(int id)
        {
            lock (gate)
                return heard.GetValueOrDefault(id);
        }

        /// <summary>Waits until done() is true; false: not within the time.</summary>
        bool Wait(Func<bool> done, double milliseconds)
        {
            var until = Environment.TickCount64 + (long)milliseconds;
            lock (gate)
                while (!done())
                {
                    Busy.Halt();
                    if (broken != null)
                        throw new ScopeException("link: " + broken, Again);
                    var left = until - Environment.TickCount64;
                    if (left <= 0)
                        return false;
                    Monitor.Wait(gate, (int)Math.Min(left, 100));
                }
            return true;
        }

        const string Again = "look whether the gateway runs and has the instrument, then repeat";

        void Broken(string why)
        {
            lock (gate)
            {
                broken = why;
                Monitor.PulseAll(gate);
            }
        }

        bool Open => link is { IsOpen: true } && broken == null;

        void Connect()
        {
            if (Open)
                return;
            Leave();
            broken = null;
            var pipe = new GatewayPipe(gateway, "/i");
            try
            {
                var id = pipe.Greeting();
                if (id != new L.Connection().id)
                    throw new ScopeException($"the instrument of the gateway is not the {Board.Instrument} ( link {id} )", "start the command again");
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
            var cable = new Link(pipe, Broken);
            connection = new L.Connection { Owner = this };
            connection.External(cable);
            cable.Start();
            link = cable;
            Identity = null;
            Refresh(3000);
        }

        public override bool Lost => connection != null && !Open;

        protected override void Leave()
        {
            var was = link;
            link = null;
            was?.Dispose();
        }

        bool Gone(int since) => problems.IndexOf(F.Problem.Code.NoInstrument, since) >= 0;

        /// <summary>Info, Health, every settings group and the Subscription, once.</summary>
        public void Refresh(double milliseconds = 2000)
        {
            Connect();
            int told, told2, horizontal, trigger, verticals;
            lock (gate)
                (told, told2, horizontal, trigger, verticals) = (problems.Count, heard.GetValueOrDefault(Packs.MeterSubscription.__id_),
                    heard.GetValueOrDefault(F.Horizontal.__id_), heard.GetValueOrDefault(F.Trigger.__id_), heard.GetValueOrDefault(F.Vertical.__id_));
            Send(c => L.Actor0.Start.send_GetState(c));
            // a subscription pack with nothing in it changes nothing and is answered after all of the state
            var nothing = new Packs.MeterSubscription();
            Send(c => L.Actor0.Start.send(nothing, c));
            var all = Wait(() => Gone(told) || Identity != null &&
                                 heard.GetValueOrDefault(Packs.MeterSubscription.__id_) > told2 && heard.GetValueOrDefault(F.Horizontal.__id_) > horizontal &&
                                 heard.GetValueOrDefault(F.Trigger.__id_) > trigger && heard.GetValueOrDefault(F.Vertical.__id_) >= verticals + 2, milliseconds);
            lock (gate)
                if (Gone(told))
                    throw new ScopeException("the gateway has no instrument", "switch it on and connect it to the gateway's computer");
            if (!all)
                throw new ScopeException("no answer from the instrument", Again);
        }

        void Send(Func<L.Connection, bool> send)
        {
            var until = Environment.TickCount64 + 1000;
            while (!send(connection!)) // the send queue is full
            {
                if (link is not { IsOpen: true } || Environment.TickCount64 > until)
                    throw new ScopeException("link: " + (broken ?? "nothing is sent"), Again);
                Thread.Sleep(2);
            }
        }

        static string Why(F.Problem.Code code) => code switch
        {
            F.Problem.Code.Busy => "the instrument does another action now",
            F.Problem.Code.Unsupported => "this build of the firmware, or this FPGA design, cannot do it",
            F.Problem.Code.Rejected => "the hardware did not take the setting and keeps the old one",
            F.Problem.Code.SaveFailed => "the settings could not be stored",
            F.Problem.Code.NoInstrument => "the gateway has no instrument",
            F.Problem.Code.FlashError => "the flash of the instrument failed",
            F.Problem.Code.ZeroFailed => "the zero was not measured: a signal or a voltage is on an input, a key was pressed, " +
                                         "or it could not be stored; short both probes to their ground clips and run zr again",
            _ => $"the instrument refuses: {code}",
        };

        // A settings pack starts with every field absent: only those set are changed. The answer is the whole group.

        /// <summary>Sends a settings group, waits for the group as the instrument took it; throws what it refused.</summary>
        void Ask(int id, Func<L.Connection, bool> send) => Setting(() =>
        {
            Connect();
            int before, told;
            lock (gate)
                (before, told) = (heard.GetValueOrDefault(id), problems.Count);
            Send(send);
            if (!Wait(() => heard.GetValueOrDefault(id) > before || problems.Count > told, 2000))
                throw new ScopeException("the instrument does not answer", Again);
            // a Problem follows the group it speaks of at once
            if (Wait(() => problems.Count > told, 50))
                throw new ScopeException(Why(problems[^1]), "see: s");
        });

        /// <summary>Forgets the frames taken before the settings changed.</summary>
        void Changed()
        {
            lock (gate)
            {
                frames.Clear();
                stale = true;
            }
        }

        public void Change(F.Horizontal p)
        {
            Ask(F.Horizontal.__id_, c => L.Actor0.Start.send(p, c));
            Changed();
        }

        public void Change(F.Vertical p)
        {
            Ask(F.Vertical.__id_, c => L.Actor0.Start.send(p, c));
            // an input switched off takes the trigger source along, and the instrument tells only what was asked: it looks
            // for such changes every 10 ms
            Thread.Sleep(30);
            Refresh();
            Changed();
        }

        public void Change(F.Trigger p)
        {
            Ask(F.Trigger.__id_, c => L.Actor0.Start.send(p, c));
            shot = false;
            Changed();
        }

        public void Change(F.Generator p)
        {
            Ask(F.Generator.__id_, c => L.Actor0.Start.send(p, 0, c)); // what the hardware makes is the instrument's to tell
            Thread.Sleep(20); // the output settles
            Changed();
        }

        public void Change(F.Panel p)
        {
            Ask(F.Panel.__id_, c => L.Actor0.Start.send(p, c));
            Changed();
        }

        /// <summary>What the instrument is to send by itself; only the fields set change.</summary>
        public void Subscribe(Packs.MeterSubscription p) => Ask(Packs.MeterSubscription.__id_, c => L.Actor0.Start.send(p, c));

        /// <summary>Which screen the instrument shows: captures come from the oscilloscope one, readings from the meter's.</summary>
        void Screen(F.DeviceMode mode)
        {
            Connect();
            if (!Panel.mode_hasValue || Panel.mode != mode)
                Change(new F.Panel { mode = mode });
        }

        // ------------------------------------------------------------------------------------------- volts

        float Calibrated(int channel, int range)
        {
            var list = channel == 0 ? Identity?._ch1_volts_per_code : Identity?._ch2_volts_per_code;
            return list != null && range < list.Count ? list[range] : 0;
        }

        /// <summary>Volts of one ADC code at the connector; where the range is not calibrated, of the nominal span.</summary>
        double PerCode(int channel, int range) => Calibrated(channel, range) is var per and > 0 ? per : Constants.INPUT_RANGE_UV[range] / 256e6;

        static int FactorOf(Packs.Probe probe) => probe == Packs.Probe.X10 ? 10 : 1;

        /// <summary>Volts at the probe tip of one code of an input, at its present settings.</summary>
        double Step(int channel) => PerCode(channel, vertical[channel].Range) * FactorOf(vertical[channel].probe);

        int Watched => Trigger.source == Packs.TwoChannels.CH2 ? 1 : 0;

        // The code of 0 V differs from channel to channel, from range to range and from unit to unit: the instrument
        // measures it ( zr ) and tells it, per range in Info and per capture in Scale. Never measured: the nominal 128.

        /// <summary>The zero of a range as the instrument measured it, ADC codes; null - never measured.</summary>
        double? Measured(int channel, int range)
        {
            var list = channel == 0 ? Identity?._ch1_zero : Identity?._ch2_zero;
            return list != null && range < list.Count && list[range] > 0 ? list[range] / 16.0 : null;
        }

        /// <summary>The code of 0 V of an input on a range.</summary>
        double Zero(int channel, int range) => Measured(channel, range) ?? F.ADC_CENTER;

        /// <summary>The code of 0 V of an input at its present range.</summary>
        double Zero(int channel) => Zero(channel, vertical[channel].Range);

        double LevelVolts() => (Trigger.level / 16.0 - Zero(Watched)) * Step(Watched);

        /// <summary>The narrowest range that holds a signal of these volts at the probe tip.</summary>
        int RangeFor(int channel, double min, double max, Packs.Probe probe)
        {
            for (var r = 0; r < F.RANGES; r++)
            {
                var step = PerCode(channel, r) * FactorOf(probe);
                var zero = Zero(channel, r);
                if (max <= (F.CLIP_HIGH - zero - 4) * step && min >= (F.CLIP_LOW - zero + 4) * step)
                    return r;
            }
            return F.RANGES - 1;
        }

        // ------------------------------------------------------------------------------------------- the time bases

        /// <summary>Samples a second of every time base code; 0 - unknown.</summary>
        double[] Rates
        {
            get
            {
                Connect();
                if (Identity?._sample_rate_hz is { Count: > 0 } told && told.Any(r => r > 0))
                    return [.. told.Select(x => (double)x)];
                return [.. Constants.PS_PER_DIV.Select(ps => F.SAMPLES_PER_DIV / (ps * 1e-12))];
            }
        }

        double RateNow()
        {
            var rates = Rates;
            return Horizontal.time_base < rates.Length ? rates[Horizontal.time_base] : 0;
        }

        /// <summary>The time base code of a rate: the nearest one; atMost: the fastest that is not faster.</summary>
        int TimeBase(double rate, bool atMost)
        {
            var rates = Rates;
            var best = -1;
            var miss = double.PositiveInfinity;
            for (var code = 0; code < rates.Length; code++)
            {
                if (rates[code] <= 0 || atMost && rates[code] > rate * 1.000001)
                    continue;
                var d = Math.Abs(Math.Log(rates[code] / rate));
                if (d <= miss + 1e-9) // of equal rates the last code
                    (best, miss) = (code, d);
            }
            if (best >= 0)
                return best;
            for (var code = rates.Length - 1; code >= 0; code--)
                if (rates[code] > 0)
                    return code; // the slowest there is
            throw new ScopeException("the instrument knows no sample rate", "see: in");
        }

        // ------------------------------------------------------------------------------------------- logic lines

        // a threshold set by hand is the computer's to know: it is kept beside the captures
        readonly double?[] manual;
        static string ThresholdFile => Path.Combine(Folder, "thresholds");

        static double?[] ReadThresholds()
        {
            var words = File.Exists(ThresholdFile) ? File.ReadAllText(ThresholdFile).Split(' ') : [];
            double? At(int i) => i < words.Length && double.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
            return [At(0), At(1)];
        }

        /// <summary>Where a logic line ( 0: d0 = ch1, 1: d1 = ch2 ) is cut, volts at the probe tip; null - the middle of its swing.</summary>
        public void Threshold(int line, double? volts)
        {
            manual[line] = volts;
            Directory.CreateDirectory(Folder);
            File.WriteAllText(ThresholdFile, string.Join(' ', manual.Select(t => t?.ToString(CultureInfo.InvariantCulture) ?? "auto")));
        }

        string ThresholdText(int line) => manual[line] is { } v ? Units.Volts(v) : "auto";

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static string OnOff(bool on) => on ? "on" : "off";

        public override string Info()
        {
            Refresh();
            var i = Identity!;
            var rates = string.Join(' ', Rates.Where(r => r > 0).Distinct().Select(r => Units.Si(r, "S/s", 3)));
            string Ranges(int channel) => string.Join(' ', Enumerable.Range(0, F.RANGES).Select(r =>
                Calibrated(channel, r) is var per && per > 0 ? Units.Si(per * F.CODES_PER_DIV, "V", 2) : "?"));
            return $"""
                {Where}
                captures: {(i.captures ? "yes" : "NO ( this build takes no live captures )")}; FPGA: {(i.own_fpga ? "own design ( peak, average, off-screen trigger )" : "stock design ( no peak, no average )")}; spectrum views: {OnOff(i.spectrum)}
                {SupplyText()}
                rates: {rates}
                V/div ch1: {Ranges(0)}
                V/div ch2: {Ranges(1)}
                {ZeroText()}
                {SlotsText()}
                {Profile}
                """;
        }

        string ZeroText()
        {
            var missing = Enumerable.Range(0, 2).SelectMany(c => Enumerable.Range(0, F.RANGES).Where(r => Measured(c, r) == null)).Count();
            return missing == 0 ? "zero: measured on every range" :
                $"zero: NOT measured: 0 V is taken at code {F.ADC_CENTER} and DC levels can be wrong by volts; short both probes, then zr";
        }

        string SupplyText()
        {
            if (Supply is not { } h)
                return "supply: not told";
            return $"battery {Units.Fixed((double)(decimal)h.battery, 3)}V {h.battery_percent}%{(h.charging ? " charging" : "")}{(h.critical ? " CRITICAL" : "")}, usb stalls={h.usb_stalls} heals={h.usb_heals}";
        }

        string SlotsText()
        {
            if (Slots is not { } s)
                return "firmware slots: not told";
            static string One(uint size, uint crc) => size == 0 ? "empty" : $"{size} bytes crc={crc:x8}";
            return $"firmware slots: A {One(s.size_a, s.crc_a)}, B {One(s.size_b, s.crc_b)}";
        }

        string InputText(int channel)
        {
            var v = vertical[channel];
            var logic = v.input == F.InputKind.Logic;
            var calibrated = Calibrated(channel, v.Range) > 0;
            return $"ch{channel + 1} {OnOff(v.enabled)} range{channel + 1}={Units.Volts(Step(channel) * F.CODES_PER_DIV * 8)} ( {Units.Si(Step(channel) * F.CODES_PER_DIV, "V", 2)}/div{(calibrated ? "" : ", not calibrated: nominal")}, range={v.Range} ) " +
                   $"coupling{channel + 1}={(v.coupling == Packs.CouplingDcAc.AC ? "ac" : "dc")} probe{channel + 1}={FactorOf(v.probe)}{(Measured(channel, v.Range) == null ? " ( zero not measured, see zr )" : "")}{(logic ? $" LOGIC d{channel} threshold={ThresholdText(channel)}" : "")}";
        }

        public override string State()
        {
            Refresh();
            return Settings();
        }

        /// <summary>The settings as the instrument told them last.</summary>
        string Settings()
        {
            var h = Horizontal;
            var t = Trigger;
            var g = Generator;
            var rate = RateNow();
            var lines = vertical[0].input == F.InputKind.Logic || vertical[1].input == F.InputKind.Logic;
            var mode = vertical[0].enabled ? vertical[1].enabled ? "both" : "one" : vertical[1].enabled ? "ch2" : "off";
            var source = Watched;
            var hz = (double)(decimal)new Packs.Hertz(g.frequency_hz);
            double amplitude = (double)(decimal)new Packs.GeneratorVolts(g.amplitude_v), offset = (double)(decimal)new Packs.GeneratorVolts(g.offset_v);
            var wave = (int)g.waveform < Waves.Length ? Waves[(int)g.waveform] : g.waveform.ToString();
            var generator = g.on
                ? $"gen wave={wave} {Units.Si(hz, "Hz", 6)} ( made {Units.Si(MadeHz, "Hz", 7)} ) ampl={Units.Volts(amplitude)}pp offset={Units.Volts(offset)} duty={g.duty_percent}%"
                : $"gen off ( wave={wave} {Units.Si(hz, "Hz", 6)} {Units.Volts(amplitude)}pp )";
            return $"""
                mode={mode}{(lines ? " logic=on" : "")} acq={Acquires[(int)h.acquire]} rate={Units.Si(rate, "Hz")} len={Record1024} span={Units.Si(Record1024 / rate, "s", 3)} trigger-column={h.trigger_column} screen={Panel.mode.ToString().ToLowerInvariant()}
                {InputText(0)}
                {InputText(1)}
                trig={TriggerModes[(int)t.mode]} src={(vertical[source].input == F.InputKind.Logic ? "d" + source : "ch" + (source + 1))} edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")} level={Units.Volts(LevelVolts())}{(t.running ? "" : " STOPPED")}
                {generator}
                meter {ModeName(Meter.mode)} view={Meter.view.ToString().ToLowerInvariant()} hold={OnOff(Meter.hold)} rel={OnOff(Meter.relative)}
                """;
        }

        // ------------------------------------------------------------------------------------------- settings

        protected override void Apply(Setup s)
        {
            Connect();
            var source = s.Source?.ToLowerInvariant();
            if (source != null && source is not ("ch1" or "ch2" or "d0" or "d1"))
                throw new ScopeException($"bad value src={source}", "src is ch1|ch2|d0|d1 ( d0 is ch1 as a logic line, d1 is ch2 )");
            var mode = s.Mode?.ToLowerInvariant();
            if (mode != null)
                OneOf(mode, ["one", "ch2", "both", "logic"], "mode");
            if (s.Hysteresis != null && s.Level == null)
                throw new ScopeException("this instrument has no trigger hysteresis setting", "se level= only");

            // the instrument keeps the level in codes of the converter: it is told again if the range under it changes
            var volts = LevelVolts();

            // the two inputs
            for (var channel = 0; channel < 2; channel++)
            {
                var now = vertical[channel];
                bool? enabled = mode switch { "one" => channel == 0, "ch2" => channel == 1, "both" or "logic" => true, _ => null };
                F.InputKind? input = mode == "logic" || s.Logic == true || source == "d" + channel ? F.InputKind.Logic :
                    mode != null || s.Logic == false ? F.InputKind.Analog : null;
                if (source == "ch" + (channel + 1) || source == "d" + channel)
                    enabled = true;
                var coupling = channel == 0 ? s.Coupling1 : s.Coupling2;
                var probe = channel == 0 ? s.Probe1 : s.Probe2;
                var range = channel == 0 ? s.Range1 : s.Range2;
                if (probe is not (null or 1 or 10))
                    throw new ScopeException($"bad value probe{channel + 1}={probe}", "1 or 10");
                Packs.Probe? switched = probe == 10 ? Packs.Probe.X10 : probe == 1 ? Packs.Probe.X1 : null;

                var v = new F.Vertical { channel = (Packs.TwoChannels)channel };
                var changed = false;
                if (enabled is { } on && on != now.enabled)
                    (v.enabled, changed) = (on, true);
                if (input is { } kind && kind != now.input)
                    (v.input, changed) = (kind, true);
                if (coupling != null)
                    (v.coupling, changed) = (OneOf(coupling, ["dc", "ac"], "coupling" + (channel + 1)) == 1 ? Packs.CouplingDcAc.AC : Packs.CouplingDcAc.DC, true);
                if (switched is { } probed)
                    (v.probe, changed) = (probed, true);
                if (range is { } full)
                    (v.Range, changed) = ((byte)RangeFor(channel, -full / 2, full / 2, switched ?? now.probe), true); // the volts from end to end
                else if (input == F.InputKind.Logic && now.input != input)
                    (v.Range, changed) = ((byte)RangeFor(channel, 0, 3.4, switched ?? now.probe), true); // a line of 3.3 V must fit
                if (changed)
                    Change(v);
            }

            // the time base
            var h = new F.Horizontal();
            var turned = false;
            if (s.Length > Record1024)
                throw new ScopeException($"len={s.Length}: a capture of this instrument is {Record1024} samples", "take a slower rate for a longer time");
            if (s.Rate != null && s.Span != null)
                throw new ScopeException("give rate= or span=, not both", $"the record is always {Record1024} samples");
            if (s.Rate is { } rate)
                (h.time_base, turned) = ((byte)TimeBase(Math.Max(1, rate), false), true);
            if (s.Span is { } span)
            {
                if (span <= 0)
                    throw new ScopeException("bad value span", "span is a time, e.g. 10ms");
                (h.time_base, turned) = ((byte)TimeBase(Record1024 / span, true), true);
            }
            if (s.Acquire != null)
            {
                var acquire = OneOf(s.Acquire, Acquires, "acq");
                if (acquire != 0 && Identity is { own_fpga: false })
                    throw new ScopeException($"acq={s.Acquire}: the stock FPGA design of this instrument has no peak and no average", "acq=sample");
                (h.acquire, turned) = ((F.AcquireMode)acquire, true);
            }
            if (s.Pretrigger is { } pre)
            {
                // the column of the screen says where in the record the trigger is: column 160 is its middle
                var column = (int)Math.Round(Math.Clamp(pre, 0, 100) * Record1024 / 100) - (Record1024 / 2 - Columns / 2);
                (h.trigger_column, turned) = (Identity is { own_fpga: false } ? Math.Clamp(column, StockColumnMin, StockColumnMax) : Math.Clamp(column, ColumnMin, ColumnMax), true);
            }
            if (turned)
                Change(h);

            // the trigger
            var t = new F.Trigger();
            turned = false;
            if (s.Trigger != null)
            {
                t.mode = (Packs.BasicTriggerMode)OneOf(s.Trigger, TriggerModes, "trig");
                t.running = true;
                turned = true;
            }
            if (s.Edge != null)
                (t.edge, turned) = ((Packs.Edge)OneOf(s.Edge, ["rise", "fall"], "edge"), true);
            if (source != null)
                (t.source, turned) = (source is "ch2" or "d1" ? Packs.TwoChannels.CH2 : Packs.TwoChannels.CH1, true);
            var watched = source != null ? source is "ch2" or "d1" ? 1 : 0 : Watched;
            var level = s.Level;
            if (level == null && source is ['d', _])
                level = manual[watched] ?? LogicVolts; // a trigger on a logic line stands at its threshold
            if (level is { } asked)
            {
                var step = Step(watched);
                var zero = Zero(watched);
                var code = Math.Round((asked / step + zero) * 16);
                if (code is < F.LEVEL_MIN or > F.LEVEL_MAX)
                    throw new ScopeException($"level={Units.Volts(asked)} is outside the input, {Units.Volts((F.LEVEL_MIN / 16.0 - zero) * step)}..{Units.Volts((F.LEVEL_MAX / 16.0 - zero) * step)}",
                        "give a level inside it, take a wider range, or level=mid");
                (t.level, turned) = ((ushort)code, true);
            }
            else if (source == null && Math.Abs(LevelVolts() - volts) > Step(watched))
                (t.level, turned) = ((ushort)Math.Clamp(Math.Round((volts / Step(watched) + Zero(watched)) * 16), F.LEVEL_MIN, F.LEVEL_MAX), true);
            if (turned)
                Change(t);

            // the generator
            if (s.Gen == null && s.Duty == null && s.Wave == null && s.Amplitude == null && s.Offset == null)
                return;
            var g = new F.Generator();
            if (s.Wave == "off")
                g.on = false;
            else if (s.Wave != null)
                (g.waveform, g.on) = ((F.Waveform)OneOf(s.Wave, Waves, "wave"), true);
            if (s.Gen is { } hz)
            {
                if (hz != 0 && hz is < Lowest or > Highest)
                    throw new ScopeException($"gen={Units.Si(hz, "Hz")} is outside the generator", "0.1Hz .. 25kHz, or off");
                g.on = hz > 0;
                if (hz > 0)
                    g.frequency_hz = (Packs.Hertz)Math.Round((decimal)hz, 1); // 0.1 Hz steps
            }
            if (s.Duty is { } duty)
                g.duty_percent = duty is >= 10 and <= 90 ? (byte)Math.Round(duty) : throw new ScopeException($"duty={duty} is outside the generator", "10 .. 90 %");
            if (s.Amplitude is { } peak)
                g.amplitude_v = peak is >= 0 and <= 3.3 ? (Packs.GeneratorVolts)Math.Round((decimal)peak, 2) :
                    throw new ScopeException($"ampl={peak} is outside the generator", "0 .. 3.3 V peak to peak");
            if (s.Offset is { } centre)
                g.offset_v = centre is >= -3.3 and <= 3.3 ? (Packs.GeneratorVolts)Math.Round((decimal)centre, 2) :
                    throw new ScopeException($"offset={centre} is outside the generator", "-3.3 .. 3.3 V");
            Change(g);
            // the other waves are built without a duty, and the instrument takes it without a word
            if (s.Duty != null && Generator.waveform is var made && made is not (F.Waveform.Square or F.Waveform.Pulse))
                Console.WriteLine($"NOTE: duty= acts on square and pulse only: wave={((int)made < Waves.Length ? Waves[(int)made] : made.ToString())} does not change by it, it is kept for those");
        }

        // ------------------------------------------------------------------------------------------- auto setup

        /// <summary>
        /// Finds the range, the frequency, the level and a time base, takes a capture. source: ch1, ch2, both or a logic
        /// line d0, d1. A record is only 1024 samples of 8 bits, so a period is counted only when the signal is several
        /// codes high, and the window is set to four periods.
        /// </summary>
        public override Capture Auto(string source = "ch1")
        {
            source = source.Trim().ToLowerInvariant();
            if (source.StartsWith('d'))
                return base.Auto(source); // logic lines: the common search fits
            var both = source is "both" or "ch1+2";
            if (!both && source is not ("" or "ch1" or "ch2"))
                throw new ScopeException($"a: no source {source}", "a ch1|ch2|both|d0|d1");
            var watched = source == "ch2" ? "ch2" : "ch1";
            var channel = watched == "ch2" ? 1 : 0;
            // 41 ms in the window: the range is found on anything from tens of hertz up
            Set(new() { Mode = both ? "both" : watched == "ch2" ? "ch2" : "one", Trigger = "auto", Source = watched, Edge = "rise", Pretrigger = 50, Rate = 25_000 });
            Widest(channel);
            if (both)
                Widest(1);

            double? frequency = null;
            foreach (var rate in new[] { 125e6, 5e6, 250e3, 10e3, 500 }) // the fastest first: a slow one would alias
            {
                Set(new() { Rate = rate });
                var c = Take(2 + Window / 1000) ?? Force();
                var found = c.Channels.Find(x => x.Name == watched);
                if (found == null)
                    break;
                var (low, high) = Measure.Range(found.Volts);
                var code = (float)((found.High - found.Low) / (F.CLIP_HIGH - F.CLIP_LOW));
                if (high - low < 8 * code)
                    continue;
                var rises = Measure.Crossings(found.Volts, (low + high) / 2, Math.Max((high - low) / 4, 3 * code));
                if (rises.Count < 3)
                    continue;
                frequency = c.Rate * (rises.Count - 1) / (rises[^1] - rises[0]);
                break;
            }
            Set(new() { Rate = frequency is { } f ? Math.Min(Rates.Max(), f * Record1024 / 4) : 250_000 });
            if (frequency != null)
            {
                // the range again, now with four periods in the window: the slow time base of the first search can show a
                // signal near its own rate as a small one
                Widest(channel);
                var v = (Take(3 + Window / 1000) ?? Force())[watched];
                var (low, high) = Measure.Range(v);
                Set(new() { Level = (low + high) / 2 });
            }
            return Keep(Take(3 + Window / 1000) ?? Force());
        }

        /// <summary>The range of an input: of eight bits a small signal is not seen on a wide one.</summary>
        protected override void Widest(int channel)
        {
            var best = F.RANGES - 1;
            for (var range = F.RANGES - 1; range >= 0; range--)
            {
                SetRange(channel, range);
                var c = Force();
                var found = c.Channels.Find(x => x.Name == "ch" + (channel + 1));
                if (found == null)
                    return;
                var (min, max) = Measure.Range(found.Volts);
                var step = (found.High - found.Low) / (F.CLIP_HIGH - F.CLIP_LOW);
                if (min <= found.Low + 2 * step || max >= found.High - 2 * step)
                    break; // it touches a rail: the range before holds it
                best = range;
                if (max - min > 60 * step)
                    break; // well seen
            }
            SetRange(channel, best);
        }

        void SetRange(int channel, int range)
        {
            if (vertical[channel].Range != range)
                Change(new F.Vertical { channel = (Packs.TwoChannels)channel, Range = (byte)range });
        }

        public override SweepPoint[] Sweep(double from, double to, int points = 10, string input = "ch1", string output = "ch2")
        {
            if (to == 100_000)
                to = Highest; // the command's end when none is given: this generator ends earlier
            if (from < Lowest || to > Highest)
                throw new ScopeException($"the generator goes from {Units.Si(Lowest, "Hz")} to {Units.Si(Highest, "Hz")}", "for example sw from=100 to=25k");
            return base.Sweep(from, to, points, input, output);
        }

        // ------------------------------------------------------------------------------------------- captures

        /// <summary>The instrument sends frames. Once on they stay on: other viewers may watch them.</summary>
        void Frames()
        {
            Screen(F.DeviceMode.Scope);
            if (Identity is { captures: false })
                throw new ScopeException("this build of the firmware takes no live captures", "see: in");
            if (Subscription.frames_hasValue && Subscription.frames)
                return;
            Changed();
            Subscribe(new() { frames = true, settings = true }); // its keys change the settings: they are followed
        }

        // a watch: the instrument must run, a stopped one would give nothing but the capture it holds
        protected override IDisposable? Series()
        {
            Connect();
            if (!Trigger.running)
                Change(new F.Trigger { running = true });
            Frames();
            return null;
        }

        double Window => 1000.0 * Record1024 / Math.Max(1, RateNow()); // ms

        /// <summary>
        /// The next frame. held: the acquisition is stopped, the one on the screen is what is asked for. triggered: frames
        /// without a trigger do not count. The first frame after a change may hold samples of the former settings.
        /// </summary>
        F.Frame? Next(double milliseconds, bool held, bool triggered)
        {
            var end = Environment.TickCount64 + (long)milliseconds;
            while (Wait(() => frames.Count > 0, Math.Max(0, end - Environment.TickCount64)))
            {
                F.Frame f;
                bool old;
                lock (gate)
                    (f, old, stale) = (frames.Dequeue(), stale, false);
                if (f.acquisition == null || !f.ch1_hasValue && !f.ch2_hasValue)
                    continue;
                if (held)
                    return f;
                var fired = f.acquisition.trigger_index_hasValue;
                if (old && !(Trigger.mode == Packs.BasicTriggerMode.Single && fired)) // a single shot that has fired stays: it is the one
                    continue;
                if (triggered && !fired)
                    continue;
                return f;
            }
            return null;
        }

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            var single = Trigger.mode == Packs.BasicTriggerMode.Single;
            if (single && shot)
                Change(new F.Trigger { running = true }); // one more
            Frames();
            if (!single)
                lock (gate)
                    frames.Clear();
            if (!Trigger.running)
            {
                // a stopped instrument sends the capture it holds when it is subscribed to, not again by itself
                lock (gate)
                    frames.Clear();
                Subscribe(new() { frames = true });
            }
            if (Next(waitSeconds * 1000 + Window * 2 + 500, !Trigger.running, Trigger.mode != Packs.BasicTriggerMode.Auto) is not { } f)
                return null;
            shot = single;
            return ToCapture(f);
        }

        protected override Capture Force()
        {
            Connect();
            var (mode, running) = (Trigger.mode, Trigger.running);
            var forced = mode != Packs.BasicTriggerMode.Auto || !running;
            if (forced)
                Change(new F.Trigger { mode = Packs.BasicTriggerMode.Auto, running = true });
            try
            {
                Frames();
                lock (gate)
                    frames.Clear();
                var f = Next(2000 + Window * 3, false, false) ??
                        throw new ScopeException("no capture from the instrument", "switch an input on ( se mode=one ), see s");
                return ToCapture(f);
            }
            finally
            {
                if (forced && broken == null)
                {
                    // the trigger goes back as it was: a mode that is sent arms again, so running comes after it
                    Change(new F.Trigger { mode = mode });
                    if (!running)
                        Change(new F.Trigger { running = false });
                }
            }
        }

        /// <summary>Ticks of a record of rate samples a second, a whole number of them from one sample to the next.</summary>
        static (uint Tick, uint Period) Clock(double rate)
        {
            var period = Math.Clamp(Math.Floor(4_000_000_000 / rate), 1, 1000);
            return ((uint)Math.Max(1, Math.Round(rate * period)), (uint)period);
        }

        /// <summary>A frame as the pack of the common format, and that as volts and time.</summary>
        Capture ToCapture(F.Frame p)
        {
            var a = p.acquisition!;
            var peak = a.acquire == F.AcquireMode.Peak ? 2 : 1; // each instant: the lowest and the highest sample
            var (tick, period) = Clock(Math.Max(1.0, a.sample_rate_hz) / peak);

            int n1 = p.ch1_hasValue ? p._ch1_samples?.Count ?? 0 : 0, n2 = p.ch2_hasValue ? p._ch2_samples?.Count ?? 0 : 0;
            var n = Math.Min(Record1024, Math.Max(n1, n2)) / peak * peak;
            if (n == 0)
                throw new ScopeException("the capture holds no channel", "switch one on: se mode=one");
            // untriggered: where the trigger would stand, so that the middle of the record is the middle of the screen
            var index = a.trigger_index_hasValue ? a.trigger_index : Horizontal.trigger_column - Columns / 2 + n / 2;
            var start = -(long)Math.Round(index / (double)peak) * period;

            var pack = new Packs.Capture { triggered = a.trigger_index_hasValue, record = ++captures };
            var blocks = pack.blocks_new((n1 > 0 ? 1 : 0) + (n2 > 0 ? 1 : 0))!;
            blocks.Clear();
            var span = new (double Low, double High)[2];
            var mask = 0;
            var states = new ushort[n / peak];
            string lines = "", uncalibrated = "", unzeroed = "";

            void Input(int channel, F.Scale scale, List<byte>? samples, List<sbyte>? fine)
            {
                if (samples == null || samples.Count < peak)
                    return;
                var count = Math.Min(samples.Count, n) / peak * peak;
                var perCode = scale.volts_per_code > 0 ? scale.volts_per_code : PerCode(channel, scale.Range);
                if (scale.volts_per_code <= 0)
                    uncalibrated += $" ( ch{channel + 1} not calibrated: nominal volts )";
                var probe = FactorOf(scale.probe);
                var step = perCode * probe; // volts at the probe tip of a code
                var zero = scale.zero_hasValue ? scale.zero / 16.0 : F.ADC_CENTER; // as it was when the capture was taken
                if (!scale.zero_hasValue)
                    unzeroed += $" ( ch{channel + 1} zero not measured: 0 V taken at code {F.ADC_CENTER}, see zr )";
                span[channel] = ((F.CLIP_LOW - zero) * step, (F.CLIP_HIGH - zero) * step);

                var codes = CollectionsMarshal.AsSpan(samples)[..count];
                var finer = CollectionsMarshal.AsSpan(fine);
                var block = new Packs.Block { tick_hz = tick, period = period, start = start };
                if (finer.Length >= count)
                {
                    block.format = Packs.SampleFormat.U16;
                    block.divisor = F.FINE_STEPS;
                    var bytes = new List<byte>(count * 2);
                    CollectionsMarshal.SetCount(bytes, count * 2);
                    var to = CollectionsMarshal.AsSpan(bytes);
                    for (var i = 0; i < count; i++)
                    {
                        var code = Math.Max(0, codes[i] * F.FINE_STEPS + finer[i]);
                        to[2 * i] = (byte)code;
                        to[2 * i + 1] = (byte)(code >> 8);
                    }
                    block._codes = bytes;
                }
                else
                {
                    block.format = Packs.SampleFormat.U8;
                    block.divisor = 1;
                    block._codes = [.. codes];
                }
                var slots = block.slots_new(peak)!;
                slots.Clear();
                for (var k = 0; k < peak; k++)
                    slots.Add(new Packs.Slot
                    {
                        channel = (byte)channel, kind = peak == 1 ? Packs.SlotKind.Value : k == 0 ? Packs.SlotKind.Min : Packs.SlotKind.Max,
                        nv_per_code = (uint)Math.Round(perCode * 1e9), zero_q8 = (int)Math.Round(zero * 256), probe_tenths = (uint)probe * 10,
                    });
                blocks.Add(block);

                if (scale.input != F.InputKind.Logic)
                    return;
                // the line of an input read as logic: at the threshold set by hand, else at the middle of its swing
                var volts = new double[count];
                double low = double.PositiveInfinity, high = double.NegativeInfinity;
                for (var i = 0; i < count; i++)
                {
                    var v = (codes[i] + (i < finer.Length ? finer[i] / (double)F.FINE_STEPS : 0) - zero) * step;
                    volts[i] = v;
                    (low, high) = (Math.Min(low, v), Math.Max(high, v));
                }
                var at = manual[channel] ?? (high - low >= LogicSwing ? (low + high) / 2 : LogicVolts);
                double up = at + 2 * step, down = at - 2 * step;
                var state = volts[0] > at;
                for (var i = 0; i < count; i++)
                {
                    state = state ? volts[i] >= down : volts[i] > up;
                    if (state)
                        states[i / peak] |= (ushort)(1 << channel);
                }
                mask |= 1 << channel;
                lines += $" d{channel}=ch{channel + 1}@{Units.Volts(at)}";
            }

            if (n1 > 0)
                Input(0, p.ch1, p._ch1_samples, p._ch1_fine);
            if (n2 > 0)
                Input(1, p.ch2, p._ch2_samples, p._ch2_fine);
            if (mask != 0)
            {
                List<int> pins = mask == 3 ? [0, 1] : mask == 1 ? [0] : [1];
                pack.lines = new Packs.Lines
                {
                    tick_hz = tick, period = period, start = start, lines = (uint)mask, width = (byte)pins.Count,
                    samples = (uint)states.Length, _bits = Format.PackLines(states, pins, pins.Count),
                };
            }

            var c = CommonFile.Of(pack);
            for (var i = 0; i < c.Channels.Count; i++)
            {
                var (low, high) = span[c.Channels[i].Name == "ch2" ? 1 : 0];
                c.Channels[i] = c.Channels[i] with { Low = low, High = high }; // the converter clips before its format ends
            }
            if (mask != 0)
                c.LogicLines = 2;
            c.Mode = (c.Channels.Count == 2 ? "both" : n1 > 0 ? "one" : "ch2") + (lines.Length > 0 ? " logic=on" + lines : "") +
                     (a.acquire == F.AcquireMode.Normal ? "" : " acq=" + Acquires[(int)a.acquire]) + uncalibrated + unzeroed +
                     (p.skipped > 0 ? $" ( {p.skipped} captures before it not sent )" : "");
            return c;
        }

        // ------------------------------------------------------------------------------------------- files, the recorder

        protected override void Write(Stream to, Capture capture) => DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override string? Firmware => Identity?.build;

        protected override Capture Read(Stream from)
        {
            var file = CommonFile.Parse(from);
            var c = file.ToCapture();
            if (file.Signature!.instrument != Constants.INSTRUMENT)
                c.Raw = null; // another instrument's channels: to be saved by their names
            else if (c.Logic != null)
                c.LogicLines = 2;
            return c;
        }

        Action<F.Frame>? framed; // every frame; on the thread of the link, under gate

        // the captures, and the readings of the multimeter where the instrument shows its meter
        public override void Feed(Action<object, ulong> take, Action<string> ended)
        {
            Connect();
            lock (gate)
            {
                framed = frame =>
                {
                    if (frame.acquisition != null && (frame.ch1_hasValue && frame._ch1_samples is { Count: > 1 } || frame.ch2_hasValue && frame._ch2_samples is { Count: > 1 }))
                        take(ToCapture(frame).Raw!, 0);
                };
                metered = reading => take(CommonOf(reading), 0);
            }
            Subscribe(new() { frames = true, meter = true });
        }
    }
}
