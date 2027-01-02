// The FNIRSI 1013D behind a gateway, as scripts and the command line see it. Two analog inputs, sampled by two converter
// cores each at 200 MS/s; the logic lines d0, d1 are those inputs through a threshold. A settings pack changes only the
// fields set, and the instrument answers with the whole group as it is now, after its own limits; a command without a
// reply of its own is answered with Done, one that was not done with Problem. The captures and the stream go into the
// common format, as the web page writes them ( viewer/core/drivers/f1013d.ts ).

using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.FNIRSI1013D_;
using L = org.unirail.AdHocScope.FNIRSI1013DLink;
using On = org.unirail.AdHocScope.FNIRSI1013DLink.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI1013D;

namespace org.unirail.AdHocScope.FNIRSI1013DLink
{
    public partial class Connection
    {
        internal global::AdHocScope.F1013d? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class F1013d : Gated
    {
        /// <summary>The sample clock: every time of the protocol is counted in its periods of 5 ns.</summary>
        public const double Clock = 200_000_000;

        const int MaxSamples = 16382, MaxSamplesFiltered = 8190, MinSamples = 80, MaxDivider = 1_048_575;
        const int LinkBytes = 500_000;                  // a second: what the USB serial port carries of a stream without gaps
        const int RollBases = 11;                       // the first time bases are rolls of the screen: no captures
        const int CodesPerDivision = 25, MaxOffset = 200;

        readonly object gate = new();                   // what was received, and who waits for it
        readonly Dictionary<int, int> heard = [];       // how many packs of each id came
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        D.Problem.Code problem;                         // why the last command was not done
        int problems;
        D.Done done;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public D.Info? Identity { get; private set; }
        public D.Health? Health { get; private set; }
        readonly D.Channel[] channels = new D.Channel[2];
        /// <summary>The settings of an input, 0 is CH1.</summary>
        public D.Channel Channel(int channel) => channels[channel];
        public D.Horizontal Horizontal { get; private set; }
        public D.Trigger Trigger { get; private set; } = new();
        public D.Sequence Sequence { get; private set; } = new();
        public D.Generator Generator { get; private set; }
        public D.CounterSetup CounterSetup { get; private set; }
        public D.Panel Panel { get; private set; }
        public D.Subscription Subscription { get; private set; }
        /// <summary>The frequency the generator really makes, Hz.</summary>
        public double MadeHz { get; private set; }

        // the scale of each input as the last capture or stream told it: what turns a code into volts
        readonly D.Scaling?[] scaling = new D.Scaling?[2];

        public F1013d(string? gateway = null) : base(gateway ?? "") { }

        public override string Where
        {
            get
            {
                Connect();
                return $"FNIRSI 1013D, firmware {Firmware}, through the gateway at {gateway}";
            }
        }

        static readonly string[] Couplings = ["dc", "ac"];
        static readonly string[] Probes = ["x0.5", "x1", "x10", "x20", "x50", "x100", "x1000"];
        static readonly string[] InputModes = ["analog", "logic", "1v8", "3v3", "5v"];
        static readonly string[] TriggerModes = ["auto", "single", "normal"];
        static readonly string[] Kinds = ["edge", "pulse", "nth", "timeout"];
        static readonly string[] Filters = ["off", "boxcar", "cic2", "cic3", "peak"];
        static readonly string[] Sources = ["ch1", "ch2", "ext"];

        static readonly Profile Board = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1", "ch2"], Analog = "two BNC, 8 bit, 200 MS/s",
            Lines = ["d0", "d1"], LinesAre = "d0 = ch1, d1 = ch2 through a threshold, not separate inputs",
            VoltsDiv = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6).Order()], Ranges = true,
            Couplings = Couplings, Probes = [1, 10, 20, 50, 100, 1000], Acquires = ["sample", "avg", "boxcar", "cic2", "cic3", "peak"],
            Generators = [new GeneratorProfile("the calibration post", ["square"], Constants.GEN_MIN_MHZ / 1000.0, Constants.GEN_MAX_MHZ / 1000.0)],
            MaxRate = Constants.MAX_RATE_HZ, MaxStream = LinkBytes, MaxLength = MaxSamples,
        };

        public override Profile Profile => Board;

        public override Limits Limits
        {
            get
            {
                Connect();
                var most = MostSamples;
                return new()
                {
                    Analog = 2, LogicLines = 2, Generator = true, Stream = true,
                    MaxRate = Clock, MaxRateBoth = Clock, MaxRateLogic = Clock,
                    MaxLength = most, MaxLengthBoth = most, MaxLengthLogic = most,
                };
            }
        }

        // ------------------------------------------------------------------------------------------- the link

        static F1013d()
        {
            On.FNIRSI1013D_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.FNIRSI1013D_Health.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Health = p);
            On.FNIRSI1013D_Channel.handlers += (p, c, _) =>
            {
                var i = (int)p.channel;
                c.Owner?.Heard(ChannelKey(i), o =>
                {
                    if (!o.channels[i].Equals(p))
                        o.scaling[i] = null; // the scale of the last capture is of other settings
                    o.channels[i] = p;
                });
            };
            On.FNIRSI1013D_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.FNIRSI1013D_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.FNIRSI1013D_Sequence.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Sequence = p);
            On.FNIRSI1013D_Generator.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => (o.Generator, o.MadeHz) = (p, mhz / 1000.0));
            };
            On.FNIRSI1013D_CounterSetup.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.CounterSetup = p);
            On.FNIRSI1013D_Panel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Panel = p);
            On.FNIRSI1013D_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.FNIRSI1013D_Done.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.done = p);
            On.FNIRSI1013D_Problem.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => (o.problem, o.problems) = (p.code, o.problems + 1));
            RegisterCaptures();
            RegisterStream();
            RegisterCommands();
        }

        static int ChannelKey(int channel) => -1 - channel;

        void Heard(int key, Action<F1013d> keep)
        {
            lock (gate)
            {
                keep(this);
                heard[key] = heard.GetValueOrDefault(key) + 1;
                Monitor.PulseAll(gate);
            }
        }

        int Count(int key)
        {
            lock (gate)
                return heard.GetValueOrDefault(key);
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
            streamInfo = null;
            was?.Dispose();
        }

        /// <summary>Info, Health and every settings group, once: after the keys or the touch screen changed them.</summary>
        public void Refresh(double milliseconds = 3000)
        {
            Connect();
            int[] groups = [D.Info.__id_, ChannelKey(0), ChannelKey(1), D.Horizontal.__id_, D.Trigger.__id_];
            int[] rest = [D.Health.__id_, D.Subscription.__id_]; // told after the settings
            var before = groups.Select(Count).ToArray();
            var after = rest.Select(Count).ToArray();
            var failed = problems;
            bool All(int[] keys, int[] was) => keys.Select((key, i) => heard.GetValueOrDefault(key) > was[i]).All(x => x);
            Send(c => L.Actor0.Start.send_GetState(c));
            Wait(() => All(groups, before) && All(rest, after) || problems > failed && problem == D.Problem.Code.NoInstrument, milliseconds);
            lock (gate)
                if (!All(groups, before))
                    throw problems > failed && problem == D.Problem.Code.NoInstrument
                        ? Refused("state", problem)
                        : new ScopeException("no answer from the instrument", Again);
        }

        void Send(Func<L.Connection, bool> send)
        {
            var until = Environment.TickCount64 + 2000;
            while (!send(connection!)) // the send queue is full
            {
                if (link is not { IsOpen: true } || Environment.TickCount64 > until)
                    throw new ScopeException("link: " + (broken ?? "nothing is sent"), Again);
                Thread.Sleep(2);
            }
        }

        /// <summary>
        /// Sends and waits for the answer, a pack of that key. A Problem that comes instead is thrown: the instrument does
        /// its commands one after another, so it is of this one.
        /// </summary>
        void Ask(int key, Func<L.Connection, bool> send, string what, double milliseconds = 3000) => Setting(() =>
        {
            Connect();
            int before, failed;
            lock (gate)
                (before, failed) = (heard.GetValueOrDefault(key), problems);
            Send(send);
            if (!Wait(() => heard.GetValueOrDefault(key) > before || problems > failed, milliseconds))
                throw new ScopeException($"{(global::AdHocScope.Codes.Line(what))}: no answer from the instrument", "see: s; then: rs");
            if (problems > failed)
                throw Refused(what, problem);
        });

        /// <summary>A command answered by Done.</summary>
        int Order(D.Done.Action action, Func<L.Connection, bool> send, double milliseconds = 5000)
        {
            var what = action.ToString();
            Ask(D.Done.__id_, send, what, milliseconds);
            return done.action == action ? done.file : throw new ScopeException($"{(global::AdHocScope.Codes.Line(what))}: the instrument answered {done.action}", "repeat in a moment");
        }

        static ScopeException Refused(string what, D.Problem.Code code)
        {
            var (text, hint) = code switch
            {
                D.Problem.Code.BadArgument => ("a value out of its range, or a combination the hardware can not do", "see: s, h"),
                D.Problem.Code.Busy => ("the instrument is busy: calibration, saving or USB drive mode", "repeat in a moment"),
                D.Problem.Code.WrongState => ("not now: a capture or a stream runs ( another viewer or the recorder? ), the screen shows another view, or ext and the generator collide", "x ( tx ), then repeat"),
                D.Problem.Code.FpgaMismatch => ("the FPGA bitstream does not match the firmware", "see: in"),
                D.Problem.Code.FpgaError => ("the FPGA does not answer", "rs"),
                D.Problem.Code.NoCard => ("no card in the instrument", "insert the card"),
                D.Problem.Code.CardError => ("card error", "check the card"),
                D.Problem.Code.CardFull => ("the card is full", "delete files: dd"),
                D.Problem.Code.NoSuchFile => ("no such file", "see: dv"),
                D.Problem.Code.BadImage => ("the firmware image is damaged or not for this instrument", ""),
                D.Problem.Code.TooLarge => ("the file is too large", ""),
                D.Problem.Code.NoInstrument => ("the gateway has no instrument", "switch the instrument on and connect it to the computer of the gateway"),
                _ => ($"problem {code}", ""),
            };
            return new ScopeException($"{(global::AdHocScope.Codes.Line(what))}: {text}", hint);
        }

        // ------------------------------------------------------------------------------------------- one pack a group

        /// <summary>One input: new() { channel = D.ChannelName.CH1, volts_div = D.VoltsDiv.V1 }.</summary>
        public void Change(D.Channel p) => Ask(ChannelKey((int)p.channel), c => L.Actor0.Start.send(p, c), "channel");

        /// <summary>Time base and filter.</summary>
        public void Change(D.Horizontal p) => Ask(D.Horizontal.__id_, c => L.Actor0.Start.send(p, c), "horizontal");

        /// <summary>Trigger, record length, trigger point and RUN / STOP.</summary>
        public void Change(D.Trigger p) => Ask(D.Trigger.__id_, c => L.Actor0.Start.send(p, c), "trigger");

        /// <summary>What a capture takes: one, segments, or a sum.</summary>
        public void Change(D.Sequence p) => Ask(D.Sequence.__id_, c => L.Actor0.Start.send(p, c), "sequence");

        /// <summary>The square wave on the calibration post.</summary>
        public void Change(D.Generator p)
        {
            Ask(D.Generator.__id_, c => L.Actor0.Start.send(p, 0, c), "generator"); // what the hardware makes is the instrument's to tell
            Thread.Sleep(5); // the output settles
        }

        /// <summary>The frequency counter of the FPGA.</summary>
        public void Change(D.CounterSetup p) => Ask(D.CounterSetup.__id_, c => L.Actor0.Start.send(p, c), "counter");

        /// <summary>Brightness of the screen and of its grid.</summary>
        public void Change(D.Panel p) => Ask(D.Panel.__id_, c => L.Actor0.Start.send(p, c), "panel");

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once.</summary>
        public void Subscribe(D.Subscription p) => Ask(D.Subscription.__id_, c => L.Actor0.Start.send(p, c), "subscription");

        // ------------------------------------------------------------------------------------------- the time base

        static bool Filtered(D.Filter filter) => filter != D.Filter.Off;

        /// <summary>Between two samples of a channel, in periods of 5 ns: with a filter the FPGA takes an even number.</summary>
        static uint IntervalOf(uint divider, bool filtered) => filtered && divider > 0 ? 2 * ((divider >> 1) + 1) : divider + 1;

        /// <summary>Samples of a channel in a second, as the settings are now.</summary>
        public double Rate => Clock / IntervalOf(Horizontal.divider, Filtered(Horizontal.filter));

        /// <summary>A sample of the trigger, in periods of 5 ns: what a pulse width, a timeout and an idle time are counted
        /// in, as the FPGA takes them. A word of the record memory - two samples without a filter, one with it ( there is
        /// none at the full rate ); a period on EXT.</summary>
        uint TriggerWord(D.TriggerSource source) =>
            source == D.TriggerSource.EXT ? 1 :
            Filtered(Horizontal.filter) && Horizontal.divider > 0 ? IntervalOf(Horizontal.divider, true) : 2 * (Horizontal.divider + 1);

        int Samples => Trigger.samples_hasValue ? Trigger.samples : 0;
        int Pretrigger => Trigger.pretrigger_hasValue ? Trigger.pretrigger : 0;
        int MostSamples => Filtered(Horizontal.filter) ? MaxSamplesFiltered : MaxSamples;

        // ------------------------------------------------------------------------------------------- volts

        static double ProbeFactor(D.Probe probe) => Constants.PROBE_TENTHS[(int)probe] / 10.0;

        static double VoltsPerDiv(D.Channel c) => Constants.UV_PER_DIV[(int)c.volts_div] / 1e6 * ProbeFactor(c.probe);

        /// <summary>Volts of one ADC code at the tip of the probe.</summary>
        static double VoltsPerCode(D.Scaling s) => s.uv_per_code_q8 / 256e6 * ProbeFactor(s.probe);

        /// <summary>The volts of an ADC code as the trigger takes it ( before invert ).</summary>
        static double VoltsOfRaw(D.Scaling s, double raw) => (s.invert ? -1 : 1) * (raw - s.zero_q8 / 256.0) * VoltsPerCode(s);

        /// <summary>The ADC code, as the trigger takes it, of volts at the probe tip.</summary>
        static double RawOfVolts(D.Scaling s, double volts) => s.zero_q8 / 256.0 + (s.invert ? -1 : 1) * volts / VoltsPerCode(s);

        static (double Low, double High) Window(D.Scaling s)
        {
            double a = VoltsOfRaw(s, 0), b = VoltsOfRaw(s, 255);
            return (Math.Min(a, b), Math.Max(a, b));
        }

        /// <summary>The scale of an input fits its settings.</summary>
        bool Fits(D.Scaling s, int channel)
        {
            var c = channels[channel];
            return s.volts_div == c.volts_div && s.probe == c.probe && s.coupling == c.coupling && s.invert == c.invert;
        }

        /// <summary>The scale of an input as it is set now; a forced capture tells it when nothing has yet.</summary>
        D.Scaling ScalingOf(int channel)
        {
            if (scaling[channel] is { } known && Fits(known, channel))
                return known;
            if (!channels[channel].on)
                throw new ScopeException($"ch{channel + 1} is off", $"se mode=both, or: ch {channel + 1} on=on");
            ForceShort();
            return scaling[channel] is { } read && Fits(read, channel) ? read : throw new ScopeException($"the scale of ch{channel + 1} is not known", "c, then repeat");
        }

        // ------------------------------------------------------------------------------------------- words about the instrument

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static string SupplyText(D.Health h) =>
            $"battery {h.battery_percent}%{(h.charging ? " charging" : "")}{(h.temperature_hasValue ? $", {h.temperature} C" : "")}, up {Units.Si(h.uptime_s, "s", 3)}, frames dropped {h.dropped_frames}";

        public override string Info()
        {
            Refresh();
            var i = Identity!;
            return $"""
                {Where}
                FPGA bitstream 0x{i.fpga:X4} ( the firmware needs 0x{i.fpga_needed:X4} ){(i.fpga == i.fpga_needed ? "" : " - MISMATCH, no captures")}, inputs {(i.calibrated ? "calibrated" : "NOT calibrated")}, card {(i.card_sectors == 0 ? "none" : Units.Si(i.card_sectors * 512.0, "B"))}{(Health is { } h ? "\n" + SupplyText(h) : "")}
                analog ch1 ch2: 50mV .. 5V a division ( x probe ), dc/ac, invert, offset; logic lines d0 = ch1, d1 = ch2 by a threshold
                rate 200MHz / 1..{MaxDivider + 1}; capture {MaxSamples} samples a channel ( {MaxSamplesFiltered} with a filter ), up to 256 segments, average up to 65536
                stream about 500 KB a second without gaps; generator: square wave 24mHz..25MHz on the calibration post; frequency counter in the FPGA
                {Board}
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
            var (one, two) = (channels[0], channels[1]);
            var mode = (one.on, two.on) switch
            {
                (true, true) when one.mode != D.InputMode.Analog && two.mode != D.InputMode.Analog => "logic",
                (true, true) => one.mode != D.InputMode.Analog ? "ch2 logic=on" : two.mode != D.InputMode.Analog ? "one logic=on" : "both",
                (true, false) => one.mode != D.InputMode.Analog ? "logic" : "one",
                (false, true) => two.mode != D.InputMode.Analog ? "logic" : "ch2",
                _ => "none ( both inputs off )",
            };
            var samples = Samples;
            var lines = new List<string>
            {
                $"mode={mode} acq={(h.filter == D.Filter.Off ? "sample" : Filters[(int)h.filter])}{(h.fir ? "+fir" : "")} rate={Units.Si(Rate, "Hz")} len={samples} " +
                $"span={Units.Si(samples / Rate, "s", 3)} pre={Units.Fixed(samples > 0 ? Pretrigger * 100.0 / samples : 0, 0)}%{(h.time_div_hasValue ? $" tdiv={Div((int)h.time_div)}" : "")}{(t.running ? " RUN" : " STOPPED")}",
                TriggerText(),
            };
            for (var i = 0; i < 2; i++)
                lines.Add(ChannelText(i));
            var g = Generator;
            lines.Add(g.on ? $"gen={Units.Si(g.frequency_mhz / 1000.0, "Hz", 7)} ( made {Units.Si(MadeHz, "Hz", 7)} ) duty={g.duty / 100.0}%" : "gen off");
            if (Sequence is { mode_hasValue: true } q && q.mode != D.SequenceMode.Off)
                lines.Add(SequenceText());
            if (CounterSetup.gate_hasValue && CounterSetup.gate != D.CounterGate.Off)
                lines.Add($"counter gate={Gates[(int)CounterSetup.gate]} src={CounterSources[(int)CounterSetup.source]}");
            if (streamInfo != null)
                lines.Add("STREAM running: no captures until it ends ( rc takes it, sm off ends it )");
            return string.Join('\n', lines);
        }

        static string Div(int timeDiv) => Units.Si(Constants.PS_PER_DIV[timeDiv] * 1e-12, "s");

        string TriggerText()
        {
            var t = Trigger;
            var source = (int)t.source;
            var text = $"trig={TriggerModes[(int)t.mode]} src={Sources[source]} edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}";
            if (t.source != D.TriggerSource.EXT)
                text += scaling[source] is { } s && Fits(s, source) ? $" level={Units.Volts(VoltsOfRaw(s, t.level))} ( code {t.level} )" : $" level=code {t.level} ( volts after a capture )";
            if (t.kind != D.TriggerType.Edge)
            {
                string Time(uint samples) => $" ( {Units.Si((double)samples * TriggerWord(t.source) / Clock, "s", 3)} )";
                text += $" kind={Kinds[(int)t.kind]}{(t.kind == D.TriggerType.PulseWidth ? t.longer_hasValue && t.longer ? " longer than" : " shorter than" : "")}" +
                        (t.count_hasValue ? $" count={t.count}{(t.kind == D.TriggerType.NthEdge ? "" : Time(t.count))}" : "") +
                        (t.kind == D.TriggerType.NthEdge && t.idle_hasValue ? $" idle={t.idle}{Time(t.idle)}" : "");
            }
            if (t.holdoff_hasValue && t.holdoff > 0)
                text += $" holdoff={Units.Si(t.holdoff / Clock, "s", 3)}";
            return text;
        }

        string ChannelText(int i)
        {
            var c = channels[i];
            if (!c.on)
                return $"ch{i + 1} off";
            var per = VoltsPerDiv(c);
            var text = $"range{i + 1}={Units.Volts(per * 8)} ( {Units.Si(per, "V")}/div";
            if (scaling[i] is { } s && Fits(s, i))
            {
                var (low, high) = Window(s);
                text += $", window {Units.Volts(low)} .. {Units.Volts(high)}";
            }
            text += $" ) coupling{i + 1}={(c.coupling == Packs.CouplingDcAc.AC ? "ac" : "dc")} probe{i + 1}={Units.Fixed(ProbeFactor(c.probe), c.probe == D.Probe.X0_5 ? 1 : 0)}";
            if (c.invert)
                text += " inverted";
            if (c.offset != 0)
                text += $" offset={c.offset} codes";
            if (c.mode != D.InputMode.Analog)
                text += $" logic line d{i} ( {InputModes[(int)c.mode]} )";
            return text;
        }

        string SequenceText()
        {
            var q = Sequence;
            return q.mode == D.SequenceMode.Segments
                ? $"sequence segments count={q.count} slot={q.slot} holdoff={Units.Si((q.holdoff_hasValue ? q.holdoff : 0) / 1e9, "s", 3)}{(q.circular ? " circular" : "")}"
                : $"sequence average records={q.records} positions={q.count}";
        }

        // ------------------------------------------------------------------------------------------- settings

        static int Line(string source) => source switch
        {
            "d0" or "ch1" => 0,
            "d1" or "ch2" => 1,
            _ => throw new ScopeException($"no source {source}", "src is ch1|ch2|ext, or a logic line d0 ( ch1 ) | d1 ( ch2 )"),
        };

        protected override void Apply(Setup s)
        {
            Connect();
            Refresh(); // the keys and the touch screen change settings too: what is sent builds on what is there
            var source = s.Source?.ToLowerInvariant();
            if (source != null && source != "ext")
            {
                var of = Line(source);
                if (s.Mode?.ToLowerInvariant() == "one" && of == 1 && s.Logic != true || s.Mode?.ToLowerInvariant() == "ch2" && of == 0 && s.Logic != true)
                    throw new ScopeException($"src={source} is off in mode={s.Mode}", "mode=both, or the mode of that input ( one is ch1, ch2 is ch2 )");
            }
            if (s.Gen is { } hz && (hz < 0 || hz > Board.Generators[0].MaxHz || hz is > 0 and < 0.024))
                throw new ScopeException($"bad value gen={hz}", "0.024Hz .. 25MHz, or off");

            ApplyInputs(s, source);
            ApplyTime(s);
            ApplyTrigger(s, source);
            // Setup.Hysteresis is left alone: the trigger of this instrument has none

            if (s.Gen == null && s.Duty == null && s.Wave == null)
                return;
            var g = new D.Generator();
            if (s.Wave != null)
                g.on = s.Wave.ToLowerInvariant() != "off";
            if (s.Gen is { } frequency)
            {
                g.on = frequency > 0;
                if (frequency > 0)
                    g.frequency_mhz = (ulong)Math.Round(frequency * 1000);
            }
            if (s.Duty is { } duty)
                g.duty = (ushort)Math.Round(Math.Clamp(duty, 0, 100) * 100);
            Change(g);
        }

        // which inputs are on, what they are, and their scale
        void ApplyInputs(Setup s, string? source)
        {
            bool[] on = [channels[0].on, channels[1].on];
            var mode = s.Mode?.ToLowerInvariant();
            var inputs = new D.InputMode?[2];
            if (mode != null)
                switch (OneOf(mode, ["one", "ch2", "both", "logic"], "mode"))
                {
                    case 0: (on, inputs[0]) = ([true, false], D.InputMode.Analog); break;
                    case 1: (on, inputs[1]) = ([false, true], D.InputMode.Analog); break;
                    case 2: (on, inputs) = ([true, true], [D.InputMode.Analog, D.InputMode.Analog]); break;
                    default:
                        on = [true, true]; // a line that has a threshold keeps it
                        for (var i = 0; i < 2; i++)
                            if (channels[i].mode == D.InputMode.Analog)
                                inputs[i] = D.InputMode.Logic;
                        break;
                }
            else if (source != null && source != "ext")
            {
                var i = Line(source);
                on[i] = true;
                if (source[0] == 'd' && channels[i].mode == D.InputMode.Analog)
                    inputs[i] = D.InputMode.Logic;
                else if (source[0] == 'c' && channels[i].mode != D.InputMode.Analog)
                    inputs[i] = D.InputMode.Analog;
            }

            // logic=on: the input not taken as analog is a line beside the other one; off: no line
            if (s.Logic == true && mode is null or "one")
                (on, inputs[1]) = ([true, true], D.InputMode.Logic);
            else if (s.Logic == true && mode == "ch2")
                (on, inputs[0]) = ([true, true], D.InputMode.Logic);
            else if (s.Logic == true && mode == "both")
                throw new ScopeException("a logic line takes its input: not beside two analog ones", "mode=one logic=on ( ch1 and d1 ), mode=ch2 logic=on ( ch2 and d0 ), or mode=logic");
            else if (s.Logic == false)
                inputs = [D.InputMode.Analog, D.InputMode.Analog];

            double?[] range = [s.Range1, s.Range2];
            string?[] coupling = [s.Coupling1, s.Coupling2];
            int?[] probe = [s.Probe1, s.Probe2];
            for (var i = 0; i < 2; i++)
            {
                var now = channels[i];
                var c = new D.Channel { channel = (D.ChannelName)i };
                var changed = false;
                if (on[i] != now.on) { c.on = on[i]; changed = true; }
                if (inputs[i] is { } input && input != now.mode) { c.mode = input; changed = true; }
                if (coupling[i] is { } dc) { c.coupling = (Packs.CouplingDcAc)OneOf(dc, Couplings, $"coupling{i + 1}"); changed = true; }
                var factor = ProbeFactor(now.probe);
                if (probe[i] is { } p) // the common settings have whole probe factors: 0 is what x0.5 comes as
                {
                    factor = p == 0 ? 0.5 : p;
                    var at = Array.IndexOf(Constants.PROBE_TENTHS, (uint)Math.Round(factor * 10));
                    c.probe = at >= 0 ? (D.Probe)at : throw new ScopeException($"bad value probe{i + 1}={p}", "the probe is one of " + string.Join(' ', Probes));
                    changed = true;
                }
                if (range[i] is { } full) // the smallest scale whose eight divisions hold it
                {
                    var best = Constants.UV_PER_DIV.Length - 1;
                    while (best > 0 && Constants.UV_PER_DIV[best] / 1e6 * factor * 8 < full * 0.999)
                        best--;
                    c.volts_div = (D.VoltsDiv)best;
                    changed = true;
                }
                if (changed)
                    Change(c);
            }
        }

        // sample rate, record length, trigger point, filter
        void ApplyTime(Setup s)
        {
            if (s.Acquire == null && s.Rate == null && s.Span == null && s.Length == null && s.Pretrigger == null && s.Mode == null)
                return;
            var filter = Horizontal.filter;
            if (s.Acquire?.ToLowerInvariant() is { } acquire)
                filter = acquire switch
                {
                    "sample" => D.Filter.Off,
                    "avg" => filter is D.Filter.CIC2 or D.Filter.CIC3 ? filter : D.Filter.Boxcar,
                    _ => (D.Filter)OneOf(acquire, Filters, "acq"),
                };
            var filtered = Filtered(filter);
            var most = filtered ? MaxSamplesFiltered : MaxSamples;

            const double slowest = Clock / (MaxDivider + 1);
            var rate = s.Rate is { } r ? Math.Clamp(r, slowest, Clock) : (double?)null;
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
                    rate = Math.Max(slowest, n / span);
                    if (rate > Clock)
                        (rate, n) = (Clock, (int)Math.Round(span * Clock));
                    length = n;
                }
            }

            var total = length is { } wanted ? Math.Clamp(wanted, MinSamples, most) & ~1 : Math.Min(Samples, most);
            var pre = s.Pretrigger is { } percent ? (int)Math.Round(total * Math.Clamp(percent, 0, 100) / 100) :
                      total != Samples && Samples > 0 ? (int)((long)Pretrigger * total / Samples) : Pretrigger;
            pre = Math.Clamp(pre, 0, total - 2) & ~1;
            var record = new D.Trigger();
            var resize = total != Samples || pre != Pretrigger;
            if (resize)
                (record.samples, record.pretrigger) = ((ushort)total, (ushort)pre);

            var h = new D.Horizontal();
            var changed = false;
            if (filter != Horizontal.filter) { h.filter = filter; changed = true; }
            if (rate is { } hz)
            {
                var interval = (long)Math.Max(1, Math.Round(Clock / hz));
                if (filtered && interval > 1 && interval % 2 != 0)
                    interval++;
                h.divider = (uint)Math.Min(interval - 1, MaxDivider);
                changed = true;
            }

            // a filter holds half as many samples: the record is made shorter before it, longer after it
            if (resize && total < Samples)
                Change(record);
            if (changed)
                Change(h);
            if (resize && total >= Samples)
                Change(record);
        }

        void ApplyTrigger(Setup s, string? source)
        {
            var t = new D.Trigger();
            var changed = false;
            if (s.Trigger != null) { t.mode = (D.TriggerMode)OneOf(s.Trigger, TriggerModes, "trig"); t.running = true; changed = true; }
            var to = source == null ? (D.TriggerSource?)null : source == "ext" ? D.TriggerSource.EXT : (D.TriggerSource)Line(source);
            // the trigger goes to an input that is taken
            if (to == null && s.Mode != null && Trigger.source_hasValue && Trigger.source != D.TriggerSource.EXT && !channels[(int)Trigger.source].on)
                to = Trigger.source == D.TriggerSource.CH1 ? D.TriggerSource.CH2 : D.TriggerSource.CH1;
            if (to is { } chosen) { t.source = chosen; changed = true; }
            if (s.Edge != null) { t.edge = (Packs.Edge)OneOf(s.Edge, ["rise", "fall"], "edge"); changed = true; }

            var watched = to ?? Trigger.source;
            if (s.Level is { } level)
            {
                if (watched == D.TriggerSource.EXT)
                    throw new ScopeException("the external trigger has no level", "src=ch1 or ch2 first");
                var scale = ScalingOf((int)watched);
                var code = Math.Round(RawOfVolts(scale, level));
                if (code is < -4 or > 259)
                {
                    var (low, high) = Window(scale);
                    throw new ScopeException($"level={Units.Volts(level)} is outside the input, {Units.Volts(low)}..{Units.Volts(high)}", "give a level inside it, set range1=, or level=mid");
                }
                t.level = (byte)Math.Clamp(code, 0, 255);
                changed = true;
            }
            else if (source is ['d', ..])
            {
                t.level = ThresholdOf(Line(source)); // a logic line triggers where it is cut
                changed = true;
            }
            if (changed)
                Change(t);
        }

        protected override void Widest(int channel)
        {
            if (channels[channel].volts_div != D.VoltsDiv.V5)
                Change(new D.Channel { channel = (D.ChannelName)channel, volts_div = D.VoltsDiv.V5 });
        }

        protected override void FitRange(string source, double min, double max)
        {
            var channel = source == "ch2" ? 1 : 0;
            var scale = ScalingOf(channel);
            var now = (double)Constants.UV_PER_DIV[(int)scale.volts_div];
            // the ends of the converter move with the volts of a division
            var (low, high) = Window(scale);
            var level = Trigger.source == (D.TriggerSource)channel ? VoltsOfRaw(scale, Trigger.level) : (double?)null;
            for (var i = Constants.UV_PER_DIV.Length - 1; i >= 0; i--)
            {
                var factor = Constants.UV_PER_DIV[i] / now;
                if (low * factor * 0.95 > min || high * factor * 0.95 < max)
                    continue;
                if ((D.VoltsDiv)i == channels[channel].volts_div)
                    return;
                Change(new D.Channel { channel = (D.ChannelName)channel, volts_div = (D.VoltsDiv)i });
                if (level is { } volts) // the level stays where it was in volts
                    Change(new D.Trigger { level = (byte)Math.Clamp(Math.Round(RawOfVolts(ScalingOf(channel), volts)), 0, 255) });
                return;
            }
        }

        protected override string? Firmware => link != null && Identity is { } i ? $"{i.major}.{i.minor}.{i.patch}" : null;

        // ------------------------------------------------------------------------------------------- files

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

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
