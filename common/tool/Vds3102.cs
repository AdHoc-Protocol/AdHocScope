// The OWON VDS3102 behind a gateway, as scripts and the command line see it: two analog inputs of 8 bits, 25 codes a
// division, edge, video, slope and pulse triggers and three the instrument's software qualifies ( Vds3102.Qualified.cs ),
// high resolution, a record memory of up to 10 M samples; no screen, no keys, no stream. What its firmware does since
// 31.12.2026 - parts of a record in detail, a history, a mask test, a square wave - is in Vds3102.Features.cs. A settings pack is not acknowledged: the instrument answers only what it did not take as sent,
// with the group or a Problem. So after settings everything is asked for again ( GetState ), which the instrument
// answers after them: all groups, then Done. A stopped record keeps the settings it was taken with: a setting changed
// then brings no new capture, so nothing here waits for one. The instrument drops a viewer that is silent for a minute:
// an empty Subscription goes now and then. The page does the same things in viewer/core/drivers/vds3102.ts; the
// averaging is made here too, the instrument has none.

using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.VDS3102_;
using L = org.unirail.AdHocScope.VDS3102Link;
using On = org.unirail.AdHocScope.VDS3102Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.VDS3102;

namespace org.unirail.AdHocScope.VDS3102Link
{
    public partial class Connection
    {
        internal global::AdHocScope.Vds3102? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class Vds3102 : Gated, ITalk
    {
        const int Steps = 25;                       // codes of a division
        const int ScreenColumns = 1000, Divisions = 20;
        const int LevelLimit = 125, ZeroLimit = 12500, CodeLimit = 127;
        const int PositionMin = -150_000_000, PositionMax = 1_500_000_000;
        const int KeepAliveMs = 15_000;
        const int RollFrom = 23;                    // 100 ms/div: from here on a sweeping screen fills as it goes

        static readonly string[] Couplings = ["dc", "ac", "gnd"];  // Coupling
        static readonly string[] Acquires = ["sample", "avg", "peak"]; // BasicAcquire
        static readonly string[] TriggerModes = ["auto", "normal", "single"]; // BasicTriggerMode
        static readonly string[] Edges = ["rise", "fall"];         // Edge
        static readonly int[] Averaged = [4, 16, 64, 128];         // Averages

        readonly object gate = new();               // what was received, and who waits for it
        readonly object sending = new();            // the keep-alive sends beside the commands
        readonly Queue<Packs.Capture> shots = new();
        readonly Dictionary<int, int> heard = [];   // how many packs of each id came
        readonly Dictionary<int, int> done = [];    // Done of each request
        readonly List<(int Request, string Why)> problems = [];
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        Timer? alive;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        sealed class Side
        {
            public bool On, Invert, Limit;
            public Packs.Coupling Coupling;
            public int Range = 8, Zero;
        }

        /// <summary>The numbers of the trigger of one input: its own while the trigger is alternate, else the two are
        /// the same.</summary>
        sealed class Numbers
        {
            public D.TriggerKind Kind;
            public long Holdoff, Width, Time;       // holdoff in 100 ns, the times in 10 ns
            public Packs.Edge Slope;
            public int Level, Upper, Lower;
            public D.TimeCondition PulseWhen, SlopeWhen;
            public D.VideoStandard Standard;
            public D.VideoSync Sync;
            public int Line = 1;
        }

        Side[] sides = [new(), new()];
        Numbers[] numbers = [new(), new()];
        int timeBase = 17, position, averages, depth;
        Packs.BasicAcquire acquire;
        bool alternate, running = true, envelope = true;
        string? silent;                             // why the instrument sends no captures ( its FPGA gives no data )
        Action<string>? cut;                        // for the recorder: tells it that no captures will come
        D.TriggerSource source;
        Packs.BasicTriggerMode mode;
        int hysteresis = 14, tolerance = 5;
        D.TriggerState state;
        D.SpectrumSource spectrum;
        D.SyncOutput sync;
        bool passFail;
        D.Network? network;
        D.Security? security;
        byte[]? offered;                            // the instrument's public key of the pair PairOffer offers
        // Hz 0: no frequency. Edges, GateUs: the whole periods the counter counted and the time they took
        readonly (double Hz, ulong Edges, uint GateUs, long At)?[] counter = [null, null];
        int edited;                                 // while alternate: whose numbers are meant
        (int Channel, double Volts)? wantedLevel;   // volts at the input: sent again when its range or zero changes

        public D.Info? Identity { get; private set; }

        public Vds3102(string? gateway = null) : base(gateway ?? "") { }

        public override string Where
        {
            get
            {
                Connect();
                return $"{Constants.INSTRUMENT}, firmware {Identity?.firmware ?? "?"}, through the gateway at {gateway}";
            }
        }

        // ------------------------------------------------------------------------------------------- what the instrument can

        static readonly Profile profile = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1", "ch2"],
            Analog = "two inputs, 8 bit; 25 codes a division, 10 divisions: range= is all of them; src=ext: the trigger input",
            VoltsDiv = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6)], VoltsDivisions = 10, Ranges = true,
            TimeDiv = [.. Constants.PS_PER_DIV.Select(ps => ps * 1e-12)],
            Couplings = Couplings, Probes = [.. Constants.PROBE_TENTHS.Select(t => (int)t / 10)], Acquires = Acquires,
            Edges = Edges, Hysteresis = true, MaxRate = Constants.MAX_RATE_HZ, MaxLength = ScreenColumns,
            GeneratorOwn = "generator: a 3.3 V square wave 0.1 Hz .. 50 kHz on the sync connector ( ge )",
        };

        public override Profile Profile => profile;

        public override Limits Limits => new()
        {
            Analog = 2, LogicLines = 0, Generator = false, Stream = false,
            MaxRate = Constants.MAX_RATE_HZ, MaxRateBoth = Constants.MAX_RATE_HZ / 2, MaxRateLogic = 0,
            MaxLength = ScreenColumns, MaxLengthBoth = ScreenColumns, MaxLengthLogic = 0,
        };

        int ITalk.MaxFrame => 65536; // of a record of the memory a place is pointed at in a longer stretch than a screen

        // ------------------------------------------------------------------------------------------- the link

        static Vds3102()
        {
            On.VDS3102_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.VDS3102_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Took(p));
            On.VDS3102_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (p.time_base_hasValue) o.timeBase = Math.Min((int)p.time_base, Constants.PS_PER_DIV.Length - 1);
                if (p.position_hasValue) o.position = p.position;
                if (p.acquire_hasValue) o.acquire = p.acquire;
                if (p.averages_hasValue) o.averages = (int)p.averages;
                if (p.depth_hasValue) o.depth = (int)p.depth;
                if (p.envelope_hasValue) o.envelope = p.envelope;
            });
            On.VDS3102_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (p.alternate_hasValue) o.alternate = p.alternate;
                if (p.source_hasValue) o.source = p.source;
                if (p.mode_hasValue) o.mode = p.mode;
                if (p.hysteresis_hasValue) o.hysteresis = p.hysteresis;
                if (p.tolerance_hasValue) o.tolerance = p.tolerance;
                foreach (var n in o.Copies((int)p.channel))
                {
                    if (p.kind_hasValue) n.Kind = p.kind;
                    if (p.holdoff_hasValue) n.Holdoff = p.holdoff;
                }
            });
            On.VDS3102_EdgeTrigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                foreach (var n in o.Copies((int)p.channel))
                {
                    if (p.slope_hasValue) n.Slope = p.slope;
                    if (p.level_hasValue) n.Level = p.level;
                }
            });
            On.VDS3102_PulseTrigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                foreach (var n in o.Copies((int)p.channel))
                {
                    if (p.condition_hasValue) n.PulseWhen = p.condition;
                    if (p.width_hasValue) n.Width = p.width;
                    if (p.level_hasValue && n.Kind == D.TriggerKind.Pulse) n.Level = p.level;
                }
            });
            On.VDS3102_SlopeTrigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                foreach (var n in o.Copies((int)p.channel))
                {
                    if (p.condition_hasValue) n.SlopeWhen = p.condition;
                    if (p.time_hasValue) n.Time = p.time;
                    if (p.upper_hasValue) n.Upper = p.upper;
                    if (p.lower_hasValue) n.Lower = p.lower;
                }
            });
            On.VDS3102_VideoTrigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                foreach (var n in o.Copies((int)p.channel))
                {
                    if (p.standard_hasValue) n.Standard = p.standard;
                    if (p.sync_hasValue) n.Sync = p.sync;
                    if (p.line_hasValue) n.Line = p.line;
                }
            });
            On.VDS3102_Spectrum.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (p.hasValue) o.spectrum = p.source;
            });
            On.VDS3102_Outputs.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (p.sync_hasValue) o.sync = p.sync;
                if (p.pass_fail_hasValue) o.passFail = p.pass_fail;
            });
            On.VDS3102_Network.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.network = p);
            On.VDS3102_Security.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.security = p);
            On.VDS3102_PairOffer.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.offered = p._instrument_public?.ToArray());
            On.VDS3102_Acquisition.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (p.running_hasValue) o.running = p.running;
                if (p.state_hasValue) o.state = p.state;
            });
            On.VDS3102_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, _ => { });
            On.Capture.handlers += (p, c, _) => c.Owner?.Heard(Packs.Capture.__id_, o => o.Took(p));
            On.CounterReading.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
                o.counter[p.channel & 1] = ((double)(decimal)p.hertz, p.edges, p.gate_us, Environment.TickCount64));
            On.Done.handlers += (a, c, _) =>
            {
                int request = a.request(); // a header lives only during the call
                c.Owner?.Heard(-1, o => o.done[request] = o.done.GetValueOrDefault(request) + 1);
            };
            On.Problem.handlers += (p, a, c, _) =>
            {
                int request = a.request();
                var why = Refusal(p.fault, p.text);
                c.Owner?.Heard(-2, o =>
                {
                    o.problems.Add((request, why));
                    if (request != D.Subscription.__id_)
                        return;
                    o.silent = why; // the answer to "send captures": none will come
                    o.cut?.Invoke(why);
                });
            };
            RegisterQualified();
            RegisterFeatures();
            RegisterCommands();
            RegisterClients();
        }

        /// <summary>A Problem as a sentence: what kind it is and, where the instrument tells one, its own text.</summary>
        static string Refusal(Packs.Fault fault, string? text)
        {
            var (kind, otherwise) = fault switch
            {
                Packs.Fault.Busy => ("the instrument is busy", null),
                Packs.Fault.Failed => ("the instrument failed", null),
                Packs.Fault.Conflict => ("the instrument refused", "not with what is set now"),
                Packs.Fault.WrongScreen => ("the instrument refused", "wrong screen"),
                _ => ("the instrument refused", "not supported"),
            };
            return (string.IsNullOrEmpty(text) ? otherwise : text) is { } why ? $"{kind}: {why}" : kind;
        }

        /// <summary>What to do about a refusal of that request.</summary>
        static string Remedy(int request) =>
            request == D.RuntTrigger.__id_ || request == D.WindowTrigger.__id_ || request == D.DropoutTrigger.__id_ ?
                "runt, window and dropout need one input: tg alternate=off src=ch1|ch2" :
            request == D.ReadHistory.__id_ ? "hy tells how many captures are kept" :
            request == D.Generator.__id_ ? "tg src=ch1 frees the sync connector, then ge on" :
            request == D.Outputs.__id_ ? "while src=ext the sync connector is the trigger input: tg src=ch1 frees it" :
            request == D.ReadMemory.__id_ ? "me without ch1|ch2 reads what the record holds; for another input: ch chN on, r, me" :
            "nothing is changed by it; h <code> tells what the command needs";

        void Took(D.Vertical p) // under gate
        {
            var i = (int)p.channel & 1;
            var side = sides[i];
            if (p.on_hasValue) side.On = p.on;
            if (p.coupling_hasValue) side.Coupling = p.coupling;
            if (p.volts_div_hasValue) side.Range = Math.Min((int)p.volts_div, Constants.UV_PER_DIV.Length - 1);
            if (p.zero_hasValue) side.Zero = p.zero;
            if (p.invert_hasValue) side.Invert = p.invert;
            if (p.bandwidth_limit_hasValue) side.Limit = p.bandwidth_limit;
            heard[OfChannel(i)] = heard.GetValueOrDefault(OfChannel(i)) + 1; // each input answers for itself
        }

        static int OfChannel(int channel) => -10 - channel;

        /// <summary>Whose numbers a trigger pack tells.</summary>
        Numbers[] Copies(int channel) => alternate ? [numbers[channel & 1]] : numbers;

        void Took(Packs.Capture capture) // under gate
        {
            if (shots.Count == 160)
                shots.Dequeue(); // a reader slower than the instrument gets the newest
            shots.Enqueue(capture);
            framed?.Invoke(capture);
        }

        void Heard(int id, Action<Vds3102> keep)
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

        /// <summary>Waits until ready() is true; false: not within the time.</summary>
        bool Wait(Func<bool> ready, double milliseconds)
        {
            var until = Environment.TickCount64 + (long)milliseconds;
            lock (gate)
                while (!ready())
                {
                    Busy.Halt();
                    if (broken != null)
                        throw new ScopeException("link: " + broken, NoAnswer());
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
            silent = null;
            var pipe = new GatewayPipe(gateway, "/i");
            try
            {
                var id = pipe.Greeting();
                if (id != new L.Connection().id)
                    throw new ScopeException($"the instrument of the gateway is not the {Constants.INSTRUMENT} ( link {id} )", "start the command again");
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
            var cable = new Link(pipe, Broken); // no AdHoc frames: every line of this instrument delivers what was sent
            var made = new L.Connection { Owner = this };
            made.External(cable);
            cable.Start();
            (link, connection) = (cable, made);
            lock (gate)
            {
                (sides, numbers) = ([new(), new()], [new(), new()]);
                (qualifying, hires) = (new(), false);
                (Identity, network, security, counter[0], counter[1]) = (null, null, null, null, null);
                present = null;
                shots.Clear();
            }
            Send(c => L.Actor0.Start.send(new D.Subscription { settings = true, state = true }, c));
            Sync(8000);
            alive = new Timer(_ =>
            {
                try
                {
                    lock (sending)
                        L.Actor0.Start.send(new D.Subscription(), made); // nothing set: it only says that one is there
                }
                catch (Exception)
                {
                    // the link is going: the next command finds it so
                }
            }, null, KeepAliveMs, KeepAliveMs);
        }

        public override bool Lost => connection != null && !Open;

        protected override void Leave()
        {
            alive?.Dispose();
            alive = null;
            var was = link;
            link = null;
            was?.Dispose();
        }

        void Send(Func<L.Connection, bool> send)
        {
            var until = Environment.TickCount64 + 1000;
            while (true)
            {
                lock (sending)
                    if (send(connection!))
                        return;
                if (link is not { IsOpen: true } || Environment.TickCount64 > until) // the send queue is full
                    throw new ScopeException("link: " + (broken ?? "nothing is sent"), Again);
                Thread.Sleep(2);
            }
        }

        int Problems
        {
            get
            {
                lock (gate)
                    return problems.Count;
            }
        }

        /// <summary>Throws what the instrument has refused since that count of problems.</summary>
        void Refused(int since)
        {
            (int Request, string Why)[] told;
            lock (gate)
                told = [.. problems.Skip(since).Distinct()];
            if (told.Length > 0)
                throw new ScopeException(string.Join("; ", told.Select(p => p.Why).Distinct()), Remedy(told[0].Request));
        }

        /// <summary>Asks for all groups anew and waits for the Done that follows the last of them: what was sent before
        /// is taken then and the state here is whole.</summary>
        void Sync(double milliseconds = 4000)
        {
            // a gateway hands every viewer all the instrument says, the Done of another one's GetState too: these
            // groups must have come anew as well
            int[] ids =
            [
                D.Info.__id_, OfChannel(0), OfChannel(1), D.Horizontal.__id_, D.Trigger.__id_, D.EdgeTrigger.__id_,
                D.Acquisition.__id_,
            ];
            var before = ids.Select(Count).ToArray();
            int finished;
            lock (gate)
                finished = done.GetValueOrDefault(Packs.GetState.__id_);
            Send(c => L.Actor0.Start.send_GetState(c));
            if (!Wait(() => done.GetValueOrDefault(Packs.GetState.__id_) > finished &&
                            ids.Select((id, i) => heard.GetValueOrDefault(id) > before[i]).All(x => x), milliseconds))
                throw new ScopeException("no answer from the instrument", NoAnswer());
        }

        /// <summary>The settings as the instrument has them now.</summary>
        public void Refresh()
        {
            Connect();
            Sync();
        }

        /// <summary>Sends settings packs, waits until the instrument has taken them and throws what it refused. What it
        /// takes otherwise than sent ( limits ) is what State() then tells.</summary>
        void Commit(params Func<L.Connection, bool>[] sends) => Setting(() =>
        {
            Connect();
            var told = Problems;
            foreach (var send in sends)
                Send(send);
            Sync();
            Refused(told);
            Forget();
        });

        /// <summary>Sends an order and waits for the Done that names it; a Problem that names it is thrown.</summary>
        void Do(int request, Func<L.Connection, bool> send, double milliseconds, Func<bool>? meanwhile = null) => Setting(() =>
        {
            Connect();
            int before, told;
            lock (gate)
                (before, told) = (done.GetValueOrDefault(request), problems.Count);
            Send(send);
            if (!Wait(() => (meanwhile?.Invoke() ?? false) || done.GetValueOrDefault(request) > before ||
                            problems.Skip(told).Any(p => p.Request == request), milliseconds))
                throw new ScopeException("the instrument did not tell that it is done", "look at the instrument; " + Again);
            string? why;
            lock (gate)
                why = problems.Skip(told).Where(p => p.Request == request).Select(p => p.Why).FirstOrDefault();
            if (why != null)
                throw new ScopeException(why, Remedy(request));
        });

        void Forget()
        {
            lock (gate)
                shots.Clear();
        }

        // A settings pack starts with every field absent: only those set are changed.

        public void Change(D.Vertical p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.Horizontal p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.Trigger p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.EdgeTrigger p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.PulseTrigger p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.SlopeTrigger p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.VideoTrigger p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.Spectrum p) => Commit(c => L.Actor0.Start.send(p, c));
        public void Change(D.Outputs p) => Commit(c => L.Actor0.Start.send(p, c));

        void Acquiring(bool run) => Commit(c => L.Actor0.Start.send(new D.Acquisition { running = run }, c));

        // ------------------------------------------------------------------------------------------- scales

        /// <summary>The input whose copy of the trigger numbers is meant.</summary>
        int Edited => alternate ? edited : source == D.TriggerSource.CH2 ? 1 : source == D.TriggerSource.CH1 ? 0 : edited;

        bool External => !alternate && source == D.TriggerSource.External;

        /// <summary>Volts of a code of an input at the connector ( probe x1 ).</summary>
        double Unit(int channel) => Constants.UV_PER_DIV[sides[channel].Range] / 1e6 / Steps;

        /// <summary>Volts at the probe tip of a code: codes are counted from the middle of the screen.</summary>
        double VoltsOfCode(int channel, double code) => (code - sides[channel].Zero) * Unit(channel) * Probe(channel);

        double TimeDivSeconds => Constants.PS_PER_DIV[timeBase] * 1e-12;

        /// <summary>Samples a second of a capture: a screen of 1000 columns over 20 divisions, the converter at most.</summary>
        static double RateOf(int time) => Math.Min(Constants.MAX_RATE_HZ, ScreenColumns / (Divisions * Constants.PS_PER_DIV[time] * 1e-12));

        /// <summary>The slowest time base whose capture rate is not under the one wanted.</summary>
        static int ForRate(double rate)
        {
            var best = 0;
            for (var t = 0; t < Constants.PS_PER_DIV.Length; t++)
                if (RateOf(t) >= rate * 0.999)
                    best = t;
            return best;
        }

        /// <summary>The fastest time base whose screen lasts the span.</summary>
        static int ForSpan(double span)
        {
            for (var t = 0; t < Constants.PS_PER_DIV.Length; t++)
                if (Divisions * Constants.PS_PER_DIV[t] * 1e-12 >= span * 0.999)
                    return t;
            return Constants.PS_PER_DIV.Length - 1;
        }

        /// <summary>Where the trigger stands, per cent of the screen from its left edge.</summary>
        double Pretrigger => (500 - position) / 10.0;

        static int PositionOf(double pre) => (int)Math.Clamp(Math.Round(500 - pre * 10), PositionMin, PositionMax);

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        /// <summary>The finest V/div whose ten divisions hold that many volts at the probe tip.</summary>
        static D.Range ForRange(double volts, int probe)
        {
            var i = 0;
            while (i < Constants.UV_PER_DIV.Length - 1 && Constants.DIVISIONS_Y * (Constants.UV_PER_DIV[i] / 1e6) * probe < volts * 0.999)
                i++;
            return (D.Range)i;
        }

        // ------------------------------------------------------------------------------------------- words

        string VerticalWords(int i)
        {
            var s = sides[i];
            if (!s.On)
                return $"ch{i + 1} off";
            var per = Constants.UV_PER_DIV[s.Range] / 1e6 * Probe(i);
            return $"ch{i + 1}: range{i + 1}={Units.Volts(per * Constants.DIVISIONS_Y)} ( {Units.Si(per, "V")}/div, window " +
                   $"{Units.Volts(VoltsOfCode(i, -CodeLimit))} .. {Units.Volts(VoltsOfCode(i, CodeLimit))} ) coupling{i + 1}={Couplings[(int)s.Coupling]} " +
                   $"probe{i + 1}={Probe(i)} zero={Units.Fixed(s.Zero / (double)Steps, 2)}div{(s.Invert ? " invert=on" : "")}{(s.Limit ? " bw=20MHz" : "")}";
        }

        static string Duration(long units, double unit) => Units.Si(units * unit, "s");

        static string When(D.TimeCondition c, string positive, string negative) =>
            $"{((int)c < 3 ? positive : negative)} {new[] { "longer than", "equal to", "shorter than" }[(int)c % 3]}";

        string LevelWords(int i, int code) => External ? $"code {code}" : Units.Volts(VoltsOfCode(i, code));

        /// <summary>The trigger of one input in words.</summary>
        string NumbersWords(int i)
        {
            var n = numbers[i];
            var at = External ? i : alternate ? i : Edited;
            var what = n.Kind switch
            {
                D.TriggerKind.Edge => $"edge={Edges[(int)n.Slope]} level={LevelWords(at, n.Level)}",
                D.TriggerKind.Pulse => $"{When(n.PulseWhen, "positive", "negative")} {Duration(n.Width, 1e-8)} level={LevelWords(at, n.Level)}",
                D.TriggerKind.Slope => $"{When(n.SlopeWhen, "rise", "fall")} {Duration(n.Time, 1e-8)} upper={LevelWords(at, n.Upper)} lower={LevelWords(at, n.Lower)}",
                _ => $"video {n.Standard} sync={VideoSyncs[(int)n.Sync]} line={n.Line}",
            };
            return $"kind={n.Kind.ToString().ToLowerInvariant()} {what}{(n.Holdoff > 1 ? $" holdoff={Duration(n.Holdoff, 1e-7)}" : "")}";
        }

        string TriggerWords()
        {
            var noise = $"hyst={hysteresis} codes" + (External ? ", the sync connector is the trigger input" : $" ( {Units.Volts(hysteresis * Unit(Edited) * Probe(Edited))} )");
            // the state in the words of the mode that is set: the instrument says "auto" for a normal trigger that waits too
            var now = !running ? mode == Packs.BasicTriggerMode.Single && !alternate ? "shot taken, held" : "stopped" :
                !alternate && mode == Packs.BasicTriggerMode.Single ? state == D.TriggerState.Triggered ? "triggered" : "armed, waiting for the event" :
                Qualified != null ? "waits for the event" :
                !alternate && mode == Packs.BasicTriggerMode.Normal && state == D.TriggerState.Auto ? "waits for the event" :
                state.ToString().ToLowerInvariant();
            if (alternate)
                return $"alternate trigger, always auto, {noise}; {now}\n  ch1: {NumbersWords(0)}\n  ch2: {NumbersWords(1)}";
            if (Qualified is { } qualified)
                return $"trig={(mode == Packs.BasicTriggerMode.Single ? "single" : "normal")} src=ch{Edited + 1} {QualifiedWords(qualified)} {noise}; " +
                       $"{now}; qualified by the instrument: no capture without the event";
            return $"trig={TriggerModes[(int)mode]} src={(External ? "ext" : $"ch{Edited + 1}")} {NumbersWords(Edited)} {noise}; {now}";
        }

        /// <summary>The settings as the instrument told them last.</summary>
        string Settings()
        {
            lock (gate)
            {
                var both = sides[0].On && sides[1].On;
                var inputs = both ? "both" : sides[1].On ? "ch2" : "one";
                var averaging = acquire == Packs.BasicAcquire.Average ? $" of {Averaged[averages]} ( made on the computer )" : "";
                var fft = spectrum != D.SpectrumSource.Off ? $"\nfft sampling {SpectrumWords[(int)spectrum]}: a capture is 2048 samples for a spectrum" : "";
                return $"""
                    mode={inputs} acq={Acquires[(int)acquire]}{averaging}{(hires ? " hires=on" : "")} span={Units.Si(Divisions * TimeDivSeconds, "s", 3)} ( {Units.Si(TimeDivSeconds, "s")}/div ) rate={Units.Si(RateOf(timeBase), "Hz")} of a capture, pre={Units.Fixed(Pretrigger, 1)}% depth={DepthWords[depth]} of the record memory
                    {TriggerWords()}
                    {VerticalWords(0)}
                    {VerticalWords(1)}{fft}{CompanyLine()}
                    """;
            }
        }

        // the bits of Info.languages, from the lowest
        static readonly string[] Languages =
        [
            "Chinese", "Traditional Chinese", "English", "French", "Spanish", "Russian", "German", "Polish", "Portuguese",
            "Italian", "Japanese", "Korean",
        ];

        static string LanguageWords(int bits) =>
            string.Join(", ", Languages.Where((_, i) => (bits >> i & 1) != 0)) is { Length: > 0 } some ? some : "none";

        string LanWords() => security is not { } s ? "not told" :
            s.lan switch { D.LanSecurity.Open => "open", D.LanSecurity.Encrypted => "encrypted", _ => "closed: its keys are damaged" } +
            (s.lan_keys ? ", made over an open network: no updates over it" : "") +
            (s.over_cable ? "; this session is the USB cable" : "; this session is over the LAN");

        public override string Info()
        {
            Refresh();
            var i = Identity!;
            return $"""
                {Where}
                serial {(i.serial is { Length: > 0 } sn ? sn : "none")}, {(i.hardware is { Length: > 0 } hw ? hw : "hardware not told")}
                two inputs to 1 GS/s; no screen, no keys, no gap-free stream; record memory up to 10M samples ( me );
                a square wave on the sync connector ( ge ), history ( hy ), mask test ( mk ), parts in detail ( zm )
                identity of the maker: languages {LanguageWords(i.languages)}; OEM logo {i.oem_logo}
                LAN: {LanWords()}
                {Profile}
                """;
        }

        public override string State()
        {
            Refresh();
            return Settings();
        }

        // ------------------------------------------------------------------------------------------- settings

        static D.TriggerSource SourceOf(string word) => word.ToLowerInvariant() switch
        {
            "ch1" => D.TriggerSource.CH1,
            "ch2" => D.TriggerSource.CH2,
            "ext" or "external" => D.TriggerSource.External,
            _ => throw new ScopeException($"bad value src={word}", "src=ch1|ch2|ext"),
        };

        /// <summary>level=mid is the instrument's own: it keeps the middle of each record it takes.</summary>
        protected override bool SetsMiddle(Setup setup) => true;

        /// <summary>Throws when the instrument has no middle to put the level in.</summary>
        void Centrable(bool external)
        {
            if (external)
                throw new ScopeException("the external trigger input is not measured: there is no middle to put the level in",
                    "give its code: tg code=-125..125");
            if (Qualified != null)
                return;
            if (numbers.All(n => n.Kind == D.TriggerKind.Video))
                throw new ScopeException("the video trigger has no level", "tg kind=edge");
        }

        /// <summary>Every setting a command changes, as the commands that set it: the inputs before what is measured in
        /// their scale, what a trigger is before its numbers, run or stop last. Numbers of every kind of trigger are
        /// told, so that a change of a kind that is not in use is seen too.</summary>
        // the level of a trigger is kept and set back as the code of the instrument, and told in volts
        internal override string Readable(string change)
        {
            var code = System.Text.RegularExpressions.Regex.Match(change, @"^tg (?:src=ch(\d) )?code=(?:[^>]*>)?(-?\d+)$");
            if (!code.Success || External)
                return change;
            var input = code.Groups[1].Success ? code.Groups[1].Value[0] - '1' : Edited;
            return $"tg {(code.Groups[1].Success ? $"src=ch{input + 1} " : "")}level={LevelWords(input, int.Parse(code.Groups[2].Value))}";
        }

        public override IReadOnlyList<string> Snapshot()
        {
            Refresh();
            var features = FeatureLines(); // asks for them; stopped: the mask test may have done it
            var lines = SettingLines();
            var last = lines.FindIndex(l => l is "run" or "stop");
            lines.InsertRange(last < 0 ? lines.Count : last, features);
            return lines;
        }

        public override string? Itself(string setting) => setting == "stop" && maskTest is { StopOnFail: true, Failed: > 0 } ?
            $"the acquisition is stopped, and the mask test ( stop=on ) has {maskTest.Failed} failed record(s): it stops the instrument on a failing one. c shows the record held, r goes on" : null;

        List<string> SettingLines()
        {
            static string On(bool on) => on ? "on" : "off";
            static string Volt(double v) => v < 0.9995 ? $"{Units.Fixed(v * 1000, 0)}mV" : $"{Units.Fixed(v, 0)}V";
            static string Time(long units, double unit) => Units.Si(units * unit, "s", 10);
            lock (gate)
            {
                var lines = new List<string>
                {
                    $"channel ch1 probe={Probe(0)}", $"channel ch2 probe={Probe(1)}",
                    $"fft {SpectrumWords[(int)spectrum]}", // the mode switches the inputs by itself: before them
                };
                if (sides[0].On || sides[1].On)
                    lines.Add($"set mode={(sides[0].On && sides[1].On ? "both" : sides[1].On ? "ch2" : "one")}");
                for (var i = 0; i < 2; i++)
                {
                    var s = sides[i];
                    var ch = $"channel ch{i + 1}";
                    lines.Add($"{ch} coupling={Couplings[(int)s.Coupling]}");
                    lines.Add($"{ch} vdiv={Volt(Constants.UV_PER_DIV[s.Range] / 1e6 * Probe(i))}");
                    lines.Add($"{ch} zero={Units.Fixed(s.Zero / (double)Steps, 2)}div");
                    lines.Add($"{ch} invert={On(s.Invert)}");
                    lines.Add($"{ch} bw={On(s.Limit)}");
                }

                lines.Add($"timebase div={Units.Si(TimeDivSeconds, "s")}");
                lines.Add($"timebase depth={DepthWords[depth]}");
                lines.Add($"timebase acq={Acquires[(int)acquire]}");
                lines.Add($"timebase averages={Averaged[averages]}");
                lines.Add($"timebase envelope={On(envelope)}");
                lines.Add($"timebase hires={On(hires)}");
                lines.Add($"timebase pre={Units.Fixed(Pretrigger, 1)}%");
                lines.Add($"trigger alternate={On(alternate)}");
                if (!alternate)
                    lines.Add($"trigger src={(External ? "ext" : $"ch{Edited + 1}")}");
                foreach (var i in alternate ? [0, 1] : new[] { Edited })
                {
                    var n = numbers[i];
                    var of = alternate ? $"src=ch{i + 1} " : "";
                    // a qualified trigger takes the place of the kind: edge= and code= would set its own numbers then
                    var qualified = alternate ? null : Qualified;
                    lines.Add($"trigger {of}kind={qualified ?? KindWords[(int)n.Kind]}");
                    if (qualified == null && n.Kind == D.TriggerKind.Edge)
                        lines.Add($"trigger {of}edge={Edges[(int)n.Slope]}");
                    if (qualified == null && n.Kind is D.TriggerKind.Edge or D.TriggerKind.Pulse)
                        lines.Add($"trigger {of}code={n.Level}");
                    lines.Add($"pulse {of}polarity={(n.PulseWhen < D.TimeCondition.NegativeLonger ? "pos" : "neg")}");
                    lines.Add($"pulse {of}when={Conditions[(int)n.PulseWhen % 3]}");
                    if (n.Width > 0)
                        lines.Add($"pulse {of}width={Time(n.Width, 1e-8)}");
                    lines.Add($"slope {of}polarity={(n.SlopeWhen < D.TimeCondition.NegativeLonger ? "rise" : "fall")}");
                    lines.Add($"slope {of}when={Conditions[(int)n.SlopeWhen % 3]}");
                    if (n.Time > 0)
                        lines.Add($"slope {of}time={Time(n.Time, 1e-8)}");
                    lines.Add($"slope {of}uppercode={n.Upper} lowercode={n.Lower}");
                    lines.Add($"video {of}standard={Standards[(int)n.Standard]}");
                    lines.Add($"video {of}sync={VideoSyncs[(int)n.Sync]}");
                    if (n.Line > 0)
                        lines.Add($"video {of}line={n.Line}");
                    lines.Add($"trigger {of}holdoff={Time(n.Holdoff, 1e-7)}");
                }

                lines.AddRange(QualifiedLines());
                if (hysteresis is >= 1 and <= 60)
                    lines.Add($"trigger hyst={hysteresis}");
                if (tolerance is >= 1 and <= 50)
                    lines.Add($"trigger tolerance={tolerance}");
                if (!alternate)
                    lines.Add($"trigger mode={TriggerModes[(int)mode]}");
                lines.Add($"outputs sync={SyncWords[(int)sync]}");
                lines.Add($"outputs passfail={On(passFail)}");
                // a single shot stops by itself: armed or done is not a setting then
                if (alternate || mode != Packs.BasicTriggerMode.Single)
                    lines.Add(running ? "run" : "stop");
                return lines;
            }
        }

        protected override void Apply(Setup s)
        {
            // len= without a rate or a span would be lost: common commands give it together with one of them
            if (s.Length != null && s.Rate == null && s.Span == null)
                throw new ScopeException("len= is not taken: a capture is the screen of 1000 columns",
                    "the time of it: span= or rate=; the record memory: tb depth=1k|10k|100k|1M|10M");
            Refresh();
            var middle = s.Level is { } asked && double.IsNaN(asked);
            if (middle) // refused before anything is sent
                Centrable(!alternate && (s.Source is { } named ? SourceOf(named) == D.TriggerSource.External : External));
            var sends = new List<Func<L.Connection, bool>>();

            // ---- the inputs: first those that come on, then those that go off ( the instrument keeps one on )
            bool[] on = [sides[0].On, sides[1].On];
            if (s.Mode is { } wanted)
                on = wanted.ToLowerInvariant() switch
                {
                    "one" => [true, false],
                    "ch2" => [false, true],
                    "both" => [true, true],
                    _ => throw new ScopeException($"bad value mode={wanted}", "mode=one|ch2|both"),
                };
            var changes = new List<D.Vertical>();
            for (var i = 0; i < 2; i++)
            {
                var v = new D.Vertical { channel = (Packs.TwoChannels)i };
                var changed = false;
                if (on[i] != sides[i].On)
                    (v.on, changed) = (on[i], true);
                if ((i == 0 ? s.Coupling1 : s.Coupling2) is { } coupling)
                    (v.coupling, changed) = ((Packs.Coupling)OneOf(coupling, Couplings, $"coupling{i + 1}"), true);
                if ((i == 0 ? s.Range1 : s.Range2) is { } full)
                {
                    (v.volts_div, changed) = (ForRange(full, Probe(i)), true);
                    RangeTaken($"range{i + 1}={Units.Volts(full)}", full, v.volts_div, i);
                }
                if (changed)
                    changes.Add(v);
            }
            foreach (var v in changes.OrderBy(v => v.on_hasValue && !v.on))
                sends.Add(c => L.Actor0.Start.send(v, c));

            // ---- the time base: rate and length follow it
            var h = new D.Horizontal();
            var moved = false;
            if (s.Acquire is { } acq)
                (h.acquire, moved) = ((Packs.BasicAcquire)OneOf(acq, Acquires, "acq"), true);
            if (s.Rate != null || s.Span != null)
            {
                if (s.Span is <= 0 || s.Rate is <= 0)
                    throw new ScopeException("bad value span or rate", "for example span=10ms, rate=1M");
                (h.time_base, moved) = ((byte)(s.Rate is { } rate ? ForRate(rate) : ForSpan(s.Span!.Value)), true);
            }
            if (s.Pretrigger is { } pre)
                (h.position, moved) = (PositionOf(pre), true);
            if (moved)
                sends.Add(c => L.Actor0.Start.send(h, c));

            // ---- the trigger: what it is first, its level and slope after, in the scale it has then
            var was = Points(Edited);
            var wasExternal = External;
            var t = new D.Trigger { channel = (Packs.TwoChannels)Edited };
            var trigger = false;
            if (s.Source is { } word)
            {
                var src = SourceOf(word);
                if (alternate)
                    edited = src != D.TriggerSource.External ? (int)src : throw new ScopeException("no external input while the trigger is alternate", "tg alternate=off");
                else
                {
                    (t.source, trigger) = (src, true);
                    if (src != D.TriggerSource.External)
                        t.channel = (Packs.TwoChannels)(edited = (int)src);
                }
            }
            if (s.Trigger is { } sweep)
            {
                if (alternate && sweep.ToLowerInvariant() != "auto")
                    throw new ScopeException("the alternate trigger is always auto", "tg alternate=off");
                if (!alternate)
                    (t.mode, trigger) = ((Packs.BasicTriggerMode)OneOf(sweep, TriggerModes, "trig"), true);
            }
            if (trigger)
                sends.Add(c => L.Actor0.Start.send(t, c));
            if (s.Trigger != null)
                sends.Add(c => L.Actor0.Start.send(new D.Acquisition { running = true }, c));
            if (sends.Count > 0)
                Commit([.. sends]);

            var at = Edited;
            if (Qualified is { } apart && s.Trigger?.ToLowerInvariant() == "auto")
            {
                Unqualify();
                Console.WriteLine($"the {apart} trigger is off: it has no auto mode");
            }
            // while alternate src= only picks whose numbers are meant: the level of the picked input is its own
            var keep = !wasExternal && !(alternate && was.Channel != at);
            if (s.Edge is { } edge)
                Direction((Packs.Edge)OneOf(edge, Edges, "edge"));
            if (middle)
                LevelToMiddle();
            else if (s.Level is { } level)
            {
                if (External)
                    throw new ScopeException("the external trigger input has no scale in volts", "give its code: tg code=-125..125");
                SendLevel(level / Probe(at), strict: true);
            }
            else if (keep)
                KeepPoints(was, at); // the level stays at its voltage
            if (s.Hysteresis is { } hyst)
            {
                var codes = (int)Math.Round(hyst / (Unit(at) * Probe(at)));
                if (External || codes is < 0 or > 60)
                    throw new ScopeException($"bad value hyst={Units.Volts(hyst)}", External ? "give codes: tg hyst=1..60" :
                        $"1..60 codes of ch{at + 1}: up to {Units.Volts(60 * Unit(at) * Probe(at))}");
                Change(new D.Trigger { channel = (Packs.TwoChannels)at, hysteresis = (byte)Math.Max(1, codes) });
            }
        }

        /// <summary>The trigger points of an input as volts at the connector, with the scale they were in.</summary>
        (int Channel, int Range, int Zero, double Level, double Upper, double Lower) Points(int i)
        {
            var (s, (level, upper, lower)) = (sides[i], TriggerCodes(numbers[i]));
            double Volts(int code) => (code - s.Zero) * Unit(i);
            return (i, s.Range, s.Zero, Volts(level), Volts(upper), Volts(lower));
        }

        /// <summary>The instrument keeps the codes of the trigger when a range or zero changes: they are sent anew so that
        /// the trigger of input i stays at the voltage it had. was: of the input that was watched before.</summary>
        void KeepPoints((int Channel, int Range, int Zero, double Level, double Upper, double Lower) was, int i)
        {
            if (External || !alternate && i != Edited || Qualified == null && numbers[i].Kind == D.TriggerKind.Video ||
                (was.Channel, was.Range, was.Zero) == (i, sides[i].Range, sides[i].Zero))
                return;
            sbyte Code(double volts)
            {
                var code = Math.Round(volts / Unit(i)) + sides[i].Zero;
                if (code is >= -LevelLimit and <= LevelLimit)
                    return (sbyte)code;
                var cut = Math.Clamp(code, -LevelLimit, LevelLimit);
                // in auto the screen is taken with or without a crossing: nothing waits for this level
                if (mode != Packs.BasicTriggerMode.Auto || Qualified != null)
                    Console.WriteLine($"the trigger level of ch{i + 1}, {Units.Volts(volts * Probe(i))}, is off the screen now: " +
                                      $"it is at {Units.Volts(VoltsOfCode(i, cut))}");
                return (sbyte)cut;
            }
            var meant = edited;
            edited = i; // while alternate the numbers of each input are its own
            if (Qualified is "runt" or "window" && was.Channel == i) // two thresholds, each at its own voltage
                Thresholds(Code(was.Upper), Code(was.Lower));
            else if (Qualified == null && numbers[i].Kind == D.TriggerKind.Slope && was.Channel == i)
                Change(new D.SlopeTrigger { channel = (Packs.TwoChannels)i, upper = Code(was.Upper), lower = Code(was.Lower) });
            else // a level asked for in volts earlier holds even where the screen had cut it off
            {
                var volts = Wanted(i, was) ?? was.Level;
                SendLevelCode(Code(volts));
                Want((i, volts));
            }
            edited = meant;
        }

        /// <summary>The level of the trigger of the edited input, volts at the connector.</summary>
        void SendLevel(double volts, bool strict)
        {
            var i = Edited;
            var code = (int)Math.Round(volts / Unit(i)) + sides[i].Zero;
            if (strict && code is < -LevelLimit or > LevelLimit)
            {
                double p = Probe(i);
                throw new ScopeException($"level={Units.Volts(volts * p)} is off the screen of ch{i + 1}, " +
                                         $"{Units.Volts(VoltsOfCode(i, -LevelLimit))}..{Units.Volts(VoltsOfCode(i, LevelLimit))}",
                    "give one inside it, set the range or the zero, or level=mid");
            }
            SendLevelCode(Math.Clamp(code, -LevelLimit, LevelLimit));
            Want((i, volts));
        }

        /// <summary>The level as codes above the middle of the screen, for the kind of trigger that is set.</summary>
        void SendLevelCode(int code)
        {
            if (Qualified != null)
            {
                MoveQualified(code);
                return;
            }
            var i = Edited;
            var n = numbers[i];
            var channel = (Packs.TwoChannels)i;
            switch (n.Kind)
            {
                case D.TriggerKind.Edge:
                    Change(new D.EdgeTrigger { channel = channel, level = (sbyte)code });
                    break;
                case D.TriggerKind.Pulse:
                    Change(new D.PulseTrigger { channel = channel, level = (sbyte)code });
                    n.Level = code;
                    break;
                case D.TriggerKind.Slope: // the thresholds keep their distance, their middle is the level
                    var half = Math.Max(1, (int)Math.Round((n.Upper - n.Lower) / 2.0));
                    half = Math.Min(half, LevelLimit);
                    var middle = Math.Clamp(code, half - LevelLimit, LevelLimit - half);
                    Change(new D.SlopeTrigger { channel = channel, upper = (sbyte)(middle + half), lower = (sbyte)(middle - half) });
                    n.Level = middle;
                    break;
                default:
                    throw new ScopeException("the video trigger has no level", "tg kind=edge");
            }
        }

        /// <summary>Rising or falling: the slope of the edge trigger, the polarity of the pulse, slope and runt
        /// triggers.</summary>
        void Direction(Packs.Edge edge)
        {
            if (Qualified == "runt")
            {
                Change(new D.RuntTrigger { polarity = edge });
                return;
            }
            if (Qualified is { } apart)
                throw new ScopeException($"the {apart} trigger has no edge", apart == "window" ? "see h bd" : "see h do");
            var i = Edited;
            var n = numbers[i];
            var channel = (Packs.TwoChannels)i;
            D.TimeCondition Turned(D.TimeCondition c) => (D.TimeCondition)((int)c % 3 + 3 * (int)edge);
            switch (n.Kind)
            {
                case D.TriggerKind.Edge:
                    Change(new D.EdgeTrigger { channel = channel, slope = edge });
                    break;
                case D.TriggerKind.Pulse:
                    Change(new D.PulseTrigger { channel = channel, condition = Turned(n.PulseWhen) });
                    break;
                case D.TriggerKind.Slope:
                    Change(new D.SlopeTrigger { channel = channel, condition = Turned(n.SlopeWhen) });
                    break;
                default:
                    throw new ScopeException("the video trigger has no edge", "tg kind=edge");
            }
        }

        /// <summary>The noise reject for a swing of the signal, as the page does it: an eighth of it, 4 .. 14 codes.</summary>
        static int NoiseReject(double swingCodes) => (int)Math.Clamp(Math.Round(swingCodes / 8), 4, 14);

        // ------------------------------------------------------------------------------------------- auto setup

        protected override void Widest(int channel) =>
            Change(new D.Vertical { channel = (Packs.TwoChannels)channel, volts_div = D.Range.V5, zero = 0 });

        /// <summary>The finest V/div that shows the signal within eight divisions, its middle put in the middle.</summary>
        protected override void FitRange(string source, double min, double max)
        {
            var i = source == "ch2" ? 1 : source == "ch1" ? 0 : -1;
            if (i < 0 || !sides[i].On)
                return;
            var channel = (Packs.TwoChannels)i;
            for (var tries = 0; tries < 5; tries++)
            {
                var c = Force();
                if (c.Channels.Find(x => x.Name == source) is not { } input)
                    return;
                var (low, high) = Measure.Range(input.Volts);
                var one = (input.High - input.Low) / 255;
                if (low <= input.Low + 1.5 * one || high >= input.High - 1.5 * one) // cut: look wider first
                {
                    if (sides[i].Range == Constants.UV_PER_DIV.Length - 1 && sides[i].Zero == 0)
                        break; // beyond the widest range
                    Widest(i);
                    continue;
                }
                var fit = 0;
                for (; fit < Constants.UV_PER_DIV.Length - 1; fit++)
                {
                    var per = Constants.UV_PER_DIV[fit] / 1e6 * Probe(i);
                    // the offset DAC reaches some 11 divisions on the coarse ranges
                    if (high - low <= 8 * per && Math.Abs((high + low) / 2) <= 11 * per)
                        break;
                }
                var chosen = Constants.UV_PER_DIV[fit] / 1e6 * Probe(i);
                var zero = (short)Math.Clamp(Math.Round(-(high + low) / 2 / chosen * Steps), -ZeroLimit, ZeroLimit);
                if (fit == sides[i].Range && Math.Abs(zero - sides[i].Zero) <= 10)
                    break;
                Change(new D.Vertical { channel = channel, volts_div = (D.Range)fit, zero = zero });
            }
            if (wantedLevel is { } level && level.Channel == i && !External && Edited == i && numbers[i].Kind != D.TriggerKind.Video)
                SendLevel(level.Volts, strict: false); // the code of the level moved with the range
        }

        public override Capture Auto(string source = "ch1")
        {
            source = source.ToLowerInvariant();
            if (source.StartsWith('d'))
                throw new ScopeException("this instrument has no logic inputs", "use ch1");
            if (source is not ("ch1" or "ch2" or "both" or "ch1+2"))
                throw new ScopeException($"no source {source}", "a ch1|ch2|both");
            var both = source is "both" or "ch1+2";
            var i = source == "ch2" ? 1 : 0;
            var watched = $"ch{i + 1}";
            Refresh();
            if (alternate)
                Change(new D.Trigger { channel = (Packs.TwoChannels)i, alternate = false });
            if (spectrum != D.SpectrumSource.Off)
                Change(new D.Spectrum { source = D.SpectrumSource.Off });
            Want(null);
            if (Qualified != null)
                Unqualify();
            Set(new Setup { Mode = both ? "both" : i == 1 ? "ch2" : "one", Acquire = "sample", Trigger = "auto", Source = watched, Pretrigger = 50, Span = 0.02 });
            Change(new D.Trigger { channel = (Packs.TwoChannels)i, kind = D.TriggerKind.Edge });
            Widest(i);
            if (both)
                Widest(1 - i);
            FitRange(watched, 0, 0);

            double? frequency = null;
            foreach (var span in new[] { 10e-6, 100e-6, 1e-3, 10e-3, 100e-3, 1.0 })
            {
                Set(new Setup { Span = span });
                var m = (Take(1) ?? Force()).Measure(watched);
                if (m.Pp > 6 * Unit(i) * Probe(i) && m.Rises.Length >= 3 && m.Freq is { } f)
                {
                    frequency = f;
                    break;
                }
            }
            Set(new Setup { Span = frequency is { } hz ? 4 / hz : 0.02 });
            FitRange(watched, 0, 0);
            if (both)
                FitRange($"ch{2 - i}", 0, 0);
            var seen = (Take(3) ?? Force()).Measure(watched);
            var swing = seen.Pp / (Unit(i) * Probe(i));
            if (swing >= 6)
            {
                Set(new Setup { Edge = "rise", Level = (seen.Min + seen.Max) / 2 });
                Change(new D.Trigger { channel = (Packs.TwoChannels)i, hysteresis = (byte)NoiseReject(swing) });
            }
            return Keep(Take(3) ?? Force());
        }

        // ------------------------------------------------------------------------------------------- captures

        /// <summary>The instrument sends captures, and tells its settings and state. Once on they stay on: other viewers
        /// may watch them.</summary>
        void Frames()
        {
            Connect();
            lock (gate)
                silent = null; // the instrument says it again if it still holds
            Send(c => L.Actor0.Start.send(new D.Subscription { captures = true, settings = true, state = true }, c));
        }

        /// <summary>Throws why the instrument has answered the order for captures with a Problem.</summary>
        void Silent()
        {
            lock (gate)
                if (silent != null)
                    throw new ScopeException("the instrument refused: " + silent, "restart it: rs confirm=yes");
        }

        // a watch: the acquisition must run
        protected override IDisposable? Series()
        {
            Refresh();
            if (!running)
                Acquiring(true);
            Frames();
            return null;
        }

        /// <summary>A capture of the settings as they are: one taken before a change is passed over.</summary>
        bool Matches(Packs.Capture shot)
        {
            if (spectrum != D.SpectrumSource.Off)
                return true;
            var seen = 0;
            foreach (var block in shot._blocks ?? [])
                foreach (var slot in block._slots ?? [])
                {
                    var i = slot.channel & 1;
                    var side = sides[i];
                    // 1000L: at 5 V/div the nanovolts of a division do not fit 32 bits
                    if (slot.nv_per_code != Constants.UV_PER_DIV[side.Range] * 1000L / Steps || slot.zero_q8 != side.Zero * 256)
                        return false;
                    seen |= 1 << i;
                }
            return seen == ((sides[0].On ? 1 : 0) | (sides[1].On ? 2 : 0));
        }

        /// <summary>The screen fills as the samples come ( 100 ms/div and slower while it sweeps ).</summary>
        bool Rolling => running && timeBase >= RollFrom && spectrum == D.SpectrumSource.Off && (alternate || mode == Packs.BasicTriggerMode.Auto);

        /// <summary>A screen that fills as the samples come is complete. The record of a stopped instrument is what it is:
        /// no more of it comes, and it keeps its own time base.</summary>
        bool Whole(Packs.Capture shot)
        {
            if (!Rolling)
                return true;
            var block = shot._blocks?.FirstOrDefault(b => b._slots is { Count: > 0 } && b.tick_hz > 0);
            return block == null || (block._codes?.Count ?? 0) / block._slots!.Count * (double)block.period / block.tick_hz >= 0.95 * Divisions * TimeDivSeconds;
        }

        /// <summary>The next whole capture; at the end of the time the last part of one; null: none.</summary>
        Packs.Capture? Next(double waitSeconds)
        {
            var window = Divisions * TimeDivSeconds;
            var until = Environment.TickCount64 + (long)((waitSeconds + Math.Min(1.2 * window, 60)) * 1000) + 300;
            // a screen that fills as it goes holds what was there before the command ( a probe not yet moved ): one screen
            // is waited for, so that all of it is new
            var fresh = Rolling ? Environment.TickCount64 + (long)(window * 1000) + 100 : 0;
            using var filling = fresh > 0 && window >= 1 ? Busy.Step("a screen of new samples fills", window) : null;
            until = Math.Max(until, fresh + 1000);
            Packs.Capture? part = null;
            while (true)
            {
                var came = Wait(() => shots.Count > 0 || silent != null, Math.Max(0, until - Environment.TickCount64));
                Silent();
                if (!came)
                    return part;
                Packs.Capture? shot;
                lock (gate)
                    if (!shots.TryDequeue(out shot))
                        continue;
                if (!running || Matches(shot)) // a held capture stays as it was taken
                {
                    if (Whole(shot) && (!running || Environment.TickCount64 >= fresh))
                        return shot;
                    part = shot;
                }
                if (Environment.TickCount64 >= until)
                    return part;
            }
        }

        // the single shot: what stands when the instrument has stopped. A capture held from before the arm may come late,
        // and the state that says the acquisition stopped comes before or after the capture of the shot.
        Packs.Capture? Fired(double waitSeconds)
        {
            var until = Environment.TickCount64 + (long)((waitSeconds + Math.Min(1.2 * Divisions * TimeDivSeconds, 60)) * 1000) + 300;
            var came = Wait(() => !running || silent != null, Math.Max(0, until - Environment.TickCount64));
            Silent();
            if (!came)
                return null;
            Wait(() => shots.Count > 0, 2000);
            Busy.Sleep(150);
            Packs.Capture? last = null;
            lock (gate)
                while (shots.TryDequeue(out var shot))
                    if (last == null || Whole(shot))
                        last = shot;
            return last;
        }

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            var single = !alternate && mode == Packs.BasicTriggerMode.Single;
            var held = false;
            if (single) // one shot: each capture asked for arms the trigger anew
            {
                Frames();
                Thread.Sleep(150); // the capture a stopped instrument holds comes now: it is not the shot
                Forget();
                lock (gate)
                    running = true; // as asked; the instrument says when the shot has stopped it
                Send(c => L.Actor0.Start.send(new D.Acquisition { running = true }, c));
            }
            else
            {
                held = !running;
                Forget();
                Frames(); // a stopped instrument sends the capture it holds
            }
            var shot = single ? Fired(waitSeconds) : Next(waitSeconds);
            if (shot == null)
                return null;
            tookRecord = shot.record;
            return !held && !single && acquire == Packs.BasicAcquire.Average && spectrum == D.SpectrumSource.Off
                ? Averaging(shot)
                : ToCapture(shot, held);
        }

        /// <summary>The instrument does not average: the mean of its next captures at the same settings.</summary>
        Capture Averaging(Packs.Capture first)
        {
            var wanted = Averaged[averages];
            var all = new List<Capture> { ToCapture(first) };
            var until = Environment.TickCount64 + (long)((wanted * Math.Max(Divisions * TimeDivSeconds, 0.03) + 1) * 1000);
            static bool Alike(Capture a, Capture b) => a.Count == b.Count && a.TriggerIndex == b.TriggerIndex && a.Rate == b.Rate &&
                                                       a.Channels.Count == b.Channels.Count && a.Channels.Zip(b.Channels).All(p => p.First.Name == p.Second.Name && p.First.Low == p.Second.Low);
            while (all.Count < wanted && Environment.TickCount64 < until)
            {
                if (Next(0.2) is not { } shot)
                    break;
                var c = ToCapture(shot);
                if (!Alike(all[0], c))
                    all.Clear(); // the trigger or a setting moved: anew
                all.Add(c);
            }
            var mean = all[^1];
            mean.Channels = [.. mean.Channels.Select((channel, k) =>
            {
                var sum = new float[channel.Volts.Length];
                foreach (var c in all)
                    for (var n = 0; n < sum.Length; n++)
                        sum[n] += c.Channels[k].Volts[n];
                for (var n = 0; n < sum.Length; n++)
                    sum[n] /= all.Count;
                return channel with { Volts = sum };
            })];
            mean.Raw = null;
            mean.Mode += $", mean of {all.Count}";
            return mean;
        }

        /// <summary>A capture whatever the trigger says; of a stopped instrument the one it holds.</summary>
        protected override Capture Force()
        {
            Refresh();
            var held = !running;
            Forget();
            Frames();
            if (!held)
            {
                var told = Problems;
                Send(c => L.Actor0.Start.send_ForceTrigger(c));
                Refused(told);
            }
            var shot = Next(held ? 2 : 3) ?? throw new ScopeException(held ? "the acquisition is stopped and holds no capture" : "no capture from the instrument",
                held ? "start it: r" : "see: s");
            return ToCapture(shot, held);
        }

        /// <summary>" ac=ch1" for each input that is AC coupled: what is read from such a capture ( a mean of zero, small
        /// ripple ) means something else.</summary>
        string AcInputs(IEnumerable<Channel> channels) => string.Concat(channels.Where(c => sides[c.Name == "ch2" ? 1 : 0].Coupling == (Packs.Coupling)1).Select(c => $" ac={c.Name}"));

        /// <summary>The instrument does not know the probes: they are written into its captures.</summary>
        void Probes(Packs.Capture pack)
        {
            foreach (var block in pack._blocks ?? [])
                foreach (var slot in block._slots ?? [])
                {
                    slot.channel &= 1;
                    slot.probe_tenths = (uint)Probe(slot.channel) * 10;
                }
        }

        /// <summary>A capture as volts and time. held: the record of a stopped instrument, taken with settings that may
        /// not be the present ones: only what the pack itself tells is said of it.</summary>
        Capture ToCapture(Packs.Capture pack, bool held = false)
        {
            Probes(pack);
            var c = CommonFile.Of(pack);
            var inputs = c.Channels.Count == 2 ? "both" : c.Channels is [{ Name: "ch2" }] ? "ch2" : "one";
            c.Mode = inputs + (held ? (c.Pairs ? " min/max pairs" : "") + " held(stopped)" :
                spectrum != D.SpectrumSource.Off ? " fft-sampling" : c.Pairs ? acquire == Packs.BasicAcquire.Peak ? " acq=peak" : " min/max pairs" : "");
            if (!held)
                c.Mode += AcInputs(c.Channels);
            return c;
        }

        // ------------------------------------------------------------------------------------------- files

        Action<Packs.Capture>? framed; // for the recorder: every capture, on the thread of the link, under gate

        public override void Feed(Action<object, ulong> take, Action<string> ended)
        {
            Connect();
            lock (gate)
            {
                cut = ended;
                framed = pack =>
                {
                    Probes(pack);
                    take(pack, 0);
                };
            }
            Frames();
        }

        public override Packs.Passport Passport => DataFiles.PassportOf(typeof(Constants), Identity?.serial);

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override string? Firmware => Identity?.firmware;

        protected override Capture Read(Stream from)
        {
            var file = CommonFile.Parse(from);
            var c = file.ToCapture();
            if (file.Signature!.instrument != Constants.INSTRUMENT)
                c.Raw = null; // another instrument's channels: to be saved by their names
            return c;
        }
    }
}
