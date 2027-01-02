// The STM32F103 "Blue Pill" oscilloscope behind a gateway, as scripts and the command line see it. Two analog inputs of
// 12 bits on PA1 and PA3 ( 0 .. 3.3 V, or ranges and offsets with a front end ), eight logic inputs PB8 .. PB15, a square
// wave on PA8. The instrument answers every settings pack with the whole group as it is now, after its own limits. The
// captures and the stream go into the common format, as the web page writes them ( viewer/core/drivers/f103.ts ). Rates
// above the normal clock of the chip ( turbo ) are for the web page: the commands here ask for normal ones.

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.STM32F103_;
using L = org.unirail.AdHocScope.STM32F103Link;
using On = org.unirail.AdHocScope.STM32F103Link.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.STM32F103;

namespace org.unirail.AdHocScope.STM32F103Link
{
    public partial class Connection
    {
        internal global::AdHocScope.Stm32F103? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class Stm32F103 : Gated
    {
        // of the firmware: Info tells the longest capture of one input only
        const int MostBoth = 2900, MostLogic = 12000, MostMixedOne = 3900, MostMixedBoth = 2300;
        const uint TopMixed = 1_714_285;
        const string Again = "look whether the gateway runs and has the instrument, then repeat";

        readonly object gate = new();                   // what was received, and who waits for it
        readonly Queue<(F.Frame Frame, uint Sequence)> frames = new();
        readonly Dictionary<int, int> heard = [];       // how many packs of each id came
        Link? link;
        L.Connection? connection;
        volatile string? broken;
        int series;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        public F.Info? Identity { get; private set; }
        public F.Calibration? Calibration { get; private set; }
        public F.Horizontal Horizontal { get; private set; } = new();
        public F.Trigger Trigger { get; private set; } = new();
        public F.Generator Generator { get; private set; } = new();
        public F.Subscription Subscription { get; private set; } = new();
        readonly F.Vertical[] vertical = [new(), new()];
        /// <summary>Range and offset of an input, 0 is CH1.</summary>
        public F.Vertical Vertical(int channel) => vertical[channel];
        /// <summary>The frequency the generator really makes, Hz.</summary>
        public double MadeHz { get; private set; }

        public Stm32F103(string? gateway = null) : base(gateway ?? "") { }

        public override string Where
        {
            get
            {
                Connect();
                return $"Blue Pill oscilloscope ( STM32F103 ), firmware {Firmware}, through the gateway at {gateway}";
            }
        }

        static readonly string[] Modes = ["one", "both", "logic", "ch2"];
        static readonly string[] Acquires = ["sample", "avg", "peak"];
        static readonly string[] TriggerModes = ["auto", "normal", "single"];

        static readonly Profile Fitted = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1", "ch2"], Analog = "PA1 and PA3, 12 bit, through the front end: ranges and offsets",
            Lines = [.. Enumerable.Range(0, 8).Select(i => "d" + i)], LinesAre = "PB8 .. PB15, 3.3V logic",
            Ranges = true, Acquires = ["sample", "avg", "peak"], Hysteresis = true,
            Generators = [new GeneratorProfile("PA8", ["square"], 1, 36_000_000)],
            MaxRate = Constants.MAX_RATE_HZ, MaxStream = Stream16, MaxLength = (int)Constants.RECORD_LENGTHS[0],
        };

        static readonly Profile Bare = Fitted with { Ranges = false, Analog = "PA1 and PA3, 12 bit, 0 .. 3.3V: no front end, one range" };

        // the front end tells what the inputs can: without one the range is fixed, and nothing offers another
        public override Profile Profile
        {
            get
            {
                if (Calibration == null)
                    try
                    {
                        Connect();
                    }
                    catch (ScopeException)
                    {
                        // no instrument answers: what a board can at the most
                    }
                return Calibration is { front_end: false } ? Bare : Fitted;
            }
        }

