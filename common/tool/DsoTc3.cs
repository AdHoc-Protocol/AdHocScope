// The FNIRSI DSO-TC3 behind a gateway, as scripts and the command line see it. One analog input of 12 bits; the logic
// line d0 is that input through a threshold, made by the instrument ( the line alone, its bursts are bits ) or here
// beside the analog samples. Settings go by groups: a pack with only the fields to change, the instrument answers with
// the whole group as it is; what it refuses it says with a Problem pack after that answer. Its captures are bursts of 600
// samples; from 100 ms a division it rolls - no bursts, samples without gaps, which are the stream and here also the
// captures. The captures go into the common format, as the web page writes them ( viewer/core/drivers/dsotc3.ts ).

using System.Globalization;
using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSOTC3_;
using L = org.unirail.AdHocScope.DSOTC3Link;
using On = org.unirail.AdHocScope.DSOTC3Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSOTC3;

namespace org.unirail.AdHocScope.DSOTC3Link
{
    public partial class Connection
    {
        internal global::AdHocScope.DsoTc3? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class DsoTc3 : Gated
    {
        const int Samples = D.FRAME_SAMPLES;
        const int RollDiv = (int)D.TimeDiv.ms100;              // from here on the instrument rolls
        // of the firmware and its screen: not in the packs
        const int PerDiv = 25, PositionMax = 99;               // units of position and trigger level
        const int Clock = 144_000_000;                         // of the fastest time bases
        const double ZeroCode = D.ADC_MAX / 2.0;               // the code of 0 V
        const int Swing = 100;                                 // codes: the least swing whose middle is a threshold
        static readonly int[] Fast = [14, 14, 28];             // clock ticks between samples of the three fastest
        static readonly int[] GainTable = [1, 1, 2, 4, 5, 48, 48, 96, 240, 480]; // of the firmware, by V/div

        /// <summary>What is kept on this computer: the line beside the analog input.</summary>
        sealed class Session
        {
            public bool Mixed;        // the line d0 beside the analog input
            public double? Threshold; // of the line, volts at the probe tip; null: the middle of the signal
        }

        readonly object gate = new();                          // what was received, and who waits for it
        readonly Queue<D.Frame> frames = new();
        readonly Dictionary<int, int> heard = [];              // how many packs of each id came
        readonly int[] gains = new int[10];                    // the instrument's own gain of each V/div, as told; 0: not yet
        readonly List<string> notes = [];                      // what a setting could not do: told once by State()
        readonly Session session = new();
        Action<D.Frame>? framed;                               // every burst, for the recorder
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        D.Problem.Code? problem;
        bool stale;                                            // settings changed: the burst under way may be mixed
        double? wantedLevel;                                   // of the trigger, volts at the tip, as asked
        double middleCode = ZeroCode;                          // of the last trace that swung: the threshold of the line
        Capture? lastTaken;
        uint captures;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public D.Info Identity { get; private set; }
        public D.Status Status { get; private set; }
        public D.Vertical Vertical { get; private set; }
        public D.Horizontal Horizontal { get; private set; }
        public D.Trigger Trigger { get; private set; }
        public D.Generator Generator { get; private set; }
        public D.Subscription Subscription { get; private set; }
        /// <summary>Calibration of the component tester: stray capacitance of the six pairs of test pins, pF, and the 5 V scale.</summary>
        public (float[] StrayPf, float Scale5V) Tester { get; private set; } = (new float[6], 0);
        /// <summary>Whole bursts the instrument took and did not send, since the connection.</summary>
        public long LostBursts { get; private set; }

        public DsoTc3(string? gateway = null) : base(gateway ?? "") => ReadSession();

        public override string Where
        {
            get
            {
                Connect();
                return $"FNIRSI DSO-TC3, AdHoc extension {Identity.major}.{Identity.minor}.{Identity.patch}, through the gateway at {gateway}";
            }
        }

        static readonly string[] TriggerModes = ["auto", "normal", "single"];
        static readonly string[] Edges = ["rise", "fall"];
        static readonly string[] Couplings = ["ac", "dc"];
        static readonly string[] Waves = ["sine", "square", "pulse", "triangle", "ramp", "dc"];
        static readonly string[] Screens = ["starting", "main menu", "component tester", "oscilloscope", "generator", "tools", "settings"];
        static readonly string[] InputUses = ["analog", "mixed", "logic"];

        static readonly Profile Board = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1"], Analog = "one input, 12 bit", Lines = ["d0"],
            LinesAre = "ch1 through a threshold, not a separate input",
            VoltsDiv = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6)], Ranges = true,
            TimeDiv = [.. Constants.PS_PER_DIV.Select(ps => ps * 1e-12)], Pretrigger = false,
            Couplings = ["ac", "dc"], Probes = [1, 10], Acquires = ["sample"],
            Generators = [new("", ["sine", "square", "pulse", "triangle", "ramp", "dc"], 1, 100_000, 0.01, 3.3, Switch: false)],
            MaxRate = Constants.MAX_RATE_HZ, MaxStream = Constants.MAX_STREAM_HZ, MaxLength = Samples, SweepsItself = true,
        };

        public override Profile Profile => Board;

        public override Limits Limits => new()
        {
            Analog = 1, LogicLines = 1, Generator = true, Stream = true,
            MaxRate = Board.MaxRate, MaxRateBoth = Board.MaxRate, MaxRateLogic = Board.MaxRate,
            MaxLength = Samples, MaxLengthBoth = Samples, MaxLengthLogic = Samples,
        };

        // ------------------------------------------------------------------------------------------- the link

        static DsoTc3()
        {
            On.DSOTC3_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.DSOTC3_Status.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Status = p);
            On.DSOTC3_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Vertical = p);
            On.DSOTC3_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.DSOTC3_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.DSOTC3_Generator.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Generator = p);
            On.DSOTC3_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.DSOTC3_Problem.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.problem = p.code);
            On.DSOTC3_Lost.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.LostBursts += p.bursts);
            On.DSOTC3_Tester.handlers += (p, c, _) =>
            {
                var stray = new float[6];
                p._stray_pf?.AsSpan(0, Math.Min(6, p._stray_pf.Length)).CopyTo(stray);
                var scale = p.scale_5v;
                c.Owner?.Heard(p.__id, o => o.Tester = (stray, scale));
            };
            On.DSOTC3_Frame.handlers += (p, _, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (p.gain != 0)
                    o.gains[(int)p.volts_div] = p.gain;
                if (o.frames.Count == 4)
                    o.frames.Dequeue(); // a reader slower than the instrument gets the newest
                o.frames.Enqueue(p);
                o.framed?.Invoke(p);
            });
            RegisterStream();
        }

        void Heard(int id, Action<DsoTc3> keep)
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
            problem = null;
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

        /// <summary>Info, Status, every settings group and the Subscription, once.</summary>
        public void Refresh(double milliseconds = 2000)
        {
            Connect();
            int[] ids =
            [
                D.Info.__id_, D.Status.__id_, D.Vertical.__id_, D.Horizontal.__id_, D.Trigger.__id_, D.Generator.__id_, D.Subscription.__id_,
            ];
            var before = ids.Select(Count).ToArray();
            Send(c => L.Actor0.Start.send_GetState(c));
            if (!Wait(() => ids.Select((id, i) => heard.GetValueOrDefault(id) > before[i]).All(x => x), milliseconds))
                throw Silent();
        }

        ScopeException Silent() => problem == D.Problem.Code.NoInstrument
            ? new("the gateway has no instrument", "switch the instrument on and connect it to the gateway's computer")
            : new("no answer from the instrument", Again);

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
        void Ask(int id, Func<L.Connection, bool> send, double milliseconds = 3000) => Setting(() =>
        {
            Connect();
            var before = Count(id);
            Send(send);
            if (!Wait(() => heard.GetValueOrDefault(id) > before, milliseconds))
                throw Silent();
        });

        /// <summary>
        /// A Problem follows the answer it belongs to: a second exchange ( a Subscription with nothing to change ) brings
        /// it in before this returns.
        /// </summary>
        void Barrier()
        {
            var nothing = new D.Subscription();
            Ask(D.Subscription.__id_, c => L.Actor0.Start.send(nothing, c));
            if (problem is not { } code)
                return;
            problem = null;
            throw new ScopeException("the instrument refused: " + code switch
            {
                D.Problem.Code.NotScope => "the oscilloscope is not on its screen",
                D.Problem.Code.Busy => "a button of it is being pressed",
                D.Problem.Code.NoInstrument => "the gateway has no instrument",
                _ => "the value is outside what it takes",
            }, code == D.Problem.Code.NotScope ? "open it: kp back ( then: in shows the screen )" : "repeat, or look with s");
        }

        /// <summary>A settings group: sent, answered, and what was refused is thrown.</summary>
        void Group(int id, Func<L.Connection, bool> send)
        {
            Connect();
            problem = null;
            Ask(id, send);
            Barrier();
        }

        // Bursts queued before the answer to a change of the input or of the time base were taken the old way.
        void Forget()
        {
            lock (gate)
                frames.Clear();
            stale = true;
        }

        public void Change(D.Vertical p)
        {
            Group(D.Vertical.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Horizontal p)
        {
            Group(D.Horizontal.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Trigger p) => Group(D.Trigger.__id_, c => L.Actor0.Start.send(p, c));

        public void Change(D.Generator p)
        {
            Group(D.Generator.__id_, c => L.Actor0.Start.send(p, c));
            Thread.Sleep(5); // the output settles
        }

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once.</summary>
        public void Subscribe(D.Subscription p) => Ask(D.Subscription.__id_, c => L.Actor0.Start.send(p, c));

        // ------------------------------------------------------------------------------------------- the line kept here

        static string SessionFile => Path.Combine(Folder, "tc3.state");

        void ReadSession()
        {
            if (!File.Exists(SessionFile))
                return;
            foreach (var word in File.ReadAllText(SessionFile).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var at = word.IndexOf('=');
                if (at < 1 || !double.TryParse(word.AsSpan(at + 1), CultureInfo.InvariantCulture, out var x))
                    continue;
                switch (word[..at])
                {
                    case "line": session.Mixed = x != 0; break;
                    case "threshold": session.Threshold = x; break;
                }
            }
        }

        void WriteSession()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(SessionFile, FormattableString.Invariant($"line={(session.Mixed ? 1 : 0)}") +
                                           (session.Threshold is { } t ? FormattableString.Invariant($" threshold={t}") : ""));
        }

        // ------------------------------------------------------------------------------------------- time and volts

        static int Bases => Constants.PS_PER_DIV.Length;
        static double Div(int timeDiv) => Constants.PS_PER_DIV[timeDiv] * 1e-12;

        /// <summary>Samples a second at a time base.</summary>
        static double RateOf(int timeDiv) => timeDiv < Fast.Length ? (double)Clock / Fast[timeDiv] : PerDiv / Div(timeDiv);

        /// <summary>The slowest time base that still samples at that rate or faster.</summary>
        static int BaseForRate(double rate)
        {
            for (var t = Bases - 1; t > 0; t--)
                if (RateOf(t) >= rate * 0.99)
                    return t;
            return 0;
        }

        /// <summary>The fastest time base whose 600 samples cover that many seconds.</summary>
        static int BaseForSpan(double seconds)
        {
            for (var t = 0; t < Bases; t++)
                if (Samples / RateOf(t) >= seconds * 0.99)
                    return t;
            return Bases - 1;
        }

        int FactorNow => Vertical.probe == Packs.Probe.X10 ? 10 : 1;
        static int FactorOf(Packs.Probe probe) => probe == Packs.Probe.X10 ? 10 : 1;

        static int Ranges => Constants.UV_PER_DIV.Length;
        static double VoltsPerDiv(int range, int factor) => Constants.UV_PER_DIV[range] / 1e6 * factor;
        int GainOf(int range) => gains[range] != 0 ? gains[range] : GainTable[range];

        /// <summary>Volts at the input of one code of the converter.</summary>
        static double StepOf(int gain) => (double)D.ADC_REF_V / D.ADC_MAX * gain / D.FRONT_END;

        /// <summary>Volts at the probe tip of an ADC code on a range.</summary>
        double VoltsAt(double code, int range, int factor) => (code - ZeroCode) * StepOf(GainOf(range)) * factor;

        int CodeAt(double volts, int range, int factor) => (int)Math.Clamp(Math.Round(volts / factor / StepOf(GainOf(range)) + ZeroCode), 0, D.ADC_MAX);

        /// <summary>Volts at the probe tip of an ADC code at the present input settings.</summary>
        public double VoltsOf(double code) => VoltsAt(code, (int)Vertical.volts_div, FactorNow);

        /// <summary>The trigger level as volts at the tip: position and level are units of the screen, 25 to a division.</summary>
        double LevelVolts() => (Trigger.level - Vertical.position) / (double)PerDiv * VoltsPerDiv((int)Vertical.volts_div, FactorNow);

        /// <summary>The frequency the generator really gives: the firmware steps through a table of the wave on a 72 MHz timer.</summary>
        public static double Made(double hz)
        {
            var points = hz < 101 ? 1200 : hz < 10001 ? 180 : hz < 50001 ? 72 : 24;
            var reload = Math.Max(2, Math.Floor((72e6 + Math.Floor(hz * points / 2)) / (hz * points)));
            return 72e6 / (reload * points);
        }

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static string Words(double seconds) => Units.Si(seconds, "s", 3);

        /// <summary>What the input is used for: the instrument makes the line alone, the line beside it is made here.</summary>
        Packs.Inputs Use => Vertical.logic ? Packs.Inputs.Logic : session.Mixed ? Packs.Inputs.Mixed : Packs.Inputs.Analog;

        public override string Info()
        {
            Refresh();
            return $"""
                {Where}; on its screen: {Screens[(int)Status.screen]}
                {Board}
                a capture is {Samples} samples, the trigger in the middle; time bases {Words(Div(0))} .. {Words(Div(Bases - 1))}/div, {PerDiv} samples a division
                stream without gaps ( the roll ): {Words(Div(RollDiv))}/div and slower; there a capture is the next {Samples} samples
                ranges a division at x1: {string.Join(' ', Enumerable.Range(0, Ranges).Select(r => Units.Si(VoltsPerDiv(r, 1), "V")))}
                the generator always runs; the component tester works on the instrument itself
                """;
        }

        public override string State()
        {
            Refresh();
            var text = Settings();
            foreach (var note in notes)
                text += "\nnote: " + note;
            notes.Clear();
            return text;
        }

        /// <summary>The settings as the instrument told them last.</summary>
        string Settings()
        {
            var v = Vertical;
            var t = (int)Horizontal.time_div;
            var tr = Trigger;
            var g = Generator;
            var use = Use;
            var range = (int)v.volts_div;
            var per = VoltsPerDiv(range, FactorNow);
            var mode = use == Packs.Inputs.Logic ? "logic" : use == Packs.Inputs.Mixed ? "one logic=on" : "one";
            var threshold = use == Packs.Inputs.Logic ? Units.Volts(VoltsOf(v.threshold)) : session.Threshold is { } at ? Units.Volts(at) : "mid";
            var time = t >= RollDiv
                ? $"tdiv={Words(Div(t))} roll, rate={Units.Si(RateOf(t), "Hz")}: a capture of {Samples} takes {Words(Samples / RateOf(t))}"
                : $"tdiv={Words(Div(t))} rate={Units.Si(RateOf(t), "Hz")} len={Samples} span={Words(Samples / RateOf(t))}";
            return $"""
                mode={mode} {time}
                trig={TriggerModes[(int)tr.mode]} src={(use == Packs.Inputs.Logic ? "d0" : "ch1")} edge={Edges[(int)tr.edge]} level={Units.Volts(LevelVolts())} ( {tr.level} units ){(tr.running ? "" : " STOPPED")}
                range1={Units.Volts(per * 8)} ( {Units.Si(per, "V")}/div, converter {Units.Volts(VoltsOf(0))} .. {Units.Volts(VoltsOf(D.ADC_MAX))} ) coupling1={Couplings[(int)v.coupling]} probe1={FactorNow} position={v.position}
                gen={Units.Si(g.frequency_hz, "Hz", 6)} wave={Waves[(int)g.wave]} duty={g.duty}% ampl={Units.Volts(g.amplitude_mv / 1000.0)}{(g.wave == D.Wave.Dc ? "" : $" ( the timer makes {Units.Si(Made(g.frequency_hz), "Hz", 6)} )")}
                screen: {Screens[(int)Status.screen]}{(use == Packs.Inputs.Analog ? "" : $"\nlogic threshold={threshold}")}
                """;
        }

        // ------------------------------------------------------------------------------------------- settings

        protected override void Apply(Setup s)
        {
            if (s.Probe1 is not (null or 1 or 10))
                throw new ScopeException($"bad value probe1={s.Probe1}", "1 or 10");
            var source = s.Source?.ToLowerInvariant();
            if (source is not (null or "ch1" or "d0"))
                throw new ScopeException($"bad value src={source}", "src is ch1, or d0: the input as a logic line");
            if (s.Mode is not (null or "one" or "logic"))
                throw new ScopeException($"bad value mode={s.Mode}: there is one input", "mode=one|logic");
            int? edge = s.Edge == null ? null : OneOf(s.Edge, Edges, "edge");
            int? trigger = s.Trigger == null ? null : OneOf(s.Trigger, TriggerModes, "trig");
            int? coupling = s.Coupling1 == null ? null : OneOf(s.Coupling1, Couplings, "coupling1");
            int? wave = s.Wave == null ? null : OneOf(s.Wave, Waves, "wave");
            if (s.Gen is <= 0)
                throw new ScopeException("the generator of this instrument can not be switched off", "quietest: wave=dc ampl=10mV");
            if (s.Gen is { } f && f is < 1 or > 100_000)
                throw new ScopeException($"gen={Units.Si(f, "Hz")} is outside the generator", "1Hz..100kHz");
            if (s.Duty is < 0 or > 100)
                throw new ScopeException("bad value duty", "0..100 per cent");
            if (s.Amplitude is < 0.01 or > 3.3)
                throw new ScopeException($"ampl={Units.Volts(s.Amplitude.Value)} is outside the generator", "10mV..3.3V");
            if (s.Pretrigger is { } pre && Math.Abs(pre - 50) > 0.5)
                notes.Add("pre= is not a setting of this instrument: the trigger stands in the middle");
            if (s is { Length: { } length, Rate: null, Span: null } && length != Samples)
                notes.Add($"len={length} is not a setting of this instrument: a capture is {Samples} samples, span= sets its time");
            Connect();

            // the input first: the level and the threshold are counted on its range
            var input = new D.Vertical();
            var change = false;
            if (s.Probe1 is { } probe)
                (input.probe, change) = (probe == 10 ? Packs.Probe.X10 : Packs.Probe.X1, true);
            if (coupling is { } c)
                (input.coupling, change) = ((Packs.CouplingAcDc)c, true); // AC = 0, DC = 1
            if (s.Range1 is { } full)
            {
                // the narrowest range whose eight divisions hold it
                var factor = s.Probe1 ?? FactorNow;
                var range = 0;
                while (range < Ranges - 1 && 8 * VoltsPerDiv(range, factor) < full * 0.999)
                    range++;
                (input.volts_div, change) = ((Packs.VoltsDiv)range, true);
            }
            if (change)
                ChangeInput(input);

            // the time base: a capture is always 600 samples
            int? timeDiv = s.Span is { } span ? (span > 0 ? BaseForSpan(span) : throw new ScopeException("bad value span", "span is a time, e.g. 10ms")) :
                           s.Rate is { } rate ? BaseForRate(Math.Min(rate, RateOf(0))) : null;
            if (timeDiv is { } td && td != (int)Horizontal.time_div)
                Change(new D.Horizontal { time_div = (D.TimeDiv)td });

            // the trigger
            var t = new D.Trigger();
            change = false;
            if (trigger is { } m)
                (t.mode, t.running, change) = ((Packs.BasicTriggerMode)m, true, true);
            if (edge is { } e)
                (t.edge, change) = ((Packs.Edge)e, true);
            if (change)
                Change(t);

            // the use of the input
            var now = Use;
            var use = s.Mode == "logic" ? Packs.Inputs.Logic :
                      s.Logic is { } along ? (along ? Packs.Inputs.Mixed : Packs.Inputs.Analog) :
                      (s.Mode == "one" || source == "ch1") && now == Packs.Inputs.Logic ? Packs.Inputs.Analog :
                      source == "d0" && now == Packs.Inputs.Analog ? Packs.Inputs.Mixed : now;
            if (use != now)
                SetUse(use, s.Level == null);

            if (s.Level is { } level)
            {
                if (use == Packs.Inputs.Logic || use == Packs.Inputs.Mixed && source == "d0")
                    SetThreshold(level);
                else
                    SendLevel(level);
            }

            // the generator
            if (s.Gen == null && s.Duty == null && wave == null && s.Amplitude == null)
                return;
            var g = new D.Generator();
            if (wave is { } w)
                g.wave = (D.Wave)w;
            if (s.Gen is { } hz)
                g.frequency_hz = (uint)Math.Round(hz);
            if (s.Duty is { } duty)
                g.duty = (byte)Math.Round(duty);
            if (s.Amplitude is { } ampl)
                g.amplitude_mv = (ushort)Math.Round(ampl * 1000);
            Change(g);
        }

        /// <summary>Changes the input; the trigger level and the threshold of the line stay the same voltages.</summary>
        void ChangeInput(D.Vertical p)
        {
            var level = wantedLevel ?? LevelVolts();
            double? threshold = Vertical.logic ? VoltsOf(Vertical.threshold) : null;
            Change(p);
            if (threshold is { } volts && Vertical.logic)
                Change(new D.Vertical { threshold = (ushort)CodeAt(volts, (int)Vertical.volts_div, FactorNow) });
            var units = (sbyte)Math.Clamp(Math.Round(Vertical.position + level / VoltsPerDiv((int)Vertical.volts_div, FactorNow) * PerDiv), -PositionMax, PositionMax);
            if (units != Trigger.level)
                Change(new D.Trigger { level = units });
        }

        /// <summary>The trigger level, volts at the tip.</summary>
        void SendLevel(double volts)
        {
            var per = VoltsPerDiv((int)Vertical.volts_div, FactorNow);
            var units = Math.Round(Vertical.position + volts / per * PerDiv);
            if (units is < -PositionMax or > PositionMax)
                throw new ScopeException($"level={Units.Volts(volts)} is outside the screen, {Units.Volts((-PositionMax - Vertical.position) / (double)PerDiv * per)} .. " +
                                         $"{Units.Volts((PositionMax - Vertical.position) / (double)PerDiv * per)} on this range", "widen the range ( range1= ) or give a level inside");
            Change(new D.Trigger { level = (sbyte)units });
            wantedLevel = volts;
        }

        /// <summary>The threshold of the line d0, volts at the tip; the trigger level goes there as far as the screen reaches.</summary>
        void SetThreshold(double volts)
        {
            var units = Math.Round(Vertical.position + volts / VoltsPerDiv((int)Vertical.volts_div, FactorNow) * PerDiv);
            Change(new D.Trigger { level = (sbyte)Math.Clamp(units, -PositionMax, PositionMax) });
            wantedLevel = volts;
            session.Threshold = volts;
            WriteSession();
            if (Vertical.logic)
                Change(new D.Vertical { threshold = (ushort)CodeAt(volts, (int)Vertical.volts_div, FactorNow) });
        }

        /// <summary>Analog, analog with the line beside it, or the line alone. middle: the threshold is taken from the signal.</summary>
        void SetUse(Packs.Inputs use, bool middle)
        {
            var volts = use == Packs.Inputs.Logic && middle ? Middle() : null;
            session.Mixed = use == Packs.Inputs.Mixed;
            if (volts != null)
                session.Threshold = volts;
            WriteSession();
            if (use == Packs.Inputs.Logic)
            {
                var v = new D.Vertical { logic = true };
                if (session.Threshold is { } at)
                    v.threshold = (ushort)CodeAt(at, (int)Vertical.volts_div, FactorNow);
                Change(v);
            }
            else if (Vertical.logic)
                Change(new D.Vertical { logic = false });
        }

        /// <summary>The middle of the input now, volts at the tip; null: no swing to take one from.</summary>
        double? Middle()
        {
            if (Vertical.logic)
                Change(new D.Vertical { logic = false });
            var c = Force();
            if (c.Channels.Count == 0)
                return null;
            var (low, high) = Measure.Range(c.Ch1);
            return high - low >= Swing * StepOf(GainOf((int)Vertical.volts_div)) * FactorNow ? (low + high) / 2.0 : null;
        }

        protected override void Widest(int channel)
        {
            if ((int)Vertical.volts_div != Ranges - 1)
                ChangeInput(new D.Vertical { volts_div = (Packs.VoltsDiv)(Ranges - 1) });
        }

        // Auto ends here for a signal that is not flat. Its time base counts on captures of thousands of samples, 600
        // would hold less than a period: a signal with a beat gets 4 periods or more. Then the narrowest range that holds
        // the signal on the screen ( 4 divisions up and down ) and in the converter.
        protected override void FitRange(string source, double min, double max)
        {
            if (source != "ch1")
                return;
            if (lastTaken is { Channels.Count: > 0 } seen && seen.Measure("ch1").Freq is { } f)
            {
                var timeDiv = BaseForSpan(4 / f);
                if (timeDiv < RollDiv && timeDiv != (int)Horizontal.time_div)
                    Change(new D.Horizontal { time_div = (D.TimeDiv)timeDiv });
            }
            var factor = FactorNow;
            var peak = Math.Max(Math.Abs(min), Math.Abs(max));
            var range = 0;
            while (range < Ranges - 1 && (4 * VoltsPerDiv(range, factor) < peak || VoltsAt(D.ADC_MAX, range, factor) < peak * 1.1))
                range++;
            if (range != (int)Vertical.volts_div)
                ChangeInput(new D.Vertical { volts_div = (Packs.VoltsDiv)range });
        }

        public override Capture Auto(string source = "ch1")
        {
            var c = base.Auto(source);
            notes.Clear(); // it asks for what every instrument has: not what a person asked for
            return c;
        }

        // ------------------------------------------------------------------------------------------- captures

        // The instrument sends bursts once asked; once on they stay on: other viewers may watch them. A stopped
        // instrument sends the picture it holds when it is asked, not again by itself.
        void Frames()
        {
            Connect();
            var s = Subscription;
            if (s.frames && s.settings && Trigger.running)
                return;
            lock (gate)
                frames.Clear();
            Subscribe(new() { frames = true, settings = true });
        }

        /// <summary>A burst of the settings in force.</summary>
        bool Matches(D.Frame f) =>
            f.time_div == Horizontal.time_div && f.volts_div == Vertical.volts_div && f.probe == Vertical.probe && (f._logic_samples != null) == Vertical.logic;

        D.Frame? Next(double milliseconds, bool skip)
        {
            var until = Environment.TickCount64 + (long)milliseconds;
            while (true)
            {
                if (!Wait(() => frames.Count > 0, Math.Max(0, until - Environment.TickCount64)))
                    return null;
                lock (gate)
                {
                    var f = frames.Dequeue();
                    if (!Matches(f))
                        continue;
                    if (!skip)
                        return f;
                    skip = false;
                }
            }
        }

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            var timeDiv = (int)Horizontal.time_div;
            if (timeDiv >= RollDiv)
                return Rolled();
            var armed = false;
            Frames();
            if (Trigger.mode == Packs.BasicTriggerMode.Single)
            {
                lock (gate)
                    frames.Clear();
                Change(new D.Trigger { running = true }); // one capture: arm it anew
                armed = true;
            }
            // the burst under way when a setting changed may be mixed; a single shot or a held picture gives one only
            var skip = stale && !armed && Trigger.running;
            if (Next(waitSeconds * 1000 + Samples / RateOf(timeDiv) * 3000, skip) is not { } f)
                return null;
            stale = false;
            return lastTaken = ToCapture(f, Trigger.mode != Packs.BasicTriggerMode.Auto);
        }

        /// <summary>The picture a stopped oscilloscope holds. Nothing is armed.</summary>
        public Capture Held()
        {
            Connect();
            if (Trigger.running)
                throw new ScopeException("the oscilloscope runs: nothing is held", "x first, or c");
            return Keep(Picture());
        }

        Capture Picture()
        {
            if ((int)Horizontal.time_div >= RollDiv)
                throw new ScopeException("a stopped roll holds no capture", "r, or ld a kept one");
            Frames();
            var f = Next(3000, false) ?? throw new ScopeException("no picture from the instrument", "r, then x");
            return lastTaken = ToCapture(f, Trigger.mode != Packs.BasicTriggerMode.Auto);
        }

        /// <summary>A capture whatever the trigger says: the instrument has no such command, Auto mode does it.</summary>
        protected override Capture Force()
        {
            Connect();
            if (!Trigger.running)
                return Picture();
            var mode = Trigger.mode;
            var swap = mode != Packs.BasicTriggerMode.Auto && (int)Horizontal.time_div < RollDiv;
            if (swap)
                Change(new D.Trigger { mode = Packs.BasicTriggerMode.Auto });
            try
            {
                var c = Take(2) ?? throw new ScopeException("no capture from the instrument", "is the oscilloscope on its screen? s; kp back");
                c.Triggered = false;
                return c;
            }
            finally
            {
                if (swap && broken == null)
                    Change(new D.Trigger { mode = mode, running = true });
            }
        }

        /// <summary>The states of the line read from the codes: high above the threshold, with the hysteresis of the instrument.</summary>
        static ushort[] Line(ReadOnlySpan<ushort> codes, int threshold, ref bool high, bool anew)
        {
            var bits = new ushort[codes.Length];
            if (anew && codes.Length > 0)
                high = codes[0] >= threshold;
            int up = threshold + D.LOGIC_HYSTERESIS, down = threshold - D.LOGIC_HYSTERESIS;
            for (var i = 0; i < codes.Length; i++)
            {
                high = high ? codes[i] >= down : codes[i] >= up;
                bits[i] = high ? (ushort)1 : (ushort)0;
            }
            return bits;
        }

        /// <summary>The threshold of the line made here, ADC code: the one set, else the middle of what the trace shows.</summary>
        int ThresholdCode(ReadOnlySpan<ushort> codes, int range, int factor)
        {
            if (session.Threshold is { } volts)
                return CodeAt(volts, range, factor);
            int low = D.ADC_MAX, high = 0;
            foreach (var x in codes)
                (low, high) = (Math.Min(low, x), Math.Max(high, x));
            if (high - low >= Swing)
                middleCode = (low + high) / 2.0;
            return (int)Math.Round(middleCode);
        }

        static Packs.Slot SlotOf(int gain, int factor) => new()
        {
            channel = 0, kind = Packs.SlotKind.Value, nv_per_code = (uint)Math.Round(StepOf(gain) * 1e9), zero_q8 = (int)(ZeroCode * 256),
            probe_tenths = (uint)factor * 10,
        };

        static List<byte> Bytes(ReadOnlySpan<ushort> codes)
        {
            var bytes = new List<byte>(codes.Length * 2);
            CollectionsMarshal.SetCount(bytes, codes.Length * 2);
            var to = CollectionsMarshal.AsSpan(bytes);
            for (var i = 0; i < codes.Length; i++)
                (to[2 * i], to[2 * i + 1]) = ((byte)codes[i], (byte)(codes[i] >> 8));
            return bytes;
        }

        /// <summary>A capture as the pack of the common format. codes: of the analog input, empty - none; states: of the line.</summary>
        Packs.Capture Pack(bool triggered, uint tick, uint period, long start, ReadOnlySpan<ushort> codes, ushort[]? states, int gain, int factor)
        {
            var pack = new Packs.Capture { triggered = triggered, record = ++captures };
            if (codes.Length > 0)
            {
                var block = new Packs.Block
                {
                    tick_hz = tick, period = period, start = start, format = Packs.SampleFormat.U16, divisor = 1, _codes = Bytes(codes),
                };
                var slots = block.slots_new(1)!;
                slots.Clear();
                slots.Add(SlotOf(gain, factor));
                var blocks = pack.blocks_new(1)!;
                blocks.Clear();
                blocks.Add(block);
            }
            if (states != null)
                pack.lines = new Packs.Lines
                {
                    tick_hz = tick, period = period, start = start, lines = 1, width = 1, samples = (uint)states.Length,
                    _bits = Format.PackLines(states, [0], 1),
                };
            return pack;
        }

        /// <summary>A burst of the instrument as the pack of the common format.</summary>
        Packs.Capture Pack(D.Frame f, bool triggered)
        {
            var timeDiv = (int)f.time_div;
            var rate = timeDiv < Fast.Length ? RateOf(timeDiv) : f.sample_rate_ksps * 1000;
            var tick = timeDiv < Fast.Length ? (uint)Clock : (uint)Math.Round(rate);
            var period = timeDiv < Fast.Length ? (uint)Fast[timeDiv] : 1u;
            var factor = FactorOf(f.probe);
            var range = (int)f.volts_div;
            var gain = f.gain != 0 ? f.gain : GainOf(range);
            var codes = f._samples == null ? default : (ReadOnlySpan<ushort>)CollectionsMarshal.AsSpan(f._samples);
            ushort[]? states = null;
            var high = false;
            if (f._logic_samples is { } packed)
            {
                // a bit a sample, sample i in bit i % 8 of byte i / 8
                states = new ushort[packed.Count * 8];
                for (var i = 0; i < states.Length; i++)
                    states[i] = (ushort)(packed[i >> 3] >> (i & 7) & 1);
            }
            else if (Vertical.logic) // codes of a line: the line is read from them, they are no analog trace
            {
                states = Line(codes, Vertical.threshold, ref high, true);
                codes = default;
            }
            else if (session.Mixed)
                states = Line(codes, ThresholdCode(codes, range, factor), ref high, true);
            var n = states?.Length ?? codes.Length;
            return Pack(triggered, tick, period, -(long)(n / 2) * period, codes, states, gain, factor); // the trigger in the middle
        }

        Capture ToCapture(D.Frame f, bool triggered) => ToCapture(Pack(f, triggered), f._logic_samples != null ? "logic" : Use == Packs.Inputs.Mixed ? "one logic=on" : "");

        static Capture ToCapture(Packs.Capture pack, string mode)
        {
            var c = CommonFile.Of(pack);
            c.LogicLines = 1;
            c.Mode = mode;
            return c;
        }

        // ------------------------------------------------------------------------------------------- files

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override string? Firmware => link != null ? $"{Identity.major}.{Identity.minor}.{Identity.patch}" : null;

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
