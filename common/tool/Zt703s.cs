// The Zoyi ZT703S / ZT706S behind a gateway, as scripts and the command line see it. Two analog inputs of 8 bits on
// eight divisions, a time base that sets rate and record together, a generator, a multimeter and a frequency counter.
// The instrument answers every settings pack with the whole group as it is now, after its own limits; a setting it
// refuses is answered with Result and the group as it stays. The captures go into the common format, as the web page
// writes them ( viewer/core/drivers/zt703s.ts ): the logic lines d0 d1 are CH1 and CH2 through a threshold, made here.

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.ZT703S_;
using L = org.unirail.AdHocScope.ZT703SLink;
using On = org.unirail.AdHocScope.ZT703SLink.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.ZT703S;

namespace org.unirail.AdHocScope.ZT703SLink
{
    public partial class Connection
    {
        internal global::AdHocScope.Zt703s? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class Zt703s : Gated
    {
        const int CodesPerDiv = 32, LinesPerDiv = 20, Centre = 80, PositionMax = 160; // nominal codes and grid lines of a division
        const int FlatSwing = 10;                       // a logic line of a swing of fewer codes is a flat one
        const int DacMillivolts = 2540;                 // full scale of the generator's DAC until the instrument tells its own
        const double FastSquare = 100_000;              // a faster square is played by the dedicated output alone, Hz

        readonly object gate = new();                   // what was received, and who waits for it
        readonly Queue<Arriving> frames = new();
        readonly Dictionary<int, int> heard = [];       // how many packs of each id came
        readonly Dictionary<D.Command, (int Count, D.Outcome Outcome)> results = [];
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        Arriving? arriving;                             // the capture whose samples are still coming
        /// <summary>Volts per code at the input and the code of 0 V, by input, scale and position, as captures told.</summary>
        readonly Dictionary<(int, int, int), (double PerCode, double Zero)> scales = [];
        (ulong TimeDiv, uint Samples, double Rate) seen; // of the last capture that came
        (int Channel, double Volts)? wantedLevel;       // of the trigger: sent again when its scale turns out different

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public D.Info? Identity { get; private set; }
        /// <summary>Running, held, waiting for a trigger.</summary>
        public D.State Acquisition { get; private set; }
        public D.Health? Supply { get; private set; }
        /// <summary>The fault an earlier run of the firmware ended with; null: none on record.</summary>
        public D.Crash? Crashed { get; private set; }
        readonly D.Channel[] channels = [new(), new()];
        /// <summary>The vertical settings of an input, 0 is CH1.</summary>
        public D.Channel Vertical(int channel) => channels[channel];
        public D.Horizontal Horizontal { get; private set; }
        public D.Trigger Trigger { get; private set; } = new();
        /// <summary>Lines the instrument makes itself: this program makes its lines here and turns those off.</summary>
        public D.Logic Logic { get; private set; }
        public D.Mode Mode { get; private set; }
        public D.MeterSettings MeterSettings { get; private set; }
        public D.Generator Generator { get; private set; } = new();
        /// <summary>The frequency the generator really makes, Hz.</summary>
        public double MadeHz { get; private set; }
        public D.Output Output { get; private set; }
        public D.Panel Panel { get; private set; }
        public D.Zeroing Zeroing { get; private set; }
        public D.Subscription Subscription { get; private set; } = new();

        public Zt703s(string? gateway = null) : base(gateway ?? "") => inputs = new InputLines(Path.Combine(Folder, "zt703s-inputs"));

        public override string Where
        {
            get
            {
                Connect();
                return $"{Identity!.model}, firmware {Identity.version}, through the gateway at {gateway}";
            }
        }

        // ------------------------------------------------------------------------------------------- what the instrument can

        static readonly string[] Waves = ["sine", "square", "triangle", "halfsine", "positivesine", "saw", "custom"]; // Shape
        static readonly string[] TriggerModes = ["auto", "normal", "single"];
        static readonly string[] Couplings = ["dc", "ac"];

        static int[] ProbeList => [.. Constants.PROBE_TENTHS.Select(t => (int)t / 10)];

        Profile? profile;
        D.Info? profileOf;

        /// <summary>The models and builds differ in their generator: the instrument is asked, where it can be.</summary>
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
                        // no instrument answers: what a ZT703S has
                    }
                if (profile == null || profileOf != Identity)
                    (profile, profileOf) = (ProfileOf(Identity), Identity);
                return profile;
            }
        }

        static Profile ProfileOf(D.Info? i)
        {
            var levels = i?.generator_levels != false;
            var squareOnly = i?.square_only == true;
            var table = i == null ? D.ARBITRARY_POINTS : i.arbitrary_max_points;
            var waves = squareOnly ? ["square"] : table > 0 ? Waves : Waves[..^1];
            var (low, high) = squareOnly ? (3.3, 3.3) : (Constants.GEN_MIN_AMPLITUDE_MV / 1000.0,
                levels ? DacMillivolts / 1000.0 : Constants.GEN_MAX_AMPLITUDE_MV / 1000.0);
            var records = i == null ? Constants.RECORD_LENGTHS[^1] : i.max_record_points;
            return new Profile
            {
                Instrument = Constants.INSTRUMENT, Inputs = ["ch1", "ch2"],
                Analog = $"two inputs, 8 bit; record {Constants.RECORD_LENGTHS[0]}..{records} points shared by the inputs that are on",
                Lines = ["d0", "d1"], LinesAre = "ch1 and ch2 through a threshold, not separate inputs", LinesDerived = true,
                VoltsDiv = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6)], Ranges = true,
                TimeDiv = [.. Constants.PS_PER_DIV.Select(ps => ps * 1e-12)],
                Couplings = Couplings, Probes = ProbeList,
                Generators = [new GeneratorProfile("the generator output", waves, Constants.GEN_MIN_MHZ / 1000.0, Constants.GEN_MAX_MHZ / 1000.0,
                    low, high, Offset: levels && !squareOnly, Table: table)],
                MaxRate = Constants.MAX_RATE_HZ, MaxLength = (int)records,
            };
        }

        public override Limits Limits
        {
            get
            {
                // auto and sweep take the shortest record: a long one takes seconds to fill and to send at a slow time base
                var shortest = (int)Constants.RECORD_LENGTHS[0];
                return new Limits
                {
                    Analog = 2, LogicLines = 2, Generator = true, Stream = false,
                    MaxRate = Constants.MAX_RATE_HZ, MaxRateBoth = Constants.MAX_RATE_HZ, MaxRateLogic = Constants.MAX_RATE_HZ,
                    MaxLength = shortest, MaxLengthBoth = shortest / 2, MaxLengthLogic = shortest / 2,
                };
            }
        }

        // ------------------------------------------------------------------------------------------- the link

        static Zt703s()
        {
            On.ZT703S_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.ZT703S_State.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Acquisition = p);
            On.ZT703S_Health.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Supply = p);
            On.ZT703S_Crash.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Crashed = p);
            On.ZT703S_Channel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                var i = (int)p.channel;
                o.channels[i] = p;
                o.heard[OfChannel(i)] = o.heard.GetValueOrDefault(OfChannel(i)) + 1; // each input answers for itself
            });
            On.ZT703S_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.ZT703S_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.ZT703S_Logic.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Logic = p);
            On.ZT703S_Mode.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Mode = p);
            On.ZT703S_MeterSettings.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.MeterSettings = p);
            On.ZT703S_Generator.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => (o.Generator, o.MadeHz) = (p, mhz / 1000.0));
            };
            On.ZT703S_Output.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Output = p);
            On.ZT703S_Panel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Panel = p);
            On.ZT703S_Zeroing.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Zeroing = p);
            On.ZT703S_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.ZT703S_Result.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
                o.results[p.command] = (o.results.GetValueOrDefault(p.command).Count + 1, p.outcome));
            On.ZT703S_Capture.handlers += (p, number, c, _) =>
            {
                var sequence = number.capture_sequence(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o =>
                {
                    o.arriving = new Arriving(p, sequence);
                    for (var i = 0; i < 2; i++)
                        if (o.arriving.Scale(i) is { } s)
                            o.scales[(i, DivisionOf(s), s.position)] = (s.volts_per_code, s.zero_code);
                    o.Deliver(); // a capture of no inputs or no samples is complete with its head
                });
            };
            On.ZT703S_Samples.handlers += (p, number, position, c, _) =>
            {
                var (sequence, first, channel) = (number.capture_sequence(), position.chunk_first_index(), position.channel());
                c.Owner?.Heard(p.__id, o =>
                {
                    if (o.arriving is not { } frame || frame.Sequence != sequence)
                        return;
                    frame.Add(p._codes, first, channel);
                    o.Deliver();
                });
            };
            RegisterCommands();
        }

        static int OfChannel(int channel) => -10 - channel;

        void Deliver() // under gate
        {
            if (arriving is not { Complete: true } frame)
                return;
            arriving = null;
            var head = frame.Head;
            seen = (head.time_div_ns, head.samples, (double)head.sample_rate_numerator / Math.Max(1u, head.sample_rate_denominator));
            if (frames.Count == 4)
                frames.Dequeue(); // a reader slower than the instrument gets the newest
            frames.Enqueue(frame);
            framed?.Invoke(frame);
        }

        void Heard(int id, Action<Zt703s> keep)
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
                    throw new ScopeException($"the instrument of the gateway is not the {Constants.INSTRUMENT} ( link {id} )", "start the command again");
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
            Refresh(5000);
        }

        public override bool Lost => connection != null && !Open;

        protected override void Leave()
        {
            var was = link;
            link = null;
            was?.Dispose();
        }

        /// <summary>Asks for everything anew: Info, State, every settings group, Health, Crash and the Subscription.</summary>
        public void Refresh(double milliseconds = 3000)
        {
            Connect();
            int[] ids =
            [
                D.Info.__id_, OfChannel(0), OfChannel(1), D.Horizontal.__id_, D.Trigger.__id_, D.Mode.__id_, D.State.__id_,
                D.Output.__id_, D.Logic.__id_, D.Subscription.__id_,
            ];
            var before = ids.Select(Count).ToArray();
            int panel = Count(D.Panel.__id_), zeroing = Count(D.Zeroing.__id_);
            Send(c => L.Actor0.Start.send_GetState(c));
            if (!Wait(() => ids.Select((id, i) => heard.GetValueOrDefault(id) > before[i]).All(x => x), milliseconds))
                throw new ScopeException("no answer from the instrument", Again);
            // the last groups of the answer, which a build may leave out
            Wait(() => heard.GetValueOrDefault(D.Panel.__id_) > panel && heard.GetValueOrDefault(D.Zeroing.__id_) > zeroing, 150);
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

        int Told(D.Command command)
        {
            lock (gate)
                return results.GetValueOrDefault(command).Count;
        }

        void Refused(D.Command command, int before)
        {
            (int Count, D.Outcome Outcome) last;
            lock (gate)
                last = results.GetValueOrDefault(command);
            if (last.Count > before && last.Outcome != D.Outcome.Done)
                throw new ScopeException($"{command}: {last.Outcome}", last.Outcome switch
                {
                    D.Outcome.Unsupported => "this model or build has no such function",
                    D.Outcome.OutOfRange => "a value is outside its limits",
                    _ => "not possible now ( held, busy, the last channel, a trigger on a channel that is off ): see: s",
                });
        }

        /// <summary>Sends a settings pack and waits for the group that answers; a Result before it says: refused.</summary>
        void Ask(int answer, D.Command command, Func<L.Connection, bool> send) => Setting(() =>
        {
            Connect();
            var before = Count(answer);
            var told = Told(command);
            Send(send);
            if (!Wait(() => heard.GetValueOrDefault(answer) > before, 3000))
                throw new ScopeException($"the instrument does not answer {command}", Again);
            Refused(command, told);
        });

        /// <summary>Sends a command and waits for its Result.</summary>
        void Do(D.Command command, Func<L.Connection, bool> send, double milliseconds = 5000) => Setting(() =>
        {
            Connect();
            var told = Told(command);
            Send(send);
            if (!Wait(() => results.GetValueOrDefault(command).Count > told, milliseconds))
                throw new ScopeException($"no result of {command}", Again);
            Refused(command, told);
        });

        void Forget()
        {
            lock (gate)
                frames.Clear();
        }

        // A settings pack starts with every field absent: only those set are changed. The answer is the whole group.

        public void Change(D.Channel p)
        {
            Ask(OfChannel((int)p.channel), D.Command.Channel, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Horizontal p)
        {
            Ask(D.Horizontal.__id_, D.Command.Horizontal, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Trigger p)
        {
            Ask(D.Trigger.__id_, D.Command.Trigger, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Logic p)
        {
            Ask(D.Logic.__id_, D.Command.Logic, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        /// <summary>The screen of the instrument: scope, meter or generator, and whether they run together.</summary>
        public void Change(D.Mode p)
        {
            Ask(D.Mode.__id_, D.Command.Mode, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.MeterSettings p) => Ask(D.MeterSettings.__id_, D.Command.MeterSettings, c => L.Actor0.Start.send(p, c));

        public void Change(D.Generator p)
        {
            Ask(D.Generator.__id_, D.Command.Generator, c => L.Actor0.Start.send(p, 0, c)); // what it makes is the instrument's to tell
            Thread.Sleep(5); // the output settles
            Forget();
        }

        public void Change(D.Panel p) => Ask(D.Panel.__id_, D.Command.Panel, c => L.Actor0.Start.send(p, c));

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once.</summary>
        public void Subscribe(D.Subscription p) => Ask(D.Subscription.__id_, D.Command.Subscription, c => L.Actor0.Start.send(p, c));

        // ------------------------------------------------------------------------------------------- which inputs are lines

        readonly InputLines inputs;                     // which inputs are logic lines, and their thresholds

        bool Hardware(int c) => c == 0 ? Logic.ch1 : Logic.ch2;
        bool IsLine(int c) => channels[c].enabled && (inputs.AsLine[c] || Hardware(c));
        bool IsAnalog(int c) => channels[c].enabled && (!IsLine(c) || inputs.AlsoAnalog[c] && !Hardware(c));

        // ------------------------------------------------------------------------------------------- the scales

        static int DivisionOf(D.ChannelScale s) => Math.Max(0, Array.IndexOf(Constants.UV_PER_DIV, (uint)s.millivolts_per_div * 1000));
        static double Factor(D.Channel c) => (double)c.probe_numerator / Math.Max((ushort)1, c.probe_denominator);
        static double Factor(D.ChannelScale s) => (double)s.probe_numerator / Math.Max((ushort)1, s.probe_denominator);

        /// <summary>Volts of a division at the probe tip.</summary>
        static double PerDivision(D.Channel c) => Constants.UV_PER_DIV[(int)c.volts_div] / 1e6 * Factor(c);

        /// <summary>Volts per code at the probe tip and the code of 0 V of an input as it is set: as the last capture of
        /// these settings told them, else the nominal ones.</summary>
        (double PerCode, double Zero) Scale(int channel)
        {
            var c = channels[channel];
            lock (gate)
                if (scales.TryGetValue((channel, (int)c.volts_div, c.position), out var known))
                    return (known.PerCode * Factor(c), known.Zero);
            return (PerDivision(c) / CodesPerDiv, (Centre - c.position) * (double)CodesPerDiv / LinesPerDiv);
        }

        /// <summary>Volts at the probe tip of a code of an input at the present settings.</summary>
        public double VoltsOf(int channel, double code)
        {
            var (per, zero) = Scale(channel);
            return (code - zero) * per;
        }

        int CodeOf(int channel, double volts)
        {
            var (per, zero) = Scale(channel);
            return (int)Math.Round(zero + volts / per);
        }

        // ------------------------------------------------------------------------------------------- the time base

        static double TimeDivSeconds(int timeDiv) => Constants.PS_PER_DIV[timeDiv] * 1e-12;
        static ulong TimeDivNanoseconds(int timeDiv) => Constants.PS_PER_DIV[timeDiv] / 1000;
        int ChannelsOn => Math.Max(1, (channels[0].enabled ? 1 : 0) + (channels[1].enabled ? 1 : 0));
        /// <summary>Samples of each input in a record as the settings are.</summary>
        int Points => (int)(Constants.RECORD_LENGTHS[(int)Horizontal.record_length] / (uint)ChannelsOn);
        /// <summary>Seconds of the ten divisions.</summary>
        double Screen => TimeDivSeconds((int)Horizontal.time_div) * Constants.DIVISIONS_X;

        /// <summary>The rate of the settings: that of a capture taken with them, else the record over ten divisions.</summary>
        double Rate => seen.Samples == Points && seen.TimeDiv == TimeDivNanoseconds((int)Horizontal.time_div)
            ? seen.Rate
            : Math.Min(Constants.MAX_RATE_HZ, Points / Screen);

        /// <summary>The shortest time base of at least that many seconds a division.</summary>
        static D.TimeDiv Holding(double seconds)
        {
            var i = 0;
            while (i < Constants.PS_PER_DIV.Length - 1 && TimeDivSeconds(i) < seconds * 0.999)
                i++;
            return (D.TimeDiv)i;
        }

        /// <summary>The longest time base of at most that many seconds a division.</summary>
        static D.TimeDiv Within(double seconds)
        {
            var i = Constants.PS_PER_DIV.Length - 1;
            while (i > 0 && TimeDivSeconds(i) > seconds * 1.001)
                i--;
            return (D.TimeDiv)i;
        }

        /// <summary>The smallest scale that is not under that many volts a division at the probe tip.</summary>
        static D.VoltsDiv Narrowest(double volts, double probe)
        {
            var i = 0;
            while (i < Constants.UV_PER_DIV.Length - 1 && Constants.UV_PER_DIV[i] / 1e6 * probe < volts * 0.999)
                i++;
            return (D.VoltsDiv)i;
        }

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static string Seconds(int timeDiv) => Units.Si(TimeDivSeconds(timeDiv), "s", 3);

        public override string Info()
        {
            Refresh();
            var i = Identity!;
            var battery = Supply is { } s ? "\n" + Words(s) : "";
            var crash = Crashed != null ? "\nan earlier run of the firmware ended in a fault: command cr" : "";
            return $"""
                {Where}
                {i.model} ( {i.mcu} ), serial {i.serial}{(i.interleave ? "; CH1 alone can be sampled twice as fast ( tb interleave=on )" : "")}
                scales {Units.Si(Constants.UV_PER_DIV[0] / 1e6, "V")}..{Units.Si(Constants.UV_PER_DIV[^1] / 1e6, "V")} a division x probe, eight divisions; time bases {Seconds(0)}..{Seconds(Constants.PS_PER_DIV.Length - 1)} a division
                multimeter ( command meter ), hardware frequency counter ( counter ), its screen ( shot ), captures on its drive ( drive ); no gap-free stream{battery}{crash}
                {Profile}
                """;
        }

        public override string State()
        {
            Refresh();
            return Settings();
        }

        static string Words(D.Health h) =>
            $"battery {h.battery_percent}% ( {Units.Fixed(h.battery_mv / 1000.0, 2)}V )" + (h.external_power ? ", external power" : "") +
            (h.full ? ", full" : "") + (h.low ? ", LOW" : "");

        string StateWords() => (Acquisition.running ? "running" : "stopped") + (Acquisition.held ? " held" : "") +
                               (Acquisition.waiting ? " waiting for a trigger" : "") + (Acquisition.triggered ? " triggered" : "");

        string VerticalWords(int i)
        {
            var c = channels[i];
            if (!c.enabled)
                return $"ch{i + 1} off";
            var use = IsLine(i) ? IsAnalog(i) ? $" +d{i}" : $" as d{i} only" : "";
            return $"ch{i + 1}{use}: range{i + 1}={Units.Volts(PerDivision(c) * 8)} ( {Units.Si(PerDivision(c), "V")}/div, window " +
                   $"{Units.Volts(VoltsOf(i, -128))} .. {Units.Volts(VoltsOf(i, 127))} ) coupling{i + 1}={(c.coupling == Packs.CouplingDcAc.AC ? "ac" : "dc")} " +
                   $"probe{i + 1}={Units.Fixed(Factor(c), 0)} position={Units.Fixed((Centre - c.position) / (double)LinesPerDiv, 2)}div";
        }

        string TriggerWords()
        {
            var t = Trigger;
            var i = (int)t.channel;
            var line = IsLine(i) && !IsAnalog(i);
            var text = $"trig={TriggerModes[(int)t.mode]} src={(line ? $"d{i}" : $"ch{i + 1}")} edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")} " +
                       $"level={Units.Volts(VoltsOf(i, t.level))} pre={Units.Fixed(t.position / 10.0, 1)}%" + (t.reject ? " reject=on" : "");
            if (t.tYpe == D.TriggerType.Edge)
                return text;
            text += $" type={t.tYpe.ToString().ToLowerInvariant()}";
            if (t.tYpe is D.TriggerType.Width or D.TriggerType.Transition or D.TriggerType.Runt)
                text += $" cond={t.condition.ToString().ToLowerInvariant()} min={Units.Si(t.min_ns / 1e9, "s", 3)} max={Units.Si(t.max_ns / 1e9, "s", 3)}";
            if (t.tYpe is D.TriggerType.Runt or D.TriggerType.Transition)
                text += $" level2={Units.Volts(VoltsOf(i, t.level2))}";
            if (t.tYpe == D.TriggerType.Video)
                text += $" video={t.video_standard} event={t.video_event.ToString().ToLowerInvariant()} line={t.video_line}";
            return text;
        }

        /// <summary>Volts of code 4095 of the generator's DAC.</summary>
        double DacFull => (Generator.dac_scale_mv >= 1000 ? Generator.dac_scale_mv : DacMillivolts) / 1000.0;

        /// <summary>What the generator swings and where its middle is, volts: the codes of a level as the firmware has them.</summary>
        (double Peak, double Middle) Swing()
        {
            var g = Generator;
            if (Identity?.generator_levels == false)
                return (g.amplitude_mv / 1000.0, 0);
            var shape = g.shape;
            if (Identity?.square_only == true || shape == D.Shape.Square && g.level == D.OutputLevel.Dedicated && g.square_drive == D.SquareDrive.Pwm)
                return (3.3, 1.65);
            var custom = g.level == D.OutputLevel.Custom;
            var fine = g.level == D.OutputLevel.Dedicated && shape == D.Shape.Sine && g.frequency_millihertz >= 1_000_000;
            int min = custom ? g.minimum_code : fine ? 600 : 0;
            int max = custom ? g.maximum_code : g.level == D.OutputLevel.Low ? shape == D.Shape.Sine ? 1600 : 1500 : fine ? 3600 : 4000;
            var volts = DacFull / 4095;
            return ((max - min) * volts, (max + min) / 2.0 * volts);
        }

        string GeneratorWords()
        {
            var g = Generator;
            if (!g.enabled)
                return "gen off";
            var (peak, middle) = Swing();
            var text = $"gen wave={Waves[(int)g.shape]} {Units.Si(g.frequency_millihertz / 1000.0, "Hz", 6)} ( made {Units.Si(MadeHz, "Hz", 7)} ) " +
                       $"ampl={Units.Volts(peak)}pp";
            if (Identity?.generator_levels != false)
                text += $" offset={Units.Volts(middle)} level={g.level.ToString().ToLowerInvariant()}";
            if (g.shape == D.Shape.Square)
                text += $" duty={Units.Fixed(g.duty_permille / 10.0, 1)}%";
            if (g.shape == D.Shape.Arbitrary)
                text += $" points={Output.arbitrary_points} at {Units.Si(g.arbitrary_rate_hz, "Sa/s", 6)}";
            if (g.sweep_mode != D.SweepMode.Continuous)
                text += $" sweep={g.sweep_mode.ToString().ToLowerInvariant()} dir={g.sweep_direction.ToString().ToLowerInvariant()} " +
                        $"from={Units.Si(SweepHz[Math.Min((int)g.low_step, SweepHz.Length - 1)], "Hz", 6)} to={Units.Si(SweepHz[Math.Min((int)g.high_step, SweepHz.Length - 1)], "Hz", 6)} " +
                        $"time={Units.Fixed(g.time_tenths / 10.0, 1)}s cycles={g.cycles} idle={g.idle}";
            if (Output.fault != D.OutputFault.Ok)
                text += $" FAULT {Output.fault}";
            return text;
        }

        /// <summary>The settings as the instrument told them last.</summary>
        string Settings()
        {
            var on = (channels[0].enabled ? 1 : 0) + (channels[1].enabled ? 2 : 0);
            var analog = (IsAnalog(0) ? 1 : 0) + (IsAnalog(1) ? 2 : 0);
            var mode = analog == 0 ? "logic" : analog == 3 ? "both" : analog == 2 ? "ch2" : "one";
            var lines = analog != 0 && (IsLine(0) || IsLine(1)) ? " logic=on" : "";
            var thresholdWords = string.Concat(Enumerable.Range(0, 2).Where(IsLine).Select(i =>
                $"\nd{i} threshold={(inputs.Threshold[i] is { } t ? Units.Volts(t) : "mid")}"));
            var h = Horizontal;
            var more = (h.roll_auto ? "" : " roll=off") + (h.longer_record ? " long=on" : "") + (h.interleave ? " interleave=on" : "");
            return $"""
                mode={mode}{lines} rate={Units.Si(Rate, "Hz")} len={Points} span={Units.Si(Screen, "s", 3)} ( {Seconds((int)h.time_div)}/div ){more}
                {TriggerWords()} {StateWords()}
                {VerticalWords(0)}
                {VerticalWords(1)}{thresholdWords}
                {GeneratorWords()}
                screen {Mode.screen.ToString().ToLowerInvariant()}, parallel {(Mode.parallel ? "on" : "off")}; meter {MeterSettings.meter_function}
                """;
        }

        // ------------------------------------------------------------------------------------------- settings

        protected override bool SetsMiddle(Setup s) =>
            s.Source is ['d' or 'D', ..] || s.Source == null && (s.Mode == "logic" || IsLine((int)Trigger.channel) && !IsAnalog((int)Trigger.channel));

        protected override void Apply(Setup s)
        {
            Refresh();
            if (s.Acquire != null && s.Acquire != "sample")
                throw new ScopeException($"bad value acq={s.Acquire}", "the instrument samples only: average with c avg=n, filter with smooth=");

            // ---- which inputs are analog and which are lines
            var (analog, line, from, digital) = InputLines.Asked(s, [IsAnalog(0), IsAnalog(1)], [IsLine(0), IsLine(1)]);
            bool[] on = [analog[0] || line[0], analog[1] || line[1]];

            // ---- the inputs: first those that come on, last those that go off ( the instrument keeps one on )
            for (var i = 0; i < 2; i++)
                if (on[i] && !channels[i].enabled)
                    Change(new D.Channel { channel = (D.ChannelId)i, enabled = true });
            if (Logic.ch1 || Logic.ch2)
                Change(new D.Logic { ch1 = false, ch2 = false }); // the lines are made here, the samples come analog
            for (var i = 0; i < 2; i++)
                (inputs.AsLine[i], inputs.AlsoAnalog[i]) = (line[i], line[i] && analog[i]);
            inputs.Save();

            var scaled = new bool[2];
            for (var i = 0; i < 2; i++)
            {
                var group = new D.Channel { channel = (D.ChannelId)i };
                var changed = false;
                var factor = Factor(channels[i]);
                if ((i == 0 ? s.Probe1 : s.Probe2) is { } probe)
                {
                    if (!ProbeList.Contains(probe))
                        throw new ScopeException($"bad value probe{i + 1}={probe}", "a probe is x" + string.Join(' ', ProbeList));
                    (group.probe_numerator, group.probe_denominator, factor, changed) = ((ushort)probe, 1, probe, true);
                }
                if ((i == 0 ? s.Coupling1 : s.Coupling2) is { } coupling)
                    (group.coupling, changed) = (OneOf(coupling, Couplings, $"coupling{i + 1}") == 1 ? Packs.CouplingDcAc.AC : Packs.CouplingDcAc.DC, true);
                if ((i == 0 ? s.Range1 : s.Range2) is { } full)
                    (group.volts_div, changed) = (Narrowest(full / 8, factor), true); // eight divisions on the screen
                if (!changed)
                    continue;
                Change(group);
                scaled[i] = true;
            }

            var watched = from ?? (on[(int)Trigger.channel] ? (int)Trigger.channel : on[0] ? 0 : 1);
            if (watched != (int)Trigger.channel)
                Change(new D.Trigger { channel = (D.ChannelId)watched });
            for (var i = 0; i < 2; i++)
                if (!on[i] && channels[i].enabled)
                    Change(new D.Channel { channel = (D.ChannelId)i, enabled = false });

            // ---- the time base: the record covers ten divisions, the rate follows from both
            if (s.Rate != null || s.Span != null || s.Length != null)
            {
                var group = new D.Horizontal();
                var length = (int)Horizontal.record_length;
                // span and rate without len: the shortest record that holds them
                if ((s.Length ?? (s.Span * s.Rate is { } product ? (int)Math.Min(product, int.MaxValue) : null)) is { } samples)
                {
                    length = 0;
                    while (length < Constants.RECORD_LENGTHS.Length - 1 && Constants.RECORD_LENGTHS[length] / ChannelsOn < samples)
                        length++;
                    group.record_length = (D.RecordLength)length;
                }
                var points = Constants.RECORD_LENGTHS[length] / (double)ChannelsOn;
                double? rate = s.Rate is { } r ? Math.Clamp(r, 1, Constants.MAX_RATE_HZ) : null;
                if (s.Span is { } span)
                {
                    if (span <= 0)
                        throw new ScopeException("bad value span", "span is a time, e.g. 10ms");
                    group.time_div = Holding(span / Constants.DIVISIONS_X);
                }
                else if (rate != null)
                    group.time_div = s.Length is { } n ? Holding(n / rate.Value / Constants.DIVISIONS_X) : Within(points / rate.Value / Constants.DIVISIONS_X);
                Change(group);
            }

            // ---- the trigger
            var trigger = new D.Trigger();
            var send = false;
            if (s.Edge != null)
                (trigger.edge, send) = (s.Edge == "fall" ? Packs.Edge.Falling : Packs.Edge.Rising, true);
            if (s.Trigger != null)
                (trigger.mode, send) = ((Packs.BasicTriggerMode)OneOf(s.Trigger, TriggerModes, "trig"), true);
            if (s.Pretrigger is { } pre)
                (trigger.position, send) = ((ushort)Math.Round(Math.Clamp(pre, 0, 100) * 10), true);
            if (send)
                Change(trigger);

            var lineSource = digital || s.Source == null && line[watched] && !analog[watched];
            if (s.Level is { } middle && double.IsNaN(middle)) // of a line: half way up the swing of a capture taken now
            {
                inputs.Threshold[watched] = null;
                inputs.Save();
                Force();
                SendLevel(watched, inputs.At(watched), strict: false);
            }
            else if (s.Level is { } level)
            {
                SendLevel(watched, level); // refused outside the input: the threshold of a line stays then
                if (lineSource)
                {
                    inputs.Threshold[watched] = level;
                    inputs.Save();
                }
            }
            else if (lineSource && (from != null || scaled[watched]))
                SendLevel(watched, inputs.At(watched), strict: false);
            else if (wantedLevel is { } keep && keep.Channel == watched && scaled[watched])
                SendLevel(watched, keep.Volts, strict: false);

            if (s.Trigger == "single")
                Single();
            else if (s.Trigger != null && Stopped)
                Run();

            // ---- the generator
            if (s.Gen == null && s.Duty == null && s.Wave == null && s.Amplitude == null && s.Offset == null)
                return;
            var g = new D.Generator();
            if (s.Gen is { } hz)
            {
                if (hz > Constants.GEN_MAX_MHZ / 1000.0)
                    throw new ScopeException($"gen={Units.Si(hz, "Hz")}: the generator goes to {Units.Si(Constants.GEN_MAX_MHZ / 1000.0, "Hz")}");
                g.enabled = hz > 0;
                if (hz > 0)
                    g.frequency_millihertz = (ulong)Math.Max(1, Math.Round(hz * 1000));
            }
            if (s.Wave == "off")
                g.enabled = false;
            else if (s.Wave != null)
            {
                g.shape = (D.Shape)OneOf(s.Wave, Waves, "wave");
                if (s.Gen == null)
                    g.enabled = true;
            }
            if (s.Duty is { } duty)
                g.duty_permille = (ushort)Math.Round(Math.Clamp(duty, 0, 100) * 10);
            if (s.Amplitude != null || s.Offset != null)
                Amplitude(ref g, s.Amplitude, s.Offset);
            var shape = g.shape_hasValue ? g.shape : Generator.shape;
            var frequency = s.Gen ?? Generator.frequency_millihertz / 1000.0;
            // a fast square is played by the dedicated output alone, at its own 3.3 V
            if (Identity!.generator_levels && shape == D.Shape.Square && frequency > FastSquare)
            {
                if (s.Amplitude != null || s.Offset != null)
                    throw new ScopeException($"a square above {Units.Si(FastSquare, "Hz")} swings 3.3V: no ampl= or offset= there");
                if (Generator.level != D.OutputLevel.Dedicated)
                    g.level = D.OutputLevel.Dedicated;
            }
            if (shape == D.Shape.Arbitrary && (s.Gen != null || s.Wave != null))
            {
                if (Output.arbitrary_points == 0)
                    throw new ScopeException("no custom wave is loaded", "tl <file> ( or g.Table(...) ), then wave=custom");
                g.arbitrary_rate_hz = (uint)Math.Clamp(Math.Round(frequency * Output.arbitrary_points), 1, uint.MaxValue);
            }
            Change(g);
            if (s.Duty != null)
                DutyNote();
        }

        /// <summary>Says that a duty given for another wave than the square did nothing: the instrument takes it
        /// without a word and keeps it for the square.</summary>
        void DutyNote()
        {
            var shape = Generator.shape;
            if (shape != D.Shape.Square)
                Console.WriteLine($"NOTE: duty= acts on the square wave only: wave={Waves[(int)shape]} does not change by it, it is kept for the square");
        }

        /// <summary>Peak to peak volts and the volts of the middle. ZT706S takes millivolts and has no offset; ZT703S
        /// takes the two codes of its DAC, the output being 0 .. full scale.</summary>
        void Amplitude(ref D.Generator group, double? amplitude, double? offset)
        {
            if (!Identity!.generator_levels)
            {
                if (offset != null)
                    throw new ScopeException("this generator has no offset", "ampl= is all it sets");
                group.amplitude_mv = (ushort)Math.Clamp(Math.Round(amplitude!.Value * 1000), 0, Constants.GEN_MAX_AMPLITUDE_MV);
                return;
            }
            var full = (group.dac_scale_mv_hasValue ? group.dac_scale_mv / 1000.0 : DacFull);
            var pp = amplitude ?? Math.Min(full, Swing().Peak);
            var middle = offset ?? pp / 2; // the bottom at 0 V
            double low = Math.Round((middle - pp / 2) / full * 4095), high = Math.Round((middle + pp / 2) / full * 4095);
            if (pp < 0 || low < 0 || high > 4095)
                throw new ScopeException($"{Units.Volts(middle - pp / 2)}..{Units.Volts(middle + pp / 2)} is outside the output",
                    $"it gives 0..{Units.Volts(full)}: give a smaller ampl or another offset");
            (group.level, group.minimum_code, group.maximum_code) = (D.OutputLevel.Custom, (ushort)low, (ushort)high);
        }

        /// <summary>The trigger level of an input, volts at the probe tip.</summary>
        void SendLevel(int channel, double volts, bool strict = true)
        {
            var code = CodeOf(channel, volts);
            if (strict && code is < -128 or > 127)
                throw new ScopeException($"level={Units.Volts(volts)} is outside the input, {Units.Volts(VoltsOf(channel, -128))}..{Units.Volts(VoltsOf(channel, 127))}",
                    "give a level inside it, set the range, or level=mid");
            Change(new D.Trigger { level = (sbyte)Math.Clamp(code, -128, 127) });
            wantedLevel = (channel, volts);
        }

        /// <summary>The threshold of the logic line d0 ( CH1 ) or d1 ( CH2 ), volts at the probe tip; null: half way up
        /// the swing.</summary>
        public void Threshold(int line, double? volts)
        {
            if (line is < 0 or > 1)
                throw new ScopeException($"no line d{line}", "d0 is CH1, d1 is CH2");
            Refresh();
            inputs.Threshold[line] = volts;
            inputs.Save();
            if (IsLine(line) && !IsAnalog(line) && (int)Trigger.channel == line) // the trigger of a line is at its threshold
                SendLevel(line, inputs.At(line), strict: false);
        }

        /// <summary>The level stands at its volts when the scale of its input turns out to differ from what it was sent by.</summary>
        void Relevel()
        {
            if (wantedLevel is not { } wanted || wanted.Channel != (int)Trigger.channel || !channels[wanted.Channel].enabled)
                return;
            var code = Math.Clamp(CodeOf(wanted.Channel, wanted.Volts), -128, 127);
            if (Math.Abs(code - Trigger.level) > 1)
                Change(new D.Trigger { level = (sbyte)code });
        }

        // ------------------------------------------------------------------------------------------- auto setup

        protected override void Widest(int channel)
        {
            wantedLevel = null;
            Change(new D.Channel { channel = (D.ChannelId)channel, volts_div = D.VoltsDiv.V2, position = Centre });
        }

        /// <summary>The smallest scale that holds the signal in six of the eight divisions, and the position that
        /// centres it.</summary>
        protected override void FitRange(string source, double min, double max)
        {
            var i = source == "ch2" ? 1 : source == "ch1" ? 0 : -1;
            if (i < 0 || !IsAnalog(i))
                return;
            var last = Constants.UV_PER_DIV.Length - 1;
            for (var tries = 0; tries < 4; tries++)
            {
                var c = Force();
                if (c.Channels.Find(x => x.Name == source) is not { } input)
                    return;
                var (low, high) = Measure.Range(input.Volts);
                var edge = (input.High - input.Low) / 100;
                var step = (int)channels[i].volts_div;
                if ((high >= input.High - edge || low <= input.Low + edge) && step < last) // cut: look wider first
                {
                    Change(new D.Channel { channel = (D.ChannelId)i, volts_div = (D.VoltsDiv)Math.Min(last, step + 3), position = Centre });
                    continue;
                }
                var fit = Narrowest((high - low) / 6, Factor(channels[i]));
                var division = Constants.UV_PER_DIV[(int)fit] / 1e6 * Factor(channels[i]);
                var position = (byte)Math.Clamp(Math.Round(Centre + LinesPerDiv * (high + low) / 2 / division), 0, PositionMax);
                if (fit == channels[i].volts_div && Math.Abs(position - channels[i].position) <= 5)
                    break;
                Change(new D.Channel { channel = (D.ChannelId)i, volts_div = fit, position = position });
            }
            if (wantedLevel is { } level && level.Channel == i) // the code of the level moved with the scale
                SendLevel(i, level.Volts, strict: false);
        }

        // ------------------------------------------------------------------------------------------- captures

        /// <summary>The instrument sends captures. Once on they stay on: other viewers may watch them.</summary>
        void Frames()
        {
            Connect();
            if (Subscription.frames)
                return;
            Forget();
            Subscribe(new D.Subscription { frames = true, first_sample = 0, max_samples = 0 });
        }

        /// <summary>Subscribing sends the present capture at once: how a held one is had.</summary>
        void Present()
        {
            Forget();
            Subscribe(new D.Subscription { frames = true });
        }

        bool Stopped => !Acquisition.running || Acquisition.held;

        // a watch: the acquisition must run
        protected override IDisposable? Series()
        {
            Refresh();
            if (Stopped)
                Run();
            Frames();
            return null;
        }

        /// <summary>A capture of the settings as they are: one taken before a change is passed over.</summary>
        bool Matches(Arriving frame)
        {
            var h = frame.Head;
            if (h.time_div_ns != 0 && h.time_div_ns != TimeDivNanoseconds((int)Horizontal.time_div))
                return false;
            for (var i = 0; i < 2; i++)
            {
                var c = channels[i];
                if (frame.Scale(i) is not { } s)
                {
                    if (c.enabled)
                        return false;
                }
                else if (!c.enabled || DivisionOf(s) != (int)c.volts_div || s.position != c.position || s.coupling != c.coupling ||
                         s.probe_numerator != c.probe_numerator || s.threshold_hasValue != Hardware(i))
                    return false;
            }
            return true;
        }

        /// <summary>The next capture; the wait is for its start, what is coming is waited out. null: none.</summary>
        Arriving? Next(double waitSeconds)
        {
            var until = Environment.TickCount64 + (long)((waitSeconds + Screen) * 1000) + 300;
            while (true)
            {
                if (!Wait(() => frames.Count > 0, Math.Max(0, until - Environment.TickCount64)) &&
                    (arriving == null || !Wait(() => frames.Count > 0, 20_000))) // a long record on a slow line
                    return null;
                Arriving? frame;
                lock (gate)
                    if (!frames.TryDequeue(out frame))
                        continue;
                if (Acquisition.held || Matches(frame)) // a held capture stays as it was taken
                    return frame;
            }
        }

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            Frames();
            var single = Trigger.mode == Packs.BasicTriggerMode.Single;
            if (single)
            {
                Forget();
                Single(); // one shot: each capture asked for arms the trigger anew
            }
            else if (Stopped)
                Present();
            else
                Forget();
            var frame = Next(waitSeconds);
            if (frame == null && !single)
            {
                Refresh(); // it may have been stopped by its keys
                if (Stopped)
                {
                    Present();
                    frame = Next(2);
                }
            }
            if (frame == null)
                return null;
            var c = ToCapture(frame);
            if (!Stopped)
                Relevel();
            return c;
        }

        /// <summary>A capture whatever the trigger says.</summary>
        protected override Capture Force()
        {
            Refresh();
            Frames();
            if (Stopped)
                Present(); // a held capture is the one there is
            else
            {
                Forget();
                Do(D.Command.Force, c => L.Actor0.Start.send_Force(c));
            }
            return Next(2) is { } frame ? ToCapture(frame) : throw new ScopeException("no capture from the instrument", "check the settings ( s ); stopped? r");
        }

        /// <summary>A capture as volts and time.</summary>
        Capture ToCapture(Arriving frame)
        {
            var (pack, mode) = Packed(frame);
            var c = CommonFile.Of(pack);
            c.Mode = mode;
            return c;
        }

        /// <summary>A capture as the pack of the common format, and what it holds in words.</summary>
        (Packs.Capture Pack, string Mode) Packed(Arriving frame)
        {
            var h = frame.Head;
            var num = h.sample_rate_numerator;
            var den = Math.Max(1u, h.sample_rate_denominator);
            var start = -((long)h.trigger_index - h.first_sample) * den;
            var count = (int)h.sample_count;
            var blocks = new List<Packs.Block>();
            var states = new ushort[count];
            int shown = 0, lines = 0; // the inputs shown as analog; a bit for each line that is there
            for (var i = 0; i < 2; i++)
            {
                if (frame.Scale(i) is not { } s)
                    continue;
                var codes = frame.Codes[i] ?? new byte[count];
                var own = s.threshold_hasValue; // the instrument made the line itself
                var perTip = s.volts_per_code * Factor(s);
                if (!own && (!inputs.AsLine[i] || inputs.AlsoAnalog[i]))
                {
                    shown |= 1 << i;
                    for (var at = 0; at < codes.Length; at += Packs.@const.MAX_BLOCK_BYTES)
                    {
                        var block = new Packs.Block
                        {
                            tick_hz = num, period = den, start = start + (long)at * den, format = Packs.SampleFormat.S8, divisor = 1,
                            _codes = [.. codes.AsSpan(at, Math.Min(Packs.@const.MAX_BLOCK_BYTES, codes.Length - at))],
                        };
                        Lists.Of(block.slots_new, new Packs.Slot
                        {
                            channel = (byte)i, kind = Packs.SlotKind.Value, nv_per_code = (uint)Math.Round(s.volts_per_code * 1e9),
                            zero_q8 = (int)Math.Round(s.zero_code * 256.0), probe_tenths = (uint)Math.Round(Factor(s) * 10),
                        });
                        blocks.Add(block);
                    }
                }
                if (!own && !inputs.AsLine[i])
                    continue;
                lines |= 1 << i;
                if (own)
                {
                    for (var k = 0; k < codes.Length; k++)
                        if (codes[k] != 0)
                            states[k] |= (ushort)(1 << i);
                }
                else
                    inputs.Cut(i, codes, signed: true, s.zero_code, perTip, FlatSwing * perTip, states);
            }

            var pack = new Packs.Capture { record = frame.Sequence, triggered = h.triggered };
            if (blocks.Count > 0)
                Lists.Of(pack.blocks_new, [.. blocks]);
            if (lines != 0)
                pack.lines = InputLines.Of(lines, states, num, den, start);

            var mode = shown == 0 ? "logic" : shown == 3 ? "both" : shown == 2 ? "ch2" : "one";
            return (pack, mode + (shown != 0 && lines != 0 ? " logic=on" : "") + (h.forced ? " forced" : "") + (h.rolling ? " rolling" : ""));
        }

        Action<Arriving>? framed;                       // for the recorder: every whole capture, on the thread of the link

        public override void Feed(Action<object, ulong> take, Action<string> ended)
        {
            Connect();
            lock (gate)
                framed = frame =>
                {
                    if (frame.Head.sample_count > 0)
                        take(Packed(frame).Pack, 0);
                };
            Frames();
        }

        // ------------------------------------------------------------------------------------------- files

        public override Packs.Passport Passport => DataFiles.PassportOf(typeof(Constants), Identity?.serial);

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override string? Firmware => Identity?.version;

        protected override Capture Read(Stream from)
        {
            var file = CommonFile.Parse(from);
            var c = file.ToCapture();
            if (file.Signature!.instrument != Constants.INSTRUMENT)
                c.Raw = null; // another instrument's channels: to be saved by their names
            return c;
        }

        // ------------------------------------------------------------------------------------------- a capture that is coming

        /// <summary>One capture: its head and the codes of each input ( of a line the instrument made: 0 and 1 ).</summary>
        sealed class Arriving(D.Capture head, uint sequence)
        {
            public readonly D.Capture Head = head;
            public readonly uint Sequence = sequence;
            public readonly byte[]?[] Codes = [null, null];
            readonly int[] got = [0, 0];

            public D.ChannelScale? Scale(int channel) => channel == 0 ? Head.ch1 : Head.ch2;

            public bool Complete => (Head.ch1 == null || got[0] >= Head.sample_count) && (Head.ch2 == null || got[1] >= Head.sample_count);

            /// <summary>One Samples pack; first: the record index of its first point.</summary>
            public void Add(List<byte>? codes, uint first, int channel)
            {
                if (channel > 1 || codes == null || Scale(channel) is not { } scale)
                    return;
                var count = (int)Head.sample_count;
                var into = Codes[channel] ??= new byte[count];
                var at = (long)first - Head.first_sample;
                var line = scale.threshold_hasValue;
                // a gateway cuts a logic line at whole bytes: its pack may begin up to seven points before the window
                if (at >= count || at < (line ? -7 : 0))
                    return;
                var bytes = CollectionsMarshal.AsSpan(codes);
                if (line) // bit i of bytes[k] is the point first + 8k + i
                {
                    var from = (int)Math.Max(0, -at);
                    var to = (int)Math.Min(count - at, bytes.Length * 8L);
                    for (var k = from; k < to; k++)
                        into[at + k] = (byte)(bytes[k >> 3] >> (k & 7) & 1);
                    got[channel] += Math.Max(0, to - from);
                }
                else
                {
                    var n = (int)Math.Min(count - at, bytes.Length);
                    bytes[..n].CopyTo(into.AsSpan((int)at));
                    got[channel] += n;
                }
            }
        }
    }
}