        public override Limits Limits
        {
            get
            {
                Connect();
                return new Limits
                {
                    Analog = 2, LogicLines = 8, Generator = true, Stream = true,
                    MaxRate = Top(F.Mode.One, false), MaxRateBoth = Top(F.Mode.Both, false), MaxRateLogic = Top(F.Mode.Logic, false),
                    MaxLength = Most(F.Mode.One, false), MaxLengthBoth = MostBoth, MaxLengthLogic = MostLogic,
                };
            }
        }

        /// <summary>The highest rate of a mode at the normal clock of the chip.</summary>
        uint Top(F.Mode mode, bool logic)
        {
            var i = Identity!;
            if (logic)
                return i.max_rate_mixed_hz_hasValue && i.max_rate_mixed_hz != 0 ? i.max_rate_mixed_hz : TopMixed;
            return mode switch
            {
                F.Mode.Both => i.max_rate_both_hz,
                F.Mode.Logic => i.max_rate_logic_hz,
                _ => i.max_rate_one_hz,
            };
        }

        int Most(F.Mode mode, bool logic) => logic ? (mode == F.Mode.Both ? MostMixedBoth : MostMixedOne) :
            mode == F.Mode.Both ? MostBoth : mode == F.Mode.Logic ? MostLogic :
            Identity!.max_length != 0 ? Identity.max_length : (int)Constants.RECORD_LENGTHS[0];

        /// <summary>The mode takes the logic inputs beside the analog ones.</summary>
        bool Along => Horizontal.with_logic && Horizontal.mode != F.Mode.Logic;

        bool Front => Calibration is { front_end: true };

        // ------------------------------------------------------------------------------------------- the link

        static Stm32F103()
        {
            On.STM32F103_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.STM32F103_Calibration.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Calibration = p);
            On.STM32F103_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.STM32F103_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.vertical[(int)p.channel] = p);
            On.STM32F103_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.STM32F103_Subscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.STM32F103_Generator.handlers += (p, actual, c, _) =>
            {
                var mhz = actual.actual_mhz(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o => (o.Generator, o.MadeHz) = (p, mhz / 1000.0));
            };
            On.STM32F103_Frame.handlers += (p, header, c, _) =>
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

