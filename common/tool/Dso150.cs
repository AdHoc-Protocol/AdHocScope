// The DSO150 behind a gateway, as scripts and the command line see it. One analog input of 12 bits behind its own front
// end of 11 ranges ( range 0 grounds it ), a coupling switch the program only reads, a logic line made of the input by a
// threshold, a square wave. The instrument answers every settings pack with the whole group as it is now, after its own
// limits. Levels and thresholds are codes of the input range. The captures and the stream go into the common format, as
// the web page writes them ( viewer/core/drivers/dso150.ts ).

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO150_;
using L = org.unirail.AdHocScope.DSO150Link;
using On = org.unirail.AdHocScope.DSO150Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO150;

namespace org.unirail.AdHocScope.DSO150Link
{
    public partial class Connection
    {
        internal global::AdHocScope.Dso150? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class Dso150 : Gated
    {
        const int Widest_ = 9;                          // +-41.8V, the widest the instrument itself uses ( 5V a division )
        const int Codes12 = 4095;                       // the highest code of the converter

        readonly object gate = new();                   // what was received, and who waits for it
        readonly Queue<(D.Frame Frame, uint Sequence)> frames = new();
        readonly Dictionary<int, int> heard = [];       // how many packs of each id came
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        double? wantedLevel;                            // volts at the probe tip: sent again after the range changes under it

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public D.Info? Identity { get; private set; }
        public D.Calibration? Calibration { get; private set; }
        public D.Horizontal Horizontal { get; private set; }
        public D.Vertical Vertical { get; private set; }
        public D.Trigger Trigger { get; private set; }
        public D.Generator Generator { get; private set; } = new();
        public D.Subscription Subscription { get; private set; }
        /// <summary>The frequency the generator really makes, Hz.</summary>
        public double MadeHz { get; private set; }

        public Dso150(string? gateway = null) : base(gateway ?? "") { }

        public override string Where
        {
            get
            {
                Connect();
                var i = Identity!;
                return $"DSO150, firmware {i.major}.{i.minor}.{i.patch}, through the gateway at {gateway}";
            }
        }

        static readonly string[] Acquires = ["sample", "avg", "peak"];
        static readonly string[] TriggerModes = ["free", "auto", "normal", "single"];
        static readonly string[] Edges = ["rise", "fall", "both"];
        static readonly string[] Couplings = ["gnd", "dc", "ac"];

        static readonly Profile Board = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1"],
            Analog = $"one BNC, 12 bit; range1= takes the finest of 11 input ranges whose span holds it, " +
                     $"{Units.Volts(Constants.INPUT_RANGE_UV[1] / 1e6)} .. {Units.Volts(Constants.INPUT_RANGE_UV[^1] / 1e6)}; the coupling is a switch on the case",
            Lines = ["d0"], LinesAre = "ch1 through a threshold, not a separate input", LinesDerived = true,
            Ranges = true, Acquires = Acquires, Triggers = TriggerModes, Edges = Edges, Hysteresis = true,
            CouplingIs = "the coupling is the switch on the case: move it by hand, s shows it",
            Probes = [1, 10],
            Generators = [new GeneratorProfile("the test lug", ["square"], Constants.GEN_MIN_MHZ / 1000.0, Constants.GEN_MAX_MHZ / 1000.0,
                Constants.GEN_MIN_AMPLITUDE_MV / 1000.0, Constants.GEN_MAX_AMPLITUDE_MV / 1000.0)],
            MaxRate = Constants.MAX_RATE_HZ, MaxStream = Constants.MAX_STREAM_HZ, MaxLength = D.MAX_LENGTH, SweepsItself = true,
        };

        // the FNIRSI variant of the board has no 100 mV test signal
        static readonly Profile Variant = Board with
        {
            Generators = [Board.Generators[0] with { MinVpp = Constants.GEN_MAX_AMPLITUDE_MV / 1000.0 }],
        };

        /// <summary>The board is told by the instrument: it is asked, where it can be.</summary>
        public override Profile Profile
        {
            get
            {
                if (Identity == null)
                    try
                    {
                        Connect();
                    }
                    catch (ScopeException)
                    {
                        // no instrument answers: what every DSO150 of the kit has
                    }
                return Identity?.board == D.Info.Board.Fnirsi ? Variant : Board;
            }
        }

