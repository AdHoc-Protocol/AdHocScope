// The FNIRSI 5012H behind a gateway, as scripts and the command line see it. One analog input of 8 bits and 128K samples
// of memory; the logic line d0 is that input through a threshold, made by the instrument ( the line alone, its captures
// are bits ) or here beside the analog samples. The instrument answers every settings pack with the whole group as it
// is now, after its own limits. It sends the part of its memory that was asked for, a byte a sample or the lowest and
// the highest of each block; it has no stream. The captures go into the common format, as the web page writes them
// ( viewer/core/drivers/dso5012h.ts ).

using System.Globalization;
using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using D = org.unirail.AdHocScope.Viewer.DSO5012H_;
using L = org.unirail.AdHocScope.DSO5012HLink;
using On = org.unirail.AdHocScope.DSO5012HLink.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.DSO5012H;

namespace org.unirail.AdHocScope.DSO5012HLink
{
    public partial class Connection
    {
        internal global::AdHocScope.Dso5012h? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class Dso5012h : Gated
    {
        const int Memory = D.MEMORY_SAMPLES;
        const int Pixels = D.PIXELS_PER_DIV;
        // of the firmware and its screen: not in the packs
        const int BaseNs = 8, Margin = 1024, MaxRateLimit = 13, OffsetMax = 250, LevelMax = 100;
        const long LiveFromNs = 100_000_000; // a longer record of Auto and Normal is cut from a ring, four times coarser

        /// <summary>A capture as it came: the Frame and the bytes of its Samples.</summary>
        sealed class Block(D.Frame frame)
        {
            public readonly D.Frame Frame = frame;
            public readonly byte[] Data = new byte[frame.bytes];
            public int Received;
        }

        /// <summary>What is kept on this computer: the window of the captures and the line beside the analog input.</summary>
        sealed class Session
        {
            public int Len;          // samples of a capture; 0: as many as the screen of the instrument shows
            public double Pre = 50;  // per cent of them before the trigger
            public bool Peak;        // the lowest and the highest of each block of samples
            public bool Mixed;       // the line d0 beside the analog input
            public double? Threshold; // of that line, volts at the input; null: the middle of the signal
        }

        readonly object gate = new();                   // what was received, and who waits for it
        readonly Queue<Block> frames = new();
        readonly Dictionary<int, int> heard = [];       // how many packs of each id came
        Block? building;                                // a Frame whose Samples are on the way
        Action<Block>? framed;                          // every whole capture, for the recorder
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        readonly Session session = new();
        double? wantedLevel;                            // of the trigger, volts at the input, as asked
        uint captures;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public D.Info Identity { get; private set; }
        public D.Health Supply { get; private set; }
        public D.Horizontal Horizontal { get; private set; }
        public D.Vertical Vertical { get; private set; }
        public D.Trigger Trigger { get; private set; }
        public D.Panel Panel { get; private set; }
        public D.Calibration? Calibration { get; private set; }
        public D.Subscription Subscription { get; private set; }

        public Dso5012h(string? gateway = null) : base(gateway ?? "") => ReadSession();

        public override string Where
        {
            get
            {
                Connect();
                return $"FNIRSI 5012H, firmware {Identity.major}.{Identity.minor}.{Identity.patch}, through the gateway at {gateway}";
            }
        }

        static readonly string[] TriggerModes = ["auto", "normal", "single"];
        static readonly string[] Edges = ["rise", "fall", "both"];
        static readonly string[] Couplings = ["dc", "ac"];
        static readonly string[] InputUses = ["analog", "mixed", "logic"];

        static readonly Profile Board = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1"], Analog = "one BNC, 8 bit", Lines = ["d0"],
            LinesAre = "ch1 through a threshold, not a separate input",
            VoltsDiv = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6)], Ranges = true,
            Couplings = ["dc", "ac"], Probes = [1, 10], Acquires = ["sample", "peak"], Edges = Edges,
            MaxRate = Constants.MAX_RATE_HZ, MaxLength = Memory,
        };

        public override Profile Profile => Board;

        public override Limits Limits => new()
        {
            Analog = 1, LogicLines = 1, Generator = false, Stream = false,
            MaxRate = Board.MaxRate, MaxRateBoth = Board.MaxRate, MaxRateLogic = Board.MaxRate,
            MaxLength = Memory, MaxLengthBoth = Memory, MaxLengthLogic = Memory,
        };

        // ------------------------------------------------------------------------------------------- the link

        static Dso5012h()
        {
            On.DSO5012H_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.DSO5012H_Health.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Supply = p);
            On.DSO5012H_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.DSO5012H_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Vertical = p);
            On.DSO5012H_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.DSO5012H_Panel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Panel = p);
            On.DSO5012H_Calibration.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Calibration = p);
            On.DSO5012H_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o =>
            {
                o.Subscription = p;
                o.frames.Clear(); // the frames from here on are of this window
                o.building = null;
            });
            On.DSO5012H_Frame.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Begin(p));
            On.DSO5012H_Samples.handlers += (p, header, c, _) =>
            {
                var at = (int)header.first_index(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => o.Fill(p, at));
            };
            RegisterCommands();
        }

        // A Frame announces the data, Samples packs bring it. A Frame that comes before the data of the former one is
        // complete replaces it.
        void Begin(D.Frame f)
        {
            building = null;
            if (f.vertical == null || f.bytes > 2 * Memory)
                return;
            building = new Block(f);
            if (f.bytes == 0)
                Complete();
        }

        void Fill(D.Samples p, int at)
        {
            var data = p._data;
            if (building is not { } block || data == null)
                return;
            if (at != block.Received || at + data.Count > block.Data.Length)
            {
                building = null; // not of this frame
                return;
            }
            CollectionsMarshal.AsSpan(data).CopyTo(block.Data.AsSpan(at));
            block.Received += data.Count;
            if (block.Received == block.Data.Length)
                Complete();
        }

        void Complete()
        {
            var block = building!;
            building = null;
            if (frames.Count == 4)
                frames.Dequeue(); // a reader slower than the instrument gets the newest
            frames.Enqueue(block);
            if (block.Data.Length > 0)
                framed?.Invoke(block);
        }

        void Heard(int id, Action<Dso5012h> keep)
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

        /// <summary>Info, Health, every settings group, the calibration and the Subscription, once.</summary>
        public void Refresh(double milliseconds = 2000)
        {
            Connect();
            int[] ids =
            [
                D.Info.__id_, D.Health.__id_, D.Horizontal.__id_, D.Vertical.__id_, D.Trigger.__id_, D.Panel.__id_,
                D.Calibration.__id_, D.Subscription.__id_,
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
        // Captures queued before the answer were taken with the former settings.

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

        public void Change(D.Panel p)
        {
            Ask(D.Panel.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once.</summary>
        public void Subscribe(D.Subscription p) => Ask(D.Subscription.__id_, c => L.Actor0.Start.send(p, c));

        // ------------------------------------------------------------------------------------------- the line kept here

        static string SessionFile => Path.Combine(Folder, "dso5012.state");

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
                    case "len": session.Len = (int)Math.Clamp(x, 0, Memory); break;
                    case "pre": session.Pre = x; break; // outside 0..100: the window lies beside the trigger
                    case "peak": session.Peak = x != 0; break;
                    case "line": session.Mixed = x != 0; break;
                    case "threshold": session.Threshold = x; break;
                }
            }
        }

        void WriteSession()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(SessionFile, FormattableString.Invariant($"len={session.Len} pre={session.Pre} peak={(session.Peak ? 1 : 0)} line={(session.Mixed ? 1 : 0)}") +
                                           (session.Threshold is { } t ? FormattableString.Invariant($" threshold={t}") : ""));
        }

        // ------------------------------------------------------------------------------------------- time

        static int Bases => Constants.PS_PER_DIV.Length;
        static long TdivNs(int i) => (long)(Constants.PS_PER_DIV[i] / 1000);

        /// <summary>The sample period, ns, the firmware takes for a time base ( its scope.c ).</summary>
        static long PeriodOf(int timeDiv, long position, int rateLimit)
        {
            long window = TdivNs(timeDiv) * Constants.DIVISIONS_X, away = Math.Abs(position), period = (long)BaseNs << rateLimit;
            while (Math.Max(period * Margin + away + window / 2, window) >= period * Memory)
                period *= 2;
            return period;
        }

        /// <summary>A record that would take long to fill is cut from a running ring: four times coarser ( not Single ).</summary>
        static bool Live(long period, Packs.BasicTriggerMode mode) => mode != Packs.BasicTriggerMode.Single && period * Memory > LiveFromNs;

        long PeriodNow()
        {
            var period = PeriodOf((int)Horizontal.time_div, Horizontal.position_ns, Horizontal.rate_limit);
            return Live(period, Trigger.mode) ? period * 4 : period;
        }

        /// <summary>Samples the screen of the instrument shows.</summary>
        int ScreenSamples() => (int)Math.Clamp((long)Math.Ceiling((double)TdivNs((int)Horizontal.time_div) * Constants.DIVISIONS_X / PeriodNow()), 1, Memory);

        (int First, int Count, int Peak) WindowNow()
        {
            var count = session.Len > 0 ? session.Len : ScreenSamples();
            var first = (int)Math.Clamp(-Math.Round(count * session.Pre / 100), -Memory, Memory - 1);
            var peak = session.Peak ? Math.Clamp((int)Math.Ceiling(count / 4096.0), 2, 4096) : 1;
            return (first, count, peak);
        }

        /// <summary>The longest time base that gives the period and whose screen is not longer than the capture.</summary>
        static int TimeDivFor(long period, long count, long position, int rateLimit)
        {
            var best = 0;
            for (var i = 0; i < Bases; i++)
                if (TdivNs(i) * Constants.DIVISIONS_X <= count * period && PeriodOf(i, position, rateLimit) == period)
                    best = i;
            return best;
        }

        /// <summary>The rate limit whose period is not longer than 1 / rate.</summary>
        static int LimitForRate(double rate) => Math.Clamp((int)Math.Floor(Math.Log2(1e9 / BaseNs / rate) + 1e-9), 0, MaxRateLimit);

        static int LimitForSpan(double span, int samples)
        {
            var k = 0;
            while (k <= MaxRateLimit && (double)((long)BaseNs << k) * samples < span * 1e9 * (1 - 1e-9))
                k++;
            return k <= MaxRateLimit ? k : throw new ScopeException($"a capture lasts at most {Units.Si((double)((long)BaseNs << MaxRateLimit) * Memory / 1e9, "s", 3)}",
                "a shorter span=, or a long record: lg");
        }

        /// <summary>
        /// Where the trigger stands in the memory follows from position_ns: the position that lets a window of count
        /// samples, pre per cent before the trigger, lie whole in the memory. 0 where it does as it is.
        /// </summary>
        static long PositionFor(int timeDiv, int rateLimit, int count, double pre)
        {
            long before = (long)Math.Round(count * Math.Clamp(pre, 0, 100) / 100), after = count - before;
            const int half = Memory / 2;
            if (before <= half && after <= half || count > Memory)
                return 0;
            var trigger = Math.Clamp(half, before, Memory - after);
            var period = PeriodOf(timeDiv, 0, rateLimit);
            long memory = Memory * period, window = TdivNs(timeDiv) * Constants.DIVISIONS_X, margin = Margin * period;
            var offset = (trigger - half) * period;
            return (long)Math.Round(-(double)offset * (memory - window / 2 - margin) / (memory / 2 - margin));
        }

        // ------------------------------------------------------------------------------------------- volts

        int Factor => Probe(0) == 10 ? 10 : 1;

        static int Ranges => Constants.UV_PER_DIV.Length;
        /// <summary>Volts of one division at the input.</summary>
        static double PerDivision(int range) => Constants.UV_PER_DIV[range] / 1e6;

        /// <summary>Millivolts a code, times CALIB_UNIT: the calibration of the range.</summary>
        uint UvScale(int range)
        {
            var uv = Calibration?._vs_mult is { } list && range < list.Length ? list[range] : 0;
            return uv != 0 ? uv : (uint)(Constants.UV_PER_DIV[range] / 1000.0 * D.CALIB_UNIT / Pixels);
        }

        static double PixelMv(int range) => Constants.UV_PER_DIV[range] / 1000.0 / Pixels;
        double OffsetMv() => Vertical.offset_px * PixelMv((int)Vertical.volts_div);
        /// <summary>The trigger level as the instrument holds it, volts at the input.</summary>
        double LevelVolts() => (Trigger.level_px - Vertical.offset_px) * PixelMv((int)Vertical.volts_div) / 1000;

        static double VoltsAt(double code, uint uv, double offsetMv) => ((code - D.ADC_ZERO) * uv / D.CALIB_UNIT - offsetMv) / 1000;
        static double CodeAt(double volts, uint uv, double offsetMv) => (volts * 1000 + offsetMv) * D.CALIB_UNIT / uv + D.ADC_ZERO;

        /// <summary>Volts at the probe tip of an ADC code at the present vertical settings.</summary>
        public double VoltsOf(double code) => VoltsAt(code, UvScale((int)Vertical.volts_div), OffsetMv()) * Factor;

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static string Div(int timeDiv) => Units.Si(Constants.PS_PER_DIV[timeDiv] * 1e-12, "s");

        /// <summary>What the input is used for: the instrument makes the line alone, the line beside it is made here.</summary>
        Packs.Inputs Use => Vertical.logic ? Packs.Inputs.Logic : session.Mixed ? Packs.Inputs.Mixed : Packs.Inputs.Analog;

        public override string Info()
        {
            Refresh();
            var i = Identity;
            return $"""
                {Where}{(i.calibration_mode ? "\nthe instrument was switched on in its CALIBRATION mode" : "")}
                battery {Units.Volts(Supply.battery_mv / 1000.0)}{(Supply.charging ? ", charging" : "")}
                {Board}
                rates {Units.Si(1e9 / ((long)BaseNs << MaxRateLimit), "Hz")} .. {Units.Si(Board.MaxRate, "Hz")} in binary steps; the memory is {Memory} samples ( {Units.Si((double)((long)BaseNs << MaxRateLimit) * Memory / 1e9, "s", 3)} at the lowest rate )
                ranges a division at x1: {string.Join(' ', Enumerable.Range(0, Ranges).Select(r => Units.Si(PerDivision(r), "V")))}; time bases {Div(0)} .. {Div(Bases - 1)}/div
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
            var v = Vertical;
            var t = Trigger;
            var use = Use;
            var (_, count, peak) = WindowNow();
            var period = PeriodNow();
            var live = Live(PeriodOf((int)h.time_div, h.position_ns, h.rate_limit), t.mode);
            var per = PerDivision((int)v.volts_div) * Factor;
            var mode = use == Packs.Inputs.Logic ? "logic" : use == Packs.Inputs.Mixed ? "one logic=on" : "one";
            var threshold = use == Packs.Inputs.Logic ? Units.Volts(VoltsOf(v.threshold)) :
                            session.Threshold is { } at ? Units.Volts(at * Factor) : "mid";
            return $"""
                mode={mode} acq={(peak > 1 ? $"peak ( {peak} samples a pair )" : "sample")} rate={Units.Si(1e9 / period, "Hz")} len={count}{(session.Len == 0 ? " ( the screen )" : "")} span={Units.Si((double)count * period / 1e9, "s", 3)} pre={Units.Fixed(session.Pre, 0)}%{(live ? "\n  slow time base: auto and normal record four times coarser from a running ring; trig=single records at the full rate" : "")}
                trig={TriggerModes[(int)t.mode]} src={(use == Packs.Inputs.Logic ? "d0" : "ch1")} edge={Edges[(int)t.edge]} level={Units.Volts(LevelVolts() * Factor)}{(t.running ? "" : " STOPPED")}
                range1={Units.Volts(per * 8)} ( {Units.Si(per, "V")}/div, window {Units.Volts(VoltsOf(0))} .. {Units.Volts(VoltsOf(255))} ) coupling1={(v.coupling == Packs.CouplingDcAc.AC ? "ac" : "dc")} probe1={Factor} position={Units.Fixed(v.offset_px / (double)Pixels, 2)}div
                timebase {Div((int)h.time_div)}/div position={Units.Si(h.position_ns / 1e9, "s", 3)} ratelimit={h.rate_limit}{(use == Packs.Inputs.Analog ? "" : $"\nlogic threshold={threshold}")}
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
            Connect();

            // the input first: the level and the threshold are counted in its pixels and codes
            var input = new D.Vertical();
            var change = false;
            if (s.Range1 is { } full)
            {
                // the smallest scale whose eight divisions hold it
                var range = 0;
                while (range < Ranges - 1 && PerDivision(range) * Factor * 8 < full * 0.999)
                    range++;
                (input.volts_div, change) = ((D.VoltsDiv)range, true);
            }
            if (coupling is { } c)
                (input.coupling, change) = ((Packs.CouplingDcAc)c, true); // DC = 0, AC = 1
            if (change)
                ChangeInput(input);

            ApplyTime(s);

            // the trigger after the time base: a single shot armed before it could be taken with the old one
            var t = new D.Trigger();
            change = false;
            if (trigger is { } m)
            {
                (t.mode, t.running, change) = ((Packs.BasicTriggerMode)m, true, true);
            }
            if (edge is { } e)
                (t.edge, change) = ((Packs.EdgeBoth)e, true);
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
                    SetThreshold(level / Factor);
                else
                    SendLevel(level / Factor);
            }
            // s.Hysteresis: the firmware takes it by itself, there is nothing to set
        }

        /// <summary>rate=, span=, len=, pre=, acq= as a time base, a rate limit, a position and the window of the captures.</summary>
        void ApplyTime(Setup s)
        {
            bool? peak = s.Acquire == null ? null : s.Acquire.Equals("peak", StringComparison.OrdinalIgnoreCase);
            if (s is { Rate: null, Span: null, Length: null, Pretrigger: null } && peak == null)
                return;
            if (s.Length is < 1 or > Memory)
                throw new ScopeException($"len={s.Length}: the memory holds {Memory} samples", $"len=1..{Memory}");
            var len = s.Length;
            int? limit = s.Rate is { } r ? LimitForRate(Math.Max(1, r)) : null;
            if (s.Span is { } span)
            {
                if (span <= 0)
                    throw new ScopeException("bad value span", "span is a time, e.g. 10ms");
                limit ??= LimitForSpan(span, len ?? 32768);
                len ??= (int)Math.Clamp((long)Math.Ceiling(span * 1e9 / ((long)BaseNs << limit.Value) - 1e-6), 1, Memory);
            }
            else if (limit != null)
                len ??= session.Len > 0 ? session.Len : 16384;
            if (len is { } n)
                session.Len = n;
            if (s.Pretrigger is { } pre)
                session.Pre = Math.Clamp(pre, 0, 100);
            if (peak is { } p)
                session.Peak = p;
            WriteSession();

            var timeDiv = (int)Horizontal.time_div;
            var k = limit ?? Horizontal.rate_limit;
            if (limit != null)
                timeDiv = TimeDivFor((long)BaseNs << k, session.Len, 0, k);
            var position = limit != null || s.Pretrigger != null || len != null ?
                Math.Clamp(PositionFor(timeDiv, k, session.Len > 0 ? session.Len : ScreenSamples(), session.Pre), -2_000_000_000, 2_000_000_000) : Horizontal.position_ns;
            var h = new D.Horizontal();
            var change = false;
            if (timeDiv != (int)Horizontal.time_div)
                (h.time_div, change) = ((D.TimeDiv)timeDiv, true);
            if (k != Horizontal.rate_limit)
                (h.rate_limit, change) = ((byte)k, true);
            if (position != Horizontal.position_ns)
                (h.position_ns, change) = ((int)position, true);
            if (change)
                Change(h);
        }

        /// <summary>Changes the input; the trigger level and the threshold of the line stay the same voltages.</summary>
        void ChangeInput(D.Vertical p)
        {
            var level = wantedLevel ?? LevelVolts();
            double? threshold = Vertical.logic ? VoltsAt(Vertical.threshold, UvScale((int)Vertical.volts_div), OffsetMv()) : null;
            Change(p);
            var pixel = (sbyte)Math.Clamp(Math.Round(level * 1000 / PixelMv((int)Vertical.volts_div) + Vertical.offset_px), -LevelMax, LevelMax);
            if (pixel != Trigger.level_px)
                Change(new D.Trigger { level_px = pixel });
            if (threshold is { } volts)
                Change(new D.Vertical { threshold = (byte)Math.Clamp(Math.Round(CodeAt(volts, UvScale((int)Vertical.volts_div), OffsetMv())), 0, 255) });
        }

        /// <summary>The trigger level, volts at the input.</summary>
        void SendLevel(double volts)
        {
            var range = (int)Vertical.volts_div;
            var pixel = Math.Round(volts * 1000 / PixelMv(range) + Vertical.offset_px);
            if (pixel is < -LevelMax or > LevelMax)
                throw new ScopeException($"level={Units.Volts(volts * Factor)} is outside the trigger, {Units.Volts((-LevelMax - Vertical.offset_px) * PixelMv(range) / 1000 * Factor)} .. " +
                                         $"{Units.Volts((LevelMax - Vertical.offset_px) * PixelMv(range) / 1000 * Factor)} on this range",
                    "a level inside it, a wider range1=, or move the trace: vt pos=");
            Change(new D.Trigger { level_px = (sbyte)pixel });
            wantedLevel = volts;
        }

        /// <summary>The threshold of the line d0, volts at the input; the instrument triggers there.</summary>
        void SetThreshold(double volts)
        {
            SendLevel(volts);
            session.Threshold = volts;
            WriteSession();
            if (Vertical.logic)
                Change(new D.Vertical { threshold = (byte)Math.Clamp(Math.Round(CodeAt(volts, UvScale((int)Vertical.volts_div), OffsetMv())), 0, 255) });
        }

        /// <summary>Analog, analog with the line beside it, or the line alone. middle: the threshold is taken from the signal.</summary>
        void SetUse(Packs.Inputs use, bool middle)
        {
            var volts = use == Packs.Inputs.Logic && middle ? Middle() : null;
            session.Mixed = use == Packs.Inputs.Mixed;
            if (volts != null)
                session.Threshold = volts;
            WriteSession();
            var v = new D.Vertical { logic = use == Packs.Inputs.Logic };
            if (use == Packs.Inputs.Logic)
                v.threshold = session.Threshold is { } at
                    ? (byte)Math.Clamp(Math.Round(CodeAt(at, UvScale((int)Vertical.volts_div), OffsetMv())), 0, 255)
                    : (byte)D.ADC_ZERO;
            if (Vertical.logic || v.logic)
                Change(v);
        }

        /// <summary>The middle of the input now, volts at the input; null: no swing to take one from.</summary>
        double? Middle()
        {
            if (Vertical.logic)
                Change(new D.Vertical { logic = false });
            var c = Force();
            if (c.Channels.Count == 0)
                return null;
            var (low, high) = Measure.Range(c.Ch1);
            return high - low > 0.1 * Factor ? (low + high) / 2.0 / Factor : null;
        }

        protected override void Widest(int channel) => ChangeInput(new D.Vertical { volts_div = (D.VoltsDiv)(Ranges - 1), offset_px = 0 });

        // the narrowest range that holds the signal on six divisions and on the ADC, the trace moved to the middle
        protected override void FitRange(string source, double min, double max)
        {
            if (source != "ch1")
                return;
            min /= Factor;
            max /= Factor;
            double swing = (max - min) * 1000, middle = (max + min) / 2 * 1000;
            var i = 0;
            while (i < Ranges - 1 && (swing > Math.Min(6 * PerDivision(i) * 1000, 0.8 * 255 * UvScale(i) / D.CALIB_UNIT) || Math.Abs(middle) / PixelMv(i) > OffsetMax))
                i++;
            var offset = Math.Abs(middle) < swing * 0.1 ? 0 : (short)Math.Clamp(Math.Round(-middle / PixelMv(i)), -OffsetMax, OffsetMax);
            ChangeInput(new D.Vertical { volts_div = (D.VoltsDiv)i, offset_px = (short)offset });
        }

        // ------------------------------------------------------------------------------------------- captures

        D.Subscription Window()
        {
            var (first, count, peak) = WindowNow();
            return new D.Subscription { frames = true, first = first, count = (uint)count, peak = (ushort)peak };
        }

        /// <summary>
        /// The instrument sends captures of the window wanted here. Once on they stay on: other viewers may watch them.
        /// A stopped instrument sends the capture it holds when it is subscribed, not again by itself.
        /// </summary>
        void Frames()
        {
            Connect();
            var (first, count, peak) = WindowNow();
            var s = Subscription;
            if (s.frames && s.first == first && s.count == count && s.peak == peak && Trigger.running)
                return;
            Forget();
            Subscribe(Window());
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

        /// <summary>The next capture that holds samples: a window outside the memory comes empty.</summary>
        Block? Next(double milliseconds)
        {
            bool Full()
            {
                while (frames.TryPeek(out var b))
                    if (b.Data.Length > 0)
                        return true;
                    else
                        frames.Dequeue();
                return false;
            }
            lock (gate)
                return Wait(Full, milliseconds) ? frames.Dequeue() : null;
        }

        /// <summary>How long a capture of the window may take to come, ms: its fill and its way over the link.</summary>
        double Allow()
        {
            var count = WindowNow().Count;
            return count * (double)PeriodNow() / 1e6 * 2 + count / 500.0 + 500;
        }

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            // a single shot that is done holds the instrument stopped: a new capture needs it armed again
            if (Trigger.mode == Packs.BasicTriggerMode.Single && !Trigger.running)
                Change(new D.Trigger { running = true });
            Frames();
            return Next(waitSeconds * 1000 + Allow()) is { } b ? ToCapture(b) : null;
        }

        /// <summary>A capture whatever the trigger says: the instrument has no such command, Auto mode does it.</summary>
        protected override Capture Force()
        {
            Connect();
            var mode = Trigger.mode;
            var swap = Trigger.running && mode != Packs.BasicTriggerMode.Auto;
            if (swap)
                Change(new D.Trigger { mode = Packs.BasicTriggerMode.Auto });
            try
            {
                Frames();
                return Next(2000 + Allow()) is { } b ? ToCapture(b) :
                    throw new ScopeException("no capture from the instrument", Trigger.running ? "check the settings: s" : "it is stopped with nothing in the memory: r");
            }
            finally
            {
                if (swap && broken == null)
                    Change(new D.Trigger { mode = mode });
            }
        }

        /// <summary>The states of the line read from the codes: high above the threshold, with the hysteresis of the instrument.</summary>
        static ushort[] Line(ReadOnlySpan<byte> codes, int level)
        {
            var bits = new ushort[codes.Length];
            if (codes.Length == 0)
                return bits;
            int up = level + D.LOGIC_HYSTERESIS, down = level - D.LOGIC_HYSTERESIS;
            var state = codes[0] > level;
            for (var i = 0; i < codes.Length; i++)
            {
                state = state ? codes[i] >= down : codes[i] > up;
                bits[i] = state ? (ushort)1 : (ushort)0;
            }
            return bits;
        }

        /// <summary>A capture of the instrument as the pack of the common format.</summary>
        Packs.Capture Pack(Block b)
        {
            var f = b.Frame;
            var v = f.vertical!;
            var each = Math.Max(1, (int)f.peak);
            var per = each > 1 ? 2 : 1;                             // of peak: the lowest and the highest of each block
            var period = (uint)(each * f.sample_period_ns);         // of an instant, ticks of a ns
            var start = (long)f.first * f.sample_period_ns;
            var bits = f.logic_samples_hasValue;
            var pack = new Packs.Capture { triggered = f.triggered, record = ++captures };
            var uv = v.uv_scale;
            ushort[]? states = null;

            if (bits)
            {
                var n = (int)Math.Min(f.logic_samples, (uint)b.Data.Length * 8);
                states = new ushort[n / per];
                for (var i = 0; i < states.Length; i++)
                {
                    var at = i * per + per - 1;                     // of a pair: what the line reached
                    states[i] = (ushort)(b.Data[at >> 3] >> (at & 7) & 1);
                }
            }
            else
            {
                var block = new Packs.Block
                {
                    tick_hz = 1_000_000_000, period = period, start = start, format = Packs.SampleFormat.U8, divisor = 1,
                    _codes = [.. b.Data],
                };
                var nv = (uint)Math.Round(uv * 1e6 / D.CALIB_UNIT);
                var zero = (int)Math.Round((D.ADC_ZERO - 0.5 + v.offset_mv * (double)D.CALIB_UNIT / uv) * 256); // the code of 0 V
                Packs.Slot Slot(Packs.SlotKind kind) => new() { channel = 0, kind = kind, nv_per_code = nv, zero_q8 = zero, probe_tenths = (uint)Factor * 10 };
                var slots = block.slots_new(per)!;
                slots.Clear();
                if (per == 1)
                    slots.Add(Slot(Packs.SlotKind.Value));
                else
                {
                    slots.Add(Slot(Packs.SlotKind.Min));
                    slots.Add(Slot(Packs.SlotKind.Max));
                }
                var blocks = pack.blocks_new(1)!;
                blocks.Clear();
                blocks.Add(block);

                if (session.Mixed && b.Data.Length > 0)
                {
                    int low = 255, high = 0;
                    foreach (var x in b.Data)
                        (low, high) = (Math.Min(low, x), Math.Max(high, x));
                    var level = session.Threshold is { } t ? (int)Math.Clamp(Math.Round(CodeAt(t, uv, v.offset_mv)), 0, 255) :
                                high - low >= 6 ? (low + high) / 2 : D.ADC_ZERO + 12;
                    var all = Line(b.Data, level);
                    states = new ushort[all.Length / per];
                    for (var i = 0; i < states.Length; i++)
                        states[i] = all[i * per + per - 1];
                }
            }
            if (states != null)
                pack.lines = new Packs.Lines
                {
                    tick_hz = 1_000_000_000, period = period, start = start, lines = 1, width = 1, samples = (uint)states.Length,
                    _bits = Format.PackLines(states, [0], 1),
                };
            return pack;
        }

        Capture ToCapture(Block b)
        {
            var c = CommonFile.Of(Pack(b));
            c.LogicLines = 1;
            c.Mode = (b.Frame.logic_samples_hasValue ? "logic" : session.Mixed ? "one logic=on" : "one") + (b.Frame.peak > 1 ? " acq=peak" : "");
            return c;
        }

        // ------------------------------------------------------------------------------------------- record

        // The instrument has no stream. Its memory is the record: 131072 samples, up to 8.6 s at the lowest rate,
        // without a gap.
        public override Capture Record(double seconds, double? rate = null)
        {
            Connect();
            if (seconds <= 0)
                throw new ScopeException("rc: give the seconds", "rc 2");
            var k = rate is { } r ? LimitForRate(Math.Max(1, r)) : LimitForSpan(seconds, Memory);
            var period = (long)BaseNs << k;
            var count = (long)Math.Ceiling(seconds * 1e9 / period - 1e-6);
            if (count > Memory)
                throw new ScopeException($"at {Units.Si(1e9 / period, "Hz")} the memory holds {Units.Si((double)period * Memory / 1e9, "s", 3)}", "a lower rate=, or lg for hours");
            var was = (session.Len, session.Pre, session.Peak, Horizontal, Trigger);
            try
            {
                (session.Len, session.Pre, session.Peak) = ((int)count, 50, false);
                var timeDiv = TimeDivFor(period, count, 0, k);
                var coarser = period * Memory > LiveFromNs; // Auto would not record at this rate, Single does
                Change(new D.Horizontal { time_div = (D.TimeDiv)timeDiv, rate_limit = (byte)k, position_ns = 0 });
                Change(new D.Trigger { mode = coarser ? Packs.BasicTriggerMode.Single : Packs.BasicTriggerMode.Auto, running = true });
                var c = Take(seconds + 3);
                if (c == null && coarser)
                {
                    Change(new D.Trigger { mode = Packs.BasicTriggerMode.Auto, running = true });
                    c = Take(seconds * 2 + 3);
                }
                if (c == null)
                    throw new ScopeException("no record from the instrument", "check the settings: s");
                if (count > c.Count)
                    c.Lost = count - c.Count;
                return Keep(c);
            }
            finally
            {
                (session.Len, session.Pre, session.Peak) = (was.Len, was.Pre, was.Peak);
                if (broken == null)
                {
                    Change(new D.Horizontal { time_div = was.Horizontal.time_div, rate_limit = was.Horizontal.rate_limit, position_ns = was.Horizontal.position_ns });
                    Change(new D.Trigger { mode = was.Trigger.mode, running = was.Trigger.running });
                }
            }
        }

        public override void Feed(Action<object, ulong> take, Action<string> ended)
        {
            Connect();
            lock (gate)
                framed = block => take(Pack(block), 0);
            if (!Subscription.frames)
                Subscribe(Window());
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
