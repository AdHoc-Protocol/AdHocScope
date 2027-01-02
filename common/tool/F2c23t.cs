// The FNIRSI 2C23T behind a gateway, as scripts and the command line see it. Two analog inputs of 8 bits, code 128 at
// 0 V; each may be read as a logic line d0 ( CH1 ), d1 ( CH2 ) above a threshold. The instrument answers every settings
// pack with the whole group as it is now, after its own limits, and a command it can not do with Problem. Its screens
// are oscilloscope, multimeter and generator: captures come only from the oscilloscope one, readings only from the meter.
// The captures and the roll go into the common format, as the web page writes them ( viewer/core/drivers/f2c23t.ts ).

using System.Runtime.InteropServices;
using AdHocScope.Files;
using Packs = org.unirail.AdHocScope.Viewer;
using F = org.unirail.AdHocScope.Viewer.FNIRSI2C23T_;
using L = org.unirail.AdHocScope.FNIRSI2C23TLink;
using On = org.unirail.AdHocScope.FNIRSI2C23TLink.Actor0.Start.OnReceiveD;
using Constants = org.unirail.AdHocScope.Viewer.Viewer_.Instruments.FNIRSI2C23T;

namespace org.unirail.AdHocScope.FNIRSI2C23TLink
{
    public partial class Connection
    {
        internal global::AdHocScope.F2c23t? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace AdHocScope
{
    public sealed partial class F2c23t : Gated
    {
        const int Full = 2048;                                  // samples of each channel in a record of both; of one alone twice as many
        const int LastTriggered = (int)F.TimeDiv.ms20;          // slower ones may roll
        const double Highest = F.MAX_GENERATOR_HZ;
        const double UsualThreshold = 1.65;                     // volts, as the firmware starts with
        const string Again = "look whether the gateway runs and has the instrument, then repeat";

        readonly object gate = new();                           // what was received, and who waits for it
        readonly Queue<(F.Frame Frame, uint Sequence)> frames = new();
        readonly Dictionary<int, int> heard = [];               // how many packs of each id came
        Link? link;
        L.Connection? connection;
        volatile string? broken;

        // ------------------------------------------------------------------------------------------- what the instrument told last

        /// <summary>Which build and unit: firmware, hardware, millivolts per ADC code of each range.</summary>
        public F.Info? Identity { get; private set; }
        public F.Health Supply { get; private set; }
        public F.UpdateStatus Update { get; private set; }
        public F.Horizontal Horizontal { get; private set; } = new();
        /// <summary>CH1 and CH2.</summary>
        public F.Vertical[] Vertical { get; } = [new(), new()];
        public F.Trigger Trigger { get; private set; } = new();
        public F.Generator Generator { get; private set; } = new();
        public F.Meter Meter { get; private set; } = new();
        public F.Panel Panel { get; private set; } = new();
        public Packs.MeterSubscription Subscription { get; private set; } = new();

        public F2c23t(string? gateway = null) : base(gateway ?? "") { }

        public override string Where
        {
            get
            {
                Connect();
                return $"FNIRSI 2C23T, firmware v{Firmware}, through the gateway at {gateway}";
            }
        }

        static readonly double[] DivSeconds = [.. Constants.PS_PER_DIV.Select(ps => ps * 1e-12)];
        static readonly double[] VoltsDivs = [.. Constants.UV_PER_DIV.Select(uv => uv / 1e6)];
        static readonly string[] Waves = // in the order of Waveform
        [
            "sine", "square", "saw", "halfwave", "fullwave", "posstep", "revstep", "exprise", "expfall", "dc",
            "multiaudio", "sinker", "lorentz", "triangle", "noise", "custom",
        ];
        static readonly string[] TriggerModes = ["auto", "normal", "single", "free"]; // in the order of TriggerMode
        static readonly string[] Modes = ["one", "ch2", "both", "logic"];

        static readonly Profile Board = new()
        {
            Instrument = Constants.INSTRUMENT, Inputs = ["ch1", "ch2"], Analog = "two BNC, 8 bit, AC or DC",
            Lines = ["d0", "d1"], LinesAre = "ch1 and ch2 through a threshold, not separate inputs",
            VoltsDiv = VoltsDivs, Ranges = true, TimeDiv = DivSeconds,
            Couplings = ["dc", "ac"], Probes = [1, 10], Acquires = ["sample"], Triggers = TriggerModes,
            Generators = [new GeneratorProfile("GEN", Waves, 1, Highest, Constants.GEN_MIN_AMPLITUDE_MV / 1000.0, Constants.GEN_MAX_AMPLITUDE_MV / 1000.0, Table: F.GEN_TABLE)],
            MaxRate = Constants.MAX_RATE_HZ, MaxStream = Constants.MAX_STREAM_HZ, MaxLength = (int)Constants.RECORD_LENGTHS[^1],
        };

        public override Profile Profile => Board;

        public override Limits Limits
        {
            get
            {
                Connect();
                return new Limits
                {
                    Analog = 2, LogicLines = 2, Generator = true, Stream = true,
                    MaxRate = TopRate, MaxRateBoth = TopRate, MaxRateLogic = TopRate,
                    MaxLength = Hw40 ? Full : 2 * Full, MaxLengthBoth = Full, MaxLengthLogic = Full,
                };
            }
        }

        // ------------------------------------------------------------------------------------------- the link

        static F2c23t()
        {
            // the data of a file of the drive arrives into a stream: a class of our own takes it
            org.unirail.AdHocScope._Allocator.DEFAULT.new_CaptureData = _ => new DriveData();

            On.FNIRSI2C23T_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            On.FNIRSI2C23T_Health.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Supply = p);
            On.FNIRSI2C23T_UpdateStatus.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Update = p);
            On.FNIRSI2C23T_Horizontal.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Horizontal = p);
            On.FNIRSI2C23T_Vertical.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Vertical[(int)p.channel] = p);
            On.FNIRSI2C23T_Trigger.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Trigger = p);
            On.FNIRSI2C23T_Generator.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Generator = p);
            On.FNIRSI2C23T_Meter.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Meter = p);
            On.FNIRSI2C23T_Panel.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Panel = p);
            On.MeterSubscription.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Subscription = p);
            On.FNIRSI2C23T_Frame.handlers += (p, header, c, _) =>
            {
                var sequence = (uint)header.capture_sequence(); // a header lives only during the call
                c.Owner?.Heard(p.__id, o =>
                {
                    if (o.frames.Count == 4)
                        o.frames.Dequeue(); // a reader slower than the instrument gets the newest
                    o.frames.Enqueue((p, sequence));
                    o.framed?.Invoke(p, sequence);
                });
            };
            On.FNIRSI2C23T_Roll.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.rolled?.Invoke(p));
            RegisterCommands();
        }

        void Heard(int id, Action<F2c23t> keep)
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
            lock (gate)
            {
                Identity = null;
                frames.Clear();
            }
            // the settings and the supply are sent as they change: they stay current
            var subscribed = Count(Packs.MeterSubscription.__id_);
            Refresh(5000);
            Send(c => L.Actor0.Start.send(new Packs.MeterSubscription { settings = true, health = true }, c));
            if (!Wait(() => heard.GetValueOrDefault(Packs.MeterSubscription.__id_) > subscribed, 3000))
                throw new ScopeException("no answer from the instrument", Again);
        }

        public override bool Lost => connection != null && !Open;

        protected override void Leave()
        {
            var was = link;
            link = null;
            was?.Dispose();
        }

        /// <summary>Info, Health and every settings group, once.</summary>
        public void Refresh(double milliseconds = 2000)
        {
            Connect();
            int[] ids =
            [
                F.Info.__id_, F.Health.__id_, F.Horizontal.__id_, F.Trigger.__id_, F.Generator.__id_, F.Meter.__id_,
                F.Panel.__id_, Packs.MeterSubscription.__id_, F.Vertical.__id_,
            ];
            var before = ids.Select(Count).ToArray();
            before[^1]++; // Vertical comes once for each channel
            Send(c => L.Actor0.Start.send_GetState(c));
            if (!Wait(() => ids.Select((id, i) => heard.GetValueOrDefault(id) > before[i]).All(x => x), milliseconds) || Identity == null)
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

        /// <summary>A command the instrument may refuse: its Problem follows the answer of the command.</summary>
        void Checked(int id, Func<L.Connection, bool> send)
        {
            Connect();
            lock (gate)
                problem = null;
            Ask(id, send);
            if (Wait(() => problem != null, 150))
                throw Refused(problem!.Value);
        }

        /// <summary>What the instrument is to send by itself; only the fields set change. For every viewer at once.</summary>
        public void Subscribe(Packs.MeterSubscription p) => Ask(Packs.MeterSubscription.__id_, c => L.Actor0.Start.send(p, c));

        // A settings pack starts with every field absent: only those set are changed. The answer is the whole group.
        // Frames queued before the answer were taken with the former settings.

        void Forget()
        {
            lock (gate)
                frames.Clear();
        }

        /// <summary>The screen of the instrument; the oscilloscope captures only on its own.</summary>
        public void Screen(F.DeviceMode mode)
        {
            Connect();
            if (Panel.mode_hasValue && Panel.mode == mode)
                return;
            Change(new F.Panel { mode = mode });
        }

        /// <summary>Changes a channel. The trigger level stays at its volts when the range or the probe changes.</summary>
        public void Change(F.Vertical change)
        {
            Connect();
            var channel = (int)change.channel;
            var keep = (change.volts_div_hasValue || change.probe_hasValue) && (int)Trigger.source == channel;
            var volts = keep ? LevelVolts : 0;
            Ask(F.Vertical.__id_, c => L.Actor0.Start.send(change, c));
            if (keep)
                Change(new F.Trigger { level = (byte)Math.Clamp(Math.Round(F.ADC_CENTER + volts / PerCode(channel)), F.LEVEL_MIN, F.LEVEL_MAX) });
            Forget();
        }

        public void Change(F.Horizontal change)
        {
            Ask(F.Horizontal.__id_, c => L.Actor0.Start.send(change, c));
            Forget();
        }

        public void Change(F.Trigger change)
        {
            if (change.running_hasValue)
            {
                Screen(F.DeviceMode.Scope);
                Checked(F.Trigger.__id_, c => L.Actor0.Start.send(change, c));
            }
            else
                Ask(F.Trigger.__id_, c => L.Actor0.Start.send(change, c));
            Forget();
        }

        public void Change(F.Generator change)
        {
            Connect();
            // the firmware keeps the output off while the meter is on screen
            if (change.on_hasValue && change.on && Panel.mode == F.DeviceMode.Meter)
                Screen(F.DeviceMode.Scope);
            Ask(F.Generator.__id_, c => L.Actor0.Start.send(change, c));
            Thread.Sleep(5); // the output settles
            Forget();
        }

        public void Change(F.Meter change) => Checked(F.Meter.__id_, c => L.Actor0.Start.send(change, c));

        public void Change(F.Panel change)
        {
            Ask(F.Panel.__id_, c => L.Actor0.Start.send(change, c));
            if (change.mode_hasValue)
            {
                Thread.Sleep(60); // the trigger runs or holds with the screen: the firmware looks every 20 ms
                Refresh();
            }
            Forget();
        }

        // ------------------------------------------------------------------------------------------- time base and volts

        bool Hw40 => Identity!.hw40;
        /// <summary>This time base and the slower ones roll ( in the Y-T display ).</summary>
        int RollFrom => (int)(Hw40 ? F.TimeDiv.ms100 : F.TimeDiv.ms50);
        bool Rolling => Horizontal.display == F.Display.YT && (int)Horizontal.time_div >= RollFrom;
        double TopRate => 1e9 / Math.Max(1, (int)Identity!.adc_tick_ns);

        // some 150 samples a division ( 25 on hardware 4.0 ) and no faster than the ADC; a Frame tells the true interval
        double RateOf(int timeDiv) => Math.Min(TopRate, (Hw40 ? 25 : 150) / DivSeconds[timeDiv]);

        static double ScreenSeconds(int timeDiv) => DivSeconds[timeDiv] * F.X_DIVS;

        /// <summary>The triggered time base whose rate is nearest; of equal ones the widest screen.</summary>
        int ByRate(double rate)
        {
            var best = 0;
            var error = double.PositiveInfinity;
            for (var t = 0; t <= LastTriggered; t++)
            {
                var e = Math.Abs(Math.Log(RateOf(t) / rate));
                if (e <= error + 1e-9)
                    (best, error) = (t, e);
            }
            return best;
        }

        /// <summary>The first time base whose screen of 12 divisions holds that time.</summary>
        static int BySpan(double seconds)
        {
            for (var t = 0; t < DivSeconds.Length; t++)
                if (ScreenSeconds(t) >= seconds * 0.999)
                    return t;
            return DivSeconds.Length - 1;
        }

        static int Times(Packs.Probe probe) => probe == Packs.Probe.X10 ? 10 : 1;

        /// <summary>Millivolts of one ADC code at the input, without the probe.</summary>
        double Millivolts(int channel, int range)
        {
            var list = channel == 0 ? Identity?._ch1_mv_per_code : Identity?._ch2_mv_per_code;
            return list != null && range < list.Count && list[range] > 0 ? list[range] : Constants.UV_PER_DIV[range] / 25_000.0;
        }

        /// <summary>Volts at the tip of the probe of one ADC code, at the present settings of a channel.</summary>
        double PerCode(int channel) => Millivolts(channel, (int)Vertical[channel].volts_div) / 1000 * Times(Vertical[channel].probe);

        double LevelVolts => (Trigger.level - F.ADC_CENTER) * PerCode((int)Trigger.source);

        byte LevelCode(int channel, double volts)
        {
            var per = PerCode(channel);
            var code = Math.Round(F.ADC_CENTER + volts / per);
            if (code is < 0 or > 255)
                throw new ScopeException($"level={Units.Volts(volts)} is outside the input, {Units.Volts(-128 * per)} .. {Units.Volts(127 * per)}",
                    "give a level inside it, level=mid, or a wider range1=");
            return (byte)Math.Clamp(code, F.LEVEL_MIN, F.LEVEL_MAX);
        }

        // ------------------------------------------------------------------------------------------- words

        static int OneOf(string value, string[] list, string key) => Array.IndexOf(list, value.ToLowerInvariant()) is var i and >= 0 ? i :
            throw new ScopeException($"bad value {key}={value}", $"{key} is one of {string.Join('|', list)}");

        static int ChannelOf(string source) => source switch
        {
            "ch1" or "d0" => 0,
            "ch2" or "d1" => 1,
            _ => throw new ScopeException($"bad value src={source}", "src is ch1|ch2|d0|d1"),
        };

        string HealthText => $"battery {Units.Fixed(Supply.battery / 1000.0, 2)}V {Supply.battery_percent}%{(Supply.charging ? " charging" : "")}";

        string UpdateText => $"firmware update: {Update.state}{(Update.error == 0 ? "" : " " + Update.error)}" +
                             (Update.expected_bytes > 0 ? $" {Update.staged_bytes} of {Update.expected_bytes} bytes" : "");

        string HorizontalText
        {
            get
            {
                var h = Horizontal;
                var t = (int)h.time_div;
                var display = h.display == F.Display.YT ? "" : $" display={Displays[(int)h.display]}";
                var taken = Rolling ? $"roll {Units.Si(1000.0 / RollInterval(t), "Hz", 3)}" : $"rate~{Units.Si(RateOf(t), "Hz", 3)}";
                var samples = Vertical[0].enabled && Vertical[1].enabled || Hw40 ? Full : 2 * Full;
                return $"{taken} len={samples} span={Units.Si(ScreenSeconds(t), "s", 3)} ( {Units.Si(DivSeconds[t], "s")}/div ) " +
                       $"pre={Units.Fixed((h.trigger_position + 120) / 2.4, 0)}% of the screen{display}";
            }
        }

        string VerticalText(int channel)
        {
            var v = Vertical[channel];
            var per = PerCode(channel);
            var n = channel + 1;
            return $"ch{n}{(v.enabled ? "" : " off")} range{n}={Units.Volts(VoltsDivs[(int)v.volts_div] * Times(v.probe) * 8)} ( {Units.Si(VoltsDivs[(int)v.volts_div] * Times(v.probe), "V")}/div, " +
                   $"window {Units.Volts(-128 * per)} .. {Units.Volts(127 * per)} ) coupling{n}={(v.coupling == Packs.CouplingAcDc.AC ? "ac" : "dc")} probe{n}={Times(v.probe)} " +
                   $"offset={v.zero_offset}" + (v.logic ? $" logic=on d{channel} threshold={Units.Volts(v.threshold_mv / 1000.0)}" : "");
        }

        string TriggerText
        {
            get
            {
                var t = Trigger;
                var source = (int)t.source;
                return $"trig={TriggerModes[(int)t.mode]} src={(Vertical[source].logic ? $"d{source}" : $"ch{source + 1}")} edge={(t.edge == Packs.Edge.Falling ? "fall" : "rise")} " +
                       $"level={Units.Volts(LevelVolts)}{(t.running ? "" : " STOPPED")}";
            }
        }

        string GeneratorText
        {
            get
            {
                var g = Generator;
                var text = $"gen {(g.on ? "on" : "off")} wave={Waves[(int)g.waveform]} {Units.Si(g.frequency_hz, "Hz", 7)} duty={g.duty_percent}% ampl={Units.Fixed(g.amplitude_dv / 10.0, 1)}Vpp";
                if (g.sweep_hasValue && g.sweep != F.SweepMode.Off)
                    text += $" sweep={(g.sweep == F.SweepMode.Linear ? "lin" : "log")} {Units.Si(g.sweep_start_hz, "Hz")} .. {Units.Si(g.sweep_stop_hz, "Hz")} in {g.sweep_ms}ms";
                if (g.fm_hasValue && g.fm)
                    text += $" fm={g.fm_source.ToString().ToLowerInvariant()} {g.fm_hz}Hz";
                return text;
            }
        }

        string MeterText => $"meter {Functions[(int)Meter.mode]}{(Meter.hold ? " HOLD" : "")}{(Meter.relative ? " REL" : "")}";

        string PanelText
        {
            get
            {
                var p = Panel;
                return $"screen={(p.mode_hasValue ? Screens[(int)p.mode] : "-")}" + (p.brightness_hasValue ? $" bright={p.brightness}" : "") +
                       (p.beep_volume_hasValue ? $" beep={p.beep_volume}" : "") + (p.sleep_hasValue ? $" sleep={Sleeps[(int)p.sleep]}" : "") +
                       (p.startup_hasValue ? $" startup={Starts[(int)p.startup]}" : "");
            }
        }

        /// <summary>The settings as the instrument told them last.</summary>
        string Settings() => $"""
            {HorizontalText}
            {TriggerText}
            {VerticalText(0)}
            {VerticalText(1)}
            {GeneratorText}
            {MeterText}
            {PanelText}
            """;

        public override string State()
        {
            Refresh();
            return Settings();
        }

        public override string Info()
        {
            Refresh();
            var i = Identity!;
            string Ranges(List<float>? list) => list == null ? "-" : string.Join(' ', list.Select(mv => Units.Fixed(mv, 2)));
            return $"""
                {Where}
                hardware {(i.hw40 ? "4.0 or newer" : "before 4.0")}, ADC tick {i.adc_tick_ns}ns; record {(i.hw40 ? Full : 2 * Full)} samples of one channel, {Full} of both, up to {Units.Si(TopRate, "Hz")}; slow roll from {Units.Si(DivSeconds[RollFrom], "s")}/div, up to {Units.Si(1000.0 / RollInterval(RollFrom), "Hz")}
                mV per code, ranges 20mV..10V a division: ch1 {Ranges(i._ch1_mv_per_code)}; ch2 {Ranges(i._ch2_mv_per_code)}
                {HealthText}; {UpdateText}
                multimeter: {string.Join(' ', Functions)}
                {Board}
                """;
        }

        // ------------------------------------------------------------------------------------------- settings

        protected override void Apply(Setup s)
        {
            Connect();
            if (s.Length != null && s.Rate == null && s.Span == null)
                throw new ScopeException("len= alone can not be set: the length of a record is fixed", "se rate= or span=");

            var source = s.Source?.ToLowerInvariant();
            var mode = s.Mode == null ? -1 : OneOf(s.Mode, Modes, "mode");
            if (s.Mode != null || s.Logic != null || source != null || s.Rate != null || s.Span != null || s.Pretrigger != null || s.Trigger != null ||
                s.Edge != null || s.Level != null || s.Range1 != null || s.Range2 != null || s.Coupling1 != null || s.Coupling2 != null || s.Probe1 != null || s.Probe2 != null)
                Screen(F.DeviceMode.Scope);

            // the channels
            for (var channel = 0; channel < 2; channel++)
            {
                var v = new F.Vertical { channel = (Packs.TwoChannels)channel };
                var changed = false;
                var now = Vertical[channel];
                var on = mode switch { 0 => channel == 0, 1 => channel == 1, 2 or 3 => true, _ => (bool?)null };
                var logic = mode switch { 3 => true, 0 or 1 or 2 => s.Logic ?? false, _ => s.Logic };
                if (source != null && ChannelOf(source) == channel)
                {
                    on ??= true;
                    if (source[0] == 'd')
                        logic ??= true; // a line as the source: that input is a logic line
                }
                if (on is { } enabled && enabled != now.enabled) { v.enabled = enabled; changed = true; }
                if (logic is { } line && line != now.logic) { v.logic = line; changed = true; }
                var probe = channel == 0 ? s.Probe1 : s.Probe2;
                if (probe is { } factor)
                {
                    v.probe = factor switch { 1 => Packs.Probe.X1, 10 => Packs.Probe.X10, _ => throw new ScopeException($"bad value probe{channel + 1}={factor}", "1 or 10") };
                    changed = true;
                }
                var coupling = channel == 0 ? s.Coupling1 : s.Coupling2;
                if (coupling != null)
                {
                    v.coupling = (Packs.CouplingAcDc)OneOf(coupling, ["ac", "dc"], $"coupling{channel + 1}");
                    changed = true;
                }
                if ((channel == 0 ? s.Range1 : s.Range2) is { } full)
                {
                    var need = full / (probe ?? Times(now.probe)); // full scale: the 8 divisions of the screen
                    var index = Array.FindIndex(VoltsDivs, d => d * 8 >= need * 0.999);
                    v.volts_div = (F.VoltsDiv)(index < 0 ? VoltsDivs.Length - 1 : index);
                    changed = true;
                }
                else if (logic == true && LineRange(channel) is { } range)
                {
                    v.volts_div = (F.VoltsDiv)range;
                    changed = true;
                }
                if (changed)
                    Change(v);
            }

            // the time base
            var h = new F.Horizontal();
            var move = false;
            int? timeDiv = s.Span is { } span ? (span > 0 ? BySpan(span) : throw new ScopeException("bad value span", "span is a time, e.g. 10ms")) :
                           s.Rate is { } rate ? ByRate(Math.Max(rate, 1e-3)) : null;
            if (timeDiv is { } t)
            {
                if (t != (int)Horizontal.time_div) { h.time_div = (F.TimeDiv)t; move = true; }
                if (s.Rate != null && Horizontal.display != F.Display.YT) { h.display = F.Display.YT; move = true; }
            }
            if (s.Pretrigger is { } pre) { h.trigger_position = (sbyte)Math.Round(Math.Clamp(pre, 0, 100) * 2.4 - 120); move = true; }
            // the instrument keeps the time of the trigger point over a change of the time base: here its place on the screen stays
            else if (h.time_div_hasValue) h.trigger_position = Horizontal.trigger_position;
            if (move)
            {
                // the instrument does not change the time base of a held capture
                if (!Trigger.running && s.Trigger == null)
                    Change(new F.Trigger { running = true });
                Change(h);
            }

            // the trigger
            var tr = new F.Trigger();
            var send = false;
            if (s.Trigger != null)
            {
                tr.mode = (F.TriggerMode)OneOf(s.Trigger, TriggerModes, "trig");
                tr.running = true;
                send = true;
            }
            var from = source != null ? ChannelOf(source) : mode switch { 0 => 0, 1 => 1, _ => (int)Trigger.source };
            if (from != (int)Trigger.source) { tr.source = (Packs.TwoChannels)from; send = true; }
            if (s.Edge != null) { tr.edge = (Packs.Edge)OneOf(s.Edge, ["rise", "fall"], "edge"); send = true; }
            if (s.Level is { } level) { tr.level = LevelCode(from, level); send = true; }
            else if (Vertical[from].logic && (mode == 3 || source is ['d', _]))
            {
                tr.level = LevelCode(from, Vertical[from].threshold_mv / 1000.0); // the trigger of a logic line: at its threshold
                send = true;
            }
            if (send)
                Change(tr);
            // s.Hysteresis: the instrument takes it by itself, there is nothing to set

            // the generator
            if (s.Gen == null && s.Duty == null && s.Wave == null && s.Amplitude == null)
                return;
            var g = new F.Generator();
            if (s.Gen is { } hz)
            {
                if (hz > Highest)
                    throw new ScopeException($"gen={Units.Si(hz, "Hz")}: the generator goes to 2MHz", "give 1Hz .. 2MHz, or off");
                g.on = hz > 0;
                if (hz > 0)
                    g.frequency_hz = (uint)Math.Max(1, Math.Round(hz));
            }
            if (s.Duty is { } duty)
                g.duty_percent = (byte)Math.Round(Math.Clamp(duty, 1, 100));
            if (s.Wave == "off")
                g.on = false;
            else if (s.Wave != null)
            {
                g.waveform = (F.Waveform)OneOf(s.Wave, Waves, "wave");
                if (s.Gen == null)
                    g.on = true;
            }
            if (s.Amplitude is { } volts)
                g.amplitude_dv = Amplitude(volts);
            Change(g);
            if (s.Duty != null)
                DutyNote();
        }

        /// <summary>Says that a duty given for a wave that is built without one did nothing: the instrument takes it
        /// without a word.</summary>
        void DutyNote()
        {
            var wave = Generator.waveform;
            if (wave is not (F.Waveform.Square or F.Waveform.Triangle or F.Waveform.SinkerPulse))
                Console.WriteLine($"NOTE: duty= acts on square, triangle and sinker only: wave={Waves[(int)wave]} does not change by it, it is kept for those");
        }

        static byte Amplitude(double volts) => volts is >= 0.0999 and <= 3.3001 ? (byte)Math.Round(volts * 10) :
            throw new ScopeException($"bad value ampl={Units.Volts(volts)}", "0.1V .. 3.3V peak to peak");

        /// <summary>A range that holds the threshold of a logic line: outside the ADC it would read 0 for ever.</summary>
        int? LineRange(int channel)
        {
            var v = Vertical[channel];
            var volts = Math.Abs(v.threshold_mv / 1000.0);
            return volts > 90 * PerCode(channel) ? Math.Max(Array.FindIndex(VoltsDivs, d => d * Times(v.probe) * 3 >= volts), 0) : null;
        }

        /// <summary>The finest range of an input that keeps min .. max on the screen.</summary>
        protected override void FitRange(string source, double min, double max)
        {
            var channel = source.Equals("ch2", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            var probe = Times(Vertical[channel].probe);
            var range = 0;
            while (range < VoltsDivs.Length - 1)
            {
                var reach = Millivolts(channel, range) / 1000 * probe * 115; // codes around 128, with a margin
                if (max <= reach && min >= -reach)
                    break;
                range++;
            }
            if (range != (int)Vertical[channel].volts_div)
                Change(new F.Vertical { channel = (Packs.TwoChannels)channel, volts_div = (F.VoltsDiv)range });
        }

        protected override void Widest(int channel)
        {
            if ((int)Vertical[channel].volts_div != VoltsDivs.Length - 1)
                Change(new F.Vertical { channel = (Packs.TwoChannels)channel, volts_div = (F.VoltsDiv)(VoltsDivs.Length - 1) });
        }

        // ------------------------------------------------------------------------------------------- captures

        /// <summary>The instrument sends frames. Once on they stay on: other viewers may watch them. True: switched on now.</summary>
        bool Frames()
        {
            Connect();
            if (Subscription.frames_hasValue && Subscription.frames)
                return false;
            Subscribe(new() { frames = true });
            return true;
        }

        (F.Frame Frame, uint Sequence)? Next(double milliseconds)
        {
            lock (gate)
                return Wait(() => frames.Count > 0, Math.Max(0, milliseconds)) ? frames.Dequeue() : null;
        }

        /// <summary>A frame taken with the settings of now, not one that was on its way.</summary>
        bool Current(F.Frame f)
        {
            if (f.time_div != Horizontal.time_div)
                return false;
            bool Fits(bool has, F.Scale scale, int channel)
            {
                var v = Vertical[channel];
                if (f.mono_hasValue && (int)f.mono != channel)
                    return true;
                return has == v.enabled && (!has || scale.volts_div == v.volts_div && scale.probe == v.probe && scale.threshold_mv_hasValue == v.logic);
            }
            return Fits(f.ch1_hasValue, f.ch1, 0) && Fits(f.ch2_hasValue, f.ch2, 1);
        }

        protected override IDisposable? Series()
        {
            Connect();
            Screen(F.DeviceMode.Scope);
            if (!Trigger.running)
                Change(new F.Trigger { running = true });
            if (!Rolling)
                Frames();
            return null;
        }

        protected override Capture? Take(double waitSeconds)
        {
            Connect();
            Screen(F.DeviceMode.Scope);
            if (Rolling)
                return TakeRoll(waitSeconds);
            Forget();
            var single = Trigger.mode == F.TriggerMode.Single;
            var fresh = Frames(); // switched on now, the first frame is the capture on the screen
            if (!Trigger.running && !single) // held: the capture on the screen is what there is
            {
                if (!fresh)
                    Subscribe(new() { frames = true }); // sends it once more
                return Next(1500) is { } held ? ToCapture(held.Frame, held.Sequence) : null;
            }

            uint? stale = fresh ? Next(300)?.Sequence : null;
            if (single)
                Change(new F.Trigger { running = true }); // arms anew
            var until = Environment.TickCount64 + (long)(waitSeconds * 1000 + ScreenSeconds((int)Horizontal.time_div) * 3000);
            while (Next(until - Environment.TickCount64) is { } taken)
                if (taken.Sequence != stale && Current(taken.Frame) && (!single || taken.Frame.trigger_index_hasValue))
                    return ToCapture(taken.Frame, taken.Sequence);
            return null;
        }

        /// <summary>A capture whatever the trigger says: the trigger mode Free for the time of it.</summary>
        protected override Capture Force()
        {
            Connect();
            Screen(F.DeviceMode.Scope);
            var mode = Trigger.mode;
            var running = Trigger.running;
            Change(new F.Trigger { mode = F.TriggerMode.Free, running = true });
            try
            {
                return Take(2) ?? throw new ScopeException("no capture from the instrument", "see: s");
            }
            finally
            {
                if (broken == null)
                    Change(new F.Trigger { mode = mode, running = running });
            }
        }

        /// <summary>The bits of a logic line out of its codes, with the hysteresis of the firmware.</summary>
        struct LineReader(double at)
        {
            int level = -1;
            public int Of(int code)
            {
                if (level < 0)
                    level = code > at ? 1 : 0;
                if (code > at + F.LOGIC_HYSTERESIS) level = 1;
                else if (code < at - F.LOGIC_HYSTERESIS) level = 0;
                return level;
            }
        }

        /// <summary>Where the threshold of a line lies in the codes of its channel.</summary>
        static double ThresholdCode(F.Scale scale, double millivolts) =>
            F.ADC_CENTER + Math.Round((scale.threshold_mv_hasValue ? scale.threshold_mv / 1000.0 : UsualThreshold) / (millivolts / 1000 * Times(scale.probe)), MidpointRounding.AwayFromZero);

        static int WidthOf(int lines) => lines <= 1 ? 1 : 2;

        static List<int> PinsOf(uint mask) => mask switch { 1 => [0], 2 => [1], 3 => [0, 1], _ => [] };

        /// <summary>
        /// A Frame as the pack of the common format. Its record is one channel ( mono ) or CH1, CH2 side by side; with
        /// peak detect min1 min2 max1 max2. Where every channel taken is a logic line, `logic` holds their bits instead.
        /// sample_interval_ns and trigger_index count the numbers of a channel: with peak detect an instant has two.
        /// </summary>
        Packs.Capture PackOf(F.Frame f, uint sequence)
        {
            var record = CollectionsMarshal.AsSpan(f._samples);
            var bits = CollectionsMarshal.AsSpan(f._logic);
            int? mono = f.mono_hasValue ? (int)f.mono : null;
            var each = f.peak && bits.Length == 0 ? 2 : 1; // numbers of a channel an instant
            var count = bits.Length > 0 ? bits.Length * (mono != null ? 8 : 4) : mono != null ? record.Length / each * each : record.Length / (2 * each) * each;
            var instants = count / each;

            var hz = 1e9 / (f.sample_interval_ns * each);
            var period = (uint)Math.Clamp(Math.Floor(4_000_000_000 / hz), 1, 1000);
            var tick = (uint)Math.Max(1, Math.Round(hz * period));
            var triggered = f.trigger_index_hasValue;
            var first = -(long)(triggered ? f.trigger_index / each : instants / 2) * period;

            var pack = new Packs.Capture { triggered = triggered, record = sequence };
            var blocks = new List<Packs.Block>(2);
            var states = new ushort[instants];
            var lines = 0u;
            for (var channel = 0; channel < 2; channel++)
            {
                if (!(channel == 0 ? f.ch1_hasValue : f.ch2_hasValue) || mono != null && mono != channel)
                    continue;
                var scale = channel == 0 ? f.ch1 : f.ch2;
                if (bits.Length > 0)
                {
                    lines |= 1u << channel;
                    for (var i = 0; i < instants; i++)
                    {
                        var at = mono != null ? i : 2 * i + channel;
                        states[i] |= (ushort)((bits[at >> 3] >> (at & 7) & 1) << channel);
                    }
                    continue;
                }

                var codes = new byte[count];
                if (mono != null)
                    record[..count].CopyTo(codes);
                else if (each == 2)
                    for (int j = 0, at = channel; j < count; j += 2, at += 4)
                        (codes[j], codes[j + 1]) = (record[at], record[at + 2]);
                else
                    for (int j = 0, at = channel; j < count; j++, at += 2)
                        codes[j] = record[at];

                var mv = Millivolts(channel, (int)scale.volts_div);
                if (scale.threshold_mv_hasValue) // a logic line beside its trace
                {
                    lines |= 1u << channel;
                    var line = new LineReader(ThresholdCode(scale, mv));
                    for (var j = 0; j < count; j++)
                        states[j / each] |= (ushort)(line.Of(codes[j]) << channel);
                }

                var block = new Packs.Block { tick_hz = tick, period = period, start = first, format = Packs.SampleFormat.U8, divisor = 1, _codes = [.. codes] };
                var slots = block.slots_new(each)!;
                slots.Clear();
                for (var k = 0; k < each; k++)
                    slots.Add(new Packs.Slot
                    {
                        channel = (byte)channel, kind = each == 1 ? Packs.SlotKind.Value : k == 0 ? Packs.SlotKind.Min : Packs.SlotKind.Max,
                        nv_per_code = (uint)Math.Round(mv * 1e6), zero_q8 = F.ADC_CENTER * 256, probe_tenths = (uint)Times(scale.probe) * 10,
                    });
                blocks.Add(block);
            }

            var list = pack.blocks_new(blocks.Count)!;
            list.Clear();
            list.AddRange(blocks);
            if (lines != 0)
                pack.lines = new Packs.Lines
                {
                    tick_hz = tick, period = period, start = first, lines = lines, width = (byte)WidthOf(PinsOf(lines).Count), samples = (uint)instants,
                    _bits = Format.PackLines(states, PinsOf(lines), WidthOf(PinsOf(lines).Count)),
                };
            return pack;
        }

        Capture ToCapture(F.Frame f, uint sequence)
        {
            var c = CommonFile.Of(PackOf(f, sequence));
            var mode = c.Channels.Count == 0 ? "logic" : c.Channels.Count == 2 ? "both" : c.Channels[0].Name == "ch1" ? "one" : "ch2";
            c.Mode = mode + (c.Channels.Count > 0 && c.Logic != null ? " logic=on" : "") + (f.peak ? " acq=peak" : "");
            if (c.Logic != null)
                c.LogicLines = 2;
            return c;
        }

        // ------------------------------------------------------------------------------------------- files

        protected override void Write(Stream to, Capture capture) =>
            DataFiles.Write(to, capture, Constants.INSTRUMENT, Firmware, Passport);

        protected override string? Firmware => Identity is { } i ? $"{i.version_year}.{i.version_month}.{i.version_patch}" : null;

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
    }
}
