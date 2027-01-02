// The component tester firmware of the board as C# sees it: the second example of the generated code, this one of
// tester/protocol/G474Tester.cs. The instrument is thin - it drives the pins of three probes, reads them and counts a
// frequency - and answers one command at a time: every method here sends a pack and waits for its reply. What the part
// on the probes is, the computer works out ( Meter, Passive, Semi, Identify, Calibrate ).

using System.Diagnostics;
using System.Runtime.CompilerServices;
using AdHocScope;
using TP = org.unirail.G474Tester.Console;
using TesterUsb = org.unirail.G474Tester.Usb;

namespace org.unirail.G474Tester.Usb
{
    public partial class Connection
    {
        internal global::G474.Tester? Owner; // the handlers of the packs are static: whose pack it is
    }
}

namespace G474
{
    /// <summary>One reading of the frequency counter: Hz is 0 without a signal; Duty is null where it was not measured.</summary>
    public readonly record struct Frequency(double Hz, double? Duty)
    {
        public override string ToString() => Hz == 0 ? "no signal" : Quantity.Of(Hz, "Hz", 6) + (Duty is { } d ? $", duty {Units.Fixed(d * 100, 1)}%" : "");
    }

    public sealed class Tester : IDisposable
    {
        public static readonly UsbId UsbId = new(0x1209, 0x0003, new Guid("F7E9A4EE-4E0E-457B-8958-21E988D263AC"));

        readonly string target;
        readonly object gate = new(); // what was received, and who waits for it
        readonly Dictionary<int, int> heard = [];
        TesterUsb.Connection? connection;
        Link? link;
        string? broken;
        ushort id;

        TP.Device_.ProbeReadings? readings;
        TP.Device_.TransientData? transient;
        TP.Device_.Discharged? discharged;
        TP.Device_.Problem? problem;
        readonly List<Frequency> counted = [];

        /// <summary>Firmware and supply as the tester told them.</summary>
        public TP.Device_.Info? Identity { get; private set; }
        /// <summary>The calibration the tester keeps; all zeros - none was written, nominal values are used.</summary>
        public TesterCalibration? Calibration { get; internal set; }
        public Meter Meter { get; }

        /// <summary>
        /// Not yet connected: the first call that needs the tester connects. target: "" - the board on the USB, the serial
        /// number of one of several, host:port, or "sim:R:1:2:4700 ..." - the simulator of the firmware on this computer with
        /// these parts on the probes ( tester/firmware/sim/sim.h; also the variable G474_SIM ).
        /// </summary>
        public Tester(string? target = null)
        {
            this.target = target ?? (Environment.GetEnvironmentVariable("G474_SIM") is { Length: > 0 } parts ? "sim:" + parts : null) ??
                          Environment.GetEnvironmentVariable("G474_PORT") ?? "";
            Meter = new Meter(this);
        }

        public static Tester Open(string? target = null)
        {
            var tester = new Tester(target);
            tester.Connect();
            return tester;
        }

        // ------------------------------------------------------------------------------------------- receiving

