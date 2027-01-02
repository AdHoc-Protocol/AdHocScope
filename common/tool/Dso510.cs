// The FNIRSI DSO-510 behind a gateway, as scripts and the command line see it. One analog input of 8 bits, 25 codes a
// division; the logic line d0 is that input through a threshold. The instrument answers every settings pack with the
// whole group as it is now, after its own limits. The captures and the stream go into the common format, as the web page
// writes them ( viewer/core/drivers/dso510.ts ).

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO510_;
using L = org.unirail.AdHocScope.DSO510Link;
using On = org.unirail.AdHocScope.DSO510Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO510;

namespace org.unirail.AdHocScope.DSO510Link
{
    public partial class Connection
    {
        internal global::AdHocScope.Dso510? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class Dso510 : Gated
    {
        const int Columns = 300;                        // of the screen: where the trigger point is
        const int FirstLive = (int)D.TimeDiv.ms5;       // from here on a record is sent while it still fills
        const double Highest = 50_000;                  // of the generator, Hz

        readonly object gate = new();                   // what was received, and who waits for it
        readonly Queue<D.Frame> frames = new();
        readonly Dictionary<int, int> heard = [];       // how many packs of each id came
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        bool shot;                                      // the one capture of trig=single has been taken
        uint captures;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public D.Info Identity { get; private set; }
        public D.Health Supply { get; private set; }
        public D.Network Network { get; private set; }
        public D.Horizontal Horizontal { get; private set; }
        public D.Vertical Vertical { get; private set; }
        public D.Trigger Trigger { get; private set; }
        public D.Generator Generator { get; private set; } = new();
        public D.Panel Panel { get; private set; }
        public D.Logic Logic { get; private set; }
        public D.Subscription Subscription { get; private set; }
        /// <summary>The frequency the generator really makes, Hz.</summary>
        public double MadeHz { get; private set; }

        public Dso510(string? gateway = null) : base(gateway ?? "") { }

        public override string Where
        {
            get
            {
                Connect();
                return $"FNIRSI DSO-510, firmware {Identity.major}.{Identity.minor}.{Identity.patch}, through the gateway at {gateway}";
            }
        }

        static readonly string[] Waves = ["sine", "square", "triangle", "saw", "dc", "halfwave", "fullwave", "exprise", "expfall", "custom"];
        static readonly string[] Smoothings = ["off", "low", "medium", "high"];
        static readonly string[] TriggerModes = ["auto", "normal", "single"];
        static readonly string[] InputUses = ["analog", "mixed", "logic"];

        static readonly Profile Board = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1"], Analog = "one BNC, 8 bit", Lines = ["d0"],
            LinesAre = "ch1 through a threshold, not a separate input", LinesDerived = true,
            VoltsDiv = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6)], Ranges = true,
            TimeDiv = [.. Constants.PS_PER_DIV.Select(ps => ps * 1e-12)],
            Couplings = ["dc", "ac"], Probes = [1, 10], Acquires = ["sample", "avg", "off", "low", "medium", "high"],
            Generators = [new GeneratorProfile("GEN", Waves, 1, Highest, Constants.GEN_MIN_AMPLITUDE_MV / 1000.0, Constants.GEN_MAX_AMPLITUDE_MV / 1000.0,
                Offset: true, Table: D.GEN_TABLE)],
            MaxRate = Constants.MAX_RATE_HZ, MaxStream = Constants.MAX_STREAM_HZ, MaxLength = (int)Constants.RECORD_LENGTHS[0], SweepsItself = true,
        };

        public override Profile Profile => Board;

        public override Limits Limits => new()
        {
            Analog = 1, LogicLines = 1, Generator = true, Stream = true,
            MaxRate = Board.MaxRate, MaxRateBoth = Board.MaxRate, MaxRateLogic = Board.MaxRate,
            MaxLength = Board.MaxLength, MaxLengthBoth = Board.MaxLength, MaxLengthLogic = Board.MaxLength,
        };

        // ------------------------------------------------------------------------------------------- the link

        static Dso510()
        {
            // the data of a file of the drive arrives into a stream: a class of our own takes it
            org.unirail.AdHocScope._Allocator.DEFAULT.new_CaptureData = _ => new DriveData();

            On.DSO510_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.DSO510_Health.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Supply = p);
            On.DSO510_Network.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Network = p);
            On.DSO510_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.DSO510_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Vertical = p);
            On.DSO510_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.DSO510_Panel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Panel = p);
            On.DSO510_Logic.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Logic = p);
            On.DSO510_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.DSO510_Generator.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz32(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => (o.Generator, o.MadeHz) = (p, mhz / 1000.0));
            };
            On.DSO510_Frame.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                if (o.frames.Count == 4)
                    o.frames.Dequeue(); // a reader slower than the instrument gets the newest
                o.frames.Enqueue(p);
                o.framed?.Invoke(p);
            });
            RegisterStream();
            RegisterCommands();
        }

        void Heard(int id, Action<Dso510> keep)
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
            left = false;
            Refresh(3000);
        }

        public override bool Lost => connection != null && !Open;

        protected override void Leave()
        {
            var was = link;
            link = null;
            was?.Dispose();
        }

        /// <summary>Info, Health, every settings group and the Subscription, once.</summary>
        public void Refresh(double milliseconds = 2000)
        {
            Connect();
            int[] ids =
            [
                D.Info.__id_, D.Health.__id_, D.Horizontal.__id_, D.Vertical.__id_, D.Trigger.__id_, D.Generator.__id_,
                D.Panel.__id_, D.Logic.__id_, D.Subscription.__id_,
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
            Send(send);
            if (!Wait(() => heard.GetValueOrDefault(id) > before, milliseconds))
                throw new ScopeException("the instrument does not answer", Again);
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
            // the trigger level is an ADC code: the instrument moves it with the range and the offset, and its Trigger
            // comes behind the answer. The state is read to have it before going on
            Refresh();
            Forget();
        }

        public void Change(D.Trigger p)
        {
            Ask(D.Trigger.__id_, c => L.Actor0.Start.send(p, c));
            shot = false;
            Forget();
        }

        public void Change(D.Generator p)
        {
            Ask(D.Generator.__id_, c => L.Actor0.Start.send(p, 0, c)); // what the hardware makes is the instrument's to tell
            Thread.Sleep(5); // the output settles
            Forget();
        }

        public void Change(D.Panel p)
        {
            Ask(D.Panel.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(D.Logic p)
        {
            Ask(D.Logic.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once.</summary>
        public void Subscribe(D.Subscription p) => Ask(D.Subscription.__id_, c => L.Actor0.Start.send(p, c));

        // ------------------------------------------------------------------------------------------- the time bases

        // The instrument has no rate and no record length of its own: both follow the time base ( its firmware, units.c ).

        static int Bases => Constants.PS_PER_DIV.Length;
        static double Nanoseconds(int timeDiv) => Constants.PS_PER_DIV[timeDiv] / 1000.0;

        /// <summary>Samples a second at a time base.</summary>
        public static double RateOf(int timeDiv)
        {
            var ticks = (long)Nanoseconds(timeDiv) / 500; // of the 240 MHz timer a sample; under 20 DMA streams interleave
            return ticks >= 20 ? 240e6 / ticks : ticks >= 10 ? 24e6 : 48e6;
        }

        /// <summary>Samples of a capture at a time base: four screens of ten divisions, 4800 at most.</summary>
        public static int RecordOf(int timeDiv) =>
            (int)Math.Min(Board.MaxLength, 4 * (long)(RateOf(timeDiv) * Nanoseconds(timeDiv) * 1e-8 + 1e-6));

        public static double SecondsOf(int timeDiv) => RecordOf(timeDiv) / RateOf(timeDiv);

        /// <summary>The time base for what was asked: a length of time, a sample rate, or both as rate and length.</summary>
        static int? Choose(double? rate, double? span, int? length)
        {
            if (rate is { } exact && length is { } n)
            {
                for (var i = 0; i < Bases; i++)
                    if (Math.Abs(RateOf(i) / exact - 1) < 0.001 && RecordOf(i) >= n)
                        return i;
                span ??= n / exact;
            }
            if (span is { } seconds)
            {
                if (seconds <= 0)
                    throw new ScopeException("bad value span", "span is a time, e.g. 10ms");
                for (var i = 0; i < Bases; i++)
                    if (SecondsOf(i) >= seconds * 0.999)
                        return i;
                return Bases - 1;
            }
            if (rate is { } wanted)
            {
                // the slowest time base that samples at least that fast; above the fastest: the longest record at 48 MS/s
                var best = (int)D.TimeDiv.us2;
                for (var i = 0; i < Bases; i++)
                    if (RateOf(i) >= wanted * 0.999)
                        best = i;
                return best;
            }
            if (length != null)
                throw new ScopeException("len= alone can not be set: the length follows the time base", "give span=10ms or rate=1m");
            return null;
        }

        // ------------------------------------------------------------------------------------------- volts

        static int FactorOf(Packs.Probe probe) => probe == Packs.Probe.X10 ? 10 : 1;

        /// <summary>Volts of one division at the probe tip.</summary>
        static double PerDivision(Packs.VoltsDiv volts, Packs.Probe probe) => Constants.UV_PER_DIV[(int)volts] / 1e6 * FactorOf(probe);

        double PerCode => PerDivision(Vertical.volts_div, Vertical.probe) / D.CODES_PER_DIV;

        /// <summary>The ADC code of 0 V.</summary>
        int ZeroCode => D.ADC_CENTER + Vertical.offset;

        /// <summary>Volts at the probe tip of an ADC code at the present vertical settings.</summary>
        public double VoltsOf(double code) => (code - ZeroCode) * PerCode;

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static string Div(int timeDiv) => Units.Si(Constants.PS_PER_DIV[timeDiv] * 1e-12, "s");

        public override string Info()
        {
            Refresh();
            var i = Identity;
            return $"""
                {Where}
                factory calibration {(i.factory_cal ? "read" : "not read")}, auto zero {(i.auto_zeroed ? "in use" : "never done")}, battery {Units.Fixed(Supply.battery / 1000.0, 2)}V {Supply.battery_percent}%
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
            var t = Trigger;
            var v = Vertical;
            var td = (int)Horizontal.time_div;
            var inputs = Logic.inputs;
            var mode = inputs == Packs.Inputs.Logic ? "logic" : inputs == Packs.Inputs.Mixed ? "one logic=on" : "one";
            var per = PerDivision(v.volts_div, v.probe);
            var g = Generator;
            var gen = !g.on ? "gen off" : g.waveform == D.Waveform.DC ? $"gen wave=dc offset={Units.Volts(g.dc_level_dv / 10.0)}" :
                $"gen wave={Waves[(int)g.waveform]} {Units.Si(g.frequency_hz, "Hz", 5)} ( made {Units.Si(MadeHz, "Hz", 7)} ) ampl={Units.Fixed(g.amplitude_dv / 10.0, 1)}Vpp offset={Units.Volts(g.offset_dv / 10.0)}" +
                (g.waveform == D.Waveform.Square ? $" duty={g.duty_percent}%" : "");
            return $"""
                mode={mode} acq={(v.smoothing == D.Smoothing.Off ? "sample" : Smoothings[(int)v.smoothing])} rate={Units.Si(RateOf(td), "Hz")} len={RecordOf(td)} span={Units.Si(SecondsOf(td), "s", 3)} ( {Div(td)}/div ) pre={Units.Fixed(Horizontal.trigger_position * 100.0 / Columns, 0)}% of the screen
                trig={TriggerModes[(int)t.mode]} src={(inputs == Packs.Inputs.Logic ? "d0" : "ch1")} edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")} level={Units.Volts(VoltsOf(t.level))}{(t.running ? "" : " STOPPED")}
                range1={Units.Volts(per * 8)} ( {Units.Si(per, "V")}/div, window {Units.Volts(VoltsOf(0))} .. {Units.Volts(VoltsOf(255))} ) coupling1={(v.coupling == Packs.CouplingAcDc.AC ? "ac" : "dc")} probe1={FactorOf(v.probe)} position={Units.Fixed(v.offset / (double)D.CODES_PER_DIV, 2)}div
                {gen}{(inputs == Packs.Inputs.Analog ? "" : $"\nlogic threshold={(Logic.threshold == 0 ? "mid" : Units.Volts(VoltsOf(Logic.threshold)))}")}{(Subscription.samples != D.StreamRate.Off ? "\nSTREAM running: no captures until it ends ( rc takes it, sm off ends it )" : "")}
                """;
        }

        // switched off or restarting on purpose ( po, fw ): Snapshot does not join the instrument again by itself
        bool left;

        public override IReadOnlyList<string>? Snapshot()
        {
            if (left && !Open)
                return null;
            Refresh();
            return SettingLines();
        }

        /// <summary>The settings as the instrument told them last, as command lines that set them again: a line comes
        /// after those it depends on ( the range before the levels in volts, the waveform before its numbers, gen= last
        /// as it switches the generator on or off ).</summary>
        IReadOnlyList<string> SettingLines()
        {
            static string V(double volts) => Units.Fixed(volts, 5) + "V";
            var t = Trigger;
            var v = Vertical;
            var g = Generator;
            var p = Panel;
            var lines = new List<string>
            {
                $"logic inputs={InputUses[(int)Logic.inputs]}",
                $"set acq={(v.smoothing == D.Smoothing.Off ? "sample" : Smoothings[(int)v.smoothing])}",
                $"set coupling1={(v.coupling == Packs.CouplingAcDc.AC ? "ac" : "dc")}",
                $"set probe1={FactorOf(v.probe)}",
                $"set range1={V(PerDivision(v.volts_div, v.probe) * 8)}",
                $"vertical pos={Units.Fixed(v.offset / (double)D.CODES_PER_DIV, 2)}",
                $"horizontal tdiv={Div((int)Horizontal.time_div)}",
                $"horizontal column={Horizontal.trigger_position}",
                $"set trig={TriggerModes[(int)t.mode]}",
                $"set edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}",
                $"set level={V(VoltsOf(t.level))}",
                $"logic threshold={(Logic.threshold == 0 ? "mid" : V(VoltsOf(Logic.threshold)))}",
                $"set wave={Waves[(int)g.waveform]}",
                $"set offset={V((g.waveform == D.Waveform.DC ? g.dc_level_dv : g.offset_dv) / 10.0)}",
                $"set ampl={V(g.amplitude_dv / 10.0)}",
                $"set duty={g.duty_percent}%",
                g.on ? $"set gen={Math.Max(1, (int)g.frequency_hz)}" : "set gen=off",
                $"panel view={Views[(int)p.view]}",
                $"panel autooff={AutoOffs[(int)p.auto_off]}",
                $"panel brightness={p.brightness}",
                $"panel slot1={p.slot1}",
                $"panel slot2={p.slot2}",
                $"panel slot3={p.slot3}",
                Streaming ? $"stream {StreamHz[(int)Subscription.samples]}" : "stream off",
            };
            if (t.mode != Packs.BasicTriggerMode.Single) // a single shot stops by itself: armed or done is no setting
                lines.Add(t.running ? "run" : "stop");
            return lines;
        }

        // ------------------------------------------------------------------------------------------- settings

        double? wantedLevel; // volts: sent again after the range changes under it

        protected override void Apply(Setup s)
        {
            Connect();
            var source = s.Source?.ToLowerInvariant();

            // the use of the input
            var now = Logic.inputs;
            var inputs = s.Mode == "logic" ? Packs.Inputs.Logic :
                         s.Logic is { } along ? (along ? Packs.Inputs.Mixed : Packs.Inputs.Analog) :
                         (s.Mode == "one" || source == "ch1") && now == Packs.Inputs.Logic ? Packs.Inputs.Analog :
                         source == "d0" && now == Packs.Inputs.Analog ? Packs.Inputs.Mixed : now;
            if (inputs != now)
                Change(new D.Logic { inputs = inputs });

            // the input channel
            var vertical = new D.Vertical();
            var change = false;
            if (s.Acquire != null)
            {
                vertical.smoothing = s.Acquire switch
                {
                    "sample" => D.Smoothing.Off,
                    "avg" => D.Smoothing.High,
                    _ => (D.Smoothing)OneOf(s.Acquire, Smoothings, "acq"),
                };
                change = true;
            }
            if (s.Coupling1 != null)
            {
                vertical.coupling = (Packs.CouplingAcDc)OneOf(s.Coupling1, ["ac", "dc"], "coupling1");
                change = true;
            }
            if (s.Probe1 is { } x)
            {
                vertical.probe = x switch { 1 => Packs.Probe.X1, 10 => Packs.Probe.X10, _ => throw new ScopeException($"bad value probe1={x}", "1 or 10") };
                change = true;
            }
            if (s.Range1 is { } full)
            {
                // the smallest scale whose eight divisions hold it
                var probe = s.Probe1 is { } given ? (given == 10 ? Packs.Probe.X10 : Packs.Probe.X1) : Vertical.probe;
                var best = 0;
                while (best < Constants.UV_PER_DIV.Length - 1 && PerDivision((Packs.VoltsDiv)best, probe) * 8 < full * 0.999)
                    best++;
                vertical.volts_div = (Packs.VoltsDiv)best;
                change = true;
            }
            if (change)
            {
                Change(vertical);
                if (s.Level == null && wantedLevel is { } keep)
                    SendLevel(keep);
            }

            // the time base
            var horizontal = new D.Horizontal();
            change = false;
            if (Choose(s.Rate, s.Span, s.Length) is { } timeDiv)
            {
                horizontal.time_div = (D.TimeDiv)timeDiv;
                change = true;
            }
            if (s.Pretrigger is { } pre)
            {
                horizontal.trigger_position = (ushort)Math.Min(Columns - 1, Math.Round(Math.Clamp(pre, 0, 100) * Columns / 100));
                change = true;
            }
            if (change)
                Change(horizontal);

            // the trigger
            var trigger = new D.Trigger();
            change = false;
            if (s.Trigger != null)
            {
                trigger.mode = (Packs.BasicTriggerMode)OneOf(s.Trigger, TriggerModes, "trig");
                trigger.running = true;
                change = true;
            }
            if (s.Edge != null)
            {
                trigger.edge = (Packs.Edge)OneOf(s.Edge, ["rise", "fall"], "edge");
                change = true;
            }
            if (change)
                Change(trigger);
            if (s.Level is { } level)
                SendLevel(level);
            // s.Hysteresis: the firmware takes an eighth of the swing by itself, there is nothing to set

            // the generator
            if (s.Gen == null && s.Duty == null && s.Wave == null && s.Amplitude == null && s.Offset == null)
                return;
            var g = new D.Generator();
            var wave = s.Wave != null && s.Wave != "off" ? (D.Waveform)OneOf(s.Wave, Waves, "wave") : Generator.waveform;
            if (s.Wave == "off")
                g.on = false;
            else if (s.Wave != null)
                (g.waveform, g.on) = (wave, true);
            if (s.Gen is { } hz)
            {
                if (hz > Highest)
                    throw new ScopeException($"gen={Units.Si(hz, "Hz")}: the generator goes to 50kHz", "give 1Hz .. 50kHz, or off");
                g.on = hz > 0;
                if (hz > 0)
                    g.frequency_hz = (ushort)Math.Max(1, Math.Round(hz));
            }
            if (s.Duty is { } duty)
                g.duty_percent = (byte)Math.Clamp(Math.Round(duty), 1, 99);
            if (s.Amplitude is { } peak)
                g.amplitude_dv = (byte)Math.Clamp(Math.Round(peak * 10), 1, 30);
            if (s.Offset is { } centre)
            {
                var tenth = (byte)Math.Clamp(Math.Round(centre * 10), 0, 31);
                if (wave == D.Waveform.DC)
                    g.dc_level_dv = tenth;
                else
                    g.offset_dv = tenth;
            }
            Change(g);
            // the other waves are built without a duty, and the instrument takes it without a word
            if (s.Duty != null && Generator.waveform != D.Waveform.Square)
                Console.WriteLine($"NOTE: duty= acts on the square wave only: wave={Waves[(int)Generator.waveform]} does not change by it, it is kept for the square");
        }

        void SendLevel(double volts)
        {
            var code = Math.Round(volts / PerCode + ZeroCode);
            if (code is < -2 or > 257)
                throw new ScopeException($"level={Units.Volts(volts)} is outside the window, {Units.Volts(VoltsOf(0))} .. {Units.Volts(VoltsOf(255))}", "give a level inside it, set range1=, or level=mid");
            Change(new D.Trigger { level = (byte)Math.Clamp(code, 0, 255) });
            wantedLevel = volts;
        }

        /// <summary>
        /// Range, time base and level for what is on the input, then a capture. For ch1 the instrument does it itself, as
        /// with its Auto key: the common search reads the noise of eight bits as edges. For d0 the common search is used.
        /// </summary>
        public override Capture Auto(string source = "ch1")
        {
            source = source.Trim().ToLowerInvariant();
            if (source == "d0")
                return base.Auto(source);
            if (source is not ("" or "ch1"))
                throw new ScopeException($"no {source} on this instrument", "a ch1 or a d0");
            Connect();
            if (Logic.inputs == Packs.Inputs.Logic)
                Change(new D.Logic { inputs = Packs.Inputs.Analog });
            if (!Trigger.running)
                Change(new D.Trigger { running = true });
            AutoSet();
            wantedLevel = null;
            Refresh();
            Forget();
            var c = Capture();
            var seen = c.Measure("ch1");
            // a signal slower than the time base the instrument picked: looked at again over a longer time
            if (seen.Freq == null && seen.Pp >= 4 * PerCode && seen.Rises.Length < 3)
            {
                c = Capture(new() { Span = 0.4 });
                if (c.Measure("ch1").Freq is { } f)
                    c = Capture(new() { Span = 5 / f });
            }
            return c;
        }

        /// <summary>The smallest volts/div and the offset that keep min .. max inside eight divisions.</summary>
        protected override void FitRange(string source, double min, double max)
        {
            var count = Constants.UV_PER_DIV.Length;
            for (var i = 0; i < count; i++)
            {
                var per = PerDivision((Packs.VoltsDiv)i, Vertical.probe);
                var offset = (int)Math.Clamp(Math.Round(-(max + min) / 2 / per * D.CODES_PER_DIV), -100, 100);
                var zero = D.ADC_CENTER + offset;
                var top = zero + max / per * D.CODES_PER_DIV;
                var bottom = zero + min / per * D.CODES_PER_DIV;
                if (i < count - 1 && (top > 228 || bottom < 28))
                    continue;
                Change(new D.Vertical { volts_div = (Packs.VoltsDiv)i, offset = (sbyte)offset });
                if (wantedLevel is { } level)
                    SendLevel(level);
                return;
            }
        }

        // ------------------------------------------------------------------------------------------- captures

        /// <summary>The instrument sends frames. Once on they stay on: other viewers may watch them.</summary>
        void Frames()
        {
            Connect();
            if (Subscription.samples != D.StreamRate.Off)
                throw NoCapture();
            if (!Subscription.frames)
            {
                Forget();
                Subscribe(new() { frames = true });
            }
        }

        // a watch: the instrument must run, a stopped one would give nothing but the capture it holds
        protected override IDisposable? Series()
        {
            Connect();
            if (!Trigger.running)
                Change(new D.Trigger { running = true });
            Frames();
            return null;
        }

        bool Live => Trigger.running && Trigger.mode != Packs.BasicTriggerMode.Single && Panel.view == D.ScreenView.Trace && (int)Horizontal.time_div >= FirstLive;

        /// <summary>
        /// The next frame that is a whole capture. A slow time base sends its record while it still fills: a whole one
        /// there holds three screens. A stopped instrument gives the capture it holds, as long as it is.
        /// </summary>
        D.Frame? Next(double milliseconds)
        {
            var whole = !Trigger.running ? 1 : Live ? RecordOf((int)Horizontal.time_div) * 3 / 4 - 16 : 1; // it stops a few samples short
            bool Full()
            {
                while (frames.TryPeek(out var f))
                    if (f._samples is { } s && s.Count >= whole)
                        return true;
                    else
                        frames.Dequeue();
                return false;
            }
            lock (gate)
                return Wait(Full, milliseconds) ? frames.Dequeue() : null;
        }

        double Window => SecondsOf((int)Horizontal.time_div) * 1000; // ms

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            if (Trigger.mode == Packs.BasicTriggerMode.Single && shot)
                Change(new D.Trigger { running = true }); // one more
            Frames();
            Forget();
            // a stopped instrument sends the capture it holds when its state is asked, not again by itself
            if (!Trigger.running)
                Refresh();
            if (Next(waitSeconds * 1000 + Window * 2 + 300) is not { } f)
                return Subscription.samples != D.StreamRate.Off ? throw NoCapture() : null;
            shot = Trigger.mode == Packs.BasicTriggerMode.Single;
            return ToCapture(f);
        }

        /// <summary>A capture whatever the trigger says: the instrument has no such command, Auto mode does it.</summary>
        protected override Capture Force()
        {
            Frames();
            var mode = Trigger.mode;
            var running = Trigger.running;
            var restore = mode != Packs.BasicTriggerMode.Auto || !running;
            if (restore)
                Change(new D.Trigger { mode = Packs.BasicTriggerMode.Auto, running = true });
            Forget();
            var f = Next(1500 + Window * 2);
            if (restore)
                Change(new D.Trigger { mode = mode, running = running });
            return f is { } frame ? ToCapture(frame) : throw NoCapture();
        }

        ScopeException NoCapture() => Subscription.samples != D.StreamRate.Off
            ? new("no captures now: a stream runs for another viewer of the gateway, or it records", "rc <s> takes it; sm off ends it for all")
            : new("no capture from the instrument", "a menu open on the instrument holds the captures: close it, or look with s");

        /// <summary>The ADC codes of a pack of samples: the whole codes and, where the instrument smoothed, their sixteenths.</summary>
        static float[] Codes(List<byte> samples, Func<int, int>? fine, int fineCount)
        {
            var whole = CollectionsMarshal.AsSpan(samples);
            var codes = new float[whole.Length];
            for (var i = 0; i < codes.Length; i++)
                codes[i] = whole[i];
            for (var i = 0; fine != null && i < codes.Length && i < fineCount; i++)
                codes[i] += fine(i) / (float)D.FINE_STEPS;
            return codes;
        }

        /// <summary>A frame as the pack of the common format, and that as volts and time.</summary>
        Capture ToCapture(D.Frame p)
        {
            var a = p.acquisition;
            var samples = p._samples ?? [];
            var fine = p._fine;
            var volts = a.scale.volts_div;
            var zero = a.scale.zero_code;
            var step = Constants.UV_PER_DIV[(int)volts] * 1000.0 / D.CODES_PER_DIV; // nV at the input
            var use = Logic.inputs;
            var rate = p.sample_rate_hz;
            var start = -(long)a.trigger_index;

            var pack = new Packs.Capture { triggered = a.triggered, record = ++captures };
            if (use != Packs.Inputs.Logic)
            {
                var block = new Packs.Block { tick_hz = rate, period = 1, start = start };
                if (fine != null)
                {
                    block.format = Packs.SampleFormat.U16;
                    block.divisor = D.FINE_STEPS;
                    var bytes = new List<byte>(samples.Count * 2);
                    for (var i = 0; i < samples.Count; i++)
                    {
                        var code = Math.Max(0, samples[i] * 16 + (i < fine.Count ? fine[i].Value : 0));
                        bytes.Add((byte)code);
                        bytes.Add((byte)(code >> 8));
                    }
                    block._codes = bytes;
                }
                else
                {
                    block.format = Packs.SampleFormat.U8;
                    block.divisor = 1;
                    block._codes = [.. samples];
                }
                var slots = block.slots_new(1)!;
                slots.Clear();
                slots.Add(new Packs.Slot
                {
                    channel = 0, kind = Packs.SlotKind.Value, nv_per_code = (uint)Math.Round(step), zero_q8 = zero * 256,
                    probe_tenths = (uint)FactorOf(a.scale.probe) * 10,
                });
                var blocks = pack.blocks_new(1)!;
                blocks.Clear();
                blocks.Add(block);
            }
            if (use != Packs.Inputs.Analog)
            {
                var codes = Codes(samples, fine == null ? null : i => fine[i].Value, fine?.Count ?? 0);
                var states = Line(codes, Logic.threshold, zero);
                pack.lines = new Packs.Lines
                {
                    tick_hz = rate, period = 1, start = start, lines = 1, width = 1, samples = (uint)states.Length, _bits = Format.PackLines(states, [0], 1),
                };
            }

            var c = CommonFile.Of(pack);
            c.LogicLines = 1;
            c.Mode = (use == Packs.Inputs.Analog ? "" : use == Packs.Inputs.Logic ? "logic" : "one logic=on") +
                     (fine != null ? (use == Packs.Inputs.Analog ? "avg" : " acq=avg") : "");
            return c;
        }

        /// <summary>The logic line as the firmware makes it: high above the threshold, with a hysteresis.</summary>
        static ushort[] Line(float[] codes, int threshold, int zeroCode)
        {
            var bits = new ushort[codes.Length];
            if (codes.Length == 0)
                return bits;
            var (low, high) = ((int)codes[0], (int)codes[0]);
            foreach (var x in codes)
                (low, high) = (Math.Min(low, (int)x), Math.Max(high, (int)x));
            var swing = high - low;
            var level = threshold != 0 ? threshold : swing >= 8 ? (low + high) / 2 : zeroCode + 12;
            var width = Math.Max(3, swing / 8);
            var up = level + width / 2;
            var down = up - width;
            var state = codes[0] > (up + down) / 2;
            for (var i = 0; i < codes.Length; i++)
            {
                var code = (int)codes[i];
                state = state ? code >= down : code > up;
                bits[i] = state ? (ushort)1 : (ushort)0;
            }
            return bits;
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

    /// <summary>The bytes of a file of the drive: a data file.</summary>
    internal sealed class DriveData : Packs.CaptureData
    {
        MemoryStream? stream;
        public byte[] Bytes => stream?.ToArray() ?? []; // ToArray works after the receiver has closed the stream
        protected override Stream data_(org.unirail.AdHoc.Connection.Receiver scope) => stream = new MemoryStream();
    }
}
