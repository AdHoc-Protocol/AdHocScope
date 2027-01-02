// The Hantek 2C42/2C72/2D42/2D72 ( OpenHantek firmware ) behind a gateway, as scripts and the command line see it: two
// analog inputs of 8 bits, 3072 samples of each, a multimeter, and on the D models a signal generator. The instrument
// answers every settings pack with the whole group as it is now, after its own limits; what it will not do it names in
// a Problem pack before that. The captures go into the common format, as the web page writes them
// ( viewer/core/drivers/hantek.ts, twoinput.ts ): the logic lines d0 d1 are CH1 and CH2 through a threshold, made here.

using System.Runtime.InteropServices;
using System.Text;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.Hantek2xx2_;
using L = org.unirail.AdHocScope.Hantek2xx2Link;
using On = org.unirail.AdHocScope.Hantek2xx2Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.Hantek2xx2;

namespace org.unirail.AdHocScope.Hantek2xx2Link
{
    public partial class Connection
    {
        internal global::AdHocScope.Hantek2xx2? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class Hantek2xx2 : Gated
    {
        const int Depth = D.DEPTH, Steps = D.CODES_PER_DIV, Middle = D.ADC_MIDDLE;
        const double FlatSwing = 0.5;              // volts at the probe tip: a logic line of a smaller swing is a flat one
        const double FastestTest = 25_000_000;     // Hz

        readonly object gate = new();              // what was received, and who waits for it
        readonly Queue<Shot> shots = new();
        readonly Dictionary<int, int> heard = [];  // how many packs of each id came
        readonly List<D.Problem.Code> problems = [];
        readonly Dictionary<D.Done.Action, int> done = [];
        readonly InputLines inputs;                // which inputs are logic lines, and their thresholds
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        Shot? coming;                              // the capture whose channels are still coming
        (int Channel, double Volts)? wantedLevel;  // of the trigger: sent again when its range or position changes

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public D.Info? Identity { get; private set; }
        public D.Health Supply { get; private set; }
        /// <summary>What the acquisition does and which screen the instrument shows.</summary>
        public D.State Acquisition { get; private set; }
        readonly D.Vertical[] channels = [new(), new()];
        /// <summary>The vertical settings of an input, 0 is CH1.</summary>
        public D.Vertical Vertical(int channel) => channels[channel];
        public D.Horizontal Horizontal { get; private set; } = new();
        public D.Trigger Trigger { get; private set; } = new();
        /// <summary>The spectrum on the screen of the instrument.</summary>
        public D.Spectrum Spectrum { get; private set; } = new();
        public D.Generator Generator { get; private set; } = new();
        public D.Meter Multimeter { get; private set; } = new();
        public D.Panel Panel { get; private set; } = new();
        public D.Subscription Subscription { get; private set; } = new();

        public Hantek2xx2(string? gateway = null) : base(gateway ?? "") => inputs = new InputLines(Path.Combine(Folder, "hantek-inputs"));

        public override string Where
        {
            get
            {
                Connect();
                return $"Hantek 2xx2, firmware {Version}, through the gateway at {gateway}";
            }
        }

        string Version => Identity is { _version: { } v } i ? Encoding.ASCII.GetString(v, 0, i.version_len) : "";
        string SerialNumber => Identity is { _serial: { } v } i ? Encoding.ASCII.GetString(v, 0, i.serial_len) : "";

        // ------------------------------------------------------------------------------------------- what the instrument can

        static readonly string[] Waves = ["sine", "square", "triangle", "saw", "trapezoid", "custom"];
        static readonly string[] Couplings = ["dc", "ac", "gnd"]; // Coupling
        static readonly string[] TriggerModes = ["auto", "normal", "single"]; // Sweep
        static readonly string[] Edges = ["rise", "fall", "either"]; // Slope

        static int[] ProbeList => [.. Constants.PROBE_TENTHS.Select(t => (int)t / 10)];
        static int Factor(D.Probe probe) => (int)Constants.PROBE_TENTHS[(int)probe] / 10;

        Profile? profile;
        D.Info? profileOf;

        /// <summary>The C models have no generator, only a test signal: the instrument is asked, where it can be.</summary>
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
                        // no instrument answers: what a D model has
                    }
                if (profile == null || profileOf != Identity)
                    (profile, profileOf) = (ProfileOf(Identity), Identity);
                return profile;
            }
        }

        static Profile ProfileOf(D.Info? i) => new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1", "ch2"],
            Analog = $"two inputs, 8 bit; {Depth} samples of each in a capture",
            Lines = ["d0", "d1"], LinesAre = "ch1 and ch2 through a threshold, not separate inputs", LinesDerived = true,
            VoltsDiv = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6)], Ranges = true,
            TimeDiv = [.. Constants.PS_PER_DIV.Select(ps => ps * 1e-12)],
            Couplings = Couplings, Probes = ProbeList, Edges = Edges,
            Generators = [i?.generator != false
                ? new GeneratorProfile("the generator output", Waves, Constants.GEN_MIN_MHZ / 1000.0, Constants.GEN_MAX_MHZ / 1000.0,
                    Constants.GEN_MIN_AMPLITUDE_MV / 1000.0, Constants.GEN_MAX_AMPLITUDE_MV / 1000.0, Offset: true, Table: D.GEN_TABLE)
                : new GeneratorProfile("the test signal output", ["square"], Constants.GEN_MIN_MHZ / 1000.0, FastestTest)],
            MaxRate = Constants.MAX_RATE_HZ, MaxLength = Depth,
        };

        public override Limits Limits
        {
            get
            {
                Connect();
                var limit = Horizontal.rate_limit;
                double one = 1 / Period(0, limit, Horizontal.interleave), both = 1 / Period(0, limit, false);
                return new Limits
                {
                    Analog = 2, LogicLines = 2, Generator = true, Stream = false,
                    MaxRate = one, MaxRateBoth = both, MaxRateLogic = both,
                    MaxLength = Depth, MaxLengthBoth = Depth, MaxLengthLogic = Depth,
                };
            }
        }

        // ------------------------------------------------------------------------------------------- the link

        static Hantek2xx2()
        {
            On.Hantek2xx2_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.Hantek2xx2_Health.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Supply = p);
            On.Hantek2xx2_State.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Acquisition = p);
            On.Hantek2xx2_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                var i = (int)p.channel;
                o.channels[i] = p;
                o.heard[OfChannel(i)] = o.heard.GetValueOrDefault(OfChannel(i)) + 1; // each input answers for itself
            });
            On.Hantek2xx2_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.Hantek2xx2_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.Hantek2xx2_Spectrum.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Spectrum = p);
            On.Hantek2xx2_Generator.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Generator = p);
            On.Hantek2xx2_Meter.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Multimeter = p);
            On.Hantek2xx2_Panel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Panel = p);
            On.Hantek2xx2_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.Hantek2xx2_WaveTable.handlers += (p, c, _) => c.Owner?.Heard(p.__id, _ => { }); // told back: taken
            On.Hantek2xx2_Problem.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.problems.Add(p.code));
            On.Hantek2xx2_Done.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.done[p.action] = o.done.GetValueOrDefault(p.action) + 1);
            On.Hantek2xx2_Frame.handlers += (p, number, c, _) =>
            {
                var sequence = number.capture_sequence(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => o.Took(p, sequence));
            };
            RegisterCommands();
        }

        static int OfChannel(int channel) => -10 - channel;

        void Took(D.Frame frame, uint sequence) // under gate
        {
            if (coming == null || coming.Sequence != sequence)
                coming = new Shot(sequence);
            var channel = (int)frame.channel;
            if (channel > 1)
                return;
            coming.Frames[channel] = frame;
            if (coming.Mask != (coming.Mask | frame.channels))
                return;
            var shot = coming;
            coming = null;
            shot.Triggered = Acquisition.acquisition is not (D.Acquisition.Auto or D.Acquisition.Roll);
            if (shots.Count == 4)
                shots.Dequeue(); // a reader slower than the instrument gets the newest
            shots.Enqueue(shot);
            framed?.Invoke(shot);
        }

        void Heard(int id, Action<Hantek2xx2> keep)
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
            Refresh(8000);
        }

        public override bool Lost => connection != null && !Open;

        protected override void Leave()
        {
            var was = link;
            link = null;
            was?.Dispose();
        }

        /// <summary>Asks for everything anew: Info, health, state, every settings group and the subscription.</summary>
        public void Refresh(double milliseconds = 5000)
        {
            Connect();
            int[] ids =
            [
                D.Info.__id_, D.Health.__id_, D.State.__id_, OfChannel(0), OfChannel(1), D.Horizontal.__id_, D.Trigger.__id_,
                D.Generator.__id_, D.Meter.__id_, D.Subscription.__id_,
            ];
            var before = ids.Select(Count).ToArray();
            int spectrum = Count(D.Spectrum.__id_), panel = Count(D.Panel.__id_), told = Problems;
            Send(c => L.Actor0.Start.send_GetState(c));
            var all = Wait(() => Gone(told) || ids.Select((id, i) => heard.GetValueOrDefault(id) > before[i]).All(x => x), milliseconds);
            if (Gone(told))
                throw new ScopeException("the gateway has no instrument", "switch it on and connect it to the gateway's computer");
            if (!all)
                throw new ScopeException("no answer from the instrument", Again);
            Wait(() => heard.GetValueOrDefault(D.Spectrum.__id_) > spectrum && heard.GetValueOrDefault(D.Panel.__id_) > panel, 150);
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

        int Problems
        {
            get
            {
                lock (gate)
                    return problems.Count;
            }
        }

        /// <summary>Since that count of problems a gateway has said it has no instrument.</summary>
        bool Gone(int since)
        {
            lock (gate)
                return problems.Skip(since).Contains(D.Problem.Code.NoInstrument);
        }

        void Refused(int since)
        {
            D.Problem.Code[] told;
            lock (gate)
                told = [.. problems.Skip(since).Distinct()];
            if (told.Length > 0)
                throw new ScopeException("the instrument refused: " + string.Join(", ", told.Select(Meaning)), "see: s");
        }

        static string Meaning(D.Problem.Code code) => code switch
        {
            D.Problem.Code.Conflict => "not with what is set otherwise ( scope stopped, multimeter or generator screen on, a channel off, roll below 100ms/div )",
            D.Problem.Code.OutOfRange => "out of range",
            D.Problem.Code.NoData => "no capture or no reading yet",
            D.Problem.Code.NoGenerator => "this model has no generator: only the test signal, gen= and duty=",
            D.Problem.Code.ZeroFailed => "an input was not at 0 V",
            D.Problem.Code.NoSignal => "auto set found no signal",
            D.Problem.Code.Busy => "another command is running",
            D.Problem.Code.NoInstrument => "the gateway has no instrument",
            _ => code.ToString(),
        };

        /// <summary>Sends a settings pack and waits for the group that answers.</summary>
        void Ask(int answer, Func<L.Connection, bool> send, double milliseconds = 3000) => Setting(() =>
        {
            Connect();
            var before = Count(answer);
            var told = Problems;
            Send(send);
            var answered = Wait(() => heard.GetValueOrDefault(answer) > before || Gone(told), milliseconds);
            Refused(told); // a Problem comes before the group
            if (!answered)
                throw new ScopeException("the instrument does not answer", Again);
        });

        /// <summary>Sends a command and waits for its Done pack; a Problem instead of it is thrown.</summary>
        void Do(D.Done.Action action, Func<L.Connection, bool> send, double milliseconds = 5000) => Setting(() =>
        {
            Connect();
            int before, told;
            lock (gate)
                (before, told) = (done.GetValueOrDefault(action), problems.Count);
            Send(send);
            if (!Wait(() => done.GetValueOrDefault(action) > before || problems.Count > told, milliseconds))
                throw new ScopeException($"{action}: the instrument did not tell that it is done", "look at the instrument; " + Again);
            Refused(told);
        });

        void Forget()
        {
            lock (gate)
                shots.Clear();
        }

        // A settings pack starts with every field absent: only those set are changed. The answer is the whole group.

        public void Change(D.Vertical p)
        {
            Ask(OfChannel((int)p.channel), c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Horizontal p)
        {
            Ask(D.Horizontal.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Trigger p)
        {
            Ask(D.Trigger.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Spectrum p) => Ask(D.Spectrum.__id_, c => L.Actor0.Start.send(p, c));

        public void Change(D.Generator p)
        {
            Ask(D.Generator.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        /// <summary>The multimeter; its screen stops the scope. A change of the function takes up to 2 s.</summary>
        public void Change(D.Meter p)
        {
            Ask(D.Meter.__id_, c => L.Actor0.Start.send(p, c), 8000);
            // a gateway may answer before the instrument has switched: asked again until it shows what was set
            var until = Environment.TickCount64 + 4000;
            while ((p.measure_hasValue && Multimeter.measure != p.measure || p.on_hasValue && Multimeter.on != p.on) &&
                   Environment.TickCount64 < until)
            {
                Thread.Sleep(200);
                Refresh();
            }
            Forget();
        }

        public void Change(D.Panel p) => Ask(D.Panel.__id_, c => L.Actor0.Start.send(p, c));

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once; while
        /// frames, settings, state or meter go, the screen of the instrument is off.</summary>
        public void Subscribe(D.Subscription p) => Ask(D.Subscription.__id_, c => L.Actor0.Start.send(p, c), 8000);

        // ------------------------------------------------------------------------------------------- the lines

        bool IsLine(int c) => channels[c].on && (inputs.AsLine[c] || channels[c].logic);
        bool IsAnalog(int c) => channels[c].on && (!IsLine(c) || inputs.AlsoAnalog[c] && !channels[c].logic);

        /// <summary>The threshold of the logic line d0 ( CH1 ) or d1 ( CH2 ), volts at the probe tip; null: half way up
        /// the swing.</summary>
        public void Threshold(int line, double? volts)
        {
            if (line is < 0 or > 1)
                throw new ScopeException($"no line d{line}", "d0 is CH1, d1 is CH2");
            Refresh();
            inputs.Threshold[line] = volts;
            inputs.Save();
            if (IsLine(line) && !IsAnalog(line) && (int)Trigger.source == line) // the trigger of a line is at its threshold
                SendLevel(line, inputs.At(line), strict: false);
        }

        // ------------------------------------------------------------------------------------------- the scales

        /// <summary>Volts of a division at the probe tip.</summary>
        static double PerDivision(D.Vertical v) => Constants.UV_PER_DIV[(int)v.volts_div] / 1e6 * Factor(v.probe);

        /// <summary>Volts at the probe tip of a sample byte of an input at the present settings.</summary>
        public double VoltsOf(int channel, double code) =>
            (code - Middle - channels[channel].position) * PerDivision(channels[channel]) / Steps;

        /// <summary>The trigger level counts sample steps from the middle of the screen.</summary>
        double LevelVolts(int channel, int level) => VoltsOf(channel, Middle + level);

        int LevelOf(int channel, double volts) =>
            (int)Math.Round(volts / PerDivision(channels[channel]) * Steps + channels[channel].position);

        /// <summary>The finest V/div whose eight divisions hold that many volts at the probe tip.</summary>
        static Packs.VoltsDiv ForRange(double volts, int probe)
        {
            var i = 0;
            while (i < Constants.UV_PER_DIV.Length - 1 && Constants.DIVISIONS_Y * (Constants.UV_PER_DIV[i] / 1e6) * probe < volts * 0.999)
                i++;
            return (Packs.VoltsDiv)i;
        }

        static D.Probe ProbeOf(double factor, string key) => Array.IndexOf(ProbeList, (int)factor) is var i and >= 0 && factor == (int)factor
            ? (D.Probe)i
            : throw new ScopeException($"bad value {key}={factor}", "a probe is x" + string.Join(' ', ProbeList));

        // ------------------------------------------------------------------------------------------- the time base

        static double TimeDivSeconds(int time) => Constants.PS_PER_DIV[time] * 1e-12;

        // Seconds from one sample to the next. The firmware makes it of the time base, the limit of the sample rate and,
        // below 1 us/div with one input on, the interleaved sampling ( firmware/src/timebase.rs, fpga.rs ).
        static double Period(int time, D.RateLimit limit, bool alone)
        {
            long clock = time < 6 ? 3 : time < 10 ? 4 : 49;
            long divider = time < 8 ? 0 : time == 8 ? 1 : time == 9 ? 4 : (long)(Constants.PS_PER_DIV[time] / 10_000_000) - 1;
            var least = limit switch { D.RateLimit.Off => 1, D.RateLimit.Grade100 => 5, D.RateLimit.Grade80 => 7, _ => 13 };
            if ((clock + 1) * (divider + 1) < least)
                (clock, divider) = (least - 1, 0);
            return 2000.0 * (clock + 1) * (divider + 1) / (alone && time < 7 ? 2 : 1) * 1e-12;
        }

        bool Alone => Horizontal.interleave && channels[0].on != channels[1].on;
        double Rate => 1 / Period((int)Horizontal.time_div, Horizontal.rate_limit, Alone);

        /// <summary>The time base whose rate is the least that is not under the one wanted; of equal ones the slowest.</summary>
        static int ForRate(double wanted, D.RateLimit limit, bool alone)
        {
            var best = 0;
            var found = 1 / Period(0, limit, alone);
            for (var t = 1; t < Constants.PS_PER_DIV.Length; t++)
            {
                var rate = 1 / Period(t, limit, alone);
                if (rate >= wanted * 0.999 ? rate <= found * 1.001 : found < wanted * 0.999 && rate >= found * 0.999)
                    (best, found) = (t, rate);
            }
            return best;
        }

        /// <summary>The time base whose capture is the shortest that lasts the span.</summary>
        static int ForSpan(double span, D.RateLimit limit, bool alone)
        {
            var best = -1;
            var found = 0.0;
            for (var t = 0; t < Constants.PS_PER_DIV.Length; t++)
            {
                var period = Period(t, limit, alone);
                if (Depth * period >= span * 0.999 && (best < 0 || period <= found * 1.001))
                    (best, found) = (t, period);
            }
            return best < 0 ? Constants.PS_PER_DIV.Length - 1 : best;
        }

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static string Words(D.Health h) =>
            $"battery {Units.Fixed(h.battery_mv / 1000.0, 2)}V{(h.external_power ? ", external power" : "")}{(h.charging ? ", charging" : "")}";

        string VerticalWords(int i)
        {
            var v = channels[i];
            if (!v.on)
                return $"ch{i + 1} off";
            var use = IsLine(i) ? IsAnalog(i) ? $" +d{i}" : $" as d{i} only" : "";
            var per = PerDivision(v);
            return $"ch{i + 1}{use}: range{i + 1}={Units.Volts(per * Constants.DIVISIONS_Y)} ( {Units.Si(per, "V")}/div, window " +
                   $"{Units.Volts(VoltsOf(i, 0))} .. {Units.Volts(VoltsOf(i, 255))} ) coupling{i + 1}={Couplings[(int)v.coupling]} " +
                   $"probe{i + 1}={Factor(v.probe)} position={Units.Fixed(v.position / (double)Steps, 2)}div{(v.bandwidth_limit ? " bw=20MHz" : "")}";
        }

        string TriggerWords()
        {
            var t = Trigger;
            var i = (int)t.source;
            var line = IsLine(i) && !IsAnalog(i);
            var seen = $"{Acquisition.acquisition}".ToLowerInvariant();
            return $"trig={TriggerModes[(int)t.sweep]} src={(line ? $"d{i}" : $"ch{i + 1}")} edge={Edges[(int)t.slope]} " +
                   $"level={Units.Volts(LevelVolts(i, t.level))} {(t.running ? seen : "stopped")}";
        }

        string GeneratorWords()
        {
            var g = Generator;
            var screen = g.on_screen ? " ( its screen is on: the scope stands still )" : "";
            if (Identity?.generator == false && !g.forced)
                return $"test signal: square {Units.Si(g.frequency_hz, "Hz", 7)} duty={g.duty_percent}%{screen}";
            if (!g.output)
                return "gen off" + screen;
            var wave = g.wave switch
            {
                D.Wave.Square => $"square duty={g.duty_percent}%",
                D.Wave.Ramp => $"{(g.symmetry_percent == 50 ? "triangle" : g.symmetry_percent == 100 ? "saw" : "ramp")} sym={g.symmetry_percent}%",
                D.Wave.Trapezoid => $"trapezoid rise={g.rise_percent}% high={g.high_percent}% fall={g.fall_percent}%",
                D.Wave.Sine => "sine",
                _ => "custom",
            };
            return $"gen wave={wave} {Units.Si(g.frequency_hz, "Hz", 7)} ampl={Units.Volts(g.amplitude_mv / 500.0)}pp " +
                   $"offset={Units.Volts(g.offset_mv / 1000.0)}{(g.forced ? " forced" : "")}{screen}";
        }

        /// <summary>The settings as the instrument told them last.</summary>
        string Settings()
        {
            var analog = (IsAnalog(0) ? 1 : 0) + (IsAnalog(1) ? 2 : 0);
            var mode = analog == 0 ? "logic" : analog == 3 ? "both" : analog == 2 ? "ch2" : "one";
            var lines = analog != 0 && (IsLine(0) || IsLine(1)) ? " logic=on" : "";
            var thresholds = string.Concat(Enumerable.Range(0, 2).Where(IsLine).Select(i =>
                $"\nd{i} threshold={(inputs.Threshold[i] is { } t ? Units.Volts(t) : "mid")}"));
            var h = Horizontal;
            var more = $" view={h.view.ToString().ToLowerInvariant()}" +
                       (h.rate_limit != D.RateLimit.Off ? $" limit={h.rate_limit.ToString().ToLowerInvariant()}" : "") +
                       (h.interleave ? " interleave=on" : "");
            return $"""
                mode={mode}{lines} rate={Units.Si(Rate, "Hz")} len={Depth} span={Units.Si(Depth / Rate, "s", 3)} ( {Units.Si(TimeDivSeconds((int)h.time_div), "s")}/div, position={Units.Fixed(h.position / (double)Steps, 2)}div ){more}
                {TriggerWords()}
                {VerticalWords(0)}
                {VerticalWords(1)}{thresholds}
                {GeneratorWords()}
                screen {Acquisition.screen.ToString().ToLowerInvariant()}{(Panel.remote ? " ( dark while watched )" : "")}; meter {(Multimeter.on ? "on" : "off")} {MeterWord(Multimeter.measure)}
                """;
        }

        public override string Info()
        {
            Refresh();
            var i = Identity!;
            var fpga = i.fpga_version_len > 6 ? "V" + i._fpga_version![6].ToString("x2") : "does not answer";
            var generator = i.generator ? "signal generator 5V peak to peak: sine, square, triangle, saw, trapezoid, custom" : "no generator, a square test signal";
            var limits = Limits;
            return $"""
                {Where}
                serial {(SerialNumber.Length > 0 ? SerialNumber : "none")}, FPGA {fpga}, mcu_id 0x{i.mcu_id:x}, last reset: {i.reset}
                two inputs; {generator}; multimeter ( command meter ), its screen ( shot )
                rate: {Units.Si(limits.MaxRate, "Hz")} one input, {Units.Si(limits.MaxRateBoth, "Hz")} both; no gap-free stream
                {Words(Supply)}
                {Profile}
                """;
        }

        public override string State()
        {
            Refresh();
            return Settings();
        }

        // ------------------------------------------------------------------------------------------- settings

        bool Running => Trigger.running && Acquisition.screen == D.Screen.Scope;

        /// <summary>The multimeter and the screen of the generator stop the scope: they are left.</summary>
        void ScopeScreen()
        {
            if (Acquisition.screen == D.Screen.Scope)
                return;
            if (Multimeter.on)
                Change(new D.Meter { on = false });
            if (Generator.on_screen)
                Change(new D.Generator { on_screen = false });
            Refresh();
        }

        protected override bool SetsMiddle(Setup s) =>
            s.Source is ['d' or 'D', ..] || s.Source == null && (s.Mode == "logic" || IsLine((int)Trigger.source) && !IsAnalog((int)Trigger.source));

        protected override void Apply(Setup s)
        {
            Refresh(); // the keys of the instrument may have changed something
            if (s.Acquire != null && s.Acquire != "sample")
                throw new ScopeException($"bad value acq={s.Acquire}", "the instrument samples only: average with c avg=n, filter with smooth=");

            var (analog, line, from, digital) = InputLines.Asked(s, [IsAnalog(0), IsAnalog(1)], [IsLine(0), IsLine(1)]);
            bool[] on = [analog[0] || line[0], analog[1] || line[1]];
            if (s.Mode != null || s.Source != null || s.Edge != null || s.Level != null || s.Trigger != null || s.Rate != null || s.Span != null)
                ScopeScreen();
            for (var i = 0; i < 2; i++)
                (inputs.AsLine[i], inputs.AlsoAnalog[i]) = (line[i], line[i] && analog[i]);
            inputs.Save();

            // ---- the inputs: first those that come on, last those that go off ( the instrument keeps one on )
            var changes = new List<D.Vertical>();
            var scaled = new bool[2];
            for (var i = 0; i < 2; i++)
            {
                var v = new D.Vertical { channel = (D.ChannelId)i };
                var changed = false;
                if (on[i] != channels[i].on)
                    (v.on, changed) = (on[i], true);
                if (channels[i].logic) // the lines are made here, the samples come analog
                    (v.logic, changed) = (false, true);
                var factor = Factor(channels[i].probe);
                if ((i == 0 ? s.Probe1 : s.Probe2) is { } probe)
                {
                    (v.probe, changed) = (ProbeOf(probe, $"probe{i + 1}"), true);
                    factor = probe;
                }
                if ((i == 0 ? s.Coupling1 : s.Coupling2) is { } coupling)
                    (v.coupling, changed) = ((D.Coupling)OneOf(coupling, Couplings, $"coupling{i + 1}"), true);
                if ((i == 0 ? s.Range1 : s.Range2) is { } full)
                    (v.volts_div, changed, scaled[i]) = (ForRange(full, factor), true, true);
                if (changed)
                    changes.Add(v);
            }
            foreach (var v in changes.OrderBy(v => v.on_hasValue && !v.on))
                Change(v);

            // ---- the time base: a capture is 3072 samples of each input, len= is what it is
            var watched = from ?? (on[(int)Trigger.source] ? (int)Trigger.source : on[0] ? 0 : 1);
            var sweep = s.Trigger?.ToLowerInvariant() is { } word ? (D.Sweep)OneOf(word, TriggerModes, "trig") : Trigger.sweep;
            var time = (int)Horizontal.time_div;
            if (s.Rate != null || s.Span != null)
            {
                if (s.Span is <= 0 || s.Rate is <= 0)
                    throw new ScopeException("bad value span or rate", "for example span=10ms, rate=1M");
                time = s.Rate is { } rate ? ForRate(rate, Horizontal.rate_limit, Alone) : ForSpan(s.Span!.Value, Horizontal.rate_limit, Alone);
                if (time != (int)Horizontal.time_div)
                    Change(new D.Horizontal { time_div = (D.TimeDiv)time });
            }
            if (s.Pretrigger is { } pre)
            {
                pre = Math.Clamp(pre, 0, 100);
                // At 100ms/div and slower, and from 5ms/div on while it sweeps, the firmware takes before the trigger what
                // the position asks for; faster it keeps the trigger in the middle of the capture, and the position moves
                // only the picture on the screen.
                var follows = time >= 22 || time >= 18 && sweep != D.Sweep.Single && Horizontal.view == D.View.YT;
                var columns = follows ? (pre * Depth / 100 - 32) / 4 - 150 : (pre - 50) * 3;
                Change(new D.Horizontal { position = (short)Math.Clamp(Math.Round(columns), -225, 225) });
            }

            // ---- the trigger
            var trigger = new D.Trigger();
            var send = false;
            if (watched != (int)Trigger.source || from != null)
                (trigger.source, send) = ((D.ChannelId)watched, true);
            if (s.Edge != null)
                (trigger.slope, send) = ((D.Slope)OneOf(s.Edge, Edges, "edge"), true);
            if (s.Trigger != null)
                (trigger.sweep, trigger.running, send) = (sweep, true, true);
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

            // ---- the generator
            if (s.Gen == null && s.Duty == null && s.Wave == null && s.Amplitude == null && s.Offset == null)
                return;
            var g = new D.Generator();
            if (s.Gen is { } hz)
            {
                if (hz > Constants.GEN_MAX_MHZ / 1000.0)
                    throw new ScopeException($"gen={Units.Si(hz, "Hz")}: the generator goes to {Units.Si(Constants.GEN_MAX_MHZ / 1000.0, "Hz")}");
                if (hz > 0)
                    g.frequency_hz = (uint)Math.Max(1, Math.Round(hz));
                g.output = hz > 0;
            }
            if (s.Duty is { } duty)
                g.duty_percent = (byte)Math.Round(Math.Clamp(duty, 0, 100));
            if (s.Wave?.ToLowerInvariant() is { } wave)
            {
                if (wave == "off")
                    g.output = false;
                else
                {
                    Shape(g, wave);
                    if (s.Gen == null)
                        g.output = true;
                }
            }
            if (s.Amplitude is { } amplitude)
                g.amplitude_mv = Peak(amplitude);
            if (s.Offset is { } offset)
                g.offset_mv = OffsetOf(offset);
            Change(g);
            if (s.Duty != null)
                DutyNote();
        }

        /// <summary>Says that a duty given for another wave than the square did nothing: the instrument takes it
        /// without a word and keeps it for the square.</summary>
        void DutyNote()
        {
            var wave = Generator.wave;
            if (wave == D.Wave.Square)
                return;
            var shaped = wave == D.Wave.Ramp ? "; the ramp is shaped by ge sym= ( 50 triangle, 100 saw )" :
                wave == D.Wave.Trapezoid ? "; the trapezoid is shaped by ge rise= high= fall=" : "";
            Console.WriteLine($"NOTE: duty= acts on the square wave only: wave={Lower(wave)} does not change by it, it is kept for the square{shaped}");
        }

        static void Shape(D.Generator g, string wave)
        {
            OneOf(wave, Waves, "wave");
            g.wave = wave switch
            {
                "sine" => D.Wave.Sine, "square" => D.Wave.Square, "trapezoid" => D.Wave.Trapezoid, "custom" => D.Wave.Custom, _ => D.Wave.Ramp,
            };
            if (wave is "triangle" or "saw")
                g.symmetry_percent = (byte)(wave == "saw" ? 100 : 50);
        }

        /// <summary>The instrument takes the peak of the swing, millivolts.</summary>
        static ushort Peak(double vpp) => vpp >= 0 && vpp <= Constants.GEN_MAX_AMPLITUDE_MV / 1000.0 + 1e-9
            ? (ushort)Math.Round(vpp * 500)
            : throw new ScopeException($"bad value ampl={Units.Volts(vpp)}", $"0..{Units.Volts(Constants.GEN_MAX_AMPLITUDE_MV / 1000.0)} peak to peak");

        static short OffsetOf(double volts) => Math.Abs(volts) <= 2.5 + 1e-9
            ? (short)Math.Round(volts * 1000)
            : throw new ScopeException($"bad value offset={Units.Volts(volts)}", "-2.5V..2.5V");

        /// <summary>The trigger level of an input, volts at the probe tip.</summary>
        void SendLevel(int channel, double volts, bool strict = true)
        {
            var level = LevelOf(channel, volts);
            if (strict && level is < -100 or > 100)
                throw new ScopeException($"level={Units.Volts(volts)} is off the screen of ch{channel + 1}, {Units.Volts(LevelVolts(channel, -100))}..{Units.Volts(LevelVolts(channel, 100))}",
                    "give one inside it, set the range, or level=mid");
            Change(new D.Trigger { level = (sbyte)Math.Clamp(level, -100, 100) });
            wantedLevel = (channel, volts);
        }

        // ------------------------------------------------------------------------------------------- auto setup

        protected override void Widest(int channel)
        {
            wantedLevel = null;
            Change(new D.Vertical { channel = (D.ChannelId)channel, volts_div = Packs.VoltsDiv.V2, position = 0 });
        }

        /// <summary>The finest V/div that shows the signal within six divisions, and 0 V put so that it is in the middle.</summary>
        protected override void FitRange(string source, double min, double max)
        {
            var i = source == "ch2" ? 1 : source == "ch1" ? 0 : -1;
            if (i < 0 || !IsAnalog(i))
                return;
            var id = (D.ChannelId)i;
            for (var tries = 0; tries < 4; tries++)
            {
                var c = Force();
                if (c.Channels.Find(x => x.Name == source) is not { } input)
                    return;
                var (low, high) = Measure.Range(input.Volts);
                var one = (input.High - input.Low) / 255;
                if (low <= input.Low + one / 2 || high >= input.High - one / 2) // cut: look wider first
                {
                    if (channels[i].volts_div == Packs.VoltsDiv.V10 && channels[i].position == 0)
                        break; // beyond the widest range
                    Change(new D.Vertical { channel = id, volts_div = Packs.VoltsDiv.V10, position = 0 });
                    continue;
                }
                var factor = Factor(channels[i].probe);
                var fit = 0;
                for (; fit < Constants.UV_PER_DIV.Length - 1; fit++)
                {
                    var per = Constants.UV_PER_DIV[fit] / 1e6 * factor;
                    if (high - low <= 6 * per && Math.Abs((high + low) / 2) <= 4 * per)
                        break;
                }
                var chosen = Constants.UV_PER_DIV[fit] / 1e6 * factor;
                var position = (sbyte)Math.Clamp(Math.Round(-(high + low) / 2 / chosen * Steps), -100, 100);
                if (fit == (int)channels[i].volts_div && Math.Abs(position - channels[i].position) <= 5)
                    break;
                Change(new D.Vertical { channel = id, volts_div = (Packs.VoltsDiv)fit, position = position });
            }
            if (wantedLevel is { } level && level.Channel == i) // the code of the level moved with the range
                SendLevel(i, level.Volts, strict: false);
        }

        // ------------------------------------------------------------------------------------------- captures

        /// <summary>The instrument sends captures, and tells its settings and state: a single sweep that ends is heard of.
        /// Once on they stay on: other viewers may watch them.</summary>
        void Frames()
        {
            Connect();
            if (Subscription.frames && Subscription.settings && Subscription.state)
                return;
            Forget();
            Subscribe(new D.Subscription { frames = true, settings = true, state = true });
        }

        /// <summary>Subscribing sends the capture that is held: how it is had.</summary>
        void Present()
        {
            Forget();
            Subscribe(new D.Subscription { frames = true });
        }

        // a watch: the acquisition must run
        protected override IDisposable? Series()
        {
            Refresh();
            ScopeScreen();
            if (!Trigger.running)
                Run();
            Frames();
            return null;
        }

        /// <summary>A capture of the settings as they are: one taken before a change is passed over.</summary>
        bool Matches(Shot shot)
        {
            var on = (channels[0].on ? 1 : 0) | (channels[1].on ? 2 : 0);
            if (shot.Mask != on)
                return false;
            for (var i = 0; i < 2; i++)
                if (shot.Frames[i] is { } f && (f.time_div != Horizontal.time_div || f.volts_div != channels[i].volts_div ||
                                                f.probe != channels[i].probe || f.coupling != channels[i].coupling || f.position != channels[i].position))
                    return false;
            return true;
        }

        /// <summary>At 100ms/div and slower the samples are shown as they come, and so are the captures.</summary>
        bool Whole(Shot shot) => Horizontal.view == D.View.Roll || shot.Count >= Depth;

        /// <summary>The next whole capture, at the end of the time the last part of one; null: none.</summary>
        Shot? Next(double waitSeconds)
        {
            var until = Environment.TickCount64 + (long)((waitSeconds + 1.2 * Depth / Rate) * 1000) + 300;
            Shot? part = null;
            while (true)
            {
                if (!Wait(() => shots.Count > 0, Math.Max(0, until - Environment.TickCount64)))
                    return part;
                Shot? shot;
                lock (gate)
                    if (!shots.TryDequeue(out shot))
                        continue;
                if (!Running || Matches(shot)) // a held capture stays as it was taken
                {
                    if (Whole(shot))
                        return shot;
                    part = shot;
                }
                if (Environment.TickCount64 >= until)
                    return part;
            }
        }

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            Frames();
            ScopeScreen();
            var single = Trigger.sweep == D.Sweep.Single;
            var held = false;
            if (single)
            {
                Forget();
                Change(new D.Trigger { running = true }); // one shot: each capture asked for arms the trigger anew
            }
            else if (held = !Running)
                Present();
            else
                Forget();
            var shot = Next(waitSeconds);
            if (shot == null && !single)
            {
                Refresh(); // it may have been stopped by its keys
                if (held = !Running)
                {
                    Present();
                    shot = Next(2);
                }
            }
            if (shot == null)
                return null;
            var c = ToCapture(shot);
            if (held)
                c.Mode += " held(stopped)";
            return c;
        }

        /// <summary>A capture whatever the trigger says; of a stopped scope the one it holds.</summary>
        protected override Capture Force()
        {
            Refresh();
            Frames();
            ScopeScreen();
            var held = !Running;
            if (held)
                Present();
            else
            {
                Forget();
                Do(D.Done.Action.ForceTrigger, c => L.Actor0.Start.send_ForceTrigger(c), 10_000);
            }
            var shot = Next(held ? 2 : 3) ?? throw new ScopeException(held ? "the scope is stopped and holds no capture" : "no capture from the instrument",
                held ? "start it: r" : "see: s");
            var capture = ToCapture(shot);
            if (held)
                capture.Mode += " held(stopped)";
            return capture;
        }

        /// <summary>A capture as volts and time.</summary>
        Capture ToCapture(Shot shot)
        {
            var (pack, mode) = Packed(shot);
            var c = CommonFile.Of(pack);
            c.Mode = mode;
            return c;
        }

        /// <summary>A capture as the pack of the common format, and what it holds in words.</summary>
        (Packs.Capture Pack, string Mode) Packed(Shot shot)
        {
            var count = shot.Count;
            var any = shot.Frames[0] ?? shot.Frames[1]!;
            // a whole number of ticks from one sample to the next
            var rate = 1e12 / Math.Max(1ul, any.sample_period_ps);
            var period = (uint)Math.Clamp(Math.Floor(4e9 / rate), 1, 1000);
            var tick = (uint)Math.Max(1, Math.Round(rate * period));
            var start = -(long)any.trigger_index * period;
            var blocks = new List<Packs.Block>();
            var states = new ushort[count];
            int shown = 0, lines = 0; // the inputs shown as analog; a bit for each line that is there
            for (var i = 0; i < 2; i++)
            {
                if (shot.Frames[i] is not { } f)
                    continue;
                var bytes = CollectionsMarshal.AsSpan(f._samples);
                if (f.logic_samples_hasValue) // a line of the instrument: a bit a sample
                {
                    for (var k = 0; k < count; k++)
                        if ((bytes[k >> 3] >> (k & 7) & 1) != 0)
                            states[k] |= (ushort)(1 << i);
                    lines |= 1 << i;
                    continue;
                }
                var codes = bytes[..count];
                var nanovolts = Constants.UV_PER_DIV[(int)f.volts_div] * 1000.0 / Steps; // of a code, at the input
                var zero = Middle + f.position;
                if (!inputs.AsLine[i] || inputs.AlsoAnalog[i])
                {
                    shown |= 1 << i;
                    var block = new Packs.Block
                    {
                        tick_hz = tick, period = period, start = start, format = Packs.SampleFormat.U8, divisor = 1, _codes = [.. codes],
                    };
                    Lists.Of(block.slots_new, new Packs.Slot
                    {
                        channel = (byte)i, kind = Packs.SlotKind.Value, nv_per_code = (uint)Math.Round(nanovolts),
                        zero_q8 = zero * 256, probe_tenths = Constants.PROBE_TENTHS[(int)f.probe],
                    });
                    blocks.Add(block);
                }
                if (!inputs.AsLine[i])
                    continue;
                lines |= 1 << i;
                inputs.Cut(i, codes, signed: false, zero, nanovolts * Factor(f.probe) / 1e9, FlatSwing, states);
            }

            var pack = new Packs.Capture { record = shot.Sequence, triggered = shot.Triggered };
            if (blocks.Count > 0)
                Lists.Of(pack.blocks_new, [.. blocks]);
            if (lines != 0)
                pack.lines = InputLines.Of(lines, states, tick, period, start);
            var mode = shown == 0 ? "logic" : shown == 3 ? "both" : shown == 2 ? "ch2" : "one";
            return (pack, mode + (shown != 0 && lines != 0 ? " logic=on" : ""));
        }

        // ------------------------------------------------------------------------------------------- files

        Action<Shot>? framed; // for the recorder: every capture, on the thread of the link, under gate

        public override void Feed(Action<object, ulong> take, Action<string> ended)
        {
            Connect();
            lock (gate)
                framed = shot =>
                {
                    if (shot.Count > 0 && Whole(shot))
                        take(Packed(shot).Pack, 0);
                };
            Frames();
        }

        public override Packs.Passport Passport => DataFiles.PassportOf(typeof(Constants), SerialNumber.Length > 0 ? SerialNumber : null);

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override string? Firmware => Identity == null ? null : Version;

        protected override Capture Read(Stream from)
        {
            var file = CommonFile.Parse(from);
            var c = file.ToCapture();
            if (file.Signature!.instrument != Constants.INSTRUMENT)
                c.Raw = null; // another instrument's channels: to be saved by their names
            return c;
        }

        /// <summary>One capture: the frames of its inputs.</summary>
        sealed class Shot(uint sequence)
        {
            public readonly uint Sequence = sequence;
            public readonly D.Frame?[] Frames = [null, null];
            public bool Triggered;

            /// <summary>The inputs whose frames have come, bit 0 is CH1.</summary>
            public int Mask => (Frames[0] == null ? 0 : 1) | (Frames[1] == null ? 0 : 2);

            static int Samples(D.Frame f) => Math.Min(Depth, f.logic_samples_hasValue
                ? Math.Min((int)f.logic_samples, f.samples_len() * 8)
                : f.samples_len());

            /// <summary>Samples of each input: the inputs of a slow sweep may differ by a few.</summary>
            public int Count => Frames[0] is { } a
                ? Frames[1] is { } b ? Math.Min(Samples(a), Samples(b)) : Samples(a)
                : Frames[1] is { } only ? Samples(only) : 0;
        }
    }
}