        void Heard(int id, Action<Stm32F103> keep)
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
            left = false;
            Refresh(3000);
            // a change the instrument makes by itself ( a single shot stops it ) is told as well
            if (!Subscription.settings)
                Subscribe(new() { settings = true });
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
                F.Info.__id_, F.Calibration.__id_, F.Horizontal.__id_, F.Trigger.__id_, F.Generator.__id_, F.Subscription.__id_,
            ];
            var before = ids.Select(Count).ToArray();
            var verticals = Count(F.Vertical.__id_) + 2;
            Send(c => L.Actor0.Start.send_GetState(c));
            if (!Wait(() => heard.GetValueOrDefault(F.Vertical.__id_) >= verticals && ids.Select((id, i) => heard.GetValueOrDefault(id) > before[i]).All(x => x), milliseconds))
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
            {
                frames.Clear();
                grown = 0;
            }
        }

        public void Change(F.Horizontal p)
        {
            Ask(F.Horizontal.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        /// <summary>Range and offset of the input of p.channel. The trigger level of that input stays in volts.</summary>
        public void Change(F.Vertical p)
        {
            Connect();
            var channel = (int)p.channel;
            var holds = Watched == channel && Trigger.source != F.TriggerSource.Logic;
            var (level, hysteresis) = holds ? (LevelVolts(), Trigger.hysteresis * PerCode(channel)) : (0, 0);
            Ask(F.Vertical.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
            if (holds)
            {
                var (zero, per) = Scale(channel);
                Change(new F.Trigger
                {
                    level = (ushort)Math.Clamp(Math.Round((level / Probe(channel) - zero) / per), 0, 4095),
                    hysteresis = (ushort)Math.Clamp(Math.Round(hysteresis / PerCode(channel)), 0, 4095),
                });
            }
        }

        public void Change(F.Trigger p)
        {
            Ask(F.Trigger.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        public void Change(F.Generator p)
        {
            Ask(F.Generator.__id_, c => L.Actor0.Start.send(p, 0, c)); // the header ( what the hardware makes ) is the instrument's to tell
            Thread.Sleep(5); // the output settles
        }

        public void Subscribe(F.Subscription p)
        {
            Ask(F.Subscription.__id_, c => L.Actor0.Start.send(p, c));
            Forget();
        }

        // ------------------------------------------------------------------------------------------- volts

        /// <summary>Volts at the input of code 0 and the volts of one code ( the 12-bit scale ) at a range and an offset.</summary>
        (double Zero, double Per) Scale(int channel, int range, int offset)
        {
            var measured = Calibration?._uv_per_code?[channel * F.MAX_RANGES + range] ?? 0;
            var span = Identity?._range_mv is { } list && range < list.Count ? list[range] : 3300;
            var per = (measured != 0 ? measured : span * 1000.0 / 4095) / 1e6;
            return (Front ? -offset * per : 0, per);
        }

        (double Zero, double Per) Scale(int channel) => Scale(channel, vertical[channel].input_range, vertical[channel].offset);

        /// <summary>Volts of one code at the probe tip.</summary>
        double PerCode(int channel) => Scale(channel).Per * Probe(channel);

        /// <summary>The analog input the trigger level is of.</summary>
        int Watched => Trigger.source == F.TriggerSource.CH2 ? 1 : 0;

        double LevelVolts()
        {
            var channel = Watched;
            var (zero, per) = Scale(channel);
            return (zero + Trigger.level * per) * Probe(channel);
        }

        /// <summary>The narrowest range that holds these volts at the input around the offset there is, else the widest.</summary>
        int RangeFor(int channel, double min, double max)
        {
            var best = 0; // the ranges go from wide to narrow
            var count = Identity?._range_mv?.Count ?? 1;
            for (var range = 1; range < count; range++)
            {
                var (zero, per) = Scale(channel, range, vertical[channel].offset);
                if (zero <= min && zero + 4095 * per >= max)
                    best = range;
            }
            return best;
        }

        void SetRange(int channel, int range)
        {
            if (vertical[channel].input_range != range)
                Change(new F.Vertical { channel = (Packs.TwoChannels)channel, input_range = (byte)range });
        }

        /// <summary>Front end: the volts at the input ( before the probe ) that stand in the middle of the range.</summary>
        public void Center(int channel, double volts)
        {
            Connect();
            if (!Front)
                throw new ScopeException("no front end: the inputs take 0 .. 3.3V, nothing is moved", "see in");
            var per = Scale(channel).Per * Probe(channel);
            var offset = (ushort)Math.Clamp(Math.Round(2048 - volts / per), 0, 4095);
            Change(new F.Vertical { channel = (Packs.TwoChannels)channel, offset = offset });
        }

        protected override void Widest(int channel)
        {
            if (Front)
                SetRange(channel, 0);
        }

        protected override void FitRange(string source, double min, double max)
        {
            var channel = source == "ch2" ? 1 : 0;
            var margin = (max - min) / 10;
            if (Front)
                SetRange(channel, RangeFor(channel, (min - margin) / Probe(channel), (max + margin) / Probe(channel)));
        }

        // ------------------------------------------------------------------------------------------- words about the board

        string SourceName => Trigger.source == F.TriggerSource.Logic ? "d" + Trigger.logic_bit : "ch" + ((int)Trigger.source + 1);

        public override string Info()
        {
            Connect();
            var i = Identity!;
            var ranges = i._range_mv is { } list ? string.Join(' ', list.Select(mv => Units.Volts(mv / 1000.0))) : "3.30V";
            return $"""
                Blue Pill oscilloscope ( STM32F103 ), firmware {Firmware}, chip {Convert.ToHexString(MemoryMarshal.AsBytes<uint>(i._uid ?? []))}
                analog ch1 PA1, ch2 PA3, {(Front ? $"front end fitted: ranges {ranges}" : "no front end: 0 .. 3.3V direct")}
                logic d0..d7 = PB8..PB15; generator: square wave of 0 .. 3.3V on PA8
                rate: one {Units.Si(Top(F.Mode.One, false), "Hz")}, both {Units.Si(Top(F.Mode.Both, false), "Hz")}, logic {Units.Si(Top(F.Mode.Logic, false), "Hz")}, analog+logic {Units.Si(Top(F.Mode.One, true), "Hz")}
                capture: one {Most(F.Mode.One, false)} samples, both {MostBoth}, logic {MostLogic}, with the logic along {MostMixedOne} / {MostMixedBoth}
                stream without loss to about {Stream16 / 1000}kHz ( 8 bit {Stream8 / 1000}kHz ), logic alone {StreamLogic / 1_000_000}MHz
                """;
        }

        public override string State()
        {
            Connect();
            var h = Horizontal;
            var t = Trigger;
            var probe = Probe(0) == 1 && Probe(1) == 1 ? "" : $"\nprobes ch1 x{Probe(0)}, ch2 x{Probe(1)}";
            var trigger = $"trig={TriggerModes[(int)t.mode]} src={SourceName} edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}";
            if (t.source != F.TriggerSource.Logic)
                trigger += $" level={Units.Volts(LevelVolts())} hyst={Units.Volts(t.hysteresis * PerCode(Watched))}";
            var inputs = !Front ? "" : "\n" + string.Join("; ", Enumerable.Range(0, 2).Select(c =>
            {
                var (zero, per) = Scale(c);
                return $"ch{c + 1} {Units.Volts(zero * Probe(c))}..{Units.Volts((zero + 4095 * per) * Probe(c))}";
            }));
            var streams = Streaming ? $"\nSTREAM running at {Units.Si(Subscription.stream_hz, "Hz")}: no captures until it ends ( rc takes it, sm off ends it )" : "";
            return $"""
                mode={Modes[(int)h.mode]}{(Along ? " logic=on" : "")} acq={Acquires[(int)h.acquire]} rate={Units.Si(h.rate_hz, "Hz")} len={h.length} span={Units.Si((double)h.length / Math.Max(1, h.rate_hz), "s", 3)} pre={Units.Fixed(h.pretrigger_permille / 10.0, 1)}%
                {trigger}{(t.running ? "" : " STOPPED")}
                {(Generator.on ? $"gen PA8 {Units.Si(MadeHz, "Hz", 7)} duty={Units.Fixed(Generator.duty_permille / 10.0, 1)}%" : "gen PA8 off")}{inputs}{probe}{streams}
                """;
        }

        // ------------------------------------------------------------------------------------------- settings

        // restarted on purpose ( rs, fw ): Snapshot does not join the board again by itself while it starts anew
        bool left;

        public override IReadOnlyList<string>? Snapshot()
        {
            if (left && !Open)
                return null;
            Refresh();
            return SettingLines();
        }

        /// <summary>The settings as the instrument told them last, as command lines that set them again: a line comes
        /// after those it depends on ( the mode before the source, the range before the level and the center ).</summary>
        IReadOnlyList<string> SettingLines()
        {
            static string V(double volts) => Units.Fixed(volts, 5) + "V";
            var h = Horizontal;
            var t = Trigger;
            var lines = new List<string> { $"set probe1={Probe(0)}", $"set probe2={Probe(1)}", $"set mode={Modes[(int)h.mode]}" };
            if (h.mode != F.Mode.Logic) // logic= of the logic inputs alone would bring CH1 beside them
                lines.Add($"set logic={(h.with_logic ? "on" : "off")}");
            if (!Along || h.acquire == Packs.BasicAcquire.Sample)
                lines.Add($"set acq={Acquires[(int)h.acquire]}");
            lines.Add($"set rate={h.rate_hz}");
            lines.Add($"set len={h.length}");
            lines.Add($"set pre={Units.Fixed(h.pretrigger_permille / 10.0, 1)}%");
            lines.Add($"set trig={TriggerModes[(int)t.mode]}");
            // a source that would change the mode when it is set again is left out
            var fits = t.source switch
            {
                F.TriggerSource.Logic => h.mode == F.Mode.Logic || h.with_logic,
                F.TriggerSource.CH2 => h.mode is F.Mode.Both or F.Mode.CH2,
                _ => h.mode is F.Mode.One or F.Mode.Both,
            };
            if (fits)
                lines.Add($"set src={SourceName}");
            lines.Add($"set edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")}");
            if (Front)
                for (var c = 0; c < 2; c++)
                {
                    var v = vertical[c];
                    if (Identity?._range_mv is { } list && v.input_range < list.Count)
                        lines.Add($"set range{c + 1}={V(list[v.input_range] / 1000.0 * Probe(c))}");
                    lines.Add($"center ch{c + 1} {V((2048 - v.offset) * Scale(c).Per * Probe(c))}");
                }
            if (t.source != F.TriggerSource.Logic)
            {
                lines.Add($"set level={V(LevelVolts())}");
                lines.Add($"set hyst={V(t.hysteresis * PerCode(Watched))}");
            }
            lines.Add(Generator.on ? $"set gen={Generator.frequency_hz}" : "set gen=off");
            lines.Add($"set duty={Units.Fixed(Generator.duty_permille / 10.0, 1)}%");
            lines.Add(Streaming ? $"stream {Subscription.stream_hz}" : "stream off");
            if (t.mode != Packs.BasicTriggerMode.Single) // a single shot stops by itself: armed or done is no setting
                lines.Add(t.running ? "run" : "stop");
            return lines;
        }

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        protected override void Apply(Setup s)
        {
            Connect();
            var now = Horizontal;
            var source = s.Source?.ToLowerInvariant();
            if (source != null && !(source is "ch1" or "ch2" || source is ['d', >= '0' and <= '7']))
                throw new ScopeException($"bad value src={source}", "src is ch1|ch2|d0..d7");
            // a line as the source means the logic inputs alone, unless they are along; logic=on of the logic inputs alone: CH1 beside them
            var mode = s.Mode != null ? (F.Mode)OneOf(s.Mode.ToLowerInvariant(), Modes, "mode")
                : source?[0] == 'd' ? (s.Logic ?? Along) ? (now.mode == F.Mode.Logic ? F.Mode.One : now.mode) : F.Mode.Logic
                : source == "ch2" ? (now.mode == F.Mode.Both ? F.Mode.Both : F.Mode.CH2)
                : now.mode == F.Mode.Logic && (source == "ch1" || s.Logic == true) || source == "ch1" && now.mode == F.Mode.CH2 ? F.Mode.One : now.mode;
            var logic = mode != F.Mode.Logic && (s.Logic ?? (Along || source?[0] == 'd'));
            if (mode != F.Mode.Logic && source?[0] == 'd' && !logic)
                throw new ScopeException($"src={source} is a line of the logic inputs", "add logic=on, or mode=logic");

            var h = new F.Horizontal();
            var changed = false;
            if (mode != now.mode) { h.mode = mode; changed = true; }
            if (mode != F.Mode.Logic && logic != now.with_logic) { h.with_logic = logic; changed = true; }
            var acquire = s.Acquire != null ? (Packs.BasicAcquire)OneOf(s.Acquire.ToLowerInvariant(), Acquires, "acq") : now.acquire;
            if (s.Acquire != null) { h.acquire = acquire; changed = true; }
            if (logic && s.Acquire != null && acquire != Packs.BasicAcquire.Sample)
                throw new ScopeException($"acq={s.Acquire} is not done with the logic inputs along", "acq=sample, or logic=off");
            double max = Top(mode, logic);
            var most = Most(mode, logic);
            var rate = s.Rate is { } r ? Math.Clamp(r, 1, max) : (double?)null;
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
                    rate = Math.Max(1, n / span);
                    if (rate > max) { rate = max; n = (int)Math.Round(span * max); }
                    length = n;
                }
            }
            if (rate != null) { h.rate_hz = (uint)Math.Round(rate.Value); changed = true; }
            else if ((h.mode_hasValue || h.with_logic_hasValue) && now.rate_hz > max) { h.rate_hz = (uint)max; changed = true; }
            if (length is { } wanted) { h.length = (ushort)Math.Clamp(wanted, 64, most); changed = true; }
            else if ((h.mode_hasValue || h.with_logic_hasValue) && now.length > most) { h.length = (ushort)most; changed = true; }
            if (s.Pretrigger is { } pre) { h.pretrigger_permille = (ushort)Math.Round(Math.Clamp(pre, 0, 100) * 10); changed = true; }
            if (changed)
                Change(h);

            foreach (var (channel, full) in new[] { (0, s.Range1), (1, s.Range2) })
            {
                if (full is not { } volts)
                    continue;
                var list = Identity!._range_mv ?? [3300];
                var need = volts * 1000 / Probe(channel);
                var best = 0; // the ranges go from wide to narrow
                for (var i = 1; i < list.Count; i++)
                    if (list[i] >= need * 0.999 && list[i] <= list[best]) // 0.999: a range told in volts is taken again
                        best = i;
                SetRange(channel, best);
            }

            var t = new F.Trigger();
            changed = false;
            if (s.Trigger != null) { t.mode = (Packs.BasicTriggerMode)OneOf(s.Trigger.ToLowerInvariant(), TriggerModes, "trig"); t.running = true; changed = true; }
            F.TriggerSource? to = null;
            if (source != null)
            {
                if (source[0] == 'd')
                {
                    to = F.TriggerSource.Logic;
                    t.logic_bit = (byte)(source[1] - '0');
                }
                else
                    to = source == "ch2" ? F.TriggerSource.CH2 : F.TriggerSource.CH1;
            }
            else if (h.mode_hasValue || h.with_logic_hasValue)
            {
                // the trigger goes to an input that is taken
                var old = Trigger.source;
                to = mode == F.Mode.Logic ? F.TriggerSource.Logic :
                    logic && old == F.TriggerSource.Logic && now.mode != F.Mode.Logic ? null :
                    mode == F.Mode.CH2 ? F.TriggerSource.CH2 :
                    old == F.TriggerSource.Logic || mode == F.Mode.One ? F.TriggerSource.CH1 : null;
            }
            if (to is { } chosen) { t.source = chosen; changed = true; }
            if (s.Edge != null) { t.edge = (Packs.Edge)OneOf(s.Edge.ToLowerInvariant(), ["rise", "fall"], "edge"); changed = true; }
            var watched = (to ?? Trigger.source) == F.TriggerSource.CH2 ? 1 : 0;
            var (zero, per) = Scale(watched);
            if (s.Level is { } level)
            {
                if ((to ?? Trigger.source) == F.TriggerSource.Logic)
                    throw new ScopeException("a line has no level", "src= an analog input");
                var code = Math.Round((level / Probe(watched) - zero) / per);
                if (code is < -8 or > 4103)
                    throw new ScopeException($"level={Units.Volts(level)} is outside the input, {Units.Volts(zero * Probe(watched))}..{Units.Volts((zero + 4095 * per) * Probe(watched))}", "give a level inside it, or level=mid");
                t.level = (ushort)Math.Clamp(code, 0, 4095);
                changed = true;
            }
            if (s.Hysteresis is { } hysteresis && (to ?? Trigger.source) != F.TriggerSource.Logic)
            {
                t.hysteresis = (ushort)Math.Clamp(Math.Round(hysteresis / Probe(watched) / per), 0, 4095);
                changed = true;
            }
            if (changed)
                Change(t);

            if (s.Gen != null || s.Duty != null)
            {
                var g = new F.Generator();
                if (s.Gen is { } hz)
                {
                    g.on = hz > 0;
                    if (hz > 0)
                        g.frequency_hz = (uint)Math.Clamp(Math.Round(hz), 1, 36_000_000);
                }
                if (s.Duty is { } duty)
                    g.duty_permille = (ushort)Math.Round(Math.Clamp(duty, 0, 100) * 10);
                Change(g);
            }
        }

        // ------------------------------------------------------------------------------------------- captures

        sealed class Counting(Stm32F103 of) : IDisposable
        {
            public void Dispose() => of.series--;
        }

        protected override IDisposable Series()
        {
            if (series++ == 0)
                Forget(); // what came before is of the past
            return new Counting(this);
        }

        ScopeException StreamRuns() => new($"a stream runs at {Units.Si(Subscription.stream_hz, "Hz")}: someone records or watches it, no captures meanwhile",
            "rc <s> takes it; sm off ends it for all");

        /// <summary>The instrument sends frames. Once on they stay on: other viewers may watch them.</summary>
        void Frames()
        {
            Connect();
            if (Streaming)
                throw StreamRuns();
            // a rate above the normal clock was left by a viewer on the cable: through a gateway it gives no frame
            var top = Top(Horizontal.mode, Along);
            if (Horizontal.rate_hz > top)
                Change(new F.Horizontal { rate_hz = top });
            if (!Trigger.running)
                Change(new F.Trigger { running = true });
            if (!Subscription.frames)
                Subscribe(new() { frames = true });
        }

        int grown;                              // instants of the last record shorter than asked, and since when it is so long
        long grownSince;

        static int Instants(F.Frame f) => f._logic is { Count: > 0 } states ? states.Count :
            (f._ch1?.Count ?? f._ch2?.Count ?? 0) / (f.acquire == Packs.BasicAcquire.Peak ? 2 : 1);

        /// <summary>A slow time base sends its record while it still fills, and may make it shorter than asked: it is
        /// whole with all instants asked, with its trigger, or when it grows no more.</summary>
        bool Whole(F.Frame f)
        {
            var n = Instants(f);
            if (n >= Horizontal.length || f.triggered)
                return true;
            var now = Environment.TickCount64;
            if (n != grown)
            {
                (grown, grownSince) = (n, now);
                return false;
            }
            return now - grownSince >= Math.Max(300, 4000.0 / Math.Max(1, Horizontal.rate_hz));
        }

        /// <summary>The next frame that is a whole capture; any: as it is, however long.</summary>
        (F.Frame Frame, uint Sequence)? Next(double milliseconds, bool any = false)
        {
            bool Full()
            {
                while (frames.TryPeek(out var f))
                    if (any || Whole(f.Frame))
                        return true;
                    else
                        frames.Dequeue();
                return false;
            }
            if (!Wait(() => Streaming || Full(), milliseconds))
                return null;
            if (Streaming)
                throw StreamRuns();
            lock (gate)
                return frames.TryDequeue(out var frame) ? frame : null;
        }

        double Window => (double)Horizontal.length / Math.Max(1, Horizontal.rate_hz) * 1000; // ms

        protected override Capture? Take(double waitSeconds)
        {
            using var one = Series();
            Frames();
            return Next(waitSeconds * 1000 + Window * 3) is { } f ? ToCapture(f.Frame, f.Sequence) : null;
        }

        protected override Capture Force()
        {
            using var one = Series();
            Frames();
            Forget();
            Send(c => L.Actor0.Start.send_ForceTrigger(c));
            var f = Next(1000 + Window * 3, any: true) ?? throw new ScopeException("no capture from the instrument", "check the settings ( s ), or restart ( rs )");
            return ToCapture(f.Frame, f.Sequence);
        }

        // whole ticks of a rate: a thousand an instant, fewer where the clock would not fit 32 bits
        static (uint Tick, uint Period) Grid(double rate)
        {
            var period = (uint)Math.Clamp(Math.Floor(4e9 / rate), 1, 1000);
            return ((uint)Math.Round(rate * period), period);
        }

        static List<byte> Bytes(List<ushort> codes)
        {
            var from = MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(codes)); // little endian, as the pack is
            var bytes = new List<byte>(from.Length);
            CollectionsMarshal.SetCount(bytes, from.Length);
            from.CopyTo(CollectionsMarshal.AsSpan(bytes));
            return bytes;
        }

        /// <summary>The code of 0 V at a range and an offset, and the nanovolts at the input of one code.</summary>
        (double Nv, int Zero) Coding(int channel, int range, int offset) => (Scale(channel, range, offset).Per * 1e9, Front ? offset : 0);

        /// <summary>A frame as volts and time.</summary>
        Capture ToCapture(F.Frame f, uint sequence)
        {
            var c = CommonFile.Of(PackOf(f, sequence));
            c.LogicLines = 8;
            c.Mode = Modes[(int)f.mode] + (f._logic != null && f.mode != F.Mode.Logic ? " logic=on" : "") + (f.acquire == 0 ? "" : " acq=" + Acquires[(int)f.acquire]);
            return c;
        }

        /// <summary>A frame as the pack of the common format.</summary>
        Packs.Capture PackOf(F.Frame f, uint sequence)
        {
            var peak = f.acquire == Packs.BasicAcquire.Peak && f.mode != F.Mode.Logic ? 2 : 1; // an instant is two values, lowest and highest
            var (tick, period) = Grid(f.rate_hz);
            var start = -(long)f.trigger_index * period;
            var pack = new Packs.Capture { record = sequence, triggered = f.triggered };

            var taken = new List<Packs.Block>(2);
            Block(0, f._ch1, f.range1, f.offset1);
            Block(1, f._ch2, f.range2, f.offset2);
            var blocks = pack.blocks_new(taken.Count)!;
            blocks.Clear();
            blocks.AddRange(taken);

            if (f._logic is { Count: > 0 } states)
                pack.lines = new Packs.Lines
                {
                    tick_hz = tick, period = period, start = start, lines = LogicPins, width = 8, samples = (uint)states.Count, _bits = [.. states],
                };

            return pack;

            void Block(int channel, List<ushort>? codes, int range, int offset)
            {
                if (codes is not { Count: > 0 })
                    return;
                var (nv, zero) = Coding(channel, range, offset);
                var block = new Packs.Block
                {
                    tick_hz = tick, period = period, start = start, format = Packs.SampleFormat.U16, divisor = 16, _codes = Bytes(codes),
                };
                var slots = block.slots_new(peak)!;
                slots.Clear();
                for (var k = 0; k < peak; k++)
                    slots.Add(new Packs.Slot
                    {
                        channel = (byte)channel, kind = peak == 1 ? Packs.SlotKind.Value : k == 0 ? Packs.SlotKind.Min : Packs.SlotKind.Max,
                        nv_per_code = (uint)Math.Round(nv), zero_q8 = zero * 256, probe_tenths = (uint)Probe(channel) * 10,
                    });
                taken.Add(block);
            }
        }

        // ------------------------------------------------------------------------------------------- files

        public override Packs.Passport Passport =>
            DataFiles.PassportOf(typeof(Constants), Identity?._uid is { } uid ? string.Concat(uid.Select(w => w.ToString("x8"))) : null);

        protected override string? Firmware => Identity is { } i ? $"{i.major}.{i.minor}.{i.patch}" : null;

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override Capture Read(Stream from)
        {
            var file = CommonFile.Parse(from);
            var c = file.ToCapture();
            if (file.Signature!.instrument != Constants.INSTRUMENT)
                c.Raw = null; // another instrument's channels: to be saved by their names
            else if (c.Logic != null)
                c.LogicLines = 8;
            return c;
        }

        // ------------------------------------------------------------------------------------------- what works by itself

        public override SweepPoint[] Sweep(double from, double to, int points = 10, string input = "ch1", string output = "ch2")
        {
            if (!(from >= 1 && to >= from && to <= 36_000_000 && points is >= 1 and <= 1000))
                throw new ScopeException($"cannot sweep {points} points from {from} to {to} Hz", "1Hz <= from <= to <= 36MHz, 1 .. 1000 points");
            return base.Sweep(from, to, points, input, output);
        }
    }
}