        static Tester()
        {
            TesterUsb.Actor0.Start.OnReceiveD.Device_Info.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Identity = p);
            TesterUsb.Actor0.Start.OnReceiveD.Calibration.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.Calibration = Copy(p));
            TesterUsb.Actor0.Start.OnReceiveD.Device_ProbeReadings.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.readings = p);
            TesterUsb.Actor0.Start.OnReceiveD.Device_TransientData.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.transient = p);
            TesterUsb.Actor0.Start.OnReceiveD.Device_Discharged.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.discharged = p);
            TesterUsb.Actor0.Start.OnReceiveD.Device_CounterReading.handlers += (p, c, _) => c.Owner?.Heard(p.__id, o => o.counted.Add(new Frequency(
                p.span_ticks != 0 ? (double)p.periods * p.timer_hz / p.span_ticks : 0,
                p.cycle_ticks != 0 ? (double)p.high_ticks / p.cycle_ticks : null)));
            TesterUsb.Actor0.Start.OnReceiveD.Device_Button.handlers += (c, _) => c.Owner?.Heard(TP.Device_.Button.__id_, _ => { });
            TesterUsb.Actor0.Start.OnReceiveD.Device_Done.handlers += (c, _) => c.Owner?.Heard(TP.Device_.Done.__id_, _ => { });
            TesterUsb.Actor0.Start.OnReceiveD.Device_Problem.handlers += (p, c, _) => c.Owner?.Heard(TP.Device_.Problem.__id_, o => o.problem = p);
        }

        static TesterCalibration Copy(TP.Calibration p)
        {
            var c = new TesterCalibration();
            foreach (var (from, to) in new[]
            {
                (p._pin_low_ohm, c.PinLowOhm), (p._pin_high_ohm, c.PinHighOhm), (p._r100_ohm, c.R100Ohm), (p._r680_ohm, c.R680Ohm), (p._r470k_ohm, c.R470kOhm),
                (p._follower_offset, c.FollowerOffset), (p._lead_ohm, c.LeadOhm), (p._c0_pf, c.C0Pf), (p._esr_zero_ohm, c.EsrZeroOhm),
            })
                for (var i = 0; from != null && i < to.Length; i++)
                    to[i] = from[i];
            return c;
        }

        void Heard(int pack, Action<Tester> keep)
        {
            lock (gate)
            {
                keep(this);
                heard[pack] = heard.GetValueOrDefault(pack) + 1;
                Monitor.PulseAll(gate);
            }
        }

        int Count(int pack)
        {
            lock (gate)
                return heard.GetValueOrDefault(pack);
        }

        bool Wait(Func<bool> done, double milliseconds)
        {
            var until = Environment.TickCount64 + (long)milliseconds;
            lock (gate)
                while (!done())
                {
                    if (broken != null)
                        throw new ScopeException("link: " + broken, "replug the USB cable and repeat");
                    var left = until - Environment.TickCount64;
                    if (left <= 0)
                        return false;
                    Monitor.Wait(gate, (int)Math.Min(left, 100));
                }
            return true;
        }

        // ------------------------------------------------------------------------------------------- the link, sending

        // Closing a UsbPipe resets its IN pipe, after which the board stays silent for the next program that opens it
        // ( seen with the oscilloscope firmware, which has the same USB code ). So the cable is left open until the
        // process ends, and a later Tester of the same process takes the same connection over.
        static (string Target, Link Link, TesterUsb.Connection Connection)? cable;

        public void Connect()
        {
            if (link is { IsOpen: true })
                return;
            if (Open())
                return;
            // silent over USB: closing the line resets its IN pipe, which is what brings a mute one back
            if (link?.Pipe is UsbPipe)
            {
                Close();
                if (Open())
                    return;
            }
            Close();
            throw new ScopeException("no answer from the tester", "does the board run the component tester firmware? replug the USB");
        }

        bool Open()
        {
            broken = null;
            if (cable is { } kept && kept.Target == target && kept.Link.IsOpen)
            {
                (link, connection) = (kept.Link, kept.Connection);
                connection.Owner = this;
            }
            else
            {
                var colon = target.LastIndexOf(':');
                IBytePipe pipe = target.StartsWith("sim:", StringComparison.Ordinal) ? new SimulatorPipe(target[4..])
                    : colon > 0 && int.TryParse(target.AsSpan(colon + 1), out var port) ? new TcpPipe(target[..colon], port)
                    : Cable(target);
                var seated = new TesterUsb.Connection { Owner = this };
                link = new Link(pipe, why =>
                {
                    var owner = seated.Owner!;
                    lock (owner.gate)
                    {
                        owner.broken = why;
                        Monitor.PulseAll(owner.gate);
                    }
                });
                (connection = seated).External(link);
                link.Start();
                if (pipe is UsbPipe)
                    cable = (target, link, seated);
            }
            var before = Count(TP.Calibration.__id_); // the calibration comes after the information
            Send(c => TesterUsb.Actor0.Start.send_Console_GetState(c));
            return Wait(() => heard.GetValueOrDefault(TP.Calibration.__id_) > before, 2000);
        }

        static UsbPipe Cable(string? serial)
        {
            try
            {
                return new UsbPipe(UsbId, serial);
            }
            catch (ScopeException)
            {
                // the shared pipe speaks of an oscilloscope: this is the tester, a firmware of its own
                throw new ScopeException("cannot open the component tester", "is the board connected, does it run the tester firmware, and is it not held by another program?");
            }
        }

        void Send(Func<TesterUsb.Connection, bool> send)
        {
            var until = Environment.TickCount64 + 1000;
            while (!send(connection!))
            {
                if (link is not { IsOpen: true } || Environment.TickCount64 > until)
                    throw new ScopeException("link: " + (broken ?? "nothing is sent"), "replug the USB cable and repeat");
                Thread.Sleep(2);
            }
        }

        /// <summary>One command and its reply: the pack of `reply` with the command's number, or a Problem with it.</summary>
        void Ask(int reply, double milliseconds, ushort command, Func<ushort> got, Func<TesterUsb.Connection, bool> send)
        {
            var before = Count(reply);
            var refused = Count(TP.Device_.Problem.__id_);
            Send(send);
            bool Answered() => heard.GetValueOrDefault(reply) > before && got() == command;
            bool Refused() => heard.GetValueOrDefault(TP.Device_.Problem.__id_) > refused && (problem!.Value.id == command || problem.Value.id == 0);
            if (!Wait(() => Answered() || Refused(), milliseconds))
            {
                Close(); // a half of a pack may be left in the stream: the next command opens the line anew
                throw new ScopeException("the tester does not answer", "replug the USB, or run: tester restart");
            }
            lock (gate)
                if (Refused())
                    throw new ScopeException($"the tester refused: {problem!.Value.code}", problem.Value.code switch
                    {
                        TP.Device_.Problem.Code.ProbeLive => "there is voltage on the probes: discharge the part, take it out of its circuit",
                        TP.Device_.Problem.Code.BadRequest => "a record may only switch h and l of the resistors it drives, and its period is at least the conversion time",
                        TP.Device_.Problem.Code.Busy => "repeat",
                        _ => null,
                    });
        }

        ushort Next() => id = (ushort)(id % 0xFFFF + 1);

        // ------------------------------------------------------------------------------------------- the commands

        static TP.ProbeDrive Word(Drive d)
        {
            var word = new TP.ProbeDrive { r100 = d.R100, r680 = d.R680, r470k = d.R470k };
            if (d.R470k == TP.Drive.Analog)
                word.dac = (ushort)Math.Clamp(d.Dac, 0, 4095);
            return word;
        }

        static TP.Pins PinsOf(Drive[] d) => new() { tp1 = Word(d[0]), tp2 = Word(d[1]), tp3 = Word(d[2]) };

        static ushort[] Codes(List<ushort>? list) => list?.ToArray() ?? [];

        /// <summary>Static states, one after another: per probe the codes of each step, in sixteenths of a code.</summary>
        public ushort[][] ProbeRun(IReadOnlyList<Step> steps)
        {
            Connect();
            if (steps.Count > TP.@const.MAX_STEPS)
                throw new ScopeException($"{steps.Count} steps in one command, at most {TP.@const.MAX_STEPS}", "Meter.States splits them");
            var p = new TP.Console_.ProbeRun { id = Next() };
            var list = p.steps_new(steps.Count)!;
            double ms = 0;
            for (var i = 0; i < steps.Count; i++)
            {
                var s = steps[i];
                list[i] = new TP.Step
                {
                    pins = PinsOf(s.Pins), settle_us = (uint)Math.Max(0, s.SettleUs), averages = (ushort)Math.Clamp(s.Averages, 1, 4096),
                    sample = s.Sample, buffered = s.Buffered,
                };
                ms += s.SettleUs / 1000.0 + s.Averages * 0.02;
            }
            Ask(TP.Device_.ProbeReadings.__id_, 3000 + ms * 2, p.id, () => readings!.id, c => TesterUsb.Actor0.Start.send(p, c));
            lock (gate)
                return [Codes(readings!._tp1), Codes(readings._tp2), Codes(readings._tp3)];
        }

        /// <summary>A record in time around a switch of the pins ( see RecordSpec; Meter.Record gives volts and amperes ).</summary>
        public Transient TransientRun(RecordSpec r)
        {
            Connect();
            var p = new TP.Console_.TransientRun
            {
                id = Next(), before = PinsOf(r.Before), after = PinsOf(r.After), settle_us = (uint)Math.Max(0, r.SettleUs), sample = r.Sample, buffered = r.Buffered,
                period_ticks = (uint)r.PeriodTicks, delay_ticks = (uint)(r.DelayTicks ?? Math.Max(1, r.PeriodTicks / 2)), pre = (ushort)r.Pre,
                back_at = (ushort)(r.BackAt ?? 0), points = (ushort)r.Points, repeats = (ushort)r.Repeats,
            };
            if (r.Back != null)
                p.back = PinsOf(r.Back);
            var ms = r.Repeats * (r.SettleUs / 1000.0 + (double)r.PeriodTicks * r.Points / (Meter.TimerHz / 1000));
            Ask(TP.Device_.TransientData.__id_, 4000 + ms * 1.5, p.id, () => transient!.id, c => TesterUsb.Actor0.Start.send(p, c));
            lock (gate)
                return new Transient(transient!.period_ticks, transient.delay_ticks, transient.pre, [Codes(transient._tp1), Codes(transient._tp2), Codes(transient._tp3)]);
        }

        /// <summary>Empties what is on the probes: millivolts left at each, and how long it took.</summary>
        public (int[] Millivolts, int Milliseconds) Discharge()
        {
            Connect();
            var number = Next();
            Ask(TP.Device_.Discharged.__id_, 16000, number, () => discharged!.id, c => TesterUsb.Actor0.Start.send(new TP.Console_.Discharge(number), c));
            lock (gate)
                return ([discharged!.tp1_mv, discharged.tp2_mv, discharged.tp3_mv], (int)discharged.took_ms);
        }

        /// <summary>Writes the calibration into the tester's flash.</summary>
        public void WriteCalibration(TesterCalibration c)
        {
            Connect();
            var p = new TP.Calibration();
            foreach (var (from, to) in new[]
            {
                (c.PinLowOhm, p.pin_low_ohm_new()!), (c.PinHighOhm, p.pin_high_ohm_new()!), (c.R100Ohm, p.r100_ohm_new()!), (c.R680Ohm, p.r680_ohm_new()!),
                (c.R470kOhm, p.r470k_ohm_new()!), (c.FollowerOffset, p.follower_offset_new()!), (c.LeadOhm, p.lead_ohm_new()!), (c.C0Pf, p.c0_pf_new()!),
                (c.EsrZeroOhm, p.esr_zero_ohm_new()!),
            })
                for (var i = 0; i < to.Length; i++)
                    to[i] = (float)from[i];
            var done = Count(TP.Device_.Done.__id_);
            var refused = Count(TP.Device_.Problem.__id_);
            Send(x => TesterUsb.Actor0.Start.send(p, x));
            if (!Wait(() => heard.GetValueOrDefault(TP.Device_.Done.__id_) > done || heard.GetValueOrDefault(TP.Device_.Problem.__id_) > refused, 3000))
                throw new ScopeException("the tester does not answer the calibration", "replug the USB and repeat");
            if (Count(TP.Device_.Problem.__id_) > refused)
                throw new ScopeException($"the calibration was not written: {problem!.Value.code}", "repeat");
        }

        void CounterSwitch(bool on, int gateMs)
        {
            var done = Count(TP.Device_.Done.__id_);
            Send(c => TesterUsb.Actor0.Start.send(new TP.Console_.CounterSetup { on = on, gate_ms = (ushort)gateMs }, c));
            if (!Wait(() => heard.GetValueOrDefault(TP.Device_.Done.__id_) > done, 2000))
                throw new ScopeException("the tester does not answer the counter setup", "replug the USB and repeat");
        }

        /// <summary>The frequency on PA0 for that long: a reading every gate.</summary>
        public Frequency[] Frequencies(double seconds, int gateMs = 200)
        {
            Connect();
            gateMs = Math.Clamp(gateMs, 10, 10_000);
            lock (gate)
                counted.Clear();
            CounterSwitch(true, gateMs);
            try
            {
                var until = Environment.TickCount64 + (long)(seconds * 1000);
                Wait(() => Environment.TickCount64 >= until && counted.Count > 0, seconds * 1000 + gateMs * 3 + 1000);
            }
            finally
            {
                CounterSwitch(false, gateMs);
            }
            lock (gate)
                return [.. counted];
        }

        /// <summary>Waits for the button of the board; false: it was not pressed within the time.</summary>
        public bool WaitButton(double seconds)
        {
            Connect();
            var before = Count(TP.Device_.Button.__id_);
            return Wait(() => heard.GetValueOrDefault(TP.Device_.Button.__id_) > before, seconds * 1000);
        }

        public void Restart()
        {
            Connect();
            Send(c => TesterUsb.Actor0.Start.send_Console_Restart(c));
            Thread.Sleep(200);
            Close();
        }

        /// <summary>Into the bootloader of the ROM, for a new firmware.</summary>
        public void Bootloader()
        {
            Connect();
            Send(c => TesterUsb.Actor0.Start.send_Console_Bootloader(c));
            Thread.Sleep(200);
            Close();
        }

        public void Dispose()
        {
            if (link?.Pipe is UsbPipe && link.IsOpen)
                Thread.Sleep(30); // the cable stays open ( see Connect ): what was just sent goes out before the process may end
            else
                link?.Dispose();
            link = null;
        }

        /// <summary>Closes the line for good: after a fault, or when the board restarts.</summary>
        void Close()
        {
            link?.Dispose();
            link = null;
            cable = null;
        }

        // ------------------------------------------------------------------------------------------- the simulator

        /// <summary>
        /// The firmware built for this computer ( tester/client-web/dist/tester-sim, made by the build of the web page ),
        /// with the parts given. It speaks through its standard input, in records of a length and bytes, and its output.
        /// </summary>
        sealed class SimulatorPipe : IBytePipe
        {
            readonly Process process;

            public SimulatorPipe(string parts, [CallerFilePath] string source = "")
            {
                var name = OperatingSystem.IsWindows() ? "tester-sim.exe" : "tester-sim";
                var exe = Environment.GetEnvironmentVariable("G474_SIM_EXE") ??
                          Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "client-web", "dist", name));
                if (!File.Exists(exe))
                    throw new ScopeException($"no simulator {name}", "build it: node tester/client-web/build.mjs, or set G474_SIM_EXE");
                var info = new ProcessStartInfo(exe) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
                foreach (var part in parts.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    info.ArgumentList.Add(part);
                process = Process.Start(info)!;
            }

            public int Read(byte[] buffer) => process.StandardOutput.BaseStream.Read(buffer) is > 0 and var n ? n : throw new IOException("the simulator stopped");

            public void Write(byte[] buffer, int count)
            {
                var to = process.StandardInput.BaseStream;
                for (var at = 0; at < count;)
                {
                    var n = Math.Min(count - at, 0x8000);
                    to.Write([(byte)n, (byte)(n >> 8)]);
                    to.Write(buffer, at, n);
                    at += n;
                }
                to.Flush();
            }

            public void Dispose()
            {
                try
                {
                    process.StandardInput.Close(); // the simulator leaves by itself
                    if (!process.WaitForExit(1000))
                        process.Kill();
                }
                catch (Exception e) when (e is IOException or InvalidOperationException) { }
            }
        }
    }
}