        public override Limits Limits => new()
        {
            Analog = 1, LogicLines = 1, Generator = true, Stream = true,
            MaxRate = Board.MaxRate, MaxRateBoth = Board.MaxRate, MaxRateLogic = Board.MaxRate,
            MaxLength = Board.MaxLength, MaxLengthBoth = Board.MaxLength, MaxLengthLogic = Board.MaxLength,
        };

        // ------------------------------------------------------------------------------------------- the link

        static Dso150()
        {
            On.DSO150_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.DSO150_Calibration.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Calibration = p);
            On.DSO150_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.DSO150_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Vertical = p);
            On.DSO150_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.DSO150_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.DSO150_Generator.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => (o.Generator, o.MadeHz) = (p, mhz / 1000.0));
            };
            On.DSO150_Frame.handlers += (p, header, c, _) =>
            {
                var sequence = header.capture_sequence();
                c.Owner?.Heard(p.__id, o =>
                {
                    if (o.frames.Count == 4)
                        o.frames.Dequeue(); // a reader slower than the instrument gets the newest
                    o.frames.Enqueue((p, sequence));
                    o.framed?.Invoke(p, sequence);
                });
            };
            RegisterStream();
            RegisterCommands();
        }

        void Heard(int id, Action<Dso150> keep)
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
            Refresh(3000);
        }

        public override bool Lost => connection != null && !Open;

        protected override void Leave()
        {
            var was = link;
            link = null;
            was?.Dispose();
        }

        /// <summary>Info, Calibration, every settings group and the Subscription, once.</summary>
        public void Refresh(double milliseconds = 2000)
        {
            Connect();
            int[] ids =
            [
                D.Info.__id_, D.Calibration.__id_, D.Horizontal.__id_, D.Vertical.__id_, D.Trigger.__id_, D.Generator.__id_,
                D.Subscription.__id_,
            ];
            var before = ids.Select(Count).ToArray();
            Send(c => L.Actor0.Start.send_GetState(c));
            if (!Wait(() => ids.Select((id, i) => heard.GetValueOrDefault(id) > before[i]).All(x => x), milliseconds))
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

        /// <summary>Sends and waits for the answer, a pack of that id.</summary>
        void Ask(int id, Func<L.Connection, bool> send, double milliseconds = 2000) => Setting(() =>
        {
            Connect();
            var before = Count(id);
            lock (gate)
                problem = null;
            Send(send);
            if (!Wait(() => heard.GetValueOrDefault(id) > before || problem == D.Problem.Code.NoInstrument, milliseconds))
                throw new ScopeException("the instrument does not answer", Again);
            if (problem == D.Problem.Code.NoInstrument)
                throw new ScopeException("the gateway has no instrument", "switch the instrument on and connect it to the gateway's computer");
        });

        // A settings pack starts with every field absent: only those set are changed. The answer is the whole group.
        // Frames queued before the answer were taken with the former settings.

        void Forget()
        {
            lock (gate)
                frames.Clear();
        }

        public void Change(D.Horizontal p)
        {
            Ask(D.Horizontal.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Vertical p)
        {
            Ask(D.Vertical.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Trigger p)
        {
            Ask(D.Trigger.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Generator p)
        {
            Ask(D.Generator.__id_, c => L.Actor0.Start.send(p, 0, c)); // what the hardware makes is the instrument's to tell
            Thread.Sleep(5); // the output settles
            Forget();
        }

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once.</summary>
        public void Subscribe(D.Subscription p) => Ask(D.Subscription.__id_, c => L.Actor0.Start.send(p, c));

        // ------------------------------------------------------------------------------------------- volts

        /// <summary>The code of 0 V and the volts of one code at the input, on a range with a coupling.</summary>
        (double Zero, double Per) Scale(int range, D.Coupling coupling)
        {
            var zeros = coupling == D.Coupling.AC ? Calibration?._zero_ac : Calibration?._zero_dc;
            var microvolts = Identity?._uv_per_code is { } list && range < list.Count && list[range] > 0 ? list[range] : 3_300_000f / Codes12;
            return (zeros != null && range < zeros.Length ? zeros[range] : 2048, microvolts / 1e6);
        }

        (double Zero, double Per) Scale() => Scale(Vertical.input_range, Vertical.coupling);

        /// <summary>The volts a range holds on each side of zero, at the input.</summary>
        double Half(int range) => 2047 * Scale(range, D.Coupling.DC).Per;

        /// <summary>The finest range that holds +-volts at the input; the widest where none does. 0 grounds the input.</summary>
        int RangeFor(double volts)
        {
            for (var r = 1; r < D.RANGES; r++)
                if (Half(r) >= volts * 0.999)
                    return r;
            return D.RANGES - 1;
        }

        int CodeOf(double volts, int range) // volts at the input
        {
            var (zero, per) = Scale(range, Vertical.coupling);
            return (int)Math.Round(zero + volts / per);
        }

        /// <summary>Volts at the probe tip of an ADC code at the present vertical settings.</summary>
        public double VoltsOf(double code)
        {
            var (zero, per) = Scale();
            return (code - zero) * per * Probe(0);
        }

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        string? Serial => Identity?._uid is { } uid ? string.Concat(uid.Select(w => w.ToString("x8"))) : null;

        /// <summary>The span of a range in words, at the probe tip.</summary>
        string RangeText(int range) => range == 0 ? "0 ( input grounded )" :
            $"{range} ( +-{Units.Volts(Half(range) * Probe(0))}, range1={Units.Volts(2 * Half(range) * Probe(0))} )";

        public override string Info()
        {
            Refresh();
            var i = Identity!;
            return $"""
                {Where}
                board {i.board}, screen {i.panel}, chip {Serial ?? "?"}; calibration gain {Units.Fixed(Calibration!.gain, 4)}
                coupling switch at {Couplings[(int)Vertical.coupling]}
                ranges: {string.Join(", ", Enumerable.Range(1, D.RANGES - 1).Select(r => $"{r} +-{Units.Volts(Half(r))}"))}; 0 grounds the input
                rate up to {Units.Si(Constants.MAX_RATE_HZ, "Hz")} ( acq=avg and peak lower ); a capture is {D.MIN_LENGTH}..{D.MAX_LENGTH} samples ( avg and peak shorter )
                {Profile}
                """;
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
            var v = Vertical;
            var logic = v.inputs == Packs.Inputs.Logic;
            var mode = logic ? "logic" : v.inputs == Packs.Inputs.Mixed ? "one logic=on" : "one";
            var (_, per) = Scale();
            var trigger = $"trig={TriggerModes[(int)t.mode]} src={(logic ? "d0" : "ch1")} edge={Edges[(int)t.edge]}";
            if (!logic)
                trigger += $" level={Units.Volts(VoltsOf(t.level))} hyst={Units.Volts(t.hysteresis * per * Probe(0))}";
            var g = Generator;
            var gen = g.on ? $"gen {Units.Si(MadeHz, "Hz", 7)} square duty={Units.Fixed(g.duty_permille / 10.0, 1)}% ampl={(g.low_amplitude ? "100mV" : "3.3V")}" : "gen off";
            var input = v.input_range == 0 ? "range 0 ( input grounded )" :
                $"range1={Units.Volts(2 * Half(v.input_range) * Probe(0))} ( range {v.input_range}, window {Units.Volts(VoltsOf(0))} .. {Units.Volts(VoltsOf(Codes12))} )";
            return $"""
                mode={mode} acq={Acquires[(int)h.acquire]} rate={Units.Si(h.rate_hz, "Hz")} len={h.length} span={Units.Si((double)h.length / Math.Max(1u, h.rate_hz), "s", 3)} pre={Units.Fixed(h.pretrigger_permille / 10.0, 0)}%
                {trigger}{(t.running ? "" : " STOPPED")}
                {input} coupling={Couplings[(int)v.coupling]} ( switch ) probe1={Probe(0)}{(v.inputs == Packs.Inputs.Analog ? "" : $"\nlogic threshold={Units.Volts(VoltsOf(v.threshold))}")}
                {gen}{(Streaming ? "\nSTREAM running: no captures until it ends ( rc takes it, sm off ends it )" : "")}
                """;
        }

        // ------------------------------------------------------------------------------------------- settings

        protected override void Apply(Setup s)
        {
            Connect();
            var source = s.Source?.ToLowerInvariant();
            if (source != null && source is not ("ch1" or "d0"))
                throw new ScopeException($"bad value src={s.Source}", "src is ch1|d0: this instrument has one input");
            if (s.Mode != null && s.Mode is not ("one" or "logic"))
                throw new ScopeException($"bad value mode={s.Mode}", "mode is one|logic; logic=on adds the line d0");

            // the use of the input: "one" is the analog input, "logic" the line d0 made of it, logic=on both
            var now = Vertical.inputs;
            var inputs = s.Mode == "logic" ? Packs.Inputs.Logic
                : s.Logic is { } on ? (on ? Packs.Inputs.Mixed : Packs.Inputs.Analog)
                : source == "d0" ? (s.Mode == "one" ? Packs.Inputs.Mixed : now == Packs.Inputs.Analog ? Packs.Inputs.Logic : now)
                : s.Mode == "one" ? (now == Packs.Inputs.Mixed ? now : Packs.Inputs.Analog)
                : source == "ch1" && now == Packs.Inputs.Logic ? Packs.Inputs.Analog
                : now;
            if (source == "d0" && inputs == Packs.Inputs.Analog)
                throw new ScopeException("src=d0 is the logic line", "add logic=on, or mode=logic");

            // the range first: levels and thresholds are codes of it
            var was = (int)Vertical.input_range;
            var range = s.Range1 is { } full ? RangeFor(full / 2 / Probe(0)) : was;
            var vertical = new D.Vertical();
            var changed = false;
            if (range != was)
                (vertical.input_range, changed) = ((byte)range, true);
            if (inputs != now)
                (vertical.inputs, changed) = (inputs, true);
            // in logic the instrument triggers on its line: the level asked is the threshold
            var line = s.Level != null && (inputs == Packs.Inputs.Logic || inputs == Packs.Inputs.Mixed && source == "d0");
            if (line)
                (vertical.threshold, changed) = ((ushort)Math.Clamp(CodeOf(s.Level!.Value / Probe(0), range), 0, Codes12), true);
            if (changed)
                Change(vertical);

            var horizontal = new D.Horizontal();
            changed = false;
            if (s.Acquire != null)
                (horizontal.acquire, changed) = ((Packs.BasicAcquire)OneOf(s.Acquire, Acquires, "acq"), true);
            var rate = s.Rate is { } r ? Math.Clamp(r, 1, Constants.MAX_RATE_HZ) : (double?)null;
            var length = s.Length;
            if (s.Span is { } span)
            {
                if (span <= 0)
                    throw new ScopeException("bad value span", "span is a time, e.g. 10ms");
                if (rate != null)
                    length = (int)Math.Round(rate.Value * span);
                else
                {
                    var n = length ?? 1000;
                    rate = Math.Max(1, n / span);
                    if (rate > Constants.MAX_RATE_HZ)
                        (rate, n) = (Constants.MAX_RATE_HZ, (int)Math.Round(span * Constants.MAX_RATE_HZ));
                    length = n;
                }
            }
            if (rate != null)
                (horizontal.rate_hz, changed) = ((uint)Math.Round(rate.Value), true);
            if (length is { } wanted)
                (horizontal.length, changed) = ((ushort)Math.Clamp(wanted, D.MIN_LENGTH, D.MAX_LENGTH), true);
            if (s.Pretrigger is { } pre)
                (horizontal.pretrigger_permille, changed) = ((ushort)Math.Round(Math.Clamp(pre, 0, 100) * 10), true);
            if (changed)
                Change(horizontal);

            var trigger = new D.Trigger();
            changed = false;
            if (s.Trigger != null)
                (trigger.mode, trigger.running, changed) = ((D.TriggerMode)OneOf(s.Trigger, TriggerModes, "trig"), true, true);
            if (s.Edge != null)
                (trigger.edge, changed) = ((Packs.EdgeBoth)OneOf(s.Edge, Edges, "edge"), true);
            var level = s.Level ?? (range != was ? wantedLevel : null); // the code of a level kept is of the range
            if (line)
            {
                wantedLevel = null;
                if (inputs == Packs.Inputs.Mixed)
                    (trigger.level, changed) = (Vertical.threshold, true);
            }
            else if (level is { } volts)
            {
                var code = CodeOf(volts / Probe(0), range);
                if (s.Level != null && code is < -8 or > Codes12 + 8)
                    throw new ScopeException($"level={Units.Volts(volts)} is outside the input range, +-{Units.Volts(Half(range) * Probe(0))}",
                        "give a level inside it, set range1=, or level=mid");
                (trigger.level, changed) = ((ushort)Math.Clamp(code, 0, Codes12), true);
                wantedLevel = volts;
            }
            if (s.Hysteresis is { } hysteresis)
                (trigger.hysteresis, changed) = ((ushort)Math.Clamp(Math.Round(hysteresis / Probe(0) / Scale(range, Vertical.coupling).Per), 0, Codes12), true);
            if (changed)
                Change(trigger);

            if (s.Gen == null && s.Duty == null && s.Amplitude == null && s.Wave == null)
                return;
            var g = new D.Generator();
            if (s.Gen is { } hz)
            {
                if (hz > D.TEST_MAX_HZ)
                    throw new ScopeException($"gen={Units.Si(hz, "Hz")}: the generator goes to 1MHz", "give 1Hz .. 1MHz, or off");
                g.on = hz > 0;
                if (hz > 0)
                    g.frequency_hz = (uint)Math.Max(1, Math.Round(hz));
            }
            else if (s.Wave == "off")
                g.on = false;
            else if (s.Wave != null)
                g.on = true;
            if (s.Duty is { } duty)
                g.duty_permille = (ushort)Math.Round(Math.Clamp(duty, 0, 100) * 10);
            if (s.Amplitude is { } amplitude)
            {
                var low = Math.Abs(amplitude - D.TEST_LOW_MV / 1000.0) < 0.001;
                if (!low && Math.Abs(amplitude - D.TEST_MV / 1000.0) > 0.001)
                    throw new ScopeException($"ampl={Units.Volts(amplitude)}: the generator has no such amplitude", "ampl=3.3V or ampl=0.1V");
                if (low && Identity!.board == D.Info.Board.Fnirsi)
                    throw new ScopeException("this board has no 0.1V test signal", "ampl=3.3V");
                g.low_amplitude = low;
            }
            Change(g);
        }

        // ------------------------------------------------------------------------------------------- auto setup

        protected override void Widest(int channel) => Range(Widest_);

        protected override void FitRange(string source, double min, double max)
        {
            var range = RangeFor(Math.Max(Math.Abs(min), Math.Abs(max)) * 1.15 / Probe(0));
            if (range != Vertical.input_range)
                Range(range);
        }

        /// <summary>Sets the input range by its number: 0 grounds the input, 1 is the finest. A trigger level set in
        /// volts stays.</summary>
        public void Range(int range)
        {
            if (range < 0 || range >= D.RANGES)
                throw new ScopeException($"no range {range}", $"0..{D.RANGES - 1}");
            Connect();
            Change(new D.Vertical { input_range = (byte)range });
            if (wantedLevel is { } level && range != 0)
                Change(new D.Trigger { level = (ushort)Math.Clamp(CodeOf(level / Probe(0), range), 0, Codes12) });
        }

        /// <summary>The threshold of the logic line d0, volts at the probe tip.</summary>
        public void Threshold(double volts)
        {
            Connect();
            var code = CodeOf(volts / Probe(0), Vertical.input_range);
            if (code is < 0 or > Codes12)
                throw new ScopeException($"threshold {Units.Volts(volts)} is outside the input range, +-{Units.Volts(Half(Vertical.input_range) * Probe(0))}", "set range1= first");
            Change(new D.Vertical { threshold = (ushort)code });
        }

        // ------------------------------------------------------------------------------------------- captures

        void Arm() => Change(new D.Trigger { running = true });

        /// <summary>The instrument sends frames. Once on they stay on: other viewers may watch them.</summary>
        void Frames()
        {
            Connect();
            if (Streaming)
                throw NoCapture();
            if (!Subscription.frames)
            {
                Forget();
                Subscribe(new() { frames = true }); // a gateway that streams tells the scale of the stream before it answers
                if (Streaming)
                    throw NoCapture();
            }
        }

        // a watch: the acquisition must run
        protected override IDisposable? Series()
        {
            Connect();
            if (!Trigger.running)
                Arm();
            Frames();
            return null;
        }

        double Window => (double)Horizontal.length / Math.Max(1u, Horizontal.rate_hz) * 1000; // ms

        static int Instants(D.Frame f) =>
            f._bits is { Count: > 0 } bits ? bits.Count * 8 :
            (f._codes?.Count ?? (f._packed?.Count ?? 0) / 3 * 2) / (f.acquire == Packs.BasicAcquire.Peak ? 2 : 1);

        /// <summary>The next whole capture. In auto and free a record longer than 100 ms comes while it fills.</summary>
        (D.Frame Frame, uint Sequence)? Next(double milliseconds)
        {
            var until = Environment.TickCount64 + (long)milliseconds;
            var filling = Window > 100 && Trigger.mode is D.TriggerMode.Free or D.TriggerMode.Auto;
            var held = -1;
            while (true)
            {
                if (!Wait(() => frames.Count > 0, Math.Max(0, until - Environment.TickCount64)))
                    return null;
                (D.Frame Frame, uint Sequence) got;
                lock (gate)
                {
                    if (!frames.TryDequeue(out got))
                        continue;
                }
                var n = Instants(got.Frame);
                // whole records end on an even instant ( logic: on a 32nd ); a live one of the firmware is at most about
                // 2240 samples ( peak 896 ), however long the record asked: that one stops growing there
                var whole = Vertical.inputs == Packs.Inputs.Logic ? Horizontal.length / 32 * 32 : Horizontal.length & ~1;
                var most = Horizontal.acquire == Packs.BasicAcquire.Peak ? 800 : 2000;
                if (!filling || got.Frame.triggered || n >= whole || n >= most && n == held)
                    return got;
                held = n; // still growing
            }
        }

        protected override Capture? Take(double waitSeconds)
        {
            Frames();
            Forget();
            if (Trigger.mode == D.TriggerMode.Single)
                Arm(); // one shot: each capture asked for arms the trigger anew
            else if (!Trigger.running)
                throw new ScopeException("the acquisition is held", "r");
            return Next(waitSeconds * 1000 + Window * 3) is { } got ? ToCapture(got.Frame, got.Sequence) : null;
        }

        /// <summary>A capture whatever the trigger says.</summary>
        protected override Capture Force()
        {
            Frames();
            var held = !Trigger.running;
            Forget();
            var got = Forced();
            if (held)
                Change(new D.Trigger { running = false }); // the forced capture let it run again
            return ToCapture(got.Frame, got.Sequence);
        }

        (D.Frame Frame, uint Sequence) Forced()
        {
            Send(c => L.Actor0.Start.send_ForceTrigger(c));
            return Next(1000 + Window * 3) ?? throw new ScopeException("no capture from the instrument", "check the settings ( s ), or restart ( rs )");
        }

        ScopeException NoCapture() => new("no captures now: a stream runs for another viewer of the gateway, or it records",
            "rc <s> takes it; sm off ends it for all");

        /// <summary>The codes of a frame in sixteenths: averaged ones as they are, packed ones taken apart.</summary>
        static ushort[] Sixteenths(List<ushort>? codes, List<byte>? packed)
        {
            if (codes is { Count: > 0 })
                return CollectionsMarshal.AsSpan(codes).ToArray();
            var bytes = CollectionsMarshal.AsSpan(packed);
            var result = new ushort[bytes.Length / 3 * 2];
            for (int i = 0, n = 0; i + 2 < bytes.Length; i += 3) // 12-bit codes, two in three bytes
            {
                int middle = bytes[i + 1];
                result[n++] = (ushort)((bytes[i] | (middle & 0x0F) << 8) * 16);
                result[n++] = (ushort)((middle >> 4 | bytes[i + 2] << 4) * 16);
            }
            return result;
        }

        /// <summary>The logic line of samples: high from the threshold up, low again a hysteresis below it.</summary>
        static void LineOf(ReadOnlySpan<ushort> codes, int threshold, int hysteresis, Span<ushort> line, ref bool high)
        {
            int up = threshold * 16, down = (threshold - hysteresis) * 16;
            for (var i = 0; i < codes.Length; i++)
                line[i] = (high = codes[i] >= (high ? down : up)) ? (ushort)1 : (ushort)0;
        }

        int LineHysteresis => Trigger.hysteresis_hasValue ? Trigger.hysteresis : 8;

        /// <summary>Whole ticks of a rate: a thousand an instant, fewer where the clock would not fit 32 bits.</summary>
        static (uint Tick, uint Period) Grid(double rate)
        {
            var period = Math.Max(1, Math.Min(1000, Math.Floor(4e9 / rate)));
            return ((uint)Math.Max(1, Math.Round(rate * period)), (uint)period);
        }

        /// <summary>A frame as the pack of the common format, and that as volts and time.</summary>
        Capture ToCapture(D.Frame p, uint sequence)
        {
            var bits = p._bits;
            var alone = bits is { Count: > 0 };                                          // logic: the line is all that came
            var peak = p.acquire == Packs.BasicAcquire.Peak && !alone ? 2 : 1;           // two values an instant
            var (tick, period) = Grid(p.rate_hz);
            var start = -(long)p.trigger_index * period;
            var pack = new Packs.Capture { record = sequence, triggered = p.triggered };

            if (alone)
                pack.lines = new Packs.Lines
                {
                    tick_hz = tick, period = period, start = start, lines = 1, width = 1, samples = (uint)bits!.Count * 8, _bits = [.. bits],
                };
            else
            {
                var codes = Sixteenths(p._codes, p._packed);
                var (zero, per) = Scale(p.input_range, p.coupling);
                var block = new Packs.Block
                {
                    tick_hz = tick, period = period, start = start, format = Packs.SampleFormat.U16, divisor = 16,
                    _codes = [.. MemoryMarshal.AsBytes(codes.AsSpan())],
                };
                Packs.Slot Slot(Packs.SlotKind kind) => new()
                {
                    channel = 0, kind = kind, nv_per_code = (uint)Math.Round(per * 1e9), zero_q8 = (int)Math.Round(zero * 256),
                    probe_tenths = (uint)Probe(0) * 10,
                };
                Lists.Of(block.slots_new, peak == 1 ? [Slot(Packs.SlotKind.Value)] : [Slot(Packs.SlotKind.Min), Slot(Packs.SlotKind.Max)]);
                Lists.Of(pack.blocks_new, block);

                if (Vertical.inputs == Packs.Inputs.Mixed && codes.Length > 0) // the computer makes the line
                {
                    var states = new ushort[codes.Length];
                    var high = codes[0] >= Vertical.threshold * 16;
                    LineOf(codes, Vertical.threshold, LineHysteresis, states, ref high);
                    if (peak == 2)
                        states = [.. states.Where((_, i) => (i & 1) != 0)]; // the lines are of the instants
                    pack.lines = new Packs.Lines
                    {
                        tick_hz = tick, period = period, start = start, lines = 1, width = 1, samples = (uint)states.Length,
                        _bits = Format.PackLines(states, [0], 1),
                    };
                }
            }

            var c = CommonFile.Of(pack);
            c.LogicLines = 1;
            c.Mode = (alone ? "logic" : pack.lines != null ? "one logic=on" : "one") +
                     (p.acquire == Packs.BasicAcquire.Sample ? "" : " acq=" + Acquires[(int)p.acquire]);
            return c;
        }

        // ------------------------------------------------------------------------------------------- files

        public override Packs.Passport Passport => DataFiles.PassportOf(typeof(Constants), Serial);

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override string? Firmware => Identity is { } i ? $"{i.major}.{i.minor}.{i.patch}" : null;

        protected override Capture Read(Stream from)
        {
            var file = CommonFile.Parse(from);
            var c = file.ToCapture();
            if (file.Signature!.instrument != Constants.INSTRUMENT)
                c.Raw = null; // another instrument's channels: to be saved by their names
            else if (c.Logic != null)
                c.LogicLines = 1;
            return c;
        }
    }
}
